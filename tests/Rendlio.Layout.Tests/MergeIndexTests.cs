using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two questions FS-03 §8 asks of <c>mergeCells</c> before §8.9's merge layout lands: whether a
/// cell is covered by a merged range, and whether it is that range's anchor.
/// </summary>
public sealed class MergeIndexTests
{
    private static CellRange Range(int fromRow, int fromCol, int toRow, int toCol) =>
        new(new CellRef(fromRow, fromCol), new CellRef(toRow, toCol));

    [Fact]
    public void A_cell_inside_a_range_is_covered_and_one_outside_it_is_not()
    {
        var index = new MergeIndex([Range(2, 2, 4, 5)]);

        index.Covering(2, 2).ShouldBe(Range(2, 2, 4, 5));
        index.Covering(4, 5).ShouldBe(Range(2, 2, 4, 5));
        index.Covering(3, 3).ShouldBe(Range(2, 2, 4, 5));

        // Each edge, one step out — a range test that was inclusive on one side only would pass a
        // sample taken from the middle.
        index.Covering(1, 3).ShouldBeNull();
        index.Covering(5, 3).ShouldBeNull();
        index.Covering(3, 1).ShouldBeNull();
        index.Covering(3, 6).ShouldBeNull();
    }

    [Fact]
    public void Only_the_top_left_member_is_the_anchor()
    {
        // §8.9: "Content, alignment, wrap, rotation come from the top-left anchor cell only; values
        // stored in non-anchor members are ignored."
        CellRange merge = Range(2, 2, 4, 5);

        MergeIndex.IsAnchor(merge, 2, 2).ShouldBeTrue();
        MergeIndex.IsAnchor(merge, 2, 3).ShouldBeFalse();
        MergeIndex.IsAnchor(merge, 3, 2).ShouldBeFalse();
        MergeIndex.IsAnchor(merge, 4, 5).ShouldBeFalse();
    }

    [Fact]
    public void The_first_covering_range_is_the_answer_because_FS01_already_rejected_overlaps()
    {
        // FS-01 §4.7 raises W1008 and drops an overlapping range, so a cell is in at most one — the
        // index does not have to choose between two and does not pretend to.
        var index = new MergeIndex([Range(1, 1, 1, 2), Range(3, 3, 3, 4)]);

        index.Covering(1, 1).ShouldBe(Range(1, 1, 1, 2));
        index.Covering(3, 4).ShouldBe(Range(3, 3, 3, 4));
        index.Covering(2, 2).ShouldBeNull();
    }

    [Fact]
    public void A_row_is_answered_the_same_way_however_many_times_it_is_asked()
    {
        // An answer that depended on what was asked before would make a page's layout depend on the
        // order its cells were walked.
        var index = new MergeIndex([Range(7, 1, 7, 3)]);

        for (int repeat = 0; repeat < 3; repeat++)
        {
            index.Covering(7, 2).ShouldBe(Range(7, 1, 7, 3));
            index.Covering(7, 9).ShouldBeNull();
            index.Covering(8, 2).ShouldBeNull();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(CellRef.MaxColumn)]
    public void A_title_over_every_merged_column_of_a_sheet_is_found_in_each_of_them(int columns)
    {
        // A1:D1 and nothing merged further right: where the columns are a power of two, the range is as wide
        // as all that the index divides, and stands in the one part that is not a half of another.
        var index = new MergeIndex([Range(1, 1, 1, columns), Range(3, 1, 4, columns)]);

        foreach (int column in new[] { 1, (columns + 1) / 2, columns })
        {
            index.Covering(1, column).ShouldBe(Range(1, 1, 1, columns));
            index.Covering(2, column).ShouldBeNull();
            index.Covering(4, column).ShouldBe(Range(3, 1, 4, columns));
        }

        index.Covering(1, columns + 1).ShouldBeNull();
    }

    [Fact]
    public void Every_cell_gets_the_range_a_search_through_all_of_them_finds()
    {
        // Ranges of every height and width over a small grid, each kept if it overlaps none before it, so
        // that they end in the same row, in the same column and next to each other in every combination.
        List<CellRange> merges = [];
        uint state = 12;
        for (int candidate = 0; candidate < 4_000; candidate++)
        {
            int row = Next(120), column = Next(70);
            CellRange range = Range(
                row + 1, column + 1, row + 1 + Next(1 + Next(60)), column + 1 + Next(1 + Next(40)));
            if (!merges.Exists(kept => Intersect(kept, range)))
            {
                merges.Add(range);
            }
        }

        merges.Count.ShouldBeGreaterThan(200);
        var index = new MergeIndex(merges);
        for (int row = 1; row <= 200; row++)
        {
            for (int column = 1; column <= 130; column++)
            {
                CellRange? expected = merges.Where(merge => Intersect(merge, Range(row, column, row, column)))
                    .Select(static merge => (CellRange?)merge).SingleOrDefault();
                index.Covering(row, column).ShouldBe(expected, $"R{row}C{column}");
            }
        }

        int Next(int below)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (int)(state % (uint)below);
        }

        static bool Intersect(CellRange a, CellRange b) =>
            a.From.Row1 <= b.To.Row1 && a.To.Row1 >= b.From.Row1
            && a.From.Col1 <= b.To.Col1 && a.To.Col1 >= b.From.Col1;
    }

    [Fact]
    public void A_question_costs_no_memory_however_many_ranges_its_row_meets()
    {
        // Sixteen thousand ranges as tall as the sheet are a file of half a megabyte. A list of them for
        // each row that is asked about was 256 KB a row: 24 GB for a hundred thousand rows.
        var index = new MergeIndex(
            [.. Enumerable.Range(2, CellRef.MaxColumn - 1).Select(static column => Range(1, column, CellRef.MaxRow, column))]);
        index.Covering(1, 1).ShouldBeNull();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int row = 1; row <= 100_000; row++)
        {
            if (index.Covering(row, 1) is not null || index.Covering(row, CellRef.MaxColumn) is null)
            {
                Assert.Fail($"Row {row} is answered wrongly.");
            }
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    [Fact]
    public void The_empty_index_covers_nothing_and_is_shared()
    {
        MergeIndex.Empty.Covering(1, 1).ShouldBeNull();
        MergeIndex.Empty.ShouldBeSameAs(MergeIndex.Empty);
        new MergeIndex([]).Covering(4, 4).ShouldBeNull();
    }

    [Fact]
    public void Null_ranges_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => new MergeIndex(null!));
    }
}
