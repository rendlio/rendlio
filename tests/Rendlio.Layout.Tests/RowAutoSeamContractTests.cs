using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two contracts FS-03 §3.2's per-cell seam carries beside its arithmetic: the inequality that
/// makes <c>AutoHeightCells</c>'s pruning a proof rather than a heuristic, and the lifetime of the
/// shaper that pass owns.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RowAutoHeightTests"/> covers the rule over a measurement the test states and
/// <see cref="RowAutoMetricsFixtureTests"/> covers the section end to end over a committed
/// workbook. Neither reaches <c>AutoHeightCells</c> as a type: the first replaces it and the
/// second only ever sees the heights it fed into. What is left unpinned by both is the seam's own
/// contract — when it declines to measure, and what it does once it has been disposed — and that is
/// this class.
/// </para>
/// </remarks>
public sealed class RowAutoSeamContractTests
{
    private const string Fixture = RowAutoFixtures.RowAutoMetrics;

    /// <summary>The cases row whose cell is one short line at the Normal font — §3.2's control.</summary>
    private const int PlainRow = 9;

    [Theory]
    [InlineData(0.0)]
    [InlineData(12.0)]
    [InlineData(13.4277)]
    [InlineData(40.283)]
    [InlineData(409.5)]
    public void A_padded_need_always_exceeds_the_content_it_pads(double contentHeightPt)
    {
        // THE PREMISE OF THE PRUNING, and the reason it is asserted apart from the constants'
        // values. `AutoHeightCells.CannotRaise` skips a plain cell whenever step 4's need is already
        // inside the row's base, and its soundness rests on one inequality: a cell it skipped must
        // not be able to fire §3.2's FOURTH trigger arm ("a font whose single-line height exceeds
        // the base height"). That follows from `lineHeightPt < need <= base` and from nothing else.
        //
        // Both of step 4's constants are OPEN-3 provisionals that the discovery rig is expected to
        // move, and a refit is free to change them — so pinning 1.5 and 0.75 here would redden for a
        // change the FS asked for. What may NOT move is the sign: a padding of zero, or a rounding
        // that goes to nearest instead of up, leaves `need == lineHeightPt` on the lattice and the
        // pruning starts skipping cells that DO trigger arm four, which shortens rows silently and
        // reddens nothing else in this tree.
        //
        // 12.0 is the sharp case: 12.0 + 1.5 = 13.5 is exactly 18 quanta, so the round-up is a
        // no-op there and the padding is the whole of the margin.
        double needPt = GridMath.AutoHeightNeedPt(contentHeightPt);

        needPt.ShouldBeGreaterThan(contentHeightPt);
        needPt.ShouldBeGreaterThanOrEqualTo(contentHeightPt + LayoutConstants.AutoRowHeightPaddingPt);
    }

    [Fact]
    public void A_plain_cell_is_measured_under_a_base_it_exceeds_and_pruned_under_one_it_does_not()
    {
        // The pruning boundary, through the production seam and at the base it actually turns on.
        // Neither sibling class can see this: `RowAutoHeightTests` supplies its own measurement, so
        // `CannotRaise` never runs there, and the fixture only ever asks at the sheet's own default.
        //
        // The threshold is derived and not transcribed — the cell is measured once under a base of
        // zero to read FS-06's line height off the answer, and the two probes are placed either side
        // of the need that line height gives. So a font update moves the probes with the metric
        // instead of reddening this.
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], text),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));

        AutoHeightCell measured = cells.Of(Site(parse, baseHeightPt: 0.0)).ShouldNotBeNull();

        // §8.5 divides a cell that neither wraps nor carries an LF into exactly one line, which is
        // step 3's `1 × lineHeightPt` — the premise the pruning is allowed to assume.
        measured.Divides.ShouldBeFalse();
        measured.ContentHeightPt.ShouldBe(measured.LineHeightPt, tolerance: LayoutConstants.Eps);

        double needPt = GridMath.AutoHeightNeedPt(measured.LineHeightPt);

        // A base the need clears: the cell can still raise step 5's maximum, so it is measured.
        cells.Of(Site(parse, needPt - 1.0)).ShouldNotBeNull();

        // A base the need is already inside: nothing this cell answers could move the row, so the
        // seam declines to shape it at all. That "no" is what keeps a generator-written workbook —
        // every row of which is a §3.2 candidate — from being laid out twice end to end.
        cells.Of(Site(parse, needPt)).ShouldBeNull();
        cells.Of(Site(parse, needPt + 100.0)).ShouldBeNull();
    }

    /// <summary>
    /// A row without a stored height grows to the whole of a turned number, however low it was and
    /// however narrow the column: Excel gives <c>1234.57</c> at 45° a row of 40 points. Whether the number
    /// then has room is the page's question (§8.1).
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    [Theory]
    [InlineData(10)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(180)]
    public void A_turned_number_is_measured_in_full(int rotation)
    {
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], text),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));

        CellSite plain = Site(parse, baseHeightPt: 15.0);
        CellSite turned = plain with
        {
            WidthPt = 19.5,
            Format = plain.Format with { Alignment = CellAlignment.Default with { TextRotation = rotation } },
        };

        double number = Height(new CellValue.Number(1234567));
        number.ShouldBe(Height(new CellValue.Text(RichText.Plain("1234567"))), 1e-9);
        number.ShouldBeGreaterThan(15.0);

        double Height(CellValue value) =>
            cells.Of(turned with { Cell = turned.Cell with { Value = value } }).ShouldNotBeNull().ContentHeightPt;
    }

    [Fact]
    public void A_cancelled_run_stops_at_the_thousandth_cell_it_measures_and_before_its_first_page()
    {
        // FS-12 §6 items 2 and 4 in the layout stage: a sheet whose rows state no height is measured cell by
        // cell before there is any page, and a page is where the rest of the stage can stop.
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancelled.Token);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], text) with { Governor = governor };
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, parse.Workbook.DateSystem, report);
        CellSite site = Site(parse, baseHeightPt: 0.0);

        for (int cell = 1; cell < ResourceGovernor.RowCheckpointInterval; cell++)
        {
            cells.Of(site).ShouldNotBeNull();
        }

        Should.Throw<OperationCanceledException>(() => cells.Of(site));
        Should.Throw<OperationCanceledException>(
            () => new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, report));
    }

    [Fact]
    public void The_measurement_is_disposed_once_and_refuses_to_measure_afterwards()
    {
        // `AutoHeightCells` owns a `TextShaper`, which holds HarfBuzz faces, and `LayoutEngine`
        // disposes it in a `using` that also has to survive the `ResourceLimitException` FS-12 §5's
        // caps throw from pass 1. So both halves of the lifetime are contract: disposing twice must
        // not reach those native handles a second time, and a call after disposal must fail loudly
        // rather than shape through a released face.
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], text),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));

        cells.Of(Site(parse, baseHeightPt: 0.0)).ShouldNotBeNull();

        cells.Dispose();
        Should.NotThrow(cells.Dispose);

        // THE OBJECT NAME IS THE ASSERTION, not the exception type. A disposed `TextShaper` refuses
        // its own calls, so `Of` throws `ObjectDisposedException` whether or not this class guards
        // itself — and a test that only named the type would pass with the guard deleted. What is
        // pinned is that the refusal came from HERE, before a released HarfBuzz face was touched.
        Should.Throw<ObjectDisposedException>(() => cells.Of(Site(parse, baseHeightPt: 0.0)))
            .ObjectName.ShouldBe(typeof(AutoHeightCells).FullName);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], text);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        DateSystem dates = parse.Workbook.DateSystem;

        Should.Throw<ArgumentNullException>(() => new AutoHeightCells(null!, LayoutEngineRun.Options.Culture, dates, report));
        Should.Throw<ArgumentNullException>(() => new AutoHeightCells(inputs, null!, dates, report));
        Should.Throw<ArgumentNullException>(() => new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, dates, null!));

        using var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, dates, report);
        Should.Throw<ArgumentNullException>(() => cells.Of(null!));
    }

    /// <summary>
    /// The plain cases cell as <see cref="RowAutoHeight"/> hands it over — one column wide, at the
    /// row's base height, with the merge index and the resolved <c>@errors</c> the pass carries.
    /// </summary>
    /// <param name="parse">The fixture parse.</param>
    /// <param name="baseHeightPt">§3.1's base for the row, which is what the pruning is measured against.</param>
    /// <returns>The site.</returns>
    private static CellSite Site(LayoutFixtureRunResult parse, double baseHeightPt)
    {
        Sheet sheet = parse.Workbook.Sheets.Single(
            candidate => string.Equals(candidate.Name, RowAutoFixtures.CasesSheet, StringComparison.Ordinal));
        Row row = sheet.Rows.Single(candidate => candidate.Index1 == PlainRow);
        Cell cell = row.Cells.ShouldHaveSingleItem();
        int column = cell.Ref.Col1;
        CellFormat format = parse.Styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns));

        return new CellSite(
            sheet,
            row,
            cell,
            format,
            WidthPt: 48.0,
            baseHeightPt,
            column,
            column,
            new SheetGrid(
                [new ColMetric(column, 48.0, Hidden: false)],
                [new RowMetric(PlainRow, baseHeightPt, Hidden: false, AutoGrown: false)],
                DefaultColWidthPt: 48.0,
                DefaultRowHeightPt: RowAutoFixtures.CasesDefaultRowHeightPt,
                MdwPx: 7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed);
    }

    private static LayoutFixtureRunResult Parse() => LayoutFixtureRun.Read(Fixture);
}
