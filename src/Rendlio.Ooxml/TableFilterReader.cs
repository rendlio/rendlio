using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>Reads what the columns of a table or of a sheet are filtered by, its <c>autoFilter</c> (FS-01 §4.11).</summary>
/// <remarks>
/// A slicer of a table shows it (§4.14), and the printed row numbers show that there is a filter at all. Which rows are
/// hidden stands in the rows themselves.
/// </remarks>
internal static class TableFilterReader
{
    private const string FilterItem = "filters/dateGroupItem/@";

    /// <summary>Reads one <c>autoFilter</c>, left on its end tag.</summary>
    /// <param name="reader">A reader on the element.</param>
    /// <param name="report">The run accumulator; W2010 lands here.</param>
    /// <param name="where">The part, for the report's locations.</param>
    /// <returns>
    /// The filters, in document order. A <c>filterColumn</c> that only hides its button filters nothing, nor does one
    /// whose list is empty: EPPlus writes such a list for every column with a slicer.
    /// </returns>
    internal static IReadOnlyList<TableColumnFilter> Read(XmlReader reader, ReportBuilder report, ReportLocation where)
    {
        List<TableColumnFilter> filters = [];
        XmlChildren.Each(reader, child =>
        {
            if (string.Equals(child, "filterColumn", StringComparison.Ordinal)
                && Index("filterColumn/@colId", "colId") is int column
                && Column(column) is { } filter)
            {
                filters.Add(filter);
            }
        });

        return filters;

        TableColumnFilter? Column(int column)
        {
            TableColumnFilter? found = null;
            XmlSubtree.Children(reader, () =>
            {
                found ??= reader.NamespaceURI switch
                {
                    OoxmlNamespaces.SpreadsheetMl => Criterion(column),

                    // A filter by one of the newer icons, stars and boxes, or by a long text. Excel writes it as
                    // alternate content, whose other branch lets everything through.
                    OoxmlNamespaces.SpreadsheetMlX14 => Other(column),
                    _ => null,
                };
                return reader.NodeType == XmlNodeType.EndElement;
            });

            return found;
        }

        // Measured: Excel takes neither a colour that names no format nor an extension for a filter.
        TableColumnFilter? Criterion(int column) => reader.LocalName switch
        {
            "filters" => Listed(column),
            "customFilters" when NotBlank() => new TableColumnFilter(column, TableFilterKind.NotBlank, [], [], Blanks: false),
            "colorFilter" when reader.GetAttribute("dxfId") is null => null,
            "extLst" => null,
            _ => Other(column),
        };

        static TableColumnFilter Other(int column) => new(column, TableFilterKind.Other, [], [], Blanks: false);

        TableColumnFilter? Listed(int column)
        {
            bool blanks = XmlAttributes.ReadBoolean(reader.GetAttribute("blank"), "filters/@blank", report, where);

            // The years of any other calendar are not the years of the cells' dates.
            bool gregorian = reader.GetAttribute("calendarType") is not { } calendar
                || string.Equals(calendar, "none", StringComparison.Ordinal)
                || calendar.StartsWith("gregorian", StringComparison.Ordinal);

            List<string> values = [];
            List<TableDateFilter> dates = [];
            XmlChildren.Each(reader, child =>
            {
                switch (child)
                {
                    case "filter" when reader.GetAttribute("val") is { } value:
                        values.Add(XStringEscapes.Decode(value));
                        break;

                    case "dateGroupItem" when Date() is { } date:
                        dates.Add(date);
                        break;

                    default:
                        break;
                }
            });

            if (values.Count == 0 && dates.Count == 0 && !blanks)
            {
                return null;
            }

            return dates.Count > 0 && !gregorian
                ? Other(column)
                : new TableColumnFilter(column, TableFilterKind.Listed, values, dates, blanks);
        }

        // Excel's own way to say it: one comparison, "not equal to a blank".
        bool NotBlank()
        {
            int comparisons = 0;
            bool blank = false;
            XmlChildren.Each(reader, child =>
            {
                comparisons++;
                blank = string.Equals(reader.GetAttribute("operator"), "notEqual", StringComparison.Ordinal)
                    && string.IsNullOrWhiteSpace(reader.GetAttribute("val"));
            });

            return comparisons == 1 && blank;
        }

        TableDateFilter? Date()
        {
            if (Index(FilterItem + "year", "year") is not int year)
            {
                return null;
            }

            int depth = reader.GetAttribute("dateTimeGrouping") switch
            {
                "year" => 0,
                "month" => 1,
                "day" => 2,
                "hour" => 3,
                "minute" => 4,
                _ => 5,
            };
            return new TableDateFilter(
                year, Part(1, "month"), Part(2, "day"), Part(3, "hour"), Part(4, "minute"), Part(5, "second"));

            int? Part(int at, string name) => at <= depth ? Index(FilterItem + name, name) : null;
        }

        int? Index(string path, string name) => XmlAttributes.ReadIndex(reader.GetAttribute(name), path, report, where);
    }
}
