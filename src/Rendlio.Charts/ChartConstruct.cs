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
/// <see cref="ChartParts.Report(Rendlio.Ooxml.GuardedPackage, Rendlio.Ooxml.OpcPartGraph, Rendlio.Ooxml.ResourceGovernor, Rendlio.Report.ReportBuilder)"/>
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

    /// <summary>W4003's row — a stacked or percentStacked grouping on a bar, line or area plot.</summary>
    Stacked,

    /// <summary>
    /// §1 and the scope table's last row — a doughnut, radar, bubble, stock, surface, ofPie or 3-D
    /// plot, or a chart part whose root is not ChartML at all (a <c>cx:</c> chartEx part).
    /// </summary>
    Other,

    /// <summary>§5 — <c>c:valAx</c>.</summary>
    AxisValue,

    /// <summary>§5 — <c>c:catAx</c>.</summary>
    AxisCategory,

    /// <summary>§5 and W4017 — <c>c:dateAx</c>.</summary>
    DateAxis,

    /// <summary>
    /// §1 and W4019 — more than two axis elements in one <c>c:plotArea</c>. §12 keeps the count:
    /// both shapes Excel authors for a secondary axis declare exactly four
    /// (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §11).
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
    /// <c>c:symbol</c> child (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §5) — and the
    /// pass does not key on it yet; RE-1163 lands it with the rest of the rig's answers.
    /// </summary>
    Markers,

    /// <summary>§5's axis-number-format paragraph — <c>c:numFmt</c> inside an axis.</summary>
    AxisNumberFormat,

    /// <summary>
    /// §7 — a <c>c:ser</c>, which has to be given a colour. §12 reads every series as evidence:
    /// the narrower reading (only a series with no explicit <c>c:spPr</c> solidFill) is rejected,
    /// because Excel writes no colour for series 1–6 of an 18-series chart and does write one for
    /// 7–18 (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §6), so it would fire on part
    /// of a chart — a granularity §12's per-part reporting cannot express.
    /// </summary>
    SeriesColors,

    /// <summary>§3.2, §3.5 and W4004 — <c>c:smooth</c>, or a smooth <c>c:scatterStyle</c>.</summary>
    Smooth,

    /// <summary>§4.5 and W4005 — <c>c:manualLayout</c> under <c>c:plotArea/c:layout</c>.</summary>
    ManualLayout,

    /// <summary>§4.8 and W4013 — a <c>c:dLbls</c> that is not deleted.</summary>
    DataLabels,

    /// <summary>§3.3 and W4007 — <c>c:explosion</c> greater than zero.</summary>
    PieExplosion,
}
