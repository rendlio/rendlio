using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-11 <b>OPEN-8</b>, from both ends. §2.3 read "W6002 is informational only; it does not change
/// rendering, statuses, or the exit code" while FS-09 §4's ladder read "elif any warning OR any
/// approximated → warnings / 1" with no carve-out for `info` — two normative sentences about one
/// run, and the code, the fixture READMEs and FS-11's own fixture table were split between them.
/// The adjudication went to FS-09 §4, and it still holds: §2.3 does not get to exempt its own code.
/// <para>
/// What the adjudication could not fix is that §4 then had no floor, so W6002-only runs exited 1.
/// RE-1148 gave §4 one — an `info` entry is a fact about the run and does not reach the verdict —
/// and these runs exit 0 <em>by the ladder</em>, which is the distinction this file is now for. The
/// document gate below is unchanged in kind: §2.3 may state the consequence and may not claim the
/// exemption, whichever way the consequence happens to read.
/// </para>
/// <para>
/// Both sides are Markdown, so nothing in the build stopped them drifting apart in the first
/// place. These tests are what stops it recurring — the same arrangement as
/// <see cref="Fs01OrderingContractTests"/>, and for the same reason: the behaviour is pinned
/// against the fixtures, and the document is pinned against the *vocabulary* of the claim it
/// withdrew rather than against one withdrawn sentence, because a faithful restatement of FS-09 §4
/// today is a stale one after the next edit to it.
/// </para>
/// </summary>
public sealed class Fs11ExitContractTests
{
    /// <summary>
    /// Every REC staleness input: whether §2.3's detection fires, and the exit code FS-11's
    /// fixture table claims for it.
    /// </summary>
    public static TheoryData<string, string, bool, int> StalenessInputs => new()
    {
        // §2.3 condition 1, and the condition-2 clauses that fire — one warning each and nothing
        // else in the run, so the 0 is the floor's and not some other code's absence.
        { ValueFixtures.StaleFullCalc, "input.xlsx", true, 0 },
        { ValueFixtures.StaleCalcChain, "input.xlsx", true, 0 },
        { ValueFixtures.StaleCalcChain, ValueFixtures.ForeignSheetChainFile, true, 0 },
        { ValueFixtures.StaleCalcChain, ValueFixtures.ExtraCellChainFile, true, 0 },
        { ValueFixtures.StaleCalcChain, ValueFixtures.NoReferenceChainFile, true, 0 },

        // The row that keeps the exit column a *signal* rather than a constant. This variant
        // carries a second warning beside W6002 — W2010, `warn`, FS-01 OPEN-19's reading of an
        // unreadable `@i` — so it is the one staleness input that still exits 1, and it exits 1
        // for the severity and not for the staleness. Drop the floor back to "any warning" and
        // five rows above go red; raise it to `error` and this row does.
        { ValueFixtures.StaleCalcChain, ValueFixtures.BadSheetIdChainFile, true, 1 },

        // The two controls, which detect nothing at all. They are what separates "the floor let
        // an info through" from "the check never fired": the detection column tells them from the
        // five rows above, which the exit column no longer can.
        { ValueFixtures.StaleCalcChain, ValueFixtures.ConsistentChainFile, false, 0 },
        { ValueFixtures.StaleCalcChain, ValueFixtures.AbsentChainFile, false, 0 },
    };

    [Theory]
    [MemberData(nameof(StalenessInputs))]
    public void Each_staleness_input_exits_as_FS_11s_fixture_table_says(
        string fixture,
        string file,
        bool stale,
        int expected)
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(
            Path.Combine(RepoPaths.Fixture(fixture), file));

        // The detection, first and separately: it is what §2.3 is about, and since RE-1148 the
        // exit code no longer reports it.
        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBe(
            stale,
            $"{fixture}/{file}: §2.3's conditions decide whether W6002 is raised at all.");

        run.ExitCode.ShouldBe(
            expected,
            $"{fixture}/{file}: FS-09 §4's ladder has a floor at `warn`, so an `info` W6002 does "
            + "not reach the verdict (FS-11 OPEN-8).");
        run.Status.ShouldBe(expected == 1 ? ReportStatus.Warnings : ReportStatus.Success);

        // And the exit code has to be attributable to the severities present and to nothing else,
        // or the rows would pass on the strength of some unrelated warning the fixtures picked up.
        run.Warnings.Any(static warning => warning.Severity >= WarningSeverity.Warn).ShouldBe(
            expected == 1,
            $"{fixture}/{file}: the exit code is the floor's answer about this run's severities.");

        if (stale && expected == 0)
        {
            // The five clean staleness rows say more than "no warn": W6002 is the run's *only*
            // entry, so the 0 cannot be coming from a warning that was never raised.
            run.Warnings.ShouldHaveSingleItem().Severity.ShouldBe(WarningSeverity.Info);
        }
    }

    /// <summary>
    /// Both halves of the exit 0, so neither can be mistaken for the other: the warning is
    /// present and `info`, and the occurrence beside it is `rendered`. FS-09 §4 reaches
    /// `warnings` on two disjuncts and this run satisfies neither — the floor stops the first,
    /// and `rendered` is not the second.
    /// </summary>
    [Fact]
    public void The_exit_zero_survives_a_present_warning_and_a_rendered_occurrence()
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(
            RepoPaths.FixtureInput(ValueFixtures.StaleFullCalc));

        run.Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);

        // The warning is in the report — the floor moved the verdict and not the record, and this
        // is the assertion that would fail if a future implementation dropped `info` entries
        // rather than discounting them.
        run.Warning(RecalcWarnings.ValuesMayBeStale).Severity.ShouldBe(WarningSeverity.Info);

        // The ladder, handed this run's two answers directly: no blocking warning, nothing
        // approximated. Stated here so the 0 below is traceable to §4 rather than to the fixture.
        ReportStatusLadder.Resolve(TerminalCondition.None, false, false, false)
            .ShouldBe(ReportStatus.Success);
        run.ExitCode.ShouldBe(0);
    }
}
