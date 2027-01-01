using System.Text;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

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
    /// are Excel's for 1234567 in Calibri 11, in display pixels; at a slant it gives a number 2 pixels more than a date.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="heightPx">The height Excel gives the row.</param>
    [Theory]
    [InlineData(30, 82)]
    [InlineData(45, 97)]
    [InlineData(60, 105)]
    [InlineData(90, 102)]
    [InlineData(135, 97)]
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

        // Where the cell wraps, at a slant only if the row has the room without it: else the number is hashes.
        CellSite wraps = turned with
        {
            Cell = turned.Cell with { Value = new CellValue.Number(1234567) },
            Format = turned.Format with { Alignment = turned.Format.Alignment with { WrapText = true } },
        };
        (cells.Of(wraps with { HeightPt = 15.0 }) is null).ShouldBe(rotation is not (90 or 180 or CellAlignment.StackedRotation));
        cells.Of(wraps with { HeightPt = 60.0 }).ShouldNotBeNull().HeightPx.ShouldBeInRange(heightPx - 1, heightPx);
        cells.Of(plain with { Cell = plain.Cell with { Value = new CellValue.Number(1234567) } })
            .ShouldBeNull("an upright number asks for no more than a line of its font");
    }

    /// <summary>
    /// A row is made for the lines the page draws (FS-03 §8.5 step 2): a line ends behind a hyphen, between two digits
    /// too, and not behind a dash.
    /// </summary>
    /// <param name="text">What the wrapped cell holds; its column has room for nine digits and a sign.</param>
    /// <param name="lines">Its lines.</param>
    [Theory]
    [InlineData("0000 1111-2222 3333", 2)]
    [InlineData("0000 1111\u20132222 3333", 3)]
    public void A_wrapped_row_has_the_height_of_the_lines_that_are_drawn(string text, int lines)
    {
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], stage),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        CellSite wrapped = plain with
        {
            WidthPt = 60.0,
            Cell = plain.Cell with { Value = TestSheets.Text("A1", text).Value },
            Format = plain.Format with { Alignment = CellAlignment.Default with { WrapText = true } },
        };

        // 34 pixels are a line of Calibri 11.
        cells.Of(wrapped).ShouldNotBeNull().HeightPx.ShouldBe(lines * 34);
    }

    /// <summary>
    /// The hyphen that stands over the edge of its line (FS-03 §8.5) takes no line of its own: with room for all but
    /// the hyphen of a word the row is two lines high and not three.
    /// </summary>
    [Fact]
    public void A_hyphen_over_the_edge_makes_a_row_no_higher()
    {
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], text),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        CellSite wrapped = plain with
        {
            WidthPt = 60.0,
            Format = plain.Format with { Alignment = CellAlignment.Default with { WrapText = true } },
        };
        int one = Height("ii");
        string full = "ii ";
        while (Height(full + "i") == one)
        {
            full += "i";
        }

        full.Length.ShouldBeGreaterThan(10);
        Height(full + "-mm").ShouldBe(2 * one);
        Height(full + "/mm").ShouldBe(3 * one, "a slash ends no line, so the word goes to the next one and is cut there");

        int Height(string words) => cells.Of(wrapped with { Cell = wrapped.Cell with { Value = new CellValue.Text(RichText.Plain(words)) } })
            .ShouldNotBeNull().HeightPx;
    }

    /// <summary>
    /// A font that nobody measured is read out of its own file, for a row as for a column: here a copy of Carlito under
    /// another name in a folder of the user's. A name no file has gets Arial's lines.
    /// </summary>
    [Fact]
    public void A_font_the_table_does_not_hold_has_the_lines_of_its_own_file()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("rendlio-own-font-");
        try
        {
            byte[] file = GridFonts.Font("Calibri", "Carlito").FontBytes.ToArray();
            byte[] name = Encoding.BigEndianUnicode.GetBytes("Carlito");
            byte[] another = Encoding.BigEndianUnicode.GetBytes("Carlotz");
            for (int at = file.AsSpan().IndexOf(name); at >= 0; at = file.AsSpan().IndexOf(name))
            {
                another.CopyTo(file, at);
            }

            File.WriteAllBytes(Path.Combine(folder.FullName, "own.ttf"), file);

            LayoutFixtureRunResult parse = Parse();
            var report = new ReportBuilder(LayoutEngineRun.Messages);
            var fonts = new FontResolver(new FontResolverOptions { FontDirectories = [folder.FullName] }, report);
            using var text = TextStage.Create();
            LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], text) with
            {
                Fonts = fonts,
                Styles = TestSheets.Styles([TestSheets.Xf()], fonts: [Named("Carlotz"), Named("No Such Family")]),
            };
            using var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, parse.Workbook.DateSystem, report);
            var at20 = ReportLocation.ForSheet("Sheet1");

            // 20 pt: a line of Calibri, whose measures Carlito has, and one of Arial.
            cells.Line(0, at20).ShouldNotBeNull().HeightPx.ShouldBeInRange(LinePx("Calibri") - 1, LinePx("Calibri") + 1);
            cells.Line(1, at20).ShouldNotBeNull().HeightPx.ShouldBe(LinePx("Arial"));
            cells.Line(0, drawnAt: null).ShouldNotBeNull().HeightPx.ShouldBe(LinePx("Arial"), "nothing is written in it, so it is not resolved");
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        static int LinePx(string family) => ExcelFonts.Of(new FontKey(family, Bold: false, Italic: false)).Line(20.0).HeightPx;
        static FontRecord Named(string family) => FontRecord.Default with { Name = family, SizePt = 20.0 };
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
