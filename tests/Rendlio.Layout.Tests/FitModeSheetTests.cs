using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.3 steps 2, 3 and 7 where <see cref="SheetPaginator"/> joins them to §6 — the arms one
/// committed fixture cannot carry: the breaks step 3 is <em>not</em> what drops, a print-area union
/// whose targets are met only when the counting is summed (§6.4), the schema defaults step 2
/// applies when the file states no target, and the page cap charged across the two passes fit mode
/// makes.
/// </summary>
/// <remarks>
/// Every sheet here is Letter portrait with the Normal margins — the 511.2 × 684 pt body §5.1 and
/// §5.4 give a sheet that states no paper — and states <c>defaultRowHeight="15"</c>, so a default
/// row is exactly 15 pt and every scale below is §5.3's own arithmetic. The columns are the
/// 108.75 pt one <c>PaginationFixtures.TwentyChars</c> describes.
/// </remarks>
public sealed class FitModeSheetTests
{
    /// <summary>Letter portrait with the Normal margins: what a sheet stating nothing resolves to.</summary>
    private const double BodyWidth = 612.0 - 100.8;

    private const double BodyHeight = 792.0 - 108.0;

    private static ResolvedFont Face => GridFonts.Font(requested: "Calibri", used: "Carlito");

    [Fact]
    public void Only_a_break_that_fit_mode_is_what_stops_from_being_honoured_is_reported_as_dropped()
    {
        // Step 3 is "W3005 info IF ANY EXISTED", and §6.2 says what a break is: `@man="1"`, with a
        // position. The other two shapes reach the pagination loop dropped as well, but not by fit
        // mode — an auto break is Excel's own cached one, which §6.2 never honours in either branch,
        // and a `brk` with no `@id` states no position at all, which is the open row `ManualBreaks`
        // records and drops whatever the mode. Attributing either to fit mode would name the wrong
        // rule in the report, so each is checked for silence.
        Rows(new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).Count.ShouldBe(1);

        Rows(new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: false))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();
        Rows(new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: null))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();
        Rows(new PageBreak(Id: null, Min: 0, Max: 16383, Manual: true))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();
        Rows().WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();

        // The same four sheets on the column axis, since step 3 reads both lists.
        Columns(new PageBreak(Id: 2, Min: 0, Max: 1048575, Manual: true))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).Count.ShouldBe(1);
        Columns(new PageBreak(Id: 2, Min: 0, Max: 1048575, Manual: false))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();
        Columns(new PageBreak(Id: null, Min: 0, Max: 1048575, Manual: true))
            .WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();

        // …and one entry for a sheet that states a break on each axis, because the entry is the
        // sheet's decision and not the break's.
        Fitted(PageSetupRun.Print(FitTargets(1, 1), fitToPage: true) with
        {
            RowBreaks = [new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true)],
            ColumnBreaks = [new PageBreak(Id: 2, Min: 0, Max: 1048575, Manual: true)],
        }).WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).Count.ShouldBe(1);

        static Run Rows(params PageBreak[] breaks) =>
            Fitted(PageSetupRun.Print(FitTargets(1, 1), fitToPage: true) with { RowBreaks = breaks });

        static Run Columns(params PageBreak[] breaks) =>
            Fitted(PageSetupRun.Print(FitTargets(1, 1), fitToPage: true) with { ColumnBreaks = breaks });
    }

    /// <summary>Sixty rows by twelve columns and what Excel made of them, by the two targets and the breaks.</summary>
    [Theory]
    [InlineData(1, 0, true, false, 3, 1, false)]
    [InlineData(1, 1, true, false, 1, 1, true)]
    [InlineData(0, 1, false, true, 1, 2, false)]
    [InlineData(1, 0, true, true, 3, 1, true)]
    [InlineData(1, 3, true, false, 1, 1, true)]
    [InlineData(0, 0, true, true, 3, 3, false)]
    [InlineData(2, 0, true, true, 3, 2, true)]
    public void A_break_set_by_hand_counts_on_an_axis_without_a_target(
        int wide, int high, bool rows, bool columns, int bands, int strips, bool ignored)
    {
        // Rows 20 and 40, column C. At 100 % the twelve columns are two pages, and three with the break.
        var run = Run.Of(Sheet15([.. Enumerable.Range(1, 60).Select(static row => PlainRow(row, TestSheets.Text($"L{row}", "x")))]) with
        {
            Print = PageSetupRun.Print(FitTargets(wide, high), fitToPage: true) with
            {
                RowBreaks = rows ? [Break(20), Break(40)] : [],
                ColumnBreaks = columns ? [Break(3)] : [],
                PageMargins = new PageMargins(Left: 1.0, Right: 1.0, Top: 0.75, Bottom: 0.75, Header: 0.3, Footer: 0.3),
            },
        });

        run.Area.RowBands.Count.ShouldBe(bands);
        run.Area.ColStrips.Count.ShouldBe(strips);
        run.WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).Count.ShouldBe(ignored ? 1 : 0);

        static PageBreak Break(int after) => new(Id: after, Min: 0, Max: 16383, Manual: true);
    }

    [Fact]
    public void A_fixed_scale_sheet_honours_the_same_break_and_says_nothing_about_fit()
    {
        // The control the arms above need: the break is real, it is honoured outside fit mode, and
        // the entry that fit mode owes is silent there — so the silences above are step 3 refusing
        // to fire and not a break the model never carried.
        var honoured = new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true);
        var fixedScale = Run.Of(Sheet15(TwentyRows()) with
        {
            Print = PageSetupRun.Print() with { RowBreaks = [honoured] },
        });

        fixedScale.Pages.Setup!.ScalePercent.ShouldBe(100);
        fixedScale.Pages.Setup.FitToWidth.ShouldBeNull();
        fixedScale.Area.RowBands.ShouldBe([new PageBand(1, 10), new PageBand(11, 20)]);
        fixedScale.WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).ShouldBeEmpty();
        fixedScale.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered).ShouldBeNull();

        // And in fit mode the same break moves no boundary: one band over the same twenty rows.
        Run fit = Fitted(PageSetupRun.Print(FitTargets(1, 1), fitToPage: true) with { RowBreaks = [honoured] });

        fit.Area.RowBands.ShouldBe([new PageBand(1, 20)]);
        fit.Report.Feature(Features.F_LAY_Breaks, FeatureStatus.Rendered).ShouldBeNull();
        fit.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForSheet("Sheet1")]);
    }

    [Fact]
    public void Each_area_has_the_pages_of_the_target_for_itself_and_all_print_at_the_smallest_scale()
    {
        // §6.4, as measured: two areas "one page wide" are two pages and not one. Five 116.76 pt columns
        // need 87 % for one page and two of them none; both areas print at the 87 % of the first.
        Run Of(int pagesWide) => Run.Of(
            Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(10, TestSheets.Text("K10", "x"))]) with
            {
                Columns = [Wide(1, 11)],
                Print = PageSetupRun.Print(FitTargets(pagesWide, 0), fitToPage: true),
            },
            [PrintAreas(("A1", "E10"), ("G1", "H10"))]);

        Run run = Of(1);
        run.Pages.Setup!.ScalePercent.ShouldBe(87);
        run.Pages.Areas.Count.ShouldBe(2);
        run.Pages.Areas.ShouldAllBe(area => area.ColStrips.Count == 1 && area.RowBands.Count == 1);
        (run.Pages.Areas[0].Columns.Extent(new PageBand(1, 5)) * 0.87).ShouldBe(5 * OnPaper.At(OnPaper.TwentyCharsPt, 87), tolerance: 1e-9);
        run.Pages.Pages.Count().ShouldBe(2);

        // Two pages wide is what the first area is without any scaling.
        Of(2).Pages.Setup!.ScalePercent.ShouldBe(100);

        // The measuring pass hands its grid to the pagination loop rather than building a second
        // one: §2.2's occurrence is recorded per column of each area's grid, so seven columns over two
        // areas is seven entries — fourteen would be the same grid reported twice.
        run.Report.Feature(Features.F_LAY_ColWidth, FeatureStatus.Rendered)!.Count.ShouldBe(7);
        run.Report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered)!.Count.ShouldBe(2);
    }

    /// <summary>
    /// Five repeated columns of 116.76 pt are wider than the 511.2 pt of the page: on two pages Excel's scale is not
    /// known, and the report says so; on one page it is, and with four of them there is room beside the titles.
    /// </summary>
    [Theory]
    [InlineData(2, 5, true)]
    [InlineData(1, 5, false)]
    [InlineData(2, 4, false)]
    public void Titles_that_leave_no_room_beside_them_are_told_on_two_pages_and_more(int pages, int titles, bool told)
    {
        var run = Run.Of(
            Sheet15([PlainRow(1, TestSheets.Text("A1", "x"), TestSheets.Text("L1", "x"))]) with
            {
                Columns = [Wide(1, 12)],
                Print = PageSetupRun.Print(FitTargets(pages, 0), fitToPage: true),
            },
            [Titles(columns: (1, titles))]);

        FeatureEntry? unknown = run.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Approximated);
        unknown?.Detail.ShouldBe(SheetPaginator.TitlesFillThePageDetail);
        (unknown is not null).ShouldBe(told);
        (run.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered) is null).ShouldBe(told);
    }

    /// <summary>Rows 40 to 44 repeat, and the print area ends at row 30: they print on no page and shrink the sheet.</summary>
    [Fact]
    public void Titles_behind_the_print_area_shrink_the_sheet_and_are_not_recorded_as_printed()
    {
        Row hidden = PlainRow(41) with { Hidden = true };
        Row high = PlainRow(42) with { HeightPt = 300.0, CustomHeight = true };
        Sheet sheet = Sheet15([.. Enumerable.Range(1, 30).Select(static row => PlainRow(row, TestSheets.Text($"A{row}", "x"))), hidden, high]) with
        {
            Print = PageSetupRun.Print(FitTargets(1, 1), fitToPage: true),
        };

        // Thirty rows of 14.52 pt fit on the page's 684 pt, and with 43.56 and 300 pt of titles less than 100 % does.
        Run.Of(sheet, [PrintAreas(("A1", "B30"))]).Pages.Setup!.ScalePercent.ShouldBe(100);
        var run = Run.Of(sheet, [PrintAreas(("A1", "B30")), Titles(rows: (40, 44))]);

        run.Pages.Setup!.ScalePercent.ShouldBeLessThan(100);
        run.Area.RowBands.ShouldBe([new PageBand(1, 30)]);
        run.Area.Grid.Rows[^1].Index.ShouldBe(30);
        run.Report.Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered).ShouldBeNull();
        run.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    [Fact]
    public void A_file_that_states_no_target_is_searched_against_step_2s_default_of_one_on_both_axes()
    {
        // Step 2: "fw = @fitToWidth (default 1), fh = @fitToHeight (default 1)". An absent attribute
        // is one page on that axis and not an unconstrained one — the two readings are six pages
        // apart on this sheet. Six 116.76 pt columns (700.56 pt) by a hundred 14.52 pt rows (1452 pt):
        // width alone allows 72, height alone 46: a row is 121 printer pixels, 57 of them at 47 %, and a hundred
        // rows are then 5,700 of a page that holds 5,691. So step 7 takes 46 and the sheet is one page.
        Sheet sheet = Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("F100", "x"))]) with
        {
            Columns = [Wide(1, 6)],
        };

        var defaulted = Run.Of(sheet with { Print = PageSetupRun.Print(fitToPage: true) });

        defaulted.Pages.Setup!.FitToWidth.ShouldBe(1);
        defaulted.Pages.Setup.FitToHeight.ShouldBe(1);
        defaulted.Pages.Setup.ScalePercent.ShouldBe(46);
        defaulted.Area.ColStrips.ShouldBe([new PageBand(1, 6)]);
        defaulted.Area.RowBands.ShouldBe([new PageBand(1, 100)]);
        defaulted.Report.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered).ShouldNotBeNull();
        defaulted.WarningsOf(LayoutWarnings.FitTargetUnreachable).ShouldBeEmpty();

        // The two neighbours the default sits between: unconstrained on both axes is step 2's
        // "both 0 → s = 100" and the same six pages the fixed-scale branch prints.
        var unconstrained = Run.Of(sheet with { Print = PageSetupRun.Print(FitTargets(0, 0), fitToPage: true) });
        unconstrained.Pages.Setup!.ScalePercent.ShouldBe(100);
        unconstrained.Pages.Pages.Count().ShouldBe(6);

        var fixedScale = Run.Of(sheet with { Print = PageSetupRun.Print() });
        fixedScale.Pages.Setup!.ScalePercent.ShouldBe(100);
        fixedScale.Area.ColStrips.ShouldBe([new PageBand(1, 4), new PageBand(5, 6)]);
        fixedScale.Area.RowBands.ShouldBe([new PageBand(1, 47), new PageBand(48, 94), new PageBand(95, 100)]);
    }

    [Fact]
    public void A_fit_mode_sheet_is_charged_exactly_the_pages_it_emits_across_both_of_its_passes()
    {
        // FS-12 §5's cap is a workbook total, and fit mode reaches it in two instalments: the floor
        // while the area is measured, the remainder once §6.3 has cut it. The sum of the two has to
        // be the page count itself — charge it twice and a workbook the cap admits is refused;
        // charge only the floor and a workbook past the cap converts.
        //
        // Six 116.76 pt columns with fitToWidth = 1 and the height unconstrained: the search settles
        // at 72, where 683.16 / 0.72 = 948.83 pt holds 65 rows and the hundred rows are two bands. Two
        // pages, of which FitScale.PageFloor can promise only one — at the 10 % floor the whole
        // sheet is a single page — so the instalments here are genuinely 1 and 1.
        WorkbookModel model = Workbook(Sheet15([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("F100", "x"))]) with
        {
            Columns = [Wide(1, 6)],
            Print = PageSetupRun.Print(FitTargets(1, 0), fitToPage: true),
        });

        var measured = Run.Of(model.Sheets[0]);
        measured.Pages.Setup!.ScalePercent.ShouldBe(72);
        measured.Area.RowBands.ShouldBe([new PageBand(1, 65), new PageBand(66, 100)]);
        FitScale.PageFloor(measured.Area.Columns, BodyWidth, measured.Area.Rows, BodyHeight).ShouldBe(1L);

        // Exactly at the truth: converts, and the document is the two pages the search chose.
        using var text = TextStage.Create();

        LayoutResult exact = Engine(2, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));
        exact.Ir.Pages.Count.ShouldBe(2);
        exact.PageMaps.ShouldBe([new SheetPageMap(0, "Sheet1", Printed: true, PageCount: 2)]);

        // One below it: refused, and W8113 quotes the total the pagination reached rather than the
        // floor it charged on the way there.
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Engine(1, text).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages)));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe("W8113: Pagination reached 2 pages; limit is 1 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void The_scale_the_search_chose_is_the_one_the_pages_content_ops_are_drawn_at()
    {
        // §5.3's closing paragraph applies the scale "at emission", and §9's border layer is the
        // first content layer in the tree that reads it — off PagePlacement.ScaleFactor, which is
        // s/100 of the setup this branch narrows before Emit. Nothing else pins that composition:
        // §9's own scale arm (BorderLayerTests.Every_coordinate_is_multiplied_by_the_pages_scale)
        // hands the layer a factor of its own making, and every arm above stops at the placement.
        // A Fit that narrowed the setup after Emit — or an Emit passed the pre-search setup — would
        // draw every border of a 72 % page at 100 % and leave the whole suite green.
        //
        // The sheet is the page-cap arm's, one band tall: six 116.76 pt columns against the
        // 511.2 pt body settle at 72, because 700.56 × 0.72 = 504.4 fits and 700.56 × 0.73 = 511.41
        // does not. A1 carries a box, so both axes are measured — a factor that reaches one of them
        // only is a shape no single-page test of §9's can see.
        BorderEdge thin = new(BorderStyle.Thin, Rgba.FromRgb(0xAA0000u));
        StyleTable bordered = Styles(
            [Xf(), Xf(borderId: 1)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Left = thin, Right = thin, Top = thin, Bottom = thin },
            ]);

        WorkbookModel model = Workbook(Sheet15([PlainRow(1, TestSheets.Text("A1", "x", style: 1)), PlainRow(20, TestSheets.Text("F20", "x"))]) with
        {
            Columns = [Wide(1, 6)],
            Print = PageSetupRun.Print(FitTargets(1, 0), fitToPage: true),
        });

        Run.Of(model.Sheets[0]).Pages.Setup!.ScalePercent.ShouldBe(72);

        using var text = TextStage.Create();

        LayoutResult result = Engine(4, text, bordered).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));
        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();

        // A1's four edges and nothing else: the cell is the only one declaring a border, and §7's
        // gridlines are not a layer this engine emits yet.
        List<IrLineOp> lines = [.. page.Ops.OfType<IrLineOp>()];
        double[] verticals = [.. lines.Where(static op => op.X1 == op.X2).Select(static op => op.X1).Order()];
        double[] horizontals = [.. lines.Where(static op => op.Y1 == op.Y2).Select(static op => op.Y1).Order()];
        lines.Count.ShouldBe(4);
        verticals.Length.ShouldBe(2);
        horizontals.Length.ShouldBe(2);

        // The box is the cell at 72 % on both axes — 84.07 × 10.45 pt, not sheet space's
        // 116.76 × 14.52. Coordinates only: §5.3 scales "every coordinate, font size and glyph
        // advance", and §9 states its widths absolutely (1 px = 0.75 pt), so IrLineOp.WidthPt is
        // deliberately not asserted here.
        (verticals[1] - verticals[0]).ShouldBe(OnPaper.At(OnPaper.TwentyCharsPt, 72), LayoutConstants.Eps);
        (horizontals[1] - horizontals[0]).ShouldBe(OnPaper.At(OnPaper.LinePt, 72), LayoutConstants.Eps);
    }

    /// <summary>One sheet through <see cref="SheetPaginator"/>, with the report it wrote.</summary>
    /// <param name="Pages">The sheet's pages.</param>
    /// <param name="Report">The sealed report, in diagnose mode.</param>
    private sealed record Run(SheetPages Pages, CompatibilityReport Report)
    {
        /// <summary>The sheet's one print area, failing the test when there is not exactly one.</summary>
        internal AreaPages Area => Pages.Areas.ShouldHaveSingleItem();

        internal IReadOnlyList<ReportWarning> WarningsOf(string code) => Report.Warnings(code);

        internal static Run Of(Sheet sheet, IReadOnlyList<DefinedName>? names = null)
        {
            ReportBuilder builder = LayoutReport.Builder();
            SheetPages pages = SheetPaginator.Paginate(
                sheet,
                names ?? [],
                Styles([Xf()]),
                Face,
                11.0,
                builder,
                LayoutReport.Budget(),
                LayoutReport.Grids(),
                NoAutoHeightCells.Instance);

            return new Run(pages, LayoutReport.Seal(builder));
        }
    }

    /// <summary>Twenty default rows with a cell at each end — three columns wide, one band tall.</summary>
    private static IReadOnlyList<Row> TwentyRows() =>
        [PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(20, TestSheets.Text("C20", "x"))];

    /// <summary>The twenty-row sheet under one fit-mode print carrier.</summary>
    private static Run Fitted(PrintSettings print) => Run.Of(Sheet15(TwentyRows()) with { Print = print });

    /// <summary>A <c>pageSetup</c> stating §5.3 step 2's two targets and nothing else.</summary>
    private static PageSetup FitTargets(int fitToWidth, int fitToHeight) =>
        PageSetupRun.EmptyPageSetup with { FitToWidth = fitToWidth, FitToHeight = fitToHeight };

    /// <summary>A worksheet stating <c>defaultRowHeight="15"</c>, so every default row is exactly 15 pt.</summary>
    private static Sheet Sheet15(IReadOnlyList<Row> rows) => Of(rows) with
    {
        Format = new SheetFormat(
            DefaultRowHeightPt: 15.0,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
    };

    /// <summary>Columns <paramref name="min"/>..<paramref name="max"/> at 20 characters: 108.75 pt each.</summary>
    private static ColumnSpan Wide(int min, int max) =>
        new(min, max, PaginationFixtures.TwentyChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one or more rectangles, in the order given.</summary>
    private static DefinedName PrintAreas(params (string From, string To)[] ranges) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        string.Join(',', ranges.Select(static range => "Sheet1!$" + range.From + ":$" + range.To)),
        [.. ranges.Select(static range => new NameArea("Sheet1", NameAreaKind.Rectangle, Range(range.From, range.To)))]);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Titles</c> over rows or columns of <c>Sheet1</c>.</summary>
    private static DefinedName Titles((int First, int Last)? rows = null, (int First, int Last)? columns = null) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        "Sheet1!titles",
        [
            rows is { } down
                ? new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(down.First, 1), new CellRef(down.Last, CellRef.MaxColumn)))
                : new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, columns!.Value.First), new CellRef(CellRef.MaxRow, columns.Value.Last))),
        ]);

    /// <summary>A one-sheet workbook, as <see cref="LayoutEngine"/> takes it.</summary>
    private static WorkbookModel Workbook(Sheet sheet) =>
        new(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

    /// <summary>The engine under one FS-12 §5 page cap, over the style table a test names.</summary>
    /// <remarks>
    /// The FS-06 stage is the caller's: §8 resolves a face for every cell the engine draws, and
    /// FS-08 §3 numbers a conversion's <c>IrFontId</c>s densely, so a stage shared by the class
    /// would number a later run's faces from where an earlier one stopped.
    /// </remarks>
    private static LayoutEngine Engine(int maxPages, TextStage text, StyleTable? styles = null) => new(new LayoutInputs(
        styles ?? Styles([Xf()]),
        Face,
        11.0,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults with { MaxPages = maxPages },
        CfReferenceDate.DeterministicReferenceDate,
        "0.0.0",
        new string('0', 64)));
}
