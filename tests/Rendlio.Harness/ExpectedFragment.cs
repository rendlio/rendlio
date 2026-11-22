using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// The fields of one committed <c>expected.score.json</c> that a pipeline run can be held to.
/// </summary>
/// <param name="FixtureId">The fragment's own <c>fixtureId</c>, which is the directory name.</param>
/// <param name="OraclePages">Its <c>pages.oracle</c>.</param>
/// <param name="CandidatePages">Its <c>pages.candidate</c>.</param>
/// <param name="StepsSkipped">Its <c>stepsSkipped</c>.</param>
/// <param name="CriticalCodes">Its <strong>exhaustive</strong> CRITICAL set.</param>
/// <param name="MajorCodes">Its <strong>exhaustive</strong> MAJOR set.</param>
/// <param name="MinorCodesAtLeast">Its <strong>lower bound</strong> on the distinct MINOR codes.</param>
/// <param name="ForbiddenCodes">Its <c>forbiddenCodes</c> — codes that must appear at no severity.</param>
/// <param name="TotalFindings">Its <c>totalFindings</c>, or null where the FS row does not fix one.</param>
/// <param name="Band">Its <c>verdict.band</c>.</param>
/// <param name="Acceptable">Its <c>verdict.acceptable</c>.</param>
/// <remarks>
/// <para>The tree README's §3 table documents every key; the ones this record leaves out —
/// <c>schemaVersion</c>, <c>exercises</c>, <c>ssimPerPage</c>, <c>probeRegions</c>,
/// <c>regionColourError</c> — are step 4's or are about the fragment rather than about a run.
/// <c>HarnessFixtureManifestTests</c> holds every fragment's whole key set and every value against
/// the FS and the RUBRIC; this is the reader the <em>pipeline</em> suites assert through, so that a
/// run's outcome is compared with the committed document rather than with a literal repeated in a
/// test.</para>
/// <para>One reader for two suites. <c>DiffPipelineTests</c> (steps 1–3) and
/// <c>TextLayerDiffTests</c> (step 5) both read fragments, and a second copy of this would be the
/// place the two suites came to disagree about what a fragment says.</para>
/// </remarks>
internal sealed record ExpectedFragment(
    string FixtureId,
    int OraclePages,
    int CandidatePages,
    IReadOnlyList<int> StepsSkipped,
    IReadOnlyList<string> CriticalCodes,
    IReadOnlyList<string> MajorCodes,
    IReadOnlyList<string> MinorCodesAtLeast,
    IReadOnlyList<string> ForbiddenCodes,
    int? TotalFindings,
    char Band,
    bool Acceptable)
{
    /// <summary>Reads one pair's committed fragment.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The fields a run answers for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fixtureId"/> is null.</exception>
    internal static ExpectedFragment Read(string fixtureId)
    {
        ArgumentNullException.ThrowIfNull(fixtureId);

        using var document = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));
        JsonElement root = document.RootElement;

        root.GetProperty("fixtureId").GetString().ShouldBe(fixtureId);

        string band = root.GetProperty("verdict").GetProperty("band").GetString().ShouldNotBeNull();
        band.Length.ShouldBe(1);

        return new ExpectedFragment(
            fixtureId,
            root.GetProperty("pages").GetProperty("oracle").GetInt32(),
            root.GetProperty("pages").GetProperty("candidate").GetInt32(),
            [.. root.GetProperty("stepsSkipped").EnumerateArray().Select(static step => step.GetInt32())],
            Codes(root, "criticalCodes"),
            Codes(root, "majorCodes"),
            Codes(root, "minorCodesAtLeast"),
            Codes(root, "forbiddenCodes"),
            root.GetProperty("totalFindings") is { ValueKind: JsonValueKind.Number } total
                ? total.GetInt32()
                : null,
            band[0],
            root.GetProperty("verdict").GetProperty("acceptable").GetBoolean());
    }

    /// <summary>
    /// Holds one run's findings against this fragment: both exhaustive sets, the MINOR lower bound,
    /// the forbidden codes and the verdict.
    /// </summary>
    /// <param name="findings">Every finding the run produced.</param>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> is null.</exception>
    internal void ShouldMatch(IReadOnlyList<PipelineFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);

        string all = FixtureId + ": " + string.Join(
            "; ",
            findings.Select(static finding => finding.Code + " " + finding.Detail));

        Distinct(findings, FindingSeverity.Critical).ShouldBe(CriticalCodes, all);
        Distinct(findings, FindingSeverity.Major).ShouldBe(MajorCodes, all);

        foreach (string minor in MinorCodesAtLeast)
        {
            Distinct(findings, FindingSeverity.Minor).ShouldContain(minor, all);
        }

        foreach (string forbidden in ForbiddenCodes)
        {
            findings.ShouldNotContain(
                finding => string.Equals(finding.Code, forbidden, StringComparison.Ordinal),
                all);
        }

        var verdict = RubricVerdict.From(findings);
        verdict.Band.ShouldBe(Band, all);
        verdict.Acceptable.ShouldBe(Acceptable, all);

        if (TotalFindings is { } total)
        {
            findings.Count.ShouldBe(total, all);
        }
    }

    /// <summary>The distinct codes of one severity, in the order they were found.</summary>
    /// <param name="findings">The run's findings.</param>
    /// <param name="severity">The severity to select.</param>
    /// <returns>The codes.</returns>
    private static IReadOnlyList<string> Distinct(
        IReadOnlyList<PipelineFinding> findings,
        FindingSeverity severity) =>
        [
            .. findings
                .Where(finding => finding.Severity == severity)
                .Select(static finding => finding.Code)
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>One string array out of the fragment.</summary>
    /// <param name="root">The fragment's root object.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>The codes.</returns>
    private static IReadOnlyList<string> Codes(JsonElement root, string property) =>
        [.. root.GetProperty(property).EnumerateArray().Select(static code => code.GetString()!)];
}
