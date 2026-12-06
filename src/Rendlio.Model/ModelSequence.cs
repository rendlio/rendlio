namespace Rendlio.Model;

/// <summary>
/// Value equality over the list-valued members of a model record — the two lines a record that
/// holds an <see cref="IReadOnlyList{T}"/> writes instead of taking the compiler's generated
/// equality.
/// </summary>
/// <remarks>
/// <para><b>Why it exists.</b> A positional record's generated <c>Equals</c> compares each member
/// with <see cref="EqualityComparer{T}.Default"/>, and for an <see cref="IReadOnlyList{T}"/> that
/// is reference equality — so two reads of the same bytes produce records that are unequal while
/// reading as value types. <see cref="ResolvedTheme"/>'s own remarks name that trap as the reason
/// it is a class rather than a record; the shape records FS-19 §1 lands answer it the other way,
/// because FS-19 §12's determinism rule is stated over the model and a consumer that asked
/// "did these two parses agree?" has to be able to ask it with <c>==</c>.</para>
/// <para><b>Ordinal, always.</b> The lists this compares hold markup tokens — a guide name, a
/// path command, a typeface — and a culture-sensitive comparison of those would make model
/// equality depend on the host (FS-00 §3 R4). The element type's own
/// <see cref="EqualityComparer{T}.Default"/> does the element comparison, which for the
/// <see langword="string"/>-bearing records below is each record's own ordinal comparison.</para>
/// </remarks>
internal static class ModelSequence
{
    /// <summary>Whether two lists hold equal elements in the same order.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns>
    /// Whether the two are the same length and equal element by element. Two nulls are equal;
    /// a null and a list are not, whatever its length — an absent list and an empty one are
    /// different facts everywhere in this model.
    /// </returns>
    internal static bool Equal<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        for (int index = 0; index < left.Count; index++)
        {
            if (!comparer.Equals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A hash code over a list's elements, consistent with <see cref="Equal"/>.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="values">The list, or <see langword="null"/>.</param>
    /// <returns>The hash code; <c>0</c> for a null list.</returns>
    /// <remarks>
    /// <see cref="HashCode.Add{T}(T)"/> over every element rather than over a prefix: these lists
    /// are a shape's paths and a body's paragraphs, where two frames that differ only in their last
    /// command or their last run are exactly the pair a golden comparison has to separate.
    /// </remarks>
    internal static int Hash<T>(IReadOnlyList<T>? values)
    {
        if (values is null)
        {
            return 0;
        }

        var hash = default(HashCode);
        for (int index = 0; index < values.Count; index++)
        {
            hash.Add(values[index]);
        }

        return hash.ToHashCode();
    }
}
