using System.Collections;
using System.Reflection;
using Rendlio.Charts;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>The labels of a chart whose texts stand in cells (FS-05 §4.8, FS-11 §3.6): Excel 16.0.20625, 2027-01-01.</summary>
public sealed partial class WorkbookCalculationTests
{
    private const string Microsoft = "http://schemas.microsoft.com/office/drawing/2012/chart";

    /// <summary>B1 and B2 are 11 and 84 when they are calculated; B4 is empty, and row 5 is hidden.</summary>
    private const string LabelRows = """
        <row r="1"><c r="A1"><v>42</v></c><c r="B1"><f>1</f></c><c r="C1" s="1"><v>0.5</v></c></row>
        <row r="2"><c r="A2"><v>43</v></c><c r="B2"><f>1</f></c></row>
        <row r="3"><c r="A3"><v>44</v></c><c r="B3" t="inlineStr"><is><t>kg</t></is></c></row>
        <row r="5" hidden="1"><c r="B5"><v>9</v></c></row>
        """;

    private static readonly string LabelNames = Names(
        ("Notes", "S!$B$1:$B$4"), ("Grown", "OFFSET(S!$B$1,0,0,COUNTA(S!$B$1:$B$9),1)"), ("Broken", "S!#REF!"), ("Empty", "OFFSET(S!$B$1,0,0,0,1)"), ("Five", "5"));

    /// <summary>
    /// "Value From Cells": each label shows what its cell shows now, and an empty cell is none. Where the reference leads
    /// nowhere, or to a part of a table, Excel keeps its copy, and so do we; where only we cannot follow it the report says so.
    /// </summary>
    [Theory]
    [InlineData("S!$B$1:$B$5", "0:11 1:84 2:kg")]
    [InlineData("S!$A$1:$A$9", "0:42 1:43 2:44")]
    [InlineData("S!$C$1:$C$2", "0:50%")]
    [InlineData("(S!$B$1:$B$2,S!$C$1)", "0:11 1:84 2:50%")]
    [InlineData("S!Notes", "0:11 1:84 2:kg")]
    [InlineData("[0]!Grown", "0:11 1:84 2:kg")]
    [InlineData("[0]!Empty", "")]
    [InlineData("[0]!Broken", "0:old")]
    [InlineData("[0]!Gone", "0:old")]
    [InlineData("S!#REF!", "0:old")]
    [InlineData("Orders[Item]", "0:old")]
    [InlineData("[0]!Five", "0:old", true)]
    [InlineData("S!$B:$B", "0:old", true)]
    public void Labels_from_cells_show_the_calculated_cells(string reference, string expected, bool isToldOf = false)
    {
        string range = $"""
            <c:extLst><c:ext uri="x" xmlns:c15="{Microsoft}"><c15:datalabelsRange><c15:f>{reference}</c15:f>
            <c15:dlblRangeCache>{OldText}</c15:dlblRangeCache></c15:datalabelsRange></c:ext></c:extLst>
            """;

        (LoadedWorkbook loaded, CompatibilityReport report) = Load(
            Package(LabelRows, LabelNames, LabelledChart("<c:dLbls><c:showVal val=\"0\"/></c:dLbls>", range), drawing: ChartFrame), RecalcMode.Auto);

        DataRef texts = loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].LabelRange.ShouldNotBeNull();
        string.Join(' ', texts.Points.Select(static point => $"{point.Idx}:{point.Text}")).ShouldBe(expected);
        KeptCopies(report).Count.ShouldBe(isToldOf ? 1 : 0);
    }

    /// <summary>
    /// A label that is linked to cells, and one with cells within its text, show what they show with a blank between them,
    /// and nothing for a cell that is empty.
    /// </summary>
    [Theory]
    [InlineData("S!$B$2", "84")]
    [InlineData("S!$C$1", "50%")]
    [InlineData("S!$B$1:$B$3", "11 84 kg")]
    [InlineData("S!$B$5", "9")]
    [InlineData("S!$B$4", "")]
    [InlineData("S!Notes", "11 84 kg ")]
    [InlineData("[0]!Gone", "old")]
    [InlineData("S!#REF!", "old")]
    [InlineData("Orders[[#Totals],[Item]]", "old")]
    [InlineData("[0]!Empty", "old", true)]
    [InlineData("[0]!Five", "old", true)]
    public void A_label_that_is_linked_to_cells_shows_the_calculated_cells(string reference, string expected, bool isToldOf = false)
    {
        (LoadedWorkbook loaded, CompatibilityReport report) = Load(
            Package(LabelRows, LabelNames, LabelledChart(LinkedLabels(reference), string.Empty), drawing: ChartFrame), RecalcMode.Auto);

        IReadOnlyList<PointLabel> labels = loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].Labels!.Points;
        string.Concat(labels[0].Labels.Link!.Points.Select(static point => point.Text)).Trim().ShouldBe(expected.Trim());
        ChartTextRun field = labels[1].Labels.Runs!.Single(static run => run.Field is "CELLREF");
        string.Concat(field.Cells!.Points.Select(static point => point.Text)).Trim().ShouldBe(expected.Trim());
        KeptCopies(report).Count.ShouldBe(isToldOf ? 1 : 0);
    }

    /// <summary>The points of a pivot chart are the table's, and its labels follow the cells they name all the same.</summary>
    [Fact]
    public void The_labels_of_a_pivot_chart_show_the_calculated_cells()
    {
        string chart = LabelledChart(LinkedLabels("S!$B$2"), string.Empty).Replace(
            "<c:chart>", """<c:pivotSource><c:name>[a]S!P</c:name><c:fmtId val="0"/></c:pivotSource><c:chart>""", StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(Package(LabelRows, chart: chart), RecalcMode.Auto);

        ChartSeries series = loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0];
        series.Values!.Points.ShouldHaveSingleItem().Number.ShouldBe(99);
        series.Labels!.Points[0].Labels.Link!.Points.ShouldHaveSingleItem().Text.ShouldBe("84");
    }

    /// <summary>
    /// In a pivot chart every label that names cells follows them, those of a whole series and of a whole plot too, while its
    /// values keep the copy. One that cannot be followed is told of there as in any chart.
    /// </summary>
    [Fact]
    public void Every_kind_of_label_of_a_pivot_chart_follows_its_cells()
    {
        const string Pivot = """<c:pivotSource><c:name>[a]S!P</c:name><c:fmtId val="0"/></c:pivotSource><c:chart>""";
        string chart = ChartOfCells.Replace("<c:chart>", Pivot, StringComparison.Ordinal);
        string[] ofLabels = ["ChartSeries.LabelRange", "ChartTextRun.Cells", "DataLabels.Link"];

        ChartSpace calculated = Load(Package(LabelRows, LabelNames, chart), RecalcMode.Auto).Loaded.Charts.Values.ShouldHaveSingleItem();
        ILookup<string, DataRef> copies = Model(calculated).Where(static one => one.Value is DataRef).ToLookup(static one => one.Place, static one => (DataRef)one.Value);

        ofLabels.Select(place => copies[place].Count()).ShouldBe([1, 2, 2], "a series and a plot have labels of both kinds");
        ofLabels.SelectMany(place => copies[place]).SelectMany(static cells => cells.Points).ShouldAllBe(static point => point.Text == "11" || point.Text == "84");
        copies["ChartSeries.Values"].ShouldHaveSingleItem().Points.ShouldHaveSingleItem().Number.ShouldBe(99);

        string lost = LabelledChart(LinkedLabels("[0]!Five"), string.Empty).Replace("<c:chart>", Pivot, StringComparison.Ordinal);
        KeptCopies(Load(Package(LabelRows, LabelNames, lost, drawing: ChartFrame), RecalcMode.Auto).Report).Count.ShouldBe(1);
    }

    /// <summary>A program often writes no copy: the calculated workbook has one for every label, and for categories that were numbers their texts.</summary>
    [Fact]
    public void Labels_without_a_copy_get_one_and_a_copy_of_numbers_becomes_one_of_texts()
    {
        string range = $"""<c:extLst><c:ext uri="x" xmlns:c15="{Microsoft}"><c15:datalabelsRange><c15:f>S!$B$1:$B$3</c15:f></c15:datalabelsRange></c:ext></c:extLst>""";
        string numbers = OldNumbers.Replace("<c:ptCount", "<c:formatCode>0.00</c:formatCode><c:ptCount", StringComparison.Ordinal);
        string chart = LabelledChart(LinkedLabels("S!$B$2"), range)
            .Replace($"<c:strCache>{OldText}</c:strCache>", string.Empty, StringComparison.Ordinal)
            .Replace($"<c15:dlblFieldTableCache>{OldText}</c15:dlblFieldTableCache>", string.Empty, StringComparison.Ordinal)
            .Replace("<c:val>", $"<c:cat><c:numRef><c:f>S!$B$1:$B$3</c:f>{numbers}</c:numRef></c:cat><c:val>", StringComparison.Ordinal);

        // B1 and B2 have no result there: a list without a copy shows the cell beside them, and what has a copy keeps it.
        Copies(RecalcMode.Off).ShouldBe([(true, false, null, "kg"), (false, false, null, string.Empty), (false, false, null, string.Empty), (true, true, "0.00", string.Empty)]);
        Copies(RecalcMode.Auto).ShouldBe([(true, false, null, "11 84 kg"), (true, false, null, "84"), (true, false, null, "84"), (true, false, null, "11 84 kg")]);

        (bool HasCache, bool IsNumeric, string? FormatCode, string Texts)[] Copies(RecalcMode mode)
        {
            ChartSeries series = Load(Package(LabelRows, LabelNames, chart, drawing: ChartFrame), mode).Loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0];
            IReadOnlyList<PointLabel> labels = series.Labels!.Points;
            return
            [
                .. new[] { series.LabelRange, labels[0].Labels.Link, labels[1].Labels.Runs!.Single(static run => run.Field is "CELLREF").Cells, series.Categories }
                    .Select(static cells => (cells!.HasCache, cells.IsNumeric, cells.FormatCode, string.Join(' ', cells.Points.Select(static point => point.Text)))),
            ];
        }
    }

    /// <summary>
    /// A workbook shows no copy the file holds, be it calculated or without a formula: a chart with cells in every place the
    /// model has for them, and all of them are read again. A new place for cells makes this fail until the chart here has it,
    /// and until it is filled. Only over a formula without a result that nothing calculates a copy stays.
    /// </summary>
    [Theory]
    [InlineData("<f>1</f>")]
    [InlineData("<v>11</v>")]
    public void No_copy_of_cells_in_a_chart_stays(string cell)
    {
        byte[] package = Package(LabelRows.Replace("<f>1</f>", cell, StringComparison.Ordinal), LabelNames, ChartOfCells);

        ChartSpace saved = InTheFile(package);
        (string Place, DataRef Cells)[] copies = [.. Model(saved).Where(static one => one.Value is DataRef).Select(static one => (one.Place, (DataRef)one.Value))];
        copies.Select(static one => one.Place).Distinct().Order(StringComparer.Ordinal).ShouldBe(
            PlacesOfCells().Order(StringComparer.Ordinal), "the chart of this test has cells in every place for them");
        copies.ShouldAllBe(static one => one.Cells.Points.Single().Text == "old" || one.Cells.Points.Single().Number == 99);

        ChartSpace calculated = Load(package, RecalcMode.Auto).Loaded.Charts.Values.ShouldHaveSingleItem();
        Model(calculated).Where(static one => one.Value is "old" or 99.0).Select(static one => one.Place).ShouldBeEmpty();
        Model(calculated).Count(static one => one.Value is DataRef).ShouldBe(copies.Length);

        ChartSpace uncalculated = Load(package, RecalcMode.Off).Loaded.Charts.Values.ShouldHaveSingleItem();
        Model(uncalculated).Count(static one => one.Value is "old").ShouldBe(cell.Contains("<f>", StringComparison.Ordinal) ? Model(saved).Count(static one => one.Value is "old") : 0);
    }

    /// <summary>The labels count with the values in what the charts of a workbook may draw.</summary>
    [Fact]
    public void Labels_from_cells_count_as_points()
    {
        string rows = string.Concat(Enumerable.Range(1, 1000).Select(static row => $"<row r=\"{row}\"><c r=\"B{row}\"><v>{row}</v></c></row>"));
        string range = $"<c:extLst><c:ext uri=\"x\" xmlns:c15=\"{Microsoft}\"><c15:datalabelsRange><c15:f>S!$B$1:$B$1000</c15:f></c15:datalabelsRange></c:ext></c:extLst>";
        string chart = LabelledChart(string.Empty, range);
        int from = chart.IndexOf("<c:ser>", StringComparison.Ordinal);
        string series = chart[from..(chart.IndexOf("</c:ser>", StringComparison.Ordinal) + "</c:ser>".Length)];

        (LoadedWorkbook loaded, CompatibilityReport report) = Load(
            Package(rows, chart: chart.Insert(from, string.Concat(Enumerable.Repeat(series, 599))), drawing: ChartFrame), RecalcMode.Auto);

        // Its three values are empty cells, which count as one each.
        loaded.Charts.Values.Single().PlotArea.Plots[0].Series.Select(static one => one.LabelRange!.HasCache)
            .ShouldBe(Enumerable.Range(0, 600).Select(static at => at < 4_194_304 / 8_003));
        KeptCopies(report).Count.ShouldBe(1);
    }

    /// <summary>The chart as its part has it, before anything is read from cells.</summary>
    private static ChartSpace InTheFile(byte[] bytes)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(bytes), governor);
        var report = new ReportBuilder(EngineWarnings.Messages);
        return ChartReader.Read(package, OpcPartGraph.Build(package, governor, report), governor, report, theme: null).Values.ShouldHaveSingleItem();
    }

    private const string OldText = """<c:ptCount val="1"/><c:pt idx="0"><c:v>old</c:v></c:pt>""";

    private const string OldNumbers = """<c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>99</c:v></c:pt></c:numCache>""";

    private static string OldName(string reference) =>
        $"<c:tx><c:strRef><c:f>{reference}</c:f><c:strCache>{OldText}</c:strCache></c:strRef></c:tx>";

    /// <summary>A label that is linked to cells, and one with them within its text.</summary>
    private static string LinkedLabels(string reference) => $$"""
        <c:dLbls><c:dLbl><c:idx val="0"/>{{OldName(reference)}}<c:showVal val="1"/></c:dLbl>
        <c:dLbl><c:idx val="1"/><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>is </a:t></a:r><a:fld id="{D7B30386-5E52-4B3E-BA0E-16B3C2F48009}" type="CELLREF"><a:t>[CELLREF]</a:t></a:fld></a:p></c:rich></c:tx>
        <c:showVal val="1"/><c:extLst><c:ext uri="x" xmlns:c15="{{Microsoft}}"><c15:dlblFieldTable><c15:dlblFTEntry><c15:txfldGUID>{D7B30386-5E52-4B3E-BA0E-16B3C2F48009}</c15:txfldGUID>
        <c15:f>{{reference}}</c15:f><c15:dlblFieldTableCache>{{OldText}}</c15:dlblFieldTableCache></c15:dlblFTEntry></c15:dlblFieldTable></c:ext></c:extLst></c:dLbl>
        <c:showVal val="1"/></c:dLbls>
        """;

    private static string LabelledChart(string labels, string extension) => $"""
        <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
        <c:chart><c:plotArea><c:barChart><c:barDir val="col"/><c:ser><c:idx val="0"/><c:order val="0"/>{labels}
        <c:val><c:numRef><c:f>S!$A$1:$A$3</c:f>{OldNumbers}</c:numRef></c:val>{extension}</c:ser>
        <c:axId val="1"/><c:axId val="2"/></c:barChart></c:plotArea><c:plotVisOnly val="1"/></c:chart></c:chartSpace>
        """;

    /// <summary>A chart that holds an old copy of cells in every place the model knows.</summary>
    private static string ChartOfCells => $"""
        <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
        <c:chart><c:title>{OldName("S!$B$1")}</c:title><c:plotArea><c:barChart><c:barDir val="col"/>
        <c:ser><c:idx val="0"/><c:order val="0"/>{OldName("S!$B$1")}{LinkedLabels("S!$B$2")}
        <c:cat><c:strRef><c:f>S!$B$1:$B$2</c:f><c:strCache>{OldText}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:f>S!$A$1:$A$3</c:f>{OldNumbers}</c:numRef></c:val>
        <c:extLst><c:ext uri="x" xmlns:c15="{Microsoft}"><c15:datalabelsRange><c15:f>S!$B$1:$B$2</c15:f><c15:dlblRangeCache>{OldText}</c15:dlblRangeCache></c15:datalabelsRange></c:ext></c:extLst></c:ser>
        {LinkedLabels("S!$B$1")}<c:axId val="1"/><c:axId val="2"/></c:barChart>
        <c:scatterChart><c:ser><c:idx val="1"/><c:order val="1"/>{OldName("S!$B$2")}
        <c:xVal><c:numRef><c:f>S!$A$1:$A$3</c:f>{OldNumbers}</c:numRef></c:xVal><c:yVal><c:numRef><c:f>S!$B$1:$B$2</c:f>{OldNumbers}</c:numRef></c:yVal></c:ser>
        <c:axId val="3"/><c:axId val="4"/></c:scatterChart>
        <c:catAx><c:axId val="1"/><c:axPos val="b"/><c:title>{OldName("S!$B$1")}</c:title><c:crossAx val="2"/></c:catAx>
        <c:valAx><c:axId val="2"/><c:axPos val="l"/><c:title>{OldName("S!$B$1")}</c:title><c:crossAx val="1"/></c:valAx>
        </c:plotArea><c:plotVisOnly val="1"/></c:chart></c:chartSpace>
        """;

    /// <summary>Everything a model holds, with the place it stands at: the record and its property.</summary>
    private static IEnumerable<(string Place, object Value)> Model(object whole)
    {
        foreach (PropertyInfo property in PropertiesOf(whole.GetType()))
        {
            object? value = property.GetValue(whole);
            foreach (object one in value is IEnumerable list and not string ? list.Cast<object>() : value is null ? [] : [value])
            {
                yield return ($"{whole.GetType().Name}.{property.Name}", one);
                foreach ((string Place, object Value) inner in IsOfAChart(one.GetType()) ? Model(one) : [])
                {
                    yield return inner;
                }
            }
        }
    }

    /// <summary>The places for cells that the types have, whatever one chart makes of them.</summary>
    private static HashSet<string> PlacesOfCells()
    {
        var places = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();
        var open = new Stack<Type>([typeof(ChartSpace)]);
        while (open.TryPop(out Type? type))
        {
            foreach (PropertyInfo property in seen.Add(type) ? PropertiesOf(type) : [])
            {
                Type held = property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments()[^1] : property.PropertyType;
                if (held == typeof(DataRef))
                {
                    places.Add($"{type.Name}.{property.Name}");
                }
                else if (IsOfAChart(held))
                {
                    open.Push(held);
                }
            }
        }

        return places;
    }

    private static bool IsOfAChart(Type type) => type.Assembly == typeof(ChartSpace).Assembly && !type.IsEnum;

    private static IEnumerable<PropertyInfo> PropertiesOf(Type type) =>
        type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(static property => property.GetIndexParameters().Length == 0);
}
