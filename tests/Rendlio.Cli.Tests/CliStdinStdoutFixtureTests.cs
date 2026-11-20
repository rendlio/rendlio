using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-stdin-stdout</c> — FS-10 §2's <c>-</c> on both sides of a conversion.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's README carries the row table, and every row of it is live. The input side: the
/// bytes are staged into the FS-10 §2 guarded temp file under the FS-12 §5 ceiling, walked from
/// there, and identified for FS-09 §2 with no <c>fileName</c> — the one case §2 omits it by design.
/// The output side: <c>-o -</c> is FS-12 §10.5's <c>WriteBuffered</c>, so the document is buffered
/// whole and emitted from the commit onto the stream <see cref="CliHost.StandardOutput"/> hands
/// over, and stdout carries exactly those bytes and nothing else. Rows 10–12 compare document
/// bytes and went live with RE-992; the three that spawn the binary for them are
/// <see cref="A_piped_run_and_a_file_run_of_one_workbook_are_byte_identical"/>,
/// <see cref="Standard_output_carries_exactly_the_documents_bytes"/> and
/// <see cref="A_warning_heavy_conversion_to_standard_output_still_yields_a_clean_document"/>.
/// </para>
/// <para>
/// <b>Two ways of running, and the split is not a preference.</b> A row about a report object or a
/// source tree runs in process. A row about what the operating system saw — bytes on a stream, the
/// exit code, a real pipe reaching the real <c>Console.OpenStandardInput</c> — spawns the built
/// binary, because an in-process host handing itself a <see cref="MemoryStream"/> would pass with
/// the wiring cut.
/// </para>
/// <para>
/// <b>Every in-process row stages into a directory of its own.</b> The real
/// <see cref="CliHost.StdinStagingPath"/> is per-process (FS-10 OPEN-17), and one test host runs
/// this class beside every other in the assembly: two piped runs sharing that path would meet on a
/// <see cref="FileShare.None"/> handle and one of them would report a staging failure instead of
/// what it was measuring. <see cref="Staging"/> is the scratch directory that avoids it, and it is
/// also what makes "the staging file is gone afterwards" a statement about an empty directory
/// rather than about a name somebody remembered to check.
/// </para>
/// </remarks>
public sealed partial class CliStdinStdoutFixtureTests
{
    /// <summary>The fixture, as FS-00 §7 spells a fixture id.</summary>
    private const string Fixture = "PARSE/cli-stdin-stdout";

    /// <summary>The fixture whose bytes these are, and whose ledger row carries the probe.</summary>
    private const string Source = "PARSE/cli-exitcodes-ladder";

    /// <summary>
    /// A container this engine <b>accepts</b>, for the two rows that need the staged bytes read past
    /// FS-01 §1.1's sniff.
    /// </summary>
    /// <remarks>
    /// This fixture's own input is deliberately not one — its 75 bytes are ASCII prose, so every
    /// other piped row here ends at the sniff and the staging file is never read beyond its first
    /// four bytes. Borrowed rather than copied: rows 13 and 14 assert what the CLI does with bytes
    /// on their way in and read no cell, so they need a container and not a particular one, and a
    /// second copy of a workbook would owe <c>spec/excel-verdicts.json</c> a second row for bytes
    /// already carrying a verdict. <c>StreamDisciplineTests</c> already names this same fixture "an
    /// input the engine accepts".
    /// </remarks>
    private const string WorkbookSource = "PARSE/workbook-sheets";

    /// <summary>FS-10 §4 row 3 — invalid input. No output.</summary>
    private const int InvalidInput = 3;

    /// <summary>FS-10 §4 row 4 — resource limit. Partial outputs deleted.</summary>
    private const int ResourceLimit = 4;

    /// <summary>
    /// FS-10 §4 row 1 — output written, and the report has warnings. Every converting row here gets
    /// it, because each source carries a <c>warn</c> entry or an approximated feature, which FS-09
    /// entry above <c>success</c>.
    /// </summary>
    private const int Warnings = 1;

    /// <summary>
    /// A workbook that renders, for the three rows that compare document bytes — the one
    /// <c>PDF/workbook-to-pdf</c> converts, whose whole subject is that a workbook reaches the
    /// emitter.
    /// </summary>
    /// <remarks>
    /// Borrowed rather than copied, for the reason <see cref="WorkbookSource"/> is: these rows are
    /// about what the CLI does with the bytes on either side of a conversion and read no cell, so
    /// they need <em>a</em> workbook that renders rather than a particular one, and a second copy
    /// would owe <c>spec/excel-verdicts.json</c> a second row for bytes already carrying a verdict.
    /// </remarks>
    private const string RenderingSource = "PDF/workbook-to-pdf";

    /// <summary>
    /// A workbook whose conversion has the most to say, for row 12: a metric font substitution
    /// (W5002), an unknown paper code (W3001), and four pages.
    /// </summary>
    private const string WarningHeavySource = "PNG/workbook-to-png";

    /// <summary>ISO 32000-1's first bytes, which FS-07 §7's <c>Pdf17</c> profile writes.</summary>
    private const string PdfHeader = "%PDF-";

    /// <summary>ISO 32000-1's last bytes.</summary>
    private const string PdfTrailer = "%%EOF\n";

    /// <summary>
    /// An <c>RENDLIO_MAX_FILE_SIZE</c> far below the fixture's 75 bytes, so the ceiling is crossed
    /// while the bytes are still buffering rather than after they are all on disk. Load-independent
    /// for the reason the ladder's memory cap is: the margin is a factor, not a race.
    /// </summary>
    private const long SmallCeiling = 10;

    /// <summary>The last character of ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5).</summary>
    private const byte LastAscii = 0x7F;

    /// <summary>How long <see cref="WaitFor"/> sleeps between polls, in milliseconds.</summary>
    /// <remarks>
    /// Short enough that the killed-process row costs milliseconds when it passes, and the
    /// deadline it polls to is <see cref="CliBinary.PatienceMilliseconds"/> — the same one every
    /// spawned row in this assembly already waits on — so a genuine leftover fails rather than
    /// hanging the assembly.
    /// </remarks>
    private const int PollMilliseconds = 15;

    [Fact]
    public void The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        // Row 0 of the ledger's bargain: only a probe run against desktop Excel can write an
        // observed verdict (spec/fixtures/README.md §4), so this fixture reuses bytes that already
        // have one. One sha256 stands for two paths in spec/excel-verdicts.json, and the day either
        // file is regenerated the ledger's hash stops describing one of them — this is the named
        // test that says so, rather than XLV032 on a file nobody touched.
        Convert.ToHexStringLower(SHA256.HashData(Bytes)).ShouldBe(
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(CliTestPaths.FixtureInput(Source)))),
            $"'{Fixture}/input.xlsx' and '{Source}/input.xlsx' are one file under two names, and "
            + "spec/excel-verdicts.json gives them one hash. One of the two has been regenerated.");
    }

    [Fact]
    public void Standard_input_is_read_staged_and_walked_to_a_verdict()
    {
        // Row 1. `-` is no longer refused as a surface this build does not carry: the bytes are
        // staged and the run reaches the engine's own verdict on them, which for these bytes is
        // FS-01 §1.1's sniff — W1001, exit 3. What this row pins is that the refusal is the
        // *engine's* and not the CLI's: a build that still refused the stream would also exit 3.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(staging.Host(Bytes), "-", "-o", "-");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "the piped bytes reached FS-01 §1.1's file-identity sniff, so the refusal names W1001. "
            + "A refusal of the stream itself would exit 3 too and say nothing about the content.");

        diagnostics.ShouldNotContain(
            "not available in this build",
            Case.Sensitive,
            "FS-10 §2's stdin half is implemented; the interim refusal it replaced must be gone.");
    }

    [Fact]
    public void A_piped_workbook_the_engine_accepts_is_walked_past_the_sniff_to_the_file_runs_verdict()
    {
        // Row 13. Every other piped row on this branch pipes bytes that die at FS-01 §1.1's sniff —
        // this fixture's 75 (not a container), an empty pipe, or StdinStagingTests' synthetic
        // payloads — so the staging file is only ever read in its first four bytes. This row is the
        // one that makes the walk read the rest of it: `PARSE/workbook-sheets` is a container, so
        // ZipCentralDirectory.Read seeks to its end-of-central-directory and OpenPart seeks to each
        // local header and inflates, all over the staged temp file. That seeking is the whole stated
        // reason FS-10 §2 stages to a file rather than consuming the pipe (StdinStaging's own
        // remarks say so), and until this row nothing asserted it happened.
        //
        // The verdict the two runs share is now the pipeline's rather than the build's: that
        // workbook is six stub sheets, so LAYOUT paginates it to nothing and FS-10 OPEN-19's
        // documented fallback answers — exit 3, "no sheet has printable content".
        using var staging = new Staging();
        (ConvertOutcome piped, string pipedDiagnostics) = Invoke(
            staging.Host(Workbook),
            "-",
            CliGrammar.ShortOutputOption,
            CliGrammar.StreamToken);

        (ConvertOutcome file, string fileDiagnostics) = Invoke(
            CliRun.Host,
            CliTestPaths.FixtureInput(WorkbookSource),
            CliGrammar.ShortOutputOption,
            CliGrammar.StreamToken);

        pipedDiagnostics.ShouldNotContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "these bytes ARE a container, so a run that still reports W1001 read the staging file "
            + "as something other than what was piped into it.");

        pipedDiagnostics.ShouldContain(
            "no sheet has printable content",
            Case.Sensitive,
            "the walk reached the workbook part and LAYOUT paginated it, which is what makes this "
            + $"FS-10 OPEN-19's row rather than FS-01 §1.1's. Got: {pipedDiagnostics}");

        // The load-bearing half, and the reason this row compares rather than pattern-matches:
        // FS-10 §2's `-` is an alias for the input, so a run given one has nothing of its own to
        // say. Neither message names a path — both write to `-o -`, so FS-10 §6's headline prints
        // `<stdout>` for both — so any difference here is the pipe leaking into the diagnosis.
        // Masked in one place, and only there: §6's headline carries the run's elapsed time, which
        // FS-09 §2 calls the one part of a report that varies between runs.
        Timeless(pipedDiagnostics).ShouldBe(
            Timeless(fileDiagnostics),
            "a piped run and a file run of one workbook differ in where the bytes came from and in "
            + "nothing a user is told.");

        piped.ExitCode.ShouldBe(file.ExitCode);
        piped.ExitCode.ShouldBe(InvalidInput);

        // FS-12 §10.4 gives every run that reached the engine a report, terminal condition
        // included. Asserted on both, because a report on only one of them would be the piped path
        // having taken a different branch — which is what this row exists to rule out.
        piped.Report.ShouldNotBeNull();
        file.Report.ShouldNotBeNull();
        piped.Report.Result.ExitCode.ShouldBe(file.Report.Result.ExitCode);

        staging.ShouldBeEmpty();
    }

    [Fact]
    public void The_staged_bytes_hash_to_the_same_identity_as_the_same_bytes_from_a_path()
    {
        // Row 2, and the first operand of FS-07 §8.2's document ID. If a piped run and a file run
        // of one workbook disagreed here, the FS-10 Fixtures table's byte-identity row could never
        // pass whatever the emitter did.
        using var staging = new Staging();
        CompatibilityReport piped = Reported(staging.Host(Bytes), "-");
        CompatibilityReport file = Reported(CliRun.Host, CliTestPaths.FixtureInput(Fixture));

        piped.Input.Sha256.ShouldBe(file.Input.Sha256);
        piped.Input.SizeBytes.ShouldBe(file.Input.SizeBytes);
        piped.Input.SizeBytes.ShouldBe(Bytes.Length);
    }

    [Fact]
    public void The_piped_runs_report_omits_input_fileName_and_the_file_runs_carries_it()
    {
        // Row 3. FS-09 §2 omits `input.fileName` for stdin and for nothing else, so both halves are
        // asserted: an omission that was really a bug would satisfy the first half alone.
        using var staging = new Staging();
        CompatibilityReport piped = Reported(staging.Host(Bytes), "-");
        CompatibilityReport file = Reported(CliRun.Host, CliTestPaths.FixtureInput(Fixture));

        piped.Input.FileName.ShouldBeNull(
            "FS-09 §2 omits input.fileName for stdin — a pipe has no name, and the staging file's "
            + "is an implementation detail that must never reach a report.");
        file.Input.FileName.ShouldBe("input.xlsx");

        Serialized(piped).ShouldNotContain(
            "\"fileName\"",
            Case.Sensitive,
            "the serializer drops the key rather than writing a null, so a consumer reads 'this "
            + "run was piped' rather than 'this run had no name'.");
        Serialized(file).ShouldContain("\"fileName\"", Case.Sensitive);

        Serialized(piped).ShouldNotContain(
            StdinStaging.NameSuffix,
            Case.Sensitive,
            "the staging file's name is nowhere in the report of the run that used it.");
    }

    [Fact]
    public void The_two_runs_canonical_options_echo_is_byte_identical()
    {
        // Row 4 — the second operand of FS-07 §8.2's document ID, and the reason FS-10 §7.1 class 1
        // excludes stream endpoints: "a path in the form would make them differ by construction".
        // With row 2 this settles both operands, so the two documents' /ID values already cannot
        // differ and the pending byte-identity row is left owing only the body.
        //
        // `--title` on both sides is FS-10 OPEN-8's ruling, and the ruling is RE-762's rather than
        // this front's — OPEN-8's discovery task named this front as the settler, and the row was
        // struck before this fixture landed, on the same candidate: FS-07 §9 defaults the Title to
        // the input file name's stem, a pipe has no stem, and reading the Fixtures row's "same
        // options" as including an explicit --title is the one candidate of the three that does not
        // move another module's contract.
        using var staging = new Staging();
        string[] options = ["--deterministic", "--title", "ladder", "--reference-date", "2026-08-19"];

        CompatibilityReport piped = Reported(staging.Host(Bytes), "-", options);
        CompatibilityReport file = Reported(CliRun.Host, CliTestPaths.FixtureInput(Fixture), options);

        CanonicalOptions.ToJson(piped.Options).ShouldBe(
            CanonicalOptions.ToJson(file.Options),
            "FS-10 §7.1 class 1 keeps <input> and -o out of the canonical form precisely so that "
            + "these two runs canonicalize identically. If this ever differs, the Fixtures table's "
            + "byte-identity row is unpassable and the defect is in the echo.");

        CanonicalOptions.ToJson(piped.Options).ShouldContain("\"title\":\"ladder\"", Case.Sensitive);
        CanonicalOptions.ToJson(piped.Options).ShouldContain("\"deterministic\":true", Case.Sensitive);
    }

    [Fact]
    public void A_piped_input_over_the_file_size_ceiling_is_exit_4_naming_W8001()
    {
        // Row 5. FS-10 §2 stages the bytes "under the FS-12 limits", and FS-12 §5's file-size row
        // is W8001 / exit 4. The ceiling arrives through the host's environment rather than the
        // process's: Environment.SetEnvironmentVariable is process scope and xUnit runs this class
        // beside others that would then get exit 4 for an expected 3.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(staging.Capped(Bytes, SmallCeiling), "-", "-o", "-");

        outcome.ExitCode.ShouldBe(ResourceLimit, diagnostics);
        diagnostics.ShouldContain(
            SecurityWarnings.FileTooLarge,
            Case.Sensitive,
            "FS-10 §4's exit-4 row requires the message to name the limit, and W8001 is the "
            + "file-size cap's code.");

        diagnostics.ShouldContain(
            ResourceLimitRegistry.For(LimitKind.FileSize).EnvironmentVariable,
            Case.Sensitive,
            "FS-10 §4's exit-4 row requires the override to be named beside the limit.");

        outcome.Report.ShouldNotBeNull("FS-12 §10.4 produces a report for every terminal condition.");
        outcome.Report.Result.ExitCode.ShouldBe(outcome.ExitCode);
        outcome.Report.Input.FileName.ShouldBeNull();
    }

    [Fact]
    public void The_staging_stops_one_byte_past_the_ceiling_rather_than_draining_the_pipe()
    {
        // The half of row 5 that is the point of the guard: FS-12's defence is worthless if a
        // hostile pipe is read to its end first, so the count is checked as the bytes buffer and
        // the read stops. The identity block is what makes that observable — it describes the
        // staged bytes, ceiling + 1 of them, which FS-10 OPEN-17 records as the consequence.
        using var staging = new Staging();
        (ConvertOutcome outcome, _) = Invoke(staging.Capped(Bytes, SmallCeiling), "-", "-o", "-");

        outcome.Report.ShouldNotBeNull();
        outcome.Report.Input.SizeBytes.ShouldBe(
            SmallCeiling + 1,
            $"{Bytes.Length} bytes were offered and the ceiling is {SmallCeiling}: exactly one byte "
            + "past it is staged, which is the least that makes the breach visible to FS-12 §3.1 "
            + "step 1 and the most a hostile pipe gets to cost.");
    }

    [Fact]
    public void A_piped_input_exactly_at_the_ceiling_is_admitted_rather_than_refused()
    {
        // Row 5's other side, and the one a user notices: FS-12 §5's row is a ceiling and not a
        // target, and FS-12 §3.1 step 1 refuses on greater-than. So the largest legal input is the
        // one exactly at the limit, and a piped run of it has to reach the engine — the staging
        // asks for one byte more than the ceiling, does not get it, and the length the walk
        // compares is the payload's own. A guard that refused here would cost a piped conversion
        // the last byte of every operator-configured cap.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(
            staging.Capped(Bytes, Bytes.Length),
            "-",
            "-o",
            "-");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "these bytes are refused by FS-01 §1.1's sniff, which is a run that got past the cap.");

        diagnostics.ShouldNotContain(
            SecurityWarnings.FileTooLarge,
            Case.Sensitive,
            $"{Bytes.Length} bytes under a {Bytes.Length}-byte ceiling is not over it.");

        outcome.Report.ShouldNotBeNull();
        outcome.Report.Input.SizeBytes.ShouldBe(Bytes.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(SmallCeiling)]
    public void The_staging_file_is_gone_after_the_run(long? ceiling)
    {
        // Row 6. FS-12 §10.3's promise is "no leftover", not "usually no leftover", and it has to
        // hold on the breach path as much as on the ordinary one — the breach is the run that
        // wrote the most.
        using var staging = new Staging();
        CliHost host = ceiling is null ? staging.Host(Bytes) : staging.Capped(Bytes, ceiling.Value);

        _ = Invoke(host, "-", "-o", "-");

        staging.ShouldBeEmpty();
    }

    [Fact]
    public void The_staging_file_is_gone_when_the_process_is_killed_where_it_stands_on_Windows()
    {
        // Row 6's other path, and the only one that can tell this build's deletion mechanism apart
        // from the obvious alternative. <see cref="StdinStaging.Capture"/> gives
        // <see cref="FileOptions.DeleteOnClose"/> a reason no other mechanism has, and states it as
        // a Windows fact: "on Windows it is a kernel flag on the handle, so the file goes even when
        // the process is terminated where it stands — which is exactly what FS-12 §8 item 4's
        // watchdog does to a pipeline that will not unwind, and the one path a `finally` cannot
        // cover." Row 6 covers every run that *ends*, on both of its paths; a `File.Delete` in a
        // finally would pass row 6 on both of them and leave the file here, so until this row the
        // sentence above was the only thing asserting the choice.
        //
        // xunit v2 has no runtime skip, so the guard is a return and the name carries the platform
        // — DiagnoseCommandTests' convention for the rows this repo's two platforms disagree about
        // (docs/DEVELOPMENT.md §6 row 4). The scoping is the code's own: on Unix there is no such
        // flag to set and .NET unlinks in Dispose, so a killed process there does leave the file.
        // Asserting it cross-platform would pin a promise this build does not make.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var staging = new Staging();

        // CliHost.DefaultStdinStagingPath() reads Path.GetTempPath(), which on Windows is TMP then
        // TEMP. Pointing both at this test's own directory is what makes the assertion below "the
        // directory is empty" rather than "the one name I predicted is gone", and it keeps a
        // killed run's leftover out of the temp directory every other spawned row stages into.
        ProcessStartInfo startInfo = CliBinary.StartInfo(
            [
                "sheets",
                CliGrammar.Convert,
                CliGrammar.StreamToken,
                CliGrammar.ShortOutputOption,
                CliGrammar.StreamToken,
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["TMP"] = staging.Directory,
                ["TEMP"] = staging.Directory,
            });

        Process child = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"'{startInfo.FileName}' did not start.");

        try
        {
            // Half the fixture, and the pipe deliberately left open. Capture creates the staging
            // file before it reads a byte and then reads to end of file, so a child given some
            // bytes and no close is inside Buffer() holding the handle — the state the watchdog
            // finds a pipeline in, reached without depending on how fast the child got there.
            child.StandardInput.BaseStream.Write(Bytes.AsSpan(0, Bytes.Length / 2));
            child.StandardInput.BaseStream.Flush();

            WaitFor(() => StagedEntries(staging).Length > 0).ShouldBeTrue(
                "the child never created a staging file, so this row would assert the deletion of "
                + "something that was never there. Under -o - the run stages before it reads "
                + "(FS-10 §2), so this is a wiring failure rather than a race.");

            // Terminated where it stands: no unwinding, no finally, no Dispose.
            child.Kill(entireProcessTree: true);

            child.WaitForExit(CliBinary.PatienceMilliseconds).ShouldBeTrue(
                "the killed child did not exit within "
                + CliBinary.PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                + " ms, so nothing below is a statement about a closed handle.");

            // The kernel closes the handle as it tears the process down, and the flag on it is what
            // deletes the file. Polled rather than read once: the teardown is the operating
            // system's and WaitForExit does not promise it has finished.
            WaitFor(() => StagedEntries(staging).Length == 0).ShouldBeTrue(
                "FS-12 §10.3's promise has to hold for a run that never unwinds, which is the one "
                + "FS-12 §8 item 4's watchdog produces. Left behind: "
                + string.Join(", ", StagedEntries(staging)));

            staging.ShouldBeEmpty();
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(CliBinary.PatienceMilliseconds);
            }

            child.Dispose();
        }
    }

    [Fact]
    public void A_staging_path_that_cannot_be_written_is_exit_3_and_never_reported_as_a_missing_input()
    {
        // The failure mode a user meets when TMPDIR is not writable. Both halves are exit 3, so
        // only the message distinguishes "your path is wrong" from "the pipe could not be staged" —
        // and the user typed no path at all, so the path remedy would send them looking at nothing.
        using var staging = new Staging();
        CliHost host = staging.Host(Bytes) with
        {
            StdinStagingPath = Path.Combine(staging.Directory, "no-such-directory", "staged.rendlio-input"),
        };

        (ConvertOutcome outcome, string diagnostics) = Invoke(host, "-", "-o", "-");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain("piped input could not be staged", Case.Sensitive);
        diagnostics.ShouldNotContain(
            "cannot read '-'",
            Case.Sensitive,
            $"'{CliGrammar.StreamToken}' is not a path and must not be reported as one.");
    }

    [Fact]
    public void A_pipe_that_breaks_mid_transfer_is_exit_3_and_leaves_no_staging_file()
    {
        // The other way staging fails, and the one no path check can anticipate: the writer on the
        // far side of the pipe dies with bytes still to come. It reaches the same FS-10 §4 row as
        // an unwritable temp directory — exit 3, the staging remedy, never the path remedy — and it
        // is the one failure where nothing outside StdinStaging.Capture holds a handle to clean up,
        // because the constructor never returned for the top-level finally to have anything to
        // dispose. FS-12 §10.3 owes an empty directory all the same.
        using var staging = new Staging();
        CliHost host = staging.Host(Bytes) with
        {
            StandardInput = () => new PipedInput(Bytes, chunk: 16, failAfter: 32),
        };

        (ConvertOutcome outcome, string diagnostics) = Invoke(host, "-", "-o", "-");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain("piped input could not be staged", Case.Sensitive);
        diagnostics.ShouldNotContain(
            "cannot read '-'",
            Case.Sensitive,
            $"'{CliGrammar.StreamToken}' is not a path and must not be reported as one.");

        staging.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_pipe_is_the_engines_refusal_and_not_a_crash()
    {
        // `rendlio sheets convert - -o - < /dev/null`. Zero bytes stage cleanly and are then
        // classified by FS-01 §1.1 like any other non-workbook, which is the honest answer: nothing
        // about an empty pipe is a usage error, and exit 5 would call a user's shell a bug.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(staging.Host([]), "-", "-o", "-");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain(ParseWarnings.NotAZipArchive, Case.Sensitive);
        staging.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("pdf")]
    [InlineData("pdfa")]
    public void A_single_document_format_may_be_piped_out(string format)
    {
        // Row 8's admitting half, at the level a user meets it rather than at the option reader's.
        // `cat in.xlsx | rendlio sheets convert - -o -` is an example FS-10 §2 documents verbatim,
        // and it must reach the engine rather than a usage error.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(
            staging.Host(Bytes),
            "-",
            "-o",
            "-",
            "--format",
            format);

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain(ParseWarnings.NotAZipArchive, Case.Sensitive);
    }

    [Fact]
    public void Png_piped_out_is_refused_before_standard_input_is_touched()
    {
        // Row 8's refusing half — FS-10 OPEN-9's shipped branch — and the ordering that makes it
        // worth its own row here: the refusal is a usage error, so it happens before a byte is
        // read and before a staging file exists. A build that staged first would drain a pipe for
        // a command line it was never going to run.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(
            staging.Host(Bytes),
            "-",
            "-o",
            "-",
            "--format",
            "png");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain("one file per page", Case.Sensitive);
        staging.ShouldBeEmpty();
    }

    [Fact]
    public void Png_piped_out_is_refused_even_when_the_page_pattern_is_valid()
    {
        // The half of row 8 that a reader of FS-10 §2 would expect to go the other way, so it is
        // worth stating rather than leaving to be inferred from the row above. §2's `--png-pattern`
        // row says the pattern is "required when `-o -` with multi-page PNG", which reads as: supply
        // a valid one and the combination is admitted. OPEN-9 is that collision, and the branch it
        // records as shipped refuses `--format png` with `-o -` outright — so the refusal must not
        // turn on the pattern, and a later reading of that row must not quietly make it.
        using var staging = new Staging();
        (ConvertOutcome outcome, string diagnostics) = Invoke(
            staging.Host(Bytes),
            "-",
            "-o",
            "-",
            "--format",
            "png",
            "--png-pattern",
            "page-{page}.png");

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics);
        diagnostics.ShouldContain("one file per page", Case.Sensitive);
        staging.ShouldBeEmpty();
    }

    [Fact]
    public void The_staging_path_is_fixed_per_process_and_carries_no_random_component()
    {
        // FS-10 OPEN-17's documented fallback, pinned so that changing it is deliberate. Two calls
        // returning one string is the whole no-randomness claim (FS-00 §9, RENDLIO002): a name
        // nobody can predict is a name nobody can clean up after a crash, which is FS-12 §10.1's
        // own reason for a fixed suffix.
        string first = CliHost.DefaultStdinStagingPath();

        first.ShouldBe(CliHost.DefaultStdinStagingPath());
        Path.IsPathFullyQualified(first).ShouldBeTrue();
        Path.GetDirectoryName(first).ShouldBe(Path.TrimEndingDirectorySeparator(Path.GetTempPath()));

        Path.GetFileName(first).ShouldBe(
            StdinStaging.NamePrefix
                + Environment.ProcessId.ToString(CultureInfo.InvariantCulture)
                + StdinStaging.NameSuffix,
            "the process id is what keeps two rendlio processes piped in parallel by one build "
            + "script from interleaving their inputs into one file (FS-10 OPEN-17).");

        Path.GetFileName(first).ShouldNotContain(
            PartialOutputScope.PartialSuffix,
            Case.Sensitive,
            "FS-12 §10.1's suffix is the output protocol's: a run that found one of those beside an "
            + "output deletes it as a leftover, and this file is an input promoted onto nothing.");
    }

    [Fact]
    public void The_documented_pipeline_reaches_the_real_standard_input_and_leaves_stdout_empty()
    {
        // Rows 1 and 7 on the built binary — `cat in.xlsx | rendlio sheets convert - -o -`, the
        // example FS-10 §2 documents verbatim. Spawned because everything that could be wrong here
        // is invisible in process: that Console.OpenStandardInput is what the host actually reads,
        // that the pipe is opened as bytes rather than decoded text, and that the run put nothing
        // on the stream a shell is redirecting into out.pdf.
        BinaryRun run = CliBinary.Spawn(
            ["sheets", CliGrammar.Convert, CliGrammar.StreamToken, CliGrammar.ShortOutputOption, CliGrammar.StreamToken],
            standardInput: Bytes);

        run.ExitCode.ShouldBe(
            InvalidInput,
            $"exit {run.ExitCode}, stderr: {run.Diagnostics.Trim()}");

        // The write half of the pipeline, asserted rather than assumed: a `cat` that wrote nothing
        // ends the same way this row does. The refusal below is FS-01 §1.1's verdict on these bytes
        // and it is also its verdict on an empty pipe — An_empty_pipe_is_the_engines_refusal_and_not
        // _a_crash asserts precisely that — so exit 3 and W1001 are true of a harness whose write
        // silently failed. This is the count that reached the pipe. What it does not claim is that
        // the child read them: that half is An_oversized_pipe's, whose exit 4 is only reachable by
        // reading past the ceiling.
        run.PipedBytes.ShouldBe(
            Bytes.Length,
            $"{run.PipedBytes} of the fixture's {Bytes.Length} bytes reached the child's standard "
            + "input, so this row is measuring a pipe that was never filled rather than FS-10 §2's "
            + "example.");

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1: under '-o -' stdout carries the document bytes and nothing else. This run "
            + "wrote no document, so a single byte here is a corrupted pipeline.");

        run.Diagnostics.ShouldContain(ParseWarnings.NotAZipArchive, Case.Sensitive);

        byte[] outside = [.. run.StandardError.Where(static value => value > LastAscii).Distinct()];
        outside.ShouldBeEmpty(
            $"{outside.Length} non-ASCII byte value(s) on stderr: a published apphost encodes "
            + "redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux "
            + "(docs/DEVELOPMENT.md §6 row 5), so those read as mojibake on one of them.");
    }

    [Fact]
    public void The_documented_pipeline_on_a_workbook_the_engine_accepts_leaves_stdout_empty()
    {
        // Row 14 — the row above, on the built binary and on the longest path a piped run has.
        // `cat workbook.xlsx | rendlio sheets convert - -o -` is the FS-10 §2 example given an
        // input that actually parses, so the child stages the bytes, walks the container out of the
        // staging file, builds the workbook model, and only then refuses. Every byte of that is
        // work the row above does in process; what this one adds is the operating system's view of
        // it — that stdout stayed byte-empty across the whole of it, which is the claim FS-10 §1
        // makes and the one a stray write on any of those stages would break.
        BinaryRun run = CliBinary.Spawn(
            ["sheets", CliGrammar.Convert, CliGrammar.StreamToken, CliGrammar.ShortOutputOption, CliGrammar.StreamToken],
            standardInput: Workbook);

        run.ExitCode.ShouldBe(
            InvalidInput,
            $"exit {run.ExitCode}, stderr: {run.Diagnostics.Trim()}");

        run.PipedBytes.ShouldBe(
            Workbook.Length,
            $"{run.PipedBytes} of the workbook's {Workbook.Length} bytes reached the child's "
            + "standard input, so this row is measuring a truncated pipe rather than FS-10 §2's "
            + "example. Unlike the 75-byte row, a short write here is not merely unmeasured: a "
            + "container missing its tail loses the central directory the walk seeks to.");

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1 on the path that does the most work before it refuses: the container walk, "
            + "the part inflation and the workbook read all ran, and stdout still carries nothing. "
            + "A single byte here is a corrupted pipeline.");

        run.Diagnostics.ShouldNotContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "the bytes that reached the child are a container, so a W1001 means the staging file "
            + "did not hold what the pipe delivered.");

        run.Diagnostics.ShouldContain(
            "no sheet has printable content",
            Case.Sensitive,
            "the walk, the inflation and LAYOUT all ran over the staged bytes, and what ends the "
            + "run is the workbook's own emptiness (FS-10 OPEN-19) rather than anything about the "
            + "pipe.");

        byte[] outside = [.. run.StandardError.Where(static value => value > LastAscii).Distinct()];
        outside.ShouldBeEmpty(
            $"{outside.Length} non-ASCII byte value(s) on stderr: a published apphost encodes "
            + "redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux "
            + "(docs/DEVELOPMENT.md §6 row 5), so those read as mojibake on one of them.");
    }

    [Fact]
    public void An_oversized_pipe_is_refused_with_nothing_on_standard_output()
    {
        // Row 5 and row 7 together, on the binary: the breach path is the one that has written the
        // most and is therefore the one a stray byte is likeliest to escape on. The child stops
        // reading one byte past the ceiling, which is also what makes this the row that pins the
        // wiring — exit 4 is unreachable unless more than SmallCeiling bytes came off the real pipe.
        //
        // Deliberately no assertion on PipedBytes here, unlike the row above. The fixture is 75
        // bytes and an OS pipe buffers far more, so whether the parent's write completes or breaks
        // depends on whether it reaches the pipe before a child that stops reading at 11 bytes
        // exits — a race the parent wins by orders of magnitude and would still be a race to assert.
        // CliBinary tolerates both outcomes, and this row asserts what does not depend on which.
        BinaryRun run = CliBinary.Spawn(
            ["sheets", CliGrammar.Convert, CliGrammar.StreamToken, CliGrammar.ShortOutputOption, CliGrammar.StreamToken],
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [ResourceLimitRegistry.For(LimitKind.FileSize).EnvironmentVariable] =
                    SmallCeiling.ToString(CultureInfo.InvariantCulture),
            },
            standardInput: Bytes);

        run.ExitCode.ShouldBe(
            ResourceLimit,
            $"exit {run.ExitCode}, stderr: {run.Diagnostics.Trim()}");

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1 again, on the path that wrote the most: a resource-limit refusal puts every "
            + "byte of its diagnosis on stderr.");

        run.Diagnostics.ShouldContain(SecurityWarnings.FileTooLarge, Case.Sensitive);
    }

    [Fact]
    public void A_piped_run_and_a_file_run_of_one_workbook_are_byte_identical()
    {
        // Row 10, the row this fixture is named for:
        //
        //   cat in.xlsx | rendlio sheets convert - -o - --deterministic --title ladder
        //
        // against the same options over the same bytes read from a path. Spawned twice, because the
        // claim is about what the operating system saw on a pipe — an in-process host handing itself
        // a MemoryStream would pass with the wiring cut.
        //
        // `--title` on both sides is FS-10 ~~OPEN-8~~'s resolution (RE-762) and is load-bearing, not
        // decoration: FS-07 §9 gives a file run the input's stem and a piped run nothing, so two
        // runs that left the Title to its default would differ in DocInfo by construction, on every
        // input. Rows 2 and 4 pin the two operands of FS-07 §8.2's document id equal across the
        // pair; what this row adds is everything about the document that is not its id.
        string[] options = ["--deterministic", "--title", "ladder", "--reference-date", "2026-08-19"];

        BinaryRun piped = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                CliGrammar.StreamToken,
                CliGrammar.ShortOutputOption,
                CliGrammar.StreamToken,
                .. options,
            ],
            standardInput: RenderingWorkbook);

        BinaryRun file = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                CliTestPaths.FixtureInput(RenderingSource),
                CliGrammar.ShortOutputOption,
                CliGrammar.StreamToken,
                .. options,
            ]);

        piped.ExitCode.ShouldBe(Warnings, piped.Diagnostics);
        file.ExitCode.ShouldBe(Warnings, file.Diagnostics);

        piped.PipedBytes.ShouldBe(
            RenderingWorkbook.Length,
            "a short write would make this a comparison of two documents made from different bytes.");

        piped.StandardOutput.ShouldBe(
            file.StandardOutput,
            $"FS-07 §8 makes two --deterministic runs of one workbook under one set of options "
            + "byte-identical, and FS-10 §7.1 class 1 keeps <input> and -o out of the canonical "
            + "form precisely so that a pipe and a path canonicalize the same. Piped "
            + $"{piped.StandardOutput.Length} bytes, file {file.StandardOutput.Length}.");
    }

    [Fact]
    public void Standard_output_carries_exactly_the_documents_bytes()
    {
        // Row 11. FS-10 §1 reserves stdout for the document under `-o -`, and FS-12 §10.5 buffers
        // it whole and emits it from the commit — so what a shell redirects into out.pdf is the
        // whole PDF and nothing else. Three claims, and the first two are what "exactly" means:
        // nothing before the header, nothing after the trailer, and the byte count is the file's.
        BinaryRun run = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                CliTestPaths.FixtureInput(RenderingSource),
                CliGrammar.ShortOutputOption,
                CliGrammar.StreamToken,
                "--deterministic",
            ]);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        byte[] document = run.StandardOutput;
        document.Length.ShouldBeGreaterThan(1024, run.Diagnostics);

        Encoding.ASCII.GetString(document, 0, PdfHeader.Length).ShouldBe(
            PdfHeader,
            "ISO 32000-1 puts the header at byte 0, so a single byte of prose ahead of it is a file "
            + "no reader opens.");

        Encoding.ASCII.GetString(document, document.Length - PdfTrailer.Length, PdfTrailer.Length)
            .ShouldBe(
                PdfTrailer,
                "and the trailer is the last thing in the file, so a byte after it is a document "
                + "with something appended to it.");

        // The same document written to a path, for the length: the stream and the file are one
        // artefact, so a stdout that carried the document plus anything at all would differ here.
        using var output = new DocumentOutput("rendlio-stdin-stdout-");
        BinaryRun toFile = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                CliTestPaths.FixtureInput(RenderingSource),
                CliGrammar.ShortOutputOption,
                output.Path,
                "--deterministic",
            ]);

        toFile.ExitCode.ShouldBe(Warnings, toFile.Diagnostics);
        output.ShouldBeADocument();
        document.Length.ShouldBe(
            output.Bytes.Length,
            "FS-12 §10.5's buffered write and §10.1's temp-then-rename put the same bytes in both "
            + "places; a difference is a byte stdout gained or lost.");
    }

    [Fact]
    public void A_warning_heavy_conversion_to_standard_output_still_yields_a_clean_document()
    {
        // Row 12. The hazard the row names is a stray write interleaving human text into a piped
        // document, and the run likeliest to do it is the one with the most to say: this workbook
        // substitutes a font (W5002), states a paper code FS-03 §5.1 does not tabulate (W3001) and
        // and it paginates to four pages rather than one. Every line of that
        // has to be on stderr.
        //
        // Rows 9 and 14 are the other half and are live: row 9 sweeps every source under src/ for a
        // route to standard output, which is the claim about the whole process image that no
        // behavioural test can make, and row 14 is this invocation over an input that does all of
        // its work and refuses.
        BinaryRun run = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                CliTestPaths.FixtureInput(WarningHeavySource),
                CliGrammar.ShortOutputOption,
                CliGrammar.StreamToken,
                "--deterministic",
            ]);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        byte[] document = run.StandardOutput;
        Encoding.ASCII.GetString(document, 0, PdfHeader.Length).ShouldBe(PdfHeader);
        Encoding.ASCII.GetString(document, document.Length - PdfTrailer.Length, PdfTrailer.Length)
            .ShouldBe(PdfTrailer);

        // The warnings themselves, on the other stream. Named rather than counted: a run that lost
        // its font substitution would still have "some" warnings.
        run.Diagnostics.ShouldContain("W9001", Case.Sensitive);
        run.Diagnostics.ShouldContain("W5002", Case.Sensitive);
        run.Diagnostics.ShouldContain("W3001", Case.Sensitive);

        byte[] outside = [.. run.StandardError.Where(static value => value > LastAscii).Distinct()];
        outside.ShouldBeEmpty(
            $"{outside.Length} non-ASCII byte value(s) on stderr: a published apphost encodes "
            + "redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux "
            + "(docs/DEVELOPMENT.md §6 row 5), so those read as mojibake on one of them.");
    }

    /// <summary>The fixture's committed bytes.</summary>
    private static byte[] Bytes { get; } = File.ReadAllBytes(CliTestPaths.FixtureInput(Fixture));

    /// <summary>The committed bytes of <see cref="WorkbookSource"/> — a container that walks.</summary>
    private static byte[] Workbook { get; } = File.ReadAllBytes(CliTestPaths.FixtureInput(WorkbookSource));

    /// <summary>The committed bytes of <see cref="RenderingSource"/> — a workbook that renders.</summary>
    private static byte[] RenderingWorkbook { get; } =
        File.ReadAllBytes(CliTestPaths.FixtureInput(RenderingSource));

    private static string FixtureDirectory { get; } = Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Fixture.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The FS-09 JSON a report serializes to.</summary>
    private static string Serialized(CompatibilityReport report)
    {
        using var buffer = new MemoryStream();
        CompatibilityReportSerializer.Write(buffer, report);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// Runs <c>convert</c> against a stated host, through the same reader a real invocation uses.
    /// </summary>
    /// <remarks>
    /// The options come from <c>ConvertOptionsReader</c> rather than from a hand-built
    /// <see cref="ConvertOptions"/>, which is also a free assertion that every command line below
    /// carries values FS-10 §2 admits: a row that started being refused at the option table would
    /// otherwise reach <c>ConvertCommand.Run</c> defaulted and look like the fixture still passing.
    /// </remarks>
    private static (ConvertOutcome Outcome, string Diagnostics) Invoke(
        CliHost host,
        params string[] argv)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            argv,
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        using var diagnostics = new StringWriter();

        if (!ConvertOptionsReader.TryRead(
                commandLine!,
                host,
                out ConvertOptions? resolved,
                out UsageError? inadmissible))
        {
            CliDiagnostics.Refuse(diagnostics, inadmissible);
            return (new ConvertOutcome(CliDiagnostics.InvalidUsage, null), Text(diagnostics));
        }

        // Resolved through the gate rather than hand-built, as CliExitCodeLadderTests does:
        // this host's licence probe reads nothing, so every row here runs under FS-15 §5's
        // "nothing found" outcome, the same one as every other in-process conversion here.
        //
        // The derived mode is applied here because RendlioCli.Convert applies it there: FS-15 §12
        // puts it in the FS-10 §7.1 echo and ConvertOptionsReader cannot compose it, the value not
        // being a function of argv. A run that reached the pipeline without it is refused as a host
        // defect (FS-10 §7.1's "a null here is a defect"), so leaving it out would exercise that
        // refusal rather than the rows below.
        LicenseOutcome license = LicenseGate.Resolve(host, explicitPath: null);

        ConvertOutcome outcome = ConvertCommand.Run(
            diagnostics,
            commandLine!,
            resolved with { LicenseMode = LicenseModes.For(license) },
            license,
            host);
        return (outcome, Text(diagnostics));
    }

    /// <summary>The report of a run that reached a verdict, which for these bytes every run does.</summary>
    /// <param name="host">The host the run reads from.</param>
    /// <param name="input">The <c>&lt;input&gt;</c> argument — a path, or <c>-</c>.</param>
    /// <param name="options">Anything after <c>-o -</c>, which every run here writes to.</param>
    private static CompatibilityReport Reported(CliHost host, string input, params string[] options)
    {
        (ConvertOutcome outcome, string diagnostics) = Invoke(
            host,
            [input, CliGrammar.ShortOutputOption, CliGrammar.StreamToken, .. options]);

        return outcome.Report.ShouldNotBeNull(
            "these bytes end in FS-01 §1.1's terminal condition, and FS-12 §10.4 gives every "
            + $"terminal condition a report. Got: {diagnostics}");
    }

    private static string Text(StringWriter diagnostics) =>
        diagnostics.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// Diagnostics with FS-10 §6's elapsed time masked, so two runs' narrations can be compared.
    /// </summary>
    /// <param name="diagnostics">Everything the run wrote, LF-normalised.</param>
    /// <returns>The same text with each <c>N ms)</c> replaced by a placeholder.</returns>
    /// <remarks>
    /// The one thing in §6's block that is not a function of the run's inputs. FS-09 §2 calls
    /// timings "the one part of a report that varies between runs", and §6's headline prints one —
    /// so a byte-for-byte comparison of two narrations is a comparison of two stopwatches unless it
    /// is masked. Masked here and nowhere wider: the page count in the same parenthesis is a fact
    /// about the document and stays compared.
    /// </remarks>
    private static string Timeless(string diagnostics) =>
        ElapsedMilliseconds().Replace(diagnostics, " <ms> ms)");

    /// <summary>What is sitting in a staging directory right now, by file name.</summary>
    /// <param name="staging">The directory.</param>
    /// <returns>The entry names, for an assertion message that says what was left behind.</returns>
    private static string[] StagedEntries(Staging staging) =>
        [.. System.IO.Directory.EnumerateFileSystemEntries(staging.Directory).Select(Path.GetFileName)!];

    /// <summary>
    /// Polls a condition to <see cref="CliBinary.PatienceMilliseconds"/>.
    /// </summary>
    /// <param name="condition">What to wait for.</param>
    /// <returns>Whether it came true.</returns>
    /// <remarks>
    /// Only the killed-process row needs this, and it needs it twice, because both of the facts it
    /// asserts are the operating system's rather than this process's: a child creating a file, and
    /// a kernel closing the handles of a process it has torn down. Everything else in this class
    /// reads a value a call already returned.
    /// </remarks>
    private static bool WaitFor(Func<bool> condition)
    {
        var elapsed = Stopwatch.StartNew();

        while (elapsed.ElapsedMilliseconds < CliBinary.PatienceMilliseconds)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(PollMilliseconds);
        }

        return condition();
    }

    /// <summary>FS-10 §6's <c>(N pages, M ms)</c>, with only the milliseconds captured.</summary>
    [GeneratedRegex(@" \d+ ms\)")]
    private static partial Regex ElapsedMilliseconds();

    /// <summary>
    /// A staging directory of this test's own, and the hosts that pipe into it.
    /// </summary>
    /// <remarks>
    /// A directory rather than a path, for <c>ScratchOutput</c>'s reason: "the staging file is
    /// gone" is a statement about an empty directory rather than about the one name somebody
    /// remembered to check. A leftover under any other name is exactly the defect FS-12 §10.3
    /// forbids, and only the directory sees it.
    /// </remarks>
    private sealed class Staging : IDisposable
    {
        /// <summary>The scratch directory the staging file lives in.</summary>
        internal string Directory { get; } =
            System.IO.Directory.CreateTempSubdirectory("rendlio-stdin-fixture-").FullName;

        /// <summary>A host that pipes these bytes in, with the FS-12 §5 defaults in force.</summary>
        /// <param name="bytes">What standard input carries.</param>
        /// <returns>The host.</returns>
        internal CliHost Host(byte[] bytes) => CliRun.Host with
        {
            StandardInput = () => new MemoryStream(bytes, writable: false),
            StdinStagingPath = Path.Combine(Directory, "staged" + StdinStaging.NameSuffix),
        };

        /// <summary>The same, under a stated <c>RENDLIO_MAX_FILE_SIZE</c>.</summary>
        /// <param name="bytes">What standard input carries.</param>
        /// <param name="ceiling">The file-size ceiling, in bytes.</param>
        /// <returns>The host.</returns>
        internal CliHost Capped(byte[] bytes, long ceiling) => Host(bytes) with
        {
            Environment = name => string.Equals(
                name,
                ResourceLimitRegistry.For(LimitKind.FileSize).EnvironmentVariable,
                StringComparison.Ordinal)
                    ? ceiling.ToString(CultureInfo.InvariantCulture)
                    : null,
        };

        /// <summary>Asserts the run left no staging file behind.</summary>
        internal void ShouldBeEmpty() =>
            System.IO.Directory.EnumerateFileSystemEntries(Directory)
                .Select(Path.GetFileName)
                .ShouldBeEmpty(
                    "FS-12 §10.3's top-level finally owns the FS-10 §2 staging file too: a piped "
                    + "run leaves nothing behind, however it ended.");

        /// <inheritdoc/>
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
