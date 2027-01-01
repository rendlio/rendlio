using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>FS-01 §4.5 rule 5: the texts of the formulas, which only a run that calculates reads.</summary>
public sealed class FormulaTextReaderTests
{
    [Fact]
    public void Every_formula_has_its_text_its_cells_and_its_group()
    {
        IReadOnlyList<Cell> cells = Read("""
            <sheetData><row r="1"><c r="A1"><f>B1&amp;"x"</f><v>7</v></c>
            <c r="B1"><f t="shared" ref="B1:B2" si="0">A1*2</f></c><c r="C1" t="str"><f t="array" ref="C1:D2">A1:B2</f><v>z</v></c>
            <c r="E1" cm="1"><f t="array" ref="E1:E9">_xlfn.SEQUENCE(9)</f></c><c r="F1"><v>3</v></c></row>
            <row r="2"><c r="B2"><f t="shared" si="0"/></c><c r="G2"><f t="dataTable" ref="G2:G4" dt2D="0" r1="A1"/></c></row></sheetData>
            """);

        cells.Where(static cell => cell.Formula is not null)
            .Select(static cell => (cell.Ref.ToA1(), cell.Formula!.Kind, cell.Formula.Text, cell.Formula.SharedIndex,
                cell.Formula.Fills is { } fills ? fills.To.ToA1() : null, cell.Formula.IsDynamic))
            .ShouldBe(
            [
                ("A1", FormulaKind.Normal, "B1&\"x\"", null, null, false),
                ("B1", FormulaKind.Shared, "A1*2", "0", null, false),
                ("C1", FormulaKind.Array, "A1:B2", null, "D2", false),
                ("E1", FormulaKind.Array, "_xlfn.SEQUENCE(9)", null, "E9", true),
                ("B2", FormulaKind.Shared, "", "0", null, false),
                ("G2", FormulaKind.DataTable, "", null, "G4", false),
            ]);
        cells.ShouldAllBe(static cell => cell.Value == CellValue.Blank.Instance, "the results are the first pass's");
    }

    /// <summary>The second pass costs the unpacked bytes again, and the cap is for both (FS-12 §4).</summary>
    [Fact]
    public void A_workbook_of_more_than_half_the_cap_is_not_read_twice()
    {
        string body = $"""<sheetData><row r="1"><c r="A1"><f>1</f></c></row></sheetData><!--{new string('x', 10_000)}-->""";
        using var governor = new ResourceGovernor(
            ResourceLimits.Defaults with { MaxUncompressedTotal = 18_000 }, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(TestPackage.WithWorksheetBody(body)), governor);
        var graph = OpcPartGraph.Build(package, governor, new ReportBuilder(IntakeMessages.Messages));

        FormulaTextReader.Read(package, graph, governor).ShouldNotBeNull("next to nothing was unpacked before it");
        FormulaTextReader.Read(package, graph, governor).ShouldBeNull("the sheet was unpacked once");
    }

    private static List<Cell> Read(string body)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(TestPackage.WithWorksheetBody(body)), governor);
        var graph = OpcPartGraph.Build(package, governor, new ReportBuilder(IntakeMessages.Messages));
        return FormulaTextReader.Read(package, graph, governor)!
            .ShouldHaveSingleItem().Rows.SelectMany(static row => row.Cells).ToList();
    }
}
