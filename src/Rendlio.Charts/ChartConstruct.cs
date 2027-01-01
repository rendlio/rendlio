namespace Rendlio.Charts;

/// <summary>
/// One row of FS-05 §12's detection table: a chart construct the M1 pass can decide from an
/// element, and which the report owes a <c>features[]</c> entry.
/// </summary>
/// <remarks>
/// <para><b>Why this is an enum and not the feature id itself.</b> Analyzer RENDLIO003 (FS-00 §9)
/// rejects anything but a literal <c>Features.*</c> constant at a <c>ReportBuilder.Add</c> call
/// site — locals and method results included — so a stage that carried ids around as strings could
/// not report them. The pass therefore yields these tokens and
/// <see cref="ChartParts.Add"/>
/// maps each one to its constant in a switch whose arms are constants. That is not a workaround: it
/// is what makes a renamed or deleted registry row a red build rather than a runtime surprise,
/// which is the whole point of FS-00 §7's generated constants.</para>
/// <para>One member per FS-05 §12 row, and the mapping is complete in both directions —
/// <c>ChartPartsTests</c> drives every declared member through the switch and asserts a distinct,
/// registered id for each.</para>
/// </remarks>
public enum ChartConstruct
{
    /// <summary>§3.1 — <c>c:barChart</c>, <c>barDir</c> col or absent, grouping clustered or absent.</summary>
    ColumnClustered,

    /// <summary>§3.1's transposed half — <c>c:barChart</c> with <c>barDir</c> bar.</summary>
    BarClustered,

    /// <summary>§3.2 — <c>c:lineChart</c>, grouping standard or absent.</summary>
    Line,

    /// <summary>§3.3 — <c>c:pieChart</c>.</summary>
    Pie,

    /// <summary>§3.4 — <c>c:areaChart</c>, grouping standard or absent.</summary>
    Area,

    /// <summary>§3.5 — <c>c:scatterChart</c>.</summary>
    Scatter,

    /// <summary>§3.1, §3.2 and §3.4 — a stacked or percentStacked grouping on a bar, line or area plot.</summary>
    Stacked,

    /// <summary>§3.7 — <c>c:doughnutChart</c>.</summary>
    Doughnut,

    /// <summary>§3.8 — <c>c:radarChart</c>.</summary>
    Radar,

    /// <summary>§3.9 — <c>c:stockChart</c>.</summary>
    Stock,

    /// <summary>§3.10's ofPie refusal — <c>c:ofPieChart</c>.</summary>
    OfPie,

    /// <summary>§3.10's bubble refusal — <c>c:bubbleChart</c>.</summary>
    Bubble,

    /// <summary>§3.10's surface refusal — <c>c:surfaceChart</c> and <c>c:surface3DChart</c>.</summary>
    Surface,

    /// <summary>
    /// §3.10's 3-D refusal — <c>c:bar3DChart</c>, <c>c:line3DChart</c>, <c>c:pie3DChart</c> and
    /// <c>c:area3DChart</c>.
    /// </summary>
    ThreeD,

    /// <summary>
    /// §1 and §3.10's chartEx refusal — a chart part whose root is in the chartEx namespace
    /// <c>http://schemas.microsoft.com/office/drawing/2014/chartex</c>, which is where Excel writes
    /// its <c>cx:chartSpace</c> (the unpublished oracle-probe record FS-05-open-1-13 §13).
    /// </summary>
    ChartExPart,

    /// <summary>
    /// The row the eight family members above do not name — a chart part whose root is outside
    /// ChartML and is not a chartEx part: any later dialect, decided from the root alone.
    /// </summary>
    Other,

    /// <summary>§5 — <c>c:valAx</c>.</summary>
    AxisValue,

    /// <summary>§5 — <c>c:catAx</c>.</summary>
    AxisCategory,

    /// <summary>§5.2 — <c>c:dateAx</c>.</summary>
    DateAxis,

    /// <summary>
    /// §5.1 and W4019 — more than two axis elements in one <c>c:plotArea</c>. §12 keeps the count:
    /// both shapes Excel authors for a secondary axis declare exactly four
    /// (the unpublished oracle-probe record FS-05-open-1-13 §11).
    /// </summary>
    SecondaryAxis,

    /// <summary>§5 — <c>c:majorGridlines</c>.</summary>
    Gridlines,

    /// <summary>§9 — <c>c:legend</c>.</summary>
    Legend,

    /// <summary>§4.2 — <c>c:title</c>, at chart or axis level.</summary>
    Title,

    /// <summary>
    /// §8 — <c>c:symbol</c> whose <c>@val</c> is not <c>none</c>. §12's row carries a measured
    /// second arm as well — a <c>c:marker</c> whose parent is <c>c:ser</c> and which has no
    /// <c>c:symbol</c> child (the unpublished oracle-probe record FS-05-open-1-13 §5) — and the
    /// pass does not key on it yet; RE-1163 lands it with the rest of the rig's answers.
    /// </summary>
    Markers,

    /// <summary>§5's axis-number-format paragraph — <c>c:numFmt</c> inside an axis.</summary>
    AxisNumberFormat,

    /// <summary>
    /// §7 — a <c>c:ser</c>, which has to be given a colour. §12 reads every series as evidence:
    /// the narrower reading (only a series with no explicit <c>c:spPr</c> solidFill) is rejected,
    /// because Excel writes no colour for series 1–6 of an 18-series chart and does write one for
    /// 7–18 (the unpublished oracle-probe record FS-05-open-1-13 §6), so it would fire on part
    /// of a chart — a granularity §12's per-part reporting cannot express.
    /// </summary>
    SeriesColors,

    /// <summary>§3.6 — a curve: a <c>c:smooth</c>, or a line or scatter series that has none (§4.9).</summary>
    Smooth,

    /// <summary>§4.5 and W4005 — <c>c:manualLayout</c> under <c>c:plotArea/c:layout</c>.</summary>
    ManualLayout,

    /// <summary>§4.8 and W4013 — a <c>c:dLbls</c> that asks for a label.</summary>
    DataLabels,

    /// <summary>§3.3 — <c>c:explosion</c> greater than zero.</summary>
    PieExplosion,
}
