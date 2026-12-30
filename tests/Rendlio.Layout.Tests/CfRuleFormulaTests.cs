using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.2 and §5.3: a text, blank or error rule is its formula. The answers are the ones Excel gave
/// for <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheets <c>Kinds</c> and <c>Formula</c>.
/// </summary>
public sealed class CfRuleFormulaTests
{
    /// <summary>One cell of every kind, in the order the marks below are in.</summary>
    private static readonly CellValue[] Kinds =
    [
        Text("ALPHA"), Text("x"), new CellValue.Error(CellError.NA), new CellValue.Boolean(true),
        new CellValue.Number(2024), CellValue.Blank.Instance, Text(" "), Text(string.Empty),
    ];

    [Theory]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"AL\",A1)))", "X.......")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"TRUE\",A1)))", "...X....")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"#N/A\",A1)))", "........")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"\",A1)))", "XX.XX.X.")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"A*H\",A1)))", "X.......")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"A?P\",A1)))", "X.......")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"20\",A1)))", "....X...")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"A~*\",A1)))", "........")]
    [InlineData(CfRuleType.NotContainsText, "ISERROR(SEARCH(\"AL\",A1))", ".XXXXXXX")]
    [InlineData(CfRuleType.NotContainsText, "ISERROR(SEARCH(\"\",A1))", "..X..X.X")]
    [InlineData(CfRuleType.BeginsWith, "LEFT(A1,LEN(\"20\"))=\"20\"", "....X...")]
    [InlineData(CfRuleType.BeginsWith, "LEFT(A1,LEN(\"\"))=\"\"", "XX.XXXXX")]
    [InlineData(CfRuleType.BeginsWith, "LEFT(A1,LEN(\"al\"))=\"al\"", "X.......")]
    [InlineData(CfRuleType.EndsWith, "RIGHT(A1,LEN(\"24\"))=\"24\"", "....X...")]
    [InlineData(CfRuleType.EndsWith, "RIGHT(A1,LEN(\"TRUE\"))=\"TRUE\"", "...X....")]
    [InlineData(CfRuleType.ContainsBlanks, "LEN(TRIM(A1))=0", ".....XXX")]
    [InlineData(CfRuleType.NotContainsBlanks, "LEN(TRIM(A1))>0", "XXXXX...")]
    [InlineData(CfRuleType.ContainsErrors, "ISERROR(A1)", "..X.....")]
    [InlineData(CfRuleType.NotContainsErrors, "NOT(ISERROR(A1))", "XX.XXXXX")]
    public void A_rule_with_the_formula_Excel_writes_matches_what_Excel_matches(CfRuleType type, string formula, string expected)
    {
        (string, CellValue)[] cells =
            [.. Kinds.Select(static (value, at) => ("A" + (at + 1), value)).Where(static cell => cell.value is not CellValue.Blank)];
        Sheet sheet = CfTestRules.With(
            CfSheet.Of(cells),
            CfTestRules.Rule(type, "A1", "A8", dxfId: 0) with { Operands = [CfTestRules.Formula(formula)] });
        CfEvaluator evaluator = Evaluate(sheet, out ReportBuilder report);

        string matched = string.Concat(
            Enumerable.Range(1, Kinds.Length).Select(row => evaluator.Evaluate(new CellRef(row, 1)).IsEmpty ? '.' : 'X'));
        matched.ShouldBe(expected);
        LayoutReport.Seal(report).Features.ShouldAllBe(static entry => entry.Status == FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData("A~L", "X....")]
    [InlineData("x~", "....X")]
    [InlineData("~x", "....X")]
    [InlineData("A~~L", ".X...")]
    [InlineData("~", "XXXXX")]
    [InlineData("~~", ".XX.X")]
    [InlineData("A~*L", "...X.")]
    [InlineData("~A~L", "X....")]
    [InlineData("A~", "XXXX.")]
    public void A_search_does_not_see_a_tilde_before_an_ordinary_character(string needle, string expected)
    {
        // Sheet Tilde of the same workbook, over these five texts.
        string[] texts = ["AL", "A~L", "A~~L", "A*L", "x~"];
        Sheet sheet = CfTestRules.With(
            CfSheet.Of([.. texts.Select(static (text, at) => ("A" + (at + 1), Text(text)))]),
            CfTestRules.Rule(CfRuleType.ContainsText, "A1", "A5", dxfId: 0) with
            {
                Operands = [CfTestRules.Formula("NOT(ISERROR(SEARCH(\"" + needle + "\",A1)))")],
            });
        CfEvaluator evaluator = Evaluate(sheet, out _);

        string.Concat(Enumerable.Range(1, 5).Select(row => evaluator.Evaluate(new CellRef(row, 1)).IsEmpty ? '.' : 'X'))
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData(CfRuleType.BeginsWith, "left( a1 , 2 ) = \"AL\"", "AL")]
    [InlineData(CfRuleType.EndsWith, "RIGHT(A1,2)=\"HA\"", "HA")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"a \"\"b\"\"\",A1)))", "a \"b\"")]
    public void A_needle_is_read_out_of_the_formula(CfRuleType type, string formula, string needle)
    {
        CfRule read = CfRuleFormula.Read(CfTestRules.Rule(type, "A1", "A8") with { Text = "other", Operands = [CfTestRules.Formula(formula)] });
        read.Type.ShouldBe(type);
        read.Text.ShouldBe(needle);
    }

    [Theory]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH($C$1,A1)))")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"AL\",B1)))")]
    [InlineData(CfRuleType.ContainsText, "NOT(ISERROR(SEARCH(\"AL\",A10)))")]
    [InlineData(CfRuleType.BeginsWith, "LEFT(A1,3)=\"AL\"")]
    [InlineData(CfRuleType.BeginsWith, "LEFT(A1,LEN(\"AL\"))=\"AP\"")]
    [InlineData(CfRuleType.ContainsBlanks, "LEN(TRIM($A1))=0")]
    [InlineData(CfRuleType.ContainsErrors, "ISERROR(A1)*1")]
    [InlineData(CfRuleType.ContainsErrors, "ISERROR(\"A1")]
    [InlineData(CfRuleType.NotContainsErrors, "")]
    public void Any_other_formula_makes_it_an_expression_rule(CfRuleType type, string formula) =>
        CfRuleFormula.Read(CfTestRules.Rule(type, "A1", "A8") with { Operands = [CfTestRules.Formula(formula)] })
            .Type.ShouldBe(CfRuleType.Expression);

    [Theory]
    [InlineData("A1", CfRuleType.ContainsText)]
    [InlineData("C5", CfRuleType.Expression)]
    public void Over_several_ranges_the_formula_counts_from_the_corner_of_all_of_them(string cell, CfRuleType expected)
    {
        // Excel 16.0.20625 over `C5:C6 A1:A2`: the formula over A1 paints the cells that hold the text,
        // and the one over C5, the corner of the first range, paints A1 for what C5 holds.
        CfRule rule = CfTestRules.Rule(CfRuleType.ContainsText, "C5", "C6");
        rule = rule with
        {
            Ranges = [.. rule.Ranges, .. CfTestRules.Rule(CfRuleType.ContainsText, "A1", "A2").Ranges],
            Operands = [CfTestRules.Formula("NOT(ISERROR(SEARCH(\"AL\"," + cell + ")))")],
        };

        CfRuleFormula.Read(rule).Type.ShouldBe(expected);
    }

    [Fact]
    public void A_rule_without_a_formula_matches_nothing_and_is_rendered_so()
    {
        Sheet sheet = CfTestRules.With(
            CfSheet.Of(("A1", Text("ALPHA"))),
            CfTestRules.Rule(CfRuleType.ContainsText, "A1", "A8", dxfId: 0) with { Text = "AL" },
            CfTestRules.Rule(CfRuleType.NotContainsBlanks, "A1", "A8", dxfId: 0));

        Evaluate(sheet, out ReportBuilder report).Evaluate(new CellRef(1, 1)).IsEmpty.ShouldBeTrue();

        CompatibilityReport sealedReport = LayoutReport.Seal(report);
        sealedReport.Warnings.ShouldBeEmpty();
        sealedReport.Features.Select(static entry => (entry.Id, entry.Status)).ShouldBe(
            [(Features.F_CF_Blanks, FeatureStatus.Rendered), (Features.F_CF_TextMatch, FeatureStatus.Rendered)],
            ignoreOrder: true);
    }

    private static CfEvaluator Evaluate(Sheet sheet, out ReportBuilder report)
    {
        report = new ReportBuilder(LayoutEngineRun.Messages);
        return CfEvaluator.Create(
            sheet,
            CfTestRules.Styles(DxfRecord.None with { Fill = new DxfFill(null, null, Rgba.White) }),
            report,
            CfRun.Context,
            CfRun.Limits);
    }

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));
}
