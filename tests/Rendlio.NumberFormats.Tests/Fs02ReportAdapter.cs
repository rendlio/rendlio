using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §1's reporting seam, executed. The module returns <see cref="FormatDiagnostic"/> and never
/// holds a <see cref="ReportBuilder"/>; the caller — FS-03 layout / <c>Rendlio.Engine</c> — maps each
/// diagnostic onto <c>Warn</c> and, when <see cref="FormatDiagnostic.Status"/> is non-null,
/// <c>Add(featureId, status, location)</c>. That caller has not landed. This is the same mapping,
/// test-side, so a fixture can assert what the compat report will say about a case rather than only
/// what the engine returned — which is the difference between "the token was dropped" and "the drop
/// is reported", and the second is what RUBRIC §8's gate-2 criterion scores.
/// </summary>
/// <remarks>
/// <para><b>Nothing here is derived.</b> §1 consequence 1 rules that the adapter <em>looks up</em>
/// which <c>Features.*</c> id and which status each <see cref="DiagnosticKind"/> member carries, and
/// pins that lookup exhaustively in §1's own <c>DiagnosticKind</c> comments.
/// <see cref="FeatureId"/> is that table in C#, and
/// <c>Fs02SeamContractTests.The_report_adapters_lookup_is_FS02s_own_DiagnosticKind_index</c>
/// cross-checks every member of it against the FS text — so the document stays the oracle and this
/// file stays its transcription.</para>
/// <para><b>The location spelling is the FS's too</b>, not this file's choice: a compile-time
/// diagnostic belongs to a format code rather than to a cell, so
/// <see cref="FormatDiagnostic"/>'s own remarks pin it to
/// <c>ReportLocation.ForObject(null, "numFmt:&lt;code&gt;")</c> with the code truncated to
/// <see cref="NumberFormatLimits.DiagnosticCodeExcerptLength"/> UTF-16 units.</para>
/// <para><b>When the real adapter lands, this type is what it has to agree with.</b> It is
/// deliberately thin — a lookup, a location and a loop — so the production one can replace it
/// without the fixtures moving.</para>
/// </remarks>
internal static class Fs02ReportAdapter
{
    /// <summary>The object-id prefix <see cref="FormatDiagnostic"/>'s remarks pin for a compile-time entry.</summary>
    internal const string LocationPrefix = "numFmt:";

    /// <summary>
    /// FS-02's Warning-codes table as <see cref="Rendlio.Report"/>'s own table — §1 consequence 2's
    /// "the same thin adapter in the referencing project builds the <c>WarningMessageTable</c> from
    /// them". Built from <see cref="NumberFormatWarnings.Rows"/> rather than from a second copy of
    /// the wording, which is the whole point of the module publishing them.
    /// </summary>
    /// <remarks>
    /// <see cref="WarningMessageTable.Create"/> accepts any template and only <c>Format</c> throws,
    /// so a malformed row is invisible until a fixture raises the code. That is left exactly as it
    /// is: this adapter formats eagerly through <c>Warn</c>, so a fixture reaching a bad row fails
    /// loudly instead of quietly. It is how W2110's single-brace wording was caught — six
    /// <c>NUM/locale-lcid</c> cases, repaired in FS-02's table rather than muffled here
    /// (a maintainer decision).
    /// </remarks>
    internal static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        .. NumberFormatWarnings.Rows.Select(
            static row => new WarningMessageDefinition(row.Code, row.Template)),
    ]);

    /// <summary>
    /// The <c>Features.*</c> id a <see cref="DiagnosticKind"/> is reported against, or
    /// <see langword="null"/> for the members §1's index marks "no id".
    /// </summary>
    /// <param name="kind">The diagnostic kind.</param>
    /// <returns>The feature id, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a declared value.</exception>
    internal static string? FeatureId(DiagnosticKind kind) => kind switch
    {
        DiagnosticKind.CjkEraModifier => Features.F_NUM_CjkEra,
        DiagnosticKind.ThaiCalendarModifier => Features.F_NUM_ThaiCalendar,
        DiagnosticKind.UnrecognisedBracketedModifier => Features.F_NUM_LangModifier,
        DiagnosticKind.LocaleHighBitsStripped or DiagnosticKind.SystemFormatExpanded => Features.F_NUM_Locale,
        DiagnosticKind.InvalidFormatCode
            or DiagnosticKind.UnknownLocaleId
            or DiagnosticKind.NoConditionalSectionMatched
            or DiagnosticKind.NegativeDateUnder1900
            or DiagnosticKind.SubSecondPrecisionClamped
            or DiagnosticKind.ExtraFillTokenIgnored
            or DiagnosticKind.FormatCodeTooLong
            or DiagnosticKind.DateSerialOutOfRange => null,

        // Not a default arm: a member added to the enum without a row here is a decision that
        // cannot be reported, and §1's index is where its id was already decided.
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Maps the module's local status vocabulary onto FS-09's (§1, 1:1).</summary>
    /// <param name="status">The module's status.</param>
    /// <returns>The report's status.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is not a declared value.</exception>
    internal static FeatureStatus Map(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Approximated => FeatureStatus.Approximated,
        DiagnosticStatus.Unsupported => FeatureStatus.Unsupported,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Maps the module's local severity vocabulary onto FS-09's (§1, 1:1).</summary>
    /// <param name="severity">The module's severity.</param>
    /// <returns>The report's severity.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not a declared value.</exception>
    internal static WarningSeverity Map(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Info => WarningSeverity.Info,
        DiagnosticSeverity.Warn => WarningSeverity.Warn,
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, null),
    };

    /// <summary>
    /// The location a compile-time diagnostic is reported at, spelled as
    /// <see cref="FormatDiagnostic"/>'s remarks pin it.
    /// </summary>
    /// <param name="formatCode">The code that was compiled.</param>
    /// <returns>The location.</returns>
    internal static ReportLocation Location(string formatCode)
    {
        ArgumentNullException.ThrowIfNull(formatCode);
        return ReportLocation.ForObject(
            null,
            LocationPrefix + (formatCode.Length <= NumberFormatLimits.DiagnosticCodeExcerptLength
                ? formatCode
                : formatCode[..NumberFormatLimits.DiagnosticCodeExcerptLength]));
    }

    /// <summary>
    /// Records one case's diagnostics into an accumulator: a <c>Warn</c> for every one, and an
    /// <c>Add</c> for the ones carrying a status.
    /// </summary>
    /// <param name="builder">The accumulator.</param>
    /// <param name="diagnostics">The diagnostics the engine returned, in order.</param>
    /// <param name="location">Where they happened.</param>
    internal static void Report(
        ReportBuilder builder,
        IEnumerable<FormatDiagnostic> diagnostics,
        ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(diagnostics);

        foreach (FormatDiagnostic diagnostic in diagnostics)
        {
            builder.Warn(diagnostic.Code, Map(Severity(diagnostic.Code)), diagnostic.MessageArgs, location);
            if (diagnostic.Status is not DiagnosticStatus status)
            {
                continue;
            }

            // §1 consequence 1: a member with a status has an id, and the two travel together.
            builder.Add(
                FeatureId(diagnostic.Kind)
                    ?? throw new InvalidOperationException(
                        $"{diagnostic.Kind} carries status {status} and no feature id; §1's index "
                        + "gives every status-bearing member both."),
                Map(status),
                location);
        }
    }

    /// <summary>
    /// Builds the report one case's diagnostics produce — the whole seam in one call, so a fixture
    /// asserts a <see cref="CompatibilityReport"/> rather than a hand-assembled shape.
    /// </summary>
    /// <param name="formatCode">The code the case compiled.</param>
    /// <param name="diagnostics">Every diagnostic the case produced, compile-time and per-occurrence.</param>
    /// <returns>The report.</returns>
    internal static CompatibilityReport BuildReport(
        string formatCode,
        IEnumerable<FormatDiagnostic> diagnostics)
    {
        var builder = new ReportBuilder(Messages);
        Report(builder, diagnostics, Location(formatCode));
        return builder.Build(Envelope());
    }

    /// <summary>
    /// A fixed envelope. Everything in it is outside FS-02's reach — engine identity, input
    /// identity, page count, timings — so pinning it makes the case's own diagnostics the only
    /// thing that can move the verdict.
    /// </summary>
    /// <returns>The envelope.</returns>
    /// <remarks>
    /// <see cref="ReportMode.Convert"/> deliberately: it is the mode a conversion runs in, and its
    /// filter drops <c>Rendered</c> entries — which this seam never records, so the filter cannot
    /// hide anything a NUM case produces.
    /// </remarks>
    internal static ReportEnvelope Envelope() => new(
        new EngineInfo("0.0.0", "1980-01-01"),
        new InputInfo(new string('0', 64), 0, null),
        new JsonObject(),
        ReportMode.Convert,
        1,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero);

    /// <summary>The severity FS-02's own table assigns a code (§1 consequence 2).</summary>
    private static DiagnosticSeverity Severity(string code) =>
        NumberFormatWarnings.Rows
            .Single(row => string.Equals(row.Code, code, StringComparison.Ordinal))
            .Severity;
}
