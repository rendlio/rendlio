namespace Rendlio.Model;

/// <summary>
/// What a sparkline group draws — FS-04 §9.1's <c>x14:sparklineGroup/@type</c>.
/// </summary>
/// <remarks>
/// <see cref="Line"/> is the value an <b>absent</b> <c>@type</c> takes, measured on both sides of
/// Excel: its writer emits no <c>@type</c> for a line group, and its reader resolves a part that
/// states none back to a line group
/// (the unpublished oracle-probe record FS-04-sparklines §3, §5).
/// </remarks>
public enum SparklineType
{
    /// <summary>A polyline through the values. The default — <c>@type</c> absent means this.</summary>
    Line,

    /// <summary>One bar per value, from the baseline.</summary>
    Column,

    /// <summary>
    /// Win/loss: one fixed half-height block per value, above the mid line for a positive value and
    /// below it for a negative one. Spelt <c>stacked</c> in the file (§9.1).
    /// </summary>
    Stacked,
}

/// <summary>
/// What an empty value in a sparkline's source range does — FS-04 §9.1's
/// <c>@displayEmptyCellsAs</c>, applied by §9.3.
/// </summary>
public enum SparklineEmptyCells
{
    /// <summary>
    /// The point is omitted and a line is broken at it. <b>Not the default</b>, despite being what
    /// Excel's UI puts on a group it creates — see <see cref="Zero"/>.
    /// </summary>
    Gap,

    /// <summary>
    /// The point is <c>0</c>. <b>The default</b> when the attribute is absent, measured on both
    /// sides: <c>zero</c> is the one value Excel's writer omits, and an absent attribute is what its
    /// reader resolves to (the unpublished oracle-probe record FS-04-sparklines §5).
    /// </summary>
    Zero,

    /// <summary>
    /// The point is omitted and the line is <em>not</em> broken — the polyline joins the neighbours
    /// on either side. For <see cref="SparklineType.Column"/> and
    /// <see cref="SparklineType.Stacked"/> this renders as <see cref="Gap"/>; that equivalence is
    /// FS-04 <b>Open 34</b> and is a reading, not a measurement.
    /// </summary>
    Span,
}

/// <summary>
/// Where one end of a sparkline's value axis comes from — FS-04 §9.1's <c>@minAxisType</c> and
/// <c>@maxAxisType</c>, each end by itself.
/// </summary>
public enum SparklineAxisEnd
{
    /// <summary>The sparkline's own lowest or highest value. The default.</summary>
    Individual,

    /// <summary>The lowest or highest value of all sparklines of the group.</summary>
    Group,

    /// <summary>The number the group states in <c>@manualMin</c> or <c>@manualMax</c>.</summary>
    Custom,
}

/// <summary>The cells a group's date axis takes its dates from — FS-04 §9.1's <c>xm:f</c> of the group.</summary>
/// <param name="SheetName">The sheet, or <see langword="null"/> for the sparklines' own.</param>
/// <param name="Source">The range, or <see langword="null"/> when the reference is outside §9.1's grammar.</param>
public sealed record SparklineDates(string? SheetName, CellRange? Source);

/// <summary>
/// The eight <c>x14:sparklineGroup</c> colour children (FS-04 §9.1), resolved to sRGB by FS-01 §6
/// before this record is built.
/// </summary>
/// <remarks>
/// <para><b>Every member is nullable, and a stated colour does not mean a drawn mark.</b> Excel
/// writes all eight on every group it authors, including the five whose flags it never set
/// (the unpublished oracle-probe record FS-04-sparklines §3) — so visibility is
/// <see cref="SparklineGroup"/>'s flags and never the presence of a colour here. A reader that
/// inferred one from the other would draw five marks Excel does not.</para>
/// <para>Null means the element was absent; §9.5 states a fallback for each, and those fallbacks are
/// Excel's own written defaults rather than invented ones.</para>
/// </remarks>
/// <param name="Series">The line stroke, and a column or win/loss mark's fill.</param>
/// <param name="Negative">A point below zero, when <see cref="SparklineGroup.ShowNegative"/> is set.</param>
/// <param name="Axis">The x axis, when <see cref="SparklineGroup.DisplayXAxis"/> is set.</param>
/// <param name="Markers">Every point, when <see cref="SparklineGroup.ShowMarkers"/> is set.</param>
/// <param name="First">The first point, when <see cref="SparklineGroup.ShowFirst"/> is set.</param>
/// <param name="Last">The last point, when <see cref="SparklineGroup.ShowLast"/> is set.</param>
/// <param name="High">The maximum point, when <see cref="SparklineGroup.ShowHigh"/> is set.</param>
/// <param name="Low">The minimum point, when <see cref="SparklineGroup.ShowLow"/> is set.</param>
public sealed record SparklineColors(
    Rgba? Series,
    Rgba? Negative,
    Rgba? Axis,
    Rgba? Markers,
    Rgba? First,
    Rgba? Last,
    Rgba? High,
    Rgba? Low)
{
    /// <summary>A group that states no colour child at all — every mark takes §9.5's fallback.</summary>
    public static SparklineColors None { get; } = new(null, null, null, null, null, null, null, null);
}

/// <summary>
/// One <c>x14:sparkline</c> — a data range and the cell it is drawn in (FS-04 §9.1).
/// </summary>
/// <param name="Host">
/// The cell the sparkline is drawn in, from <c>xm:sqref</c>. A sparkline whose <c>xm:sqref</c> is
/// absent, unparseable or names more than one cell never reaches this record: the parse drops it,
/// because §9.4's geometry is stated for one cell and there would be no host to report against.
/// </param>
/// <param name="SheetName">
/// The sheet <see cref="Source"/> is on, from <c>xm:f</c>'s qualifier, or <see langword="null"/>
/// when the reference states none — which means the sparkline's own sheet.
/// </param>
/// <param name="Source">
/// The data range, or <see langword="null"/> when <c>xm:f</c> is outside §9.1's grammar — a
/// function, a union, an external reference, a defined name. Null is what makes the sparkline
/// <c>unsupported</c> at §9.6 rather than a thing this module guesses at.
/// </param>
/// <param name="Formula">
/// <c>xm:f</c> verbatim, so §9.6's <c>unsupported</c> detail can quote what it refused. Never null:
/// a sparkline with no <c>xm:f</c> at all carries the empty string, which no grammar accepts.
/// </param>
public sealed record Sparkline(
    CellRef Host,
    string? SheetName,
    CellRange? Source,
    string Formula);

/// <summary>
/// One <c>x14:sparklineGroup</c> (FS-04 §9.1): the options and colours shared by every sparkline in
/// it, and the sparklines themselves.
/// </summary>
/// <remarks>
/// <para><b>A group, not a sparkline, is the unit.</b> §9.1's attributes and colours are stated once
/// per group and apply to each of its <see cref="Sparklines"/>, and an axis the group shares is
/// resolved over all of them (§9.4).</para>
/// <para><b>Absence is never ambiguous here.</b> Excel writes an attribute only when it is on, so
/// every <c>bool</c> below is <see langword="false"/> for an absent attribute and the two scalars
/// carry §9.1's measured defaults
/// (the unpublished oracle-probe record FS-04-sparklines §3, §5).</para>
/// </remarks>
/// <param name="Type">What the group draws.</param>
/// <param name="LineWeightPt">
/// <c>@lineWeight</c> in points — the stroke width of a <see cref="SparklineType.Line"/> group.
/// <b>0.75</b> when the attribute is absent, measured by round-trip through Excel's own reader.
/// </param>
/// <param name="EmptyCells"><c>@displayEmptyCellsAs</c>; <see cref="SparklineEmptyCells.Zero"/> when absent.</param>
/// <param name="ShowMarkers"><c>@markers</c>: a marker at every point of a line group.</param>
/// <param name="ShowHigh"><c>@high</c>: the maximum point is marked.</param>
/// <param name="ShowLow"><c>@low</c>: the minimum point is marked.</param>
/// <param name="ShowFirst"><c>@first</c>: the first point is marked.</param>
/// <param name="ShowLast"><c>@last</c>: the last point is marked.</param>
/// <param name="ShowNegative"><c>@negative</c>: points below zero take <see cref="SparklineColors.Negative"/>.</param>
/// <param name="DisplayXAxis"><c>@displayXAxis</c>: a horizontal axis line is drawn at the baseline (§9.4).</param>
/// <param name="Colors">The eight colour children, as far as the group states them.</param>
/// <param name="Sparklines">The group's sparklines, in document order.</param>
public sealed record SparklineGroup(
    SparklineType Type,
    double LineWeightPt,
    SparklineEmptyCells EmptyCells,
    bool ShowMarkers,
    bool ShowHigh,
    bool ShowLow,
    bool ShowFirst,
    bool ShowLast,
    bool ShowNegative,
    bool DisplayXAxis,
    SparklineColors Colors,
    IReadOnlyList<Sparkline> Sparklines)
{
    /// <summary><c>@minAxisType</c>: where the lower end of the axis comes from.</summary>
    public SparklineAxisEnd MinAxis { get; init; }

    /// <summary><c>@maxAxisType</c>: where the upper end comes from.</summary>
    public SparklineAxisEnd MaxAxis { get; init; }

    /// <summary><c>@manualMin</c>, which counts only under <see cref="SparklineAxisEnd.Custom"/>.</summary>
    public double? ManualMin { get; init; }

    /// <summary><c>@manualMax</c>, which counts only under <see cref="SparklineAxisEnd.Custom"/>.</summary>
    public double? ManualMax { get; init; }

    /// <summary><c>@dateAxis</c>: the points stand at their dates, not one beside the other (§9.4).</summary>
    public bool DateAxis { get; init; }

    /// <summary>The group's <c>xm:f</c>, which counts only under <see cref="DateAxis"/>; null when absent.</summary>
    public SparklineDates? Dates { get; init; }

    /// <summary><c>@rightToLeft</c>: the first point stands at the right.</summary>
    public bool RightToLeft { get; init; }

    /// <summary><c>@displayHidden</c>: values in hidden rows and columns are points as well (§9.3).</summary>
    public bool DisplayHidden { get; init; }

    /// <summary>FS-04 §9.1's default for <c>@lineWeight</c>, in points.</summary>
    /// <remarks>
    /// Measured, not assumed: the probe stripped the attribute out of a saved part, re-opened it in
    /// Excel and read <c>LineWeight = 0.75</c> back off the object model
    /// (the unpublished oracle-probe record FS-04-sparklines §5).
    /// </remarks>
    public const double DefaultLineWeightPt = 0.75;

    /// <summary>The largest <c>@lineWeight</c> a workbook can state, in points.</summary>
    /// <remarks>Measured with Excel 16.0.20625 on 30 December 2026: it opens 1584 and refuses 1585.</remarks>
    public const double MaxLineWeightPt = 1584.0;

    /// <summary>Whether any of §9.5's five per-point marks is switched on.</summary>
    /// <remarks>
    /// The question §9.5 asks before it draws a marker at all: "a line group's points are marked
    /// when <b>any</b> of <c>@markers</c>, <c>@high</c>, <c>@low</c>, <c>@first</c> or <c>@last</c>
    /// is set". <see cref="ShowNegative"/> is deliberately not one of them — it recolours a mark
    /// that is already drawn rather than adding one, which is why §9.5 puts it at the top of the
    /// colour ladder and outside this disjunction.
    /// </remarks>
    public bool HasPointMarks => ShowMarkers || ShowHigh || ShowLow || ShowFirst || ShowLast;
}
