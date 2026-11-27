using Rendlio.Report;

namespace Rendlio.Licensing;

/// <summary>
/// The FS-15 warning table: every code the module owns, with the wording FS-15 §14 publishes for
/// it. FS-15 owns W9001–W9099 of the shared ranges FS-00 §8 partitions.
/// </summary>
/// <remarks>
/// <para>Registered exactly once, and complete — all seven rows of §14, including the two this
/// module records but does not itself decide the consequence of (W9001's watermark is FS-15 §9's
/// and its exit code is FS-10 §4's). <see cref="WarningMessageTable.Create"/> throws on a duplicate
/// code and <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a
/// second FS-15 table carrying any of these rows would be a hard failure at composition. The same
/// shape, and the same reason, as <c>Rendlio.Text.TextWarnings</c>.</para>
/// <para><strong>This table joins <c>Rendlio.Engine.EngineWarnings</c> in the same change that
/// adds it.</strong> That is the rule <c>EngineWarnings</c> states and
/// <c>ConversionEngineTests.Every_warning_code_a_module_declares_is_one_the_composed_table_can_spell</c>
/// enforces: a module's own suite builds a <see cref="ReportBuilder"/> over its own table and stays
/// green either way, so a table left out of the composition fails at the first <c>Warn</c> on a run
/// that reached this stage — the one place FS-12 §10.4 does not allow a warning to be lost.</para>
/// <para>Templates are the FS text verbatim. The only mechanical change is the placeholder
/// spelling: §14 writes named holes (<c>{reason}</c>, <c>{source}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order — the <c>Rendlio.NumberFormats</c> precedent. The em dashes are U+2014, as §14 writes
/// them.</para>
/// <para><strong>Severity is not in this table, and §14 fixes it per code.</strong>
/// <see cref="ReportBuilder.Warn"/> takes severity at the decision point, which is right for a code
/// whose gravity depends on what was found; none of these is such a code, so
/// <see cref="Severity"/> answers §14's column once and <see cref="LicenseResolver"/> reads it
/// rather than re-deciding at each of the seven call sites.</para>
/// </remarks>
public static class LicenseWarnings
{
    /// <summary>Discovery found nothing — evaluation watermark mode (§4 item 5, §5 step 1).</summary>
    public const string NoLicenceFound = "W9001";

    /// <summary>
    /// An explicit source failed verification: a hard error, and exit 3 at the CLI (§5 step 9).
    /// </summary>
    public const string ExplicitLicenceInvalid = "W9002";

    /// <summary>
    /// A discovered <c>Rendlio.Sheets.license</c> failed verification; the run continues in
    /// evaluation mode (§5 step 9).
    /// </summary>
    public const string DiscoveredLicenceInvalid = "W9003";

    /// <summary>
    /// Which claim §5 step 7 refused. Accompanies <see cref="ExplicitLicenceInvalid"/> or
    /// <see cref="DiscoveredLicenceInvalid"/> — never on its own.
    /// </summary>
    public const string ClaimsInvalid = "W9004";

    /// <summary>A trial licence past <c>iat</c> + 30 days (§5 step 8b, §8.1).</summary>
    public const string TrialExpired = "W9005";

    /// <summary>
    /// This build was released after the licence's <c>maintenance_until</c> (§5 step 8a, §7).
    /// </summary>
    public const string MaintenanceExpired = "W9006";

    /// <summary>A valid community-tier licence is in use (§8).</summary>
    public const string CommunitySelfCertified = "W9007";

    /// <summary>The FS-15 warning-code table, verbatim (FS-15 §14).</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            NoLicenceFound,
            "No licence found — evaluation watermark applied."),
        new(ExplicitLicenceInvalid, "Licence file invalid ({0}) — source: {1}"),
        new(
            DiscoveredLicenceInvalid,
            "Discovered licence file invalid ({0}) — continuing in evaluation mode"),
        new(ClaimsInvalid, "Licence claims invalid ({0})"),
        new(TrialExpired, "Trial licence expired on {0} — evaluation watermark applied"),
        new(
            MaintenanceExpired,
            "Maintenance expired: build released {0}, maintenance until {1} — evaluation watermark "
            + "applied"),
        new(
            CommunitySelfCertified,
            "Community licence in use — self-certified eligibility applies"),
    ]);

    /// <summary>
    /// The severity FS-15 §14 gives a code.
    /// </summary>
    /// <param name="code">One of this table's codes.</param>
    /// <returns>The severity.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not one of them.</exception>
    /// <remarks>
    /// <para>
    /// W9004 is <see cref="WarningSeverity.Error"/> in both the cases it accompanies, including the
    /// discovered-file one that §5 step 9 says must not hard-fail a pipeline. There is no
    /// contradiction, and the reason is the outcome rather than the verdict: FS-09 §4 has a floor
    /// at <see cref="WarningSeverity.Warn"/>, so an <c>error</c> clears it in both cases and the
    /// ladder answers the same either way — the asymmetry lives where §5 step 9 puts it. The claim
    /// really is invalid in both cases; what differs is whether that stops the run.</para>
    /// <para>
    /// That paragraph read "severity is not what decides a run's status — <c>Resolve</c> counts
    /// warnings and does not weigh them" until RE-1148, which gave <c>Resolve</c> the floor. The
    /// conclusion was right and the premise is now false, which is the worse of the two ways to be
    /// stale: it survives a sweep for the sentence it paraphrases.
    /// </para>
    /// <para>
    /// W9001 is <see cref="WarningSeverity.Warn"/> because §12 turns on its being one: a
    /// watermarked conversion has to exit 1 at best, never 0, "so pipelines notice they are
    /// unlicensed".
    /// </para>
    /// </remarks>
    public static WarningSeverity Severity(string code) => code switch
    {
        NoLicenceFound => WarningSeverity.Warn,
        ExplicitLicenceInvalid => WarningSeverity.Error,
        DiscoveredLicenceInvalid => WarningSeverity.Warn,
        ClaimsInvalid => WarningSeverity.Error,
        TrialExpired => WarningSeverity.Warn,
        MaintenanceExpired => WarningSeverity.Warn,
        CommunitySelfCertified => WarningSeverity.Info,
        _ => throw new ArgumentOutOfRangeException(
            nameof(code),
            code,
            "FS-15 §14 gives a severity to each of W9001–W9007 and to nothing else."),
    };
}
