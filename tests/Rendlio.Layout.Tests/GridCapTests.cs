using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §5's grid cap (<c>RENDLIO_MAX_GRID_ENTRIES</c>, W8114) through <see cref="LayoutEngine"/>
/// and <see cref="SheetPaginator"/>, over models built by hand: a workbook total, charged per sheet
/// before the first of its grids is built, and read from the record the engine was built over rather
/// than from a constant.
/// </summary>
public sealed class GridCapTests
{
    /// <summary>
    /// The engine's inputs over one run's FS-06 stage rather than a stage the class shares: FS-08 §3
    /// numbers a conversion's <c>IrFontId</c>s densely, and §8 resolves a face for every cell it
    /// draws, so a stage carried across two <c>Layout</c> calls would number the second one's faces
    /// from where the first stopped — and
    /// <see cref="The_cap_decides_whether_the_run_finishes_and_never_what_it_emits"/> compares two
    /// runs' IR byte for byte. The stage's FS-06 §3 substitution notice goes to a builder of its own
    /// (<see cref="TextStage.Create"/> with no argument) because no test here reads the layout
    /// report's warnings; the fixture path (<see cref="LayoutEngineRun.Inputs"/>) wires the run's own
    /// accumulator instead.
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

    /// <summary>
    /// FS-12 §2 T18's worksheet format: the same 15 pt rows, and <c>zeroHeight="1"</c>, so every row
    /// the file does not state is a zero-height row (FS-03 §3.1).
    /// </summary>
    private static readonly SheetFormat ZeroHeightRows = FifteenPointRows with { ZeroHeight = true };

    /// <summary>One <c>Sheet1!$A:$A</c> member's grid: 1 048 576 rows and one column.</summary>
    private const long FullColumnEntries = CellRef.MaxRow + 1L;

    /// <summary>
    /// T18's member count — as many <c>Sheet1!$A:$A</c> as the 32 767-character string cap admits,
    /// rounded down; <see cref="GridExplosionFixture"/> builds the same union into a real package.
    /// </summary>
    private const int UnionMembers = 2_500;

    [Fact]
    public void A_full_height_area_under_zeroHeight_is_one_page_and_a_million_row_records()
    {
        // The vector's premise, measured rather than argued. FS-03 §3.1 makes every row the file does
        // not state a zero-height row, so §6.3 never closes a band and the area is one page — while
        // the grid behind that page still carries one RowMetric per row of the area. This is the
        // page cap's blind spot: the page it counts is one; the records behind it are a million.
        var grids = new GridBudget(long.MaxValue);
        ReportBuilder builder = LayoutReport.Builder();

        SheetPages pages = Paginate(WholeColumn("Sheet1", 0, ZeroHeightRows), [FullColumnUnion(sheetIndex: 0, members: 1)], builder, grids);

        pages.PageCount.ShouldBe(1);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        area.Grid.Cols.Count.ShouldBe(1);
        area.Grid.Rows.Count.ShouldBe(CellRef.MaxRow);
        area.Grid.Rows.Count(static row => row.Hidden).ShouldBe(CellRef.MaxRow - 2);
        grids.Committed.ShouldBe(FullColumnEntries);

        // The report says the same — a million hidden rows behind one page — which is also the cost
        // of the report calls the grid cap spares a refused sheet.
        LayoutReport.Seal(builder).Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered)!.Count
            .ShouldBe(CellRef.MaxRow - 2);

        // And under the published page cap, T18's whole union is admitted by the page row alone.
        (UnionMembers * pages.PageCount).ShouldBeLessThanOrEqualTo(ResourceLimits.Defaults.MaxPages);
    }

    [Fact]
    public void T18s_union_is_refused_at_the_published_cap_before_any_grid_exists()
    {
        WorkbookModel model = Model(
            [FullColumnUnion(sheetIndex: 0, members: UnionMembers)],
            WholeColumn("Sheet1", 0, ZeroHeightRows));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create();

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => new LayoutEngine(Inputs(text)).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.GridEntries);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.GridEntriesExceeded);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);

        // The total is the union's — 2.6 × 10⁹, past int.MaxValue, which is why the budget sums in
        // long — and the cap is the published one.
        long total = UnionMembers * FullColumnEntries;
        total.ShouldBe(2_621_442_500L);
        refusal.Message.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"W8114: Print-area grids total {total} rows and columns; limit is {ResourceLimits.Defaults.MaxGridEntries} (RENDLIO_MAX_GRID_ENTRIES)"));

        // §4 decided every member — PrintRegions records the whole union before any of it is built —
        // and §6 built nothing: no hidden-row entry (SheetGridBuilder writes one per hidden row of a
        // grid it builds), no pagination, no page order.
        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry decided = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!;
        decided.Count.ShouldBe(UnionMembers);
        decided.Locations.Distinct().ShouldBe([ReportLocation.ForCell("Sheet1", "A1:A1048576")]);
        decided.LocationsTruncated.ShouldBeTrue();
        report.Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void The_charge_is_the_sheets_whole_union_so_no_member_is_built_when_the_sum_breaches()
    {
        // Three full-height members against a cap that admits exactly two. A charge per area would
        // build two grids — two million records — and refuse the third; the charge is the sheet's
        // sum, taken before the first grid, so none is built. That is the property that makes T18
        // cost nothing to refuse, pinned on a case small enough to tell the two shapes apart.
        WorkbookModel model = Model([FullColumnUnion(sheetIndex: 0, members: 3)], WholeColumn("Sheet1", 0, ZeroHeightRows));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create();

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(2 * FullColumnEntries, text).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Message.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"W8114: Print-area grids total {3 * FullColumnEntries} rows and columns; limit is {2 * FullColumnEntries} (RENDLIO_MAX_GRID_ENTRIES)"));

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Count.ShouldBe(3);
        report.Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_sheet_that_breaches_both_caps_is_refused_for_its_grid_because_that_charge_comes_first()
    {
        // T17's full-sheet area is 1 064 958 entries and 38 million pages. Under the published caps
        // the grid row admits it and the page row refuses it (PageCapTests); under a grid cap it does
        // not fit, the grid charge — taken before either axis is cut — is the one that ends the run,
        // and no page count is ever computed.
        WorkbookModel model = Model([FullSheetPrintArea(sheetIndex: 0)], OneCell("Sheet1", 0, FifteenPointRows));

        using var text = TextStage.Create();

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(1_000_000, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)));

        refusal.Kind.ShouldBe(LimitKind.GridEntries);
        refusal.Message.ShouldBe(
            "W8114: Print-area grids total 1064958 rows and columns; limit is 1000000 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    [Fact]
    public void Two_sheets_each_inside_the_cap_are_refused_together_because_the_cap_is_a_workbook_total()
    {
        // Eleven entries and eleven — ten rows and one column each — against a cap of twenty-one.
        // Either sheet alone converts; FS-03 §6.4 concatenates them into one document, and it is the
        // document the row caps: the first is paginated whole, the second refused before its grid.
        WorkbookModel model = Model([], TenRows("First", 0), TenRows("Second", 1));
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create();

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(21, text).Layout(model, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.GridEntries);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.GridEntriesExceeded);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe("W8114: Print-area grids total 22 rows and columns; limit is 21 (RENDLIO_MAX_GRID_ENTRIES)");

        // The refusal fell between §6.1 and §6.3 of the second sheet: its rectangle was decided (§4's
        // occurrence is there for both sheets) and it was never paginated (§6's are there for the
        // first only), so nothing in the report claims pages that were never built.
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)!.Locations.ShouldBe(
        [
            ReportLocation.ForCell("First", "A1:A10"),
            ReportLocation.ForCell("Second", "A1:A10"),
        ]);
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("First", "A1:A10")]);
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForSheet("First")]);
    }

    [Fact]
    public void A_workbook_exactly_at_the_cap_converts_whole()
    {
        // "Exceeds" is strictly greater, as it is for every other FS-12 §5 row.
        WorkbookModel model = Model([], TenRows("First", 0), TenRows("Second", 1));

        using var text = TextStage.Create();

        LayoutResult result = Engine(22, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));

        result.Ir.Pages.Count.ShouldBe(2);
        result.PageMaps.Select(static map => map.PageCount).ShouldBe([1, 1]);
    }

    [Fact]
    public void The_title_band_an_area_repeats_is_charged_because_the_grid_is_built_over_it()
    {
        // FS-03 §6.1: titles are measured from the sheet even when the print area excludes them, so
        // the grid range is the area widened to the first title row. An area at rows 10–40 with title
        // rows 1–2 is a 40-row, one-column grid — 41 entries, not 32 — and the charge follows the grid.
        Sheet sheet = OneCell("Sheet1", 0, FifteenPointRows);

        var widened = new GridBudget(long.MaxValue);
        Paginate(sheet, [Rectangle(sheetIndex: 0, "A10", "A40"), TitleRows(sheetIndex: 0, 1, 2)], LayoutReport.Builder(), widened);
        widened.Committed.ShouldBe(41L);

        // An area that ends inside its titles repeats none of them (§6.1: pages that naturally
        // contain the titles do not duplicate them), so nothing is widened and nothing extra charged.
        var unwidened = new GridBudget(long.MaxValue);
        Paginate(sheet, [Rectangle(sheetIndex: 0, "A1", "A2"), TitleRows(sheetIndex: 0, 1, 2)], LayoutReport.Builder(), unwidened);
        unwidened.Committed.ShouldBe(3L);
    }

    [Fact]
    public void Titles_that_are_measured_for_the_scale_are_charged_up_to_the_first_row_the_file_does_not_list()
    {
        // FS-03 §5.3: titles count wherever they stand. Rows 50 to 1048575 are behind the area, and the file lists
        // none of them: one stands for all, a grid of one row and one column beside the area's forty and one.
        Sheet sheet = OneCell("Sheet1", 0, FifteenPointRows);
        DefinedName[] names = [Rectangle(sheetIndex: 0, "A10", "A49"), TitleRows(sheetIndex: 0, 50, CellRef.MaxRow - 1)];
        PrintSettings fitted = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { FitToWidth = 0, FitToHeight = 1 }, fitToPage: true);

        var grids = new GridBudget(long.MaxValue);
        Paginate(sheet with { Print = fitted }, names, LayoutReport.Builder(), grids).Setup!.ScalePercent.ShouldBe(10);
        grids.Committed.ShouldBe(41L + 2L);

        // The axis is left free, or the sheet is not fitted: nothing is measured.
        foreach (PrintSettings print in (PrintSettings[])[PageSetupRun.Print(), fitted with { PageSetup = fitted.PageSetup! with { FitToHeight = 0 } }])
        {
            var plain = new GridBudget(long.MaxValue);
            Paginate(sheet with { Print = print }, names, LayoutReport.Builder(), plain).Setup!.ScalePercent.ShouldBe(100);
            plain.Committed.ShouldBe(41L);
        }
    }

    [Fact]
    public void The_cap_decides_whether_the_run_finishes_and_never_what_it_emits()
    {
        // FS-12 §5's override is conversion-refusing, which is what lets it be tunable at all (§5's
        // ruling on the FS-02 rows): the same model under the smallest admitting cap and under the
        // published one is byte-identical IR.
        WorkbookModel model = Model([], TenRows("First", 0), TenRows("Second", 1));

        using var cappedText = TextStage.Create();
        using var publishedText = TextStage.Create();

        byte[] capped = IrJson.WriteUtf8(
            Engine(22, cappedText).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)).Ir);
        byte[] published = IrJson.WriteUtf8(
            new LayoutEngine(Inputs(publishedText)).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)).Ir);

        capped.ShouldBe(published);
    }

    [Fact]
    public void The_budget_is_one_per_Layout_call_and_not_one_per_engine()
    {
        // An engine is built once per conversion, but nothing stops a host calling Layout twice on
        // it; a budget held by the engine would charge the second workbook for the first.
        using var text = TextStage.Create();
        LayoutEngine engine = Engine(11, text);
        WorkbookModel model = Model([], TenRows("Only", 0));

        engine.Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages.Count.ShouldBe(1);
        engine.Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages.Count.ShouldBe(1);
    }

    [Fact]
    public void Sheets_outside_the_selection_spend_nothing()
    {
        // FS-10's default selection: a hidden sheet is not in the run at all, and a visible chartsheet
        // has no grid (FS-03 §4.3). Neither reaches the budget — a hidden sheet carrying T18's union
        // is never paginated, so it cannot be refused for it — and the visible sheet's eleven entries
        // against a cap of eleven still convert.
        WorkbookModel model = Model(
            [FullColumnUnion(sheetIndex: 1, members: UnionMembers)],
            TenRows("Shown", 0),
            WholeColumn("Hidden", 1, ZeroHeightRows) with { Visibility = SheetVisibility.Hidden },
            Of(kind: SheetKind.Chartsheet, name: "Chart", index: 2));

        using var text = TextStage.Create();

        LayoutResult result = Engine(11, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));

        result.Ir.Pages.Count.ShouldBe(1);
        result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "Shown", Printed: true, PageCount: 1),
            new SheetPageMap(2, "Chart", Printed: false, PageCount: 0),
        ]);
    }

    [Fact]
    public void A_cap_the_model_still_breaches_is_the_cap_the_message_names()
    {
        // The meter reads the record it is handed, not the defaults: the same union under a raised cap
        // it still breaches quotes the raised value. Raised to a number the workbook is still far
        // past — raising it past the sum would build the grids the cap exists to refuse.
        WorkbookModel model = Model(
            [FullColumnUnion(sheetIndex: 0, members: UnionMembers)],
            WholeColumn("Sheet1", 0, ZeroHeightRows));

        using var text = TextStage.Create();

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(1_000_000_000L, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)));

        refusal.Message.ShouldEndWith("; limit is 1000000000 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    private static LayoutEngine Engine(long maxGridEntries, TextStage text) =>
        new(Inputs(text) with { Limits = ResourceLimits.Defaults with { MaxGridEntries = maxGridEntries } });

    private static Sheet OneCell(string name, int index, SheetFormat format) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: name, index: index) with { Format = format };

    /// <summary>
    /// T18's worksheet: a cell at each end of column A, so FS-01 §3's used range is the whole column
    /// and FS-03 §4.1's whole-axis clip takes nothing off a <c>$A:$A</c> member.
    /// </summary>
    /// <remarks>
    /// The shape <c>GridExplosionFixture</c> packs, spelled here as a model because these cases
    /// build one directly. It is not decoration: on the one-cell sheet these cases used to run
    /// against, §4.1 would clip every member to <c>A1:A1</c> and the union would cost 2 entries a
    /// member rather than 1 048 577 — the threat would evaporate, correctly, and the assertions
    /// would be measuring an unclipped grammar rather than the cap.
    /// </remarks>
    private static Sheet WholeColumn(string name, int index, SheetFormat format) =>
        Of(
            [PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(CellRef.MaxRow, TestSheets.Text("A1048576", "y"))],
            name: name,
            index: index) with
        {
            Format = format,
        };

    /// <summary>Rows 1 and 10 populated at 15 pt: a ten-row, one-column used range — eleven grid entries and one page.</summary>
    private static Sheet TenRows(string name, int index) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(10, TestSheets.Text("A10", "x"))], name: name, index: index) with
        {
            Format = FifteenPointRows,
        };

    /// <summary>
    /// FS-12 §2 T18's name: <c>_xlnm.Print_Area</c> as <c>Sheet1!$A:$A</c> repeated, each member
    /// already resolved as FS-01 §4.6 resolves a column range — rows 1 to 1 048 576 of column A.
    /// </summary>
    private static DefinedName FullColumnUnion(int sheetIndex, int members)
    {
        var column = new NameArea(
            "Sheet1",
            NameAreaKind.ColumnRange,
            new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1)));

        return new DefinedName(
            DefinedName.PrintArea,
            sheetIndex,
            string.Join(',', Enumerable.Repeat("Sheet1!$A:$A", members)),
            [.. Enumerable.Repeat(column, members)]);
    }

    /// <summary>FS-12 §2 T17's name: <c>_xlnm.Print_Area</c> over the whole addressable sheet, as <c>PageCapTests</c> spells it.</summary>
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

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle of <c>Sheet1</c>.</summary>
    private static DefinedName Rectangle(int sheetIndex, string from, string to) => new(
        DefinedName.PrintArea,
        sheetIndex,
        "Sheet1!" + Absolute(from) + ":" + Absolute(to),
        [new NameArea("Sheet1", NameAreaKind.Rectangle, Range(from, to))]);

    /// <summary>
    /// A sheet-scoped <c>_xlnm.Print_Titles</c> of rows <paramref name="first"/> to <paramref name="last"/>,
    /// already resolved as FS-01 §4.6 resolves a row range — every column of those rows.
    /// </summary>
    private static DefinedName TitleRows(int sheetIndex, int first, int last) => new(
        DefinedName.PrintTitles,
        sheetIndex,
        string.Create(CultureInfo.InvariantCulture, $"Sheet1!${first}:${last}"),
        [
            new NameArea(
                "Sheet1",
                NameAreaKind.RowRange,
                new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn))),
        ]);

    /// <summary><c>A10</c> as a defined name spells it: <c>$A$10</c>.</summary>
    private static string Absolute(string a1)
    {
        int letters = 0;
        while (letters < a1.Length && char.IsAsciiLetterUpper(a1[letters]))
        {
            letters++;
        }

        return "$" + a1[..letters] + "$" + a1[letters..];
    }

    private static WorkbookModel Model(IReadOnlyList<DefinedName> names, params Sheet[] sheets) => new(
        DateSystem.Date1900,
        sheets,
        names,
        DocProps: null,
        WorkbookDetections.None);

    private static SheetPages Paginate(Sheet sheet, IReadOnlyList<DefinedName> names, ReportBuilder report, GridBudget grids) =>
        SheetPaginator.Paginate(
            sheet,
            names,
            Styles([Xf()]),
            LayoutEngineRun.NormalFace,
            11.0,
            report,
            LayoutReport.Budget(),
            grids,
            NoAutoHeightCells.Instance);
}
