using System.Diagnostics.CodeAnalysis;
using Rendlio.Licensing;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// Why a run cannot proceed under the licence it was given: what is wrong, and the remedy FS-10 §4
/// asks for beside it.
/// </summary>
/// <param name="Reasons">
/// One line per thing wrong, in the order FS-15 §5 reached them — the §14 messages of the
/// outcome's own warnings, so the CLI and a report cannot describe one refusal two ways.
/// </param>
/// <param name="Remedy">What to do about it.</param>
internal sealed record LicenseRefusal(IReadOnlyList<string> Reasons, string Remedy);

/// <summary>
/// FS-10 §5's licence resolution at the command line: <c>--license &lt;path&gt; | community</c> in
/// front of FS-15 §4's discovery order, and FS-15 §5 step 9's asymmetry applied to what comes back.
/// </summary>
/// <remarks>
/// <para>
/// <strong>One gate, three callers.</strong> <c>convert</c> needs the outcome to set the FS-10 §7.1
/// <c>licenseMode</c> echo and to decide whether to run at all; <c>license info</c> and
/// <c>license validate</c> need it to print FS-15 §10's block. All three read the same flag through
/// the same order, so it is resolved once here rather than three times.
/// </para>
/// <para>
/// <strong>The engine decides; this file only says who asked.</strong> FS-15 §5 is
/// <see cref="LicenseResolver"/>'s whole, including the explicit-versus-discovered asymmetry of
/// step 9 — an <c>Invalid</c> outcome is already the "hard error" side of it, and nothing here
/// re-derives that from the flag. What this adds is the two things §4 leaves to the host: which
/// path §4 item 1 names, and FS-10 §5's <c>community</c> token, which is not a path at all.
/// </para>
/// <para>
/// <strong>No trust input, ever.</strong> The key table is <see cref="TrustedKeys"/>' and is not
/// reachable from here: FS-15 §11 admits "no network, no configuration file, no environment
/// override", and a CLI flag would be the fourth thing on that list. That is also why this file
/// carries no test hook — FS-15 §3 rule 5 keeps the test key visible to
/// <c>Rendlio.Licensing.Tests</c> alone, so the outcomes assertable here are the ones the shipped
/// table produces, and every <c>Licensed</c> variant of §10's block is pinned next to that key
/// instead.
/// </para>
/// </remarks>
internal static class LicenseGate
{
    /// <summary>
    /// FS-10 §5's non-path value of <c>--license</c>: an assertion that this run is on the free
    /// tier.
    /// </summary>
    internal const string CommunityToken = "community";

    /// <summary>
    /// FS-10 §2's <c>--license</c> row admits "path | community", and the empty string is neither.
    /// </summary>
    /// <param name="license">The value as typed, or <see langword="null"/> when the flag was absent.</param>
    /// <returns>The refusal, or <see langword="null"/> when §2 admits the value.</returns>
    /// <remarks>
    /// Applying §2's own cell rather than ruling on anything: every other value-bearing row is
    /// refused by <see cref="ConvertOptionsReader"/> when it carries something the table does not
    /// admit, and this row had no such check. Without it <c>--license ""</c> falls through
    /// <see cref="LicenseProbe"/>'s <c>{ Length: &gt; 0 }</c> test to FS-15 §4 items 2–4 and the flag
    /// is <em>silently ignored</em> — which is the one outcome FS-15 §17 OPEN-9 argues against for a
    /// source the user named, and which no reading of §5 asks for. Refusing costs nothing: a shell
    /// that meant "no licence" omits the flag.
    /// </remarks>
    internal static UsageError? Inadmissible(string? license) => license is { Length: 0 }
        ? new UsageError(
            $"'{LicenseProbe.CommandLineOption}' was given an empty value; FS-10 §2 admits a "
            + $"licence file path or '{CommunityToken}'. Omit the option to let discovery run",
            CliGrammar.Convert)
        : null;

    /// <summary>
    /// Runs FS-10 §5 for one run that <em>produces a report</em>, and decides whether it may
    /// proceed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The entry for <c>convert</c> and <c>diagnose</c>, and for neither of the two verbs: it turns
    /// an <c>Invalid</c> outcome into a refusal, which FS-15 §10 forbids <c>license info</c> from
    /// doing at all ("exit 0 always") and which <c>license validate</c> reports as its own verdict
    /// rather than as a stopped run. Those two call <see cref="Resolve"/> and read the outcome
    /// themselves.
    /// </para>
    /// <para>
    /// <strong>Refusing is FS-15 §5 step 9's own rule, not an extension of §12's.</strong> Step 9
    /// says an <c>Invalid</c> from an explicit source is "a hard error: <c>LicenseException</c> in
    /// the API, W9002 error + <b>exit 3 in the CLI</b>" — unqualified by command. §12's "no
    /// conversion attempted" is the rider that says what a <c>convert</c> in particular does not do.
    /// So a <c>diagnose</c> whose <c>RENDLIO_LICENSE</c> names a broken licence is exit 3 too, and
    /// the one command with a stated exception is the one §10 gives it.
    /// </para>
    /// </remarks>
    /// <param name="host">The run's FS-15 §4 discovery inputs.</param>
    /// <param name="license">
    /// The value of <c>--license</c>, or <see langword="null"/> when the flag was not passed.
    /// </param>
    /// <param name="outcome">
    /// What FS-15 §5 concluded, when the run may proceed under it. Populated for
    /// <see cref="LicenseOutcomeKind.Licensed"/> and <see cref="LicenseOutcomeKind.Evaluation"/>.
    /// </param>
    /// <param name="remedy">
    /// The FS-10 §4 remedy line for this command — <see cref="Remedy.ForConvert"/> or
    /// <see cref="Remedy.ForDiagnose"/>. A parameter because the alternative to a broken licence
    /// differs by command and the diagnosis does not: <c>convert</c> can drop <c>--license</c> and
    /// watermark, <c>diagnose</c> has no such flag (FS-10 §3) and unsets a variable instead.
    /// </param>
    /// <param name="refusal">Why the run may not proceed, otherwise.</param>
    /// <returns>Whether the run may proceed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> or <paramref name="remedy"/> is null.</exception>
    internal static bool TryResolve(
        CliHost host,
        string? license,
        Func<LicenseReason, string> remedy,
        [NotNullWhen(true)] out LicenseOutcome? outcome,
        [NotNullWhen(false)] out LicenseRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(remedy);

        if (string.Equals(license, CommunityToken, StringComparison.Ordinal))
        {
            return TryAssertCommunity(host, out outcome, out refusal);
        }

        outcome = Resolve(host, license);

        if (outcome.Kind != LicenseOutcomeKind.Invalid)
        {
            refusal = null;
            return true;
        }

        // FS-15 §5 step 9: an Invalid outcome can only have come from an explicit source, and it is
        // a hard error — W9002 plus exit 3 in the CLI. The reason is §14's own wording rather than a
        // sentence composed here; the remedy is the caller's, because FS-10 §4 asks a refusal for
        // one and §14's templates state only what happened.
        refusal = new LicenseRefusal(Messages(outcome), remedy(outcome.Reason));
        outcome = null;
        return false;
    }

    /// <summary>
    /// Writes a refusal and returns FS-10 §4's exit 3.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="refusal">What was wrong.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// No usage block: nothing the user typed was malformed — <c>--license</c> took a value the
    /// grammar admits and the file behind it did not verify — so the twenty option rows hold no
    /// remedy. The same reading, and the same shape, as <c>ConvertCommand</c>'s own refusals.
    /// </remarks>
    internal static int Refuse(TextWriter diagnostics, LicenseRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(refusal);

        foreach (string reason in refusal.Reasons)
        {
            diagnostics.WriteLine($"{CliGrammar.Binary}: {reason}");
        }

        diagnostics.WriteLine("  " + refusal.Remedy);

        // FS-09 §4's ladder, never a literal 3 typed here — the same rule CliDiagnostics states.
        return ReportStatus.InvalidInput.ToExitCode();
    }

    /// <summary>
    /// Runs FS-15 §4 and §5 with the path FS-10 §5 puts at the head of the order.
    /// </summary>
    /// <param name="host">The run's discovery inputs.</param>
    /// <param name="explicitPath">§4 item 1's path, or null.</param>
    /// <returns>The outcome.</returns>
    internal static LicenseOutcome Resolve(CliHost host, string? explicitPath) =>
        LicenseResolver.Resolve(host.License with { ExplicitPath = explicitPath });

    /// <summary>
    /// FS-10 §5's <c>--license community</c>: "asserts the Community tier when a community licence
    /// file is present; bare <c>community</c> without a minted file is invalid (exit 3)".
    /// </summary>
    /// <param name="host">The run's discovery inputs.</param>
    /// <param name="outcome">The community licence in force, when there is one.</param>
    /// <param name="refusal">Why the assertion failed, otherwise.</param>
    /// <returns>Whether a community licence is in force.</returns>
    /// <remarks>
    /// <para>
    /// <strong>FS-10 OPEN-12's documented fallback.</strong> §5 says the token asserts the tier and
    /// that a missing file is exit 3, and says nothing about where the file is looked for, whether
    /// a <em>present</em> licence of another tier satisfies the assertion, or whether the refusal
    /// keeps §5 step 9's discovered-file leniency. Implemented: the token names no path, so
    /// discovery runs FS-15 §4 items 2–4 and the assertion holds only when that reaches
    /// <see cref="LicenseOutcomeKind.Licensed"/> at <see cref="LicenseTier.Community"/>. Everything
    /// else is exit 3 — including a broken discovered file, which without the token would degrade
    /// to evaluation mode: the user asserted a tier and the assertion is false either way, and
    /// silently watermarking a run that was told it is licensed is the one answer §5's asymmetry
    /// does not argue for.
    /// </para>
    /// <para>
    /// §8.2's embedded generic community resource is M4 (<c>F-LIC-community-embedded</c>) and is
    /// not consulted: there is nothing to consult. When it lands it joins the order this method
    /// reads and this method does not change.
    /// </para>
    /// </remarks>
    private static bool TryAssertCommunity(
        CliHost host,
        [NotNullWhen(true)] out LicenseOutcome? outcome,
        [NotNullWhen(false)] out LicenseRefusal? refusal)
    {
        LicenseOutcome resolved = Resolve(host, explicitPath: null);

        if (resolved is { Kind: LicenseOutcomeKind.Licensed, Claims.Tier: LicenseTier.Community })
        {
            outcome = resolved;
            refusal = null;
            return true;
        }

        // Deliberately not the outcome's own §14 messages, which the two other refusals above do
        // print. W9001 and W9003 both close by stating that the run continues in evaluation mode
        // with a watermark, and under this token it does not: the assertion failed and nothing is
        // converted. So the reason is stated once, here, and the §5 token — which is a fact about
        // the file and not about what happens next — carries the detail.
        string assertion = $"'{LicenseProbe.CommandLineOption} {CommunityToken}' asserts the "
            + $"{LicenseTiers.Community} tier";

        string what = resolved switch
        {
            { Kind: LicenseOutcomeKind.Licensed, Claims: { } claims } =>
                $"{assertion} and the licence in force is {LicenseTiers.Token(claims.Tier)} "
                + $"({resolved.Source.Description})",
            { Reason: LicenseReason.NoLicenceFound } =>
                $"{assertion} and no {LicenseProbe.FileName} was found",
            { ReasonToken: { } token } =>
                $"{assertion} and the licence at {resolved.Source.Description} did not verify "
                + $"({token})",
            _ => $"{assertion} and the licence at {resolved.Source.Description} does not grant it",
        };

        outcome = null;
        refusal = new LicenseRefusal([what], Remedy.Community);
        return false;
    }

    /// <summary>
    /// An outcome's FS-15 §14 warnings as lines, code last — the shape <c>ConvertCommand</c>
    /// prints a report entry in.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>One line per warning, in the order §5 reached them.</returns>
    private static IReadOnlyList<string> Messages(LicenseOutcome outcome) =>
    [
        .. outcome.Diagnostics.Select(static diagnostic =>
            $"{LicenseWarnings.Messages.Format(diagnostic.Code, diagnostic.MessageArgs)} "
            + $"[{diagnostic.Code}]"),
    ];

    /// <summary>
    /// The remedy line FS-10 §4's exit-3 row requires. ASCII only, for the reason
    /// <see cref="CliOption.Help"/> gives.
    /// </summary>
    /// <remarks>
    /// Two remedies and not one, because <see cref="LicenseReason.Unreadable"/> is a different
    /// problem from every other refusal: FS-15 §17 OPEN-9's fallback makes a named source that
    /// cannot be read a refusal, and the answer to it is a path the user can fix — while every
    /// refusal from §5 steps 2–7 is a fact about a file that <em>was</em> read, which no amount of
    /// re-typing changes. A single line would have to be wrong for one of them.
    /// </remarks>
    internal static class Remedy
    {
        /// <summary>The instruction for a licence file that could not be opened at all.</summary>
        internal const string Unreadable =
            "Check the path, and that the file exists and is readable, then run the command again.";

        /// <summary>The instruction for a file that was read and is not a licence this build accepts.</summary>
        /// <remarks>
        /// Support rather than an edit: every FS-15 §5 refusal is a property of the signed bytes,
        /// and §3 rule 4's compromise path — a burned kid dropped from the table — is exactly the
        /// case where a licence that used to work stops, and is fixed by a free reissue.
        /// </remarks>
        internal const string Reissue =
            "This file is not a licence this build accepts. Ask for a reissue at rendlio.com with "
            + "the reason above.";

        /// <summary>FS-10 §5's bare <c>community</c> with no minted community licence.</summary>
        internal const string Community =
            "No community licence is installed. Put the community licence file in place and save "
            + "it as " + LicenseProbe.FileName + ". No document was written.";

        /// <summary>
        /// The remedy for a <c>convert</c> refused by its licence: the two above, plus the
        /// alternative that only a conversion has.
        /// </summary>
        /// <param name="reason">Why FS-15 §5 refused.</param>
        /// <returns>The line.</returns>
        /// <remarks>
        /// The alternative is named rather than only the problem: FS-15 §8's last row makes an
        /// unlicensed run a full-fidelity watermarked one, so dropping the flag really does convert
        /// the workbook, and a refusal that did not say so would read as "this workbook cannot be
        /// converted".
        /// </remarks>
        internal static string ForConvert(LicenseReason reason) =>
            (reason == LicenseReason.Unreadable ? Unreadable : Reissue)
            + $" Or drop {LicenseProbe.CommandLineOption} to convert in evaluation mode with a "
            + "watermark. No document was written.";

        /// <summary>The remedy for a <c>license validate</c> that refused.</summary>
        /// <param name="reason">Why FS-15 §5 refused.</param>
        /// <returns>The line.</returns>
        /// <remarks>
        /// No "drop the flag" half: the file is the whole subject of the command, so there is no
        /// run to convert without it.
        /// </remarks>
        internal static string ForValidate(LicenseReason reason) =>
            reason == LicenseReason.Unreadable ? Unreadable : Reissue;

        /// <summary>
        /// The remedy for a <c>diagnose</c> refused by its licence.
        /// </summary>
        /// <param name="reason">Why FS-15 §5 refused.</param>
        /// <returns>The line.</returns>
        /// <remarks>
        /// FS-10 §3 gives <c>diagnose</c> no <c>--license</c> row, so the only explicit source it
        /// can have is FS-15 §4 item 2's variable — which is what the alternative names. It is a
        /// real one: unset it and the run reaches §4 item 5, which is a stated outcome and not a
        /// failure.
        /// </remarks>
        internal static string ForDiagnose(LicenseReason reason) =>
            (reason == LicenseReason.Unreadable ? Unreadable : Reissue)
            + $" Or unset {LicenseProbe.EnvironmentVariable} to diagnose without a licence.";
    }
}
