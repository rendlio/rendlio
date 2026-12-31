using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>The filter of a sheet or of a table: <c>autoFilter</c> (FS-01 §4.9).</summary>
internal static class AutoFilterReader
{
    /// <summary>Reads the element to its end.</summary>
    /// <param name="reader">A reader on the element.</param>
    /// <param name="report">The run accumulator; W2010 lands here.</param>
    /// <param name="where">The sheet or the part, for the report's locations.</param>
    /// <param name="filters">What the columns are filtered by.</param>
    /// <returns>
    /// The range of the filter, its header row included, or <see langword="null"/> when no column of it is filtered and
    /// when <c>@ref</c> names no rectangle.
    /// </returns>
    internal static CellRange? Read(
        XmlReader reader, ReportBuilder report, ReportLocation where, out IReadOnlyList<TableColumnFilter> filters)
    {
        string? reference = reader.GetAttribute("ref");
        filters = TableFilterReader.Read(reader, report, where);
        return filters.Count > 0 && reference is not null && A1Reference.TryParseRectangle(reference, out CellRange range)
            ? range
            : null;
    }
}
