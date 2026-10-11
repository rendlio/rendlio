using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Walks two object graphs by public instance member and names the first place they differ.
/// </summary>
/// <remarks>
/// <para><b>Why the model needs this at all.</b> FS-01 §7's determinism claim is about the parsed
/// model, and the model has no equality that can carry it.
/// <see cref="Rendlio.Model.WorkbookModel"/> is a record whose members are
/// <see cref="IReadOnlyList{T}"/>, so the generated equality compares those lists <em>by
/// reference</em> and two independent reads of the same bytes are never <c>Equals</c> — the trap
/// <see cref="CellText"/> already documents for <see cref="Rendlio.Model.RichText"/>. And
/// <see cref="Rendlio.Model.StyleTable"/> is a class, so it has no value equality at all. Asserting
/// <c>ShouldBe</c> on either would pass or fail for reasons that have nothing to do with the
/// bytes.</para>
/// <para><b>What it is not.</b> §7's eventual assertion is a byte diff of the canonical IR, and
/// <c>DocumentIr</c> does not exist from a parse alone at this milestone — it is the layout front's
/// artifact. This walk is the strongest thing available until then. It is deliberately <em>not</em>
/// a serializer: it emits no text and pins no member order, so it cannot become a second
/// definition of what the model is — FS-08 §6 keeps that for the one canonical IR serializer.
/// When the layout front lands, the determinism suite should diff canonical IR bytes and this
/// helper stops being needed for the model half.</para>
/// <para><b>Instance members only.</b> Statics are skipped, which is what keeps the walk finite
/// over a model that holds self-typed singletons — <c>CellValue.Blank.Instance</c>,
/// <c>StyleTable.Synthetic</c>, <c>IndexedPalette.Default</c>. A cycle reached some other way is
/// reported as a difference rather than silently accepted, so this helper cannot pass by giving
/// up (see <see cref="MaxDepth"/>).</para>
/// </remarks>
internal static class StructuralEquivalence
{
    /// <summary>
    /// How deep the walk goes before it refuses. Far past the model's real depth
    /// (workbook → sheet → row → cell → value → run → colour is seven), so reaching it means the
    /// graph has a cycle this walk cannot handle — reported, never shrugged off.
    /// </summary>
    private const int MaxDepth = 64;

    private static readonly ConcurrentDictionary<Type, MemberInfo[]> MemberCache = new();

    /// <summary>Fails the test when the two graphs differ, naming the member path that differs.</summary>
    /// <param name="actual">One graph.</param>
    /// <param name="expected">The other.</param>
    /// <param name="subject">What the path is rooted at, for the failure message.</param>
    /// <exception cref="ShouldAssertException">The graphs differ.</exception>
    internal static void ShouldMatchStructurally(object? actual, object? expected, string subject)
    {
        string? difference = FirstDifference(actual, expected, subject, depth: 0);
        if (difference is not null)
        {
            throw new ShouldAssertException(difference);
        }
    }

    /// <summary>The first place two graphs differ, or null when they agree.</summary>
    /// <param name="left">One graph.</param>
    /// <param name="right">The other.</param>
    /// <param name="path">The member path reached so far.</param>
    /// <returns>A description of the difference, or null.</returns>
    internal static string? FirstDifference(object? left, object? right, string path) =>
        FirstDifference(left, right, path, depth: 0);

    private static string? FirstDifference(object? left, object? right, string path, int depth)
    {
        // Shared references are the normal case for the singletons above and for the RichText a
        // million cells of one label point at, and they are trivially equal.
        if (ReferenceEquals(left, right))
        {
            return null;
        }

        if (left is null || right is null)
        {
            return $"{path}: one side is null ({Describe(left)} vs {Describe(right)}).";
        }

        if (depth > MaxDepth)
        {
            return $"{path}: walk exceeded depth {MaxDepth}, so the graph holds a cycle this "
                + "comparison cannot decide. Treated as a difference rather than as agreement.";
        }

        // Sequences before the runtime-type check, and compared by content only: the model declares
        // its collections as IReadOnlyList<T>, so which implementation backs one is invisible to
        // every stage downstream and is not what §7 is a claim about. (It is also not stable to
        // write down — a C# collection expression compiles to a different synthesized type per
        // element count.) Strings are excluded explicitly, being IEnumerable<char> and atomic.
        if (left is IEnumerable leftItems and not string && right is IEnumerable rightItems)
        {
            return SequenceDifference(leftItems, rightItems, path, depth);
        }

        Type type = left.GetType();
        if (type != right.GetType())
        {
            return $"{path}: runtime types differ ({type.Name} vs {right.GetType().Name}).";
        }

        if (IsAtomic(type))
        {
            return left.Equals(right) ? null : $"{path}: {Describe(left)} != {Describe(right)}.";
        }

        foreach (MemberInfo member in Members(type))
        {
            string? difference = FirstDifference(
                Value(member, left),
                Value(member, right),
                $"{path}.{member.Name}",
                depth + 1);

            if (difference is not null)
            {
                return difference;
            }
        }

        return null;
    }

    // Order-sensitive on purpose, dictionaries included: a stage whose output order came from a
    // hash-table walk rather than from the file is exactly the defect §7 forbids, and sorting the
    // two sides before comparing them would hide it.
    private static string? SequenceDifference(IEnumerable left, IEnumerable right, string path, int depth)
    {
        IEnumerator leftItems = left.GetEnumerator();
        IEnumerator rightItems = right.GetEnumerator();
        try
        {
            for (int index = 0; ; index++)
            {
                bool hasLeft = leftItems.MoveNext();
                bool hasRight = rightItems.MoveNext();

                if (hasLeft != hasRight)
                {
                    return $"{path}: lengths differ — one side ended at {index.ToString(CultureInfo.InvariantCulture)}.";
                }

                if (!hasLeft)
                {
                    return null;
                }

                string? difference = FirstDifference(
                    leftItems.Current,
                    rightItems.Current,
                    $"{path}[{index.ToString(CultureInfo.InvariantCulture)}]",
                    depth + 1);

                if (difference is not null)
                {
                    return difference;
                }
            }
        }
        finally
        {
            (leftItems as IDisposable)?.Dispose();
            (rightItems as IDisposable)?.Dispose();
        }
    }

    private static bool IsAtomic(Type type) =>
        type.IsPrimitive
        || type.IsEnum
        || type == typeof(string)
        || type == typeof(decimal)
        || type == typeof(DateTime)
        || type == typeof(DateOnly)
        || type == typeof(TimeSpan)
        || type == typeof(Guid);

    private static MemberInfo[] Members(Type type) => MemberCache.GetOrAdd(
        type,
        static key =>
        [
            .. key.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static property => property.CanRead && property.GetIndexParameters().Length == 0)
                .Cast<MemberInfo>()
                .Concat(key.GetFields(BindingFlags.Public | BindingFlags.Instance))
                .OrderBy(static member => member.Name, StringComparer.Ordinal),
        ]);

    private static object? Value(MemberInfo member, object instance) => member switch
    {
        PropertyInfo property => property.GetValue(instance),
        FieldInfo field => field.GetValue(instance),
        _ => throw new InvalidOperationException($"Unexpected member kind {member.MemberType}."),
    };

    // Invariant formatting, so a machine running under de-DE does not report a difference in the
    // failure message's own rendering of two equal doubles.
    private static string Describe(object? value) => value switch
    {
        null => "null",
        string text => $"\"{text}\"",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => string.Create(
            CultureInfo.InvariantCulture,
            $"{value.GetType().Name}#{RuntimeHelpers.GetHashCode(value)}"),
    };
}
