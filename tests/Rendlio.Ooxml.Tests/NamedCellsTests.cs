using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.6: where the reference of a chart and the link of a shape lead. What Excel 16.0.20625 makes of each form was
/// read off its charts and shapes on 31 December 2026.
/// </summary>
public sealed class NamedCellsTests
{
    private static readonly (string Name, int? Sheet, string Text)[] Names =
    [
        ("Sales", null, "S!$A$2:$A$7"),
        ("Sales", 1, "T!$A$1"),
        ("Own", 1, "T!$A$1:$A$3"),
        ("Two", null, "S!$A$1:$A$2,S!$A$5:$A$6"),
        ("Grown", null, "OFFSET(S!$A$1,0,0,COUNTA(S!$G:$G),1)"),
        ("OfAName", null, "Sales"),
        ("OfATable", null, "Orders[Amount]"),
        ("NoTotals", null, "Bare[[#Totals],[Column1]]"),
        ("NoColumn", null, "Orders[Nobody]"),
        ("NoTable", null, "Nobody[Amount]"),
        ("Gone", null, "S!#REF!"),
        ("GoneToo", null, "#REF!"),
        ("GoneInside", null, "OFFSET(S!#REF!,0,0,3,1)"),
        ("Empty", null, "OFFSET(S!$A$1,0,0,0,1)"),
        ("Loose", null, "INDIRECT(\"A2\")"),
        ("Five", null, "5"),
        ("Copied", null, "IFERROR(S!$A$1:$A$5,1)"),
        ("Counted", null, "OFFSET(S!$A$1,0,0,SUBTOTAL(2,S!$A:$A),1)"),
        ("Row", null, "Orders[[#This Row],[Amount]]"),
        ("Tax", null, "S!$A$2:$A$7"),
        ("AfterTax", null, "OFFSET(Tax,0,1)"),
    ];

    [Theory]
    [InlineData("S!$A$2:$A$7", 0, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("S!$A$1:$A$2,S!$A$5", 0, NameTargetKind.Cells, "S!A1:A2 S!A5:A5")]
    [InlineData("[0]!Sales", 0, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("[0]!sALES", 1, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("S!Sales", 1, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("T!Sales", 0, NameTargetKind.Cells, "T!A1:A1")]
    [InlineData("'T'!Sales", 0, NameTargetKind.Cells, "T!A1:A1")]
    [InlineData("[0]!Own", 0, NameTargetKind.Cells, "T!A1:A3")]
    [InlineData("T!Own", 0, NameTargetKind.Cells, "T!A1:A3")]
    [InlineData("S!Own", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!Two", 0, NameTargetKind.Cells, "S!A1:A2 S!A5:A6")]
    [InlineData("[0]!Grown", 0, NameTargetKind.Cells, "S!A1:A5")]
    [InlineData("[0]!OfAName", 1, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("[0]!OfATable", 0, NameTargetKind.Cells, "S!B2:B11")]
    [InlineData("Orders[Amount]", 0, NameTargetKind.Cells, "S!B2:B11")]
    [InlineData("[0]!NoTotals", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!NoColumn", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!NoTable", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!Gone", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!GoneToo", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!NobodyKnows", 0, NameTargetKind.Nowhere, "")]
    [InlineData("Nowhere!Sales", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[1]!Sales", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[1]S!$A$2:$A$7", 0, NameTargetKind.Nowhere, "")]
    [InlineData("[0]!GoneInside", 0, NameTargetKind.Error, "")]
    [InlineData("[0]!Empty", 0, NameTargetKind.Error, "")]
    [InlineData("[0]!Loose", 0, NameTargetKind.Error, "")]
    [InlineData("[0]!Five", 0, NameTargetKind.Value, "")]
    [InlineData("[0]!Copied", 0, NameTargetKind.ValuesOfCells, "S!A1:A5")]
    [InlineData("[0]!Counted", 0, NameTargetKind.NotTold, "")]
    [InlineData("[0]!Row", 0, NameTargetKind.NotTold, "")]
    [InlineData("[0]!Tax", 0, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("[0]!AfterTax", 0, NameTargetKind.Cells, "S!B2:B7")]
    [InlineData("'book.xlsx'!Sales", 0, NameTargetKind.NotTold, "")]
    [InlineData("Sales", 0, NameTargetKind.NoReference, "")]
    [InlineData("OFFSET(S!$A$1,0,0,3,1)", 0, NameTargetKind.NoReference, "")]
    [InlineData("S!#REF!", 0, NameTargetKind.NoReference, "")]
    [InlineData("S!$A$1+1", 0, NameTargetKind.NoReference, "")]
    [InlineData("'S'!$A$1+'T'!Sales", 0, NameTargetKind.NoReference, "")]
    [InlineData("SUM(S!$A$1)+T!Sales", 0, NameTargetKind.NoReference, "")]
    [InlineData("", 0, NameTargetKind.NoReference, "")]
    public void A_chart_finds_the_cells_that_Excel_finds(string reference, int own, NameTargetKind kind, string areas)
    {
        WorkbookModel workbook = Workbook();

        Said(new NamedCells(workbook).Follow(reference, workbook.Sheets[own])).ShouldBe((kind, areas));
    }

    /// <summary>The link of a shape needs no sheet, and it can be a formula.</summary>
    [Theory]
    [InlineData("$A$2", 1, NameTargetKind.Cells, "T!A2:A2")]
    [InlineData("Sales", 0, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("Sales", 1, NameTargetKind.Cells, "T!A1:A1")]
    [InlineData("[0]!Sales", 1, NameTargetKind.Cells, "S!A2:A7")]
    [InlineData("Orders[Amount]", 1, NameTargetKind.Cells, "S!B2:B11")]
    [InlineData("OFFSET(S!$A$1,1,0)", 1, NameTargetKind.Cells, "S!A2:A2")]
    [InlineData("OFFSET($A$1,1,0)", 1, NameTargetKind.Cells, "T!A2:A2")]
    [InlineData("(S!$A$1,S!$A$2)", 0, NameTargetKind.Cells, "S!A1:A1 S!A2:A2")]
    [InlineData("SUM(S!$A$1:$A$2)", 0, NameTargetKind.Value, "")]
    [InlineData("S!$A$1+1", 0, NameTargetKind.NoReference, "")]
    [InlineData("NobodyKnows", 0, NameTargetKind.Nowhere, "")]
    [InlineData("SUBTOTAL(9,S!$A$1:$A$2)", 0, NameTargetKind.NotTold, "")]
    public void A_shape_finds_the_cell_that_Excel_finds(string link, int own, NameTargetKind kind, string areas)
    {
        WorkbookModel workbook = Workbook();

        Said(new NamedCells(workbook).FollowLink(link, workbook.Sheets[own])).ShouldBe((kind, areas));
    }

    /// <summary>A copy of a sheet has parentheses in its name, and a name of its own for each of the original (Excel 16.0.20625, 2027-01-01).</summary>
    [Theory]
    [InlineData("Report (2)", "'Report (2)'")]
    [InlineData("It's (new)", "'It''s (new)'")]
    [InlineData("เดือนที่ (2)", "'เดือนที่ (2)'")]
    public void A_name_is_found_on_a_sheet_with_parentheses_in_its_name(string name, string quoted)
    {
        WorkbookModel workbook = Workbook();
        workbook = workbook with { Sheets = [workbook.Sheets[0], workbook.Sheets[1] with { Name = name }] };
        var cells = new NamedCells(workbook);

        Said(cells.Follow($"{quoted}!Own", workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "T!A1:A3"));
        Said(cells.Follow($"{quoted}!Grown", workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!A1:A5"));
        Said(cells.Follow($"{quoted}!Nobody", workbook.Sheets[0])).ShouldBe((NameTargetKind.Nowhere, ""));
    }

    /// <summary>The name of a file can have them too, and whether it is this one is not known.</summary>
    [Fact]
    public void A_name_of_another_file_is_told_of()
    {
        WorkbookModel workbook = Workbook();

        Said(new NamedCells(workbook).Follow("'Report (1).xlsx'!Sales", workbook.Sheets[0])).ShouldBe((NameTargetKind.NotTold, ""));
    }

    /// <summary>
    /// The signs of a name that are neither letter nor digit: vowel signs, dots that are a sign of their own, <c>²</c> and
    /// <c>€</c> (Excel 16.0.20625, 2027-01-01).
    /// </summary>
    [Theory]
    [InlineData("ยอดขายที่ได้")]
    [InlineData("महीने")]
    [InlineData("שָׁנָה")]
    [InlineData("Umsätze")]
    [InlineData("Fläche_m²")]
    [InlineData("Kosten€")]
    [InlineData("№Menge")]
    [InlineData("Umsatz😀")]
    [InlineData("\\Rate?")]
    public void A_name_is_found_in_every_script(string name)
    {
        WorkbookModel workbook = Workbook();
        workbook = workbook with
        {
            DefinedNames =
            [
                .. workbook.DefinedNames,
                new DefinedName(name, null, "OFFSET(S!$A$1,1,0,6,1)", []),
                new DefinedName("Next", null, $"OFFSET({name},0,1)", []),
            ],
        };
        var cells = new NamedCells(workbook);

        Said(cells.Follow($"[0]!{name}", workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!A2:A7"));
        Said(cells.Follow($"T!{name}", workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!A2:A7"));
        Said(cells.Follow("[0]!Next", workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!B2:B7"));
        Said(cells.FollowLink(name, workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!A2:A7"));
        Said(cells.FollowLink($"OFFSET({name},1,0)", workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!A3:A8"));
        Said(cells.Follow($"[0]!{name}x", workbook.Sheets[1])).ShouldBe((NameTargetKind.Nowhere, ""));
    }

    /// <summary>A table and its columns are called like that as well as the cells (Excel 16.0.20625, 2027-01-01).</summary>
    [Theory]
    [InlineData("बिक्री", "राशि")]
    [InlineData("Flächen_m²", "Größe_m²")]
    public void A_part_of_a_table_is_found_in_every_script(string table, string column)
    {
        WorkbookModel workbook = Workbook();
        Sheet first = workbook.Sheets[0];
        workbook = workbook with
        {
            Sheets = [first with { Tables = [first.Tables[0] with { Name = table, Columns = ["Month", column, "Net"] }] }, workbook.Sheets[1]],
            DefinedNames = [new DefinedName("Sold", null, $"{table}[{column}]", []), new DefinedName("Head", null, $"{table}[[#Headers],[{column}]]", [])],
        };
        var cells = new NamedCells(workbook);
        var area = new DefinedName(DefinedName.PrintArea, 1, $"OFFSET(T!$A$1,0,0,ROWS({table}[{column}]),COLUMNS({table}[#All]))", []);

        Said(cells.Follow("[0]!Sold", workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!B2:B11"));
        Said(cells.Follow($"{table}[{column}]", workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!B2:B11"));
        Said(cells.FollowLink("Head", workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "S!B1:B1"));
        Said(cells.Of(area, workbook.Sheets[1])).ShouldBe((NameTargetKind.Cells, "T!A1:C10"));
    }

    /// <summary>
    /// A print area that counts the cells of another sheet, whose name needs no quotation marks. Its own name goes before
    /// the one of the workbook (Excel 16.0.20625, 2027-01-01).
    /// </summary>
    [Theory]
    [InlineData("Report", "Months")]
    [InlineData("ข้อมูลที่", "เดือน")]
    [InlineData("Fläche_m²", "Räume²")]
    public void A_print_area_asks_another_sheet_in_every_script(string sheet, string name)
    {
        WorkbookModel workbook = Workbook();
        workbook = workbook with
        {
            Sheets = [workbook.Sheets[0], workbook.Sheets[1] with { Name = sheet }],
            DefinedNames = [new DefinedName(name, 1, $"OFFSET({sheet}!$A$1,0,0,3,1)", []), new DefinedName(name, null, "S!$A$1:$A$5", [])],
        };
        var cells = new NamedCells(workbook);

        Said(cells.Of(Area($"ROWS({sheet}!{name})"), workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!A1:B3"));
        Said(cells.Of(Area($"ROWS({name})"), workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!A1:B5"));
        Said(cells.Of(Area($"COUNTA({sheet}!$A$1:$A$9)"), workbook.Sheets[0])).ShouldBe((NameTargetKind.Cells, "S!A1:B1"));

        static DefinedName Area(string rows) => new(DefinedName.PrintArea, 0, $"OFFSET(S!$A$1,0,0,{rows},2)", []);
    }

    /// <summary>A thousand charts can ask for one name that counts a column, and all names have one allowance of steps.</summary>
    [Fact]
    public void A_name_is_worked_out_once()
    {
        WorkbookModel workbook = Workbook();
        var cells = new NamedCells(workbook);

        cells.Follow("[0]!Grown", workbook.Sheets[1]).ShouldBeSameAs(cells.Follow("S!Grown", workbook.Sheets[0]));
    }

    private static (NameTargetKind Kind, string Areas) Said(NameTarget target) =>
        (target.Kind, string.Join(' ', target.Areas.Select(static area => $"{area.Sheet}!{A1Text.Range(area.Range)}")));

    private static WorkbookModel Workbook() =>
        PrintAreaFormulaTests.WithTables(PrintAreaFormulaTests.Workbook("Global")) with
        {
            DefinedNames =
            [
                .. Names.Select(static name => new DefinedName(
                    name.Name, name.Sheet, name.Text, DefinedNameGrammar.TryParse(name.Text, out IReadOnlyList<NameArea>? areas) ? areas : [])),
            ],
        };
}
