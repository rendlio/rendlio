namespace Rendlio.Text.Tests;

/// <summary>
/// The two readers FS-06 §1's matching rests on: <see cref="SfntNames"/> over the <c>name</c> table,
/// and <see cref="SfntFaceFlags"/> over <c>OS/2</c> and <c>head</c>.
/// </summary>
/// <remarks>
/// Written faces rather than the bundled ones, for the reason <see cref="SyntheticSfnt"/> exists:
/// all twenty-six vendored faces carry a full Windows <c>name</c> table and an <c>OS/2</c> table, so the
/// branches that read a Macintosh record, decline an encoding, or fall back to <c>head.macStyle</c>
/// are unreachable from them.
/// </remarks>
public sealed class SfntNamesTests
{
    [Fact]
    public void Ids_16_and_1_are_read_and_kept_apart()
    {
        SfntNames names = Read(
            TextFixtures.WindowsName(1, "Legacy Family"),
            TextFixtures.WindowsName(2, "Regular"),
            TextFixtures.WindowsName(16, "Typographic Family"));

        names.TypographicFamilies.ShouldBe(["Typographic Family"]);
        names.Families.ShouldBe(["Legacy Family"]);
    }

    [Fact]
    public void Every_readable_record_of_an_id_is_kept_in_declaration_order()
    {
        // A font may carry the same id once per platform, encoding and language, and FS-06 §1
        // states no rule for choosing among them (FS-06 OPEN-8) — so all of them are candidates.
        SfntNames names = Read(
            TextFixtures.WindowsName(1, "First Name"),
            TextFixtures.MacintoshName(1, "Second Name"),
            TextFixtures.WindowsName(1, "Third Name"));

        names.Families.ShouldBe(["First Name", "Second Name", "Third Name"]);
    }

    [Fact]
    public void Windows_lists_a_font_by_its_Windows_records_and_by_any_other_only_without_them()
    {
        // Candara Light: "Candara Light" for Windows, "Candara" for a Macintosh.
        SfntNames light = Read(
            TextFixtures.MacintoshName(1, "Family"),
            TextFixtures.WindowsName(1, "Family Light"),
            TextFixtures.WindowsName(16, "Family"));

        light.Families.ShouldBe(["Family", "Family Light"]);
        light.WindowsFamilies.ShouldBe(["Family Light"]);

        Read(TextFixtures.MacintoshName(1, "Family")).WindowsFamilies.ShouldBe(["Family"]);
        Read(TextFixtures.MacintoshName(1, "Family"), TextFixtures.WindowsName(1, " "))
            .WindowsFamilies.ShouldContain("Family");
    }

    [Fact]
    public void A_repeated_spelling_is_kept_once()
    {
        SfntNames names = Read(
            TextFixtures.WindowsName(1, "One Name"),
            TextFixtures.MacintoshName(1, "One Name"));

        names.Families.ShouldBe(["One Name"]);
    }

    [Fact]
    public void Two_spellings_that_differ_only_in_case_are_two_names()
    {
        // The deduplication is ordinal: FS-06 §1's case-folding belongs to the comparison, not to
        // the set of names the font declares.
        SfntNames names = Read(
            TextFixtures.WindowsName(1, "One Name"),
            TextFixtures.WindowsName(1, "ONE NAME"));

        names.Families.ShouldBe(["One Name", "ONE NAME"]);
    }

    [Fact]
    public void A_Macintosh_record_above_ASCII_is_declined()
    {
        // Mac OS Roman above U+007F is a code page this reader carries no table for, and reading it
        // as Latin-1 would map the byte to the wrong character.
        byte[] font = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            (SyntheticSfnt.MacintoshPlatform, 0, 0, 1, [(byte)'A', 0xE9, (byte)'B']),
            TextFixtures.WindowsName(1, "Readable")));

        SfntNames.Read(SfntFont.Read(font)).Families.ShouldBe(["Readable"]);
    }

    [Fact]
    public void A_record_of_an_encoding_this_reader_has_no_table_for_is_declined()
    {
        const int CustomPlatform = 4;

        byte[] font = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            (CustomPlatform, 0, 0, 1, [(byte)'X']),
            TextFixtures.WindowsName(1, "Readable")));

        SfntNames.Read(SfntFont.Read(font)).Families.ShouldBe(["Readable"]);
    }

    [Fact]
    public void An_odd_length_UTF_16_record_is_declined()
    {
        byte[] font = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            (3, 1, 0x0409, 1, [0x00, (byte)'A', 0x00]),
            TextFixtures.WindowsName(16, "Readable")));

        var names = SfntNames.Read(SfntFont.Read(font));
        names.Families.ShouldBeEmpty();
        names.TypographicFamilies.ShouldBe(["Readable"]);
    }

    [Fact]
    public void An_empty_record_is_declined()
    {
        byte[] font = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            (3, 1, 0x0409, 1, []),
            TextFixtures.WindowsName(16, "Readable")));

        SfntNames.Read(SfntFont.Read(font)).Families.ShouldBeEmpty();
    }

    [Fact]
    public void A_font_with_no_name_table_is_refused()
    {
        // Refused rather than treated as nameless: a face nobody can identify can never be
        // resolved, and FS-06 §1 step 1 turns the refusal into W5007 and skips the file — which is
        // what tells a user why the font they supplied went unused.
        byte[] font = SyntheticSfnt.Font(
            1000,
            2,
            [500, 500],
            SyntheticSfnt.Cmap((3, 1, SyntheticSfnt.SegmentedSubtable(('0', '9', 1)))));

        Should.Throw<FormatException>(() => SfntNames.Read(SfntFont.Read(font)));
    }

    [Fact]
    public void A_string_declared_past_the_end_of_the_table_is_refused()
    {
        byte[] font = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            TextFixtures.WindowsName(1, "Readable")));

        // The record's length field, at offset 8 of the first NameRecord.
        int record = SyntheticSfnt.TableOffset(font, "name") + SyntheticSfnt.NameHeaderLength;
        byte[] broken = SyntheticSfnt.PatchUInt16(font, record + 8, 0xFFFF);

        Should.Throw<FormatException>(() => SfntNames.Read(SfntFont.Read(broken)));
    }

    private static SfntNames Read(params (int Platform, int Encoding, int Language, int NameId, byte[] Text)[] records) =>
        SfntNames.Read(SfntFont.Read(TextFixtures.FaceNamed(SyntheticSfnt.NameTable(records))));
}

/// <summary>
/// <see cref="SfntFaceFlags"/> — FS-06 §1's style bits and its fsType gate, read off the bytes.
/// </summary>
public sealed class SfntFaceFlagsTests
{
    private const int FsSelectionItalic = 0x0001;

    private const int FsSelectionBold = 0x0020;

    private const int FsSelectionRegular = 0x0040;

    private const int MacStyleBold = 0x0001;

    private const int MacStyleItalic = 0x0002;

    [Theory]
    [InlineData(FsSelectionRegular, false, false)]
    [InlineData(FsSelectionBold, true, false)]
    [InlineData(FsSelectionItalic, false, true)]
    [InlineData(FsSelectionBold | FsSelectionItalic, true, true)]
    public void Style_comes_from_fsSelection_when_the_font_has_an_OS_2_table(
        int fsSelection,
        bool bold,
        bool italic)
    {
        SfntFaceFlags flags = Read(TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "Styled")),
            fsSelection: fsSelection));

        flags.Bold.ShouldBe(bold);
        flags.Italic.ShouldBe(italic);
    }

    [Fact]
    public void fsSelection_wins_over_a_macStyle_that_disagrees()
    {
        // FS-06 §1 writes the two sources as "OS/2.fsSelection/head.macStyle" and does not say what
        // to do when they disagree (FS-06 OPEN-9). This reader takes fsSelection whenever the font
        // carries an OS/2 table long enough to hold it, so the answer never depends on which table
        // was looked at first.
        SfntFaceFlags flags = Read(TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "Styled")),
            fsSelection: FsSelectionBold,
            macStyle: MacStyleItalic));

        flags.Bold.ShouldBeTrue();
        flags.Italic.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(MacStyleBold, true, false)]
    [InlineData(MacStyleItalic, false, true)]
    [InlineData(MacStyleBold | MacStyleItalic, true, true)]
    public void Style_falls_back_to_macStyle_when_the_font_has_no_OS_2_table(
        int macStyle,
        bool bold,
        bool italic)
    {
        SfntFaceFlags flags = Read(WithoutOs2(macStyle));

        flags.Bold.ShouldBe(bold);
        flags.Italic.ShouldBe(italic);
    }

    [Fact]
    public void A_font_with_no_OS_2_table_declares_no_embedding_restriction()
    {
        // The gate names a bit, and an absent table does not set it.
        Read(WithoutOs2(0)).EmbeddingRestricted.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0x0000, false)]
    [InlineData(0x0002, true)]
    [InlineData(0x0004, false)]
    [InlineData(0x0006, true)]
    [InlineData(0x0008, false)]
    [InlineData(0x000A, false)]
    public void The_fsType_gate_is_the_restricted_bit_with_no_editable_bit(int fsType, bool restricted)
    {
        SfntFaceFlags flags = Read(TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "Gated")),
            fsType));

        flags.EmbeddingRestricted.ShouldBe(restricted);
    }

    private static SfntFaceFlags Read(byte[] font) => SfntFaceFlags.Read(SfntFont.Read(font));

    /// <summary>A face with no <c>OS/2</c> table at all — an older TrueType shape.</summary>
    private static byte[] WithoutOs2(int macStyle) =>
        SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("cmap", SyntheticSfnt.Cmap((3, 1, SyntheticSfnt.SegmentedSubtable(('0', '9', 1))))),
            ("head", SyntheticSfnt.Head(1000, macStyle)),
            ("hhea", SyntheticSfnt.Hhea(2)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 500)),
            ("maxp", SyntheticSfnt.Maxp(2)),
            ("name", SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "No OS Two"))));
}
