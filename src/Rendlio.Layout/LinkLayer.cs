using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §15: the links of a workbook's cells as areas of its pages that can be clicked. One instance per
/// conversion, made once the sheets are cut into pages, because a jump leads to one of those.
/// </summary>
/// <remarks>Pure over the workbook and its pages; nothing here is drawn, and no address is ever opened.</remarks>
public sealed class LinkLayer
{
    /// <summary>
    /// The most areas one document has, and the most links of a sheet that are looked at. Excel allows a
    /// sheet 65,530 links; without an end, a small file of overlapping links over ten thousand pages would
    /// ask for more areas than any memory holds.
    /// </summary>
    internal const int MaxAreas = 100_000;

    private readonly IReadOnlyList<SheetPages> _printed;
    private readonly LinkTargets _targets;
    private readonly ReportBuilder _report;
    private readonly Dictionary<(int Sheet, CellRef Cell), IrDestination?> _places = [];
    private int _areas;

    /// <summary>Binds the layer to one workbook and the pages it was cut into.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="printed">Every sheet the run considers, in the order its pages come in.</param>
    /// <param name="report">The run's accumulator.</param>
    internal LinkLayer(WorkbookModel workbook, IReadOnlyList<SheetPages> printed, ReportBuilder report)
    {
        _printed = printed;
        _targets = new LinkTargets(workbook.Sheets, workbook.DefinedNames);
        _report = report;
    }

    /// <summary>
    /// What a run that prints nothing says about the links of one sheet (FS-09 §5): the same as a
    /// conversion, except that it cannot know which pages there will be.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="workbook">The workbook it belongs to.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Classify(Sheet sheet, WorkbookModel workbook, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(report);

        RecordDrawings(sheet, report);
        if (sheet.Hyperlinks.Count + sheet.LinkFormulas.Count > 0)
        {
            var targets = new LinkTargets(workbook.Sheets, workbook.DefinedNames);
            foreach ((CellRange range, LinkTarget target) in Links(sheet, targets))
            {
                Record(sheet, range, target.Verdict, report);
            }

            if (Overfull(sheet))
            {
                RecordFull(sheet, report);
            }
        }
    }

    /// <summary>The links of one sheet, each one reported.</summary>
    /// <param name="sheet">The sheet with its pages.</param>
    /// <returns>The links that can be clicked, or <see langword="null"/> for a sheet without any.</returns>
    internal SheetLinks? For(Sheet sheet)
    {
        RecordDrawings(sheet, _report);
        if (sheet.Hyperlinks.Count + sheet.LinkFormulas.Count == 0)
        {
            return null;
        }

        List<(CellRange Range, IrLink? Link)> all = [];
        foreach ((CellRange range, LinkTarget target) in Links(sheet, _targets))
        {
            IrLink? link = target switch
            {
                { Verdict: LinkVerdict.Address } => new IrLink(default, target.Uri),
                { Verdict: LinkVerdict.Place, Sheet: { } to } when Printed(to, target.Cell) is { } place =>
                    new IrLink(default, Target: place),
                _ => null,
            };
            Record(
                sheet,
                range,
                link is null && target.Verdict == LinkVerdict.Place ? LinkVerdict.Nowhere : target.Verdict,
                _report);

            all.Add((range, link));
        }

        if (Overfull(sheet))
        {
            RecordFull(sheet, _report);
        }

        // Of several links of the same cells the last one counts, which is also Excel's answer, and also
        // when it leads nowhere. So the walk is from the end, and only the first one it meets is kept.
        var merges = new MergeIndex(sheet.Merges);
        HashSet<CellRange> met = [];
        List<(CellRange Cells, IrLink Link)> links = [];
        for (int at = all.Count - 1; at >= 0; at--)
        {
            if (met.Add(all[at].Range) && all[at].Link is { } link)
            {
                links.Add((Whole(all[at].Range, merges), link));
            }
        }

        links.Reverse();
        return links.Count > 0 ? new SheetLinks(this, sheet, links) : null;
    }

    /// <summary>Takes one more area, unless the document has all it can carry.</summary>
    /// <returns>Whether there was room.</returns>
    internal bool Take()
    {
        if (_areas == MaxAreas)
        {
            return false;
        }

        _areas++;
        return true;
    }

    /// <summary>Records that links of a sheet found no room any more.</summary>
    /// <param name="sheet">The sheet.</param>
    internal void Full(Sheet sheet) => RecordFull(sheet, _report);

    /// <summary>
    /// One entry for every picture and shape that is a link and prints: the PDF has none of these yet
    /// (§15.3).
    /// </summary>
    private static void RecordDrawings(Sheet sheet, ReportBuilder report)
    {
        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (frame is { Hidden: false, PrintsWithSheet: true })
            {
                Record(frame, frame.Linked);
                Members(frame, frame.Content as GroupContent);
            }
        }

        void Members(DrawingFrame frame, GroupContent? group)
        {
            foreach (GroupMember member in group?.Members ?? [])
            {
                if (!member.Hidden)
                {
                    Record(frame with { Name = member.Name ?? frame.Name }, member.Linked);
                    Members(frame, member.Content as GroupContent);
                }
            }
        }

        void Record(DrawingFrame frame, bool linked)
        {
            if (linked)
            {
                report.Add(
                    Features.F_LAY_DrawingLinks,
                    FeatureStatus.Approximated,
                    DrawingFrames.Locate(sheet, frame),
                    HyperlinkDetails.OnADrawing);
            }
        }
    }

    private static bool Overfull(Sheet sheet) =>
        sheet.LinkFormulas.Count > MaxAreas || sheet.Hyperlinks.Count > MaxAreas;

    private static void RecordFull(Sheet sheet, ReportBuilder report) => report.Add(
        Features.F_PARSE_Hyperlinks,
        FeatureStatus.Approximated,
        ReportLocation.ForSheet(sheet.Name),
        HyperlinkDetails.AddressNotWorkedOut);

    /// <summary>
    /// Every link of a sheet with the cells it covers: first the formulas, then the hyperlinks, because a
    /// hyperlink of a cell goes before the formula in it (§15.1).
    /// </summary>
    private static IEnumerable<(CellRange Range, LinkTarget Target)> Links(Sheet sheet, LinkTargets targets)
    {
        foreach (LinkFormula formula in sheet.LinkFormulas.Take(MaxAreas))
        {
            // IF(A1="","",HYPERLINK(…)) is a link in the rows that have something, and nothing to report in
            // the others.
            LinkTarget target = targets.Of(sheet, formula);
            if (target.Verdict != LinkVerdict.NoLink && !ShowsNothing(sheet, formula.Cell))
            {
                yield return (new CellRange(formula.Cell, formula.Cell), target);
            }
        }

        foreach (Hyperlink link in sheet.Hyperlinks.Take(MaxAreas))
        {
            yield return (link.Range, targets.Of(sheet, link));
        }
    }

    private static bool ShowsNothing(Sheet sheet, CellRef at) =>
        PageContent.RowAt(sheet.Rows, at.Row1) is { } row
        && CenterContinuousRuns.CellAt(row, at.Col1)?.Value is CellValue.Text text
        && text.Value.Runs.All(static run => run.Text.Length == 0);

    private static void Record(Sheet sheet, CellRange range, LinkVerdict verdict, ReportBuilder report)
    {
        var location = ReportLocation.ForCell(
            sheet.Name,
            range.From == range.To ? range.From.ToA1() : MergeLayout.Reference(range));
        switch (verdict)
        {
            case LinkVerdict.NotAllowed:
                report.Add(
                    Features.F_SEC_HyperlinkScheme,
                    FeatureStatus.Skipped,
                    location,
                    HyperlinkDetails.AddressNotAllowed);
                break;

            case LinkVerdict.Nowhere:
                report.Add(
                    Features.F_PARSE_Hyperlinks,
                    FeatureStatus.Skipped,
                    location,
                    HyperlinkDetails.LeadsNowhere);
                break;

            case LinkVerdict.Unknown:
                report.Add(
                    Features.F_PARSE_Hyperlinks,
                    FeatureStatus.Approximated,
                    location,
                    HyperlinkDetails.AddressNotWorkedOut);
                break;

            default:
                report.Add(Features.F_PARSE_Hyperlinks, FeatureStatus.Rendered, location);
                break;
        }
    }

    /// <summary>The cells of a link, with the whole of a merged range whose first cell is its first cell.</summary>
    private static CellRange Whole(CellRange range, MergeIndex merges) =>
        merges.Covering(range.From.Row1, range.From.Col1) is CellRange merge && merge.From == range.From
            ? new CellRange(
                range.From,
                new CellRef(
                    Math.Max(range.To.Row1, merge.To.Row1),
                    Math.Max(range.To.Col1, merge.To.Col1)))
            : range;

    /// <summary>
    /// Where a cell is printed: the first page that has it, else the beginning of its sheet, else nowhere.
    /// </summary>
    private IrDestination? Printed(Sheet sheet, CellRef cell)
    {
        if (!_places.TryGetValue((sheet.Index, cell), out IrDestination? place))
        {
            place = Find(sheet, cell);
            _places.Add((sheet.Index, cell), place);
        }

        return place;
    }

    private IrDestination? Find(Sheet sheet, CellRef cell)
    {
        int page = 0;
        foreach (SheetPages printed in _printed)
        {
            if (printed.Sheet.Index != sheet.Index)
            {
                page += printed.PageCount;
                continue;
            }

            int first = page;
            foreach (AreaPages area in printed.Areas)
            {
                foreach (PagePlacement placement in area.Pages)
                {
                    PageSlice slice = placement.Slice;
                    if (cell.Row1 >= slice.R1 && cell.Row1 <= slice.R2 && cell.Col1 >= slice.C1 && cell.Col1 <= slice.C2)
                    {
                        return new IrDestination(
                            page,
                            Start(area.Columns, slice.C1, cell.Col1, slice.TitleCols, placement.OriginXPt, placement.ScaleFactor),
                            Start(area.Rows, slice.R1, cell.Row1, slice.TitleRows, placement.OriginYPt, placement.ScaleFactor));
                    }

                    page++;
                }
            }

            // The sheet is printed and this cell of it is not: a list of contents that names A1 of a sheet
            // whose print area begins at B2 still means the sheet.
            return page > first ? new IrDestination(first, 0.0, 0.0) : null;
        }

        return null;
    }

    /// <summary>
    /// Where a row or column begins on its page. The first one of a page counts from the edge of the paper,
    /// so that the header and the repeated titles above it are seen as well.
    /// </summary>
    private static double Start(PaginationAxis axis, int first, int index, bool titles, double origin, double scale) =>
        index == first
            ? 0.0
            : origin + (scale * ((titles ? axis.TitleExtent : 0.0) + axis.Extent(new PageBand(first, index - 1))));
}

/// <summary>The links of one sheet, asked page by page.</summary>
internal sealed class SheetLinks
{
    private readonly LinkLayer _layer;
    private readonly Sheet _sheet;
    private readonly IReadOnlyList<(CellRange Cells, IrLink Link)> _links;
    private readonly HashSet<CellRef> _cells;
    private readonly Dictionary<CellRef, (double Left, double Right)> _text = [];
    private bool _full;

    /// <summary>Binds to one sheet's links.</summary>
    /// <param name="layer">The conversion's layer, which counts the areas.</param>
    /// <param name="sheet">The sheet.</param>
    /// <param name="links">The links with their cells, the topmost last; their areas are still empty.</param>
    internal SheetLinks(LinkLayer layer, Sheet sheet, IReadOnlyList<(CellRange Cells, IrLink Link)> links)
    {
        _layer = layer;
        _sheet = sheet;
        _links = links;
        _cells = [.. links.Where(static one => one.Cells.From == one.Cells.To).Select(static one => one.Cells.From)];
    }

    /// <summary>
    /// Takes note of where the text of a cell stands on the page that is being drawn. It can run over into
    /// the cells beside it, and Excel's area covers all of it (§15.2).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="ops">The page's operations so far.</param>
    /// <param name="first">Where those of the cell begin.</param>
    internal void Drew(CellRef cell, IReadOnlyList<IrOp> ops, int first)
    {
        if (!_cells.Contains(cell))
        {
            return;
        }

        double left = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        IrRect? clip = null;
        for (int at = first; at < ops.Count; at++)
        {
            if (ops[at] is IrClipRectOp { Rect: var rect })
            {
                clip = rect;
            }
            else if (ops[at] is IrTextOp text)
            {
                left = Math.Min(left, text.XPt);
                right = Math.Max(right, text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt));
            }
        }

        if (clip is { } seen)
        {
            left = Math.Max(left, seen.X);
            right = Math.Min(right, seen.X + seen.W);
        }

        if (left < right)
        {
            _text[cell] = (left, right);
        }
    }

    /// <summary>The areas of one page. Asked once its cells have been drawn.</summary>
    /// <param name="page">Where the page's cells stand.</param>
    /// <param name="frame">Its two axes, the repeated titles included: a link in a title is on every page.</param>
    /// <param name="body">The part of the paper that is printed on.</param>
    /// <returns>The areas, the topmost last; <see langword="null"/> for a page without any.</returns>
    internal IReadOnlyList<IrLink>? Page(PagePlacement page, PageFrame frame, IrRect body)
    {
        List<IrLink>? areas = null;
        foreach ((CellRange cells, IrLink link) in _full ? [] : _links)
        {
            if (!Drawn(frame.Rows, cells.From.Row1, cells.To.Row1, out double top, out double bottom)
                || !Drawn(frame.Columns, cells.From.Col1, cells.To.Col1, out double left, out double right))
            {
                continue;
            }

            top = Math.Max(body.Y, page.OriginYPt + (page.ScaleFactor * top));
            bottom = Math.Min(body.Y + body.H, page.OriginYPt + (page.ScaleFactor * bottom));
            left = page.OriginXPt + (page.ScaleFactor * left);
            right = page.OriginXPt + (page.ScaleFactor * right);
            if (cells.From == cells.To && _text.TryGetValue(cells.From, out (double Left, double Right) text))
            {
                left = Math.Min(left, text.Left);
                right = Math.Max(right, text.Right);
            }

            left = Math.Max(body.X, left);
            right = Math.Min(body.X + body.W, right);
            if (left >= right || top >= bottom)
            {
                continue;
            }

            if (!_layer.Take())
            {
                _layer.Full(_sheet);
                _full = true;
                break;
            }

            (areas ??= []).Add(link with { Rect = new IrRect(left, top, right - left, bottom - top) });
        }

        _text.Clear();
        return areas;
    }

    /// <summary>From where to where a page draws a range of rows or columns, in the sheet's own points.</summary>
    /// <returns>Whether there is anything of it to see on the page; nothing is, of hidden ones.</returns>
    private static bool Drawn(PageAxis axis, int first, int last, out double start, out double end)
    {
        start = double.PositiveInfinity;
        end = double.NegativeInfinity;
        foreach (PageBand band in axis.Bands)
        {
            int from = Math.Max(band.First, first);
            int to = Math.Min(band.Last, last);
            if (from <= to)
            {
                axis.TryLocate(from, out double begins, out _, out _);
                axis.TryLocate(to, out double lastBegins, out double extent, out _);
                start = Math.Min(start, begins);
                end = Math.Max(end, lastBegins + extent);
            }
        }

        return start < end;
    }
}
