using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.11's <b>result coercion</b> and §5.1's <b>computed operand</b>, at the unit a fixture
/// cannot reach: one rule, one cell, and one stated engine answer per class.
/// </summary>
/// <remarks>
/// <para>§5.11 reads four classes and says something different about each — a Boolean is its value,
/// a Number matches when it is not zero, an Error does not match, and a Text or an Empty does not
/// match <em>and</em> costs the rule one <c>approximated</c> occurrence naming FS-04 <b>Open 43</b>.
/// A committed workbook can carry at most the classes its own conditions happen to produce; these
/// state each one outright, which is the only way the three dispositions are told apart.</para>
/// <para><b>Nothing here computes a formula.</b> The answer is the test's, handed to the front
/// through <see cref="ICfExpressionEvaluator"/> — FS-11 §1 constraint 1 forbids this codebase an
/// evaluator, and a fake that interpreted the text would be one.</para>
/// </remarks>
public sealed class CfExpressionMatchingTests
{
    /// <summary>The rule's range, and the cell every assertion below evaluates.</summary>
    private static readonly CellRange Range = new(new CellRef(1, 1), new CellRef(3, 1));

    private const string Condition = "SOMETHING(A1)";

    public static TheoryData<string> Truthy => new() { "boolean-true", "number-nonzero", "number-negative" };

    public static TheoryData<string> Falsy =>
        new() { "boolean-false", "number-zero", "error", "text", "empty" };

    [Theory]
    [MemberData(nameof(Truthy))]
    public void A_condition_answering_true_or_a_non_zero_number_matches(string answer)
    {
        // §5.11: "Boolean → its value. Number → the rule matches C exactly when the value is **not
        // zero**". The negative number is the row a `> 0` reading would fail while a `!= 0` reading
        // passes, and §5.11 states the second.
        Evaluated(Answer(answer)).Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(Falsy))]
    public void A_condition_answering_anything_else_does_not_match(string answer)
    {
        // The other five classes, each for its own reason: FALSE is its value, zero is §5.11's own
        // "not zero" read the other way, an Error "does not match C — the answer §5.1 already gives
        // for an error-valued cell … extended rather than invented", and a Text and an Empty are
        // Open 43's two sub-items.
        Evaluated(Answer(answer)).Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("text")]
    [InlineData("empty")]
    public void Open_43s_two_classes_cost_the_rule_one_approximated_occurrence(string answer)
    {
        // §5.11: "A Text result and an Empty result do not match C either, and there the extension
        // runs out … so the rule counts one `approximated` occurrence against `F-CF-expression`,
        // once, with the row named in the detail, and still renders for the cells its condition did
        // claim."
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluated(Answer(answer), report);

        // Three cells, so a per-cell cadence would show up as three.
        foreach (string at in (string[])["A1", "A2", "A3"])
        {
            evaluator.Evaluate(A1.Parse(at));
        }

        FeatureEntry entry = report.Build(Envelope()).Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_CF_Expression, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem();

        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfRuleCollection.ExpressionCoercionDetail);
        entry.Detail.ShouldNotBeNull().ShouldContain("Open 43", Case.Sensitive);
    }

    [Theory]
    [InlineData("boolean-false")]
    [InlineData("number-zero")]
    [InlineData("error")]
    public void The_three_classes_section_5_11_does_state_cost_no_occurrence(string answer)
    {
        // The contrast that makes the theory above a claim. FALSE, zero and an Error are all read by
        // a sentence of §5.11, so the rule rendered exactly what the section asks for and owes
        // nothing beyond its own `rendered` occurrence — an `approximated` here would report a
        // deviation that did not happen.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluated(Answer(answer), report);

        evaluator.Evaluate(A1.Parse("A1"));

        CompatibilityReport built = report.Build(Envelope());

        built.Features.ShouldNotContain(static feature =>
            string.Equals(feature.Id, Features.F_CF_Expression, StringComparison.Ordinal)
            && feature.Status == FeatureStatus.Approximated);

        built.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_CF_Expression, StringComparison.Ordinal))
            .Select(static feature => feature.Status)
            .ShouldBe([FeatureStatus.Rendered]);
    }

    [Fact]
    public void A_cell_with_no_answer_at_all_does_not_match_and_reports_nothing_extra()
    {
        // A budget that ran out mid-request and an engine that could not answer both reach FS-04 as
        // a result list shorter than the cell list, which §5.11 reads as no value and therefore as
        // no match. Neither is Open 43's subject — that row is about a condition that ANSWERED with
        // a class the section does not read — so no `approximated` occurrence is owed for it.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluated(new CfFakeExpressionEvaluator().Defaulting(CellValue.Blank.Instance), report);

        // A `spend` that grants nothing is the shape §8's spent budget produces.
        var starved = CfEvaluator.Create(
            Sheet(),
            CfRun.Of(CfFixtureNames.ExpressionDetect).Styles,
            report,
            CfRun.Context,
            CfRun.Limits with { MaxCfEvaluations = 0 },
            twinMerge: null,
            new CfFakeExpressionEvaluator().Defaulting(new CellValue.Boolean(true)));

        starved.Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("number-nonzero", true)]
    [InlineData("number-zero", false)]
    [InlineData("text", false)]
    [InlineData("boolean-true", false)]
    [InlineData("error", false)]
    [InlineData("empty", false)]
    public void A_computed_cellIs_operand_enters_cmp_as_a_literal_of_its_class(string answer, bool matches)
    {
        // §5.1: "The engine's typed result enters `cmp(a, b)` below **as a literal of that class
        // would** — a Number as a Number, a Text as a Text, a Boolean as a Boolean — so the
        // comparison table needs no row of its own for a computed operand and the mixed-class
        // ranking applies unchanged."
        //
        // The cell holds the number 5 and the rule is `equal`, so the operand matches only when the
        // engine answers the same number. Every other class is a different answer for its own
        // stated reason: `number-zero` is a Number that differs, `text` and `boolean-true` rank
        // above every Number under §5.1's class ordering so equality is class-strict and false,
        // `error` means "the rule does not match C", and `empty` takes the Blank-operand row — a
        // flat Number 0, which is not 5.
        CfRule rule = Rule(CfRuleType.CellIs) with
        {
            Operator = CfOperator.Equal,
            Operands = [new CfOperand(CfOperandKind.Expression, null, Condition, null, null, false, false)],
        };

        CfEvaluator evaluator = Over(rule, Answer(answer));

        evaluator.Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(matches ? 1 : 0, answer);
    }

    [Fact]
    public void A_rule_stating_no_single_condition_is_not_applied_and_raises_no_code()
    {
        // §5.11: "A rule stating **no** `formula` child, or **two or more**, states no single
        // condition. It is not applied … and counts one `unsupported` occurrence against
        // `F-CF-expression` … No warning code: FS-04's table has none for the shape."
        foreach (IReadOnlyList<CfOperand> operands in (IReadOnlyList<CfOperand>[])
        [
            [],
            [
                new CfOperand(CfOperandKind.Expression, null, Condition, null, null, false, false),
                new CfOperand(CfOperandKind.Expression, null, "OTHER(A1)", null, null, false, false),
            ],
        ])
        {
            var report = new ReportBuilder(CfWarnings.Messages);
            CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator().Defaulting(new CellValue.Boolean(true));

            CfEvaluator evaluator = Over(
                Rule(CfRuleType.Expression) with { Operands = operands },
                fake,
                report);

            evaluator.Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();

            CompatibilityReport built = report.Build(Envelope());
            built.Warnings.ShouldBeEmpty();
            built.Features
                .Where(static feature =>
                    string.Equals(feature.Id, Features.F_CF_Expression, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem()
                .Detail.ShouldBe(CfRuleCollection.NoConditionDetail);

            // And the engine was never asked: a rule with no single condition has nothing to hand
            // over, so the preflight is not reached at all.
            fake.Prepares.ShouldBeEmpty();
        }
    }

    [Fact]
    public void A_between_rule_refused_on_its_second_operand_spends_nothing_in_the_pass()
    {
        // §8: "a rule refused at preflight never enters the walk and spends nothing at all." §5.1
        // refuses a `between` rule WHOLE for one unevaluable operand — "a rule stating two
        // unevaluable operands is one refusal with one cause to quote, not two" — so a rule whose
        // FIRST operand the engine accepted and whose second it refused is a refused rule that
        // nonetheless prepared something. FS-11 §2.7 (b)'s pass has to test for that rather than
        // infer it from "prepared nothing", or it evaluates the accepted operand over the rule's
        // whole cell list and charges §8 for a rule §7's walk skips at every cell.
        //
        // The rule's bucket is not at stake: (h) rule 3 already has it in `refused`, because the
        // refusal was posted against the rule's own handle when the second operand was preflighted.
        const string Accepted = "FIRST(A1)";
        const string Rejected = "SECOND(A1)";

        var report = new ReportBuilder(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Number(5))
            .Refusing(Rejected, "function SECOND is outside the formatting profile");

        CfEvaluator evaluator = Over(
            Rule(CfRuleType.CellIs) with
            {
                Operator = CfOperator.Between,
                Operands =
                [
                    new CfOperand(CfOperandKind.Expression, null, Accepted, null, null, false, false),
                    new CfOperand(CfOperandKind.Expression, null, Rejected, null, null, false, false),
                ],
            },
            fake,
            report);

        // Non-vacuity, both halves: the first operand really was accepted (so the rule really does
        // hold a prepared expression) and the rule really is refused (so the pass has something to
        // decline).
        fake.Prepares.Select(static request => request.FormulaText).ShouldBe([Accepted, Rejected]);
        report.Build(Envelope()).Warnings
            .Select(static warning => warning.Code)
            .ShouldContain(CfWarnings.ExpressionNeedsRecalc);

        evaluator.RunFormattingPass([A1.Parse("A1"), A1.Parse("A2"), A1.Parse("A3")]);

        fake.Evaluations.ShouldBeEmpty();
        evaluator.Caps.Evaluations.ShouldBe(0);
        evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void An_engine_fault_partway_through_unpaints_the_cells_the_rule_had_already_answered()
    {
        // FS-11 §2.7 (g) case 2, in the words the pass's own contract quotes: a fault "refuses the
        // whole rule and paints none of its cells — the first batch's answers included. Half a
        // painted range reads as a rendering defect rather than as a refusal."
        //
        // The pass gets that for free — a 0-length return truncates its cell list to nothing — and
        // a caller that asks one cell at a time does not: each answer is memoised as it goes, so the cells
        // before the fault are already held and already painting. There the unit rule has to be carried
        // out rather than fall out.
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A2"));

        CfEvaluator evaluator = Evaluated(fake);

        // Non-vacuity: the first cell really was answered and really did paint, which is the state
        // the fault has to undo. A rule that faulted before it ever matched would prove nothing.
        evaluator.Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(1);
        evaluator.Caps.Evaluations.ShouldBe(1);

        // The second cell faults, and takes the rule with it.
        evaluator.Evaluate(A1.Parse("A2")).Matched.ShouldBeEmpty();
        evaluator.Caps.Evaluations.ShouldBe(2);

        // None of its cells — the one it had already answered for included, which is the half a
        // memoising caller has to carry out rather than inherit.
        evaluator.Evaluate(A1.Parse("A1")).Matched.ShouldBeEmpty();

        // And a cell it had NOT reached costs nothing: §8's "a rule refused at preflight never
        // enters the walk and spends nothing at all", which the fault puts this rule under from the
        // cell it landed on. Two units, not three — the third would be a pair charged for a rule the
        // engine will never be asked about again.
        evaluator.Evaluate(A1.Parse("A3")).Matched.ShouldBeEmpty();
        evaluator.Caps.Evaluations.ShouldBe(2);
        evaluator.Caps.Tripped.ShouldBeFalse();

        // The engine saw two asks and no more. A front that re-asked would cross the ABI once per
        // cell for the rest of the sheet and re-post the same refusal each time.
        fake.SingleAsks.Select(static request => request.Cell)
            .ShouldBe([A1.Parse("A1"), A1.Parse("A2")]);
    }

    [Fact]
    public void A_layer_that_asks_again_after_an_engine_fault_does_not_get_the_answer_from_before_it()
    {
        // The layers of a page share what was worked out for a cell, and the border layer asks about
        // neighbours that are not printed: a rule can fault when the fill of an earlier cell is answered.
        var facets = new CfSheetFacets(Evaluated(new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A2"))));

        facets.At(A1.Parse("A1")).Matched.Count.ShouldBe(1);
        facets.At(A1.Parse("A2")).Matched.ShouldBeEmpty();
        facets.At(A1.Parse("A1")).Matched.ShouldBeEmpty();
    }

    [Fact]
    public void An_engine_fault_posts_FS_04s_refusal_at_the_moment_it_happens()
    {
        // What this closes. FS-11 §2.7 (g) case 2 made the fault "a fact about the rule" and the
        // walk skipped the rule on it — correctly — but nothing was ever recorded. W2502 is a
        // PREFLIGHT warning, raised when `Prepare` refuses; a rule whose preflight passed and whose
        // evaluation faulted raised nothing at all, and `F-CF-expression` had already been recorded
        // `rendered` when the sheet's rules were collected. Every surface a consumer reads first —
        // the feature rows, the warning list, the exit code — then said the rule rendered, and the
        // only trace was FS-11 §2.7 (h)'s `refused` counter.
        const string cause = "defined name 'today' could not be evaluated";

        ReportBuilder report = new(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A2"), cause);

        CfEvaluator evaluator = Evaluated(fake, report);

        // Non-vacuity, and the control this finding needs most: at collection the record is exactly
        // the `rendered` occurrence the preflight earned and no refusal at all. Without it every
        // assertion below could be satisfied by an entry the collection had already posted.
        CompatibilityReport collected = report.Build(Envelope());
        collected.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal));
        collected.Features.ShouldContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Rendered);
        collected.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);

        evaluator.Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(1);
        evaluator.Evaluate(A1.Parse("A2")).Matched.ShouldBeEmpty();

        CompatibilityReport faulted = report.Build(Envelope());

        // FS-04 §5.11's refusal, reached at the fault. `{reason}` carries the cause the adapter
        // constructed from the fault detail ((g) case 2), and it is "stated alone, because naming a
        // construct would suggest the others were fine" — which is what §5.11 says of a cause that
        // belongs to the rule as a whole, and what (g) case 2 makes a fault.
        faulted.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe(["CF expression not evaluated (" + cause + "); rule not applied"]);

        // And the feature row a consumer reads. The `rendered` occurrence the collection earned
        // stays — FS-09 §6 deduplicates on `(featureId, status)`, so the two are separate entries
        // and the report states both facts rather than rewriting the first.
        FeatureEntry refused = faulted.Features
            .Where(static entry =>
                string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Unsupported)
            .ShouldHaveSingleItem();
        refused.Count.ShouldBe(1);
        refused.Detail.ShouldBe(CfRuleCollection.ExpressionFaultDetail);

        // The exit code moves with it, which is the surface the finding named last: FS-09 §4's
        // ladder reads `unsupported` occurrences, so a run that painted nothing no longer reports
        // the verdict of a run that painted everything.
        faulted.Result.ExitCode.ShouldBeGreaterThan(collected.Result.ExitCode);
    }

    [Fact]
    public void A_fault_at_the_last_cell_of_a_rule_is_still_on_the_record()
    {
        // The moment that forces the report to be written at the fault rather than at the skip.
        // `CfEvaluator` reads `CfPreparedRule.Faulted` at the NEXT cell the rule is a candidate for,
        // so a rule that faults at the last of its cells is never skipped — there is no next cell.
        // A refusal posted from the walk's guard would miss this rule entirely, and it is not an
        // exotic shape: it is every rule whose fault lands on its final cell.
        ReportBuilder report = new(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A3"));

        CfEvaluator evaluator = Evaluated(fake, report);

        // The whole range, in order, ending on the cell that faults. Non-vacuity: the first two
        // really did paint, so this is a rule that rendered right up to the fault.
        evaluator.Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(1);
        evaluator.Evaluate(A1.Parse("A2")).Matched.Count.ShouldBe(1);
        evaluator.Evaluate(A1.Parse("A3")).Matched.ShouldBeEmpty();

        CompatibilityReport built = report.Build(Envelope());

        built.Warnings
            .Select(static warning => warning.Code)
            .ShouldContain(CfWarnings.ExpressionNeedsRecalc);
        built.Features.ShouldContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Unsupported);
    }

    [Fact]
    public void A_fault_inside_the_pass_is_reported_there_rather_than_at_the_walks_re_ask()
    {
        // FS-11 §2.7 (b)'s pass is the first caller a fault reaches, and the seam now lets it say
        // so: `Evaluate` hands the refusal back beside the short list, which is what tells a fault
        // apart from §8's budget cutting the same list short. Before that the pass could not tell,
        // and the record was written only when the walk re-asked at the rule's first cell — which
        // left one shape unreported altogether, the rule whose every cell a higher-priority
        // `stopIfTrue` claims before this rule is ever asked about one.
        const string cause = "defined name 'today' could not be evaluated";

        ReportBuilder report = new(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A2"), cause);

        CfEvaluator evaluator = Evaluated(fake, report);

        evaluator.RunFormattingPass([A1.Parse("A1"), A1.Parse("A2"), A1.Parse("A3")]);

        // Non-vacuity: the pass really did ask, over the rule's whole cell list, and the fault
        // landed inside that one request rather than on a later single ask.
        fake.Evaluations.ShouldHaveSingleItem().Cells.Count.ShouldBe(3);

        // The walk then skips the rule from its FIRST candidate cell and re-asks nothing: the latch
        // is already set, so the extra ask the old route spent per faulted rule is not spent.
        foreach (string cell in new[] { "A1", "A2", "A3" })
        {
            evaluator.Evaluate(A1.Parse(cell)).Matched.ShouldBeEmpty();
        }

        fake.SingleAsks.ShouldBeEmpty();

        CompatibilityReport built = report.Build(Envelope());

        // One W2502 for the rule, carrying the fault's own cause and stating it alone — (g) case 2
        // makes a fault a fact about the rule, which is §5.11's whole-rule shape.
        built.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([$"CF expression not evaluated ({cause}); rule not applied"]);

        built.Features
            .Where(static entry =>
                string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Unsupported)
            .ShouldHaveSingleItem()
            .Detail.ShouldBe(CfRuleCollection.ExpressionFaultDetail);
    }

    [Fact]
    public void A_faulted_computed_operand_is_filed_against_the_id_its_own_construct_earns()
    {
        // §5.1's computed operands are registered against `F-CF-cellis-expr` and not
        // `F-CF-expression`, and the two are reached by one seam. Dispatching on the rule's @type
        // would be a different question from which construct carried the refused formula, so the
        // construct travels with the expression; this is the assertion that tells the two apart.
        const string operand = "SOMETHING(B1)";
        const string cause = "function SOMETHING is outside the formatting profile";

        ReportBuilder report = new(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Number(5))
            .FaultingAt(operand, A1.Parse("A2"), cause);

        CfEvaluator evaluator = Over(
            Rule(CfRuleType.CellIs) with
            {
                Operator = CfOperator.Equal,
                Operands = [new CfOperand(CfOperandKind.Expression, null, operand, null, null, false, false)],
            },
            fake,
            report);

        // Non-vacuity: the operand really was computed and really did match before the fault — the
        // sheet holds 5 in every cell and the engine answers 5.
        evaluator.Evaluate(A1.Parse("A1")).Matched.Count.ShouldBe(1);
        evaluator.Evaluate(A1.Parse("A2")).Matched.ShouldBeEmpty();

        CompatibilityReport built = report.Build(Envelope());

        built.Features.ShouldContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_CellisExpr, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Unsupported);

        // And not against the other id. `F-CF-expression` is the `expression` rule's, and this
        // workbook states no `expression` rule at all.
        built.Features.ShouldNotContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal));

        built.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe(["CF expression not evaluated (" + cause + "); rule not applied"]);
    }

    [Fact]
    public void The_refusal_is_posted_once_per_rule_however_many_of_its_cells_the_walk_reaches()
    {
        // §5.11 puts W2502 "once per rule", and a rule covering ten thousand cells owes the report
        // one entry. The walk visits every cell of the range after the fault and the record does
        // not grow: `CfEvaluator`'s skip is what keeps the engine from being re-asked, and
        // `CfPreparedRule.Fault`'s latch is what keeps the cadence a property of the RULE rather
        // than of that skip — asserted directly below, because today's two callers cannot drive a
        // second fault into it (`CfCellIs.Matches` stops at the first operand it cannot resolve,
        // and the walk skips the rule at the next cell), so a scenario test could not tell a
        // latched member from an unlatched one.
        ReportBuilder report = new(CfWarnings.Messages);
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Boolean(true))
            .FaultingAt(Condition, A1.Parse("A1"));

        CfEvaluator evaluator = Evaluated(fake, report);

        foreach (string cell in new[] { "A1", "A2", "A3" })
        {
            evaluator.Evaluate(A1.Parse(cell)).Matched.ShouldBeEmpty();
        }

        CompatibilityReport built = report.Build(Envelope());

        built.Warnings
            .Count(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .ShouldBe(1);
        built.Features
            .Where(static entry =>
                string.Equals(entry.Id, Features.F_CF_Expression, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Unsupported)
            .ShouldHaveSingleItem()
            .Count.ShouldBe(1);
    }

    [Fact]
    public void The_fault_latch_answers_true_once_and_false_after()
    {
        // The member contract the cadence above rests on, at the unit, since no caller can reach it
        // twice today. Without the latch the once-per-rule cadence would be a property of
        // `CfEvaluator`'s skip and `CfCellIs.Matches`'s short-circuit, and §5.1 states it as a
        // property of the rule: "A rule stating two unevaluable operands is one refusal with one
        // cause to quote, not two."
        CfPreparedRule rule = new();

        rule.Fault().ShouldBeTrue();
        rule.Faulted.ShouldBeTrue();
        rule.Fault().ShouldBeFalse();
        rule.Fault().ShouldBeFalse();
    }

    /// <summary>One stated engine answer, by the class it is.</summary>
    private static CfFakeExpressionEvaluator Answer(string answer) =>
        new CfFakeExpressionEvaluator().Defaulting(answer switch
        {
            "boolean-true" => new CellValue.Boolean(true),
            "boolean-false" => new CellValue.Boolean(false),
            "number-nonzero" => new CellValue.Number(5),
            "number-negative" => new CellValue.Number(-3),
            "number-zero" => new CellValue.Number(0),
            "error" => new CellValue.Error(CellError.Value),
            "text" => new CellValue.Text(RichText.Plain("5")),
            _ => CellValue.Blank.Instance,
        });

    /// <summary>One `expression` rule over <see cref="Range"/>, evaluated through the fake.</summary>
    private static CfEvaluator Evaluated(ICfExpressionEvaluator expressions, ReportBuilder? report = null) =>
        Over(
            Rule(CfRuleType.Expression) with
            {
                Operands = [new CfOperand(CfOperandKind.Expression, null, Condition, null, null, false, false)],
            },
            expressions,
            report);

    /// <summary>One rule over a synthetic sheet, with the seam filled.</summary>
    private static CfEvaluator Over(
        CfRule rule,
        ICfExpressionEvaluator expressions,
        ReportBuilder? report = null) =>
        CfEvaluator.Create(
            Sheet() with { ConditionalFormatting = [new CfBlock([Range], [rule], Pivot: false)] },
            CfRun.Of(CfFixtureNames.ExpressionDetect).Styles,
            report ?? new ReportBuilder(CfWarnings.Messages),
            CfRun.Context,
            CfRun.Limits,
            twinMerge: null,
            expressions);

    /// <summary>
    /// A three-cell column holding the number 5, so §5.1's <c>equal</c> comparison has a value on
    /// the cell side that a computed operand can be measured against.
    /// </summary>
    private static Sheet Sheet() => CfSheet.OfColumn("A", [5d, 5d, 5d]);

    private static CfRule Rule(CfRuleType type) => new(
        Priority: 1,
        Type: type,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [Range],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    /// <summary>The envelope these tests seal against — <c>Diagnose</c>, so nothing is filtered.</summary>
    private static ReportEnvelope Envelope() => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}
