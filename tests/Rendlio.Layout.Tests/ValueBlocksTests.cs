using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.2: from which column on the values of a page count that hang together with values on the pages above and below it.
/// </summary>
/// <remarks>
/// Every case of the first test was printed by Excel (16.0.20625), on pages of 52 rows. Here a page has four, and its first
/// column is D: a dot is an empty cell, and each other sign a value.
/// </remarks>
public sealed class ValueBlocksTests
{
    private const int PageColumn = 4;

    [Theory]
    [InlineData("a value above, the next column without a gap down to the page", 2, 4, "...xx ....x ....x ....x | ....x ....x")]
    [InlineData("the same with a row left out", 2, 5, "...xx ....x ..... ....x | ....x ....x")]
    [InlineData("the same with the first row of the page left out", 2, 5, "...xx ....x ....x ....x | ..... ....x")]
    [InlineData("a row left out further down", 3, 5, "...xx ....x ....x ....x | ....x ..... ....x ....x | ....x")]
    [InlineData("a value above, one column between", 2, 6, "...x.x .....x .....x .....x | .....x")]
    [InlineData("a value below, the next column without a gap", 1, 5, "....x ....x ....x ....x | ....x ...xx")]
    [InlineData("a value right below, the next column down to the page's last row", 1, 5, "....x ....x ....x ....x | ...x. ....x")]
    [InlineData("a value below, the last column of the page before without a gap", 1, 4, "..x.x ..x.x ..x.x ..x.x | ..x.x ..xxx")]
    [InlineData("the same, and the value touches it at a corner", 1, 4, "..x.x ..x.x ..x.x ..x.x | ..x.x ...xx")]
    [InlineData("the same with a row left out", 1, 5, "..x.x ..x.x ..x.x ..x.x | ....x ..xxx")]
    [InlineData("a column further to the left without a gap", 1, 5, ".x..x .x..x .x..x .x..x | .x..x .x.xx")]
    [InlineData("joined by the first row and a column far behind", 2, 4, "...xxxxx .......x .......x .......x | .......x")]
    [InlineData("the same without the first row", 2, 8, "...x...x .......x .......x .......x | .......x")]
    [InlineData("nothing to the left of the stop anywhere", 2, 5, "....x ....x ....x ....x | ....x ....x")]
    public void A_value_of_another_page_counts_where_it_hangs_together_with_the_page(string what, int page, int column, string rows)
    {
        string[] pages = rows.Split(" | ");
        (Sheet sheet, _) = Drawn(rows.Replace("| ", string.Empty, StringComparison.Ordinal).Split(' '));
        int top = 1 + pages.Take(page - 1).Sum(static each => each.Split(' ').Length);
        int last = top + pages[page - 1].Split(' ').Length - 1;

        First(sheet, top, last).ShouldBe(column, what);
    }

    [Fact]
    public void A_merged_range_with_a_value_hangs_together_with_all_its_rows()
    {
        (Sheet sheet, _) = Drawn(["...xx", "....x", ".....", ".....", ".....", "....x"]);

        First(sheet with { Merges = [Range("E2", "E5")] }, 5, 6).ShouldBe(PageColumn);
        First(sheet with { Merges = [Range("E3", "E5")] }, 5, 6).ShouldBe(5, "an empty one does not");
    }

    /// <summary>Against the rule as it is told: which cells can be reached from one another.</summary>
    [Fact]
    public void Blocks_are_those_a_walk_from_cell_to_cell_finds()
    {
        var random = new Random(1980);
        for (int sheet = 0; sheet < 400; sheet++)
        {
            double[] density = [.. Enumerable.Range(0, 9).Select(_ => random.NextDouble())];
            string[] rows = [.. Enumerable.Range(0, 20).Select(_ => random.NextDouble() < 0.1
                ? new string('.', density.Length)
                : string.Concat(density.Select(each => random.NextDouble() < each ? 'x' : '.')))];
            (Sheet drawn, HashSet<(int Row, int Column)> cells) = Drawn(rows);
            for (int top = 1; top <= 20; top += 4)
            {
                First(drawn, top, top + 3).ShouldBe(Walked(cells, top, top + 3), $"rows {top} to {top + 3} of {string.Join(' ', rows)}");
            }

            // All pages of the sheet, one beside the other and one below the other: then others are gone through once for all columns.
            var blocks = new ValueBlocks(drawn, new MergeIndex([]));
            foreach ((int column, int top) in Enumerable.Range(0, 45).Select(static at => ((at / 5) + 1, ((at % 5) * 4) + 1)).OrderBy(_ => sheet % 2 == 0 ? 0 : random.Next()))
            {
                First(blocks, drawn, top, top + 3, column).ShouldBe(
                    Walked(cells, top, top + 3, column), $"rows {top} to {top + 3} from column {column} on of {string.Join(' ', rows)}");
            }
        }
    }

    /// <summary>Thousands of pages can stand beside each other, and all of them ask for the same rows of a large sheet.</summary>
    [Fact]
    public void Pages_beside_each_other_do_not_go_through_the_sheet_once_each()
    {
        (Sheet sheet, _) = Drawn([.. Enumerable.Repeat(new string('.', 1_000) + "x", 2_000)]);
        var blocks = new ValueBlocks(sheet, new MergeIndex([]));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int column = 1; column <= 1_000; column++)
        {
            blocks.From(column, 1, 40, CellRef.MaxColumn + 1).ShouldBe(1_001);
        }

        // Each time through keeps four bytes for a row, or for a column where it is done once for all of them.
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    private static int First(Sheet sheet, int top, int last) => First(new ValueBlocks(sheet, new MergeIndex(sheet.Merges)), sheet, top, last, PageColumn);

    private static int First(ValueBlocks blocks, Sheet sheet, int top, int last, int pageColumn)
    {
        int own = sheet.Rows.Where(row => row.Index1 >= top && row.Index1 <= last)
            .SelectMany(static row => row.Cells)
            .Select(static cell => cell.Ref.Col1)
            .Where(column => column >= pageColumn)
            .DefaultIfEmpty(CellRef.MaxColumn + 1)
            .Min();
        return blocks.From(pageColumn, top, last, own);
    }

    private static int Walked(HashSet<(int Row, int Column)> cells, int top, int last, int pageColumn = PageColumn)
    {
        HashSet<(int Row, int Column)> left = [.. cells.Where(cell => cell.Column <= pageColumn || cell.Row <= last)];
        int first = CellRef.MaxColumn + 1;
        foreach ((int Row, int Column) start in cells.Where(cell => cell.Row >= top && cell.Row <= last))
        {
            if (!left.Remove(start))
            {
                continue;
            }

            Stack<(int Row, int Column)> open = new([start]);
            while (open.TryPop(out (int Row, int Column) at))
            {
                first = at.Column >= pageColumn ? Math.Min(first, at.Column) : first;
                for (int place = 0; place < 9; place++)
                {
                    (int Row, int Column) next = (at.Row + (place / 3) - 1, at.Column + (place % 3) - 1);

                    // From the page to what stands below it the way leads through its first column and what is left of it alone.
                    bool leaves = Math.Min(at.Row, next.Row) == last && at.Row != next.Row;
                    if (!(leaves && Math.Max(at.Column, next.Column) > pageColumn) && left.Remove(next))
                    {
                        open.Push(next);
                    }
                }
            }
        }

        return first;
    }

    private static (Sheet Sheet, HashSet<(int Row, int Column)> Cells) Drawn(string[] rows)
    {
        HashSet<(int Row, int Column)> cells = [];
        List<Row> drawn = [];
        for (int row = 1; row <= rows.Length; row++)
        {
            int[] columns = [.. Enumerable.Range(1, rows[row - 1].Length).Where(column => rows[row - 1][column - 1] != '.')];
            cells.UnionWith(columns.Select(column => (row, column)));
            drawn.Add(PlainRow(row, [.. columns.Select(column => TestSheets.Text(new CellRef(row, column).ToA1(), "x", 0))]));
        }

        return (Of([.. drawn]), cells);
    }
}
