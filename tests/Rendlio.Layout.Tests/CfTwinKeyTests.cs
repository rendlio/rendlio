using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §1's twin key, both halves: the ASCII case-insensitive id comparison and the cell-set
/// comparison of <c>xm:sqref</c> against a rule's ranges.
/// </summary>
/// <remarks>
/// Tested apart from <see cref="CfTwinMerge"/> because §1 states the range half as an algorithm
/// rather than as an outcome — "the two sides are equal exactly when their tile sets are" — and the
/// shapes that separate a tile comparison from the two wrong ones (element-wise equality, and a
/// bounding box) are cheaper to write here than as whole workbooks.
/// </remarks>
public sealed class CfTwinKeyTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    [Fact]
    public void Two_spellings_of_one_area_are_the_same_twin_range()
    {
        // §1's own worked example: "A1:A2 A3:A4 is the same twin range as A1:A4". List equality —
        // what §2's document-order list of corner-equality CellRanges gives for free — would refuse
        // the second spelling with W2514 and drop the twin's styling, which is the reason §1 spells
        // the tile decomposition out at all.
        LayoutRepoPaths.Doc(Fs04).ShouldContain(
            "`A1:A2 A3:A4` is the same twin range as `A1:A4`",
            Case.Sensitive);

        CfTwinKey.SameCells(Ranges("A1:A2", "A3:A4"), Ranges("A1:A4")).ShouldBeTrue();
        CfTwinKey.SameCells(Ranges("A1:A4"), Ranges("A1:A2", "A3:A4")).ShouldBeTrue();
    }

    [Fact]
    public void The_order_the_ranges_are_written_in_never_matters()
    {
        // "the order the ranges are written in never matters" — over two pieces of one area and
        // over two disjoint areas, so a comparison that sorted the list but still walked it
        // pairwise fails the first and passes the second.
        CfTwinKey.SameCells(Ranges("A3:A4", "A1:A2"), Ranges("A1:A2", "A3:A4")).ShouldBeTrue();
        CfTwinKey.SameCells(Ranges("D2:D20", "A1:B10"), Ranges("A1:B10", "D2:D20")).ShouldBeTrue();
    }

    [Fact]
    public void Overlap_inside_one_side_is_absorbed()
    {
        // A set has no multiplicity: a producer that wrote a range twice, or wrote a piece already
        // covered by another, states the same cells. Nothing in §1 privileges either spelling.
        CfTwinKey.SameCells(Ranges("A1:A4", "A2:A3"), Ranges("A1:A4")).ShouldBeTrue();
        CfTwinKey.SameCells(Ranges("A1:A4", "A1:A4"), Ranges("A1:A4")).ShouldBeTrue();
        CfTwinKey.SameCells(Ranges("A1:B2", "B2:C3"), Ranges("A1:B2", "B2:C3", "B2")).ShouldBeTrue();
    }

    [Fact]
    public void Genuinely_different_areas_are_not_equal()
    {
        // The half's actual job: "this half exists to separate *different* areas, not two spellings
        // of one". One row longer, one column over, and a strict subset.
        CfTwinKey.SameCells(Ranges("A1:A4"), Ranges("A1:A5")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1:A4"), Ranges("B1:B4")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1:A2"), Ranges("A1:A4")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1:A2", "A3:A4"), Ranges("A1:A5")).ShouldBeFalse();
    }

    [Fact]
    public void A_union_is_not_its_bounding_box()
    {
        // The wrong cheap answer, and the one a tile comparison exists to avoid: an L-shape and the
        // rectangle around it share both corners and neither row nor column line set on its own
        // tells them apart — only the tiles do.
        CfTwinKey.SameCells(Ranges("A1:B1", "A2"), Ranges("A1:B2")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1:B1", "A2", "B2"), Ranges("A1:B2")).ShouldBeTrue();
    }

    [Fact]
    public void A_whole_column_costs_no_more_than_a_single_cell()
    {
        // §1: "at most (2n)² tiles for n ranges across the two sides, so a whole-column xm:sqref
        // costs no more than a single-cell one". Excel spells a whole-column CF A1:A1048576, and a
        // comparison over materialised cells would allocate a million entries per side to answer
        // this — twice, for the second pair.
        CellRange[] wholeColumn = Ranges("A1:A1048576");

        CfTwinKey.SameCells(wholeColumn, Ranges("A1:A524288", "A524289:A1048576")).ShouldBeTrue();
        CfTwinKey.SameCells(wholeColumn, Ranges("A1:A10")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1:XFD1048576"), Ranges("A1:XFD524288", "A524289:XFD1048576"))
            .ShouldBeTrue();
    }

    [Fact]
    public void A_range_written_with_its_corners_inverted_covers_the_same_cells()
    {
        // The reading CfRanges.Contains already takes. FS-01 §4.1 orders the corners its reader
        // produces, but CellRange is a public struct a consumer can construct inverted, and a set
        // comparison that read one as empty would merge a twin onto the wrong rule.
        CellRange inverted = new(new CellRef(4, 1), new CellRef(1, 1));

        CfTwinKey.SameCells([inverted], Ranges("A1:A4")).ShouldBeTrue();
        CfTwinKey.SameCells([inverted], Ranges("A1:A5")).ShouldBeFalse();
    }

    [Fact]
    public void Two_sides_stating_no_range_cover_the_same_cells_and_one_side_alone_does_not()
    {
        // Reachable from both ends: a classic rule arrives with no range when FS-01 §4.2 refused
        // every token of its @sqref, and an x14:cfRule does when its block states no xm:sqref.
        // Neither is an error §1 names, and neither can match a side that states cells.
        CfTwinKey.SameCells([], []).ShouldBeTrue();
        CfTwinKey.SameCells([], Ranges("A1")).ShouldBeFalse();
        CfTwinKey.SameCells(Ranges("A1"), []).ShouldBeFalse();
    }

    [Fact]
    public void The_id_half_is_case_insensitive_over_the_hex_digits_of_a_GUID()
    {
        // §1: "compared as an ASCII case-insensitive string (a GUID's hex digits are
        // case-insensitive, RFC 4122 §3)". Both cases of every hex letter, and the punctuation a
        // GUID carries, in one pair.
        CfTwinKey.SameId(
                "{B025F937-C7B1-47D3-B67F-A62EFF666E3E}",
                "{b025f937-c7b1-47d3-b67f-a62eff666e3e}")
            .ShouldBeTrue();
        CfTwinKey.SameId("{ABCDEF}", "{abcdef}").ShouldBeTrue();
    }

    [Fact]
    public void The_id_half_refuses_a_null_a_length_change_and_a_different_digit()
    {
        // A null on either side is §1's "an x14:cfRule with no @id" and its counterpart, a classic
        // rule that states no twin ext — neither can be the twin of anything, including of another
        // absence.
        CfTwinKey.SameId(null, "{A}").ShouldBeFalse();
        CfTwinKey.SameId("{A}", null).ShouldBeFalse();
        CfTwinKey.SameId(null, null).ShouldBeFalse();

        CfTwinKey.SameId("{A}", "{A} ").ShouldBeFalse();
        CfTwinKey.SameId("{A0}", "{A1}").ShouldBeFalse();
        CfTwinKey.SameId(string.Empty, string.Empty).ShouldBeTrue();
    }

    [Fact]
    public void The_fold_is_the_ASCII_one_the_FS_names_and_not_OrdinalIgnoreCase()
    {
        // §1 says ASCII and gives the reason in the same breath — hex digits. The two comparisons
        // agree on every id §1 is about and disagree outside it, so the divergence is measured here
        // rather than assumed: OrdinalIgnoreCase folds the whole Unicode range and would call these
        // two the same twin, which is a decision about a producer's non-GUID id that §1 never makes.
        const string upper = "{ÁBC}";
        const string lower = "{ábc}";

        string.Equals(upper, lower, StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
        CfTwinKey.SameId(upper, lower).ShouldBeFalse();

        // And the other direction, so the ASCII fold is not simply an ordinal comparison: the ASCII
        // letters inside the same string still fold.
        CfTwinKey.SameId("{Áb}", "{ÁB}").ShouldBeTrue();

        // Byte-identical non-ASCII still matches — "ASCII case-insensitive" folds the ASCII
        // letters, it does not refuse the rest. (System.Text.Ascii.EqualsIgnoreCase would answer
        // false here, which is why it is not the primitive.)
        CfTwinKey.SameId(upper, upper).ShouldBeTrue();

        LayoutRepoPaths.Doc(Fs04).ShouldContain("as an ASCII case-insensitive string", Case.Sensitive);
    }

    [Fact]
    public void Null_range_lists_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => CfTwinKey.SameCells(null!, []));
        Should.Throw<ArgumentNullException>(() => CfTwinKey.SameCells([], null!));
    }

    /// <summary>A1 ranges as <see cref="CellRange"/>s — <c>A1</c> or <c>A1:B10</c>.</summary>
    private static CellRange[] Ranges(params string[] references) =>
        [.. references.Select(static reference =>
        {
            int colon = reference.IndexOf(':', StringComparison.Ordinal);
            return colon < 0
                ? new CellRange(A1.Parse(reference), A1.Parse(reference))
                : new CellRange(A1.Parse(reference[..colon]), A1.Parse(reference[(colon + 1)..]));
        })];
}
