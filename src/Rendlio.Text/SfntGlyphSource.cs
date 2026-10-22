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
/// Outlines are handed back as windows onto the caller's bytes and are never parsed beyond the
/// component list. A composite's component glyph ids are stored in the outline itself, so copying
/// the record verbatim is exactly what makes FS-06 §11.3's "original gids survive" hold: every
/// reference in it still names the glyph it named in the source font.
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
    /// a simple glyph and contributes nothing. The component records are walked for their glyph ids
    /// alone, but every field has to be measured to find the next one, which is what the flag
    /// arithmetic below is for.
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
        if (outline.Length < GlyphHeaderLength
            || BinaryPrimitives.ReadInt16BigEndian(outline) >= 0)
        {
            return;
        }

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
            into.Add(BinaryPrimitives.ReadUInt16BigEndian(outline[(cursor + 2)..]));
            cursor += 4;

            cursor += (flags & ArgsAreWords) != 0 ? 4 : 2;
            if ((flags & HaveTwoByTwo) != 0)
            {
                cursor += 8;
            }
            else if ((flags & HaveXAndYScale) != 0)
            {
                cursor += 4;
            }
            else if ((flags & HaveScale) != 0)
            {
                cursor += 2;
            }

            if ((flags & MoreComponents) == 0)
            {
                return;
            }
        }
    }
}
