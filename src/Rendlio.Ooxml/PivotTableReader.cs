using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the pivot tables of a sheet, <c>xl/pivotTables/pivotTableN.xml</c>, into the model (FS-01
/// §4.11): where each stands and the style it asks for.
/// </summary>
/// <remarks>
/// Nothing else of the part is read. The cells of a pivot table are ordinary cells of the sheet and print
/// from there; its fields, its cache and its refresh change no page. The style does, and no page has it yet:
/// a pivot table that names one is W1026.
/// </remarks>
internal static class PivotTableReader
{
    private const string PivotTableElement = "pivotTableDefinition";
    private const string LocationElement = "location";
    private const string StyleInfoElement = "pivotTableStyleInfo";

    private const string StyleDetail =
        "The style of a pivot table is not applied (FS-01 §4.11). Its cells print with their values and their own "
        + "formats, and without the lines, the fills and the bold that the style gives them.";

    /// <summary>Reads the pivot tables that hang off one worksheet part.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005, W1026 and W2010 land here.</param>
    /// <param name="worksheetPart">The name of the worksheet part.</param>
    /// <returns>The pivot tables in the order the sheet's relationships state them, each part once.</returns>
    /// <remarks>
    /// A worksheet has no element that names its pivot tables, as it has <c>tableParts</c> for its tables:
    /// the relationship alone puts one on the sheet.
    /// </remarks>
    internal static IReadOnlyList<SheetPivotTable> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string worksheetPart)
    {
        var pivots = new List<SheetPivotTable>();
        var read = new HashSet<string>(OpcPartName.Comparer);
        foreach (GraphPart one in graph.OfRole(PartRole.PivotTable))
        {
            if (one.Part is { } part
                && OpcPartName.Comparer.Equals(one.Source, worksheetPart)
                && read.Add(part.Name))
            {
                _ = PartReader.Read(package, governor, report, part, PartRequirement.Optional, reader =>
                {
                    if (Parse(reader, report, part.Name) is not { } pivot)
                    {
                        return null;
                    }

                    pivots.Add(pivot);
                    Report(report, pivot, part.Name);
                    return pivots;
                });
            }
        }

        return pivots;
    }

    private static void Report(ReportBuilder report, SheetPivotTable pivot, string partName)
    {
        if (pivot.Style?.Name is null)
        {
            return;
        }

        var where = ReportLocation.ForObject(null, partName);
        report.Warn(ParseWarnings.TableFormattingNotApplied, WarningSeverity.Warn, [partName], where);
        report.Add(Features.F_PARSE_Tables, FeatureStatus.Unsupported, where, StyleDetail);
    }

    /// <summary>Reads one pivot table part.</summary>
    /// <param name="reader">A guarded reader at the start of the part.</param>
    /// <param name="report">The run accumulator; W2010 lands here.</param>
    /// <param name="partName">The part, for the report's locations.</param>
    /// <returns>
    /// The pivot table, or <see langword="null"/> when the part holds none or its <c>location/@ref</c>
    /// names no rectangle of the grid.
    /// </returns>
    internal static SheetPivotTable? Parse(XmlReader reader, ReportBuilder report, string partName)
    {
        if (!XmlChildren.MoveToRoot(reader, PivotTableElement))
        {
            return null;
        }

        var where = ReportLocation.ForObject(null, partName);
        string? name = reader.GetAttribute("name") is { Length: > 0 } stated ? XStringEscapes.Decode(stated) : null;

        SheetPivotTable? pivot = null;
        PivotTableStyleInfo? style = null;
        XmlChildren.Each(reader, child =>
        {
            switch (child)
            {
                case LocationElement when pivot is null
                    && reader.GetAttribute("ref") is { } reference
                    && A1Reference.TryParseRectangle(reference, out CellRange range):
                    pivot = new SheetPivotTable(
                        name,
                        range,
                        Count("firstHeaderRow"),
                        Count("firstDataRow"),
                        Count("firstDataCol"),
                        Style: null);
                    break;

                case StyleInfoElement when style is null:
                    style = new PivotTableStyleInfo(
                        TableReader.StyleName(reader),
                        Flag("showRowHeaders"),
                        Flag("showColHeaders"),
                        Flag("showRowStripes"),
                        Flag("showColStripes"),
                        Flag("showLastColumn"));
                    break;

                default:
                    break;
            }
        });

        return pivot is null ? null : pivot with { Style = style };

        int Count(string attribute) =>
            XmlAttributes.ReadIndex(reader.GetAttribute(attribute), "location/@" + attribute, report, where) ?? 0;

        bool Flag(string attribute) =>
            XmlAttributes.ReadBoolean(
                reader.GetAttribute(attribute), "pivotTableStyleInfo/@" + attribute, report, where);
    }
}
