using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One row of FS-04's Warning-codes table, as plain data.
/// </summary>
/// <remarks>
/// Severity rides in the row because <see cref="ReportBuilder.Warn"/> takes it and FS-04's table
/// is where it is decided — a call site choosing its own severity would be a second, unversioned
/// copy of that column. Same shape, and the same reason, as
/// <c>Rendlio.NumberFormats.NumberFormatWarning</c>.
/// </remarks>
/// <param name="Code">The W25xx code.</param>
/// <param name="Severity">The severity FS-04's table assigns the row.</param>
/// <param name="Template">
/// The message template as a composite format string. See <see cref="CfWarnings.Rows"/> for the
/// one mechanical change made to the FS wording.
/// </param>
public sealed record CfWarning(string Code, WarningSeverity Severity, string Template);

/// <summary>
/// The FS-04 warning table: every code the module owns, with the wording FS-04 publishes for it.
/// FS-04 owns <b>W2501–W2514</b>, the whole of the W25xx conditional-formatting range (FS-00 §8).
/// </summary>
/// <remarks>
/// <para><b>Registered exactly once, and complete.</b> <see cref="Rows"/> carries every row of
/// FS-04's table, not only the three codes this milestone's evaluation front raises, so a later
/// child of the front <em>emits</em> a code and never re-publishes it.
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a second
/// FS-04 table carrying any of these rows is a hard failure at composition.</para>
/// <para><b>The wording lives here rather than at the call sites</b> (FS-09 §6), and the templates
/// are the FS text verbatim. The only mechanical change is the placeholder spelling: FS-04 writes
/// named holes (<c>{formula}</c>, <c>{id}</c>, <c>{detail}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in
/// FS order. Three rows — <see cref="GradientBarBanded"/>, <see cref="WholeColumnRange"/> and
/// <see cref="DxfGradientFillApproximated"/> — declare no hole at all, which is also the FS text.</para>
/// <para><b>Why a <see cref="WarningMessageTable"/> and not bare rows.</b> This project references
/// <c>Rendlio.Report</c> (FS-00 §4 puts Layout downstream of the leaf), so it can build the table
/// itself, the way <c>Rendlio.Ooxml.ParseWarnings</c> does.
/// <c>Rendlio.NumberFormats.NumberFormatWarnings</c> publishes rows without one only because it is
/// a leaf that cannot see the type.</para>
/// </remarks>
public static class CfWarnings
{
    /// <summary>
    /// A <c>formula</c> cfvo this front refuses before the engine is asked — §4's Open 44 fallback,
    /// a relative reference in a threshold resolved once per rule — or §1's unread x14 rule content;
    /// the rule is not applied. <b>Not</b> a <c>cellIs</c> operand: §5.1 evaluates a computed one
    /// and <see cref="ExpressionNeedsRecalc"/> carries the refusal when the engine cannot.
    /// </summary>
    public const string OperandNotLiteralOrCellRef = "W2501";

    /// <summary>
    /// A CF expression §5.11's preflight refused — an <c>expression</c> rule's own formula, a
    /// computed §5.1 operand, or a §4 <c>formula</c> cfvo; the rule is not applied. The constant's
    /// name is the milestone this code was minted in and is kept because it ships; FS-04's Warning
    /// table states what the code means now, and the paragraph under it states why one code covers
    /// all three constructs.
    /// </summary>
    public const string ExpressionNeedsRecalc = "W2502";

    /// <summary>A <c>timePeriod</c> rule was evaluated against a reference date (§5.7).</summary>
    public const string TimePeriodReferenceDate = "W2503";

    /// <summary>A <c>@dxfId</c> that addresses no <c>dxfs/dxf</c> record (§3 step 6).</summary>
    public const string MissingDxfId = "W2504";

    /// <summary>A <c>cfvo</c> with a missing or non-numeric <c>@val</c> where one is required (§4).</summary>
    public const string MalformedCfvo = "W2505";

    /// <summary>A gradient data bar, drawn in strips of one colour each (§5.9).</summary>
    public const string GradientBarBanded = "W2506";

    /// <summary>An <c>x14:cfIcon</c> that names no icon; the rule's own set gives the one in its place (§5.10).</summary>
    public const string UnknownCustomIcon = "W2507";

    /// <summary>An <c>@iconSet</c> Excel does not know, which has its default set, as in Excel (§5.10).</summary>
    public const string UnknownIconSet = "W2508";

    /// <summary>A whole-row or whole-column <c>@sqref</c>, evaluated over the rendered cells (§8).</summary>
    public const string WholeColumnRange = "W2509";

    /// <summary>dxf content outside §6's facets; it is ignored.</summary>
    public const string DxfFacetNotApplicable = "W2510";

    /// <summary>
    /// A <c>gradientFill</c> inside a dxf. Not raised any more: since RE-1952 it is drawn like a cell's own
    /// (§6). The code stays allocated.
    /// </summary>
    public const string DxfGradientFillApproximated = "W2511";

    /// <summary>One of §8's hostile-file caps was passed; the remaining rules are skipped.</summary>
    public const string LimitExceeded = "W2512";

    /// <summary>
    /// A rule of a pivot table that was left out. No run raises it since such rules are drawn (§Scope); the code is kept
    /// for the reports of earlier versions.
    /// </summary>
    public const string PivotUnsupported = "W2513";

    /// <summary>An <c>x14:cfRule</c> whose twin key selects no single classic rule (§1).</summary>
    public const string UnmatchableTwin = "W2514";

    /// <summary>FS-04's Warning-codes table, in FS order.</summary>
    public static IReadOnlyList<CfWarning> Rows { get; } =
    [
        new(
            OperandNotLiteralOrCellRef,
            WarningSeverity.Warn,
            "CF rule operand '{0}' is not a literal or a single-cell reference on the rule's own sheet; rule not applied"),
        new(ExpressionNeedsRecalc, WarningSeverity.Warn, "CF expression not evaluated ({0}); rule not applied"),
        new(
            TimePeriodReferenceDate,
            WarningSeverity.Info,
            "timePeriod rule evaluated against reference date {0}; result is date-dependent"),
        new(MissingDxfId, WarningSeverity.Error, "CF rule references missing dxfId {0}; formatting skipped"),
        new(MalformedCfvo, WarningSeverity.Warn, "Malformed cfvo ({0}); rule not applied"),
        new(
            GradientBarBanded,
            WarningSeverity.Info,
            "Data bar gradient drawn in up to 64 strips of one colour each"),
        new(
            UnknownCustomIcon,
            WarningSeverity.Warn,
            "Custom icon entry names no icon; the one of the set {0} used in its place"),
        new(UnknownIconSet, WarningSeverity.Info, "Unknown icon set '{0}'; drawn as 3TrafficLights1, as in Excel"),
        new(WholeColumnRange, WarningSeverity.Info, "Whole-column CF range evaluated over rendered cells only"),
        new(DxfFacetNotApplicable, WarningSeverity.Info, "dxf facet '{0}' of a conditional format not drawn"),
        new(DxfGradientFillApproximated, WarningSeverity.Info, "dxf gradient fill drawn in the colour of its first stop"),
        new(LimitExceeded, WarningSeverity.Error, "CF limit exceeded ({0}); remaining rules skipped"),
        new(PivotUnsupported, WarningSeverity.Warn, "Pivot-table CF not supported; rule skipped"),
        new(
            UnmatchableTwin,
            WarningSeverity.Warn,
            "x14 CF twin '{0}' matches no single classic rule ({1}); classic attributes used"),
    ];

    /// <summary>The FS-04 warning-code table, ready for <see cref="ReportBuilder"/>.</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
        Rows.Select(static row => new WarningMessageDefinition(row.Code, row.Template)));

    /// <summary>The severity FS-04's table assigns a code.</summary>
    /// <param name="code">One of this module's W25xx codes.</param>
    /// <returns>The severity.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not an FS-04 code.</exception>
    public static WarningSeverity SeverityOf(string code) =>
        Rows.FirstOrDefault(row => string.Equals(row.Code, code, StringComparison.Ordinal))?.Severity
        ?? throw new ArgumentException(
            $"'{code}' is not one of FS-04's warning codes (W2501–W2514).",
            nameof(code));

    /// <summary>
    /// Records one FS-04 warning with the severity its table assigns, so a call site never
    /// chooses one (see the remarks on <see cref="CfWarning"/>).
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="code">One of this module's W25xx codes.</param>
    /// <param name="messageArgs">Template arguments in template order; empty when it takes none.</param>
    /// <param name="location">Where it happened.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not an FS-04 code.</exception>
    internal static void Warn(
        ReportBuilder report,
        string code,
        IReadOnlyList<object?> messageArgs,
        ReportLocation? location)
    {
        ArgumentNullException.ThrowIfNull(report);
        report.Warn(code, SeverityOf(code), messageArgs, location);
    }
}
