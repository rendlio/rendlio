using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-09 §5's print-settings pass: FS-03 §5's print settings classified for one sheet with no
/// geometry and no page (RE-1458).
/// </summary>
/// <remarks>
/// The rows below are the claims the pass makes and the ones it must not: the <c>pageSetup</c> /
/// <c>printOptions</c> refusals a conversion raises are raised here too; §11.1's tokenizer sees every
/// string §11.3's two attributes make selectable, and no string they leave unselectable; each slot is
/// read once, whatever its text, as a conversion's per-slot cache reads it; and a sheet FS-03 §4.3
/// gives no page setup earns nothing at all.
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
    /// conversion could reach and a diagnose could not. This sheet has no picture for the second.
    /// </summary>
    [Fact]
    public void The_header_and_footer_strings_are_tokenised()
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(oddHeader: "&Z", oddFooter: "&G")));

        built.Feature(Features.F_LAY_HfPath, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        built.Feature(Features.F_LAY_HfPicture, FeatureStatus.Skipped).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>§11.5 as a conversion answers it: a picture that will be drawn, and one that cannot be.</summary>
    [Theory]
    [InlineData(PictureSource.Embedded, FeatureStatus.Rendered, 0)]
    [InlineData(PictureSource.Linked, FeatureStatus.Unsupported, 1)]
    public void The_picture_of_a_header_is_classified_as_a_conversion_classifies_it(PictureSource source, FeatureStatus status, int warnings)
    {
        const string Part = "xl/media/image1.png";
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(
            Of() with
            {
                Print = Print(headerFooter: HeaderFooterWith(oddHeader: "&G")),
                HeaderPictures = [new HeaderFooterPicture("CH", 60.0, 30.0, source, source == PictureSource.Embedded ? Part : null)],
            },
            PictureInspection.Create(PictureFramePainterTests.Media(Part)),
            report);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Features.Where(static entry => entry.Id == Features.F_LAY_HfPicture).ShouldHaveSingleItem().Status.ShouldBe(status);
        built.Warnings(LayoutWarnings.HeaderFooterPictureNotRendered).Count.ShouldBe(warnings);
    }

    /// <summary>
    /// §11.3's first attribute: the even pair is a string a page can select only under
    /// <c>@differentOddEven</c>. Without it no page of any length takes the even header, so a
    /// conversion never tokenises it and neither may this pass — reading it was a diagnose refusing
    /// a workbook a conversion renders.
    /// </summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(null, 0)]
    public void An_even_string_is_read_only_under_differentOddEven(bool? differentOddEven, int pictures)
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddHeader: "plain",
            evenHeader: "&G",
            differentOddEven: differentOddEven)));

        Count(built, Features.F_LAY_HfPicture).ShouldBe(pictures);
    }

    /// <summary>§11.3's second attribute: the first pair is reachable only under <c>@differentFirst</c>.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(null, 0)]
    public void A_first_string_is_read_only_under_differentFirst(bool? differentFirst, int paths)
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddFooter: "plain",
            firstFooter: "&Z",
            differentFirst: differentFirst)));

        Count(built, Features.F_LAY_HfPath).ShouldBe(paths);
    }

    /// <summary>
    /// The page residue FS-09 §5 states, from the side this pass can see: the odd pair serves every
    /// page <c>@differentFirst</c> does not take, and which pages those are goes by their place in the
    /// print — which a run that paginates nothing cannot ask. So the odd header is read, and the
    /// conversion of a workbook of one page, which takes the first header, does not read it.
    /// </summary>
    [Fact]
    public void The_odd_pair_is_read_under_differentFirst_whatever_the_page_count()
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddHeader: "&G",
            firstHeader: "plain",
            differentFirst: true)));

        Count(built, Features.F_LAY_HfPicture).ShouldBe(1);
    }

    /// <summary>
    /// One tokenisation per selectable slot and not per distinct text, because that is the
    /// conversion's own cache — <c>HeaderFooterSheetState</c> keys it on the slot — so a sheet whose
    /// pages select three slots holding the same <c>&amp;G</c> reports it three times from either
    /// verb. Only the slots the attributes make selectable count.
    /// </summary>
    [Theory]
    [InlineData(null, null, 1)]
    [InlineData(true, null, 2)]
    [InlineData(null, true, 2)]
    [InlineData(true, true, 3)]
    public void Each_selectable_slot_is_read_once_whatever_its_text(bool? differentOddEven, bool? differentFirst, int pictures)
    {
        CompatibilityReport built = Classify(Print(headerFooter: HeaderFooterWith(
            oddHeader: "&G",
            evenHeader: "&G",
            firstHeader: "&G",
            differentOddEven: differentOddEven,
            differentFirst: differentFirst)));

        Count(built, Features.F_LAY_HfPicture).ShouldBe(pictures);
    }

    /// <summary>
    /// FS-03 §4.3, as <c>SheetPaginator</c> applies it: a dialog or macro sheet has no page setup
    /// resolved from either verb, so it earns nothing here — not the refusals, and not §5's own
    /// <c>rendered</c> entries either. FS-01 §4.9's unrendered-sheet pass is what the report owes it.
    /// </summary>
    [Theory]
    [InlineData(SheetKind.DialogSheet)]
    [InlineData(SheetKind.MacroSheet)]
    public void A_sheet_with_no_page_setup_earns_nothing(SheetKind kind)
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(
            Of(kind: kind) with { Print = Print(options: new PrintOptions(null, null, null, Headings: true)) },
            NoPictures,
            report);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.ShouldBeEmpty();
        built.Features.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-03 §4.3 gives a chartsheet a page of its own, so both verbs resolve its setup: what
    /// <c>CT_CsPageSetup</c> states reaches the report exactly as a worksheet's would — a
    /// <c>@blackAndWhite</c> is §5.5's <c>W3018</c> — while what the schema does not give a chartsheet
    /// is not read even when a producer wrote it: no <c>printOptions</c>, so no headings band and no
    /// <c>W3007</c>, and no §5.3 scale, so no <c>F-LAY-scale</c>.
    /// </summary>
    [Fact]
    public void A_chartsheet_resolves_its_own_setup_and_reads_no_print_options()
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(
            Of(kind: SheetKind.Chartsheet, name: "Chart") with
            {
                Print = Print(
                    setup: PageSetupRun.EmptyPageSetup with { BlackAndWhite = true },
                    options: new PrintOptions(null, null, null, Headings: true)),
            },
            NoPictures,
            report);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.Select(static warning => warning.Code).ShouldBe([LayoutWarnings.PrintOptionIgnored]);
        built.Feature(Features.F_LAY_BwDraft, FeatureStatus.Approximated).ShouldNotBeNull();
        built.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).ShouldNotBeNull();
        built.Feature(Features.F_LAY_Margins, FeatureStatus.Rendered).ShouldNotBeNull();
        built.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Headings);
        built.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Scale);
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

        Should.Throw<ArgumentNullException>(() => PrintSettingsInspection.Classify(null!, NoPictures, report));
        Should.Throw<ArgumentNullException>(() => PrintSettingsInspection.Classify(sheet, null!, report));
        Should.Throw<ArgumentNullException>(() => PrintSettingsInspection.Classify(sheet, NoPictures, null!));
    }

    private static PictureInspection NoPictures => PictureInspection.Create(PictureFramePainterTests.Media());

    private static CompatibilityReport Classify(PrintSettings? print)
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintSettingsInspection.Classify(Of() with { Print = print }, NoPictures, report);
        return LayoutReport.Seal(report);
    }

    /// <summary>The occurrences of one id; 0 when the report carries none.</summary>
    private static int Count(CompatibilityReport report, string featureId) =>
        report.Features.Where(entry => entry.Id == featureId).Sum(static entry => entry.Count);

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
        string? firstFooter = null,
        bool? differentFirst = null,
        bool? differentOddEven = null) => new(
        differentFirst,
        differentOddEven,
        ScaleWithDoc: null,
        AlignWithMargins: null,
        oddHeader,
        oddFooter,
        evenHeader,
        evenFooter,
        firstHeader,
        firstFooter);
}
