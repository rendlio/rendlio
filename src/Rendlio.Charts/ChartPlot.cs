namespace Rendlio.Charts;

/// <summary><c>c:barDir/@val</c> — which way a <c>c:barChart</c>'s bars run (FS-05 §3.1).</summary>
public enum BarDirection
{
    /// <summary>A token outside the two below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>col</c> — vertical bars, slots left to right.</summary>
    Column,

    /// <summary><c>bar</c> — horizontal bars, §3.1's transposed half.</summary>
    Bar,
}

/// <summary>
/// <c>c:grouping/@val</c> — how a bar, line or area plot stacks its series (FS-05 §3, §12).
/// </summary>
public enum Grouping
{
    /// <summary>A token outside the four below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>clustered</c> — §3.1's M1S bar grouping.</summary>
    Clustered,

    /// <summary><c>standard</c> — §3.2's and §3.4's M1S line and area grouping.</summary>
    Standard,

    /// <summary><c>stacked</c> — the series of a category stand on each other (F-CHT-stacked).</summary>
    Stacked,

    /// <summary><c>percentStacked</c> — the same as shares of the category's whole.</summary>
    PercentStacked,
}

/// <summary><c>c:scatterStyle/@val</c> — by which Excel draws nothing differently: every series says for itself (FS-05 §3.5).</summary>
public enum ScatterStyle
{
    /// <summary>A token outside the five below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>marker</c>.</summary>
    Marker,

    /// <summary><c>line</c>.</summary>
    Line,

    /// <summary><c>lineMarker</c>, which is what Excel writes for all of them.</summary>
    LineMarker,

    /// <summary><c>smooth</c>.</summary>
    Smooth,

    /// <summary><c>smoothMarker</c>.</summary>
    SmoothMarker,
}

/// <summary><c>c:radarStyle/@val</c> — whether a radar's series are lines or fill what they enclose (FS-05 §3.8).</summary>
public enum RadarStyle
{
    /// <summary>A token outside the three below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>standard</c> — lines. Excel draws it as <see cref="Marker"/>: every series says for itself.</summary>
    Standard,

    /// <summary><c>marker</c> — lines with markers.</summary>
    Marker,

    /// <summary><c>filled</c> — each series fills the polygon it encloses.</summary>
    Filled,
}

/// <summary>
/// <c>c:upDownBars</c> — the bars between the first and the last series of a stock or a line plot (FS-05 §3.9).
/// </summary>
/// <param name="GapWidth"><c>c:gapWidth/@val</c> as a percentage of a bar's width, or <see langword="null"/> when absent.</param>
/// <param name="UpFill">What fills a bar that ends over where it begins, or <see langword="null"/> when nothing is stated.</param>
/// <param name="UpLine">That bar's outline, or <see langword="null"/> when nothing is stated.</param>
/// <param name="DownFill">What fills a bar that ends under where it begins, or <see langword="null"/> when nothing is stated.</param>
/// <param name="DownLine">That bar's outline, or <see langword="null"/> when nothing is stated.</param>
public sealed record UpDownBars(
    int? GapWidth,
    FillStyle? UpFill,
    LineStyle? UpLine,
    FillStyle? DownFill,
    LineStyle? DownLine)
{
    /// <summary>Whether the up bars' <c>c:spPr</c> says which effects they have, none included: otherwise the chart's style gives them some.</summary>
    public bool UpStatesEffectList { get; init; }

    /// <summary>The same of the down bars.</summary>
    public bool DownStatesEffectList { get; init; }
}

/// <summary>
/// One chart-type child of a <c>c:plotArea</c> — a family, its family-level settings and its
/// series (FS-05 §1, §3).
/// </summary>
/// <remarks>
/// <b>One record for every family.</b> The settings below are the union of what §3's six families
/// read, and a member is null on a plot whose element does not declare it: a
/// <c>c:pieChart</c> has no <see cref="GapWidth"/>, a <c>c:barChart</c> no
/// <see cref="FirstSliceAng"/>. A record per family would put six near-identical shapes in front
/// of a renderer that dispatches on <see cref="Element"/> anyway, and would still need this one
/// for the families §12 reports and §3 does not render.
/// </remarks>
/// <param name="Element">
/// The chart-type element's local name, verbatim — <c>barChart</c>, <c>lineChart</c>,
/// <c>pieChart</c>, <c>areaChart</c>, <c>scatterChart</c>, or the name of a family §3 does not
/// render (<c>doughnutChart</c>, <c>bar3DChart</c>, a later dialect's). A raw token rather than an
/// enumeration because <b>W4002</b>'s template quotes it ("Chart type {element} not supported"),
/// and because the set of names a file may write is open in a way §3's six families are not.
/// </param>
/// <param name="BarDir"><c>c:barDir/@val</c>, or <see langword="null"/> when the element is absent.</param>
/// <param name="Grouping"><c>c:grouping/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="VaryColors">
/// <c>c:varyColors/@val</c>, or <see langword="null"/> when absent — §7's "pie always, others when
/// val=1 and m == 1" is the renderer's rule and its pie default is not applied here.
/// </param>
/// <param name="GapWidth">
/// <c>c:gapWidth/@val</c> as a percentage, or <see langword="null"/> when absent. §3.1's default
/// of 150 belongs to the renderer, and it is measured rather than assumed: stripping the element
/// from a part Excel had saved resolved to 150
/// (the unpublished oracle-probe record FS-05-open-1-13 §4).
/// </param>
/// <param name="Overlap">
/// <c>c:overlap/@val</c> as a percentage, or <see langword="null"/> when absent. §3.1's default
/// of 0 is the renderer's, and it is ECMA's default rather than the −27 Excel writes explicitly —
/// measured by the same strip (the unpublished oracle-probe record FS-05-open-1-13 §4). Carrying
/// absence here is what lets the renderer apply it without losing what the file said.
/// </param>
/// <param name="ScatterStyle"><c>c:scatterStyle/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="FirstSliceAng">
/// <c>c:firstSliceAng/@val</c> in degrees, or <see langword="null"/> when absent (§3.3's default 0
/// is the renderer's).
/// </param>
/// <param name="ShowMarker">
/// <c>c:marker/@val</c> — a <c>c:lineChart</c>'s show-markers flag, which is a different element
/// from the <c>c:marker</c> a series carries. §12's <c>F-CHT-markers</c> row turns on exactly that
/// distinction: its second arm is a <c>c:marker</c> whose <b>parent is <c>c:ser</c></b> and which
/// has no <c>c:symbol</c> child, and the parent test is what keeps this flag out of it
/// (the unpublished oracle-probe record FS-05-open-1-13 §5).
/// <see langword="null"/> when absent.
/// </param>
/// <param name="Labels">The plot-level <c>c:dLbls</c>, or <see langword="null"/> when absent.</param>
/// <param name="Series">The <c>c:ser</c> children in document order, which §7 makes the colour order.</param>
/// <param name="AxisIds">
/// The <c>c:axId/@val</c> children in document order — the pair §1 binds the plot's series to,
/// resolved against <see cref="PlotArea.Axes"/> by the renderer.
/// </param>
/// <param name="Decorations">
/// The plot-level lines and bars the element carries, by local name in document order —
/// <c>dropLines</c>, <c>hiLowLines</c>, <c>upDownBars</c>, <c>serLines</c> — and empty when it
/// carries none. What they are drawn with stands in <see cref="DropLine"/>, <see cref="HighLowLine"/>,
/// <see cref="UpDownBars"/> and <see cref="SeriesLine"/>; only this list says whether the element is there, because
/// one that states nothing is drawn all the same.
/// </param>
/// <param name="Smooth">
/// <c>c:smooth/@val</c> on the plot itself, or <see langword="null"/> when absent — the
/// <c>CT_LineChart</c> child beside the show-markers flag, a different element from the
/// <c>c:smooth</c> a series carries (<see cref="ChartSeries.Smooth"/>). It counts for the series that
/// state none of their own (§3.6).
/// </param>
public sealed record ChartPlot(
    string Element,
    BarDirection? BarDir,
    Grouping? Grouping,
    bool? VaryColors,
    int? GapWidth,
    int? Overlap,
    ScatterStyle? ScatterStyle,
    int? FirstSliceAng,
    bool? ShowMarker,
    DataLabels? Labels,
    IReadOnlyList<ChartSeries> Series,
    IReadOnlyList<uint> AxisIds,
    IReadOnlyList<string> Decorations,
    bool? Smooth)
{
    /// <summary>What <c>c:serLines</c> states its lines are drawn with, or <see langword="null"/> when it states nothing.</summary>
    public LineStyle? SeriesLine { get; init; }

    /// <summary>What <c>c:dropLines</c> states its lines are drawn with, or <see langword="null"/> when it states nothing.</summary>
    public LineStyle? DropLine { get; init; }

    /// <summary>What <c>c:hiLowLines</c> states its lines are drawn with, or <see langword="null"/> when it states nothing.</summary>
    public LineStyle? HighLowLine { get; init; }

    /// <summary><c>c:upDownBars</c>, or <see langword="null"/> when absent.</summary>
    public UpDownBars? UpDownBars { get; init; }

    /// <summary>
    /// <c>c:holeSize/@val</c> of a <c>c:doughnutChart</c> as a percentage of its outer radius, or <see langword="null"/>
    /// when absent — which is no hole at all (§3.7).
    /// </summary>
    public int? HoleSize { get; init; }

    /// <summary><c>c:radarStyle/@val</c> of a <c>c:radarChart</c>, or <see langword="null"/> when absent.</summary>
    public RadarStyle? RadarStyle { get; init; }
}
