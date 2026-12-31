using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>The filter of a sheet or of a table: <c>autoFilter</c> (FS-01 §4.9).</summary>
internal static class AutoFilterReader
{
    private const string ColumnElement = "filterColumn";

    /// <summary>Reads the element to its end.</summary>
    /// <param name="reader">A reader on the element.</param>
    /// <returns>
    /// The range of the filter, its header row included, or <see langword="null"/> when no column of it has a criterion
    /// and when <c>@ref</c> names no rectangle.
    /// </returns>
    internal static CellRange? Read(XmlReader reader)
    {
        string? reference = reader.GetAttribute("ref");
        bool filters = false;
        XmlChildren.Each(reader, child =>
        {
            if (string.Equals(child, ColumnElement, StringComparison.Ordinal))
            {
                // A column without a child only says whether its button is shown.
                XmlChildren.Each(reader, _ => filters = true);
            }
        });

        return filters && reference is not null && A1Reference.TryParseRectangle(reference, out CellRange range) ? range : null;
    }
}
