namespace Rendlio.Charts;

/// <summary>
/// A <c>c:dLbls</c> — at plot, series or point level (FS-05 §4.8, W4013).
/// </summary>
/// <remarks>
/// <para><b>The flags are kept verbatim, and none of §4.8's defaults is applied.</b> §4.8 states
/// the per-family default positions (col/bar <c>outEnd</c>, line/scatter <c>t</c>, pie
/// <c>bestFit</c>, area <c>ctr</c>) and states them for M4; at M1S a <c>c:dLbls</c> that requests
/// labels is W4013 and nothing is drawn. So what the model owes is which flags the file set, and
/// what a missing flag means is the renderer's question when it gets one.</para>
/// <para><b><see cref="Deleted"/> is the one that changes what the element <em>is</em>.</b> Excel
/// writes <c>&lt;c:dLbls&gt;&lt;c:delete val="1"/&gt;&lt;/c:dLbls&gt;</c> for a chart with labels
/// switched off, and §4.8's "requests them" does not cover that — which is why §12's own row keys
/// on the same flag.</para>
/// </remarks>
/// <param name="Deleted"><c>c:delete/@val</c> as a direct child, defaulting to <see langword="false"/>.</param>
/// <param name="ShowLegendKey"><c>c:showLegendKey/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="ShowValue"><c>c:showVal/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="ShowCategoryName"><c>c:showCatName/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="ShowSeriesName"><c>c:showSerName/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="ShowPercent"><c>c:showPercent/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="ShowBubbleSize"><c>c:showBubbleSize/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="Position">
/// <c>c:dLblPos/@val</c> verbatim, or <see langword="null"/> when absent. A raw token because
/// §4.8's four names are the <em>defaults</em> rather than the vocabulary, and
/// <c>ST_DLblPos</c> admits five more this section states nothing about.
/// </param>
/// <param name="Separator">
/// <c>c:separator</c>'s text, or <see langword="null"/> when absent — what a label with more than
/// one shown field joins them with.
/// </param>
/// <param name="NumberFormat"><c>c:numFmt</c> on the labels, or <see langword="null"/> when absent.</param>
/// <param name="TxPr"><c>c:txPr</c> — the label text properties, or <see langword="null"/>.</param>
public sealed record DataLabels(
    bool Deleted,
    bool? ShowLegendKey,
    bool? ShowValue,
    bool? ShowCategoryName,
    bool? ShowSeriesName,
    bool? ShowPercent,
    bool? ShowBubbleSize,
    string? Position,
    string? Separator,
    NumberFormat? NumberFormat,
    TextProps? TxPr)
{
    /// <summary>
    /// Whether the labels are taken from cells — "Value From Cells", which Excel writes as
    /// <c>c15:showDataLabelsRange</c> in the extension and leaves every flag above at 0.
    /// </summary>
    public bool ShowRange { get; init; }

    /// <summary>
    /// Whether a <c>c:dLbl</c> of a single point asks for a label: "Add Data Label" on one point, under flags
    /// that are all 0.
    /// </summary>
    public bool RequestedByPoint { get; init; }

    /// <summary>§4.8: whether the element asks for labels — for its own points, or for one of them.</summary>
    /// <remarks>
    /// Every chart Excel saves carries a <c>c:dLbls</c> whose flags are all 0, on the plot: it asks for nothing,
    /// and an entry for it would be a deviation on every ordinary chart.
    /// </remarks>
    internal bool Requested => !Deleted
        && (RequestedByPoint
            || ShowRange
            || ShowValue == true
            || ShowCategoryName == true
            || ShowSeriesName == true
            || ShowPercent == true
            || ShowLegendKey == true);
}
