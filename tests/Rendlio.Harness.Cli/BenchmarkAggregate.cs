using System.Text.Json;
using System.Text.Json.Serialization;
using Rendlio.Harness.Pipeline;
using Rendlio.Tools.GenFeatures;

namespace Rendlio.Harness.Cli;

/// <summary>FS-13 §5.2's <c>engine{version}</c> — the engine every profile below was measured on.</summary>
/// <param name="Version">Its version, as every aggregated <c>score.json</c> records it.</param>
/// <remarks>
/// One member, and not <c>EngineInfo</c>'s two: §5.2 writes <c>engine{version}</c>, and the name is
/// already the thing that decides which block a run lands in — the engine under test's runs make
/// <c>profiles</c>, every other engine's make a row of <c>competitors</c>, which carries its own
/// <c>name</c>. A name here would be a third statement of the same fact.
/// </remarks>
internal sealed record BenchmarkEngine(string Version);

/// <summary>
/// FS-13 §5's run lineage: which nightly this aggregate is, and which one preceded it.
/// </summary>
/// <param name="Date">
/// The run's date, UTC, <c>yyyy-MM-dd</c> — the stem of the dated file §5.1 writes.
/// </param>
/// <param name="Previous">
/// The stem of the newest dated aggregate already in <c>data/benchmarks/</c> when this run started,
/// or null when this is the first. It is a date and not a path, so a reader resolves it the same way
/// whatever it has the tree checked out as.
/// </param>
/// <param name="State">
/// The content of main the run was measured on (<see cref="MainState.Number"/>), or null when nobody could say.
/// </param>
/// <remarks>
/// <para><strong>What it makes checkable, and what it does not claim.</strong> The evidence pack asks
/// for two consecutive clean nightly runs; this pair makes <em>consecutive</em> a property of the
/// files — run N names run N−1, so the chain is walkable without a build log — and every number a
/// reader judges "clean" by is in the same document. What the aggregate does not carry is a boolean
/// saying a run was clean, because the predicate that decides it is FS-13 §4.2's band-regression gate
/// over <c>spec/corpus-baseline.json</c>, which belongs to <c>run --nightly</c> and not to this verb.
/// A field filled from a gate that has not run would be an assertion this verb cannot make.</para>
/// <para><strong>Read before the write.</strong> <see cref="Previous"/> is the tree as it was when
/// the run started, so re-running one date does not make that date its own predecessor.</para>
/// </remarks>
internal sealed record BenchmarkRun(string Date, string? Previous, string? State);

/// <summary>FS-13 §5.2's <c>bands{A,B,C,D}</c> — how many files took each RUBRIC §6 band.</summary>
/// <param name="A">0 CRITICAL, 0 MAJOR.</param>
/// <param name="B">0 CRITICAL, 1–2 MAJOR.</param>
/// <param name="C">0 CRITICAL, ≥ 3 MAJOR.</param>
/// <param name="D">≥ 1 CRITICAL.</param>
/// <remarks>
/// The four keys are spelled out rather than left to the camelCase policy, because RUBRIC §6's band
/// is a capital letter and FS-13 §5.2 writes these four that way: a scoreboard row reading
/// <c>bands.a</c> beside a <c>score.json</c> whose <c>verdict.band</c> is <c>"A"</c> would be two
/// spellings of one letter, and the field this document exists to publish is that letter.
/// </remarks>
internal sealed record BandCounts(
    [property: JsonPropertyName("A")] int A,
    [property: JsonPropertyName("B")] int B,
    [property: JsonPropertyName("C")] int C,
    [property: JsonPropertyName("D")] int D);

/// <summary>
/// FS-13 §5.2's <c>g1{denominator, acceptable, pct}</c> — RUBRIC §7's metric for one profile.
/// </summary>
/// <param name="Denominator">
/// RUBRIC §7.1: the scored files every one of whose <c>meta.yaml</c> tags carries milestone
/// <see cref="BenchmarkAggregation.G1Milestone"/> in <c>spec/features.yaml</c>.
/// </param>
/// <param name="Acceptable">How many of them render acceptably (RUBRIC §5).</param>
/// <param name="Pct">
/// RUBRIC §7.2's percentage, to one decimal, or null when <paramref name="Denominator"/> is zero.
/// </param>
internal sealed record G1Metric(int Denominator, int Acceptable, double? Pct);

/// <summary>FS-13 §5.2's <c>honestFlagging{files, pass, pct}</c> for one profile.</summary>
/// <param name="Files">RUBRIC §8's own population: evaluated files with a non-empty <em>O(f)</em>.</param>
/// <param name="Pass">How many of them met §8.</param>
/// <param name="Pct">
/// The percentage §8 requires to be 100, to one decimal, or null over an empty population.
/// </param>
internal sealed record HonestFlaggingMetric(int Files, int Pass, double? Pct);

/// <summary>One entry of FS-13 §5.2's <c>perArea{&lt;AREA&gt;: {files, acceptablePct}}</c>.</summary>
/// <param name="Files">Scored files carrying at least one tag in this area.</param>
/// <param name="AcceptablePct">
/// How many of them render acceptably, as a percentage to one decimal, or null when the area has no
/// tagged file in this run.
/// </param>
internal sealed record AreaMetric(int Files, double? AcceptablePct);

/// <summary>
/// One public-tier file's row — FS-13 §5.3's "per-file rows are published for public-tier files
/// only".
/// </summary>
/// <param name="Id">The FS-13 §1.3 corpus id. Always a <c>PUB-</c> one: see the type's remarks.</param>
/// <param name="Band">RUBRIC §6's band letter.</param>
/// <param name="Acceptable">RUBRIC §5's acceptance.</param>
/// <param name="Criticals">How many CRITICAL findings the file carries.</param>
/// <param name="Majors">How many MAJOR findings.</param>
/// <param name="Minors">How many MINOR findings.</param>
/// <param name="G1">Whether the file is in RUBRIC §7.1's denominator.</param>
/// <param name="HonestFlagging">
/// RUBRIC §8's outcome for the file: <c>pass</c> when it was counted and met the test, <c>fail</c>
/// when it did not, <c>not-tested</c> when it had obligations and the run produced no compat report,
/// and null when §8 had nothing to say about it. The same four readings the scoring verb's own
/// per-file line carries, so the artefact and the log never disagree.
/// </param>
/// <remarks>
/// <strong>A confidential file never gets one.</strong> FS-13 §1.6 admits confidential files into
/// "aggregate percentages, never per-file rows", so a <c>CNF-</c> entry is counted by every number
/// above this list and named by nothing in it. The filter is in
/// <see cref="BenchmarkAggregation.Compose"/>; <see cref="ConfidentialIsolation"/> is the second
/// half, over the rendered bytes, and would abort the run under HRN008 if the first ever let one
/// through.
/// </remarks>
internal sealed record BenchmarkFileRow(
    string Id,
    char Band,
    bool Acceptable,
    int Criticals,
    int Majors,
    int Minors,
    bool G1,
    string? HonestFlagging);

/// <summary>FS-13 §5.2's <c>ProfileAgg</c>, field for field and in its order.</summary>
/// <param name="Files">How many files this profile scored.</param>
/// <param name="Bands">§6's four bands, counted.</param>
/// <param name="AcceptablePct">
/// RUBRIC §5's acceptance over <paramref name="Files"/>, to one decimal, or null over no file.
/// </param>
/// <param name="G1">RUBRIC §7's metric.</param>
/// <param name="HonestFlagging">RUBRIC §8's aggregate.</param>
/// <param name="PerArea">
/// One entry per FS-00 §7 feature area, in that section's order — the 13 the registry's own area
/// list declares, so an area is added here by the FS-00 change that adds it there and by nothing
/// else.
/// </param>
/// <param name="PerFile">FS-13 §5.3's per-file rows, public tier only, ordinal by id.</param>
internal sealed record ProfileAggregate(
    int Files,
    BandCounts Bands,
    double? AcceptablePct,
    G1Metric G1,
    HonestFlaggingMetric HonestFlagging,
    IReadOnlyDictionary<string, AreaMetric> PerArea,
    IReadOnlyList<BenchmarkFileRow> PerFile);

/// <summary>
/// FS-13 §5.2's <c>CompetitorAgg</c>: a profile aggregate with the competitor's identity on it.
/// </summary>
/// <param name="Name">The competitor, as <c>tools/competitors.lock.json</c> names it.</param>
/// <param name="Version">Its pinned version — FS-13 §6 rule 3's half that a document carries.</param>
/// <param name="Results">Its measurements, in the same shape a font profile's are.</param>
/// <remarks>
/// <strong>Nested rather than flattened, and FS-13 §5's amendment of 2026-11-22 states it.</strong>
/// §5.2's sketch writes "<c>CompetitorAgg</c> adds <c>{name, version}</c>", which a flattened record
/// would satisfy by carrying a second copy of every <c>ProfileAgg</c> member — two declarations of
/// one shape, which is the thing a scoreboard then has to read twice. A nested block keeps one shape
/// for a set of measurements and puts the two added fields exactly where the sketch puts them.
/// </remarks>
internal sealed record CompetitorAggregate(string Name, string Version, ProfileAggregate Results);

/// <summary>
/// FS-13 §5.2's aggregate document, field for field and in its order.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="GeneratedAtUtc">
/// When the export ran, UTC, to the second. The one value in the document that is not a function of
/// the inputs — see <see cref="BenchmarkAggregation"/>'s remarks.
/// </param>
/// <param name="Engine">The engine under test.</param>
/// <param name="Oracle">
/// The Excel build and channel every aggregated score was measured against — FS-13 §2.4 step 5's
/// "the scoreboard records which build each published score used".
/// </param>
/// <param name="RubricVersion">The rubric version every aggregated score was computed under.</param>
/// <param name="Run">The run's lineage.</param>
/// <param name="Profiles">
/// The two FS-13 §2.5 profiles, both always present and in the configuration reader's order — URS
/// ENG-22 has the scoreboard show both side by side, and a profile that scored nothing says so with
/// zero files rather than by being absent.
/// </param>
/// <param name="Competitors">
/// FS-13 §6's benchmark runs, ordinal by name. Empty until <c>OPEN-6</c>'s legal review clears a
/// competitor and an adapter for it exists — §6's amendment of 2026-11-22 makes that mechanical, so
/// the emptiness here is a consequence rather than a placeholder.
/// </param>
internal sealed record BenchmarkAggregate(
    int SchemaVersion,
    string GeneratedAtUtc,
    BenchmarkEngine Engine,
    OracleInfo Oracle,
    string RubricVersion,
    BenchmarkRun Run,
    IReadOnlyDictionary<string, ProfileAggregate> Profiles,
    IReadOnlyList<CompetitorAggregate> Competitors);

/// <summary>Source-generated serialization for the artefact FS-13 §5 writes.</summary>
/// <remarks>
/// Source generation rather than reflection, for <c>HarnessReports</c>' reason: the emitted property
/// set is fixed at compile time, so a field disappearing from a document the scoreboard reads is a
/// compile-time change rather than a silent one.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(BenchmarkAggregate))]
internal sealed partial class BenchmarkAggregateJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static BenchmarkAggregateJson Context => Default;
}

/// <summary>
/// One file as FS-13 §5's aggregation reads it: its <c>score.json</c>, its sidecar's tags, and
/// RUBRIC §8's verdict on the compat report beside it.
/// </summary>
/// <param name="Id">The FS-13 §1.3 corpus id.</param>
/// <param name="Confidential">Whether the entry is in the confidential tier (FS-13 §1.6).</param>
/// <param name="Profile">The FS-13 §2.5 profile the run was measured under.</param>
/// <param name="EngineName">
/// The engine that produced the candidate, as its <c>score.json</c> records it — what decides
/// whether the row aggregates into <c>profiles</c> or into <c>competitors</c>.
/// </param>
/// <param name="EngineVersion">That engine's version, from the same document.</param>
/// <param name="Oracle">
/// The Excel build and channel the score was measured against — FS-13 §2.4 step 5's "the scoreboard
/// records which build each published score used", carried per file so a tree naming two can be
/// refused rather than silently reduced to one.
/// </param>
/// <param name="RubricVersion">The rubric version the verdict was computed under.</param>
/// <param name="Verdict">RUBRIC §6's band and §5's acceptance, read and not recomputed.</param>
/// <param name="Tags">The sidecar's <c>features</c> list — <em>T(f)</em>.</param>
/// <param name="Honesty">
/// RUBRIC §8's verdict, produced by the pipeline's own evaluator over the same inputs the scoring
/// verb hands it. Consumed rather than re-derived: a second implementation of §8's population would
/// be a second answer to the question §8 admits only one of.
/// </param>
internal sealed record ScoredFile(
    string Id,
    bool Confidential,
    string Profile,
    string EngineName,
    string EngineVersion,
    OracleInfo Oracle,
    string RubricVersion,
    RubricVerdict Verdict,
    IReadOnlyList<string> Tags,
    HonestFlaggingResult Honesty);

/// <summary>
/// FS-13 §5.1's aggregation — every <c>score.json</c> of one run, reduced to §5.2's document.
/// </summary>
/// <remarks>
/// <para><strong>It measures; it never re-judges.</strong> Every band, every acceptance and every
/// honest-flagging verdict below is read off a document or off the pipeline's own evaluator. RUBRIC
/// owns the thresholds and FS-13 §3 owns the measurements; what this file owns is arithmetic over
/// them, and there is not one threshold in it.</para>
/// <para><strong>Every number here is a pure function of its inputs.</strong> The single exception is
/// <see cref="BenchmarkAggregate.GeneratedAtUtc"/>, which §5.2 asks for and which no input carries;
/// it is passed in, from the one clock in this tool (see <see cref="ExportBenchmarksRun"/>), so that
/// two aggregations of one run differ in exactly that field and nowhere else.</para>
/// <para><strong>The canonical form.</strong> Key order is the record declaration order — FS-13
/// §5.2's own order, with the fields §5's amendment adds after the ones it sketched; camelCase
/// names; both dictionaries emitted in a fixed, declared order rather than in whatever order a hash
/// bucket produced; percentages rounded once, here, to one decimal, away from zero, which is how
/// RUBRIC §10 writes its own (89/97 = 91.8 %); LF endings and one trailing newline. Two runs over one
/// run tree therefore write identical bytes but for the timestamp.</para>
/// </remarks>
internal static class BenchmarkAggregation
{
    /// <summary>The schema version this document carries.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>
    /// The milestone RUBRIC §7.1's denominator is defined by: "every tag's milestone in
    /// <c>spec/features.yaml</c> is M1".
    /// </summary>
    /// <remarks>
    /// A constant of the <em>gate</em> rather than a reading of <c>release</c> in
    /// <c>spec/harness-config.yaml</c>. §7 opens "For the M1 engine-alpha gate (G1)" and the field it
    /// fills is called <c>g1</c>: G1 is the M1 gate whatever release is under test, so a run at a
    /// later release still computes this denominator over M1 tags. The release pin decides RUBRIC
    /// §8's boundary, which is a different question and is read from the configuration.
    /// </remarks>
    internal const string G1Milestone = "M1";

    /// <summary>How many decimals a published percentage carries.</summary>
    /// <remarks>
    /// One, because RUBRIC §10's own worked example publishes one — "89/97 = 91.8%" — and the
    /// evidence pack copies these fields rather than recomputing them. Rounded in the document and
    /// not by the reader: a percentage rounded twice by two consumers is two numbers.
    /// </remarks>
    internal const int PercentageDecimals = 1;

    /// <summary>The per-file RUBRIC §8 reading for a file that was counted and passed.</summary>
    internal const string HonestyPass = "pass";

    /// <summary>The reading for a file that failed RUBRIC §8, counted or not.</summary>
    internal const string HonestyFail = "fail";

    /// <summary>The reading for a file with obligations whose run produced no compat report.</summary>
    internal const string HonestyNotTested = "not-tested";

    /// <summary>
    /// Composes the aggregate.
    /// </summary>
    /// <param name="generatedAtUtc">When the export ran, as <c>OracleRecord.Timestamp</c> writes it.</param>
    /// <param name="run">The run's lineage.</param>
    /// <param name="engineVersion">The engine under test, at the one version the run tree holds.</param>
    /// <param name="oracle">The oracle build and channel every score was measured against.</param>
    /// <param name="rubricVersion">The rubric version every score was computed under.</param>
    /// <param name="scored">Every file the run scored, on every profile and every engine.</param>
    /// <param name="engineName">
    /// The engine under test, by name. Rows carrying it make <c>profiles</c>; every other name makes
    /// a <c>competitors</c> row.
    /// </param>
    /// <param name="milestoneOf">Every registered feature id paired with its milestone token.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static BenchmarkAggregate Compose(
        string generatedAtUtc,
        BenchmarkRun run,
        string engineVersion,
        OracleInfo oracle,
        string rubricVersion,
        IReadOnlyList<ScoredFile> scored,
        string engineName,
        IReadOnlyDictionary<string, string> milestoneOf)
    {
        ArgumentNullException.ThrowIfNull(generatedAtUtc);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(engineVersion);
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(rubricVersion);
        ArgumentNullException.ThrowIfNull(scored);
        ArgumentNullException.ThrowIfNull(engineName);
        ArgumentNullException.ThrowIfNull(milestoneOf);

        var profiles = new System.Collections.Generic.OrderedDictionary<string, ProfileAggregate>(
            StringComparer.Ordinal);

        foreach (string profile in HarnessConfigReader.KnownFontProfiles)
        {
            profiles.Add(
                profile,
                Profile(
                    [
                        .. scored.Where(file =>
                            string.Equals(file.EngineName, engineName, StringComparison.Ordinal)
                            && string.Equals(file.Profile, profile, StringComparison.Ordinal)),
                    ],
                    milestoneOf));
        }

        CompetitorAggregate[] competitors =
        [
            .. scored
                .Where(file => !string.Equals(file.EngineName, engineName, StringComparison.Ordinal))
                .GroupBy(file => file.EngineName, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new CompetitorAggregate(
                    group.Key,
                    group.First().EngineVersion,
                    Profile([.. group], milestoneOf))),
        ];

        return new BenchmarkAggregate(
            SchemaVersion,
            generatedAtUtc,
            new BenchmarkEngine(engineVersion),
            oracle,
            rubricVersion,
            run,
            profiles,
            competitors);
    }

    /// <summary>Renders a document.</summary>
    /// <param name="aggregate">The document.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="aggregate"/> is null.</exception>
    internal static string Render(BenchmarkAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        return JsonSerializer
                .Serialize(aggregate, BenchmarkAggregateJson.Context.BenchmarkAggregate)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
            + "\n";
    }

    /// <summary>
    /// Whether a file is in RUBRIC §7.1's denominator: every one of its tags is at
    /// <see cref="G1Milestone"/>.
    /// </summary>
    /// <param name="tags">The sidecar's <c>features</c> list.</param>
    /// <param name="milestoneOf">Every registered feature id paired with its milestone token.</param>
    /// <returns><see langword="true"/> when the file counts towards G1.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// <para>§7.3's exclusion is this rule's consequence and not a second test: a file carrying an
    /// M1S, M4, M5, M6 or OUT tag has a tag that is not M1, so the universal above already fails for
    /// it. Stating §7.3 separately would leave M2 — which §7.3's parenthetical happens not to list —
    /// deciding the same file two ways.</para>
    /// <para><strong>An untagged file is in the denominator</strong>, because a universal over an
    /// empty set holds and §7.3 excludes only files that <em>carry</em> a later tag. That is the
    /// rubric's sentence read as written rather than a choice taken here; FS-13 §1.7 is what keeps
    /// the case theoretical, since a corpus file with no tag covers no feature.</para>
    /// <para>A tag no registry entry declares cannot reach here: it is HRN006 and the export refuses
    /// the run, for the reason FS-13 §3.1's amendment gives — one typo would otherwise move a file
    /// into the denominator by deleting the tag that kept it out.</para>
    /// </remarks>
    internal static bool InG1Denominator(
        IReadOnlyList<string> tags,
        IReadOnlyDictionary<string, string> milestoneOf)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(milestoneOf);

        return tags.All(tag =>
            milestoneOf.TryGetValue(tag, out string? milestone)
            && string.Equals(milestone, G1Milestone, StringComparison.Ordinal));
    }

    /// <summary>
    /// The FS-00 §7 area a feature id belongs to — the <c>&lt;AREA&gt;</c> of
    /// <c>F-&lt;AREA&gt;-&lt;slug&gt;</c>.
    /// </summary>
    /// <param name="featureId">The registered feature id.</param>
    /// <returns>The area token, or null when the id does not have that shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="featureId"/> is null.</exception>
    internal static string? AreaOf(string featureId)
    {
        ArgumentNullException.ThrowIfNull(featureId);

        const string Prefix = "F-";
        if (!featureId.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        int stop = featureId.IndexOf('-', Prefix.Length);
        if (stop < 0)
        {
            return null;
        }

        string area = featureId[Prefix.Length..stop];
        return RegistryAreas.AllSet.Contains(area) ? area : null;
    }

    /// <summary>
    /// A percentage, to <see cref="PercentageDecimals"/> decimals — or null over an empty population.
    /// </summary>
    /// <param name="part">The numerator.</param>
    /// <param name="whole">The denominator.</param>
    /// <returns>The percentage, or null.</returns>
    /// <remarks>
    /// Null and not 100 over nothing, the rule <c>HonestFlaggingAggregate.Pct</c> already applies one
    /// level down: a percentage over no file asserts that every file passed a test no file took, and
    /// a population that was measured and one that was never read must not read the same.
    /// </remarks>
    internal static double? Percentage(int part, int whole) => whole == 0
        ? null
        : Math.Round(100.0 * part / whole, PercentageDecimals, MidpointRounding.AwayFromZero);

    /// <summary>RUBRIC §8's outcome for one file, as a per-file row carries it.</summary>
    /// <param name="honesty">The evaluator's verdict.</param>
    /// <returns>The reading, or null when §8 had nothing to say about the file.</returns>
    /// <remarks>
    /// The four readings <c>ScoreRun.Honesty</c> writes into the run's own log, in one vocabulary:
    /// nothing for a file §8 tested against nothing — "pass" there would claim it took a test it did
    /// not — and a stated failure whether or not the file was counted, because §8's definition of
    /// "<em>f</em> passes" does not restrict its <c>ofl-only</c> clause to the counted population.
    /// </remarks>
    internal static string? HonestyOf(HonestFlaggingResult honesty)
    {
        ArgumentNullException.ThrowIfNull(honesty);

        if (!honesty.Evaluated)
        {
            return honesty.Obligations.Count > 0 ? HonestyNotTested : null;
        }

        return honesty.Passed
            ? honesty.Counted ? HonestyPass : null
            : HonestyFail;
    }

    /// <summary>One profile's — or one competitor's — aggregate over the files it scored.</summary>
    private static ProfileAggregate Profile(
        IReadOnlyList<ScoredFile> files,
        IReadOnlyDictionary<string, string> milestoneOf)
    {
        ScoredFile[] g1 = [.. files.Where(file => InG1Denominator(file.Tags, milestoneOf))];
        var honesty = HonestFlaggingAggregate.Of([.. files.Select(file => file.Honesty)]);

        var perArea = new System.Collections.Generic.OrderedDictionary<string, AreaMetric>(
            StringComparer.Ordinal);

        foreach (string area in RegistryAreas.All)
        {
            ScoredFile[] tagged =
            [
                .. files.Where(file => file.Tags.Any(tag =>
                    string.Equals(AreaOf(tag), area, StringComparison.Ordinal))),
            ];

            perArea.Add(area, new AreaMetric(tagged.Length, Acceptable(tagged)));
        }

        return new ProfileAggregate(
            files.Count,
            new BandCounts(
                files.Count(file => file.Verdict.Band == 'A'),
                files.Count(file => file.Verdict.Band == 'B'),
                files.Count(file => file.Verdict.Band == 'C'),
                files.Count(file => file.Verdict.Band == 'D')),
            Acceptable(files),
            new G1Metric(
                g1.Length,
                g1.Count(file => file.Verdict.Acceptable),
                Percentage(g1.Count(file => file.Verdict.Acceptable), g1.Length)),
            new HonestFlaggingMetric(
                honesty.Files,
                honesty.Pass,
                Percentage(honesty.Pass, honesty.Files)),
            perArea,
            [
                .. files
                    .Where(file => !file.Confidential)
                    .OrderBy(file => file.Id, StringComparer.Ordinal)
                    .Select(file => new BenchmarkFileRow(
                        file.Id,
                        file.Verdict.Band,
                        file.Verdict.Acceptable,
                        file.Verdict.Criticals,
                        file.Verdict.Majors,
                        file.Verdict.Minors,
                        InG1Denominator(file.Tags, milestoneOf),
                        HonestyOf(file.Honesty))),
            ]);
    }

    private static double? Acceptable(IReadOnlyList<ScoredFile> files) =>
        Percentage(files.Count(file => file.Verdict.Acceptable), files.Count);
}
