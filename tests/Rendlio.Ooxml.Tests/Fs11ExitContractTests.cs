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
    private const string Fs11 = "docs/FS/FS-11-recalculation.md";

    /// <summary>The clause OPEN-8 withdrew, quoted so the history is legible at the gate.</summary>
    private const string WithdrawnClause = "does not change rendering, statuses, or the exit code";

    /// <summary>The two fixture READMEs that carried the withdrawn claim beside FS-11 §2.3.</summary>
    private const string StaleFullCalcReadme = "spec/fixtures/REC/stale-fullcalc/README.md";
    private const string StaleCalcChainReadme = "spec/fixtures/REC/stale-calcchain/README.md";

    /// <summary>
    /// Ways §2.3 could claim exemption from FS-09 §4 again. A gate on the withdrawn sentence alone
    /// would not have held: any of these phrasings reinstates the conflict while leaving every
    /// assertion green.
    /// </summary>
    private static readonly string[] ExemptionVocabulary =
    [
        WithdrawnClause,
        "exit unchanged",
        "unchanged exit",
        "does not change the exit",
        "no change to the exit",
        "never changes the exit",
        "leaves the exit",
        "exit code is unaffected",
        "informational only",
    ];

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

    /// <summary>
    /// §2.3 states the consequence and points at FS-09 §4; it may not state an exemption from it.
    /// Scoped to §2.3 rather than to its closing paragraph, because a claim smuggled into a
    /// neighbouring paragraph is the same defect.
    /// </summary>
    [Fact]
    public void FS_11_2_3_claims_no_exemption_from_the_ladder()
    {
        string staleness = Section("### 2.3 Staleness detection");

        staleness.ShouldContain("FS-09 §4");
        staleness.ShouldContain("exits 0");
        staleness.ShouldContain("OPEN-8");

        foreach (string phrase in ExemptionVocabulary)
        {
            staleness.ShouldNotContain(
                phrase,
                Case.Insensitive,
                $"FS-11 §2.3 must claim no exemption from FS-09 §4's ladder, and '{phrase}' is one. "
                + "FS-09 §4 owns the status and the exit code; §2.3 states the consequence for "
                + "W6002 and points at it (FS-11 OPEN-8). If a future §2.3 sentence needs this "
                + "wording for an unrelated reason, that is a deliberate edit and this is the "
                + "review prompt for it.");
        }
    }

    /// <summary>
    /// The other end of the pointer, and the two rows §2.3 used to disagree with. Nothing here
    /// compares FS-11's text with FS-09's — that would be a second copy of the ladder with nothing
    /// tying it to the first, which is the drift FS-01 OPEN-36 was filed for.
    /// </summary>
    [Fact]
    public void The_ladder_and_the_fixture_rows_say_what_2_3_points_at()
    {
        string ladder = Section("## 4. Result status & exit-code derivation (normative)", "docs/FS/FS-09-compat-report.md");
        ladder.ShouldContain("any warn/error warning");
        ladder.ShouldContain("warnings / 1");

        // §4 says its floor in prose beside the pseudocode, because the pseudocode alone is what
        // §2.3 managed to misread the first time. That sentence is the far end of §2.3's pointer,
        // so it has to exist for the pointer to mean anything.
        ladder.ShouldContain("Severity enters this ladder once, as a floor");
        ladder.ShouldContain("OPEN-8");

        // FS-11's fixture table was the surface that said "exit unchanged by W6002"; both REC
        // staleness rows now name the exit code the theory above asserts.
        foreach (string row in (string[])["| REC-stale-fullcalc |", "| REC-stale-calcchain |"])
        {
            Row(row).ShouldContain("exit 0");
        }
    }

    /// <summary>
    /// The third surface, and the one every gate above is blind to. Both fixture READMEs carried
    /// the withdrawn claim — stale-fullcalc's in as many words ("Exit code unchanged by W6002"),
    /// stale-calcchain's by leaning on §2.3's sentence — and both now name exit 1. Nothing in the
    /// build ever read them, so reverting either would restore the documented contradiction with
    /// every other assertion in this file still green. A fixture README is the first thing the next
    /// implementer of this area reads, which makes it a front rather than a footnote.
    /// </summary>
    [Theory]
    [InlineData(StaleFullCalcReadme)]
    [InlineData(StaleCalcChainReadme)]
    public void Both_REC_staleness_READMEs_name_the_exit_code_and_claim_no_exemption(string readme)
    {
        string text = Doc(readme);

        text.ShouldContain(
            "exit 0",
            Case.Insensitive,
            $"{readme} must name the exit code the theory above asserts for its own input.");
        text.ShouldContain(
            "OPEN-8",
            Case.Sensitive,
            $"{readme} must point at the adjudication rather than restate the ladder.");

        foreach (string phrase in ExemptionVocabulary)
        {
            text.ShouldNotContain(
                phrase,
                Case.Insensitive,
                $"{readme} must claim no exemption from FS-09 §4's ladder, and '{phrase}' is one. "
                + "This README was one of the three surfaces OPEN-8 found promising exit 0; the "
                + "same wording here is the same conflict, one directory further from the FS.");
        }
    }

    [Fact]
    public void The_open_row_records_the_adjudication_and_the_clause_it_withdrew()
    {
        // Struck through and resolved, quoting the clause it replaced so the history survives it —
        // the shape FS-01 OPEN-36 established for a settled document conflict.
        string open8 = Row("| OPEN-8 |");

        open8.ShouldContain("~~");
        open8.ShouldContain("**Resolved**");
        open8.ShouldContain(WithdrawnClause);
        open8.ShouldContain("FS-09 §4's ladder wins");

        // And the re-read, because the row's five reasons were written against a ladder that has
        // since moved: reason (3) cited two suites as already pinning info-only → exit 1, and
        // RE-1148 re-aimed both. A resolved row whose argument has gone stale underneath it is
        // the same defect as an unresolved conflict, one document further back.
        open8.ShouldContain("RE-1148");

        // And the correction record for the disposition cell itself, which is the half of
        // this row `Row()` can only see while the cell stays on one line — it reads to the
        // first newline, so a cell split across a blank line renders outside the table it
        // corrects *and* leaves this gate asserting the surviving stump. That happened once,
        // on 2026-11-27; the format gate does not cover markdown, so this is what catches it.
        open8.ShouldContain("This cell said `rendered-with-warnings`");

        // OPEN-7 leaned on the withdrawn clause to bound its own blast radius ("can only add or
        // drop the informational W6002, which §2.3 says changes … no exit code"). With the clause
        // gone that sentence would have been quietly wrong, so it is corrected rather than left.
        string open7 = Row("| OPEN-7 |");
        open7.ShouldNotContain(WithdrawnClause);
        open7.ShouldContain("OPEN-8");
    }

    /// <summary>One section of a document, header included, up to the next heading of its level.</summary>
    private static string Section(string header, string relative = Fs11)
    {
        string document = Doc(relative);
        int start = document.IndexOf(header, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{header}' is gone from {relative}.");

        string boundary = header.StartsWith("###", StringComparison.Ordinal) ? "\n### " : "\n## ";
        int next = document.IndexOf(boundary, start + header.Length, StringComparison.Ordinal);
        return next < 0 ? document[start..] : document[start..next];
    }

    /// <summary>One table row, identified by the cell it starts with.</summary>
    private static string Row(string opening, string relative = Fs11)
    {
        string document = Doc(relative);
        int start = document.IndexOf(opening, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{opening}' is gone from {relative}.");

        int end = document.IndexOf('\n', start);
        return end < 0 ? document[start..] : document[start..end];
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));
}
