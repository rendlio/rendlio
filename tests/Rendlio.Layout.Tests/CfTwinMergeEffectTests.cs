using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What FS-04 §1's twin merge changes about what a <em>cell</em> renders — the real
/// <see cref="CfTwinMerge"/> driven through <see cref="CfEvaluator"/> over a committed workbook,
/// rather than read off the rule record it returns.
/// </summary>
/// <remarks>
/// <para><see cref="CfTwinMergeTests"/> owns §1's contract on the record: which rule a twin
/// selects, which member each attribute overrides, and that a refusal leaves the rule with a null
/// visual child, no <c>@dxfId</c> and no <c>@stopIfTrue</c>. None of that is the same claim as
/// <em>the cell renders as though the rule applied nothing</em>, which is what §1's "rule not
/// applied" and §5's gloss on the phrase actually promise — "it can neither claim a facet nor
/// stopIfTrue-truncate a cell's candidates". Three fields being null is the mechanism; this file
/// asserts the effect, so a consumer added to <see cref="CfEvaluator"/> that reads a refused rule's
/// type without checking its visual child fails here rather than in a PDF.</para>
/// <para><b>Why the twin is injected rather than committed.</b> The only committed workbook with an
/// <c>extLst</c> is <c>PARSE/cf-blocks-parse</c>, whose classic side is one data bar over
/// <c>C1:C10</c> — it has no second rule of the same kind to lose a slot to, and no
/// <c>stopIfTrue</c> to release. <c>CF/priority-stop</c> has both and is the fixture FS-04 §3's
/// expectations are already pinned against, so the twin is supplied through the
/// <see cref="ICfTwinMerge"/> seam: <see cref="TwinInjectingMerge"/> puts §1's classic half of the
/// key on one rule — the <c>x14:id</c> ext FS-01 §3 would have read had the workbook stated one —
/// and then runs the real merge. Everything downstream of that point is the engine's.</para>
/// <para>Every expectation below is stated against its control: the same fixture, same cell, no
/// twin. The controls are <see cref="PriorityStopFixtureTests"/>' own assertions, restated here so
/// a change in the fixture reds this file rather than silently making it vacuous.</para>
/// </remarks>
public sealed class CfTwinMergeEffectTests
{
    /// <summary>An id no rule of the fixture states, so only the injector's rule can carry it.</summary>
    private const string InjectedId = "{6F1E5B1C-9C4B-4E63-9D6A-1F0C8A2B3D4E}";

    [Fact]
    public void A_rule_refused_over_x14_content_claims_nothing_and_truncates_nothing()
    {
        // §1 routes a matched twin's unread content to W2501, "rule not applied", and §5 spells the
        // phrase out for the other rule it uses it of: the rule "stays in the sheet's sorted list
        // and never matches, so it can neither claim a facet nor stopIfTrue-truncate a cell's
        // candidates". A1 is absent, so CF/priority-stop's containsBlanks at priority 3 matches it,
        // claims dxf 2's two facets and truncates the walk — the fixture's own §3 step 4 case.
        CfRun.Of(CfFixtureNames.PriorityStop).MatchedPriorities("A1").ShouldBe([3]);
        CfRun.Of(CfFixtureNames.PriorityStop).ClaimedBy("A1")
            .ShouldBe([(CfFacet.FontItalic, 3), (CfFacet.FontColor, 3)]);

        CfRunResult refused = CfRun.Of(CfFixtureNames.PriorityStop, TwinInjectingMerge.Refusing(priority: 3));

        // The truncation is released, and what appears below is exactly what §3 steps 3-4 leave:
        // notContainsErrors at 6 matches an absent cell, the three notContainsBlanks rules (2, 2, 4)
        // do not, containsErrors at 7 does not, and the expression rule at 1 never matches (W2502).
        refused.MatchedPriorities("A1").ShouldBe([3, 6]);

        // And the refused rule claims nothing: every facet on the cell now comes from priority 6's
        // dxf 4, and priority 3's italic and colour are gone rather than merely outranked.
        refused.ClaimedBy("A1").ShouldBe(
        [
            (CfFacet.FontStrike, 6),
            (CfFacet.FontUnderline, 6),
            (CfFacet.BorderRight, 6),
            (CfFacet.BorderTop, 6),
            (CfFacet.BorderBottom, 6),
        ]);

        // The report says so once, against the refused rule's own kind — a containsBlanks, not a
        // data bar (FS-04's registry table, through CfFeatures).
        refused.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(1);
        refused.Feature(Features.F_CF_Blanks, FeatureStatus.Unsupported).ShouldNotBeNull();
    }

    [Fact]
    public void A_refused_dataBar_rule_hands_the_one_per_kind_slot_to_the_rule_below_it()
    {
        // §3 step 5 gives a cell at most one data bar, "the first matching rule of each kind in
        // priority order". A refusal that nulled the report but kept the DataBarSpec would leave the
        // refused rule holding that slot and silently suppress the well-formed bar underneath — the
        // one way "rule not applied" can go wrong without any assertion on the rule record noticing.
        // B3 holds 10; the fixture's two bars disagree about @showValue on purpose, so the flip is
        // visible in the resolved facets and not only in a priority.
        CfRunResult plain = CfRun.Of(CfFixtureNames.PriorityStop);
        plain.At("B3").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(10);
        plain.At("B3").SuppressTextOps.ShouldBeTrue();

        CfRunResult refused = CfRun.Of(CfFixtureNames.PriorityStop, TwinInjectingMerge.Refusing(priority: 10));

        refused.At("B3").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(12);
        refused.At("B3").DataBar.ShouldNotBeNull().Bar.ShowValue.ShouldBeTrue();
        refused.At("B3").SuppressTextOps.ShouldBeFalse();

        // The refused rule is still in the sorted list and still matches — a pre-pass cannot stop a
        // rule matching, and §3 step 2's order is not a thing §1 is allowed to change.
        refused.MatchedPriorities("B3").ShouldBe([10, 11, 12, 13, 14]);
        refused.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported).ShouldNotBeNull();
    }

    [Fact]
    public void A_merged_x14_attribute_reaches_the_bar_the_cell_renders()
    {
        // The positive path, end to end through the real merge. CfEvaluatorTests already shows the
        // seam can carry a rewritten DataBarSpec to the plan slot, but with a stand-in that rewrites
        // it directly; this is §1's own override arriving there — an x14 @maxLength the classic
        // element never stated, on the bar B3 actually renders.
        CfRun.Of(CfFixtureNames.PriorityStop).At("B3").DataBar.ShouldNotBeNull().Bar.MaxLength.ShouldBe(90);

        CfRunResult merged = CfRun.Of(
            CfFixtureNames.PriorityStop,
            TwinInjectingMerge.Stating(priority: 10, Unstated with { MaxLength = 100 }));

        CfDataBarPlan bar = merged.At("B3").DataBar.ShouldNotBeNull();
        bar.Rule.Priority.ShouldBe(10);
        bar.Bar.MaxLength.ShouldBe(100);

        // Everything the twin did not state is still the classic element's, so the merge moved one
        // member rather than replacing the spec.
        bar.Bar.MinLength.ShouldBe(10);
        bar.Bar.ShowValue.ShouldBeFalse();
        bar.Bar.Fill.ShouldBe(Rgba.FromRgb(0x638EC6u));

        // Nothing to report: the twin matched, and §1's read list covers everything it holds.
        merged.Count(CfWarnings.UnmatchableTwin).ShouldBe(0);
        merged.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);
    }

    /// <summary>An <c>x14:dataBar</c> stating not one attribute.</summary>
    private static CfDataBarExtension Unstated => new(
        MinLength: null,
        MaxLength: null,
        Border: null,
        Gradient: null,
        Direction: null,
        AxisPosition: null,
        NegativeBarColorSameAsPositive: null,
        NegativeBarBorderColorSameAsPositive: true,
        BorderColor: null,
        NegativeFillColor: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Cfvos: []);

    /// <summary>
    /// Gives one rule of the sheet §1's classic half of the twin key and hands the real
    /// <see cref="CfTwinMerge"/> a carrier that agrees on both halves.
    /// </summary>
    /// <remarks>
    /// The rule is named by <c>@priority</c>, which <c>CF/priority-stop</c> makes unique for every
    /// rule this file touches. The carrier's <c>xm:sqref</c> is the rule's own <c>Ranges</c>, so
    /// §1's range half agrees by construction — <see cref="CfTwinKeyTests"/> owns whether it should,
    /// and this file owns what happens once it does.
    /// </remarks>
    private sealed class TwinInjectingMerge : ICfTwinMerge
    {
        private readonly int _priority;
        private readonly CfDataBarExtension? _bar;
        private readonly CfUnreadX14Content _unread;

        private TwinInjectingMerge(int priority, CfDataBarExtension? bar, CfUnreadX14Content unread)
        {
            _priority = priority;
            _bar = bar;
            _unread = unread;
        }

        /// <summary>A twin holding content §1's read list does not name — the W2501 path.</summary>
        /// <param name="priority">The rule to key it to.</param>
        /// <returns>The pre-pass.</returns>
        internal static TwinInjectingMerge Refusing(int priority) => new(priority, bar: null, unread: CfUnreadX14Content.Other);

        /// <summary>A twin stating the <c>x14:dataBar</c> given, and nothing §1 does not read.</summary>
        /// <param name="priority">The rule to key it to.</param>
        /// <param name="bar">The x14 half.</param>
        /// <returns>The pre-pass.</returns>
        internal static TwinInjectingMerge Stating(int priority, CfDataBarExtension bar) =>
            new(priority, bar, unread: CfUnreadX14Content.None);

        public IReadOnlyList<CfRule> Merge(
            IReadOnlyList<CfRule> rules,
            IReadOnlyList<CfRuleExtension> twins,
            string sheetName,
            ReportBuilder report)
        {
            // The fixture states no extLst of its own, so nothing here is being displaced — and if
            // it ever gains one, this fails rather than quietly dropping the file's own carriers.
            twins.ShouldBeEmpty();

            CfRule target = rules.Where(rule => rule.Priority == _priority).ToList().ShouldHaveSingleItem();
            CfRule[] keyed =
            [
                .. rules.Select(rule => rule.Priority == _priority ? rule with { TwinId = InjectedId } : rule),
            ];

            var carrier = new CfRuleExtension(
                Id: InjectedId,
                Type: target.Type,
                Ranges: target.Ranges,
                DataBar: _bar,
                UnreadContent: _unread);

            return CfTwinMerge.Instance.Merge(keyed, [carrier], sheetName, report);
        }
    }
}
