using System.Globalization;
using System.Text;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §2.2 rule 1's operating loop, driven against a fake rig: "One workbook at a time per VM;
/// 300 s timeout per file; on timeout kill <c>EXCEL.EXE</c>, retry once, then record HRN001 and
/// continue."
/// </summary>
/// <remarks>
/// Each clause of that sentence is a separate assertion below, because each is separately
/// falsifiable and the whole rule is what makes an unattended overnight corpus export possible: a
/// runner that stopped at the first bad workbook turns one corrupt file into a corpus with no
/// oracles at all, and a rig session costs a day to repeat.
/// </remarks>
public sealed class ExportRunTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "orx-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

    [Fact]
    public void A_clean_export_writes_the_pdf_and_the_sidecar_beside_it()
    {
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        result.Exported.ShouldBe(["PUB-0001"]);
        result.Failed.ShouldBeEmpty();
        result.Diagnostics.ShouldBeEmpty();
        File.Exists(Path.Combine(_root, "tree", "PUB-0001.pdf")).ShouldBeTrue();
        File.Exists(Path.Combine(_root, "tree", "PUB-0001.oracle.json")).ShouldBeTrue();
    }

    [Fact]
    public void The_sidecar_records_the_bytes_that_were_actually_exported()
    {
        // FS-13 §2.2 rule 3's fields, and the two hashes are of the files on disk rather than of
        // anything a caller passed in: a sidecar is the only thing tying a PDF to the build and the
        // machine that produced it, so a hash copied from meta.yaml would survive the export having
        // written something else entirely.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);

        Run(rig, Item("PUB-0001"));

        OracleRecord record = Read("PUB-0001");
        record.CorpusId.ShouldBe("PUB-0001");
        record.ExcelBuild.ShouldBe(TestRepo.PinnedBuild);
        record.Channel.ShouldBe(TestRepo.PinnedChannel);
        record.Machine.ShouldBe(TestRepo.State.MachineName);
        record.FontListHash.ShouldBe(TestRepo.State.FontListHash);
        record.ResolvedPaletteHash.ShouldBe(TestRepo.State.ResolvedPaletteHash);
        record.ExportedAtUtc.ShouldBe(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero));

        record.Sha256OfInput.ShouldBe(
            TestRepo.Sha256(File.ReadAllBytes(Path.Combine(_root, "corpus", "PUB-0001.xlsx"))));
        record.Sha256OfPdf.ShouldBe(
            TestRepo.Sha256(File.ReadAllBytes(Path.Combine(_root, "tree", "PUB-0001.pdf"))));
    }

    [Fact]
    public void A_timeout_restarts_excel_and_retries_exactly_once()
    {
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut, ScriptedAttempt.Exported);

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        rig.Calls.ShouldBe(["export PUB-0001", "restart", "export PUB-0001"]);
        result.Exported.ShouldBe(["PUB-0001"]);
        result.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_second_timeout_records_HRN001_and_kills_the_host_again()
    {
        // "then record HRN001 and continue" — and the second kill, because an Excel that hung twice
        // still holds this workbook's handle and the next file would inherit it.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut, ScriptedAttempt.TimedOut);

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        rig.Calls.ShouldBe(["export PUB-0001", "restart", "export PUB-0001", "restart"]);
        result.Exported.ShouldBeEmpty();
        result.Failed.ShouldBe(["PUB-0001"]);

        HarnessDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.Id.ShouldBe("HRN001");
        diagnostic.IsError.ShouldBeTrue();
        diagnostic.Line.ShouldStartWith("HRN001: Oracle export failed for PUB-0001: timed out twice");
        File.Exists(Path.Combine(_root, "tree", "PUB-0001.oracle.json")).ShouldBeFalse();
    }

    [Fact]
    public void A_refusal_is_not_retried()
    {
        // FS-13 attaches the retry to a TIMEOUT, and HRN001's own "When" column reads "throws or
        // times out twice". A workbook Excel refuses to open refuses identically the second time;
        // retrying it would spend another 300 s per file across a corpus to learn nothing.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Failed("We found a problem with some content"));

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        rig.Calls.ShouldBe(["export PUB-0001"]);
        result.Failed.ShouldBe(["PUB-0001"]);
        result.Diagnostics.ShouldHaveSingleItem().Line.ShouldBe(
            "HRN001: Oracle export failed for PUB-0001: We found a problem with some content");
    }

    [Fact]
    public void A_failed_file_does_not_stop_the_run()
    {
        // "record HRN001 and continue". The clause that makes an unattended overnight export
        // possible, and the one whose absence would be invisible on a corpus where nothing fails.
        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Failed("refused"),
            ScriptedAttempt.Exported,
            ScriptedAttempt.TimedOut,
            ScriptedAttempt.TimedOut,
            ScriptedAttempt.Exported);

        ExportRunResult result = Run(
            rig,
            Item("PUB-0001"),
            Item("PUB-0002"),
            Item("PUB-0003"),
            Item("PUB-0004"));

        result.Exported.ShouldBe(["PUB-0002", "PUB-0004"]);
        result.Failed.ShouldBe(["PUB-0001", "PUB-0003"]);
        result.Diagnostics.Select(diagnostic => diagnostic.Code.Id).ShouldBe(["HRN001", "HRN001"]);
    }

    [Fact]
    public void One_workbook_at_a_time_in_corpus_order()
    {
        // §2.2 rule 1's first clause. Excel COM is single-instance and single-session on the rig
        // (§2.1), so the ordering is not a preference: two exports in flight would be two workbooks
        // open in one Application.
        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Exported,
            ScriptedAttempt.Exported,
            ScriptedAttempt.Exported);

        Run(rig, Item("PUB-0001"), Item("PUB-0002"), Item("PUB-0003"));

        rig.Calls.ShouldBe(["export PUB-0001", "export PUB-0002", "export PUB-0003"]);
    }

    [Fact]
    public void An_export_that_wrote_nothing_is_a_failure_rather_than_a_baseline()
    {
        // Excel can return without throwing and without having written a file. Recorded as HRN001
        // rather than as an export, because the alternative is a sidecar whose sha256OfPdf is the
        // hash of a file that is not there — and a backlog that reports the id as done forever.
        using var rig = new FakeRig(
            TestRepo.State,
            new ScriptedAttempt(ExportOutcome.Exported, "", WritesPdf: false));

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        result.Failed.ShouldBe(["PUB-0001"]);
        result.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("without writing PUB-0001.pdf");
    }

    [Fact]
    public void A_stale_pdf_is_cleared_before_the_attempt_that_would_replace_it()
    {
        // ExportAsFixedFormat leaves a partial file behind when it dies mid-write. Hashing whatever
        // is on disk afterwards would attribute a truncated PDF to a build, so the destination is
        // cleared first and a failed attempt leaves nothing behind to be mistaken for one.
        Directory.CreateDirectory(Path.Combine(_root, "tree"));
        File.WriteAllBytes(Path.Combine(_root, "tree", "PUB-0001.pdf"), Encoding.UTF8.GetBytes("stale"));

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Failed("refused"));

        Run(rig, Item("PUB-0001"));

        File.Exists(Path.Combine(_root, "tree", "PUB-0001.pdf")).ShouldBeFalse();
    }

    [Fact]
    public void A_rig_that_will_not_restart_fails_the_file_rather_than_the_process()
    {
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut) { RestartsBeforeFailure = 0 };

        ExportRunResult result = Run(rig, Item("PUB-0001"));

        result.Failed.ShouldBe(["PUB-0001"]);
        result.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("could not be restarted");
        rig.Calls.ShouldBe(["export PUB-0001", "restart"]);
    }

    [Fact]
    public void The_pinned_timeout_is_the_three_hundred_seconds_the_FS_states()
    {
        PinnedExportSettings.Timeout.ShouldBe(TimeSpan.FromSeconds(300));
    }

    [Fact]
    public void An_empty_queue_is_a_run_that_did_nothing_and_says_nothing()
    {
        using var rig = new FakeRig(TestRepo.State);

        ExportRunResult result = ExportRun.Execute(
            [],
            rig,
            TestRepo.Baseline,
            new FixedClock(DateTimeOffset.UnixEpoch),
            PinnedExportSettings.Timeout);

        result.Exported.ShouldBeEmpty();
        result.Failed.ShouldBeEmpty();
        result.Diagnostics.ShouldBeEmpty();
        rig.Calls.ShouldBeEmpty();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static ExportRunResult Run(IOracleRig rig, params ExportItem[] queue) =>
        ExportRun.Execute(
            queue,
            rig,
            TestRepo.Baseline,
            new FixedClock(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero)),
            PinnedExportSettings.Timeout);

    private ExportItem Item(string id)
    {
        string corpus = Path.Combine(_root, "corpus");
        Directory.CreateDirectory(corpus);

        string workbook = Path.Combine(corpus, id + ".xlsx");
        File.WriteAllBytes(workbook, Encoding.UTF8.GetBytes("workbook bytes for " + id));

        return new ExportItem(
            id,
            "public/" + id,
            workbook,
            Path.Combine(_root, "tree", id + ".pdf"),
            Path.Combine(_root, "tree", id + ".oracle.json"));
    }

    private OracleRecord Read(string id)
    {
        string json = File.ReadAllText(Path.Combine(_root, "tree", id + ".oracle.json"));
        OracleRecord.TryRead(json, out OracleRecord? record, out string? reason)
            .ShouldBeTrue(reason);
        return record!;
    }
}
