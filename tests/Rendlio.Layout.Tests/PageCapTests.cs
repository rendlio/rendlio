using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §5's page cap (<c>RENDLIO_MAX_PAGES</c>, W8113) through <see cref="LayoutEngine"/>, over
/// models built by hand: a workbook total, charged per print area before the area's pages exist,
/// and read from the record the engine was built over rather than from a constant.
/// </summary>
public sealed partial class PageCapTests
{
    /// <summary>A grid cap far above every shape below, and far below where its sum would overflow.</summary>
    private const long GridCapClear = 1_000_000_000L;

    /// <summary>
    /// The engine's inputs over one run's FS-06 stage. A method rather than a static: the stage's
    /// resolver and shaper report into the builder they were built over, and its <c>IrFontId</c>s are
    /// dense per conversion (FS-08 §3), so one shared across runs would number the second run's faces
    /// from where the first stopped — which the byte-identity assertions below would read as a
    /// difference the cap made.
    /// </summary>
    private static LayoutInputs Inputs(TextStage text) => new(
        Styles([Xf()]),
        GridFonts.Font(requested: "Calibri", used: "Carlito"),
        11.0,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        "0.0.0",
        new string('0', 64));

    /// <summary>A worksheet stating <c>defaultRowHeight="15"</c>, so every default row is exactly 15 pt.</summary>
    private static readonly SheetFormat FifteenPointRows = new(
        DefaultRowHeightPt: 15.0,
        CustomHeight: false,
        BaseColumnWidth: null,
        DefaultColumnWidthChars: null,
        ZeroHeight: false);

    [Fact]
    public void Two_sheets_each_inside_the_cap_are_refused_together_because_the_cap_is_a_workbook_total()
    {
        // Three pages and three pages against a cap of five. Either sheet alone converts; FS-03 §6.4
        // concatenates them into one document, and it is the document the row caps.
        WorkbookModel model = Model([], ThreePages("First", 0), ThreePages("Second", 1));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(5, text).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.PagesExceeded);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe("W8113: Pagination reached 6 pages; limit is 5 (RENDLIO_MAX_PAGES)");

        // The refusal fell between §6.3 and §6.4 of the second sheet: its rectangle was decided (§4's
        // occurrence is there for both sheets) and never paginated (§6's are there for the first
        // only), so nothing in the report claims pages that were never built.
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)!.Locations.ShouldBe(
        [
            ReportLocation.ForCell("First", "A1:A135"),
            ReportLocation.ForCell("Second", "A1:A135"),
        ]);
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("First", "A1:A135")]);
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForSheet("First")]);
    }

    [Fact]
    public void A_workbook_exactly_at_the_cap_converts_whole()
    {
        // "Exceeds" is strictly greater, as it is for every other FS-12 §5 row.
        WorkbookModel model = Model([], ThreePages("First", 0), ThreePages("Second", 1));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = Engine(6, text).Layout(model, LayoutEngineRun.Options, report);

        result.Ir.Pages.Count.ShouldBe(6);
        result.PageMaps.Select(static map => map.PageCount).ShouldBe([3, 3]);
    }

    [Fact]
    public void The_cap_decides_whether_the_run_finishes_and_never_what_it_emits()
    {
        // FS-12 §5's override is conversion-refusing, which is what lets it be tunable at all (§5's
        // ruling on the FS-02 rows): the same model under the smallest admitting cap and under the
        // published one is byte-identical IR.
        WorkbookModel model = Model([], ThreePages("First", 0), ThreePages("Second", 1));

        var cappedReport = new ReportBuilder(LayoutEngineRun.Messages);
        using var cappedText = TextStage.Create(cappedReport);
        var publishedReport = new ReportBuilder(LayoutEngineRun.Messages);
        using var publishedText = TextStage.Create(publishedReport);

        byte[] capped = IrJson.WriteUtf8(
            Engine(6, cappedText).Layout(model, LayoutEngineRun.Options, cappedReport).Ir);
        byte[] published = IrJson.WriteUtf8(
            new LayoutEngine(Inputs(publishedText)).Layout(model, LayoutEngineRun.Options, publishedReport).Ir);

        capped.ShouldBe(published);
    }

    [Fact]
    public void The_budget_is_one_per_Layout_call_and_not_one_per_engine()
    {
        // An engine is built once per conversion, but nothing stops a host calling Layout twice on
        // it; a budget held by the engine would charge the second workbook for the first.
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutEngine engine = Engine(4, text);
        WorkbookModel model = Model([], ThreePages("Only", 0));

        engine.Layout(model, LayoutEngineRun.Options, report).Ir.Pages.Count.ShouldBe(3);
        engine.Layout(model, LayoutEngineRun.Options, report).Ir.Pages.Count.ShouldBe(3);
    }

    [Fact]
    public void Sheets_outside_the_selection_spend_nothing()
    {
        // FS-10's default selection: a hidden sheet is not in the run at all, and a visible
        // chartsheet whose drawing holds no chart frame contributes zero pages (FS-03 §4.3,
        // OPEN-64). Neither reaches the budget — a hidden
        // sheet carrying T17's full-sheet print area is never paginated, so it cannot be refused
        // for it, and the visible sheet's three pages against a cap of three still convert.
        WorkbookModel model = Model(
            [FullSheetPrintArea(sheetIndex: 1)],
            ThreePages("Shown", 0),
            OneCell("Hidden", 1) with { Visibility = SheetVisibility.Hidden },
            Of(kind: SheetKind.Chartsheet, name: "Chart", index: 2));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = Engine(3, text).Layout(model, LayoutEngineRun.Options, report);

        result.Ir.Pages.Count.ShouldBe(3);
        result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "Shown", Printed: true, PageCount: 3),
            new SheetPageMap(2, "Chart", Printed: false, PageCount: 0),
        ]);
    }

    [Fact]
    public void A_full_sheet_explicit_print_area_is_refused_at_the_published_cap_before_a_page_exists()
    {
        // FS-12 §2 T17 over a hand-built model: one cell, and `_xlnm.Print_Area` over
        // $A$1:$XFC$1048575, which FS-03 §4.1 prints untrimmed. Under the published cap the
        // pagination reaches tens of millions of pages and none of them is built — the grid and the
        // two axis passes are linear in the area's extent, and what they would have multiplied to
        // is refused instead of allocated. The exact count is PageExplosionFixtureTests' to derive;
        // this pins the order of magnitude T17 states and the point at which the run stopped.
        WorkbookModel model = Model([FullSheetPrintArea(sheetIndex: 0)], OneCell("Sheet1", 0));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => new LayoutEngine(Inputs(text)).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldEndWith(string.Create(
            CultureInfo.InvariantCulture,
            $"; limit is {ResourceLimits.Defaults.MaxPages} (RENDLIO_MAX_PAGES)"));

        long reached = PagesReached(refusal.Message);
        reached.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxPages);
        reached.ShouldBeGreaterThanOrEqualTo(10_000_000L);

        // §4 decided the area — the whole sheet — and §6 never emitted for it.
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("Sheet1", "A1:XFC1048575")]);
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_cap_the_model_still_breaches_is_the_cap_the_message_names()
    {
        // The meter reads the record it is handed, not the defaults: the same full-sheet area under a
        // raised cap it still breaches quotes the raised value. Raised to a number the workbook is
        // still far past — raising it past the cross product would allocate the pages the cap exists
        // to refuse.
        WorkbookModel model = Model([FullSheetPrintArea(sheetIndex: 0)], OneCell("Sheet1", 0));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(1_000_000, text).Layout(model, LayoutEngineRun.Options, report));

        refusal.Message.ShouldEndWith("; limit is 1000000 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void A_print_area_union_on_one_sheet_is_charged_per_area_and_refused_on_the_area_that_breaches()
    {
        // FS-03 §4.1 paginates each rectangle of a `_xlnm.Print_Area` union separately, and §6.3
        // charges each one's strips × bands the moment it is cut — so the cap is met inside a sheet,
        // not only at a sheet boundary. Two three-page rectangles against a cap of five: the first is
        // paginated, the second is refused before a page of it exists, and the total W8113 quotes
        // includes the rectangle it refused.
        WorkbookModel model = Model([TwoColumnUnion(sheetIndex: 0)], OneCell("Sheet1", 0));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(5, text).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.PagesExceeded);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe("W8113: Pagination reached 6 pages; limit is 5 (RENDLIO_MAX_PAGES)");

        // §4 decided both rectangles — PrintRegions records the whole union before any of it is cut —
        // and §6 paginated the first only; the sheet's §6.4 page order, recorded after its last
        // area, was never reached. Nothing in the report claims the pages that were never built.
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Sheet1", "A1:A135"),
            ReportLocation.ForCell("Sheet1", "C1:C135"),
        ]);
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("Sheet1", "A1:A135")]);
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_print_area_union_exactly_at_the_cap_converts_whole()
    {
        // The control for the case above: the same two rectangles against a cap of six are six pages
        // on one sheet, so what the cap refused there was the sixth page and not the union.
        WorkbookModel model = Model([TwoColumnUnion(sheetIndex: 0)], OneCell("Sheet1", 0));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = Engine(6, text).Layout(model, LayoutEngineRun.Options, report);

        result.Ir.Pages.Count.ShouldBe(6);
        result.PageMaps.ShouldBe([new SheetPageMap(0, "Sheet1", Printed: true, PageCount: 6)]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_union_of_full_sheet_rectangles_is_refused_on_the_first_and_the_rest_cost_nothing(bool fit)
    {
        // FS-12 §5's invariant for T17, stated over a union: a breaching area allocates "nothing
        // beyond its grid and its two axis passes — linear in THE AREA'S extent, not in the
        // product". Restating $A$1:$XFC$1048575 K times is ~2.5 KB of defined-name text and nothing
        // caps the union's cardinality, so if the engine measured every rectangle before charging
        // any of them, K would multiply the memory behind a verdict that area 0 already settled.
        //
        // Both branches of FS-03 §5.3 are here because they reach the cap differently: a
        // fixed-scale sheet charges each area's exact strips × bands as it cuts them, while a
        // fit-mode sheet cannot know that count until §6.4 has summed every range, and charges
        // FitScale.PageFloor per area on the way instead. The observable is the same either way.
        Refusal one = Refused(k: 1, fit);
        Refusal sixteen = Refused(k: 16, fit);

        // Identical verdict: the message quotes what area 0 alone reached, so nothing the other
        // fifteen rectangles would have contributed was ever computed.
        sixteen.Message.ShouldBe(one.Message);
        PagesReached(one.Message).ShouldBeGreaterThan(5);

        // …and identical cost. Sixteen rectangles inside a factor of two of one is the assertion;
        // before the cap was charged during the measuring pass this was linear, ~50 MB per
        // rectangle, so the regression this pins reads as 16×.
        (sixteen.Allocated < 2 * one.Allocated).ShouldBeTrue(
            $"fit={fit}: K=1 allocated {one.Allocated} bytes, K=16 allocated {sixteen.Allocated}");
    }

    [Fact]
    public void A_fit_mode_sheet_with_no_printable_body_is_neither_refused_nor_crashed_by_its_own_floor()
    {
        // FS-03 OPEN-28's shape — margins wider and taller than the paper, which §5.4 floors to an
        // empty printable body rather than refusing — on a sheet where `zeroHeight` hides every row
        // the file does not state. §6.3 step 4's test is `extent > avail + EPS`, and `0 > 0.005` is
        // false however small the budget, so the ninety-eight hidden rows between the two stated
        // ones share a single band: the bands are [1,1], [2,99] and [100,100], three pages over a
        // hundred rows.
        //
        // This is the shape that catches a fit-mode page floor charged above the truth. Such a floor
        // makes SheetPaginator commit `pageCount − floor` as a negative number, which leaves
        // PageBudget.Commit as an ArgumentOutOfRangeException — a crash, not the ResourceLimitException
        // FS-12 §10's no-partial-output protocol owns — and, wherever the cap sits between the truth
        // and the floor, refuses a workbook the cap admits while W8113 quotes a page count the
        // document never had.
        WorkbookModel model = Model([ColumnPrintArea(sheetIndex: 0)], NoPrintableBody("Sheet1", 0));

        var roomyReport = new ReportBuilder(LayoutEngineRun.Messages);
        using var roomyText = TextStage.Create(roomyReport);
        LayoutResult roomy = Engine(1_000_000, roomyText)
            .Layout(model, LayoutEngineRun.Options, roomyReport);

        roomy.Ir.Pages.Count.ShouldBe(3);
        roomy.PageMaps.ShouldBe([new SheetPageMap(0, "Sheet1", Printed: true, PageCount: 3)]);

        // The cap set exactly at the truth still converts: nothing charged more than the document
        // has. A floor of one-strip-per-entry would have committed 100 rows × 1 column here, so
        // every cap from 3 to 99 refused a three-page workbook.
        var tightReport = new ReportBuilder(LayoutEngineRun.Messages);
        using var tightText = TextStage.Create(tightReport);
        LayoutResult tight = Engine(3, tightText)
            .Layout(model, LayoutEngineRun.Options, tightReport);

        tight.Ir.Pages.Count.ShouldBe(3);
    }

    /// <summary>
    /// FS-03 OPEN-28's discovery-task shape in fit mode: A4 with 5″ side and 6″ end margins, so §5.4
    /// floors both printable extents to zero, and every row <c>zeroHeight</c>.
    /// </summary>
    private static Sheet NoPrintableBody(string name, int index) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("A100", "x"))], name: name, index: index) with
        {
            Format = FifteenPointRows with { ZeroHeight = true },
            Print = new PrintSettings(
                FitToPage: true,
                new PageSetup(
                    PaperSize: 9,
                    PaperWidth: null,
                    PaperHeight: null,
                    Orientation: null,
                    Scale: null,
                    FitToWidth: 1,
                    FitToHeight: 1,
                    FirstPageNumber: null,
                    UseFirstPageNumber: null,
                    PageOrder: null,
                    Errors: null,
                    BlackAndWhite: null,
                    Draft: null,
                    CellComments: null),
                PrintOptions: null,
                new PageMargins(5.0, 5.0, 6.0, 6.0, 0.3, 0.3),
                HeaderFooter: null,
                RowBreaks: [],
                ColumnBreaks: []),
        };

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over <c>$A$1:$A$100</c>.</summary>
    private static DefinedName ColumnPrintArea(int sheetIndex) => new(
        DefinedName.PrintArea,
        sheetIndex,
        "Sheet1!$A$1:$A$100",
        [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "A100"))]);

    /// <summary>What one refused run cost and said.</summary>
    private readonly record struct Refusal(long Allocated, string Message);

    /// <summary>
    /// Lays out a sheet whose <c>_xlnm.Print_Area</c> is <paramref name="k"/> copies of T17's
    /// rectangle, and reports the bytes the refusal cost on this thread.
    /// </summary>
    /// <remarks>
    /// The minimum over three rounds, not the mean: allocation is a floor plus whatever noise the
    /// round happened to carry (a GC-triggered resize, a first-call cache fill), so the smallest
    /// reading is the one closest to what the run actually needs and the only statistic that is
    /// stable enough to compare across K.
    /// </remarks>
    private static Refusal Refused(int k, bool fit)
    {
        long cheapest = long.MaxValue;
        string message = string.Empty;

        for (int round = 0; round < 3; round++)
        {
            Sheet sheet = OneCell("Sheet1", 0);
            WorkbookModel model = Model(
                [FullSheetUnion(sheetIndex: 0, k)],
                fit ? sheet with { Print = PageSetupRun.Print(fitToPage: true) } : sheet);
            var builder = new ReportBuilder(LayoutEngineRun.Messages);
            using var text = TextStage.Create(builder);
            LayoutEngine engine = Engine(5, text);

            long before = GC.GetAllocatedBytesForCurrentThread();
            ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
                () => engine.Layout(model, LayoutEngineRun.Options, builder));
            long spent = GC.GetAllocatedBytesForCurrentThread() - before;

            refusal.Fault.Code.ShouldBe(SecurityWarnings.PagesExceeded);
            refusal.Fault.ExitCode.ShouldBe(4);
            refusal.Fault.Location.ShouldBe(ReportLocation.ForCell("Sheet1", "A1:XFC1048575"));
            cheapest = Math.Min(cheapest, spent);
            message = refusal.Message;
        }

        return new Refusal(cheapest, message);
    }

    /// <summary>FS-12 §2 T17's rectangle, restated <paramref name="k"/> times in one sheet-scoped name.</summary>
    private static DefinedName FullSheetUnion(int sheetIndex, int k)
    {
        var whole = new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow - 1, CellRef.MaxColumn - 1));
        return new DefinedName(
            DefinedName.PrintArea,
            sheetIndex,
            string.Join(',', Enumerable.Repeat("Sheet1!$A$1:$XFC$1048575", k)),
            [.. Enumerable.Repeat(new NameArea("Sheet1", NameAreaKind.Rectangle, whole), k)]);
    }

    /// <summary>
    /// An engine whose page cap is <paramref name="maxPages"/> and whose grid cap is clear of every
    /// shape in this class, built over the FS-06 stage whose report the run is asserted on.
    /// </summary>
    /// <param name="maxPages">The FS-12 §5 cap.</param>
    /// <param name="text">The run's FS-06 stage, whose resolver and shaper write into its report.</param>
    /// <returns>The engine.</returns>
    /// <remarks>
    /// FS-12 §5 caps these same sheets twice, and this class narrows the page cap: <c>GridCapTests</c>
    /// owns the other one and narrows it the same way, leaving this one at its default. The default
    /// does not survive T17 here — §6.3 charges rows + columns per union member, so sixteen full-sheet
    /// rectangles are 17,039,360 entries against a published 10,000,000, and the sheet would be
    /// refused with <c>W8114</c> before the page cap under test was charged at all. Raised rather than
    /// removed, and to a bounded value: <see cref="GridBudget.Commit"/> sums with an unchecked
    /// <c>Interlocked.Add</c>, so a sentinel near <see cref="long.MaxValue"/> would wrap negative and
    /// stop capping anything.
    /// </remarks>
    private static LayoutEngine Engine(int maxPages, TextStage text) =>
        new(Inputs(text) with
        {
            Limits = ResourceLimits.Defaults with { MaxPages = maxPages, MaxGridEntries = GridCapClear },
        });

    /// <summary>
    /// Rows 1 and 135 populated at 15 pt: one 48-pt column to a strip and three 45-row bands on Letter
    /// (684 pt printable, FS-03 §6.3) — exactly three pages.
    /// </summary>
    private static Sheet ThreePages(string name, int index) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(135, TestSheets.Text("A135", "x"))], name: name, index: index) with
        {
            Format = FifteenPointRows,
        };

    private static Sheet OneCell(string name, int index) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: name, index: index) with { Format = FifteenPointRows };

    /// <summary>FS-12 §2 T17's name: <c>_xlnm.Print_Area</c> over the whole addressable sheet, already resolved as FS-01 §4.6 resolves it.</summary>
    private static DefinedName FullSheetPrintArea(int sheetIndex) => new(
        DefinedName.PrintArea,
        sheetIndex,
        "Sheet1!$A$1:$XFC$1048575",
        [
            new NameArea(
                "Sheet1",
                NameAreaKind.Rectangle,
                new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow - 1, CellRef.MaxColumn - 1))),
        ]);

    /// <summary>
    /// A sheet-scoped <c>_xlnm.Print_Area</c> that is a union of two one-column rectangles, A1:A135 and
    /// C1:C135 — each the three pages <see cref="ThreePages"/> describes — already resolved as FS-01
    /// §4.6 resolves it, in the order the name lists them.
    /// </summary>
    private static DefinedName TwoColumnUnion(int sheetIndex) => new(
        DefinedName.PrintArea,
        sheetIndex,
        "Sheet1!$A$1:$A$135,Sheet1!$C$1:$C$135",
        [
            new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "A135")),
            new NameArea("Sheet1", NameAreaKind.Rectangle, Range("C1", "C135")),
        ]);

    private static WorkbookModel Model(IReadOnlyList<DefinedName> names, params Sheet[] sheets) => new(
        DateSystem.Date1900,
        sheets,
        names,
        DocProps: null,
        WorkbookDetections.None);

    /// <summary>W8113's <c>{n}</c> hole, read back off the message.</summary>
    private static long PagesReached(string message)
    {
        Match match = Reached().Match(message);
        match.Success.ShouldBeTrue(message);
        return long.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"Pagination reached (?<n>[0-9]+) pages", RegexOptions.CultureInvariant)]
    private static partial Regex Reached();
}
