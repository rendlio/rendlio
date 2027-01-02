namespace Rendlio.Charts;

/// <summary>Which of FS-05 §5's three axis elements this is.</summary>
public enum AxisKind
{
    /// <summary><c>c:catAx</c> — the category axis.</summary>
    Category,

    /// <summary><c>c:valAx</c> — a value axis.</summary>
    Value,

    /// <summary><c>c:dateAx</c> — a time scale (§5.2), and a category axis where its categories are no dates (W4017).</summary>
    Date,
}

/// <summary><c>c:axPos/@val</c> — which edge of the plot the axis sits on (FS-05 §4.4).</summary>
public enum AxisPosition
{
    /// <summary>A token outside the four below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>l</c> — the left edge.</summary>
    Left,

    /// <summary><c>r</c> — the right edge.</summary>
    Right,

    /// <summary><c>t</c> — the top edge.</summary>
    Top,

    /// <summary><c>b</c> — the bottom edge.</summary>
    Bottom,
}

/// <summary><c>c:majorTickMark</c>/<c>c:minorTickMark</c> — how a tick is drawn (FS-05 §5).</summary>
public enum TickMark
{
    /// <summary>A token outside the four below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>in</c> — inside the plot.</summary>
    Inside,

    /// <summary><c>out</c> — outside the plot.</summary>
    Outside,

    /// <summary><c>cross</c> — across the axis line.</summary>
    Cross,
}

/// <summary><c>c:tickLblPos/@val</c> — where an axis puts its labels (FS-05 §5).</summary>
public enum TickLabelPosition
{
    /// <summary>A token outside the four below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>none</c> — no labels.</summary>
    None,

    /// <summary><c>low</c> — at the low end of the crossing axis.</summary>
    Low,

    /// <summary><c>high</c> — at the high end.</summary>
    High,

    /// <summary><c>nextTo</c> — beside the axis, which is what §5's reserves are written for.</summary>
    NextTo,
}

/// <summary>
/// <c>c:crossBetween/@val</c> — whether a value axis crosses between categories or on them
/// (FS-05 §3.2, §5).
/// </summary>
public enum CrossBetween
{
    /// <summary>A token outside the two below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>between</c> — §3.2's default, points at slot centres.</summary>
    Between,

    /// <summary><c>midCat</c> — points on the category boundaries.</summary>
    MidCat,
}

/// <summary><c>c:crosses/@val</c> — where on the axis it crosses an axis sits (FS-05 §5.1).</summary>
public enum AxisCrossing
{
    /// <summary><c>autoZero</c> — at zero, or at the end nearest to it. What an absent element means.</summary>
    AutoZero,

    /// <summary><c>min</c> — at the crossed axis's minimum.</summary>
    Minimum,

    /// <summary><c>max</c> — at its maximum.</summary>
    Maximum,
}

/// <summary>
/// <c>c:scaling</c> — what the file states about an axis' range (FS-05 §5 step 8).
/// </summary>
/// <param name="Min"><c>c:min/@val</c>, or <see langword="null"/> when the axis is auto-scaled.</param>
/// <param name="Max"><c>c:max/@val</c>, or <see langword="null"/>.</param>
/// <param name="LogBase">
/// <c>c:logBase/@val</c>, or <see langword="null"/>. §5 renders a linear scale in its place and
/// reports W4016; the base is carried so the warning can name what was asked for.
/// </param>
/// <param name="MaxMin">
/// Whether <c>c:orientation/@val</c> is <c>maxMin</c>, which reverses the axis (§5). False is both
/// <c>minMax</c> and an absent element, which state the same direction.
/// </param>
public sealed record AxisScaling(double? Min, double? Max, double? LogBase, bool MaxMin);

/// <summary>
/// <c>c:numFmt</c> on an axis — FS-05 §5's axis-number-format paragraph.
/// </summary>
/// <param name="FormatCode"><c>@formatCode</c>, verbatim, for the FS-02 engine.</param>
/// <param name="SourceLinked">
/// <c>@sourceLinked</c>. §5: when set (or when the element is absent altogether) the format comes
/// from the first cell of the axis, be it empty; when clear, <paramref name="FormatCode"/> is used
/// directly.
/// </param>
public sealed record NumberFormat(string FormatCode, bool SourceLinked);

/// <summary>
/// One <c>c:catAx</c>, <c>c:valAx</c> or <c>c:dateAx</c> (FS-05 §5).
/// </summary>
/// <param name="Kind">Which of the three elements the file wrote.</param>
/// <param name="Id">
/// <c>c:axId/@val</c> — what a plot's <c>c:axId</c> pair addresses. Zero when the element is
/// absent, which is a value the schema admits and a graph the renderer resolves rather than this
/// reader.
/// </param>
/// <param name="CrossAxisId"><c>c:crossAx/@val</c> — the axis this one crosses. Zero when absent.</param>
/// <param name="Position"><c>c:axPos/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="Deleted">
/// <c>c:delete/@val</c>, defaulting to <see langword="false"/> when absent. §4.4 drops a deleted
/// axis' line, ticks, labels and reserve, and <b>still computes its scale</b> — so the flag is not
/// a reason to leave the rest of this record unread.
/// </param>
/// <param name="Scaling"><c>c:scaling</c>, never null: an absent element states no override, which is what an all-null <see cref="AxisScaling"/> says.</param>
/// <param name="MajorGridlines">Whether <c>c:majorGridlines</c> is present (§5, F-CHT-gridlines).</param>
/// <param name="MinorGridlines">Whether <c>c:minorGridlines</c> is present (§5).</param>
/// <param name="Title">The axis title, or <see langword="null"/> when the axis states none (§4.4, §10).</param>
/// <param name="NumberFormat"><c>c:numFmt</c>, or <see langword="null"/> when absent — §5 treats absence as <c>sourceLinked</c>.</param>
/// <param name="MajorTickMark"><c>c:majorTickMark/@val</c>, or <see langword="null"/> when absent — which §5 measures as <c>cross</c>, so null is a token and not an absence the renderer invents one for.</param>
/// <param name="MinorTickMark"><c>c:minorTickMark/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="TickLabelPosition"><c>c:tickLblPos/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="CrossBetween"><c>c:crossBetween/@val</c>, or <see langword="null"/> when absent (value axes).</param>
/// <param name="MajorUnit"><c>c:majorUnit/@val</c>, or <see langword="null"/> when the unit is computed (§5 step 8).</param>
/// <param name="MinorUnit"><c>c:minorUnit/@val</c>, or <see langword="null"/> when absent.</param>
/// <param name="TickLabelSkip"><c>c:tickLblSkip/@val</c>, or <see langword="null"/> — §5's explicit override of the computed N.</param>
/// <param name="TickMarkSkip"><c>c:tickMarkSkip/@val</c>, or <see langword="null"/>.</param>
/// <param name="Line"><c>c:spPr/a:ln</c> — the axis line, or <see langword="null"/> when absent (§7's 0.75 pt default is the renderer's).</param>
/// <param name="TxPr"><c>c:txPr</c> — the axis label text properties, or <see langword="null"/>.</param>
public sealed record ChartAxis(
    AxisKind Kind,
    uint Id,
    uint CrossAxisId,
    AxisPosition? Position,
    bool Deleted,
    AxisScaling Scaling,
    bool MajorGridlines,
    bool MinorGridlines,
    ChartTitle? Title,
    NumberFormat? NumberFormat,
    TickMark? MajorTickMark,
    TickMark? MinorTickMark,
    TickLabelPosition? TickLabelPosition,
    CrossBetween? CrossBetween,
    double? MajorUnit,
    double? MinorUnit,
    int? TickLabelSkip,
    int? TickMarkSkip,
    LineStyle? Line,
    TextProps? TxPr)
{
    /// <summary>
    /// <c>c:majorGridlines/c:spPr/a:ln</c> — what the gridlines are drawn with, or <see langword="null"/>
    /// when the element states nothing (§7's default is the renderer's).
    /// </summary>
    public LineStyle? MajorGridlineLine { get; init; }

    /// <summary><c>c:crosses/@val</c> — where on the axis it crosses this one sits — or <see langword="null"/> when absent.</summary>
    public AxisCrossing? Crosses { get; init; }

    /// <summary><c>c:crossesAt/@val</c> — the same place as a value — or <see langword="null"/> when absent.</summary>
    public double? CrossesAt { get; init; }

    /// <summary>As <see cref="MajorGridlineLine"/>, for <c>c:minorGridlines</c>.</summary>
    public LineStyle? MinorGridlineLine { get; init; }

    /// <summary>
    /// Whether the axis has no <c>c:delete</c>, so that <see cref="Deleted"/> is not the file's word
    /// (FS-05 §4.9).
    /// </summary>
    public bool DeletedUnstated { get; init; }

    /// <summary>
    /// <c>c:auto</c> — whether the categories say if they stand on a time scale, whichever of the two elements the file
    /// wrote (FS-05 §5.2) — or <see langword="null"/> when absent, which says yes.
    /// </summary>
    public bool? Auto { get; init; }

    /// <summary><c>c:dispUnits</c> — the unit the labels are written in — or <see langword="null"/>.</summary>
    public DisplayUnits? DisplayUnits { get; init; }

    /// <summary><c>c:baseTimeUnit/@val</c> of a date axis — what one step along it is — or <see langword="null"/> when absent (FS-05 §5.2).</summary>
    public TimeUnit? BaseTimeUnit { get; init; }

    /// <summary><c>c:majorTimeUnit/@val</c> — what <see cref="MajorUnit"/> counts on a date axis — or <see langword="null"/> when absent.</summary>
    public TimeUnit? MajorTimeUnit { get; init; }

    /// <summary>
    /// <c>c:lblOffset/@val</c> — how far from the axis its names stand, in hundredths of what is usual — or
    /// <see langword="null"/> when absent, which is 100 (FS-05 §5).
    /// </summary>
    public int? LabelOffset { get; init; }

    /// <summary>
    /// <c>c:noMultiLvlLbl</c> — whether the names of a category in several levels are written under each other in one label,
    /// and no level has a row of its own (FS-05 §5.3) — or <see langword="null"/> when absent: what Excel then draws
    /// depends on <see cref="ChartSpace.LastEditedByExcel2007"/> (FS-05 §4.9).
    /// </summary>
    public bool? NoMultiLevelLabels { get; init; }
}

/// <summary>What a date axis counts in (FS-05 §5.2), the finest first.</summary>
public enum TimeUnit
{
    /// <summary><c>days</c>.</summary>
    Days,

    /// <summary><c>months</c>.</summary>
    Months,

    /// <summary><c>years</c>.</summary>
    Years,
}

/// <summary>A value axis's <c>c:dispUnits</c> (FS-05 §5): its labels are the values divided by a unit.</summary>
/// <param name="Divisor">The unit: 1,000 for <c>thousands</c>, or <c>c:custUnit</c>'s own number.</param>
/// <param name="Text">What the label beside the axis says.</param>
/// <param name="Label">
/// <c>c:dispUnitsLbl</c>, or <see langword="null"/> when the axis states none and no label is drawn. Its
/// runs are <see langword="null"/> when Excel is to write <paramref name="Text"/>.
/// </param>
public sealed record DisplayUnits(double Divisor, string Text, ChartTitle? Label);
