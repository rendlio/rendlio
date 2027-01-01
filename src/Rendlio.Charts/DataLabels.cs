namespace Rendlio.Charts;

/// <summary>
/// A <c>c:dLbls</c> of a plot or a series, or the <c>c:dLbl</c> of one point (FS-05 §4.8).
/// </summary>
/// <remarks>
/// <para><b>The flags are kept verbatim, and none of §4.9's defaults is applied.</b> Which place a family's
/// labels have when the file names none, and what a point's own label takes from its series, is the
/// renderer's (<c>ChartPlanLabels.cs</c>); what the model owes is what the file said.</para>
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
/// <c>c:dLblPos/@val</c> verbatim, or <see langword="null"/> when absent, which is what Excel writes for the
/// family's own place.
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

    /// <summary>The <c>c:dLbl</c> children: what single points state for their own label, in document order.</summary>
    public IReadOnlyList<PointLabel> Points { get; init; } = [];

    /// <summary>A <c>c:dLbl</c>'s <c>c:idx</c>; <see langword="null"/> on a <c>c:dLbls</c>, which has none.</summary>
    public int? PointIdx { get; init; }

    /// <summary>A <c>c:dLbl</c>'s own text (<c>c:tx/c:rich</c>), fields and all, or <see langword="null"/>.</summary>
    public IReadOnlyList<ChartTextRun>? Runs { get; init; }

    /// <summary>
    /// The cells a <c>c:dLbl</c>'s whole text is linked to (<c>c:tx/c:strRef</c>), with the copy of what they show, or
    /// <see langword="null"/>.
    /// </summary>
    public DataRef? Link { get; init; }

    /// <summary>A <c>c:dLbl</c>'s <c>c:layout</c>, which moves the label from where it would be, or <see langword="null"/>.</summary>
    public ManualLayout? Layout { get; init; }

    /// <summary>Whether a <c>c:spPr</c> is there, one that says nothing too: the box is then Excel's in black and white (FS-05 §7.2).</summary>
    public bool HasShape { get; init; }

    /// <summary>The fill of the label's box (<c>c:spPr</c>), or <see langword="null"/>.</summary>
    public FillStyle? Fill { get; init; }

    /// <summary>The outline of the label's box, or <see langword="null"/>.</summary>
    public LineStyle? Line { get; init; }

    /// <summary><c>c:showLeaderLines/@val</c>, or <see langword="null"/> when absent.</summary>
    public bool? ShowLeaderLines { get; init; }

    /// <summary>What <c>c:leaderLines</c> states its lines are drawn with, or <see langword="null"/>.</summary>
    public LineStyle? LeaderLine { get; init; }

    /// <summary>
    /// The shape of the label's box, a preset's name out of the extension's <c>c15:spPr</c>, or <see langword="null"/> for
    /// the rectangle every label has.
    /// </summary>
    public string? Shape { get; init; }

    /// <summary>The size the label's box was given by hand (<c>c15:layout</c>), or <see langword="null"/>.</summary>
    public ManualLayout? Size { get; init; }

    /// <summary>How the text stands in its box — the word of the label's own text, else of its text properties —, or <see langword="null"/>.</summary>
    internal TextBody? Body { get; init; }

    /// <summary>§4.8: whether the element asks for labels — for its own points, or for one of them.</summary>
    /// <remarks>
    /// Every chart Excel saves carries a <c>c:dLbls</c> whose flags are all 0, on the plot: it asks for nothing,
    /// and an entry for it would be a deviation on every ordinary chart.
    /// </remarks>
    internal bool Requested => !Deleted
        && (Shows || Runs is not null || Link is not null || Points.Any(static point => point.Labels.Requested));

    /// <summary>Whether the element's own flags show something, whatever single points say.</summary>
    internal bool Shows => ShowRange
        || ShowValue == true
        || ShowCategoryName == true
        || ShowSeriesName == true
        || ShowPercent == true
        || ShowLegendKey == true;
}

/// <summary>What an <c>a:bodyPr</c> says of how text stands in its box.</summary>
/// <param name="TurnDeg">Its <c>@rot</c> in degrees, or <see langword="null"/> for none and for one past a quarter turn.</param>
/// <param name="Vertical"><c>@vert</c>, verbatim, or <see langword="null"/>.</param>
/// <param name="NoWrap">Whether <c>@wrap</c> is <c>none</c>.</param>
/// <param name="Overflow"><c>@vertOverflow</c>, verbatim, or <see langword="null"/>.</param>
internal sealed record TextBody(double? TurnDeg, string? Vertical, bool NoWrap, string? Overflow = null);

/// <summary>What one point states for its own label.</summary>
/// <param name="Idx">The point's index in the series.</param>
/// <param name="Labels">The <c>c:dLbl</c>.</param>
public sealed record PointLabel(int Idx, DataLabels Labels);
