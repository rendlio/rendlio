namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The two CONFORMANCE.md §3 hooks no §2 row reaches: <c>PLAY_STUB_EXIT=0</c> and
/// <c>PLAY_STUB_EXIT=2</c>.
/// </summary>
/// <remarks>
/// <para>§3's table gives each hook a consumer, and for these two it is not this suite — the
/// "worker unit tests of the <c>done</c> path" and the "worker exit-mapping tests without an .xlsm
/// fixture" are B2 items that do not exist yet. That is precisely why they are pinned here: the
/// hooks are a published contract the moment CONFORMANCE.md lands, and until something executes
/// them a stub edit can retire either one and leave every gate in the repo green. The worker WI
/// would then discover it against a binary that had quietly stopped honouring the table.</para>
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
    public void PLAY_STUB_EXIT_0_simulates_a_licensed_clean_run_with_no_watermark_warning()
    {
        using var scratch = ScratchDirectory.ForRow("hook-exit-0");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            CliUnderTest.StubOnlyHook("PLAY_STUB_EXIT", "0"));

        // §3: "force one warn warning → status warnings, exit 1".
        run.ExitCode.ShouldBe(0, run.StdErr);
        run.StdOut.ShouldBeEmpty("FS-10 §1: human text is on stderr.");

        // licensedRun: this is the one invocation in the suite that simulates a licence, so it is
        // the one exempt from CONFORMANCE.md §1 assertion 5 — and the exemption is the subject.
        var report = CompatReport.ReadAndAssertStandingAssertions(
            reportPath, run, "convert", licensedRun: true);

        // The whole point of the hook. Exit 0 is only reachable with an empty warnings[] under the
        // FS-09 §4 ladder, so a W9001 that survived here would be a contradiction the worker's
        // `done` path would inherit.
        report.WarningCodes.ShouldBeEmpty(
            "A licensed clean run carries no warnings at all — W9001 least of all (FS-15 §9).");
        report.FeaturesWithStatus("unsupported").ShouldBeEmpty();

        // Exit 0 is a converted document, not a skipped one.
        PdfStructure.ReadAndAssertParseable(output).ShouldHavePageCount(report.PageCount);
        report.PageCount.ShouldBeGreaterThanOrEqualTo(1);
    }

    [StubOnlyFact(RealLegGaps.PlayHooks)]
    [Trait("Row", "hook")]
    public void PLAY_STUB_EXIT_2_forces_one_unsupported_feature_entry()
    {
        using var scratch = ScratchDirectory.ForRow("hook-exit-2");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // On valid.xlsx deliberately: §3 gives this hook to "worker exit-mapping tests without an
        // .xlsm fixture", so the fixture must be one that would otherwise exit 1.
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
