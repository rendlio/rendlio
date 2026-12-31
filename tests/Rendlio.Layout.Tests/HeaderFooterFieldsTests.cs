using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="HeaderFooterFields"/> against FS-03 §11.2: every M1 code's expansion, the M4 code's
/// emptiness, the deterministic pins, and the injected date and time under a non-deterministic run.
/// </summary>
public sealed class HeaderFooterFieldsTests
{
    private static readonly HeaderFooterPage Page = new(Place: 2, LogicalNumber: 7, PhysicalTotal: 12, SheetName: "Budget");

    [Theory]
    [InlineData(0, "7")]
    [InlineData(1, "8")]
    [InlineData(-3, "4")]
    [InlineData(-10, "-3")]
    public void P_is_the_logical_page_number_plus_its_offset(int offset, string expected)
    {
        Expand(new HeaderFooterFieldToken(HeaderFooterField.PageNumber, offset)).ShouldBe(expected);
    }

    [Fact]
    public void A_capped_offset_clamps_the_sum_rather_than_wrapping_it()
    {
        Expand(new HeaderFooterFieldToken(HeaderFooterField.PageNumber, int.MaxValue)).ShouldBe("2147483647");
        Expand(new HeaderFooterFieldToken(HeaderFooterField.PageNumber, -int.MaxValue)).ShouldBe("-2147483640");
    }

    [Fact]
    public void N_is_the_physical_total_whatever_the_logical_numbering_did()
    {
        Expand(new HeaderFooterFieldToken(HeaderFooterField.PageCount)).ShouldBe("12");
    }

    [Fact]
    public void D_and_T_are_the_pinned_values_under_a_deterministic_run()
    {
        // §11.2: "under --deterministic: 2000-01-01, formatted per FS-02 short-date for the render
        // culture" and "deterministic: 00:00:00". The injected date is deliberately something else,
        // so the pin can be seen to win.
        HeaderFooterFields fields = Fields(new RenderOptions(
            deterministic: true,
            referenceDateTime: new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "input.xlsx"));

        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBe("1/1/2000");
        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Time), Page).ShouldBe("00:00:00");
        fields.Source.ShouldBe(HeaderFooterFields.DeterministicDateTime);
    }

    [Fact]
    public void D_and_T_are_the_injected_date_and_time_otherwise_and_never_a_clock()
    {
        // The value is the option's — FS-10's --reference-date as the host resolved it — rendered
        // through FS-02's short date (id 14, m/d/yyyy) and hh:mm:ss (OPEN-35).
        HeaderFooterFields fields = Fields(new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "input.xlsx"));

        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBe("8/19/2026");
        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Time), Page).ShouldBe("13:05:09");
    }

    [Fact]
    public void The_short_date_is_FS02s_built_in_14_and_the_time_code_spells_the_pin()
    {
        BuiltInFormatCodes.Pinned[HeaderFooterFields.ShortDateFormatId].ShouldBe("m/d/yyyy");
        HeaderFooterFields.TimeFormatCode.ShouldBe("hh:mm:ss");
    }

    [Fact]
    public void The_date_is_the_same_calendar_date_under_either_date_system()
    {
        // The serial differs by 1462 between the systems and the code is compiled under the same
        // system it was taken in, so the rendering cannot.
        var options = new RenderOptions(false, new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc), CultureSpec.EnUs, "x");

        new HeaderFooterFields(options, DateSystem.Date1900, Palette).Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page)
            .ShouldBe("8/19/2026");
        new HeaderFooterFields(options, DateSystem.Date1904, Palette).Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page)
            .ShouldBe("8/19/2026");
    }

    /// <summary>
    /// The first weeks of 1900 are where the calendar of a strict workbook has other numbers (FS-01 §4.4): the
    /// code is read in the one the number was taken in.
    /// </summary>
    [Fact]
    public void The_date_is_the_same_in_a_strict_workbook()
    {
        var options = new RenderOptions(false, new DateTime(1900, 1, 15, 8, 30, 0, DateTimeKind.Utc), CultureSpec.EnUs, "x");

        foreach (DateSystem system in (DateSystem[])[DateSystem.Date1900, DateSystem.Strict1900])
        {
            var fields = new HeaderFooterFields(options, system, Palette);
            fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBe("1/15/1900");
            fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Time), Page).ShouldBe("08:30:00");
        }
    }

    [Fact]
    public void A_date_before_the_date_systems_epoch_expands_to_nothing()
    {
        // OPEN-35: FS-01 §4.4's inverse has no serial for it, so FS-02 has nothing to render.
        var options = new RenderOptions(false, new DateTime(1899, 6, 1, 8, 0, 0, DateTimeKind.Utc), CultureSpec.EnUs, "x");
        HeaderFooterFields fields = Fields(options);

        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBeEmpty();
        fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Time), Page).ShouldBeEmpty();

        // And a 1902 date is before 1904's epoch and after 1900's.
        var early = new RenderOptions(false, new DateTime(1902, 3, 4, 0, 0, 0, DateTimeKind.Utc), CultureSpec.EnUs, "x");
        new HeaderFooterFields(early, DateSystem.Date1904, Palette).Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBeEmpty();
        new HeaderFooterFields(early, DateSystem.Date1900, Palette).Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), Page).ShouldBe("3/4/1902");
    }

    [Fact]
    public void F_is_the_options_file_name_and_empty_when_withheld()
    {
        // §11.2: "file name (FS-09 input.fileName; empty if withheld)".
        Expand(new HeaderFooterFieldToken(HeaderFooterField.FileName)).ShouldBe("input.xlsx");

        Fields(new RenderOptions(true, HeaderFooterFields.DeterministicDateTime, CultureSpec.EnUs, string.Empty))
            .Expand(new HeaderFooterFieldToken(HeaderFooterField.FileName), Page)
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_is_the_sheet_tab_name()
    {
        Expand(new HeaderFooterFieldToken(HeaderFooterField.SheetName)).ShouldBe("Budget");
    }

    [Fact]
    public void Z_expands_to_nothing_and_G_is_no_text()
    {
        // §11.2's M4 row; its report entry is the tokenizer's, made where the string was read. A &G is a
        // picture before a text is ever asked of it (HeaderFooterResolution).
        Expand(new HeaderFooterFieldToken(HeaderFooterField.Path)).ShouldBeEmpty();
        Should.Throw<ArgumentOutOfRangeException>(() => Expand(new HeaderFooterFieldToken(HeaderFooterField.Picture)));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        HeaderFooterFields fields = Fields(LayoutEngineRun.Options);

        Should.Throw<ArgumentNullException>(() => new HeaderFooterFields(null!, DateSystem.Date1900, Palette));
        Should.Throw<ArgumentNullException>(() => new HeaderFooterFields(LayoutEngineRun.Options, DateSystem.Date1900, null!));
        Should.Throw<ArgumentNullException>(() => fields.Expand(null!, Page));
        Should.Throw<ArgumentNullException>(() => fields.Expand(new HeaderFooterFieldToken(HeaderFooterField.Date), null!));
        Should.Throw<ArgumentOutOfRangeException>(() => fields.Expand(new HeaderFooterFieldToken((HeaderFooterField)42), Page));
    }

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    private static HeaderFooterFields Fields(RenderOptions options) => new(options, DateSystem.Date1900, Palette);

    private static string Expand(HeaderFooterFieldToken token) => Fields(LayoutEngineRun.Options).Expand(token, Page);
}
