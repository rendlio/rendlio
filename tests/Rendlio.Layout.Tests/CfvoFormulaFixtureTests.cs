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
/// <para><b>Block C's refusal is not the one it will eventually be, and not for the reason the other
/// three's is.</b> Its x14 twin carries <c>xm:f</c>, which FS-01's read list reaches but §2's
/// <c>Cfvo</c> cannot hold, so §1's unread-content path refuses the whole rule in the twin merge —
/// before §4 ever looks at the classic pair. That is FS-04 Open 13's and Open 14's territory rather
/// than §4's, and it is asserted as what it is.</para>
/// </remarks>
public sealed class CfvoFormulaFixtureTests
{
    /// <summary>The first and last row of every block.</summary>
    private const int FirstRow = 2;

    private const int LastRow = 10;

    /// <summary>The row the helper block starts on.</summary>
    private const int HelperRow = 12;

    /// <summary>
    /// W2501's subject on each of the sheet's five refusals, in document order: §1's unread-content
    /// path for the twinned bar, then §4's own, cfvo by cfvo.
    /// </summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] RefusalSubjects =
        ["x14:cfRule content", "cfvo 2 (formula)", "cfvo 2 (formula)", "cfvo 3 (formula)", "cfvo 1 (formula)"];

    /// <summary>The three CF ids this sheet's refusals are counted against.</summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] RefusedFeatureIds =
        [Features.F_CF_ColorScale, Features.F_CF_IconSet, Features.F_CF_DataBar];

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
        // that number and nothing is evaluated. Anything else is a formula." §2's Cfvo holds the
        // parsed number and — on this build — nothing else, so a formula @val arrives as a null Val
        // on a Formula-typed cfvo, which is exactly the shape §4 refuses today.
        CfRunResult run = RunWithoutTwinMerge();

        Cfvo scaleMid = run.Rules[1].ColorScale.ShouldNotBeNull().Cfvos[1];
        scaleMid.Type.ShouldBe(CfvoType.Formula);
        scaleMid.Val.ShouldBeNull();

        IReadOnlyList<Cfvo> icons = run.Rules[2].IconSet.ShouldNotBeNull().Cfvos;
        icons.Count.ShouldBe(3);
        icons[0].Type.ShouldBe(CfvoType.Percent);
        icons[0].Val.ShouldBe(0d);
        icons[1].Type.ShouldBe(CfvoType.Formula);
        icons[2].Type.ShouldBe(CfvoType.Formula);

        // Open 44's block: a formula cfvo whose text is a relative reference, beside a plain `max`.
        DataBarSpec open44 = run.Rules[3].DataBar.ShouldNotBeNull();
        open44.Min.Type.ShouldBe(CfvoType.Formula);
        open44.Min.Val.ShouldBeNull();
        open44.Max.Type.ShouldBe(CfvoType.Max);
    }

    [Fact]
    public void The_twinned_bar_states_its_thresholds_through_both_carriers()
    {
        // Desktop Excel writes a formula threshold TWICE — the classic `@val` and the twin's
        // `xm:f`. This is that shape, element for element (the fixture's README quotes what Excel
        // produced). FS-01's read list reaches the `xm:f` and §2's Cfvo cannot hold it, so the twin
        // comes back flagged as carrying unread content rather than with the formula on it.
        CfRunResult run = RunWithoutTwinMerge();

        DataBarSpec classic = run.Rules[0].DataBar.ShouldNotBeNull();
        new[] { classic.Min, classic.Max }
            .ShouldAllBe(cfvo => cfvo.Type == CfvoType.Formula && cfvo.Val == null);

        CfRuleExtension twin = run.Sheet.ConditionalFormattingExtensions.ToList().ShouldHaveSingleItem();
        twin.Id.ShouldBe(run.Rules[0].TwinId);
        twin.Type.ShouldBe(CfRuleType.DataBar);
        twin.CarriesUnreadContent.ShouldBeTrue("the twin's two x14:cfvo elements each carry an xm:f");

        // The twin's own pair is carried unread — FS-04 Open 13's documented fallback, and the
        // reason its probe input exists at all.
        twin.DataBar.ShouldNotBeNull().Cfvos.Count.ShouldBe(2);
    }

    [Fact]
    public void The_twinned_bar_is_refused_by_ones_unread_content_path_before_section_4_sees_it()
    {
        // Today's answer for block C, and it is NOT §4's. §1 routes x14 content its read list
        // cannot hold to W2501 and clears the visual child, so the classic formula pair is never
        // resolved and the refusal's detail names the twin rather than a cfvo. FS-04 Open 13 is the
        // row that moves it; Open 14 is the row about the subject it prints.
        CfRunResult run = Run();

        run.Rules[0].DataBar.ShouldBeNull("§1's unread-content path withholds the visual child");

        ReportWarning warning = Refusals(run)
            .Where(static candidate => candidate.Message.Contains("x14:cfRule content", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        warning.Code.ShouldBe(CfWarnings.OperandNotLiteralOrCellRef);
        warning.Message.ShouldBe(
            "CF rule operand 'x14:cfRule content' is not a literal or a single-cell reference on "
            + "the rule's own sheet; rule not applied");
    }

    [Fact]
    public void Every_refused_cfvo_is_named_by_its_position_among_its_own_rules()
    {
        // §4: W2501's {formula} hole "carries the cfvo's 1-based position among the rule's and its
        // type". The colour scale and the icon set each state `min`/`percent 0` first, so the first
        // cfvo each of them has refused is its second; Open 44's bar states its formula first; and
        // the icon set states TWO, at positions 2 and 3.
        //
        // In document order, so a warning attributed to the wrong rule is visible as an order that
        // does not match the sheet's.
        Refusals(Run()).Select(static warning => warning.Message).ShouldBe(
        [
            .. RefusalSubjects.Select(static subject =>
                    $"CF rule operand '{subject}' is not a literal or a single-cell reference on "
                    + "the rule's own sheet; rule not applied"),
        ]);
    }

    [Fact]
    public void The_warning_is_once_per_refused_cfvo_and_the_occurrence_is_once_per_rule()
    {
        // A measured asymmetry, recorded rather than tidied. The icon set states two formula cfvos
        // and draws TWO W2501s, while its `unsupported` occurrence is counted ONCE — so a consumer
        // reading the warning list and a consumer reading the feature list get different numbers
        // for the same file.
        //
        // Only one of the two is stated anywhere: §5.1 fixes a cadence for a computed OPERAND
        // ("one refusal with one cause to quote") and §5.11 fixes one for W2502 ("once per rule"),
        // and neither reaches a cfvo's W2501 — FS-04 §4 and the Warning-codes table's W2501 row are
        // both silent on it. This test therefore pins what the build does and names the silence; it
        // is NOT evidence that the build is right, and whoever states the cadence in §4 should
        // expect to re-point this method rather than to find it already agreeing with them.
        CfRunResult run = Run();

        Refusals(run).Count.ShouldBe(5);

        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported).Count.ShouldBe(1);

        // Two rules of the sheet are data bars — block C, refused by §1's unread-content path, and
        // block F, refused by §4 — and FS-09 §6 aggregates one (id, status) into one entry, so this
        // id counts two and carries whichever detail was recorded first.
        FeatureEntry bars = run.Feature(Features.F_CF_DataBar, FeatureStatus.Unsupported);
        bars.Count.ShouldBe(2);
        bars.Detail.ShouldBe(CfTwinMerge.UnreadContentDetail);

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
    public void No_rule_claims_a_facet_and_only_the_twinned_bar_still_matches()
    {
        // The half a warning cannot state, over every cell of every block — so a rule that refused
        // its threshold and painted anyway cannot hide in the middle of a column.
        //
        // The two refusal paths differ here and the difference is §1's, not §4's. A rule §4 refuses
        // never becomes a candidate at all. §1's pre-pass cannot stop a rule matching — it runs
        // before the sort — so block C's bar keeps its place in the list and matches, and what it is
        // denied is everything a match would produce: its visual child, its @dxfId and its
        // @stopIfTrue. Claims are empty either way, which is what "not applied" has to mean for a
        // cell.
        CfRunResult run = Run();

        for (int column = 3; column <= 6; column++)
        {
            for (int row = FirstRow; row <= LastRow; row++)
            {
                string reference = $"{(char)('A' + column - 1)}{row}";
                CfResolvedFacets resolved = run.At(reference);

                resolved.Claims.ShouldBeEmpty(reference);
                resolved.Matched
                    .ShouldAllBe(rule => rule.Priority == 1 && rule.DataBar == null, reference);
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
    /// the file states it. The twin merge withholds block C's visual child, which is the right
    /// answer for the evaluator and the wrong one for an assertion about what the workbook says.
    /// </summary>
    private static CfRunResult RunWithoutTwinMerge() =>
        CfRun.Of(CfFixtureNames.CfvoFormula, twinMerge: new NoTwinMerge());

    private static IReadOnlyList<ReportWarning> Refusals(CfRunResult run) =>
    [
        .. run.Warnings.Where(static warning =>
            string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal)),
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
