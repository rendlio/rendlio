using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness.Cli;

/// <summary>One candidate's row of an intake summary — FS-13 §1.5.</summary>
/// <param name="Candidate">
/// The candidate, named relative to whatever root was read: <c>&lt;tier&gt;/&lt;id&gt;</c> in corpus
/// mode, a forward-slashed relative path in staging mode.
/// </param>
/// <param name="Id">The corpus id, in corpus mode. Null in staging mode: ids are allocated by the operator.</param>
/// <param name="Verdict"><c>admit</c>, <c>refuse</c> or <c>reject</c>.</param>
/// <param name="Step">Which numbered step of §1.5 concluded it, or <c>admitted</c>.</param>
/// <param name="Detail">One clause saying why.</param>
/// <param name="Code">The engine warning code a guarded parse raised, where there was one.</param>
/// <param name="Recommendation">
/// The FS-12-front recommendation a limit-tripping candidate carries. Null otherwise.
/// </param>
/// <param name="Sha256">The candidate's bytes, hashed — what a sidecar records and step 3 protects.</param>
/// <param name="SizeClass">The §1.4 band measured from the file's length.</param>
/// <param name="Locale">BCP-47, from the sidecar or from the staging notes.</param>
/// <param name="Tier">
/// <c>public-candidate</c> or <c>confidential-hold</c> in staging mode; null in corpus mode, where
/// the tier is the directory the entry is already in.
/// </param>
internal sealed record IntakeRow(
    string Candidate,
    string? Id,
    string Verdict,
    string Step,
    string Detail,
    string? Code,
    string? Recommendation,
    string? Sha256,
    string? SizeClass,
    string? Locale,
    string? Tier);

/// <summary>The machine-readable intake summary FS-13 §1.5 produces.</summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="Mode"><c>corpus</c> or <c>staging</c> — which input shape was screened.</param>
/// <param name="Root">The root that was read, named the way a diagnostic names it.</param>
/// <param name="Candidates">How many candidates were examined.</param>
/// <param name="Admitted">How many came through every step.</param>
/// <param name="Refused">How many were refused for want of evidence or triage (step 1).</param>
/// <param name="Rejected">How many the guarded parse refused (step 2), or whose bytes moved (step 3).</param>
/// <param name="SidecarsValidate">
/// Step 4's verdict in corpus mode: whether <c>harness validate</c>'s rules hold over the tree. Null
/// in staging mode, where there are no sidecars to validate yet.
/// </param>
/// <param name="Rows">One row per candidate, in the order they were examined.</param>
/// <param name="OracleQueue">
/// Step 5: admitted ids with no oracle baseline under the pinned build, in ordinal order. This list
/// is the oracle backlog the scoreboard reads.
/// </param>
/// <param name="SetAside">
/// Staging-tree files that are not candidate workbooks and were therefore never screened — above
/// all the hand-exported <c>*.reference.pdf</c> companions, which are human context and can never be
/// stored or scored as oracle baselines: FS-13 §2.2 and §2.3 pin a baseline to a rig build and an
/// <c>oracle.json</c> sidecar, and scoring against anything else is HRN003. Empty in corpus mode.
/// </param>
internal sealed record IntakeReport(
    int SchemaVersion,
    string Mode,
    string Root,
    int Candidates,
    int Admitted,
    int Refused,
    int Rejected,
    bool? SidecarsValidate,
    IReadOnlyList<IntakeRow> Rows,
    IReadOnlyList<string> OracleQueue,
    IReadOnlyList<string> SetAside);

/// <summary>One feature's row of the coverage gap report — FS-13 §1.7.</summary>
/// <param name="FeatureId">The registry id.</param>
/// <param name="PublicFiles">Public-tier files tagging it. The count the M1 rule judges.</param>
/// <param name="ConfidentialFiles">Confidential-tier files tagging it, counted through the redacted index.</param>
/// <param name="Satisfied">Whether the public tier alone reaches the §1.7 minimum.</param>
internal sealed record CoverageReportRow(
    string FeatureId,
    int PublicFiles,
    int ConfidentialFiles,
    bool Satisfied);

/// <summary>The machine-readable gap report FS-13 §1.7 produces.</summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="Milestone">The §1.7 row applied. <c>M1</c>.</param>
/// <param name="MinimumFiles">Files a feature must be tagged in for that row.</param>
/// <param name="Features">Features at that milestone.</param>
/// <param name="Satisfied">How many the public tier covers.</param>
/// <param name="Gaps">How many it does not — the HRN007 count.</param>
/// <param name="PublicFiles">Public-tier corpus files counted.</param>
/// <param name="ConfidentialFiles">Confidential-tier files counted through the index.</param>
/// <param name="Rows">Every feature at that milestone, ordinal by id.</param>
/// <param name="UnknownTags">
/// Tags no registry entry declares, ordinal and deduplicated — the HRN006 set. Feature ids only: the
/// corpus id that carried the tag is deliberately absent, so that a confidential file's tag can be
/// reported without the file being named (§1.6).
/// </param>
internal sealed record CoverageReport(
    int SchemaVersion,
    string Milestone,
    int MinimumFiles,
    int Features,
    int Satisfied,
    int Gaps,
    int PublicFiles,
    int ConfidentialFiles,
    IReadOnlyList<CoverageReportRow> Rows,
    IReadOnlyList<string> UnknownTags);

/// <summary>
/// Source-generated serialization for the two artefacts this tool writes.
/// </summary>
/// <remarks>
/// Source generation rather than reflection, the reason <c>tools/sec-status</c> gives for the same
/// choice: the emitted property set is fixed at compile time, so a field quietly disappearing from
/// an artefact its consumers read is a compile-time change rather than a silent one.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(IntakeReport))]
[JsonSerializable(typeof(CoverageReport))]
internal sealed partial class HarnessReportJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static HarnessReportJson Context => Default;
}

/// <summary>
/// Renders and writes the machine-readable reports of FS-13 §1.5 and §1.7.
/// </summary>
/// <remarks>
/// <para><strong>Every write passes the isolation guard.</strong> A report is the artefact §1.6
/// names — the thing CI uploads and the scoreboard reads — so the whole document is checked for a
/// confidential id or path before a byte reaches the disk, and the run aborts under HRN008 rather
/// than writing a file that would then have to be un-uploaded.</para>
/// <para><strong>LF, no BOM, one trailing newline.</strong> <c>System.Text.Json</c>'s indented writer
/// takes its line ending from the platform, and an artefact whose bytes differ between this box and
/// a Linux runner is one nobody can diff — the same normalisation <c>tools/sec-status</c> applies
/// for the same reason.</para>
/// <para><strong>No timestamp.</strong> Every other status artefact in this repo carries a generated
/// time; these two deliberately do not. This project contains no clock (see the csproj), and two
/// runs over one corpus have to produce identical bytes — which is what lets a reviewer diff
/// yesterday's gap report against today's and see only what the corpus did.</para>
/// </remarks>
internal static class HarnessReports
{
    /// <summary>The schema version both documents carry.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>Renders an intake summary.</summary>
    /// <param name="report">The summary.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    internal static string Render(IntakeReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Normalise(JsonSerializer.Serialize(report, HarnessReportJson.Context.IntakeReport));
    }

    /// <summary>Renders a coverage gap report.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    internal static string Render(CoverageReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Normalise(JsonSerializer.Serialize(report, HarnessReportJson.Context.CoverageReport));
    }

    /// <summary>Writes a rendered report, having checked it may leave this process.</summary>
    /// <param name="path">Where to write it, as the command line gave it.</param>
    /// <param name="json">The rendered document.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ConfidentialIsolationException">The document carries a confidential reference.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    internal static void Write(string path, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);

        ConfidentialIsolation.Assert(json, "the report at '" + path.Replace('\\', '/') + "'");

        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json));
    }

    private static string Normalise(string json) =>
        json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
}
