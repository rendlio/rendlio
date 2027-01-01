using System.Globalization;
using System.Security;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-11 §2.4: a cell whose saved value depends on more than the cells of its workbook is named in the report.
/// </summary>
public sealed class SavedFormulaTests
{
    [Theory]
    [InlineData("TODAY()", true, false)]
    [InlineData("today()+7", true, false)]
    [InlineData("TEXT(NOW(),\"d.m.yyyy\")", true, false)]
    [InlineData("-RAND()", true, false)]
    [InlineData("_xlfn.RANDARRAY(2,2)", true, false)]
    [InlineData("SUM(OFFSET($A$1,0,0,3))", true, false)]
    [InlineData("IF('It''s 2026'!B1=\"a \"\"b\",CUBESETCOUNT(A1),1)", true, false)]
    [InlineData("Table1[a']b'[c]+RAND()", true, false)]
    [InlineData("TODAY()-[1]Sheet1!A1", true, true)]
    [InlineData("[1]Sheet1!A1", false, true)]
    [InlineData("SUM([12]Sheet1:Sheet3!A1)", false, true)]
    [InlineData("'[2]My sheet'!$B$4", false, true)]
    [InlineData("[3]!Rate*A1", false, true)]
    [InlineData("Table1[2026]*[1]!Rate", false, true)]

    // [0] is the workbook itself, and a number in the brackets of a table is a column of it.
    [InlineData("[0]!Rate", false, false)]
    [InlineData("SUM(Table1[2026])", false, false)]
    [InlineData("Table1[[#This Row],[2026]]", false, false)]
    [InlineData("Table1[[2025]:[2026]]", false, false)]
    [InlineData("SUM(बिक्री[2026])", false, false)]
    [InlineData("SUM(Fläche_m²[2026])", false, false)]
    [InlineData("[1", false, false)]
    [InlineData("[]Sheet1!A1", false, false)]

    // The same letters in a text, in a name and in another function.
    [InlineData("\"RAND()\"", false, false)]
    [InlineData("\"[1]Sheet1!A1\"", false, false)]
    [InlineData("'NOW()'!A1", false, false)]
    [InlineData("Today!A1+Now", false, false)]
    [InlineData("MYRAND()", false, false)]
    [InlineData("My.NOW()", false, false)]
    [InlineData("my_cell(1)", false, false)]
    [InlineData("m²NOW()", false, false)]
    [InlineData("Table1[RAND()]", false, false)]
    [InlineData("SUM(A1:A3)", false, false)]
    [InlineData("", false, false)]
    [InlineData("\"", false, false)]
    [InlineData("'", false, false)]
    [InlineData("]'[", false, false)]
    public void A_formulas_text_says_what_its_saved_value_depends_on(string formula, bool more, bool another)
    {
        WorksheetRunResult run = Read(
            $"""<row r="1"><c r="A1"><f>{SecurityElement.Escape(formula)}</f><v>1</v></c></row>""");
        Cells(run, Features.F_REC_Volatile).ShouldBe(more ? ["A1"] : []);
        Cells(run, Features.F_REC_ExternalRef).ShouldBe(another ? ["A1"] : []);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_formula_that_was_filled_down_is_named_in_every_cell_that_shows_a_value()
    {
        // The file has the text once, for the first cell, and the others have its number.
        WorksheetRunResult run = Read(
            """
            <row r="1"><c r="A1"><f t="shared" ref="A1:A4" si="0">RAND()</f><v>0.1</v></c><c r="B1"><f t="shared" ref="B1:B4" si="1">A1+1</f><v>1.1</v></c></row>
            <row r="2"><c r="A2"><f t="shared" si="0"/><v>0.2</v></c><c r="B2"><f t="shared" si="1"/><v>1.2</v></c></row>
            <row r="3"><c r="A3"><f t="shared" si="0"/></c><c r="B3"><f t="shared" si="2"/><v>1</v></c></row>
            <row r="4"><c r="A4" t="e"><f t="shared" si="0"/><v>#REF!</v></c><c r="C4"><v>7</v></c></row>
            """);

        // A3 has no saved value: it prints empty, which F-REC-missing-cache says.
        Cells(run, Features.F_REC_Volatile).ShouldBe(["A1", "A2", "A4"]);
        run.Feature(Features.F_REC_Volatile, FeatureStatus.Skipped).Detail.ShouldBe(CachedValues.VolatileDetail);
    }

    /// <summary>In Turkish a small i is not the small form of a capital I. The names of functions are not Turkish.</summary>
    [Fact]
    public void A_function_in_small_letters_is_found_on_a_Turkish_computer()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            WorksheetRunResult run = Read("""<row r="1"><c r="A1"><f>sum(indirect("B1:B3"))</f><v>1</v></c></row>""");
            Cells(run, Features.F_REC_Volatile).ShouldBe(["A1"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static WorksheetRunResult Read(string rows) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody($"<sheetData>{rows}</sheetData>"));

    private static string[] Cells(WorksheetRunResult run, string feature) => !run.HasFeature(feature, FeatureStatus.Skipped)
        ? []
        : [.. run.Feature(feature, FeatureStatus.Skipped).Locations.Select(static location => location.Ref!)];
}
