using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>CF/cellis-computed</c> — FS-04 §5.1's <b>computed operands</b>, as this build reports them and
/// as the fixture's Excel-saved helper block records what they resolve to.
/// </summary>
/// <remarks>
/// <para><b>This is a pre-implementation guard, and it says so rather than pretending otherwise.</b>
/// §5.1 as amended evaluates a computed operand through the external engine; no engine is integrated
/// here, so every rule in this workbook is refused whole and what this class pins is that refusal —
/// its code, its cadence, the operand it quotes, and the fact that nothing is painted. No test is
/// skipped: a skipped test records nothing, where a green one that asserts today's answer is what
/// turns red the moment the answer moves.</para>
/// <para><b>The expectation moves twice, and the two moves belong to two different phases.</b> At
/// the layout child that hands an operand to an engine (RE-1153 phase 3d) the refusal's <em>reason</em>
/// changes and nothing else does: that child depends on neither the native adapter nor the profile
/// certification, so at its merge point every operand here still refuses at preflight, with
/// <b>W2502</b> once per rule carrying <c>engine unavailable: {detail}</c> or a named profile cause.
/// <b>Phase 3e has since landed and <c>scopes.formatting</c> is no longer empty</b>, which narrows
/// the reason without moving the expectation: what refuses these operands in <em>this</em> assembly
/// is FS-11 §2.7 (g) case 1 alone — the runs these refusals are read from pass no
/// <c>ICfExpressionEvaluator</c> to <c>CfRun.Of</c>, so <c>CfEvaluator</c> takes
/// <c>CfUnavailableExpressionEvaluator</c> and the refusal reads "no conditional-format expression
/// evaluator was composed for this run", whatever the profile now promises. Building the shim
/// would not move it: this assembly reaches <c>Rendlio.Layout</c>, <c>Rendlio.Ooxml</c> and
/// <c>Rendlio.Ir</c> and nothing on that graph probes for a library, so no build artefact is what
/// refuses here and none could be.
/// The per-cell claims become assertable there against an <b>injected fake</b> that looks values up
/// in <see cref="The_helper_block_records_what_Excel_computed_for_every_operand_at_every_row"/>'s
/// block and never parses or computes a formula. At programme acceptance (phase 3f) the refusals are
/// gone for the six rules the profile certifies and the highlights are the ones the fixture's README
/// records desktop Excel producing. Anything that needs the native library present belongs in the
/// native lane, never in a <c>rendlio.sln</c> assembly.</para>
/// <para><b>Which code the refused operand draws is FS-04's, not this file's.</b> Today it is
/// W2501, because until an engine is asked the operand grammar is still a refusal. After phase 3d it
/// is W2502 for every one of them, settled by FS-04's Warning-codes table under <i>"Which code a
/// refused computed operand draws, and why it is W2502"</i> — including column <c>I</c>, whose cause
/// is a function outside the <c>formatting</c> profile rather than an absent engine.</para>
/// </remarks>
public sealed class CellIsComputedFixtureTests
{
    /// <summary>The seven rules, by the column each covers: its operand and its <c>@operator</c>.</summary>
    /// <remarks>
    /// Spelt here as well as in the generator because the two are different assemblies and this one
    /// is where FS-04 owns what the fixture is for. A rule whose operand text drifted would still
    /// refuse — every one of these is outside §5.1's grammar — so the refusal assertions alone
    /// cannot see it, and the helper block below would then record values for an operand the file no
    /// longer states.
    /// </remarks>
    public static TheoryData<string, CfOperator, string> Rules => new()
    {
        { "C", CfOperator.GreaterThan, "$B$1*2" },
        { "D", CfOperator.GreaterThan, "B1*2" },
        { "E", CfOperator.LessThan, "TODAY()+7" },
        { "F", CfOperator.Equal, "LEN(A2)>3" },
        { "G", CfOperator.GreaterThan, "Sheet2!$A$1" },
        { "H", CfOperator.Between, "$B$1*4" },
        { "I", CfOperator.GreaterThan, "INDIRECT(\"A1\")" },
    };

    /// <summary>The number of rules the fixture states — one per column, `C` through `I`.</summary>
    private const int RuleCount = 7;

    /// <summary>The first and last subject row of every rule's block.</summary>
    private const int FirstRow = 2;

    private const int LastRow = 7;

    /// <summary>How far below its subject cell a helper cell sits.</summary>
    private const int HelperOffset = 10;

    /// <summary>
    /// The operand each rule's W2501 quotes, in column order — the <b>first</b> operand of each rule
    /// that §5.1's grammar refuses, which for the <c>between</c> rule is its second.
    /// </summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] RefusedOperands =
        ["$B$1*2", "B1*2", "TODAY()+7", "LEN(A2)>3", "Sheet2!$A$1", "$B$1*4", "INDIRECT(\"A1\")"];

    /// <summary>
    /// The value class of rows 2…7 in every column but <c>F</c> — all five of §5.1's, at the same
    /// six rows in each, so a coercion row that moved would move in every column at once.
    /// </summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] BlockClasses = ["Number", "Number", "Text", "Boolean", "Error", "Blank"];

    /// <summary>Column <c>F</c>'s, which trades a Number for a Boolean and back.</summary>
    /// <remarks>A field rather than an array written at the call site because CA1861 is on.</remarks>
    private static readonly string[] BooleanBlockClasses =
        ["Boolean", "Boolean", "Text", "Number", "Error", "Blank"];

    /// <summary>The README section holding the desktop-Excel oracle, and the whole of the slice.</summary>
    private const string ExcelReadingHeading = "### What desktop Excel does with these bytes";

    [Fact]
    public void The_workbook_states_seven_computed_operands_one_per_column()
    {
        CfRunResult run = Run();

        run.Rules.Count.ShouldBe(RuleCount);

        // Every rule is a `cellIs` stating an operator, and every one of them states at least one
        // operand the grammar refuses — which is what makes this fixture the computed-operand one
        // rather than a second copy of CF/cellis-operators.
        foreach (CfRule rule in run.Rules)
        {
            rule.Type.ShouldBe(CfRuleType.CellIs);
            rule.Operator.ShouldNotBeNull();
            rule.Operands.ShouldContain(static operand => operand.Kind == CfOperandKind.Expression);
        }
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Each_rule_states_its_operand_verbatim_over_its_own_column(
        string column,
        CfOperator comparison,
        string operand)
    {
        // FS-01's parse front keeps a computed operand's text verbatim — no `=` is added, none is
        // stripped, and nothing is normalised — which is the whole of what the engine will be
        // handed. Desktop Excel writes the same spelling: `<formula>$B$1*2</formula>`, with no
        // leading `=` (measured on 16.0 build 20326; the fixture's README §Provenance records it).
        CfRule rule = Rule(Run(), column);

        rule.Operator.ShouldBe(comparison);
        rule.Operands
            .Where(static candidate => candidate.Kind == CfOperandKind.Expression)
            .Select(static candidate => candidate.Str)
            .ShouldContain(operand);

        // One rule per column, so a resolved fill names the rule: the block is that column alone.
        CellRange range = rule.Ranges.ToList().ShouldHaveSingleItem();
        range.From.Row1.ShouldBe(FirstRow);
        range.To.Row1.ShouldBe(LastRow);
        range.From.Col1.ShouldBe(range.To.Col1);
        range.From.Col1.ShouldBe(Column(column));
    }

    [Fact]
    public void The_between_rule_states_one_literal_operand_and_one_computed_one()
    {
        // §5.1: "the operator's arity is untouched: `between` reads two operands whatever each one
        // is, and both are resolved before either is compared". The literal comes first in document
        // order, which is what makes the next test's "the FIRST operand the grammar refuses" a claim
        // with a wrong answer available to it.
        CfRule rule = Rule(Run(), "H");

        rule.Operands.Count.ShouldBe(2);
        rule.Operands[0].Kind.ShouldBe(CfOperandKind.Number);
        rule.Operands[0].Number.ShouldBe(10d);
        rule.Operands[1].Kind.ShouldBe(CfOperandKind.Expression);
        rule.Operands[1].Str.ShouldBe("$B$1*4");
    }

    [Fact]
    public void Every_rule_is_refused_whole_once_and_the_cause_reaches_the_report()
    {
        // The disposition is unchanged and the code is not. §5.1 stopped refusing a computed operand
        // for being one, so what refuses these rules is FS-11 §2.7's preflight — W2502, once per
        // rule, because "rule not applied" is settled before any cell is read and a rule covering six
        // cells owes one entry. The cause on this run is the engine being unavailable, and §5.11
        // states that one ALONE: "naming a construct would suggest the others were fine".
        CfRunResult run = Run();

        IReadOnlyList<ReportWarning> warnings =
        [
            .. run.Warnings.Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal)),
        ];

        warnings.Count.ShouldBe(RuleCount);
        warnings.Select(static warning => warning.Message).Distinct(StringComparer.Ordinal).ShouldBe(
            ["CF expression not evaluated (" + CfUnavailableExpressionEvaluator.Reason + "); rule not applied"]);

        // And W2501 is gone from this workbook: its row covers §4's Open 44 fallback and §1's unread
        // x14 content now, neither of which this sheet states.
        run.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);
    }

    [Fact]
    public void An_accepted_operand_is_asked_per_cell_from_its_rules_own_anchor()
    {
        // §5.1's Δ contract, from this side of the seam. The re-anchoring "happens **inside** the
        // engine" (§5.11): this module hands over the origin once per rule and the evaluated cell
        // per request, "and never rewrites a formula itself". So what is assertable here — and what
        // the native adapter has to satisfy — is exactly that shape: one prepare per rule at the
        // rule's own anchor, and one evaluation per (operand, cell) naming the cell being matched.
        //
        // Column D is why it matters. Its operand is `B1*2`, relative on both parts, and the helper
        // block records six DIFFERENT values for it — 12, 2, 18, 4, 16, 6 — so a front that asked
        // the engine once at the anchor and reused the answer would paint one of the six everywhere
        // and still look plausible.
        CfRunResult source = Run();
        Helper(source, "D").Distinct().Count().ShouldBe(6, "column D's operand is the Δ-sensitive one");

        CfFakeExpressionEvaluator fake = new CfFakeExpressionEvaluator().Defaulting(new CellValue.Number(0));
        CfRunResult run = CfRun.Of(
            CfFixtureNames.CellIsComputed,
            sheetName: CfFixtureNames.EvaluatedSheetOf(CfFixtureNames.CellIsComputed),
            expressions: fake);

        // One prepare per rule, each at its own column's top subject row — not a shared anchor.
        // One per COMPUTED operand, which is one per rule here: the `between` rule pairs a literal
        // with a computed one, and §5.1 resolves the literal itself without asking any engine.
        fake.Prepares.Count.ShouldBe(RuleCount);
        fake.Prepares.Select(static request => request.Origin.Row1).Distinct().ShouldBe([FirstRow]);
        fake.Prepares.Select(static request => request.Origin.Col1)
            .Distinct()
            .Order()
            .ShouldBe([.. run.Rules.Select(static rule => rule.Ranges[0].From.Col1).Distinct().Order()]);

        // Every rule ran, so §5.1's `rendered` occurrence is owed once per rule.
        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(0);
        run.Feature(Features.F_CF_CellisExpr, FeatureStatus.Rendered).Count.ShouldBe(RuleCount);

        // And the walk asks per cell: six rows of column D, each named in its own request, with the
        // origin unmoved.
        for (int row = FirstRow; row <= LastRow; row++)
        {
            run.At($"D{row.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        // Through `EvaluateAt` and not `Evaluate`: `run.At` is FS-04 §7's per-cell route outside
        // FS-11 §2.7 (b)'s pass, which the seam states as its own member so that an implementation
        // deciding (h) rule 3's dispositions from the list it was handed cannot read a one-cell ask
        // as the rule's whole coverage.
        IReadOnlyList<CfEvaluateAtRequest> perCell =
        [
            .. fake.SingleAsks.Where(static request =>
                string.Equals(request.FormulaText, "B1*2", StringComparison.Ordinal)),
        ];

        fake.Evaluations.ShouldBeEmpty();

        // Five rows and not six, and the missing one is the block's Error cell. §5.1 puts "Error in
        // cell: never matches (all operators false)" ahead of everything else — "ahead of notEqual
        // and notBetween, the two operators a reader who skimmed the table would expect an error
        // cell to satisfy" — so the rule is settled for that cell before any operand is resolved and
        // the engine is never asked about it. An ABI crossing this front can decline is one it
        // should, and §8 charges the pair either way.
        BlockClasses[LastRow - FirstRow - 1].ShouldBe("Error", "row 6 is the block's error cell");

        perCell.Select(static request => request.Cell.Row1).ShouldBe([2, 3, 4, 5, 7]);
        perCell.ShouldAllBe(request => request.Origin.Row1 == FirstRow);
    }

    [Fact]
    public void A_cause_belonging_to_one_operand_names_that_operand_verbatim()
    {
        // §5.11's per-formula shape, reachable through an injected evaluator until an engine exists:
        // "A cause that belongs to one formula among several names that formula first and then the
        // cause: `operand '=INDIRECT("A1")': function INDIRECT is outside the formatting profile`."
        //
        // `between`'s entry quotes `$B$1*4` and NOT the literal `10` that precedes it: §5.1 names
        // "the first operand in document order that could not be evaluated", and a literal that
        // satisfies the grammar is not one of those.
        const string cause = "function X is outside the formatting profile";

        CfFakeExpressionEvaluator fake = new();
        foreach (string operand in RefusedOperands)
        {
            fake.Refusing(operand, cause);
        }

        CfRunResult run = CfRun.Of(
            CfFixtureNames.CellIsComputed,
            sheetName: CfFixtureNames.EvaluatedSheetOf(CfFixtureNames.CellIsComputed),
            expressions: fake);

        IReadOnlyList<ReportWarning> warnings =
        [
            .. run.Warnings.Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal)),
        ];

        warnings.Select(static warning => warning.Message)
            .ShouldBe(
                [
                    .. RefusedOperands.Select(operand =>
                        $"CF expression not evaluated (operand '{operand}': {cause}); rule not applied"),
                ],
                ignoreOrder: true);

        warnings.ShouldContain(warning => warning.Message.Contains("'$B$1*4'", StringComparison.Ordinal));
        warnings.ShouldNotContain(warning => warning.Message.Contains("'10'", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_rule_counts_one_unsupported_occurrence_against_the_computed_operand_feature()
    {
        // §5.1: "`F-CF-cellis-expr` therefore counts one `unsupported` occurrence per `cellIs` rule
        // that did not run". The id matters as much as the count — a refusal counted against
        // F-CF-cellis would tell a corpus consumer the rule was broken on its operand COUNT.
        CfRunResult run = Run();

        // FS-09 §6 aggregates occurrences of one (id, status) into one entry carrying the count, so
        // "one per rule" is that entry's Count and not a row apiece.
        FeatureEntry unsupported = run.Feature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported);

        unsupported.Count.ShouldBe(RuleCount);
        unsupported.Detail.ShouldBe(CfCellIs.ExpressionOperandDetail);

        // One location per rule, and seven distinct ones: an aggregate that had collapsed two rules
        // onto one location would still count seven.
        unsupported.LocationsTruncated.ShouldBeFalse();
        unsupported.Locations.Distinct().Count().ShouldBe(RuleCount);

        // No rule here is broken on its operand count, so §5.1's arity paragraph never fires and
        // F-CF-cellis is not counted at all — in either direction.
        run.Features.ShouldNotContain(static entry =>
            string.Equals(entry.Id, Features.F_CF_Cellis, StringComparison.Ordinal));
    }

    [Fact]
    public void No_rule_matches_any_cell_or_claims_any_facet()
    {
        // The other half of "not applied", and the half a warning cannot state: a rule that still
        // painted while being reported unsupported would put a fill on a cell the report says was
        // never rendered. Every cell of every block, including the Blank row and the Error row.
        CfRunResult run = Run();

        for (int column = 3; column <= 9; column++)
        {
            for (int row = FirstRow; row <= LastRow; row++)
            {
                CfResolvedFacets resolved = run.At($"{(char)('A' + column - 1)}{row}");
                resolved.Matched.ShouldBeEmpty($"{(char)('A' + column - 1)}{row}");
                resolved.Claims.ShouldBeEmpty($"{(char)('A' + column - 1)}{row}");
            }
        }
    }

    [Fact]
    public void The_helper_block_records_what_Excel_computed_for_every_operand_at_every_row()
    {
        // THE load-bearing assertion of this file. FS-04 §5.1's per-cell operand values are what
        // phase 3d's injected fake serves, what phases 2a-ii and 3e measure engine parity against,
        // and what phase 3f compares a rendered result to. All three would agree about the wrong
        // thing if a helper value drifted, and nothing else in the tree would notice.
        //
        // Read off the parsed model rather than off the markup, because it is the VALUE that is
        // evidence — the formula beside it is provenance.
        CfRunResult run = Run();

        Helper(run, "C").ShouldBe([12d, 12d, 12d, 12d, 12d, 12d]);

        // §5.1's Δ rule, and the one column where the operand is a different number per cell. The
        // sources are not monotone, so a front shifting by the wrong Δ lands somewhere visible.
        Helper(run, "D").ShouldBe([12d, 2d, 18d, 4d, 16d, 6d]);

        Helper(run, "E").ShouldBe([.. Enumerable.Repeat((double)CfFixtureNames.CellIsComputedTodayPlusSeven, 6)]);
        Helper(run, "G").ShouldBe([30d, 30d, 30d, 30d, 30d, 30d]);
        Helper(run, "H").ShouldBe([24d, 24d, 24d, 24d, 24d, 24d]);
        Helper(run, "I").ShouldBe([7d, 7d, 7d, 7d, 7d, 7d]);

        // Column F's operand is Boolean-valued, and §5.1 makes the engine's typed result enter
        // `cmp` "as a literal of that class would" — so the helper records the class, not a 0/1.
        HelperValues(run, "F")
            .Select(static value => value.ShouldBeOfType<CellValue.Boolean>().Value)
            .ShouldBe([false, true, false, true, false, true]);
    }

    [Fact]
    public void The_clock_operands_helper_is_the_reference_date_plus_seven()
    {
        // What makes column E's helper a reading of `TODAY()+7` rather than an arbitrary serial.
        // The workbook states DATE(2026,9,18) so the saved value does not depend on the day the
        // file was authored; this is the arithmetic that ties it back to the reference date the
        // fixture is run with, through the engine's own conversion rather than a hand count.
        DateSerial.SerialFrom(
                CfFixtureNames.CellIsComputedReference.AddDays(7).ToDateTime(TimeOnly.MinValue),
                DateSystem.Date1900)
            .ShouldBe(CfFixtureNames.CellIsComputedTodayPlusSeven);
    }

    [Fact]
    public void Every_helper_value_is_what_the_workbooks_own_sources_make_of_its_operand()
    {
        // What makes the helper block a READING and not six columns of numbers. The block above
        // asserts the values; this asserts that each one is the arithmetic its operand names over
        // cells this same workbook states — so a source edited without its helper, or a helper
        // edited without its source, reddens here instead of at the phase that has to reproduce it.
        // Column E has its own method: its operand is the clock, whose source is the run's options
        // rather than a cell.
        CfRunResult run = Run();

        // `A1` — what INDIRECT("A1") resolves to, and column I's operand at every row.
        double indirectTarget = Number(run, "A", 1);
        Helper(run, "I").ShouldBe([.. Repeated(indirectTarget)]);

        // `B1:B6` — the operand sources. `$B$1` is B1 at every row; the Δ shift walks the rest.
        IReadOnlyList<double> sources =
        [
            .. Enumerable.Range(1, LastRow - FirstRow + 1).Select(row => Number(run, "B", row)),
        ];

        Helper(run, "C").ShouldBe([.. Repeated(sources[0] * 2)]);
        Helper(run, "H").ShouldBe([.. Repeated(sources[0] * 4)]);

        // §5.1's Δ: the rule's anchor is row 2 and its operand is `B1`, so at row r it names
        // B(r − 1). Read off the B column rather than restated, which is the whole point.
        Helper(run, "D").ShouldBe([.. sources.Select(static source => source * 2)]);

        // The sheet-qualified operand's target is on the other sheet, so it is read from there.
        Helper(run, "G").ShouldBe([.. Repeated(CrossSheetValue())]);

        // `LEN(A2..A7) > 3` over the strings the A column holds, whose lengths straddle 3 in an
        // alternating pattern — so the Boolean operand's answer changes at every row and a column
        // that had stopped alternating is visible rather than merely wrong.
        IReadOnlyList<bool> lengths =
        [
            .. Enumerable.Range(FirstRow, LastRow - FirstRow + 1)
                .Select(row =>
                    CfMatcher.PlainText(Subject(run, "A", row).ShouldBeOfType<CellValue.Text>().Value).Length > 3),
        ];

        lengths.ShouldBe([false, true, false, true, false, true]);
        HelperValues(run, "F")
            .Select(static value => value.ShouldBeOfType<CellValue.Boolean>().Value)
            .ShouldBe(lengths);
    }

    [Fact]
    public void The_second_sheet_holds_the_value_the_sheet_qualified_operand_names()
    {
        // §5.1's sheet-qualified operand is evaluated rather than refused (Open 10 (b) superseded),
        // and evaluating it needs a sheet to qualify. The engine gets the whole workbook and owns
        // reference closure (FS-11 §3.2), so the fixture's obligation is that the target exists and
        // holds the value the helper block records.
        CfRunResult run = CfRun.Of(
            CfFixtureNames.CellIsComputed,
            sheetName: CfFixtureNames.CellIsComputedSecondSheet);

        run.Sheet.Name.ShouldBe(CfFixtureNames.CellIsComputedSecondSheet);
        run.Sheet.ConditionalFormatting.ShouldBeEmpty();

        Cell cell = run.Sheet.Rows.ToList().ShouldHaveSingleItem().Cells.ToList().ShouldHaveSingleItem();
        cell.Value.ShouldBeOfType<CellValue.Number>().Value.ShouldBe(30d);
    }

    [Fact]
    public void The_reference_date_is_the_one_the_README_tells_an_operator_to_pass()
    {
        // §5.7 resolves R from the run's options, so it is not in the workbook — which means a test
        // that forgot to pass it would silently be asserting against the deterministic default. The
        // README tells an operator to run this fixture at --reference-date 2026-09-11; this is what
        // keeps the two from drifting apart.
        CfFixtureNames.CellIsComputedReference.ShouldNotBe(CfReferenceDate.DeterministicReferenceDate);

        File.ReadAllText(Path.Combine(
                LayoutRepoPaths.Fixture(CfFixtureNames.CellIsComputed), "README.md"))
            .ShouldContain("--reference-date 2026-09-11", Case.Sensitive);
    }

    [Fact]
    public void Every_column_holds_all_five_value_classes_at_the_rows_the_README_states()
    {
        // The fixture's other half, and until now the half nothing read. Every assertion above is
        // about the REFUSAL, which is settled before a cell is looked at — so all seven of them
        // would stay green over a block of six identical numbers, and the workbook would have
        // stopped being the coercion specimen §5.1 needs without anything saying so. The byte pin
        // does not cover it either: `FixtureRegeneration` compares the package to the generator, so
        // a generator edit plus a regeneration moves both sides together.
        //
        // The classes are read off the parsed model rather than the markup because §5.1's rows are
        // about the value's CLASS, and the class is what FS-01's parse front decides — `t="e"` and
        // an absent cell are markup, `CellValue.Error` and `CellValue.Blank` are the input to cmp.
        CfRunResult run = Run();
        IReadOnlyList<string> columns = Columns(run);

        columns.Count.ShouldBe(RuleCount);

        foreach (string column in columns)
        {
            IReadOnlyList<string> classes =
            [
                .. Enumerable.Range(FirstRow, LastRow - FirstRow + 1)
                    .Select(row => ClassOf(Subject(run, column, row))),
            ];

            // Column F trades row 3's second Number for a second Boolean and row 5's Boolean for a
            // Number: its operand is the Boolean-valued one and `equal` is class-strict, so a
            // Boolean on each side of the operand's own answer is what makes the rule falsifiable
            // and the Number at row 5 is what shows the strictness.
            classes.ShouldBe(
                string.Equals(column, "F", StringComparison.Ordinal) ? BooleanBlockClasses : BlockClasses,
                customMessage: column);

            // All five of them, in every column — the claim the README's value-class table makes
            // and the reason a coercion row that moved would move in every column at once.
            classes.Distinct().Count().ShouldBe(5, column);
        }
    }

    [Fact]
    public void The_READMEs_desktop_Excel_readings_are_what_section_5_1_makes_of_these_cells()
    {
        // The fixture's ORACLE, and the one claim in it that had no assertion at all: the README's
        // §"What desktop Excel does with these bytes" table is what phase 3f compares a rendered
        // page to, and until 3f nothing computes anything to disagree with it. A number mistyped
        // into it would be discovered by the front that has to reproduce it, which is the worst
        // moment and the wrong seat.
        //
        // Three-way, and deliberately not circular. The subject cells and the operand values both
        // come from the committed bytes; the comparison is the ENGINE'S OWN `cmp` — §5.1 is already
        // implemented here for a literal operand, and "the engine's typed result enters cmp as a
        // literal of that class would" is the section's own sentence, so substituting each refused
        // operand by the literal its helper records is exactly the substitution §5.1 licenses. What
        // is left over — the ranking, the blank coercions, the class-strict `equal`, "Error never
        // matches" — is CfCellIs's and is not re-transcribed here. So a disagreement is a real one:
        // either Excel was misread into the README, or this build's cmp does not agree with Excel.
        //
        // This is NOT phase 3d's work arriving early. Nothing is injected into the evaluator and no
        // formula is parsed or computed: the operands are read out of cells desktop Excel already
        // computed and saved, which is the same thing the helper block is for at every milestone.
        CfRunResult run = Run();
        IReadOnlyList<string> columns = Columns(run);
        IReadOnlyList<(string Column, IReadOnlyList<string> Highlighted)> readme = ReadmeHighlights();

        readme.Select(static row => row.Column).ShouldBe(columns);

        foreach ((string column, IReadOnlyList<string> highlighted) in readme)
        {
            CfRule rule = Rule(run, column);
            List<string> matched = [];

            for (int row = FirstRow; row <= LastRow; row++)
            {
                CfRule resolved = WithResolvedOperand(rule, HelperAt(run, column, row + HelperOffset));

                if (CfCellIs.Matches(
                    resolved,
                    Subject(run, column, row),
                    new CellRef(row, Column(column)),
                    CfSheetValues.Empty))
                {
                    matched.Add($"{column}{row}");
                }
            }

            matched.ShouldBe(highlighted, customMessage: column);
        }

        // The README counts the readings and the count is part of the claim: seven rules over six
        // rows, every one of them compared, none of them a row this test quietly skipped.
        (RuleCount * (LastRow - FirstRow + 1)).ShouldBe(42);
    }

    // -------------------------------------------------------------------------------------------

    private static CfRunResult Run() => CfRun.Of(
        CfFixtureNames.CellIsComputed,
        referenceDate: CfFixtureNames.CellIsComputedReference,
        sheetName: CfFixtureNames.CellIsComputedSheet);

    private static CfRule Rule(CfRunResult run, string column) =>
        run.Rules
            .Where(rule => rule.Ranges.Any(range => range.From.Col1 == Column(column)))
            .ToList()
            .ShouldHaveSingleItem();

    private static int Column(string name) => name[0] - 'A' + 1;

    /// <summary>One column's six helper values, top row first.</summary>
    private static IReadOnlyList<double> Helper(CfRunResult run, string column) =>
    [
        .. HelperValues(run, column).Select(static value => value.ShouldBeOfType<CellValue.Number>().Value),
    ];

    private static IReadOnlyList<CellValue> HelperValues(CfRunResult run, string column) =>
    [
        .. Enumerable.Range(FirstRow, LastRow - FirstRow + 1)
            .Select(row => HelperAt(run, column, row + HelperOffset)),
    ];

    /// <summary>One helper cell's saved value — present by construction, so absence is a failure.</summary>
    private static CellValue HelperAt(CfRunResult run, string column, int row) =>
        At(run, column, row).ToList().ShouldHaveSingleItem();

    /// <summary>One source cell's number.</summary>
    private static double Number(CfRunResult run, string column, int row) =>
        HelperAt(run, column, row).ShouldBeOfType<CellValue.Number>().Value;

    /// <summary>The same value at every one of a block's six rows.</summary>
    private static IEnumerable<double> Repeated(double value) =>
        Enumerable.Repeat(value, LastRow - FirstRow + 1);

    /// <summary>What <c>Sheet2!$A$1</c> names, read from the sheet that holds it.</summary>
    private static double CrossSheetValue() =>
        CfRun.Of(CfFixtureNames.CellIsComputed, sheetName: CfFixtureNames.CellIsComputedSecondSheet)
            .Sheet.Rows.ToList().ShouldHaveSingleItem()
            .Cells.ToList().ShouldHaveSingleItem()
            .Value.ShouldBeOfType<CellValue.Number>().Value;

    /// <summary>
    /// One subject cell's value, or <see cref="CellValue.Blank"/> where the workbook states no cell
    /// at all — which is what row 7 is, and the reason this is not <see cref="HelperAt"/>.
    /// </summary>
    /// <remarks>
    /// FS-01 §4.1 makes a cell that is not there Blank, and the generator writes row 7 as <em>no
    /// element</em> rather than as an empty <c>&lt;c/&gt;</c>. A reader that materialised it would
    /// make this method's fallback unreachable and nothing here would notice; that is fine, because
    /// the class assertions read the value either way and would still see Blank.
    /// </remarks>
    private static CellValue Subject(CfRunResult run, string column, int row) =>
        At(run, column, row).SingleOrDefault() ?? CellValue.Blank.Instance;

    private static IEnumerable<CellValue> At(CfRunResult run, string column, int row)
    {
        CellRef reference = A1.Parse($"{column}{row}");
        return run.Sheet.Rows
            .Where(candidate => candidate.Index1 == reference.Row1)
            .SelectMany(static candidate => candidate.Cells)
            .Where(cell => cell.Ref.Col1 == reference.Col1)
            .Select(static cell => cell.Value);
    }

    /// <summary>The columns the workbook's own rules cover, in document order.</summary>
    private static IReadOnlyList<string> Columns(CfRunResult run) =>
    [
        .. run.Rules.Select(static rule => $"{(char)('A' + rule.Ranges[0].From.Col1 - 1)}"),
    ];

    /// <summary>§5.1's five value classes, by the model type FS-01's parse front produced.</summary>
    private static string ClassOf(CellValue value) => value switch
    {
        CellValue.Number => "Number",
        CellValue.Text => "Text",
        CellValue.Boolean => "Boolean",
        CellValue.Error => "Error",
        CellValue.Blank => "Blank",
        _ => value.GetType().Name,
    };

    /// <summary>
    /// The rule with every operand §5.1's grammar refuses replaced by the literal its helper cell
    /// records — the substitution §5.1 licenses ("the engine's typed result enters <c>cmp</c> as a
    /// literal of that class would"), and the only thing this file does on the engine's behalf.
    /// </summary>
    /// <remarks>
    /// The rule's own literal operands are left exactly where they are, which is what keeps the
    /// <c>between</c> block honest: its <c>10</c> is the file's and only its <c>$B$1*4</c> is
    /// substituted.
    /// </remarks>
    private static CfRule WithResolvedOperand(CfRule rule, CellValue resolved) => rule with
    {
        Operands =
        [
            .. rule.Operands.Select(operand =>
                operand.Kind == CfOperandKind.Expression ? Literal(resolved) : operand),
        ],
    };

    private static CfOperand Literal(CellValue value) => value switch
    {
        CellValue.Number number => new(CfOperandKind.Number, number.Value, null, null, null, false, false),
        CellValue.Boolean flag => new(CfOperandKind.Boolean, null, null, flag.Value, null, false, false),
        _ => throw new InvalidOperationException(
            $"a helper cell holds {ClassOf(value)}, which is not a class §5.1 states a literal operand in"),
    };

    /// <summary>
    /// The README's desktop-Excel table: each rule's column, and the cells Excel highlighted for it.
    /// </summary>
    /// <remarks>
    /// Sliced to the one section rather than read over the whole file, because the rule letters and
    /// the cell references both occur elsewhere in it — §"The rules" states the same seven columns
    /// and §"The sources" the same A1 references, and a whole-file read would be satisfied by either.
    /// </remarks>
    private static IReadOnlyList<(string Column, IReadOnlyList<string> Highlighted)> ReadmeHighlights()
    {
        string readme = File.ReadAllText(
            Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.CellIsComputed), "README.md"));

        int start = readme.IndexOf(ExcelReadingHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, ExcelReadingHeading);

        int end = readme.IndexOf("\n## ", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "the oracle section runs to the next level-2 heading");

        string slice = readme[start..end];

        // The section's own count of what it states, pinned against the count this test makes.
        slice.ShouldContain("All **forty-two** readings", Case.Sensitive);

        return
        [
            .. slice.Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("| `", StringComparison.Ordinal))
                .Select(static line => line.Split('|'))
                .Where(static fields => fields.Length == 5)
                .Select(static fields =>
                    (Column: Backticked(fields[1])[0], Highlighted: Backticked(fields[3]))),
        ];
    }

    /// <summary>Every backticked run in one markdown table cell, in order.</summary>
    private static IReadOnlyList<string> Backticked(string cell) =>
    [
        .. cell.Split('`')
            .Where(static (_, index) => index % 2 == 1),
    ];
}
