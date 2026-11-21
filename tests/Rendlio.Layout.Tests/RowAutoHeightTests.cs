using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §3.2's rule alone — which rows the pass touches, which cells it measures, and what step 5
/// makes of the answers — over a measurement stated by the test rather than shaped from a font.
/// </summary>
/// <remarks>
/// <para>
/// <b>The seam is why these can be written at all.</b> <see cref="RowAutoMetricsFixtureTests"/>
/// covers the section end to end over a committed workbook, and every number in it comes out of
/// FS-06's metrics and §8.5's fill — which is right for the fixture and useless for pinning the
/// rule's edges: a hidden row, a row the file does not state, a cell in a column of no width. Those
/// are answers about the walk, and a walk is testable when the per-cell measurement is an
/// <see cref="IAutoHeightCells"/> the test writes.
/// </para>
/// <para>
/// <see cref="Measured"/> is that measurement: it answers a stated pair for every cell it is asked
/// about and records which cells those were, so an assertion can be about the cells the pass
/// <em>skipped</em> as easily as about the height it produced.
/// </para>
/// </remarks>
public sealed class RowAutoHeightTests
{
    /// <summary>The base height every grid below is built with, in points.</summary>
    private const double BasePt = 15.0;

    /// <summary>A line height inside <see cref="BasePt"/> — a cell that cannot trigger arm four.</summary>
    private const double ShortLinePt = 12.0;

    /// <summary>A line height above <see cref="BasePt"/> — arm four on its own.</summary>
    private const double TallLinePt = 20.0;

    [Fact]
    public void A_cell_that_divides_grows_its_row_to_the_padded_content_height()
    {
        // Steps 3, 4 and 5 in one: three lines of a short font, padded and rounded up, against a
        // base it clears. `Divides` is the trigger's first two arms — a soft break the fill took or
        // a hard LF — and without it the row would keep its base however tall the content is.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        var cells = new Measured(new AutoHeightCell(ShortLinePt, 3.0 * ShortLinePt, Divides: true));

        RowMetric row = Grow(sheet, cells).Rows.ShouldHaveSingleItem();

        row.HeightPt.ShouldBe(GridMath.AutoHeightNeedPt(3.0 * ShortLinePt));
        row.HeightPt.ShouldBeGreaterThan(BasePt);
        row.AutoGrown.ShouldBeTrue();
    }

    [Fact]
    public void A_font_taller_than_the_base_triggers_on_its_own()
    {
        // The fourth arm, alone: one line, no division, no rotation. §3.2's opening sentence lists
        // "a font whose single-line height exceeds the base height" beside the other three, and this
        // is the only cell shape that reaches the section through it.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        var cells = new Measured(new AutoHeightCell(TallLinePt, TallLinePt, Divides: false));

        RowMetric row = Grow(sheet, cells).Rows.ShouldHaveSingleItem();

        row.HeightPt.ShouldBe(GridMath.AutoHeightNeedPt(TallLinePt));
        row.AutoGrown.ShouldBeTrue();
    }

    [Fact]
    public void A_row_nothing_triggers_keeps_its_base_however_tall_its_content_would_need()
    {
        // The gate is load-bearing and this is what says so. A one-line cell in a font that fits the
        // base needs `RoundUpToMultipleOf(lineHeight + 1.5, 0.75)`, which is ABOVE the base whenever
        // the line height is within 1.5 pt of it — so a pass that took the maximum without asking
        // §3.2's opening question would lift almost every row of almost every workbook by a pixel or
        // two. The trigger is what stops it.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        var cells = new Measured(new AutoHeightCell(BasePt, BasePt, Divides: false));

        GridMath.AutoHeightNeedPt(BasePt).ShouldBeGreaterThan(BasePt, "the premise: the need alone would grow it");

        RowMetric row = Grow(sheet, cells).Rows.ShouldHaveSingleItem();
        row.HeightPt.ShouldBe(BasePt);
        row.AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void Step_5s_maximum_is_over_every_candidate_and_not_only_the_ones_that_triggered()
    {
        // "Row height = max(baseHeight, max(need over cells))". B1 is what opens the section — it
        // divides — and A1 is the taller cell that never would have. A pass that maximised over the
        // triggering cells alone would answer with B1's need and cut A1 off.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "a"), TestSheets.Text("B1", "b"))]);
        var cells = new Measured(
            (Ref("A1"), new AutoHeightCell(ShortLinePt, 4.0 * ShortLinePt, Divides: false)),
            (Ref("B1"), new AutoHeightCell(ShortLinePt, 2.0 * ShortLinePt, Divides: true)));

        Grow(sheet, cells, columns: 2).Rows.ShouldHaveSingleItem()
            .HeightPt.ShouldBe(GridMath.AutoHeightNeedPt(4.0 * ShortLinePt));
    }

    [Fact]
    public void A_merged_cell_is_never_measured_at_all()
    {
        // §3.2 step 1's parenthesis reaches the trigger as well as the maximum: a merged member is
        // not a candidate, so the section never asks about it. Asserted as an absence — the pass
        // did not measure A1 — rather than as a height, because a height only says the answer was
        // not used.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))], merges: [Range("A1", "B1")]);
        var cells = new Measured(new AutoHeightCell(TallLinePt, 4.0 * TallLinePt, Divides: true));

        RowMetric row = Grow(sheet, cells, columns: 2).Rows.ShouldHaveSingleItem();

        cells.Asked.ShouldBeEmpty();
        row.HeightPt.ShouldBe(BasePt);
        row.AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void A_hidden_row_and_a_row_the_file_does_not_state_are_left_alone()
    {
        // §3.3's hidden row is 0 pt and paints nothing; a row with no entry has no cells for step 1
        // to measure. Neither is a candidate, and neither is measured — the second matters because a
        // grid materialises every row of its range, hidden ones and absent ones included.
        Sheet sheet = Of(
        [
            new Row(1, HeightPt: null, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, [TestSheets.Text("A1", "x")]),
        ]);
        var cells = new Measured(new AutoHeightCell(TallLinePt, 4.0 * TallLinePt, Divides: true));

        SheetGrid grown = Grow(
            sheet,
            cells,
            rows: [new RowMetric(1, 0.0, Hidden: true, AutoGrown: false), new RowMetric(2, BasePt, Hidden: false, AutoGrown: false)]);

        cells.Asked.ShouldBeEmpty();
        grown.Rows.Select(static row => (row.HeightPt, row.AutoGrown)).ShouldBe([(0.0, false), (BasePt, false)]);
    }

    [Fact]
    public void A_custom_height_row_is_left_alone()
    {
        // §3.1: "@customHeight="1" → @ht is user-fixed: use it exactly, never auto-grow or shrink".
        // The flag is read here rather than in the grid builder, which takes the stated @ht either
        // way — that is the whole difference between a base and a fixed height.
        Sheet sheet = Of(
        [
            new Row(1, 30.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, [TestSheets.Text("A1", "x")]),
        ]);
        var cells = new Measured(new AutoHeightCell(TallLinePt, 4.0 * TallLinePt, Divides: true));

        SheetGrid grown = Grow(
            sheet,
            cells,
            rows: [new RowMetric(1, 30.0, Hidden: false, AutoGrown: false)]);

        cells.Asked.ShouldBeEmpty();
        grown.Rows.ShouldHaveSingleItem().HeightPt.ShouldBe(30.0);
    }

    [Fact]
    public void A_cell_in_a_hidden_or_zero_width_column_is_not_visible()
    {
        // §3.2 step 1's "visible cell", read as §12's paint pass reads it: §2.4 step 2's flag, and a
        // column of no width, which has no inner box for §8.5 to fill against — §8.1's wIn would be
        // −3 pt. FS-03 states no rule for the second and this reading is the documented fallback.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "a"), TestSheets.Text("B1", "b"))]);
        var cells = new Measured(new AutoHeightCell(TallLinePt, 4.0 * TallLinePt, Divides: true));

        SheetGrid grown = Grow(
            sheet,
            cells,
            cols: [new ColMetric(1, 0.0, Hidden: true), new ColMetric(2, 0.0, Hidden: false)]);

        cells.Asked.ShouldBeEmpty();
        grown.Rows.ShouldHaveSingleItem().AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void A_cell_outside_the_grids_range_is_not_this_areas_business()
    {
        // A grid may describe a print area rather than the whole sheet (§4.1), and a row of the sheet
        // reaches past it. The cell outside is a cell some other area's grid measures, and reading it
        // here would index off the end of the column list.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "a"), TestSheets.Text("C1", "c"))]);
        var cells = new Measured(
            (Ref("A1"), new AutoHeightCell(ShortLinePt, ShortLinePt, Divides: false)),
            (Ref("C1"), new AutoHeightCell(TallLinePt, 4.0 * TallLinePt, Divides: true)));

        SheetGrid grown = Grow(sheet, cells, columns: 2);

        cells.Asked.ShouldBe([Ref("A1")]);
        grown.Rows.ShouldHaveSingleItem().AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void A_grid_no_row_grew_is_the_grid_that_was_handed_over()
    {
        // Not an optimisation: SheetGrid's own remarks say its lists are compared by reference, and
        // the fit-mode measuring pass hands the same instance to the pagination loop. A pass that
        // rebuilt an unchanged grid would make two grids of one area.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        var cells = new Measured(new AutoHeightCell(ShortLinePt, ShortLinePt, Divides: false));
        SheetGrid grid = Grid();

        RowAutoHeight(sheet, cells).Grow(grid, Range("A1", "A1")).ShouldBeSameAs(grid);
    }

    [Fact]
    public void Each_grown_row_is_recorded_once_at_its_own_range()
    {
        // FS-00 §3 R2, and FS-09's location contract: the fact is about the row rather than about any
        // cell in it, so the location is the row's own range within the grid — and it carries the
        // sheet, without which two sheets growing row 1 would emit two indistinguishable locations.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "a")), PlainRow(2, TestSheets.Text("A2", "b"))]);
        var cells = new Measured(
            (Ref("A1"), new AutoHeightCell(ShortLinePt, 3.0 * ShortLinePt, Divides: true)),
            (Ref("A2"), new AutoHeightCell(ShortLinePt, ShortLinePt, Divides: false)));
        ReportBuilder report = LayoutReport.Builder();

        RowAutoHeight(sheet, cells, report).Grow(
            Grid(rows: [new RowMetric(1, BasePt, Hidden: false, AutoGrown: false), new RowMetric(2, BasePt, Hidden: false, AutoGrown: false)], columns: 2),
            Range("A1", "B2"));

        FeatureEntry entry = LayoutReport.Seal(report).Feature(Features.F_LAY_RowAuto, FeatureStatus.Rendered)!;
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1:B1");
    }

    [Fact]
    public void The_measurement_that_measures_nothing_grows_nothing()
    {
        // NoAutoHeightCells is the control arm every §2/§3.1 and §4–§6 assertion is taken with, and
        // the A/B `RowAutoMetricsFixtureTests` pins a page count through. It is not a production
        // configuration and it is not the shape of a cell that draws nothing either.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);

        Grow(sheet, NoAutoHeightCells.Instance).Rows.ShouldHaveSingleItem()
            .ShouldBe(new RowMetric(1, BasePt, Hidden: false, AutoGrown: false));

        Should.Throw<ArgumentNullException>(() => NoAutoHeightCells.Instance.Of(null!));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Sheet sheet = Of();
        StyleTable styles = Styles([Xf()]);
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(null!, styles, NoAutoHeightCells.Instance, ErrorDisplay.Displayed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, null!, NoAutoHeightCells.Instance, ErrorDisplay.Displayed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, styles, null!, ErrorDisplay.Displayed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, styles, NoAutoHeightCells.Instance, ErrorDisplay.Displayed, null!));
        Should.Throw<ArgumentNullException>(() =>
            new RowAutoHeight(sheet, styles, NoAutoHeightCells.Instance, ErrorDisplay.Displayed, report).Grow(null!, Range("A1", "A1")));
    }

    private static SheetGrid Grow(
        Sheet sheet,
        IAutoHeightCells cells,
        int columns = 1,
        IReadOnlyList<RowMetric>? rows = null,
        IReadOnlyList<ColMetric>? cols = null) =>
        RowAutoHeight(sheet, cells).Grow(
            Grid(rows, columns, cols),
            new CellRange(new CellRef(1, 1), new CellRef((rows ?? [new RowMetric(1, BasePt, false, false)]).Count, (cols?.Count ?? columns))));

    private static RowAutoHeight RowAutoHeight(Sheet sheet, IAutoHeightCells cells, ReportBuilder? report = null) =>
        new(sheet, Styles([Xf()]), cells, ErrorDisplay.Displayed, report ?? LayoutReport.Builder());

    private static SheetGrid Grid(
        IReadOnlyList<RowMetric>? rows = null,
        int columns = 1,
        IReadOnlyList<ColMetric>? cols = null) => new(
        cols ?? [.. Enumerable.Range(1, columns).Select(static index => new ColMetric(index, 48.0, Hidden: false))],
        rows ?? [new RowMetric(1, BasePt, Hidden: false, AutoGrown: false)],
        DefaultColWidthPt: 48.0,
        DefaultRowHeightPt: BasePt,
        MdwPx: 7);

    /// <summary>
    /// A measurement the test states: one answer for every cell, or one per address, and a record of
    /// which cells the pass actually asked about.
    /// </summary>
    /// <remarks>
    /// The record is what makes an assertion about a <em>skip</em> possible. A merged member, a cell
    /// in a hidden column and a cell outside the grid's range all leave the row at its base, and a
    /// height alone cannot tell "the section refused to look" from "the section looked and the answer
    /// did not matter" — which are different rules and fail differently.
    /// </remarks>
    private sealed class Measured : IAutoHeightCells
    {
        private readonly Dictionary<CellRef, AutoHeightCell> _answers;
        private readonly AutoHeightCell? _everyCell;
        private readonly List<CellRef> _asked = [];

        internal Measured(AutoHeightCell everyCell)
        {
            _answers = [];
            _everyCell = everyCell;
        }

        internal Measured(params (CellRef Cell, AutoHeightCell Answer)[] answers)
        {
            _answers = answers.ToDictionary(static answer => answer.Cell, static answer => answer.Answer);
            _everyCell = null;
        }

        /// <summary>The cells the pass measured, in the order it measured them.</summary>
        internal IReadOnlyList<CellRef> Asked => _asked;

        public AutoHeightCell? Of(CellSite site)
        {
            ArgumentNullException.ThrowIfNull(site);
            _asked.Add(site.Cell.Ref);

            return _everyCell ?? (_answers.TryGetValue(site.Cell.Ref, out AutoHeightCell answer) ? answer : null);
        }
    }
}
