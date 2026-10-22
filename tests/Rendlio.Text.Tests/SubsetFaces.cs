using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Text.Tests;

/// <summary>
/// The synthetic faces FS-06 §11's suites subset, and the throwaway reader they check the result
/// with.
/// </summary>
/// <remarks>
/// <para>
/// Three of §11's claims cannot be reached with the eight vendored faces. None of them carries a
/// format 12 <c>cmap</c> subtable, so §11.2's "plus 12 if any retained mapping &gt;U+FFFF" has
/// nothing to fire on; none is CFF-flavoured, so §11.2's CFF clause is unreachable; and none has a
/// <c>name</c> table with a record outside ids 0–14 under one platform, so the retention rule's
/// discrimination is weak. Synthetic faces reach all three.
/// </para>
/// <para>
/// The reader below is deliberately a second implementation rather than a call into
/// <c>SfntFont</c>: an oracle taken from the code under test proves only that the code agrees with
/// itself. It is the same stance <see cref="CarlitoTables"/> takes for FS-06 §6's numbers.
/// </para>
/// </remarks>
internal static class SubsetFaces
{
    /// <summary>The em square every synthetic face here declares.</summary>
    internal const ushort UnitsPerEm = 1000;

    /// <summary>
    /// Glyph 3 of <see cref="TrueType"/>: a simple outline, mapped from U+0041.
    /// </summary>
    internal const ushort SimpleGid = 3;

    /// <summary>
    /// Glyph 4 of <see cref="TrueType"/>: a composite drawn out of glyphs 1 and 2, neither of which
    /// any <c>cmap</c> maps. Mapped from U+0042.
    /// </summary>
    internal const ushort CompositeGid = 4;

    /// <summary>Glyph 1 of <see cref="TrueType"/>: a component of <see cref="CompositeGid"/> only.</summary>
    internal const ushort FirstComponentGid = 1;

    /// <summary>Glyph 2 of <see cref="TrueType"/>: the other component of <see cref="CompositeGid"/>.</summary>
    internal const ushort SecondComponentGid = 2;

    /// <summary>Glyph 5 of <see cref="TrueType"/>: a simple outline nothing retains, mapped from U+0043.</summary>
    internal const ushort UnusedGid = 5;

    /// <summary>How many glyphs <see cref="TrueType"/> declares.</summary>
    internal const ushort GlyphCount = 6;

    /// <summary>The code point <see cref="SimpleGid"/> is mapped from.</summary>
    internal const int SimpleCodePoint = 'A';

    /// <summary>The code point <see cref="CompositeGid"/> is mapped from.</summary>
    internal const int CompositeCodePoint = 'B';

    /// <summary>The code point <see cref="UnusedGid"/> is mapped from.</summary>
    internal const int UnusedCodePoint = 'C';

    /// <summary>The <c>name</c> ID 1 string every synthetic face declares.</summary>
    internal const string Family = "Rendlio Subset Fixture";

    /// <summary>The <c>name</c> ID 2 string.</summary>
    internal const string Subfamily = "Regular";

    /// <summary>The <c>name</c> ID 6 string.</summary>
    internal const string PostScriptName = "RendlioSubsetFixture-Regular";

    /// <summary>The <c>name</c> ID 0 string — a record FS-06 §11.2 does not retain.</summary>
    internal const string Copyright = "Copyright, which §11.2 drops";

    /// <summary>The <c>name</c> ID 4 string — the other record FS-06 §11.2 does not retain.</summary>
    internal const string FullName = "Rendlio Subset Fixture Regular";

    /// <summary>
    /// A complete TrueType-flavoured face with six glyphs, one of them composite over two the
    /// <c>cmap</c> never mentions.
    /// </summary>
    /// <remarks>
    /// Glyph 0 carries an outline, so an emptied gid 0 would be visible; glyph 1 and 2 are the
    /// composite's components and are mapped from nothing, which is what makes FS-06 §11.3's closure
    /// falsifiable — a subset that skipped it would drop them and still look structurally correct.
    /// Every outline is a different length, so the rebuilt <c>loca</c> cannot be right by accident.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] TrueType()
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
            SyntheticSfnt.SimpleGlyph(100),                                     // 0 — .notdef
            SyntheticSfnt.SimpleGlyph(200),                                     // 1 — component
            SyntheticSfnt.SimpleGlyph(300),                                     // 2 — component
            SyntheticSfnt.SimpleGlyph(400),                                     // 3 — simple, mapped
            SyntheticSfnt.CompositeGlyph(FirstComponentGid, SecondComponentGid), // 4 — composite
            SyntheticSfnt.SimpleGlyph(500));                                    // 5 — unused

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", BmpCmap()),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// The same face with a format 12 <c>cmap</c> subtable that maps a supplementary code point onto
    /// <see cref="SimpleGid"/> — FS-06 §11.2's "plus 12 if any retained mapping &gt;U+FFFF".
    /// </summary>
    /// <remarks>
    /// Only a format 12 subtable, and no format 4 beside it, so that <c>SfntCharacterMap</c>'s own
    /// preference rule has one eligible subtable and the mapping this face is about cannot be read
    /// out of a BMP table instead.
    /// </remarks>
    /// <param name="supplementaryCodePoint">The code point above U+FFFF to map.</param>
    /// <returns>The font file.</returns>
    internal static byte[] TrueTypeAboveBmp(int supplementaryCodePoint)
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
            SyntheticSfnt.SimpleGlyph(100),
            SyntheticSfnt.SimpleGlyph(200),
            SyntheticSfnt.SimpleGlyph(300),
            SyntheticSfnt.SimpleGlyph(400),
            SyntheticSfnt.CompositeGlyph(FirstComponentGid, SecondComponentGid),
            SyntheticSfnt.SimpleGlyph(500));

        byte[] cmap = SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsFullEncoding,
            SyntheticSfnt.SegmentedCoverageSubtable(
                (SimpleCodePoint, SimpleCodePoint, SimpleGid),
                (supplementaryCodePoint, supplementaryCodePoint, SimpleGid))));

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", cmap),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// The same face with its three mapped code points pointing at glyphs in a scrambled order, so
    /// that two <b>adjacent</b> code points map to glyphs whose ids are not adjacent.
    /// </summary>
    /// <remarks>
    /// This is the only shape that reaches format 4's <c>glyphIdArray</c>. The writer describes a run
    /// of consecutive code points with an <c>idDelta</c> whenever one delta covers the whole run, and
    /// falls back to a glyph-array slot when no delta does — and every other face here, vendored or
    /// synthetic, is arithmetic over each of its runs. An unexercised branch in a binary writer is
    /// exactly where a silently corrupt table hides, so the discriminating case is built on purpose:
    /// U+0041 maps to glyph 5 and U+0042 to glyph 3.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] TrueTypeShuffled()
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
            SyntheticSfnt.SimpleGlyph(100),
            SyntheticSfnt.SimpleGlyph(200),
            SyntheticSfnt.SimpleGlyph(300),
            SyntheticSfnt.SimpleGlyph(400),
            SyntheticSfnt.CompositeGlyph(FirstComponentGid, SecondComponentGid),
            SyntheticSfnt.SimpleGlyph(500));

        byte[] cmap = SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsBmpEncoding,
            SyntheticSfnt.SegmentedSubtable(
                (SimpleCodePoint, SimpleCodePoint, UnusedGid),
                (CompositeCodePoint, CompositeCodePoint, SimpleGid),
                (UnusedCodePoint, UnusedCodePoint, CompositeGid))));

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", cmap),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// A CFF-flavoured face: an <c>'OTTO'</c> file with a <c>CFF&#160;</c> table and no
    /// <c>glyf</c>/<c>loca</c> pair.
    /// </summary>
    /// <remarks>
    /// The <c>CFF&#160;</c> bytes are opaque and are not a real CharStrings INDEX. That is exactly
    /// what the M1 stance under test claims of them: FS-06 §11.2's CFF clause is honoured by
    /// carrying the table over unmodified, so nothing in this project parses it and a synthetic
    /// payload is a faithful stand-in. What the assertions can then check is that the bytes arrive
    /// unchanged and that the wrapper around them is a well-formed sfnt.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] Cff() =>
        SyntheticSfnt.Assemble(
            SyntheticSfnt.OpenTypeCffVersion,
            ("CFF ", CffPayload),
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", BmpCmap()),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()));

    /// <summary>The opaque <c>CFF&#160;</c> payload, whose bytes the subset must reproduce exactly.</summary>
    internal static byte[] CffPayload { get; } =
        [.. Enumerable.Range(0, 64).Select(static value => (byte)(value * 3 % 251))];

    /// <summary>
    /// The <c>name</c> table every synthetic face declares: the three ids FS-06 §11.2 retains, and
    /// two it does not, interleaved so that dropping a contiguous tail would not pass.
    /// </summary>
    /// <returns>The table bytes.</returns>
    internal static byte[] Name() =>
        SyntheticSfnt.NameTable(
            (SyntheticSfnt.WindowsPlatform, 1, 1033, 0, SyntheticSfnt.Utf16(Copyright)),
            (SyntheticSfnt.WindowsPlatform, 1, 1033, 1, SyntheticSfnt.Utf16(Family)),
            (SyntheticSfnt.WindowsPlatform, 1, 1033, 2, SyntheticSfnt.Utf16(Subfamily)),
            (SyntheticSfnt.WindowsPlatform, 1, 1033, 4, SyntheticSfnt.Utf16(FullName)),
            (SyntheticSfnt.WindowsPlatform, 1, 1033, 6, SyntheticSfnt.Utf16(PostScriptName)));

    /// <summary>A BMP format 4 <c>cmap</c> mapping three of the six glyphs.</summary>
    /// <returns>The table bytes.</returns>
    private static byte[] BmpCmap() =>
        SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsBmpEncoding,
            SyntheticSfnt.SegmentedSubtable(
                (SimpleCodePoint, SimpleCodePoint, SimpleGid),
                (CompositeCodePoint, CompositeCodePoint, CompositeGid),
                (UnusedCodePoint, UnusedCodePoint, UnusedGid))));

    /// <summary>
    /// The four-character tags a font file's directory declares, in directory order.
    /// </summary>
    /// <param name="font">The font file.</param>
    /// <returns>The tags.</returns>
    internal static IReadOnlyList<string> Tags(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tags = new List<string>(count);
        for (int index = 0; index < count; index++)
        {
            tags.Add(Encoding.ASCII.GetString(font, 12 + (index * 16), 4));
        }

        return tags;
    }

    /// <summary>One table's bytes, located through the directory.</summary>
    /// <param name="font">The font file.</param>
    /// <param name="tag">The four-character tag.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Table(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int index = 0; index < count; index++)
        {
            int record = 12 + (index * 16);
            if (Encoding.ASCII.GetString(font, record, 4) != tag)
            {
                continue;
            }

            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            return font[offset..(offset + length)];
        }

        throw new InvalidOperationException($"The font declares no '{tag}' table.");
    }

    /// <summary>
    /// The declared checksum of one table, out of the directory record — so an assertion can compare
    /// it against a sum this file computes.
    /// </summary>
    /// <param name="font">The font file.</param>
    /// <param name="tag">The four-character tag.</param>
    /// <returns>The declared checksum.</returns>
    internal static uint DeclaredChecksum(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int index = 0; index < count; index++)
        {
            int record = 12 + (index * 16);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 4));
            }
        }

        throw new InvalidOperationException($"The font declares no '{tag}' table.");
    }

    /// <summary>
    /// The format's own checksum: big-endian 32-bit words summed with wraparound, tail zero-padded.
    /// </summary>
    /// <param name="bytes">The bytes to sum.</param>
    /// <returns>The checksum.</returns>
    internal static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint sum = 0;
        Span<byte> word = stackalloc byte[4];
        for (int index = 0; index < bytes.Length; index += 4)
        {
            word.Clear();
            bytes[index..Math.Min(index + 4, bytes.Length)].CopyTo(word);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(word));
        }

        return sum;
    }

    /// <summary>
    /// The <c>loca</c> index of a font, decoded in whichever width its own <c>head</c> declares.
    /// </summary>
    /// <remarks>
    /// Both widths, because the source faces here are short-format and the subsets FS-06 §11.3
    /// writes are always long — so a reader fixed to one of them would only be able to look at half
    /// of what these assertions compare. Which width a <em>subset</em> has is its own claim and is
    /// pinned by <c>The_subsets_loca_is_long_format_and_head_says_so</c>, off <c>head</c> rather
    /// than off this reader's guess.
    /// </remarks>
    /// <param name="font">The font file.</param>
    /// <returns>One offset per glyph plus the end offset.</returns>
    internal static IReadOnlyList<uint> Loca(byte[] font)
    {
        bool longFormat = BinaryPrimitives.ReadInt16BigEndian(Table(font, "head").AsSpan(50)) == 1;
        byte[] loca = Table(font, "loca");
        int width = longFormat ? 4 : 2;

        var offsets = new List<uint>(loca.Length / width);
        for (int index = 0; index + width <= loca.Length; index += width)
        {
            offsets.Add(longFormat
                ? BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(index))
                : (uint)BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(index)) * 2u);
        }

        return offsets;
    }

    /// <summary>One glyph's outline record out of a subset, through its own <c>loca</c>.</summary>
    /// <param name="font">The subset font file.</param>
    /// <param name="glyphId">The glyph id.</param>
    /// <returns>The record's bytes; empty when the entry is empty.</returns>
    internal static byte[] Outline(byte[] font, int glyphId)
    {
        IReadOnlyList<uint> offsets = Loca(font);
        byte[] glyf = Table(font, "glyf");
        return glyf[(int)offsets[glyphId]..(int)offsets[glyphId + 1]];
    }

    /// <summary>
    /// Asserts that a subset kept one glyph's outline: the source's bytes at the same id, followed
    /// by the writer's four-byte alignment padding and nothing else.
    /// </summary>
    /// <remarks>
    /// The padding is named rather than trimmed away. FS-06 §11.3 rebuilds <c>glyf</c>, so the entry
    /// is not required to be the source's length — and it is not, for any glyph whose record is not
    /// already a multiple of four. What has to hold is that the bytes a rasterizer reads are the
    /// source's: the glyph parser derives its own extent from <c>numberOfContours</c>, so the zeros
    /// after them are never looked at, and an assertion that quietly trimmed them could not tell
    /// zeros from a truncated record.
    /// </remarks>
    /// <param name="subset">The subset font file.</param>
    /// <param name="source">The face it was subsetted from.</param>
    /// <param name="glyphId">The glyph id.</param>
    /// <param name="because">Why this glyph is expected to survive.</param>
    internal static void ShouldRetainOutline(byte[] subset, byte[] source, ushort glyphId, string because)
    {
        byte[] original = Outline(source, glyphId);
        byte[] retained = Outline(subset, glyphId);

        retained.Length.ShouldBe((original.Length + 3) & ~3, $"glyph {glyphId}: {because}");
        retained[..original.Length].ShouldBe(original, $"glyph {glyphId}: {because}");
        retained[original.Length..].ShouldAllBe(static value => value == 0);
    }

    /// <summary>
    /// Every <c>(nameID, string)</c> pair a font's <c>name</c> table declares, in record order.
    /// </summary>
    /// <param name="font">The font file.</param>
    /// <returns>The pairs.</returns>
    internal static IReadOnlyList<(int NameId, string Text)> Names(byte[] font)
    {
        byte[] name = Table(font, "name");
        int count = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(2));
        int storage = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(4));

        var records = new List<(int NameId, string Text)>(count);
        for (int index = 0; index < count; index++)
        {
            int record = 6 + (index * 12);
            int nameId = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(record + 6));
            int length = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(record + 8));
            int offset = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(record + 10));
            records.Add((
                nameId,
                Encoding.BigEndianUnicode.GetString(name, storage + offset, length)));
        }

        return records;
    }

    /// <summary>
    /// Every <c>(code point, glyph id)</c> a font's <c>cmap</c> declares, read out of its format 4
    /// and format 12 subtables independently of this project's own reader.
    /// </summary>
    /// <remarks>
    /// Both subtables are read, and the result is keyed by <c>(format, code point)</c>, so an
    /// assertion can say what each of them maps rather than what the union does. Delta mode and
    /// glyph-array mode are both decoded, because <c>SfntSubsetWriter</c> chooses between them and a
    /// reader that only understood one would pass on half the output.
    /// </remarks>
    /// <param name="font">The font file.</param>
    /// <returns>The mappings, by subtable format.</returns>
    internal static IReadOnlyDictionary<int, IReadOnlyDictionary<int, ushort>> Cmap(byte[] font)
    {
        byte[] cmap = Table(font, "cmap");
        int recordCount = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(2));
        var byFormat = new Dictionary<int, IReadOnlyDictionary<int, ushort>>();

        for (int index = 0; index < recordCount; index++)
        {
            int record = 4 + (index * 8);
            int subtable = (int)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(record + 4));
            int format = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(subtable));
            byFormat[format] = format switch
            {
                4 => ReadFormat4(cmap, subtable),
                12 => ReadFormat12(cmap, subtable),
                _ => throw new InvalidOperationException($"Unexpected cmap subtable format {format}."),
            };
        }

        return byFormat;
    }

    private static Dictionary<int, ushort> ReadFormat4(byte[] cmap, int subtable)
    {
        int segmentCount = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(subtable + 6)) / 2;
        int ends = subtable + 14;
        int starts = ends + (segmentCount * 2) + 2;
        int deltas = starts + (segmentCount * 2);
        int rangeOffsets = deltas + (segmentCount * 2);

        var mappings = new Dictionary<int, ushort>();
        for (int segment = 0; segment < segmentCount; segment++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(ends + (segment * 2)));
            int start = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(starts + (segment * 2)));
            short delta = BinaryPrimitives.ReadInt16BigEndian(cmap.AsSpan(deltas + (segment * 2)));
            int rangeOffset = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(rangeOffsets + (segment * 2)));

            for (int codePoint = start; codePoint <= end; codePoint++)
            {
                ushort glyphId;
                if (rangeOffset == 0)
                {
                    glyphId = (ushort)(codePoint + delta);
                }
                else
                {
                    int slot = rangeOffsets + (segment * 2) + rangeOffset + ((codePoint - start) * 2);
                    ushort stored = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(slot));
                    glyphId = stored == 0 ? (ushort)0 : (ushort)(stored + delta);
                }

                if (glyphId != 0)
                {
                    mappings[codePoint] = glyphId;
                }
            }
        }

        return mappings;
    }

    private static Dictionary<int, ushort> ReadFormat12(byte[] cmap, int subtable)
    {
        int groupCount = (int)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(subtable + 12));
        var mappings = new Dictionary<int, ushort>();
        for (int index = 0; index < groupCount; index++)
        {
            int group = subtable + 16 + (index * 12);
            uint first = BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(group));
            uint last = BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(group + 4));
            uint startGlyph = BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(group + 8));
            for (uint codePoint = first; codePoint <= last; codePoint++)
            {
                mappings[(int)codePoint] = (ushort)(startGlyph + (codePoint - first));
            }
        }

        return mappings;
    }
}
