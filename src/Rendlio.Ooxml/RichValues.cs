using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The rich values of a workbook (FS-01 §4.3): what a cell really holds when its own <c>v</c> is only
/// there for programs that do not know better. A <c>#SPILL!</c> is saved as <c>#VALUE!</c>, with
/// <c>c/@vm</c> pointing at the kind of the error.
/// </summary>
/// <remarks>
/// The way from a cell to its kind has four steps, and each number is a place in a list: <c>@vm</c>, from 1,
/// names a block of <c>valueMetadata</c>; its <c>rc/@v</c> a block of the <c>futureMetadata</c> called
/// <c>XLRICHVALUE</c>; <c>rvb/@i</c> there an <c>rv</c> of the rich-value part; and <c>rv/@s</c> the structure
/// that says which of its <c>v</c> is the <c>errorType</c>, and which the <c>subType</c>. A number that points at
/// nothing leaves the cell with the value it was saved with.
/// </remarks>
internal sealed class RichValues
{
    private const string MetadataTypeElement = "metadataType";
    private const string FutureMetadataElement = "futureMetadata";
    private const string ValueMetadataElement = "valueMetadata";
    private const string CellMetadataElement = "cellMetadata";
    private const string BlockElement = "bk";
    private const string RecordElement = "rc";
    private const string RichValueBlockElement = "rvb";
    private const string RichValueElement = "rv";
    private const string StructureElement = "s";
    private const string KeyElement = "k";
    private const string ValueElement = "v";

    private const string RichValueType = "XLRICHVALUE";
    private const string ErrorStructure = "_error";
    private const string ErrorTypeKey = "errorType";
    private const string SubTypeKey = "subType";

    // What stands in place of an index or an error's number.
    private const int Nothing = -1;
    private const int NoError = -2;

    private readonly List<ErrorKeys> _cells;

    private RichValues(List<ErrorKeys> cells)
    {
        _cells = cells;
    }

    /// <summary>A workbook without rich values.</summary>
    internal static RichValues None { get; } = new([]);

    /// <summary>Reads the rich values a workbook's cells point at.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The values, or <see cref="None"/> when the workbook lacks one of the three parts.</returns>
    internal static RichValues Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        if (graph.Workbook?.Part is not OpcPart workbook
            || PartOf(PartRole.Metadata) is not OpcPart metadata
            || PartOf(PartRole.RichValues) is not OpcPart values
            || PartOf(PartRole.RichValueStructures) is not OpcPart structures)
        {
            return None;
        }

        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        List<int>? cells = Parse(metadata, reader => ReadMetadata(reader, checkpoints));
        if (cells is not { Count: > 0 })
        {
            return None;
        }

        List<ErrorKeys>? places = Parse(structures, reader => ReadStructures(reader, checkpoints));
        List<ErrorKeys>? kinds = places is null ? null : Parse(values, reader => ReadValues(reader, places, checkpoints));
        return kinds is null ? None : new RichValues(cells.ConvertAll(value => At(kinds, value, ErrorKeys.None)));

        OpcPart? PartOf(PartRole role) => graph.OfRole(role)
            .FirstOrDefault(part => string.Equals(part.Source, workbook.Name, StringComparison.Ordinal))
            ?.Part;

        List<T>? Parse<T>(OpcPart part, Func<XmlReader, List<T>> parse) =>
            PartReader.Read(package, governor, report, part, PartRequirement.Optional, parse);
    }

    /// <summary>What the rich value of a cell says.</summary>
    /// <param name="block">The cell's <c>@vm</c>, or null.</param>
    /// <param name="error">The error Excel shows, or null when the value is none.</param>
    /// <returns>Whether the cell has a rich value.</returns>
    internal bool TryGet(string? block, out CellValue.Error? error)
    {
        error = null;
        ErrorKeys kind = block is null ? ErrorKeys.None : At(_cells, Index(block) - 1, ErrorKeys.None);
        if (kind.Type == Nothing)
        {
            return false;
        }

        error = kind.Type == NoError ? null : ErrorOf(kind);
        return true;
    }

    /// <summary>The error the two numbers stand for, as measured in Excel 16.0 (FS-01 §4.3).</summary>
    private static CellValue.Error ErrorOf(ErrorKeys kind) => kind.Type switch
    {
        3 => new(CellError.Ref),
        4 => new(CellError.Name),
        6 => new(CellError.NA),
        8 => new(CellError.Spill),
        9 => new(CellError.Connect),
        10 => new(CellError.Blocked),
        18 when kind.SubType is >= 1 and <= 5 => new(CellError.Python),
        11 or 17 or 18 => new(CellError.Unknown, "#UNKNOWN!"),
        12 => new(CellError.Field),
        13 or 14 => new(CellError.Calc),
        15 => new(CellError.Unknown, "#BUSY!"),
        19 => new(CellError.Unknown, "#TIMEOUT!"),
        _ => new(CellError.Value),
    };

    /// <summary>For each block of <c>valueMetadata</c> the rich value it names.</summary>
    private static List<int> ReadMetadata(XmlReader reader, CheckpointCounter checkpoints)
    {
        int types = 0;
        int richType = 0;
        var values = new List<int>();
        var cells = new List<int>();
        List<int>? blocks = null;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case MetadataTypeElement:
                    types++;
                    richType = NamesRichValues(reader) ? types : richType;
                    break;

                case FutureMetadataElement:
                    blocks = NamesRichValues(reader) ? values : null;
                    break;

                case CellMetadataElement:
                    blocks = null;
                    break;

                case ValueMetadataElement:
                    blocks = cells;
                    break;

                case BlockElement when blocks is not null:
                    blocks.Add(Nothing);
                    checkpoints.Advance();
                    break;

                case RichValueBlockElement when blocks == values && values.Count > 0:
                    values[^1] = Index(reader.GetAttribute("i"));
                    break;

                case RecordElement when blocks == cells && cells.Count > 0 && Index(reader.GetAttribute("t")) == richType:
                    cells[^1] = Index(reader.GetAttribute("v"));
                    break;

                default:
                    break;
            }
        }

        for (int index = 0; index < cells.Count; index++)
        {
            cells[index] = At(values, cells[index], Nothing);
        }

        return cells;
    }

    /// <summary>For each structure the places of its <c>errorType</c> and <c>subType</c> among the values.</summary>
    private static List<ErrorKeys> ReadStructures(XmlReader reader, CheckpointCounter checkpoints)
    {
        var places = new List<ErrorKeys>();
        bool error = false;
        int key = 0;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (string.Equals(reader.LocalName, StructureElement, StringComparison.Ordinal))
            {
                error = string.Equals(reader.GetAttribute("t"), ErrorStructure, StringComparison.Ordinal);
                key = 0;
                places.Add(ErrorKeys.None with { Type = error ? Nothing : NoError });
                checkpoints.Advance();
            }
            else if (error && string.Equals(reader.LocalName, KeyElement, StringComparison.Ordinal))
            {
                places[^1] = reader.GetAttribute("n") switch
                {
                    ErrorTypeKey => places[^1] with { Type = key },
                    SubTypeKey => places[^1] with { SubType = key },
                    _ => places[^1],
                };
                key++;
            }
        }

        return places;
    }

    /// <summary>For each rich value the numbers of its error, or <see cref="NoError"/>.</summary>
    private static List<ErrorKeys> ReadValues(XmlReader reader, List<ErrorKeys> places, CheckpointCounter checkpoints)
    {
        var kinds = new List<ErrorKeys>();
        ErrorKeys place = ErrorKeys.None;
        int value = 0;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (string.Equals(reader.LocalName, RichValueElement, StringComparison.Ordinal))
            {
                place = At(places, Index(reader.GetAttribute("s")), ErrorKeys.None);
                value = 0;
                kinds.Add(place.Type == NoError ? place : ErrorKeys.None);
                checkpoints.Advance();
            }
            else if (kinds.Count > 0 && string.Equals(reader.LocalName, ValueElement, StringComparison.Ordinal))
            {
                if (value == place.Type)
                {
                    // What is no number is a number that says nothing.
                    kinds[^1] = kinds[^1] with { Type = Math.Max(Index(XmlText.ReadTrimmed(reader)), 0) };
                }
                else if (value == place.SubType)
                {
                    kinds[^1] = kinds[^1] with { SubType = Index(XmlText.ReadTrimmed(reader)) };
                }

                value++;
            }
        }

        return kinds;
    }

    private static bool NamesRichValues(XmlReader reader) =>
        string.Equals(reader.GetAttribute("name"), RichValueType, StringComparison.Ordinal);

    private static T At<T>(List<T> list, int index, T missing) =>
        index >= 0 && index < list.Count ? list[index] : missing;

    private static int Index(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int index) ? index : Nothing;

    /// <summary>The two numbers that say which error a rich value is, or the places where a structure keeps them.</summary>
    private readonly record struct ErrorKeys(int Type, int SubType)
    {
        internal static ErrorKeys None { get; } = new(Nothing, Nothing);
    }
}
