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
        // FS-03 §4.2(d)'s sweep does not: it asks one cell at a time and memoises each answer as it
        // goes, so the cells before the fault are already held and already painting. This is the one
        // caller for which the unit rule has to be carried out rather than fall out.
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
