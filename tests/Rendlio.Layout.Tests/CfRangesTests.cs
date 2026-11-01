using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfRanges"/> — the questions FS-04 asks of a rule's range union (§3 step 3's
/// containment, §4's bounding rectangle, and FS-09 §2's location for a report entry) at the unit.
/// </summary>
/// <remarks>
/// Every one of the six committed workbooks states well-ordered <c>@sqref</c> ranges, and exactly
/// one block among them states more than one range: <c>CF/dup-unique</c>'s first, over the union
/// <c>A1:A8 C1:C4</c>. Of the three shapes the type's own remarks single out — an inverted
/// range, a union whose match is not its first entry, and a rule with no range at all — that
/// workbook reaches the middle one, and no fixture assertion reads a <em>location</em> off a union
/// of several ranges. The other two shapes have no workbook and are asserted here instead. Both
/// are unreachable from FS-01's parse today, which is the reason they need a test rather than the
/// reason they do not: nothing else in the tree would notice if either stopped working, and both
/// are reachable through <see cref="CfEvaluator.Create"/>'s public <see cref="Sheet"/> argument.
/// </remarks>
public sealed class CfRangesTests
{
    [Theory]
    [InlineData(3, 3, 5, 5, "as written")]
    [InlineData(5, 5, 3, 3, "both corners swapped")]
    [InlineData(5, 3, 3, 5, "rows swapped")]
    [InlineData(3, 5, 5, 3, "columns swapped")]
    public void A_range_whose_corners_are_the_wrong_way_round_still_contains_its_cells(
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn,
        string shape)
    {
        // CfRanges.Contains compares each corner either way round on purpose: FS-01 §4.1 calls a
        // CellRange "inclusive at both corners" and its reader orders them, but the type is a
        // public struct and CfEvaluator.Create takes a public Sheet — so a containment test that
        // read From as the smaller corner would answer "no" for every cell of an inverted range
        // and drop the rule silently, which is the one failure mode a range test can have that
        // reports nothing.
        var range = new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

        CfRanges.Contains(range, new CellRef(4, 4)).ShouldBeTrue(shape);
        CfRanges.Contains(range, new CellRef(3, 3)).ShouldBeTrue(shape);
        CfRanges.Contains(range, new CellRef(5, 5)).ShouldBeTrue(shape);

        // One cell past each of the four edges, so a comparison dropped on either axis shows up.
        CfRanges.Contains(range, new CellRef(2, 4)).ShouldBeFalse(shape);
        CfRanges.Contains(range, new CellRef(6, 4)).ShouldBeFalse(shape);
        CfRanges.Contains(range, new CellRef(4, 2)).ShouldBeFalse(shape);
        CfRanges.Contains(range, new CellRef(4, 6)).ShouldBeFalse(shape);
    }

    [Fact]
    public void A_union_answers_for_any_of_its_ranges_and_an_empty_one_for_nothing()
    {
        // §3 step 3's test is over the union, not over its first entry — an @sqref states
        // space-separated ranges and a rule is a candidate for a cell in any of them. D6 is in the
        // second, which is what a union test that read ranges[0] alone would miss while every
        // other assertion here still passed.
        IReadOnlyList<CellRange> union = [Range("A1", "A2"), Range("C5", "D6")];
        IReadOnlyList<CellRange> none = [];

        CfRanges.Contains(union, A1.Parse("A2")).ShouldBeTrue();
        CfRanges.Contains(union, A1.Parse("D6")).ShouldBeTrue();
        CfRanges.Contains(union, A1.Parse("C5")).ShouldBeTrue();
        CfRanges.Contains(union, A1.Parse("B1")).ShouldBeFalse();
        CfRanges.Contains(union, A1.Parse("B5")).ShouldBeFalse();
        CfRanges.Contains(none, A1.Parse("A1")).ShouldBeFalse();
    }

    [Fact]
    public void One_cell_is_named_without_a_colon_and_a_range_with_one()
    {
        // FS-09 §2's `ref`: "an A1 cell or range". A one-cell range written B7:B7 would be a true
        // statement spelt in a way no other module's location uses.
        CfRanges.ToA1(Range("B7", "B7")).ShouldBe("B7");
        CfRanges.ToA1(Range("A1", "C30")).ShouldBe("A1:C30");
    }

    [Fact]
    public void A_rule_is_located_by_the_first_range_of_its_union()
    {
        // FS-09 §2's `ref` holds one cell or range while a rule may state several, and §5.1
        // already identifies a rule by "the top-left cell of the FIRST range in sqref" — so the
        // first is the range the rule is named by elsewhere rather than an arbitrary pick. The
        // alternative, a bounding rectangle over the union, would name A1:D6 here and so claim
        // cells the rule does not cover, which in a compat report is a false statement.
        CfRanges.Locate("Rules", [Range("A1", "A2"), Range("C5", "D6")])
            .ShouldBe(ReportLocation.ForCell("Rules", "A1:A2"));

        CfRanges.Locate("Rules", [Range("B7", "B7")])
            .ShouldBe(ReportLocation.ForCell("Rules", "B7"));
    }

    [Fact]
    public void A_rule_with_no_range_at_all_is_located_on_its_sheet()
    {
        // The guard in front of ranges[0]. Unreachable from FS-01's parse as it stands —
        // ConditionalFormattingReader.ReadBlock drops a whole block whose @sqref addresses
        // nothing, so no parsed rule carries an empty union — and that is exactly why it is
        // asserted here: W2502 and W2504 are raised at collection, before any cell is looked at,
        // so a location that threw would take down the report of a rule the module is otherwise
        // handling correctly.
        IReadOnlyList<CellRange> none = [];

        CfRanges.Locate("Rules", none).ShouldBe(ReportLocation.ForSheet("Rules"));
    }

    [Fact]
    public void The_bounding_box_of_a_union_covers_every_range_in_it()
    {
        // What bounds §4's walk. Two disjoint rectangles in opposite corners: a box that took only
        // the first, or only the extremes of one axis, would leave the walk short of cells the
        // union covers — and a value dropped that way would move n, the mean and every threshold
        // read off them, silently.
        CfRanges.BoundingBox([Range("C5", "D6"), Range("A1", "A2")])
            .ShouldBe(Range("A1", "D6"));

        CfRanges.BoundingBox([Range("B7", "B7")]).ShouldBe(Range("B7", "B7"));
    }

    [Theory]
    [InlineData(3, 3, 5, 5)]
    [InlineData(5, 5, 3, 3)]
    [InlineData(5, 3, 3, 5)]
    [InlineData(3, 5, 5, 3)]
    public void The_bounding_box_reads_corners_either_way_round(
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn)
    {
        // The same four shapes containment is asserted over. A box that trusted From to be the
        // top-left would come out inverted for three of them, and a walk bounded by an inverted
        // rectangle reads no row at all — the rule would report an empty domain for cells it covers.
        var range = new CellRange(
            new CellRef(fromRow, fromColumn),
            new CellRef(toRow, toColumn));

        CfRanges.BoundingBox([range])
            .ShouldBe(new CellRange(new CellRef(3, 3), new CellRef(5, 5)));
    }

    [Fact]
    public void A_union_with_no_range_in_it_bounds_nothing()
    {
        // The guard in front of the walk, and the same empty union Locate falls back to the sheet
        // for: there is no rectangle to look inside, which is not the same as one covering the
        // sheet.
        IReadOnlyList<CellRange> none = [];

        CfRanges.BoundingBox(none).ShouldBeNull();
    }

    private static CellRange Range(string from, string to) => new(A1.Parse(from), A1.Parse(to));
}
