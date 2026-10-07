using System.Text;
using System.Xml;
using Rendlio.Tools.ZooSweep;

namespace ZooSweep.Tests;

/// <summary>
/// AT-16..AT-24 — the FS-01 <b>OPEN-9</b> counters. The three committed
/// <c>PARSE/sheetdata-unordered</c> fixtures are the calibration: each isolates exactly one of
/// the shapes OPEN-9 asks about, so a census that agrees with all three is measuring what the
/// decision record meant.
/// </summary>
public sealed class Open9CensusTests
{
    private const string Fixture = "PARSE/sheetdata-unordered";

    [Fact]
    public void AT16_Out_of_order_rows_are_counted_and_agree_with_the_engines_W1030()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture(Fixture, "input.xlsx", "rows.xlsx");

        SweepRun run = dataset.Sweep();

        run.Field("rows.xlsx", "rows_ooo").ShouldBe("1");
        run.Field("rows.xlsx", "cells_ooo").ShouldBe("0");
        run.Field("rows.xlsx", "warnings").ShouldBe("W1030=1");
    }

    [Fact]
    public void AT17_Out_of_order_cells_are_counted_separately_from_rows()
    {
        // W1030 cannot answer this: FS-01 §3 fires it once per sheet for either shape. Splitting
        // the two is the whole reason the census exists rather than a warning tally.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture(Fixture, "input-cells-unordered.xlsx", "cells.xlsx");

        SweepRun run = dataset.Sweep();

        run.Field("cells.xlsx", "rows_ooo").ShouldBe("0");
        run.Field("cells.xlsx", "cells_ooo").ShouldBe("1");
        run.Field("cells.xlsx", "warnings").ShouldBe("W1030=1");
    }

    [Fact]
    public void AT18_An_all_implicit_workbook_is_counted_and_warns_about_nothing()
    {
        // OPEN-9's control. §3 makes an omitted @r ordinary in-contract input that is never warned
        // about, so this file has to show in the implicit columns and nowhere else.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture(Fixture, "input-implicit-r.xlsx", "implicit.xlsx");

        SweepRun run = dataset.Sweep();

        run.Field("implicit.xlsx", "rows_no_r").ShouldBe("3");
        run.Field("implicit.xlsx", "cells_no_r").ShouldBe("5");
        run.Field("implicit.xlsx", "rows_ooo").ShouldBe("0");
        run.Field("implicit.xlsx", "cells_ooo").ShouldBe("0");
        run.Field("implicit.xlsx", "warnings").ShouldBe("-");
    }

    [Fact]
    public void AT19_The_aggregate_cross_checks_the_census_against_W1030()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture(Fixture, "input.xlsx", "rows.xlsx")
            .WithFixture(Fixture, "input-cells-unordered.xlsx", "cells.xlsx")
            .WithFixture(Fixture, "input-implicit-r.xlsx", "implicit.xlsx");

        SweepRun run = dataset.Sweep();

        run.Aggregate.ShouldContain("| With an out-of-order `row/@r` | 1 | 1 |");
        run.Aggregate.ShouldContain("| With an out-of-order `c/@r` in a row | 1 | 1 |");
        run.Aggregate.ShouldContain("the engine raised **W1030** on 2 file(s); this census found");
        run.Aggregate.ShouldContain("an out-of-order row or cell in 2 file(s)");
    }

    [Fact]
    public void AT20_A_repeated_index_is_a_duplicate_and_not_out_of_order()
    {
        // FS-01 §3 makes out of order "a row/@r LOWER than a preceding row's"; WorksheetReader's
        // own comment spells out that equal is not lower (OPEN-23 (d)). Folding the two together
        // is the easy way to overstate OPEN-9's frequency, so they get separate columns.
        OrderCensus census = Scan("""
            <row r="1"><c r="A1"/><c r="A1"/></row>
            <row r="2"/>
            <row r="2"/>
            """);

        census.RowsDuplicate.ShouldBe(1);
        census.RowsOutOfOrder.ShouldBe(0);
        census.CellsDuplicate.ShouldBe(1);
        census.CellsOutOfOrder.ShouldBe(0);
    }

    [Fact]
    public void AT21_An_unaddressable_index_is_counted_as_unusable_and_left_out_of_the_comparison()
    {
        // The shape that first made this census disagree with the engine: POI's
        // clusterfuzz-minimised workbook carries r="231999999999940" immediately before r="23".
        // Read as an ordinary index it makes the next row look out of order and invents a finding;
        // the engine reads it as W2010 plus the implicit rule and reports no W1030, correctly.
        OrderCensus census = Scan("""
            <row r="22"/>
            <row r="231999999999940"/>
            <row r="23"/>
            <row r="1048577"/>
            <row r="not-a-number"/>
            """);

        census.Rows.ShouldBe(5);
        census.UnusableRefs.ShouldBe(3);
        census.RowsOutOfOrder.ShouldBe(0);
    }

    [Fact]
    public void AT22_A_column_beyond_XFD_is_unusable_rather_than_a_huge_index()
    {
        OrderCensus census = Scan("""
            <row r="1"><c r="A1"/><c r="XFE1"/><c r="AAAA1"/><c r="B1"/></row>
            """);

        census.Cells.ShouldBe(4);
        census.UnusableRefs.ShouldBe(2);
        census.CellsOutOfOrder.ShouldBe(0);
    }

    [Fact]
    public void AT23_Rows_outside_sheetData_are_not_counted()
    {
        // An extLst payload, or an MC branch the engine did not take, can hold elements with these
        // names. Counting them would put rows into the population that no producer wrote as sheet
        // content.
        OrderCensus census = Scan(
            """
            <row r="5"/>
            """,
            trailer: """<extLst><ext><row r="1"/><row r="1"/></ext></extLst>""");

        census.Rows.ShouldBe(1);
        census.RowsDuplicate.ShouldBe(0);
    }

    [Fact]
    public void AT24_An_implicit_row_after_an_explicit_one_continues_from_it()
    {
        // §3: "when absent the index is previous row + 1". A cursor that reset would make the next
        // explicit row look out of order.
        OrderCensus census = Scan("""
            <row r="10"/>
            <row/>
            <row r="12"/>
            """);

        census.RowsWithoutR.ShouldBe(1);
        census.RowsOutOfOrder.ShouldBe(0);
        census.RowsDuplicate.ShouldBe(0);
    }

    /// <summary>
    /// Scans a worksheet part built around the given <c>sheetData</c> content. Driving
    /// <see cref="SheetOrderScanner"/> through a plain reader keeps these cases to the markup
    /// they are about — an out-of-grid <c>@r</c> is a shape no committed fixture carries, and
    /// minting a binary fixture for each would be a worse trade than XML in the test.
    /// </summary>
    private static OrderCensus Scan(string rows, string trailer = "")
    {
        string part =
            """<?xml version="1.0" encoding="UTF-8"?>"""
            + """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
            + "<sheetData>" + rows + "</sheetData>" + trailer + "</worksheet>";

        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(part));
        using var reader = XmlReader.Create(bytes, new XmlReaderSettings { CloseInput = false });
        return SheetOrderScanner.Scan(reader);
    }
}
