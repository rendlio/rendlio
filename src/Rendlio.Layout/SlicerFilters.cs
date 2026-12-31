using Rendlio.Model;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// Whether a cell passes the filter of its table's column (FS-01 §4.11), which is what a slicer shows (FS-03 §14.2).
/// </summary>
/// <param name="dateSystem">The workbook's date system.</param>
internal sealed class SlicerFilters(DateSystem dateSystem)
{
    private const double SecondsPerDay = 86_400.0;

    private readonly Dictionary<TableColumnFilter, (HashSet<string> Texts, HashSet<TableDateFilter> Dates)> _known =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Asks a filter about a cell.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="value">The cell's value.</param>
    /// <param name="text">What the cell shows, without the blanks around it.</param>
    /// <returns>
    /// Whether the filter leaves the cell, or <see langword="null"/> for a filter that is not worked out here.
    /// </returns>
    internal bool? Passes(TableColumnFilter filter, ModelValue value, string text)
    {
        switch (filter.Kind)
        {
            case TableFilterKind.NotBlank:
                return text.Length > 0;

            case TableFilterKind.Listed when text.Length == 0:
                return filter.Blanks;

            case TableFilterKind.Listed:
                break;

            default:
                return null;
        }

        if (!_known.TryGetValue(filter, out (HashSet<string> Texts, HashSet<TableDateFilter> Dates) lists))
        {
            lists = (filter.Values.Select(static one => one.Trim(' ')).ToHashSet(StringComparer.OrdinalIgnoreCase), [.. filter.Dates]);
            _known.Add(filter, lists);
        }

        return lists.Texts.Contains(text)
            || (lists.Dates.Count > 0 && value is ModelValue.Number number && Listed(lists.Dates, number.Value));
    }

    /// <summary>Whether a list names the second of a serial, or the minute, the hour, the day, the month or the year it lies in.</summary>
    private bool Listed(HashSet<TableDateFilter> dates, double serial)
    {
        // To the second first: the last thousandth of a day is a time of the next one.
        double whole = Math.Round(serial * SecondsPerDay, MidpointRounding.AwayFromZero) / SecondsPerDay;
        if (DateSerial.SerialToDateParts(whole, dateSystem) is not { } day)
        {
            return false;
        }

        int second = (int)Math.Round(day.DayFraction * SecondsPerDay, MidpointRounding.AwayFromZero);
        var date = new TableDateFilter(day.Year, day.Month, day.Day, second / 3600, second / 60 % 60, second % 60);
        return dates.Contains(date)
            || dates.Contains(date = date with { Second = null })
            || dates.Contains(date = date with { Minute = null })
            || dates.Contains(date = date with { Hour = null })
            || dates.Contains(date = date with { Day = null })
            || dates.Contains(date with { Month = null });
    }
}
