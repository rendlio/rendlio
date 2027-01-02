using System.Text;

namespace Rendlio.Charts;

/// <summary>
/// One cached point of a <c>c:numCache</c> or <c>c:strCache</c> (FS-05 §2).
/// </summary>
/// <param name="Idx">
/// <c>c:pt/@idx</c> — the point's position in the cache. Sparse: §2 makes a missing index a blank
/// point, so the list of points is not an array with holes filled in. <see langword="null"/> when
/// the element carries no readable index of its own: the attribute is schema-required, so that is
/// hostile input rather than a shape a producer writes, and <c>0</c> would be the wrong reading of
/// it — zero is a real position, and two such points would both claim the first category and be
/// indistinguishable from one the file put there. The same reading, and the same nullable, as
/// <see cref="DataPoint.Idx"/> for a <c>c:dPt</c> (FS-05 Open 16 (e)).
/// </param>
/// <param name="Number">
/// The point's value when the cache is numeric and <c>c:v</c> parsed as an invariant double, or
/// <see langword="null"/> otherwise. <b>A <c>c:v</c> that does not parse is a blank point</b>
/// (§6's "error cached values are treated as blank points"): Excel writes <c>#N/A</c> into a
/// numeric cache, which is no number.
/// </param>
/// <param name="Text">
/// The point's <c>c:v</c> verbatim when the cache is a string cache, or <see langword="null"/>
/// for a numeric one. §2's category labels come from here.
/// </param>
/// <param name="FormatCode">
/// <c>c:pt/@formatCode</c>, or <see langword="null"/> when the point declares none — in which case
/// §2's cache-level <see cref="DataRef.FormatCode"/> is what FS-02 formats it with.
/// </param>
public sealed record CachePoint(int? Idx, double? Number, string? Text, string? FormatCode)
{
    /// <summary>
    /// Whether a numeric cache says <c>#N/A</c> here, the one error Excel keeps in it: a blank point that a line runs on
    /// over, and whose bar counts as a zero on its axis (§6).
    /// </summary>
    public bool NotAvailable { get; init; }
}

/// <summary>
/// One <c>c:cat</c>, <c>c:val</c>, <c>c:xVal</c> or <c>c:yVal</c> — a reference and its points, as the
/// file holds them or as the cells have them (FS-05 §2).
/// </summary>
/// <remarks>
/// <para><b>What is plotted are the points, and never <see cref="Reference"/>,</b> which is to a range
/// in a workbook this module is not handed. It is kept for the host: as Excel does, that reads the
/// points from the cells again before the chart is drawn (FS-11 §3.6).</para>
/// <para><b>The points of a multi-level reference are its innermost names</b> (§2's <c>c:multiLvlStrRef</c>
/// rule), and the names round them are <see cref="OuterLevels"/>.</para>
/// </remarks>
/// <param name="HasCache">
/// Whether the reference carried a <c>c:numCache</c> or <c>c:strCache</c> at all. <b>False is
/// §2's no-data series</b> — W4001, a legend entry and a colour slot and nothing plotted — and it
/// is a different claim from a cache that is present and empty.
/// </param>
/// <param name="IsNumeric">
/// Whether the cache is a <c>c:numCache</c>. A string cache's points carry
/// <see cref="CachePoint.Text"/>; a numeric cache's carry <see cref="CachePoint.Number"/>.
/// </param>
/// <param name="MultiLevel">
/// Whether the names have more than one level, as a <c>c:multiLvlStrRef</c> has them (§2).
/// </param>
/// <param name="PtCount">
/// <c>c:ptCount/@val</c> — how many points the cache declares, which §2 makes the category count
/// rather than the number of <c>c:pt</c> elements present. <see langword="null"/> when the element
/// is absent.
/// </param>
/// <param name="FormatCode">
/// <c>c:formatCode</c>, the cache-level format code §2 feeds to FS-02, or <see langword="null"/>
/// when the cache declares none.
/// </param>
/// <param name="Points">
/// The <c>c:pt</c> children in document order. Sparse and not re-indexed: §2's "missing idx =
/// blank point" is a rule about what is absent, and materialising the blanks here would make a
/// cache of two points in a thousand-point range a thousand records.
/// </param>
public sealed record DataRef(
    bool HasCache,
    bool IsNumeric,
    bool MultiLevel,
    int? PtCount,
    string? FormatCode,
    IReadOnlyList<CachePoint> Points)
{
    private readonly string? _firstFormat;

    /// <summary>
    /// <c>c:f</c>, the cells the points were taken from, or <see langword="null"/> for points that stand in
    /// the chart itself.
    /// </summary>
    public string? Reference { get; init; }

    /// <summary>
    /// The names round the innermost ones, as years are round their months: a list for each level, the one next to the
    /// innermost first. A name counts for every category from its own to the next name's.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<CachePoint>> OuterLevels { get; init; } = [];

    /// <summary>
    /// The format of the first cell, be it empty: <see cref="FormatCode"/>, for a point states one of its own only where it
    /// has another. Without one it is that of the first point that has one. Points that are put into the order of their dates
    /// (FS-05 §5.2) keep what it was before, for the axis of values goes by the first cell and not by the first day.
    /// </summary>
    internal string? FirstFormat
    {
        get => _firstFormat ?? new[] { Points.FirstOrDefault(static point => point.Idx == 0)?.FormatCode, FormatCode }
            .Concat(Points.Select(static point => point.FormatCode))
            .FirstOrDefault(static code => code is { Length: > 0 });
        init => _firstFormat = value;
    }

    /// <summary>The texts of all the points, a blank between them: what a label shows that is linked to these cells (FS-05 §4.8).</summary>
    /// <param name="most">How many characters of it are wanted at most; the points behind them are not looked at.</param>
    internal string Joined(int most)
    {
        var text = new StringBuilder();
        foreach (CachePoint point in Points)
        {
            if (string.IsNullOrEmpty(point.Text))
            {
                continue;
            }

            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(point.Text.AsSpan(0, Math.Min(point.Text.Length, Math.Max(0, most - text.Length))));
            if (text.Length >= most)
            {
                break;
            }
        }

        return text.Length > most ? text.ToString(0, most) : text.ToString();
    }
}
