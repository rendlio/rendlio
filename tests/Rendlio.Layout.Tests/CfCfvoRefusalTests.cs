using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §4's two refusals as the module reports and applies them: W2501 for a <c>formula</c> cfvo
/// that is not a bare numeric literal, W2505 for one that states no usable <c>@val</c>, and in both
/// cases a rule that is not applied.
/// </summary>
/// <remarks>
/// The rules are <c>CF/priority-stop</c>'s own, re-ranged over its B column and given the cfvo each
/// case is about — the same shape <see cref="CfEvaluatorRuleShapeTests"/> uses, and for the same
/// reason: a spec built this way is one FS-01 actually produced, with one member changed to the
/// shape under test. No committed workbook states a malformed cfvo, and none is added: the four CF
/// fixtures carry a measured Excel verdict pinned to their bytes.
/// </remarks>
public sealed class CfCfvoRefusalTests
{
    /// <summary>B1:B3 of the fixture sheet, which holds the numbers 0, 5 and 10.</summary>
    private static readonly CellRange Column = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void A_formula_cfvo_that_is_not_a_literal_takes_the_whole_rule_out_with_W2501()
    {
        // §4: "formula whose @val parses as a bare numeric literal→that number, otherwise the WHOLE
        // rule is unsupported (W2501)". The rule is a colour scale, so what "not applied" costs is
        // the fill facet §6 says a matched colorScale claims — asserted directly, because a rule
        // that still claimed while being reported unsupported would put a colour on the cell that
        // the report says was not rendered.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(CfvoType.Formula, null));

        Warnings(report, CfWarnings.OperandNotLiteralOrCellRef)
            .ShouldHaveSingleItem()
            .Message
            .ShouldBe(
                "CF rule operand 'cfvo 1 (formula)' is not a literal or a single-cell reference on "
                + "the rule's own sheet; rule not applied");

        Occurrence(report, Features.F_CF_ColorScale).Detail.ShouldBe(CfCfvo.FormulaDetail);

        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Fact]
    public void A_formula_cfvo_that_is_a_number_leaves_the_rule_applied_and_reported_rendered()
    {
        // The control for both halves above. §4 resolves a formula cfvo whose @val IS a bare
        // numeric literal to that number, so the rule matches and claims — which is what makes
        // "no match, one warning, one unsupported occurrence" evidence about the malformed cfvo
        // rather than about colour scales in general.
        //
        // The occurrence flips rather than disappearing: §5.8 reports every applied scale
        // `rendered`, so the same feature id carries the *other* status here and no warning at
        // all. A run that went silent would say nothing about a rule it honoured.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(CfvoType.Formula, 3));

        report.Warnings.ShouldBeEmpty();
        Occurrence(report, Features.F_CF_ColorScale).Status.ShouldBe(FeatureStatus.Rendered);
        Occurrence(report, Features.F_CF_ColorScale).Detail.ShouldBeNull();

        CfResolvedFacets resolved = evaluator.Evaluate(A1.Parse("B2"));
        resolved.Matched.ShouldHaveSingleItem();
        resolved.Claims.Select(static claim => claim.Facet).ShouldBe([CfFacet.Fill]);
    }

    [Theory]
    [InlineData(CfvoType.Num, "cfvo 1 (num) states no numeric @val")]
    [InlineData(CfvoType.Percent, "cfvo 1 (percent) states no numeric @val")]
    [InlineData(CfvoType.Percentile, "cfvo 1 (percentile) states no numeric @val")]
    public void A_cfvo_that_states_no_usable_val_is_W2505_and_the_rule_is_not_applied(
        CfvoType type,
        string detail)
    {
        // §4's other arm: "Missing/non-numeric @val where required → W2505, rule not applied". Same
        // null on the record as the formula case, a different code and a different message — which
        // is the split this child exists to get right.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(type, null));

        Warnings(report, CfWarnings.MalformedCfvo)
            .ShouldHaveSingleItem()
            .Message
            .ShouldBe($"Malformed cfvo ({detail}); rule not applied");

        Occurrence(report, Features.F_CF_ColorScale).Detail.ShouldBe(CfCfvo.MalformedDetail);
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Fact]
    public void A_percentile_cfvo_outside_zero_to_a_hundred_is_W2505_naming_the_value()
    {
        // FS-04 OPEN-24's documented fallback, end to end. The message carries the number the file
        // states so an operator can find it, which is what W2505's {detail} hole is for.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(CfvoType.Percentile, 150));

        Warnings(report, CfWarnings.MalformedCfvo)
            .ShouldHaveSingleItem()
            .Message
            .ShouldBe("Malformed cfvo (cfvo 1 (percentile) states @val 150, outside 0-100); rule not applied");

        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void A_percentile_refusal_states_its_value_the_same_way_under_any_current_culture(
        string culture)
    {
        // FS-00 §3 R4 reaches the report's prose and not only the IR, and W2505's {detail} is the
        // one place this child prints a number the file states. A decimal comma from de-DE or an
        // Arabic-Indic digit from ar-SA there would make the message a function of the host the
        // conversion ran on. Every @val the rest of this file states is a whole number, which the
        // invariant culture and de-DE format identically — the fraction is what gives this test
        // something to fail on, and tr-TR is here because it is the culture that also changes what
        // a culture-sensitive comparison does to the type's own spelling.
        const string Expected =
            "Malformed cfvo (cfvo 1 (percentile) states @val 150.5, outside 0-100); rule not applied";

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(CfvoType.Percentile, 150.5));

            Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem().Message.ShouldBe(Expected);
            evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_rule_with_two_malformed_cfvos_reports_both_and_is_refused_once()
    {
        // The warning is the file's defect and W2505's {detail} names which value object it is, so
        // suppressing the second would tell an operator the rule has one problem where it has two.
        // The occurrence is the rendering consequence, and there is one of those however many cfvos
        // caused it — the cadence W2513 already sets for a skipped pivot rule.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule scale = Rule(run, CfRuleType.ColorScale);
        ColorScaleSpec spec = scale.ColorScale.ShouldNotBeNull();

        (CompatibilityReport report, CfEvaluator evaluator) = Run(
            run,
            scale with
            {
                ColorScale = spec with
                {
                    Cfvos = [new Cfvo(CfvoType.Num, null, true, null), new Cfvo(CfvoType.Percentile, -5, true, null)],
                },
            });

        Warnings(report, CfWarnings.MalformedCfvo)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Malformed cfvo (cfvo 1 (num) states no numeric @val); rule not applied",
                "Malformed cfvo (cfvo 2 (percentile) states @val -5, outside 0-100); rule not applied",
            ]);

        Occurrences(report, Features.F_CF_ColorScale).ShouldHaveSingleItem();
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CfvoType.Formula, CfvoType.Num, CfCfvo.FormulaDetail)]
    [InlineData(CfvoType.Num, CfvoType.Formula, CfCfvo.MalformedDetail)]
    public void A_rule_refused_by_both_codes_owes_each_warning_and_the_first_ones_detail(
        CfvoType first,
        CfvoType second,
        string detail)
    {
        // §4 splits one null by cfvo type, so a single rule can state one of each: a `formula`
        // whose @val is not a bare numeric literal ("the WHOLE rule is unsupported", W2501) beside
        // a `num` that states no @val ("rule not applied", W2505). Both warnings are owed — the
        // file has two defects and each names its own value object — while the rendering
        // consequence is one occurrence, as it is for two faults of the same code.
        //
        // The detail is the FIRST refusal's: the rule stops being applied there, and the second
        // cfvo changes nothing about the outcome. Stated in both orders, which is what makes "the
        // first" a claim with content rather than a constant — swap the two cfvos and the detail
        // must swap with them. The 1-based positions swap too, which no single-cfvo case can see.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule scale = Rule(run, CfRuleType.ColorScale);
        ColorScaleSpec spec = scale.ColorScale.ShouldNotBeNull();

        (CompatibilityReport report, CfEvaluator evaluator) = Run(
            run,
            scale with
            {
                ColorScale = spec with
                {
                    Cfvos = [new Cfvo(first, null, true, null), new Cfvo(second, null, true, null)],
                },
            });

        int formulaAt = first == CfvoType.Formula ? 1 : 2;
        int numAt = first == CfvoType.Num ? 1 : 2;

        Warnings(report, CfWarnings.OperandNotLiteralOrCellRef)
            .ShouldHaveSingleItem()
            .Message
            .ShouldBe(
                $"CF rule operand 'cfvo {formulaAt} (formula)' is not a literal or a single-cell "
                + "reference on the rule's own sheet; rule not applied");

        Warnings(report, CfWarnings.MalformedCfvo)
            .ShouldHaveSingleItem()
            .Message
            .ShouldBe($"Malformed cfvo (cfvo {numAt} (num) states no numeric @val); rule not applied");

        Occurrence(report, Features.F_CF_ColorScale).Detail.ShouldBe(detail);
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Fact]
    public void A_refused_data_bar_leaves_the_slot_to_the_rule_below_it()
    {
        // "Rule not applied" is stronger than "claims no facet": §3 step 5 gives the bar slot to
        // "the first matching rule of each kind in priority order", so a refused rule that still
        // counted as matching would hold the slot and silently suppress the well-formed bar under
        // it — lost formatting nothing in the report accounts for, since the report says only that
        // the refused rule was not applied.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule bar = Rule(run, CfRuleType.DataBar);
        DataBarSpec spec = bar.DataBar.ShouldNotBeNull();

        CfRule refused = bar with { DataBar = spec with { Min = new Cfvo(CfvoType.Num, null, true, null) } };

        (CompatibilityReport report, CfEvaluator evaluator) = Run(run, refused, bar);

        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();

        // Two occurrences under one id, and the pair is the point: the refused rule is `unsupported`
        // and the one that took the slot is `approximated` — FS-04 §5.9's banding, since both specs
        // carry §1's classic `Gradient`. A refusal that had swallowed the second rule would leave
        // only the first entry here, which is exactly the silent suppression this test is about.
        //
        // The COUNTS carry the other half, and they are not decoration: entries aggregate by
        // (id, status), so a refused rule reported `approximated` as well — which is what §3's
        // collection pass does if it reports a visual rule before §4's refusal is known — moves this
        // 1 to a 2 and changes no status. One rule owes the report one answer.
        Occurrences(report, Features.F_CF_DataBar)
            .Select(static entry => (entry.Status, entry.Count))
            .ShouldBe(
                [(FeatureStatus.Approximated, 1), (FeatureStatus.Unsupported, 1)],
                ignoreOrder: true);

        CfResolvedFacets resolved = evaluator.Evaluate(A1.Parse("B2"));
        resolved.Matched.Select(static rule => rule.Priority).ShouldBe([2]);
        resolved.DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(2);
    }

    [Fact]
    public void A_refused_icon_set_is_counted_against_its_own_feature()
    {
        // The third kind, so all three of §4's cfvo-bearing types are pinned to the feature id they
        // report under — this child registers none of its own, and a refusal counted against the
        // wrong one would move a number in the compat report that a consumer keys on.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        CfRule icons = Rule(run, CfRuleType.IconSet);
        IconSetSpec spec = icons.IconSet.ShouldNotBeNull();

        (CompatibilityReport report, CfEvaluator evaluator) = Run(
            run,
            icons with { IconSet = spec with { Cfvos = [new Cfvo(CfvoType.Percentile, 101, true, null)] } });

        Occurrence(report, Features.F_CF_IconSet).Status.ShouldBe(FeatureStatus.Unsupported);
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Theory]
    [InlineData(CfRuleType.ColorScale, Features.F_CF_ColorScale)]
    [InlineData(CfRuleType.DataBar, Features.F_CF_DataBar)]
    [InlineData(CfRuleType.IconSet, Features.F_CF_IconSet)]
    public void A_refused_rule_owes_one_occurrence_under_its_own_kind_and_no_dxf_entry(
        CfRuleType type,
        string feature)
    {
        // The collection pass stops at the refusal and runs none of the three reports below it. Two
        // of those skips are already pinned — a second occurrence under the rule's own id is what
        // the colour-scale and data-bar tests above count — and the third, F-CF-dxf, is pinned
        // nowhere and is pinned here.
        //
        // It holds for a reason worth stating rather than trusting: the three kinds §4 can refuse
        // are exactly the three that state a cfvo, and they are exactly the three CfDxfReport
        // composes nothing for, so a refused rule can never have owed a dxf entry in the first
        // place. That is what makes stopping at the refusal lossless instead of silent. A later
        // child that let one of the three claim a dxf facet — or that reported one `rendered` off
        // its type alone — reds this rather than dropping an entry the report is owed.
        (CompatibilityReport report, _) = Run(Refused(type));

        Occurrences(report, feature)
            .Select(static entry => (entry.Status, entry.Count))
            .ShouldBe([(FeatureStatus.Unsupported, 1)]);

        Occurrences(report, Features.F_CF_Dxf).ShouldBeEmpty();
    }

    [Fact]
    public void A_refused_rule_is_still_one_of_the_sheets_rules_and_still_a_candidate()
    {
        // §3 step 3 is containment and nothing else, and Candidates is that step's public answer —
        // so a refused rule is listed there the way a detect-only expression rule is, and the
        // refusal lands one step later, in Evaluate. Filtering it out of both would read as
        // tidying up an inconsistency, and it would cost a consumer the only way to tell the two
        // apart: Candidates minus Matched is what says "a rule covers this cell and did nothing to
        // it", and with both filtered those lists agree and the fact survives only in the report.
        //
        // Evaluate finding nothing is the control — it is what makes the rule a *refused* one
        // rather than an ordinary rule that happens to be listed twice.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(CfvoType.Num, null));

        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();

        evaluator.Rules.ShouldHaveSingleItem();
        evaluator.Candidates(A1.Parse("B2")).ShouldHaveSingleItem();
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CfvoType.Min)]
    [InlineData(CfvoType.Max)]
    [InlineData(CfvoType.AutoMin)]
    [InlineData(CfvoType.AutoMax)]
    public void The_four_types_that_take_no_val_leave_the_report_silent(CfvoType type)
    {
        // FS-04 §2 makes their @val null by definition, so reading that null as a fault would raise
        // W2505 on every ordinary colour scale, data bar and icon set in every workbook.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Scale(type, null));

        report.Warnings.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_committed_workbooks_state_no_malformed_cfvo()
    {
        // The regression guard on the other side: this child added a refusal path that runs for
        // every rule of every sheet, so a fixture quietly acquiring a W2501 or a W2505 would be
        // this code refusing rules it should resolve.
        //
        // W2501 is counted by subject and not by code alone, because two other paths raise it —
        // §5.1's operand grammar and §1's unmatchable twin — and neither refusal is a cfvo's.
        // CF/cellis-operators states a computed operand deliberately, which is what F-CF-cellis-expr
        // is attached to it for. Only this child's subject names a cfvo, so that is what is pinned
        // to zero; W2505 has no second producer and stays a plain count.
        //
        // ONE fixture is exempt and it is not an exception to the guard, it is the guard's subject
        // seen from the other end: CF/cfvo-formula exists to state FS-04 §4's `formula` cfvos and
        // Open 44's relative reference, so a zero there would mean the workbook had stopped asking
        // its question. It is counted rather than skipped — ONE cfvo refusal now, block F's, and the
        // drop from six is this front's whole subject: §4's five absolute thresholds are handed to
        // FS-11 §2.7's engine and refused at preflight with W2502, while the one carrying a relative
        // reference is refused BEFORE the engine is asked and keeps W2501. So W2501's cfvo subject
        // has narrowed to exactly Open 44's fallback, which is what its own row in FS-04's table now
        // says. A fixture that acquired a second cfvo refusal, or a different fixture that acquired
        // its first, still reddens here.
        foreach ((string fixture, string? sheet) in CfFixtureNames.AllSheets)
        {
            CfRunResult run = CfRun.Of(fixture, sheetName: sheet);

            int cfvoRefusals = run.Warnings.Count(warning => string.Equals(
                    warning.Code,
                    CfWarnings.OperandNotLiteralOrCellRef,
                    StringComparison.Ordinal)
                && warning.Message.Contains("cfvo ", StringComparison.Ordinal));

            cfvoRefusals.ShouldBe(
                string.Equals(fixture, CfFixtureNames.CfvoFormula, StringComparison.Ordinal) ? 1 : 0,
                $"{fixture} {sheet}");
            run.Count(CfWarnings.MalformedCfvo).ShouldBe(0, $"{fixture} {sheet}");
        }
    }

    /// <summary>The fixture's colour scale with its first threshold replaced.</summary>
    private static CfRule Scale(CfvoType type, double? value)
    {
        CfRule scale = Rule(CfRun.Of(CfFixtureNames.PriorityStop), CfRuleType.ColorScale);
        ColorScaleSpec spec = scale.ColorScale.ShouldNotBeNull();

        return scale with
        {
            ColorScale = spec with { Cfvos = [new Cfvo(type, value, true, null), spec.Cfvos[1]] },
        };
    }

    /// <summary>
    /// The fixture's rule of <paramref name="type"/> with its first <c>cfvo</c> made malformed —
    /// a <c>num</c> stating no <c>@val</c>, which is §4's W2505 for all three kinds alike.
    /// </summary>
    private static CfRule Refused(CfRuleType type)
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        var malformed = new Cfvo(CfvoType.Num, null, true, null);

        // The fixture's own dxf id, moved onto the refused rule. Without it the "no F-CF-dxf entry"
        // half of the assertion would hold because the rule claims no differential format at all —
        // a fact about the fixture, not about the refusal — and measuring it that way was how this
        // helper started. With it, the only thing left between a refused rule and a dxf entry is
        // CfDxfReport excluding the three cfvo-bearing kinds, which is the invariant under test.
        CfRule rule = Rule(run, type) with
        {
            DxfId = run.Rules.First(static candidate => candidate.DxfId is not null).DxfId,
        };

        switch (type)
        {
            case CfRuleType.ColorScale:
                ColorScaleSpec scale = rule.ColorScale.ShouldNotBeNull();
                return rule with
                {
                    ColorScale = scale with { Cfvos = [malformed, .. scale.Cfvos.Skip(1)] },
                };

            case CfRuleType.DataBar:
                DataBarSpec bar = rule.DataBar.ShouldNotBeNull();
                return rule with { DataBar = bar with { Min = malformed } };

            default:
                IconSetSpec icons = rule.IconSet.ShouldNotBeNull();
                return rule with
                {
                    IconSet = icons with { Cfvos = [malformed, .. icons.Cfvos.Skip(1)] },
                };
        }
    }

    private static CfRule Rule(CfRunResult run, CfRuleType type) =>
        run.Rules.First(rule => rule.Type == type);

    /// <summary>The rule at one priority over <see cref="Column"/>, with §3 step 4 out of play.</summary>
    private static CfRule At(int priority, CfRule rule) =>
        rule with { Priority = priority, Ranges = [Column], StopIfTrue = false };

    private static (CompatibilityReport Report, CfEvaluator Evaluator) Run(CfRule rule) =>
        Run(CfRun.Of(CfFixtureNames.PriorityStop), rule);

    private static (CompatibilityReport Report, CfEvaluator Evaluator) Run(
        CfRunResult run,
        params CfRule[] rules)
    {
        var report = new ReportBuilder(CfWarnings.Messages);
        CfRule[] placed = [.. rules.Select((rule, index) => At(index + 1, rule))];

        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormatting = [new CfBlock([Column], placed, Pivot: false)] },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        return (Seal(report), evaluator);
    }

    private static IReadOnlyList<ReportWarning> Warnings(CompatibilityReport report, string code) =>
        [.. report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    private static FeatureEntry Occurrence(CompatibilityReport report, string featureId) =>
        Occurrences(report, featureId).ShouldHaveSingleItem();

    private static IReadOnlyList<FeatureEntry> Occurrences(CompatibilityReport report, string featureId) =>
        [.. report.Features.Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal))];

    private static CompatibilityReport Seal(ReportBuilder report) => report.Build(
        new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None));
}
