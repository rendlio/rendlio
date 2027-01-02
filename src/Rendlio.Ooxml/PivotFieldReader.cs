using System.Globalization;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>A field of a pivot table as a pivot chart names it (FS-05 §4.10).</summary>
/// <param name="Name">What the pivot table calls it, or the source of its data where it has no name of its own.</param>
/// <param name="Filtered">Whether some of its items are left out.</param>
/// <param name="IsValues">Whether it is a value field, or the place of several of them on the rows or the columns.</param>
public readonly record struct PivotFieldName(string Name, bool Filtered, bool IsValues = false);

/// <summary>The fields of a pivot table by where they stand, each list from the outermost to the innermost.</summary>
/// <param name="Pages">The fields above the table that filter it.</param>
/// <param name="Rows">Those on its rows; the place of several value fields counts as one.</param>
/// <param name="Columns">Those on its columns, likewise.</param>
/// <param name="Values">The value fields.</param>
public sealed record PivotFieldNames(
    IReadOnlyList<PivotFieldName> Pages,
    IReadOnlyList<PivotFieldName> Rows,
    IReadOnlyList<PivotFieldName> Columns,
    IReadOnlyList<PivotFieldName> Values);

/// <summary>
/// Reads what the fields of a pivot table are called: its own part has the names a person gave them, that of its cache
/// all the others. No cell shows them in this form, only the buttons of a pivot chart do, so nothing else reads them.
/// </summary>
/// <param name="package">The container.</param>
/// <param name="graph">The part graph.</param>
/// <param name="governor">The run's governor.</param>
/// <param name="report">The run accumulator: a part that cannot be read is reported there.</param>
public sealed class PivotFieldReader(GuardedPackage package, OpcPartGraph graph, ResourceGovernor governor, ReportBuilder report)
{
    /// <summary>The length Excel holds the name of a field to, in characters.</summary>
    internal const int MaxNameLength = 255;

    /// <summary><c>field/@x</c> for the place of several value fields.</summary>
    private const int ValuesPlace = -2;

    /// <summary>What Excel calls that place, whatever <c>@dataCaption</c> says.</summary>
    private const string ValuesName = "Values";

    private readonly Dictionary<string, PivotFieldNames?> _tables = new(OpcPartName.Comparer);
    private readonly Dictionary<string, IReadOnlyList<CacheField>> _caches = new(OpcPartName.Comparer);

    /// <summary>Reads the fields of one pivot table; asked again for the same one, it has them already.</summary>
    /// <param name="pivotPart">The name of the pivot table's part.</param>
    /// <returns>Its fields, or <see langword="null"/> when they cannot all be named: a part is missing or cannot be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pivotPart"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public PivotFieldNames? Read(string pivotPart)
    {
        ArgumentNullException.ThrowIfNull(pivotPart);
        if (_tables.TryGetValue(pivotPart, out PivotFieldNames? known))
        {
            return known;
        }

        PivotFieldNames? names = null;
        if (package.TryGetPart(pivotPart, out OpcPart? part)
            && PartReader.Read(package, governor, report, part, PartRequirement.Optional, static reader => ReadTable(reader)) is { } fields)
        {
            names = fields.Names(Cache(pivotPart));
        }

        _tables[pivotPart] = names;
        return names;
    }

    private IReadOnlyList<CacheField> Cache(string pivotPart)
    {
        if (graph.OfRole(PartRole.PivotCacheDefinition)
                .FirstOrDefault(one => OpcPartName.Comparer.Equals(one.Source, pivotPart))?.Part is not { } part)
        {
            return [];
        }

        if (!_caches.TryGetValue(part.Name, out IReadOnlyList<CacheField>? fields))
        {
            try
            {
                fields = PartReader.Read(package, governor, report, part, PartRequirement.Optional, static reader => ReadCache(reader)) ?? [];
            }
            catch (ResourceLimitException limit) when (limit.Kind is LimitKind.StringLength)
            {
                // Why: a cache repeats the longest texts of its source, with their line ends as escapes, and so past the
                // length of a cell's text. The run does not end for the names of a few buttons.
                fields = [];
            }

            _caches[part.Name] = fields;
        }

        return fields;
    }

    /// <summary>The pivot table's side: which field stands where, what it is called and whether it is filtered.</summary>
    private static TableFields ReadTable(XmlReader reader)
    {
        var fields = new TableFields();
        if (!XmlChildren.MoveToRoot(reader, "pivotTableDefinition"))
        {
            return fields;
        }

        XmlChildren.Each(reader, child =>
        {
            switch (child)
            {
                case "pivotFields":
                    Each(reader, "pivotField", () =>
                    {
                        string? name = Name(reader);
                        bool hides = false;
                        Each(reader, "items", () => Each(reader, "item", () => hides |= reader.GetAttribute("h") is "1" or "true"));
                        fields.Own.Add((name, hides));
                    });

                    break;

                case "rowFields":
                    Each(reader, "field", () => TableFields.Take(fields.Rows, reader.GetAttribute("x")));
                    break;

                case "colFields":
                    Each(reader, "field", () => TableFields.Take(fields.Columns, reader.GetAttribute("x")));
                    break;

                case "pageFields":
                    Each(reader, "pageField", () =>
                    {
                        string? index = reader.GetAttribute("fld");
                        TableFields.Take(fields.Pages, index);
                        if (reader.GetAttribute("item") is not null)
                        {
                            fields.Filtered.Add(Index(index));
                        }
                    });

                    break;

                case "dataFields":
                    Each(reader, "dataField", () =>
                    {
                        if (fields.Values.Count < PivotTableReader.MaxAxisFields)
                        {
                            fields.Values.Add((Name(reader), Index(reader.GetAttribute("fld"))));
                        }
                    });

                    break;

                case "filters":
                    Each(reader, "filter", () => fields.Filtered.Add(Index(reader.GetAttribute("fld"))));
                    break;

                default:
                    break;
            }
        });

        return fields;
    }

    /// <summary>The cache's side: what its fields are called, and which one a group of dates or of numbers was made from.</summary>
    private static List<CacheField> ReadCache(XmlReader reader)
    {
        var fields = new List<CacheField>();
        if (XmlChildren.MoveToRoot(reader, "pivotCacheDefinition"))
        {
            Each(reader, "cacheFields", () => Each(reader, "cacheField", () =>
            {
                // Why: in the cache of a data model the name is the field's place there, [Trips].[Town].[Town], and the
                // caption is what people see. Excel takes the caption in every cache, and an empty one too.
                string? name = reader.GetAttribute("caption") is { } caption ? Readable(caption) : Name(reader);
                int grouped = -1;
                Each(reader, "fieldGroup", () => grouped = Index(reader.GetAttribute("base")));
                fields.Add(new CacheField(name, grouped));
            }));
        }

        return fields;
    }

    /// <summary>Walks the children of one name under the element the reader is on.</summary>
    private static void Each(XmlReader reader, string name, Action visit) =>
        XmlChildren.Each(reader, child =>
        {
            if (string.Equals(child, name, StringComparison.Ordinal))
            {
                visit();
            }
        });

    private static string? Name(XmlReader reader) =>
        reader.GetAttribute("name") is { Length: > 0 } stated ? Readable(stated) : null;

    /// <summary>A name as people read it: its escapes are signs again, and it is no longer than Excel lets one be.</summary>
    private static string Readable(string stated)
    {
        string name = XStringEscapes.Decode(stated);
        return name.Length > MaxNameLength ? name[..MaxNameLength] : name;
    }

    private static int Index(string? value) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int index) ? index : -1;

    /// <summary>One field of a pivot cache.</summary>
    /// <param name="Name">Its caption or, without one, what the source of the data calls it.</param>
    /// <param name="Groups">The field it groups, or -1.</param>
    private readonly record struct CacheField(string? Name, int Groups);

    /// <summary>What a pivot table's part says of its fields.</summary>
    private sealed class TableFields
    {
        internal List<(string? Name, bool Hides)> Own { get; } = [];

        internal List<int> Pages { get; } = [];

        internal List<int> Rows { get; } = [];

        internal List<int> Columns { get; } = [];

        internal List<(string? Name, int Field)> Values { get; } = [];

        internal HashSet<NumberKey> Filtered { get; } = [];

        internal static void Take(List<int> fields, string? index)
        {
            if (Index(index) is (>= 0 or ValuesPlace) and int field && fields.Count < PivotTableReader.MaxAxisFields)
            {
                fields.Add(field);
            }
        }

        internal PivotFieldNames? Names(IReadOnlyList<CacheField> cache)
        {
            bool nameless = false;
            var names = new PivotFieldNames(
                Of(Pages),
                Of(Rows),
                Of(Columns),
                [.. Values.Select(one => new PivotFieldName(one.Name ?? NameOf(one.Field), Filtered: false, IsValues: true))]);
            return nameless ? null : names;

            PivotFieldName[] Of(List<int> fields) => [.. fields.Select(field => field == ValuesPlace
                ? new PivotFieldName(ValuesName, Filtered: false, IsValues: true)
                : new PivotFieldName(NameOf(field), IsFiltered(field)))];

            string NameOf(int field)
            {
                string? name = (field >= 0 && field < Own.Count ? Own[field].Name : null)
                    ?? (field >= 0 && field < cache.Count ? cache[field].Name : null);
                nameless |= name is null;
                return name ?? string.Empty;
            }

            bool IsFiltered(int field) =>
                Filtered.Contains(field)
                || (field >= 0 && field < Own.Count && Own[field].Hides)
                || (field >= 0 && field < cache.Count && cache[field].Groups >= 0 && Filtered.Contains(cache[field].Groups));
        }
    }
}
