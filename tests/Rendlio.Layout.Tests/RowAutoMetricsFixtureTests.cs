using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/row-auto-metrics</c> — FS-03 §3.2's expectations, as targeted assertions
/// over the <see cref="SheetGrid"/> the section produces.
/// </summary>
/// <remarks>
/// <para>
/// <b>Assertions and not a golden, because the FS states a tolerance.</b> §3.2's own sentence about
/// this fixture is "asserts this within ±0.75 pt until OPEN-3 closes", and a golden is a byte
/// comparison: the moment the rig moves step 4's padding or its quantum, a golden would redden for
/// a change the FS asked for while a tolerance would keep holding the shape of the rule. The
/// tolerance is exactly one quantum (<see cref="LayoutConstants.AutoRowHeightQuantumPt"/>) and it is
/// applied to <c>contentH + 1.5</c> — the value <em>before</em> the round-up — so what is pinned is
/// §3.2's arithmetic and not this engine's rounding of it.
/// </para>
/// <para>
/// <b>The line heights are FS-06's, read from the faces this run resolved</b> rather than written
/// down: a Carlito metric transcribed here would fail these assertions on a font update for a reason
/// that has nothing to do with §3.2, and §3.2 step 2 is stated <em>as</em> a call into FS-06 §5's
/// hhea metrics. The one literal is the FS's own sanity anchor — Calibri 11 → 15 pt — which is the
/// one number §3.2 prints.
/// </para>
/// </remarks>
public sealed class RowAutoMetricsFixtureTests
{
    private const string Fixture = RowAutoFixtures.RowAutoMetrics;

    /// <summary>
    /// §3.2 step 4's tolerance, as the FS states it for this fixture: one whole 96-dpi pixel.
    /// </summary>
    private const double Tolerance = LayoutConstants.AutoRowHeightQuantumPt;

    /// <summary>The tolerance FS-03 §1's EPS gives an equality between two computed lengths.</summary>
    private const double Eps = LayoutConstants.Eps;

    [Fact]
    public void The_sanity_anchor_holds_Calibri_11_at_Excels_default_row_height()
    {
        // §3.2's own closing line: "Calibri 11 … → need ≈ 14.9 → 15 pt = Excel's default". It is the
        // one number the section prints, and it is what a change to either provisional constant
        // breaks first — which is why it is asserted on the formula as well as on the row.
        double lineHeightPt = LineHeightPt("Calibri", 11.0);

        (lineHeightPt + LayoutConstants.AutoRowHeightPaddingPt).ShouldBe(14.9, tolerance: Tolerance);
        GridMath.AutoHeightNeedPt(lineHeightPt).ShouldBe(15.0, tolerance: Eps);

        // And as a row of the probe grid, whose default is 6 pt — below the 12 pt smallest need in
        // the grid — so that the 15 is §3.2's output and not a floor it was already sitting on.
        Probe(1, 1).HeightPt.ShouldBe(15.0, tolerance: Eps);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Every_probe_row_is_its_line_count_times_its_line_height_plus_the_padding(int font)
    {
        // FS-03 OPEN-3's grid, as this engine answers it today: the rig's job is to print these same
        // bytes from Excel and diff the row extents against these numbers. Each row states one cell
        // in one font and as many hard-LF lines as its place in the grid says, so its height is
        // step 3's `lines × lineHeightPt` through step 4 and nothing else.
        (string family, double sizePt) = RowAutoFixtures.ProbeFonts[font];
        double lineHeightPt = LineHeightPt(family, sizePt);

        for (int lines = 1; lines <= RowAutoFixtures.ProbeLines; lines++)
        {
            RowMetric row = Probe(font, lines);
            string because = $"{family} {sizePt} x{lines}";

            row.HeightPt.ShouldBe(
                (lines * lineHeightPt) + LayoutConstants.AutoRowHeightPaddingPt,
                tolerance: Tolerance,
                because);

            // Every one of them grew: the sheet's 12 pt default is below the smallest need in the
            // grid, which is what makes each height an observation rather than a floor.
            row.AutoGrown.ShouldBeTrue(because);
            row.HeightPt.ShouldBeGreaterThan(RowAutoFixtures.ProbeDefaultRowHeightPt, because);

            // Step 4's quantum, on every row of the grid: the padded content height is rounded up to
            // a whole 96-dpi pixel, so no height in this sheet is off the 0.75 pt lattice.
            Quantized(row.HeightPt).ShouldBeTrue(because);
        }
    }

    [Fact]
    public void A_wrapped_cell_grows_its_row_to_the_block_section_8_5_divided_it_into()
    {
        // The headline: a row stating no `@ht` at all, whose wrapped cell §8.5 step 2 divides at the
        // inner width. §3.1's rationale for the grow-only rule is exactly this file — "generator-
        // written files (openpyxl etc.) omit `@ht`, so wrapped content must be able to grow the row"
        // — and validating that trust rule is half of what OPEN-3 exists for.
        int lines = WrappedLineCount();
        lines.ShouldBe(3, "the fixture's premise: this prose fills three lines of a 20-character column");

        RowMetric row = Case(1);
        row.AutoGrown.ShouldBeTrue();
        row.HeightPt.ShouldBe(
            (lines * LineHeightPt("Calibri", 11.0)) + LayoutConstants.AutoRowHeightPaddingPt,
            tolerance: Tolerance);
    }

    [Fact]
    public void A_merged_cell_never_triggers_auto_height_and_its_unmerged_twin_does()
    {
        // §3.2 step 1's parenthesis, asserted as the A/B it needs to be: rows 2 and 3 carry the same
        // three-line string in the same font, and the only difference between them is that row 2's
        // cell is the anchor of A2:C2. A pass that let a merged member in would grow row 2 to row 3's
        // height, which is the one outcome that sentence forecloses.
        RowMetric merged = Case(2);
        RowMetric unmerged = Case(3);

        merged.AutoGrown.ShouldBeFalse();
        merged.HeightPt.ShouldBe(RowAutoFixtures.CasesDefaultRowHeightPt, tolerance: Eps);

        unmerged.AutoGrown.ShouldBeTrue();
        unmerged.HeightPt.ShouldBe(
            (3 * LineHeightPt("Calibri", 11.0)) + LayoutConstants.AutoRowHeightPaddingPt,
            tolerance: Tolerance);

        // The premise: the range really is merged, and row 2's cell really is its anchor.
        CellRange merge = Parse().Workbook
            .Sheets.Single(sheet => string.Equals(sheet.Name, RowAutoFixtures.CasesSheet, StringComparison.Ordinal))
            .Merges.ShouldHaveSingleItem();
        merge.From.Row1.ShouldBe(2);
        merge.From.Col1.ShouldBe(1);
        merge.To.Col1.ShouldBe(3);
    }

    [Fact]
    public void A_hard_line_feed_divides_a_row_that_never_asked_to_wrap()
    {
        // §3.2's second trigger arm. Row 3's cell states no `wrapText` and §8.5 step 1's LF is
        // unconditional, so the row is three lines tall although nothing in it asked to be wrapped.
        Parse().Styles.Resolve(Cell(3).XfIndex ?? 0).Alignment.WrapText.ShouldBeFalse();

        Case(3).AutoGrown.ShouldBeTrue();
    }

    [Fact]
    public void Shrink_to_fit_never_affects_row_height()
    {
        // §3.2's closing sentence, in the direction that can tell two readings apart. Row 4 states an
        // 18 pt font and `shrinkToFit`, and §8.7 will draw it far smaller than that; step 2 measures
        // the cell font's OWN size, so the row is an 18 pt row. A pass that read the shrunk size
        // would leave it at the 15 pt default, because the shrunk line height is well under it.
        double natural = LineHeightPt("Calibri", RowAutoFixtures.ShrinkSizePt);
        RowMetric row = Case(4);

        row.AutoGrown.ShouldBeTrue();
        row.HeightPt.ShouldBe(natural + LayoutConstants.AutoRowHeightPaddingPt, tolerance: Tolerance);
        row.HeightPt.ShouldBeGreaterThan(RowAutoFixtures.CasesDefaultRowHeightPt);

        // The premise: §8.7 really applies to this cell, so the row above is not merely a large font
        // that nothing shrank.
        CellContentLayout.ShrinkApplies(Parse().Styles.Resolve(Cell(4).XfIndex ?? 0).Alignment).ShouldBeTrue();
    }

    [Fact]
    public void Spill_never_affects_row_height()
    {
        // §3.2's other closing sentence. Row 5's one line is far wider than its column and §8.8 lets
        // it into B and C; one line is one line however many columns it crosses, so the row is the
        // 15 pt its font needs and nothing more.
        RowMetric row = Case(5);

        row.AutoGrown.ShouldBeFalse();
        row.HeightPt.ShouldBe(RowAutoFixtures.CasesDefaultRowHeightPt, tolerance: Eps);

        // The premise: the cell really spilled. `F-LAY-spill` `rendered` counts the cells §8.8 let
        // out of their own box, and this workbook has exactly one.
        Run().Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_custom_height_row_is_used_exactly_however_much_content_it_holds()
    {
        // §3.1: `@customHeight="1"` → "use it exactly, never auto-grow or shrink". Row 6 carries row
        // 1's own wrapped text, so the flag is the only difference between a row that grows to three
        // lines and one that stays where the file put it.
        RowMetric row = Case(6);

        row.HeightPt.ShouldBe(RowAutoFixtures.CustomHeightPt, tolerance: Eps);
        row.AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void An_angled_cell_grows_its_row_by_section_8_6s_rotated_bounding_box()
    {
        // §3.2 step 3's second reading of contentH, and its third trigger arm. The height is §8.6
        // step 2's h′ through step 4, and h′ is a function of the block's own width — which is a
        // shaped advance, so what is asserted is the shape of the answer rather than a transcribed
        // number: the row grew, and it grew past what the same one line upright would have needed.
        RowMetric row = Case(7);
        double upright = GridMath.AutoHeightNeedPt(LineHeightPt("Calibri", 11.0));

        row.AutoGrown.ShouldBeTrue();
        row.HeightPt.ShouldBeGreaterThan(upright);
        Quantized(row.HeightPt).ShouldBeTrue();

        // The premise: the cell is angled rather than stacked, and §8.6 measured it — the pass
        // records `F-LAY-rotation` `rendered` for exactly the one angled cell it turned (§8.6 step
        // 5). What §3.2 reads off it is `h′`, which is measured the same way whether the emission is
        // upright or flattened, so this row's height is the number it was before step 5 landed.
        Parse().Styles.Resolve(Cell(7).XfIndex ?? 0).Alignment.AngleDegrees.ShouldBe(45);
        Run().Feature(Features.F_LAY_Rotation, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_stacked_cell_grows_its_row_by_one_line_height_per_cluster()
    {
        // §8.6's stacked paragraph states the need directly — "row auto-height need =
        // clusters × lineHeight" — and `@textRotation="255"` is a rotation ≠ 0, so §3.2's third
        // trigger arm covers it. Four ASCII letters are four grapheme clusters.
        RowMetric row = Case(8);

        row.AutoGrown.ShouldBeTrue();
        row.HeightPt.ShouldBe(
            (RowAutoFixtures.StackedText.Length * LineHeightPt("Calibri", 11.0))
                + LayoutConstants.AutoRowHeightPaddingPt,
            tolerance: Tolerance);

        Parse().Styles.Resolve(Cell(8).XfIndex ?? 0).Alignment.IsStacked.ShouldBeTrue();
    }

    [Fact]
    public void A_row_nothing_triggers_keeps_the_base_it_was_given()
    {
        // The control every row above needs. One short line at the Normal font: no wrap, no LF, no
        // rotation, and a line height inside the sheet's 15 pt default — which is §3.2's four
        // trigger arms all answered "no". Without it, an implementation that grew every row would
        // pass every assertion above.
        RowMetric row = Case(9);

        row.AutoGrown.ShouldBeFalse();
        row.HeightPt.ShouldBe(RowAutoFixtures.CasesDefaultRowHeightPt, tolerance: Eps);
    }

    [Fact]
    public void Pagination_is_charged_the_grown_heights_and_not_the_base_ones()
    {
        // §6.3 step 3 charges each row's height against the printable height, so a row §3.2 grew has
        // to reach the split as the taller row. `Pages` is twenty copies of row 1: at §3.1's 15 pt
        // base they are 300 pt of an A4 body and cannot need a second page for any other reason, and
        // at three lines each they are past 800 pt and cannot stay on one.
        SheetPages grown = LayoutEngineRun.Paginate(Parse(), RowAutoFixtures.PagesSheet);
        SheetPages ungrown = WithoutAutoHeight(RowAutoFixtures.PagesSheet);

        ungrown.PageCount.ShouldBe(1);
        grown.PageCount.ShouldBe(2);

        // And the engine's own page map says the same thing, so this is the pipeline's answer rather
        // than a paginator called in isolation.
        Run().Map(RowAutoFixtures.PagesSheet).PageCount.ShouldBe(2);
    }

    [Fact]
    public void Every_grown_row_is_recorded_once_and_no_other_row_is()
    {
        // FS-00 §3 R2's cadence for this section. `F-LAY-row-auto` counts the rows §3.2 grew above
        // their base — the fact `RowMetric.AutoGrown` carries — so the count is the number of rows
        // the three sheets between them grew, and a row that merely triggered and came out at its
        // base is not one of them.
        int expected = Grid(RowAutoFixtures.ProbeSheet).Rows.Count(static row => row.AutoGrown)
            + Grid(RowAutoFixtures.CasesSheet).Rows.Count(static row => row.AutoGrown)
            + Grid(RowAutoFixtures.PagesSheet).Rows.Count(static row => row.AutoGrown);

        // Read from the grids, and then checked against what the sheets are for, so that a pass
        // recording nothing could not satisfy both halves by growing nothing.
        // Every probe row, five of the nine cases — the wrapped one, the hard-LF one, the shrunk
        // one, the angled one and the stacked one — and every row of the pagination sheet. The four
        // cases that are not among them are the section's four non-effects: the merged cell, the
        // spilled cell, the `@customHeight` row, and the control nothing triggers.
        expected.ShouldBe(
            (RowAutoFixtures.ProbeFonts.Count * RowAutoFixtures.ProbeLines)
            + 5
            + RowAutoFixtures.PagesRows);

        Run().Feature(Features.F_LAY_RowAuto, FeatureStatus.Rendered).Count.ShouldBe(expected);
    }

    [Fact]
    public void No_W3xxx_is_raised_by_this_section()
    {
        // §3.2 defines no warning row in FS-03's table, and none may be invented (FS-00 §15 rule 2).
        // The ones the fixture DOES raise are FS-06's, from the families it names — which is the
        // state of the tree and not a decision of §3.2's, and which ADR-018 moved: the two families
        // that used to raise W5003 have metric clones in §2 now, so they raise the softer W5002 and
        // W5003 is raised by nothing in this workbook at all.
        //
        // The one W3xxx this workbook carries is **§8.6 step 5's**, not this section's: the cases
        // sheet holds one angled cell (row 7), so that sheet owes W3017 once with a count of the
        // runs it outlined. It is asserted by code rather than excluded by a filter, because the
        // claim is that §3.2 raises nothing — and a `ShouldBeEmpty` that had to be relaxed to
        // "except W3017" would stop saying which section the exception belongs to.
        LayoutEngineRunResult run = Run();

        run.LayoutWarnings.Select(static warning => warning.Code)
            .ShouldBe([Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined]);
        run.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined).Location!.Sheet
            .ShouldBe(RowAutoFixtures.CasesSheet);

        run.WarningsOf(TextWarnings.FontNotAvailable).ShouldBeEmpty();
        run.WarningsOf(TextWarnings.MetricCompatibleSubstitution).Count.ShouldBe(3);
    }

    [Fact]
    public void Two_runs_over_the_workbook_serialize_alike()
    {
        // FS-03 §1's determinism, and the double-run IR diff this section's DoD asks for. It bears
        // here because §3.2 measures every candidate cell through a second §8 pass: a measurement
        // that carried anything between cells, or a font resolution whose order depended on it,
        // would show up as two different sets of bytes for one workbook.
        LayoutEngineRun.Layout(Fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);
    }

    /// <summary>One row of the probe grid, from the grid §3.2 produced for that sheet.</summary>
    private static RowMetric Probe(int font, int lines) =>
        Row(RowAutoFixtures.ProbeSheet, RowAutoFixtures.ProbeRow(font, lines));

    /// <summary>One row of the cases sheet.</summary>
    private static RowMetric Case(int row) => Row(RowAutoFixtures.CasesSheet, row);

    /// <summary>The cell a cases row states, for the premises read off its format.</summary>
    private static Cell Cell(int row) => Parse().Workbook
        .Sheets.Single(sheet => string.Equals(sheet.Name, RowAutoFixtures.CasesSheet, StringComparison.Ordinal))
        .Rows.Single(candidate => candidate.Index1 == row)
        .Cells.ShouldHaveSingleItem();

    private static RowMetric Row(string sheet, int row) =>
        Grid(sheet).Rows.Single(metric => metric.Index == row);

    /// <summary>The §2/§3 grid of one sheet's single print area, after §3.2.</summary>
    private static SheetGrid Grid(string sheet) =>
        LayoutEngineRun.Paginate(Parse(), sheet).Areas.Single().Grid;

    /// <summary>The same sheet paginated with §3.2's measurement withheld — the A/B's control arm.</summary>
    private static SheetPages WithoutAutoHeight(string name)
    {
        LayoutFixtureRunResult parse = Parse();
        Sheet sheet = parse.Workbook.Sheets.Single(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));

        return SheetPaginator.Paginate(
            sheet,
            parse.Workbook.DefinedNames,
            parse.Styles,
            NoConditionalFormatFacets.Instance,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            new ReportBuilder(LayoutEngineRun.Messages),
            PageBudget.For(ResourceLimits.Defaults),
            GridBudget.For(ResourceLimits.Defaults),
            NoAutoHeightCells.Instance);
    }

    /// <summary>
    /// How many lines §8.5 divided the wrapped prose into, read off the page rather than assumed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two rows of the cases sheet draw this prose — row 1 and the <c>@customHeight</c> row that is
    /// its control — so the ops are narrowed to the first row's band: it is the sheet's first row,
    /// so its block ends where row 2 begins, and row 2 begins at the body's top plus row 1's own
    /// height. That is the height being asserted, which makes the selector and the assertion one
    /// claim rather than two: a row that came out the wrong height selects the wrong ops and the
    /// count reddens with it.
    /// </para>
    /// <para>
    /// Measured rather than written down, because the division is a shaped width: a font update that
    /// re-divides this text reddens with the count it found instead of quietly changing what the
    /// height assertion is about.
    /// </para>
    /// </remarks>
    private static int WrappedLineCount()
    {
        LayoutEngineRunResult run = Run();
        int page = run.Result.PageMaps
            .TakeWhile(map => !string.Equals(map.SheetName, RowAutoFixtures.CasesSheet, StringComparison.Ordinal))
            .Sum(static map => map.PageCount);
        double rowTwoTopPt = MergeSpillRun.BodyTopPt + Case(1).HeightPt;

        return PageOpIndex.Of(run.Result.Ir).Texts
            .Count(text => text.Page == page
                && text.BaselinePt < rowTwoTopPt
                && RowAutoFixtures.WrappedProse.Contains(text.Text, StringComparison.Ordinal));
    }

    /// <summary>Whether a height sits on step 4's whole-pixel lattice.</summary>
    private static bool Quantized(double heightPt) =>
        Math.Abs(heightPt - (Math.Round(heightPt / LayoutConstants.AutoRowHeightQuantumPt) * LayoutConstants.AutoRowHeightQuantumPt))
            <= Eps;

    /// <summary>FS-06 §5's line height of the face this engine resolves a family and size to.</summary>
    /// <remarks>
    /// Through the real FS-06 §1 resolver, because §3.2 step 2 is stated over the metrics of the face
    /// that will actually be drawn: Calibri resolves to Carlito by §3's metric-substitution table and
    /// the two fallback families to Carlito and Caladea, and it is those faces' hhea numbers the row
    /// heights come out of.
    /// </remarks>
    private static double LineHeightPt(string family, double sizePt)
    {
        using var text = TextStage.Create();
        ResolvedFont face = text.Fonts.Resolve(new FontKey(family, Bold: false, Italic: false), ReportLocation.ForSheet("probe"));

        return FontMeasurement.ReadMetrics(face).LineHeightPt(sizePt);
    }

    private static LayoutFixtureRunResult Parse() => LayoutFixtureRun.Read(Fixture);

    private static LayoutEngineRunResult Run() => LayoutEngineRun.Layout(Fixture);
}
