using System.Collections.Immutable;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §6.9: the looks a table can ask for, as <see cref="StyleTableReader"/> reads them from <c>tableStyles</c> and
/// finds them among the ones that come with Excel.
/// </summary>
public sealed class TableStyleReaderTests
{
    private const string Formats =
        """<dxfs count="2"><dxf><font><b/></font></dxf><dxf><border><left style="thin"/><vertical style="medium"/><horizontal style="hair"/></border></dxf></dxfs>""";

    [Fact]
    public void A_style_has_its_parts_with_their_formats_and_their_sizes()
    {
        TableStyle style = Read(Style(
            "S",
            """<tableStyleElement type="firstRowStripe" size="3" dxfId="1"/><tableStyleElement type="headerRow" dxfId="0"/>"""))
            .Table.TableStyles["s"];

        style.Name.ShouldBe("S");
        style.Elements.Select(static element => (element.Part, element.Size))
            .ShouldBe([(TableStylePart.FirstRowStripe, 3), (TableStylePart.HeaderRow, 1)]);
        style.Elements[1].Format.Font!.Bold.ShouldBe(true);
        DxfBorder lines = style.Elements[0].Format.Border!;
        lines.Left!.Style.ShouldBe(BorderStyle.Thin);
        lines.Vertical!.Style.ShouldBe(BorderStyle.Medium);
        lines.Horizontal!.Style.ShouldBe(BorderStyle.Hair);
        lines.Right.ShouldBeNull();
    }

    [Theory]
    [InlineData("""<tableStyleElement type="nothingKnown" dxfId="0"/>""")]
    [InlineData("""<tableStyleElement dxfId="0"/>""")]
    [InlineData("""<tableStyleElement type="headerRow"/>""")]
    [InlineData("""<x:own xmlns:x="urn:rendlio-tests:not-understood"><tableStyleElement type="headerRow" dxfId="0"/></x:own>""")]
    public void What_says_nothing_about_a_part_of_a_table_is_left_out(string element)
    {
        StyleRunResult run = Read(Style("S", element + """<tableStyleElement type="totalRow" dxfId="0"/>"""));

        run.Table.TableStyles["S"].Elements.ShouldHaveSingleItem().Part.ShouldBe(TableStylePart.TotalRow);
        run.Warnings.ShouldBeEmpty();
    }

    /// <summary>A style may be for pivot tables, for tables or for both: the parts of either are read.</summary>
    [Fact]
    public void Every_part_that_a_style_can_name_is_read()
    {
        string[] names =
        [
            "wholeTable", "headerRow", "totalRow", "firstColumn", "lastColumn", "firstRowStripe", "secondRowStripe",
            "firstColumnStripe", "secondColumnStripe", "firstHeaderCell", "lastHeaderCell", "firstTotalCell", "lastTotalCell",
            "firstSubtotalColumn", "secondSubtotalColumn", "thirdSubtotalColumn", "firstSubtotalRow", "secondSubtotalRow",
            "thirdSubtotalRow", "blankRow", "firstColumnSubheading", "secondColumnSubheading", "thirdColumnSubheading",
            "firstRowSubheading", "secondRowSubheading", "thirdRowSubheading", "pageFieldLabels", "pageFieldValues",
        ];

        Read(Style("S", string.Concat(names.Select(static name => $"""<tableStyleElement type="{name}" dxfId="0"/>"""))))
            .Table.TableStyles["S"].Elements.Select(static element => element.Part.ToString())
            .ShouldBe(names.Select(static name => char.ToUpperInvariant(name[0]) + name[1..]), ignoreOrder: true);
        Enum.GetNames<TableStylePart>().Length.ShouldBe(names.Length);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-4")]
    [InlineData("many")]
    public void A_band_has_one_row_at_least(string size)
    {
        Read(Style("S", $"""<tableStyleElement type="firstRowStripe" size="{size}" dxfId="0"/>"""))
            .Table.TableStyles["S"].Elements.ShouldHaveSingleItem().Size.ShouldBe(1);
    }

    [Fact]
    public void A_format_that_the_workbook_does_not_have_is_left_out_and_named_once()
    {
        StyleRunResult run = Read(
            Style("S", """<tableStyleElement type="headerRow" dxfId="7"/><tableStyleElement type="totalRow" dxfId="1"/>""")
            + Style("T", """<tableStyleElement type="headerRow" dxfId="7"/>"""));

        run.Table.TableStyles["S"].Elements.ShouldHaveSingleItem().Part.ShouldBe(TableStylePart.TotalRow);
        run.Table.TableStyles["T"].Elements.ShouldBeEmpty();
        run.Warning(ParseWarnings.DxfIndexOutOfRange).Message.ShouldContain("7");
    }

    [Fact]
    public void An_escape_in_the_name_of_a_style_stays_as_it_is_written()
    {
        // Excel reads the one in tableStyleInfo/@name and not this one (§4.11).
        Read(Style("a_x000a_b", string.Empty)).Table.TableStyles.ShouldContainKey("a_x000a_b");
    }

    [Fact]
    public void Of_two_styles_with_one_name_the_first_counts()
    {
        const string header = """<tableStyleElement type="headerRow" dxfId="0"/>""";
        const string total = """<tableStyleElement type="totalRow" dxfId="0"/>""";

        ImmutableDictionary<string, TableStyle> styles = Read(Style("Mine", header) + Style("mINE", total)).Table.TableStyles;

        styles.Count.ShouldBe(1);
        styles["MINE"].Elements.ShouldHaveSingleItem().Part.ShouldBe(TableStylePart.HeaderRow);
    }

    [Fact]
    public void Excels_own_are_there_where_a_sheet_has_a_table_with_or_without_a_style_part()
    {
        StyleRun.Build(StylePackage.WithoutStyles()).Table.TableStyles.ShouldBeEmpty();
        StyleRun.Build(StylePackage.With(StylePackage.CellFormats(1))).Table.TableStyles.ShouldBeEmpty();

        // Measured on 2026-12-31: Excel gives a table its style in a workbook that has no xl/styles.xml.
        ImmutableDictionary<string, TableStyle> styles = StyleRun.Build(TestPackage.WithWorksheetBody(
            """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", "table", "../tables/table1.xml")],
            ("xl/tables/table1.xml", "<table/>"))).Table.TableStyles;

        // The 60 for tables and the 84 for pivot tables.
        styles.Count.ShouldBe(144);
        styles["tablestylelight1"].Elements.ShouldContain(static element => element.Part == TableStylePart.HeaderRow);
    }

    [Fact]
    public void A_style_of_the_workbook_that_has_the_name_of_one_of_Excels_gives_way()
    {
        // The workbook's own TableStyleMedium9 fills the whole table and says no more.
        StyleTable styles = StyleRun.BuildFile(RepoPaths.FixtureInput("STY/table-style-parts")).Table;

        styles.TableStyles["TableStyleMedium9"].Elements.Count.ShouldBeGreaterThan(1);
        styles.TableStyles.ShouldContainKey("Mine");
    }

    private static StyleRunResult Read(string tableStyles) => StyleRun.Build(StylePackage.With(
        "<fonts><font/></fonts><fills><fill/></fills><borders><border/></borders><cellStyleXfs><xf/></cellStyleXfs>"
        + StylePackage.CellFormats(1) + Formats + "<tableStyles>" + tableStyles + "</tableStyles>"));

    private static string Style(string name, string elements) => $"""<tableStyle name="{name}">{elements}</tableStyle>""";
}
