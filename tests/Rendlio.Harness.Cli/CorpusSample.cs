using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The committed corpus sample FS-13 §1 names — <c>spec/corpus-sample.json</c>, the one place the
/// set FS-07 §7 and §8 both consume is declared.
/// </summary>
/// <remarks>
/// <para><strong>Read, never re-derived.</strong> The set is the <c>smoke: true</c> entries of §4.1,
/// and a reader here could compute that from the sidecars in four lines — which is exactly what
/// §1's ruling of 2026-12-04 (RE-1155) decided against. FS-07 §8 asserts a cross-OS constant over
/// this set, so a definition that moved as the corpus grew would be a constant that is not one; the
/// ruling therefore put the
/// selection in a committed list and the harness's job is to obey it. <c>NightlyRun.SmokeSet</c>
/// still derives §4.1's gate population from the sidecars, and that is not a second definition of
/// this one: <c>CorpusSmokeSetTests.The_committed_corpus_sample_is_the_smoke_set</c> holds the file
/// equal to <c>CorpusBatch.SmokeIds</c>, so the two agree by a test rather than by hope.</para>
/// <para><strong>The tier is data and is checked.</strong> FS-13 §1.6 keeps a confidential file out
/// of public CI logs and artefacts, and a conformance run publishes a validator report naming every
/// document it read. The ruling's third question was answered "public tier only" and the file
/// states it, so this reader refuses anything else rather than trusting the field to be decorative.
/// </para>
/// </remarks>
internal static class CorpusSample
{
    /// <summary>The committed declaration, repo-relative.</summary>
    internal const string RelativePath = "spec/corpus-sample.json";

    /// <summary>The only <c>schemaVersion</c> this reader understands.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The only tier the sample may name (FS-13 §1.6, and §1's ruling question 3).</summary>
    internal const string PublicTier = "public";

    /// <summary>What a read produced.</summary>
    /// <param name="Ids">The sample's ids in file order, or empty when it could not be read.</param>
    /// <param name="Findings">Why not, one line each; empty on success.</param>
    internal sealed record Result(IReadOnlyList<string> Ids, IReadOnlyList<string> Findings);

    /// <summary>
    /// Reads the committed sample.
    /// </summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <param name="verb">The verb naming itself in a refusal.</param>
    /// <returns>The ids, or the findings that stopped it.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Every failure is a finding rather than an exception: a missing or malformed declaration is an
    /// FS-13 §4.2 infrastructure error the caller reports and exits 2 on, and a stack trace out of a
    /// JSON reader would name the parser instead of the file.
    /// </remarks>
    internal static Result Read(string repoRoot, string verb)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(verb);

        string path = RepoLocator.Absolute(repoRoot, RelativePath);
        if (!File.Exists(path))
        {
            return Refused(
                verb,
                "there is no " + RelativePath + ". That file IS the corpus sample: FS-13 §1 ruled it"
                    + " so on 2026-12-04 (RE-1155), with the definition in exactly one committed"
                    + " place, and FS-07 §7's veraPDF bar and §8's cross-OS compare both consume it."
                    + " Deleting it re-opens the decision that ruling closed.");
        }

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            root = document.RootElement.Clone();
        }
        catch (JsonException error)
        {
            return Refused(verb, RelativePath + " is not readable JSON: " + error.Message);
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return Refused(verb, RelativePath + " is not a JSON object.");
        }

        List<string> findings = [];

        // TryGetInt32 and not GetInt32, because the latter THROWS for a JSON number that is not an
        // Int32 — `1.5` and `99999999999` are both ValueKind.Number and both FormatException — and
        // that throw escapes this method: the catch above reads JsonException only, so the caller
        // would report a System.Text.Json stack trace instead of the finding below. A schemaVersion
        // that is a number but not this one is the same finding whatever kind of number it is.
        if (!root.TryGetProperty("schemaVersion", out JsonElement schema)
            || schema.ValueKind != JsonValueKind.Number
            || !schema.TryGetInt32(out int version)
            || version != SchemaVersion)
        {
            findings.Add(
                Line(
                    verb,
                    RelativePath + " does not declare schemaVersion "
                        + SchemaVersion.ToString(CultureInfo.InvariantCulture)
                        + ", which is the only shape this build reads."));
        }

        if (!root.TryGetProperty("tier", out JsonElement tier)
            || tier.ValueKind != JsonValueKind.String
            || !string.Equals(tier.GetString(), PublicTier, StringComparison.Ordinal))
        {
            findings.Add(
                Line(
                    verb,
                    RelativePath + " does not declare \"tier\": \"" + PublicTier + "\". FS-13 §1.6"
                        + " keeps a confidential file out of every public CI log and artefact, and a"
                        + " conformance report names every document it read. That is the third"
                        + " question FS-13 §1's ruling settled, answered \"public tier only\" and"
                        + " asserted here rather than assumed."));
        }

        if (!root.TryGetProperty("ids", out JsonElement ids) || ids.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Line(verb, RelativePath + " declares no `ids` array."));
            return new Result([], findings);
        }

        List<string> read = [];
        foreach (JsonElement id in ids.EnumerateArray())
        {
            if (id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } value)
            {
                findings.Add(Line(verb, RelativePath + " carries an `ids` entry that is not a name."));
                continue;
            }

            // The tier field says public and this says it id by id, because the two can disagree:
            // FS-13 §1.1 puts the tier in the id's own prefix, so a `CNF-` entry under a file that
            // says "public" is the state a header alone would not catch.
            if (!value.StartsWith(CorpusScanner.PublicIdPrefix + "-", StringComparison.Ordinal))
            {
                findings.Add(
                    Line(
                        verb,
                        RelativePath + " lists '" + value + "', which is not a "
                            + CorpusScanner.PublicIdPrefix + "- id. FS-13 §1.6 forbids a confidential"
                            + " file in a set whose renders are published."));
                continue;
            }

            read.Add(value);
        }

        if (read.Count == 0 && findings.Count == 0)
        {
            findings.Add(
                Line(
                    verb,
                    RelativePath + " lists no id, so there is no sample to act on. A run over an"
                        + " empty set must never come back green."));
        }

        return new Result(findings.Count == 0 ? read : [], findings);
    }

    private static Result Refused(string verb, string detail) => new([], [Line(verb, detail)]);

    private static string Line(string verb, string detail) => "harness " + verb + ": " + detail;
}
