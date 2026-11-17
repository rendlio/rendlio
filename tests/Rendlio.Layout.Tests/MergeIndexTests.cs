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
        // The per-row list is computed once and kept; a memo that answered differently on the second
        // call would make a page's layout depend on the order its cells were walked.
        var index = new MergeIndex([Range(7, 1, 7, 3)]);

        for (int repeat = 0; repeat < 3; repeat++)
        {
            index.Covering(7, 2).ShouldBe(Range(7, 1, 7, 3));
            index.Covering(7, 9).ShouldBeNull();
            index.Covering(8, 2).ShouldBeNull();
        }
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
