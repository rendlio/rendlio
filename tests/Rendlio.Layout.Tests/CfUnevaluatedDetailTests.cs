using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The sentences FS-09 §3 prints about a conditional-format construct this build does not evaluate,
/// held to the claims they make rather than to the words they make them in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why they need a test of their own.</b> Each is serialized into the compatibility report of
/// every conversion whose workbook states its construct, so all three are customer-facing prose.
/// Every assertion on them in this assembly is <c>entry.Detail.ShouldBe(</c>the constant the entry
/// was emitted from<c>)</c>, which is true whatever the constant says and leaves the text itself
/// pinned by nothing — the same gap, and the same remedy, as
/// <see cref="RotationReportDetailTests"/>.
/// </para>
/// <para>
/// <b>All three have already outlived two claims, and neither by a change of its own.</b> Each
/// first said its construct needed a recalculated value at <b>M4</b> — true while FS-04 §5 and §4
/// deferred the three constructs to a recalculation milestone, and false the moment FS-04 §5.11 put
/// them at M1 through an external engine that recalculates no cell at all. Each then said no
/// evaluator was <em>integrated in this build</em> — true until the front that declares
/// <see cref="ICfExpressionEvaluator"/> and composes one landed, and false from that commit on: an
/// evaluator is integrated, and what is missing is an engine behind it. Neither sentence was
/// falsified by anything in this module, and that is why this file exists.
/// </para>
/// <para>
/// <b>What they say now is where the cause is, not what the cause is.</b> The cause varies per rule
/// — an unavailable engine, a function outside the profile, an unresolvable name — and FS-09 §6
/// forbids a stage to "vary the wording per occurrence", so a detail that named one would describe
/// every other refused rule on the sheet wrongly. Each sentence therefore states the consequence and
/// points at the code that carries the cause, which is a claim no later phase of the programme
/// falsifies: the engine arriving changes which rules are refused, never where their reason is
/// printed.
/// </para>
/// </remarks>
public sealed partial class CfUnevaluatedDetailTests
{
    /// <summary>
    /// The clause each shipped sentence has to keep making: the report says where the cause is. It
    /// is what makes "why was this rule not applied" answerable from the report alone, and it is
    /// what survives an engine arriving.
    /// </summary>
    private const string CauseClause = "W2502 names the cause";

    /// <summary>
    /// The claims none of them may make again. Each was the shipped wording, and each was falsified
    /// by a change somewhere else — the first in another document, the second by a front that landed
    /// the evaluator the sentence said did not exist. That is exactly what this file exists to stop
    /// happening a third time.
    /// </summary>
    private static readonly string[] OutlivedClaims =
    [
        "recalculated value",
        "requires recalculation",
        "needs recalculation",
        "integrated in this build",
    ];

    /// <summary>
    /// Every shipped detail beside the registered feature whose entry carries it. §4's cfvo refusal
    /// has three rows because <c>CfRuleCollection.ReportRefused</c> records it under the refused
    /// rule's own kind — a cfvo feature of its own is what §4 declines to register.
    /// </summary>
    public static TheoryData<string, string> DetailsByFeature => new()
    {
        { CfRuleCollection.ExpressionDetail, Features.F_CF_Expression },
        { CfCellIs.ExpressionOperandDetail, Features.F_CF_CellisExpr },
        { CfCfvo.FormulaDetail, Features.F_CF_ColorScale },
        { CfCfvo.FormulaDetail, Features.F_CF_DataBar },
        { CfCfvo.FormulaDetail, Features.F_CF_IconSet },
        { CfCfvo.FormulaRefusedDetail, Features.F_CF_ColorScale },
        { CfCfvo.FormulaRefusedDetail, Features.F_CF_DataBar },
        { CfCfvo.FormulaRefusedDetail, Features.F_CF_IconSet },
        { CfCfvo.FormulaNotNumericDetail, Features.F_CF_ColorScale },
        { CfCfvo.FormulaNotNumericDetail, Features.F_CF_DataBar },
        { CfCfvo.FormulaNotNumericDetail, Features.F_CF_IconSet },
    };

    /// <summary>Every sentence itself, each once.</summary>
    public static TheoryData<string> Sentences => new()
    {
        CfRuleCollection.ExpressionDetail,
        CfCellIs.ExpressionOperandDetail,
        CfCfvo.FormulaDetail,
        CfCfvo.FormulaRefusedDetail,
        CfCfvo.FormulaNotNumericDetail,
    };

    /// <summary>
    /// The two sentences a <b>preflight</b> refusal carries — the ones whose cause is W2502's and
    /// not their own, and the two the engine's arrival will start and stop applying to rules.
    /// </summary>
    public static TheoryData<string> PreflightSentences => new()
    {
        CfRuleCollection.ExpressionDetail,
        CfCellIs.ExpressionOperandDetail,
        CfCfvo.FormulaRefusedDetail,
    };

    [Theory]
    [MemberData(nameof(DetailsByFeature))]
    public void No_detail_names_a_milestone_the_registry_does_not_assign_its_feature(
        string detail,
        string featureId)
    {
        // The failure this file was written for, in the form the next one would take. A detail that
        // names a milestone is a promise about WHEN the construct arrives, and `spec/features.yaml`
        // is the only place that decides — REG009 already holds FS-04's own feature table to it, and
        // nothing at all held these sentences to it.
        Features.IsRegistered(featureId).ShouldBeTrue(featureId);

        foreach (string milestone in Milestones(detail))
        {
            milestone.ShouldBe(Features.MilestoneOf(featureId), detail);
        }
    }

    [Fact]
    public void The_milestone_scan_finds_one_when_there_is_one_to_find()
    {
        // Every row of the theory above passes today by naming no milestone at all, so the scan has
        // to be shown to work or that theory is a row of empty loops. Below is the sentence
        // `CfRuleCollection.ExpressionDetail` shipped until FS-04 §5.11 landed, and the comparison
        // it would have failed on the registry this branch leaves behind.
        const string asShipped =
            "expression conditional-format rules need a recalculated value (FS-04 §5, M4); the rule is not applied";

        Milestones(asShipped).ShouldBe(["M4"]);
        Features.MilestoneOf(Features.F_CF_Expression).ShouldBe("M1");
    }

    [Theory]
    [MemberData(nameof(Sentences))]
    public void Every_detail_cites_the_section_that_decided_it_and_makes_no_outlived_claim(string detail)
    {
        // The positive half, and the one a re-wording has to satisfy rather than merely avoid: FS-09
        // §3 makes a deviation reportable at the moment it is decided, and a detail that says only
        // "not applied" leaves the reader with nothing to act on. A citation is what every one of
        // these can carry truthfully at every milestone — the section that decided the disposition
        // does not move when an engine arrives, only which rules reach it.
        detail.ShouldContain("FS-04 §", Case.Sensitive);
        detail.ShouldContain("the rule is not applied", Case.Sensitive);

        foreach (string claim in OutlivedClaims)
        {
            detail.ShouldNotContain(claim, Case.Insensitive);
        }
    }

    [Theory]
    [MemberData(nameof(PreflightSentences))]
    public void A_preflight_detail_says_where_the_cause_is_rather_than_what_it_is(string detail)
    {
        // The cause of a preflight refusal is per rule — an unavailable engine, a function outside
        // the profile, a name that would not resolve — and FS-09 §6 forbids a stage to "vary the
        // wording per occurrence; vary the location instead", while ReportBuilder keeps the FIRST
        // detail recorded for an aggregate. So a sentence naming one rule's cause would be printed
        // about every other refused rule on the sheet. Pointing at W2502, which FS-04 raises once
        // per rule at that rule's own location, is the only thing these three can say that stays
        // true of all of them at once.
        detail.ShouldContain(CauseClause, Case.Sensitive);
        detail.ShouldContain("location", Case.Sensitive);
    }

    [Fact]
    public void The_two_cfvo_sentences_that_are_not_a_preflights_name_their_own_cause()
    {
        // The contrast that makes the theory above a claim rather than a shape. Open 44's refusal
        // and a non-numeric result are decided HERE — one before the engine is asked, one from a
        // value it returned — so each names its own cause outright and neither defers to W2502. A
        // sentence that started deferring would be this module telling a reader to look at a warning
        // that was never raised.
        CfCfvo.FormulaDetail.ShouldContain("relative reference", Case.Sensitive);
        CfCfvo.FormulaDetail.ShouldNotContain("W2502", Case.Sensitive);

        CfCfvo.FormulaNotNumericDetail.ShouldContain("not a number", Case.Sensitive);
        CfCfvo.FormulaNotNumericDetail.ShouldNotContain("W2502", Case.Sensitive);
    }

    /// <summary>Every milestone token a sentence names, as <c>spec/features.yaml</c> spells one.</summary>
    private static string[] Milestones(string detail) =>
    [
        .. MilestoneToken().Matches(detail).Select(static match => match.Value),
    ];

    /// <summary>A milestone as the registry writes one: <c>M</c> and a single digit, whole word.</summary>
    [GeneratedRegex(@"\bM[0-9]\b", RegexOptions.CultureInvariant)]
    private static partial Regex MilestoneToken();
}
