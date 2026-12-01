using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/defined-name-today</c> — FS-04 §5.11's <b>Defined names</b> paragraph and
/// §5.1's computed operand, over the five kinds of name a CF formula can reach: a volatile clock
/// call, a sheet-scoped name shadowing a workbook-scoped one, arithmetic over a sheet-qualified
/// reference, an ordinary numeric name nothing references, and a name no formatting profile admits.
/// </summary>
/// <remarks>
/// <para><b>Written before the implementation, and asserting today's refusal.</b> No expression
/// evaluator is integrated in this build, so every rule here is refused and that is what the
/// behaviour assertions pin. The fixture's README states the three milestones in one table — today,
/// RE-1153 phase 3d and RE-1153 phase 3f — and
/// <see cref="The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on"/>
/// holds that table to the same shape. Nothing here is <c>Skip</c>ped.</para>
/// <para><b>`bad` is the rule that never flips.</b> `INDIRECT` is outside FS-11's formatting profile,
/// so `=A2&gt;bad` is refused at this milestone, at phase 3d and after phase 3f alike — which is what
/// separates this fixture from <c>CF/expression-gantt</c>, where W2502 reaches zero. Excel evaluates
/// it happily, and its answer is committed in `Sheet1!E2:E6` so that the disagreement is a fact
/// about the bytes rather than a claim in prose.</para>
/// </remarks>
public sealed class DefinedNameTodayFixtureTests
{
    /// <summary>The day the fixture is pinned to — `refdate`, and the `--reference-date` a run states.</summary>
    private static readonly DateOnly Reference = new(2026, 9, 11);

    /// <summary>The six names <c>xl/workbook.xml</c> declares, in ordinal order.</summary>
    private static readonly string[] Names = ["bad", "limit", "rate", "refdate", "today", "today"];

    private const string Readme = "spec/fixtures/CF/defined-name-today/README.md";

    [Fact]
    public void Sheet1_states_the_computed_operand_and_the_two_expression_rules_in_priority_order()
    {
        // The shape first. The `cellIs` operand is the property §5.1 turns on: `limit` is not a
        // literal and not a single-cell reference, so FS-01's parse front classifies it
        // CfOperandKind.Expression and keeps its text verbatim rather than dropping it.
        CfRunResult run = Sheet1();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, rule.Operator)).ShouldBe(
        [
            (1, CfRuleType.CellIs, (CfOperator?)CfOperator.GreaterThan),
            (2, CfRuleType.Expression, null),
            (3, CfRuleType.Expression, null),
        ]);

        run.Rules.Select(static rule => rule.Operands.Single().Kind).ShouldBe(
        [
            CfOperandKind.Expression,
            CfOperandKind.Expression,
            CfOperandKind.Expression,
        ]);

        run.Rules.Select(static rule => rule.Operands.Single().Str).ShouldBe(["limit", "A2=today", "A2>bad"]);
    }

    [Fact]
    public void Sheet2_states_one_rule_and_it_reads_the_name_the_sheet_scopes()
    {
        // The same formula text as Sheet1's priority-2 rule, on a sheet that scopes `today` to
        // `TODAY()+1`. Identical bytes in the rule, a different answer from the engine — which is
        // FS-11 §3.2 step 3, and which no assertion over the rule's own text could tell apart.
        CfRunResult run = Sheet2();

        run.Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe([(1, CfRuleType.Expression)]);
        run.Rules.Single().Operands.Single().Str.ShouldBe("A2=today");
    }

    [Fact]
    public void The_computed_operand_is_refused_with_the_code_this_build_still_raises()
    {
        // **Measured, not chosen.** FS-04 §5.1's amended paragraph says a computed operand the
        // engine refuses takes W2502 — "the causes are §5.11's preflight list and the code is
        // §5.11's, not W2501's" — and this build still raises W2501 with the older cause. That gap
        // is RE-1153 phase 3d's to close, and it is named in the README's milestone table; pinning
        // what the build DOES today is what makes the day it changes visible rather than silent.
        CfRunResult run = Sheet1();

        run.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(1);

        ReportWarning warning = run.Warning(CfWarnings.OperandNotLiteralOrCellRef);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldContain("'limit'", Case.Sensitive);
        warning.Location.ShouldBe(ReportLocation.ForCell(CfFixtureNames.DefinedNameTodaySheet, "A2:A6"));

        FeatureEntry entry = run.Feature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell(CfFixtureNames.DefinedNameTodaySheet, "A2:A6")]);
    }

    [Fact]
    public void Each_expression_rule_is_refused_once_per_rule_on_its_own_sheet()
    {
        // §5.11's Refusal paragraph: once per rule, at collection. Two rules on Sheet1 and one on
        // Sheet2 — and the per-SHEET split matters, because a refusal counted per workbook would
        // report three here and still pass a bare total.
        CfRunResult first = Sheet1();
        CfRunResult second = Sheet2();

        first.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(2);
        second.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(1);

        foreach (CfRunResult run in (CfRunResult[])[first, second])
        {
            foreach (ReportWarning warning in run.Warnings.Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal)))
            {
                warning.Message.ShouldBe(
                    "CF expression not evaluated ("
                    + CfRuleCollection.ExpressionUnevaluatedReason
                    + "); rule not applied");
                warning.Location.ShouldNotBeNull().Ref.ShouldBe("A2:A6");
            }
        }

        first.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported).Count.ShouldBe(2);
        second.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void No_cell_on_either_sheet_claims_anything()
    {
        foreach (CfRunResult run in (CfRunResult[])[Sheet1(), Sheet2()])
        {
            foreach (string at in (string[])["A2", "A3", "A4", "A5", "A6"])
            {
                run.MatchedPriorities(at).ShouldBeEmpty(at);
                run.ClaimedBy(at).ShouldBeEmpty(at);
            }
        }
    }

    [Fact]
    public void All_six_names_are_recorded_and_none_of_them_warns()
    {
        // FS-01 OPEN-18 (c), resolved 2026-11-27 under RE-1148: W1023 is scoped to the two print
        // built-ins, and this workbook has neither. All six names still fail §4.6's grammar, all six
        // are still recorded with their text retained — which is what §5.11's Defined names
        // paragraph needs from the parse front — and none of them claims to have been "ignored for
        // print". The absence is asserted because an absence is what can regress silently.
        CfRunResult run = Sheet1();

        run.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped)
            .Locations.Select(static location => location.ObjectId)
            .Order(StringComparer.Ordinal)
            .ShouldBe(Names);

        run.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ParseWarnings.DefinedNameNotReferenceUnion, StringComparison.Ordinal));
    }

    [Fact]
    public void The_helper_cells_are_the_expectation_and_they_are_Excels()
    {
        // The four helper columns, read out of the parsed model — the same values the engine of
        // RE-1153 phase 3f is compared against, through the same FS-11 §2.1 cached-value front. The
        // grids are stated here rather than derived because each is five cells of one rule, and the
        // arithmetic behind them is in the README: `limit` = 100, `bad` = 7, and A2:A6 are
        // 46276 (2026-09-11), 120, 80, 46277 (2026-09-12), 7.
        CfRunResult first = Sheet1();

        Column(first, "C").ShouldBe([true, true, false, true, false], "=A2>limit");
        Column(first, "D").ShouldBe([true, false, false, false, false], "=A2=refdate");

        // The one helper that is NOT an expectation: Excel's answer for `=A2>bad`, which Rendlio
        // must never reproduce because INDIRECT is outside FS-11's formatting profile. Pinned so a
        // build that started agreeing with Excel here reds a test that says why it must not.
        Column(first, "E").ShouldBe([true, true, true, true, false], "=A2>bad — Excel's answer, not Rendlio's");

        // Sheet2's rule states the same text as Sheet1's priority-2 rule and its helper reads
        // `refdate+1`, so the two answer on DIFFERENT rows — 2026-11-27 on Sheet1 and 2026-11-28 on
        // Sheet2. That difference is the whole of FS-11 §3.2 step 3's shadowing, in five cells.
        Column(Sheet2(), "C").ShouldBe([false, false, false, true, false], "=A2=refdate+1");
    }

    [Fact]
    public void The_cellIs_rules_dxf_is_graded_rendered_though_the_rule_was_refused()
    {
        // Recorded as measured, not endorsed. CfDxfReport.Report grades a dxf by the rule's KIND,
        // and its own remarks say why the per-rule refusals are not in that predicate: "§5.1's and
        // §5.4's per-rule refusals (W2501, W2505, W2508) do not belong in a predicate over kinds …
        // they land on the rule's own resolution when those matchers arrive, not here." So the
        // `cellIs` rule contributes one F-CF-dxf `rendered` while being refused, and the three
        // `expression` rules contribute none, because that kind composes nothing by construction.
        // The day the first half is reconciled, this reds and names the paragraph.
        Sheet1().Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Count.ShouldBe(1);
        Sheet2().HasFeature(Features.F_CF_Dxf, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Fact]
    public void The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on()
    {
        // The binary-probe shape of tests/Rendlio.Cli.Tests' exit-code ladder: the README's table is
        // the fixture's public statement of which expectation this build meets, and it is held
        // against the tree so the state and the reason cannot drift apart.
        string readme = LayoutRepoPaths.Doc(Readme);

        (readme.Split("**pending**", StringSplitOptions.None).Length - 1).ShouldBe(
            2,
            "this fixture flips in TWO steps — the codes and reasons at phase 3d, the applied rules "
            + "at phase 3f — so exactly two of the three milestone rows are pending.");

        (readme.Split("**live**", StringSplitOptions.None).Length - 1).ShouldBe(1);

        foreach (string phase in (string[])["RE-1153 phase 3d", "RE-1153 phase 3f"])
        {
            readme.ShouldContain(phase, Case.Sensitive);
        }

        // The live row states the two codes this class pins, so "live" cannot be read as a promise
        // this file does not keep — and the phase-3f row states the one refusal that never goes
        // away, which is this fixture's whole difference from CF/expression-gantt.
        readme.ShouldContain("W2501 ×1", Case.Sensitive);
        readme.ShouldContain("W2502 ×2", Case.Sensitive);
        readme.ShouldContain("stays refused", Case.Sensitive);
    }

    /// <summary>One helper column's five cached values, rows 2 to 6.</summary>
    /// <param name="run">The parsed sheet.</param>
    /// <param name="column">The column letter.</param>
    /// <returns>What Excel computed there.</returns>
    private static bool[] Column(CfRunResult run, string column) =>
    [
        .. Enumerable.Range(2, 5).Select(row =>
        {
            CellRef at = A1.Parse(column + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Row line = run.Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1);
            Cell cell = line.Cells.Single(candidate => candidate.Ref.Col1 == at.Col1);
            return cell.Value.ShouldBeOfType<CellValue.Boolean>().Value;
        }),
    ];

    private static CfRunResult Sheet1() => Run(CfFixtureNames.DefinedNameTodaySheet);

    private static CfRunResult Sheet2() => Run(CfFixtureNames.DefinedNameTodayShadowSheet);

    /// <summary>One sheet of the fixture, evaluated at the reference date the workbook is pinned to.</summary>
    /// <param name="sheetName">The sheet.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// By NAME, because Excel does not write <c>xl/_rels/workbook.xml.rels</c> in sheet order — see
    /// <c>CfRun</c>'s own remarks, which this fixture is the measurement behind.
    /// </remarks>
    private static CfRunResult Run(string sheetName) => CfRun.Of(
        CfFixtureNames.DefinedNameToday,
        referenceDate: Reference,
        sheetName: sheetName);
}
