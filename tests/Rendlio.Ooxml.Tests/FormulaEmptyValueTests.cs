using Rendlio.Model;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.5 rule 3 for the shape every workbook written by openpyxl has: a formula cell whose
/// <c>v</c> is there and empty is a formula without a saved value, not a number that failed to parse.
/// </summary>
public sealed class FormulaEmptyValueTests
{
    [Theory]
    [InlineData("B1")]
    [InlineData("C1")]
    [InlineData("D1")]
    public void An_empty_v_on_a_formula_cell_is_no_cached_value(string reference)
    {
        Cell cell = Cell(reference);

        cell.Value.ShouldBe(CellValue.Blank.Instance);
        cell.Formula.ShouldNotBeNull().HasCachedValue.ShouldBeFalse();
    }

    [Fact]
    public void An_empty_v_under_t_str_is_the_empty_string_the_formula_returned()
    {
        Cell("E1").Formula.ShouldNotBeNull().HasCachedValue.ShouldBeTrue();
        CellText.Of(Cell("E1")).ShouldBe([string.Empty]);
    }

    [Fact]
    public void The_report_counts_them_and_names_them_once_for_the_sheet()
    {
        WorksheetRunResult run = Run();

        run.Formulas.ShouldBe(new FormulaReport(6, 3, RecalcMode.Off, null));
        run.Count(RecalcWarnings.MissingCachedResult).ShouldBe(1);
        run.Warning(RecalcWarnings.MissingCachedResult).Message.ShouldBe(
            "Sheet 'Formulas': 3 formula cell(s) have no cached result and were rendered empty");
        run.Feature(Features.F_REC_MissingCache, FeatureStatus.Skipped).Count.ShouldBe(3);
    }

    [Fact]
    public void Only_a_v_that_holds_something_unreadable_is_a_number_that_failed_to_parse()
    {
        // G1's `two`. The three empty ones used to be counted here too.
        Run().Count("W1019").ShouldBe(1);
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.Build(ValueFixtures.BuildFormulasWithEmptyValues());

    private static Cell Cell(string reference) =>
        Run().Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Single(cell => string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal));
}
