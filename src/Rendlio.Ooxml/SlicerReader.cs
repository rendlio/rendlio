using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the slicers and the timelines of a workbook (FS-01 §4.14): <c>xl/slicers</c> and <c>xl/timelines</c> say how
/// each looks, <c>xl/slicerCaches</c> and <c>xl/timelineCaches</c> what it filters and what is selected.
/// </summary>
/// <remarks>
/// The items of a pivot table's slicer are numbers into the pivot cache, so the definition of that cache is read for
/// the fields that a slicer shows, and the pivot table for the names it gives their items. A workbook without a slicer
/// opens none of these parts.
/// </remarks>
internal sealed class SlicerReader
{
    /// <summary>The height of a button in a file that states none, in EMU: the one Excel gives a new slicer.</summary>
    private const int DefaultRowHeight = 241_300;

    private const double EmuPerPoint = 12_700.0;

    private readonly GuardedPackage _package;
    private readonly OpcPartGraph _graph;
    private readonly ResourceGovernor _governor;
    private readonly ReportBuilder _report;
    private readonly WorkbookModel _workbook;
    private readonly IReadOnlyDictionary<int, OpcPart> _sheetParts;
    private readonly CheckpointCounter _entries;

    private SlicerReader(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook,
        IReadOnlyDictionary<int, OpcPart> sheetParts)
    {
        _package = package;
        _graph = graph;
        _governor = governor;
        _report = report;
        _workbook = workbook;
        _sheetParts = sheetParts;
        _entries = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
    }

    /// <summary>Reads the slicers and the timelines into the model.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 and W2010 land here.</param>
    /// <param name="workbook">The model so far.</param>
    /// <param name="sheetParts">The part of each sheet, by the sheet's index.</param>
    /// <returns>The model with them; <paramref name="workbook"/> itself when the file has none.</returns>
    internal static WorkbookModel Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook,
        IReadOnlyDictionary<int, OpcPart> sheetParts)
    {
        bool slicers = graph.OfRole(PartRole.Slicer).Any();
        bool timelines = graph.OfRole(PartRole.Timeline).Any();
        if (!slicers && !timelines)
        {
            return workbook;
        }

        var reader = new SlicerReader(package, graph, governor, report, workbook, sheetParts);
        return workbook with
        {
            Slicers = slicers ? reader.Slicers() : workbook.Slicers,
            Timelines = timelines ? reader.Timelines() : workbook.Timelines,
        };
    }

    private Dictionary<string, Slicer> Slicers()
    {
        var caches = new Dictionary<string, SlicerCache>(StringComparer.OrdinalIgnoreCase);
        Each(PartRole.SlicerCache, "slicerCacheDefinition", (reader, where) =>
        {
            SlicerCache cache = Cache(reader, where);
            _ = caches.TryAdd(cache.Name, cache);
        });

        List<SlicerCache> pivots = [.. caches.Values.Where(static cache => cache.Items is not null)];
        Dictionary<(string PivotCache, string Field), PivotField> fields = PivotFields(pivots);
        Dictionary<(string PivotTable, int Field, NumberKey Item), string> captions = Captions(pivots, fields);

        // One source for all the slicers of a cache: a workbook can name the longest list of items as often as it likes.
        var sources = caches.ToDictionary(
            static cache => cache.Key,
            cache => cache.Value.Table ?? (SlicerSource?)Pivot(cache.Value, fields, captions),
            StringComparer.OrdinalIgnoreCase);

        var slicers = new Dictionary<string, Slicer>(StringComparer.OrdinalIgnoreCase);
        Each(PartRole.Slicer, "slicers", (reader, where) => XmlSubtree.Children(reader, () =>
        {
            if (string.Equals(reader.LocalName, "slicer", StringComparison.Ordinal) && Text(reader, "name") is { } name)
            {
                _ = slicers.TryAdd(name, new Slicer(
                    name,
                    Text(reader, "caption"),
                    Flag(reader, "slicer", "showCaption", where, fallback: true),
                    Math.Max(Index(reader, "slicer", "columnCount", where) ?? 1, 1),
                    (Index(reader, "slicer", "rowHeight", where) ?? DefaultRowHeight) / EmuPerPoint,
                    Text(reader, "style"),
                    sources.GetValueOrDefault(Text(reader, "cache") ?? string.Empty))
                {
                    FirstItem = Index(reader, "slicer", "startItem", where) ?? 0,
                });
                _entries.Advance();
            }

            return false;
        }));

        return slicers;
    }

    /// <summary>One slicer cache: what its slicers filter.</summary>
    private SlicerCache Cache(XmlReader reader, ReportLocation where)
    {
        string name = Text(reader, "name") ?? string.Empty;
        string field = Text(reader, "sourceName") ?? string.Empty;
        (int Sheet, string Name)? pivotTable = null;
        TableSlicerSource? table = null;
        string? pivotCache = null;
        List<(int Item, bool Selected, bool NoData)>? items = null;
        SlicerNoData noData = SlicerNoData.Last;
        bool missing = true;
        bool hides = false;

        XmlSubtree.Children(reader, () =>
        {
            switch (reader.LocalName)
            {
                case "pivotTables":
                    XmlSubtree.Children(reader, () =>
                    {
                        if (pivotTable is null
                            && Index(reader, "pivotTable", "tabId", where) is int sheet
                            && Text(reader, "name") is { } named)
                        {
                            pivotTable = (sheet, named);
                        }

                        return false;
                    });
                    return true;

                case "data":
                    XmlSubtree.Children(reader, () =>
                    {
                        // The other child is olap, a data model's. Its items are names in a cube.
                        if (items is not null || !string.Equals(reader.LocalName, "tabular", StringComparison.Ordinal))
                        {
                            return false;
                        }

                        pivotCache = reader.GetAttribute("pivotCacheId");
                        noData = NoData(reader);
                        missing = Flag(reader, "tabular", "showMissing", where, fallback: true);
                        items = Items(reader, where);
                        return true;
                    });
                    return true;

                case "extLst":
                    XmlSubtree.Children(reader, () =>
                    {
                        XmlSubtree.Children(reader, () =>
                        {
                            if (string.Equals(reader.LocalName, "tableSlicerCache", StringComparison.Ordinal))
                            {
                                table ??= Table(reader, where);
                            }

                            hides |= string.Equals(
                                reader.LocalName, "slicerCacheHideItemsWithNoData", StringComparison.Ordinal);
                            return false;
                        });
                        return true;
                    });
                    return true;

                default:
                    return false;
            }
        });

        return new SlicerCache(
            name,
            field,
            hides && table is not null ? table with { NoData = SlicerNoData.Hidden } : table,
            pivotTable,
            pivotCache ?? string.Empty,
            items,
            hides ? SlicerNoData.Hidden : noData,
            missing);
    }

    private TableSlicerSource? Table(XmlReader reader, ReportLocation where) =>
        Index(reader, "tableSlicerCache", "tableId", where) is int table
        && Index(reader, "tableSlicerCache", "column", where) is int column
            ? new TableSlicerSource(
                table,
                column,
                string.Equals(reader.GetAttribute("sortOrder"), "descending", StringComparison.Ordinal),
                Flag(reader, "tableSlicerCache", "customListSort", where, fallback: true),
                NoData(reader))
            : null;

    private static SlicerNoData NoData(XmlReader reader) => reader.GetAttribute("crossFilter") switch
    {
        "none" => SlicerNoData.NotShown,
        "showItemsWithNoData" => SlicerNoData.InPlace,
        _ => SlicerNoData.Last,
    };

    /// <summary>The <c>items/i</c> of one <c>tabular</c>, in the order the slicer shows them.</summary>
    private List<(int Item, bool Selected, bool NoData)> Items(XmlReader reader, ReportLocation where)
    {
        List<(int Item, bool Selected, bool NoData)> items = [];
        XmlSubtree.Children(reader, () =>
        {
            XmlSubtree.Children(reader, () =>
            {
                if (string.Equals(reader.LocalName, "i", StringComparison.Ordinal))
                {
                    items.Add((
                        Index(reader, "i", "x", where) ?? -1,
                        Flag(reader, "i", "s", where, fallback: false),
                        Flag(reader, "i", "nd", where, fallback: false)));
                    _entries.Advance();
                }

                return false;
            });
            return true;
        });

        return items;
    }

    /// <summary>
    /// The items of one pivot table's slicer with their values, or <see langword="null"/> when the pivot cache does
    /// not hold every one of them, or holds one that is no value.
    /// </summary>
    private static PivotSlicerSource? Pivot(
        SlicerCache cache,
        Dictionary<(string PivotCache, string Field), PivotField> fields,
        Dictionary<(string PivotTable, int Field, NumberKey Item), string> captions)
    {
        if (cache.Items is not { } listed
            || !fields.TryGetValue(FieldKey(cache.PivotCache, cache.Field), out PivotField? field)
            || listed.Any(one => one.Item < 0 || one.Item >= field.Values.Count || field.Values[one.Item].Value is null))
        {
            return null;
        }

        // Measured: where the deleted items are left out, as many are missing at the end as the list has of them. Excel's
        // own files list them behind the others. A slicer without the items that have no data does not ask for them.
        int shown = cache.Missing || cache.NoData == SlicerNoData.Hidden
            ? listed.Count
            : listed.Count(one => !field.Values[one.Item].Deleted);
        string table = cache.PivotTable is { } pivot ? Key(pivot) : string.Empty;
        return new PivotSlicerSource(
            [.. listed.Take(shown).Select(one => new PivotSlicerItem(
                field.Values[one.Item].Value!,
                captions.GetValueOrDefault((table, field.Index, one.Item)),
                one.Selected,
                !one.NoData)
            {
                IsDate = field.Values[one.Item].IsDate,
            })],
            field.NumberFormatId,
            cache.NoData);
    }

    private static (string PivotCache, string Field) FieldKey(string pivotCache, string field) =>
        (pivotCache, field.ToUpperInvariant());

    /// <summary>The fields that a slicer shows, out of the definitions of the pivot caches.</summary>
    private Dictionary<(string PivotCache, string Field), PivotField> PivotFields(List<SlicerCache> slicers)
    {
        var found = new Dictionary<(string PivotCache, string Field), PivotField>();
        if (slicers.Count == 0)
        {
            return found;
        }

        // A slicer keeps the name its field had when it was made; one that differs in its case alone is the same to Excel.
        var wanted = slicers.Select(static cache => cache.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Each(PartRole.PivotCacheDefinition, "pivotCacheDefinition", (reader, where) =>
        {
            string? id = null;
            Dictionary<string, PivotField> fields = new(StringComparer.OrdinalIgnoreCase);
            XmlSubtree.Children(reader, () =>
            {
                switch (reader.LocalName)
                {
                    case "cacheFields":
                        int index = 0;
                        XmlSubtree.Children(reader, () =>
                        {
                            int at = index++;
                            if (Text(reader, "name") is not { } name || !wanted.Contains(name) || fields.ContainsKey(name))
                            {
                                return false;
                            }

                            fields.Add(name, Field(reader, at, where));
                            return true;
                        });
                        return true;

                    case "extLst":
                        // The id by which a slicer cache names this one stands at the end of the part.
                        XmlSubtree.Children(reader, () =>
                        {
                            XmlSubtree.Children(reader, () =>
                            {
                                id ??= reader.GetAttribute("pivotCacheId");
                                return false;
                            });
                            return true;
                        });
                        return true;

                    default:
                        return false;
                }
            });

            foreach ((string name, PivotField field) in fields)
            {
                _ = found.TryAdd(FieldKey(id ?? string.Empty, name), field);
            }
        });

        return found;
    }

    /// <summary>
    /// One <c>cacheField</c>: the values that the items of its pivot tables are numbers of. A field that is grouped,
    /// a date by its months for one, has the names of its groups in their place.
    /// </summary>
    private PivotField Field(XmlReader reader, int index, ReportLocation where)
    {
        int format = Index(reader, "cacheField", "numFmtId", where) ?? 0;
        List<PivotValue> values = [];
        List<PivotValue>? groups = null;
        XmlSubtree.Children(reader, () =>
        {
            switch (reader.LocalName)
            {
                case "sharedItems":
                    values = Values(reader);
                    return true;

                case "fieldGroup":
                    XmlSubtree.Children(reader, () =>
                    {
                        if (!string.Equals(reader.LocalName, "groupItems", StringComparison.Ordinal))
                        {
                            return false;
                        }

                        groups = Values(reader);
                        return true;
                    });
                    return true;

                default:
                    return false;
            }
        });

        return new PivotField(index, format, groups ?? values);
    }

    /// <summary>The children of a <c>sharedItems</c> or a <c>groupItems</c>, one value each.</summary>
    private List<PivotValue> Values(XmlReader reader)
    {
        List<PivotValue> values = [];
        XmlSubtree.Children(reader, () =>
        {
            values.Add(new PivotValue(
                Value(reader.LocalName, Text(reader, "v")),
                string.Equals(reader.LocalName, "d", StringComparison.Ordinal),
                reader.GetAttribute("u") is "1" or "true"));
            _entries.Advance();
            return false;
        });

        return values;

        CellValue? Value(string kind, string? text) => kind switch
        {
            "n" => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && double.IsFinite(number)
                    ? new CellValue.Number(number)
                    : null,
            "d" => text is not null && IsoDateText.PivotSerial(text, _workbook.DateSystem) is double day
                ? new CellValue.Number(day)
                : null,
            "b" => new CellValue.Boolean(text is "1" or "true"),
            "e" when Errors.Of(text ?? string.Empty) is CellError error => new CellValue.Error(error),
            "m" => CellValue.Blank.Instance,
            _ => new CellValue.Text(RichText.Plain(text ?? string.Empty)),
        };
    }

    /// <summary>
    /// The names that the pivot tables of the slicers give to their items: <c>pivotField/items/item/@n</c>, by the
    /// pivot table, the field and the item.
    /// </summary>
    private Dictionary<(string PivotTable, int Field, NumberKey Item), string> Captions(
        List<SlicerCache> slicers,
        Dictionary<(string PivotCache, string Field), PivotField> fields)
    {
        var captions = new Dictionary<(string PivotTable, int Field, NumberKey Item), string>();
        var wanted = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        var sheets = new Dictionary<string, int>(OpcPartName.Comparer);
        var byId = new Dictionary<NumberKey, Sheet>();
        foreach (Sheet sheet in _workbook.Sheets)
        {
            if (sheet.SheetId is int id)
            {
                _ = byId.TryAdd(id, sheet);
            }
        }

        foreach (SlicerCache cache in slicers)
        {
            if (cache.PivotTable is { } pivot
                && fields.TryGetValue(FieldKey(cache.PivotCache, cache.Field), out PivotField? field)
                && byId.TryGetValue(pivot.Sheet, out Sheet? sheet)
                && _sheetParts.TryGetValue(sheet.Index, out OpcPart? part))
            {
                sheets[part.Name] = pivot.Sheet;
                if (!wanted.TryGetValue(Key(pivot), out HashSet<int>? indices))
                {
                    wanted.Add(Key(pivot), indices = []);
                }

                _ = indices.Add(field.Index);
            }
        }

        if (wanted.Count == 0)
        {
            return captions;
        }

        foreach (GraphPart one in _graph.OfRole(PartRole.PivotTable))
        {
            if (one.Part is not { } part || !sheets.TryGetValue(one.Source, out int sheet))
            {
                continue;
            }

            Open(part, "pivotTableDefinition", (reader, where) =>
            {
                if (Text(reader, "name") is not { } name
                    || !wanted.TryGetValue(Key((sheet, name)), out HashSet<int>? indices))
                {
                    return;
                }

                XmlSubtree.Children(reader, () =>
                {
                    if (!string.Equals(reader.LocalName, "pivotFields", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    int index = 0;
                    XmlSubtree.Children(reader, () =>
                    {
                        int at = index++;
                        if (!indices.Contains(at))
                        {
                            return false;
                        }

                        XmlSubtree.Children(reader, () =>
                        {
                            XmlSubtree.Children(reader, () =>
                            {
                                if (Text(reader, "n") is { } caption && Index(reader, "item", "x", where) is int item)
                                {
                                    _ = captions.TryAdd((Key((sheet, name)), at, item), caption);
                                }

                                _entries.Advance();
                                return false;
                            });
                            return true;
                        });
                        return true;
                    });
                    return true;
                });
            });
        }

        return captions;
    }

    private Dictionary<string, Timeline> Timelines()
    {
        var caches = new Dictionary<string, (DateOnly First, DateOnly End, TimelineSelection? Selection)>(
            StringComparer.OrdinalIgnoreCase);
        Each(PartRole.TimelineCache, "timelineCacheDefinition", (reader, where) =>
        {
            string name = Text(reader, "name") ?? string.Empty;
            XmlSubtree.Children(reader, () =>
            {
                if (!string.Equals(reader.LocalName, "state", StringComparison.Ordinal))
                {
                    return false;
                }

                // A timeline whose filter was taken off keeps its bounds and says "unknown".
                bool filters = !string.Equals(reader.GetAttribute("filterType"), "unknown", StringComparison.Ordinal);
                (DateOnly First, DateOnly End)? bounds = null;
                (DateOnly First, DateOnly End)? selection = null;
                XmlSubtree.Children(reader, () =>
                {
                    switch (reader.LocalName)
                    {
                        case "bounds":
                            bounds = Days(reader);
                            break;

                        case "selection" when filters:
                            selection = Days(reader);
                            break;

                        default:
                            break;
                    }

                    return false;
                });

                if (bounds is { } axis && axis.First < axis.End)
                {
                    _ = caches.TryAdd(name, (
                        axis.First,
                        axis.End,
                        selection is { } days ? new TimelineSelection(days.First, days.End) : null));
                }

                return true;
            });
        });

        var timelines = new Dictionary<string, Timeline>(StringComparer.OrdinalIgnoreCase);
        Each(PartRole.Timeline, "timelines", (reader, where) => XmlSubtree.Children(reader, () =>
        {
            if (string.Equals(reader.LocalName, "timeline", StringComparison.Ordinal)
                && Text(reader, "name") is { } name
                && Text(reader, "cache") is { } named
                && caches.TryGetValue(named, out (DateOnly First, DateOnly End, TimelineSelection? Selection) cache))
            {
                _ = timelines.TryAdd(name, new Timeline(
                    name,
                    Text(reader, "caption") ?? string.Empty,
                    Level(reader, "level", where),
                    Level(reader, "selectionLevel", where),
                    Day(reader.GetAttribute("scrollPosition")),
                    Text(reader, "style"),
                    cache.First,
                    cache.End,
                    cache.Selection)
                {
                    ShowHeader = Flag(reader, "timeline", "showHeader", where, fallback: true),
                    ShowSelectionLabel = Flag(reader, "timeline", "showSelectionLabel", where, fallback: true),
                    ShowTimeLevel = Flag(reader, "timeline", "showTimeLevel", where, fallback: true),
                    ShowScrollBar = Flag(reader, "timeline", "showHorizontalScrollbar", where, fallback: true),
                });
                _entries.Advance();
            }

            return false;
        }));

        return timelines;

        TimelineLevel Level(XmlReader reader, string attribute, ReportLocation where) =>
            Index(reader, "timeline", attribute, where) is int level and <= (int)TimelineLevel.Days
                ? (TimelineLevel)level
                : TimelineLevel.Months;
    }

    private static (DateOnly First, DateOnly End)? Days(XmlReader reader) =>
        Day(reader.GetAttribute("startDate")) is { } first && Day(reader.GetAttribute("endDate")) is { } end && first <= end
            ? (first, end)
            : null;

    /// <summary>The day of an <c>xsd:dateTime</c>. The parts of a timeline hold no time of day but midnight.</summary>
    private static DateOnly? Day(string? text) =>
        text is { Length: >= 10 }
        && DateOnly.TryParseExact(
            text.AsSpan(0, 10), "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            ? day
            : null;

    /// <summary>A pivot table by the id of its sheet and its own name.</summary>
    private static string Key((int Sheet, string Name) pivotTable) =>
        string.Create(CultureInfo.InvariantCulture, $"{pivotTable.Sheet}!{pivotTable.Name.ToUpperInvariant()}");

    private static string? Text(XmlReader reader, string attribute) =>
        reader.GetAttribute(attribute) is { } text ? XStringEscapes.Decode(text) : null;

    private int? Index(XmlReader reader, string element, string attribute, ReportLocation where) =>
        XmlAttributes.ReadIndex(reader.GetAttribute(attribute), element + "/@" + attribute, _report, where);

    private bool Flag(XmlReader reader, string element, string attribute, ReportLocation where, bool fallback) =>
        XmlAttributes.ReadBoolean(reader.GetAttribute(attribute), element + "/@" + attribute, _report, where, fallback);

    /// <summary>Reads every part of a role once, whose root element is the one named.</summary>
    private void Each(PartRole role, string root, Action<XmlReader, ReportLocation> read)
    {
        var done = new HashSet<string>(OpcPartName.Comparer);
        foreach (GraphPart one in _graph.OfRole(role))
        {
            if (one.Part is { } part && done.Add(part.Name))
            {
                Open(part, root, read);
            }
        }
    }

    private void Open(OpcPart part, string root, Action<XmlReader, ReportLocation> read) =>
        _ = PartReader.Read(_package, _governor, _report, part, PartRequirement.Optional, reader =>
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (string.Equals(reader.LocalName, root, StringComparison.Ordinal))
                    {
                        read(reader, ReportLocation.ForObject(null, part.Name));
                    }

                    break;
                }
            }

            return part;
        });

    /// <summary>One slicer cache as its part states it.</summary>
    /// <param name="Name">Its name.</param>
    /// <param name="Field"><c>@sourceName</c>: the field of the pivot cache.</param>
    /// <param name="Table">What it filters when that is a table.</param>
    /// <param name="PivotTable">The first pivot table it filters: the id of the sheet and the name.</param>
    /// <param name="PivotCache"><c>tabular/@pivotCacheId</c>.</param>
    /// <param name="Items"><c>tabular/items</c>, or <see langword="null"/> when it lists none.</param>
    /// <param name="NoData">What it does with an item that has no data.</param>
    /// <param name="Missing">Whether it shows an item that is deleted from the source: <c>tabular/@showMissing</c>.</param>
    private sealed record SlicerCache(
        string Name,
        string Field,
        TableSlicerSource? Table,
        (int Sheet, string Name)? PivotTable,
        string PivotCache,
        List<(int Item, bool Selected, bool NoData)>? Items,
        SlicerNoData NoData,
        bool Missing);

    /// <summary>One field of a pivot cache.</summary>
    /// <param name="Index">Its place among the fields, which is also its place in the pivot table.</param>
    /// <param name="NumberFormatId"><c>@numFmtId</c>.</param>
    /// <param name="Values">The values of its items.</param>
    private sealed record PivotField(int Index, int NumberFormatId, IReadOnlyList<PivotValue> Values);

    /// <summary>One value of a field.</summary>
    /// <param name="Value">The value, or <see langword="null"/> when what the file states is none.</param>
    /// <param name="IsDate">Whether it is written as a date.</param>
    /// <param name="Deleted">Whether the source no longer has it: <c>@u</c>.</param>
    private readonly record struct PivotValue(CellValue? Value, bool IsDate, bool Deleted);
}
