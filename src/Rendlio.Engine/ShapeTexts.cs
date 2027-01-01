using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The texts of the shapes that are linked to a cell (<c>xdr:sp/@textlink</c>), in a workbook whose formulas were
/// calculated (FS-19 §7.3): the number tiles of a report.
/// </summary>
/// <remarks>
/// The drawing holds a copy of what the cell showed when the file was saved. Excel 16.0.20625 (2026-12-31) prints what
/// the cell shows now, in its number format, where the text of the shape begins with a field of type <c>TxLink</c>, and
/// that field alone: what follows it stays, and so does a body that begins with anything else, or a link that leads to no
/// cell. A link is a cell, a range, whose first cell counts, or a name or a formula for one of them.
/// </remarks>
internal sealed class ShapeTexts
{
    /// <summary>What Excel writes for a cell that shows nothing, and for a day that is none.</summary>
    private const string Nothing = " ";

    private readonly NamedCells _names;
    private readonly WorkbookCells _cells;
    private readonly CellTexts _texts;
    private readonly ResourceGovernor _governor;
    private readonly ReportBuilder _report;

    /// <summary>What the cells show that were asked for: many shapes may be linked to one long text.</summary>
    private readonly Dictionary<Cell, string> _shown = new(ReferenceEqualityComparer.Instance);

    private ShapeTexts(WorkbookCells cells, NamedCells names, CellTexts texts, ResourceGovernor governor, ReportBuilder report)
    {
        _names = names;
        _cells = cells;
        _texts = texts;
        _governor = governor;
        _report = report;
    }

    /// <summary>The workbook with the texts of its linked shapes taken from the cells.</summary>
    /// <param name="workbook">The calculated workbook.</param>
    /// <param name="cells">Its cells.</param>
    /// <param name="names">Where its names lead.</param>
    /// <param name="texts">What the cells show.</param>
    /// <param name="governor">The run's governor, asked before each linked shape.</param>
    /// <param name="report">The run's report, which names each shape that keeps a copy because its cell is not found.</param>
    /// <returns>The same workbook where no shape is linked.</returns>
    internal static WorkbookModel FromCells(
        WorkbookModel workbook,
        WorkbookCells cells,
        NamedCells names,
        CellTexts texts,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        var shapes = new ShapeTexts(cells, names, texts, governor, report);
        return workbook with
        {
            Sheets =
            [
                .. workbook.Sheets.Select(sheet => sheet with
                {
                    Drawings = [.. sheet.Drawings.Select(frame => frame with { Content = shapes.Of(frame.Content, CopyPlace.Of(sheet, frame)) })],
                }),
            ],
        };
    }

    private DrawingContent? Of(DrawingContent? content, CopyPlace place) => content switch
    {
        ShapeContent
        {
            TextLink: { } link,
            Text: { Paragraphs: [{ Runs: [TextRun.Field { FieldType: "TxLink" } field, ..] } first, ..] } body,
        } shape when TextAt(link, place) is { } shown => shape with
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
            Members = [.. group.Members.Select(member => member with { Content = Of(member.Content, place.Inside(member)) })],
        },
        _ => content,
    };

    /// <summary>What the cell shows that a link leads to, or <see langword="null"/> for one that leads to none.</summary>
    private string? TextAt(string link, CopyPlace place)
    {
        _governor.Checkpoint(PipelineStage.Recalc);
        if (AreaOf(link, place) is not { } area || _cells.On(area.Sheet) is not { } sheet)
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

    private NameArea? AreaOf(string link, CopyPlace place)
    {
        string text = link.Trim();
        text = text.StartsWith('=') ? text[1..] : text;

        NameTarget target = _names.FollowLink(text, place.Sheet);
        if (target.Kind == NameTargetKind.NotTold)
        {
            place.ReportKept(_report);
        }

        return target is { Kind: NameTargetKind.Cells, Areas: [var area] } ? area : null;
    }
}
