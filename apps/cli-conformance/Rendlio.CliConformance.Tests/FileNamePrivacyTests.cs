namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md §1 standing assertion 6 — <c>input.fileName</c> absent from every report a
/// worker-shaped invocation produces — stated as its own subject, so that declining it against the
/// real binary is one rostered skip rather than the loss of every row that happens to write a
/// report.
/// </summary>
/// <remarks>
/// <para><strong>Why this class exists at all.</strong> Assertion 6 is the only standing assertion
/// whose answer differs by binary, and it is the only one CONFORMANCE.md gives an open row of its
/// own (OPEN-C). <see cref="CompatReport.ReadAndAssertStandingAssertions"/> applies it on every row
/// against the stub and skips it against the real CLI; without a test carrying the contract, that
/// skip would be a conditional in a helper — invisible to <see cref="RealLegRosterTests"/>, absent
/// from every run's results, and therefore exactly the "skipped contract reads as a kept one"
/// failure the roster mechanism was built against. Here it is a rostered
/// <see cref="StubOnlyFactAttribute"/> like rows T8–T10, with the document that owes the answer
/// named in the reason.</para>
/// <para><strong>Redundant on the stub leg, deliberately.</strong> Every §2 row already asserts it
/// there. The value is on the other leg, where this is the one row whose skip says which contract
/// the real binary is not being held to and why — and, through the roster, the one place a diff has
/// to be written to add or remove that decline.</para>
/// <para>C4 is the shape it drives: diagnose needs parsing and reporting only (CONFORMANCE.md §5),
/// so it is the shape a diagnose-capable engine build can answer, and FS-09 §5 makes diagnose the
/// privacy mode — the mode where a filename echoed into a durable, machine-readable artefact is
/// least defensible.</para>
/// </remarks>
[Trait("Row", "privacy")]
public sealed class FileNamePrivacyTests
{
    [StubOnlyFact(RealLegGaps.OpenC)]
    public void A_worker_shaped_invocation_writes_no_input_fileName()
    {
        using var scratch = ScratchDirectory.ForRow("privacy");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C4(RepoPaths.Fixture(Fixtures.Valid), reportPath));

        // The row's own premise before its assertion: a run that failed to produce a report would
        // make the check below unreachable, and one that failed for another reason would make it
        // an assertion about the wrong invocation. The standing block is what says so — and on
        // this leg it applies assertion 6 too, which is why the explicit call follows rather than
        // replaces it: one spelling of the contract, called from both places.
        run.ExitCode.ShouldBe(0, run.StdErr);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "diagnose");

        report.AssertFileNamePrivacy();
    }
}
