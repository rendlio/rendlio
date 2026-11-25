namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Prepared <c>score.json</c> documents for the suites that drive FS-13 §5's export.
/// </summary>
/// <remarks>
/// <para><strong>Composed from the pipeline's own types, not from a string template.</strong> A
/// template would have to restate FS-13 §3.1's field order, RUBRIC §6's band and step 6's
/// <c>worstFindings</c> ordering, and would therefore be a second implementation of the three things
/// the export refuses a document for getting wrong — so a bug in it would look like a bug in the
/// verb. <see cref="RubricVerdict.From"/> and <see cref="ScoreDocument.Worst"/> are the composer's
/// own, and <see cref="ScoreSchema"/> re-derives both from the written bytes when the export reads
/// them, which is what makes these documents an input rather than an expectation.</para>
/// <para>The committed documents of <c>spec/fixtures/HARNESS/harness-worked-example/</c> are
/// hand-authored instead, for the opposite reason: RUBRIC §10's numbers have to be readable in the
/// fixture beside the rubric's own sentence. These are for the rows where the document is scaffolding
/// — a corpus of 120 files where only each file's band matters.</para>
/// </remarks>
internal static class SyntheticScores
{
    /// <summary>A one-page document whose file renders acceptably: no finding at all (band A).</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="profile">The FS-13 §2.5 profile it records.</param>
    /// <param name="rubricVersion">The version <c>docs/RUBRIC.md</c> states.</param>
    /// <returns>The document's text.</returns>
    internal static string BandA(string id, string profile, string rubricVersion) =>
        Render(id, profile, rubricVersion);

    /// <summary>A one-page document carrying one CRITICAL, which RUBRIC §6 puts in band D.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="profile">The FS-13 §2.5 profile it records.</param>
    /// <param name="rubricVersion">The version <c>docs/RUBRIC.md</c> states.</param>
    /// <returns>The document's text.</returns>
    internal static string BandD(string id, string profile, string rubricVersion) =>
        Render(
            id,
            profile,
            rubricVersion,
            engine: null,
            oracle: null,
            new PipelineFinding(
                FindingCodes.TextNum,
                1,
                "oracle '1 234,56' vs candidate '1 234,65' — synthetic"));

    /// <summary>Composes one document from a finding list.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="profile">The FS-13 §2.5 profile.</param>
    /// <param name="rubricVersion">The rubric version to record.</param>
    /// <param name="engine">
    /// The engine the document says produced the candidate, or null for the pair adapter's. Named so
    /// a row can build the tree FS-13 <c>OPEN-31</c> refuses — two engine versions in one run tree —
    /// and the one §5.2 has no second row for.
    /// </param>
    /// <param name="oracle">
    /// The baseline the document says it was measured against, or null for the synthetic
    /// repository's pin. Named so a row can build the HRN003 case.
    /// </param>
    /// <param name="findings">The findings, in the order the steps would have recorded them.</param>
    /// <returns>The document's text.</returns>
    internal static string Render(
        string id,
        string profile,
        string rubricVersion,
        EngineInfo? engine = null,
        OracleInfo? oracle = null,
        params PipelineFinding[] findings)
    {
        ScoreFinding[] converted = [.. findings.Select(ScoreDocument.Finding)];

        return ScoreDocument.Render(
            new ScoreJson(
                ScoreDocument.SchemaVersion,
                id,
                engine ?? new EngineInfo(SyntheticRepo.EngineName, SyntheticRepo.EngineVersion),
                oracle ?? new OracleInfo(SyntheticRepo.Build, SyntheticRepo.Channel),
                profile,
                rubricVersion,
                new PageCounts(1, 1),
                [1.0],
                [],
                converted,
                RubricVerdict.From(findings),
                ScoreDocument.Worst(converted)));
    }

    /// <summary>
    /// A compat report in the FS-09 §2 shape that flags one feature the way RUBRIC §8 requires.
    /// </summary>
    /// <param name="featureId">The id the file's sidecar tags beyond the release under test.</param>
    /// <param name="status">
    /// The status token. <c>unsupported</c> is one of §8's three; <c>rendered</c> is the one it
    /// excludes, which is how a row makes a file fail.
    /// </param>
    /// <returns>The document's text.</returns>
    internal static string Report(string featureId, string status = "unsupported") =>
        "{\n"
            + "  \"schemaVersion\": \"1.0\",\n"
            + "  \"engine\": { \"name\": \"" + SyntheticRepo.EngineName + "\", \"version\": \""
            + SyntheticRepo.EngineVersion + "\" },\n"
            + "  \"features\": [\n"
            + "    { \"id\": \"" + featureId + "\", \"status\": \"" + status + "\", \"count\": 1 }\n"
            + "  ],\n"
            + "  \"fonts\": { \"substitutions\": [], \"missing\": [] }\n"
            + "}\n";
}
