using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfEvaluator"/> against the rule shapes no committed workbook states: a visual rule
/// whose element of its own name is absent, a <c>cellIs</c> rule whose operand count its operator
/// does not take, and the census that every one of FS-04 §5's eighteen types reaches an answer
/// through the per-cell path.
/// </summary>
/// <remarks>
/// <para><b>Both reach the evaluator from an ordinary parse.</b>
/// <c>ConditionalFormattingReader.ReadRule</c> drops a rule with no <c>@type</c>, no positive
/// <c>@priority</c>, or a <c>dataBar</c> that is present and incomplete — but a
/// <c>cfRule type="dataBar"</c> carrying no child at all leaves <see cref="CfRule.DataBar"/> null
/// and the rule in the sheet. The same holds for <c>iconSet</c> and <c>colorScale</c>.</para>
/// <para><b>Each case is paired with its control.</b> §3 step 5's slots are decided in priority
/// order, so "the second rule won" is only evidence when the first rule winning is what happens
/// with the same two rules the other way round. The rules themselves are the fixture's own,
/// re-ranged and re-prioritised, so a spec here is one FS-01 actually produced rather than one
/// this test invented; <c>stopIfTrue</c> is cleared on all of them because §3 step 4 is
/// <c>PriorityStopFixtureTests</c>' subject and not this class's.</para>
/// </remarks>
public sealed class CfEvaluatorRuleShapeTests
{
    /// <summary>B1:B3 of the fixture sheet, which holds the numbers 0, 5 and 10.</summary>
    private static readonly CellRange Column = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void A_dataBar_rule_with_no_dataBar_element_leaves_the_slot_to_the_next_one()
    {
        // §3 step 5 is worded over what renders — "at most one dataBar … render per cell" — and a
        // rule with no <dataBar> child states no bar to render, so it holds no slot. Holding one
        // for it would silently suppress the well-formed rule underneath, which is lost formatting
        // that nothing in the report would account for.
        CfRunResult run = Run();
        CfRule bar = Bars(run)[0];

        CfResolvedFacets resolved = Over(run, At(1, bar with { DataBar = null }), At(2, bar))
            .Evaluate(A1.Parse("B2"));

        // Both matched: §5.9's predicate is the cached value alone, and B2 holds 5.
        Priorities(resolved).ShouldBe([1, 2]);
        resolved.DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(2);
    }

    [Fact]
    public void The_first_dataBar_that_states_one_still_wins_the_slot()
    {
        // The control for the case above: with both rules stating a <dataBar>, priority order
        // governs and the slot goes to the first — so "the slot went to priority 2" there is the
        // absent element and not a last-writer-wins evaluator.
        CfRunResult run = Run();
        CfRule bar = Bars(run)[0];

        CfResolvedFacets resolved = Over(run, At(1, bar), At(2, bar)).Evaluate(A1.Parse("B2"));

        Priorities(resolved).ShouldBe([1, 2]);
        resolved.DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(1);
    }

    [Fact]
    public void ShowValue_is_read_off_the_bar_that_took_the_slot_and_not_off_the_rule_above_it()
    {
        // §5.9's showValue, against a first rule that has no flag to read because it has no bar.
        // The fixture's two dataBars disagree about @showValue, so both directions are available
        // with the same shape — and a SuppressTextOps that defaulted, or that read the first
        // dataBar *rule* rather than the winning bar, gives the same answer to both.
        CfRunResult run = Run();
        CfRule quiet = Bars(run)[0];
        CfRule loud = Bars(run)[1];

        quiet.DataBar.ShouldNotBeNull().ShowValue.ShouldBeFalse();
        loud.DataBar.ShouldNotBeNull().ShowValue.ShouldBeTrue();

        Over(run, At(1, quiet with { DataBar = null }), At(2, quiet))
            .Evaluate(A1.Parse("B2")).SuppressTextOps.ShouldBeTrue();
        Over(run, At(1, quiet with { DataBar = null }), At(2, loud))
            .Evaluate(A1.Parse("B2")).SuppressTextOps.ShouldBeFalse();
    }

    [Fact]
    public void An_iconSet_rule_with_no_iconSet_element_leaves_the_slot_to_the_next_one()
    {
        CfRunResult run = Run();
        CfRule icons = Icons(run)[0];
        CfRule other = Icons(run)[1];

        CfResolvedFacets resolved = Over(run, At(1, icons with { IconSet = null }), At(2, other))
            .Evaluate(A1.Parse("B2"));

        Priorities(resolved).ShouldBe([1, 2]);
        CfIconPlan plan = resolved.Icon.ShouldNotBeNull();
        plan.Rule.Priority.ShouldBe(2);

        // Named off the set the *winning* rule states, so a plan built from the wrong rule of the
        // pair is visible as more than a priority number.
        plan.Icons.SetName.ShouldBe(other.IconSet.ShouldNotBeNull().SetName);
    }

    [Fact]
    public void The_first_iconSet_that_states_one_still_wins_the_slot()
    {
        CfRunResult run = Run();

        CfResolvedFacets resolved = Over(run, At(1, Icons(run)[0]), At(2, Icons(run)[1]))
            .Evaluate(A1.Parse("B2"));

        resolved.Icon.ShouldNotBeNull().Rule.Priority.ShouldBe(1);
    }

    [Fact]
    public void A_colorScale_rule_with_no_colorScale_element_claims_no_fill()
    {
        // §6: "a matched colorScale claims the fill facet at its rule's priority" — a colour it
        // gets from §5.8's interpolation over the scale's own cfvos and colours. With no
        // <colorScale> child there is nothing to interpolate, so claiming the facet would block
        // the dxf underneath from a fill and leave the cell with neither.
        CfRunResult run = Run();
        CfRule scale = Scales(run)[0];
        CfRule dxf = FillAndBold(run);

        CfResolvedFacets resolved = Over(run, At(1, scale with { ColorScale = null }), At(2, dxf))
            .Evaluate(A1.Parse("B2"));

        Priorities(resolved).ShouldBe([1, 2]);
        Claims(resolved).ShouldBe([(CfFacet.FontBold, 2), (CfFacet.Fill, 2)]);
        resolved.Claim(CfFacet.Fill).ShouldNotBeNull().Dxf.ShouldNotBeNull();
    }

    [Fact]
    public void A_colorScale_that_states_one_claims_the_fill_ahead_of_the_dxf_below_it()
    {
        // The control: the same two rules, the scale intact. It takes `fill` at priority 1 with no
        // dxf behind it — §5.8's interpolation is where its colour comes from — and the rule below
        // is left with the `font.bold` its dxf also defines.
        CfRunResult run = Run();

        CfResolvedFacets resolved = Over(run, At(1, Scales(run)[0]), At(2, FillAndBold(run)))
            .Evaluate(A1.Parse("B2"));

        Claims(resolved).ShouldBe([(CfFacet.Fill, 1), (CfFacet.FontBold, 2)]);
        resolved.Claim(CfFacet.Fill).ShouldNotBeNull().Dxf.ShouldBeNull();
    }

    [Theory]
    [InlineData(1, 1, "one stop is not a ramp")]
    [InlineData(4, 4, "a fourth stop")]
    [InlineData(0, 0, "an element stating neither")]
    [InlineData(3, 2, "three cfvos against two colours")]
    [InlineData(2, 3, "two cfvos against three colours")]
    public void A_colorScale_stop_count_section_5_8_has_no_m_for_is_reported_unsupported(
        int valueObjects,
        int colors,
        string what) =>
        RefusedScale(
            new ColorScaleSpec(
                [.. Enumerable.Repeat(new Cfvo(CfvoType.Min, null, true), valueObjects)],
                [.. Enumerable.Repeat(Rgba.FromRgb(0xFF, 0, 0), colors)]),
            what);

    [Fact]
    public void A_colorScale_rule_with_no_colorScale_element_is_reported_on_the_same_terms() =>
        RefusedScale(scale: null, "an absent element states no cfvo either");

    [Fact]
    public void A_visual_rule_with_no_element_is_reported_by_no_code_of_FS_04s_table()
    {
        // Pinned because it is a decision rather than an oversight, and FS-04 states no rule for
        // the shape: §1 and §2 describe the dataBar child's attributes and their defaults, and
        // nothing in the module's table (W2501–W2514) covers its absence. Inventing a code here
        // would be this module extending FS-04's range on its own, which FS-00 §8 forbids — so the
        // answer today is silence, and a child of the front that decides the file has lost
        // formatting worth reporting changes this line on purpose rather than by drift.
        CfRunResult run = Run();
        var report = new ReportBuilder(CfWarnings.Messages);
        CfRule bar = Bars(run)[0];

        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormatting = [Block(At(1, bar with { DataBar = null }))] },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);
        evaluator.Evaluate(A1.Parse("B2")).Matched.Count.ShouldBe(1);

        Seal(report).ShouldBeEmpty();
    }

    [Fact]
    public void Every_one_of_FS_04_5s_types_is_answered_by_the_per_cell_path()
    {
        // This test used to assert the opposite for whichever section had not landed: CfMatcher
        // declined it with a NotSupportedException and the evaluator had to let that out rather
        // than catch it, because a catch in the per-cell loop turns "this type is not implemented
        // yet" into "this rule did not match" — the silent approximation FS-00 §3 forbids. The
        // example moved as sections landed — §5.1's cellIs, then §5.2's text types, then §5.7's
        // timePeriod, then §5.5's top10 — and with §5.6's aboveAverage there is no unlanded section
        // left to name. What survives is the census, and it is the stronger statement: all eighteen
        // of §5's types reach an answer through the evaluator's own per-cell path.
        CfRunResult run = Run();

        foreach (CfRuleType type in Enum.GetValues<CfRuleType>())
        {
            // Every attribute a section keys on, stated at once — the sweep is about the dispatch
            // reaching an answer, not about which answer, so each type finds what it reads.
            CfEvaluator evaluator = Over(run, At(1, Bars(run)[0] with
            {
                Type = type,
                DataBar = null,
                Rank = 1,
                Text = string.Empty,
                TimePeriod = Rendlio.Model.TimePeriod.Today,
                Operator = CfOperator.GreaterThan,
                Operands = [new CfOperand(CfOperandKind.Number, 1, null, null, null, false, false)],
            }));

            evaluator.Candidates(A1.Parse("B2")).Count.ShouldBe(1, type.ToString());
            Should.NotThrow(() => evaluator.Evaluate(A1.Parse("B2")), type.ToString());
        }
    }

    [Fact]
    public void A_top10_candidate_is_evaluated_rather_than_thrown_for()
    {
        // The other side of the census, and what changed when §5.5 landed: a `top10` rule reaches
        // the threshold instead of a throw. `@rank="1000"` is §5.5's "k ≥ n → all numeric cells
        // match" over a three-cell column, so B2's cached 5 matches — a real answer, from the
        // evaluator's own per-cell path, not merely the absence of an exception.
        CfRunResult run = Run();
        CfRule top10 = At(1, Bars(run)[0] with { Type = CfRuleType.Top10, DataBar = null, Rank = 1000 });

        Over(run, top10).Evaluate(A1.Parse("B2")).Matched.Count.ShouldBe(1);
    }

    [Fact]
    public void A_cellIs_candidate_is_evaluated_rather_than_thrown_for()
    {
        // The other side of the same rule, and what changed when §5.1 landed: a `cellIs` rule
        // reaches the comparison instead of the throw. The rule below states an operator and one
        // operand and B2 holds 5, so §5.1 answers `5 > 1` — a real answer, from the evaluator's own
        // per-cell path.
        CfRunResult run = Run();
        CfRule cellIs = At(1, Bars(run)[0] with
        {
            Type = CfRuleType.CellIs,
            DataBar = null,
            Operator = CfOperator.GreaterThan,
            Operands = [new CfOperand(CfOperandKind.Number, 1, null, null, null, false, false)],
        });

        Over(run, cellIs).Evaluate(A1.Parse("B2")).Matched.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(false, Features.F_CF_Cellis, CfCellIs.ArityDetail)]
    [InlineData(true, Features.F_CF_CellisExpr, CfCellIs.ExpressionOperandDetail)]
    public void A_surplus_operand_refuses_the_rule_and_says_which_of_the_two_facts_it_is(
        bool computed,
        string featureId,
        string detail)
    {
        // §5.1 refuses a `cellIs` rule whose operator and operand count do not pair, in either
        // direction, so a second operand on an `equal` rule is not applied whatever it holds — no
        // match, no claim, and nothing painted. What the two shapes differ in is the report entry:
        // a computed operand is W2501's subject wherever it sits, and §5.1 picks it over the count
        // for a doubly-broken rule because it is the more specific and the more actionable fact.
        //
        // Pinned together because they used to disagree about more than the entry: while a surplus
        // literal was ignored, the same rule with a function in the same position was dropped.
        CfRunResult run = Run();
        var report = new ReportBuilder(CfWarnings.Messages);
        CfOperand second = computed
            ? new CfOperand(CfOperandKind.Expression, null, "SUM(A1:A2)", null, null, false, false)
            : new CfOperand(CfOperandKind.Number, 7, null, null, null, false, false);

        CfRule surplus = At(1, Bars(run)[0] with
        {
            Type = CfRuleType.CellIs,
            DataBar = null,
            DxfId = 0,
            Operator = CfOperator.Equal,
            Operands = [new CfOperand(CfOperandKind.Number, 5, null, null, null, false, false), second],
        });

        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormatting = [Block(surplus)] },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        // B2 holds 5, so a rule that read only the first operand would match and claim here.
        evaluator.Evaluate(A1.Parse("B2")).IsEmpty.ShouldBeTrue();

        CompatibilityReport built = report.Build(Envelope());
        built.Features
            .Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem()
            .Detail.ShouldBe(detail);

        built.Warnings.Count(static warning =>
                string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal))
            .ShouldBe(computed ? 1 : 0);
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.PriorityStop);

    private static IReadOnlyList<CfRule> Bars(CfRunResult run) =>
        [.. run.Rules.Where(static rule => rule.Type == CfRuleType.DataBar)];

    private static IReadOnlyList<CfRule> Icons(CfRunResult run) =>
        [.. run.Rules.Where(static rule => rule.Type == CfRuleType.IconSet)];

    private static IReadOnlyList<CfRule> Scales(CfRunResult run) =>
        [.. run.Rules.Where(static rule => rule.Type == CfRuleType.ColorScale)];

    /// <summary>The fixture's rule claiming dxf 0, which defines <c>font.bold</c> and <c>fill</c>.</summary>
    private static CfRule FillAndBold(CfRunResult run) =>
        run.Rules.First(static rule => rule.Type == CfRuleType.NotContainsBlanks && rule.DxfId == 0);

    /// <summary>
    /// FS-04 OPEN-28 for one <c>colorScale</c> shape §5.8 has no <c>m</c> for: the rule matches,
    /// claims nothing, and the report says so.
    /// </summary>
    /// <param name="scale">The rule's <c>colorScale</c> child, or null when it states none.</param>
    /// <param name="what">Which shape it is, for a failing row's message.</param>
    /// <remarks>
    /// The half <see cref="CfColorScaleRamp"/>'s own tests cannot reach. "The rule is not applied"
    /// and "the report accounts for it" are two facts, and only the first is visible from a ramp
    /// that will not build — so a refusal recorded nowhere is the silent approximation FS-00 §3
    /// forbids, and grading the rule <c>rendered</c> on the strength of its type would be this
    /// module claiming a scale it declined. Its control is
    /// <c>CfCfvoRefusalTests.A_formula_cfvo_that_is_a_number_leaves_the_rule_applied_and_reported_rendered</c>,
    /// where the same feature id carries the other status and no detail.
    /// </remarks>
    private static void RefusedScale(ColorScaleSpec? scale, string what)
    {
        CfRunResult run = Run();
        var report = new ReportBuilder(CfWarnings.Messages);

        var evaluator = CfEvaluator.Create(
            run.Sheet with
            {
                ConditionalFormatting =
                [
                    Block(At(1, Scales(run)[0] with { ColorScale = scale }), At(2, FillAndBold(run))),
                ],
            },
            run.Styles,
            report,
            CfRun.Context);

        // B2 holds 5, so a scale §5.8 had an `m` for would take `fill` at priority 1 — which is
        // what the control above does with the same two rules. This one matches and claims
        // nothing, so the dxf below it keeps both of the facets it defines.
        CfResolvedFacets resolved = evaluator.Evaluate(A1.Parse("B2"));
        Priorities(resolved).ShouldBe([1, 2]);
        Claims(resolved).ShouldBe([(CfFacet.FontBold, 2), (CfFacet.Fill, 2)]);

        CompatibilityReport built = report.Build(Envelope());
        FeatureEntry entry = built.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_CF_ColorScale, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem(what);

        entry.Status.ShouldBe(FeatureStatus.Unsupported, what);
        entry.Detail.ShouldBe(CfColorScaleRamp.ArityDetail, what);

        // Once per rule, not once per cell — the cadence §3 step 6 sets and the one the `rendered`
        // side is already held to.
        entry.Count.ShouldBe(1, what);

        // No warning code, asserted rather than assumed: FS-04's table has none for this shape and
        // inventing a W25xx is banned, so the occurrence is the whole of the record. The same
        // disposition Open 16's arity refusal has above.
        built.Warnings.ShouldBeEmpty(what);
    }

    /// <summary>The rule at one priority over <see cref="Column"/>, with §3 step 4 out of play.</summary>
    private static CfRule At(int priority, CfRule rule) =>
        rule with { Priority = priority, Ranges = [Column], StopIfTrue = false };

    private static CfBlock Block(params CfRule[] rules) => new([Column], rules, Pivot: false);

    private static CfEvaluator Over(CfRunResult run, params CfRule[] rules) => CfEvaluator.Create(
        run.Sheet with { ConditionalFormatting = [Block(rules)] },
        run.Styles,
        new ReportBuilder(CfWarnings.Messages),
        CfRun.Context,
        CfRun.Limits);

    private static IReadOnlyList<int> Priorities(CfResolvedFacets resolved) =>
        [.. resolved.Matched.Select(static rule => rule.Priority)];

    private static IReadOnlyList<(CfFacet Facet, int Priority)> Claims(CfResolvedFacets resolved) =>
        [.. resolved.Claims.Select(static claim => (claim.Facet, claim.Priority))];

    private static IReadOnlyList<ReportWarning> Seal(ReportBuilder report) => report.Build(Envelope()).Warnings;

    /// <summary>The envelope these shape tests seal against — <c>Diagnose</c>, so FS-09 §3's
    /// convert-mode filter drops nothing a rule recorded.</summary>
    private static ReportEnvelope Envelope() => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new System.Text.Json.Nodes.JsonObject(),
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}
