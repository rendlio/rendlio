using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// One row of FS-05's Warning-codes table, as plain data.
/// </summary>
/// <remarks>
/// Severity rides in the row because <see cref="ReportBuilder.Warn"/> takes it and FS-05's table is
/// where it is decided — a call site choosing its own severity would be a second, unversioned copy
/// of that column. Internal, because every emitter of a W40xx code is a sibling FS-05 child inside
/// this assembly; what leaves the assembly is <see cref="ChartWarnings.Messages"/>, which is all an
/// engine composing the tables needs. Same shape, and the same reason, as
/// <c>Rendlio.Layout.LayoutWarning</c>.
/// </remarks>
/// <param name="Code">The W40xx code.</param>
/// <param name="Severity">The severity FS-05's table assigns the row.</param>
/// <param name="Template">The message template, as a composite format string.</param>
internal sealed record ChartWarning(string Code, WarningSeverity Severity, string Template);

/// <summary>
/// The FS-05 warning table: every code the module owns, with the wording FS-05 publishes for it.
/// FS-05 owns <b>W40xx</b>, the charts half of the shared W4xxx drawings/images range (FS-00 §8;
/// FS-01 owns the W41xx sub-range and publishes it in <c>Rendlio.Ooxml.ParseWarnings</c>).
/// </summary>
/// <remarks>
/// <para><b>Registered exactly once, and complete.</b> Every one of FS-05's rows are here, not
/// only the two <see cref="ChartParts"/> raises, for the reason <c>Rendlio.Layout.LayoutWarnings</c>
/// and <c>Rendlio.Ooxml.ParseWarnings</c> both state from the same position:
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a second FS-05
/// table carrying any of these rows is a hard failure at composition. The M1S family renderers will
/// therefore <em>emit</em> these codes; they will not re-register them.</para>
/// <para><b>Rows no family raises yet are registered anyway.</b> The alternative is a table that
/// first grows in the change that first warns, which is the one ordering that cannot be tested
/// before it matters — <c>Rendlio.Engine.EngineWarnings</c> makes the same argument for FS-07's three
/// unraised rows. §12 raised the first two (W4021 and W4020); the clustered bar families and the pie
/// raise most of the rest, W4009 and W4014 are the line and scatter families', and W4003, W4004 and W4007 are raised
/// by nothing any more: stacks, curves and an exploded slice are drawn. A code that was ever published keeps its row.</para>
/// <para><b>Templates are the FS text verbatim.</b> The only mechanical change is the placeholder
/// spelling: FS-05 writes named holes (<c>{name}</c>, <c>{grouping}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order. Nothing else is reworded, including the trailing full stops W4021 has and W4001 does not —
/// <c>ChartWarningsTests</c> compares every row against FS-05's own table, character for
/// character.</para>
/// </remarks>
public static class ChartWarnings
{
    /// <summary>§2: a series whose value cache is absent; rendered as no-data.</summary>
    public const string SeriesHasNoCache = "W4001";

    /// <summary>§1: a chart-type child no M1S family covers; its plot is omitted.</summary>
    public const string ChartTypeNotSupported = "W4002";

    /// <summary>Not raised any more: a stacked or percentStacked grouping whose series were not rendered (§3.1).</summary>
    public const string GroupingNotSupported = "W4003";

    /// <summary>Not raised any more: a smoothed line rendered as straight segments (§3.6).</summary>
    public const string SmoothRenderedStraight = "W4004";

    /// <summary>§4.5: a manual plot-area layout ignored in favour of the automatic one.</summary>
    public const string ManualLayoutIgnored = "W4005";

    /// <summary>§3.3: a pie chart with more than one series; only the first renders.</summary>
    public const string PieExtraSeriesSkipped = "W4006";

    /// <summary>Not raised any more: a slice whose explosion was ignored (§3.3).</summary>
    public const string PieExplosionIgnored = "W4007";

    /// <summary>
    /// §3.3: a zero or non-numeric pie value; the slice is skipped and the point keeps its colour
    /// slot. A negative value is not one: §3.3 plots it at its magnitude.
    /// </summary>
    public const string PieValueSkipped = "W4008";

    /// <summary>§2/§3.5: non-numeric or multi-level category/X data coerced to ordinals.</summary>
    public const string CategoriesCoercedToOrdinals = "W4009";

    /// <summary>§10: rotated chart text rendered as an upright stack, or horizontally.</summary>
    public const string RotatedTextApproximated = "W4010";

    /// <summary>§5: minor gridlines and minor ticks too close together to draw are not rendered.</summary>
    public const string MinorGridlinesNotRendered = "W4011";

    /// <summary>§9: legend entries clipped once the reserve is exhausted.</summary>
    public const string LegendEntriesClipped = "W4012";

    /// <summary>§4.8: a data label that stands or reads otherwise than in Excel.</summary>
    public const string DataLabelsApproximated = "W4013";

    /// <summary>§8: an unknown marker symbol name; a circle is used.</summary>
    public const string UnknownMarkerSymbol = "W4014";

    /// <summary>§7.1: a gradient, pattern or picture fill that is not drawn as Excel draws it, but in one colour or otherwise more simply.</summary>
    public const string FillApproximatedAsSolid = "W4015";

    /// <summary>§5 step 8: a logarithmic axis; the linear scale is used.</summary>
    public const string LogarithmicAxisUnsupported = "W4016";

    /// <summary>§5.2: a <c>c:dateAx</c> over categories that are no dates, treated as a category axis.</summary>
    public const string DateAxisTreatedAsCategory = "W4017";

    /// <summary>§1/§4.1: a chart style part ignored; the built-in defaults are used.</summary>
    public const string ChartStylePartIgnored = "W4018";

    /// <summary>§5.1: a series on a pair of axes that is not drawn.</summary>
    public const string SecondaryAxisSeriesNotRendered = "W4019";

    /// <summary>
    /// §12: the chart part is not well-formed XML; the chart is skipped. FS-05 publishes a code of
    /// its own for this rather than taking FS-01 §1.4's W1005, which is why
    /// <see cref="ChartParts"/> catches <see cref="System.Xml.XmlException"/> inside its own pass
    /// instead of letting <c>PartReader</c>'s optional arm handle it.
    /// </summary>
    public const string ChartXmlMalformed = "W4020";

    /// <summary>
    /// §12: a chart part is present at M1 and nothing is drawn in its frame. One per part — the
    /// template names the part, so two charts are two sentences.
    /// </summary>
    public const string ChartNotRendered = "W4021";

    /// <summary>§10: turned chart text emitted as outlines, so not text-extractable.</summary>
    public const string TurnedTextOutlined = "W4022";

    /// <summary>
    /// FS-05's Warning-codes table, in FS order. Compose <see cref="Messages"/> with the other
    /// modules' tables through <see cref="WarningMessageTable.Combine"/> before handing the result to
    /// <see cref="ReportBuilder"/>.
    /// </summary>
    internal static IReadOnlyList<ChartWarning> Rows { get; } =
    [
        new(SeriesHasNoCache, WarningSeverity.Warn, "Series {0} has no cached values; rendered as no-data"),
        new(ChartTypeNotSupported, WarningSeverity.Warn, "Chart type {0} not supported; plot omitted"),
        new(GroupingNotSupported, WarningSeverity.Warn, "Grouping '{0}' not supported; series not rendered"),
        new(SmoothRenderedStraight, WarningSeverity.Info, "Smoothed line rendered as straight segments"),
        new(
            ManualLayoutIgnored,
            WarningSeverity.Info,
            "Manual plot-area layout ignored; automatic layout used"),
        new(
            PieExtraSeriesSkipped,
            WarningSeverity.Warn,
            "Pie chart has {0} extra series; only the first rendered"),
        new(PieExplosionIgnored, WarningSeverity.Info, "Pie slice explosion ignored"),
        new(
            PieValueSkipped,
            WarningSeverity.Warn,
            "Pie value at idx {0} zero or non-numeric; slice skipped"),
        new(
            CategoriesCoercedToOrdinals,
            WarningSeverity.Info,
            "Non-numeric or multi-level category/X data coerced to ordinal indices"),
        new(
            RotatedTextApproximated,
            WarningSeverity.Info,
            "Rotated chart text rendered as upright glyph stack / horizontal"),
        new(MinorGridlinesNotRendered, WarningSeverity.Info, "Minor gridlines/ticks not rendered"),
        new(LegendEntriesClipped, WarningSeverity.Info, "Legend entries clipped after {0}"),
        new(DataLabelsApproximated, WarningSeverity.Info, "Data labels approximated"),
        new(UnknownMarkerSymbol, WarningSeverity.Warn, "Unknown marker symbol '{0}'; circle used"),
        new(
            FillApproximatedAsSolid,
            WarningSeverity.Info,
            "Gradient/pattern/picture fill simplified"),
        new(
            LogarithmicAxisUnsupported,
            WarningSeverity.Warn,
            "Logarithmic axis unsupported; linear scale used"),
        new(DateAxisTreatedAsCategory, WarningSeverity.Info, "Date axis treated as category axis"),
        new(ChartStylePartIgnored, WarningSeverity.Info, "Chart style part ignored; built-in defaults used"),
        new(
            SecondaryAxisSeriesNotRendered,
            WarningSeverity.Warn,
            "Series bound to secondary axis not rendered"),
        new(ChartXmlMalformed, WarningSeverity.Error, "Chart XML malformed ({0}); chart skipped"),
        new(ChartNotRendered, WarningSeverity.Warn, "Chart '{0}' ({1}) not rendered."),
        new(TurnedTextOutlined, WarningSeverity.Info, "Turned chart text drawn as outlines; it cannot be selected or searched"),
    ];

    /// <summary>The FS-05 warning-code table (W40xx), built from the rows FS-05 publishes.</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
        Rows.Select(static row => new WarningMessageDefinition(row.Code, row.Template)));

    /// <summary>
    /// The severity FS-05's table assigns a code, as <see cref="ReportBuilder.Warn"/> wants it.
    /// </summary>
    /// <param name="code">A W40xx code.</param>
    /// <returns>The severity from FS-05's own row.</returns>
    /// <exception cref="ArgumentException">
    /// The code is not one FS-05 publishes. Looked up rather than spelled at the emit site for the
    /// reason the severity rides in the row at all: FS-05 owns the column, and a literal beside a
    /// <see cref="ReportBuilder.Warn"/> call would be a second, unversioned copy of it.
    /// </exception>
    internal static WarningSeverity Severity(string code)
    {
        foreach (ChartWarning row in Rows)
        {
            if (string.Equals(row.Code, code, StringComparison.Ordinal))
            {
                return row.Severity;
            }
        }

        throw new ArgumentException(
            $"Warning code '{code}' is not in FS-05's table. FS-00 §8 gives W40xx to FS-05; add the "
                + "row to FS-05's own Warning-codes table first, then here.",
            nameof(code));
    }
}
