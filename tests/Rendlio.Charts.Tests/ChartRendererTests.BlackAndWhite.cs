using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7.2 on hand-built charts: what Excel prints of a chart on a sheet that asks for black and white. The colours
/// were read off its pages (16.0.20625, 31 December 2026); <c>LAY/black-and-white</c> holds one of each kind.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>The text of an axis or a legend as Excel writes it.</summary>
    private const string WholeText = """
        <c:txPr><a:bodyPr rot="0" spcFirstLastPara="1" vertOverflow="ellipsis" vert="horz" wrap="square" anchor="ctr" anchorCtr="1"/><a:p><a:pPr>
        <a:defRPr sz="900" b="0" i="0" u="none" strike="noStrike" kern="1200" baseline="0"><a:solidFill><a:schemeClr val="tx1"/></a:solidFill>
        <a:latin typeface="+mn-lt"/><a:ea typeface="+mn-ea"/><a:cs typeface="+mn-cs"/></a:defRPr></a:pPr></a:p></c:txPr>
        """;

    private const string WholeLook = "<c:spPr><a:noFill/><a:ln><a:noFill/></a:ln><a:effectLst/></c:spPr>";

    /// <summary>The black dots among the 64 of the pattern of each of the first twenty series.</summary>
    private static readonly int[] BlackDots = [64, 0, 32, 56, 16, 4, 32, 32, 32, 32, 32, 48, 16, 16, 16, 16, 28, 16, 2, 64];

    /// <summary>
    /// A series that states no fill is black, white or a pattern, by its number among nineteen, in a black edge of 0.75 pt
    /// whatever the theme's lines are; and the report says that a pattern is drawn as a grey.
    /// </summary>
    [Fact]
    public void Bars_without_a_fill_are_black_white_and_patterned()
    {
        ChartSeries[] series = [.. Enumerable.Range(0, 20).Select(static index => Series(index, $"s{index}", [10.0]))];

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(ColumnPlot() with { Series = series }, Axes()));

        ops.OfType<IrFillRectOp>().TakeLast(20).Select(static bar => bar.Rgba).ShouldBe(BlackDots.Select(static dots => GreyOf(255 - (255.0 * dots / 64))));
        ops.OfType<IrStrokePathOp>().TakeLast(20).ShouldAllBe(static edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == 0.75);
        FeatureEntry colours = Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors && entry.Status == FeatureStatus.Approximated);
        colours.Detail.ShouldNotBeNull().ShouldContain("pattern of black dots");
    }

    /// <summary>
    /// A negative bar that changes places with its background has its pattern the other way round, and is white where the
    /// series is black and where it is white (measured for each of the nineteen).
    /// </summary>
    [Fact]
    public void Negative_bars_have_the_pattern_the_other_way_round()
    {
        ChartSeries[] series = [.. Enumerable.Range(0, 20).Select(static index => Series(index, $"s{index}", [-10.0]) with { InvertIfNegative = true })];

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(ColumnPlot() with { Series = series }, Axes()));

        ops.OfType<IrFillRectOp>().TakeLast(20).Select(static bar => bar.Rgba)
            .ShouldBe(BlackDots.Select(static dots => GreyOf(dots is 0 or 64 ? 255 : 255.0 * dots / 64)));
        ops.OfType<IrStrokePathOp>().TakeLast(20).ShouldAllBe(static edge => edge.Rgba == Rgba.Black.Value);
    }

    /// <summary>Two series are black and white in Excel too, so that nothing is approximated.</summary>
    [Fact]
    public void A_chart_of_two_series_is_drawn_as_Excel_prints_it()
    {
        IReadOnlyList<IrOp> ops = PaintBlack(Chart(ColumnPlot(), Axes()));

        ops.OfType<IrFillRectOp>().TakeLast(6).Select(static bar => bar.Rgba).Distinct().ShouldBe([Rgba.Black.Value, Rgba.White.Value]);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>Whatever states a colour has the grey of it, and as much of what is behind it shows through.</summary>
    [Fact]
    public void What_states_a_colour_is_grey()
    {
        ChartPlot plot = ColumnPlot();
        ChartSeries red = plot.Series[0] with { Fill = Solid(Rgba.FromRgb(255, 0, 0)), Line = new LineStyle(Rgba.FromRgb(0, 176, 80), 2.0, false, false, false) };
        ChartSeries clear = plot.Series[1] with { Fill = Solid(new Rgba(0x0000FF80)) };
        ChartSpace chart = Chart(plot with { Series = [red, clear] }, Axes()) with
        {
            AreaFill = Solid(Rgba.FromRgb(255, 255, 0)),
            TxPr = new TextProps(null, null, null, null, Rgba.FromRgb(192, 0, 0), null, false, false),
        };

        IReadOnlyList<IrOp> ops = PaintBlack(chart);

        ops.OfType<IrFillRectOp>().First().Rgba.ShouldBe(0xEDEDEDFFu);
        ops.OfType<IrFillRectOp>().TakeLast(6).Select(static bar => bar.Rgba).Distinct().ShouldBe([0x363636FFu, 0x12121280u]);
        ops.OfType<IrStrokePathOp>().Count(static edge => edge.Rgba == 0x848484FFu && edge.WidthPt == 2.0).ShouldBe(3);
        ops.OfType<IrTextOp>().ShouldAllBe(static text => text.Rgba == 0x292929FFu);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A text is black where the chart states that nothing fills it, and in the grey of its colour where a fill is stated
    /// or left to Excel (measured on sixteen charts, with a style part and without).
    /// </summary>
    [Theory]
    [InlineData("none", 0x000000FFu)]
    [InlineData("solid", 0x292929FFu)]
    [InlineData("unstated", 0x292929FFu)]
    public void A_text_is_black_in_a_chart_that_nothing_fills(string area, uint text)
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with
        {
            AreaFill = area switch
            {
                "none" => new FillStyle(FillKind.None, null, null, false, false),
                "solid" => Solid(Rgba.White),
                _ => null,
            },
            TxPr = new TextProps(null, null, null, null, Rgba.FromRgb(192, 0, 0), null, false, false),
        };

        IrTextOp[] texts = [.. PaintBlack(chart).OfType<IrTextOp>()];

        texts.ShouldNotBeEmpty();
        texts.ShouldAllBe(op => op.Rgba == text);
    }

    /// <summary>A line and its markers are black. In the legend the marker is filled as a bar of the series would be.</summary>
    [Fact]
    public void Lines_and_markers_are_black_and_the_legend_shows_the_patterns()
    {
        ChartSeries[] series = [.. Enumerable.Range(0, 3).Select(static index => Line(index, $"s{index}", [10.0 + index, 20.0], Circle()))];

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(LinePlot(series), Axes()) with { Legend = RightLegend() });

        Polylines(ops, Rgba.Black.Value).Count(static line => line.WidthPt == 2.25).ShouldBeGreaterThanOrEqualTo(3);
        ops.OfType<IrFillPathOp>().Select(static marker => marker.Rgba)
            .ShouldBe([.. Enumerable.Repeat(Rgba.Black.Value, 7), Rgba.White.Value, GreyOf(127.5)]);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>The slices of a pie are its points, and those have the patterns.</summary>
    [Fact]
    public void Slices_are_patterned_one_by_one()
    {
        IReadOnlyList<IrOp> ops = PaintBlack(Chart(PiePlot(PieSeries(0, "pie", [1.0, 1.0, 1.0]))));

        ops.OfType<IrFillPathOp>().Select(static slice => slice.Rgba).ShouldBe([Rgba.Black.Value, Rgba.White.Value, GreyOf(127.5)]);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// A chart with a style part whose every element states its look: the colours its style gave count as none, one of
    /// somebody's own is grey, and the report says that such a colour may be the style's.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_colours_of_a_chart_style_count_as_none(bool every)
    {
        ChartPlot plot = ColumnPlot();
        LineStyle none = new(null, null, true, false, false);
        ChartSeries[] series =
        [
            Series(0, "a", [10.0]) with { Fill = Solid(ThemeAccent1), Line = none },
            Series(1, "b", [10.0]) with { Fill = Solid(ThemeAccent2), Line = none },
            Series(2, "c", [10.0]) with { Fill = Solid(ThemeAccent1), Line = none },
        ];

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(plot with { Series = series }, Axes()) with { HasStylePart = true, StatesEveryLook = every });

        ops.OfType<IrFillRectOp>().TakeLast(3).Select(static bar => bar.Rgba)
            .ShouldBe(every ? [Rgba.Black.Value, Rgba.White.Value, 0x6E6E6EFFu] : [0x6E6E6EFFu, 0x8F8F8FFFu, 0x6E6E6EFFu]);
        FeatureEntry colours = Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors);
        colours.Status.ShouldBe(every ? FeatureStatus.Approximated : FeatureStatus.Rendered);
        (colours.Detail?.Contains("the style's own set", StringComparison.Ordinal) ?? false).ShouldBe(every);
    }

    /// <summary>
    /// Excel knows the style's colours again only when nothing at all was left without a look: one element whose
    /// <c>c:spPr</c> says nothing of effects, or one axis whose text is not stated in full, and every colour is grey
    /// (measured on fifty charts, each with one thing taken out of one that Excel wrote).
    /// </summary>
    [Theory]
    [InlineData("", "", true)]
    [InlineData("<c:chartArea/>", "", false)]
    [InlineData("<c:plotArea/>", "", false)]
    [InlineData("<c:title/>", "", false)]
    [InlineData("<c:legend/>", "", false)]
    [InlineData("<c:ser/>", "", false)]
    [InlineData("<c:catAx/>", "", false)]
    [InlineData("<c:majorGridlines/>", "", false)]
    [InlineData("", "<c:catAx/>", false)]
    [InlineData("", "<c:legend/>", false)]
    [InlineData("", "rot", false)]
    [InlineData("", "spcFirstLastPara", false)]
    [InlineData("", "vertOverflow", false)]
    [InlineData("", "vert", true)]
    [InlineData("", "wrap", false)]
    [InlineData("", "anchor", false)]
    [InlineData("", "anchorCtr", false)]
    [InlineData("", "sz", false)]
    [InlineData("", "kern", false)]
    [InlineData("", "latin", false)]
    [InlineData("", "ea", false)]
    [InlineData("", "cs", false)]
    [InlineData("", "solidFill", false)]
    [InlineData("", "b", true)]
    [InlineData("", "u", true)]
    [InlineData("", "baseline", true)]
    public void An_element_without_a_whole_look_makes_a_chart_state_its_colours(string noEffects, string noText, bool every)
    {
        string body = $"""
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><c:chart>
            <c:title><c:overlay val="0"/>{Look("title")}</c:title>
            <c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:ser><c:idx val="0"/><c:order val="0"/>{Look("ser")}</c:ser><c:axId val="1"/><c:axId val="2"/></c:barChart>
            <c:catAx><c:axId val="1"/><c:delete val="0"/>{Look("catAx")}{Text("catAx")}<c:crossAx val="2"/></c:catAx>
            <c:valAx><c:axId val="2"/><c:delete val="1"/><c:majorGridlines>{Look("majorGridlines")}</c:majorGridlines>{Look("valAx")}<c:crossAx val="1"/></c:valAx>
            {Look("plotArea")}</c:plotArea>
            <c:legend><c:legendPos val="r"/>{Look("legend")}{Text("legend")}</c:legend></c:chart>{Look("chartArea")}</c:chartSpace>
            """;

        ChartRun.Model(body).ShouldNotBeNull().StatesEveryLook.ShouldBe(every);

        string Look(string element) => noEffects == $"<c:{element}/>"
            ? WholeLook.Replace("<a:effectLst/>", string.Empty, StringComparison.Ordinal)
            : WholeLook;
        string Text(string element) => noText == $"<c:{element}/>"
            ? string.Empty
            : WholeText.Replace($" {noText}=", " other=", StringComparison.Ordinal).Replace($"<a:{noText} ", "<a:other ", StringComparison.Ordinal)
                .Replace($"a:{noText}>", "a:other>", StringComparison.Ordinal);
    }

    /// <summary>
    /// A shape states its look with a fill, a line and its effects. What is itself a line has no fill in Excel's files: the
    /// gridlines, and the series of a line chart or a scatter chart.
    /// </summary>
    [Theory]
    [InlineData("barChart", "<a:noFill/>", "", false)]
    [InlineData("barChart", "", "<a:noFill/>", true)]
    [InlineData("areaChart", "<a:noFill/>", "", false)]
    [InlineData("lineChart", "<a:noFill/>", "", true)]
    [InlineData("scatterChart", "<a:noFill/>", "", true)]
    [InlineData("radarChart", "<a:noFill/>", "", true)]
    [InlineData("stockChart", "<a:noFill/>", "", true)]
    [InlineData("lineChart", "<a:ln><a:noFill/></a:ln>", "", false)]
    [InlineData("barChart", "<a:ln><a:noFill/></a:ln>", "", false)]
    [InlineData("barChart", "", "<a:ln><a:noFill/></a:ln>", false)]
    [InlineData("barChart", "", "<a:effectLst/>", false)]
    public void A_shape_states_its_look_with_a_fill_a_line_and_its_effects(string element, string notOfTheSeries, string notOfTheGridlines, bool every)
    {
        string body = $"""
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><c:chart>
            <c:plotArea><c:layout/><c:{element}><c:ser><c:idx val="0"/><c:order val="0"/>{Without(notOfTheSeries)}
            <c:marker><c:symbol val="none"/></c:marker><c:dPt><c:idx val="0"/>{Without(notOfTheSeries)}</c:dPt></c:ser><c:axId val="1"/><c:axId val="2"/></c:{element}>
            <c:valAx><c:axId val="2"/><c:delete val="1"/><c:majorGridlines>{Without(notOfTheGridlines)}</c:majorGridlines><c:crossAx val="1"/></c:valAx>
            {WholeLook}</c:plotArea></c:chart>{WholeLook}</c:chartSpace>
            """;

        ChartRun.Model(body).ShouldNotBeNull().StatesEveryLook.ShouldBe(every);
    }

    /// <summary>
    /// A chart is no more whole when one of its markers or labels is not, or what is drawn by nothing here: a trendline,
    /// error bars, drop lines, up and down bars. Leader lines, the second colour of negative bars and series lines without
    /// a shape do not count.
    /// </summary>
    [Theory]
    [InlineData("lineChart", "<c:marker><c:symbol val=\"none\"/></c:marker>", true)]
    [InlineData("lineChart", "<c:marker><c:symbol val=\"circle\"/>look</c:marker>", true)]
    [InlineData("lineChart", "<c:marker><c:symbol val=\"circle\"/>no fill</c:marker>", false)]
    [InlineData("lineChart", "<c:marker><c:symbol val=\"circle\"/>no line</c:marker>", false)]
    [InlineData("lineChart", "<c:marker><c:symbol val=\"circle\"/></c:marker>", false)]
    [InlineData("scatterChart", "<c:marker><c:symbol val=\"circle\"/></c:marker>", false)]
    [InlineData("lineChart", "", false)]
    [InlineData("barChart", "", true)]
    [InlineData("radarChart", "", true)]
    [InlineData("barChart", "<c:dLbls><c:showVal val=\"1\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls><c:showVal val=\"0\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls><c:delete val=\"1\"/></c:dLbls>", true)]
    [InlineData("barChart", "</c:ser><c:dLbls><c:showVal val=\"1\"/></c:dLbls><c:ser>look", true)]
    [InlineData("barChart", "<c:dLbls>half<c:showVal val=\"1\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/></c:dLbl>text</c:dLbls>", true)]
    [InlineData("barChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/>look text</c:dLbl>text</c:dLbls>", true)]
    [InlineData("barChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/>text</c:dLbl>text</c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/>look</c:dLbl>text</c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls>look text<c:showVal val=\"1\"/></c:dLbls>", true)]
    [InlineData("barChart", "<c:dLbls>text<c:showVal val=\"1\"/></c:dLbls>", true)]
    [InlineData("barChart", "<c:dLbls>look<c:showVal val=\"1\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls>no fill text<c:showVal val=\"1\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:dLbls>no line text<c:showVal val=\"1\"/></c:dLbls>", false)]
    [InlineData("barChart", "<c:trendline>no fill</c:trendline>", true)]
    [InlineData("barChart", "<c:trendline>no line</c:trendline>", false)]
    [InlineData("barChart", "<c:trendline>look<c:trendlineLbl>no fill</c:trendlineLbl></c:trendline>", false)]
    [InlineData("barChart", "<c:errBars>no fill</c:errBars>", true)]
    [InlineData("barChart", "<c:errBars>no line</c:errBars>", false)]
    [InlineData("barChart", "</c:ser><c:serLines>no line</c:serLines><c:ser>look", false)]
    [InlineData("barChart", "</c:ser><c:upDownBars><c:upBars>look</c:upBars><c:downBars>look</c:downBars></c:upDownBars><c:ser>look", true)]
    [InlineData("barChart", "</c:ser><c:upDownBars><c:upBars>look</c:upBars><c:downBars>no fill</c:downBars></c:upDownBars><c:ser>look", false)]
    [InlineData("barChart", "</c:ser><c:serLines/><c:ser>look", true)]
    [InlineData("pieChart", "<c:dLbls>look text<c:showVal val=\"1\"/><c:leaderLines>no line</c:leaderLines></c:dLbls>", true)]
    [InlineData("barChart", "<c:dLbls>look text<c:extLst><c:ext><c15:leaderLines xmlns:c15=\"http://schemas.microsoft.com/office/drawing/2012/chart\">no line</c15:leaderLines></c:ext></c:extLst></c:dLbls>", true)]
    [InlineData("barChart", "<c:extLst><c:ext><c14:invertSolidFillFmt xmlns:c14=\"http://schemas.microsoft.com/office/drawing/2007/8/2/chart\"><c14:spPr><a:solidFill/></c14:spPr></c14:invertSolidFillFmt></c:ext></c:extLst>", true)]
    public void Whatever_a_chart_states_counts_for_its_look(string element, string content, bool every)
    {
        string series = content
            .Replace("no fill", Without("<a:noFill/>"), StringComparison.Ordinal)
            .Replace("no line", Without("<a:ln><a:noFill/></a:ln>"), StringComparison.Ordinal)
            .Replace("look", WholeLook, StringComparison.Ordinal)
            .Replace("text", WholeText, StringComparison.Ordinal)
            .Replace("half", WholeText.Replace(" kern=", " other=", StringComparison.Ordinal), StringComparison.Ordinal);

        ChartRun.Model(Sliced(element, $"<c:ser><c:idx val=\"0\"/>{WholeLook}{series}</c:ser>")).ShouldNotBeNull().StatesEveryLook.ShouldBe(every);
    }

    /// <summary>The shadow of a trendline that is not drawn is none that the chart owes; one of a series or a label is.</summary>
    [Theory]
    [InlineData("trendline", false)]
    [InlineData("dLbls", true)]
    [InlineData("marker", true)]
    public void An_effect_counts_where_its_shape_is_drawn(string element, bool states)
    {
        string look = WholeLook.Replace("<a:effectLst/>", "<a:effectLst><a:outerShdw/></a:effectLst>", StringComparison.Ordinal);

        ChartRun.Model(Sliced("lineChart", $"<c:ser><c:idx val=\"0\"/>{WholeLook}<c:{element}>{look}</c:{element}></c:ser>"))
            .ShouldNotBeNull().StatesEffects.ShouldBe(states);
    }

    private static string Without(string part)
    {
        int at = part.Length == 0 ? -1 : WholeLook.IndexOf(part, StringComparison.Ordinal);
        return at < 0 ? WholeLook : WholeLook.Remove(at, part.Length);
    }

    /// <summary>
    /// Excel writes no look for the series of a pie, but one for each slice: the series counts as whole when none is left
    /// out. So it is with columns that are coloured one by one; any other series of columns has to state its own.
    /// </summary>
    [Theory]
    [InlineData("pieChart", "0 1", true)]
    [InlineData("doughnutChart", "0 1", true)]
    [InlineData("pieChart", "1 0 1", true)]
    [InlineData("pieChart", "0", false)]
    [InlineData("pieChart", "0 0", false)]
    [InlineData("pieChart", "0 2", false)]
    [InlineData("pieChart", "", false)]
    [InlineData("barChart", "0 1", false)]
    [InlineData("barChart", "0 1", false, "<c:varyColors val=\"0\"/>")]
    [InlineData("barChart", "0 1", true, "<c:varyColors val=\"1\"/>")]
    [InlineData("barChart", "0", false, "<c:varyColors val=\"1\"/>")]
    public void A_pie_states_its_look_slice_by_slice(string element, string slices, bool every, string vary = "") =>
        ChartRun.Model(Sliced(element, vary + Ring(0, slices))).ShouldNotBeNull().StatesEveryLook.ShouldBe(every);

    /// <summary>A pie or a ring of several series counts as whole only when every one of them has labels.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public void Rings_state_their_look_with_labels_in_each(bool first, bool second, bool every)
    {
        foreach (string element in new[] { "pieChart", "doughnutChart" })
        {
            ChartRun.Model(Sliced(element, Ring(0, "0 1", first) + Ring(1, "0 1", second))).ShouldNotBeNull().StatesEveryLook.ShouldBe(every);
        }
    }

    private static string Sliced(string element, string series) => $"""
        <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><c:chart>
        <c:plotArea><c:layout/><c:{element}>{series}</c:{element}>{WholeLook}</c:plotArea></c:chart>{WholeLook}</c:chartSpace>
        """;

    private static string Ring(int index, string slices, bool labels = false)
    {
        string points = string.Concat(slices.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static slice => $"<c:dPt><c:idx val=\"{slice}\"/>{WholeLook}</c:dPt>"));
        return $"""
            <c:ser><c:idx val="{index}"/><c:order val="{index}"/>{points}{(labels ? $"<c:dLbls>{WholeLook}{WholeText}<c:showVal val=\"1\"/></c:dLbls>" : string.Empty)}
            <c:val><c:numRef><c:f>data!$A$1:$B$1</c:f><c:numCache><c:ptCount val="2"/><c:pt idx="0"><c:v>1</c:v></c:pt><c:pt idx="1"><c:v>2</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser>
            """;
    }

    /// <summary>
    /// In a chart whose style Excel knows again the box of a label without a fill has the pattern of its series, whatever
    /// the series itself is filled with, and one without an edge a black one; in any other chart there is no box.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Labels_without_a_look_have_the_pattern_of_their_series(bool every, bool stated)
    {
        DataLabels labels = Values with { Fill = stated ? Nothing : null, Line = stated ? NoLine : null };
        ChartSeries[] series =
        [
            .. Enumerable.Range(0, 3).Select(index =>
                Series(index, $"s{index}", [10.0]) with { Labels = labels, Fill = Solid(Rgba.FromRgb(255, 0, 0)) }),
        ];
        ChartSpace chart = Chart(ColumnPlot() with { Series = series }, Axes()) with { HasStylePart = true, StatesEveryLook = every };

        IReadOnlyList<IrOp> ops = PaintBlack(chart);

        // The boxes come last: first of all there is a bar for each series, red made grey.
        uint[] fills = [.. ops.OfType<IrFillRectOp>().Select(static rect => rect.Rgba)];
        uint[] boxes = every ? [Rgba.Black.Value, Rgba.White.Value, GreyOf(127.5)] : [];
        Paint(chart).OfType<IrFillRectOp>().Count(static rect => rect.Rgba != 0xFF0000FFu).ShouldBe(fills.Length - boxes.Length - 3, "in colours there is no box");
        fills.TakeLast(3 + boxes.Length).ShouldBe([0x363636FFu, 0x363636FFu, 0x363636FFu, .. boxes]);
        int edges = ops.OfType<IrStrokePathOp>().Count(static edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == 0.75);
        (edges - PaintBlack(Unlabelled(chart)).OfType<IrStrokePathOp>()
            .Count(static edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == 0.75)).ShouldBe(boxes.Length);
    }

    /// <summary>
    /// The grey that stands for a box's dots is said as it is for a bar's, also where no bar has any: here each series
    /// states its fill. Two series have black and white alone, and a box that states a fill has that: nothing to say.
    /// </summary>
    [Theory]
    [InlineData(2, false, false, false)]
    [InlineData(3, false, false, true)]
    [InlineData(3, true, false, false)]
    [InlineData(3, true, true, true)]
    public void The_dots_of_a_labels_box_are_reported(int count, bool filled, bool butOne, bool dotted)
    {
        DataLabels labels = Values with
        {
            Fill = filled ? Solid(Rgba.White) : null,
            Points = [new PointLabel(0, butOne ? Values with { Fill = Nothing } : Values)],
        };
        ChartSeries[] series =
        [
            .. Enumerable.Range(0, count).Select(index =>
                Series(index, $"s{index}", [10.0]) with { Labels = labels, Fill = Solid(Rgba.FromRgb(255, 0, 0)) }),
        ];
        ChartSpace chart = Chart(ColumnPlot() with { Series = series }, Axes()) with { HasStylePart = true, StatesEveryLook = true };

        PaintBlack(chart);

        Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors).Detail.ShouldNotBeNull()
            .Contains("pattern of black dots", StringComparison.Ordinal).ShouldBe(dotted);
    }

    /// <summary>
    /// In any chart what a label's shape leaves unsaid is Excel's own: a fill alone has a black edge round it, and in an
    /// edge alone is the pattern of the series. What it states to be empty stays so, and labels without a shape have no box.
    /// </summary>
    [Theory]
    [InlineData("yellow", "", true, true)]
    [InlineData("none", "", false, true)]
    [InlineData("", "none", true, false)]
    [InlineData("", "unpainted", true, true)]
    [InlineData("none", "none", false, false)]
    [InlineData("", "", false, false)]
    [InlineData("empty", "", true, true)]
    public void What_the_shape_of_a_label_leaves_unsaid_is_Excels(string fill, string line, bool filled, bool edged)
    {
        DataLabels labels = Values with
        {
            HasShape = fill == "empty",
            Fill = fill switch { "yellow" => Solid(Rgba.FromRgb(255, 255, 0)), "none" => Nothing, _ => null },
            Line = line switch { "unpainted" => new LineStyle(null, 3.0, false, false, false) { FillUnstated = true }, "none" => NoLine, _ => null },
        };
        ChartSeries one = Series(0, "a", [10.0]) with { Labels = labels, Fill = Solid(Rgba.FromRgb(255, 0, 0)), Line = NoLine };

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(ColumnPlot() with { Series = [one] }, Axes()));

        uint[] box = filled ? [fill == "yellow" ? Rgba.FromRgb(255, 255, 0).ToGrey().Value : Rgba.Black.Value] : [];
        ops.OfType<IrFillRectOp>().Select(static rect => rect.Rgba).SkipWhile(static colour => colour != 0x363636FFu)
            .ShouldBe([0x363636FFu, .. box]);
        double width = line == "unpainted" ? 3.0 : 0.75;
        ops.OfType<IrStrokePathOp>().Count(edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == width).ShouldBe(edged ? 1 : 0);
    }

    /// <summary>A shape that says nothing is one all the same.</summary>
    [Theory]
    [InlineData("<c:spPr/>", true)]
    [InlineData("<c:spPr><a:effectLst/></c:spPr>", true)]
    [InlineData("", false)]
    public void A_label_says_whether_it_has_a_shape(string shape, bool has)
    {
        string labels = $"<c:dLbls><c:dLbl><c:idx val=\"0\"/>{shape}</c:dLbl>{shape}<c:showVal val=\"1\"/></c:dLbls>";

        DataLabels read = ChartRun.Model(Sliced("barChart", $"<c:ser><c:idx val=\"0\"/>{labels}</c:ser>")).ShouldNotBeNull()
            .PlotArea.Plots.ShouldHaveSingleItem().Series.ShouldHaveSingleItem().Labels.ShouldNotBeNull();

        read.HasShape.ShouldBe(has);
        read.Points.ShouldHaveSingleItem().Labels.HasShape.ShouldBe(has);
    }

    /// <summary>
    /// What a label states of its box has the grey of its colour, its fill and its edge each for itself; and a point that
    /// says nothing of its own box has the one of the other labels.
    /// </summary>
    [Fact]
    public void What_a_label_states_of_its_box_is_grey()
    {
        DataLabels labels = Values with
        {
            Fill = Solid(Rgba.FromRgb(255, 255, 0)),
            Line = NoLine,
            Points =
            [
                new PointLabel(1, Values),
                new PointLabel(2, Values with { Fill = Nothing, Line = new LineStyle(Rgba.FromRgb(0, 176, 80), 2.0, false, false, false) }),
            ],
        };
        ChartSeries one = Series(0, "a", [10.0, 20.0, 30.0]) with { Labels = labels };

        IReadOnlyList<IrOp> ops = PaintBlack(
            Chart(ColumnPlot() with { Series = [one] }, Axes()) with { HasStylePart = true, StatesEveryLook = true });

        uint yellow = Rgba.FromRgb(255, 255, 0).ToGrey().Value;
        ops.OfType<IrFillRectOp>().TakeLast(3).Select(static box => box.Rgba).ShouldBe([yellow, yellow, Rgba.Black.Value]);
        ops.OfType<IrStrokePathOp>().TakeLast(3).Select(static edge => (edge.Rgba, edge.WidthPt))
            .ShouldBe([(Rgba.Black.Value, 0.75), (Rgba.Black.Value, 0.75), (Rgba.FromRgb(0, 176, 80).ToGrey().Value, 2.0)]);
    }

    /// <summary>
    /// A point's own label that states its text and nothing of a box has Excel's in any chart, whatever the other labels
    /// state; one that states neither is like them.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_points_label_with_a_text_of_its_own_and_no_box_has_Excels(bool hasStylePart, bool filled)
    {
        TextProps bold = new(null, null, true, null, null, null, false, false);
        DataLabels labels = Values with
        {
            Fill = filled ? Solid(Rgba.FromRgb(255, 255, 0)) : Nothing,
            Line = NoLine,
            Points = [new PointLabel(1, Values with { TxPr = bold }), new PointLabel(2, Values)],
        };
        ChartSeries one = Series(2, "a", [10.0, 20.0, 30.0]) with { Labels = labels, Fill = Solid(Rgba.FromRgb(255, 0, 0)), Line = NoLine };

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(ColumnPlot() with { Series = [one] }, Axes()) with { HasStylePart = hasStylePart });

        uint[] others = filled ? [Rgba.FromRgb(255, 255, 0).ToGrey().Value] : [];
        ops.OfType<IrFillRectOp>().Select(static rect => rect.Rgba).SkipWhile(static colour => colour != 0x363636FFu)
            .ShouldBe([0x363636FFu, 0x363636FFu, 0x363636FFu, .. others, GreyOf(127.5), .. others]);
        ops.OfType<IrStrokePathOp>().Count(static edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == 0.75).ShouldBe(1);
        Report().Features.Single(static entry => entry.Id == Features.F_CHT_SeriesColors).Detail.ShouldNotBeNull()
            .ShouldContain("pattern of black dots");
    }

    /// <summary>A pie's slices have a pattern each, and its labels are all black, whichever number its series has.</summary>
    [Theory]
    [InlineData("pieChart")]
    [InlineData("pie3DChart")]
    public void The_labels_of_a_pie_are_all_black(string element)
    {
        ChartSeries pie = PieSeries(1, "pie", [1.0, 1.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(PiePlot(pie) with { Element = element }) with { HasStylePart = true, StatesEveryLook = true });

        ops.OfType<IrFillRectOp>().TakeLast(2).Select(static box => box.Rgba).ShouldBe([Rgba.Black.Value, Rgba.Black.Value]);
    }

    /// <summary>
    /// A gradient that a series states runs through the greys of its colours, and a pattern has the greys of both of its
    /// own (read off Excel's pages). A picture lies where it does in colours: who gives it gives it in grey.
    /// </summary>
    [Fact]
    public void A_gradient_a_pattern_and_a_picture_stay_what_they_are()
    {
        IrRect bar = PaintBlack(OneBar(Solid(FillRed), 10.0, invert: false)).OfType<IrFillRectOp>().Single(static op => op.Rgba == FillRed.ToGrey().Value).Rect;

        IReadOnlyList<IrOp> gradient = PaintBlack(OneBar(Banded(Down, RedGoldBlue), 10.0, invert: false));
        At(gradient, bar, 0.5, 0.01).ShouldBeNear(FillRed.ToGrey(), 10);
        At(gradient, bar, 0.5, 0.5).ShouldBeNear(FillGold.ToGrey(), 10);
        At(gradient, bar, 0.5, 0.99).ShouldBeNear(FillBlue.ToGrey(), 10);

        IrFillRectOp pattern = PaintBlack(OneBar(Hatched("cross", FillRed, FillGold), 10.0, invert: false))
            .OfType<IrFillRectOp>().Single(static op => op.Tile is not null);
        (pattern.Rgba, pattern.Tile!.Rgba).ShouldBe((FillRed.ToGrey().Value, FillGold.ToGrey().Value));

        Placed(PaintBlack(OneBar(Pictured(), 10.0, invert: false), static _ => new ChartImage(24.0, 12.0, static place => [new IrImageOp(1, place)])))
            .ShouldHaveSingleItem().ShouldBe(bar);
        Status(Report(), Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
    }

    private static FillStyle Nothing => new(FillKind.None, null, null, false, false);

    private static LineStyle NoLine => new(null, null, true, false, false);

    private static ChartSpace Unlabelled(ChartSpace chart) => chart with
    {
        PlotArea = chart.PlotArea with
        {
            Plots = [.. chart.PlotArea.Plots.Select(static plot => plot with { Series = [.. plot.Series.Select(static one => one with { Labels = null })] })],
        },
    };

    private static uint GreyOf(double level)
    {
        byte grey = (byte)level;
        return Rgba.FromRgb(grey, grey, grey).Value;
    }

    private IReadOnlyList<IrOp> PaintBlack(ChartSpace chart, Func<ChartPicture, ChartImage?>? pictures = null) => ChartRenderer.Plan(
            chart,
            new IrRect(10.0, 20.0, 360.0, 240.0),
            Context() with { InBlackAndWhite = true, Pictures = pictures },
            ReportLocation.ForObject("Sheet1", "Chart 1"))
        .ShouldNotBeNull()
        .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));
}
