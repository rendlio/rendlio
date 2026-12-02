using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>CF/cfvo-formula</c> — FS-04 §4's <b>`formula` cfvo</b> on each of the three rule types that
/// reads a threshold, the x14 <c>xm:f</c> twin desktop Excel writes beside the classic carrier, and
/// Open 44's relative reference.
/// </summary>
/// <remarks>
/// <para><b>This is a pre-implementation guard, and it says so rather than pretending otherwise.</b>
/// §4 as amended evaluates a non-literal <c>formula</c> cfvo once per rule, at §5.11's origin; no
/// engine is integrated here, so every rule in this workbook is refused before the engine is asked
/// and what this class pins is that refusal. No test is skipped: a skipped test records nothing,
/// where a green one that asserts today's answer turns red the moment the answer moves.</para>
/// <para><b>The expectation moves twice, and the two moves belong to two different phases.</b> At
/// the layout child that hands a threshold to an engine (RE-1153 phase 3d) the refusal's
/// <em>reason</em> changes for the three blocks whose thresholds are absolute and nothing else does:
/// that child depends on neither the native adapter nor the profile certification, so at its merge
/// point there is no native library and <c>scopes.formatting</c> of
/// <c>spec/recalc-profile-v1.yaml</c> is empty — every one of them still refuses at preflight, with
/// <b>W2502</b> once per rule and the cfvo identified as §4 states. The resolved thresholds become
/// assertable there against an <b>injected fake</b> that looks them up in
/// <see cref="The_helper_block_records_the_value_Excel_computed_for_every_threshold"/>'s block and
/// never parses or computes a formula. At programme acceptance (phase 3f) the three render from the
/// helper block's numbers. Anything that needs the native library present belongs in the native
/// lane, never in a <c>rendlio.sln</c> assembly.</para>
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

    /// <summary>The twinned bar's two thresholds, as <b>both</b> of its carriers spell them.</summary>
    private const string BarMinFormula = "$B$1";

    private const string BarMaxFormula = "MAX($A$2:$A$20)/2";

    /// <summary>
    /// W2501's subject and the block it is located on, for each of the sheet's six refusals in
    /// document order — all six §4's own, cfvo by cfvo.
    /// </summary>
    /// <remarks>
    /// The range is carried beside the subject because the subject alone does not identify a rule:
    /// three of the six read <c>cfvo 2 (formula)</c>, and a warning attributed to the wrong rule
    /// would still match a list that held positions only. A field rather than an array written at
    /// the call site because CA1861 is on.
    /// </remarks>
    private static readonly (string Subject, string Range)[] RefusalsInDocumentOrder =
    [
        ("cfvo 1 (formula)", TwinnedBarRange),
        ("cfvo 2 (formula)", TwinnedBarRange),
        ("cfvo 2 (formula)", "D2:D10"),
        ("cfvo 2 (formula)", "E2:E10"),
        ("cfvo 3 (formula)", "E2:E10"),
        ("cfvo 1 (formula)", "F2:F10"),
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

        // Two W2501s, one per refused cfvo, both located on this block's own range.
        Refusals(run)
            .Where(static warning =>
                string.Equals(warning.Location?.Ref, TwinnedBarRange, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([Refusal("cfvo 1 (formula)"), Refusal("cfvo 2 (formula)")]);

        run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported)
            .Detail
            .ShouldBe(CfCfvo.FormulaDetail);
    }

    [Fact]
    public void Every_refused_cfvo_is_named_by_its_position_among_its_own_rules()
    {
        // §4: W2501's {formula} hole "carries the cfvo's 1-based position among the rule's and its
        // type". The colour scale and the icon set each state `min`/`percent 0` first, so the first
        // cfvo each of them has refused is its second; the twinned bar and Open 44's bar each state
        // their formula first; and the icon set states TWO, at positions 2 and 3.
        //
        // Position and not text, even though RE-1177 put the text within reach: FS-04 §4 states
        // that convention — "a threshold is identified by where it sits in the rule … and a cfvo
        // formula is the one construct here that has no operand-shaped spelling".
        //
        // In document order and with each warning's own location, so a warning attributed to the
        // wrong rule is visible twice over.
        Refusals(Run())
            .Select(static warning => $"{warning.Location?.Ref} {warning.Message}")
            .ShouldBe(
            [
                .. RefusalsInDocumentOrder.Select(static row => $"{row.Range} {Refusal(row.Subject)}"),
            ]);
    }

    [Fact]
    public void The_warning_is_once_per_refused_cfvo_and_the_occurrence_is_once_per_rule()
    {
        // A measured asymmetry, recorded rather than tidied. Two of the four rules state two
        // formula cfvos each — the twinned bar and the icon set — and each draws TWO W2501s while
        // counting its `unsupported` occurrence ONCE, so a consumer reading the warning list and a
        // consumer reading the feature list get different numbers for the same file: six against
        // four.
        //
        // Only one of the two cadences is stated anywhere: §5.1 fixes one for a computed OPERAND
        // ("one refusal with one cause to quote") and §5.11 fixes one for W2502 ("once per rule"),
        // and neither reaches a cfvo's W2501 — FS-04 §4 and the Warning-codes table's W2501 row are
        // both silent on it. This test therefore pins what the build does and names the silence; it
        // is NOT evidence that the build is right. RE-1292 owns the §4 sentence that settles it,
        // and whoever writes that sentence should expect to re-point this method rather than to
        // find it already agreeing with them.
        CfRunResult run = Run();

        Refusals(run).Count.ShouldBe(6);

        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported).Count.ShouldBe(1);

        // Two rules of the sheet are data bars — the twinned block C and Open 44's block F, both
        // refused by §4 — and FS-09 §6 aggregates one (id, status) into one entry, so this id
        // counts two and carries whichever detail was recorded first. Both recorded the same one.
        FeatureEntry bars = run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported);
        bars.Count.ShouldBe(2);
        bars.Detail.ShouldBe(CfCfvo.FormulaDetail);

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
            string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal)),
    ];

    /// <summary>W2501's whole message for one subject — the row's template, filled.</summary>
    private static string Refusal(string subject) =>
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
