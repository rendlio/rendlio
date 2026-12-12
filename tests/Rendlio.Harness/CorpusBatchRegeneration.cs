using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// The writer for the synthetic corpus batch and the guard that keeps the committed record honest.
/// </summary>
/// <remarks>
/// <para>It writes nothing unless <c>RENDLIO_WRITE_CORPUS=1</c> is set. Same contract as
/// <see cref="HarnessFixtureRegeneration"/>, and a switch of its own rather than that one's,
/// because the destination is different in kind: the fixture writer touches committed bytes under
/// <c>spec/fixtures/</c>, and this one fills the git-ignored mirror at <c>corpus/public/</c>
/// (FS-13 §1.1) with thirty-two workbooks and their sidecars.</para>
/// <code>RENDLIO_WRITE_CORPUS=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration</code>
/// <para>Then re-run the gates the batch is measured by — <c>harness validate</c>,
/// <c>harness intake</c>, <c>harness coverage</c> — and refresh the batch summary among the
/// unpublished corpus-intake records with what they said. The record itself is written to the
/// directory <c>RENDLIO_CORPUS_INTAKE_DIR</c> names; this repository does not carry it.</para>
/// </remarks>
public sealed class CorpusBatchRegeneration
{
    /// <summary>
    /// Fills the mirror and rewrites the committed record, when asked.
    /// </summary>
    [Fact]
    public void Writes_the_mirror_only_when_asked()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable(CorpusBatch.WriteSwitch),
                "1",
                StringComparison.Ordinal))
        {
            // The default path asserts the half that needs no mirror: every entry has a plan, and
            // building it yields a package. A worktree that has never run the writer is the normal
            // case — the mirror is not in git — so its absence must never be a failure.
            foreach (CorpusBatchEntry entry in CorpusBatch.All)
            {
                CorpusBatch.Workbook(entry.Id).Length.ShouldBeGreaterThan(0, entry.Id);
            }

            return;
        }

        Directory.CreateDirectory(CorpusBatchRecord.MirrorPath);
        foreach (CorpusBatchEntry entry in CorpusBatch.All)
        {
            string directory = Path.Combine(CorpusBatchRecord.MirrorPath, entry.Id);
            Directory.CreateDirectory(directory);

            byte[] workbook = CorpusBatch.Workbook(entry.Id);
            File.WriteAllBytes(Path.Combine(directory, entry.WorkbookFileName), workbook);

            // FS-13 §1.2: an entry holds exactly one workbook. A rerun after a spelling changed
            // would otherwise leave both, which is HRN005 under §1.2's own rule.
            string other = entry.MacroEnabled ? "workbook.xlsx" : "workbook.xlsm";
            File.Delete(Path.Combine(directory, other));

            CorpusBatchRecord.WriteText(
                Path.Combine(directory, "meta.yaml"),
                CorpusBatch.Sidecar(entry, workbook));
        }

        CorpusBatchRecord.WriteText(CorpusBatchRecord.RecordPath, CorpusBatchRecord.Render());
    }

    /// <summary>
    /// The committed record is what the generator writes.
    /// </summary>
    /// <remarks>
    /// Without this the record could drift from the batch it describes, and the only run that would
    /// notice is the one that overwrites the evidence. It is also the only thing standing between a
    /// silent change to a workbook's bytes and a sidecar still pinning the old SHA-256, because the
    /// sidecars themselves are not in git.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_committed_record_is_what_the_generator_writes()
    {
        File.Exists(CorpusBatchRecord.RecordPath)
            .ShouldBeTrue(CorpusBatchRecord.RecordFileName + " is missing.");

        string committed = File.ReadAllText(CorpusBatchRecord.RecordPath)
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        committed.ShouldBe(CorpusBatchRecord.Render(), CorpusBatchRecord.RecordFileName);
    }

    /// <summary>
    /// The record is written the way this repo's format gate requires: UTF-8 with no BOM, LF
    /// endings, one final newline, no trailing whitespace.
    /// </summary>
    /// <remarks>
    /// <c>dotnet format --verify-no-changes</c> only reads files a project contains, and the record
    /// is in no project — so the gate that would catch a CRLF here does not run. This is that gate.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_committed_record_is_written_the_way_the_repo_writes_text()
    {
        byte[] bytes = File.ReadAllBytes(CorpusBatchRecord.RecordPath);

        bytes.Length.ShouldBeGreaterThan(3);
        (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBeFalse("UTF-8 BOM");
        bytes.ShouldNotContain((byte)'\r', "CR");
        bytes[^1].ShouldBe((byte)'\n', "final newline");

        foreach ((string line, int number) in File.ReadAllLines(CorpusBatchRecord.RecordPath)
            .Select(static (line, index) => (line, index + 1)))
        {
            line.ShouldBe(
                line.TrimEnd(),
                "trailing whitespace on line " + number.ToString(CultureInfo.InvariantCulture));
        }
    }
}
