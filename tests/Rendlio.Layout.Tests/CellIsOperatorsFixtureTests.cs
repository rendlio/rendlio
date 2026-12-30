using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/cellis-operators</c> — FS-04 §5.1's eight operators against the three
/// literal operand classes, and the function operand its grammar refuses.
/// </summary>
/// <remarks>
/// The fixture states all eight operators per class and none of them carries <c>stopIfTrue</c>, so
/// a cell's matched priorities are the answer to all eight questions at once — which is what makes
/// an operator wired to its neighbour read as one diff rather than as eight near-misses. The
/// priorities are blocked by column (1–8 numbers, 11–18 strings, 21–28 booleans, 31–32 the
/// expression case), so a matched list names its own column.
/// </remarks>
public sealed class CellIsOperatorsFixtureTests
{
    /// <summary>The eight rules of a block, by their offset from its first priority.</summary>
    private const int LessThan = 0;
    private const int LessThanOrEqual = 1;
    private const int Equal = 2;
    private const int NotEqual = 3;
    private const int GreaterThanOrEqual = 4;
    private const int GreaterThan = 5;
    private const int Between = 6;
    private const int NotBetween = 7;

    private const int Numbers = 1;
    private const int Strings = 11;
    private const int Booleans = 21;

    [Fact]
    public void The_sheet_states_the_eight_operators_of_FS_04_5_1_once_per_operand_class()
    {
        CfRunResult run = Run();

        run.Rules.ShouldAllBe(rule => rule.Type == CfRuleType.CellIs);
        run.Rules.Select(static rule => (rule.Priority, rule.Operator)).ShouldBe(
        [
            .. Block(Numbers),
            .. Block(Strings),
            .. Block(Booleans),
            (31, CfOperator.GreaterThan),
            (32, CfOperator.GreaterThanOrEqual),
        ]);
    }

    [Theory]
    [InlineData("A1", 1, new[] { LessThan, LessThanOrEqual, NotEqual, NotBetween })]
    [InlineData("A2", 2, new[] { LessThan, LessThanOrEqual, NotEqual, NotBetween })]
    [InlineData("A3", 3, new[] { LessThan, LessThanOrEqual, NotEqual, Between })]
    [InlineData("A4", 4, new[] { LessThanOrEqual, Equal, GreaterThanOrEqual, Between })]
    [InlineData("A5", 5, new[] { NotEqual, GreaterThanOrEqual, GreaterThan, Between })]
    [InlineData("A6", 6, new[] { NotEqual, GreaterThanOrEqual, GreaterThan, NotBetween })]
    [InlineData("A7", 7, new[] { NotEqual, GreaterThanOrEqual, GreaterThan, NotBetween })]
    public void Numbers_compare_by_IEEE_754_against_the_operand_4(string reference, int held, int[] matched)
    {
        // §5.1: "Number vs Number: IEEE-754 comparison, no epsilon". The operand is 4 and
        // `between` runs 3…5, so no two of the eight operators agree on all seven cells.
        Run().MatchedPriorities(reference).ShouldBe(
            [.. matched.Select(static offset => Numbers + offset)],
            customMessage: $"{reference} holds {held}");
    }

    [Theory]
    [InlineData("B1", "apple", new[] { LessThan, LessThanOrEqual, NotEqual, Between })]
    [InlineData("B2", "banana", new[] { LessThanOrEqual, Equal, GreaterThanOrEqual, Between })]
    [InlineData("B3", "cherry", new[] { NotEqual, GreaterThanOrEqual, GreaterThan, NotBetween })]
    [InlineData("B4", "BANANA", new[] { LessThanOrEqual, Equal, GreaterThanOrEqual, Between })]
    [InlineData("B5", "the empty string", new[] { LessThan, LessThanOrEqual, NotEqual, NotBetween })]
    public void Text_compares_ordinally_after_the_fold_against_the_operand_banana(
        string reference,
        string held,
        int[] matched)
    {
        // §5.1: "Text vs Text: ordinal comparison of the two strings after Unicode simple case
        // folding (culture-invariant)", through CfTextFold — the same primitive §5.2 and §5.4 use.
        Run().MatchedPriorities(reference).ShouldBe(
            [.. matched.Select(static offset => Strings + offset)],
            customMessage: $"{reference} holds {held}");
    }

    [Fact]
    public void The_fold_is_what_makes_BANANA_and_banana_answer_alike()
    {
        // Stated as its own assertion rather than left to two identical rows above: a comparison
        // that folded nothing would still pass six of the ten cells of the theory, and this is the
        // case that separates them.
        CfRunResult run = Run();

        run.MatchedPriorities("B4").ShouldBe(run.MatchedPriorities("B2"));

        // …and the two cells really do hold different characters, so the agreement is the fold's
        // and not the fixture's.
        Text(run, "B2").ShouldBe("banana");
        Text(run, "B4").ShouldBe("BANANA");
    }

    [Theory]
    [InlineData("C1", "FALSE", new[] { LessThan, LessThanOrEqual, NotEqual, Between })]
    [InlineData("C2", "TRUE", new[] { LessThanOrEqual, Equal, GreaterThanOrEqual, Between })]
    public void Booleans_order_FALSE_below_TRUE(string reference, string held, int[] matched)
    {
        // §5.1: "Boolean vs Boolean: FALSE(0) < TRUE(1)". The operand is TRUE and the pair runs
        // FALSE…TRUE, so `greaterThan` and `notBetween` match nothing at all — which is the half a
        // matcher that read a boolean as its number would get right by accident and the rest of
        // the row it would not.
        Run().MatchedPriorities(reference).ShouldBe(
            [.. matched.Select(static offset => Booleans + offset)],
            customMessage: $"{reference} holds {held}");
    }

    [Fact]
    public void The_function_operand_is_reported_unsupported_against_its_registered_feature()
    {
        // Gate G1's second criterion (URS §2: "correctly flag 100% of deliberately-unsupported
        // fixtures") for FS-04 Scope's row "cellIs operands outside §5.1's grammar: functions,
        // arithmetic, or a sheet-qualified reference → In — evaluated through the external engine
        // (FS-11 §2.7); refused and reported per rule when the engine cannot evaluate one". No
        // evaluator is integrated in this build, so the operand is refused rather than evaluated
        // and the entry below is that refusal — see the fixture README for which change flips it.
        FeatureEntry entry = Run().Feature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfCellIs.ExpressionOperandDetail);
        entry.Locations.ShouldBe([ReportLocation.ForCell(CfFixtureNames.CellIsOperatorsSheet, "D1:D3")]);
    }

    [Fact]
    public void W2502_is_raised_once_with_FS_04s_own_wording_and_states_the_cause_alone()
    {
        // The code moved and the disposition did not. §5.1 no longer refuses a computed operand for
        // being one — "an operand outside that grammar is not refused: it is a formula, and the
        // engine evaluates it" — so what refuses this rule is FS-11 §2.7's preflight, under W2502
        // with the cause named. The cause here is the engine being unavailable, which §5.11 states
        // ALONE: "naming a construct would suggest the others were fine", and with no engine none of
        // them was.
        ReportWarning warning = Run().Warning(CfWarnings.ExpressionNeedsRecalc);

        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            "CF expression not evaluated (" + CfUnavailableExpressionEvaluator.Reason + "); rule not applied");
        warning.Location.ShouldBe(ReportLocation.ForCell(CfFixtureNames.CellIsOperatorsSheet, "D1:D3"));

        // And W2501 has left this workbook altogether: its row now covers §4's Open 44 fallback and
        // §1's unread x14 content, neither of which this sheet states.
        Run().Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);
    }

    [Fact]
    public void A_cause_belonging_to_the_operand_names_the_operand_first()
    {
        // §5.11's other shape, reachable only through an injected evaluator until an engine exists:
        // "A cause that belongs to one formula among several names that formula first and then the
        // cause: `operand '=INDIRECT("A1")': function INDIRECT is outside the formatting profile`."
        // The quoted text is the operand's own, verbatim from the file.
        const string cause = "function SUM is outside the formatting profile";

        CfRunResult run = CfRun.Of(
            CfFixtureNames.CellIsOperators,
            expressions: new CfFakeExpressionEvaluator().Refusing("SUM(A1:A2)", cause));

        run.Warning(CfWarnings.ExpressionNeedsRecalc).Message.ShouldBe(
            "CF expression not evaluated (operand 'SUM(A1:A2)': " + cause + "); rule not applied");
    }

    [Fact]
    public void The_READMEs_milestone_expectation_names_the_code_these_assertions_raise()
    {
        // The assertions above are what this fixture does; its README is the public statement of
        // what it does, and the two drifted apart. The README went on promising that W2501 fires
        // and quotes `SUM(A1:A2)` verbatim for as long as this class asserted W2502 and a message
        // that quotes no operand at all — and the suite stayed green the whole time, because
        // nothing reads a CF fixture README for the code it names: CfFixtureReadmeCitationTests
        // resolves `Class.Method` citations only, and Fs04FixtureWiringTests checks that a README
        // exists and what open-row numbers it prints. CF/defined-name-today carries this pin
        // already; this is the same one, over the section that made the promise.
        string expectation = Section(
            LayoutRepoPaths.Doc("spec/fixtures/CF/cellis-operators/README.md"),
            "\n## Expectation at this milestone",
            "\n## Rebuilding");

        expectation.ShouldContain($"**{CfWarnings.ExpressionNeedsRecalc}** fires", Case.Sensitive);
        expectation.ShouldNotContain($"**{CfWarnings.OperandNotLiteralOrCellRef}** fires", Case.Sensitive);

        // And the operand is promised only where it can actually print. With no engine loaded the
        // cause belongs to the rule as a whole and §5.11 states it ALONE — "naming a construct
        // would suggest the others were fine" — so `operand '…'` is reachable only through the
        // injected evaluator one assertion up. This is the half of the drift a code check alone
        // would have missed: the old text named the operand on the engine-less bullet, which is
        // the one run that quotes nothing.
        string[] promiseTheOperand =
        [
            .. expectation
                .Split("\n- ", StringSplitOptions.RemoveEmptyEntries)
                .Where(static bullet => bullet.Contains("SUM(A1:A2)", StringComparison.Ordinal)
                    && !bullet.Contains("injected", StringComparison.Ordinal)),
        ];

        promiseTheOperand.ShouldBeEmpty();
    }

    [Fact]
    public void W2502_fires_once_per_rule_and_not_once_per_cell_the_rule_covers()
    {
        // §5.1 fixes the cadence: "rule not applied" is settled before any cell is looked at, so
        // the three cells of D1:D3 owe the report one entry between them. Every cell is evaluated
        // first, so a per-cell cadence would show up here as three.
        CfRunResult run = Run();

        foreach (string reference in new[] { "D1", "D2", "D3" })
        {
            run.At(reference).Matched.ShouldNotBeEmpty(reference);
        }

        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(1);
        run.Feature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("D1")]
    [InlineData("D2")]
    [InlineData("D3")]
    public void The_refused_rule_claims_nothing_and_the_ordinary_rule_below_it_still_claims(string reference)
    {
        // The refused rule sits at priority 31 with a dxf claiming font.bold and fill, ahead of an
        // ordinary rule at 32 claiming font.italic and font.color. A matcher that evaluated
        // SUM(A1:A2) would claim first and leave the second rule nothing; one that dropped the
        // rule silently would produce this claim set and no warning. Both are visible.
        CfRunResult run = Run();

        run.MatchedPriorities(reference).ShouldBe([32]);
        run.ClaimedBy(reference).ShouldBe([(CfFacet.FontItalic, 32), (CfFacet.FontColor, 32)]);
    }

    [Fact]
    public void A_matched_cell_claims_the_facets_of_the_rules_that_matched_it_in_priority_order()
    {
        // §6 step 2's first-claim-wins, over a cell whose four matching rules between them define
        // eight facets and contest three. A1 matches priorities 1 (font.bold + a solid fill), 2 (a solid
        // fill + border.left), 4 (numFmt) and 8 (font.italic + font.color): the fill's three are claimed
        // by 1 and must not be re-claimed by 2, and the facets of one dxf arrive in CfFacet order.
        Run().ClaimedBy("A1").ShouldBe(
        [
            (CfFacet.FontBold, 1),
            (CfFacet.Fill, 1),
            (CfFacet.FillPattern, 1),
            (CfFacet.FillPatternColor, 1),
            (CfFacet.BorderLeft, 2),
            (CfFacet.NumberFormat, 4),
            (CfFacet.FontItalic, 8),
            (CfFacet.FontColor, 8),
        ]);
    }

    [Fact]
    public void No_cell_of_the_literal_blocks_is_reported_unsupported()
    {
        // The three literal columns are §5.1 working, so nothing about them belongs in the report.
        // F-CF-cellis carries only the Open-15 refusals, and this fixture states none.
        Run().HasFeature(Features.F_CF_Cellis, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    private static IEnumerable<(int Priority, CfOperator? Operator)> Block(int first) =>
        new[]
        {
            CfOperator.LessThan,
            CfOperator.LessThanOrEqual,
            CfOperator.Equal,
            CfOperator.NotEqual,
            CfOperator.GreaterThanOrEqual,
            CfOperator.GreaterThan,
            CfOperator.Between,
            CfOperator.NotBetween,
        }.Select((op, index) => (first + index, (CfOperator?)op));

    private static string Section(string document, string heading, string nextHeading)
    {
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);
        int end = document.IndexOf(nextHeading, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, nextHeading);

        return document[start..end];
    }

    private static string Text(CfRunResult run, string reference) =>
        CfMatcher.PlainText(ValueAt(run, reference).ShouldBeOfType<CellValue.Text>(reference).Value);

    private static CellValue ValueAt(CfRunResult run, string reference)
    {
        CellRef address = A1.Parse(reference);

        return run.Sheet.Rows
            .SingleOrDefault(row => row.Index1 == address.Row1)?.Cells
            .SingleOrDefault(cell => cell.Ref.Col1 == address.Col1)?.Value
            ?? CellValue.Blank.Instance;
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.CellIsOperators);
}
