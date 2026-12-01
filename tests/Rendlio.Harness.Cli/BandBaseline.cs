using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One row of <c>spec/corpus-baseline.json</c> — the band a file last stood at, under one profile,
/// measured under one rubric.
/// </summary>
/// <param name="FileId">The corpus id (FS-13 §1.3).</param>
/// <param name="Profile">The FS-13 §2.5 font profile the band was measured under.</param>
/// <param name="RubricVersion">
/// The <c>docs/RUBRIC.md</c> version the band was computed under. Part of FS-13 §4.2 rule 2's key,
/// and the reason a rubric bump is not a regression: a band computed under 1.0.0 and one computed
/// under 1.1.0 are two answers to two questions.
/// </param>
/// <param name="Band">RUBRIC §6's letter: <c>A</c>, <c>B</c>, <c>C</c> or <c>D</c>.</param>
/// <param name="Criticals">
/// How many CRITICAL findings the file carried. Recorded because FS-13 §4.2 rule 3 reads "any file
/// whose band letter worsens (A→B, B→C, C→D, <em>or any new CRITICAL</em>)", and a file already at
/// band D that gains a second CRITICAL moves no letter — see FS-13 <c>OPEN-31</c> for the reading
/// this implements and the ruling that would settle it.
/// </param>
internal sealed record BandBaselineEntry(
    string FileId,
    string Profile,
    string RubricVersion,
    char Band,
    int Criticals);

/// <summary><c>spec/corpus-baseline.json</c>, whole.</summary>
/// <param name="SchemaVersion">Schema version of the document. <c>1</c>.</param>
/// <param name="Entries">
/// One row per <c>(fileId, profile)</c>, ordinal by that pair — never two rows for one pair. FS-13
/// §4.2 rule 2 keys the COMPARISON on three fields; the file holds one row per file and profile, so
/// a rubric bump replaces a row rather than accumulating one per version. A file that kept every
/// rubric it had ever been scored under would grow without bound and would make "the baseline" an
/// ambiguous phrase the day a rubric was reverted.
/// </param>
internal sealed record BandBaselineDocument(int SchemaVersion, IReadOnlyList<BandBaselineEntry> Entries);

/// <summary>Source-generated serialization for the committed baseline.</summary>
/// <remarks>
/// Source generation for <see cref="HarnessReports"/>' reason: the emitted property set is fixed at
/// compile time, so a field disappearing from a document a gate reads is a compile-time change.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(BandBaselineDocument))]
internal sealed partial class BandBaselineJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static BandBaselineJson Context => Default;
}

/// <summary>
/// Reads and renders <c>spec/corpus-baseline.json</c> — FS-13 §4.2 rule 2's per-file band baseline.
/// </summary>
/// <remarks>
/// <para><strong>Hand-read, not deserialised.</strong> A deserialiser answers "did it bind" and this
/// file needs "what exactly is wrong with row 12": a baseline that will not read stops the nightly
/// under exit 2, and the operator fixing it is reading the message. Same discipline as
/// <see cref="ConfidentialIndex"/> on the YAML side — undeclared keys refused, one finding per
/// problem — because a field nobody declared in a committed gate input is a field nobody decided
/// belonged there.</para>
/// <para><strong>An empty baseline is valid, and is what is committed.</strong> No corpus file has
/// ever been scored: the <c>ms-fonts</c> font profile is unregistered, so <c>harness score</c>
/// refuses every corpus file with exit 2 (FS-13 §2.5) and there is no band to record. (Until
/// 2026-11-27 it refused two gates earlier, on RUBRIC §12's signature and then on the unpinned
/// oracle build; both were cleared that day.) A reader that treated <c>entries: []</c> as "not configured yet" would
/// make the first real population indistinguishable from a bug — and the first population is
/// exactly what the first clean run writes here.</para>
/// <para><strong>Rows are ordinal by <c>(fileId, profile)</c> on the way out</strong>, whatever order
/// they arrived in, so that two runs that reach the same conclusion write the same bytes and a
/// reviewer of the auto-update diff sees the bands that moved rather than a reshuffle.</para>
/// </remarks>
internal static class BandBaseline
{
    /// <summary>Where the baseline lives, repo-relative and forward-slashed.</summary>
    internal const string RelativePath = "spec/corpus-baseline.json";

    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>The keys the document declares at the top level.</summary>
    internal static readonly string[] TopLevelFields = ["schemaVersion", "entries"];

    /// <summary>The keys one row declares — FS-13 §4.2 rule 2's key, its band, and its CRITICAL count.</summary>
    internal static readonly string[] EntryFields =
        ["fileId", "profile", "rubricVersion", "band", "criticals"];

    /// <summary>RUBRIC §6's four letters, worst last.</summary>
    internal const string Bands = "ABCD";

    /// <summary>The outcome of one read.</summary>
    /// <param name="Document">The baseline, or null when it could not be read.</param>
    /// <param name="Findings">One line per problem, each naming the file.</param>
    internal sealed record Result(BandBaselineDocument? Document, IReadOnlyList<string> Findings);

    /// <summary>Reads the baseline from the repo.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The document, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        return LoadFrom(RepoLocator.Absolute(repoRoot, RelativePath));
    }

    /// <summary>Reads a baseline from an absolute path. Exposed so a fixture tree can be driven.</summary>
    /// <param name="path">The document.</param>
    /// <returns>The document, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static Result LoadFrom(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!File.Exists(path))
        {
            return Failed("is missing, so FS-13 §4.2 rule 2 has nothing to compare against");
        }

        try
        {
            return Read(File.ReadAllText(path));
        }
        catch (IOException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
    }

    /// <summary>Reads a baseline from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="json">The document.</param>
    /// <returns>The document, or the reasons there is not one.</returns>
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
            return Failed("is not JSON — " + ex.Message);
        }

        using (parsed)
        {
            JsonElement root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failed("is not an object of the documented fields");
            }

            var findings = new List<string>();
            Undeclared(root, TopLevelFields, string.Empty, findings);
            ReadSchemaVersion(root, findings);
            List<BandBaselineEntry> entries = ReadEntries(root, findings);

            return findings.Count > 0
                ? new Result(null, findings)
                : new Result(new BandBaselineDocument(SupportedVersion, Ordered(entries)), []);
        }
    }

    /// <summary>Renders a baseline: indented JSON, LF endings, one trailing newline, rows ordered.</summary>
    /// <param name="document">The baseline.</param>
    /// <returns>The bytes a commit would carry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static string Render(BandBaselineDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var ordered = new BandBaselineDocument(document.SchemaVersion, Ordered(document.Entries));
        return JsonSerializer
            .Serialize(ordered, BandBaselineJson.Context.BandBaselineDocument)
            .Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    /// <summary>The row for one file under one profile, or null when the baseline has none.</summary>
    /// <param name="document">The baseline.</param>
    /// <param name="fileId">The corpus id.</param>
    /// <param name="profile">The FS-13 §2.5 profile.</param>
    /// <returns>The row, or null.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static BandBaselineEntry? Find(BandBaselineDocument document, string fileId, string profile)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fileId);
        ArgumentNullException.ThrowIfNull(profile);

        return document.Entries.FirstOrDefault(entry =>
            string.Equals(entry.FileId, fileId, StringComparison.Ordinal)
            && string.Equals(entry.Profile, profile, StringComparison.Ordinal));
    }

    /// <summary>
    /// The baseline with each replacement written over the row for its own <c>(fileId, profile)</c>,
    /// and appended where there was none.
    /// </summary>
    /// <param name="document">The baseline as it stands.</param>
    /// <param name="replacements">The rows a run's outcome entitles it to write.</param>
    /// <returns>The updated baseline, ordered.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static BandBaselineDocument With(
        BandBaselineDocument document,
        IEnumerable<BandBaselineEntry> replacements)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(replacements);

        var rows = new List<BandBaselineEntry>(document.Entries);
        foreach (BandBaselineEntry replacement in replacements)
        {
            int at = rows.FindIndex(row =>
                string.Equals(row.FileId, replacement.FileId, StringComparison.Ordinal)
                && string.Equals(row.Profile, replacement.Profile, StringComparison.Ordinal));

            if (at < 0)
            {
                rows.Add(replacement);
            }
            else
            {
                rows[at] = replacement;
            }
        }

        return new BandBaselineDocument(document.SchemaVersion, Ordered(rows));
    }

    private static IReadOnlyList<BandBaselineEntry> Ordered(IEnumerable<BandBaselineEntry> entries) =>
    [
        .. entries
            .OrderBy(entry => entry.FileId, StringComparer.Ordinal)
            .ThenBy(entry => entry.Profile, StringComparer.Ordinal),
    ];

    private static Result Failed(string reason) => new(null, [Finding(reason)]);

    private static string Finding(string reason) => RelativePath + " " + reason;

    private static void ReadSchemaVersion(JsonElement root, List<string> findings)
    {
        if (!root.TryGetProperty("schemaVersion", out JsonElement version))
        {
            findings.Add(Finding("declares no 'schemaVersion'"));
            return;
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int value))
        {
            findings.Add(Finding("has a non-numeric 'schemaVersion'"));
            return;
        }

        if (value != SupportedVersion)
        {
            findings.Add(Finding(
                "declares schema version " + value.ToString(CultureInfo.InvariantCulture)
                    + "; this harness reads version "
                    + SupportedVersion.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static List<BandBaselineEntry> ReadEntries(JsonElement root, List<string> findings)
    {
        var entries = new List<BandBaselineEntry>();

        if (!root.TryGetProperty("entries", out JsonElement node))
        {
            findings.Add(Finding("declares no 'entries'"));
            return entries;
        }

        if (node.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Finding("has an 'entries' that is not an array (an empty baseline writes [])"));
            return entries;
        }

        var claimed = new HashSet<string>(StringComparer.Ordinal);
        int position = 0;
        foreach (JsonElement item in node.EnumerateArray())
        {
            position++;
            string at = "entries[" + position.ToString(CultureInfo.InvariantCulture) + "]";

            if (item.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding("has a non-object " + at));
                continue;
            }

            Undeclared(item, EntryFields, at + ".", findings);

            string? fileId = Text(item, "fileId");
            if (fileId is null || !CorpusValidator.IsWellFormedId(fileId))
            {
                findings.Add(Finding(
                    "has an " + at + " whose 'fileId' is not a corpus id of the form PUB-0000"));
                continue;
            }

            // FS-13 §1.6, at the one gate input that is COMMITTED. This file is reviewable, is in a
            // repository that goes public at M2, and a row here names a file by id — which is the
            // per-file row §1.6 forbids everywhere it forbids anything. A confidential band has
            // nowhere to live, and since RE-1274 that sentence needs its second half stated rather
            // than assumed: a band for a CNF- entry CAN now be measured, by `harness score` on the
            // registered machine and into the store. What has not changed is that it cannot be
            // recorded HERE, and that the gate never meets one — `run --nightly` and `rebaseline`
            // read the public tier only, on every machine. Where such a baseline would live is
            // `OPEN-34`; until that is decided this refusal is the whole of the answer.
            if (ConfidentialIsolation.IsConfidentialId(fileId))
            {
                findings.Add(Finding(
                    "records a band for a confidential file at " + at + ". FS-13 §1.6 keeps"
                        + " per-file rows for that tier out of every published document, and this"
                        + " one is committed."));
                continue;
            }

            string? profile = Text(item, "profile");
            if (profile is null)
            {
                findings.Add(Finding("has an " + at + " with no 'profile'"));
                continue;
            }

            if (!claimed.Add(fileId + " " + profile))
            {
                findings.Add(Finding(
                    "records " + fileId + " under " + profile + " twice; FS-13 §4.2 rule 2's key"
                        + " admits one band per file and profile"));
                continue;
            }

            string? rubricVersion = Text(item, "rubricVersion");
            if (rubricVersion is null || !RubricDocument.IsVersion(rubricVersion))
            {
                findings.Add(Finding(
                    "has an " + at + " whose 'rubricVersion' is not a dotted run of digits"));
                continue;
            }

            string? band = Text(item, "band");
            if (band is null || band.Length != 1 || !Bands.Contains(band[0], StringComparison.Ordinal))
            {
                findings.Add(Finding(
                    "has an " + at + " whose 'band' is not one of " + string.Join(" | ", Bands.ToCharArray())));
                continue;
            }

            if (!item.TryGetProperty("criticals", out JsonElement criticals)
                || criticals.ValueKind != JsonValueKind.Number
                || !criticals.TryGetInt32(out int count)
                || count < 0)
            {
                findings.Add(Finding("has an " + at + " whose 'criticals' is not a count"));
                continue;
            }

            // RUBRIC §6 derives the letter from the counts, so a row stating both can state them
            // inconsistently — and a D with no CRITICAL, or an A with one, is a baseline that would
            // make every later comparison meaningless in a direction nobody could predict.
            if ((band[0] == 'D') != (count > 0))
            {
                findings.Add(Finding(
                    "has an " + at + " recording band " + band + " with "
                        + count.ToString(CultureInfo.InvariantCulture) + " CRITICAL findings; RUBRIC"
                        + " §6 makes band D exactly the files with at least one"));
                continue;
            }

            entries.Add(new BandBaselineEntry(fileId, profile, rubricVersion, band[0], count));
        }

        return entries;
    }

    private static void Undeclared(
        JsonElement element,
        string[] declared,
        string prefix,
        List<string> findings)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!declared.Contains(property.Name, StringComparer.Ordinal))
            {
                findings.Add(Finding(
                    "declares '" + prefix + property.Name + "', which is not one of "
                        + string.Join(", ", declared)));
            }
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
