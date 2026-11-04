using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What the report owes for one <c>iconSet</c> rule, and how many times — FS-04 §5.10's two
/// whole-rule decisions where they meet §4's, in <c>CfRuleCollection.Collect</c>.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b> <see cref="IconSetsAllFixtureTests"/> pins the cadence
/// over a workbook whose twenty-nine rules are each refused by at most one section, and
/// <see cref="CfCfvoRefusalTests.A_refused_icon_set_is_counted_against_its_own_feature"/> pins the
/// <em>status</em> a §4-refused icon rule reports under. Neither pins the <em>count</em>, and a
/// <see cref="FeatureEntry"/> aggregates by id and status — so a rule reported twice is a
/// <c>Count</c> of 2 behind an entry that still reads as the single item both of those assert.
/// That is the whole of what <c>Collect</c>'s <c>!refused</c> guard prevents, and with the guard
/// deleted the Layout suite stays green.</para>
/// <para><b>Two directions, and the second is the worse one.</b> A rule §4 refused that §5.10 would
/// also refuse is counted <c>unsupported</c> twice — one rule, two occurrences of a number a
/// consumer keys on. A rule §4 refused whose set and cfvo count are both fine is counted
/// <c>rendered</c>, which says a rule drew something when it was withheld before any cell was
/// looked at (FS-00 §7: the report is the contract, and a wrong entry is worse than a missing one).
/// </para>
/// <para>The rules are <c>CF/priority-stop</c>'s own with one member changed, the shape
/// <see cref="CfCfvoRefusalTests"/> uses and for the reason it gives: no committed workbook states a
/// malformed cfvo, and the four CF fixtures carry a measured Excel verdict pinned to their bytes.
/// </para>
/// </remarks>
public sealed class CfIconRuleReportTests
{
    /// <summary>B1:B3 of the fixture sheet, which holds the numbers 0, 5 and 10.</summary>
    private static readonly CellRange Column = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void A_rule_both_sections_refuse_is_counted_once_and_not_once_per_section()
    {
        // §4 refuses the `percentile 101` outright (W2505), and the single cfvo it leaves behind is
        // also Open 30's shape against a three-icon set — so both sections have something to say
        // about one rule. `Collect` runs §5.10's tests only when §4 has not already refused, because
        // a rule that is not applied is not applied *once*: the count is what a consumer reads to
        // learn how many rules this engine declined, and one rule appearing as two is a wrong
        // answer to that question.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(spec => spec with
        {
            Cfvos = [new Cfvo(CfvoType.Percentile, 101, Gte: true)],
        }));

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);

        // §4's is the more specific fact — it is about the very value objects a §5.10 walk would
        // read — so it is the one reported, and §5.10 stays silent rather than adding its own.
        //
        // Excluded by the section §5.10's detail names, never by that section's open-decision id.
        // The id moves: this row was authored 25, reached `main` as 26 and is 29 after a sibling
        // took 26–28, and an id left behind here would name somebody else's row — a string §5.10
        // cannot write — so the assertion would pass whatever `Collect` did. Both §4 details cite
        // `FS-04 §4` (CfCfvo.MalformedDetail, CfCfvo.FormulaDetail), so the marker separates the
        // two sections and not merely their two sentences. The four citations that do carry the
        // number are pinned in
        // Fs04FixtureWiringTests.The_cfvo_count_rows_number_is_the_one_every_document_citing_it_prints;
        // this one deliberately carries none.
        entry.Detail.ShouldNotBeNull().ShouldNotContain("FS-04 §5.10", Case.Sensitive);
        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();
        Warnings(report, CfWarnings.UnknownIconSet).ShouldBeEmpty();

        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void A_rule_section_4_refused_is_never_counted_rendered()
    {
        // The direction that matters more. This rule's set name and cfvo count are both fine — only
        // one threshold is malformed — so §5.10 has no refusal of its own and would report it
        // `rendered`, the status §5.10's applied arm hands out. But §4 already withheld it, and a
        // withheld rule draws nothing: `rendered` here would be the report claiming ink that no cell
        // receives, with the `unsupported` entry beside it saying the opposite about the same rule.
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(spec => spec with
        {
            Cfvos = [spec.Cfvos[0], new Cfvo(CfvoType.Num, null, Gte: true), spec.Cfvos[2]],
        }));

        Occurrences(report, Features.F_CF_IconSet)
            .Select(static entry => entry.Status)
            .ShouldBe([FeatureStatus.Unsupported]);

        Warnings(report, CfWarnings.MalformedCfvo).ShouldHaveSingleItem();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    [Fact]
    public void An_applied_rule_is_counted_rendered_exactly_once()
    {
        // The control both assertions above need: the same rule with nothing wrong with it is
        // reported, once, as rendered — so the two tests are about §4 having refused and not about
        // §5.10 having gone quiet. A `rendered` entry carries no detail (FS-09 §3).
        (CompatibilityReport report, CfEvaluator evaluator) = Run(Icons(static spec => spec));

        FeatureEntry entry = Occurrence(report, Features.F_CF_IconSet);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBeNull();

        report.Warnings.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldNotBeNull();
    }

    [Fact]
    public void A_rule_stating_no_iconSet_child_is_not_counted_at_all()
    {
        // §5.10 describes what an `iconSet` rule renders and never what an empty one reserves — FS-04
        // §1 has the parse drop a child it cannot read — so there is no set to look up, no count to
        // compare and nothing to record. An occurrence here would be the report naming a feature the
        // file states nothing about, which is the mirror of FS-00 §7's "silence is a defect": a rule
        // that reserved F-CF-icon-set would inflate the very count the tests above pin.
        (CompatibilityReport report, CfEvaluator evaluator) =
            Run(Rule(CfRuleType.IconSet) with { IconSet = null });

        Occurrences(report, Features.F_CF_IconSet).ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
        evaluator.Evaluate(A1.Parse("B2")).Icon.ShouldBeNull();
    }

    /// <summary>The fixture's <c>iconSet</c> rule with its spec put through <paramref name="change"/>.</summary>
    private static CfRule Icons(Func<IconSetSpec, IconSetSpec> change)
    {
        CfRule rule = Rule(CfRuleType.IconSet);

        return rule with { IconSet = change(rule.IconSet.ShouldNotBeNull()) };
    }

    private static CfRule Rule(CfRuleType type) =>
        CfRun.Of(CfFixtureNames.PriorityStop).Rules.First(rule => rule.Type == type);

    /// <summary>One rule over <see cref="Column"/>, with §3 steps 4 and 5 out of play.</summary>
    private static (CompatibilityReport Report, CfEvaluator Evaluator) Run(CfRule rule)
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        var report = new ReportBuilder(CfWarnings.Messages);

        CfRule placed = rule with { Priority = 1, Ranges = [Column], StopIfTrue = false };
        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormatting = [new CfBlock([Column], [placed], Pivot: false)] },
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
