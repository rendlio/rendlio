namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The two CONFORMANCE.md §3 hooks no §2 row reaches: <c>PLAY_STUB_EXIT=1</c> and
/// <c>PLAY_STUB_EXIT=2</c>.
/// </summary>
/// <remarks>
/// <para>§3's table gives each hook a consumer, and for these two it is not this suite — they
/// serve the worker's exit-mapping tests. That is why they are pinned here: the hooks are a
/// published contract the moment CONFORMANCE.md lands, and until something executes them a stub
/// edit can retire either one and leave every gate in the repo green.</para>
/// <para>The three hooks §2 <em>does</em> use (<c>PLAY_STUB_EXIT=4</c>, <c>=5</c> and
/// <c>PLAY_STUB_SLEEP_MS</c>) stay in <see cref="ContractMatrixTests"/> as rows T8, T10 and T9;
/// this file deliberately does not restate them.</para>
/// <para>Stub-only, so both carry <see cref="StubOnlyFactAttribute"/> and skip — naming
/// CONFORMANCE.md §3 as the reason — when the binary under test is the real CLI, which never reads
/// <c>PLAY_*</c>. <see cref="CliUnderTest.StubOnlyHook"/> stays the backstop for a hook row that
/// forgets the attribute.</para>
/// </remarks>
public sealed class StubHookTests
{
    [StubOnlyFact(RealLegGaps.PlayHooks)]
    [Trait("Row", "hook")]
    public void PLAY_STUB_EXIT_1_forces_one_warning_and_exit_1()
    {
        using var scratch = ScratchDirectory.ForRow("hook-exit-1");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            CliUnderTest.StubOnlyHook("PLAY_STUB_EXIT", "1"));

        // §3: "force one warn warning → status warnings, exit 1".
        run.ExitCode.ShouldBe(1, run.StdErr);
        run.StdOut.ShouldBeEmpty("FS-10 §1: human text is on stderr.");

        // status `warnings` is the ladder's value for exit 1 (§1 assertion 2, central).
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        string code = report.WarningCodes.ShouldHaveSingleItem();
        report.WarningSeverity(code).ShouldBe("warn");
        report.FeaturesWithStatus("unsupported").ShouldBeEmpty();

        // Exit 1 still writes the document (FS-10 §4).
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }

    [StubOnlyFact(RealLegGaps.PlayHooks)]
    [Trait("Row", "hook")]
    public void PLAY_STUB_EXIT_2_forces_one_unsupported_feature_entry()
    {
        using var scratch = ScratchDirectory.ForRow("hook-exit-2");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // On valid.xlsx deliberately: §3 gives this hook to "worker exit-mapping tests without an
        // .xlsm fixture", so the fixture must be one that would otherwise exit 0.
        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            CliUnderTest.StubOnlyHook("PLAY_STUB_EXIT", "2"));

        run.ExitCode.ShouldBe(2, run.StdErr);
        run.StdOut.ShouldBeEmpty();

        // status `unsupported-content` is the ladder's value for exit 2 (§1 assertion 2, central).
        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        // §3: "force ONE unsupported feature entry". The count is the contract — a hook that
        // forced two would still exit 2 and still read as working.
        System.Text.Json.JsonElement forced =
            report.FeaturesWithStatus("unsupported").ShouldHaveSingleItem();
        forced.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

        // Which feature it names is not the hook's contract (and see the tier-2 note on that id):
        // what the report owes a consumer is an id of the registry's shape, so the entry resolves
        // to something rather than being free text.
        forced.GetProperty("id").GetString().ShouldNotBeNullOrWhiteSpace();

        // exit 2 still writes the document (FS-10 §4) — that is what separates it from exit 3.
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
    }
}
