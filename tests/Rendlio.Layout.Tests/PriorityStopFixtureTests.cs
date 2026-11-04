using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/priority-stop</c> — FS-04 §3 asserted against the committed bytes: rule
/// collection and the priority sort (steps 1–2), the per-cell candidate walk and
/// <c>stopIfTrue</c> (steps 3–4), the one-per-kind claiming of step 5 with §3.4's exception, step
/// 6's unresolvable <c>@dxfId</c>, and the merged-cell anchor.
/// </summary>
public sealed class PriorityStopFixtureTests
{
    [Fact]
    public void Every_block_of_the_sheet_lands_in_one_list_sorted_by_ascending_priority()
    {
        // §3 steps 1–2. The fixture's seven blocks state their priorities out of order and
        // interleaved across blocks, so a collector that concatenated them would come back
        // 1, 2, 7, 3, 6, 2, 4, … — the shape a per-block walk produces and this rules out.
        Run().Rules.Select(static rule => rule.Priority).ShouldBe(
            [1, 2, 2, 3, 4, 6, 7, 10, 11, 12, 13, 14, 20, 21, 22, 30, 31, 40, 41]);
    }

    [Fact]
    public void Rules_tied_on_priority_keep_document_order()
    {
        // §3 step 2: "ties by document order". Two rules state priority 2 — the first block's,
        // which claims dxf 1, and the third block's, which claims dxf 0. A sort that was not
        // stable, or that broke the tie on anything else, swaps them.
        Run().Rules.Where(static rule => rule.Priority == 2).Select(static rule => rule.DxfId).ShouldBe([1, 0]);
    }

    [Fact]
    public void A_cells_candidates_are_the_sorted_rules_whose_range_contains_it()
    {
        // §3 step 3. Column A is covered by the first three blocks and by nothing else, so the
        // candidate list is a strict prefix of the sheet's — which is what shows the range test
        // runs against the rule's own union rather than against the sheet.
        CfRunResult run = Run();

        run.Evaluator.Candidates(A1.Parse("A5")).Select(static rule => rule.Priority)
            .ShouldBe([1, 2, 2, 3, 4, 6, 7]);
        run.Evaluator.Candidates(A1.Parse("B2")).Select(static rule => rule.Priority)
            .ShouldBe([10, 11, 12, 13, 14]);

        // E1 is inside no block's sqref at all.
        run.Evaluator.Candidates(A1.Parse("E1")).ShouldBeEmpty();
        run.At("E1").IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData("A1")]
    [InlineData("A2")]
    [InlineData("A3")]
    public void A_matching_stopIfTrue_rule_ends_the_walk_for_that_cell(string reference)
    {
        // §3 step 4: "when a rule matches and has stopIfTrue=1, evaluation for C stops after that
        // rule (no later rule may match or claim facets)". A1 is absent, A2 is an empty inline
        // string and A3 is three spaces — all three blank under §5.3 — so the containsBlanks rule
        // at priority 3 matches and the four rules below it never run.
        CfRunResult run = Run();

        run.MatchedPriorities(reference).ShouldBe([3]);
        run.ClaimedBy(reference).ShouldBe([(CfFacet.FontItalic, 3), (CfFacet.FontColor, 3)]);
    }

    [Fact]
    public void A_non_matching_stopIfTrue_rule_truncates_nothing()
    {
        // The other direction of step 4, and the reason the fixture's stopIfTrue rule is a
        // containsBlanks: A5 holds a number, so the same rule is a candidate, does not match, and
        // the four rules below it still run.
        Run().MatchedPriorities("A5").ShouldBe([2, 2, 4, 6]);
    }

    [Fact]
    public void The_first_rule_to_define_a_facet_claims_it_and_later_rules_do_not()
    {
        // §6 step 2: "for each facet its dxf defines: if facet ∉ claimed → record the value and add
        // facet to claimed". Both priority-2 rules define `fill`; the first in document order takes
        // it and the second is left with `font.bold` alone. Asserted with the claiming rule's own
        // @dxfId beside the facet, because both claims are at priority 2 — the priority cannot tell
        // the two apart and the dxf can.
        Run().At("A4").Claims.Select(static claim => (claim.Facet, claim.Rule.DxfId)).ShouldBe(
        [
            (CfFacet.Fill, 1),
            (CfFacet.BorderLeft, 1),
            (CfFacet.FontBold, 0),
            (CfFacet.NumberFormat, 3),
        ]);
    }

    [Fact]
    public void All_eleven_facets_of_FS_04_6_are_reachable_through_the_claim_set()
    {
        // The fixture's five dxfs cover §6's eleven facets exactly once between them, so a facet
        // read off the wrong member of DxfRecord shows up as a missing or a doubled entry rather
        // than hiding behind a second dxf that also claims it. A5 and A4 between them match every
        // one of the five.
        CfRunResult run = Run();

        IEnumerable<CfFacet> facets = run.At("A4").Claims
            .Concat(run.At("A5").Claims)
            .Concat(run.At("A1").Claims)
            .Select(static claim => claim.Facet)
            .Distinct();

        facets.OrderBy(static facet => facet).ShouldBe(Enum.GetValues<CfFacet>());
    }

    [Fact]
    public void A_missing_dxfId_still_stops_the_walk_and_still_claims_nothing()
    {
        // §3 step 6: "dxfId referencing a missing dxf → rule still evaluated for stopIfTrue
        // purposes but applies no formatting; W2504". D1's only two candidates are that rule and
        // one below it that would claim two facets — so a single cell shows both halves: the
        // matched list has one entry, and the claim list has none.
        CfRunResult run = Run();

        run.MatchedPriorities("D1").ShouldBe([30]);
        run.At("D1").Claims.ShouldBeEmpty();
        run.At("D1").AppliesVisibleFormatting.ShouldBeFalse();

        ReportWarning warning = run.Warning(CfWarnings.MissingDxfId);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("CF rule references missing dxfId 99; formatting skipped");
        warning.Location.ShouldBe(ReportLocation.ForCell(CfFixtureNames.PriorityStopSheet, "D1:D2"));
    }

    [Fact]
    public void W2504_is_raised_once_for_the_rule_and_not_once_per_cell_it_matches()
    {
        // The rule's range is D1:D2 and it matches both cells. "CF rule references missing dxfId
        // {id}" is a fact about the rule, so the report owes one entry — evaluating every cell of
        // the sheet must not add a second.
        CfRunResult run = Run();

        run.MatchedPriorities("D1").ShouldBe([30]);
        run.MatchedPriorities("D2").ShouldBe([30]);
        run.Count(CfWarnings.MissingDxfId).ShouldBe(1);
    }

    [Fact]
    public void At_most_one_dataBar_one_iconSet_and_one_colour_scale_fill_reach_a_cell()
    {
        // §3 step 5: "the first matching rule of each kind in priority order wins; later rules of
        // the same kind are ignored for C". Column B carries two dataBars and two colorScales and
        // column C two iconSets, and every one of them matches — which is what the matched list
        // shows and the plan slots deny.
        CfRunResult run = Run();

        run.MatchedPriorities("B2").ShouldBe([10, 11, 12, 13, 14]);
        run.At("B2").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(10);
        run.At("B2").Icon.ShouldBeNull();

        run.MatchedPriorities("C1").ShouldBe([20, 21, 22]);
        run.At("C1").Icon.ShouldNotBeNull().Rule.Priority.ShouldBe(20);
        run.At("C1").DataBar.ShouldBeNull();
    }

    [Fact]
    public void A_matched_colour_scale_claims_the_fill_facet_at_its_own_priority()
    {
        // §6: "a matched colorScale claims the fill facet at its rule's priority". The claim
        // carries no dxf, because §5.8's interpolation is where its colour comes from — and the
        // rule below it, whose dxf defines `fill` as well as `font.bold`, is left with the bold.
        //
        // B2 holds 5 over a min/max scale on B1:B4, whose numbers are 0, 5 and 10 — so f = 0.5
        // between #F8696B and #63BE7B: R 248 + (99−248)/2 = 173.5 → 174, G 105 + (190−105)/2 =
        // 147.5 → 148, B 107 + (123−107)/2 = 115. The colour is asserted here as well as in
        // `ColorScaleFixtureTests` because this is the fixture where a colour scale competes with
        // a dxf for the facet, and a claim that won the facet while carrying the wrong colour
        // would pass every other assertion in this file.
        CfResolvedFacets resolved = Run().At("B2");

        CfFacetClaim fill = resolved.Claim(CfFacet.Fill).ShouldNotBeNull();
        fill.Priority.ShouldBe(11);
        fill.Rule.Type.ShouldBe(CfRuleType.ColorScale);
        fill.Dxf.ShouldBeNull();
        fill.ScaleFill.ShouldBe(Rgba.FromRgb(174, 148, 115));

        resolved.Claims.Select(static claim => (claim.Facet, claim.Priority))
            .ShouldBe([(CfFacet.Fill, 11), (CfFacet.FontBold, 14)]);
    }

    [Fact]
    public void StopIfTrue_on_a_visual_rule_is_ignored()
    {
        // §3.4: "stopIfTrue on colorScale/dataBar/iconSet rules is ignored (ECMA-376 forbids it
        // there)". The second dataBar over B and the first iconSet over C both carry the flag and
        // both match; if either truncated, the rules below them would vanish from the matched list.
        CfRunResult run = Run();

        run.Rules.Where(static rule => rule.StopIfTrue).Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (3, CfRuleType.ContainsBlanks),
            (12, CfRuleType.DataBar),
            (20, CfRuleType.IconSet),
            (30, CfRuleType.NotContainsBlanks),
        ]);

        run.MatchedPriorities("B1").ShouldContain(14);
        run.MatchedPriorities("C2").ShouldContain(22);
    }

    [Fact]
    public void ShowValue_is_read_off_the_bar_and_the_icon_that_won_the_cell()
    {
        // §5.9 and §5.10: "showValue=0 suppresses the cell's TextRun ops". Column B's winning bar
        // states showValue="0" and the bar it beat states "1"; column C's winning icon set states
        // "1" and the set it beat states "0". A flag read off the wrong rule of the pair inverts
        // both answers at once.
        CfRunResult run = Run();

        run.At("B3").DataBar.ShouldNotBeNull().Bar.ShowValue.ShouldBeFalse();
        run.At("B3").SuppressTextOps.ShouldBeTrue();

        run.At("C1").Icon.ShouldNotBeNull().Icons.ShowValue.ShouldBeTrue();
        run.At("C1").SuppressTextOps.ShouldBeFalse();
    }

    [Fact]
    public void A_visual_rule_declines_a_cell_that_holds_no_number()
    {
        // §5.8/§5.9/§5.10 apply to numeric cells only, so B4 and C3 — both empty — match neither
        // the bars nor the icons, and the notContainsBlanks rule beneath each declines them too.
        CfRunResult run = Run();

        run.At("B4").IsEmpty.ShouldBeTrue();
        run.At("C3").IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_merged_region_is_evaluated_against_its_anchor_cells_value()
    {
        // §3: "Merged cells: the rule is evaluated against the anchor cell's cached value". F1:G1
        // is merged and only F1 carries a value, so both cells must answer for the number 7. Read
        // against G1's own absent value instead, the notContainsBlanks rule at priority 40 would
        // decline and the containsBlanks rule at 41 would match — the exact inversion below.
        CfRunResult run = Run();

        run.Sheet.Merges.ShouldBe([new CellRange(new CellRef(1, 6), new CellRef(1, 7))]);

        run.MatchedPriorities("F1").ShouldBe([40]);
        run.MatchedPriorities("G1").ShouldBe([40]);
        run.ClaimedBy("G1").ShouldBe([(CfFacet.Fill, 40), (CfFacet.BorderLeft, 40)]);
    }

    [Fact]
    public void A_fill_or_a_border_makes_a_cell_significant_and_a_font_facet_does_not()
    {
        // FS-03 §4.2(d): "an evaluated CF rule … currently applies a fill, border, icon, or data
        // bar to it". A1 claims two font facets and nothing else, so it is not significant; A4
        // claims a fill; B2 carries a bar; C1 carries an icon.
        CfRunResult run = Run();

        run.At("A1").AppliesVisibleFormatting.ShouldBeFalse();
        run.At("A4").AppliesVisibleFormatting.ShouldBeTrue();
        run.At("B2").AppliesVisibleFormatting.ShouldBeTrue();
        run.At("C1").AppliesVisibleFormatting.ShouldBeTrue();
    }

    [Fact]
    public void The_only_refusals_are_the_expression_rule_and_the_missing_dxf()
    {
        // Everything else in this workbook is representable and evaluated, so nothing else is
        // refused — an `unsupported` entry here would be the first sign that a rule the module
        // claims to handle is quietly being declined instead.
        //
        // The two W2506 beside them are not that: FS-04 §5.9 makes `Gradient` §1's CLASSIC default,
        // so both of this sheet's twinless dataBar rules are drawn as sixteen bands, and that is a
        // documented approximation the module owes the report at the moment it decides (FS-00 §7).
        // The rule is still applied and its bar is still painted, which is what separates
        // `approximated` from the two refusals above.
        CfRunResult run = Run();

        run.Warnings.Select(static warning => warning.Code).OrderBy(static code => code, StringComparer.Ordinal)
            .ShouldBe(
            [
                CfWarnings.ExpressionNeedsRecalc,
                CfWarnings.MissingDxfId,
                CfWarnings.GradientBarBanded,
                CfWarnings.GradientBarBanded,
            ]);

        run.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.HasFeature(Features.F_CF_Pivot, FeatureStatus.Unsupported).ShouldBeFalse();

        // §6's occurrence is one per rule whose dxf §7 composes and which states content — which is
        // every rule this workbook resolves a dxf for, less the two §7 never reads one for: the
        // @dxfId=99 rule above (no record, already W2504) and the expression rule at priority 1,
        // which carries dxf 4 and is never applied. The number is spelt rather than derived,
        // because a rule graded `rendered` for a composition that never happened is exactly what
        // moves it, and a formula over Rules.Count would move with it.
        run.Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Count.ShouldBe(11);
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Approximated).ShouldBeFalse();

        // Once per RULE, so two — the sheet's two dataBars — and not once per cell they cover, nor
        // once for the one that took a cell's slot. §3 step 5's "later rules of the same kind are
        // ignored for C" is a statement about a cell; both rules are in the file and both describe a
        // bar this front bands.
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Approximated).Count.ShouldBe(2);
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.PriorityStop);
}
