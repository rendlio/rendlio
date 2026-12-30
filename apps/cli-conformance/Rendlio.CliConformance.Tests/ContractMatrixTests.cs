using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The rows of CONFORMANCE.md. Every run is one of its four command lines with the paths filled in, and has
/// <c>RENDLIO_SANDBOX=1</c>.
/// </summary>
/// <remarks>
/// What every row is held to (the schema, the exit code and FS-09 §4's word for it) stands in
/// <see cref="CompatReport.ReadAndAssertStandingAssertions"/>, so a row's own body carries only what is
/// special to it.
/// </remarks>
public sealed class ContractMatrixTests
{
    /// <summary>
    /// Row T16's <c>--pages</c> value: far past the end of every fixture, so the row needs no page count of
    /// its own.
    /// </summary>
    private const string OverrunningSelection = "1-99";

    // ---- T1: valid xlsx -> exit 0 -----------------------------------------------------------

    [Fact]
    [Trait("Row", "T1")]
    public void T1_valid_workbook_converts_cleanly_and_exits_0()
    {
        using var scratch = ScratchDirectory.ForRow("T1");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        // FS-09 §4's severity floor: exit 0 leaves room for `info` entries and for nothing above
        // them. The engine writes one here, W5002, for the font it substitutes.
        report.WarningCodesAboveInfo.ShouldBeEmpty(
            "A clean convert carries no warning that would move its verdict.");

        report.PageCount.ShouldBeGreaterThanOrEqualTo(1);
        report.SheetNames.ShouldBe(Fixtures.ValidSheetNames);
        report.InputSha256.ShouldBe(Sha256Of(input));
        report.InputSizeBytes.ShouldBe(new FileInfo(input).Length);
        report.Option("deterministic").GetBoolean().ShouldBeTrue();
        AssertTheLimitsAreEchoedInTheFS10Spelling(report);

        var pdf = PdfStructure.ReadAndAssertParseable(output);
        pdf.ShouldHavePageCount(report.PageCount);
    }

    // ---- T2: valid xlsx, PDF/A requested -> exit 0 -------------------------------------------

    [Fact]
    [Trait("Row", "T2")]
    public void T2_pdfa_is_requested_through_format_and_the_options_echo_says_so()
    {
        using var scratch = ScratchDirectory.ForRow("T2");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C2(input, output, reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        AssertStreamContract(run, output);

        // "as T1" is the whole of this row's Report-assertions cell bar the format echo, so it is
        // spelled out rather than left to the reader: a PDF/A request must not quietly cost a page
        // or an option echo. PdfStructure below only compares the PDF to the report, so a report
        // claiming 0 pages beside a 0-page document would satisfy it on its own.
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.PageCount.ShouldBeGreaterThanOrEqualTo(1);
        report.SheetNames.ShouldBe(Fixtures.ValidSheetNames);
        report.InputSha256.ShouldBe(Sha256Of(input));
        report.Option("deterministic").GetBoolean().ShouldBeTrue();
        AssertTheLimitsAreEchoedInTheFS10Spelling(report);

        // The row's own assertion: "options echoes format pdfa". There is no --pdfa flag.
        report.Option("format").GetString().ShouldBe("pdfa");

        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    // ---- T3: thumbnails -> exit 0 ------------------------------------------------------------

    [Fact]
    [Trait("Row", "T3")]
    public void T3_thumbnails_are_written_one_png_per_page_the_selection_reaches()
    {
        using var scratch = ScratchDirectory.ForRow("T3");
        string input = RepoPaths.Fixture(Fixtures.Valid);

        // C1 first, for its `pages.count`: C3's selection is clamped to it (Invocations.ThumbnailPages),
        // because a selection past the end of the document is refused (row T16).
        string reportPath = scratch.File("report.json");
        CliUnderTest.Result convert = CliUnderTest.Run(
            Invocations.C1(input, scratch.File("out.pdf"), reportPath));

        convert.ExitCode.ShouldBe(0, convert.StdErr);
        int pageCount = CompatReport
            .ReadAndAssertStandingAssertions(reportPath, convert, "convert")
            .PageCount;

        // The directory is the caller's to create. FS-10 OPEN-21's shipped fallback makes an absent
        // `-o` directory invalid input under `--format png`, refused before the input is opened —
        // so every caller of C3 creates it.
        string thumbnails = scratch.File("thumbs");
        Directory.CreateDirectory(thumbnails);

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C3(input, thumbnails, Invocations.ThumbnailPages(pageCount)));

        run.ExitCode.ShouldBe(0, run.StdErr);
        AssertStreamContract(run, thumbnails);

        // "`thumb-1.png`..`thumb-N.png` exist, N = min(3, pages.count)". Equality and not an upper
        // bound: with the selection clamped to what the document has, every page it names exists,
        // so a run that wrote fewer wrote fewer than it was asked for.
        int expected = Math.Min(Invocations.ThumbnailPageLimit, pageCount);
        string[] written = [.. Directory.EnumerateFiles(thumbnails).Order(StringComparer.Ordinal)];

        written.Length.ShouldBe(
            expected,
            $"C3 selected the first {expected.ToString(CultureInfo.InvariantCulture)} of this "
            + $"document's {pageCount.ToString(CultureInfo.InvariantCulture)} pages. Written: "
            + string.Join(", ", written.Select(Path.GetFileName)));

        for (int page = 1; page <= expected; page++)
        {
            string image = Path.Combine(
                thumbnails,
                $"thumb-{page.ToString(CultureInfo.InvariantCulture)}.png");

            File.Exists(image).ShouldBeTrue(
                $"--png-pattern \"thumb-{{page}}.png\" should have produced '{image}'. Written: "
                + string.Join(", ", written.Select(Path.GetFileName)));

            (int width, int height) = PngStructure.ReadAndAssertDecodes(image);
            width.ShouldBeGreaterThan(0);
            height.ShouldBeGreaterThan(0);
        }

        // No report is requested by C3, so nothing may appear beside the images. A C3 invocation is
        // exempt from assertion 1 for that reason rather than T13's: the pipeline ran, it was
        // simply never asked for a report. This row is still covered by the assertion, through its
        // C1 half; T16 — C3 and nothing else — is the §2 row wholly exempt on this ground, and
        // T13 the one wholly exempt on the other. (The C1 run above wrote its report into the row's
        // scratch directory, not into this one.)
        written.ShouldAllBe(file => file.EndsWith(".png", StringComparison.Ordinal));
    }

    // ---- T16: a page selection past the end of the document -> exit 3, no image ---------------

    [Fact]
    [Trait("Row", "T16")]
    public void T16_a_page_selection_past_the_end_of_the_document_is_refused()
    {
        using var scratch = ScratchDirectory.ForRow("T16");
        string thumbnails = scratch.File("thumbs");
        Directory.CreateDirectory(thumbnails);

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C3(RepoPaths.Fixture(Fixtures.Valid), thumbnails, OverrunningSelection));

        run.ExitCode.ShouldBe(3, run.StdErr);

        // The stdout half only — `null` is what skips the output-path half — and the difference is
        // whose directory it is: the row created this one because FS-10 OPEN-21 refuses an absent
        // one before the input is opened, so the helper's "the path is gone" reading is wrong here
        // and FS-10 §4's "no output on 3" is a claim about what the binary wrote INTO it, asserted
        // below instead.
        AssertStreamContract(run, null);

        Directory.EnumerateFileSystemEntries(thumbnails).ShouldBeEmpty(
            $"'{run.CommandLine}' exited 3 and wrote into '{thumbnails}'. FS-10 §4: no output on 3, "
            + "and FS-10 OPEN-10's shipped fallback writes no document at all for this case.");

        // "stderr names the option and the value" — the FS-10 §4 exit-3 contract's "says exactly
        // what". The sentence itself is FS-10's and not this file's (CONFORMANCE.md header: where
        // this document and an FS disagree, the FS governs), so the row asks for the two things a
        // user has to change and not for the wording around them.
        run.StdErr.ShouldContain("--pages", Case.Sensitive);
        run.StdErr.ShouldContain(OverrunningSelection, Case.Sensitive);
    }

    // ---- T4/T5/T6: the invalid-input class -> exit 3, report written -------------------------

    [Fact]
    [Trait("Row", "T4")]
    public void T4_a_file_that_is_not_a_zip_is_invalid_input()
    {
        AssertInvalidInput("T4", Fixtures.NotAZip);
    }

    [Fact]
    [Trait("Row", "T5")]
    public void T5_an_encrypted_cfb_container_is_invalid_input()
    {
        AssertInvalidInput("T5", Fixtures.Encrypted);
    }

    [Fact]
    [Trait("Row", "T6")]
    public void T6_a_zip_that_is_not_a_workbook_is_invalid_input()
    {
        AssertInvalidInput("T6", Fixtures.Renamed);
    }

    // ---- T7: xlsm with VBA -> exit 1, output written -----------------------------------------

    [Fact]
    [Trait("Row", "T7")]
    public void T7_a_workbook_with_a_vba_project_converts_and_reports_the_vba_contract()
    {
        using var scratch = ScratchDirectory.ForRow("T7");
        string input = RepoPaths.Fixture(Fixtures.Vba);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(VbaContract.ExitCode, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        AssertVbaContract(report);

        // "output written" — exit <= 2 means the document exists (FS-10 §4 scripting contract).
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    // ---- T11: diagnose, clean file -> exit 0 -------------------------------------------------

    [Fact]
    [Trait("Row", "T11")]
    public void T11_diagnose_on_a_clean_file_exits_0_writes_no_document_and_leaks_no_cell_text()
    {
        using var scratch = ScratchDirectory.ForRow("T11");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C4(input, reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        AssertStreamContract(run, documentPath: null);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "diagnose");
        report.PageCount.ShouldBe(0, "FS-09 §5: diagnose paginates nothing.");
        report.SheetNames.ShouldBe(Fixtures.ValidSheetNames);

        // "rendered entries present (diagnose-only, FS-09 §3)" — convert-mode reports carry
        // deviations only, so a `rendered` entry is proof this really ran in diagnose mode.
        report.FeaturesWithStatus("rendered").ShouldNotBeEmpty();

        // "no document written anywhere": diagnose takes no -o, so the whole scratch directory
        // must hold nothing but the report.
        Directory.EnumerateFileSystemEntries(scratch.Path)
            .Select(Path.GetFileName)
            .ShouldBe(["report.json"]);

        // The ENG-12 leak check. The fixture carries one distinctive string in a cell; a report
        // that repeats it has exposed workbook content.
        report.Json.ShouldNotContain(Fixtures.CellSentinel, Case.Sensitive);
        run.StdErr.ShouldNotContain(Fixtures.CellSentinel, Case.Sensitive);
    }

    // ---- T12: diagnose, VBA file -> exit 1 --------------------------------------------------

    [Fact]
    [Trait("Row", "T12")]
    public void T12_diagnose_on_a_vba_file_reports_the_vba_contract_and_still_writes_no_document()
    {
        using var scratch = ScratchDirectory.ForRow("T12");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C4(RepoPaths.Fixture(Fixtures.Vba), reportPath));

        run.ExitCode.ShouldBe(VbaContract.ExitCode, run.StdErr);
        AssertStreamContract(run, documentPath: null);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "diagnose");
        report.PageCount.ShouldBe(0);
        AssertVbaContract(report);

        // "as T11 plus the VBA entry" — including T11's sentinel check, because diagnose is the
        // privacy mode (FS-09 §5) whichever fixture it is pointed at.
        report.Json.ShouldNotContain(Fixtures.CellSentinel, Case.Sensitive);

        Directory.EnumerateFileSystemEntries(scratch.Path)
            .Select(Path.GetFileName)
            .ShouldBe(["report.json"]);
    }

    // ---- T13: usage errors -> exit 3 each, four invocations ---------------------------------

    /// <summary>
    /// The four usage errors of row T13. Exit 3 covers both invalid input and invalid usage, and
    /// only the former produces a report — so these are exempt from standing assertion 1 and
    /// assert the exemption rather than assuming it.
    /// </summary>
    /// <remarks>
    /// What every one of the four has in common is what makes the exemption sound, and it is a
    /// property of the invocation rather than of the exit code: each is decided from the command
    /// line alone, before the input is opened. An unknown <c>--sheets</c> name reads like a fifth
    /// and is not one — it is matched against the workbook that was read, so FS-10 §2 puts it on
    /// the invalid-input side of §4's shared exit-3 row and it is
    /// <see cref="T15_an_unknown_sheet_name_is_refused_after_parse_and_still_writes_a_report"/>.
    /// It sat here until RE-1040, back when the CLI answered it from a pre-flight; RE-992's
    /// convert cutover moved the decision after PARSE, where a real binary can make it, and this
    /// row was the last document still saying otherwise.
    /// </remarks>
    /// <param name="label">Which usage error, for the scratch directory name.</param>
    [Theory]
    [Trait("Row", "T13")]
    [InlineData("unknown-command")]
    [InlineData("no-product-segment")]
    [InlineData("missing-output")]
    [InlineData("strict-v1")]
    public void T13_a_usage_error_exits_3_with_a_message_and_no_output(string label)
    {
        using var scratch = ScratchDirectory.ForRow($"T13-{label}");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        string[] arguments = label switch
        {
            // FS-10 §1: "Unknown command -> usage on stderr, exit 3", the command being what
            // follows the product segment.
            "unknown-command" =>
                [Invocations.ProductSegment, "transmogrify", input, "-o", output, "--report", reportPath],
            // The pre-A2 grammar, and the one usage error this row exists to keep failing. FS-10 §1
            // leaves exactly two forms at the top level — the `sheets` segment and `--version` — so
            // a bare verb is not a command line the documented grammar has, on either binary. Until
            // RE-642 the whole suite spelled it, which would have made every row above fail on a
            // usage error the day CLI_UNDER_TEST_KIND=real was armed; this is what stops it coming
            // back one vector at a time.
            "no-product-segment" =>
                ["convert", input, "-o", output, "--deterministic", "--report", reportPath],
            // C1 without its -o: convert has no default output.
            "missing-output" =>
                [Invocations.ProductSegment, "convert", input, "--deterministic", "--report", reportPath],
            // FS-10 §2: strict-v1 before the recalculation gate is exit 3, "not available in this
            // build" — never a silent fall back to off.
            "strict-v1" => [.. Invocations.C1(input, output, reportPath), "--recalculate", "strict-v1"],
            _ => throw new InvalidOperationException($"Unhandled usage-error case '{label}'."),
        };

        CliUnderTest.Result run = CliUnderTest.Run(arguments);

        run.ExitCode.ShouldBe(3, run.StdErr);
        run.StdErr.ShouldNotBeEmpty("FS-10 §4: an exit-3 message says what is wrong and the remedy.");
        AssertStreamContract(run, output);

        // No pipeline ever ran, so there is nothing to report on. Asserted, because the exemption
        // in assertion 1 is only sound if these invocations genuinely produce no report — and the
        // one way it stops being sound is an arm whose refusal moves later in the run, which is
        // exactly what happened to the fifth (see the remarks above, and T15).
        File.Exists(reportPath).ShouldBeFalse(
            "A usage error runs no pipeline, so it writes no report (CONFORMANCE.md §1 assertion 1).");
    }

    // ---- T14: sandbox acknowledgement -------------------------------------------------------

    [Fact]
    [Trait("Row", "T14")]
    public void T14_the_sandbox_env_var_is_acknowledged_and_does_not_fail_the_run()
    {
        using var scratch = ScratchDirectory.ForRow("T14");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // RENDLIO_SANDBOX=1 is set on every row already (CliUnderTest.Run); this row exists to
        // assert the run does not fail *because of* the variable. Its Exit cell says "as row", so
        // the T1 outcome is the assertion.
        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    // ---- T15: the option names a sheet the workbook has not got -> exit 3 with a report -------

    /// <summary>
    /// Row T15. FS-10 §2's "unknown name → exit 3", and the half of that row RE-1040 added: the
    /// name is matched against the workbook that was read, so the refusal is decided after PARSE
    /// and is the invalid-input arm of §4's exit-3 row — no document, and a report.
    /// </summary>
    /// <remarks>
    /// <para>The row exists because the alternative reading is the one §2 carried from the start
    /// and is not one a shipped binary can take: to refuse an unknown name as a pre-flight usage
    /// error, a CLI has to know the workbook's sheet names before the pipeline opens the
    /// package. So this row and T13 partition §4's exit-3 class by <em>when</em> the refusal is
    /// decided rather than by how the mistake reads to a user, and the report is the observable
    /// difference between the two halves.</para>
    /// <para>What it deliberately does not read: <c>sheets[]</c>. No FS section says what a refused run
    /// carries there.</para>
    /// </remarks>
    [Fact]
    [Trait("Row", "T15")]
    public void T15_an_unknown_sheet_name_is_refused_after_parse_and_still_writes_a_report()
    {
        using var scratch = ScratchDirectory.ForRow("T15");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            [.. Invocations.C1(input, output, reportPath), "--sheets", Fixtures.UnknownSheetName]);

        run.ExitCode.ShouldBe(3, run.StdErr);
        AssertStreamContract(run, output);

        // FS-10 §4's exit-3 row: "Message says exactly what and the remedy". The name the user
        // typed is the *what*, and it is the one part of the wording both binaries can be held to
        // without this suite inventing a sentence neither FS states.
        run.StdErr.ShouldContain(Fixtures.UnknownSheetName, Case.Sensitive);

        // The row's own claim, and the whole reason it is not a T13 arm: standing assertion 1
        // applies here, which is what makes `invalid-input` — assertion 2's ladder value for exit
        // 3 — the asserted status.
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        // The report is about the workbook that was read, which is the fact the classification
        // rests on: a pre-flight refusal could not have hashed it.
        report.InputSha256.ShouldBe(Sha256Of(input));

        // FS-09 §2: "0 for diagnose / failures".
        report.PageCount.ShouldBe(0);
    }

    /// <summary>
    /// Rows T4, T5 and T6 differ only in which fixture produces the class, so the shared part is
    /// here and each row keeps its own message assertion.
    /// </summary>
    /// <param name="row">The row id.</param>
    /// <param name="fixture">The fixture file name.</param>
    /// <returns>The invocation's outcome, for row-specific assertions.</returns>
    private static CliUnderTest.Result AssertInvalidInput(string row, string fixture)
    {
        using var scratch = ScratchDirectory.ForRow(row);
        string input = RepoPaths.Fixture(fixture);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(3, run.StdErr);
        AssertStreamContract(run, output);
        run.StdErr.ShouldNotBeEmpty("FS-10 §4: stderr names the problem and the remedy.");

        // T4-T6 are the invalid-input report coverage (assertion 1): the pipeline did reach input
        // processing, so unlike T13 there IS a report, and status `invalid-input` is the ladder's
        // value for exit 3 (assertion 2, asserted centrally).
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.InputSha256.ShouldBe(Sha256Of(input));

        return run;
    }

    /// <summary>
    /// CONFORMANCE.md §1 assertions 3 and 4: nothing on stdout (no row uses <c>-o -</c>), and no
    /// document at the output path once the exit code is 3, 4 or 5.
    /// </summary>
    /// <param name="run">The invocation's outcome.</param>
    /// <param name="documentPath">
    /// The <c>-o</c> path the invocation was given, or <see langword="null"/> for the diagnose rows,
    /// which take no <c>-o</c> at all. Assertion 3 applies either way, which is why they call this
    /// rather than checking stdout themselves.
    /// </param>
    private static void AssertStreamContract(CliUnderTest.Result run, string? documentPath)
    {
        run.StdOut.ShouldBeEmpty(
            $"'{run.CommandLine}' wrote to stdout. FS-10 §1: stdout carries only document bytes, "
            + "and only when -o is '-'; human text is on stderr.");

        if (documentPath is null || run.ExitCode < 3)
        {
            return;
        }

        File.Exists(documentPath).ShouldBeFalse(
            $"'{run.CommandLine}' exited "
            + $"{run.ExitCode.ToString(CultureInfo.InvariantCulture)} but left '{documentPath}' "
            + "behind. FS-10 §4: no output on 3, partial outputs deleted on 4.");

        Directory.Exists(documentPath).ShouldBeFalse(
            $"'{run.CommandLine}' exited "
            + $"{run.ExitCode.ToString(CultureInfo.InvariantCulture)} but left the output directory "
            + $"'{documentPath}' behind.");
    }

    /// <summary>
    /// Rows T1 and T2's "<c>options</c> echoes … timeout 60" — in the two keys FS-10 §7.1 names
    /// for C1's two limit flags.
    /// </summary>
    /// <remarks>
    /// <para>The spelling is the contract and not this file's: FS-09 §2 makes <c>options</c> "an
    /// exact echo of FS-10 flag values incl. defaults", and §7.1's table gives <c>--timeout</c> the
    /// key <c>timeoutSeconds</c> and <c>--max-memory</c> the key <c>maxMemoryBytes</c> — in
    /// <b>bytes</b>, which that row argues for because <c>RENDLIO_MAX_MEMORY</c> is a byte count and
    /// megabytes cannot carry it without rounding.</para>
    /// </remarks>
    /// <param name="report">The run's report.</param>
    private static void AssertTheLimitsAreEchoedInTheFS10Spelling(CompatReport report)
    {
        report.Option("timeoutSeconds").GetInt32().ShouldBe(60);
        report.Option("maxMemoryBytes").GetInt64().ShouldBe(3072L * 1048576);
    }

    /// <summary>
    /// Everything rows T7 and T12 require of the report, stated only through
    /// <see cref="VbaContract"/>.
    /// </summary>
    /// <param name="report">The report to inspect.</param>
    private static void AssertVbaContract(CompatReport report)
    {
        // The row's own cell names the status, and the standing ladder check derives it
        // independently from the exit code — so an edit that moved VbaContract.ExitCode without
        // moving VbaContract.Status makes both rows red rather than one of them wrong.
        report.Status.ShouldBe(VbaContract.Status);

        JsonElement[] matching = report.FeaturesWithStatus(VbaContract.FeatureStatus);
        matching.ShouldNotBeEmpty(
            $"result.status is '{VbaContract.Status}', so features[] must say why.");

        JsonElement vba = matching.ShouldHaveSingleItem();
        vba.GetProperty("id").GetString().ShouldBe(
            VbaContract.FeatureId,
            "The VBA row's feature id is the registered one from spec/features.yaml — the report "
            + "is a machine contract, so an ad-hoc id would be unresolvable to a consumer.");
        vba.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

        foreach (string code in VbaContract.RequiredWarningCodes)
        {
            report.WarningCodes.ShouldContain(code);
        }
    }

    private static string Sha256Of(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
