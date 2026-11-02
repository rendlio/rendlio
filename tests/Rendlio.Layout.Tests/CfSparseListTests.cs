namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfSparseList.LowerBound"/> — the search §4's statistics walk makes into FS-01 §4.1's
/// sparse ascending rows and cells.
/// </summary>
/// <remarks>
/// The walk is this type's one production caller, and it only ever asks for a place to start — so
/// the boundary answers a given sheet never happens to ask for are exactly the ones a change could
/// break unnoticed. The cases below are the whole contract in one place: an absent key landing on
/// the next entry rather than on the previous one is what keeps the walk from starting a row early,
/// and a key past the end answering with the count is what stops it starting at all.
/// </remarks>
public sealed class CfSparseListTests
{
    /// <summary>A sparse ascending list, with gaps of the shape a sheet's rows have.</summary>
    private static readonly int[] Entries = [3, 4, 9, 10, 40];

    [Theory]
    [InlineData(1, 0)]      // below every entry: start at the beginning
    [InlineData(3, 0)]      // the first entry itself
    [InlineData(4, 1)]
    [InlineData(5, 2)]      // in a gap: the next entry, never the previous one
    [InlineData(9, 2)]
    [InlineData(11, 4)]     // in the wide gap
    [InlineData(40, 4)]     // the last entry
    [InlineData(41, 5)]     // past the end: the count, so a caller reads nothing
    public void The_bound_is_the_first_entry_that_does_not_sort_before_the_key(int key, int expected) =>
        CfSparseList.LowerBound(Entries.Length, index => Entries[index].CompareTo(key))
            .ShouldBe(expected);

    [Fact]
    public void An_empty_list_bounds_at_zero_and_is_never_asked_about_an_entry()
    {
        // A row holding no cell, and a sheet holding no row. Zero is both the start and the count
        // here, so the caller's loop condition ends it before an index is formed — the compare is
        // asserted never to run because there is nothing it could legally be handed.
        int asked = 0;

        CfSparseList.LowerBound(
            0,
            _ =>
            {
                asked++;
                return 0;
            }).ShouldBe(0);

        asked.ShouldBe(0);
    }

    [Fact]
    public void A_bound_over_a_long_list_is_logarithmic_and_not_linear()
    {
        // The reason there is a search at all: FS-12 §5 caps a used range at four million cells and
        // §8 admits 65 536 rules per sheet, so a linear scan for where a rule's rows begin is the
        // per-rule sheet walk in another shape. A thousand entries settle in about ten compares —
        // the bound below leaves room for a different midpoint and none at all for a scan.
        int asked = 0;

        CfSparseList.LowerBound(
            1000,
            index =>
            {
                asked++;
                return index.CompareTo(997);
            }).ShouldBe(997);

        asked.ShouldBeLessThanOrEqualTo(12);
    }

    [Fact]
    public void The_statistics_walk_is_still_this_types_only_production_caller()
    {
        // Both this class's remarks and CfSparseList's own say the walk is the only thing that
        // reaches LowerBound, and that §3's per-cell lookup uses CfSheetValues' own search instead.
        // That was true when written and then quietly stopped being true: §3's lookup moved into
        // CfSheetValues, and five passages went on describing one shared search across two paths —
        // including the sentence that justifies this API returning a bound rather than an exact
        // match. Nothing was red, because no gate reads a comment. This one does: a second caller
        // is exactly when those remarks need rewriting, and it is the moment they are easiest to
        // forget. If this fails, fix the prose in the same commit rather than the expectation.
        string[] callers =
        [
            .. Directory
                .EnumerateFiles(Path.Combine(LayoutRepoPaths.Root, "src", "Rendlio.Layout"), "*.cs")
                .Where(static path => File.ReadAllText(path)
                    .Contains("CfSparseList.LowerBound(", StringComparison.Ordinal))
                .Select(static path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

        // The `(` is what makes this a census of calls rather than of `<see cref="…"/>` mentions,
        // of which CfStatistics carries one more.
        callers.ShouldBe(["CfStatistics.cs"]);
    }
}
