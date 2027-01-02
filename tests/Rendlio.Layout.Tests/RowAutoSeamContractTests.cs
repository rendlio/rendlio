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
        (cells.Of(wraps with { HeightPt = 15.0 }) is null || cells.Of(wraps with { HeightPt = 15.0 }) == AutoHeightCell.Nothing).ShouldBe(rotation is not (90 or 180 or CellAlignment.StackedRotation));
        cells.Of(wraps with { HeightPt = 60.0 }).ShouldNotBeNull().HeightPx.ShouldBeInRange(heightPx - 1, heightPx);
        cells.Of(plain with { Cell = plain.Cell with { Value = new CellValue.Number(1234567) } })
            .ShouldBeNull("an upright number asks for no more than a line of its font");
    }

    /// <summary>
    /// Stacked letters ask for a line of their own run each, whatever the cell's font is, and an accounting underline for its
    /// room below each letter that has it. The heights are Excel's for Hgx12 in Calibri 11, in display pixels.
    /// </summary>
    /// <param name="cell">The underline of the cell's font.</param>
    /// <param name="stated">Whether the first three letters state a font of their own, without an underline.</param>
    /// <param name="sizePt">The size the last two state; 0 where the text is one run.</param>
    /// <param name="last">The underline the last two state.</param>
    /// <param name="heightPx">The height Excel gives the row.</param>
    [Theory]
    [InlineData(UnderlineKind.None, false, 0.0, UnderlineKind.None, 172)]
    [InlineData(UnderlineKind.SingleAccounting, false, 0.0, UnderlineKind.None, 202)]
    [InlineData(UnderlineKind.DoubleAccounting, false, 0.0, UnderlineKind.None, 187)]
    [InlineData(UnderlineKind.SingleAccounting, false, 11.0, UnderlineKind.None, 190)]
    [InlineData(UnderlineKind.SingleAccounting, true, 11.0, UnderlineKind.None, 172)]
    [InlineData(UnderlineKind.None, true, 18.0, UnderlineKind.None, 212)]
    [InlineData(UnderlineKind.None, true, 11.0, UnderlineKind.SingleAccounting, 184)]
    public void Each_stacked_letter_asks_for_a_line_of_its_own_run(
        UnderlineKind cell, bool stated, double sizePt, UnderlineKind last, int heightPx)
    {
        RichText text = sizePt == 0.0
            ? RichText.Plain("Hgx12")
            : new RichText([new RichRun("Hgx", stated ? Own(11.0, UnderlineKind.None) : null), new RichRun("12", Own(sizePt, last))]);

        Asked(text, cell, CellAlignment.StackedRotation).ShouldBe(heightPx);

        static RunProperties Own(double sizePt, UnderlineKind underline) => new("Calibri", sizePt, false, false, underline, false, null, null, null);
    }

    /// <summary>A slanted text with an accounting underline asks for the room of the line, which leans with it.</summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="morePx">What the line adds in Excel to the row of eight letters, in display pixels.</param>
    [Theory]
    [InlineData(45, 5)]
    [InlineData(135, 5)]
    [InlineData(90, 0)]
    [InlineData(180, 0)]
    public void A_slanted_text_asks_for_the_room_of_its_accounting_underline(int rotation, int morePx)
    {
        var text = RichText.Plain("abcdefgh");

        (Asked(text, UnderlineKind.SingleAccounting, rotation) - Asked(text, UnderlineKind.None, rotation)).ShouldBeInRange(Math.Max(0, morePx - 1), morePx);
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
            Grid = plain.Grid with { Cols = [plain.Grid.Cols[0] with { WidthPt = 60.0 }] },
            Cell = plain.Cell with { Value = TestSheets.Text("A1", text).Value },
            Format = plain.Format with { Alignment = CellAlignment.Default with { WrapText = true } },
        };

        // 34 pixels are a line of Calibri 11.
        cells.Of(wrapped).ShouldNotBeNull().HeightPx.ShouldBe(lines * 34);
    }

    /// <summary>
    /// A row without a height of its own is as high as the lines of a turned or a stacked text need that stand side by side
    /// in the column. The heights are Excel's, in pixels of the display, for Calibri 11 in columns of 5, 10, 20 and 40
    /// characters.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="text">What it holds, which wraps.</param>
    /// <param name="heightsPx">How high Excel makes the row in each of the four columns.</param>
    [Theory]
    [InlineData(90, "Turned to the left, wrapped", new[] { 310, 117, 65, 38 })]
    [InlineData(90, "one\ntwo longer\nthree", new[] { 34, 126, 52, 34 })]
    [InlineData(90, "Number of guests in the house on the last night", new[] { 525, 201, 107, 48 })]
    [InlineData(180, "Turned to the left, wrapped", new[] { 310, 117, 65, 38 })]
    [InlineData(180, "Total", new[] { 65, 34, 34, 34 })]
    [InlineData(CellAlignment.StackedRotation, "Turned to the left, wrapped", new[] { 917, 307, 171, 70 })]
    [InlineData(CellAlignment.StackedRotation, "one\ntwo longer\nthree", new[] { 36, 341, 103, 70 })]
    [InlineData(CellAlignment.StackedRotation, "Number of guests in the house on the last night", new[] { 952, 544, 273, 138 })]
    [InlineData(CellAlignment.StackedRotation, "Total", new[] { 171, 69, 36, 36 })]
    [InlineData(45, "Turned to the left, wrapped", new[] { 34, 34, 34, 34 })]
    [InlineData(45, "one\ntwo longer\nthree", new[] { 34, 34, 34, 34 })]
    [InlineData(10, "Number of guests in the house on the last night", new[] { 34, 34, 34, 34 })]
    public void A_turned_text_that_wraps_asks_for_what_its_lines_need_side_by_side(int rotation, string text, int[] heightsPx)
    {
        ArgumentNullException.ThrowIfNull(heightsPx);
        double[] widthsPt = [28.2, 56.4, 112.8, 225.65];
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], stage),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);

        for (int column = 0; column < widthsPt.Length; column++)
        {
            int height = cells.Of(plain with
            {
                WidthPt = widthsPt[column],
                Cell = plain.Cell with { Value = TestSheets.Text("A1", text).Value },
                Format = plain.Format with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = true } },
            }).ShouldNotBeNull().HeightPx;

            // No row is lower than a line, 34 pixels, or higher than Excel's highest, whatever its cells ask for.
            Math.Clamp(height, 34, RowAutoHeight.MaxRowPx).ShouldBeInRange(heightsPx[column] - 8, heightsPx[column] + 8, $"column {column + 1}");
        }
    }

    /// <summary>
    /// At a slant a cell that wraps asks for nothing, whatever it holds and however large its letters are. At a right angle a
    /// text whose line feeds alone make more lines than the column holds asks for the longest of them, and a number for itself.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="number">Whether it holds a number.</param>
    /// <param name="lowestPx">The least it asks for, in pixels of the display.</param>
    [Theory]
    [InlineData(45, false, 0)]
    [InlineData(135, false, 0)]
    [InlineData(20, true, 0)]
    [InlineData(90, false, 30)]
    [InlineData(90, true, 95)]
    [InlineData(180, true, 95)]
    public void A_cell_that_wraps_at_a_slant_asks_for_nothing(int rotation, bool number, int lowestPx)
    {
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], stage),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        var large = new RunProperties(null, 22.0, null, null, null, null, null, null, null);
        AutoHeightCell asked = cells.Of(plain with
        {
            WidthPt = 60.0,
            Cell = plain.Cell with
            {
                Value = number
                    ? TestSheets.Number("A1", 1234567.0).Value
                    : new CellValue.Text(new RichText([new RichRun("a\nb\nc\nd\ne\nf\ng\nh", large)])),
            },
            Format = plain.Format with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = true } },
        }).ShouldNotBeNull();

        (asked == AutoHeightCell.Nothing).ShouldBe(lowestPx == 0);
        asked.HeightPx.ShouldBeInRange(lowestPx, lowestPx + 20);
    }

    /// <summary>
    /// How many lines a column has room for goes by the cell's own font, and a column too narrow for one makes no row
    /// higher (FS-03 §3.2). Excel's answers for 24 letters, printed in columns of 26 to 130 pixels of the display.
    /// </summary>
    /// <param name="family">The font.</param>
    /// <param name="sizePt">Its size.</param>
    /// <param name="stacked">Whether the letters are stacked; at a right angle otherwise.</param>
    /// <param name="fromPx">The narrowest columns with room for one line, for two and so on.</param>
    /// <param name="heightsPx">How high the row is from each of them on.</param>
    [Theory]
    [InlineData("Calibri", 11.0, true, new[] { 45, 80, 114 }, new[] { 815, 409, 273 })]
    [InlineData("Calibri", 11.0, false, new[] { 43, 78, 112 }, new[] { 277, 143, 99 })]
    [InlineData("Arial", 10.0, true, new[] { 40, 70, 98, 128 }, new[] { 696, 349, 233, 175 })]
    [InlineData("Arial", 10.0, false, new[] { 38, 68, 96, 126 }, new[] { 277, 143, 99, 77 })]
    [InlineData("Calibri", 8.0, true, new[] { 34, 59, 84, 110 }, new[] { 600, 301, 201, 151 })]
    [InlineData("Calibri", 8.0, false, new[] { 32, 57, 82, 108 }, new[] { 201, 104, 73, 57 })]
    [InlineData("Times New Roman", 14.0, true, new[] { 55, 98 }, new[] { 953, 504 })]
    [InlineData("Times New Roman", 14.0, false, new[] { 53, 96 }, new[] { 400, 205 })]
    public void A_column_has_room_for_as_many_turned_lines_as_in_Excel(
        string family,
        double sizePt,
        bool stacked,
        int[] fromPx,
        int[] heightsPx)
    {
        ArgumentNullException.ThrowIfNull(fromPx);
        ArgumentNullException.ThrowIfNull(heightsPx);
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], stage) with
        {
            Styles = TestSheets.Styles([CellFormat.Default], fonts: [FontRecord.Default with { Name = family, SizePt = sizePt }]),
        };
        using var cells = new AutoHeightCells(
            inputs,
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        var printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        CellSite plain = Site(parse);
        CellFormat format = CellFormat.Default with
        {
            Alignment = CellAlignment.Default with { TextRotation = stacked ? CellAlignment.StackedRotation : 90, WrapText = true },
        };
        int[] widths = [.. Enumerable.Range(13, 53).Select(static half => half * 2), .. Enumerable.Range(13, 17).Select(static half => (half * 2) + 1)];

        foreach (int width in widths)
        {
            int asked = cells.Of(plain with
            {
                WidthPt = Enumerable.Range(1, 10_000).Select(static step => step / 100.0).First(points => printed.ColumnPx(points) == width),
                Cell = plain.Cell with { Value = TestSheets.Text("A1", new string('x', 24)).Value },
                Format = format,
            }).ShouldNotBeNull().HeightPx;

            int height = Math.Min(asked, RowAutoHeight.MaxRowPx);
            int room = fromPx.Count(from => from <= width);
            if (room == 0)
            {
                height.ShouldBeLessThanOrEqualTo(44, $"{width} pixels");
            }
            else
            {
                height.ShouldBeInRange(heightsPx[room - 1] - 6, heightsPx[room - 1] + 6, $"{width} pixels");
            }
        }
    }

    /// <summary>What a heading asks for beside its length goes by the size of its letters. Excel's heights of <c>Heading</c>.</summary>
    /// <param name="family">The font.</param>
    /// <param name="sizePt">Its size.</param>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    /// <param name="heightPx">The height Excel gives the row, in pixels of the display.</param>
    [Theory]
    [InlineData("Calibri", 8.0, 45, 66.6)]
    [InlineData("Calibri", 28.0, 45, 225.1)]
    [InlineData("Calibri", 28.0, 90, 240.0)]
    [InlineData("Times New Roman", 28.0, 45, 228.2)]
    [InlineData("Times New Roman", 28.0, 90, 243.1)]
    [InlineData("Arial", 28.0, 45, 239.1)]
    [InlineData("Arial", 28.0, 90, 263.0)]
    public void A_turned_heading_in_large_letters_has_more_room_round_it(string family, double sizePt, int rotation, double heightPx)
    {
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], stage) with
            {
                Styles = TestSheets.Styles([CellFormat.Default], fonts: [FontRecord.Default with { Name = family, SizePt = sizePt }]),
            },
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);

        double asked = cells.Of(plain with
        {
            Cell = plain.Cell with { Value = TestSheets.Text("A1", "Heading").Value },
            Format = CellFormat.Default with { Alignment = CellAlignment.Default with { TextRotation = rotation } },
        }).ShouldNotBeNull().HeightPx;

        asked.ShouldBeInRange(heightPx * 0.975, heightPx * 1.025);
    }

    /// <summary>The highest of its fonts counts for the letters of a stacked text, the one of the cell among them.</summary>
    [Fact]
    public void A_stacked_text_that_wraps_counts_its_letters_by_the_highest()
    {
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        using var cells = new AutoHeightCells(
            LayoutEngineRun.Inputs(parse, [], stage),
            LayoutEngineRun.Options.Culture,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        var large = new RunProperties(null, 22.0, null, null, null, null, null, null, null);
        int Height(params RichRun[] runs) => cells.Of(plain with
        {
            WidthPt = 45.0,
            Cell = plain.Cell with { Value = new CellValue.Text(new RichText(runs)) },
            Format = plain.Format with { Alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation, WrapText = true } },
        }).ShouldNotBeNull().HeightPx;

        int one = Height(new RichRun("one line", null));
        Height(new RichRun("one ", null), new RichRun("line", large)).ShouldBeGreaterThan(one + 100);
        Height(new RichRun("one ", large), new RichRun("line", null)).ShouldBe(Height(new RichRun("one ", null), new RichRun("line", large)));

        // More line feeds than columns that have room: the height of one letter, whatever the text.
        Height(new RichRun("one\nli\nne", null)).ShouldBe(Height(new RichRun("o", null)));
        Height(new RichRun("o", null)).ShouldBe(36);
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
    /// What may not print is measured alike, in a font that nobody has too, and neither the report nor the document's fonts hear
    /// of it. It ends with the measurement it belongs to.
    /// </summary>
    [Fact]
    public void What_is_measured_unreported_leaves_no_trace()
    {
        LayoutFixtureRunResult parse = Parse();
        using var text = TextStage.Create();
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], text) with
        {
            Styles = TestSheets.Styles([TestSheets.Xf()], fonts: [FontRecord.Default with { Name = "No Such Family", SizePt = 20.0 }]),
        };
        var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, parse.Workbook.DateSystem, text.Report);
        CellSite plain = Site(parse);
        CellSite wrapped = plain with
        {
            WidthPt = 60.0,
            Cell = plain.Cell with { Value = TestSheets.Text("A1", "a text of some words").Value },
            Format = plain.Format with { Alignment = CellAlignment.Default with { WrapText = true } },
        };
        var place = ReportLocation.ForSheet("Sheet1");
        IReadOnlyList<ResolvedFont> before = text.Fonts.Faces;

        IAutoHeightCells unreported = cells.Unreported;
        AutoHeightCell? asked = unreported.Of(wrapped);
        ExcelLine? line = unreported.Line(0, place);

        unreported.ShouldBeSameAs(cells.Unreported);
        text.Fonts.Faces.Count.ShouldBe(before.Count);
        Missing().ShouldBeEmpty();

        cells.Of(wrapped).ShouldBe(asked.ShouldNotBeNull());
        cells.Line(0, place).ShouldBe(line.ShouldNotBeNull());
        Missing().ShouldBe(["No Such Family"]);

        cells.Dispose();
        Should.Throw<ObjectDisposedException>(() => unreported.Of(wrapped));
        Should.Throw<ObjectDisposedException>(() => cells.Unreported);

        IReadOnlyList<string> Missing() => text.Report.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            [],
            ReportMode.Diagnose,
            0,
            FormulaReport.None,
            Timings.Zero)).Fonts.Missing;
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

    /// <summary>What a text in Calibri 11 asks of its row.</summary>
    private static int Asked(RichText text, UnderlineKind underline, int rotation)
    {
        LayoutFixtureRunResult parse = Parse();
        using var stage = TextStage.Create();
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, [], stage) with
        {
            Styles = TestSheets.Styles([CellFormat.Default], fonts: [FontRecord.Default with { Name = "Calibri", SizePt = 11.0, Underline = underline }]),
        };
        using var cells = new AutoHeightCells(
            inputs, LayoutEngineRun.Options.Culture, parse.Workbook.DateSystem, new ReportBuilder(LayoutEngineRun.Messages));
        CellSite plain = Site(parse);
        return cells.Of(plain with
        {
            WidthPt = 200.0,
            Cell = plain.Cell with { Value = new CellValue.Text(text) },
            Format = CellFormat.Default with { Alignment = CellAlignment.Default with { TextRotation = rotation } },
        }).ShouldNotBeNull().HeightPx;
    }
}
