using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// A text that runs to the left over its neighbours takes away the borders it runs over, and none beyond the value that
/// stops it (FS-03 §9.3). <c>LAY/page-windows</c> has a text that a value stops on its right.
/// </summary>
public sealed class TextOverBordersPageTests
{
    private const int TextColumn = 8;

    /// <summary>Which cells of a row of ten still show their left border (measured 2026-12-31, Excel 16.0.20625).</summary>
    /// <param name="stop">The column of the value to the left of the text; zero for none.</param>
    /// <param name="drawn">The columns whose border Excel draws.</param>
    [Theory]
    [InlineData(0, new[] { 1, 9, 10 })]
    [InlineData(3, new[] { 1, 2, 3, 4, 9, 10 })]
    [InlineData(5, new[] { 1, 2, 3, 4, 5, 6, 9, 10 })]
    public void A_text_that_runs_to_the_left_takes_no_border_beyond_the_value_that_stops_it(int stop, int[] drawn)
    {
        // The left border of each column has a colour of its own, so a line on the page names its cell.
        int[] columns = [.. Enumerable.Range(1, 10)];
        StyleTable styles = Styles(
            [
                Xf(),
                .. columns.Select(static column => column == TextColumn
                    ? Xf(borderId: column) with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Right } }
                    : Xf(borderId: column)),
            ],
            borders:
            [
                BorderRecord.None,
                .. columns.Select(static column => BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, Colour(column)) }),
            ]);
        Sheet sheet = Of(
            [
                PlainRow(1, [.. columns.Select(column => new CellRef(1, column).ToA1()).Select((at, index) =>
                    index + 1 == TextColumn ? TestSheets.Text(at, "A text that runs to the left over many cells beside it and further", index + 1)
                    : index + 1 == stop ? Number(at, 1, index + 1)
                    : Blank(at, index + 1))]),
            ],
            columns: [ColumnsOfWidth(1, 10, 6)]);

        IReadOnlyList<IrOp> ops = CfTestRules.Page(sheet, styles).Ops;

        columns.Where(column => ops.OfType<IrLineOp>().Any(line => line.Rgba == Colour(column).Value)).ShouldBe(drawn);
    }

    private static Rgba Colour(int column) => Rgba.FromRgb((uint)(0xFF0000 + column));
}
