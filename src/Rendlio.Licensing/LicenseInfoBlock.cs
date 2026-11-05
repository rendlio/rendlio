using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Licensing;

/// <summary>
/// FS-15 §10's <c>license info</c> block, as lines — the human rendering of one
/// <see cref="LicenseOutcome"/>.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Here rather than in <c>Rendlio.Cli</c>, and §3 rule 5 is the reason.</strong> The block
/// is FS-15 §10's, and every variant §10 names but one turns on a licence that <em>verified</em> —
/// the licensee, the tier, the affiliates, the two expiry lines. §3 rule 5 puts the test key behind
/// an internal hook "visible only to <c>Rendlio.Licensing.Tests</c>", and no licence signed by a
/// kid in <see cref="TrustedKeys"/> exists (§4: none has ever been minted), so a renderer sited in
/// the CLI could only ever be asserted on the outcomes the production key table can produce — the
/// unlicensed one and the refusals. Sited here, every variant §10 lists is pinned by
/// <c>LicenseInfoBlockTests</c> against a real outcome. Nothing about the block is a CLI concern:
/// FS-10 §1's stream discipline is applied by the caller, which is handed lines and picks the
/// stream.
/// </para>
/// <para>
/// <strong>Lines, not a writer.</strong> One string per line, no trailing newline, and no line
/// ending chosen here — the shape the CLI's own FS-10 §3 version banner already has. That is what
/// lets the caller fold the block to ASCII on the way out (the em dashes below are U+2014, as §10
/// writes them) without this type knowing whether it will be folded.
/// </para>
/// <para>
/// <strong>The claim values are emitted verbatim here and folded one layer out — FS-15 §17
/// OPEN-12.</strong> §2 says the licensee is "Displayed verbatim in <c>license info</c>", and this
/// type obliges: <see cref="LicenseClaims.Subject"/> and each affiliate reach the returned lines
/// unchanged, non-ASCII included. What the reader finally sees is the CLI's business — every line
/// leaves through that binary's ASCII fold — FS-10 §6's stated fallback, which that binary applies
/// unconditionally for a reason its own writer records — so <c>Wärtsilä Oyj</c> arrives as
/// <c>Wartsila Oyj</c>. Those two rules disagree, the
/// disagreement is OPEN-12's, and its fallback is the fold. Nothing is repaired here: a renderer
/// that pre-folded would make the collision invisible and would put the loss in the one place a
/// report could still have carried the exact bytes.
/// </para>
/// <para>
/// <strong>§10 pins one block and names five variants; the rest is FS-15 §17 OPEN-11.</strong> The
/// block §10 prints is a licensed professional licence with no affiliates, and the five variant
/// sentences beside it are one clause each. Which lines a run with <em>no</em> claims prints, where
/// the <c>Trial expires:</c> line sits, how the affiliate lines align, what the <c>Source:</c>
/// suffix says for the four §4 sources other than <c>--license</c>, what the <c>This build:</c>
/// clause says when the licence does not cover this build, and how "the W9006 explanation" is
/// spelled are all unstated. OPEN-11 records the fallback this file implements and what a later
/// ruling would cost.
/// </para>
/// </remarks>
public static class LicenseInfoBlock
{
    /// <summary>The block's first line. The display name, never the machine product id.</summary>
    public const string Heading = EngineInfo.Name + " licence";

    /// <summary>FS-15 §10's <c>Source:</c> label.</summary>
    public const string SourceLabel = "Source:";

    /// <summary>FS-15 §10's <c>Licensee:</c> label — the <c>sub</c> claim, verbatim.</summary>
    public const string LicenseeLabel = "Licensee:";

    /// <summary>FS-15 §10's <c>Tier:</c> label.</summary>
    public const string TierLabel = "Tier:";

    /// <summary>FS-15 §10's <c>Product:</c> label — the <c>aud</c> claim.</summary>
    public const string ProductLabel = "Product:";

    /// <summary>FS-15 §10's <c>Licence id:</c> label — the <c>lic</c> claim.</summary>
    public const string LicenceIdLabel = "Licence id:";

    /// <summary>FS-15 §10's <c>Issued:</c> label — the <c>iat</c> claim as a date.</summary>
    public const string IssuedLabel = "Issued:";

    /// <summary>
    /// FS-15 §10's <c>Maintenance until:</c> label — the longest, and the one the block aligns to.
    /// </summary>
    public const string MaintenanceUntilLabel = "Maintenance until:";

    /// <summary>FS-15 §10's trial variant: <c>Trial expires: &lt;iat+30d&gt;</c>.</summary>
    public const string TrialExpiresLabel = "Trial expires:";

    /// <summary>FS-15 §10's <c>Affiliates:</c> label.</summary>
    public const string AffiliatesLabel = "Affiliates:";

    /// <summary>FS-15 §10's <c>This build:</c> label.</summary>
    public const string ThisBuildLabel = "This build:";

    /// <summary>FS-15 §10's <c>Status:</c> label — the verdict FS-10 §3 asks the command for.</summary>
    public const string StatusLabel = "Status:";

    /// <summary>The <c>Status:</c> value of a <see cref="LicenseOutcomeKind.Licensed"/> outcome.</summary>
    public const string ValidStatus = "VALID";

    /// <summary>The <c>Status:</c> value of a <see cref="LicenseOutcomeKind.Evaluation"/> outcome.</summary>
    public const string EvaluationStatus = "EVALUATION";

    /// <summary>The <c>Status:</c> value of a <see cref="LicenseOutcomeKind.Invalid"/> outcome.</summary>
    public const string InvalidStatus = "INVALID";

    /// <summary>What §10's <c>Affiliates:</c> line reads when the claim named none.</summary>
    public const string NoAffiliates = "(none)";

    /// <summary>What the <c>Source:</c> line reads when FS-15 §4 item 5 was reached.</summary>
    public const string NoSource = "(none found)";

    /// <summary>The consequence clause §10's evaluation variant closes with.</summary>
    private const string Watermarked = "output will be watermarked";

    /// <summary>The indent §10 gives every line but the heading.</summary>
    private const string Indent = "  ";

    /// <summary>
    /// The width the label field is padded to, so every value starts in one column.
    /// </summary>
    /// <remarks>
    /// <see cref="MaintenanceUntilLabel"/> plus the one space after it — derived from §10's own
    /// longest label rather than typed, because the block is the contract and a hand-written 19
    /// would be a second copy of it.
    /// </remarks>
    private static readonly int LabelWidth = MaintenanceUntilLabel.Length + 1;

    /// <summary>
    /// FS-15 §10's block for an outcome, measured against this build.
    /// </summary>
    /// <param name="outcome">What FS-15 §5 concluded.</param>
    /// <returns>The lines, in §10's order, without line endings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outcome"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// This build carries no usable FS-15 §7 release stamp — see <see cref="RendlioBuild.ReleaseDate"/>.
    /// </exception>
    public static IReadOnlyList<string> Lines(LicenseOutcome outcome) =>
        Lines(outcome, RendlioBuild.Version, RendlioBuild.ReleaseDate);

    /// <summary>
    /// FS-15 §10's block for an outcome, measured against a stated build.
    /// </summary>
    /// <param name="outcome">What FS-15 §5 concluded.</param>
    /// <param name="version">The build's semver — §10's <c>This build:</c> line.</param>
    /// <param name="releaseDate">The build's FS-15 §7 stamp, <c>yyyy-MM-dd</c>.</param>
    /// <returns>The lines, in §10's order, without line endings.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The build is a parameter for the reason <see cref="LicenseResolver"/>'s internal overload
    /// takes the release date: every build in this repository is stamped <c>1970-01-01</c> (§7 item
    /// 4), which covers every licence ever issued, so the out-of-maintenance clause below is
    /// unreachable through the public entry point on the machine that writes it.
    /// </remarks>
    internal static IReadOnlyList<string> Lines(
        LicenseOutcome outcome,
        string version,
        string releaseDate)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(releaseDate);

        List<string> lines = [Heading, Row(SourceLabel, Source(outcome.Source))];

        // §10's claim-derived rows, exactly when there are claims to derive them from. An outcome
        // carries them when verification succeeded — Licensed, and both of §5 step 8's time rules
        // (LicenseOutcome.Claims' own remarks say why: they are what lets this block print the
        // licensee and the dates beside the W9006 explanation §10 asks for). It carries none when
        // verification itself failed or found nothing, and printing "(none)" eight times would be
        // this file inventing claims the licence never made.
        if (outcome.Claims is { } claims)
        {
            lines.Add(Row(LicenseeLabel, claims.Subject));
            lines.Add(Row(TierLabel, LicenseTiers.Token(claims.Tier)));
            lines.Add(Row(ProductLabel, claims.Audience));
            lines.Add(Row(LicenceIdLabel, claims.Id.ToString("D", CultureInfo.InvariantCulture)));
            lines.Add(Row(IssuedLabel, Iso(DateOnly.FromDateTime(claims.IssuedAtUtc.UtcDateTime))));
            lines.Add(Row(MaintenanceUntilLabel, Iso(claims.MaintenanceUntil)));

            // §10's trial variant, beside the other window it bounds rather than beside the
            // Issued: line it is derived from: a reader asking "how long have I got" reads the two
            // expiry dates together, and §5 step 8 applies its two rules in this order.
            if (claims.Tier == LicenseTier.Trial)
            {
                lines.Add(Row(
                    TrialExpiresLabel,
                    Iso(DateOnly.FromDateTime(claims.TrialExpiresAtUtc.UtcDateTime))));
            }

            lines.AddRange(Affiliates(claims.Affiliates));
        }

        lines.Add(Row(ThisBuildLabel, Build(outcome, version, releaseDate)));
        lines.Add(Row(StatusLabel, Status(outcome)));

        // "Out-of-maintenance prints the W9006 explanation" (§10), generalised to every §14 warning
        // the outcome carries: W9006 is the variant §10 happens to name, and the same sentence is
        // the whole diagnosis for W9001, W9003, W9005 and W9002/W9004 too. The wording is the §14
        // table's and never this file's — FS-09 §6's rule that a warning's text comes from the
        // message table rather than from a call site reaches a human block as much as a report.
        lines.AddRange(outcome.Diagnostics.Select(Explanation));

        return lines;
    }

    /// <summary>One <c>label value</c> row, indented and aligned as §10 aligns them.</summary>
    /// <param name="label">The label, colon included.</param>
    /// <param name="value">The value.</param>
    /// <returns>The line.</returns>
    private static string Row(string label, string value) =>
        Indent + label.PadRight(LabelWidth) + value;

    /// <summary>A continuation row: the value column, with no label.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The line.</returns>
    private static string Continuation(string value) =>
        Indent + new string(' ', LabelWidth) + value;

    /// <summary>
    /// §10's <c>Source:</c> value: what the licence came from, and how it was found.
    /// </summary>
    /// <param name="source">The §4 step that matched.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// §10 shows one of the five — <c>C:\licences\acme.license (via --license)</c> — so the suffix
    /// names the §4 step in the vocabulary the reader would use to change it: a flag they typed, a
    /// variable they exported, or a directory they can look in. The environment row splits, because
    /// §4 item 2's value is either a path or the licence itself and there is no path to print in
    /// the second case.
    /// </remarks>
    private static string Source(LicenseSource source) => source.Kind switch
    {
        LicenseSourceKind.None => NoSource,
        LicenseSourceKind.Explicit =>
            $"{source.Description} (via {LicenseProbe.CommandLineOption})",
        LicenseSourceKind.Environment => string.Equals(
            source.Description,
            LicenseProbe.EnvironmentVariable,
            StringComparison.Ordinal)
            ? $"{LicenseProbe.EnvironmentVariable} (the licence itself, not a path)"
            : $"{source.Description} (via {LicenseProbe.EnvironmentVariable})",
        LicenseSourceKind.WorkingDirectory => $"{source.Description} (current directory)",
        LicenseSourceKind.HomeDirectory => $"{source.Description} (user profile)",
        _ => source.Description,
    };

    /// <summary>
    /// §10's <c>Affiliates:</c> rows — <c>(none)</c>, or one entry per line, in payload order.
    /// </summary>
    /// <param name="affiliates">The claim, possibly empty.</param>
    /// <returns>One line, or one line per entry.</returns>
    /// <remarks>
    /// "Enterprise lists each affiliate on its own indented line" (§10), aligned under the first
    /// rather than indented further: the value column is where a value goes, and a second indent
    /// would make the list read as a sub-item of the label rather than as its value.
    /// </remarks>
    private static IEnumerable<string> Affiliates(IReadOnlyList<string> affiliates) =>
        affiliates.Count == 0
            ? [Row(AffiliatesLabel, NoAffiliates)]
            : affiliates.Select((affiliate, at) => at == 0
                ? Row(AffiliatesLabel, affiliate)
                : Continuation(affiliate));

    /// <summary>
    /// §10's <c>This build:</c> value: which build this is, and whether the licence covers it.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="version">The build's semver.</param>
    /// <param name="releaseDate">The build's §7 stamp.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// §10 shows the covered clause — <c>covered (perpetual for this build)</c>, §7 item 3's
    /// promise. The other two are the same sentence with the other two answers, so the line keeps
    /// one shape on every variant: FS-10 §3 asks this command for "this build's release date, and
    /// the verdict", and a line that dropped its clause on some runs would be the shorter-banner
    /// shape <see cref="RendlioBuild.UnknownCommit"/> exists to avoid.
    /// </remarks>
    private static string Build(LicenseOutcome outcome, string version, string releaseDate)
    {
        string coverage = outcome.Claims is not { } claims
            ? "no licence covers it"
            : outcome.Reason == LicenseReason.MaintenanceExpired
                ? $"not covered (maintenance ended {Iso(claims.MaintenanceUntil)})"
                : "covered (perpetual for this build)";

        return $"{version} released {releaseDate} \u2014 {coverage}";
    }

    /// <summary>
    /// §10's <c>Status:</c> value: the verdict, with the reason FS-15 states in prose.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="outcome"/> is not one of §5 step 9's three kinds.
    /// </exception>
    /// <remarks>
    /// Prose and not a token for the evaluation kind, because that is what §10 does: its own
    /// variant reads <c>EVALUATION (no licence found — output will be watermarked)</c> where §5's
    /// vocabulary has no word at all — <see cref="LicenseReason.NoLicenceFound"/> is one of the
    /// four reasons §14 gives no <c>{reason}</c> hole. The refusal kind is the other way round: §5
    /// spells every one of its reasons, and <see cref="LicenseOutcome.ReasonToken"/> is that
    /// spelling. It is null only for a claim failure that could not name a claim, which is §5 step
    /// 7's <c>bad-claims</c> on its own.
    /// </remarks>
    private static string Status(LicenseOutcome outcome) => outcome.Kind switch
    {
        LicenseOutcomeKind.Licensed => ValidStatus,
        LicenseOutcomeKind.Evaluation =>
            $"{EvaluationStatus} ({Unlicensed(outcome.Reason)} \u2014 {Watermarked})",
        LicenseOutcomeKind.Invalid =>
            $"{InvalidStatus} ({outcome.ReasonToken ?? LicenseReasons.BadClaims})",
        _ => throw new ArgumentOutOfRangeException(
            nameof(outcome),
            outcome.Kind,
            "FS-15 §5 step 9 concludes in three ways and each has a Status: line."),
    };

    /// <summary>Why a run is in evaluation mode, as §10 puts such a thing: in prose.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The clause.</returns>
    /// <remarks>
    /// <see cref="LicenseReason.NoLicenceFound"/>'s clause is §10's own words. The other three
    /// reachable reasons — §5 step 8's two time rules, and a discovered file that failed
    /// verification in any of §5 steps 2–7 — are unstated; each is one clause, and the §14 line
    /// printed under the status carries the detail either way.
    /// </remarks>
    private static string Unlicensed(LicenseReason reason) => reason switch
    {
        LicenseReason.NoLicenceFound => "no licence found",
        LicenseReason.MaintenanceExpired => "maintenance expired",
        LicenseReason.TrialExpired => "trial expired",
        _ => "discovered licence invalid",
    };

    /// <summary>One §14 warning under the status, code first.</summary>
    /// <param name="diagnostic">The warning the outcome carries.</param>
    /// <returns>The line.</returns>
    private static string Explanation(LicenseDiagnostic diagnostic) => Continuation(
        $"{diagnostic.Code}  "
        + LicenseWarnings.Messages.Format(diagnostic.Code, diagnostic.MessageArgs));

    /// <summary>A date as FS-15 writes one — <c>yyyy-mm-dd</c>, invariant.</summary>
    /// <param name="date">The date.</param>
    /// <returns>The ISO calendar date.</returns>
    private static string Iso(DateOnly date) =>
        date.ToString(RendlioBuild.ReleaseDateFormat, CultureInfo.InvariantCulture);
}
