using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Licensing;

/// <summary>
/// FS-15 §5, whole: discovery (§4), the signature verdict (steps 2–6), claim validation (step 7),
/// the release-date and trial rules (step 8) and the outcome (step 9), with the §14 warnings each
/// of them owes.
/// </summary>
/// <remarks>
/// <para>
/// <strong>One clock read, in one branch.</strong> §6 states the clock policy and §5 step 8b is the
/// only rule that needs a clock — so <see cref="TimeProvider.GetUtcNow"/> is called from exactly
/// one line of this file, inside the tier test that guards it, and every other input is the licence
/// text, the embedded keys and this build's release stamp. §6 also says why nothing defends that
/// read: rolling the clock back extends a trial, that is an accepted risk, and the alternatives —
/// persisted hidden state, hardware fingerprinting, a network check — each break the promise §11
/// makes. Nothing in this module may grow one.
/// </para>
/// <para>
/// <strong>Why the release date is a parameter of the internal overload.</strong> A build stamped
/// <c>1970-01-01</c> (§7 item 4, every development build) covers every licence ever issued, so the
/// step 8a branch is unreachable through the public entry point on the machine that writes it.
/// Passing the date in is how the rule is tested at all, and it mirrors
/// <c>LicenseSignatureVerifier</c>'s key-table overload: the production values are read once, in
/// one place, and the test hands its own.
/// </para>
/// <para>
/// <strong>The explicit/discovered asymmetry is applied once.</strong> Every refusal — a source
/// that could not be read, any of steps 2–6, and step 7 — lands in
/// <see cref="Refused"/>, which is the single place §5 step 9's rule lives: explicit sources get
/// <c>Invalid</c> and W9002, discovered files get <c>Evaluation</c> and W9003, and W9004 rides
/// beside either when a claim can be named.
/// </para>
/// </remarks>
public static class LicenseResolver
{
    /// <summary>
    /// Runs FS-15 §5 against this build, this process and the production key table.
    /// </summary>
    /// <param name="probe">The §4 inputs — <see cref="LicenseProbe.FromProcess"/> for the usual ones.</param>
    /// <returns>The outcome, with the §14 warnings the run owes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="probe"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// This build carries no usable FS-15 §7 release stamp, or the <c>kid</c> a licence names
    /// resolves to an embedded key that cannot be imported. Both are build defects rather than
    /// facts about the licence — see <see cref="RendlioBuild.ReleaseDate"/>.
    /// </exception>
    public static LicenseOutcome Resolve(LicenseProbe probe) =>
        Resolve(probe, ReleaseDate(), TimeProvider.System, TrustedKeys.All);

    /// <summary>
    /// Runs FS-15 §5 against a supplied build date, clock and key table.
    /// </summary>
    /// <param name="probe">The §4 inputs.</param>
    /// <param name="releaseDate">This build's §7 release stamp.</param>
    /// <param name="clock">The UTC source §5 step 8b reads, and nothing else does.</param>
    /// <param name="trustedKeys">The keys to trust — §3 rule 5's test hook.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static LicenseOutcome Resolve(
        LicenseProbe probe,
        DateOnly releaseDate,
        TimeProvider clock,
        IReadOnlyList<EmbeddedKey> trustedKeys)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(trustedKeys);

        // Step 1.
        LicenseCandidate candidate = LicenseDiscovery.Resolve(probe);
        if (candidate.Source.Kind == LicenseSourceKind.None)
        {
            return LicenseOutcome.Evaluation(
                LicenseReason.NoLicenceFound,
                claim: null,
                claims: null,
                candidate.Source,
                [Warning(LicenseWarnings.NoLicenceFound)]);
        }

        if (candidate.Text is not { } text)
        {
            // §17 OPEN-9's fallback: a source that was named and could not be read is a licence
            // this engine could not verify, which is step 9's Invalid — not step 1's "none".
            return Refused(LicenseReason.Unreadable, claim: null, candidate.Source);
        }

        // Steps 2–6.
        LicenseSignatureResult signature = LicenseSignatureVerifier.Verify(text, trustedKeys);
        if (!signature.IsSignatureValid)
        {
            return Refused(LicenseReasons.Of(signature.Verdict), claim: null, candidate.Source);
        }

        // Step 7. PayloadSegment is non-null exactly when the signature verified.
        if (!LicenseClaimsReader.TryRead(signature.PayloadSegment!, out LicenseClaims? claims, out string? claim))
        {
            return Refused(LicenseReason.BadClaims, claim, candidate.Source);
        }

        // Step 8a. Strictly before 8b, because §5 numbers them and step 9 speaks of "the warning
        // from step 8" in the singular: a licence that is both out of maintenance and out of trial
        // is one evaluation run with one explanation, and 8a's is the one the reader needs — a
        // renewed maintenance window covers this build again, whereas an expired trial never will.
        if (releaseDate > claims.MaintenanceUntil)
        {
            return LicenseOutcome.Evaluation(
                LicenseReason.MaintenanceExpired,
                claim: null,
                claims,
                candidate.Source,
                [
                    Warning(
                        LicenseWarnings.MaintenanceExpired,
                        Iso(releaseDate),
                        Iso(claims.MaintenanceUntil)),
                ]);
        }

        // Step 8b — the one clock read §6 permits, in the one branch that needs it.
        if (claims.Tier == LicenseTier.Trial && clock.GetUtcNow() > claims.TrialExpiresAtUtc)
        {
            return LicenseOutcome.Evaluation(
                LicenseReason.TrialExpired,
                claim: null,
                claims,
                candidate.Source,
                [Warning(LicenseWarnings.TrialExpired, Iso(DateOnly.FromDateTime(claims.TrialExpiresAtUtc.UtcDateTime)))]);
        }

        // Step 9's Licensed. W9007 for community and nothing at all for every other tier: §5 step 9
        // says so, and §12 makes the difference visible — a licensed run is the only one that can
        // exit 0, so a warning recorded here would cost every paying customer their clean exit.
        return LicenseOutcome.Licensed(
            claims,
            candidate.Source,
            claims.Tier == LicenseTier.Community
                ? [Warning(LicenseWarnings.CommunitySelfCertified)]
                : []);
    }

    /// <summary>
    /// FS-15 §5 step 9's asymmetry: what a refusal means depends on who named the source.
    /// </summary>
    /// <param name="reason">Why verification refused.</param>
    /// <param name="claim">The claim that refused, when step 7 could name one.</param>
    /// <param name="source">Where the candidate came from.</param>
    /// <returns>
    /// <c>Invalid</c> with W9002 for an explicit source (§4 items 1–2), <c>Evaluation</c> with
    /// W9003 for a discovered file (items 3–4). W9004 accompanies either when a claim is named.
    /// </returns>
    /// <remarks>
    /// The reason is identical on both sides — the file is exactly as broken either way — and only
    /// the consequence differs. §5 step 9 gives the argument: a licence the caller pointed at that
    /// does not verify is a bad input and stops the run, while "a stray broken file must not
    /// hard-fail CI pipelines".
    /// </remarks>
    private static LicenseOutcome Refused(LicenseReason reason, string? claim, LicenseSource source)
    {
        string token = LicenseReasons.Token(reason, claim);

        var diagnostics = new List<LicenseDiagnostic>(2)
        {
            source.IsExplicit
                ? Warning(LicenseWarnings.ExplicitLicenceInvalid, token, source.Description)
                : Warning(LicenseWarnings.DiscoveredLicenceInvalid, token),
        };

        // §14: W9004 is the "claim validation failure detail (accompanies W9002/W9003)", so it
        // rides beside whichever of the two fired — and only when step 7 got far enough to name a
        // claim. A payload that was not a JSON object at all has no {claim} to render.
        if (claim is not null)
        {
            diagnostics.Add(Warning(LicenseWarnings.ClaimsInvalid, claim));
        }

        return source.IsExplicit
            ? LicenseOutcome.Invalid(reason, claim, source, diagnostics)
            : LicenseOutcome.Evaluation(reason, claim, claims: null, source, diagnostics);
    }

    /// <summary>One FS-15 §14 warning, with the severity that table gives its code.</summary>
    /// <param name="code">The §14 code.</param>
    /// <param name="messageArgs">The template's arguments, in §14's order.</param>
    /// <returns>The diagnostic.</returns>
    private static LicenseDiagnostic Warning(string code, params object?[] messageArgs) =>
        new(code, LicenseWarnings.Severity(code), messageArgs);

    /// <summary>
    /// A date as FS-15 writes one — <c>yyyy-mm-dd</c>, invariant.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The ISO calendar date.</returns>
    /// <remarks>
    /// §14's W9005 and W9006 interpolate dates and do not say how to spell them; every date in
    /// FS-15 — <c>maintenance_until</c> (§2), the release stamp (§7), <c>license info</c>'s
    /// <c>Issued:</c> and <c>Maintenance until:</c> lines (§10) — is this format, so a warning that
    /// spelled one differently would be the only place in the module that did. Invariant for the
    /// reason <see cref="WarningMessageTable.Format"/> is: a warning must not read differently on a
    /// German host.
    /// </remarks>
    private static string Iso(DateOnly date) =>
        date.ToString(RendlioBuild.ReleaseDateFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// This build's FS-15 §7 release stamp, parsed.
    /// </summary>
    /// <returns>The release date.</returns>
    /// <exception cref="InvalidOperationException">
    /// The stamp is absent or unparseable — a build defect, raised rather than defaulted, for the
    /// reason <see cref="RendlioBuild.ReleaseDate"/> gives: <c>1970-01-01</c> validates every
    /// licence ever issued, so a release build that quietly assumed it would hand out perpetual
    /// maintenance for free.
    /// </exception>
    private static DateOnly ReleaseDate()
    {
        string stamped = RendlioBuild.ReleaseDate;

        return DateOnly.TryParseExact(
            stamped,
            RendlioBuild.ReleaseDateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly releaseDate)
            ? releaseDate
            : throw new InvalidOperationException(
                $"This build's FS-15 §7 release stamp is '{stamped}', which is not "
                + $"'{RendlioBuild.ReleaseDateFormat}'. The release-date rule compares it against "
                + "every licence's maintenance_until, so an unparseable stamp is a build defect "
                + "rather than a value to work around.");
    }
}
