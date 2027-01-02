namespace Rendlio.Charts;

/// <summary>
/// The names round the categories' own, in one or more levels: quarters round the months, and years round those (FS-05 §5.3).
/// </summary>
/// <remarks>
/// A name holds from its own category to the next name of its level, or to where a name of a level further out begins: a
/// new year ends the last quarter of the old one, whether the file names a quarter there or not (measured).
/// </remarks>
internal sealed class CategoryLevels
{
    /// <summary>The levels from the next to the innermost outwards, each with its names in the order of the categories.</summary>
    private readonly IReadOnlyList<LevelName[]> _names;

    /// <summary>Where a name begins, and the outermost level one begins in there. In the order of the categories.</summary>
    private readonly (int Slot, int Level)[] _starts;

    private CategoryLevels(IReadOnlyList<LevelName[]> names, (int Slot, int Level)[] starts)
    {
        _names = names;
        _starts = starts;
    }

    /// <summary>Names of one level alone.</summary>
    internal static CategoryLevels None { get; } = new([], []);

    /// <summary>How many categories they are the names of.</summary>
    internal int Slots { get; private init; }

    /// <summary>How many levels there are, without the innermost.</summary>
    internal int Count => _names.Count;

    /// <summary>The names of one level.</summary>
    /// <param name="level">The level: 0 is the next to the innermost.</param>
    internal IReadOnlyList<LevelName> Names(int level) => _names[level];

    /// <summary>The categories before which a level has an edge: where a name of its own begins, or one further out.</summary>
    /// <param name="level">The level.</param>
    internal IEnumerable<int> Edges(int level) => _starts.Where(start => start.Level >= level).Select(static start => start.Slot);

    /// <summary>The levels of a chart's categories.</summary>
    /// <param name="categories">The categories as the file has them.</param>
    /// <param name="count">How many categories the chart has.</param>
    /// <returns><see cref="None"/> where there is one level, or more of them than are drawn.</returns>
    internal static CategoryLevels Of(DataRef categories, int count)
    {
        if (categories.OuterLevels.Count is 0 or > ChartDefaults.MaxOuterLevels)
        {
            return None;
        }

        var outermost = new SortedDictionary<int, int>();
        var texts = new List<SortedDictionary<int, string>>();
        foreach (IReadOnlyList<CachePoint> points in categories.OuterLevels)
        {
            var own = new SortedDictionary<int, string>();
            foreach (CachePoint point in points)
            {
                // An empty text is no name, as a formula that gives one is none (measured); a blank is.
                if (point is { Idx: { } slot, Text: { Length: > 0 } text } && slot >= 0 && slot < count)
                {
                    own[slot] = Cut(text);
                    outermost[slot] = texts.Count;
                }
            }

            texts.Add(own);
        }

        // Where the series goes on past the last category the file counts, every level ends there (measured).
        if (categories.PtCount is { } counted && counted > outermost.Keys.LastOrDefault(-1) && counted < count)
        {
            outermost[counted] = texts.Count - 1;
        }

        (int Slot, int Level)[] starts = [.. outermost.Select(static start => (start.Key, start.Value))];
        return new CategoryLevels([.. texts.Select((own, level) => Named(own, level, starts, count))], starts) { Slots = count };
    }

    /// <summary>
    /// A category's whole name: those of its levels from the outermost inwards, with blanks between them, and nothing for a
    /// category that no name of any level begins at (measured).
    /// </summary>
    /// <param name="slot">The category.</param>
    /// <param name="innermost">Its own name.</param>
    internal string Whole(int slot, string innermost)
    {
        var parts = new List<string>(_names.Count + 1);
        bool named = innermost.Length > 0;
        foreach (LevelName[] level in _names.Reverse())
        {
            int at = Array.BinarySearch(level, new LevelName(slot, 0, string.Empty), LevelName.ByStart);
            named |= at >= 0;
            at = at < 0 ? ~at - 1 : at;
            if (at >= 0 && slot < level[at].To)
            {
                parts.Add(level[at].Text);
            }
        }

        if (innermost.Length > 0)
        {
            parts.Add(innermost);
        }

        return named ? string.Join(' ', parts) : string.Empty;
    }

    /// <summary>How many categories have a name of their own or are the first under one.</summary>
    /// <param name="innermost">The categories' own names.</param>
    internal int Begun(IReadOnlyDictionary<int, string> innermost)
    {
        int[] begun =
        [
            .. _names.SelectMany(static level => level).Select(static name => name.From),
            .. innermost.Where(static one => one.Value.Length > 0).Select(static one => one.Key),
        ];
        Array.Sort(begun);
        return begun.Where((slot, at) => at == 0 || slot != begun[at - 1]).Count();
    }

    /// <summary>
    /// What stands in one label of an axis that gives the levels no rows of their own: under the category's own name those
    /// that begin with it, from the inside outwards (measured).
    /// </summary>
    /// <param name="innermost">The categories' own names, those that have one.</param>
    internal SortedDictionary<int, string> Stacked(IReadOnlyDictionary<int, string> innermost)
    {
        var stacked = new SortedDictionary<int, string>();
        foreach ((int slot, string name) in innermost)
        {
            stacked[slot] = name;
        }

        foreach (LevelName name in _names.SelectMany(static level => level))
        {
            stacked[name.From] = stacked.TryGetValue(name.From, out string? inner) ? inner + "\n" + name.Text : name.Text;
        }

        return stacked;
    }

    /// <summary>One level's names, each with the edge it ends at.</summary>
    private static LevelName[] Named(SortedDictionary<int, string> own, int level, (int Slot, int Level)[] starts, int count)
    {
        var names = new LevelName[own.Count];
        int at = own.Count;
        int end = count;
        for (int i = starts.Length - 1; i >= 0; i--)
        {
            if (starts[i].Level < level)
            {
                continue;
            }

            if (own.TryGetValue(starts[i].Slot, out string? text))
            {
                names[--at] = new LevelName(starts[i].Slot, end, text);
            }

            end = starts[i].Slot;
        }

        return names;
    }

    /// <summary>A name as long as Excel keeps one, and never half a letter at its end.</summary>
    private static string Cut(string text) => text.Length <= ChartDefaults.MaxCategoryName
        ? text
        : text[..(char.IsHighSurrogate(text[ChartDefaults.MaxCategoryName - 1]) ? ChartDefaults.MaxCategoryName - 1 : ChartDefaults.MaxCategoryName)];
}

/// <summary>One name round several categories.</summary>
/// <param name="From">The first category under it.</param>
/// <param name="To">The first that is no longer.</param>
/// <param name="Text">The name.</param>
internal readonly record struct LevelName(int From, int To, string Text)
{
    /// <summary>The order of the categories.</summary>
    internal static IComparer<LevelName> ByStart { get; } = Comparer<LevelName>.Create(static (one, other) => one.From.CompareTo(other.From));
}
