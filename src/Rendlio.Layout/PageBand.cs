namespace Rendlio.Layout;

/// <summary>
/// One column strip or one row band of FS-03 §6.3's cross product: a contiguous run of 1-based
/// column or row indices, inclusive at both ends.
/// </summary>
/// <remarks>
/// <para>
/// §6.3 closes with "ordered lists <c>colStrips[]</c> and <c>rowBands[]</c>; pages = their cross
/// product", and this is one entry of either list. It names indices and not points, for the reason
/// <see cref="PageSlice"/> gives: the extent follows from a <see cref="SheetGrid"/> by prefix sum,
/// so caching it here would be a second encoding of one fact.
/// </para>
/// <para>
/// A band never splits a column or row (§6.3 step 3: "never split a column"), so two adjacent bands
/// of one axis meet exactly — <c>Last + 1</c> of one is <c>First</c> of the next — and the union of
/// an area's bands is the area. Hidden columns and rows are inside a band at zero extent (§6.3 step
/// 1), never between two.
/// </para>
/// </remarks>
/// <param name="First">The first column or row of the band, 1-based and inclusive.</param>
/// <param name="Last">The last column or row of the band, 1-based and inclusive; never below <paramref name="First"/>.</param>
internal readonly record struct PageBand(int First, int Last)
{
    /// <summary>How many columns or rows the band spans, hidden ones included.</summary>
    internal int Count => Last - First + 1;

    /// <summary>Whether a 1-based column or row index lies inside the band.</summary>
    /// <param name="index">The index.</param>
    /// <returns><see langword="true"/> when <paramref name="index"/> is inside.</returns>
    internal bool Contains(int index) => index >= First && index <= Last;

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(First, Last);
}
