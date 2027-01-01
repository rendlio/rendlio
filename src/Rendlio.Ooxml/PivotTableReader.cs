using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the pivot tables of a sheet, <c>xl/pivotTables/pivotTableN.xml</c>, into the model (FS-01
/// §4.11): where each stands, the style it asks for, and what its rows and columns are.
/// </summary>
/// <remarks>
/// The cells of a pivot table are ordinary cells of the sheet and print from there. Its cache, its filters and its
/// refresh change no page and are not read; what each row and column is decides which part of the style lies on it.
/// </remarks>
internal static class PivotTableReader
{
    /// <summary>
    /// How many fields of one axis are looked at. A field takes a look at every row of the table; Excel's own window
    /// has no room for more than a dozen of them.
    /// </summary>
    internal const int MaxAxisFields = 64;

    private const string PivotTableElement = "pivotTableDefinition";
    private const string LocationElement = "location";
    private const string StyleInfoElement = "pivotTableStyleInfo";

    /// <summary>What <c>x/@v</c> says where a row or a column has no item of a field: the line of a function among the others.</summary>
    private const string NoItem = "1048832";

    private const string StyleDetail =
        "A pivot table prints with the parts of its style that the table switches on, under the formats of its cells.";

    /// <summary>Reads the pivot tables that hang off one worksheet part.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005, W2010 and an entry for each pivot table with a style land here.</param>
    /// <param name="budget">The workbook's cells: each line of a pivot table counts as one, and so does each rule by groups.</param>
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
        UsedRangeBudget budget,
        string worksheetPart)
    {
        var pivots = new List<SheetPivotTable>();
        var read = new HashSet<string>(OpcPartName.Comparer);
        foreach (GraphPart one in graph.OfRole(PartRole.PivotTable))
        {
            if (one.Part is { } part
                && OpcPartName.Comparer.Equals(one.Source, worksheetPart)
                && read.Add(part.Name)
                && PartReader.Read(package, governor, report, part, PartRequirement.Optional, reader => Parse(reader, report, part.Name))
                    is { } pivot)
            {
                budget.Commit((long)pivot.Rows.Lines.Count + pivot.Columns.Lines.Count + pivot.GroupedRules.Count);
                pivots.Add(pivot);
                if (pivot.Style?.Name is not null)
                {
                    report.Add(Features.F_PARSE_Tables, FeatureStatus.Rendered, ReportLocation.ForObject(null, part.Name), StyleDetail);
                }
            }
        }

        return pivots;
    }

    /// <summary>Reads one pivot table part.</summary>
    /// <param name="reader">A guarded reader at the start of the part.</param>
    /// <param name="report">The run accumulator; W2010 lands here.</param>
    /// <param name="partName">The part, for the report's locations.</param>
    /// <returns>
    /// The pivot table, or <see langword="null"/> when the part holds none or its <c>location/@ref</c>
    /// names no rectangle of the grid.
    /// </returns>
    internal static SheetPivotTable? Parse(XmlReader reader, ReportBuilder report, string partName) =>
        XmlChildren.MoveToRoot(reader, PivotTableElement) ? new Pass(reader, report, partName).Run() : null;

    /// <summary>One pass over one part: what an axis is made of stands in three places of it.</summary>
    private sealed class Pass(XmlReader reader, ReportBuilder report, string partName)
    {
        private readonly ReportLocation _where = ReportLocation.ForObject(null, partName);
        private readonly List<PivotAxisField> _fields = [];
        private SheetPivotTable? _pivot;
        private PivotTableStyleInfo? _style;
        private (List<int> Fields, List<PivotLine> Lines) _rows = ([], []);
        private (List<int> Fields, List<PivotLine> Lines) _columns = ([], []);
        private readonly List<PivotGroupedRule> _grouped = [];
        private int _pageFields;
        private bool _hasValues;

        internal SheetPivotTable? Run()
        {
            string? name = reader.GetAttribute("name") is { Length: > 0 } stated ? XStringEscapes.Decode(stated) : null;
            var values = new PivotAxisField(
                IsValues: true,
                Flag("outlineData", "pivotTableDefinition"),
                Flag("compactData", "pivotTableDefinition", fallback: true),
                BreaksPages: false);
            bool overThenDown = Flag("pageOverThenDown", "pivotTableDefinition");
            bool foldButtons = Flag("showDrill", "pivotTableDefinition", fallback: true);
            bool printsButtons = Flag("printDrill", "pivotTableDefinition");
            bool grandTotals = Flag("colGrandTotals", "pivotTableDefinition", fallback: true);
            bool repeatsLabels = Flag("itemPrintTitles", "pivotTableDefinition");
            int indent = Count("indent", "pivotTableDefinition") ?? 1;

            XmlChildren.Each(reader, child =>
            {
                switch (child)
                {
                    case LocationElement when _pivot is null
                        && reader.GetAttribute("ref") is { } reference
                        && A1Reference.TryParseRectangle(reference, out CellRange range):
                        _pivot = new SheetPivotTable(
                            name,
                            range,
                            Count("firstHeaderRow", LocationElement) ?? 0,
                            Count("firstDataRow", LocationElement) ?? 0,
                            Count("firstDataCol", LocationElement) ?? 0,
                            Style: null)
                        {
                            PageFields = new PivotPageFields(
                                0,
                                Count("rowPageCount", LocationElement) ?? 0,
                                Count("colPageCount", LocationElement) ?? 0,
                                overThenDown),
                            FoldButtons = foldButtons,
                            PrintsFoldButtons = printsButtons,
                            PartName = partName,
                            GrandTotals = grandTotals,
                            RepeatsLabels = repeatsLabels,
                            Indent = indent,
                        };
                        break;

                    case "pivotFields":
                        XmlChildren.Each(reader, ReadField);
                        break;

                    case "rowFields":
                        XmlChildren.Each(reader, one => ReadAxisField(one, _rows.Fields));
                        break;

                    case "colFields":
                        XmlChildren.Each(reader, one => ReadAxisField(one, _columns.Fields));
                        break;

                    case "rowItems":
                        XmlChildren.Each(reader, one => ReadLine(one, _rows.Lines, CellRef.MaxRow));
                        break;

                    case "colItems":
                        XmlChildren.Each(reader, one => ReadLine(one, _columns.Lines, CellRef.MaxColumn));
                        break;

                    case "pageFields":
                        XmlChildren.Each(reader, one => _pageFields += string.Equals(one, "pageField", StringComparison.Ordinal) ? 1 : 0);
                        break;

                    case "dataFields":
                        XmlChildren.Each(reader, one => _hasValues |= string.Equals(one, "dataField", StringComparison.Ordinal));
                        break;

                    case "conditionalFormats":
                        XmlChildren.Each(reader, ReadRule);
                        break;

                    case StyleInfoElement when _style is null:
                        _style = new PivotTableStyleInfo(
                            TableReader.StyleName(reader),
                            Flag("showRowHeaders", StyleInfoElement),
                            Flag("showColHeaders", StyleInfoElement),
                            Flag("showRowStripes", StyleInfoElement),
                            Flag("showColStripes", StyleInfoElement),
                            Flag("showLastColumn", StyleInfoElement));
                        break;

                    default:
                        break;
                }
            });

            return _pivot is null
                ? null
                : _pivot with
                {
                    Style = _style,
                    Rows = Axis(_rows, values),
                    Columns = Axis(_columns, values),
                    HasValues = _hasValues,
                    GroupedRules = _grouped.Count == 0 ? (IReadOnlyList<PivotGroupedRule>)[] : _grouped,
                    PageFields = _pivot.PageFields with { Count = _pageFields },
                };
        }

        private PivotAxis Axis((List<int> Fields, List<PivotLine> Lines) axis, PivotAxisField values) =>
            axis is { Fields.Count: 0, Lines.Count: 0 }
                ? PivotAxis.None
                : new PivotAxis(
                    [.. axis.Fields.Select(index => index < 0 ? values : index < _fields.Count ? _fields[index] : Plain)],
                    axis.Lines);

        /// <summary>What a field is that the part says nothing of: the schema's own defaults.</summary>
        private static PivotAxisField Plain { get; } = new(IsValues: false, Outline: true, Compact: true, BreaksPages: false);

        private void ReadField(string element)
        {
            if (string.Equals(element, "pivotField", StringComparison.Ordinal))
            {
                _fields.Add(new PivotAxisField(
                    IsValues: false,
                    Flag("outline", element, fallback: true),
                    Flag("compact", element, fallback: true),
                    Flag("insertPageBreak", element)));
            }
        }

        private void ReadRule(string element)
        {
            if (string.Equals(element, "conditionalFormat", StringComparison.Ordinal)
                && reader.GetAttribute("type") is "row" or "column"
                && Count("priority", element) is { } priority)
            {
                _grouped.Add(new PivotGroupedRule(priority, reader.GetAttribute("type") is "column"));
            }
        }

        private void ReadAxisField(string element, List<int> fields)
        {
            if (string.Equals(element, "field", StringComparison.Ordinal) && fields.Count < MaxAxisFields)
            {
                // The one number of the schema's signed ones that Excel writes: -2 is the place of the value fields.
                fields.Add(reader.GetAttribute("x") is "-2" ? -1 : Count("x", element) ?? int.MaxValue);
            }
        }

        private void ReadLine(string element, List<PivotLine> lines, int most)
        {
            if (!string.Equals(element, "i", StringComparison.Ordinal) || lines.Count >= most)
            {
                return;
            }

            PivotLineKind kind = reader.GetAttribute("t") switch
            {
                null or "data" => PivotLineKind.Item,
                "grand" => PivotLineKind.GrandTotal,
                "blank" => PivotLineKind.Blank,
                _ => PivotLineKind.Subtotal,
            };
            int level = Count("r", element) ?? 0;
            int value = Count("i", element) ?? 0;
            int labels = 0;
            int empty = 0;
            XmlChildren.Each(reader, one =>
            {
                if (string.Equals(one, "x", StringComparison.Ordinal))
                {
                    // Where the line has no item of a field there is no label, and before the first label none begins there.
                    bool none = reader.GetAttribute("v") is NoItem;
                    empty += none && labels == 0 ? 1 : 0;
                    labels += none ? 0 : 1;
                }
            });
            lines.Add(new PivotLine(kind, (int)Math.Min((long)level + empty, int.MaxValue), labels, value));
        }

        private int? Count(string attribute, string element) =>
            XmlAttributes.ReadIndex(reader.GetAttribute(attribute), element + "/@" + attribute, report, _where);

        private bool Flag(string attribute, string element, bool fallback = false) =>
            XmlAttributes.ReadBoolean(reader.GetAttribute(attribute), element + "/@" + attribute, report, _where, fallback);
    }
}
