using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// One series as §3 plots it: its name, its colour, and one slot per category holding the value or
/// <see langword="null"/> for a blank (§6).
/// </summary>
/// <param name="Index">The series' position in document order — §7's <c>j</c>.</param>
/// <param name="Name">§2's name, with its <c>"Series N"</c> fallback already applied.</param>
/// <param name="Values">One entry per category; <see langword="null"/> where §6 leaves a gap.</param>
/// <param name="Color">§7's colour for it, with any <c>c:spPr</c> solidFill already applied.</param>
/// <param name="Outline">
/// §3.1's "no outline by default; <c>c:spPr/a:ln</c> honoured when explicit" — the line the file
/// states, or <see langword="null"/>.
/// </param>
/// <param name="HasCache">
/// <see langword="false"/> for §2's no-data series: it occupies a legend entry and a colour slot and
/// plots nothing (W4001).
/// </param>
internal sealed record PlottedSeries(
    int Index,
    string Name,
    IReadOnlyList<double?> Values,
    Rgba Color,
    LineStyle? Outline,
    bool HasCache);

/// <summary>
/// FS-05 §2's series extraction and §6's blank handling, over the model §1–§2 built.
/// </summary>
/// <remarks>
/// <b>Cached values only.</b> §2's whole premise is that <c>c:f</c> is never evaluated, so every
/// number here came out of a <c>c:numCache</c> and every label out of a <c>c:strCache</c>. A series
/// whose cache is absent is not an error and not a zero: it is §2's no-data series, which
/// <see cref="PlottedSeries.HasCache"/> carries and the caller reports with W4001.
/// </remarks>
internal static class PlottedData
{
    /// <summary>§2's fallback series name, 1-based.</summary>
    /// <param name="index">The series' position in document order, 0-based.</param>
    /// <returns>The name.</returns>
    internal static string FallbackName(int index) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"Series {index + 1}");

    /// <summary>
    /// §2's category count: <c>n = max over series of ptCount(cat/val)</c>.
    /// </summary>
    /// <param name="series">The plot's series, in document order.</param>
    /// <returns>The count; zero when no series states one.</returns>
    internal static int CategoryCount(IReadOnlyList<ChartSeries> series)
    {
        int count = 0;
        foreach (ChartSeries one in series)
        {
            count = Math.Max(count, Length(one.Categories));
            count = Math.Max(count, Length(one.Values));
        }

        return count;
    }

    /// <summary>
    /// §6's reading of one series' cached values, one slot per category.
    /// </summary>
    /// <param name="values">The series' <c>c:val</c> cache, or <see langword="null"/>.</param>
    /// <param name="categoryCount">§2's <c>n</c>.</param>
    /// <param name="blanks">The chart's <c>c:dispBlanksAs</c>, already defaulted by the caller.</param>
    /// <returns>The values; <see langword="null"/> entries are §6's gaps.</returns>
    /// <remarks>
    /// <para><b>A missing <c>idx</c> is a gap, and so is an error.</b> §2 makes a cache
    /// "<c>ptCount</c> + sparse <c>c:pt idx</c>", so a category no point names is blank; §6's last
    /// sentence makes an error cached value a blank point. A point whose <c>@idx</c> is unreadable
    /// keeps its value and states no index (FS-05 Open 16(e)), so it names no category and is not
    /// placed — the alternative, placing it at 0, would put two such points in one slot.</para>
    /// <para><b><c>span</c> is a line/scatter rule.</b> §6 states it for those two families and says
    /// the others treat it as <c>gap</c>, which is what a bar plot does here.</para>
    /// </remarks>
    internal static IReadOnlyList<double?> Values(
        DataRef? values,
        int categoryCount,
        DisplayBlanks blanks)
    {
        double?[] slots = new double?[categoryCount];
        if (values is { HasCache: true })
        {
            foreach (CachePoint point in values.Points)
            {
                if (point.Idx is not { } index || index < 0 || index >= categoryCount)
                {
                    continue;
                }

                if (point.Number is { } number && double.IsFinite(number))
                {
                    slots[index] = number;
                }
            }
        }

        if (blanks == DisplayBlanks.Zero)
        {
            for (int index = 0; index < slots.Length; index++)
            {
                slots[index] ??= 0.0;
            }
        }

        return slots;
    }

    /// <summary>
    /// §2's category labels: strings from a <c>strCache</c>, numbers formatted per their
    /// <c>formatCode</c>, and <c>"1".."n"</c> when no series states a <c>c:cat</c> at all.
    /// </summary>
    /// <param name="series">The plot's series, in document order.</param>
    /// <param name="categoryCount">§2's <c>n</c>.</param>
    /// <param name="format">
    /// How a numeric cached category is turned into text — FS-02's engine, as the caller composed it.
    /// </param>
    /// <returns>One label per category.</returns>
    /// <remarks>
    /// The <em>first</em> series that states a <c>c:cat</c> is the one read. §2 gives the category
    /// axis one set of labels and does not say which series' cache wins when two disagree; document
    /// order is the reading, recorded in FS-05 <c>OPEN-26</c>, and it matches what §2's <c>n</c>
    /// already does by taking a maximum over all of them rather than trusting one.
    /// </remarks>
    internal static IReadOnlyList<string> Categories(
        IReadOnlyList<ChartSeries> series,
        int categoryCount,
        Func<double, string?, string> format)
    {
        DataRef? categories = null;
        foreach (ChartSeries one in series)
        {
            if (one.Categories is { HasCache: true } stated)
            {
                categories = stated;
                break;
            }
        }

        string[] labels = new string[categoryCount];
        for (int index = 0; index < categoryCount; index++)
        {
            labels[index] = Ordinal(index);
        }

        if (categories is null)
        {
            return labels;
        }

        foreach (CachePoint point in categories.Points)
        {
            if (point.Idx is not { } index || index < 0 || index >= categoryCount)
            {
                continue;
            }

            if (point.Text is { } text)
            {
                labels[index] = text;
            }
            else if (point.Number is { } number && double.IsFinite(number))
            {
                labels[index] = format(number, point.FormatCode ?? categories.FormatCode);
            }
        }

        return labels;
    }

    /// <summary>§2's <c>"1".."n"</c> fallback label for one category.</summary>
    private static string Ordinal(int index) =>
        (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>How many categories one cache accounts for: its stated count, or its widest index.</summary>
    /// <remarks>
    /// <c>c:ptCount</c> is what §2 names, and a cache that states none still accounts for the points
    /// it holds — a producer that omitted the attribute has not said its series is empty.
    /// </remarks>
    private static int Length(DataRef? reference)
    {
        if (reference is not { HasCache: true })
        {
            return 0;
        }

        int count = reference.PtCount ?? 0;
        foreach (CachePoint point in reference.Points)
        {
            if (point.Idx is { } index && index >= count)
            {
                count = index + 1;
            }
        }

        return count;
    }
}
