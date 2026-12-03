namespace Rendlio.Charts;

/// <summary><c>c:legendPos/@val</c> — where FS-05 §4.3 reserves the legend's band.</summary>
public enum LegendPosition
{
    /// <summary>A token outside the five below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>r</c> — right; §4.3's default when the element is absent.</summary>
    Right,

    /// <summary><c>l</c> — left.</summary>
    Left,

    /// <summary><c>t</c> — top.</summary>
    Top,

    /// <summary><c>b</c> — bottom.</summary>
    Bottom,

    /// <summary><c>tr</c> — top right: the right reserve, anchored to the top of the band.</summary>
    TopRight,
}

/// <summary>
/// A <c>c:legend</c> (FS-05 §4.3, §9).
/// </summary>
/// <param name="Position">
/// <c>c:legendPos/@val</c>, or <see langword="null"/> when the element is absent — §4.3's default
/// <c>r</c> is the renderer's to apply.
/// </param>
/// <param name="Overlay">
/// <c>c:overlay/@val</c>, defaulting to <see langword="false"/> when absent, which is the schema's
/// default and the value §4.3's reserve is written against.
/// </param>
/// <param name="Layout">
/// <c>c:layout/c:manualLayout</c> on the legend, or <see langword="null"/>. Carried for the same
/// reason a title's is: §4.5's W4005 is about the plot area's layout and must not be raised for
/// this one.
/// </param>
/// <param name="Fill"><c>c:spPr</c>'s fill, or <see langword="null"/> — §9's legend box has no fill by default.</param>
/// <param name="Line"><c>c:spPr/a:ln</c>, or <see langword="null"/> — and no border by default.</param>
/// <param name="TxPr"><c>c:txPr</c> — the entry text properties, or <see langword="null"/>.</param>
public sealed record ChartLegend(
    LegendPosition? Position,
    bool Overlay,
    ManualLayout? Layout,
    FillStyle? Fill,
    LineStyle? Line,
    TextProps? TxPr);
