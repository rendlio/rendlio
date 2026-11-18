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
/// The same records are also read for their <b>points</b>, by <see cref="AppendPoints(ushort, GlyphPoints)"/>
/// — FS-06 §13's outline service, whose consumer is FS-03 §8.6 step 5. It lives here rather than in
/// a reader of its own because everything it needs is already here: the <c>loca</c> index, the
/// composite walk and the flag arithmetic that measures a component record. FS-06 §11.2 makes the
/// unhinted outline the one both emitters draw, so §11's subset and §13's decode are the same
/// geometry read twice out of one table, and a second reader of it could disagree with the bytes
/// this one embeds.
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

    /// <summary>
    /// <c>ARGS_ARE_XY_VALUES</c>: the two placement arguments are a signed offset. Clear, they are
    /// two point numbers to be matched (FS-06 §13).
    /// </summary>
    private const int ArgsAreXyValues = 0x0002;

    /// <summary><c>SCALED_COMPONENT_OFFSET</c>: the offset is scaled by the component's transform.</summary>
    private const int ScaledComponentOffset = 0x0800;

    /// <summary><c>UNSCALED_COMPONENT_OFFSET</c>: it is not, whatever the flag above says.</summary>
    private const int UnscaledComponentOffset = 0x1000;

    /// <summary><c>ON_CURVE_POINT</c>: the point is on the outline rather than a control point.</summary>
    private const byte OnCurve = 0x01;

    /// <summary><c>X_SHORT_VECTOR</c>: this point's x delta is one unsigned byte.</summary>
    private const byte XShort = 0x02;

    /// <summary><c>Y_SHORT_VECTOR</c>: this point's y delta is one unsigned byte.</summary>
    private const byte YShort = 0x04;

    /// <summary><c>REPEAT_FLAG</c>: a count byte follows and this flag covers that many more points.</summary>
    private const byte RepeatFlag = 0x08;

    /// <summary>
    /// <c>X_IS_SAME_OR_POSITIVE_X_SHORT_VECTOR</c>: the sign of a short x delta, or — with
    /// <see cref="XShort"/> clear — "same as the previous point", meaning a delta of zero.
    /// </summary>
    private const byte XSameOrPositive = 0x10;

    /// <summary><c>Y_IS_SAME_OR_POSITIVE_Y_SHORT_VECTOR</c>: the same for y.</summary>
    private const byte YSameOrPositive = 0x20;

    /// <summary>One F2Dot14 unit: a component's transform fields are 2.14 fixed point.</summary>
    private const double F2Dot14 = 1.0 / 16384.0;

    /// <summary>The x coordinate array's name, for a refusal message.</summary>
    private const string XField = "x coordinate";

    /// <summary>The y coordinate array's name, for a refusal message.</summary>
    private const string YField = "y coordinate";

    /// <summary>
    /// How deep a composite may nest components before
    /// <see cref="AppendPoints(ushort, GlyphPoints)"/> refuses it as a cycle or a hostile record.
    /// </summary>
    /// <remarks>
    /// <see cref="Closure"/> answers a cycle by closing over a set and needs no ceiling; a point
    /// decode expands each component, so a cycle would allocate until the process died. The format
    /// bounds the depth through <c>maxp.maxComponentDepth</c>, which real faces put at one to four
    /// — this is a ceiling for the walk, not a rule FS-06 states.
    /// </remarks>
    internal const int MaxCompositeDepth = 16;

    /// <summary>
    /// The most points one glyph may accumulate: the format's own limit, since a composite's point
    /// indices and <c>maxp.maxCompositePoints</c> are both <c>uint16</c>.
    /// </summary>
    internal const int MaxPoints = ushort.MaxValue;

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
    /// serves all three readers of this table — §11.3's closure, §11.2's instruction strip and
    /// §13's point decode — so none of them can disagree with another about where a record ends.
    /// The third wants the fields the other two only measure, and gets them through
    /// <paramref name="placements"/>, read after the same bound rather than beside it.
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
    /// <param name="placements">
    /// Where to append each component's placement — its arguments and its transform, read rather
    /// than only measured — or <see langword="null"/> when the caller wants neither.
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
        List<int>? flagOffsets,
        List<SfntComponent>? placements = null)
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

            // Read after the bound above, never before it: every field below lies inside the record
            // exactly because that check passed, so the reads add nothing to what this walk refuses.
            placements?.Add(ReadPlacement(outline, header, flags, component, arguments));

            if ((flags & MoreComponents) == 0)
            {
                return cursor;
            }
        }
    }

    /// <summary>
    /// One component record's placement: its two arguments and its 2×2, read out of a record whose
    /// extent <see cref="WalkComponents"/> has already checked.
    /// </summary>
    /// <param name="outline">The composite record.</param>
    /// <param name="header">Offset of this component's <c>flags</c> field.</param>
    /// <param name="flags">Its flags, already read.</param>
    /// <param name="component">Its glyph id, already read.</param>
    /// <param name="arguments">How many bytes the two arguments occupy: 2 or 4.</param>
    /// <returns>The placement.</returns>
    private static SfntComponent ReadPlacement(
        ReadOnlySpan<byte> outline,
        int header,
        int flags,
        ushort component,
        int arguments)
    {
        int cursor = header + 4;
        bool xyValues = (flags & ArgsAreXyValues) != 0;
        int argument1, argument2;
        if (arguments == 4)
        {
            // Signed when the pair is an offset, unsigned when it is two point numbers — the
            // format's own reading of one field, and the reason the width alone does not settle it.
            argument1 = xyValues
                ? BinaryPrimitives.ReadInt16BigEndian(outline[cursor..])
                : BinaryPrimitives.ReadUInt16BigEndian(outline[cursor..]);
            argument2 = xyValues
                ? BinaryPrimitives.ReadInt16BigEndian(outline[(cursor + 2)..])
                : BinaryPrimitives.ReadUInt16BigEndian(outline[(cursor + 2)..]);
        }
        else
        {
            argument1 = xyValues ? (sbyte)outline[cursor] : outline[cursor];
            argument2 = xyValues ? (sbyte)outline[cursor + 1] : outline[cursor + 1];
        }

        cursor += arguments;

        // The transform is stored xscale, scale01, scale10, yscale — so x' = a·x + c·y and
        // y' = b·x + d·y, which is how every TrueType loader applies the 2×2.
        double a = 1.0, b = 0.0, c = 0.0, d = 1.0;
        bool hasTransform = true;
        if ((flags & HaveTwoByTwo) != 0)
        {
            a = ReadF2Dot14(outline, cursor);
            b = ReadF2Dot14(outline, cursor + 2);
            c = ReadF2Dot14(outline, cursor + 4);
            d = ReadF2Dot14(outline, cursor + 6);
        }
        else if ((flags & HaveXAndYScale) != 0)
        {
            a = ReadF2Dot14(outline, cursor);
            d = ReadF2Dot14(outline, cursor + 2);
        }
        else if ((flags & HaveScale) != 0)
        {
            a = d = ReadF2Dot14(outline, cursor);
        }
        else
        {
            hasTransform = false;
        }

        return new SfntComponent(flags, component, argument1, argument2, a, b, c, d, hasTransform);
    }

    /// <summary>Reads one F2Dot14 field.</summary>
    /// <param name="outline">The record.</param>
    /// <param name="offset">Byte offset of the field within it.</param>
    /// <returns>The value.</returns>
    private static double ReadF2Dot14(ReadOnlySpan<byte> outline, int offset) =>
        BinaryPrimitives.ReadInt16BigEndian(outline[offset..]) * F2Dot14;

    /// <summary>
    /// Appends one glyph's outline points to <paramref name="into"/>, in <b>design units</b> and in
    /// the <c>glyf</c> frame — integers, x right and <b>y up</b> — with a composite's components
    /// expanded, transformed and placed where its record puts them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the decode FS-06 §13 states, and it stops one step short of what §13 hands out: the
    /// scale to points and FS-00 §6's y flip are <see cref="GlyphOutlineSource"/>'s, applied once
    /// per coordinate at the end, so that a composite's transform is applied in design units, where
    /// the format defines it.
    /// </para>
    /// <para>
    /// <b>The hinting program is skipped, not run.</b> FS-06 §11.2 makes the unhinted outline the
    /// one both emitters draw, and its Scope table puts hinting <b>Out</b> at every milestone;
    /// <see cref="OutlineWithoutInstructions(ushort)"/> is the same rule applied to the bytes an
    /// embedded subset carries. <c>ROUND_XY_TO_GRID</c> is a hinting-time instruction and is
    /// likewise not applied.
    /// </para>
    /// <para>
    /// <b>Determinism is by construction.</b> A <c>glyf</c> record is integers, this walk is
    /// integer arithmetic, and a composite's F2Dot14 transform is exact binary64 over the same
    /// operands on every host — so the points are a pure function of the face's bytes and the glyph
    /// id, in a fixed order: contours in <c>endPtsOfContours</c> order, points in record order,
    /// components in the order the record lists them (FS-00 §3 R4).
    /// </para>
    /// </remarks>
    /// <param name="glyphId">The glyph to decode, below <see cref="GlyphCount"/>.</param>
    /// <param name="into">The accumulator to append to; a glyph that draws nothing appends none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="into"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The glyph id — or a component's — is not one this font defines, the record ends inside a
    /// field it declares, its contour end points do not ascend, its flags run past its points, or a
    /// composite nests past <see cref="MaxCompositeDepth"/>, grows past <see cref="MaxPoints"/>, or
    /// matches a point neither glyph has.
    /// </exception>
    internal void AppendPoints(ushort glyphId, GlyphPoints into)
    {
        ArgumentNullException.ThrowIfNull(into);
        AppendPoints(glyphId, into, depth: 0);
    }

    /// <summary><see cref="AppendPoints(ushort, GlyphPoints)"/>, carrying the composite depth.</summary>
    /// <param name="glyphId">The glyph to decode.</param>
    /// <param name="into">The accumulator.</param>
    /// <param name="depth">How many composites deep this call already is.</param>
    private void AppendPoints(ushort glyphId, GlyphPoints into, int depth)
    {
        ReadOnlySpan<byte> record = Outline(glyphId).Span;
        if (record.Length < GlyphHeaderLength)
        {
            // An empty entry is how a face spells a glyph with no outline — a space — and how
            // FS-06 §11.3 spells an unused one; a record too short to be a header describes nothing
            // either. Both draw nothing.
            return;
        }

        if (IsComposite(record))
        {
            AppendCompositePoints(glyphId, record, into, depth);
        }
        else
        {
            AppendSimplePoints(glyphId, record, into);
        }
    }

    /// <summary>Decodes one simple glyph's contours into the accumulator.</summary>
    /// <param name="glyphId">The glyph, for the exception text.</param>
    /// <param name="record">Its record.</param>
    /// <param name="into">The accumulator.</param>
    /// <exception cref="SfntFormatException">The record is malformed.</exception>
    private static void AppendSimplePoints(ushort glyphId, ReadOnlySpan<byte> record, GlyphPoints into)
    {
        int contourCount = BinaryPrimitives.ReadInt16BigEndian(record);
        if (contourCount == 0)
        {
            return;
        }

        int cursor = GlyphHeaderLength;
        Require(glyphId, record, cursor, contourCount * sizeof(ushort), "endPtsOfContours");

        int[] ends = new int[contourCount];
        int previousEnd = -1;
        for (int contour = 0; contour < contourCount; contour++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
            cursor += sizeof(ushort);
            if (end < previousEnd)
            {
                throw new SfntFormatException(
                    $"Contour {contour} of glyph {glyphId} ends at point {end}, before the "
                    + $"{previousEnd} the contour before it ends at; the end points must not "
                    + "decrease.");
            }

            ends[contour] = end;
            previousEnd = end;
        }

        int pointCount = previousEnd + 1;
        if (into.Count + pointCount > MaxPoints)
        {
            throw new SfntFormatException(
                $"Glyph {glyphId} accumulates more than {MaxPoints} points, the format's own limit.");
        }

        Require(glyphId, record, cursor, sizeof(ushort), "instructionLength");
        int instructions = BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
        cursor += sizeof(ushort);
        Require(glyphId, record, cursor, instructions, "instructions");
        cursor += instructions;

        byte[] flags = new byte[pointCount];
        for (int point = 0; point < pointCount;)
        {
            Require(glyphId, record, cursor, 1, "flags");
            byte flag = record[cursor++];
            int repeats = 0;
            if ((flag & RepeatFlag) != 0)
            {
                Require(glyphId, record, cursor, 1, "flag repeat count");
                repeats = record[cursor++];
            }

            if (point + repeats >= pointCount)
            {
                throw new SfntFormatException(
                    $"The flags of glyph {glyphId} run past its {pointCount} points.");
            }

            for (int copy = 0; copy <= repeats; copy++)
            {
                flags[point++] = flag;
            }
        }

        int first = into.Count;
        for (int point = 0; point < pointCount; point++)
        {
            into.Add((flags[point] & OnCurve) != 0);
        }

        // Every x, then every y: each is a delta from the point before it, spelled as an unsigned
        // byte whose sign is a flag bit, as "same as the previous" when the short bit is clear and
        // the same-or-positive bit is set, or as a signed word otherwise.
        int x = 0;
        for (int point = 0; point < pointCount; point++)
        {
            x += ReadDelta(glyphId, record, ref cursor, flags[point], XShort, XSameOrPositive, XField);
            into.Xs[first + point] = x;
        }

        int y = 0;
        for (int point = 0; point < pointCount; point++)
        {
            y += ReadDelta(glyphId, record, ref cursor, flags[point], YShort, YSameOrPositive, YField);
            into.Ys[first + point] = y;
        }

        for (int contour = 0; contour < contourCount; contour++)
        {
            into.Ends.Add(first + ends[contour]);
        }
    }

    /// <summary>Reads one coordinate delta in the format's three spellings.</summary>
    /// <param name="glyphId">The glyph, for the exception text.</param>
    /// <param name="record">Its record.</param>
    /// <param name="cursor">Where the delta starts; advanced past it.</param>
    /// <param name="flag">The point's flags.</param>
    /// <param name="shortBit">The axis's short-vector bit.</param>
    /// <param name="sameOrPositiveBit">The axis's same-or-positive bit.</param>
    /// <param name="field">
    /// The axis's field name for the exception text — <see cref="XField"/> or <see cref="YField"/>,
    /// already whole. Composed by the caller and not here: this runs twice per point of every glyph
    /// FS-03 §8.6 step 5 flattens, and a name built on the way in is a string allocated for a
    /// message that is almost never written.
    /// </param>
    /// <returns>The delta in design units.</returns>
    /// <exception cref="SfntFormatException">The record ends inside the delta.</exception>
    private static int ReadDelta(
        ushort glyphId,
        ReadOnlySpan<byte> record,
        ref int cursor,
        byte flag,
        byte shortBit,
        byte sameOrPositiveBit,
        string field)
    {
        if ((flag & shortBit) != 0)
        {
            Require(glyphId, record, cursor, 1, field);
            int magnitude = record[cursor++];
            return (flag & sameOrPositiveBit) != 0 ? magnitude : -magnitude;
        }

        if ((flag & sameOrPositiveBit) != 0)
        {
            return 0;
        }

        Require(glyphId, record, cursor, sizeof(short), field);
        short delta = BinaryPrimitives.ReadInt16BigEndian(record[cursor..]);
        cursor += sizeof(short);
        return delta;
    }

    /// <summary>Decodes one composite glyph by expanding, transforming and placing its components.</summary>
    /// <param name="glyphId">The glyph, for the exception text.</param>
    /// <param name="record">Its record.</param>
    /// <param name="into">The accumulator.</param>
    /// <param name="depth">How many composites deep this call already is.</param>
    /// <exception cref="SfntFormatException">The record is malformed, or nests too deep.</exception>
    private void AppendCompositePoints(
        ushort glyphId,
        ReadOnlySpan<byte> record,
        GlyphPoints into,
        int depth)
    {
        if (depth >= MaxCompositeDepth)
        {
            throw new SfntFormatException(
                $"Glyph {glyphId} is a composite nested more than {MaxCompositeDepth} deep, which "
                + "is a cycle or a hostile record.");
        }

        // Where this composite's own points begin. The format numbers a glyph's points from zero,
        // so a point-matching component names the parent's point relative to here — and a composite
        // nested inside another has points before it that are not its own.
        int start = into.Count;
        List<SfntComponent> components = [];
        WalkComponents(glyphId, record, into: null, flagOffsets: null, components);

        foreach (SfntComponent component in components)
        {
            if (component.GlyphId >= GlyphCount)
            {
                throw new SfntFormatException(
                    $"Glyph {glyphId} is composed of glyph {component.GlyphId}, which a font of "
                    + $"{GlyphCount} glyphs does not define.");
            }

            int first = into.Count;
            AppendPoints(component.GlyphId, into, depth + 1);

            if (component.HasTransform)
            {
                into.Transform(first, component.A, component.B, component.C, component.D);
            }

            double dx, dy;
            if ((component.Flags & ArgsAreXyValues) != 0)
            {
                dx = component.Argument1;
                dy = component.Argument2;
                if (component.HasTransform
                    && (component.Flags & ScaledComponentOffset) != 0
                    && (component.Flags & UnscaledComponentOffset) == 0)
                {
                    // The flag's own definition: the offset is designed to be scaled by the
                    // component's transform. Absent, or contradicted by UNSCALED_COMPONENT_OFFSET,
                    // the offset is applied as written, which is the format's default.
                    double scaledX = (component.A * dx) + (component.C * dy);
                    double scaledY = (component.B * dx) + (component.D * dy);
                    dx = scaledX;
                    dy = scaledY;
                }
            }
            else
            {
                // Point matching: the composite's point Argument1 — numbered from its own first
                // point, over the components placed so far — is made to coincide with the
                // component's point Argument2, after the component's transform.
                int parent = start + component.Argument1;
                if (parent >= first)
                {
                    throw new SfntFormatException(
                        $"Glyph {glyphId} matches its point {component.Argument1} to a component's, "
                        + $"but only {first - start} of its points precede that component.");
                }

                if (first + component.Argument2 >= into.Count)
                {
                    throw new SfntFormatException(
                        $"Glyph {glyphId} matches a point to point {component.Argument2} of "
                        + $"component glyph {component.GlyphId}, which has {into.Count - first} "
                        + "points.");
                }

                dx = into.Xs[parent] - into.Xs[first + component.Argument2];
                dy = into.Ys[parent] - into.Ys[first + component.Argument2];
            }

            if (dx != 0.0 || dy != 0.0)
            {
                into.Translate(first, dx, dy);
            }
        }
    }

    /// <summary>Refuses a record that ends inside a field it declares.</summary>
    /// <param name="glyphId">The glyph, for the exception text.</param>
    /// <param name="record">Its record.</param>
    /// <param name="offset">Where the field starts.</param>
    /// <param name="length">How long it is.</param>
    /// <param name="field">Its name.</param>
    /// <exception cref="SfntFormatException">The field does not lie inside the record.</exception>
    private static void Require(
        ushort glyphId,
        ReadOnlySpan<byte> record,
        int offset,
        int length,
        string field)
    {
        // One signed comparison chain rather than `offset + length > record.Length`, which
        // overflows for a length read out of the font and then reads a field it does not contain —
        // the discipline SfntTable.Window already applies one layer up.
        if (length < 0 || length > record.Length - offset)
        {
            throw new SfntFormatException(
                $"The record of glyph {glyphId} is {record.Length} bytes and ends inside its "
                + $"{field} at offset {offset}.");
        }
    }
}

/// <summary>
/// One component record of a composite glyph, read rather than only measured: which glyph it draws,
/// where the record puts it, and the 2×2 it is drawn under.
/// </summary>
/// <param name="Flags">The component's flags word, verbatim.</param>
/// <param name="GlyphId">The glyph this component draws.</param>
/// <param name="Argument1">
/// The x offset, or — when <c>ARGS_ARE_XY_VALUES</c> is clear — the parent's point number.
/// </param>
/// <param name="Argument2">The y offset, or the component's point number.</param>
/// <param name="A">The 2×2's <c>xscale</c>.</param>
/// <param name="B">Its <c>scale01</c>.</param>
/// <param name="C">Its <c>scale10</c>.</param>
/// <param name="D">Its <c>yscale</c>.</param>
/// <param name="HasTransform">
/// Whether the record declared any of the three transform spellings. False leaves A–D at the
/// identity, and is what keeps <c>SCALED_COMPONENT_OFFSET</c> inert on a component with nothing to
/// scale by.
/// </param>
internal readonly record struct SfntComponent(
    int Flags,
    ushort GlyphId,
    int Argument1,
    int Argument2,
    double A,
    double B,
    double C,
    double D,
    bool HasTransform);

/// <summary>
/// The points of one glyph in design units, as a composite accumulates them: parallel coordinate
/// and on-curve arrays, with the index of each contour's last point.
/// </summary>
/// <remarks>
/// Coordinates are <see cref="double"/> rather than <see cref="int"/> because a component's F2Dot14
/// transform takes an integer design unit off the integers — the format applies the 2×2 in design
/// units, before any scale to points, so the fractional part is the glyph's own geometry and not a
/// rounding.
/// </remarks>
internal sealed class GlyphPoints
{
    /// <summary>Each point's x in design units, x right.</summary>
    internal List<double> Xs { get; } = [];

    /// <summary>Each point's y in design units, <b>y up</b> — the <c>glyf</c> frame's own sense.</summary>
    internal List<double> Ys { get; } = [];

    /// <summary>Whether each point lies on the outline, as against being a quadratic control point.</summary>
    internal List<bool> OnCurve { get; } = [];

    /// <summary>The index of each contour's last point, in the order the records list them.</summary>
    internal List<int> Ends { get; } = [];

    /// <summary>How many points have been accumulated.</summary>
    internal int Count => Xs.Count;

    /// <summary>Appends one point at the origin, to be filled by the coordinate passes.</summary>
    /// <param name="onCurve">Whether it lies on the outline.</param>
    internal void Add(bool onCurve)
    {
        Xs.Add(0.0);
        Ys.Add(0.0);
        OnCurve.Add(onCurve);
    }

    /// <summary>
    /// Applies a 2×2 to every point from <paramref name="first"/> on: <c>x' = a·x + c·y</c>,
    /// <c>y' = b·x + d·y</c>.
    /// </summary>
    /// <param name="first">The first point to transform.</param>
    /// <param name="a">The 2×2's <c>xscale</c>.</param>
    /// <param name="b">Its <c>scale01</c>.</param>
    /// <param name="c">Its <c>scale10</c>.</param>
    /// <param name="d">Its <c>yscale</c>.</param>
    internal void Transform(int first, double a, double b, double c, double d)
    {
        for (int point = first; point < Count; point++)
        {
            double x = Xs[point];
            double y = Ys[point];
            Xs[point] = (a * x) + (c * y);
            Ys[point] = (b * x) + (d * y);
        }
    }

    /// <summary>Moves every point from <paramref name="first"/> on.</summary>
    /// <param name="first">The first point to move.</param>
    /// <param name="dx">How far along x, in design units.</param>
    /// <param name="dy">How far along y, in design units, y up.</param>
    internal void Translate(int first, double dx, double dy)
    {
        for (int point = first; point < Count; point++)
        {
            Xs[point] += dx;
            Ys[point] += dy;
        }
    }
}
