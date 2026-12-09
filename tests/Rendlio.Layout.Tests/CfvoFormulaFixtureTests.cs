using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>CF/cfvo-formula</c> — FS-04 §4's <b>`formula` cfvo</b> on each of the three rule types that
/// reads a threshold, the x14 <c>xm:f</c> twin desktop Excel writes beside the classic carrier, and
/// Open 44's relative reference.
/// </summary>
/// <remarks>
/// <para><b>The seam is here and the engine behind it is not, which is the state this class now
/// pins.</b> §4 evaluates a non-literal <c>formula</c> cfvo once per rule, at §5.11's origin,
/// through the external engine of FS-11 §2.7. This front hands the threshold over; the adapter that
/// produces an engine and the profile that certifies its functions are two other phases of RE-1153,
/// so at this merge point there is no engine behind the seam. (Phase 3e has since certified
/// <c>scopes.formatting</c>, so the profile is no longer the reason; a run that passes no
/// <c>ICfExpressionEvaluator</c> to <c>CfRun.Of</c> — which is what the refusal assertions below
/// read — leaves <c>CfEvaluator</c> taking <c>CfUnavailableExpressionEvaluator</c>, which is
/// FS-11 §2.7 (g) case 1 and is reason enough. Nothing this assembly reaches probes for a library,
/// so a built shim would not move it either.) Every absolute threshold here therefore refuses at
/// preflight — with <b>W2502</b>, once per rule, carrying the cause and the cfvo's identification as
/// §4 states them. No test is skipped: a skipped test records nothing, where a green one that
/// asserts today's answer turns red the moment the answer moves.</para>
/// <para><b>What an injected fake proves, and what it cannot.</b> The resolved thresholds, the
/// request shape and the budget are asserted against a <see cref="CfFakeExpressionEvaluator"/> that
/// looks values up in
/// <see cref="The_helper_block_records_the_value_Excel_computed_for_every_threshold"/>'s block and
/// never parses or computes a formula. What it cannot prove is that a real engine agrees with that
/// block — that is the certification phase's measurement — and anything needing the native library
/// present belongs in the native lane, never in a <c>rendlio.sln</c> assembly. At programme
/// acceptance the three blocks render from the helper block's numbers.</para>
/// <para><b>Block F is the one that does not move.</b> FS-04 Open 44 refuses a relative-reference
/// threshold <em>before the engine is asked</em>, so no preflight cause exists to name and W2501
/// stays its code at every milestone. Today that makes it indistinguishable from the other three,
/// which is stated here rather than hidden — what makes it its own block is the phase at which the
/// others stop refusing and it does not.</para>
/// <para><b>Block C is §4's too, and since RE-1177 it always was.</b> Its x14 twin carries
/// <c>xm:f</c>, which that front put on FS-01's read list and on <see cref="Cfvo.Formula"/> — so
/// the twin holds nothing §1's read list cannot name, the unread-content path does not fire, and
/// the twin merge runs to completion. §4 then sees the classic pair and refuses it cfvo by cfvo,
/// exactly as it does for the twinless three. Its two carriers state the <em>same</em> two
/// formulas, so §1's "a twin that states its own thresholds" bullet does not fire either: nothing
/// of the file's was replaced, and the <c>approximated</c> occurrence Open 13 owes falls to a twin
/// whose pair differs from the classic one — <c>CF/open-13-x14-cfvo-twin</c>'s <c>Fx</c> sheet,
/// which states carriers that disagree on purpose. What is still Open 13's here is the twin's
/// <c>autoMin</c>/<c>autoMax</c> zero anchor, and that question is not about the formula.</para>
/// </remarks>
public sealed class CfvoFormulaFixtureTests
{
    /// <summary>The first and last row of every block.</summary>
    private const int FirstRow = 2;

    private const int LastRow = 10;

    /// <summary>The row the helper block starts on.</summary>
    private const int HelperRow = 12;

    /// <summary>Block C's range — the twinned bar's, which its two W2501s are located on.</summary>
    private const string TwinnedBarRange = "C2:C10";

    /// <summary>Block D's column — the colour scale's, whose second threshold is a formula.</summary>
    private const string ScaleColumn = "D";

    /// <summary>Block D's range, which is also FS-04 §5.11's origin's column and every entry's location.</summary>
    private const string ScaleRange = $"{ScaleColumn}2:{ScaleColumn}10";

    /// <summary>Block E's column — the icon set's, whose second and third thresholds are formulas.</summary>
    /// <remarks>
    /// The one block on this sheet that states two <c>formula</c> cfvos and carries no x14 twin, so
    /// a rule can be driven into <em>both</em> of §4's W2502 outcomes at once without the twin merge
    /// taking part in what is being asserted.
    /// </remarks>
    private const string IconColumn = "E";

    /// <summary>Block E's range, which is its origin's column and every entry's location.</summary>
    private const string IconRange = $"{IconColumn}2:{IconColumn}10";

    /// <summary>The twinned bar's two thresholds, as <b>both</b> of its carriers spell them.</summary>
    private const string BarMinFormula = "$B$1";

    private const string BarMaxFormula = "MAX($A$2:$A$20)/2";

    /// <summary>
    /// W2502's subject and the block it is located on, for each of the sheet's three preflight
    /// refusals in document order — <b>once per rule</b>, which is the cadence §4 states for that
    /// code ("a formula §5.11's preflight refuses is W2502, once per rule").
    /// </summary>
    /// <remarks>
    /// Three rows and not five: blocks <c>C</c> and <c>E</c> each state two <c>formula</c> cfvos,
    /// and each owes one warning naming the first. Block <c>F</c> is not here at all — Open 44
    /// refuses it before the engine is asked, so it keeps W2501 and is asserted separately. The range
    /// is carried beside the subject because the subject alone does not identify a rule: two of the
    /// three read <c>cfvo 2 (formula)</c>, and a warning attributed to the wrong rule would still
    /// match a list that held positions only. A field rather than an array written at the call site
    /// because CA1861 is on.
    /// </remarks>
    private static readonly (string Subject, string Range)[] RefusalsInDocumentOrder =
    [
        ("cfvo 1 (formula)", TwinnedBarRange),
        ("cfvo 2 (formula)", "D2:D10"),
        ("cfvo 2 (formula)", "E2:E10"),
    ];

    /// <summary>The three CF ids this sheet's refusals are counted against.</summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] RefusedFeatureIds =
        [Features.F_CF_ColorScale, Features.F_CF_IconSet, Features.F_CF_DataBar];

    /// <summary>
    /// Each block's column and the step its own domain climbs by. The colour scale climbs by 3
    /// where the other three climb by 2, so a rule's statistics taken over the wrong column land on
    /// a different maximum rather than on the same one.
    /// </summary>
    /// <remarks>A field rather than a collection written at the call site because CA1861 is on.</remarks>
    private static readonly (string Column, int Step)[] BlockSteps = [("C", 2), ("D", 3), ("E", 2), ("F", 2)];

    [Fact]
    public void The_workbook_states_four_rules_one_per_threshold_carrier()
    {
        CfRunResult run = Run();

        run.Rules.Count.ShouldBe(4);
        run.Rules.Select(static rule => rule.Type)
            .ShouldBe([CfRuleType.DataBar, CfRuleType.ColorScale, CfRuleType.IconSet, CfRuleType.DataBar]);

        // One rule per column, so a refusal names the rule that drew it.
        foreach (CfRule rule in run.Rules)
        {
            CellRange range = rule.Ranges.ToList().ShouldHaveSingleItem();
            range.From.Row1.ShouldBe(FirstRow);
            range.To.Row1.ShouldBe(LastRow);
            range.From.Col1.ShouldBe(range.To.Col1);
        }
    }

    [Fact]
    public void The_three_twinless_rules_state_a_formula_cfvo_this_build_cannot_resolve()
    {
        // §4 splits a `formula` cfvo by its @val: "text that parses as a bare numeric literal is
        // that number and nothing is evaluated. Anything else is a formula." Since RE-1177 §2's
        // Cfvo holds both halves of that split — the parsed number on Val, the text on Formula —
        // so a formula @val arrives as a null Val beside the characters the file wrote, which is
        // exactly the shape §4 refuses today and the shape phase 3d will hand to an engine.
        CfRunResult run = RunWithoutTwinMerge();

        Cfvo scaleMid = run.Rules[1].ColorScale.ShouldNotBeNull().Cfvos[1];
        scaleMid.Type.ShouldBe(CfvoType.Formula);
        scaleMid.Val.ShouldBeNull();
        scaleMid.Formula.ShouldBe("$B$1*3");

        IReadOnlyList<Cfvo> icons = run.Rules[2].IconSet.ShouldNotBeNull().Cfvos;
        icons.Count.ShouldBe(3);
        icons[0].Type.ShouldBe(CfvoType.Percent);
        icons[0].Val.ShouldBe(0d);
        icons[0].Formula.ShouldBeNull("§2 populates exactly one of Val and Formula, never both");
        icons[1].Type.ShouldBe(CfvoType.Formula);
        icons[1].Formula.ShouldBe("$B$1");
        icons[2].Type.ShouldBe(CfvoType.Formula);
        icons[2].Formula.ShouldBe("$B$1*2");

        // Open 44's block: a formula cfvo whose text is a relative reference, beside a plain `max`.
        DataBarSpec open44 = run.Rules[3].DataBar.ShouldNotBeNull();
        open44.Min.Type.ShouldBe(CfvoType.Formula);
        open44.Min.Val.ShouldBeNull();
        open44.Min.Formula.ShouldBe("A2");
        open44.Max.Type.ShouldBe(CfvoType.Max);
    }

    [Fact]
    public void The_twinned_bar_states_its_thresholds_through_both_carriers()
    {
        // Desktop Excel writes a formula threshold TWICE — the classic `@val` and the twin's
        // `xm:f`. This is that shape, element for element (the fixture's README quotes what Excel
        // produced). Since RE-1177 FS-01's read list reaches the `xm:f` and §2's Cfvo.Formula holds
        // it, so BOTH carriers arrive carrying the text and the twin carries nothing unread.
        CfRunResult run = RunWithoutTwinMerge();

        DataBarSpec classic = run.Rules[0].DataBar.ShouldNotBeNull();
        new[] { classic.Min, classic.Max }
            .ShouldAllBe(cfvo => cfvo.Type == CfvoType.Formula && cfvo.Val == null);
        classic.Min.Formula.ShouldBe(BarMinFormula);
        classic.Max.Formula.ShouldBe(BarMaxFormula);

        CfRuleExtension twin = run.Sheet.ConditionalFormattingExtensions.ToList().ShouldHaveSingleItem();
        twin.Id.ShouldBe(run.Rules[0].TwinId);
        twin.Type.ShouldBe(CfRuleType.DataBar);
        twin.UnreadContent.ShouldBe(
            CfUnreadX14Content.None,
            "an x14:cfvo's xm:f is on §1's read list since RE-1177, and the twin holds nothing else");

        // The twin's own pair, through the other carrier and stating the same two formulas.
        IReadOnlyList<Cfvo> twinCfvos = twin.DataBar.ShouldNotBeNull().Cfvos;
        twinCfvos.Count.ShouldBe(2);
        twinCfvos.ShouldAllBe(cfvo => cfvo.Type == CfvoType.Formula && cfvo.Val == null);
        twinCfvos[0].Formula.ShouldBe(BarMinFormula);
        twinCfvos[1].Formula.ShouldBe(BarMaxFormula);
    }

    [Fact]
    public void The_twinned_bars_merge_completes_and_section_4_refuses_its_classic_pair()
    {
        // Today's answer for block C, and since RE-1177 it is §4's like every other block's. The
        // twin holds nothing §1's read list cannot name, so the unread-content path does not fire
        // and the merge runs to completion instead of withholding the rule.
        CfRunResult run = Run();

        // That the merge ran is observable, and these two attributes are what make it so. The
        // classic markup states neither length, so it parses to §1's classic defaults — which is
        // what block F, twinless, still carries — and the twin's minLength="0" maxLength="100"
        // are what stand after Override.
        DataBarSpec merged = run.Rules[0].DataBar.ShouldNotBeNull(
            "§4's refusal marks the compiled rule refused; it does not withhold the visual child");
        merged.MinLength.ShouldBe(0);
        merged.MaxLength.ShouldBe(100);
        run.Rules[3].DataBar.ShouldNotBeNull().MinLength.ShouldBe(10, "block F states no twin");

        // ... and Min/Max are untouched by it: Open 13's fallback keeps the CLASSIC pair. Here the
        // twin restated that pair character for character, so §1's "a twin that states its own
        // thresholds" bullet declines nothing and no `approximated` occurrence is owed — asserted
        // rather than left as a silence, because that is the half of Open 13 this fixture is a
        // specimen of.
        merged.Min.Formula.ShouldBe(BarMinFormula);
        merged.Max.Formula.ShouldBe(BarMaxFormula);
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Approximated).ShouldBeFalse();

        // One W2502 for the block's two formula thresholds — §4 raises that code "once per rule", so
        // a rule stating two refused thresholds states one cause, and here that cause is the whole
        // rule's (§5.11) rather than either threshold's.
        Refusals(run)
            .Where(static warning =>
                string.Equals(warning.Location?.Ref, TwinnedBarRange, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([WholeRuleRefusal()]);

        // The aggregate's detail is whichever data bar was recorded first, and block C is: the two
        // bars on this sheet were refused for different reasons — C at preflight, F under Open 44 —
        // and FS-09 §6 keeps one wording per (id, status) and varies the location instead.
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported)
            .Detail
            .ShouldBe(CfCfvo.FormulaRefusedDetail);
    }

    [Fact]
    public void Open_44s_threshold_is_refused_before_the_engine_is_asked_and_keeps_W2501()
    {
        // §4's Open 44 paragraph: "a `formula` cfvo whose text carries any relative reference is
        // refused **before the engine is asked**, with W2501 naming the cfvo, and the rule is not
        // applied." Before, and that word is the whole of why this block does not move with the
        // other three — its code is the same whether an engine is present or not, so a run with an
        // engine and a run without one say the same thing about block F.
        CfRunResult run = Run();

        Open44Refusals(run)
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe([$"F2:F10 {Open44Refusal("cfvo 1 (formula)")}"]);

        // And the engine was never asked about it: an injected fake records every Prepare call, and
        // block F's `A2` is absent from the list while all five absolute thresholds are in it —
        // FS-04 §7's "one prepare call … over each `formula` cfvo (§4)", per formula and not per
        // rule, which is why block C's and block E's second thresholds are there beside their first.
        CfFakeExpressionEvaluator fake =
            new CfFakeExpressionEvaluator().RefusingEverything("engine unavailable: none here");
        Run(fake);

        fake.Prepares.Select(static request => request.FormulaText).ShouldBe(
            [BarMinFormula, BarMaxFormula, "$B$1*3", "$B$1", "$B$1*2"],
            Case.Sensitive);

        fake.Prepares.ShouldNotContain(static request =>
            request.FormulaText.Contains("A2", StringComparison.Ordinal) && request.FormulaText.Length == 2);
    }

    [Fact]
    public void An_unavailable_engine_states_its_cause_alone_at_each_rules_own_location()
    {
        // §5.11 composes {reason} in two shapes and this is the first: "A cause that belongs to the
        // rule as a whole — the engine is unavailable — is stated alone, because naming a construct
        // would suggest the others were fine." Block C states two thresholds and D and E one each
        // that the engine would be asked about; none of them is named, because none of them is why.
        //
        // In document order and with each warning's own location, so a warning attributed to the
        // wrong rule is visible twice over.
        Refusals(Run())
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe(
            [
                .. RefusalsInDocumentOrder.Select(static row => $"{row.Range} {WholeRuleRefusal()}"),
            ]);
    }

    [Fact]
    public void A_cause_belonging_to_one_threshold_names_that_threshold_by_its_position()
    {
        // §5.11's second shape, and the one only a fake can reach until an engine exists: "A cause
        // that belongs to one formula among several names that formula first and then the cause:
        // … `cfvo 2 (formula): defined name 'Scale' could not be evaluated`, where the cfvo's
        // identification is §4's."
        //
        // Position and not text, even though RE-1177 put the text within reach: FS-04 §4 states
        // that convention — "a threshold is identified by where it sits in the rule … and a cfvo
        // formula is the one construct here that has no operand-shaped spelling". The colour scale
        // and the icon set each state `min`/`percent 0` first, so the first cfvo each of them has
        // refused is its second; the twinned bar states its formula first.
        const string cause = "function INDIRECT is outside the formatting profile";

        CfRunResult run = Run(new CfFakeExpressionEvaluator()
            .Refusing(BarMinFormula, cause)
            .Refusing(BarMaxFormula, cause)
            .Refusing("$B$1*3", cause)
            .Refusing("$B$1", cause)
            .Refusing("$B$1*2", cause));

        Refusals(run)
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe(
            [
                .. RefusalsInDocumentOrder.Select(row => $"{row.Range} {Refusal(row.Subject, cause)}"),
            ]);
    }

    [Fact]
    public void The_warning_is_once_per_refused_cfvo_and_the_occurrence_is_once_per_rule()
    {
        // The asymmetry this method recorded is gone, and the change that closed it is the one that
        // moved these refusals onto W2502. §4 states that code's cadence in so many words — "a
        // formula §5.11's preflight refuses is W2502, once per rule" — where it stated none at all
        // for a cfvo's W2501, so the two rules stating two formula thresholds each (the twinned bar
        // and the icon set) now draw ONE warning apiece and count ONE occurrence apiece: four
        // warnings against four occurrences for the sheet, three of them W2502 and one W2501.
        //
        // What is NOT closed is W2501's own cadence, and this file no longer reaches it: block F is
        // the sheet's only W2501 and it states one relative threshold. RE-1292 still owns the §4
        // sentence, and what it has to settle is now a shape no committed fixture states.
        CfRunResult run = Run();

        Refusals(run).Count.ShouldBe(3);
        Open44Refusals(run).Count.ShouldBe(1);

        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported).Count.ShouldBe(1);

        // Two rules of the sheet are data bars — the twinned block C and Open 44's block F, both
        // refused by §4 — and FS-09 §6 aggregates one (id, status) into one entry, so this id
        // counts two and carries whichever detail was recorded first. They were refused for
        // different reasons and the first is block C's.
        FeatureEntry bars = run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported);
        bars.Count.ShouldBe(2);
        bars.Detail.ShouldBe(CfCfvo.FormulaRefusedDetail);

        foreach (string id in RefusedFeatureIds)
        {
            run.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem()
                .Status
                .ShouldBe(FeatureStatus.Unsupported, id);
        }

        // No CF id is counted `rendered` or `approximated`: those two statuses are what a rule that
        // ran would claim, and none of these ran. The F-PARSE-* and F-STY-* entries the same run
        // records are other modules' and are deliberately not asserted here.
        run.Features.ShouldNotContain(entry =>
            entry.Id.StartsWith("F-CF-", StringComparison.Ordinal)
            && entry.Status != FeatureStatus.Unsupported);
    }

    [Fact]
    public void No_rule_claims_a_facet_and_none_of_the_four_is_even_a_candidate()
    {
        // The half a warning cannot state, over every cell of every block — so a rule that refused
        // its threshold and painted anyway cannot hide in the middle of a column.
        //
        // Empty on BOTH counts, which is §4's disposition and not §1's, and the difference is worth
        // keeping in view because this sheet used to show one of each. §4 settles a refusal before
        // any cell and marks the compiled rule refused, so the rule never becomes a candidate at
        // all. §1's pre-pass cannot do that — it runs before the sort, so a rule it refuses keeps
        // its place and still matches, and what it is denied is everything a match would produce.
        // Since RE-1177 no rule on this sheet takes §1's path, so nothing here matches; that shape
        // is asserted where it lives, in CfTwinMergeEffectTests.
        CfRunResult run = Run();

        for (int column = 3; column <= 6; column++)
        {
            for (int row = FirstRow; row <= LastRow; row++)
            {
                string reference = $"{(char)('A' + column - 1)}{row}";
                CfResolvedFacets resolved = run.At(reference);

                resolved.Claims.ShouldBeEmpty(reference);
                resolved.Matched.ShouldBeEmpty(reference);
            }
        }
    }

    [Fact]
    public void The_helper_block_records_the_value_Excel_computed_for_every_threshold()
    {
        // THE load-bearing assertion of this file. These six numbers are what phase 3d's injected
        // fake serves, what phases 2a-ii and 3e measure engine parity against, and what phase 3f
        // compares a rendered bar, ramp and icon walk to. All three would agree about the wrong
        // thing if one of them drifted, and nothing else in the tree would notice.
        CfRunResult run = Run();

        // The twinned bar's two thresholds: $B$1 and MAX($A$2:$A$20)/2.
        Helper(run, "C", HelperRow).ShouldBe(4d);
        Helper(run, "C", HelperRow + 1).ShouldBe(9.5d);

        // The colour scale's midpoint, $B$1*3 — outside the bar's own domain, so a threshold read
        // against the wrong rule lands somewhere visible.
        Helper(run, "D", HelperRow).ShouldBe(12d);

        // The icon set's two thresholds, $B$1 and $B$1*2.
        Helper(run, "E", HelperRow).ShouldBe(4d);
        Helper(run, "E", HelperRow + 1).ShouldBe(8d);

        // What Open 44's relative reference takes AT §5.11's origin — the reading its probe has to
        // separate from one threshold per cell.
        Helper(run, "F", HelperRow).ShouldBe(1d);
    }

    [Fact]
    public void An_accepted_threshold_is_resolved_once_at_the_origin_and_reaches_the_scale()
    {
        // §4, with the seam filled: "this module prepares it once per rule and evaluates it **once**,
        // at §5.11's origin … The engine's typed result then enters the resolution above exactly as a
        // `num` cfvo of that value would."
        //
        // Every number the fake serves comes out of the helper block above — Excel's own arithmetic
        // over this workbook's own sources — so what is asserted is that the resolved threshold
        // reaches §5.9's bar geometry and §5.10's walk, not that this assembly can compute `$B$1*3`.
        CfRunResult source = Run();
        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator()
            .AnsweringAtOrigin(BarMinFormula, new CellValue.Number(Helper(source, "C", HelperRow)))
            .AnsweringAtOrigin(BarMaxFormula, new CellValue.Number(Helper(source, "C", HelperRow + 1)))
            .AnsweringAtOrigin("$B$1*3", new CellValue.Number(Helper(source, "D", HelperRow)))
            .AnsweringAtOrigin("$B$1*2", new CellValue.Number(Helper(source, "E", HelperRow + 1)));

        CfRunResult run = Run(fake);

        // Once per rule, and at the rule's own origin — each block's top-left, not a shared one.
        fake.Evaluations.Select(static request => $"{request.FormulaText}").ShouldBe(
            [BarMinFormula, BarMaxFormula, "$B$1*3", BarMinFormula, "$B$1*2"],
            Case.Sensitive);
        fake.Evaluations.ShouldAllBe(static request => request.Cells.Count == 1);
        fake.Evaluations.Select(static request => request.Cells[0]).ShouldBe(
            [.. fake.Evaluations.Select(static request => request.Origin)]);

        // The three rules are applied now, and their thresholds are the helper block's numbers. The
        // bar is read through §5.9's own `u(v)`: at barMin the fraction is 0 and at barMax it is 1,
        // which is the pair of readings a threshold off by anything at all moves.
        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(0);
        run.Feature(Features.F_CF_CfvoFormula, FeatureStatus.Rendered).Count.ShouldBe(3);

        DataBarSpec bar = run.Rules[0].DataBar.ShouldNotBeNull();
        (double Min, double Max) bounds =
            CfDataBar.Bounds(bar, run.Evaluator.StatisticsFor(run.Rules[0]), Prepared(run, 0)).ShouldNotBeNull();

        bounds.Min.ShouldBe(4d);
        bounds.Max.ShouldBe(9.5d);

        // The colour scale's midpoint reaches §5.8's ramp: the colour AT the midpoint is the middle
        // stop itself, which is what a ramp built on 12 gives and a ramp built on anything else does
        // not.
        run.ScaleFill("D6").ShouldBe(run.Rules[1].ColorScale.ShouldNotBeNull().Colors[1]);
    }

    [Fact]
    public void Open_44s_block_is_still_refused_when_every_other_threshold_resolves()
    {
        // The separation this fixture exists to make, now that it can be made: three blocks resolve
        // and block F does not, in one run. Open 44 refuses it before the engine is asked, so an
        // engine that answers everything changes nothing about it.
        CfRunResult run = Run(new CfFakeExpressionEvaluator().Defaulting(new CellValue.Number(4)));

        Open44Refusals(run)
            .Select(static warning => warning.Location?.Ref)
            .ShouldBe(["F2:F10"]);

        run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported).Detail.ShouldBe(CfCfvo.FormulaDetail);
    }

    [Fact]
    public void A_threshold_that_answers_with_something_other_than_a_number_is_W2505s()
    {
        // §4: "A result that is not a Number is **W2505**, with `{detail}` naming the cfvo as below
        // and then `formula result is not a number`, and the rule is not applied."
        CfRunResult run = Run(new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Text(RichText.Plain("four"))));

        run.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.MalformedCfvo, StringComparison.Ordinal))
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe(
            [
                "C2:C10 Malformed cfvo (cfvo 1 (formula): formula result is not a number); rule not applied",
                "C2:C10 Malformed cfvo (cfvo 2 (formula): formula result is not a number); rule not applied",
                "D2:D10 Malformed cfvo (cfvo 2 (formula): formula result is not a number); rule not applied",
                "E2:E10 Malformed cfvo (cfvo 2 (formula): formula result is not a number); rule not applied",
                "E2:E10 Malformed cfvo (cfvo 3 (formula): formula result is not a number); rule not applied",
            ]);

        // W2505's cadence is per value object and stays that way — §4 states "once per rule" for
        // W2502 alone, and this is not that code. The occurrence is still one per rule.
        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported)
            .Detail.ShouldBe(CfCfvo.FormulaNotNumericDetail);
    }

    [Fact]
    public void An_engine_fault_while_a_threshold_resolves_is_W2502_and_not_the_non_numeric_arm()
    {
        // §4's third outcome for an asked threshold, and the one the section had not stated: FS-11
        // §2.7 (g) case 2's fault. It answers for NO cell, which is indistinguishable at the return
        // from a non-answer — so before the seam carried the refusal out, this fell into the arm
        // above and the run printed W2505 "formula result is not a number" and an `unsupported`
        // detail about the user's file, for an engine that had answered nothing at all. Both
        // sentences were false, and this is the pair of assertions that keeps them from returning.
        const string cause = "defined name 'Scale' could not be evaluated";

        // Read off the file rather than typed here: the block's threshold is the fixture's, and a
        // formula edited in the workbook without this test moving would otherwise fault nothing and
        // assert the absence of a warning that was never going to be raised.
        string threshold = Run().Rules[1].ColorScale.ShouldNotBeNull().Cfvos[1].Formula.ShouldNotBeNull();

        CfRunResult run = Run(new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Number(4))
            .FaultingAt(threshold, A1.Parse($"{ScaleColumn}{FirstRow}"), cause));

        // W2502, at the rule's own location, carrying the fault's cause — and stated ALONE rather
        // than after the cfvo's identification, because (g) case 2 makes a fault "a fact about the
        // rule rather than about the cells it was asked about", which is §5.11's whole-rule shape.
        Refusals(run)
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe([$"{ScaleRange} {WholeRuleRefusal(cause)}"]);

        // And NOT W2505. The other two blocks resolve on the same run — the fake answers 4 for
        // every threshold it is not faulting — so this is a sheet where the non-numeric arm is
        // reachable and simply was not taken.
        run.Warnings
            .Select(static warning => warning.Code)
            .ShouldNotContain(CfWarnings.MalformedCfvo);

        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported)
            .Detail.ShouldBe(CfCfvo.FormulaFaultedDetail);

        // The occurrence is filed under the RULE's own kind, which is what §4 declines to give a
        // cfvo a feature of its own for — and which the two-armed seam FS-04 §5.11's later moment
        // posts through could not spell.
        run.HasFeature(Features.F_CF_Expression, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void A_rule_whose_preflight_refused_one_threshold_and_faulted_on_another_owes_one_warning()
    {
        // §4 fixes W2502's cadence on the CODE — "a formula §5.11's preflight refuses is W2502,
        // once per rule" — and the fault is that same code at a later moment, so a rule that
        // reaches both outcomes still owes the report one warning. The icon set is the block that
        // can state both: two `formula` cfvos, no twin, refused at cfvo 2 and faulted at cfvo 3.
        const string preflight = "function INDIRECT is outside the formatting profile";
        const string fault = "engine fault: shim returned ERR_INTERNAL";

        IReadOnlyList<Cfvo> icons = Run().Rules[2].IconSet.ShouldNotBeNull().Cfvos;
        string refused = icons[1].Formula.ShouldNotBeNull();
        string faulted = icons[2].Formula.ShouldNotBeNull();

        CfRunResult run = Run(new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Number(4))
            .Refusing(refused, preflight)
            .FaultingAt(faulted, A1.Parse($"{IconColumn}{FirstRow}"), fault));

        // One W2502 for the icon set, quoting the FIRST cause — the preflight's, with the cfvo
        // identification §4 gives one, because that cause belongs to one threshold among several.
        // The fault that followed states no second cause: §5.1 puts it in so many words, "a rule
        // stating two unevaluable operands is one refusal with one cause to quote, not two".
        Refusals(run)
            .Where(static warning => string.Equals(warning.Location?.Ref, IconRange, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([Refusal("cfvo 2 (formula)", preflight)]);

        // And the fault's own cause is nowhere on the report, which is the half a deleted
        // once-per-rule guard would restore as a second warning about one rule.
        run.Warnings.ShouldNotContain(warning =>
            warning.Message.Contains(fault, StringComparison.Ordinal));

        // The occurrence follows the same order: the first outcome is what the detail describes.
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported)
            .Detail.ShouldBe(CfCfvo.FormulaRefusedDetail);
    }

    [Fact]
    public void A_fault_on_the_first_threshold_silences_the_preflight_refusal_of_the_second_too()
    {
        // The same rule with the two outcomes the other way round, and the direction that says the
        // fault holds §4's latch rather than merely respecting one the preflight had set. Reading
        // the cadence off `Refused` alone would leave this run with TWO W2502s about one rule — the
        // fault's, then the preflight's — which is exactly what §4 forbids and what no assertion
        // caught before this one.
        const string fault = "engine fault: shim returned ERR_INTERNAL";
        const string preflight = "function INDIRECT is outside the formatting profile";

        IReadOnlyList<Cfvo> icons = Run().Rules[2].IconSet.ShouldNotBeNull().Cfvos;
        string faulted = icons[1].Formula.ShouldNotBeNull();
        string refused = icons[2].Formula.ShouldNotBeNull();

        CfRunResult run = Run(new CfFakeExpressionEvaluator()
            .Defaulting(new CellValue.Number(4))
            .FaultingAt(faulted, A1.Parse($"{IconColumn}{FirstRow}"), fault)
            .Refusing(refused, preflight));

        // The sheet's only W2502, and it is the icon set's: the fake answers 4 for every other
        // threshold, so blocks C and D resolve and the count below is a statement about this rule
        // rather than a filter that happened to match one entry.
        Refusals(run)
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe([$"{IconRange} {WholeRuleRefusal(fault)}"]);

        run.Warnings.ShouldNotContain(warning =>
            warning.Message.Contains(preflight, StringComparison.Ordinal));

        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported)
            .Detail.ShouldBe(CfCfvo.FormulaFaultedDetail);
    }

    [Fact]
    public void The_max_the_bars_upper_threshold_is_taken_over_is_the_column_the_formula_names()
    {
        // What makes 9.5 a reading of `MAX($A$2:$A$20)/2` rather than a number in a cell: the
        // source column is 1…19, its maximum is 19, and half of that is the helper's value. Checked
        // against the workbook's own cells so a source edited without the helper reddens here.
        CfRunResult run = Run();

        IReadOnlyList<double> sources =
        [
            .. Enumerable.Range(FirstRow, 19).Select(row => Helper(run, "A", row)),
        ];

        sources.ShouldBe([.. Enumerable.Range(1, 19).Select(static value => (double)value)]);
        (sources.Max() / 2).ShouldBe(Helper(run, "C", HelperRow + 1));
    }

    [Fact]
    public void Each_blocks_own_domain_is_the_column_of_values_the_README_states()
    {
        // The other half of the fixture, and the half no assertion reached. Every claim above is
        // about a THRESHOLD or a refusal, and a refusal is settled before any cell is read — so all
        // of them would stay green over four columns of zeroes, and the workbook would have stopped
        // being able to show a bar, a ramp or an icon walk at phase 3f without anything saying so.
        // The byte pin does not cover it: `FixtureRegeneration` compares the package to the
        // generator, so a generator edit plus a regeneration moves both sides together.
        CfRunResult run = Run();

        run.Rules.Count.ShouldBe(BlockSteps.Length);

        foreach ((string column, int step) in BlockSteps)
        {
            Domain(run, column)
                .ShouldBe(
                    [.. Enumerable.Range(0, LastRow - FirstRow + 1).Select(offset => (double)(offset * step))],
                    customMessage: column);
        }

        // `MAX($A$2:$A$20)/2` is 9.5 on purpose — not an integer, and not a value any cell in any
        // rule's own range holds — so a threshold read off the wrong column, or rounded, lands
        // somewhere visible instead of on a domain value. That is a claim about these four columns
        // together, so it is asserted over them together.
        BlockSteps
            .SelectMany(block => Domain(run, block.Column))
            .ShouldNotContain(Helper(run, "C", HelperRow + 1));

        // The source every `$B$1` threshold in the sheet reads, which is why 4, 8 and 12 are the
        // helper block's numbers rather than three unrelated ones.
        Helper(run, "B", 1).ShouldBe(4d);
    }

    [Fact]
    public void The_helper_rows_are_outside_every_rules_range()
    {
        // A helper value inside a rule's @sqref would take part in that rule's own statistics —
        // §4 computes min/max/percentile over the union of the rule's ranges — and the fixture
        // would then be measuring its own scaffolding.
        CfRunResult run = Run();

        foreach (CfRule rule in run.Rules)
        {
            foreach (CellRange range in rule.Ranges)
            {
                range.To.Row1.ShouldBeLessThan(HelperRow);
            }
        }
    }

    // -------------------------------------------------------------------------------------------

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.CfvoFormula);

    /// <summary>The same fixture with an evaluator injected — FS-04 §5.11's seam under a fake.</summary>
    /// <param name="expressions">The stand-in engine.</param>
    /// <returns>The outcome.</returns>
    private static CfRunResult Run(ICfExpressionEvaluator expressions) =>
        CfRun.Of(CfFixtureNames.CfvoFormula, expressions: expressions);

    /// <summary>One rule's prepared slot — the resolved <c>formula</c> thresholds §4 put on it.</summary>
    /// <param name="run">The outcome.</param>
    /// <param name="at">The rule's index in FS-04 §3 step 2's order.</param>
    /// <returns>The slot.</returns>
    private static CfPreparedRule Prepared(CfRunResult run, int at) => run.Evaluator.Compiled[at].Prepared;

    /// <summary>
    /// The same fixture with FS-04 §1's pre-pass stood down, so the classic markup can be read as
    /// the file states it — separately from the twin, whose pair states the same two formulas and
    /// whose attributes the merge does apply.
    /// </summary>
    private static CfRunResult RunWithoutTwinMerge() =>
        CfRun.Of(CfFixtureNames.CfvoFormula, twinMerge: new NoTwinMerge());

    private static IReadOnlyList<ReportWarning> Refusals(CfRunResult run) =>
    [
        .. run.Warnings.Where(static warning =>
            string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal)),
    ];

    /// <summary>W2501's warnings — Open 44's, and after this front nothing else's on this sheet.</summary>
    private static IReadOnlyList<ReportWarning> Open44Refusals(CfRunResult run) =>
    [
        .. run.Warnings.Where(static warning =>
            string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal)),
    ];

    /// <summary>W2502's whole message for a cause that belongs to one threshold (§5.11).</summary>
    /// <param name="subject">The cfvo's identification, as §4 spells one.</param>
    /// <param name="cause">The preflight cause.</param>
    /// <returns>The message.</returns>
    private static string Refusal(string subject, string cause) =>
        $"CF expression not evaluated ({subject}: {cause}); rule not applied";

    /// <summary>W2502's whole message for a cause that belongs to the rule as a whole (§5.11).</summary>
    /// <returns>The message.</returns>
    private static string WholeRuleRefusal() => WholeRuleRefusal(CfUnavailableExpressionEvaluator.Reason);

    /// <summary>The same, for a stated cause — FS-11 §2.7 (g)'s two cases both state one.</summary>
    /// <param name="cause">The whole of <c>{reason}</c>, naming no construct.</param>
    /// <returns>The message.</returns>
    private static string WholeRuleRefusal(string cause) =>
        $"CF expression not evaluated ({cause}); rule not applied";

    /// <summary>W2501's whole message for one subject — the row's template, filled.</summary>
    private static string Open44Refusal(string subject) =>
        $"CF rule operand '{subject}' is not a literal or a single-cell reference on "
        + "the rule's own sheet; rule not applied";

    /// <summary>One block's nine subject values, top row first.</summary>
    private static IReadOnlyList<double> Domain(CfRunResult run, string column) =>
    [
        .. Enumerable.Range(FirstRow, LastRow - FirstRow + 1).Select(row => Helper(run, column, row)),
    ];

    /// <summary>One cell's cached value, by A1 column letter and row.</summary>
    private static double Helper(CfRunResult run, string column, int row)
    {
        CellRef reference = A1.Parse($"{column}{row}");
        return run.Sheet.Rows
            .Where(candidate => candidate.Index1 == reference.Row1)
            .SelectMany(static candidate => candidate.Cells)
            .Where(cell => cell.Ref.Col1 == reference.Col1)
            .ToList()
            .ShouldHaveSingleItem()
            .Value
            .ShouldBeOfType<CellValue.Number>()
            .Value;
    }

    /// <summary>FS-04 §1's pre-pass, stood down — every rule passes through unchanged.</summary>
    private sealed class NoTwinMerge : ICfTwinMerge
    {
        public IReadOnlyList<CfRule> Merge(
            IReadOnlyList<CfRule> rules,
            IReadOnlyList<CfRuleExtension> extensions,
            string sheetName,
            ReportBuilder report) => rules;
    }
}
