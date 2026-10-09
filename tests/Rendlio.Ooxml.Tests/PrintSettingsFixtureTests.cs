using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/print-settings</c> — FS-01 §3's six print elements into
/// <see cref="PrintSettings"/> (§4.10), asserted against the committed bytes: every attribute FS-03
/// §5/§6.2/§11.1 consumes, carried verbatim; every attribute the file omits, null; and a sheet with
/// no print markup at all, carrying no <see cref="PrintSettings"/>.
/// </summary>
public sealed class PrintSettingsFixtureTests
{
    [Fact]
    public void The_page_setup_carries_every_attribute_FS_03_consumes()
    {
        // The whole record in one assertion, so an attribute read into the wrong slot cannot pass
        // by agreeing with a per-member expectation. @paperWidth/@paperHeight keep their unit
        // suffixes: FS-03 §5.1 parses ST_PositiveUniversalMeasure, and a carrier that converted
        // would put that table in two modules.
        Full().PageSetup.ShouldBe(new PageSetup(
            PaperSize: 9,
            PaperWidth: "210mm",
            PaperHeight: "297mm",
            Orientation: "landscape",
            Scale: 85,
            FitToWidth: 2,
            FitToHeight: 3,
            FirstPageNumber: 7,
            UseFirstPageNumber: true,
            PageOrder: "overThenDown",
            Errors: "dash",
            BlackAndWhite: true,
            Draft: true,
            CellComments: "asDisplayed"));
    }

    [Fact]
    public void The_print_options_carry_the_four_FS_03_consumes()
    {
        // @gridLinesSet is in the markup and is not on the record: FS-03 §5.5 makes it "legacy and
        // ignored", so there is nothing downstream that could read it.
        Full().PrintOptions.ShouldBe(new PrintOptions(
            HorizontalCentered: true,
            VerticalCentered: true,
            Gridlines: true,
            Headings: true));
    }

    [Fact]
    public void The_margins_are_the_raw_inches_the_file_states()
    {
        // FS-03 §5.4 owns "× 72 → pt" and the Normal preset for what is absent. Six distinct
        // values, so a swapped pair is visible.
        Full().PageMargins.ShouldBe(new PageMargins(0.25, 0.35, 0.45, 0.55, 0.15, 0.65));
    }

    [Fact]
    public void The_header_footer_carries_its_four_flags_and_all_six_strings()
    {
        // FS-03 §11.1's whole content model. The strings are untokenised — §11.1 owns the tokenizer
        // and §11.2's field codes expand per page — and the XML entity is decoded, so `&amp;L`
        // arrives as `&L`.
        Full().HeaderFooter.ShouldBe(new HeaderFooter(
            DifferentFirst: true,
            DifferentOddEven: true,
            ScaleWithDoc: false,
            AlignWithMargins: false,
            OddHeader: ParseFixtures.PrintSettingsOddHeader,
            OddFooter: ParseFixtures.PrintSettingsOddFooter,
            EvenHeader: ParseFixtures.PrintSettingsEvenHeader,
            EvenFooter: ParseFixtures.PrintSettingsEvenFooter,
            FirstHeader: ParseFixtures.PrintSettingsFirstHeader,
            FirstFooter: ParseFixtures.PrintSettingsFirstFooter));
    }

    [Fact]
    public void The_breaks_carry_the_cached_auto_break_as_well_as_the_manual_one()
    {
        PrintSettings print = Full();

        // FS-03 §6.2 honours only @man="1" and ignores @min/@max, which it can only do if the
        // carrier hands it both kinds and both spans. A carrier that filtered here would make that
        // rule unobservable and unimplementable.
        print.RowBreaks.ShouldBe([
            new PageBreak(Id: 10, Min: null, Max: 16383, Manual: true),
            new PageBreak(Id: 20, Min: 0, Max: 16383, Manual: null),
        ]);

        print.ColumnBreaks.ShouldBe([new PageBreak(Id: 3, Min: 0, Max: 1048575, Manual: true)]);
    }

    [Fact]
    public void The_fit_to_page_flag_arrives_from_sheetPr()
    {
        // §3 reads it from `sheetPr/pageSetUpPr`, two levels away from the print elements, and
        // §4.10 puts it on the carrier because FS-03 §5.3 step 1 branches on it.
        Full().FitToPage.ShouldBe(true);
    }

    [Fact]
    public void Every_attribute_the_sparse_sheet_omits_comes_back_null()
    {
        PrintSettings print = Print(ParseFixtures.PrintSettingsSparseSheet).ShouldNotBeNull();

        // §4.10 rule 2: FS-03's defaults are not all the schema's zero — @scale is 100,
        // @fitToWidth/@fitToHeight are 1, @scaleWithDoc and @alignWithMargins are *true* — so a
        // non-nullable member would hand FS-03 a fabricated value it could not tell from a stated
        // one. The elements are present; almost nothing on them is.
        print.PageSetup.ShouldBe(new PageSetup(
            null, null, null, null, null, null, null, null, null, null, null, null, null, null));
        print.PageMargins.ShouldBe(new PageMargins(0.7, null, null, null, null, null));
        print.HeaderFooter.ShouldBe(new HeaderFooter(
            DifferentFirst: null,
            DifferentOddEven: null,
            ScaleWithDoc: null,
            AlignWithMargins: null,

            // Present and empty is not absent: FS-03 §11.3 reads an empty string as "no
            // header/footer", which is a statement the file made.
            OddHeader: string.Empty,
            OddFooter: null,
            EvenHeader: null,
            EvenFooter: null,
            FirstHeader: null,
            FirstFooter: null));

        // An element the sheet does not carry at all stays null, and an empty `rowBreaks` gives the
        // same empty list an absent one would (§4.10's last paragraph).
        print.PrintOptions.ShouldBeNull();
        print.RowBreaks.ShouldBeEmpty();
        print.ColumnBreaks.ShouldBeEmpty();
    }

    [Fact]
    public void A_pageSetUpPr_without_the_attribute_is_false_and_not_null()
    {
        // The element's presence is the fact §3 records; the attribute's absence takes the schema
        // default. Null is reserved for "the sheet stated no pageSetUpPr", which is the Bare
        // sheet's answer below.
        Print(ParseFixtures.PrintSettingsSparseSheet).ShouldNotBeNull().FitToPage.ShouldBe(false);
    }

    [Fact]
    public void A_sheet_with_no_print_markup_carries_no_settings_at_all()
    {
        // §4.1 makes the member `PrintSettings?`, and this is what the question mark is for: an
        // empty carrier would tell FS-03 the sheet stated defaults it never stated.
        Print(ParseFixtures.PrintSettingsBareSheet).ShouldBeNull();
    }

    [Fact]
    public void The_attributes_FS_03_ignores_silently_produce_no_warning_and_no_occurrence()
    {
        WorksheetRunResult run = Run();

        // FS-03 §5's opening paragraph and §5.5's own row: the r:id to printerSettings*.bin,
        // @horizontalDpi, @verticalDpi, @copies, @usePrinterDefaults and @gridLinesSet have no PDF
        // semantics and are "ignored silently". The fixture states all six, so silence is
        // observable — a reader that reported them would show up here, and one that took the r:id
        // as a relationship to resolve would show up as a W1009.
        run.Warnings.ShouldBeEmpty();
        run.Status.ShouldBe(ReportStatus.Success);
        run.ExitCode.ShouldBe(0);

        // The only feature entries are the `rendered` ones the workbook, worksheet and value
        // readers record for a faithful parse; nothing about printing is a deviation.
        run.Features.Select(static entry => (entry.Id, entry.Status, entry.Count))
            .ShouldBe([
                (Features.F_PARSE_CellValues, FeatureStatus.Rendered, 1),
                (Features.F_PARSE_Workbook, FeatureStatus.Rendered, 1),
                (Features.F_PARSE_Worksheet, FeatureStatus.Rendered, 3),
            ]);
    }

    [Fact]
    public void Reading_the_fixture_twice_yields_the_same_carriers_and_the_same_report()
    {
        // FS-01 §7: a pure function of the input bytes.
        WorksheetRunResult first = Run();
        WorksheetRunResult second = Run();

        Describe(second).ShouldBe(Describe(first));
        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". Under de-DE a margin of
        // `0.25` read through the ambient culture becomes 25 inches, which is a page setup no
        // printer has; tr-TR's dotless-i changes how an attribute name compares under a
        // culture-sensitive Equals, and ar-SA can select Arabic-Indic digits.
        string invariant = Describe(Run());
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(Run()).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.PrintSettings));

    private static PrintSettings Full() => Print(ParseFixtures.PrintSettingsFullSheet).ShouldNotBeNull();

    private static PrintSettings? Print(string sheetName) =>
        Run().Contents
            .Select(static content => content.Sheet)
            .Single(sheet => string.Equals(sheet.Name, sheetName, StringComparison.Ordinal))
            .Print;

    /// <summary>
    /// Every carrier flattened to text. Used for the determinism and culture assertions, where the
    /// comparison has to reach inside the records' list members — a record's generated
    /// <c>Equals</c> compares an <c>IReadOnlyList</c> by reference — and where every number must be
    /// written through the invariant culture by hand, because a record's <c>ToString()</c> formats
    /// its <c>double</c> members through the ambient one.
    /// </summary>
    private static string Describe(WorksheetRunResult run)
    {
        var text = new System.Text.StringBuilder();
        foreach (Sheet sheet in run.Contents.Select(static content => content.Sheet))
        {
            text.Append(CultureInfo.InvariantCulture, $"sheet '{sheet.Name}' ");
            if (sheet.Print is not PrintSettings print)
            {
                text.Append("print=-\n");
                continue;
            }

            PageMargins? margins = print.PageMargins;
            text.Append(CultureInfo.InvariantCulture, $"fitToPage={print.FitToPage} ");
            text.Append(CultureInfo.InvariantCulture, $"setup={print.PageSetup} ");
            text.Append(CultureInfo.InvariantCulture, $"options={print.PrintOptions} ");
            text.Append(CultureInfo.InvariantCulture, $"margins={Number(margins?.Left)},{Number(margins?.Right)},");
            text.Append(CultureInfo.InvariantCulture, $"{Number(margins?.Top)},{Number(margins?.Bottom)},");
            text.Append(CultureInfo.InvariantCulture, $"{Number(margins?.Header)},{Number(margins?.Footer)} ");
            text.Append(CultureInfo.InvariantCulture, $"hf={print.HeaderFooter} ");
            foreach (PageBreak brk in print.RowBreaks)
            {
                text.Append(CultureInfo.InvariantCulture, $"rowBrk={brk} ");
            }

            foreach (PageBreak brk in print.ColumnBreaks)
            {
                text.Append(CultureInfo.InvariantCulture, $"colBrk={brk} ");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static string Number(double? value) =>
        value?.ToString("R", CultureInfo.InvariantCulture) ?? "-";
}
