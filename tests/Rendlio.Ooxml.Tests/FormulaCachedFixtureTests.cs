using Rendlio.Model;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/formula-cached</c> — FS-01 §4.5's four rules read out of the committed
/// bytes, and the FS-11 §2.2/§2.6 reporting rule 3 hands off to.
/// </summary>
public sealed class FormulaCachedFixtureTests
{
    [Theory]

    // §4.5 rule 1's kind table, including "otherwise Normal" for a @t outside
    // ST_CellFormulaType (F1) and for a formula with no @t at all (D1, E1).
    [InlineData("A1", FormulaKind.Shared)]
    [InlineData("A2", FormulaKind.Shared)]
    [InlineData("B1", FormulaKind.Array)]
    [InlineData("C1", FormulaKind.DataTable)]
    [InlineData("D1", FormulaKind.Normal)]
    [InlineData("E1", FormulaKind.Normal)]
    [InlineData("F1", FormulaKind.Normal)]
    public void A_formula_kind_comes_from_f_t(string reference, FormulaKind expected)
    {
        Cell(reference).Formula.ShouldNotBeNull().Kind.ShouldBe(expected);
    }

    [Fact]
    public void Formula_text_is_never_retained_at_M1()
    {
        // §4.5 rule 1: "CellFormula(kind, hasCachedValue, null)" — six of the fixture's cells
        // carry readable formula text in the markup and none of it reaches the model.
        WorksheetRunResult run = Run();

        run.Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Select(static cell => cell.Formula?.Text)
            .ShouldAllBe(static text => text == null);
    }

    [Theory]

    // §4.5 rule 2: "the cell's own v is the only value source".
    [InlineData("A1", 11)]
    [InlineData("A2", 12)]
    [InlineData("B1", 21)]
    [InlineData("B2", 22)]
    [InlineData("C1", 31)]
    [InlineData("F1", 2)]
    public void A_formula_cell_renders_its_own_cached_value(string reference, double expected)
    {
        Cell(reference).Value.ShouldBe(new CellValue.Number(expected));
    }

    [Fact]
    public void A_member_of_an_array_range_carries_no_formula_of_its_own()
    {
        // B2 lies inside B1's @ref and has no `f`. §4.5 rule 2 makes its own `v` the value, and
        // rule 1 records a CellFormula only where there is an `f` — so resolving the anchor's
        // range into the model would both invent a formula and change the formula-cell count.
        Cell("B2").Formula.ShouldBeNull();
    }

    [Fact]
    public void A_cached_string_result_reads_through_the_section_4_3_str_row()
    {
        CellText.Of(Cell("E1")).ShouldBe(["cached"]);
    }

    [Fact]
    public void A_formula_with_no_cached_value_is_blank_and_says_so()
    {
        // §4.5 rule 3: value Blank, HasCachedValue false — which is the only thing FS-11 §2.2
        // needs from the parse.
        Cell cell = Cell("D1");

        cell.Value.ShouldBe(CellValue.Blank.Instance);
        cell.Formula.ShouldNotBeNull().HasCachedValue.ShouldBeFalse();
    }

    [Fact]
    public void The_missing_cached_value_is_one_W6001_for_the_sheet()
    {
        // FS-11 §2.2 step 4: "one warning W6001 per sheet that has at least one such cell (the
        // per-sheet count goes into the message template)". One cell here, so one warning
        // carrying the count 1 — and no W1xxx twin, because §4.5 rule 3 hands the code to FS-11.
        WorksheetRunResult run = Run();

        run.Count(RecalcWarnings.MissingCachedResult).ShouldBe(1);
        ReportWarning warning = run.Warning(RecalcWarnings.MissingCachedResult);
        warning.Message.ShouldBe(
            "Sheet 'Formulas': 1 formula cell(s) have no cached result and were rendered empty");
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe(ValueFixtures.FormulasSheet);
    }

    [Fact]
    public void The_missing_cached_value_is_one_skipped_occurrence_located_at_the_cell()
    {
        // FS-11 §2.2 step 3: "one occurrence of feature F-REC-missing-cache with status skipped
        // and location {sheet, ref}" — the per-cell locations the warnings array deliberately
        // does not carry.
        FeatureEntry entry = Run().Feature(Features.F_REC_MissingCache, FeatureStatus.Skipped);

        entry.Count.ShouldBe(1);
        entry.LocationsTruncated.ShouldBeFalse();
        ReportLocation location = entry.Locations.ShouldHaveSingleItem();
        location.Sheet.ShouldBe(ValueFixtures.FormulasSheet);
        location.Ref.ShouldBe("D1");
    }

    [Fact]
    public void The_report_counts_every_formula_cell_and_the_one_missing_cache()
    {
        // FS-11 §2.6: "{ cellsTotal: <count §2.1>, cachedMissing: <count §2.2>, recalcMode: "off" }",
        // with closureSize omitted in off mode. Seven `f` elements; B2 is not one of them.
        Run().Formulas.ShouldBe(new FormulaReport(7, 1, RecalcMode.Off, null));
    }

    [Fact]
    public void A_missing_cached_value_alone_does_not_push_the_exit_code_past_one()
    {
        // FS-11 §2.2: "This condition alone never raises the exit code above 1 … it is an
        // input-data deficiency, not an engine capability gap, so it is not classified
        // unsupported."
        WorksheetRunResult run = Run();

        run.HasFeature(Features.F_REC_MissingCache, FeatureStatus.Unsupported).ShouldBeFalse();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_workbook_with_no_calc_chain_and_no_full_calc_flag_is_not_stale()
    {
        // FS-11 §2.3: "if calcChain.xml is absent the check is skipped (absence alone is not an
        // inconsistency)". This fixture is full of formula cells and has no chain, which is
        // exactly the shape that sentence protects.
        WorksheetRunResult run = Run();

        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBeFalse();
        run.HasFeature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).ShouldBeFalse();
        run.Staleness.ShouldNotBeNull().CalcChainChecked.ShouldBeFalse();
    }

    [Fact]
    public void The_sheet_records_one_rendered_occurrence_for_its_formulas()
    {
        Run().Feature(Features.F_PARSE_FormulaCached, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.FormulaCached));

    private static Cell Cell(string reference) =>
        Run().Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Single(cell => string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal));
}
