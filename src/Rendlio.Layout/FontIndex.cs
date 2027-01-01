using System.Diagnostics.CodeAnalysis;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>FS-03 §11.4: the first font record of a workbook that looks like a font.</summary>
/// <remarks>
/// It is asked for every cell whose font a rule or a table style states, and a workbook can have 65,000 such cells and as
/// many fonts. So the records are gone through once, and only when one is asked for.
/// </remarks>
/// <param name="records">The records of the file.</param>
internal sealed class FontIndex(IReadOnlyList<FontRecord> records)
{
    private Dictionary<FontRecord, int>? _first;

    /// <summary>How many records the file has.</summary>
    internal int Count => records.Count;

    /// <summary>The first record that looks like a font.</summary>
    /// <param name="font">The font. Of its <c>family</c> only counts whether it states one.</param>
    /// <returns>Where the record stands; <see cref="Count"/> when none looks like it.</returns>
    internal int FirstLike(FontRecord font)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (_first is null)
        {
            _first = new Dictionary<FontRecord, int>(records.Count, Look.Comparer);
            for (int at = 0; at < records.Count; at++)
            {
                _first.TryAdd(records[at], at);
            }
        }

        return _first.GetValueOrDefault(font, records.Count);
    }

    /// <summary>
    /// What Excel tells two fonts apart by. The slot of the theme does not count, nor does the case of the typeface's
    /// name; no <c>charset</c> is the same as 0, and one <c>family</c> as good as another.
    /// </summary>
    internal sealed class Look : IEqualityComparer<FontRecord>
    {
        private Look()
        {
        }

        /// <summary>The comparer.</summary>
        internal static Look Comparer { get; } = new();

        /// <inheritdoc/>
        public bool Equals(FontRecord? x, FontRecord? y) => ReferenceEquals(x, y)
            || (x is not null && y is not null && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase) && Rest(x) == Rest(y));

        /// <inheritdoc/>
        public int GetHashCode([DisallowNull] FontRecord obj) =>
            HashCode.Combine(obj.Name is { } name ? StringComparer.OrdinalIgnoreCase.GetHashCode(name) : 0, Rest(obj));

        private static FontRecord Rest(FontRecord font) => font with
        {
            Name = null,
            Charset = font.Charset ?? 0,
            Family = font.Family is null ? null : 0,
            Scheme = null,
        };
    }
}
