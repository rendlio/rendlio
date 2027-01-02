using System.Globalization;
using System.IO.Compression;
using Rendlio.Charts;
using Rendlio.Ir;
using Rendlio.Report;
using static Rendlio.Engine.Tests.WorkbookCalculationTests;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-05 §2: a chart shows the cells it names, in every workbook, as Excel draws it (measured with Excel 16.0.20625,
/// 2027-01-01, on workbooks of openpyxl, XlsxWriter and Excel itself). What the file keeps of the cells counts only
/// where they have nothing to say.
/// </summary>
public sealed class ChartCellsTests
{
    /// <summary>Three months in A2:A4 and three shares in B2:B4, each in its number format, with their headings.</summary>
    private const string Shares = """
        <row r="1"><c r="A1" t="str"><v>Month</v></c><c r="B1" t="str"><v>Share</v></c></row>
        <row r="2"><c r="A2" s="2"><v>46054</v></c><c r="B2" s="1"><v>0.35</v></c></row>
        <row r="3"><c r="A3" s="2"><v>46082</v></c><c r="B3" s="1"><v>0.5</v></c></row>
        <row r="4"><c r="A4" s="2"><v>46113</v></c><c r="B4" s="1"><v>0.25</v></c></row>
        """;

    /// <summary>What another program wrote beside a reference: nothing, or a copy that is not what the cells show.</summary>
    private const string Nothing = "";
    private const string Old = """<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="1"/><c:pt idx="0"><c:v>99</c:v></c:pt></c:numCache>""";
    private const string OldText = """<c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>old</c:v></c:pt></c:strCache>""";

    private const string ManualCalculation = """<calcPr calcId="191029" calcMode="manual"/>""";

    [Theory]
    [InlineData("", "", Nothing, Nothing)]
    [InlineData("", """<calcPr calcId="124519" fullCalcOnLoad="1"/>""", Nothing, Nothing)]
    [InlineData("""<fileVersion appName="xl" lastEdited="4" lowestEdited="4" rupBuild="4505"/>""", """<calcPr calcId="124519" fullCalcOnLoad="1"/>""", Old, OldText)]
    [InlineData(WorkbookCalculationTests.Version, WorkbookCalculationTests.Calculation, Old, OldText)]
    [InlineData(WorkbookCalculationTests.Version, ManualCalculation, Old, OldText)]
    public void A_chart_shows_its_cells_whoever_saved_the_workbook(string version, string calculation, string copy, string textCopy)
    {
        string chart = Chart(
            Series("S!$B$1", "S!$A$2:$A$4", "S!$B$2:$B$4", copy, textCopy),
            title: $"<c:title><c:tx><c:strRef><c:f>S!$B$1</c:f>{textCopy}</c:strRef></c:tx></c:title>");
        string frame = ChartFrame.Replace("cx=\"900000\" cy=\"400000\"", "cx=\"3600000\" cy=\"2160000\"", StringComparison.Ordinal);
        byte[] package = Package(Shares, calculation, chart, version: version, drawing: frame);

        ChartSpace drawn = Load(package, RecalcMode.Auto).Loaded.Charts.Values.ShouldHaveSingleItem();

        ChartSeries series = drawn.PlotArea.Plots[0].Series.ShouldHaveSingleItem();
        series.Name.ShouldBe("Share");
        drawn.Title!.Runs.ShouldHaveSingleItem().Text.ShouldBe("Share");
        series.Values!.FormatCode.ShouldBe("0%");
        Points(series.Values).ShouldBe("0:0.35 1:0.5 2:0.25");
        series.Categories!.FormatCode.ShouldBe("m/d/yyyy");
        Points(series.Categories).ShouldBe("0:46054 1:46082 2:46113");

        using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated);
        run.Report.Warnings.ShouldNotContain(static one => one.Code == ChartWarnings.SeriesHasNoCache);
        string.Join(' ', run.Report.Features.Where(static one => one.Id.StartsWith("F-CHT-", StringComparison.Ordinal)
            || one.Id.StartsWith("F-REC-", StringComparison.Ordinal)).Select(static one => one.Id + one.Detail)).ShouldBeEmpty();
    }

    /// <summary>
    /// The cells of most charts stand on another sheet than the chart. They are read there whether that sheet is printed or not,
    /// because it is hidden or was not asked for.
    /// </summary>
    [Theory]
    [InlineData("visible", null, 2)]
    [InlineData("visible", "S", 1)]
    [InlineData("hidden", null, 1)]
    [InlineData("veryHidden", "S", 1)]
    public void The_cells_can_stand_on_a_sheet_that_does_not_print(string state, string? asked, int pages)
    {
        string axes = AxesWithoutFormat.Replace("<c:axPos", "<c:delete val=\"0\"/><c:axPos", StringComparison.Ordinal);
        string chart = Chart(Series("Data!$B$1", "Data!$A$2:$A$4", "Data!$B$2:$B$4", Nothing, Nothing), axes);
        string frame = ChartFrame.Replace("cx=\"900000\" cy=\"400000\"", "cx=\"3600000\" cy=\"2160000\"", StringComparison.Ordinal);
        byte[] package = Changed(
            Package("<row r=\"1\"/>", chart: chart, drawing: frame),
            ("xl/workbook.xml", text => text.Replace(
                "</sheets>", $"""<sheet name="Data" sheetId="2" state="{state}" r:id="rId3"/></sheets>""", StringComparison.Ordinal)),
            ("xl/_rels/workbook.xml.rels", static text => text.Replace(
                "</Relationships>",
                """
                <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/></Relationships>
                """,
                StringComparison.Ordinal)),
            ("[Content_Types].xml", static text => text.Replace(
                "</Types>",
                """
                <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>
                """,
                StringComparison.Ordinal)),
            ("xl/worksheets/sheet2.xml", static _ => $"""
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{Shares}</sheetData></worksheet>
                """));
        using var directory = new OutputDirectory();
        string path = directory.PathTo("in.xlsx");
        File.WriteAllBytes(path, package);

        using ConversionRunResult run = ConversionRun.Run(
            asked is null ? null : ConversionRun.Options() with { Sheets = [asked] }, emitIr: true, path: path);

        IReadOnlyList<IrPage> printed = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages;
        printed.Count.ShouldBe(pages);
        List<string> words = [.. printed[0].Ops.OfType<IrTextOp>().Select(static op => op.Unicode)];
        words.Where(static text => text.Contains('/', StringComparison.Ordinal)).ShouldBe(["2/1/2026", "3/1/2026", "4/1/2026"]);
        words.ShouldContain("60%");
        run.Report.Warnings.ShouldNotContain(static one => one.Code == ChartWarnings.SeriesHasNoCache);
    }

    /// <summary>The cells of a chart are found in a sheet whose rows and cells stand in no order, which no Excel writes.</summary>
    [Fact]
    public void Rows_and_cells_may_stand_in_any_order()
    {
        const string rows = """
            <row r="4"><c r="B4" s="1"><v>0.25</v></c><c r="A4" s="2"><v>46113</v></c></row>
            <row r="2"><c r="B2" s="1"><v>0.35</v></c><c r="A2" s="2"><v>46054</v></c></row>
            <row r="1"><c r="B1" t="str"><v>Share</v></c></row>
            <row r="3"><c r="C3"><v>7</v></c><c r="A3" s="2"><v>46082</v></c><c r="B3" s="1"><v>0.5</v></c></row>
            """;

        ChartSeries series = Drawn(rows, Series("S!$B$1", "S!$A$2:$A$4", "S!$B$2:$B$4", Nothing, Nothing), Calculation).ShouldHaveSingleItem();

        series.Name.ShouldBe("Share");
        (Points(series.Values), series.Values!.FormatCode).ShouldBe(("0:0.35 1:0.5 2:0.25", "0%"));
        (Points(series.Categories), series.Categories!.FormatCode).ShouldBe(("0:46054 1:46082 2:46113", "m/d/yyyy"));
    }

    /// <summary>
    /// A hidden column takes its point with it and no other, however the file writes the spans: up to the last column of a sheet,
    /// side by side, or one within another. The chart goes over B2:E2.
    /// </summary>
    [Theory]
    [InlineData("1-1 6-16384", "0:1 1:2 2:3 3:4")]
    [InlineData("5-16384", "0:1 1:2 2:3")]
    [InlineData("3-3", "0:1 1:3 2:4")]
    [InlineData("3-3 4-4", "0:1 1:4")]
    [InlineData("3-5 4-4", "0:1")]
    [InlineData("2-5", null)]
    public void Only_the_points_of_hidden_columns_are_left_out(string hidden, string? expected)
    {
        string columns = string.Concat(hidden.Split(' ').Select(static span => span.Split('-'))
            .Select(static span => $"""<col min="{span[0]}" max="{span[1]}" hidden="1"/>"""));
        byte[] package = Changed(
            Package(
                """<row r="2"><c r="B2"><v>1</v></c><c r="C2"><v>2</v></c><c r="D2"><v>3</v></c><c r="E2"><v>4</v></c></row>""",
                Calculation,
                Chart(Series(null, null, "S!$B$2:$E$2", Nothing, Nothing)),
                version: WorkbookCalculationTests.Version),
            ("xl/worksheets/sheet1.xml", text => text.Replace("<sheetData>", $"<cols>{columns}</cols><sheetData>", StringComparison.Ordinal)));

        IReadOnlyList<ChartSeries> series = Load(package, RecalcMode.Off).Loaded.Charts.Values.Single().PlotArea.Plots[0].Series;

        series.Select(static one => Points(one.Values)).ShouldBe(expected is null ? [] : [expected]);
    }

    /// <summary>
    /// A formula without a result has nothing to show here, and Excel would calculate it: the copy is the better answer.
    /// Where calculation is set to manual Excel leaves the cell empty, and a chart has 0 there.
    /// </summary>
    [Theory]
    [InlineData("<f>A1*2</f>", Calculation, Old, "0:99")]
    [InlineData("<f>A1*2</f>", Calculation, Nothing, "0:3 2:5")]
    [InlineData("<f>A1*2</f>", ManualCalculation, Old, "0:3 1:0 2:5")]
    [InlineData("<f>A1*2</f><v>7</v>", Calculation, Old, "0:3 1:7 2:5")]
    public void A_copy_stands_in_for_a_formula_without_a_result(string formula, string calculation, string copy, string expected)
    {
        string rows = $"""
            <row r="2"><c r="B2"><v>3</v></c></row><row r="3"><c r="B3">{formula}</c></row><row r="4"><c r="B4"><v>5</v></c></row>
            """;

        ChartSeries series = Drawn(rows, Series("S!$B$3", null, "S!$B$2:$B$4", copy, OldText), calculation).ShouldHaveSingleItem();

        Points(series.Values).ShouldBe(expected);
        series.Name.ShouldBe(calculation == ManualCalculation ? "" : formula.Contains("<v>", StringComparison.Ordinal) ? "7" : "old");
    }

    /// <summary>And among days it is no day, so that they are names like any other.</summary>
    [Theory]
    [InlineData("<f>A1+2</f>", AxisKind.Category, "0:2/1/2026 2:4/1/2026")]
    [InlineData("", AxisKind.Date, "0:46054 2:46113")]
    public void A_day_that_nobody_calculated_makes_names_of_the_others(string formula, AxisKind kind, string expected)
    {
        string rows = $"""
            <row r="2"><c r="A2" s="2"><v>46054</v></c><c r="B2"><v>3</v></c></row>
            <row r="3"><c r="A3" s="2">{formula}</c><c r="B3"><v>4</v></c></row>
            <row r="4"><c r="A4" s="2"><v>46113</v></c><c r="B4"><v>5</v></c></row>
            """;
        string chart = Chart(
            Series(null, "S!$A$2:$A$4", "S!$B$2:$B$4", Old, OldText),
            """<c:catAx><c:axId val="1"/><c:crossAx val="2"/></c:catAx><c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx>""");

        PlotArea drawn = Load(Package(rows, ManualCalculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea;

        Points(drawn.Plots[0].Series.ShouldHaveSingleItem().Categories).ShouldBe(expected);
        drawn.Axes[0].Kind.ShouldBe(kind);
    }

    /// <summary>Without a copy and without a result there are no data, and the report says so (W4001).</summary>
    [Fact]
    public void Formulas_that_nobody_calculated_are_no_data()
    {
        string chart = Chart(Series(null, null, "S!$B$2", Nothing, Nothing));
        byte[] package = Package("""<c r="B2"><f>A1*2</f></c>""", Calculation, chart, drawing: ChartFrame, version: WorkbookCalculationTests.Version);

        Load(package, RecalcMode.Off).Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem().Values!.HasCache.ShouldBeFalse();
        using ConversionRunResult run = Convert(package, RecalcMode.Off, Calculated);
        run.Report.Warnings.ShouldContain(static one => one.Code == ChartWarnings.SeriesHasNoCache);
        run.Report.Result.ExitCode.ShouldBe(1);
    }

    /// <summary>XlsxWriter writes 0 for the result of each formula, which says nothing about the cells.</summary>
    [Theory]
    [InlineData("", "0:99")]
    [InlineData(WorkbookCalculationTests.Version, "0:0 1:0")]
    public void Zeros_for_every_formula_are_no_points(string version, string expected)
    {
        const string rows = """<row r="2"><c r="B2"><f>1</f><v>0</v></c></row><row r="3"><c r="B3"><f>2</f><v>0</v></c></row>""";

        Points(Drawn(rows, Series(null, null, "S!$B$2:$B$3", Old, Nothing), Calculation, version, mode: RecalcMode.Off)
            .ShouldHaveSingleItem().Values).ShouldBe(expected);
    }

    /// <summary>
    /// A name, or the names of the categories, whose reference is none is dropped where no other series of the chart has one
    /// that leads to cells or is written out. Else each keeps its copy.
    /// </summary>
    [Theory]
    [InlineData("S!#REF!", null, null)]
    [InlineData("S!#REF!", "S!#REF!", null)]
    [InlineData("S!#REF!", "S!$B$1", "old")]
    [InlineData("S!#REF!", "[0]!Gone", "old")]
    [InlineData("S!#REF!", "=written", "old")]
    [InlineData("Share", null, null)]
    public void Names_that_lead_nowhere_are_dropped_together(string first, string? second, string? expected)
    {
        string other = second is null ? Series(null, null, "S!$B$2:$B$4", Old, Nothing)
            : second == "=written" ? Series(null, null, "S!$B$2:$B$4", Old, Nothing).Replace("<c:val>",
                """<c:cat><c:strLit><c:ptCount val="1"/><c:pt idx="0"><c:v>own</c:v></c:pt></c:strLit></c:cat><c:val>""", StringComparison.Ordinal)
                .Replace("<c:cat>", "<c:tx><c:v>own</c:v></c:tx><c:cat>", StringComparison.Ordinal)
            : Series(second, second, "S!$B$2:$B$4", Old, OldText);

        IReadOnlyList<ChartSeries> series = Drawn(Shares, Series(first, first, "S!$B$2:$B$4", Old, OldText) + other, Calculation);

        series.Count.ShouldBe(2);
        series[0].Name.ShouldBe(expected);
        Points(series[0].Categories).ShouldBe(expected is null ? null : "0:old");
    }

    /// <summary>The x values of a scatter are no names: they keep their copy.</summary>
    [Fact]
    public void Numbers_of_a_scatter_that_lead_nowhere_keep_their_copy()
    {
        string series = Series(null, "S!#REF!", "S!$B$2:$B$4", Old, Old).Replace("c:cat>", "c:xVal>", StringComparison.Ordinal)
            .Replace("c:val>", "c:yVal>", StringComparison.Ordinal);
        string chart = Chart(series).Replace("c:barChart", "c:scatterChart", StringComparison.Ordinal).Replace("""<c:barDir val="col"/>""", "", StringComparison.Ordinal);

        ChartSeries drawn = Load(Package(Shares, Calculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem();

        Points(drawn.XValues).ShouldBe("0:99");
        Points(drawn.YValues).ShouldBe("0:0.35 1:0.5 2:0.25");
    }

    /// <summary>
    /// A series is left out, in the legend as well, where all its cells are hidden and where its values lead nowhere and have
    /// no copy. Over a sheet that is not there it stays, and nothing of it is drawn.
    /// </summary>
    [Theory]
    [InlineData("S!$D$2:$D$4", Old, null)]
    [InlineData("S!$C$2:$D$4", Old, "0:1 1:2 2:3")]
    [InlineData("S!#REF!", Nothing, null)]
    [InlineData("S!#REF!", Old, "0:99")]
    [InlineData("[0]!Gone", Nothing, null)]
    [InlineData("[0]!Gone", Old, "0:99")]
    [InlineData("Gone!$B$2:$B$4", Old, "")]
    [InlineData("Gone!$B$2:$B$4", Nothing, "")]
    [InlineData("{1,2}", Old, "0:99", true)]
    [InlineData("{1,2}", Nothing, "", true)]
    public void A_series_whose_values_are_not_there_is_left_out(string values, string copy, string? expected, bool isToldOf = false)
    {
        const string rows = """
            <row r="2"><c r="C2"><v>1</v></c><c r="D2"><v>7</v></c></row><row r="3"><c r="C3"><v>2</v></c><c r="D3"><v>7</v></c></row>
            <row r="4"><c r="C4"><v>3</v></c><c r="D4"><v>7</v></c></row>
            """;
        string chart = Chart(Series(null, null, "S!$C$2:$C$4", Nothing, Nothing) + Series("S!$C$2", null, values, copy, OldText));

        (LoadedWorkbook loaded, CompatibilityReport report) = Load(
            Package(rows, chart: chart, hiddenColumn: 4, drawing: ChartFrame), RecalcMode.Auto);

        IReadOnlyList<ChartSeries> series = loaded.Charts.Values.Single().PlotArea.Plots[0].Series;
        Points(series[0].Values).ShouldBe("0:1 1:2 2:3");
        series.Count.ShouldBe(expected is null ? 1 : 2);
        if (expected is not null)
        {
            Points(series[1].Values).ShouldBe(expected);
        }

        KeptCopies(report).Count.ShouldBe(isToldOf ? 1 : 0);
        KeptCopies(Load(Package(rows, Calculation, chart, hiddenColumn: 4, version: WorkbookCalculationTests.Version, drawing: ChartFrame), RecalcMode.Auto).Report)
            .ShouldBeEmpty("Excel made the copy from these cells");
    }

    /// <summary>
    /// Whether an axis is one of time the categories of the first series say, unless the file says <c>c:auto</c> 0: all of them
    /// are numbers that are written as dates. The element it is written in counts for nothing. What a category axis
    /// passes over, a date axis counts in its days, months or years. A cell that begins with ~ has no format.
    /// </summary>
    [Theory]
    [InlineData("catAx", "1", "d mmm", "46054 46082 46113", true)]
    [InlineData("catAx", null, "yyyy", "46054 46082 46113", true)]
    [InlineData("catAx", "1", "General;General;d", "46054 46082 46113", true)]
    [InlineData("catAx", "1", "mmm yyyy h:mm", "46054 - #N/A 46113", true)]
    [InlineData("catAx", "1", "d mmm", "46054 - ~#N/A 46113", true)]
    [InlineData("catAx", "1", "d mmm", "46054 #DIV/0! 46113", true)]
    [InlineData("catAx", "1", "d mmm", "46054 ~#DIV/0! 46113", false)]
    [InlineData("catAx", "0", "d mmm", "46054 46082 46113", false)]
    [InlineData("catAx", "1", "h:mm", "46054 46082 46113", false)]
    [InlineData("catAx", "1", "[h]:mm:ss", "46054 46082 46113", false)]
    [InlineData("catAx", "1", "General", "46054 46082 46113", false)]
    [InlineData("catAx", "1", "\"day\" 0", "46054 46082 46113", false)]
    [InlineData("catAx", "1", "d mmm", "46054 x 46113", false)]
    [InlineData("catAx", "1", "d mmm", "- - -", false)]
    [InlineData("dateAx", "1", "d mmm", "46054 46082 46113", true)]
    [InlineData("dateAx", "1", "General", "46054 46082 46113", false)]
    [InlineData("dateAx", null, "d mmm", "a b c", false)]
    [InlineData("dateAx", "0", "General", "46054 46082 46113", true)]
    [InlineData("dateAx", "0", "d mmm", "a b c", true)]
    public void The_categories_say_whether_an_axis_is_one_of_time(string element, string? auto, string format, string cells, bool isOfTime)
    {
        string rows = string.Concat(cells.Split(' ').Select(static (cell, at) => $"""
            <row r="{at + 2}">{(cell == "-" ? "" : char.IsDigit(cell[0]) ? $"<c r=\"A{at + 2}\" s=\"1\"><v>{cell}</v></c>"
                : $"<c r=\"A{at + 2}\" s=\"{(cell[0] == '~' ? 0 : 1)}\" t=\"{(cell.Contains('#', StringComparison.Ordinal) ? "e" : "str")}\"><v>{cell.TrimStart('~')}</v></c>")}<c r="B{at + 2}"><v>{at + 1}</v></c></row>
            """));
        string axes = $"""
            <c:{element}><c:axId val="1"/><c:axPos val="b"/><c:crossAx val="2"/>{(auto is null ? "" : $"<c:auto val=\"{auto}\"/>")}
            <c:tickLblSkip val="2"/></c:{element}><c:valAx><c:axId val="2"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx>
            """;
        string chart = Chart(Series(null, "S!$A$2:$A$4", "S!$B$2:$B$4", Nothing, Nothing) + Series(null, null, "S!$B$2:$B$4", Nothing, Nothing), axes);

        IReadOnlyList<ChartAxis> drawn = Load(Package(rows, Calculation, chart, format: format), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Axes;

        drawn[0].Kind.ShouldBe(isOfTime ? AxisKind.Date : AxisKind.Category);
        drawn[0].MajorUnit.ShouldBe(isOfTime && element == "catAx" ? 2 : null);
        drawn[1].Kind.ShouldBe(AxisKind.Value);
    }

    /// <summary>
    /// A text among categories, or among the x values of a scatter, makes names of them all. Without one they are numbers: TRUE
    /// is 1, and an error is 0 but for <c>#N/A</c>, which is none (2027-01-02, some sixty charts that Excel saved).
    /// </summary>
    [Theory]
    [InlineData("46054 1b #DIV/0! #N/A - 0b", "#,##0.0", true, "0:46054 1:1 2:0 3: 5:0")]
    [InlineData("1b 0b 1b", "General", true, "0:1 1:0 2:1")]
    [InlineData("#REF! #NAME?", "General", true, "0:0 1:0")]
    [InlineData("46054 1b #DIV/0! #N/A - x", "0.0", false, "0:46054.0 1:TRUE 2:#DIV/0! 3:#N/A 5:x")]
    public void One_text_makes_names_of_all_categories(string cells, string format, bool areNumbers, string expected)
    {
        string rows = string.Concat(cells.Split(' ').Select(static (cell, at) =>
            $"<row r=\"{at + 2}\">{(cell == "-" ? "" : $"<c r=\"A{at + 2}\" s=\"1\" t=\"{KindOf(cell)}\"><v>{cell.TrimEnd('b')}</v></c>")}<c r=\"B{at + 2}\"><v>{at + 1}</v></c></row>"));
        string chart = Chart(Series(null, "S!$A$2:$A$7", "S!$B$2:$B$7", Nothing, Nothing));

        DataRef categories = Load(Package(rows, Calculation, chart, format: format), RecalcMode.Auto)
            .Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem().Categories!;
        DataRef places = Load(Package(rows, Calculation, Scatter(chart), format: format), RecalcMode.Auto)
            .Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem().XValues!;

        (categories.IsNumeric, Points(categories), categories.FormatCode).ShouldBe((areNumbers, expected, areNumbers ? format : null));
        (places.IsNumeric, Points(places)).ShouldBe((areNumbers, expected));

        static string KindOf(string cell) => cell.EndsWith('b') ? "b" : cell[0] == '#' ? "e" : cell == "x" ? "str" : "n";
    }

    /// <summary>
    /// Dates end at the last cell of their list that shows something, where a formula returns a text without a letter (<c>n</c>)
    /// for the rows that are still empty: an axis of time over these alone. Anything else among them makes names of all, a place
    /// without a cell (<c>-</c>) and a number without a day (<c>~</c>) too (2027-01-02, some hundred and ten charts). Names end at
    /// the last of them, among the x values of a scatter too, and where there is none, there is no copy.
    /// </summary>
    [Theory]
    [InlineData("46054 46056 n n", 2, "0:46054 1:46056")]
    [InlineData("46056 46054 n -", 2, "0:46056 1:46054")]
    [InlineData("46054 46056 - n", 2, "0:46054 1:46056")]
    [InlineData("46054 n n n", 1, "0:46054")]
    [InlineData("46054 46056 - -", 4, "0:46054 1:46056")]
    [InlineData("46054 - 46056 n", null, "0:1 Feb 2:3 Feb")]
    [InlineData("46054 n 46056 n", null, "0:1 Feb 2:3 Feb")]
    [InlineData("n 46054 46056 n", null, "1:1 Feb 2:3 Feb")]
    [InlineData("46054 46056 #N/A n", null, "0:1 Feb 1:3 Feb 2:#N/A")]
    [InlineData("46054 46056 ~46057 n", null, "0:1 Feb 1:3 Feb 2:46057")]
    [InlineData("46054 46056 x n", null, "0:1 Feb 1:3 Feb 2:x")]
    [InlineData("n n n n", null, "")]
    [InlineData("0.25 0.5 n n", null, "0:6:00 1:12:00", "h:mm")]
    public void Dates_end_where_their_cells_show_nothing_more(string cells, int? count, string expected, string format = "d mmm")
    {
        string rows = string.Concat(cells.Split(' ').Select(static (cell, at) =>
            $"<row r=\"{at + 2}\">{(cell == "-" ? "" : $"<c r=\"A{at + 2}\" s=\"{(cell[0] == '~' ? 0 : 1)}\" t=\"{KindOf(cell)}\"><v>{cell.Trim('~', 'n')}</v></c>")}<c r=\"B{at + 2}\"><v>{at + 1}</v></c></row>"));
        string chart = Chart(Series(null, "S!$A$2:$A$5", "S!$B$2:$B$5", Nothing, Nothing), AxesWithoutFormat);

        PlotArea drawn = Load(Package(rows, Calculation, chart, format: format), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea;
        DataRef? places = Load(Package(rows, Calculation, Scatter(chart), format: format), RecalcMode.Auto)
            .Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem().XValues;

        ChartSeries series = drawn.Plots[0].Series.ShouldHaveSingleItem();
        drawn.Axes[0].Kind.ShouldBe(count is null ? AxisKind.Category : AxisKind.Date);
        series.Values!.PtCount.ShouldBe(4);
        if (expected.Length == 0)
        {
            (series.Categories!.HasCache, places!.HasCache).ShouldBe((false, false), "no cell shows anything");
            return;
        }

        DataRef categories = series.Categories!;
        int? names = categories.Points[^1].Idx + 1;
        (categories.IsNumeric, categories.PtCount, Points(categories)).ShouldBe((count is not null, count ?? names, expected));
        (places!.IsNumeric, places.PtCount).ShouldBe((count == 4, count == 4 ? 4 : names), "a text makes names of all x values");

        static string KindOf(string cell) => cell[0] == '#' ? "e" : cell is "x" or "n" ? "str" : "n";
    }

    /// <summary>
    /// The first series says where the days end for the whole chart: of four columns two are drawn, as in Excel, so the report says
    /// nothing. An axis that the file keeps to its texts (<c>c:auto</c> 0) has a place for every row.
    /// </summary>
    [Theory]
    [InlineData("1", AxisKind.Date, 2)]
    [InlineData("0", AxisKind.Category, 4)]
    public void What_stands_behind_the_last_day_is_not_drawn(string auto, AxisKind kind, int columns)
    {
        string rows = string.Concat(Enumerable.Range(2, 4).Select(static row => $"<row r=\"{row}\">"
            + (row < 4 ? $"<c r=\"A{row}\" s=\"2\"><v>{46050 + row}</v></c>" : $"<c r=\"A{row}\" s=\"2\" t=\"str\"><v></v></c>")
            + $"<c r=\"B{row}\"><v>{row}</v></c><c r=\"C{row}\" s=\"2\"><v>{46050 + row}</v></c></row>"));
        string axes = AxesWithoutFormat.Replace("<c:crossAx val=\"2\"/>", $"<c:crossAx val=\"2\"/><c:auto val=\"{auto}\"/>", StringComparison.Ordinal);
        string frame = ChartFrame.Replace("cx=\"900000\" cy=\"400000\"", "cx=\"3600000\" cy=\"2160000\"", StringComparison.Ordinal);
        string fill = "<c:spPr><a:solidFill xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:srgbClr val=\"12AB34\"/></a:solidFill></c:spPr>";
        string first = Series(null, "S!$A$2:$A$5", "S!$B$2:$B$5", Nothing, Nothing).Replace("<c:cat>", fill + "<c:cat>", StringComparison.Ordinal);
        byte[] package = Package(rows, Calculation, Chart(first + Series(null, "S!$C$2:$C$5", "S!$B$2:$B$5", Nothing, Nothing), axes), drawing: frame);

        PlotArea drawn = Load(package, RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea;

        drawn.Axes[0].Kind.ShouldBe(kind);
        drawn.Plots[0].Series.Select(static one => one.Categories!.PtCount).ShouldBe([2, 4]);
        using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated, emitIr: true);
        run.Report.Features.ShouldNotContain(static one => one.Id.StartsWith("F-CHT-", StringComparison.Ordinal) && one.Status != FeatureStatus.Rendered);
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.SelectMany(static page => page.Ops)
            .OfType<IrFillRectOp>().Count(static op => op.Rgba == 0x12AB34FFu).ShouldBe(columns);
    }

    /// <summary>
    /// Where the cells of the x values are all hidden, a scatter has its points at 1, 2 and 3 as it has over texts (W4009).
    /// </summary>
    [Fact]
    public void A_scatter_over_hidden_numbers_counts_its_points()
    {
        string frame = ChartFrame.Replace("cx=\"900000\" cy=\"400000\"", "cx=\"3600000\" cy=\"2160000\"", StringComparison.Ordinal);
        string chart = Scatter(Chart(
            Series("S!$B$1", "S!$A$2:$A$4", "S!$B$2:$B$4", Old, Old),
            "<c:valAx><c:axId val=\"1\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:valAx><c:valAx><c:axId val=\"2\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>"));
        byte[] package = Package(Shares, Calculation, chart, hiddenColumn: 1, version: WorkbookCalculationTests.Version, drawing: frame);

        ChartSeries series = Load(package, RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Plots[0].Series.ShouldHaveSingleItem();

        series.XValues!.HasCache.ShouldBeFalse();
        Points(series.YValues).ShouldBe("0:0.35 1:0.5 2:0.25");
        using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated);
        run.Report.Warnings.ShouldContain(static one => one.Code == ChartWarnings.CategoriesCoercedToOrdinals);
        run.Report.Warnings.ShouldNotContain(static one => one.Code == ChartWarnings.SeriesHasNoCache);
    }

    /// <summary>
    /// An axis of categories that states no number format has that of the cells, unless the file holds a copy of them: then it has
    /// the copy's. The first series with a copy of its values says so. A series is written here as what it has a copy of,
    /// <c>c</c> its categories and <c>v</c> its values, and <c>-</c> is one without categories (2027-01-02, some seventy charts).
    /// </summary>
    [Theory]
    [InlineData("cv", "yyyy")]
    [InlineData("c", null)]
    [InlineData("v", null)]
    [InlineData("", null)]
    [InlineData("cv|", "yyyy")]
    [InlineData("|cv", "yyyy")]
    [InlineData("c|cv", "yyyy")]
    [InlineData("-|cv", "yyyy")]
    [InlineData("cv|-v", "yyyy")]
    [InlineData("v|cv", null)]
    [InlineData("-v|cv", null)]
    [InlineData("|-v|cv", null)]
    [InlineData("c|v", null)]
    [InlineData("gv|cv", "General")]
    [InlineData("tv|cv", "General")]
    [InlineData("ev|cv", null)]
    [InlineData("nv", "yyyy")]
    [InlineData("cw", "yyyy")]
    [InlineData("cv", "yyyy", "dateAx")]
    public void A_copy_of_the_categories_gives_an_axis_without_a_format_its_own(string series, string? expected, string axis = "catAx")
    {
        string axes = AxesWithoutFormat.Replace("catAx", axis, StringComparison.Ordinal);
        PlotArea drawn = Load(Package(Shares, Calculation, Chart(Copies(series), axes)), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea;

        drawn.Axes[0].NumberFormat.ShouldBe(expected is null ? null : new NumberFormat(expected, SourceLinked: false));
        drawn.Axes[1].NumberFormat.ShouldBeNull("an axis of values stays with its cells");
        drawn.Axes[0].Kind.ShouldBe(series.StartsWith('-') ? AxisKind.Category : AxisKind.Date);
    }

    /// <summary>
    /// It is so for the axis of categories that stands first in the file, and by the first plot on it; not for an axis that
    /// states a format, and not in a radar chart.
    /// </summary>
    [Theory]
    [InlineData("1 2 3 4", "1:cv 1:", true, false)]
    [InlineData("1 2 3 4", "1: 1:cv", false, false)]
    [InlineData("1 2 3 4", "1:cv 3:cv", true, false)]
    [InlineData("1 2 3 4", "1: 3:cv", false, false)]
    [InlineData("1 2 3 4", "3: 1:cv", true, false)]
    [InlineData("3 4 1 2", "1:cv 3:", false, false)]
    [InlineData("3 4 1 2", "1: 3:cv", false, true)]
    [InlineData("1 2", "1:cv", false, false, "lineChart", "<c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>")]
    [InlineData("1 2", "1:cv", false, false, "radarChart")]
    [InlineData("1 2", "1:cv", true, false, "areaChart")]
    public void The_first_plot_on_the_first_axis_says_it(string axes, string plots, bool first, bool second, string element = "lineChart", string format = "")
    {
        string axisParts = string.Concat(axes.Split(' ').Chunk(2).Select(pair => AxesWithoutFormat
            .Replace("\"1\"", $"\"_{pair[0]}\"", StringComparison.Ordinal).Replace("\"2\"", $"\"{pair[1]}\"", StringComparison.Ordinal).Replace("\"_", "\"", StringComparison.Ordinal)
            .Replace("<c:majorTickMark", format + "<c:majorTickMark", StringComparison.Ordinal)));
        string plotParts = string.Concat(plots.Split(' ').Select(one => $"<c:{element}>{Copies(one[2..])}<c:axId val=\"{one[0]}\"/><c:axId val=\"{(char)(one[0] + 1)}\"/></c:{element}>"));
        string chart = $"<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea>{plotParts}{axisParts}</c:plotArea><c:plotVisOnly val=\"1\"/></c:chart></c:chartSpace>";

        IReadOnlyList<ChartAxis> drawn = Load(Package(Shares, Calculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Axes;

        HasCopys(1).ShouldBe(first);
        HasCopys(3).ShouldBe(second);

        bool HasCopys(uint id) => drawn.SingleOrDefault(one => one.Id == id)?.NumberFormat is { SourceLinked: false, FormatCode: "yyyy" };
    }

    /// <summary>Of categories that lead to no cells the element says it, whatever their copy holds.</summary>
    [Theory]
    [InlineData("dateAx", AxisKind.Date)]
    [InlineData("catAx", AxisKind.Category)]
    public void Without_cells_the_element_says_whether_an_axis_is_one_of_time(string element, AxisKind expected)
    {
        string chart = Chart(
            Series(null, "[0]!Gone", "S!$B$2:$B$4", Nothing, element == "dateAx" ? OldText : Nothing),
            $"<c:{element}><c:axId val=\"1\"/><c:crossAx val=\"2\"/></c:{element}><c:valAx><c:axId val=\"2\"/><c:crossAx val=\"1\"/></c:valAx>");

        Load(Package(Shares, Calculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Axes[0].Kind.ShouldBe(expected);
    }

    /// <summary>A radar chart has no axis of time, and the second series says nothing about one.</summary>
    [Theory]
    [InlineData("radarChart", "S!$A$2:$A$4", null, false)]
    [InlineData("barChart", "S!$A$2:$A$4", null, true)]
    [InlineData("barChart", null, "S!$A$2:$A$4", false)]
    [InlineData("barChart", "S!$B$2:$B$4", "S!$A$2:$A$4", false)]
    public void The_first_series_says_it_for_the_whole_chart(string plot, string? first, string? second, bool isOfTime)
    {
        string chart = Chart(
            Series(null, first, "S!$B$2:$B$4", Nothing, Nothing) + Series(null, second, "S!$B$2:$B$4", Nothing, Nothing),
            """<c:catAx><c:axId val="1"/><c:crossAx val="2"/></c:catAx><c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx>""")
            .Replace("barChart", plot, StringComparison.Ordinal);

        Load(Package(Shares, Calculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Axes[0].Kind
            .ShouldBe(isOfTime ? AxisKind.Date : AxisKind.Category);
    }

    /// <summary>The numbers of a chart have the format of the first place of their range, and that is its row's or its column's where no cell is there.</summary>
    [Theory]
    [InlineData("", "", 0, "General")]
    [InlineData("", "", 2, "m/d/yyyy")]
    [InlineData("s=\"2\" customFormat=\"1\"", "", 0, "m/d/yyyy")]
    [InlineData("s=\"2\"", "", 0, "General")]
    [InlineData("s=\"1\" customFormat=\"1\"", "", 2, "0%")]
    [InlineData("s=\"1\" customFormat=\"1\"", "<c r=\"B2\"/>", 2, "General")]
    [InlineData("", "<c r=\"B2\" s=\"2\"/>", 1, "m/d/yyyy")]
    public void The_format_is_that_of_the_first_place(string row, string cell, int columnStyle, string expected)
    {
        string rows = $"""<row r="2" {row}>{cell}</row><row r="3"><c r="B3" s="1"><v>0.5</v></c></row>""";
        string chart = Chart(Series(null, null, "S!$B$2:$B$3", Nothing, Nothing));

        DataRef values = Load(Package(rows, Calculation, chart, columnStyle: columnStyle), RecalcMode.Auto)
            .Loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Values!;

        values.FormatCode.ShouldBe(expected);
        CachePoint point = values.Points.ShouldHaveSingleItem();
        (point.Idx, point.FormatCode).ShouldBe((1, expected == "0%" ? null : "0%"));
    }

    /// <summary>
    /// Excel draws the lines between the series of a plot only where the file has a copy of the values of one of them, be it
    /// empty and wrong, and the bars between the first and the last always. What they join are the cells all the same.
    /// </summary>
    [Theory]
    [InlineData(Nothing, Nothing, "upDownBars")]
    [InlineData(Nothing, Old, "dropLines hiLowLines upDownBars")]
    [InlineData(Old, Nothing, "dropLines hiLowLines upDownBars")]
    [InlineData(Nothing, "<c:numCache/>", "dropLines hiLowLines upDownBars")]
    public void The_lines_between_the_series_need_a_copy_in_the_file(string first, string last, string expected)
    {
        string series = Series(null, null, "S!$A$2:$A$4", first, Nothing) + Series(null, null, "S!$B$2:$B$4", last, Nothing);
        string chart = Chart(series + "<c:dropLines/><c:hiLowLines/><c:upDownBars/>").Replace("barChart", "lineChart", StringComparison.Ordinal);

        ChartPlot drawn = Load(Package(Shares, Calculation, chart), RecalcMode.Auto).Loaded.Charts.Values.Single().PlotArea.Plots[0];

        string.Join(' ', drawn.Decorations).ShouldBe(expected);
        Points(drawn.Series[1].Values).ShouldBe("0:0.35 1:0.5 2:0.25");
    }

    /// <summary>
    /// A cell with something in it counts as eight of the 4,194,304 that the charts of a workbook read: twenty kilobytes can
    /// ask for two million points, and each costs the drawing far more than its cell the reading. The rest is reported.
    /// </summary>
    [Fact]
    public void Charts_draw_a_limited_number_of_points_together()
    {
        string rows = string.Concat(Enumerable.Range(1, 1000).Select(static row => $"<row r=\"{row}\"><c r=\"B{row}\"><v>{row}</v></c></row>"));
        string chart = Chart(string.Concat(Enumerable.Repeat(Series(null, null, "S!$B$1:$B$1000", Nothing, Nothing), 600)));

        (LoadedWorkbook loaded, CompatibilityReport report) = Load(Package(rows, chart: chart, drawing: ChartFrame), RecalcMode.Auto);

        IReadOnlyList<ChartSeries> series = loaded.Charts.Values.Single().PlotArea.Plots[0].Series;
        series.Count.ShouldBe(600);
        series.Select(static one => one.Values!.HasCache).ShouldBe(Enumerable.Range(0, 600).Select(static at => at < 4_194_304 / 8_000));
        KeptCopies(report).Count.ShouldBe(1);
    }

    private const string AxesWithoutFormat = """
        <c:catAx><c:axId val="1"/><c:axPos val="b"/><c:majorTickMark val="out"/><c:crossAx val="2"/></c:catAx>
        <c:valAx><c:axId val="2"/><c:axPos val="l"/><c:majorTickMark val="out"/><c:crossAx val="1"/></c:valAx>
        """;

    /// <summary>
    /// Series over the months and the shares with the copies that are named: of the categories <c>c</c> in the format yyyy, <c>g</c> in
    /// none, <c>t</c> of texts, <c>n</c> of nothing but how many there are, <c>e</c> an empty one; of the values <c>v</c>, and
    /// <c>w</c> an empty one.
    /// </summary>
    private static string Copies(string series) => string.Concat(series.Split('|').Select(static one =>
    {
        string copy = one is [var kind and not ('v' or 'w' or '-'), ..]
            ? kind switch
            {
                'c' => Old.Replace("General", "yyyy", StringComparison.Ordinal),
                'g' => Old.Replace("<c:formatCode>General</c:formatCode>", "", StringComparison.Ordinal),
                't' => OldText,
                'n' => "<c:numCache><c:formatCode>yyyy</c:formatCode><c:ptCount val=\"3\"/></c:numCache>",
                _ => "<c:numCache/>",
            }
            : Nothing;
        return Series(null, one.StartsWith('-') ? null : "S!$A$2:$A$4", "S!$B$2:$B$4", one.EndsWith('v') ? Old : one.EndsWith('w') ? "<c:numCache/>" : Nothing, copy);
    }));

    /// <summary>The same chart as a scatter: what were its categories are its x values.</summary>
    private static string Scatter(string chart) => chart
        .Replace("c:barChart", "c:scatterChart", StringComparison.Ordinal).Replace("<c:barDir val=\"col\"/>", "", StringComparison.Ordinal)
        .Replace("c:cat>", "c:xVal>", StringComparison.Ordinal).Replace("c:val>", "c:yVal>", StringComparison.Ordinal);

    private static IReadOnlyList<ChartSeries> Drawn(
        string rows, string series, string calculation, string version = WorkbookCalculationTests.Version, RecalcMode mode = RecalcMode.Off) =>
        Load(Package(rows, calculation, Chart(series), version: version), mode).Loaded.Charts.Values.Single().PlotArea.Plots[0].Series;

    private static string Chart(string series, string axes = "", string title = "") => $"""
        <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart>{title}<c:plotArea><c:barChart>
        <c:barDir val="col"/>{series}<c:axId val="1"/><c:axId val="2"/></c:barChart>{axes}</c:plotArea><c:plotVisOnly val="1"/></c:chart></c:chartSpace>
        """;

    private static string Series(string? name, string? categories, string values, string copy, string textCopy)
    {
        string told = name is null ? "" : $"<c:tx><c:strRef><c:f>{name}</c:f>{textCopy}</c:strRef></c:tx>";
        string kind = textCopy == OldText ? "strRef" : "numRef";
        string named = categories is null ? "" : $"<c:cat><c:{kind}><c:f>{categories}</c:f>{textCopy}</c:{kind}></c:cat>";
        return $"<c:ser><c:idx val=\"0\"/>{told}{named}<c:val><c:numRef><c:f>{values}</c:f>{copy}</c:numRef></c:val></c:ser>";
    }

    /// <summary>A package with the text of some parts changed. One that is not there begins empty.</summary>
    private static byte[] Changed(byte[] package, params (string Part, Func<string, string> Change)[] changes)
    {
        using var bytes = new MemoryStream();
        bytes.Write(package);
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string part, Func<string, string> change) in changes)
            {
                string before = string.Empty;
                if (zip.GetEntry(part) is { } entry)
                {
                    using (var reader = new StreamReader(entry.Open()))
                    {
                        before = reader.ReadToEnd();
                    }

                    entry.Delete();
                }

                string after = change(before);
                after.ShouldNotBe(before, part);
                using var writer = new StreamWriter(zip.CreateEntry(part).Open());
                writer.Write(after);
            }
        }

        return bytes.ToArray();
    }

    private static string? Points(DataRef? data) => data is null
        ? null
        : string.Join(' ', data.Points.Select(static point => $"{point.Idx}:{point.Text ?? point.Number?.ToString(CultureInfo.InvariantCulture)}"));
}
