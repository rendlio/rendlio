namespace Rendlio.Text;

/// <summary>
/// The <c>gid(c)</c> of FS-06 §4's MDW formula: one <c>cmap</c> subtable, chosen once, and the
/// code-point lookup into it.
/// </summary>
/// <remarks>
/// <para>
/// Formats 4 (BMP segment mapping) and 12 (segmented coverage of the full repertoire) are the two
/// this reads, which between them cover every Unicode <c>cmap</c> a text font ships. The other
/// formats are deliberately not read: 0 and 6 are byte and single-range encodings that only
/// Macintosh subtables use, 2 is CJK high-byte mapping, 13 maps a whole range onto one glyph for
/// last-resort fonts, and 14 holds variation sequences rather than a base mapping. A font that
/// offers only those is handled by the unmapped rule below rather than by guessing at one of them.
/// </para>
/// <para>
/// <b>Unmapped code points resolve to glyph 0.</b> That is the format's own rule — a <c>cmap</c>
/// says which code points have glyphs, and glyph 0 is <c>.notdef</c>, which every font has — and
/// FS-06 §4's formula then applies to it literally: <c>hmtx.advance(0)</c> is a well-defined
/// advance, so <c>MeasureMaxDigitWidthPx</c> has an answer for a font that maps no digits. The same
/// rule covers a font whose <c>cmap</c> offers no format 4 or 12 Unicode subtable at all: every
/// code point is then unmapped, and none of the ten digits contributes anything but
/// <c>advance(0)</c>. FS-06 §6.4 is where a font's failure to cover text becomes visible to the
/// user — it re-resolves uncovered cluster ranges through the fallback chain — and duplicating that
/// judgement in a measurement primitive would put a second answer to it in the same assembly.
/// </para>
/// </remarks>
internal readonly struct SfntCharacterMap
{
    /// <summary>The highest Unicode scalar value, the range this lookup accepts.</summary>
    internal const int MaxCodePoint = 0x10_FFFF;

    /// <summary>Segment mapping to delta values — the BMP subtable every text font carries.</summary>
    private const int Format4 = 4;

    /// <summary>Segmented coverage — the full-repertoire subtable, needed above U+FFFF.</summary>
    private const int Format12 = 12;

    /// <summary>Bytes of <c>cmap</c> header before the first encoding record.</summary>
    private const int CmapHeaderLength = 4;

    /// <summary>Bytes in one encoding record: platform id, encoding id, subtable offset.</summary>
    private const int EncodingRecordLength = 8;

    private readonly SfntTable _cmap;
    private readonly int _subtable;
    private readonly int _format;
    private readonly ushort _glyphCount;

    private SfntCharacterMap(SfntTable cmap, int subtable, int format, ushort glyphCount)
    {
        _cmap = cmap;
        _subtable = subtable;
        _format = format;
        _glyphCount = glyphCount;
    }

    /// <summary>
    /// The format of the chosen subtable — 4 or 12 — or 0 when the font offers neither and every
    /// code point is therefore unmapped.
    /// </summary>
    internal int Format => _format;

    /// <summary>
    /// Chooses the subtable this font's code points will be looked up in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Fonts routinely ship several Unicode subtables describing the same mapping, so the choice has
    /// to be a rule rather than "the first one": FS-00 §3 R4 makes the output a function of the input
    /// bytes, and a font whose subtables are reordered by a re-vendoring is the same font. The rule,
    /// highest preference first:
    /// </para>
    /// <list type="number">
    /// <item>format 12 over format 4 — the wider repertoire, and identical below U+FFFF;</item>
    /// <item>platform 3 (Windows) over platform 0 (Unicode) — the subtable font tools maintain;</item>
    /// <item>the earlier encoding record.</item>
    /// </list>
    /// <para>
    /// Only Unicode encodings are eligible: platform 3 with encoding 1 (BMP) or 10 (full), and
    /// platform 0 with any encoding. Platform 3 encoding 0 is excluded by name — a Symbol subtable
    /// maps the U+F000 private-use block rather than Unicode, so reading digits out of it would
    /// return whatever glyph happens to sit at U+0030 — and so is platform 1 (Macintosh), whose
    /// subtables are byte encodings.
    /// </para>
    /// </remarks>
    /// <param name="font">The font to read.</param>
    /// <returns>The lookup, whose <see cref="Format"/> is 0 when no subtable is eligible.</returns>
    /// <exception cref="SfntFormatException">
    /// The font declares no <c>cmap</c> or no <c>maxp</c> table, or a <c>cmap</c> whose header or
    /// encoding records do not fit inside it.
    /// </exception>
    internal static SfntCharacterMap Read(SfntFont font)
    {
        SfntTable cmap = font.GetTable(SfntFont.CmapTag);
        ushort glyphCount = font.ReadGlyphCount();
        int recordCount = cmap.ReadUInt16(2);

        int bestSubtable = 0;
        int bestFormat = 0;
        int bestScore = 0;

        for (int index = 0; index < recordCount; index++)
        {
            int record = CmapHeaderLength + (index * EncodingRecordLength);
            int platform = cmap.ReadUInt16(record);
            int encoding = cmap.ReadUInt16(record + 2);
            uint offset = cmap.ReadUInt32(record + 4);

            if (!IsUnicodeEncoding(platform, encoding))
            {
                continue;
            }

            // No range check on the offset before using it: a Unicode encoding record pointing
            // outside its own cmap table is a malformed font, and the read below refuses it by the
            // same bounds check every other field goes through. Skipping it instead would turn a
            // corrupt subtable into a silently narrower repertoire. The cast is safe for the same
            // reason — a negative offset fails that check too.
            int subtable = (int)offset;
            int format = cmap.ReadUInt16(subtable);
            if (format is not (Format4 or Format12))
            {
                continue;
            }

            // Two ranks in one number: the format dominates, the platform breaks its ties, and a
            // later record never displaces an equal earlier one.
            int score = ((format == Format12 ? 2 : 1) * 2) + (platform == 3 ? 1 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                bestSubtable = subtable;
                bestFormat = format;
            }
        }

        if (bestFormat == Format4)
        {
            ValidateFormat4(cmap, bestSubtable);
        }
        else if (bestFormat == Format12)
        {
            ValidateFormat12(cmap, bestSubtable);
        }

        return new SfntCharacterMap(cmap, bestSubtable, bestFormat, glyphCount);
    }

    /// <summary>
    /// Resolves one code point to a glyph id.
    /// </summary>
    /// <param name="codePoint">A Unicode scalar value, 0 to <see cref="MaxCodePoint"/>.</param>
    /// <returns>
    /// The glyph id, or 0 (<c>.notdef</c>) when the code point is unmapped, or mapped to a glyph the font
    /// does not have (FS-06 §1).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a scalar value.</exception>
    /// <exception cref="SfntFormatException">The subtable is malformed, or names a glyph id above 65535.</exception>
    internal ushort GlyphId(int codePoint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(codePoint);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(codePoint, MaxCodePoint);

        ushort glyphId = _format switch
        {
            Format4 => LookUpFormat4(codePoint),
            Format12 => LookUpFormat12((uint)codePoint),
            _ => 0,
        };

        return glyphId < _glyphCount ? glyphId : (ushort)0;
    }

    /// <summary>
    /// Every code point of the chosen subtable that maps to one of <paramref name="glyphIds"/>, in
    /// ascending code-point order — FS-06 §11.4's "every retained gid's original code point(s)".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The chosen subtable, not the union of them.</b> A font routinely ships several Unicode
    /// subtables describing the same mapping, and <see cref="Read"/> already states which one this
    /// front reads and why (FS-06 §4's preference rule). Enumerating a different set here would put
    /// a second answer to <c>gid(c)</c> in one assembly: a code point this walk found in a subtable
    /// <see cref="GlyphId"/> does not read would reach the subset's <c>cmap</c> while the shaper
    /// never saw it.
    /// </para>
    /// <para>
    /// <b>The walk and the lookup agree by construction.</b> Both formats index by an ascending,
    /// non-overlapping range list, and <see cref="GlyphId"/> binary-searches for the <em>first</em>
    /// range that ends at or above the code point — so a malformed subtable whose ranges overlap
    /// resolves a shared code point to the earlier range. This walk clamps each range's start past
    /// the previous range's end, which reproduces that exactly, rather than reporting a mapping the
    /// lookup would never return. Strictly ascending range ends are required outright, because the
    /// binary search has no meaning without them and admitting them would leave the walk unbounded.
    /// </para>
    /// <para>
    /// A zero glyph id is skipped: in a <c>cmap</c> zero means "no glyph", which is the format's own
    /// rule and the one <see cref="GlyphId"/> applies. So gid 0 — retained by FS-06 §11.1 in every
    /// subset — contributes no code point unless the font deliberately maps one to it.
    /// </para>
    /// </remarks>
    /// <param name="glyphIds">The glyph ids to report mappings for.</param>
    /// <returns>Ascending <c>(code point, glyph id)</c> pairs; empty when no subtable is eligible.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="glyphIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The subtable's range ends do not ascend strictly, it is malformed, or it names a glyph id
    /// above 65535.
    /// </exception>
    internal IReadOnlyList<(int CodePoint, ushort GlyphId)> Mappings(IReadOnlySet<ushort> glyphIds)
    {
        ArgumentNullException.ThrowIfNull(glyphIds);

        List<(int CodePoint, ushort GlyphId)> mappings = [];
        if (glyphIds.Count == 0)
        {
            return mappings;
        }

        Walk((codePoint, glyph) =>
        {
            if (glyphIds.Contains(glyph))
            {
                mappings.Add((codePoint, glyph));
            }
        });

        return mappings;
    }

    /// <summary>
    /// Every code point that has a glyph, as pairs of a first and a last one, in ascending order: what
    /// <see cref="GlyphId"/> answers with a glyph for, small enough to keep for every font of a folder.
    /// </summary>
    /// <returns>The pairs, flat: first, last, first, last. Empty when no subtable is eligible.</returns>
    /// <exception cref="SfntFormatException">As for <see cref="Mappings"/>.</exception>
    internal int[] MappedRanges()
    {
        ushort glyphCount = _glyphCount;
        List<int> ranges = [];
        Walk((codePoint, glyph) =>
        {
            if (glyph >= glyphCount)
            {
                return;
            }

            if (ranges.Count > 0 && ranges[^1] == codePoint - 1)
            {
                ranges[^1] = codePoint;
            }
            else
            {
                ranges.Add(codePoint);
                ranges.Add(codePoint);
            }
        });

        return [.. ranges];
    }

    /// <summary>Visits every mapping of the chosen subtable to a glyph other than 0, in ascending order.</summary>
    private void Walk(Action<int, ushort> visit)
    {
        switch (_format)
        {
            case Format4:
                WalkFormat4(visit);
                break;
            case Format12:
                WalkFormat12(visit);
                break;
            default:
                break;
        }
    }

    private void WalkFormat4(Action<int, ushort> visit)
    {
        int segmentCount = _cmap.ReadUInt16(_subtable + 6) / 2;
        int endCodes = _subtable + 14;
        int startCodes = endCodes + (segmentCount * 2) + 2;
        int idDeltas = startCodes + (segmentCount * 2);
        int idRangeOffsets = idDeltas + (segmentCount * 2);

        int previousEnd = -1;
        for (int segment = 0; segment < segmentCount; segment++)
        {
            int end = _cmap.ReadUInt16(endCodes + (segment * 2));
            if (end <= previousEnd)
            {
                throw new SfntFormatException(
                    $"The format 4 cmap subtable's segment {segment} ends at U+{end:X4}, at or below "
                    + $"the U+{previousEnd:X4} of the segment before it; the ends must ascend.");
            }

            // The segment's own start is what the glyph-array index is measured from, so it is read
            // once and the clamp lives beside it rather than inside the arithmetic.
            int segmentStart = _cmap.ReadUInt16(startCodes + (segment * 2));
            int start = Math.Max(segmentStart, previousEnd + 1);
            previousEnd = end;

            short delta = _cmap.ReadInt16(idDeltas + (segment * 2));
            int rangeOffset = _cmap.ReadUInt16(idRangeOffsets + (segment * 2));

            for (int codePoint = start; codePoint <= end; codePoint++)
            {
                ushort glyph;
                if (rangeOffset == 0)
                {
                    glyph = (ushort)(codePoint + delta);
                }
                else
                {
                    int slot = idRangeOffsets + (segment * 2) + rangeOffset
                        + ((codePoint - segmentStart) * 2);
                    ushort stored = _cmap.ReadUInt16(slot);
                    glyph = stored == 0 ? (ushort)0 : (ushort)(stored + delta);
                }

                if (glyph != 0)
                {
                    visit(codePoint, glyph);
                }
            }
        }
    }

    private void WalkFormat12(Action<int, ushort> visit)
    {
        int groupCount = (int)_cmap.ReadUInt32(_subtable + 12);
        int groups = _subtable + 16;

        long previousLast = -1;
        for (int index = 0; index < groupCount; index++)
        {
            int group = groups + (index * 12);
            long first = _cmap.ReadUInt32(group);
            long last = _cmap.ReadUInt32(group + 4);
            uint startGlyph = _cmap.ReadUInt32(group + 8);

            if (last <= previousLast)
            {
                throw new SfntFormatException(
                    $"The format 12 cmap subtable's group {index} ends at U+{last:X4}, at or below "
                    + $"the U+{previousLast:X4} of the group before it; the ends must ascend.");
            }

            long groupFirst = first;
            first = Math.Max(first, previousLast + 1);
            previousLast = last;

            for (long codePoint = first; codePoint <= Math.Min(last, MaxCodePoint); codePoint++)
            {
                long glyph = startGlyph + (codePoint - groupFirst);
                if (glyph > ushort.MaxValue)
                {
                    throw new SfntFormatException(
                        $"The format 12 cmap subtable maps U+{codePoint:X4} to glyph {glyph}; a font "
                        + "has at most 65536 glyphs.");
                }

                if (glyph != 0)
                {
                    visit((int)codePoint, (ushort)glyph);
                }
            }
        }
    }

    private static bool IsUnicodeEncoding(int platform, int encoding) =>
        platform switch
        {
            0 => true,
            3 => encoding is 1 or 10,
            _ => false,
        };

    private ushort LookUpFormat4(int codePoint)
    {
        // Format 4 describes the BMP only. Above it, the code point is simply not in this subtable,
        // which is the unmapped case rather than a malformed one.
        if (codePoint > 0xFFFF)
        {
            return 0;
        }

        int segmentCount = _cmap.ReadUInt16(_subtable + 6) / 2;
        int endCodes = _subtable + 14;
        int startCodes = endCodes + (segmentCount * 2) + 2;
        int idDeltas = startCodes + (segmentCount * 2);
        int idRangeOffsets = idDeltas + (segmentCount * 2);

        // The segments are sorted ascending by endCode and the last one ends at 0xFFFF, so a binary
        // search for the first endCode at or above the code point lands on the only segment that
        // can contain it.
        int low = 0;
        int high = segmentCount - 1;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_cmap.ReadUInt16(endCodes + (middle * 2)) < codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (_cmap.ReadUInt16(endCodes + (low * 2)) < codePoint
            || _cmap.ReadUInt16(startCodes + (low * 2)) > codePoint)
        {
            return 0;
        }

        int start = _cmap.ReadUInt16(startCodes + (low * 2));
        short delta = _cmap.ReadInt16(idDeltas + (low * 2));
        int rangeOffset = _cmap.ReadUInt16(idRangeOffsets + (low * 2));

        if (rangeOffset == 0)
        {
            // The delta arithmetic is modulo 65536 by the format's own definition, which is why the
            // fonts that use it can wrap a segment past glyph 65535 and back.
            return (ushort)(codePoint + delta);
        }

        // idRangeOffset is a byte offset from its own slot in the idRangeOffset array — the one
        // place in the format where an offset is relative to where it was read from rather than to
        // the start of anything.
        int glyphSlot = idRangeOffsets + (low * 2) + rangeOffset + ((codePoint - start) * 2);
        ushort glyph = _cmap.ReadUInt16(glyphSlot);

        // A zero in the glyph array means unmapped, and must not have the delta added to it: the
        // format says so explicitly, and a font with a non-zero delta on such a segment would
        // otherwise map every hole in it to a real glyph.
        return glyph == 0 ? (ushort)0 : (ushort)(glyph + delta);
    }

    private ushort LookUpFormat12(uint codePoint)
    {
        int groupCount = (int)_cmap.ReadUInt32(_subtable + 12);
        int groups = _subtable + 16;

        int low = 0;
        int high = groupCount - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int group = groups + (middle * 12);
            uint first = _cmap.ReadUInt32(group);
            uint last = _cmap.ReadUInt32(group + 4);

            if (codePoint < first)
            {
                high = middle - 1;
            }
            else if (codePoint > last)
            {
                low = middle + 1;
            }
            else
            {
                uint glyph = _cmap.ReadUInt32(group + 8) + (codePoint - first);
                return glyph > ushort.MaxValue
                    ? throw new SfntFormatException(
                        $"The format 12 cmap subtable maps U+{codePoint:X4} to glyph {glyph}; a font "
                        + "has at most 65536 glyphs.")
                    : (ushort)glyph;
            }
        }

        return 0;
    }

    private static void ValidateFormat4(SfntTable cmap, int subtable)
    {
        int segmentCountTimesTwo = cmap.ReadUInt16(subtable + 6);
        if (segmentCountTimesTwo == 0 || (segmentCountTimesTwo % 2) != 0)
        {
            throw new SfntFormatException(
                $"The format 4 cmap subtable declares segCountX2 = {segmentCountTimesTwo}, which is "
                + "not a positive even number of bytes.");
        }

        // The four parallel arrays plus the header; the glyph array that may follow them is bounded
        // by the table itself when a segment reaches into it. Read the last byte of the last array
        // so that a subtable whose arrays run off the end of the cmap fails here, with its own
        // message, rather than part-way through a binary search.
        int idRangeOffsets = subtable + 16 + (3 * segmentCountTimesTwo);
        cmap.ReadUInt16(idRangeOffsets + segmentCountTimesTwo - 2);
    }

    private static void ValidateFormat12(SfntTable cmap, int subtable)
    {
        uint groupCount = cmap.ReadUInt32(subtable + 12);
        long end = (long)subtable + 16 + (groupCount * 12L);
        if (end > cmap.Length)
        {
            throw new SfntFormatException(
                $"The format 12 cmap subtable declares {groupCount} groups, which need {end} bytes "
                + $"of a {cmap.Length}-byte cmap table.");
        }
    }
}
