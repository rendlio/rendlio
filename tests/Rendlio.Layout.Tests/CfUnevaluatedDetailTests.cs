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
/// <b>All three have already outlived a claim, and none of them by a change of its own.</b> Each
/// said its construct needed a recalculated value at <b>M4</b> — true while FS-04 §5 and §4
/// deferred the three constructs to a recalculation milestone, and false the moment FS-04 §5.11 put
/// them at M1 through an external engine that recalculates no cell at all. Not a line of this
/// module changed, not a test reddened, and the shipped report contradicted
/// <c>spec/features.yaml</c> for as long as it took somebody to re-read both. What each says now is
/// a fact about <em>this build</em> — that no evaluator is integrated in it — which is a claim the
/// front that integrates one falsifies in the same commit that integrates it.
/// </para>
/// </remarks>
public sealed partial class CfUnevaluatedDetailTests
{
    /// <summary>
    /// The clause each shipped sentence has to keep making: the reason is this build's and not a
    /// milestone's. It is what makes "why was this rule not applied" answerable from the report
    /// alone, and it is what the front that integrates an evaluator has to come back and change.
    /// </summary>
    private const string BuildClause = "integrated in this build";

    /// <summary>
    /// The claims none of them may make again. Each was the shipped wording, and each was falsified
    /// by a change in another document rather than by anything in this module — which is exactly
    /// what this file exists to stop happening a second time.
    /// </summary>
    private static readonly string[] OutlivedClaims =
    [
        "recalculated value",
        "requires recalculation",
        "needs recalculation",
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
    };

    /// <summary>The three sentences themselves, each once.</summary>
    public static TheoryData<string> Sentences => new()
    {
        CfRuleCollection.ExpressionDetail,
        CfCellIs.ExpressionOperandDetail,
        CfCfvo.FormulaDetail,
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
    public void Every_detail_states_the_reason_as_this_builds_rather_than_a_milestones(string detail)
    {
        // The positive half, and the one a re-wording has to satisfy rather than merely avoid: FS-09
        // §3 makes a deviation reportable at the moment it is decided, and a detail that says only
        // "not applied" leaves the reader with nothing to act on. This clause is the one thing all
        // three can say truthfully until an evaluator is integrated, and it is false the day one is.
        detail.ShouldContain(BuildClause, Case.Sensitive);

        foreach (string claim in OutlivedClaims)
        {
            detail.ShouldNotContain(claim, Case.Insensitive);
        }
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
