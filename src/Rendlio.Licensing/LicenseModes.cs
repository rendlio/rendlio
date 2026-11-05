namespace Rendlio.Licensing;

/// <summary>
/// The value FS-15 §12 puts in the report's <c>options.licenseMode</c>:
/// <c>licensed:&lt;tier&gt;</c> or <c>evaluation</c>, and nothing else about the licence ever.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Here rather than beside the echo that writes it, and the test key is why.</strong> The
/// echo is <c>Rendlio.Engine.CanonicalOptions</c>'s, and this type was written there first — but
/// its <c>licensed:&lt;tier&gt;</c> arm needs a <see cref="LicenseOutcomeKind.Licensed"/> outcome to
/// exercise, FS-15 §3 rule 5 fences the <c>test-0000</c> key to <c>Rendlio.Licensing.Tests</c>, and
/// §4 records that no licence has ever been minted — so <em>only</em> that assembly can produce
/// one. Sited in the engine, the paying-customer half of the value was reachable by no test in the
/// repository, which is the finding that moved it. Sited here it costs no project reference and no
/// dependency edge: everything it reads — <see cref="LicenseOutcome"/>,
/// <see cref="LicenseTiers.Token"/> — is in this assembly, and
/// <c>Rendlio.Engine</c> already reads <see cref="LicenseWarnings.Messages"/> across the same seam.
/// </para>
/// <para>
/// <strong>It is still not the outcome's own property, and that part of the reasoning stands.</strong>
/// <see cref="LicenseOutcome.RecordInto"/>'s remarks decline to compose it there, because the shape
/// of the value belongs to whoever writes the <c>options</c> block rather than to the verdict. What
/// this type adds is one spelling of it, in the module whose specification fixes the vocabulary:
/// <see cref="LicenseTiers"/>' own remarks already name "FS-09's
/// <c>licenseMode: "licensed:&lt;tier&gt;"</c> echo (§12)" as one of the places its tokens are
/// rendered.
/// </para>
/// <para>
/// <strong>What is deliberately not derivable from this value.</strong> Two runs on two different
/// licences of one tier produce the same string, and that is the point: FS-15 §11 makes "the compat
/// report never contains the licensee identity" a contractual promise, and §12 closes with "no
/// other licence data appears in the report". The tier is the one licence fact a report carries,
/// because a watermark and an exit code turn on it.
/// </para>
/// </remarks>
public static class LicenseModes
{
    /// <summary>The value of a watermarked run — FS-15 §9's mode (§12).</summary>
    public const string Evaluation = "evaluation";

    /// <summary>What a licensed run's value begins with, before its FS-15 §2 tier token.</summary>
    public const string LicensedPrefix = "licensed:";

    /// <summary>
    /// The <c>licenseMode</c> of a run licensed at a tier.
    /// </summary>
    /// <param name="tier">The <c>tier</c> claim of the licence in force.</param>
    /// <returns><c>licensed:</c> followed by the tier's FS-15 §2 token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tier"/> is not a declared value.</exception>
    /// <remarks>
    /// Separate from <see cref="For"/> so the <em>spelling</em> can be asserted for all six tiers
    /// without minting six licences, while <see cref="For"/> is what maps a verdict onto it. The
    /// token is <see cref="LicenseTiers.Token"/>'s and never re-spelled here: FS-15 §2's row is the
    /// one place those six words are written down, and <c>license info</c>'s <c>Tier:</c> line
    /// renders the same value (§10).
    /// </remarks>
    public static string Licensed(LicenseTier tier) => LicensedPrefix + LicenseTiers.Token(tier);

    /// <summary>
    /// The <c>licenseMode</c> a run under this outcome echoes.
    /// </summary>
    /// <param name="outcome">What FS-15 §5 concluded for the run.</param>
    /// <returns><c>licensed:&lt;tier&gt;</c>, or <see cref="Evaluation"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outcome"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The outcome is <see cref="LicenseOutcomeKind.Invalid"/>, which no run echoes options for.
    /// </exception>
    /// <remarks>
    /// The refusal is the contract rather than a defensive branch. FS-15 §5 step 9 makes an
    /// <c>Invalid</c> result from an explicit source "a hard error: … W9002 error + exit 3 in the
    /// CLI", and §12 adds "no conversion attempted" — so there is no completed run to echo options
    /// for. A third value here, or <see cref="Evaluation"/> quietly reused for it, would be a report
    /// claiming a watermarked run happened when none did. Same argument, and the same shape, as
    /// <see cref="LicenseTiers.Token"/>'s refusal of an undeclared tier.
    /// </remarks>
    public static string For(LicenseOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        return outcome switch
        {
            { Kind: LicenseOutcomeKind.Licensed, Claims: { } claims } => Licensed(claims.Tier),
            { Kind: LicenseOutcomeKind.Evaluation } => Evaluation,
            _ => throw new ArgumentOutOfRangeException(
                nameof(outcome),
                outcome.Kind,
                "FS-15 §12 completes no run under an invalid explicit licence, so there is no "
                + "options echo for one — and licensed outcomes always carry claims."),
        };
    }
}
