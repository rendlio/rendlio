using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the tables of a sheet, <c>xl/tables/tableN.xml</c>, into the model (FS-01 §4.11): where each
/// stands, whether it has a header row and a total row, and the look it asks for.
/// </summary>
/// <remarks>
/// Each table has one entry under <c>F-PARSE-tables</c>: it prints with its style, or it cannot be read and its
/// cells print without (W1026). A table that names no style, or one that the workbook does not have, is plain in
/// Excel too.
/// </remarks>
internal static class TableReader
{
    private const string TableElement = "table";
    private const string StyleInfoElement = "tableStyleInfo";
    private const string AutoFilterElement = "autoFilter";

    private const string UnreadableDetail =
        "A table cannot be read: the sheet's link leads to no table in the file, or the table's part does not say which "
        + "cells it has. The cells print with their values and their own formats, and without the look of the table's "
        + "style.";

    /// <summary>Reads the tables one worksheet names in its <c>tableParts</c>.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005, W1026 and W2010 land here.</param>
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
        var parts = new Dictionary<string, GraphPart>(StringComparer.Ordinal);
        foreach (GraphPart one in graph.OfRole(PartRole.Table))
        {
            if (OpcPartName.Comparer.Equals(one.Source, worksheetPart))
            {
                _ = parts.TryAdd(one.RelationshipId, one);
            }
        }

        var tables = new List<SheetTable>();
        var read = new HashSet<string>(OpcPartName.Comparer);
        foreach (string id in relationshipIds)
        {
            if (parts.TryGetValue(id, out GraphPart? one) && read.Add(one.ReportName))
            {
                int before = tables.Count;
                if (one.Part is { } part)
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

                Report(report, one.ReportName, isRead: tables.Count > before);
            }
        }

        return tables;
    }

    private static void Report(ReportBuilder report, string name, bool isRead)
    {
        var where = ReportLocation.ForObject(null, name);
        if (isRead)
        {
            report.Add(Features.F_PARSE_Tables, FeatureStatus.Rendered, where);
            return;
        }

        report.Warn(ParseWarnings.TableFormattingNotApplied, WarningSeverity.Warn, [name], where);
        report.Add(Features.F_PARSE_Tables, FeatureStatus.Unsupported, where, UnreadableDetail);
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
        int? border = XmlAttributes.ReadIndex(
            reader.GetAttribute("tableBorderDxfId"), "table/@tableBorderDxfId", report, where);

        TableStyleInfo? style = null;
        IReadOnlyList<TableColumnFilter>? filters = null;
        List<int> columns = [];
        int? id = XmlAttributes.ReadIndex(reader.GetAttribute("id"), "table/@id", report, where);
        CellRange? filter = null;
        List<string> names = [];
        XmlChildren.Each(reader, child =>
        {
            switch (child)
            {
                case AutoFilterElement when filters is null:
                    filter = AutoFilterReader.Read(reader, report, where, out filters);
                    return;

                case "tableColumns":
                    XmlChildren.Each(reader, _ =>
                    {
                        columns.Add(XmlAttributes.ReadIndex(reader.GetAttribute("id"), "tableColumn/@id", report, where) ?? 0);
                        names.Add(XStringEscapes.Decode(reader.GetAttribute("name") ?? string.Empty));
                    });
                    return;

                default:
                    break;
            }

            if (style is null && string.Equals(child, StyleInfoElement, StringComparison.Ordinal))
            {
                style = new TableStyleInfo(
                    StyleName(reader),
                    Flag("showFirstColumn"),
                    Flag("showLastColumn"),
                    Flag("showRowStripes"),
                    Flag("showColumnStripes"));
            }
        });

        return new SheetTable(name, range, header > 0, total > 0, style)
        {
            Filter = filter,
            BorderDxfId = border,
            Id = id,
            ColumnIds = columns,
            Columns = names,
            Filters = filters ?? [],
        };

        bool Flag(string attribute) =>
            XmlAttributes.ReadBoolean(reader.GetAttribute(attribute), "tableStyleInfo/@" + attribute, report, where);
    }

    /// <summary>The <c>@name</c> of a style info element, unescaped; <see langword="null"/> for none.</summary>
    /// <param name="reader">A reader on the element.</param>
    /// <returns>The name.</returns>
    internal static string? StyleName(XmlReader reader) =>
        reader.GetAttribute("name") is { Length: > 0 } name ? XStringEscapes.Decode(name) : null;
}
