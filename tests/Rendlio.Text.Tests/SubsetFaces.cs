using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Text.Tests;

/// <summary>
/// The synthetic faces FS-06 §11's suites subset, and the throwaway reader they check the result
/// with.
/// </summary>
/// <remarks>
/// <para>
/// Three of §11's claims cannot be reached with the twenty-six vendored faces. None of them carries a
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

    /// <summary>Bytes of a <c>glyf</c> record before its first contour or component.</summary>
    private const int GlyphHeaderLength = 10;

    /// <summary><c>ARG_1_AND_2_ARE_WORDS</c>.</summary>
    private const int ArgsAreWords = 0x0001;

    /// <summary><c>WE_HAVE_A_SCALE</c>.</summary>
    private const int HaveScale = 0x0008;

    /// <summary><c>MORE_COMPONENTS</c>.</summary>
    private const int MoreComponents = 0x0020;

    /// <summary><c>WE_HAVE_AN_X_AND_Y_SCALE</c>.</summary>
    private const int HaveXAndYScale = 0x0040;

    /// <summary><c>WE_HAVE_A_TWO_BY_TWO</c>.</summary>
    private const int HaveTwoByTwo = 0x0080;

    /// <summary><c>WE_HAVE_INSTRUCTIONS</c> — a program follows the last component record.</summary>
    private const int WeHaveInstructions = 0x0100;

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
    internal static byte[] TrueType() => TrueTypeWithCmap(BmpCmap());

    /// <summary><see cref="TrueType"/> with another <c>cmap</c>, and with more tables when asked.</summary>
    /// <param name="cmap">The <c>cmap</c> table.</param>
    /// <param name="others">Tables <see cref="TrueType"/> does not have; their tags sort before <c>OS/2</c>.</param>
    /// <returns>The font file.</returns>
    internal static byte[] TrueTypeWithCmap(byte[] cmap, params (string Tag, byte[] Bytes)[] others)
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
            [
                .. others,
                ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
                ("cmap", cmap),
                ("glyf", glyf),
                ("head", SyntheticSfnt.Head(UnitsPerEm)),
                ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
                ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
                ("loca", loca),
                ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
                ("name", Name()),
                ("post", SyntheticSfnt.Post()),
            ]);
    }

    /// <summary>
    /// A <c>GSUB</c> table that puts one glyph in the place of another, in every script (<c>ccmp</c>).
    /// </summary>
    /// <param name="from">The glyph a character has.</param>
    /// <param name="to">The glyph it gets.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Substitution(ushort from, ushort to)
    {
        ushort[] words =
        [
            1, 0, 10, 30, 44,                      // version, and where the three lists are
            1, 0x4446, 0x4C54, 8, 4, 0,            // ScriptList: DFLT
            0, 0xFFFF, 1, 0,                       // its language system: feature 0
            1, 0x6363, 0x6D70, 8, 0, 1, 0,         // FeatureList: ccmp, lookup 0
            1, 4, 1, 0, 1, 8,                      // LookupList: one single substitution
            2, 8, 1, to,                           // format 2
            1, 1, from,                            // its coverage
        ];
        byte[] table = new byte[words.Length * sizeof(ushort)];
        for (int index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(index * sizeof(ushort)), words[index]);
        }

        return table;
    }

    /// <summary>
    /// <see cref="TrueType"/> with a trailing-advance run: <c>hhea.numberOfHMetrics</c> is 2 against
    /// six glyphs, so glyphs 2 upwards repeat glyph 1's advance.
    /// </summary>
    /// <remarks>
    /// The shape six of FS-06 §2's twenty-six bundled faces have — <c>SfntFontTests.WithTrailingAdvanceRun</c>
    /// is the census, and none of the six ends on a glyph a shaped run reaches, so this written face
    /// is still the only one whose trailing advances a test can name — and the one a flat reading of
    /// <c>hmtx</c> gets wrong, since past the count the
    /// table holds left side bearings and this face's are zero. Everything else is
    /// <see cref="TrueType"/>'s, so an assertion that differs between the two faces is about the run
    /// and nothing else.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] TrueTypeWithTrailingAdvanceRun()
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
            ("hhea", SyntheticSfnt.Hhea(horizontalMetricCount: 2)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// The hinting program <see cref="TrueTypeHinted"/> puts on every simple glyph.
    /// </summary>
    /// <remarks>
    /// Opaque and never interpreted — six bytes that are recognisably not outline data, so a strip
    /// that removed the wrong span leaves them somewhere a search can find. Six rather than four so
    /// that the record's length changes by a non-multiple of the writer's four-byte alignment.
    /// </remarks>
    internal static byte[] SimpleProgram { get; } = [0xB0, 0x00, 0x2C, 0x01, 0x18, 0x2D];

    /// <summary>The hinting program <see cref="TrueTypeHinted"/> puts on its composite glyph.</summary>
    /// <remarks>
    /// A different length from <see cref="SimpleProgram"/>, so a strip that confused the two record
    /// shapes cannot pass by removing the right number of bytes from the wrong one.
    /// </remarks>
    internal static byte[] CompositeProgram { get; } = [0xB1, 0x01, 0x00, 0x2B];

    /// <summary>
    /// The <c>cvt&#160;</c>, <c>fpgm</c> and <c>prep</c> payload <see cref="TrueTypeHinted"/>
    /// declares — the three tables FS-06 §11.2 does not retain, and the ones a glyph program is
    /// written against.
    /// </summary>
    internal static byte[] HintingTable { get; } = [0x2B, 0x2C, 0x2D, 0x2E];

    /// <summary>
    /// <see cref="TrueType"/> with hinting: every glyph carries a program, and the face declares the
    /// <c>cvt&#160;</c>, <c>fpgm</c> and <c>prep</c> tables those programs are written against.
    /// </summary>
    /// <remarks>
    /// The face FS-06 §11.2's instruction rule is falsifiable on. None of the twenty-six vendored faces
    /// can play this part alone: Carlito is hinted, but its programs are real ones whose bytes a
    /// test cannot name, so an assertion on it can say "shorter" and not "exactly this record
    /// without exactly that program". Here both are chosen bytes, so the subset's records are
    /// predictable to the byte — and the two hinting flavours are both present, a simple glyph's
    /// <c>instructionLength</c> and a composite's <c>WE_HAVE_INSTRUCTIONS</c>, which are removed by
    /// different code.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] TrueTypeHinted()
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
            SyntheticSfnt.SimpleGlyph(100, SimpleProgram),                  // 0 — .notdef
            SyntheticSfnt.SimpleGlyph(200, SimpleProgram),                  // 1 — component
            SyntheticSfnt.SimpleGlyph(300, SimpleProgram),                  // 2 — component
            SyntheticSfnt.SimpleGlyph(400, SimpleProgram),                  // 3 — simple, mapped
            SyntheticSfnt.CompositeGlyph(                                   // 4 — composite
                CompositeProgram,
                FirstComponentGid,
                SecondComponentGid),
            SyntheticSfnt.SimpleGlyph(500, SimpleProgram));                 // 5 — unused

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", BmpCmap()),
            ("cvt ", HintingTable),
            ("fpgm", HintingTable),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", Name()),
            ("post", SyntheticSfnt.Post()),
            ("prep", HintingTable));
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
    /// How many bytes of hinting program one <c>glyf</c> record carries.
    /// </summary>
    /// <remarks>
    /// Read out of the record's own fields, so an assertion can say that a source glyph really had
    /// a program before claiming the subset dropped it — without which "the subset has no
    /// instructions" passes on a face that never had any.
    /// </remarks>
    /// <param name="record">The outline record.</param>
    /// <returns>The program's length in bytes; 0 for an unhinted or empty record.</returns>
    internal static int InstructionBytes(byte[] record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Length < GlyphHeaderLength)
        {
            return 0;
        }

        short contours = BinaryPrimitives.ReadInt16BigEndian(record);
        if (contours >= 0)
        {
            return BinaryPrimitives.ReadUInt16BigEndian(
                record.AsSpan(GlyphHeaderLength + (contours * sizeof(ushort))));
        }

        (int end, bool hinted) = WalkComponents(record);
        return hinted ? BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(end)) : 0;
    }

    /// <summary>
    /// The record FS-06 §11.2 keeps for a glyph: this one, with its hinting program removed.
    /// </summary>
    /// <remarks>
    /// A second implementation of the clause, written from the format's record layout rather than
    /// called out of <c>SfntGlyphSource</c> — the stance this whole file takes. It is the expected
    /// value of every retained outline, so if the two ever disagree about where a program starts or
    /// ends, the assertion says so instead of both being wrong together.
    /// </remarks>
    /// <param name="record">The source's outline record.</param>
    /// <returns>The record without its program; the same bytes when it had none.</returns>
    internal static byte[] WithoutInstructions(byte[] record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Length < GlyphHeaderLength)
        {
            return record;
        }

        short contours = BinaryPrimitives.ReadInt16BigEndian(record);
        if (contours < 0)
        {
            (int end, bool hinted) = WalkComponents(record);
            if (!hinted)
            {
                return record;
            }

            byte[] composite = record[..end];
            for (int cursor = GlyphHeaderLength; cursor < end;)
            {
                int flags = BinaryPrimitives.ReadUInt16BigEndian(composite.AsSpan(cursor));
                BinaryPrimitives.WriteUInt16BigEndian(
                    composite.AsSpan(cursor),
                    (ushort)(flags & ~WeHaveInstructions));
                cursor += ComponentLength(flags);
            }

            return composite;
        }

        int lengthOffset = GlyphHeaderLength + (contours * sizeof(ushort));
        int instructions = BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(lengthOffset));
        if (instructions == 0)
        {
            return record;
        }

        int programStart = lengthOffset + sizeof(ushort);
        byte[] simple = [.. record[..programStart], .. record[(programStart + instructions)..]];
        BinaryPrimitives.WriteUInt16BigEndian(simple.AsSpan(lengthOffset), 0);
        return simple;
    }

    /// <summary>
    /// Asserts that a subset kept one glyph's outline: the source's bytes at the same id without
    /// their hinting program, followed by the writer's four-byte alignment padding and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The padding is named rather than trimmed away. FS-06 §11.3 rebuilds <c>glyf</c>, so the entry
    /// is not required to be the source's length — and it is not, for any glyph whose record is not
    /// already a multiple of four. What has to hold is that the bytes a rasterizer reads are the
    /// source's: the glyph parser derives its own extent from <c>numberOfContours</c>, so the zeros
    /// after them are never looked at, and an assertion that quietly trimmed them could not tell
    /// zeros from a truncated record.
    /// </para>
    /// <para>
    /// The one thing the entry is <em>not</em> is the source's program (§11.2). That is expected
    /// here through <see cref="WithoutInstructions"/> rather than tolerated, so a subset that kept a
    /// program still fails this assertion — and the contours, the components and the ids after it
    /// are held to the source byte for byte either way.
    /// </para>
    /// </remarks>
    /// <param name="subset">The subset font file.</param>
    /// <param name="source">The face it was subsetted from.</param>
    /// <param name="glyphId">The glyph id.</param>
    /// <param name="because">Why this glyph is expected to survive.</param>
    internal static void ShouldRetainOutline(byte[] subset, byte[] source, ushort glyphId, string because)
    {
        byte[] expected = WithoutInstructions(Outline(source, glyphId));
        byte[] retained = Outline(subset, glyphId);

        retained.Length.ShouldBe((expected.Length + 3) & ~3, $"glyph {glyphId}: {because}");
        retained[..expected.Length].ShouldBe(expected, $"glyph {glyphId}: {because}");
        retained[expected.Length..].ShouldAllBe(static value => value == 0);
    }

    /// <summary>
    /// Walks a composite record's component list: where it ends, and whether any component claims a
    /// hinting program follows.
    /// </summary>
    /// <param name="record">The composite record.</param>
    /// <returns>The offset one past the last component, and whether a program is claimed.</returns>
    private static (int End, bool Hinted) WalkComponents(byte[] record)
    {
        int cursor = GlyphHeaderLength;
        bool hinted = false;
        while (true)
        {
            int flags = BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(cursor));
            hinted |= (flags & WeHaveInstructions) != 0;
            cursor += ComponentLength(flags);

            if ((flags & MoreComponents) == 0)
            {
                return (cursor, hinted);
            }
        }
    }

    /// <summary>The bytes one component record occupies, from its flags to the next record.</summary>
    /// <param name="flags">The component's flags.</param>
    /// <returns>The record's length.</returns>
    private static int ComponentLength(int flags)
    {
        int length = 4 + ((flags & ArgsAreWords) != 0 ? 4 : 2);
        if ((flags & HaveTwoByTwo) != 0)
        {
            return length + 8;
        }

        if ((flags & HaveXAndYScale) != 0)
        {
            return length + 4;
        }

        return length + ((flags & HaveScale) != 0 ? 2 : 0);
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
