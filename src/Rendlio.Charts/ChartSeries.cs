namespace Rendlio.Charts;

/// <summary>
/// One <c>c:dPt</c> — a single point's override of its series' appearance (FS-05 §3.3, §7).
/// </summary>
/// <param name="Idx">
/// <c>c:idx/@val</c> — which point of the series this overrides, or <see langword="null"/> when
/// the element declares none.
/// </param>
/// <param name="Fill">The point's <c>c:spPr</c> fill, or <see langword="null"/>.</param>
/// <param name="Line">The point's <c>c:spPr</c> outline, or <see langword="null"/>.</param>
/// <param name="Marker">The point's own <c>c:marker</c>, or <see langword="null"/>.</param>
/// <param name="Explosion">
/// <c>c:explosion/@val</c> on this point, or <see langword="null"/> when absent — a pie slice may
/// be exploded per point as well as per series (§3.3).
/// </param>
public sealed record DataPoint(
    int? Idx,
    FillStyle? Fill,
    LineStyle? Line,
    Marker? Marker,
    int? Explosion)
{
    /// <summary>
    /// The point's own <c>c:invertIfNegative/@val</c>, or <see langword="null"/> when it does not say. A point
    /// that has a <c>c:dPt</c> goes by its own and not by its series' (FS-05 §3.1).
    /// </summary>
    public bool? InvertIfNegative { get; init; }
}

/// <summary>
/// One <c>c:ser</c> — a series as FS-05 §2 extracts it and §7 colours it.
/// </summary>
/// <param name="Idx">
/// <c>c:idx/@val</c>, or <c>-1</c> when the element is absent. The schema makes it required, and
/// §7's colour cycle is written over the series' <em>position</em> rather than over this
/// attribute, so a file that omits it still renders — the sentinel says the file stated nothing
/// rather than standing in for a position.
/// </param>
/// <param name="Order">
/// <c>c:order/@val</c>, or <c>-1</c> when absent, read the same way as <paramref name="Idx"/>.
/// </param>
/// <param name="Name">
/// The series name from <c>c:tx/c:strRef/c:strCache/c:pt[0]</c>, or from a literal
/// <c>c:tx/c:v</c>, or <see langword="null"/> when the series states none. §2's fallback
/// <c>"Series N"</c> is the renderer's to compose, because N is the series' position among the
/// plot's children and the rule is 1-based over that list rather than over this record.
/// </param>
/// <param name="Fill">The series' <c>c:spPr</c> fill, or <see langword="null"/> — §7's accent cycle applies when absent.</param>
/// <param name="Line">The series' <c>c:spPr</c> outline, or <see langword="null"/>.</param>
/// <param name="Marker">The series' <c>c:marker</c>, or <see langword="null"/> when absent (§8).</param>
/// <param name="Points">The <c>c:dPt</c> children in document order.</param>
/// <param name="Labels">The series' <c>c:dLbls</c>, or <see langword="null"/> when absent.</param>
/// <param name="Categories">
/// <c>c:cat</c>, or <see langword="null"/> when the series declares none — §2's "absent c:cat →
/// 1..n" is the renderer's substitution, and the difference matters because an absent element and
/// an empty cache are different claims.
/// </param>
/// <param name="Values"><c>c:val</c>, or <see langword="null"/> when absent.</param>
/// <param name="XValues"><c>c:xVal</c> (scatter), or <see langword="null"/> when absent.</param>
/// <param name="YValues"><c>c:yVal</c> (scatter), or <see langword="null"/> when absent.</param>
/// <param name="Smooth">
/// <c>c:smooth/@val</c>, or <see langword="null"/> when absent — a smooth style reaches only the
/// series that states none, so a file that says <c>0</c> and a file that says nothing must not read alike.
/// </param>
/// <param name="Explosion">
/// <c>c:explosion/@val</c> on the series, or <see langword="null"/> when absent (§3.3).
/// </param>
/// <param name="Decorations">
/// The series-level elements FS-05 states no rendering rule for, by local name in document order —
/// <c>errBars</c> and <c>trendline</c>, one entry per element, empty when the series carries
/// neither. Their content is not read: FS-05 <c>OPEN-33</c> and <c>OPEN-34</c> leave both undrawn,
/// and what the renderer owes each is a report entry, for which presence is all it takes.
/// </param>
public sealed record ChartSeries(
    int Idx,
    int Order,
    string? Name,
    FillStyle? Fill,
    LineStyle? Line,
    Marker? Marker,
    IReadOnlyList<DataPoint> Points,
    DataLabels? Labels,
    DataRef? Categories,
    DataRef? Values,
    DataRef? XValues,
    DataRef? YValues,
    bool? Smooth,
    int? Explosion,
    IReadOnlyList<string> Decorations)
{
    /// <summary><c>c:tx/c:strRef/c:f</c>, the cell the name was taken from, or <see langword="null"/>.</summary>
    public string? NameReference { get; init; }

    /// <summary>
    /// Whether the series' <c>c:spPr</c> says which effects it has, none included — an <c>a:effectLst</c> or an
    /// <c>a:effectDag</c>. Where it does not, the chart's style gives it some (FS-05 §7).
    /// </summary>
    public bool StatesEffectList { get; init; }

    /// <summary>
    /// <c>c:invertIfNegative/@val</c>, or <see langword="null"/> when a bar series does not say whether
    /// its negative bars are drawn hollow (FS-05 §3.1).
    /// </summary>
    public bool? InvertIfNegative { get; init; }

    /// <summary>
    /// What an inverted bar is filled with — the <c>c14:invertSolidFillFmt</c> of the series' extension, which Excel
    /// writes where the user gave negative values a colour — or <see langword="null"/> for the hollow bar of old.
    /// </summary>
    public FillStyle? InvertFill { get; init; }

    /// <summary>The outline the same element states for it, or <see langword="null"/>.</summary>
    public LineStyle? InvertLine { get; init; }

    /// <summary>
    /// The texts the series' labels take from cells — the cache of its <c>c15:datalabelsRange</c>, and the cells it
    /// was taken from — or <see langword="null"/> when it names none (FS-05 §4.8).
    /// </summary>
    public DataRef? LabelRange { get; init; }

    /// <summary>
    /// The value <see cref="Idx"/> and <see cref="Order"/> take when the file states none.
    /// </summary>
    /// <remarks>
    /// Negative rather than zero, because zero is a position the schema's own sequence starts at:
    /// a series whose <c>c:idx</c> is absent must not read as the first one.
    /// </remarks>
    public const int Unstated = -1;
}
