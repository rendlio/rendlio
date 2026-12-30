namespace Rendlio.Charts;

/// <summary>
/// <c>c:layoutTarget/@val</c> — which rectangle a manual layout's fractions describe (FS-05 §4.5).
/// </summary>
public enum LayoutTarget
{
    /// <summary>A token outside the two below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>inner</c> — the plot rectangle without its axis labels.</summary>
    Inner,

    /// <summary><c>outer</c> — the plot area including the axis labels and titles.</summary>
    Outer,
}

/// <summary>
/// <c>c:xMode</c>/<c>c:yMode</c>/<c>c:wMode</c>/<c>c:hMode</c> — how one of a manual layout's
/// four fractions is measured.
/// </summary>
public enum LayoutMode
{
    /// <summary>A token outside the two below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>factor</c> — an offset from the automatic position.</summary>
    Factor,

    /// <summary><c>edge</c> — a fraction of the chart area from its left or top edge.</summary>
    Edge,
}

/// <summary>
/// A <c>c:manualLayout</c> — a plot area's, a title's or a legend's (FS-05 §4.5).
/// </summary>
/// <remarks>
/// Fractions of the chart area, exactly as the file writes them: no rectangle is computed here,
/// because §4.5 computes it against the chart area, which this module is handed at render time
/// and not at parse time.
/// </remarks>
/// <param name="Target">
/// <c>c:layoutTarget/@val</c>, or <see langword="null"/> when the element is absent — the schema
/// gives it no default and §4.5 names only <c>inner</c>, so absence is a fact the renderer reads
/// rather than a value substituted here.
/// </param>
/// <param name="X"><c>c:x/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="Y"><c>c:y/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="W"><c>c:w/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="H"><c>c:h/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="XMode"><c>c:xMode/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="YMode"><c>c:yMode/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="WMode"><c>c:wMode/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="HMode"><c>c:hMode/@val</c>, or <see langword="null"/> when absent.</param>
public sealed record ManualLayout(
    LayoutTarget? Target,
    double? X,
    double? Y,
    double? W,
    double? H,
    LayoutMode? XMode,
    LayoutMode? YMode,
    LayoutMode? WMode,
    LayoutMode? HMode);

/// <summary>
/// A <c>c:plotArea</c>: its optional manual layout, its chart-type children and its axes
/// (FS-05 §1, §4.5, §5).
/// </summary>
/// <param name="Layout">
/// <c>c:layout/c:manualLayout</c>, or <see langword="null"/> when the layout is automatic —
/// which is both an absent <c>c:layout</c> and the empty <c>&lt;c:layout/&gt;</c> Excel writes
/// for an automatically placed plot.
/// </param>
/// <param name="Plots">
/// Every chart-type child, in <b>document order</b> — which §1 makes the render order for a combo
/// plot, so the list's order is part of what it states.
/// </param>
/// <param name="Axes">
/// Every <c>c:catAx</c>, <c>c:valAx</c> and <c>c:dateAx</c>, in document order. A plot's
/// <c>c:axId</c> pair addresses these by <see cref="ChartAxis.Id"/>; the binding is left to the
/// renderer because §1's rule about it — a series on a second value axis — is a rendering rule
/// with a warning of its own (W4019).
/// </param>
/// <param name="Fill">
/// <c>c:plotArea/c:spPr</c>'s fill (§4.6's plot-area fill), or <see langword="null"/> when absent.
/// </param>
/// <param name="Line">
/// <c>c:plotArea/c:spPr/a:ln</c>, or <see langword="null"/> when absent.
/// </param>
public sealed record PlotArea(
    ManualLayout? Layout,
    IReadOnlyList<ChartPlot> Plots,
    IReadOnlyList<ChartAxis> Axes,
    FillStyle? Fill,
    LineStyle? Line)
{
    /// <summary>Whether the plot area states a <c>c:dTable</c> — a data table under the plot — which nothing here draws.</summary>
    public bool StatesDataTable { get; init; }
}
