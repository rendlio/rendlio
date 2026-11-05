using Rendlio.Report;

namespace Rendlio.Licensing;

/// <summary>FS-15 §5 step 9's three outcomes.</summary>
public enum LicenseOutcomeKind
{
    /// <summary>The licence verified and covers this build: no watermark, no warning but W9007.</summary>
    Licensed,

    /// <summary>
    /// Watermark mode (§9). Reached with no licence at all, with a licence whose time or tier rules
    /// have run out (§5 step 8), and with a <em>discovered</em> file that failed verification.
    /// </summary>
    Evaluation,

    /// <summary>
    /// A licence the caller pointed at failed verification. A hard error — W9002 and exit 3 at the
    /// CLI (§5 step 9, §12).
    /// </summary>
    /// <remarks>
    /// Only an explicit source (§4 items 1–2) can produce this. A discovered file that fails is
    /// <see cref="Evaluation"/>, because "a stray broken file must not hard-fail CI pipelines".
    /// </remarks>
    Invalid,
}

/// <summary>
/// One warning FS-15 §14 says to record, held as data until a caller has a
/// <see cref="ReportBuilder"/> to record it into.
/// </summary>
/// <param name="Code">The §14 code.</param>
/// <param name="Severity">The severity §14 gives that code.</param>
/// <param name="MessageArgs">The template's arguments, in §14's own order.</param>
/// <remarks>
/// The wording is deliberately absent: FS-09 §6 says a warning's text comes from the message table
/// and never from a call site, so this carries the code and its arguments and
/// <see cref="LicenseOutcome.RecordInto"/> lets <see cref="ReportBuilder.Warn"/> do the formatting.
/// Holding them as data rather than emitting them is what lets <c>license info</c> — which has no
/// report at all (§10) — reach the same outcome as a conversion does.
/// </remarks>
public sealed record LicenseDiagnostic(string Code, WarningSeverity Severity, IReadOnlyList<object?> MessageArgs);

/// <summary>
/// What FS-15 §5 concluded, end to end: the outcome, why, the claims when there are any, where the
/// licence came from, and the §14 warnings the run owes.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Claims outlive a failed time rule.</strong> A licence whose maintenance or trial window
/// has run out verified perfectly — its signature is good and its claims are valid — so
/// <see cref="Claims"/> is populated for those two <see cref="LicenseOutcomeKind.Evaluation"/>
/// outcomes, which is what lets <c>license info</c> print the licensee, the tier and the dates
/// beside the W9006 explanation §10 asks for. It is null whenever verification itself failed, for
/// the reason <c>LicenseSignatureResult</c> gives: unverified claims are attacker-controlled text
/// and this engine does not quote them.
/// </para>
/// <para>
/// <strong>Nothing here decides anything else.</strong> The watermark is FS-15 §9's, the exit code
/// is FS-10 §4's and the report's <c>licenseMode</c> echo is FS-09's (§12). This type is the
/// verdict those three read.
/// </para>
/// </remarks>
public sealed record LicenseOutcome
{
    private LicenseOutcome(
        LicenseOutcomeKind kind,
        LicenseReason reason,
        string? claim,
        LicenseClaims? claims,
        LicenseSource source,
        IReadOnlyList<LicenseDiagnostic> diagnostics)
    {
        Kind = kind;
        Reason = reason;
        Claim = claim;
        Claims = claims;
        Source = source;
        Diagnostics = diagnostics;
    }

    /// <summary>Which of §5 step 9's three outcomes this is.</summary>
    public LicenseOutcomeKind Kind { get; }

    /// <summary>
    /// Why, or <see cref="LicenseReason.None"/> for <see cref="LicenseOutcomeKind.Licensed"/>.
    /// </summary>
    public LicenseReason Reason { get; }

    /// <summary>
    /// The claim §5 step 7 refused, when <see cref="Reason"/> is
    /// <see cref="LicenseReason.BadClaims"/> and the payload was readable enough to name one.
    /// </summary>
    public string? Claim { get; }

    /// <summary>
    /// The validated claims, or <see langword="null"/> when verification did not get that far.
    /// </summary>
    public LicenseClaims? Claims { get; }

    /// <summary>Where the candidate came from (§4).</summary>
    public LicenseSource Source { get; }

    /// <summary>The §14 warnings this outcome owes, in the order §5 reaches them.</summary>
    public IReadOnlyList<LicenseDiagnostic> Diagnostics { get; }

    /// <summary>
    /// Whether FS-15 §9's watermark applies — that is, whether this is
    /// <see cref="LicenseOutcomeKind.Evaluation"/>.
    /// </summary>
    /// <remarks>
    /// Named after what it decides rather than after the enum member it tests, because the two are
    /// separable questions that happen to have one answer today: §9 applies the watermark "when the
    /// outcome is <c>Evaluation</c>", and an <see cref="LicenseOutcomeKind.Invalid"/> outcome
    /// watermarks nothing because no conversion is attempted at all (§12).
    /// </remarks>
    public bool IsWatermarked => Kind == LicenseOutcomeKind.Evaluation;

    /// <summary>
    /// The <c>{reason}</c> W9002 and W9003 render for this outcome, or <see langword="null"/> when
    /// this outcome carries neither of those two warnings.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Total, unlike <see cref="LicenseReasons.Token"/>.</strong> §14 puts a
    /// <c>{reason}</c> hole in W9002 and W9003 alone, so a licensed outcome and the three whose own
    /// warning states the whole story — W9001, W9005, W9006 — have nothing to render here, and
    /// <see langword="null"/> is that answer rather than a failure. The throwing overload keeps its
    /// contract for the caller that names a reason and is asserting there is a token
    /// (<c>LicenseResolver</c> composing W9002 is the one in this module); this property is read by
    /// whoever happens to hold an outcome, which is not the same audience.
    /// </para>
    /// <para>
    /// One of those readers is easy to miss: this is a <see langword="record"/>, and a record's
    /// synthesized <c>PrintMembers</c> reads every public property the record declares — computed
    /// ones included. A getter that threw here would therefore make <see cref="object.ToString"/>
    /// throw for four of the five shapes §5 step 9 builds, the licensed one and the plain
    /// no-licence one among them, and take every interpolation, log line and assertion message
    /// holding an outcome with it.
    /// </para>
    /// </remarks>
    public string? ReasonToken =>
        LicenseReasons.TryGetToken(Reason, Claim, out string? token) ? token : null;

    /// <summary>
    /// Records this outcome's warnings into a run's report (FS-09 §6, FS-15 §12).
    /// </summary>
    /// <param name="report">The run's accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The report's message table cannot spell one of FS-15's codes — see
    /// <see cref="LicenseWarnings"/>'s remarks on joining <c>EngineWarnings</c>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// No <see cref="ReportLocation"/> on any of them: a licence has no sheet, no cell and no
    /// drawing, and every one of these warnings is about the run as a whole. FS-09 §2 makes the
    /// location optional for exactly that case.
    /// </para>
    /// <para>
    /// <strong>Warnings only — no <see cref="ReportBuilder.Add"/> call anywhere in this module.</strong>
    /// FS-15 §12 enumerates the report integration in full: W9001's severity, the invalid-explicit
    /// exit code, and the <c>options</c> echo's <c>licenseMode</c> — and closes "no other licence
    /// data appears in the report". A <c>F-LIC-*</c> feature entry would be other licence data, and
    /// §11 puts the licensee's identity outside the report outright. The feature ids stay what
    /// <c>spec/features.yaml</c> uses them for: the mapping from a rule to the fixtures that
    /// exercise it.
    /// </para>
    /// <para>
    /// <c>licenseMode</c> is not composed on this type either. §12 says its value format is
    /// FS-09's, and the shape of the value belongs to whoever writes the <c>options</c> block
    /// rather than to the verdict; everything that needs composing it is <see cref="Kind"/> and
    /// <c>Claims.Tier</c>, which is what <see cref="LicenseModes.For"/> reads. That type is a
    /// sibling in this module and not a property here — see its own remarks for why it sits beside
    /// <see cref="LicenseTiers"/> rather than beside the echo.
    /// </para>
    /// </remarks>
    public void RecordInto(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        foreach (LicenseDiagnostic diagnostic in Diagnostics)
        {
            report.Warn(diagnostic.Code, diagnostic.Severity, diagnostic.MessageArgs);
        }
    }

    /// <summary>FS-15 §5 step 9's <c>Licensed(claims)</c>.</summary>
    /// <param name="claims">The validated claims.</param>
    /// <param name="source">Where the licence came from.</param>
    /// <param name="diagnostics">W9007 for a community licence; empty otherwise.</param>
    /// <returns>The outcome.</returns>
    internal static LicenseOutcome Licensed(
        LicenseClaims claims,
        LicenseSource source,
        IReadOnlyList<LicenseDiagnostic> diagnostics) =>
        new(LicenseOutcomeKind.Licensed, LicenseReason.None, claim: null, claims, source, diagnostics);

    /// <summary>FS-15 §5 step 9's <c>Evaluation(reason)</c>.</summary>
    /// <param name="reason">Why the run is unlicensed.</param>
    /// <param name="claim">The claim that failed, when one did and one can be named.</param>
    /// <param name="claims">The validated claims when §5 got that far, otherwise null.</param>
    /// <param name="source">Where the candidate came from.</param>
    /// <param name="diagnostics">The warning from step 8, or W9001/W9003.</param>
    /// <returns>The outcome.</returns>
    internal static LicenseOutcome Evaluation(
        LicenseReason reason,
        string? claim,
        LicenseClaims? claims,
        LicenseSource source,
        IReadOnlyList<LicenseDiagnostic> diagnostics) =>
        new(LicenseOutcomeKind.Evaluation, reason, claim, claims, source, diagnostics);

    /// <summary>FS-15 §5 step 9's <c>Invalid(reason)</c>.</summary>
    /// <param name="reason">Why verification refused.</param>
    /// <param name="claim">The claim that failed, when one did and one can be named.</param>
    /// <param name="source">The explicit source that failed.</param>
    /// <param name="diagnostics">W9002, and W9004 when a claim can be named.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// No claims, ever: this outcome exists because verification failed, and §5 step 9's
    /// <c>Invalid</c> carries a reason and nothing else.
    /// </remarks>
    internal static LicenseOutcome Invalid(
        LicenseReason reason,
        string? claim,
        LicenseSource source,
        IReadOnlyList<LicenseDiagnostic> diagnostics) =>
        new(LicenseOutcomeKind.Invalid, reason, claim, claims: null, source, diagnostics);
}
