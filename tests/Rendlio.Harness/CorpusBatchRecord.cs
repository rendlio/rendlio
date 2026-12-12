using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness;

/// <summary>One tag of a batch entry, as the committed record states it.</summary>
/// <param name="FeatureId">The registry id written into the sidecar.</param>
/// <param name="Markers">The literal constructs in the workbook that justify writing it.</param>
internal sealed record CorpusRecordTag(string FeatureId, IReadOnlyList<string> Markers);

/// <summary>One entry of the batch, as the committed record states it.</summary>
/// <param name="Id">The corpus id.</param>
/// <param name="Title">The sidecar title.</param>
/// <param name="Workbook">Which of FS-13 §1.2's two spellings the entry holds.</param>
/// <param name="Sha256">The workbook bytes, hashed — the sidecar's pin.</param>
/// <param name="Bytes">Its length.</param>
/// <param name="SizeClass">The §1.4 band.</param>
/// <param name="Locale">BCP-47.</param>
/// <param name="Smoke">Whether the entry is in the §4.1 smoke set.</param>
/// <param name="Features">The sidecar's <c>features</c> list, ordinal.</param>
/// <param name="Tags">The same ids with their evidence.</param>
/// <param name="Notes">The sidecar's <c>notes</c>.</param>
internal sealed record CorpusRecordEntry(
    string Id,
    string Title,
    string Workbook,
    string Sha256,
    long Bytes,
    string SizeClass,
    string Locale,
    bool Smoke,
    IReadOnlyList<string> Features,
    IReadOnlyList<CorpusRecordTag> Tags,
    string Notes);

/// <summary>One row of the smoke set, as the committed record states it.</summary>
/// <param name="Id">The corpus id, from either batch.</param>
/// <param name="Area">The feature area this pick covers.</param>
/// <param name="Reason">FS-13 §4.1's justification, one line.</param>
internal sealed record CorpusRecordSmoke(string Id, string Area, string Reason);

/// <summary>
/// The record of the synthetic batch — <c>gap-batch-2.json</c>, an unpublished corpus-intake record.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="Batch">The batch's name.</param>
/// <param name="AddedDate">The <c>addedDate</c> every sidecar in it carries.</param>
/// <param name="Origin">The <c>source.origin</c> every sidecar in it carries.</param>
/// <param name="Entries">Every entry, in id order.</param>
/// <param name="SmokeSet">The FS-13 §4.1 selection over the whole public mirror, in id order.</param>
internal sealed record CorpusRecord(
    int SchemaVersion,
    string Batch,
    string AddedDate,
    string Origin,
    IReadOnlyList<CorpusRecordEntry> Entries,
    IReadOnlyList<CorpusRecordSmoke> SmokeSet);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    NewLine = "\n")]
[JsonSerializable(typeof(CorpusRecord))]
internal sealed partial class CorpusRecordJson : JsonSerializerContext;

/// <summary>
/// Renders the batch record, and says where the mirror and the record live.
/// </summary>
/// <remarks>
/// <para><strong>Why a committed record at all.</strong> <c>corpus/</c> is git-ignored (FS-13
/// §1.1), so the mirror is not evidence of anything a later run can check. What is committed is
/// this document: for every entry, the bytes' SHA-256, the size class, the locale, the tags and the
/// construct behind each tag, plus the smoke selection over both batches. A run that rebuilds the
/// mirror can be held to it, and a generator that drifts from it reds
/// <see cref="CorpusBatchRegeneration"/>.</para>
/// <para>It is the same shape the Apache POI batch's <c>poi-batch-1.json</c> has, for the same
/// reason.</para>
/// </remarks>
internal static class CorpusBatchRecord
{
    /// <summary>Schema version of the record document.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The batch's name, as the record and the summary both call it.</summary>
    internal const string BatchName = "synthetic-gap-closure";

    /// <summary>The record's file name.</summary>
    internal const string RecordFileName = "gap-batch-2.json";

    /// <summary>
    /// Absolute path of the record. It is an unpublished corpus-intake record this repository does
    /// not carry, so the path is resolved through <see cref="HarnessFixturePaths.CorpusIntakeRecord"/>.
    /// </summary>
    internal static string RecordPath => HarnessFixturePaths.CorpusIntakeRecord(RecordFileName);

    /// <summary>
    /// Absolute path of the public tier of the local corpus mirror.
    /// </summary>
    /// <remarks>
    /// <c>corpus</c> is <c>paths.corpus</c> in <c>spec/harness-config.yaml</c> and <c>public</c> is
    /// FS-13 §1.2's tier directory. Repo-relative, because the writer only ever fills this
    /// machine's mirror; the blob container is the operator's step.
    /// </remarks>
    internal static string MirrorPath => Path.Combine(HarnessFixturePaths.Root, "corpus", "public");

    /// <summary>Builds the record from the batch.</summary>
    /// <returns>The document.</returns>
    internal static CorpusRecord Build()
    {
        var entries = new List<CorpusRecordEntry>();
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            byte[] workbook = CorpusBatch.Workbook(entry.Id);
            entries.Add(new CorpusRecordEntry(
                entry.Id,
                entry.Title,
                entry.WorkbookFileName,
                CorpusBatch.Sha256(workbook),
                workbook.LongLength,
                CorpusBatch.SizeBand(workbook.LongLength),
                entry.Locale,
                CorpusBatch.SmokeIds.Contains(entry.Id, StringComparer.Ordinal),
                entry.Features,
                [.. entry.Tags
                    .OrderBy(tag => tag.FeatureId, StringComparer.Ordinal)
                    .Select(tag => new CorpusRecordTag(tag.FeatureId, tag.Markers))],
                entry.Notes));
        }

        return new CorpusRecord(
            SchemaVersion,
            BatchName,
            CorpusBatch.AddedDate,
            CorpusBatch.Origin,
            entries,
            [.. CorpusBatch.SmokeSet
                .OrderBy(pick => pick.Id, StringComparer.Ordinal)
                .Select(pick => new CorpusRecordSmoke(pick.Id, pick.Area, pick.Reason))]);
    }

    /// <summary>Renders the record.</summary>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    internal static string Render() =>
        JsonSerializer.Serialize(Build(), CorpusRecordJson.Default.CorpusRecord)
            .Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";

    /// <summary>Writes a text file as this repo's format gate requires: UTF-8, no BOM, LF.</summary>
    /// <param name="path">Where to write.</param>
    /// <param name="text">What to write; already LF-terminated.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static void WriteText(string path, string text)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(text);

        File.WriteAllBytes(
            path,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
    }
}
