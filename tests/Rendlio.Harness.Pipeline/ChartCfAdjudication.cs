namespace Rendlio.Harness.Pipeline;

/// <summary>
/// One chart- or CF-attributed candidate awaiting the two-reviewer adjudication of FS-13 OPEN-4.
/// </summary>
/// <param name="Page">The 1-based page, or null for a finding about the whole file.</param>
/// <param name="Code">
/// The RUBRIC code the region metrics flagged: <c>M-CHART-STRUCT</c> or <c>M-CF-VISUAL</c> for a
/// structural candidate, or whichever code was recorded over a region that meets a chart frame or a
/// CF range.
/// </param>
/// <param name="Attribution"><c>chart</c>, <c>cf</c>, or <c>chart+cf</c>.</param>
/// <param name="Region">The rectangle the metric was measured over, in points, or null.</param>
/// <param name="Detail">What was measured — the finding's own detail, verbatim.</param>
/// <param name="ReviewerOne">The first reviewer, once one has adjudicated. Always null when written.</param>
/// <param name="ReviewerTwo">The second reviewer. Always null when written.</param>
/// <param name="Adjudication">
/// The reviewers' verdict: <c>confirmed</c> or <c>rejected</c>. Always null when written.
/// </param>
/// <param name="AdjudicatedOn">The date the two agreed. Always null when written.</param>
/// <remarks>
/// The four trailing fields are the protocol, and they are written empty on purpose. The harness
/// measures; a human decides whether a flagged region really is a missing series or an absent data
/// bar, records their name, and a second reviewer does the same. A field the harness filled in would
/// be the automation FS-13 OPEN-4 has not decided on, wearing a reviewer's name.
/// </remarks>
internal sealed record AdjudicationCandidate(
    int? Page,
    string Code,
    string Attribution,
    RectPt? Region,
    string Detail,
    string? ReviewerOne,
    string? ReviewerTwo,
    string? Adjudication,
    string? AdjudicatedOn);

/// <summary>
/// The review report FS-13 OPEN-4's documented fallback produces for one file.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="CorpusId">The file, by its FS-13 §1.3 id.</param>
/// <param name="Protocol">The protocol the empty fields are waiting on, named in one line.</param>
/// <param name="OpenRow">The FS-13 Open-decisions row this document exists under.</param>
/// <param name="Candidates">One row per attributed finding, in the order they were recorded.</param>
internal sealed record AdjudicationReport(
    int SchemaVersion,
    string CorpusId,
    string Protocol,
    string OpenRow,
    IReadOnlyList<AdjudicationCandidate> Candidates);

/// <summary>
/// FS-13 OPEN-4's documented fallback: chart and CF structural adjudication is a two-reviewer
/// protocol, and this is the shape the candidates reach the reviewers in.
/// </summary>
/// <remarks>
/// <para><strong>What the open row asks and what this answers.</strong> OPEN-4 asks how far chart
/// and CF structural adjudication can be automated on non-fixture corpus files. Its discovery task
/// is a prototype — series-mark counting and axis-label parsing over 20 chart corpus files,
/// automated if its precision against two-reviewer adjudication reaches 0.9 — and until that has
/// been run the answer is the protocol, not a heuristic. FS-13 §3.1 says the same thing from the
/// other side: "for corpus files, <c>M-CHART-STRUCT</c> and <c>M-CF-VISUAL</c> candidates flagged by
/// region metrics are adjudicated by two reviewers".</para>
/// <para><strong>Fixtures do not produce one, by the same sentence.</strong> §3.1's other half is
/// "For fixtures, expected chart structure … is recorded in the fixture README and asserted
/// mechanically" — a committed expectation is the adjudication, already made, by whoever reviewed
/// the fixture. So a run over <c>spec/fixtures/HARNESS/</c> writes no review report, and
/// <see cref="ScoringAuthority.FixtureOnly"/> is what tells the two apart.</para>
/// <para><strong>Nothing here changes a verdict.</strong> A flagged candidate is a finding in
/// <c>score.json</c> with the severity RUBRIC gives its code, before any reviewer sees it, and this
/// report is a second view of the same findings rather than a gate in front of them. That is the
/// conservative direction: a candidate the reviewers reject was counted and can be waived (FS-13
/// §4.2), while a candidate held back until two people looked at it would be a file scoring better
/// than its measurements for as long as nobody did.</para>
/// </remarks>
internal static class ChartCfAdjudication
{
    /// <summary>Schema version of the review report.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The file name a run writes the report under, beside its <c>score.json</c>.</summary>
    internal const string FileName = "adjudication.json";

    /// <summary>The protocol the empty reviewer fields are waiting on.</summary>
    internal const string Protocol =
        "two reviewers confirm or reject each candidate independently (FS-13 §3.1); the harness "
            + "flags from region metrics and adjudicates nothing";

    /// <summary>The Open row this fallback is recorded under.</summary>
    internal const string OpenRow = "FS-13 OPEN-4";

    /// <summary>
    /// Builds the review report for one file, or null when there is nothing to adjudicate.
    /// </summary>
    /// <param name="corpusId">The file's FS-13 §1.3 id.</param>
    /// <param name="findings">The file's findings, as its <c>score.json</c> carries them.</param>
    /// <param name="regions">The run's probed regions, from the step-4 seam.</param>
    /// <returns>The report, or null when no finding is chart- or CF-attributed.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Null rather than an empty report: a file with no chart and no conditional formatting has
    /// nothing for a reviewer to look at, and an empty document in every run directory would train
    /// its readers to skip the ones that are not empty.
    /// </remarks>
    internal static AdjudicationReport? Build(
        string corpusId,
        IReadOnlyList<ScoreFinding> findings,
        IReadOnlyList<ProbeRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(corpusId);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(regions);

        IReadOnlyList<FindingAttribution> attributed = RubricClassifier.Attribute(findings, regions);
        if (attributed.Count == 0)
        {
            return null;
        }

        return new AdjudicationReport(
            SchemaVersion,
            corpusId,
            Protocol,
            OpenRow,
            [
                .. attributed.Select(static entry => new AdjudicationCandidate(
                    entry.Finding.Page,
                    entry.Finding.Code,
                    entry.Kinds,
                    entry.Finding.Region,
                    entry.Finding.Detail,
                    ReviewerOne: null,
                    ReviewerTwo: null,
                    Adjudication: null,
                    AdjudicatedOn: null)),
            ]);
    }
}
