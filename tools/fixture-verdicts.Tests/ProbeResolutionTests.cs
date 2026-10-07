using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The one decision in the probe verb that is not COM: how an observation maps onto the verdict
/// enum. It is a pure function precisely so it can be covered here, with no Excel and no Windows —
/// and it is the rule that stops the driver from quietly turning a discovered defect into a
/// documented feature.
/// </summary>
public sealed class ProbeResolutionTests
{
    [Fact]
    public void Excel_opening_it_always_wins()
    {
        // Including over a row that claimed a by-design refusal: that is exactly the case that found
        // four mis-declared SEC fixtures. An observation may overwrite an intent; the log line
        // XLV100 is what makes the human look.
        ProbeRun.Resolve(Opened, null).ShouldBe(Verdict.Opens);
        ProbeRun.Resolve(Opened, Row(Verdict.Opens)).ShouldBe(Verdict.Opens);
        ProbeRun.Resolve(Opened, Row(Verdict.RefusesByDesign)).ShouldBe(Verdict.Opens);
        ProbeRun.Resolve(Opened, Row(Verdict.RefusesUndeclared)).ShouldBe(Verdict.Opens);
    }

    [Fact]
    public void A_declared_refusal_survives_being_refused_again()
    {
        ProbeRun.Resolve(Refused, Row(Verdict.RefusesByDesign)).ShouldBe(Verdict.RefusesByDesign);
    }

    [Fact]
    public void A_refusal_nothing_declared_is_undeclared_and_stays_that_way()
    {
        // The two transitions that make an accidental invalidity impossible to hide: a workbook that
        // used to open, and one nobody has classified yet, both land on the verdict the gate refuses
        // to pass without an owner.
        ProbeRun.Resolve(Refused, Row(Verdict.Opens)).ShouldBe(Verdict.RefusesUndeclared);
        ProbeRun.Resolve(Refused, null).ShouldBe(Verdict.RefusesUndeclared);
        ProbeRun.Resolve(Refused, Row(Verdict.RefusesUndeclared)).ShouldBe(Verdict.RefusesUndeclared);
    }

    [Fact]
    public void The_probe_can_never_promote_a_refusal_to_by_design_on_its_own()
    {
        // Restating the point of the whole class as one assertion: the only way a row becomes
        // by-design is a human editing the ledger, because only a README can declare intent.
        string[] fromEverywhere =
        [
            ProbeRun.Resolve(Refused, null),
            ProbeRun.Resolve(Refused, Row(Verdict.Opens)),
            ProbeRun.Resolve(Refused, Row(Verdict.RefusesUndeclared)),
        ];

        fromEverywhere.ShouldAllBe(verdict => verdict == Verdict.RefusesUndeclared);
    }

    private static OpenOutcome Opened => new(Opened: true, "");

    private static OpenOutcome Refused => new(Opened: false, "Open method of Workbooks class failed");

    private static VerdictRow Row(string verdict) => new(
        TestRepo.DefaultWorkbook,
        "0e01502e6ecce222383d49189150d2d5e58e17d3522bd044810809f08d36f139",
        verdict,
        UnsafeToProbe: false,
        "spec/fixtures/PARSE/thing/README.md §Intent — a synthetic row",
        "16.0.20326",
        verdict == Verdict.RefusesUndeclared ? "Bug: something" : null);
}
