using System.Globalization;
using System.Security.Cryptography;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md §2, executed. One row per test — T1..T12 and T14 as facts, T13's four usage
/// errors as a theory: seventeen invocations of the binary under test, each one of the four §1
/// shapes verbatim with paths substituted, each with <c>RENDLIO_SANDBOX=1</c>.
/// </summary>
/// <remarks>
/// <para>The suite is the swap-day proof, so it asserts the <em>contract</em> and nothing about
/// how the stub implements it: exit codes, report content, output presence, stream discipline.
/// Rows T8, T9 and T10 are the exception, and deliberately so — the table gives them a stub-only
/// trigger because the real CLI has no way to force those outcomes (OPEN-B), so they assert
/// through <see cref="StubOnlyHook"/>, which fails rather than passes if the binary under test is
/// not the stub.</para>
/// <para>Every row's standing assertions (schema validity, exit-code consistency, absent
/// <c>input.fileName</c>) run inside
/// <see cref="CompatReport.ReadAndAssertStandingAssertions"/>, so a row's own body carries only
/// what §2's "Report assertions" column says.</para>
/// </remarks>
public sealed class ContractMatrixTests
{
    // ---- T1: valid xlsx -> exit 0 -----------------------------------------------------------

    [Fact]
    public void T1_valid_workbook_converts_with_the_watermark_warning_and_exits_1()
    {
        using var scratch = ScratchDirectory.ForRow("T1");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(1, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("warnings");

        // Assertion 5 — watermark honesty. The playground runs licence-less by design (FS-16 §1),
        // so a convert that reported no W9001 would mean a licence leaked into this lane.
        report.WarningCodes.ShouldContain("W9001");
        report.Root.GetProperty("warnings").EnumerateArray()
            .Single(w => w.GetProperty("code").GetString() == "W9001")
            .GetProperty("severity").GetString().ShouldBe("warn");

        report.PageCount.ShouldBeGreaterThanOrEqualTo(1);
        report.SheetNames.ShouldBe(Fixtures.ValidSheetNames);
        report.InputSha256.ShouldBe(Sha256Of(input));
        report.InputSizeBytes.ShouldBe(new FileInfo(input).Length);
        report.Option("deterministic").GetBoolean().ShouldBeTrue();
        report.Option("timeout").GetInt32().ShouldBe(60);

        var pdf = PdfStructure.ReadAndAssertParseable(output);
        pdf.ShouldHavePageCount(report.PageCount);
    }

    // ---- T2: valid xlsx, PDF/A requested -> exit 1 -------------------------------------------

    [Fact]
    public void T2_pdfa_is_requested_through_format_and_the_options_echo_says_so()
    {
        using var scratch = ScratchDirectory.ForRow("T2");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C2(input, output, reportPath));

        run.ExitCode.ShouldBe(1, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("warnings");
        report.WarningCodes.ShouldContain("W9001");
        report.SheetNames.ShouldBe(Fixtures.ValidSheetNames);
        report.InputSha256.ShouldBe(Sha256Of(input));

        // The row's own assertion: "options echoes format pdfa". There is no --pdfa flag.
        report.Option("format").GetString().ShouldBe("pdfa");

        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    // ---- T3: thumbnails -> exit 1 ------------------------------------------------------------

    [Fact]
    public void T3_thumbnails_are_written_one_png_per_selected_page()
    {
        using var scratch = ScratchDirectory.ForRow("T3");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string thumbnails = scratch.File("thumbs");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C3(input, thumbnails));

        run.ExitCode.ShouldBe(1, run.StdErr);
        AssertStreamContract(run, thumbnails);

        // "thumb-1.png..thumb-N.png exist (N <= 3), each a valid PNG (signature + decode)".
        string[] written = [.. Directory.EnumerateFiles(thumbnails).Order(StringComparer.Ordinal)];
        written.ShouldNotBeEmpty("C3 selects --pages 1-3, so at least one thumbnail is due.");
        written.Length.ShouldBeLessThanOrEqualTo(3);

        for (int page = 1; page <= written.Length; page++)
        {
            string expected = Path.Combine(
                thumbnails,
                $"thumb-{page.ToString(CultureInfo.InvariantCulture)}.png");

            File.Exists(expected).ShouldBeTrue(
                $"--png-pattern \"thumb-{{page}}.png\" should have produced '{expected}'. Written: "
                + string.Join(", ", written.Select(Path.GetFileName)));

            (int width, int height) = PngStructure.ReadAndAssertDecodes(expected);
            width.ShouldBeGreaterThan(0);
            height.ShouldBeGreaterThan(0);
        }

        // No report is requested by C3, so nothing may appear beside the images.
        written.ShouldAllBe(file => file.EndsWith(".png", StringComparison.Ordinal));
    }

    // ---- T4/T5/T6: the invalid-input class -> exit 3, report written -------------------------

    [Fact]
    public void T4_a_file_that_is_not_a_zip_is_invalid_input()
    {
        AssertInvalidInput("T4", Fixtures.NotAZip);
    }

    [Fact]
    public void T5_an_encrypted_cfb_container_is_invalid_input_and_the_message_names_the_remedy()
    {
        CliUnderTest.Result run = AssertInvalidInput("T5", Fixtures.Encrypted);

        // The row's own assertion: "stderr message mentions password removal". A remedy the user
        // can act on is the FS-10 §4 exit-3 contract ("Message says exactly what and the remedy").
        run.StdErr.ShouldContain("password", Case.Insensitive);
    }

    [Fact]
    public void T6_a_zip_that_is_not_a_workbook_is_invalid_input()
    {
        AssertInvalidInput("T6", Fixtures.Renamed);
    }

    // ---- T7: xlsm with VBA -> exit 2, output written -----------------------------------------

    [Fact]
    public void T7_a_workbook_with_a_vba_project_converts_and_reports_unsupported_content()
    {
        using var scratch = ScratchDirectory.ForRow("T7");
        string input = RepoPaths.Fixture(Fixtures.Vba);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        // Per FS-16 §13 `play-xlsm-with-vba`. CONFORMANCE.md OPEN-A records that FS-09 §3 would
        // classify a VBA project as `skipped`, which the §4 ladder would NOT turn into exit 2:
        // the conflict is a spine RFC to the M1 team, and this row moves the day that text does.
        run.ExitCode.ShouldBe(2, run.StdErr);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("unsupported-content");

        // "output written" — exit <= 2 means the document exists (FS-10 §4 scripting contract).
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);

        JsonUnsupportedVbaEntry(report);
    }

    // ---- T8: resource limit -> exit 4, no output ---------------------------------------------

    [Fact]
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

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("resource-limit");
    }

    // ---- T9: timeout -> exit 4 with W8109 ---------------------------------------------------

    [Fact]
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
        report.Status.ShouldBe("resource-limit");

        // W8109 is what lets the worker tell `failed/timeout` from `failed/resource_limit`
        // (FS-16 §5 step 4) — the two share exit 4, so the code is the only discriminator.
        report.WarningCodes.ShouldContain("W8109");
        report.WarningMessage("W8109").ShouldContain("1", Case.Sensitive);
        report.WarningMessage("W8109").ShouldContain("timeout", Case.Insensitive);
    }

    // ---- T10: internal error -> exit 5, no report --------------------------------------------

    [Fact]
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
        // failed/internal_error plus an ops alert on the strength of the exit code alone.
        File.Exists(reportPath).ShouldBeFalse(
            "PLAY_STUB_EXIT=5 simulates a crash, and a crashed run has no report to write.");
    }

    // ---- T11: diagnose, clean file -> exit 0 -------------------------------------------------

    [Fact]
    public void T11_diagnose_on_a_clean_file_exits_0_writes_no_document_and_leaks_no_cell_text()
    {
        using var scratch = ScratchDirectory.ForRow("T11");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C4(input, reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        run.StdOut.ShouldBeEmpty("FS-10 §1: stdout carries document bytes only, and only for -o -.");

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "diagnose");
        report.Status.ShouldBe("success");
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

    [Fact]
    public void T12_diagnose_on_a_vba_file_exits_2_and_still_writes_no_document()
    {
        using var scratch = ScratchDirectory.ForRow("T12");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C4(RepoPaths.Fixture(Fixtures.Vba), reportPath));

        run.ExitCode.ShouldBe(2, run.StdErr);
        run.StdOut.ShouldBeEmpty();

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "diagnose");
        report.Status.ShouldBe("unsupported-content");
        report.PageCount.ShouldBe(0);
        JsonUnsupportedVbaEntry(report);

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
    /// <param name="label">Which usage error, for the scratch directory name.</param>
    [Theory]
    [InlineData("unknown-command")]
    [InlineData("missing-output")]
    [InlineData("strict-v1")]
    [InlineData("unknown-sheet")]
    public void T13_a_usage_error_exits_3_with_a_message_and_no_output(string label)
    {
        using var scratch = ScratchDirectory.ForRow($"T13-{label}");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        string[] arguments = label switch
        {
            "unknown-command" => ["transmogrify", input, "-o", output, "--report", reportPath],
            // C1 without its -o: convert has no default output.
            "missing-output" => ["convert", input, "--deterministic", "--report", reportPath],
            // FS-10 §2: strict-v1 before the recalculation gate is exit 3, "not available in this
            // build" — never a silent fall back to off.
            "strict-v1" => [.. Invocations.C1(input, output, reportPath), "--recalculate", "strict-v1"],
            // FS-10 §2: --sheets matches exactly and case-sensitively; an unknown name is exit 3
            // rather than an empty document.
            "unknown-sheet" => [.. Invocations.C1(input, output, reportPath), "--sheets", "NoSuchSheet"],
            _ => throw new InvalidOperationException($"Unhandled usage-error case '{label}'."),
        };

        CliUnderTest.Result run = CliUnderTest.Run(arguments);

        run.ExitCode.ShouldBe(3, run.StdErr);
        run.StdErr.ShouldNotBeEmpty("FS-10 §4: an exit-3 message says what is wrong and the remedy.");
        AssertStreamContract(run, output);

        // No pipeline ever ran, so there is nothing to report on. Asserted, because the exemption
        // in assertion 1 is only sound if these invocations genuinely produce no report.
        File.Exists(reportPath).ShouldBeFalse(
            "A usage error runs no pipeline, so it writes no report (CONFORMANCE.md §1 assertion 1).");
    }

    // ---- T14: sandbox acknowledgement -------------------------------------------------------

    [Fact]
    public void T14_the_sandbox_env_var_is_acknowledged_and_does_not_fail_the_run()
    {
        using var scratch = ScratchDirectory.ForRow("T14");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // RENDLIO_SANDBOX=1 is set on every row already (CliUnderTest.Run); this row exists to
        // assert the run does not fail *because of* the variable, and that it is acknowledged
        // rather than ignored.
        CliUnderTest.Result run = CliUnderTest.Run(Invocations.C1(input, output, reportPath));

        run.ExitCode.ShouldBe(1, run.StdErr);
        run.StdErr.ShouldContain("RENDLIO_SANDBOX=1", Case.Sensitive);
        AssertStreamContract(run, output);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("warnings");

        // FS-12 §16's hard-disabling of --fonts-dir / --use-system-fonts / strict-v1 under the
        // sandbox is asserted by the engine's own SEC-sandbox-options fixture, not re-tested here.
        report.Option("sandbox").GetBoolean().ShouldBeTrue();
    }

    // ---- helpers ---------------------------------------------------------------------------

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
        // processing, so unlike T13 there IS a report.
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Status.ShouldBe("invalid-input");
        report.InputSha256.ShouldBe(Sha256Of(input));

        return run;
    }

    /// <summary>
    /// CONFORMANCE.md §1 assertions 3 and 4: nothing on stdout (no row uses <c>-o -</c>), and no
    /// document at the output path once the exit code is 3, 4 or 5.
    /// </summary>
    /// <param name="run">The invocation's outcome.</param>
    /// <param name="documentPath">The <c>-o</c> path the invocation was given.</param>
    private static void AssertStreamContract(CliUnderTest.Result run, string documentPath)
    {
        run.StdOut.ShouldBeEmpty(
            $"'{run.CommandLine}' wrote to stdout. FS-10 §1: stdout carries only document bytes, "
            + "and only when -o is '-'; human text is on stderr.");

        if (run.ExitCode < 3)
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
    /// The VBA <c>unsupported</c> entry rows T7 and T12 both require: present, <c>count</c> at
    /// least 1, and a registry-shaped id.
    /// </summary>
    /// <param name="report">The report to inspect.</param>
    private static void JsonUnsupportedVbaEntry(CompatReport report)
    {
        System.Text.Json.JsonElement[] unsupported = report.FeaturesWithStatus("unsupported");
        unsupported.ShouldNotBeEmpty("status is unsupported-content, so features[] must say why.");

        System.Text.Json.JsonElement vba = unsupported.ShouldHaveSingleItem();
        vba.GetProperty("id").GetString().ShouldBe(
            "F-PARSE-macros",
            "The VBA row's feature id is the registered one from spec/features.yaml — the report "
            + "is a machine contract, so an ad-hoc id would be unresolvable to a consumer.");
        vba.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1);
    }

    /// <summary>
    /// A hook that exists only on the stub (CONFORMANCE.md §3). Asserts the binary under test is
    /// the stub before using it, so pointing <c>CLI_UNDER_TEST</c> at the real CLI fails these
    /// rows loudly instead of running a stub trigger against a binary that ignores it.
    /// </summary>
    /// <param name="name">The <c>PLAY_*</c> variable.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The environment overlay for the run.</returns>
    private static Dictionary<string, string> StubOnlyHook(string name, string value)
    {
        CliUnderTest.Kind.ShouldBe(
            CliUnderTest.StubKind,
            $"'{name}' is a stub-only hook, and CLI_UNDER_TEST_KIND says the binary under test is "
            + $"'{CliUnderTest.Kind}'. The real-CLI triggers for rows T8-T10 are CONFORMANCE.md "
            + "OPEN-B and arrive with the binary-agnostic suite, not here.");

        return new Dictionary<string, string>(StringComparer.Ordinal) { [name] = value };
    }

    private static string Sha256Of(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
