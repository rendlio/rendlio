using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-09 §5's third diagnose pass: FS-03 §5's print settings classified for one sheet with no
/// geometry and no page (RE-1458).
/// </summary>
/// <remarks>
/// The rows below are the three claims the pass makes and the one it must not: the
/// <c>pageSetup</c> / <c>printOptions</c> refusals a conversion raises are raised here too, §11.1's
/// tokenizer sees every string the sheet states, a string stated twice is read once, and a sheet
/// FS-03 §4.3 gives no page setup earns nothing at all.
/// </remarks>
public sealed class PrintSettingsInspectionTests
{
    [Fact]
    public void A_sheet_asking_for_headings_earns_the_pair_a_conversion_earns()
    {
        CompatibilityReport built = Classify(Print(options: new PrintOptions(null, null, null, Headings: true)));

        ReportWarning warning = built.Warnings(LayoutWarnings.HeadingsNotSupported).ShouldHaveSingleItem();
        warning.Location.ShouldBe(ReportLocation.ForSheet("Sheet1"));

        FeatureEntry entry = built.Feature(Features.F_LAY_Headings, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Sheet1")]);
    }

    /// <summary>
    /// FS-03 §5.5's other refusal, and the one the eight fixtures of RE-1458 shared with the
    /// headings flag: an attribute, read with no page.
    /// </summary>
    [Fact]
    public void A_sheet_asking_to_print_comments_earns_the_pair_a_conversion_earns()
    {
        CompatibilityReport built = Classify(Print(setup: PageSetupWith(cellComments: "asDisplayed")));

        built.Warnings(LayoutWarnings.CellCommentsNotSupported).ShouldHaveSingleItem();
        built.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported)
            .ShouldNotBeNull()
            .Count.ShouldBe(1);
    }

    /// <summary>
    /// §11.1 over the strings, which is where <c>&amp;Z</c> and <c>&amp;G</c> live — the two ids a
    /// conversion could reach and a diagnose could not.
    /// </summary>
    [Fact]
    public void The_header_and_footer_strings_are_tokenised()
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(oddHeader: "&Z", oddFooter: "&G")));

        built.Feature(Features.F_LAY_HfPath, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        built.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// Every one of the six, because a run that paginates nothing cannot ask which variant §11.3
    /// would have selected — the `first` pair is unreachable from a conversion of a one-page sheet
    /// that clears <c>@differentFirst</c>, and is still a string this file states.
    /// </summary>
    [Fact]
    public void Every_stated_variant_is_read_and_not_only_the_odd_pair()
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddHeader: "plain",
            evenHeader: "&Z",
            firstFooter: "&G")));

        built.Feature(Features.F_LAY_HfPath, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        built.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// The dedup FS-09 §5 states: §11.3 selects <em>one</em> string for a page, so a sheet whose odd
    /// and even headers are the same text states one header. Reading it twice would put a count in
    /// the report that no page could earn.
    /// </summary>
    [Fact]
    public void A_string_stated_twice_is_read_once()
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddHeader: "&G",
            evenHeader: "&G",
            firstHeader: "&G")));

        built.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// FS-03 §4.3, as <c>SheetPaginator</c> applies it: a chartsheet has no page setup resolved from
    /// either verb, so it earns nothing here — not the refusals, and not §5's own <c>rendered</c>
    /// entries either. FS-01 §4.9's unrendered-sheet pass is what the report owes it.
    /// </summary>
    [Theory]
    [InlineData(SheetKind.Chartsheet)]
    [InlineData(SheetKind.DialogSheet)]
    [InlineData(SheetKind.MacroSheet)]
    public void A_sheet_with_no_page_setup_earns_nothing(SheetKind kind)
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(
            Of(kind: kind) with { Print = Print(options: new PrintOptions(null, null, null, Headings: true)) },
            report);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.ShouldBeEmpty();
        built.Features.ShouldBeEmpty();
    }

    /// <summary>
    /// The control arm: a worksheet that asks for none of the three still records §5's own
    /// <c>rendered</c> entries, which is what a conversion records for it and what FS-09 §3 keeps in
    /// a diagnose report.
    /// </summary>
    [Fact]
    public void A_worksheet_that_asks_for_nothing_still_records_what_section_5_resolved()
    {
        CompatibilityReport built = Classify(print: null);

        built.Features.ShouldNotBeEmpty();
        built.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);
        built.Feature(Features.F_LAY_Margins, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = Of();
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() => PrintSettingsInspection.Classify(null!, report));
        Should.Throw<ArgumentNullException>(() => PrintSettingsInspection.Classify(sheet, null!));
    }

    private static CompatibilityReport Classify(PrintSettings? print)
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(Of() with { Print = print }, report);
        return LayoutReport.Seal(report);
    }

    private static PrintSettings Print(
        PageSetup? setup = null,
        PrintOptions? options = null,
        HeaderFooter? headerFooter = null) =>
        new(FitToPage: null, setup, options, PageMargins: null, headerFooter, RowBreaks: [], ColumnBreaks: []);

    private static PageSetup PageSetupWith(string? cellComments) => new(
        PaperSize: null,
        PaperWidth: null,
        PaperHeight: null,
        Orientation: null,
        Scale: null,
        FitToWidth: null,
        FitToHeight: null,
        FirstPageNumber: null,
        UseFirstPageNumber: null,
        PageOrder: null,
        Errors: null,
        BlackAndWhite: null,
        Draft: null,
        cellComments);

    private static HeaderFooter HeaderFooterWith(
        string? oddHeader = null,
        string? oddFooter = null,
        string? evenHeader = null,
        string? evenFooter = null,
        string? firstHeader = null,
        string? firstFooter = null) => new(
        DifferentFirst: null,
        DifferentOddEven: null,
        ScaleWithDoc: null,
        AlignWithMargins: null,
        oddHeader,
        oddFooter,
        evenHeader,
        evenFooter,
        firstHeader,
        firstFooter);
}
