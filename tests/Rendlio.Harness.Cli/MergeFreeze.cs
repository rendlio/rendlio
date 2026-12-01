using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One public-tier <c>(file, profile)</c> pair holding FS-13 §4.2 rule 3's freeze.
/// </summary>
/// <param name="FileId">The corpus id.</param>
/// <param name="Profile">The FS-13 §2.5 profile it regressed under.</param>
/// <remarks>
/// A pair and not a display string, because the next nightly has to <em>compare</em> these against
/// what it measured: a freeze may only lift for a file this run actually looked at, so the marker's
/// list is a set of keys rather than a sentence about them. Rendering it for a human is
/// <c>build.yml</c>'s job and the harness verdict's.
/// </remarks>
internal sealed record MergeFreezeEntry(string FileId, string Profile)
{
    /// <summary>The pair as output and a diagnostic name it: <c>PUB-0001 (ms-fonts)</c>.</summary>
    internal string Display => FileId + " (" + Profile + ")";
}

/// <summary>
/// <c>spec/merge-freeze.json</c> — the committed state FS-13 §4.2 rule 3's merge freeze is written
/// as.
/// </summary>
/// <param name="SchemaVersion">Schema version of the document. <c>1</c>.</param>
/// <param name="Frozen">Whether the last nightly run left main frozen.</param>
/// <param name="Since">The UTC day the freeze was written, or null when there is no freeze.</param>
/// <param name="Reason">One line naming what froze it, or null.</param>
/// <param name="Files">
/// The public-tier pairs holding the freeze, ordinal by <c>(fileId, profile)</c> — this run's
/// regressions, plus any pair a previous run froze on that this run did not measure.
/// </param>
/// <param name="ConfidentialFiles">
/// How many confidential-tier regressions are also holding the freeze. A COUNT and never a row:
/// FS-13 §1.6 keeps confidential ids out of every public artefact and this file is committed to a
/// repository that goes public at M2, while "aggregates may include them as counts". A freeze that
/// silently omitted them would understate what has to be fixed before it lifts.
/// <para><strong>A count cannot be re-measured, so it is carried forward and never lifted
/// automatically.</strong> The public pairs above can be checked against what a run measured; a bare
/// count names no file, so nothing can establish that the files behind it were fixed. A freeze
/// holding on this number is lifted by a maintainer editing this file, which is §4.2 rule 3's
/// "legitimately re-approved" arm done by hand. Unreachable today, and since RE-1274 for a
/// narrower reason than before: a band for a <c>CNF-</c> entry can be measured, by
/// <c>harness score</c> on the registered machine, but the nightly that writes this document reads
/// the public tier and no store on every machine (FS-13 <c>OPEN-34</c>) — so this stays 0 by
/// construction, and an entry it did somehow meet is still refused under <c>HRN008</c>.
/// </para>
/// </param>
internal sealed record MergeFreezeDocument(
    int SchemaVersion,
    bool Frozen,
    DateOnly? Since,
    string? Reason,
    IReadOnlyList<MergeFreezeEntry> Files,
    int ConfidentialFiles);

/// <summary>Source-generated serialization for the freeze marker.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(MergeFreezeDocument))]
internal sealed partial class MergeFreezeJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static MergeFreezeJson Context => Default;
}

/// <summary>
/// Reads and renders the merge-freeze marker of FS-13 §4.2 rule 3.
/// </summary>
/// <remarks>
/// <para><strong>What this file IS and what it is NOT — stated here because the FS's word is
/// "freezes" and nothing in this repository can literally stop a push.</strong> §4.2 rule 3 says a
/// regression "freezes merges to main until the regression is fixed, the baseline is legitimately
/// re-approved (§2.4), or a waiver is recorded". This marker is the machine-readable state of that
/// sentence, and three different things act on it:</para>
/// <list type="bullet">
/// <item><description><strong>Enforcement, for a pull request:</strong>
/// <c>.github/workflows/build.yml</c> reads this file and fails the build while it says frozen. Any
/// PR whose checks are required is blocked, and so is the next build of <c>main</c>.</description></item>
/// <item><description><strong>Signal, for everything else:</strong> the issue the nightly files, and
/// the marker itself in a reviewer's diff.</description></item>
/// <item><description><strong>Not enforced at all:</strong> a local fast-forward push. This
/// repository's merges are exactly that today, and no file in it can intercept one. Written down
/// rather than left implied, because a freeze believed to be stronger than it is is worse than a
/// freeze nobody claims.</description></item>
/// </list>
/// <para><strong>It lifts by itself, and only by being earned.</strong> A nightly whose gate is clean
/// writes <c>frozen: false</c> — which is §4.2's "until the regression is fixed", mechanised.</para>
/// <para><strong>"Earned" means measured, and that is why <see cref="MergeFreezeDocument.Files"/> is
/// a list of keys.</strong> A whole-run refusal never reaches this writer, so a corpus nobody could
/// score cannot end a freeze — but that guard is all-or-nothing, and a nightly can complete while a
/// single file goes unmeasured: an oracle that has not been exported yet is <c>HRN002</c> at
/// <em>warn</em> and the run stays green, and a file whose render errored fails the run without
/// producing a band. Either way §4.2 rule 3's "until the regression is fixed" is unestablished for
/// that file, so <see cref="NightlyRun"/> carries its pair forward instead of clearing it: a freeze
/// lifts only for the pairs a run actually compared.</para>
/// </remarks>
internal static class MergeFreeze
{
    /// <summary>Where the marker lives, repo-relative and forward-slashed.</summary>
    internal const string RelativePath = "spec/merge-freeze.json";

    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>The keys the document declares.</summary>
    internal static readonly string[] Fields =
        ["schemaVersion", "frozen", "since", "reason", "files", "confidentialFiles"];

    /// <summary>The state a repository with no live freeze is in.</summary>
    internal static MergeFreezeDocument Clear { get; } =
        new(SupportedVersion, Frozen: false, Since: null, Reason: null, Files: [], ConfidentialFiles: 0);

    /// <summary>The outcome of one read.</summary>
    /// <param name="Document">The marker, or null when it could not be read.</param>
    /// <param name="Findings">One line per problem, each naming the file.</param>
    internal sealed record Result(MergeFreezeDocument? Document, IReadOnlyList<string> Findings);

    /// <summary>Reads the marker from the repo.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The marker, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, RelativePath);
        if (!File.Exists(path))
        {
            return new Result(null, [RelativePath + " is missing, so FS-13 §4.2's freeze state is unknown"]);
        }

        try
        {
            return Read(File.ReadAllText(path));
        }
        catch (IOException ex)
        {
            return new Result(null, [RelativePath + " cannot be read — " + ex.Message]);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new Result(null, [RelativePath + " cannot be read — " + ex.Message]);
        }
    }

    /// <summary>Reads a marker from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="json">The document.</param>
    /// <returns>The marker, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    internal static Result Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return new Result(null, [RelativePath + " is not JSON — " + ex.Message]);
        }

        using (parsed)
        {
            JsonElement root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new Result(null, [RelativePath + " is not an object of the documented fields"]);
            }

            var findings = new List<string>();
            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (!Fields.Contains(property.Name, StringComparer.Ordinal))
                {
                    findings.Add(
                        RelativePath + " declares '" + property.Name + "', which is not one of "
                            + string.Join(", ", Fields));
                }
            }

            if (!root.TryGetProperty("schemaVersion", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int schema)
                || schema != SupportedVersion)
            {
                findings.Add(
                    RelativePath + " does not declare schemaVersion "
                        + SupportedVersion.ToString(CultureInfo.InvariantCulture));
            }

            if (!root.TryGetProperty("frozen", out JsonElement frozen)
                || (frozen.ValueKind != JsonValueKind.True && frozen.ValueKind != JsonValueKind.False))
            {
                findings.Add(RelativePath + " has no boolean 'frozen'");
            }

            if (findings.Count > 0)
            {
                return new Result(null, findings);
            }

            return new Result(
                new MergeFreezeDocument(
                    SupportedVersion,
                    frozen.GetBoolean(),
                    Day(root, "since"),
                    Text(root, "reason"),
                    Entries(root, "files"),
                    Count(root, "confidentialFiles")),
                []);
        }
    }

    /// <summary>Renders a marker: indented JSON, LF endings, one trailing newline.</summary>
    /// <param name="document">The marker.</param>
    /// <returns>The bytes a commit would carry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static string Render(MergeFreezeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return JsonSerializer
            .Serialize(document, MergeFreezeJson.Context.MergeFreezeDocument)
            .Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static DateOnly? Day(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && DateOnly.TryParseExact(
            value.GetString(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly day)
            ? day
            : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// The <c>(fileId, profile)</c> pairs a marker lists, dropping any row that is not one.
    /// </summary>
    /// <remarks>
    /// Lenient where the reader above is strict, and deliberately: a malformed <c>files</c> row makes
    /// the freeze narrower, never wider, so the failure mode is a pair that stops holding a freeze it
    /// should — which the run then re-records the moment it measures a regression on that pair again.
    /// Refusing the whole document instead would leave the next nightly with no marker to carry and
    /// would lift the freeze outright, which is the direction that loses.
    /// </remarks>
    private static IReadOnlyList<MergeFreezeEntry> Entries(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object)
                .Select(item => new MergeFreezeEntry(Text(item, "fileId") ?? string.Empty, Text(item, "profile") ?? string.Empty))
                .Where(entry => entry.FileId.Length > 0 && entry.Profile.Length > 0)]
            : [];

    private static int Count(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int count)
            ? count
            : 0;
}
