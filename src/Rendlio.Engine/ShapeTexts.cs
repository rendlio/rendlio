using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Engine;

/// <summary>
/// The texts of the shapes that are linked to a cell (<c>xdr:sp/@textlink</c>), in a workbook whose formulas were
/// calculated (FS-19 §7.3): the number tiles of a report.
/// </summary>
/// <remarks>
/// The drawing holds a copy of what the cell showed when the file was saved. Excel 16.0.20625 (2026-12-31) prints what
/// the cell shows now, in its number format, where the text of the shape begins with a field of type <c>TxLink</c>, and
/// that field alone: what follows it stays, and so does a body that begins with anything else, or a link that leads to no
/// cell. A link is a cell, a range, whose first cell counts, or a name for one of them.
/// </remarks>
internal sealed class ShapeTexts
{
    /// <summary>What Excel writes for a cell that shows nothing, and for a day that is none.</summary>
    private const string Nothing = " ";

    private readonly ILookup<string, DefinedName> _names;
    private readonly WorkbookCells _cells;
    private readonly CellTexts _texts;
    private readonly ResourceGovernor _governor;

    /// <summary>What the cells show that were asked for: many shapes may be linked to one long text.</summary>
    private readonly Dictionary<Cell, string> _shown = new(ReferenceEqualityComparer.Instance);

    private ShapeTexts(WorkbookModel workbook, WorkbookCells cells, CellTexts texts, ResourceGovernor governor)
    {
        _names = workbook.DefinedNames.ToLookup(static name => name.Name, StringComparer.OrdinalIgnoreCase);
        _cells = cells;
        _texts = texts;
        _governor = governor;
    }

    /// <summary>The workbook with the texts of its linked shapes taken from the cells.</summary>
    /// <param name="workbook">The calculated workbook.</param>
    /// <param name="cells">Its cells.</param>
    /// <param name="texts">What they show.</param>
    /// <param name="governor">The run's governor, asked before each linked shape.</param>
    /// <returns>The same workbook where no shape is linked.</returns>
    internal static WorkbookModel FromCells(
        WorkbookModel workbook, WorkbookCells cells, CellTexts texts, ResourceGovernor governor)
    {
        var shapes = new ShapeTexts(workbook, cells, texts, governor);
        return workbook with
        {
            Sheets =
            [
                .. workbook.Sheets.Select(sheet => sheet with
                {
                    Drawings = [.. sheet.Drawings.Select(frame => frame with { Content = shapes.Of(frame.Content, sheet) })],
                }),
            ],
        };
    }

    private DrawingContent? Of(DrawingContent? content, Sheet sheet) => content switch
    {
        ShapeContent
        {
            TextLink: { } link,
            Text: { Paragraphs: [{ Runs: [TextRun.Field { FieldType: "TxLink" } field, ..] } first, ..] } body,
        } shape when TextAt(link, sheet) is { } shown => shape with
        {
            Text = body with
            {
                Paragraphs =
                [
                    first with { Runs = [field with { Characters = shown }, .. first.Runs.Skip(1)] },
                    .. body.Paragraphs.Skip(1),
                ],
            },
        },
        GroupContent group => group with
        {
            Members = [.. group.Members.Select(member => member with { Content = Of(member.Content, sheet) })],
        },
        _ => content,
    };

    /// <summary>What the cell shows that a link leads to, or <see langword="null"/> for one that leads to none.</summary>
    private string? TextAt(string link, Sheet own)
    {
        _governor.Checkpoint(PipelineStage.Recalc);
        if (AreaOf(link, own) is not { } area || _cells.On(area.Sheet) is not { } sheet)
        {
            return null;
        }

        if (sheet.At(area.Range.From) is not { } cell)
        {
            return Nothing;
        }

        if (!_shown.TryGetValue(cell, out string? shown))
        {
            shown = _texts.Of(cell, noDay: Nothing) is { Length: > 0 } text ? text : Nothing;
            _shown[cell] = shown;
        }

        return shown;
    }

    private NameArea? AreaOf(string link, Sheet own)
    {
        string text = link.Trim();
        text = text.StartsWith('=') ? text[1..] : text;

        // A place without a sheet, and a name without one, is on the shape's own.
        int mark = text.LastIndexOf('!');
        string sheet = mark < 0 ? $"'{own.Name.Replace("'", "''", StringComparison.Ordinal)}'" : text[..mark];
        string place = text[(mark + 1)..];
        IReadOnlyList<NameArea> areas = DefinedNameGrammar.TryParse($"{sheet}!{place}", out IReadOnlyList<NameArea>? parsed)
            ? parsed
            : Named(sheet, place, own)?.Areas ?? [];
        return areas is [var area] ? area : null;
    }

    /// <summary>
    /// The name of a sheet goes before the one of the whole workbook, but for <c>[0]!Name</c>, which is how Excel
    /// writes the latter. That finds a name of the shape's own sheet too, where there is no other.
    /// </summary>
    private DefinedName? Named(string sheet, string name, Sheet own)
    {
        string spelled = sheet.Trim('\'').Replace("''", "'", StringComparison.Ordinal);
        bool isOfWorkbook = spelled == "[0]";
        int? index = isOfWorkbook ? own.Index : _cells.On(spelled)?.Sheet.Index;
        DefinedName? local = _names[name].FirstOrDefault(one => one.LocalSheetId is { } at && at == index);
        DefinedName? global = _names[name].FirstOrDefault(static one => one.LocalSheetId is null);
        return isOfWorkbook ? global ?? local : local ?? global;
    }
}
