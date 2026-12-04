using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/expression-gantt</c> — FS-04 §5.11 over a real template: a today line, a
/// weekend rule and a bar rule over a twelve-task, twenty-day Gantt, plus the two-area
/// <c>@sqref</c> of FS-04 Open 42.
/// </summary>
/// <remarks>
/// <para><b>Written before the implementation, and asserting today's refusal.</b> No expression
/// evaluator is integrated in this build, so §5.11's preflight refuses all four rules on its first
/// listed cause and that is what the behaviour assertions below pin. The fixture's README states
/// the three milestones in one table — today, RE-1153 phase 3d and RE-1153 phase 3f — and
/// <see cref="The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on"/>
/// holds that table to the same shape. Nothing here is <c>Skip</c>ped: a skipped test lowers a
/// floor, and a guard that asserts today's refusal and names the change that flips it does not.</para>
/// <para><b>The helper block is the expectation, and it is Excel's.</b> The workbook was authored in
/// desktop Excel with a block per rule holding the same formula text with <c>refdate</c> in place of
/// <c>today</c>, so the saved package carries Excel's own TRUE/FALSE for every (rule, cell) pair.
/// The assertions read those cached values out of the parsed model rather than restating them, and
/// hold the README's match grid against them — which is what stops the table and the bytes drifting
/// apart, and what gives phase 3d's injected fake a source it cannot disagree with.</para>
/// </remarks>
public sealed class ExpressionGanttFixtureTests
{
    /// <summary>The day the fixture is pinned to — `refdate`, and the `--reference-date` a run states.</summary>
    private static readonly DateOnly Reference = new(2026, 9, 11);

    /// <summary>The rule formulas, in the priority order the workbook states them.</summary>
    private static readonly string[] Formulas =
    [
        "D$1=today",
        "WEEKDAY(D$1,2)>5",
        "AND(D$1>=$B2,D$1<$B2+$C2)",
        "D15=1",
    ];

    /// <summary>The three helper blocks over <c>D2:W13</c>, by the rule each one restates.</summary>
    /// <remarks>
    /// One letter per rule, which is also the alphabet the README's match grid is written in: a
    /// cell there lists every rule whose condition Excel computed TRUE for it.
    /// </remarks>
    private static readonly (char Symbol, string Origin)[] HelperBlocks =
    [
        ('t', "Z2"),
        ('w', "AU2"),
        ('b', "BP2"),
    ];

    private const string Readme = "spec/fixtures/CF/expression-gantt/README.md";

    [Fact]
    public void The_four_expression_rules_are_parsed_in_the_priority_order_the_workbook_states()
    {
        // The shape first, because every assertion below is about these four rules and an
        // implementation that read three of them would satisfy a count without satisfying the
        // fixture. `stopIfTrue` on the today rule ALONE is the property §3's truncation turns on,
        // and the two-area rule is the only one of the four whose `@sqref` states more than one
        // range — FS-04 Open 42's whole subject.
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, rule.StopIfTrue)).ShouldBe(
        [
            (1, CfRuleType.Expression, true),
            (2, CfRuleType.Expression, false),
            (3, CfRuleType.Expression, false),
            (4, CfRuleType.Expression, false),
        ]);

        run.Rules.Select(static rule => rule.Operands.Single().Str).ShouldBe(Formulas);

        run.Rules.Select(static rule => rule.Ranges.Count).ShouldBe([1, 1, 1, 2]);
        Address(run.Rules[3].Ranges[0]).ShouldBe("D15:W15");
        Address(run.Rules[3].Ranges[1]).ShouldBe("D17:W17");
    }

    [Fact]
    public void Every_rule_is_refused_once_with_FS_04s_own_wording()
    {
        // §5.11's Refusal paragraph: W2502 once per rule, raised when the sheet's rules are
        // collected, with `{reason}` naming the cause that fired. Four rules, four warnings — and
        // the count is the thing to watch, because a refusal reported per CELL rather than per rule
        // would produce 960 of them and still read as "the rule was refused".
        CfRunResult run = Run();

        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(4);

        foreach (ReportWarning warning in run.Warnings.Where(IsExpressionRefusal))
        {
            warning.Severity.ShouldBe(WarningSeverity.Warn);
            warning.Message.ShouldBe(
                "CF expression not evaluated ("
                + CfUnavailableExpressionEvaluator.Reason
                + "); rule not applied");
        }
    }

    [Fact]
    public void A_multi_area_rules_refusal_is_located_at_the_first_area_alone()
    {
        // Not obvious and worth pinning: the two-area rule covers D15:W15 AND D17:W17, and the one
        // warning it earns names the FIRST area only — not both, and not a union of the two. That
        // is what this build does, and it is the same "first area" FS-04 Open 42's documented
        // fallback anchors relative references at.
        CfRunResult run = Run();

        run.Warnings.Where(IsExpressionRefusal)
            .Select(static warning => warning.Location.ShouldNotBeNull())
            .Select(static location => location.Ref.ShouldNotBeNull())
            .Order(StringComparer.Ordinal)
            .ShouldBe(["D15:W15", "D2:W13", "D2:W13", "D2:W13"]);

        run.Warnings.Where(IsExpressionRefusal)
            .Select(static warning => warning.Location.ShouldNotBeNull())
            .Select(static location => location.Sheet.ShouldNotBeNull())
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([CfFixtureNames.ExpressionGanttSheet]);
    }

    [Fact]
    public void The_feature_is_counted_once_per_refused_rule_at_each_rules_own_location()
    {
        FeatureEntry entry = Run().Feature(Features.F_CF_Expression, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(4);
        entry.Detail.ShouldBe(CfRuleCollection.ExpressionDetail);
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell(CfFixtureNames.ExpressionGanttSheet, "D15:W15"),
            ReportLocation.ForCell(CfFixtureNames.ExpressionGanttSheet, "D2:W13"),
            ReportLocation.ForCell(CfFixtureNames.ExpressionGanttSheet, "D2:W13"),
            ReportLocation.ForCell(CfFixtureNames.ExpressionGanttSheet, "D2:W13"),
        ]);
    }

    [Fact]
    public void No_cell_the_four_rules_cover_claims_anything()
    {
        // "Rule not applied" is a claim about every cell, and the ones worth naming are the cells
        // where the picture would be WRONG rather than merely absent: the today column, a weekend
        // column, a bar cell, and one cell of each of the two-area rule's two areas. A build that
        // evaluated the formulas without the engine — by pattern-matching `D$1=today`, say — would
        // light exactly these up.
        CfRunResult run = Run();

        foreach (string at in (string[])["D2", "H2", "N2", "N6", "W13", "D15", "E17"])
        {
            run.MatchedPriorities(at).ShouldBeEmpty(at);
            run.ClaimedBy(at).ShouldBeEmpty(at);
        }
    }

    [Fact]
    public void The_rules_own_dxfs_are_not_graded_rendered_beside_the_unsupported()
    {
        // Each of the four rules carries a @dxfId whose format claims a visible fill, and FS-04 §7
        // composes a dxf in its `default` arm alone — which an `expression` rule never reaches. So
        // the styles table reports four dxf records read and the CF front reports none composed;
        // an F-CF-dxf `rendered` here would vouch for a composition that did not happen, at the same
        // location as the F-CF-expression `unsupported` above.
        CfRunResult run = Run();

        run.Rules.Select(static rule => rule.DxfId).ShouldBe([3, 2, 1, 0]);
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Rendered).ShouldBeFalse();
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void The_two_defined_names_are_recorded_and_warn_about_nothing()
    {
        // FS-01 OPEN-18 (c), resolved: W1023 is scoped to the two print built-ins, and `today` and
        // `refdate` are neither. Both still fail §4.6's grammar and both are still recorded, text
        // retained — which is what §5.11's Defined names paragraph needs from the parse front, and
        // what the engine of RE-1153 phase 3f will resolve them from.
        CfRunResult run = Run();

        run.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped)
            .Locations.Select(static location => location.ObjectId)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["refdate", "today"]);

        run.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ParseWarnings.DefinedNameNotReferenceUnion, StringComparison.Ordinal));
    }

    [Fact]
    public void Each_helper_block_restates_the_rule_it_stands_for_with_refdate_in_place_of_today()
    {
        // The link the fixture's whole ground truth hangs from. Every cached value below is Excel's
        // verdict on THESE rules only if the helper that produced it restates the rule — and the
        // README's match grid cannot check that, because the grid is DERIVED from those same
        // values: a block authored against the wrong formula yields values the grid agrees with,
        // since the grid was written from them. The two sides of the assertion below this one have
        // a common cause. This is the one open link in the chain rules-in-bytes -> helper formulas
        // -> cached values -> README grid, and it is closed here.
        //
        // Read out of the container, not off the parsed model: FS-01 §4.5 rule 1 keeps the fact of
        // a formula and drops its text at M1, so `Cell.Formula.Text` is null for every cell of
        // every fixture in this tree and the bytes are the only honest source. CfFixtureFormulas'
        // remarks carry the citation.
        CfRunResult run = Run();
        (string Block, string Formula)[] stated = StatedHelperBlocks();

        stated.Select(static block => block.Block).ShouldBe(
            ["Z2:AS13", "AU2:BN13", "BP2:CI13", "Z15:AS17"],
            Case.Sensitive,
            $"{Readme}'s helper table states one block per rule, in the rules' priority order");

        // The substitution is APPLIED here rather than transcribed, so what is asserted is the
        // README's own sentence — "the same formula texts as the CF rules ... with `refdate` in
        // place of `today`" — against the rule formulas read from the same package.
        stated.Select(static block => block.Formula).ShouldBe(
            [.. run.Rules.Select(static rule => Substituted(rule.Operands.Single().Str.ShouldNotBeNull()))],
            Case.Sensitive,
            "a helper block that does not restate its rule makes every cached value a verdict on "
                + "some other formula, and nothing downstream can see it: phase 3d's injected fake "
                + "reads this block, the certification front measures engine parity against it, and "
                + "phase 3f compares a rendered result to it");

        // And the table is the bytes'. Each block's top-left is the cell Excel was given the
        // formula in, and the rest of the block is its fill — so this is where the text lives.
        foreach ((string block, string formula) in stated)
        {
            CfFixtureFormulas.Formula(CfFixtureNames.ExpressionGantt, Origin(block)).ShouldBe(
                formula,
                $"{Readme} states `={formula}` at {Origin(block)}");
        }

        // The blocks whose values the grid is read from are the first three of the four, so the
        // formula-reading side above and the value-reading side below cannot drift onto different
        // cells — which is the failure mode that would leave this test true and the grid wrong.
        HelperBlocks.Select(static block => block.Origin).ShouldBe(
            [.. stated.Take(3).Select(static block => Origin(block.Block))],
            Case.Sensitive,
            "the value-reading side reads the blocks the formula-reading side just checked");
    }

    [Fact]
    public void The_READMEs_match_grid_is_the_helper_blocks_Excel_saved()
    {
        // The fixture's expectation is Excel's own evaluation of the three conditions, and the
        // README states it as a grid a reader can check. Derived here from the committed helper
        // cells rather than transcribed, so the table cannot drift from the bytes: re-authoring the
        // workbook reds THIS, by name, instead of leaving the README quietly describing a file that
        // no longer says that.
        Dictionary<string, string> derived = DerivedMatchGrid();
        Dictionary<string, string> stated = StatedMatchGrid();

        stated.Keys.Order(StringComparer.Ordinal).ShouldBe(
            derived.Keys.Order(StringComparer.Ordinal),
            $"{Readme}'s match grid states a different set of rows from the helper blocks");

        foreach ((string row, string cells) in derived)
        {
            stated[row].ShouldBe(cells, $"{Readme}: row {row} of the match grid");
        }
    }

    [Fact]
    public void The_match_grid_is_not_vacuous_and_carries_every_overlap_the_fixture_is_for()
    {
        // A grid of 240 dots would satisfy the equality above in silence. These four are the
        // properties the fixture was built to have, and each is what separates a correct FS-04 §3
        // priority walk from a plausible wrong one: the today line lands in the middle of the grid
        // (the column Δ), the bar runs differ per row (the row Δ), a bar crossing a weekend is `wb`
        // (§6 step 2's first claim), and a bar crossing the today line is `tb` (§3's stopIfTrue).
        Dictionary<string, string> grid = DerivedMatchGrid();
        string[] cells = [.. grid.Values.SelectMany(SplitRow)];

        cells.Length.ShouldBe(12 * 20);
        cells.Count(static cell => cell.Contains('t', StringComparison.Ordinal)).ShouldBe(12);
        cells.Count(static cell => cell.Contains('w', StringComparison.Ordinal)).ShouldBe(6 * 12);
        cells.Count(static cell => cell == "wb").ShouldBeGreaterThan(0);
        cells.Count(static cell => cell == "tb").ShouldBeGreaterThan(0);

        // The bar rule re-anchors on BOTH axes, so no two task rows may have the same run of `b`
        // cells — the property a Δ that shifted only the column would destroy while leaving every
        // count above intact.
        grid.Values.Select(BarRun).Distinct(StringComparer.Ordinal).Count().ShouldBe(12);
    }

    [Fact]
    public void The_two_area_rules_helper_states_Open_42s_documented_fallback_and_only_that()
    {
        // Open 42's two readings paint disjoint sets over the SECOND area, which is what makes the
        // fixture able to tell them apart at all. Z15:AS17 was filled from Z15, so every cell of it
        // takes its Δ from the FIRST area's top-left — the documented fallback — and row 17 there
        // reads row 17's own values. The other reading would read row 15's, and row 15 and row 17
        // hold complementary alternating values, so the two are never both true anywhere.
        //
        // This is an expectation from FS-04's own fallback sentence, NOT a measurement: what Excel
        // paints is `Range.DisplayFormat.Interior`, which is queued to the RE-1143 rig.
        CfRunResult run = Run();

        string fallbackAtRow17 = string.Concat(
            Enumerable.Range(0, 20).Select(day => Helper(run, "Z17", 0, day) ? "x" : "."));
        string otherReadingAtRow17 = string.Concat(
            Enumerable.Range(0, 20).Select(day => Helper(run, "Z15", 0, day) ? "x" : "."));

        fallbackAtRow17.ShouldBe(".x.x.x.x.x.x.x.x.x.x");
        otherReadingAtRow17.ShouldBe("x.x.x.x.x.x.x.x.x.x.");

        // The intermediate row of the fill belongs to no rule: the `@sqref` names rows 15 and 17,
        // and row 16 is empty, so its helper reads FALSE throughout. Stated so a reader of the
        // block does not take it for a third area.
        Enumerable.Range(0, 20).ShouldAllBe(day => !Helper(run, "Z16", 0, day));
    }

    [Fact]
    public void The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on()
    {
        // The README's milestone table is the fixture's public statement of which expectation this
        // build meets. Held against the tree so the state and the reason cannot drift apart: the day
        // a third row is marked pending this reds, and the day someone marks phase 3f live without
        // the engine landing it reds too.
        //
        // The binary-probe shape of tests/Rendlio.Cli.Tests' exit-code ladder, and for its reason:
        // a `[Fact(Skip=…)]` for the post-implementation expectation would lower a floor, while a
        // guard that asserts today's refusal and names the two changes that flip it does not.
        string readme = LayoutRepoPaths.Doc(Readme);

        (readme.Split("**pending**", StringSplitOptions.None).Length - 1).ShouldBe(
            1,
            "phase 3d has landed the seam, so two of the three milestone rows are live — the "
            + "reasoned refusal this class asserts, and the fake-driven highlight set "
            + "ExpressionGanttEvaluatedTests asserts — and only the real-engine row is pending.");

        (readme.Split("**live**", StringSplitOptions.None).Length - 1).ShouldBe(2);

        foreach (string phase in (string[])["RE-1153 phase 3d", "RE-1153 phase 3f"])
        {
            readme.ShouldContain(
                phase,
                Case.Sensitive,
                "each row names the change that landed or lands it, so a reader of this table can "
                + "find it rather than inferring that nothing is happening.");
        }

        // And the live row states what it is asserted at, so "live" cannot be read as a promise this
        // class does not keep. W2502's code and the count this file pins are both in it.
        readme.ShouldContain("W2502 ×4", Case.Sensitive);
    }

    /// <summary>The helper blocks' cached values as the README writes them: one row per task row.</summary>
    /// <returns>Row number to space-separated cells, each naming every rule true for that cell.</returns>
    private static Dictionary<string, string> DerivedMatchGrid()
    {
        CfRunResult run = Run();
        Dictionary<string, string> grid = [];

        for (int row = 0; row < 12; row++)
        {
            List<string> cells = [];
            for (int day = 0; day < 20; day++)
            {
                string cell = string.Concat(
                    HelperBlocks.Where(block => Helper(run, block.Origin, row, day))
                        .Select(static block => block.Symbol));
                cells.Add(cell.Length == 0 ? "." : cell);
            }

            grid[(2 + row).ToString(CultureInfo.InvariantCulture)] = string.Join(' ', cells);
        }

        return grid;
    }

    /// <summary>The README's helper table — each block's range, and the formula at its top-left.</summary>
    /// <returns>The rows, in the order the table states them.</returns>
    /// <remarks>
    /// The table sits inside a numbered list item, so its rows are indented; the pipes are what
    /// identify them and the indentation is trimmed off before <see cref="SplitRow"/> sees a row.
    /// </remarks>
    private static (string Block, string Formula)[] StatedHelperBlocks()
    {
        string[] lines = LayoutRepoPaths.Doc(Readme).Split('\n');

        int header = Array.FindIndex(
            lines,
            static line => line.Trim().StartsWith("| block | formula at its top-left |", StringComparison.Ordinal));
        header.ShouldBeGreaterThanOrEqualTo(0, $"{Readme} states no helper-block table");

        List<(string Block, string Formula)> blocks = [];
        for (int at = header + 2; at < lines.Length && lines[at].Trim().StartsWith('|'); at++)
        {
            string[] cells = SplitRow(lines[at].Trim());
            blocks.Add((Bare(cells[0]), Bare(cells[1]).TrimStart('=')));
        }

        return [.. blocks];
    }

    /// <summary>A rule's formula as its helper block states it — the one documented substitution.</summary>
    /// <param name="rule">The rule formula, as the workbook stores it.</param>
    /// <returns>The helper's text.</returns>
    /// <remarks>
    /// `today` is `TODAY()` and `refdate` is `DATE(2026,9,11)`, so the substitution is what pins a
    /// saved value to one day regardless of when Excel saved the file — and it is why a run has to
    /// state `--reference-date 2026-09-11` to agree with the block. The three rules carrying no
    /// `today` are unchanged by it, which is the point: only the today rule differs.
    /// </remarks>
    private static string Substituted(string rule) =>
        rule.Replace("today", "refdate", StringComparison.Ordinal);

    /// <summary>A block range's top-left address.</summary>
    /// <param name="block">e.g. <c>Z2:AS13</c>.</param>
    /// <returns>e.g. <c>Z2</c>.</returns>
    private static string Origin(string block) => block.Split(':')[0];

    /// <summary>A markdown cell's text, without the code fencing the README writes it in.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>Its bare text.</returns>
    private static string Bare(string cell) => cell.Trim().Trim('`');

    /// <summary>The README's match grid, parsed out of the one table whose header row is the days.</summary>
    /// <returns>Row number to space-separated cells, in the same shape as <see cref="DerivedMatchGrid"/>.</returns>
    private static Dictionary<string, string> StatedMatchGrid()
    {
        string[] lines = LayoutRepoPaths.Doc(Readme).Split('\n');

        int header = Array.FindIndex(
            lines,
            static line => line.StartsWith("| row | D | E |", StringComparison.Ordinal));
        header.ShouldBeGreaterThanOrEqualTo(0, $"{Readme} states no match grid");

        Dictionary<string, string> grid = [];
        for (int at = header + 2; at < lines.Length && lines[at].StartsWith('|'); at++)
        {
            string[] cells = SplitRow(lines[at]);
            grid[cells[0]] = string.Join(' ', cells[1..]);
        }

        return grid;
    }

    /// <summary>The cells of one markdown table row, trimmed, outer pipes dropped.</summary>
    /// <param name="row">A <c>| a | b |</c> line, or a space-separated row of this class's own grid.</param>
    /// <returns>The cells.</returns>
    private static string[] SplitRow(string row) => row.StartsWith('|')
        ? [.. row.Trim().Trim('|').Split('|', StringSplitOptions.TrimEntries)]
        : [.. row.Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The `b` cells of one grid row, as a mask — the bar rule's run for that task.</summary>
    /// <param name="row">One row of <see cref="DerivedMatchGrid"/>.</param>
    /// <returns>A 20-character mask.</returns>
    private static string BarRun(string row) => string.Concat(
        SplitRow(row).Select(static cell => cell.Contains('b', StringComparison.Ordinal) ? "X" : "."));

    /// <summary>One helper cell's cached value, at an offset from its block's top-left.</summary>
    /// <param name="run">The parsed fixture.</param>
    /// <param name="origin">The block's top-left address.</param>
    /// <param name="row">Rows down from it.</param>
    /// <param name="column">Columns right of it.</param>
    /// <returns>What Excel computed there.</returns>
    /// <remarks>
    /// Read off the parsed <see cref="Sheet"/> rather than out of the package, so what the
    /// assertion sees is what FS-11 §2.1's cached-value decoding produced — the same values the
    /// engine of RE-1153 phase 3f will be compared against, through the same front.
    /// </remarks>
    private static bool Helper(CfRunResult run, string origin, int row, int column)
    {
        CellRef at = A1.Parse(origin);
        Row line = run.Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1 + row);
        Cell cell = line.Cells.Single(candidate => candidate.Ref.Col1 == at.Col1 + column);

        return cell.Value.ShouldBeOfType<CellValue.Boolean>().Value;
    }

    /// <summary>An A1 range address, for an assertion that reads like the workbook.</summary>
    /// <param name="range">The range.</param>
    /// <returns>e.g. <c>D15:W15</c>.</returns>
    private static string Address(CellRange range) =>
        CfRanges.Locate("s", [range]).Ref.ShouldNotBeNull();

    private static bool IsExpressionRefusal(ReportWarning warning) =>
        string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal);

    private static CfRunResult Run() =>
        CfRun.Of(CfFixtureNames.ExpressionGantt, referenceDate: Reference);
}
