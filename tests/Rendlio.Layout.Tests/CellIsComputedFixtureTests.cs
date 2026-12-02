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
/// certification, so at its merge point there is no native library and <c>scopes.formatting</c> of
/// <c>spec/recalc-profile-v1.yaml</c> is empty — every operand here still refuses at preflight, with
/// <b>W2502</b> once per rule carrying <c>engine unavailable: {detail}</c> or a named profile cause.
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
    public void Every_rule_is_refused_whole_once_and_quotes_its_own_operand()
    {
        // Today's answer, and the one that moves at phase 3d: §5.1's grammar is still a refusal, so
        // each rule draws one W2501 quoting the operand verbatim. Once per rule — "rule not applied"
        // is settled before any cell is read, so a rule covering six cells owes one entry.
        CfRunResult run = Run();

        IReadOnlyList<ReportWarning> warnings =
        [
            .. run.Warnings.Where(static warning =>
                string.Equals(warning.Code, CfWarnings.OperandNotLiteralOrCellRef, StringComparison.Ordinal)),
        ];

        warnings.Count.ShouldBe(RuleCount);

        warnings.Select(static warning => warning.Message)
            .ShouldBe(
                [
                    .. RefusedOperands.Select(static operand =>
                        $"CF rule operand '{operand}' is not a literal or a single-cell reference "
                        + "on the rule's own sheet; rule not applied"),
                ],
                ignoreOrder: true);

        // `between`'s entry quotes `$B$1*4` and NOT the literal `10` that precedes it: §5.1 names
        // "the first operand in document order that could not be evaluated", and a literal that
        // satisfies the grammar is not one of those.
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
        .. Enumerable.Range(FirstRow, LastRow - FirstRow + 1).Select(row =>
        {
            CellRef reference = A1.Parse($"{column}{row + HelperOffset}");
            return run.Sheet.Rows
                .Where(candidate => candidate.Index1 == reference.Row1)
                .SelectMany(static candidate => candidate.Cells)
                .Where(cell => cell.Ref.Col1 == reference.Col1)
                .ToList()
                .ShouldHaveSingleItem()
                .Value;
        }),
    ];
}
