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

    /// <summary><c>stacked</c> — W4003, F-CHT-stacked, M6.</summary>
    Stacked,

    /// <summary><c>percentStacked</c> — W4003, F-CHT-stacked, M6.</summary>
    PercentStacked,
}

/// <summary><c>c:scatterStyle/@val</c> — what an XY scatter draws (FS-05 §3.5).</summary>
public enum ScatterStyle
{
    /// <summary>A token outside the five below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>none</c> — markers only.</summary>
    None,

    /// <summary><c>marker</c> — markers only.</summary>
    Marker,

    /// <summary><c>line</c> — line only.</summary>
    Line,

    /// <summary><c>lineMarker</c> — line and markers.</summary>
    LineMarker,

    /// <summary><c>smooth</c> — straight-line rendering + W4004 at M1S.</summary>
    Smooth,

    /// <summary><c>smoothMarker</c> — straight-line rendering with markers + W4004 at M1S.</summary>
    SmoothMarker,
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
/// (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §4).
/// </param>
/// <param name="Overlap">
/// <c>c:overlap/@val</c> as a percentage, or <see langword="null"/> when absent. §3.1's default
/// of 0 is the renderer's, and it is ECMA's default rather than the −27 Excel writes explicitly —
/// measured by the same strip (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §4). Carrying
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
/// (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §5).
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
/// carries none. Their content is not read. §3.9 states the geometry of <c>c:hiLowLines</c> and
/// <c>c:upDownBars</c> for the M6 stock family that draws them; on any other family FS-05 states no
/// rule for any of the four, which is <c>OPEN-35</c>(l), and the renderer owes each a report entry
/// rather than a drawing.
/// </param>
/// <param name="Smooth">
/// <c>c:smooth/@val</c> on the plot itself, or <see langword="null"/> when absent — the
/// <c>CT_LineChart</c> child beside the show-markers flag, a different element from the
/// <c>c:smooth</c> a series carries (<see cref="ChartSeries.Smooth"/>). §12's <c>F-CHT-smooth</c>
/// row keys on <c>c:smooth</c> whatever its parent, so the renderer owes this one an entry too.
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
    bool? Smooth);
