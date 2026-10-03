using System.Text.Json.Serialization;

namespace Rendlio.Tools.SecStatus;

/// <summary>
/// The document <c>security-status.json</c> holds — FS-12 §14.6's machine-readable status, and the
/// only thing the Friday scoreboard is allowed to read. Every field is derived from committed
/// files, so a scoreboard row is reproducible from a commit hash rather than from someone's notes.
/// </summary>
/// <param name="SchemaVersion">Bumped only when a consumer would misread an older document.</param>
/// <param name="GeneratedUtc">The instant passed as <c>--now</c>; the ages below are relative to it.</param>
/// <param name="SecFixtures">FS-12's own feature area against the committed fixture tree.</param>
/// <param name="FuzzCrashes">The FS-12 §14.5 crash ledger, counted and aged.</param>
/// <param name="ReleaseBlocked">
/// FS-12 §14.5 in one boolean: an open fuzz crash blocks the release. This is the field a release
/// checklist reads.
/// </param>
internal sealed record SecurityStatusDocument(
    int SchemaVersion,
    string GeneratedUtc,
    SecFixtureStatus SecFixtures,
    FuzzCrashStatus FuzzCrashes,
    bool ReleaseBlocked);

/// <summary>
/// How much of FS-12's own feature registry area is backed by a committed fixture.
/// </summary>
/// <param name="Features">SEC-area entries in <c>spec/features.yaml</c>.</param>
/// <param name="Covered">Entries naming at least one fixture, all of which exist.</param>
/// <param name="Uncovered">Entries naming no fixture at all.</param>
/// <param name="Missing">
/// Entries naming a fixture directory that is not there. Counted separately from
/// <paramref name="Uncovered"/> because it is a different failure: the registry claims coverage
/// that does not exist, which is worse than claiming none.
/// </param>
/// <param name="Rows">One row per SEC entry, in registry order.</param>
internal sealed record SecFixtureStatus(
    int Features,
    int Covered,
    int Uncovered,
    int Missing,
    IReadOnlyList<SecFixtureRow> Rows);

/// <summary>One SEC feature and the state of its fixtures.</summary>
/// <param name="Id">The <c>F-SEC-*</c> id.</param>
/// <param name="Milestone">Its milestone, so the scoreboard can weigh an M1 gap against an M5 one.</param>
/// <param name="State"><c>covered</c>, <c>missing</c> or <c>uncovered</c>.</param>
/// <param name="Fixtures">The fixture directories it declares, repo-relative to <c>spec/fixtures/</c>.</param>
internal sealed record SecFixtureRow(
    string Id,
    string Milestone,
    string State,
    IReadOnlyList<string> Fixtures);

/// <summary>
/// The FS-12 §14.5 picture: how many crashes are open, how long the oldest has been, and which
/// of the two SLA clocks have run out on any of them.
/// </summary>
/// <param name="Open">Crashes that still reproduce.</param>
/// <param name="Fixed">Crashes closed by a shipped fix.</param>
/// <param name="OldestOpenAgeHours">
/// Hours from the oldest open crash's discovery to <c>--now</c>, rounded down. Null when nothing
/// is open — deliberately null rather than 0, so "no crashes" cannot be read as "one, found this
/// second".
/// </param>
/// <param name="OldestOpenId">Which crash that is.</param>
/// <param name="FilingOverdue">Open crashes past the 24-hour filing deadline with no filing recorded.</param>
/// <param name="AssessmentOverdue">Open crashes past the 48-hour assessment deadline with no assessment recorded.</param>
/// <param name="RegressionInputs">Minimised inputs committed under <c>spec/fuzz-corpus/</c>.</param>
internal sealed record FuzzCrashStatus(
    int Open,
    int Fixed,
    long? OldestOpenAgeHours,
    string? OldestOpenId,
    IReadOnlyList<string> FilingOverdue,
    IReadOnlyList<string> AssessmentOverdue,
    int RegressionInputs);

/// <summary>
/// Source-generated serialization for the two shapes this tool touches. Source generation rather
/// than reflection so the emitted property set is fixed at compile time: a field silently
/// disappearing from the artifact is exactly the kind of drift the scoreboard could not detect.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(SecurityStatusDocument))]
[JsonSerializable(typeof(CrashLedger.LedgerFile))]
internal sealed partial class SecStatusJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static SecStatusJson Context => Default;
}
