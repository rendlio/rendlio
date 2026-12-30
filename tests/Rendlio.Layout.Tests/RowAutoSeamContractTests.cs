using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>The lifetime and the arguments of FS-03 §3.2's measurement, which owns a shaper of its own.</summary>
public sealed class RowAutoSeamContractTests
{
    private const string Fixture = RowAutoFixtures.RowAutoMetrics;

    /// <summary>The cases row whose cell is one short line at the Normal font — §3.2's control.</summary>
    private const int PlainRow = 9;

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
        CellSite site = Site(parse);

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

        cells.Of(Site(parse)).ShouldNotBeNull();

        cells.Dispose();
        Should.NotThrow(cells.Dispose);

        // THE OBJECT NAME IS THE ASSERTION, not the exception type. A disposed `TextShaper` refuses
        // its own calls, so `Of` throws `ObjectDisposedException` whether or not this class guards
        // itself — and a test that only named the type would pass with the guard deleted. What is
        // pinned is that the refusal came from HERE, before a released HarfBuzz face was touched.
        Should.Throw<ObjectDisposedException>(() => cells.Of(Site(parse)))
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
    /// A row without a stored height grows to the whole of a turned number, however narrow its column is. The heights
    /// are Excel's for 1234567 in Calibri 11, in display pixels; at a slant it gives a number 2 pixels more.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="heightPx">The height Excel gives the row.</param>
    [Theory]
    [InlineData(30, 80)]
    [InlineData(45, 95)]
    [InlineData(60, 103)]
    [InlineData(90, 102)]
    [InlineData(135, 95)]
    [InlineData(180, 102)]
    [InlineData(CellAlignment.StackedRotation, 240)]
    public void A_turned_number_asks_for_the_height_of_its_digits(int rotation, int heightPx)
    {
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], text),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        CellSite turned = plain with
        {
            WidthPt = 19.5,
            Format = plain.Format with { Alignment = CellAlignment.Default with { TextRotation = rotation } },
        };

        cells.Of(turned with { Cell = turned.Cell with { Value = new CellValue.Number(1234567) } })
            .ShouldNotBeNull().HeightPx.ShouldBeInRange(heightPx - 1, heightPx);
        cells.Of(plain with { Cell = plain.Cell with { Value = new CellValue.Number(1234567) } })
            .ShouldBeNull("an upright number asks for no more than a line of its font");
    }

    /// <summary>
    /// The plain cases cell as <see cref="RowAutoHeight"/> hands it over: one column wide.
    /// </summary>
    /// <param name="parse">The fixture parse.</param>
    /// <returns>The site.</returns>
    private static CellSite Site(LayoutFixtureRunResult parse)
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
            HeightPt: 15.0,
            column,
            column,
            new SheetGrid(
                [new ColMetric(column, 48.0, Hidden: false)],
                [new RowMetric(PlainRow, 15.0, Hidden: false, AutoGrown: false)],
                DefaultColWidthPt: 48.0,
                DefaultRowHeightPt: RowAutoFixtures.CasesDefaultRowHeightPt,
                MdwPx: 7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed);
    }

    private static LayoutFixtureRunResult Parse() => LayoutFixtureRun.Read(Fixture);
}
