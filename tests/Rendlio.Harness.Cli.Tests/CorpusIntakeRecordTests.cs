using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The committed records of an FS-13 §1.5 intake batch, held against the two things they claim
/// agreement with: the feature registry rule 3 checks a tag against, and the workbook spellings the
/// scanner looks for.
/// </summary>
/// <remarks>
/// <para><strong>Why a test reads a document here.</strong> Rule 3 — every <c>features</c> entry
/// exists in <c>spec/features.yaml</c> — is enforced by <c>harness validate</c> over a corpus tree,
/// and the corpus is not in this repository and never will be (§1.1). A batch is staged into a
/// git-ignored local mirror, so the batch's corpus-intake record is the only
/// surviving evidence of which tags were written — and it is evidence nothing else re-reads:
/// <c>gen-features</c>' REG001 reference scan covers <c>docs/**/*.md</c> and <c>spec/**/*.json</c>,
/// but not <c>docs/**/*.json</c>, which is the shape every machine-readable record here has.</para>
/// <para><strong>What rots without it.</strong> The registry keeps moving and a record does not. An
/// id renamed out from under one leaves a batch claiming a tag nobody declares, and a coverage gap
/// list that sends whoever closes it after an id that no longer exists.</para>
/// <para>Every <c>*.json</c> in the directory is read and each field is taken where it appears, so a
/// later batch's record is covered by being written in the same shape rather than by anyone
/// remembering to extend this file. The self-checks below are what stop that tolerance from turning
/// a shape nobody recognises into a green run over nothing.</para>
/// <para>The corpus-intake records are the maintainers' unpublished notes and this repository does
/// not carry them, so both tests are skipped here; <c>RENDLIO_CORPUS_INTAKE_DIR</c> names the
/// directory that holds them where they are available.</para>
/// </remarks>
public sealed class CorpusIntakeRecordTests
{
    /// <summary>Why both tests are skipped in this repository.</summary>
    private const string UnpublishedRecordsSkip =
        "Reads the unpublished corpus-intake records, which this repository does not carry.";

    /// <summary>The intake records, as JSON text, in ordinal file-name order.</summary>
    private static string[] Records()
    {
        string directory = Environment.GetEnvironmentVariable("RENDLIO_CORPUS_INTAKE_DIR")
            ?? throw new InvalidOperationException(
                "RENDLIO_CORPUS_INTAKE_DIR is not set. The corpus-intake records are unpublished "
                    + "and this repository does not carry them.");

        Directory.Exists(directory).ShouldBeTrue(
            "RENDLIO_CORPUS_INTAKE_DIR names the machine-readable record of every intake batch. "
                + "If it moved, this suite has to move with it rather than quietly stop looking.");

        string[] records =
        [
            .. Directory.EnumerateFiles(directory, "*.json")
                .Order(StringComparer.Ordinal)
                .Select(File.ReadAllText),
        ];

        records.ShouldNotBeEmpty("a batch record directory with no record in it is a lost batch.");
        return records;
    }

    /// <summary>The array-valued property's string items, where the property is there.</summary>
    /// <param name="owner">The object to read.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The strings, or empty when the property is absent or is not an array of them.</returns>
    private static IEnumerable<string> Strings(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object
            && owner.TryGetProperty(property, out JsonElement value)
            && value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!)
                : [];

    /// <summary>The named property, or a default element when it is absent or the wrong kind.</summary>
    /// <param name="owner">The object to read.</param>
    /// <param name="property">The property name.</param>
    /// <param name="kind">The kind the property must have.</param>
    /// <returns>The property, or <c>default</c> — whose <c>ValueKind</c> is <c>Undefined</c>.</returns>
    private static JsonElement Member(JsonElement owner, string property, JsonValueKind kind) =>
        owner.ValueKind == JsonValueKind.Object
            && owner.TryGetProperty(property, out JsonElement value)
            && value.ValueKind == kind
                ? value
                : default;

    [Fact(Skip = UnpublishedRecordsSkip)]
    public void Every_feature_tag_an_intake_record_names_is_an_id_the_registry_declares()
    {
        IReadOnlySet<string> ids = FeatureRegistry.Load(TestCorpus.RepoRoot).Ids.ShouldNotBeNull(
            "spec/features.yaml does not load — run gen-features validate. Rule 3 cannot be applied "
                + "until it does, and neither can this.");

        // Kept apart because they are two different claims. `featureTagCounts` is the set of tags
        // that reached a sidecar; `tagRules` is the vocabulary the tagging could have written,
        // including the rules no workbook in the batch matched.
        var written = new SortedSet<string>(StringComparer.Ordinal);
        var writable = new SortedSet<string>(StringComparer.Ordinal);

        foreach (string json in Records())
        {
            using var document = JsonDocument.Parse(json);

            JsonElement counts = Member(document.RootElement, "featureTagCounts", JsonValueKind.Object);
            if (counts.ValueKind == JsonValueKind.Object)
            {
                written.UnionWith(counts.EnumerateObject().Select(tag => tag.Name));
            }

            JsonElement rules = Member(document.RootElement, "tagRules", JsonValueKind.Array);
            if (rules.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement rule in rules.EnumerateArray())
                {
                    writable.UnionWith(Strings(rule, "features"));
                }
            }
        }

        // Self-check: a read that found nothing would make every assertion below pass on an empty
        // set, which is the failure mode a document-reading census has instead of a red.
        written.Count.ShouldBeGreaterThan(100);

        // The rules that never fired are the half of the vocabulary no other evidence covers at all.
        // A tag that reached a sidecar was checked against rule 3 the moment `harness validate` ran
        // over the mirror; a tag whose rule matched no workbook in the batch was checked by nothing,
        // and is the one that would be carried into the next batch misspelled.
        writable.Except(written, StringComparer.Ordinal).ShouldNotBeEmpty(
            "tagRules is meant to be the wider vocabulary. If it no longer names ids beyond the ones "
                + "that fired, this test has stopped covering the only ids nothing else checks.");

        string[] unregistered =
        [
            .. written.Union(writable, StringComparer.Ordinal)
                .Where(id => !ids.Contains(id))
                .Order(StringComparer.Ordinal),
        ];

        unregistered.ShouldBeEmpty(
            "An intake record names feature ids spec/features.yaml does not declare. FS-13 §1.3 rule "
                + "3 rejects such a tag (HRN006) and FS-13 contributes no F-* rows itself, so either "
                + "a registry entry was renamed or removed under a record that still cites it — fix "
                + "the record and the gap list derived from it — or a tag was invented, which rule 3 "
                + "forbids outright.");
    }

    [Fact(Skip = UnpublishedRecordsSkip)]
    public void Every_workbook_an_intake_record_names_is_a_spelling_the_scanner_looks_for()
    {
        // The mirror an entry was staged into is git-ignored, so the record's `workbook` field is the
        // only committed statement of which of §1.2's two spellings each entry holds. It has to name
        // a file CorpusScanner would find: a record naming a third spelling describes a mirror that
        // `harness validate` reports as HRN005 for a workbook sitting right there.
        var spellings = new List<string>();

        foreach (string json in Records())
        {
            using var document = JsonDocument.Parse(json);

            JsonElement entries = Member(document.RootElement, "entries", JsonValueKind.Array);
            if (entries.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement entry in entries.EnumerateArray())
            {
                JsonElement workbook = Member(entry, "workbook", JsonValueKind.String);
                if (workbook.ValueKind == JsonValueKind.String)
                {
                    spellings.Add(workbook.GetString()!);
                }
            }
        }

        spellings.Count.ShouldBeGreaterThan(100);

        string[] unknown =
        [
            .. spellings.Distinct(StringComparer.Ordinal)
                .Where(name => !CorpusScanner.WorkbookFileNames.Contains(name, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        unknown.ShouldBeEmpty(
            "An intake record stages a workbook under a name CorpusScanner does not look for, so the "
                + "entry it describes cannot be validated, taken in or exported (FS-13 §1.2).");

        // Both spellings occur, which is the whole reason there are two. RE-663's first batch carried
        // 14 macro-enabled workbooks against 314 plain ones; a record that had only ever seen
        // workbook.xlsx would leave the .xlsm half of LocateWorkbook covered by unit tests alone.
        string[] absent =
        [
            .. CorpusScanner.WorkbookFileNames
                .Where(name => !spellings.Contains(name, StringComparer.Ordinal)),
        ];

        absent.ShouldBeEmpty(
            "No committed intake record stages a workbook under this spelling, so nothing here says "
                + "the corpus has ever held one.");
    }
}
