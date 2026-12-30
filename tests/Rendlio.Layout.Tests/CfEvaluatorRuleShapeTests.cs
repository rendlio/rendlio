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
/// <c>PriorityStopFixtureTests</c>' subject and not this class's. The one exception is
/// <see cref="StopIfTrue_on_a_colour_scale_truncates_nothing"/>, which sets the flag back on
/// purpose: §3.4's exemption is that file's subject too, but the fixture states the flag on a
/// <c>dataBar</c> and an <c>iconSet</c> and on no <c>colorScale</c>, so the third kind is a shape
/// no committed workbook holds — which is what this class is for.</para>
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

        Priorities(resolved).ShouldBe([2]);
        Claims(resolved).ShouldBe([(CfFacet.FontBold, 2), .. Fill(2)]);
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

        Claims(resolved).ShouldBe([(CfFacet.Fill, 1), (CfFacet.FontBold, 2), .. Fill(2).Skip(1)]);
        resolved.Claim(CfFacet.Fill).ShouldNotBeNull().Dxf.ShouldBeNull();
    }

    [Theory]
    [InlineData(0, 1, 174, 147, 115, "the F8696B->63BE7B scale first")]
    [InlineData(1, 0, 128, 128, 128, "the FFFFFF->000000 scale first")]
    public void At_most_one_colour_scale_fills_a_cell_and_it_is_the_first_in_priority_order(
        int first,
        int second,
        byte red,
        byte green,
        byte blue,
        string what)
    {
        // §6 step 2 read through §5.8: two colour scales over one cell both match, both compute a
        // colour, and `fill` is one facet — so the second is dropped and the cell is painted the
        // FIRST rule's answer. "At most one scale-fill per cell" therefore falls out of the claim
        // set rather than out of a slot of its own, and no cell can carry two.
        //
        // Stated in both orders, which is what makes "the first" a claim with content rather than
        // a constant: the fixture's two scales interpolate to different colours at B2, so swapping
        // their priorities must swap the answer. A last-writer-wins claim, or a ramp read off the
        // wrong rule of the pair, gives the same colour to both rows.
        //
        // B2 holds 5 over B1:B3's 0, 5, 10, so both scales are at f = 0.5 of their own min/max:
        // 248 less 74 of 74.5, 105 and 42 of 42.5, 107 and 8; and 255 less 127 of 127.5 on all three
        // channels.
        CfRunResult run = Run();
        IReadOnlyList<CfRule> scales = Scales(run);

        CfResolvedFacets resolved = Over(run, At(1, scales[first]), At(2, scales[second]))
            .Evaluate(A1.Parse("B2"));

        // Both matched — §5.8's predicate is the cached value being a number — so the single claim
        // below is the facet being taken and not the second rule failing to match.
        Priorities(resolved).ShouldBe([1, 2], customMessage: what);
        Claims(resolved).ShouldBe([(CfFacet.Fill, 1)], customMessage: what);

        resolved.Claim(CfFacet.Fill).ShouldNotBeNull(what)
            .ScaleFill.ShouldBe(Rgba.FromRgb(red, green, blue), customMessage: what);
    }

    [Fact]
    public void A_dxf_fill_above_a_colour_scale_keeps_the_facet_and_the_scale_paints_nothing()
    {
        // The control for `A_colorScale_that_states_one_claims_the_fill_ahead_of_the_dxf_below_it`:
        // the same two rules the other way round. §6 step 2 is priority order and nothing else, so
        // a dxf that defines `fill` at priority 1 takes it from the scale below exactly as a scale
        // takes it from a dxf below — the scale is not a privileged claimant.
        //
        // The claim's ScaleFill is asserted null rather than left unread: that member is what the
        // composer paints from, so a scale colour arriving on a dxf-sourced claim would put §5.8's
        // answer on a cell the dxf won, which is a colour no rule decided.
        CfRunResult run = Run();

        CfResolvedFacets resolved = Over(run, At(1, FillAndBold(run)), At(2, Scales(run)[0]))
            .Evaluate(A1.Parse("B2"));

        Priorities(resolved).ShouldBe([1, 2]);
        Claims(resolved).ShouldBe([(CfFacet.FontBold, 1), .. Fill(1)]);

        CfFacetClaim fill = resolved.Claim(CfFacet.Fill).ShouldNotBeNull();
        fill.Dxf.ShouldNotBeNull();
        fill.ScaleFill.ShouldBeNull();
    }

    [Theory]
    [InlineData(false, "an absent colorScale element")]
    [InlineData(true, "three cfvos against two colours")]
    public void A_refused_colour_scale_leaves_the_fill_to_the_well_formed_scale_below_it(
        bool mismatched,
        string what)
    {
        // "Rule not applied" has to be stronger than "claims a facet it cannot fill", and the case
        // that shows it is a scale under a scale rather than a dxf under a scale: a refused rule
        // that still held `fill` would suppress the well-formed ramp beneath it and leave the cell
        // with no fill at all — lost formatting the report does not account for, because the report
        // says only that the refused rule was not applied.
        //
        // Both shapes FS-04 OPEN-30 refuses reach it: the element absent altogether, and a
        // cfvo/colour count §5.8 has no `m` for. Neither is §4's refusal — every cfvo below states
        // a usable @val — so this is the arity arm on its own.
        CfRunResult run = Run();
        IReadOnlyList<CfRule> scales = Scales(run);
        ColorScaleSpec spec = scales[0].ColorScale.ShouldNotBeNull(what);

        CfRule refused = scales[0] with
        {
            ColorScale = mismatched
                ? spec with { Cfvos = [.. spec.Cfvos, new Cfvo(CfvoType.Percentile, 50, true, null)] }
                : null,
        };

        CfResolvedFacets resolved = Over(run, At(1, refused), At(2, scales[1]))
            .Evaluate(A1.Parse("B2"));

        Priorities(resolved).ShouldBe([2], customMessage: what);
        Claims(resolved).ShouldBe([(CfFacet.Fill, 2)], customMessage: what);

        // The second scale's own interpolation, not merely "some colour": 255 + (0-255)/2 = 127.5
        // cut off after the half per channel, which is what a cell filled by the FIRST rule could not be.
        resolved.Claim(CfFacet.Fill).ShouldNotBeNull(what)
            .ScaleFill.ShouldBe(Rgba.FromRgb(128, 128, 128), customMessage: what);
    }

    [Fact]
    public void StopIfTrue_on_a_colour_scale_truncates_nothing()
    {
        // §3.4: "stopIfTrue on colorScale/dataBar/iconSet rules is ignored (ECMA-376 forbids it
        // there)". `PriorityStopFixtureTests` holds that for the other two kinds, because the
        // fixture states the flag on a dataBar and on an iconSet — and on no colorScale, so the
        // third kind is exempted by a branch nothing exercises. Dropping ColorScale from the
        // evaluator's visual-kind test would truncate every cell under a flagged scale and no
        // committed workbook would notice.
        //
        // The dxf below is what makes the truncation visible: it claims `font.bold`, which only a
        // walk that continued past the scale can reach.
        CfRunResult run = Run();
        CfRule flagged = At(1, Scales(run)[0]) with { StopIfTrue = true };

        CfResolvedFacets resolved = Over(run, flagged, At(2, FillAndBold(run)))
            .Evaluate(A1.Parse("B2"));

        flagged.StopIfTrue.ShouldBeTrue("the flag has to survive the re-ranging to mean anything");
        Priorities(resolved).ShouldBe([1, 2]);
        Claims(resolved).ShouldBe([(CfFacet.Fill, 1), (CfFacet.FontBold, 2), .. Fill(2).Skip(1)]);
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
                [.. Enumerable.Repeat(new Cfvo(CfvoType.Min, null, true, null), valueObjects)],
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
    [InlineData(true, Features.F_CF_Cellis, CfCellIs.ArityDetail)]
    public void A_surplus_operand_refuses_the_rule_and_says_which_of_the_two_facts_it_is(
        bool computed,
        string featureId,
        string detail)
    {
        // §5.1 refuses a `cellIs` rule whose operator and operand count do not pair, in either
        // direction, so a second operand on an `equal` rule is not applied whatever it holds — no
        // match, no claim, and nothing painted.
        //
        // **The two rows now agree, and that is §5.1's own reversal landing.** While a computed
        // operand was itself a refusal there were two true facts about a doubly-broken rule and this
        // front picked the more specific one; the section now evaluates a computed operand instead,
        // so the arity is the only refusal left — "settled from `@operator` and the child count
        // alone and therefore before any operand is read: the engine is never asked, no W2502 is
        // owed for a rule that was never going to be applied, and the single `unsupported`
        // occurrence is F-CF-cellis's". The `true` row is the one that moved.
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

        // No warning either way, and the computed row is where that changed: the arity gap has no
        // row in FS-04's table and never had one, and the engine is not asked about a rule the
        // arity already refused — so no W2502 is owed for it. The feature occurrence is the whole
        // of what the report says, which is what §5.1's paragraph states.
        built.Warnings.Count(static warning =>
                string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal)
                || string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .ShouldBe(0);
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
        run.Rules.First(static rule => rule.Type == CfRuleType.NotContainsBlanks && rule.DxfId == 0) with
        {
            // Over column B like the scales it stands beside, and therefore a rule that names no cell.
            Type = CfRuleType.CellIs,
            Operator = CfOperator.GreaterThan,
            Operands = [new CfOperand(CfOperandKind.Number, 0, Str: null, Bool: null, Ref: null, false, false)],
        };

    /// <summary>
    /// FS-04 OPEN-30 for one <c>colorScale</c> shape §5.8 has no <c>m</c> for: the rule matches,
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
            CfRun.Context,
            CfRun.Limits);

        // B2 holds 5, so a scale §5.8 had an `m` for would take `fill` at priority 1 — which is
        // what the control above does with the same two rules. This one is refused and matches
        // nothing, so the dxf below it keeps both of the facets it defines.
        CfResolvedFacets resolved = evaluator.Evaluate(A1.Parse("B2"));
        Priorities(resolved).ShouldBe([2]);
        Claims(resolved).ShouldBe([(CfFacet.FontBold, 2), .. Fill(2)]);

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

    /// <summary>The three facets the solid fill of <see cref="FillAndBold"/>'s dxf claims.</summary>
    private static IEnumerable<(CfFacet Facet, int Priority)> Fill(int priority) =>
        [(CfFacet.Fill, priority), (CfFacet.FillPattern, priority), (CfFacet.FillPatternColor, priority)];
}
