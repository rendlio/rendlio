using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the tables of a sheet, <c>xl/tables/tableN.xml</c>, into the model (FS-01 §4.11): where each
/// stands, whether it has a header row and a total row, and the style it asks for.
/// </summary>
/// <remarks>
/// Reading a table applies nothing of its style. That the page lacks it is said by
/// <see cref="DetectOnlyParts"/> (W1026 and <c>F-PARSE-tables</c>), once per part and whether or not the
/// part can be read, so a table that is dropped here has its entry already.
/// </remarks>
internal static class TableReader
{
    private const string TableElement = "table";
    private const string StyleInfoElement = "tableStyleInfo";
    private const string AutoFilterElement = "autoFilter";

    /// <summary>Reads the tables one worksheet names in its <c>tableParts</c>.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 and W2010 land here.</param>
    /// <param name="worksheetPart">The name of the worksheet part.</param>
    /// <param name="relationshipIds">The <c>tablePart/@r:id</c> values, in document order.</param>
    /// <returns>The tables in that order, each part once.</returns>
    internal static IReadOnlyList<SheetTable> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string worksheetPart,
        IReadOnlyList<string> relationshipIds)
    {
        if (relationshipIds.Count == 0)
        {
            return [];
        }

        // One pass over the graph instead of one per id: a sheet may name as many ids as its bytes hold.
        var parts = new Dictionary<string, OpcPart>(StringComparer.Ordinal);
        foreach (GraphPart one in graph.OfRole(PartRole.Table))
        {
            if (one.Part is { } part && OpcPartName.Comparer.Equals(one.Source, worksheetPart))
            {
                _ = parts.TryAdd(one.RelationshipId, part);
            }
        }

        var tables = new List<SheetTable>();
        var read = new HashSet<string>(OpcPartName.Comparer);
        foreach (string id in relationshipIds)
        {
            if (parts.TryGetValue(id, out OpcPart? part) && read.Add(part.Name))
            {
                _ = PartReader.Read(package, governor, report, part, PartRequirement.Optional, reader =>
                {
                    if (Parse(reader, report, part.Name) is not { } table)
                    {
                        return null;
                    }

                    tables.Add(table);
                    return tables;
                });
            }
        }

        return tables;
    }

    /// <summary>Reads one table part.</summary>
    /// <param name="reader">A guarded reader at the start of the part.</param>
    /// <param name="report">The run accumulator; W2010 lands here.</param>
    /// <param name="partName">The part, for the report's locations.</param>
    /// <returns>
    /// The table, or <see langword="null"/> when the part holds none or its <c>@ref</c> names no
    /// rectangle of the grid.
    /// </returns>
    internal static SheetTable? Parse(XmlReader reader, ReportBuilder report, string partName)
    {
        if (!XmlChildren.MoveToRoot(reader, TableElement)
            || reader.GetAttribute("ref") is not { } reference
            || !A1Reference.TryParseRectangle(reference, out CellRange range))
        {
            return null;
        }

        var where = ReportLocation.ForObject(null, partName);
        string name = XStringEscapes.Decode(reader.GetAttribute("displayName") ?? string.Empty);
        int header = XmlAttributes.ReadIndex(
            reader.GetAttribute("headerRowCount"), "table/@headerRowCount", report, where) ?? 1;
        int total = XmlAttributes.ReadIndex(
            reader.GetAttribute("totalsRowCount"), "table/@totalsRowCount", report, where) ?? 0;

        TableStyleInfo? style = null;
        CellRange? filter = null;
        XmlChildren.Each(reader, child =>
        {
            if (style is null && string.Equals(child, StyleInfoElement, StringComparison.Ordinal))
            {
                style = new TableStyleInfo(
                    StyleName(reader),
                    Flag("showFirstColumn"),
                    Flag("showLastColumn"),
                    Flag("showRowStripes"),
                    Flag("showColumnStripes"));
            }
            else if (filter is null && string.Equals(child, AutoFilterElement, StringComparison.Ordinal))
            {
                filter = AutoFilterReader.Read(reader);
            }
        });

        return new SheetTable(name, range, header > 0, total > 0, style) { Filter = filter };

        bool Flag(string attribute) =>
            XmlAttributes.ReadBoolean(reader.GetAttribute(attribute), "tableStyleInfo/@" + attribute, report, where);
    }

    /// <summary>The <c>@name</c> of a style info element, unescaped; <see langword="null"/> for none.</summary>
    /// <param name="reader">A reader on the element.</param>
    /// <returns>The name.</returns>
    internal static string? StyleName(XmlReader reader) =>
        reader.GetAttribute("name") is { Length: > 0 } name ? XStringEscapes.Decode(name) : null;
}
