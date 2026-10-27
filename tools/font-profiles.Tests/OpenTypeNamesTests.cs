using System.Buffers.Binary;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The <c>name</c>-table reader: what a lock's <c>family</c> column is derived from.
/// </summary>
/// <remarks>
/// The reason these are worth as much as the verifier's tests: a family read wrongly does not fail
/// anything. It writes a lock that looks right, verifies clean, and answers "does this profile
/// provide Arial?" with the wrong answer forever after.
/// </remarks>
public sealed class OpenTypeNamesTests
{
    /// <summary>
    /// The reason a read failed, or a sentence saying it did not. Assertions read this rather than
    /// <c>Error</c> directly so that a reader that unexpectedly SUCCEEDS fails with a message
    /// saying so, instead of with a null-reference somewhere inside the assertion library.
    /// </summary>
    private static string Reason(OpenTypeNames.Result result) =>
        result.Error ?? "(the file was read successfully: " + string.Join(", ", result.Families) + ")";

    [Fact]
    public void A_font_with_only_name_id_1_reports_that_family()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(SfntBuilder.Windows(1, "Calibri")));

        result.Ok.ShouldBeTrue(result.Error);
        result.Families.ShouldBe(["Calibri"]);
    }

    /// <summary>
    /// FS-06 §1: "OpenType <c>name</c> IDs 16 then 1". The two disagree exactly where it matters —
    /// ID 1 for a Semibold face is "Segoe UI Semibold" while ID 16 is "Segoe UI" — so preferring
    /// the wrong one splits one family into four in the lock.
    /// </summary>
    [Fact]
    public void Name_id_16_wins_over_name_id_1()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(
            SfntBuilder.Windows(1, "Segoe UI Semibold"),
            SfntBuilder.Windows(16, "Segoe UI")));

        result.Families.ShouldBe(["Segoe UI"]);
    }

    [Fact]
    public void A_windows_record_wins_over_a_macintosh_one_for_the_same_name_id()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(
            SfntBuilder.Macintosh(1, "Mac Name"),
            SfntBuilder.Windows(1, "Windows Name")));

        result.Families.ShouldBe(["Windows Name"]);
    }

    [Fact]
    public void A_macintosh_record_is_read_when_it_is_the_only_one()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(SfntBuilder.Macintosh(1, "Courier")));

        result.Families.ShouldBe(["Courier"]);
    }

    /// <summary>
    /// Macintosh Roman agrees with ASCII below 0x80 and diverges above it, and this reader has no
    /// Mac Roman table. Transliterating the bytes as Latin-1 would put a family in the lock that
    /// the engine can never match; saying so is the honest outcome.
    /// </summary>
    [Fact]
    public void A_non_ascii_macintosh_only_name_is_unreadable_rather_than_transliterated()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(SfntBuilder.Macintosh(1, "Fraktür")));

        result.Ok.ShouldBeFalse();
        Reason(result).ShouldContain("no readable family");
    }

    [Fact]
    public void A_collection_reports_every_member_family_in_order()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Collection(
            [SfntBuilder.Windows(16, "Noto Sans CJK JP")],
            [SfntBuilder.Windows(16, "Noto Sans CJK KR")],
            [SfntBuilder.Windows(16, "Noto Sans CJK SC")]));

        result.Families.ShouldBe(["Noto Sans CJK JP", "Noto Sans CJK KR", "Noto Sans CJK SC"]);
    }

    [Fact]
    public void A_collection_reports_a_repeated_family_once()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Collection(
            [SfntBuilder.Windows(16, "Repeated")],
            [SfntBuilder.Windows(16, "Repeated")]));

        result.Families.ShouldBe(["Repeated"]);
    }

    [Fact]
    public void A_font_with_no_name_table_is_named_as_such()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(
            SfntBuilder.Font([SfntBuilder.Windows(1, "Unused")], includeNameTable: false));

        result.Ok.ShouldBeFalse();
        result.Error.ShouldBe("the font has no 'name' table");
    }

    /// <summary>
    /// These files arrive from the internet and from a rig's font directory, so every malformed
    /// shape has to be a finding rather than an exception — the discipline FS-12 asks of the
    /// engine, applied where the same class of input lands first.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(11)]
    [InlineData(20)]
    [InlineData(29)]
    public void A_truncated_file_is_refused_rather_than_thrown_on(int length)
    {
        byte[] whole = SfntBuilder.Font(SfntBuilder.Windows(1, "Calibri"));

        OpenTypeNames.Result result = OpenTypeNames.Read(whole[..Math.Min(length, whole.Length)]);

        result.Ok.ShouldBeFalse();
        result.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_name_record_pointing_outside_its_table_is_dropped_not_read()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.FontWithRecordOutsideItsTable());

        result.Ok.ShouldBeFalse();
        Reason(result).ShouldContain("no readable family");
    }

    /// <summary>
    /// A <c>ttcf</c> header states its font count in four bytes, so a hostile file can claim four
    /// billion and ask the reader to allocate a list for them.
    /// </summary>
    [Fact]
    public void A_collection_claiming_an_absurd_font_count_is_refused()
    {
        byte[] file = SfntBuilder.Collection([SfntBuilder.Windows(1, "One")]);
        file[8] = 0xFF;
        file[9] = 0xFF;
        file[10] = 0xFF;
        file[11] = 0xFF;

        OpenTypeNames.Result result = OpenTypeNames.Read(file);

        result.Ok.ShouldBeFalse();
        Reason(result).ShouldContain("not a font collection");
    }

    /// <summary>
    /// A <c>ttcf</c> font offset is a <c>uint32</c>, and the values that hurt are not the obviously
    /// huge ones — they are the four just below <c>int.MaxValue</c>. Read into an <c>int</c> those
    /// stay positive, so a guard that adds the header length before comparing wraps negative and
    /// waves the read through. <c>0x7FFFFFF4</c> and <c>0x7FFFFFF8</c> are that shape, and they
    /// threw an <c>ArgumentOutOfRangeException</c> out of a class whose contract is that a hostile
    /// file is a finding rather than an exception.
    /// </summary>
    [Theory]
    [InlineData(0x7F000000u)]
    [InlineData(0x7FFFFFF4u)]
    [InlineData(0x7FFFFFF8u)]
    [InlineData(0x7FFFFFFFu)]
    [InlineData(0x80000000u)]
    [InlineData(0xFFFFFFFFu)]
    public void A_collection_whose_offsets_point_outside_the_file_is_refused(uint offset)
    {
        byte[] file = SfntBuilder.Collection([SfntBuilder.Windows(1, "One")]);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), offset);

        OpenTypeNames.Result result = OpenTypeNames.Read(file);

        result.Ok.ShouldBeFalse();
        result.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_family_name_is_trimmed()
    {
        OpenTypeNames.Result result = OpenTypeNames.Read(SfntBuilder.Font(SfntBuilder.Windows(16, "  Arial  ")));

        result.Families.ShouldBe(["Arial"]);
    }
}
