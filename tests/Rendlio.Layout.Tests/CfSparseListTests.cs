namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfSparseList.LowerBound"/> — the one search the module makes into FS-01 §4.1's sparse
/// ascending rows and cells.
/// </summary>
/// <remarks>
/// Both callers rest on the same two answers and neither can reach all of them on its own: §3's
/// value lookup only ever asks about an address it will compare for equality, and §4's walk only
/// ever asks for a place to start. The cases below are the whole contract in one place — an absent
/// key landing on the next entry rather than on the previous one is what keeps the walk from
/// starting a row early, and a key past the end answering with the count is what stops it starting
/// at all.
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
}
