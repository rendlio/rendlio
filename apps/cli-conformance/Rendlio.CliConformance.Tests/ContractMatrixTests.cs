using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md §2, executed. One row per test — T1..T12 and T14..T16 as facts, T13's four usage
/// errors as a theory. Every invocation of the binary under test is one of the four §1 shapes
/// verbatim with paths substituted, and every one carries <c>RENDLIO_SANDBOX=1</c>.
/// </summary>
/// <remarks>
/// <para>Binary-agnostic: the same rows run against the stub today and the real CLI at swap day,
/// selected by <c>CLI_UNDER_TEST</c>, with <c>CLI_UNDER_TEST_KIND</c> choosing the per-row trigger
/// from §2's two trigger columns. Most rows have the same trigger on both binaries — §2 calls those
/// "the strongest contract rows … same bytes in, same code out" — and their bodies never mention a
/// kind. Three do not: T8, T9 and T10 have a stub-only trigger because the real CLI offers no way to
/// force those outcomes, so they carry <see cref="StubOnlyFactAttribute"/> and skip against the real
/// binary with the reason CONFORMANCE.md gives (<see cref="RealLegGaps"/>). T12 joined them when
/// the progressive leg was armed, on OPEN-A rather than on a missing trigger: §2's exit 2 and
/// FS-09 §3's <c>skipped</c> are two normative texts and RFC-0001 §2 asks which governs. T14's two
/// triggers differ in what they assert rather than in whether they run, and
/// <see cref="AssertTheSandboxWasAcknowledged"/> is the switch.</para>
/// <para>Every row's standing assertions (schema validity, exit-code and ladder consistency,
/// absent <c>input.fileName</c>) run inside
/// <see cref="CompatReport.ReadAndAssertStandingAssertions"/>, so a row's own body carries only what
/// §2's "Report assertions" column says that the standing three do not already cover. The last of
/// them is per-binary — declined against the real CLI under OPEN-C and carried there by
/// <see cref="FileNamePrivacyTests"/> — and no row's body mentions that either.</para>
/// <para>The <c>Row</c> trait carries each row's id, which is how a leg selects a row subset:
/// CONFORMANCE.md §5's progressive leg is "real CLI, rows T4–T6, T11–T13" — and T15 since
/// RE-1040 — i.e. a <c>--filter</c> expression rather than an edit to this file. A row that leaves
/// the filter leaves the leg, so the two move together or the leg quietly stops asking.</para>
/// </remarks>
public sealed class ContractMatrixTests
{
    /// <summary>
    /// Row T16's <c>--pages</c> value: a selection that overruns every fixture in this lane, on
    /// either binary.
    /// </summary>
    /// <remarks>
    /// Far past the end rather than one page past it, so the row needs no page count of its own and
    /// says the same thing to two binaries that paginate the same workbook differently — the stub's
    /// document is three pages, the engine's two. FS-10 OPEN-10 names the <b>smallest</b> page the
    /// selection reaches past the end, which is why the row asserts the value it typed and not the
    /// number in the message: that number is a property of the document and differs per binary.
    /// </remarks>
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
        // them. The engine writes one here, W5002, for the font it substitutes; the stub writes none.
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

        // C1 first, and not as scenery: FS-16 §5 runs step 5 after the convert of step 3, and
        // `pages.count` is the one thing step 5 needs from that report. C3's selection is clamped
        // to it (Invocations.ThumbnailPages) because FS-10 OPEN-10 refuses one that overruns the
        // document — row T16 is that refusal. Reading the count rather than assuming a fixture
        // property is also what keeps this row binary-agnostic: the same two sheets paginate to
        // three pages on the stub and to two on the engine, and the row holds on both.
        string reportPath = scratch.File("report.json");
        CliUnderTest.Result convert = CliUnderTest.Run(
            Invocations.C1(input, scratch.File("out.pdf"), reportPath));

        convert.ExitCode.ShouldBe(0, convert.StdErr);
        int pageCount = CompatReport
            .ReadAndAssertStandingAssertions(reportPath, convert, "convert")
            .PageCount;

        // The directory is the caller's to create. FS-10 OPEN-21's shipped fallback makes an absent
        // `-o` directory invalid input under `--format png`, refused before the input is opened —
        // so every C3 caller creates it, the worker (FS-16 §5 step 5) included.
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

    /// <summary>
    /// The other half of row T5 — "stderr message mentions password removal". A remedy the user can
    /// act on is the FS-10 §4 exit-3 contract ("Message says exactly what and the remedy").
    /// </summary>
    /// <remarks>
    /// Its own test, and stub-only, because it is the one claim in the row that this fixture cannot
    /// put to the real binary: CONFORMANCE.md OPEN-D. The class assertions above hold on both
    /// binaries and stay on the leg; only the message claim is declined, for the same reason
    /// assertion 6 is declined at the assertion rather than by deleting the rows that trip it.
    /// </remarks>
    [StubOnlyFact(RealLegGaps.OpenD)]
    [Trait("Row", "T5")]
    public void T5_the_message_names_the_remedy_for_a_password_protected_container()
    {
        CliUnderTest.Result run = AssertInvalidInput("T5-remedy", Fixtures.Encrypted);

        run.StdErr.ShouldContain("password", Case.Insensitive);
    }

    [Fact]
    [Trait("Row", "T6")]
    public void T6_a_zip_that_is_not_a_workbook_is_invalid_input()
    {
        AssertInvalidInput("T6", Fixtures.Renamed);
    }

    // ---- T7: xlsm with VBA -> exit 2, output written -----------------------------------------

    [Fact]
    [Trait("Row", "T7")]
    public void T7_a_workbook_with_a_vba_project_converts_and_reports_the_vba_contract()
    {
        using var scratch = ScratchDirectory.ForRow("T7");
        string input = RepoPaths.Fixture(Fixtures.Vba);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        // Every expectation this row has of a VBA workbook comes from VbaContract, and nothing else
        // in this file states any of it: CONFORMANCE.md OPEN-A says these values move the day the
        // RFC is ruled on, and both rows have to move with them in one edit.
        run.ExitCode.ShouldBe(VbaContract.ExitCode, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        AssertVbaContract(report);

        // "output written" — exit <= 2 means the document exists (FS-10 §4 scripting contract).
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    // ---- T8: resource limit -> exit 4, no output ---------------------------------------------

    [StubOnlyFact(RealLegGaps.OpenBZipBombFixture)]
    [Trait("Row", "T8")]
    public void T8_a_resource_limit_deletes_the_output_and_reports_resource_limit()
    {
        using var scratch = ScratchDirectory.ForRow("T8");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            StubOnlyHook("PLAY_STUB_EXIT", "4"));

        run.ExitCode.ShouldBe(4, run.StdErr);
        AssertStreamContract(run, output);

        // status `resource-limit` is §1 assertion 2's ladder value for exit 4, asserted centrally.
        CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
    }

    // ---- T9: timeout -> exit 4 with W8109 ---------------------------------------------------

    [StubOnlyFact(RealLegGaps.OpenB)]
    [Trait("Row", "T9")]
    public void T9_a_timeout_reports_resource_limit_and_carries_W8109()
    {
        using var scratch = ScratchDirectory.ForRow("T9");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1WithTimeout(RepoPaths.Fixture(Fixtures.Valid), output, reportPath, 1),
            StubOnlyHook("PLAY_STUB_SLEEP_MS", "1500"));

        run.ExitCode.ShouldBe(4, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        // W8109 is what lets the worker tell `failed/timeout` from `failed/resource_limit`
        // (FS-16 §5 step 4) — the two share exit 4, so the code is the only discriminator.
        report.WarningCodes.ShouldContain("W8109");
        report.WarningMessage("W8109").ShouldContain("1", Case.Sensitive);
        report.WarningMessage("W8109").ShouldContain("timeout", Case.Insensitive);
    }

    // ---- T10: internal error -> exit 5, no report --------------------------------------------

    [StubOnlyFact(RealLegGaps.OpenB)]
    [Trait("Row", "T10")]
    public void T10_an_internal_error_exits_5_and_asks_for_an_issue()
    {
        using var scratch = ScratchDirectory.ForRow("T10");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            StubOnlyHook("PLAY_STUB_EXIT", "5"));

        run.ExitCode.ShouldBe(5, run.StdErr);
        AssertStreamContract(run, output);

        // FS-10 §4: "Message asks to file an issue with --verbose log; never silently swallowed."
        run.StdErr.ShouldContain("issue", Case.Insensitive);
        run.StdErr.ShouldContain("--verbose", Case.Sensitive);

        // §3's hook table: exit 5 produces no report. The worker maps this to
        // failed/internal_error plus an ops alert on the strength of the exit code alone. This is
        // also why exit 5 is outside assertion 1's "exit <= 4" scope.
        File.Exists(reportPath).ShouldBeFalse(
            "PLAY_STUB_EXIT=5 simulates a crash, and a crashed run has no report to write.");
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

    // ---- T12: diagnose, VBA file -> exit 2 --------------------------------------------------

    // OPEN-A, not a real-CLI defect. §2 gives this row exit 2 / `unsupported-content` on FS-16
    // §13's authority; the real binary follows FS-09 §3 and exits 1 with W1010. Both are a
    // normative text, RFC-0001 §2 asks which governs, and nothing here anticipates the answer — so
    // the row declines against the real binary and is rostered, the same shape T8–T10 use. Its
    // twin T7 states the same expectation through the same VbaContract and carries no attribute:
    // see RealLegGaps.OpenA for why a skip no leg observes is worse than none.
    [StubOnlyFact(RealLegGaps.OpenA)]
    [Trait("Row", "T12")]
    public void T12_diagnose_on_a_vba_file_reports_the_vba_contract_and_still_writes_no_document()
    {
        using var scratch = ScratchDirectory.ForRow("T12");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C4(RepoPaths.Fixture(Fixtures.Vba), reportPath));

        // Same single source as T7: OPEN-A moves both rows or neither.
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

        AssertTheSandboxWasAcknowledged(run, report);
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
    /// <para>What it deliberately does not read: <c>sheets[]</c>. The two binaries answer
    /// differently there — the engine's payload section is empty because nothing was laid out, the
    /// stub's lists the workbook's declared sheets on every terminal condition, including T8's —
    /// and no FS section says which a refused run should carry. <c>pages.count</c> is the field
    /// FS-09 §2 does pin for this case ("0 for diagnose / failures"), and it is the one asserted.
    /// </para>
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

    // ---- helpers ---------------------------------------------------------------------------

    /// <summary>
    /// Row T14's per-binary trigger — the one §2 row whose two trigger cells ask for different
    /// assertions rather than the same ones twice.
    /// </summary>
    /// <remarks>
    /// The stub's cell is "acknowledge no-op", and the acknowledgement is observable: a line on
    /// stderr and <c>sandbox: true</c> in the free-form <c>options</c> echo. Neither is pinned for
    /// the real CLI — FS-10 §7 says the effective values are echoed but names no key, and no FS
    /// pins a wording — so asserting them against the real binary would be this suite inventing
    /// contract. The real cell instead reads "FS-12 §16 … asserted by the engine's own
    /// SEC-sandbox-options fixture, not re-tested here", which leaves the row's own claim as the
    /// exit code the caller already asserted: the variable does not fail the run.
    /// </remarks>
    /// <param name="run">The invocation's outcome.</param>
    /// <param name="report">Its report.</param>
    private static void AssertTheSandboxWasAcknowledged(CliUnderTest.Result run, CompatReport report)
    {
        if (!string.Equals(CliUnderTest.Kind, CliUnderTest.StubKind, StringComparison.Ordinal))
        {
            return;
        }

        run.StdErr.ShouldContain("RENDLIO_SANDBOX=1", Case.Sensitive);

        // Non-vacuous only because StubFidelityTests runs the same invocation without the variable
        // and asserts this reads false; on its own, a constant would satisfy it.
        report.Option("sandbox").GetBoolean().ShouldBeTrue();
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
    /// <para>Shared by the two rows rather than spelled twice, and asserted at all because the two
    /// binaries once disagreed about it: until RE-1037 the stub echoed <c>timeout</c> and
    /// <c>maxMemoryMb</c>, which no normative table names, so these rows were green on the stub and
    /// red the moment they were pointed at a binary implementing §7.1. A key this suite reads is a
    /// key both binaries have to write.</para>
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

    /// <summary>
    /// A hook that exists only on the stub (CONFORMANCE.md §3), guarded so that a row reaching one
    /// without <see cref="StubOnlyFactAttribute"/> fails loudly rather than sending a
    /// <c>PLAY_*</c> variable to a binary that ignores it. Lives on <see cref="CliUnderTest"/>
    /// because <see cref="StubHookTests"/> needs the same guard.
    /// </summary>
    /// <param name="name">The <c>PLAY_*</c> variable.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The environment overlay for the run.</returns>
    private static Dictionary<string, string> StubOnlyHook(string name, string value) =>
        CliUnderTest.StubOnlyHook(name, value);

    private static string Sha256Of(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
