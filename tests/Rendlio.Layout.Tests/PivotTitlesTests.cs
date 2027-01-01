using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6.7 on a pivot table built by hand: the label of an item stands once more at the head of the page that goes on
/// with it, where the cell is empty. What Excel prints is <see cref="PivotStyleFixtureTests"/>' business.
/// </summary>
public sealed class PivotTitlesTests
{
    [Theory]
    [InlineData(null, "Ash")]
    [InlineData("own", "own")]
    public void A_cell_with_content_of_its_own_keeps_it(string? own, string shown)
    {
        Cell[] third = own is null ? [TestSheets.Text("B3", "Arn")] : [TestSheets.Text("A3", own), TestSheets.Text("B3", "Arn")];
        Sheet sheet = Of([PlainRow(2, TestSheets.Text("A2", "Ash"), TestSheets.Text("B2", "Alm")), PlainRow(3, third)]) with { PivotTables = [TwoItems(breaksPages: false)] };
        var titles = new PivotTitles();
        titles.Add(sheet, static (format, _, _) => format);

        Row printed = titles.On("Sheet1", sheet.Rows[1], firstRow: 3, firstColumn: 1);

        printed.Cells.Select(static cell => ((CellValue.Text)cell.Value).Value.Runs[0].Text).ShouldBe([shown, "Arn"]);
    }

    /// <summary>A1:C8: one heading, two items of three rows each, with the inner field's labels in column B, and the grand totals.</summary>
    internal static SheetPivotTable TwoItems(bool breaksPages)
    {
        PivotLine begins = new(PivotLineKind.Item, Level: 0, Labels: 2);
        PivotLine goesOn = new(PivotLineKind.Item, Level: 1, Labels: 1);
        var inner = new PivotAxisField(IsValues: false, Outline: false, Compact: false, BreaksPages: false);
        return new SheetPivotTable("P", Range("A1", "C8"), FirstHeaderRow: 1, FirstDataRow: 1, FirstDataColumn: 2, Style: null)
        {
            Rows = new PivotAxis(
                [inner with { BreaksPages = breaksPages }, inner],
                [begins, goesOn, goesOn, begins, goesOn, goesOn, new PivotLine(PivotLineKind.GrandTotal, Level: 0, Labels: 1)]),
            HasValues = true,
            RepeatsLabels = true,
        };
    }
}
