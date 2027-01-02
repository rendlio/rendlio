namespace Rendlio.Model;

/// <summary>
/// What one column of a table is filtered by: one <c>autoFilter/filterColumn</c> of the table's part (FS-01 §4.11).
/// </summary>
/// <param name="Column">Its column, the table's first one being 0: <c>@colId</c>.</param>
/// <param name="Kind">What kind of filter it is.</param>
/// <param name="Values">
/// The texts that stay, as the cells show them: <c>filters/filter/@val</c>. Empty for the other kinds.
/// </param>
/// <param name="Dates">The days, months or years that stay: <c>filters/dateGroupItem</c>.</param>
/// <param name="Blanks">Whether the empty cells stay: <c>filters/@blank</c>.</param>
/// <remarks>
/// A page takes nothing from it: the file states which rows are hidden. It says which buttons of a slicer are
/// selected.
/// </remarks>
public sealed record TableColumnFilter(
    int Column,
    TableFilterKind Kind,
    IReadOnlyList<string> Values,
    IReadOnlyList<TableDateFilter> Dates,
    bool Blanks);

/// <summary>What a <see cref="TableColumnFilter"/> asks of a cell.</summary>
public enum TableFilterKind
{
    /// <summary>To show one of its texts or dates.</summary>
    Listed,

    /// <summary>Not to be empty: a <c>customFilter</c> that is <c>notEqual</c> to a blank.</summary>
    NotBlank,

    /// <summary>Anything else: a comparison, a pattern, the ten largest, a colour, a period of time.</summary>
    Other,
}

/// <summary>
/// One <c>dateGroupItem</c>: a year, or a part of one down to a second. What lies below its
/// <c>@dateTimeGrouping</c> is <see langword="null"/>.
/// </summary>
/// <param name="Year"><c>@year</c>.</param>
/// <param name="Month"><c>@month</c>, 1 to 12.</param>
/// <param name="Day"><c>@day</c>; 0 is the day of a time that stands alone, which Excel calls 0 January 1900.</param>
/// <param name="Hour"><c>@hour</c>.</param>
/// <param name="Minute"><c>@minute</c>.</param>
/// <param name="Second"><c>@second</c>.</param>
public sealed record TableDateFilter(
    int Year,
    int? Month = null,
    int? Day = null,
    int? Hour = null,
    int? Minute = null,
    int? Second = null)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(Year, Month ?? -1, Day ?? -1, Hour ?? -1, Minute ?? -1, Second ?? -1);
}
