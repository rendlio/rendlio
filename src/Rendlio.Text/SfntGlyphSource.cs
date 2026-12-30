using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Text;

/// <summary>
/// The <c>glyf</c> and <c>loca</c> tables of one TrueType-flavoured font: where each glyph's
/// outline is, and — for a composite glyph — which other glyphs it is drawn out of.
/// </summary>
/// <remarks>
/// <para>
/// FS-06 §11.3 keeps original glyph ids and empties the <c>glyf</c> entries of the glyphs a
/// document does not use. Emptying an entry is only correct for a glyph nothing draws, and a
/// composite glyph draws other glyphs: the <c>fi</c> ligature of the vendored Carlito is composite
/// over glyphs 2781, 75 and 193, none of which any shaped run ever names, so a subset that emptied
/// them would keep the ligature's gid, keep its outline record, and paint nothing where the
/// document has letters. <see cref="Closure"/> is therefore part of what "retain gid <c>g</c>"
/// means in this table's own format, not a policy this front chose — 1387 of Carlito's 2783 glyphs
/// are composite, so it is the common case rather than an edge.
/// </para>
/// <para>
/// The components a closure adds are retained in <c>glyf</c> and are <b>not</b> part of FS-06
/// §11.5's retained gid set: that clause defines the hashed list as "the used gids plus the
/// always-retained gid 0", and a component is not a glyph the document draws on its own. So the
/// subset tag, and the <c>usedGids</c> FS-07 receives, are unaffected by how a face happens to
/// build its outlines — which is what keeps the tag a function of the text and the font identity
/// alone.
/// </para>
/// <para>
/// Outlines are handed back as windows onto the caller's bytes for §11's subsetting, which parses
/// them only for their component list and their hinting program. A composite's component glyph ids
/// are stored in the outline itself, so carrying the record over is exactly what makes FS-06 §11.3's
/// "original gids survive" hold: every reference in it still names the glyph it named in the source
/// font. The one thing that does not come over is the program — see
/// <see cref="OutlineWithoutInstructions(ushort)"/>.
/// </para>
/// <para>
/// The contours inside a record are not read here. <c>Rendlio.Ir.SfntGlyphOutlines</c> decodes them for
/// both back-ends and for FS-06 §13's outline service, and it is the only type in the tree that does.
/// </para>
/// </remarks>
internal sealed class SfntGlyphSource
{
    /// <summary>Offset of <c>indexToLocFormat</c> within <c>head</c> — its last field.</summary>
    internal const int HeadIndexToLocFormatOffset = 50;

    /// <summary><c>glyf</c> — the outlines.</summary>
    internal const uint GlyfTag = ((uint)'g' << 24) | ((uint)'l' << 16) | ((uint)'y' << 8) | 'f';

    /// <summary><c>loca</c> — the index into <see cref="GlyfTag"/>.</summary>
    internal const uint LocaTag = ((uint)'l' << 24) | ((uint)'o' << 16) | ((uint)'c' << 8) | 'a';

    /// <summary>Bytes of a glyph header before the first contour or component.</summary>
    private const int GlyphHeaderLength = 10;

    /// <summary><c>ARG_1_AND_2_ARE_WORDS</c>: the two placement arguments are 16-bit, not 8-bit.</summary>
    private const int ArgsAreWords = 0x0001;

    /// <summary><c>WE_HAVE_A_SCALE</c>: one F2Dot14 scale follows the arguments.</summary>
    private const int HaveScale = 0x0008;

    /// <summary><c>MORE_COMPONENTS</c>: another component record follows this one.</summary>
    private const int MoreComponents = 0x0020;

    /// <summary>
    /// <c>WE_HAVE_INSTRUCTIONS</c>: a hinting program follows the last component record.
    /// </summary>
    private const int HaveInstructions = 0x0100;

    /// <summary><c>WE_HAVE_AN_X_AND_Y_SCALE</c>: two F2Dot14 scales follow.</summary>
    private const int HaveXAndYScale = 0x0040;

    /// <summary><c>WE_HAVE_A_TWO_BY_TWO</c>: four F2Dot14 values follow.</summary>
    private const int HaveTwoByTwo = 0x0080;

    private readonly SfntTable _glyf;
    private readonly uint[] _offsets;

    private SfntGlyphSource(SfntTable glyf, uint[] offsets)
    {
        _glyf = glyf;
        _offsets = offsets;
    }

    /// <summary>How many glyphs the index covers — <c>maxp.numGlyphs</c>.</summary>
    internal int GlyphCount => _offsets.Length - 1;

    /// <summary>
    /// Reads the outline index of one font, when it has one.
    /// </summary>
    /// <remarks>
    /// A font with neither table is CFF-flavoured (or a bare metrics face), which FS-06 §11.2
    /// handles by its own retained-table set — so absence is answered with
    /// <see langword="false"/> rather than with an exception, and the caller decides which flavour
    /// it is looking at. A font with one of the two and not the other is malformed and is refused,
    /// because <c>loca</c> alone indexes nothing and <c>glyf</c> alone cannot be indexed.
    /// </remarks>
    /// <param name="font">The font to read.</param>
    /// <param name="glyphCount"><c>maxp.numGlyphs</c>.</param>
    /// <param name="source">The index, or <see langword="null"/> when the font has no outlines here.</param>
    /// <returns><see langword="true"/> when the font carries both tables.</returns>
    /// <exception cref="SfntFormatException">
    /// The font carries exactly one of the two tables, declares no <c>head</c> or an
    /// <c>indexToLocFormat</c> that is neither 0 nor 1, has a <c>loca</c> too short for
    /// <paramref name="glyphCount"/>, or declares offsets that decrease or run past <c>glyf</c>.
    /// </exception>
    internal static bool TryRead(
        SfntFont font,
        ushort glyphCount,
        [NotNullWhen(true)] out SfntGlyphSource? source)
    {
        ArgumentNullException.ThrowIfNull(font);

        bool hasGlyf = font.TryGetTable(GlyfTag, out SfntTable glyf);
        bool hasLoca = font.TryGetTable(LocaTag, out SfntTable loca);
        if (!hasGlyf && !hasLoca)
        {
            source = null;
            return false;
        }

        if (hasGlyf != hasLoca)
        {
            throw new SfntFormatException(
                $"The font carries '{SfntFont.DescribeTag(hasGlyf ? GlyfTag : LocaTag)}' without "
                + $"'{SfntFont.DescribeTag(hasGlyf ? LocaTag : GlyfTag)}'; neither table means "
                + "anything without the other.");
        }

        short indexToLocFormat = font.GetTable(SfntFont.HeadTag).ReadInt16(HeadIndexToLocFormatOffset);
        if (indexToLocFormat is not (0 or 1))
        {
            throw new SfntFormatException(
                $"The font declares head.indexToLocFormat = {indexToLocFormat}, which is neither 0 "
                + "(short offsets) nor 1 (long offsets).");
        }

        int entries = glyphCount + 1;
        uint[] offsets = new uint[entries];
        for (int index = 0; index < entries; index++)
        {
            // The short format stores half the offset, so a short loca can only describe an even
            // offset and a glyf table below 128 KiB — which is why the subset this front writes is
            // always long (SfntSubsetWriter).
            offsets[index] = indexToLocFormat == 0
                ? (uint)loca.ReadUInt16(index * sizeof(ushort)) * 2u
                : loca.ReadUInt32(index * sizeof(uint));

            if (index > 0 && offsets[index] < offsets[index - 1])
            {
                throw new SfntFormatException(
                    $"The font's loca offset for glyph {index} is {offsets[index]}, below the "
                    + $"{offsets[index - 1]} of glyph {index - 1}; the index must not decrease.");
            }
        }

        if (entries > 0 && offsets[entries - 1] > (uint)glyf.Length)
        {
            throw new SfntFormatException(
                $"The font's loca ends at {offsets[entries - 1]}, past its {glyf.Length}-byte glyf "
                + "table.");
        }

        source = new SfntGlyphSource(glyf, offsets);
        return true;
    }

    /// <summary>
    /// One glyph's outline record, as a window onto the font file.
    /// </summary>
    /// <remarks>
    /// Empty for a glyph the font itself leaves empty — a space, most commonly — which is
    /// indistinguishable in this table from the empty entry FS-06 §11.3 writes for an unused
    /// glyph, and correctly so: both draw nothing.
    /// </remarks>
    /// <param name="glyphId">The glyph id, below <see cref="GlyphCount"/>.</param>
    /// <returns>The record's bytes; empty when the glyph has no outline.</returns>
    /// <exception cref="SfntFormatException">The glyph id is not one this font defines.</exception>
    internal ReadOnlyMemory<byte> Outline(ushort glyphId)
    {
        if (glyphId >= GlyphCount)
        {
            throw new SfntFormatException(
                $"Glyph {glyphId} was requested from a font whose loca covers {GlyphCount} glyphs.");
        }

        uint start = _offsets[glyphId];
        uint end = _offsets[glyphId + 1];
        return _glyf.Bytes.Slice((int)start, (int)(end - start));
    }

    /// <summary>
    /// One glyph's outline record with its hinting program removed: the same contours, the same
    /// components, the same ids, and no instructions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the program does not come over.</b> FS-06 §11.2's retained table set has no
    /// <c>fpgm</c>, <c>prep</c> or <c>cvt&#160;</c> in it, and a glyph program is not
    /// self-contained: it <c>CALL</c>s function definitions that live in <c>fpgm</c> and reads
    /// control values that live in <c>cvt&#160;</c>. Carrying the program while dropping the three
    /// tables it is written against leaves an interpreter with dangling references, which the
    /// format does not define an answer for — a lenient one abandons hinting and draws the
    /// unhinted outline, a strict one faults on the glyph. Neither is a rendering this project
    /// chose, and "whatever the viewer does" is not a deterministic answer (FS-00 §3 R4).
    /// </para>
    /// <para>
    /// <b>And the FS asks for the unhinted outline anyway.</b> FS-06's own scope table puts "Font
    /// hinting / subpixel LCD rendering" <b>Out</b> at every milestone, and FS-07 §11 draws every
    /// PNG text run as unhinted glyph outlines, for the stated reason that this keeps glyph
    /// geometry identical to the PDF outlines. A program that a PDF viewer <em>did</em> run is
    /// exactly what breaks that invariant: the two outputs of one conversion would grid-fit
    /// differently. Removing the program is therefore what the two clauses already say, not a
    /// reading invented here — which is why it is resolved in code rather than left as an FS-06
    /// open row.
    /// </para>
    /// <para>
    /// It is not free, either way round: on the vendored Carlito the programs are roughly half the
    /// bytes of the glyphs a small subset retains. Unlike §11.3's accepted size cost, which buys id
    /// preservation, those bytes buy nothing an embedded subset can use.
    /// </para>
    /// <para>
    /// The removal is byte-level and structural. A simple glyph keeps its header, its
    /// <c>endPtsOfContours</c> and every coordinate, with <c>instructionLength</c> rewritten to 0
    /// and the program's bytes closed over. A composite keeps every component record, with
    /// <c>WE_HAVE_INSTRUCTIONS</c> cleared and the trailing program dropped. Nothing else moves, so
    /// FS-06 §11.3's "original gids survive" holds through it: a composite's component ids are in
    /// the bytes that are carried over. <c>maxp</c> is copied verbatim by the subset writer, so
    /// <c>maxSizeOfInstructions</c> and the function/stack limits stay a valid superset of a subset
    /// whose glyphs now need none of them.
    /// </para>
    /// </remarks>
    /// <param name="glyphId">The glyph id, below <see cref="GlyphCount"/>.</param>
    /// <returns>
    /// The record's bytes without its program — the window itself when the glyph has no program to
    /// remove, which is the common case and every empty entry.
    /// </returns>
    /// <exception cref="SfntFormatException">
    /// The glyph id is not one this font defines, or the record ends inside the fields this walk
    /// has to measure: a simple glyph's <c>endPtsOfContours</c>, its <c>instructionLength</c> or
    /// the program that length declares, or a composite's component list.
    /// </exception>
    internal ReadOnlyMemory<byte> OutlineWithoutInstructions(ushort glyphId)
    {
        ReadOnlyMemory<byte> outline = Outline(glyphId);
        ReadOnlySpan<byte> record = outline.Span;
        if (record.Length < GlyphHeaderLength)
        {
            // An empty entry, or a record too short to be one — nothing to walk and nothing to
            // remove. Handed back as it came, which is what the subset writer then pads.
            return outline;
        }

        return IsComposite(record)
            ? CompositeWithoutInstructions(glyphId, outline)
            : SimpleWithoutInstructions(glyphId, outline);
    }

    /// <summary>
    /// <see cref="OutlineWithoutInstructions(ushort)"/> for a simple glyph: <c>instructionLength</c>
    /// to 0, and the program's bytes removed from between the length and the flag array.
    /// </summary>
    /// <param name="glyphId">The glyph being rewritten, for the exception text.</param>
    /// <param name="outline">The record.</param>
    /// <returns>The record without its program.</returns>
    /// <exception cref="SfntFormatException">The record ends inside a field this has to read.</exception>
    private static ReadOnlyMemory<byte> SimpleWithoutInstructions(
        ushort glyphId,
        ReadOnlyMemory<byte> outline)
    {
        ReadOnlySpan<byte> record = outline.Span;
        int contours = BinaryPrimitives.ReadInt16BigEndian(record);
        int lengthOffset = GlyphHeaderLength + (contours * sizeof(ushort));
        if (lengthOffset + sizeof(ushort) > record.Length)
        {
            throw new SfntFormatException(
                $"The record of glyph {glyphId} is {record.Length} bytes and ends before the "
                + $"instructionLength its {contours} contours put at offset {lengthOffset}.");
        }

        int instructions = BinaryPrimitives.ReadUInt16BigEndian(record[lengthOffset..]);
        if (instructions == 0)
        {
            return outline;
        }

        int programStart = lengthOffset + sizeof(ushort);
        if (programStart + instructions > record.Length)
        {
            throw new SfntFormatException(
                $"Glyph {glyphId} declares {instructions} bytes of instructions at offset "
                + $"{programStart} of a {record.Length}-byte record.");
        }

        byte[] stripped = new byte[record.Length - instructions];
        record[..programStart].CopyTo(stripped);
        BinaryPrimitives.WriteUInt16BigEndian(stripped.AsSpan(lengthOffset), 0);
        record[(programStart + instructions)..].CopyTo(stripped.AsSpan(programStart));
        return stripped;
    }

    /// <summary>
    /// <see cref="OutlineWithoutInstructions(ushort)"/> for a composite glyph:
    /// <c>WE_HAVE_INSTRUCTIONS</c> cleared on every component record, and everything after the last
    /// of them dropped.
    /// </summary>
    /// <remarks>
    /// The flag is only meaningful on the last component, but it is cleared wherever it is set: a
    /// face that set it elsewhere would otherwise leave a subset claiming a program it does not
    /// carry. The truncation happens only when some component claimed one, so a composite with no
    /// program keeps its bytes exactly — including whatever padding the source font put after it.
    /// The offset it truncates at is inside the record because
    /// <see cref="WalkComponents"/> refuses one whose components measure past it, which is what
    /// makes the difference between the two branches a matter of bytes kept rather than of whether
    /// the record was checked at all.
    /// </remarks>
    /// <param name="glyphId">The glyph being rewritten, for the exception text.</param>
    /// <param name="outline">The record.</param>
    /// <returns>The record without its program.</returns>
    /// <exception cref="SfntFormatException">The record ends before its component list does.</exception>
    private static ReadOnlyMemory<byte> CompositeWithoutInstructions(
        ushort glyphId,
        ReadOnlyMemory<byte> outline)
    {
        List<int> flagOffsets = [];
        int end = WalkComponents(glyphId, outline.Span, into: null, flagOffsets);

        byte[]? stripped = null;
        foreach (int offset in flagOffsets)
        {
            int flags = BinaryPrimitives.ReadUInt16BigEndian(outline.Span[offset..]);
            if ((flags & HaveInstructions) == 0)
            {
                continue;
            }

            stripped ??= outline.Span[..end].ToArray();
            BinaryPrimitives.WriteUInt16BigEndian(
                stripped.AsSpan(offset),
                (ushort)(flags & ~HaveInstructions));
        }

        return stripped ?? outline;
    }

    /// <summary>
    /// Every glyph that has to keep its outline for <paramref name="retained"/> to draw: those
    /// glyphs, plus — transitively — the components of every composite among them.
    /// </summary>
    /// <remarks>
    /// Iterative rather than recursive, and closed over a set, so a font whose composite references
    /// form a cycle terminates instead of overflowing the stack. A cycle is malformed and is not
    /// refused: the closure of a cycle is a finite set of glyphs whose records are copied verbatim,
    /// so the subset says exactly what the source font said and any renderer disagrees with it in
    /// the same way it disagrees with the original.
    /// </remarks>
    /// <param name="retained">FS-06 §11.5's retained gid set.</param>
    /// <returns>The closure, ascending.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="retained"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// A glyph id is not one this font defines, or a composite record ends before its component
    /// list does.
    /// </exception>
    internal IReadOnlyList<ushort> Closure(IReadOnlyList<ushort> retained)
    {
        ArgumentNullException.ThrowIfNull(retained);

        SortedSet<ushort> closed = [];
        Stack<ushort> pending = new(retained);
        List<ushort> components = [];

        while (pending.Count > 0)
        {
            ushort glyphId = pending.Pop();
            if (!closed.Add(glyphId))
            {
                continue;
            }

            components.Clear();
            AppendComponents(glyphId, components);
            foreach (ushort component in components)
            {
                pending.Push(component);
            }
        }

        return [.. closed];
    }

    /// <summary>
    /// The component glyph ids one glyph is composed of, in the order the record lists them.
    /// </summary>
    /// <remarks>
    /// A negative <c>numberOfContours</c> is the format's marker for a composite; anything else is
    /// a simple glyph and contributes nothing.
    /// </remarks>
    /// <param name="glyphId">The glyph to read.</param>
    /// <param name="into">Where to append the component ids.</param>
    /// <exception cref="ArgumentNullException"><paramref name="into"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The glyph id is not one this font defines, or the record ends before its component list does.
    /// </exception>
    internal void AppendComponents(ushort glyphId, List<ushort> into)
    {
        ArgumentNullException.ThrowIfNull(into);

        ReadOnlySpan<byte> outline = Outline(glyphId).Span;
        if (!IsComposite(outline))
        {
            return;
        }

        WalkComponents(glyphId, outline, into, flagOffsets: null);
    }

    /// <summary>Whether a record is the format's composite shape: <c>numberOfContours</c> below 0.</summary>
    /// <param name="outline">The record.</param>
    /// <returns><see langword="true"/> for a composite glyph.</returns>
    private static bool IsComposite(ReadOnlySpan<byte> outline) =>
        outline.Length >= GlyphHeaderLength && BinaryPrimitives.ReadInt16BigEndian(outline) < 0;

    /// <summary>
    /// Walks one composite record's component list, collecting what the caller asked for, and
    /// returns the offset one past the last component record — where the format puts the hinting
    /// program, if the last component's flags say there is one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The components are walked for their glyph ids and their flags, but every field has to be
    /// measured to find the next record, which is what the flag arithmetic below is for. One walk
    /// serves both readers of a record — §11.3's closure and §11.2's instruction strip — so they
    /// cannot disagree about where it ends.
    /// </para>
    /// <para>
    /// The bound is on the whole component record and not only on the four bytes this walk
    /// <em>reads</em>. The placement arguments and the transform are measured rather than read, so a
    /// record that ends inside them would otherwise be walked without complaint and leave a cursor
    /// past the record's own extent — which <see cref="CompositeWithoutInstructions"/> slices to
    /// when some component promised a program, and which nothing catches at all when none did: the
    /// truncated record is then copied into the subset, and the writer's alignment padding lands
    /// where the missing arguments belong. Both are a malformed record leaving this front where
    /// every caller above it documents a refusal, so the measurement is checked at the point it is
    /// made.
    /// </para>
    /// <para>
    /// A record whose components end <em>exactly</em> at its own end is well-formed, so the bound is
    /// inclusive and not one byte tighter. That is not a cautious reading: 641 of the 4955 composites
    /// the faces FS-06 §2 bundles carry end exactly there, and every one of the 641 is Caladea's —
    /// 164, 155, 164 and 158 over its four faces, which are short-<c>loca</c> and unpadded. Carlito
    /// has none at all: its records are padded to a four-byte boundary, so all 4151 of its composites
    /// end slack. Tightening this to <c>&gt;=</c> therefore refuses Caladea and leaves Carlito
    /// untouched — measured, and held from both sides by
    /// <c>The_component_bound_refuses_no_composite_the_bundled_faces_carry</c>, which sweeps the
    /// bundle, and by <c>A_composite_whose_components_end_exactly_at_the_record_end_is_kept</c>,
    /// which states the rule on a synthetic record so it does not rest on which faces §2 bundles.
    /// </para>
    /// </remarks>
    /// <param name="glyphId">The glyph being walked, for the exception text.</param>
    /// <param name="outline">The composite record.</param>
    /// <param name="into">Where to append the component ids, or <see langword="null"/>.</param>
    /// <param name="flagOffsets">
    /// Where to append each component's <c>flags</c> offset within the record, or
    /// <see langword="null"/>.
    /// </param>
    /// <returns>
    /// The offset one past the last component record, which is at or before
    /// <paramref name="outline"/>'s own end.
    /// </returns>
    /// <exception cref="SfntFormatException">
    /// The record ends before its component list does — inside a component header, or inside the
    /// placement arguments or the transform that a component's flags declare.
    /// </exception>
    private static int WalkComponents(
        ushort glyphId,
        ReadOnlySpan<byte> outline,
        List<ushort>? into,
        List<int>? flagOffsets)
    {
        int cursor = GlyphHeaderLength;
        while (true)
        {
            if (cursor + 4 > outline.Length)
            {
                throw new SfntFormatException(
                    $"The composite record of glyph {glyphId} is {outline.Length} bytes and ends "
                    + $"inside a component header at offset {cursor}.");
            }

            int flags = BinaryPrimitives.ReadUInt16BigEndian(outline[cursor..]);
            ushort component = BinaryPrimitives.ReadUInt16BigEndian(outline[(cursor + 2)..]);
            into?.Add(component);
            flagOffsets?.Add(cursor);
            int header = cursor;
            cursor += 4;

            int arguments = (flags & ArgsAreWords) != 0 ? 4 : 2;
            int transform = (flags & HaveTwoByTwo) != 0
                ? 8
                : (flags & HaveXAndYScale) != 0
                    ? 4
                    : (flags & HaveScale) != 0
                        ? 2
                        : 0;

            cursor += arguments + transform;
            if (cursor > outline.Length)
            {
                string field = header + 4 + arguments > outline.Length
                    ? "placement arguments"
                    : "transform";
                throw new SfntFormatException(
                    $"The composite record of glyph {glyphId} is {outline.Length} bytes and ends "
                    + $"inside the {field} of the component at offset {header}: its flags "
                    + $"0x{flags:X4} put {arguments} bytes of arguments and {transform} of "
                    + $"transform after the component header, ending the record at offset "
                    + $"{cursor}.");
            }

            if ((flags & MoreComponents) == 0)
            {
                return cursor;
            }
        }
    }
}
