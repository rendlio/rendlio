using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §12's <b>layer 3</b> for one sheet: the fills of the cells a page shows, the repeated title rows and columns
/// among them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The fill is FS-01 §6.2's effective one</b>: the full ladder, the cell's own <c>@s</c>, else a <c>row</c> with
/// <c>@customFormat</c>, else a covering <c>cols/col/@style</c>, because a whole column that is given a fill in Excel
/// writes no <c>c</c> element at all. <see cref="SheetFills"/> is that resolution, and §7's rule for the gridlines asks
/// the same type the same question. So every visible cell of the page is asked, not only the stated ones. A member of a
/// merged range shows the fill of the range's first cell (§8.9), on the page or not.
/// </para>
/// <para>
/// <b>One look side by side is one area.</b> Neighbours of one colour are one rectangle, across the columns and then
/// down the rows, wherever they are neighbours on the page: over a hidden row, inside a merged range, and where the
/// repeated band meets the page's own cells. Two rectangles that only touch leave a light line between them on the
/// screen, and Excel's page has none: it paints the neighbours of a row as one rectangle and lets the rows overlap
/// (measured, build 16.0.20625). A pattern is joined the same way, for its dots lie on one grid for the whole page
/// (FS-01 §6.5). A gradient runs over each cell anew, so its neighbours are joined only along the lines of one colour.
/// </para>
/// <para>
/// <b>A gradient runs over a merged range once</b>, over all of it: a page that shows a part of the range shows that
/// part of the gradient (measured).
/// </para>
/// <para>
/// <b>Order:</b> by the first cell of each area, row by row and from left to right.
/// </para>
/// <para>
/// <b>A rule's fill is painted here, in the cell's own place.</b> FS-04 §7 composes a cell's background
/// as "base or CF-claimed" in one op, and <see cref="SheetFills"/> answers with the composed fill —
/// so a cell is painted once whichever of the two it is, and §12's layer 4 holds what lies over a fill
/// (<see cref="ConditionalFormatLayer"/>).
/// </para>
/// <para>
/// <b>What is reported here is only what is drawn coarsely.</b> That a workbook holds patterns and
/// gradients, the reader that built the records says (<c>Rendlio.Ooxml.FillReader</c>). A page has a
/// number of bands for all its gradients (<see cref="CellGradients.PageBands"/>) and a document another
/// one; where that leaves a gradient fewer than an eye needs, the sheet says so once (<b>W2004</b>).
/// </para>
/// <para>Pure over (sheet, styles, page): no clock, no culture, no randomness (FS-00 §3 R3/R4).</para>
/// </remarks>
internal sealed class CellFillLayer
{
    /// <summary>How far a fill runs under the cells to its right and below it, in points on the page.</summary>
    /// <remarks>
    /// Excel's own fills do (measured, build 16.0.20625: every one is 0.12 pt wider and higher than the
    /// distance to the next cell). Fills that only meet leave a line of the paper's colour between two
    /// cells wherever the joint is not on a whole pixel, and a table of one colour is ruled with them.
    /// </remarks>
    internal const double OverlapPt = 0.12;

    /// <summary>
    /// The side of a pattern's picture, in points on the page: eight dots of 0.12 pt, at every page scale
    /// (FS-01 §6.5, measured).
    /// </summary>
    internal const double TilePt = 0.96;

    private readonly Sheet _sheet;
    private readonly SheetFills _fills;
    private readonly MergeIndex _merges;
    private readonly BandBudget _bands;

    /// <summary>
    /// The gradients the sheet's cells have shown so far, each made ready once: by the object and not by what it
    /// holds, for one record of the workbook is one object.
    /// </summary>
    private readonly Dictionary<Fill.Gradient, BandedGradient> _gradients = new(ReferenceEqualityComparer.Instance);

    private bool _coarse;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="merges">The sheet's §8.9 membership index: a member shows its range's fill.</param>
    /// <param name="bands">What is left of the document's bands; one for all its sheets.</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see langword="null"/> for a sheet
    /// that states none.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    internal CellFillLayer(Sheet sheet, StyleTable styles, MergeIndex merges, BandBudget bands, ICellFacets? facets = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(bands);

        _sheet = sheet;
        _fills = new SheetFills(sheet, styles, facets);
        _merges = merges;
        _bands = bands;
    }

    /// <summary>The layer-3 ops of one page, in paint order.</summary>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="frame">The page's shared sheet-space geometry.</param>
    /// <returns>The ops; empty for a page no cell of which paints a fill.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(PagePlacement page, PageFrame frame)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);

        List<Area> areas = Areas(frame);
        List<Shade> shades = Shades(areas, page, frame);
        int most = Share(shades);

        List<IrOp> ops = [];
        int next = 0;
        foreach (Area area in areas)
        {
            IrRect target = Overlapping(Placed(area.In(frame.Columns.Shown), page));
            if (area.Look.Gradient is null)
            {
                ops.Add(new IrFillRectOp(target, area.Look.Color.Value) { Tile = area.Look.Tile });
                continue;
            }

            Shade shade = shades[next++];
            int count = Math.Min(shade.Wanted, most);
            _coarse |= count < shade.Enough;
            CellGradients.Paint(area.Look.Gradient, shade.Box, target, count, ops);
        }

        return ops;
    }

    /// <summary>
    /// Records what the layer drew otherwise than Excel, once for the sheet: gradients in steps an eye can
    /// see, because the page or the document holds too many of them.
    /// </summary>
    /// <param name="report">The run's report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (!_coarse)
        {
            return;
        }

        var where = ReportLocation.ForSheet(_sheet.Name);
        report.Warn(ParseWarnings.GradientFillApproximated, WarningSeverity.Info, [_sheet.Name], where);
        report.Add(Features.F_STY_FillsGradient, FeatureStatus.Approximated, where, CoarseDetail);
    }

    /// <summary>What the report says beside W2004.</summary>
    internal const string CoarseDetail =
        "A page holds so many cells with a gradient fill that some gradients are drawn in visible steps of colour.";

    /// <summary>The page's cells as areas of one look, row by row and from left to right.</summary>
    private List<Area> Areas(PageFrame frame)
    {
        IReadOnlyList<PageEntry> columns = frame.Columns.Shown;
        var looks = new Look?[columns.Count];
        List<Area> areas = [];
        List<Area> above = [];
        foreach (PageEntry row in frame.Rows.Shown)
        {
            for (int at = 0; at < looks.Length; at++)
            {
                looks[at] = LookAt(row.Index, columns[at].Index);
            }

            List<Area> here = [];
            int next = 0;
            for (int from = 0, to; from < looks.Length; from = to)
            {
                to = from + 1;
                if (looks[from] is not Look look)
                {
                    continue;
                }

                while (to < looks.Length && look.JoinsAcross && looks[to] == look)
                {
                    to++;
                }

                // The areas of the row above begin from left to right, like the ones of this row.
                while (next < above.Count && above[next].From < from)
                {
                    next++;
                }

                if (look.JoinsDown && next < above.Count && above[next] is var area
                    && area.From == from && area.To == to && area.Look == look)
                {
                    area.EndPt = row.EndPt;
                    here.Add(area);
                    continue;
                }

                here.Add(new Area(from, to, look, row.OffsetPt) { EndPt = row.EndPt });
                areas.Add(here[^1]);
            }

            above = here;
        }

        return areas;
    }

    /// <summary>What a cell shows: its own fill, or that of the first cell of the range it is in.</summary>
    private Look? LookAt(int row, int column)
    {
        CellRange? merge = _merges.Covering(row, column);
        switch (_fills.FillAt(merge?.From ?? new CellRef(row, column)))
        {
            case Fill.Pattern { Type: PatternType.None }:
                return null;

            case Fill.Pattern { Type: PatternType.Solid } solid:
                return Look.Of(solid.Foreground.ToOpaque());

            case Fill.Pattern pattern:
                Rgba dots = pattern.Foreground.ToOpaque();
                Rgba between = pattern.Background.ToOpaque();
                return dots == between
                    ? Look.Of(dots)
                    : Look.Of(dots) with { Tile = new IrTile(PatternFills.Tile(pattern.Type), between.Value, TilePt, 0.0, 0.0) };

            case Fill.Gradient gradient:
                return new Look(
                    default,
                    null,
                    Banded(gradient),
                    merge,
                    JoinsAcross: merge is not null || CellGradients.RunsDown(gradient),
                    JoinsDown: merge is not null || CellGradients.RunsAcross(gradient));

            default:
                return null;
        }
    }

    private BandedGradient Banded(Fill.Gradient fill)
    {
        if (!_gradients.TryGetValue(fill, out BandedGradient? gradient))
        {
            gradient = CellGradients.Banded(fill);
            _gradients.Add(fill, gradient);
        }

        return gradient;
    }

    /// <summary>The gradients among the areas, in their order: where each is laid over the page, and how many bands it is worth.</summary>
    private static List<Shade> Shades(List<Area> areas, PagePlacement page, PageFrame frame)
    {
        List<Shade> shades = [];
        Dictionary<CellRange, IrRect>? ranges = null;
        foreach (Area area in areas)
        {
            if (area.Look.Gradient is not BandedGradient gradient)
            {
                continue;
            }

            IrRect box = area.In(frame.Columns.Shown);
            if (area.Look.Merge is CellRange merge)
            {
                ranges ??= frame.Merges.ToDictionary(static one => one.Merge, static one => one.UnionRect);
                box = ranges.TryGetValue(merge, out IrRect whole) ? whole : box;
            }

            box = Placed(box, page);
            (int wanted, int enough) = GradientBands.CountFor(gradient, box);
            shades.Add(new Shade(box, wanted, enough));
        }

        return shades;
    }

    /// <summary>The most bands each of the page's gradients may have, so that they all stay within what is left.</summary>
    private int Share(List<Shade> shades)
    {
        if (shades.Count == 0)
        {
            return GradientBands.MaxCount;
        }

        int left = Math.Min(CellGradients.PageBands, _bands.Left);
        int fits = 1;
        for (int above = GradientBands.MaxCount + 1; above - fits > 1;)
        {
            int middle = (fits + above) / 2;
            if (Sum(middle) <= left)
            {
                fits = middle;
            }
            else
            {
                above = middle;
            }
        }

        _bands.Take(Sum(fits));
        return fits;

        long Sum(int most)
        {
            long sum = 0;
            foreach (Shade shade in shades)
            {
                sum += Math.Min(shade.Wanted, most);
            }

            return sum;
        }
    }

    /// <summary>A rect of the page's block at its place on the page: §6.5's origin plus §5.3's scale, applied once.</summary>
    private static IrRect Placed(IrRect rect, PagePlacement page)
    {
        double scale = page.ScaleFactor;
        return new IrRect(
            page.OriginXPt + (scale * rect.X),
            page.OriginYPt + (scale * rect.Y),
            scale * rect.W,
            scale * rect.H);
    }

    /// <summary>A rect on the page, <see cref="OverlapPt"/> further to the right and down.</summary>
    private static IrRect Overlapping(IrRect rect) => rect with { W = rect.W + OverlapPt, H = rect.H + OverlapPt };

    /// <summary>What a cell shows, and with which neighbours it is one area.</summary>
    /// <param name="Color">The one colour, or that of a pattern's dots.</param>
    /// <param name="Tile">A pattern's picture.</param>
    /// <param name="Gradient">The gradient, in place of both.</param>
    /// <param name="Merge">The merged range a gradient runs over once.</param>
    /// <param name="JoinsAcross">Whether a neighbour in the row that looks the same is part of the area.</param>
    /// <param name="JoinsDown">Whether a neighbour in the column is.</param>
    private readonly record struct Look(
        Rgba Color,
        IrTile? Tile,
        BandedGradient? Gradient,
        CellRange? Merge,
        bool JoinsAcross,
        bool JoinsDown)
    {
        internal static Look Of(Rgba color) => new(color, null, null, null, JoinsAcross: true, JoinsDown: true);
    }

    /// <summary>A gradient on the page.</summary>
    private readonly record struct Shade(IrRect Box, int Wanted, int Enough);

    /// <summary>Neighbouring cells of one look.</summary>
    /// <param name="From">The place on the page of its first column.</param>
    /// <param name="To">The place after its last.</param>
    /// <param name="Look">What they show.</param>
    /// <param name="StartPt">Where its first row begins on the page's block.</param>
    private sealed record Area(int From, int To, Look Look, double StartPt)
    {
        /// <summary>Where its last row ends.</summary>
        internal double EndPt { get; set; }

        /// <summary>Its rect in the page's block.</summary>
        internal IrRect In(IReadOnlyList<PageEntry> columns) => new(
            columns[From].OffsetPt,
            StartPt,
            columns[To - 1].EndPt - columns[From].OffsetPt,
            EndPt - StartPt);
    }
}
