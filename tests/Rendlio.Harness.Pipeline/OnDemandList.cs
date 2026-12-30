using System.Collections;

namespace Rendlio.Harness.Pipeline;

/// <summary>A list that makes each item when it is asked for and keeps none.</summary>
/// <remarks>
/// For the pages of a long document: a drawn page of Letter is 8 MB, and a thousand of them on both sides were 26 GB
/// (2026-12-29). The one reader of them, FS-13 §3 step 4, takes them once and in order.
/// </remarks>
/// <typeparam name="T">The item.</typeparam>
/// <param name="count">How many there are.</param>
/// <param name="make">Makes the item at an index.</param>
internal sealed class OnDemandList<T>(int count, Func<int, T> make) : IReadOnlyList<T>
{
    /// <inheritdoc/>
    public int Count => count;

    /// <inheritdoc/>
    public T this[int index] =>
        index >= 0 && index < count ? make(index) : throw new ArgumentOutOfRangeException(nameof(index));

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        for (int index = 0; index < count; index++)
        {
            yield return make(index);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
