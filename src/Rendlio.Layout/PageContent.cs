using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// Where a range of columns or rows sits on one page's block, and how much of it the page draws
/// (FS-03 §8.9's "laid out once in sheet space … clipped to that page's slice").
/// </summary>
/// <param name="FirstDrawn">The first index of the range the page draws — 1-based, and inside the range.</param>
/// <param name="OffsetPt">
/// The whole range's offset from the block's edge, extrapolated over the grid for the members the
/// page does not draw; negative for a range reaching off the near edge of the page's band.
/// </param>
/// <param name="ExtentPt">The whole range's extent, on the same terms.</param>
/// <param name="DrawnStartPt">Where the drawn part begins — never before <paramref name="OffsetPt"/>.</param>
/// <param name="DrawnEndPt">Where the drawn part ends — never past <paramref name="OffsetPt"/> plus <paramref name="ExtentPt"/>.</param>
internal readonly record struct PageSpan(
    int FirstDrawn,
    double OffsetPt,
    double ExtentPt,
    double DrawnStartPt,
    double DrawnEndPt)
{
    /// <summary>Whether the page draws the whole range, so that nothing of it needs clipping away.</summary>
    internal bool Whole =>
        DrawnStartPt <= OffsetPt + LayoutConstants.Eps
        && DrawnEndPt >= OffsetPt + ExtentPt - LayoutConstants.Eps;
}

/// <summary>One column or row that a page shows.</summary>
/// <param name="Index">Its number in the sheet.</param>
/// <param name="OffsetPt">Where it begins, from the edge of the page's block.</param>
/// <param name="ExtentPt">Its width or height, never zero.</param>
/// <param name="Band">Which of the axis' bands it is in (<see cref="PageAxis.Bands"/>).</param>
internal readonly record struct PageEntry(int Index, double OffsetPt, double ExtentPt, int Band)
{
    /// <summary>Where it ends.</summary>
    internal double EndPt => OffsetPt + ExtentPt;
}

/// <summary>
/// One axis of a page's content block in sheet space: the repeated title band, when the page
/// repeats one, followed by the body slice, with each entry's offset from the block's edge and its
/// extent (FS-03 §6.1, §6.5).
/// </summary>
/// <remarks>
/// The offsets are prefix sums over the grid's §2/§3 extents in the order the page draws them —
/// titles first, then body — so a cell's position on the page is one lookup and the block's total
/// extent is what <see cref="PagePlacement"/> was placed with. Hidden entries carry zero extent and
/// keep their place, exactly as §6.3 paginates over them. Built per page; a title band and a body
/// slice are disjoint (<see cref="PaginationAxis.RepeatsTitles"/> requires the body to start after
/// the titles), so each entry has one offset.
/// </remarks>
internal sealed class PageAxis
{
    private readonly PageBand[] _bands;
    private readonly double[][] _offsets;
    private readonly double[][] _extents;
    private readonly Func<int, double> _extentOf;
    private readonly PageBand _grid;
    private readonly Func<int, int, double>? _beside;
    private List<PageEntry>? _shown;

    private PageAxis(PageBand[] bands, double[][] offsets, double[][] extents, Func<int, double> extentOf, PageBand grid, Func<int, int, double>? beside)
    {
        _bands = bands;
        _offsets = offsets;
        _extents = extents;
        _extentOf = extentOf;
        _grid = grid;
        _beside = beside;
    }

    /// <summary>The bands of the axis, in draw order: the title band when repeated, then the body.</summary>
    internal IReadOnlyList<PageBand> Bands => _bands;

    /// <summary>What of the sheet is the page's own: the body, and the repeated columns or rows where they stand right before it.</summary>
    internal PageBand Own => _bands[0].Last + 1 == _bands[^1].First ? new PageBand(_bands[0].First, _bands[^1].Last) : _bands[^1];

    /// <summary>The columns or rows the page shows, the repeated ones first and the hidden ones not at all.</summary>
    internal IReadOnlyList<PageEntry> Shown => _shown ??= Visible();

    /// <summary>Builds the axis for one page.</summary>
    /// <param name="titles">§6.1's title band, when the page repeats it; otherwise <see langword="null"/>.</param>
    /// <param name="body">The page's body slice on this axis.</param>
    /// <param name="extentOf">An entry's §2 width or §3 height in sheet space, hidden entries at zero.</param>
    /// <param name="grid">
    /// The indices the area's grid carries, whose entries <see cref="TryProject"/> adds up one by one.
    /// </param>
    /// <param name="beside">
    /// What a run of entries outside that grid takes, asked once for a merged range that goes on there rather than walked to
    /// the sheet's edge; <see langword="null"/> where they take nothing.
    /// </param>
    /// <returns>The axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extentOf"/> is <see langword="null"/>.</exception>
    internal static PageAxis Of(
        PageBand? titles,
        PageBand body,
        Func<int, double> extentOf,
        PageBand grid,
        Func<int, int, double>? beside = null)
    {
        ArgumentNullException.ThrowIfNull(extentOf);

        PageBand[] bands = titles is PageBand band ? [band, body] : [body];
        double[][] offsets = new double[bands.Length][];
        double[][] extents = new double[bands.Length][];

        double running = 0.0;
        for (int at = 0; at < bands.Length; at++)
        {
            int count = bands[at].Count;
            offsets[at] = new double[count];
            extents[at] = new double[count];
            for (int index = 0; index < count; index++)
            {
                double extent = extentOf(bands[at].First + index);
                offsets[at][index] = running;
                extents[at][index] = extent;
                running += extent;
            }
        }

        return new PageAxis(bands, offsets, extents, extentOf, grid, beside);
    }

    /// <summary>The width or height of a column or row, on the page or not.</summary>
    /// <param name="index">Its number in the sheet.</param>
    /// <returns>Zero for a hidden one and for one outside the grid.</returns>
    internal double ExtentPt(int index) => _grid.Contains(index) ? _extentOf(index) : 0.0;

    private List<PageEntry> Visible()
    {
        List<PageEntry> shown = [];
        for (int band = 0; band < _bands.Length; band++)
        {
            for (int at = 0; at < _extents[band].Length; at++)
            {
                if (_extents[band][at] > 0.0)
                {
                    shown.Add(new PageEntry(_bands[band].First + at, _offsets[band][at], _extents[band][at], band));
                }
            }
        }

        return shown;
    }

    /// <summary>Where an entry sits on the page's block, if the page draws it.</summary>
    /// <param name="index">The 1-based column or row.</param>
    /// <param name="offset">The entry's offset from the block's edge, in sheet-space points.</param>
    /// <param name="extent">The entry's extent, in sheet-space points; zero when hidden.</param>
    /// <param name="band">The band the entry is in.</param>
    /// <returns>Whether the page draws the entry at all.</returns>
    internal bool TryLocate(int index, out double offset, out double extent, out PageBand band)
    {
        for (int at = 0; at < _bands.Length; at++)
        {
            if (_bands[at].Contains(index))
            {
                offset = _offsets[at][index - _bands[at].First];
                extent = _extents[at][index - _bands[at].First];
                band = _bands[at];
                return true;
            }
        }

        offset = 0.0;
        extent = 0.0;
        band = default;
        return false;
    }

    /// <summary>
    /// Where a whole range of columns or rows sits on the page's block — FS-03 §8.9's union rect on
    /// one axis, with the members the page does not draw extrapolated over the grid.
    /// </summary>
    /// <param name="first">The range's first 1-based index.</param>
    /// <param name="last">Its last, inclusive.</param>
    /// <param name="span">The projection; <see langword="default"/> when the page draws no member of the range.</param>
    /// <returns>Whether the page draws any member of the range.</returns>
    /// <remarks>
    /// <para>
    /// The drawn part is read off the axis and the rest is summed off the grid, so the two halves
    /// cannot disagree: whatever the page draws lands exactly where that band's own cells land, and
    /// the members before and after it push the range's edges out by their §2/§3 extents. A range
    /// wholly inside one band therefore projects to exactly the offsets its members already have.
    /// </para>
    /// <para>
    /// <b>The bands are walked rather than the range</b>, which is what keeps this constant for a
    /// range spanning a million rows; only the members of the grid outside the drawn run are summed one by one,
    /// and those outside the grid are asked for in one question.
    /// </para>
    /// <para>
    /// <b>Two bands with a gap between them is the shape FS-03 OPEN-43 owns</b> — a page repeating
    /// §6.1's titles draws two non-adjacent sheet ranges next to each other, so a range spanning the
    /// seam has no rect that is both its sheet-space union and the box its drawn members occupy. What
    /// comes out here is the second, which is the union for every range that does not span the seam.
    /// </para>
    /// </remarks>
    internal bool TryProject(int first, int last, out PageSpan span)
    {
        span = default;

        int lowest = int.MaxValue;
        int highest = int.MinValue;
        for (int at = 0; at < _bands.Length; at++)
        {
            int from = Math.Max(_bands[at].First, first);
            int to = Math.Min(_bands[at].Last, last);
            if (from > to)
            {
                continue;
            }

            lowest = Math.Min(lowest, from);
            highest = Math.Max(highest, to);
        }

        if (lowest > highest)
        {
            return false;
        }

        // The bands ascend in both index and offset — §6.1 repeats titles only on a page whose body
        // starts after them (PaginationAxis.RepeatsTitles) — so the lowest drawn index begins the
        // drawn run and the highest ends it.
        TryLocate(lowest, out double drawnStart, out _, out _);
        TryLocate(highest, out double lastOffset, out double lastExtent, out _);
        double drawnEnd = lastOffset + lastExtent;

        double offset = drawnStart - Sum(first, lowest - 1);
        double end = drawnEnd + Sum(highest + 1, last);

        span = new PageSpan(lowest, offset, end - offset, drawnStart, drawnEnd);
        return true;
    }

    /// <summary>The §2/§3 extents of an index range, inside the grid and beside it.</summary>
    private double Sum(int first, int last)
    {
        double total = _beside is null
            ? 0.0
            : _beside(first, Math.Min(last, _grid.First - 1)) + _beside(Math.Max(first, _grid.Last + 1), last);
        int from = Math.Max(first, _grid.First);
        int to = Math.Min(last, _grid.Last);
        for (int index = from; index <= to; index++)
        {
            total += _extentOf(index);
        }

        return total;
    }
}

/// <summary>
/// FS-03 §12's layer 6 for one page — the cell content, row-major over the cells the page shows — and the
/// per-conversion services the cell pass runs on.
/// </summary>
/// <remarks>
/// <para>
/// <b>Row-major over the slice, titles first</b> (§12 item 6: "in row-major cell order"). The rows a
/// page draws are its repeated title rows, then its body rows, top to bottom; within a row its cells
/// are walked in column order, and only those the page's column axis carries — repeated title
/// columns, then the body strip — are drawn. A hidden row or column has zero extent and its cells
/// paint nothing (§3.3), so they are skipped before any text is shaped for them.
/// </para>
/// <para>
/// <b>§8.9's merged ranges are walked beside the cells, not through them.</b> A range crossing a
/// strip boundary has its anchor on one page and the rest of its union on the next, and §8.9 says
/// <em>every</em> page draws it — so the second page has to draw content whose anchor cell its own
/// cell walk never reaches. <see cref="MergeLayout.Page"/> answers with every range the page touches
/// and where the walk meets it, and the two sequences are interleaved by column so that §12's
/// row-major order still describes the result. Every member of a range — the anchor included — is
/// skipped by the cell walk, so a range is drawn exactly once however its members are stated.
/// </para>
/// <para>
/// <b>A text beside the page is drawn on it too</b> where it reaches it (§8.8): <c>PaintBeside</c>, and
/// <c>PaintSlantedBeside</c> for one that stands at a slant (§8.6).
/// </para>
/// <para>
/// <b>One translation, one scale, in one place.</b> Each cell is laid out cell-locally at scale 1
/// (<see cref="CellContentLayout"/>); the page then puts it at
/// <c>origin + scale × (cellOffset + local)</c>, where the origin is §6.5's placement and the scale is
/// §5.3's <c>s/100</c> — "at emission every coordinate, font size and glyph advance is multiplied by
/// s/100". Advances scale linearly because §5.3's scaling is uniform, which is what makes layout in
/// sheet space exact and is why the shaped run is scaled rather than reshaped at the scaled size.
/// </para>
/// <para>
/// <b>§8.10's wrapper per cell.</b> A cell whose content did not provably fit is
/// <c>save</c> / <c>clipRect(allowed)</c> / its ops / <c>restore</c>, with the rect through the same
/// translation and scale; a cell that fits is its ops alone. The page body as a whole is inside
/// §12's body clip already (<see cref="PageAssembly"/>), so an oversized column's content (§6.6) is
/// clipped at the page edge by that frame and needs nothing more here.
/// </para>
/// <para>
/// <b>Per conversion, not per sheet.</b> The FS-02 seam's once-per-code cadence and the font
/// resolver's dense ids are conversion-wide facts, so one instance serves every page of every sheet
/// of one <see cref="ILayoutEngine.Layout"/> call. Pure over its inputs otherwise (FS-03 §1).
/// </para>
/// </remarks>
internal sealed class PageContent : IDisposable
{
    /// <summary>No character of the fonts a workbook names is wider than this share of its size.</summary>
    private const double WidestEm = 1.5;

    /// <summary>No line of theirs is higher than this share of it.</summary>
    private const double LinesEm = 3.0;

    private readonly CellContentLayout _cells;
    private readonly CellContentLayout _unrecorded;

    // Where the slanted texts of a sheet stand that were asked for from another page than their own.
    private readonly Dictionary<CellRef, CellReach?> _slanted = [];
    private Sheet? _slantedOf;

    // The runs of cells that a text is repeated or centred over, asked for from a later page than their own.
    private readonly Dictionary<CellRef, CellRun> _runs = [];
    private SheetGrid? _runsOf;
    private ValueColumns? _values;
    private readonly TextShaper _unrecordedShaper;
    private readonly CellFonts _fonts;
    private readonly StyleTable _styles;
    private readonly PivotTitles _titles;
    private readonly RegionalComposition? _regional;

    /// <summary>
    /// The text measured last beside each row of a page, on either side, apart for the repeated title columns: how far it
    /// runs over its cell, below zero where it ends in it (§8.8).
    /// </summary>
    /// <remarks>
    /// Not every text of the sheet: a band asks about the nearest value alone, and in a table full of texts that is another
    /// one for each page.
    /// </remarks>
    private readonly Dictionary<(int Row, bool Titles, int Step), (Cell Cell, double OverPt)> _measured = [];

    /// <summary>Binds the layer to one conversion's inputs, shaper, culture, date system and report.</summary>
    /// <param name="inputs">The engine's inputs — styles, the Normal face and size, the font resolver.</param>
    /// <param name="shaper">FS-06 §6's shaper for the conversion, over <see cref="LayoutInputs.Fonts"/> and <paramref name="report"/>.</param>
    /// <param name="culture">The render culture (<see cref="RenderOptions.Culture"/>).</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal PageContent(
        LayoutInputs inputs,
        TextShaper shaper,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);

        _styles = inputs.Styles;
        _titles = inputs.PivotTitles;
        _regional = inputs.Regional;
        _fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        _cells = new CellContentLayout(
            shaper,
            _fonts,
            new CellDisplayFormatter(inputs.Styles, culture, dateSystem, report, inputs.Regional),
            inputs.Styles,
            report);

        var dropped = new ReportBuilder(report.Messages);
        _unrecordedShaper = new TextShaper(inputs.Fonts, dropped) { Checkpoint = shaper.Checkpoint };
        _unrecorded = new CellContentLayout(
            _unrecordedShaper,
            _fonts,
            new CellDisplayFormatter(inputs.Styles, culture, dateSystem, dropped, inputs.Regional),
            inputs.Styles,
            dropped,
            draws: false);
    }

    /// <inheritdoc/>
    public void Dispose() => _unrecordedShaper.Dispose();

    /// <summary>The layer-6 ops of one page, in paint order.</summary>
    /// <param name="sheet">The paginated sheet the page belongs to.</param>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="merges">The sheet's §8.9 layer, which answers which merged ranges this page draws.</param>
    /// <param name="frame">
    /// The page's shared sheet-space geometry — the two axes and the ranges §8.9 draws on this page.
    /// Built once per page by <see cref="LayoutEngine"/> and handed to every §12 layer that needs it,
    /// so that layer 3's fill and this layer's content cannot be placed against two rectangles
    /// (<see cref="PageFrame"/>).
    /// </param>
    /// <param name="over">Told which upright edges of the page a text runs over: nothing is drawn there (§7, §9.3).</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see langword="null"/> for a sheet
    /// that states none.
    /// </param>
    /// <param name="links">The sheet's links, told where the text of each cell came to stand (§15.2).</param>
    /// <param name="leaning">The sheet's texts at a slant and which of their cells lean (<see cref="BorderLayer.Leaning"/>).</param>
    /// <returns>The ops; empty for a page whose cells draw nothing.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sheet was never laid out (§4.3: no page setup).</exception>
    internal IReadOnlyList<IrOp> Paint(
        SheetPages sheet,
        PagePlacement page,
        MergeLayout merges,
        PageFrame frame,
        EdgesUnderText over,
        ICellFacets? facets = null,
        SheetLinks? links = null,
        LeaningCells? leaning = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(over);

        ResolvedPageSetup setup = sheet.Setup
            ?? throw new InvalidOperationException("A page exists for a sheet §4.3 never laid out.");
        SheetGrid grid = sheet.Areas[page.Slice.AreaIndex].Grid;

        facets ??= NoCellFacets.Instance;
        PageAxis columns = frame.Columns;
        PageAxis rows = frame.Rows;
        PageBand? trimmed = frame.TrimmedColumns;

        IReadOnlyList<MergePlacement> placements = frame.Merges;
        List<IrOp> ops = [];
        int nextMerge = 0;
        if (!ReferenceEquals(_values?.Grid, grid))
        {
            _values = new ValueColumns(sheet.Sheet, merges.Index, grid, _values);
        }

        foreach (PageBand band in rows.Bands)
        {
            var strip = RowStrip.Of(rows, band);
            var first = new FirstValues(_values, band, rows);
            for (int index = band.First; index <= band.Last; index++)
            {
                rows.TryLocate(index, out double rowY, out double height, out _);

                // §3.3: a hidden row paints nothing, and a row the sheet does not state has no cell
                // to paint. A merged range whose union reaches this row is still drawn — its rect is
                // the union of the members' rects, "including hidden members' zero sizes" (§8.9) —
                // so the index is walked either way and only its own cells drop out.
                Row? drawn = height > 0.0 ? RowAt(sheet.Sheet.Rows, index) : null;
                if (drawn is not null)
                {
                    // §6.7: with the labels of a pivot table that began on a page before.
                    drawn = _titles.On(sheet.Sheet.Name, drawn, rows.Bands[^1].First, columns.Bands[^1].First);
                }

                IReadOnlyList<Cell> cells = drawn?.Cells ?? [];
                int nextCell = 0;

                while (nextMerge < placements.Count && placements[nextMerge].FirstDrawnRow <= index)
                {
                    MergePlacement placement = placements[nextMerge++];
                    while (drawn is Row before
                        && nextCell < cells.Count
                        && cells[nextCell].Ref.Col1 < placement.FirstDrawnColumn)
                    {
                        PaintCell(sheet.Sheet, before, cells[nextCell++], grid, columns, merges, setup, page, rowY, height, strip, trimmed, over, facets, links, leaning, ops);
                    }

                    PaintMerge(sheet.Sheet, placement, grid, merges, setup, page, trimmed, facets, ops);
                }

                while (drawn is Row after && nextCell < cells.Count)
                {
                    PaintCell(sheet.Sheet, after, cells[nextCell++], grid, columns, merges, setup, page, rowY, height, strip, trimmed, over, facets, links, leaning, ops);
                }

                if (drawn is Row whole)
                {
                    foreach (PageBand window in columns.Bands)
                    {
                        PaintBeside(sheet.Sheet, whole, window, step: -1, first, grid, columns, merges, setup, page, rowY, height, strip, trimmed, over, facets, ops);
                        PaintBeside(sheet.Sheet, whole, window, step: 1, first, grid, columns, merges, setup, page, rowY, height, strip, trimmed, over, facets, ops);
                        PaintSlantedBeside(sheet.Sheet, whole, window, grid, columns, merges, setup, page, rowY, height, strip, over, facets, leaning, ops);
                        LeanOver(whole, window, grid, columns, height, leaning, over);
                    }
                }
            }
        }

        return ops;
    }

    /// <summary>The sheet's <b>W3017</b>, written after its last page (§16, §8.6 step 5).</summary>
    /// <param name="sheetName">The sheet whose pages have all been painted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheetName"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Layer 6's only per-sheet record, and it is one for the reason §7's, §9's and §8.9's are:
    /// §6.1's repeated title band lays one sheet row out again on every page that repeats it and
    /// §8.9's merged range is drawn by every page its union reaches, so a count taken where the ops
    /// are emitted would depend on how the sheet paginated. <see cref="CellContentLayout.ReportSheet"/>
    /// carries the reading and <see cref="RotatedRunLedger"/> the arithmetic.
    /// </remarks>
    internal void Report(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        _cells.ReportSheet(sheetName);
    }

    /// <summary>Whether a cell's text, or that of the merged range it anchors, is printed smaller than its font to fit (§8.7).</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="row">The cell's row.</param>
    /// <param name="cell">The cell, on this page or beside it.</param>
    /// <param name="grid">The columns of the print area.</param>
    /// <param name="merges">The sheet's merged ranges.</param>
    /// <param name="setup">The sheet's page setup.</param>
    /// <param name="facets">What the sheet's rules decided per cell.</param>
    /// <returns>The answer the cell is drawn by. Asking it writes no record.</returns>
    internal bool IsShrunk(
        Sheet sheet,
        Row row,
        Cell cell,
        SheetGrid grid,
        MergeIndex merges,
        ResolvedPageSetup setup,
        ICellFacets facets)
    {
        int style = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
        CellFormat format = _styles.Resolve(style);
        if (!CellContentLayout.ShrinkApplies(format.Alignment))
        {
            return false;
        }

        // Any height does: only a text that stands upright in one line is made smaller.
        CellRange? merge = merges.Covering(row.Index1, cell.Ref.Col1);
        int last = merge?.To.Col1 ?? cell.Ref.Col1;
        return _unrecorded.Layout(new CellSite(
            sheet,
            row,
            cell,
            format,
            CellContentLayout.RunWidth(grid, cell.Ref.Col1, last),
            HeightPt: 1.0,
            cell.Ref.Col1,
            last,
            grid,
            merges,
            setup.Errors,
            merge,
            Scale: setup.ScalePercent / 100.0,
            Look: Look(facets.For(sheet, cell.Ref), style, format))) is { Shrunk: true };
    }

    /// <summary>One stated cell of a drawn row, unless §8.9 draws it as part of a merged range.</summary>
    private void PaintCell(
        Sheet sheet,
        Row row,
        Cell cell,
        SheetGrid grid,
        PageAxis columns,
        MergeLayout merges,
        ResolvedPageSetup setup,
        PagePlacement page,
        double rowY,
        double height,
        RowStrip strip,
        PageBand? trimmed,
        EdgesUnderText over,
        ICellFacets facets,
        SheetLinks? links,
        LeaningCells? leaning,
        List<IrOp> ops)
    {
        if (!columns.TryLocate(cell.Ref.Col1, out double columnX, out double width, out PageBand columnBand) || width <= 0.0)
        {
            return;
        }

        // §8.9: every member of a range — the anchor included — is drawn once, by the merge walk,
        // over the union rect. A member reached here would be a second drawing at its own cell rect.
        if (merges.Index.Covering(row.Index1, cell.Ref.Col1) is not null)
        {
            return;
        }

        int style = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
        CellFormat format = _styles.Resolve(style);
        CfTextLook? look = Conditional(
            facets.For(sheet, cell.Ref),
            style,
            format,
            new IrRect(columnX, rowY, width, height),
            page,
            limit: null,
            setup.PrintsCellFills,
            ops);
        CellContent? content = _cells.Layout(new CellSite(
            sheet,
            row,
            cell,
            format,
            width,
            height,
            columnBand.First,
            columnBand.Last,
            grid,
            merges.Index,
            setup.Errors,
            PaintLimit: Window(columns, columnBand, columnX, strip, rowY),
            TrimmedColumns: trimmed,
            Scale: page.ScaleFactor,
            Look: look,
            Leans: leaning?.At(row.Index1, cell.Ref.Col1).Leans ?? false));

        if (content is not null)
        {
            int first = ops.Count;
            Emit(content, page, columnX, rowY, setup.BlackAndWhite, ops);
            links?.Drew(cell.Ref, ops, first);
            RunOver(content, cell.Ref, columnBand, columns, columnX, over);
        }
    }

    /// <summary>
    /// Notes which of the edges in a band of columns the text of a cell runs over, those included where the band ends:
    /// a text that goes on on the next page takes the line away on both (measured).
    /// </summary>
    /// <remarks>
    /// Of the cells a text is centred across, every edge between two is noted, whatever the length of the text and in
    /// every band of the page that shows its cell (measured, sheets <c>TextOver</c> and <c>GridColumn</c>).
    /// </remarks>
    private static void RunOver(CellContent content, CellRef cell, PageBand band, PageAxis columns, double cellX, EdgesUnderText over)
    {
        if (content.AcrossTo is int last)
        {
            foreach (PageBand shown in columns.Bands)
            {
                for (int column = Math.Max(cell.Col1 + 1, shown.First); column <= Math.Min(last, shown.Last + 1); column++)
                {
                    over.Add(cell.Row1, column);
                }
            }
        }

        if (content.Reach is CellReach reach)
        {
            RunOver(cell, reach, band, columns, cellX, over);
        }
    }

    /// <summary>The edges in a band of columns that lie within a stretch of a row.</summary>
    /// <remarks>Asked from the cell outwards, so that a row full of such cells costs what lies under them and no more.</remarks>
    private static void RunOver(CellRef cell, CellReach reach, PageBand band, PageAxis columns, double cellX, EdgesUnderText over)
    {
        for (int column = Math.Max(cell.Col1 + 1, band.First); column <= band.Last + 1; column++)
        {
            double x = EdgeOf(columns, band, column) - cellX;
            if (x >= reach.ToPt - LayoutConstants.Eps)
            {
                break;
            }

            if (x > reach.FromPt + LayoutConstants.Eps)
            {
                over.Add(cell.Row1, column);
            }
        }

        for (int column = Math.Min(cell.Col1, band.Last + 1); column >= band.First; column--)
        {
            double x = EdgeOf(columns, band, column) - cellX;
            if (x <= reach.FromPt + LayoutConstants.Eps)
            {
                break;
            }

            if (x < reach.ToPt - LayoutConstants.Eps)
            {
                over.Add(cell.Row1, column);
            }
        }
    }

    /// <summary>Where a column of a band begins; for the one after it, where the band ends.</summary>
    private static double EdgeOf(PageAxis columns, PageBand band, int column)
    {
        if (columns.TryLocate(column, out double offset, out _, out PageBand found) && found == band)
        {
            return offset;
        }

        for (int before = column - 1; before >= band.First; before--)
        {
            if (columns.TryLocate(before, out offset, out double width, out found) && found == band)
            {
                return offset + width;
            }
        }

        return 0.0;
    }

    /// <summary>
    /// Notes the edges that a leaning cell of a row covers between its foot and the tops of its sides: no line stands upright
    /// there, whatever the cells hold and merged or not (measured).
    /// </summary>
    private static void LeanOver(
        Row row, PageBand window, SheetGrid grid, PageAxis columns, double height, LeaningCells? leaning, EdgesUnderText over)
    {
        if (leaning is null || leaning.Row(row.Index1).IsEmpty)
        {
            return;
        }

        columns.TryLocate(window.First, out double edgeX, out _, out _);
        foreach ((SlantedCell cell, double xPt) in leaning.LeaningInto(row.Index1, window, grid, height))
        {
            Cover(cell, edgeX + xPt);
        }

        ReadOnlySpan<SlantedCell> cells = leaning.Row(row.Index1);
        for (int at = LeaningCells.From(cells, window.First); at < cells.Length && cells[at].Column <= window.Last; at++)
        {
            if (cells[at].Leans && columns.TryLocate(cells[at].Column, out double x, out _, out _))
            {
                Cover(cells[at], x);
            }
        }

        void Cover(SlantedCell cell, double x)
        {
            double width = CellContentLayout.ColumnWidth(grid, cell.Column);
            double left = cell.Shift(height);
            double right = width + leaning.RightShift(row.Index1, cell, height);
            var reach = new CellReach(Math.Min(0.0, Math.Min(left, right)), Math.Max(width, Math.Max(left, right)));
            RunOver(new CellRef(row.Index1, cell.Column), reach, window, columns, x, over);
        }
    }

    /// <summary>What a page shows of a band of its columns and of its rows, in the coordinates of one cell.</summary>
    private static IrRect Window(PageAxis columns, PageBand band, double cellX, RowStrip strip, double cellY)
    {
        columns.TryLocate(band.First, out double left, out _, out _);
        columns.TryLocate(band.Last, out double last, out double width, out _);
        return new IrRect(left - cellX, strip.TopPt - cellY, last + width - left, strip.BottomPt - strip.TopPt);
    }

    /// <summary>Where a band of rows begins and ends on its page: Excel prints nothing of a text beyond either (measured).</summary>
    private readonly record struct RowStrip(double TopPt, double BottomPt)
    {
        internal static RowStrip Of(PageAxis rows, PageBand band)
        {
            rows.TryLocate(band.First, out double top, out _, out _);
            rows.TryLocate(band.Last, out double last, out double height, out _);
            return new RowStrip(top, last + height);
        }
    }

    /// <summary>The text that runs into a band of columns from the nearest value beside it (§8.8).</summary>
    /// <remarks>
    /// Excel prints a page as a window on the sheet, so a text goes on where the page before it ended, and one that
    /// begins outside the print area runs into it, if it reaches the first column that values count in there
    /// (<see cref="FirstValues"/>, measured). One that is repeated or centred across columns has a rule of its own
    /// (<see cref="PaintAcross"/>). The nearest value alone can reach the band, because it stops every text behind it.
    /// <para>
    /// A text is as long on every page as on the first that lays it out. Laid out anew for each, its neighbours are walked up
    /// to that page every time (<see cref="CellSpill.Extend"/>), and the time grows with the square of the columns: one value
    /// in the last of them is enough, far from a few short texts.
    /// </para>
    /// </remarks>
    private void PaintBeside(
        Sheet sheet,
        Row row,
        PageBand window,
        int step,
        FirstValues first,
        SheetGrid grid,
        PageAxis columns,
        MergeLayout merges,
        ResolvedPageSetup setup,
        PagePlacement page,
        double rowY,
        double height,
        RowStrip strip,
        PageBand? trimmed,
        EdgesUnderText over,
        ICellFacets facets,
        List<IrOp> ops)
    {
        int edge = step < 0 ? window.First : window.Last;
        if (NearestValue(row, edge, step, grid) is not { } cell || merges.Index.Covering(row.Index1, cell.Ref.Col1) is not null)
        {
            return;
        }

        int style = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
        CellFormat format = _styles.Resolve(style);
        if (step < 0
            && format.Alignment is { TextRotation: 0, Horizontal: HorizontalAlignment.Fill or HorizontalAlignment.CenterContinuous })
        {
            PaintAcross(sheet, row, cell, style, format, window, first, grid, columns, merges, setup, page, rowY, height, strip, trimmed, over, facets, ops);
            return;
        }

        if (cell.Value is not CellValue.Text text || !RunsTowards(format.Alignment, -step))
        {
            return;
        }

        // From the cell to the band, given up as soon as the text cannot be as long as that.
        (int, bool, int) place = (row.Index1, window != columns.Bands[^1], step);
        double longestPt = _measured.TryGetValue(place, out (Cell Cell, double OverPt) known) && ReferenceEquals(known.Cell, cell)
            ? known.OverPt
            : LongestPt(sheet, cell, text, format, facets);
        double betweenPt = 0.0;
        for (int column = CellContentLayout.NextShown(grid, cell.Ref.Col1 - step, -step);
            (edge - column) * step < 0;
            column = CellContentLayout.NextShown(grid, column - step, -step))
        {
            betweenPt += CellContentLayout.ColumnWidth(grid, column);
            if (betweenPt > longestPt)
            {
                return;
            }
        }

        double width = CellContentLayout.ColumnWidth(grid, cell.Ref.Col1);
        columns.TryLocate(edge, out double edgeX, out double edgeWidth, out _);
        double cellX = step < 0 ? edgeX - betweenPt - width : edgeX + edgeWidth + betweenPt;
        var site = new CellSite(
            sheet,
            row,
            cell,
            format,
            width,
            height,
            window.First,
            window.Last,
            grid,
            merges.Index,
            setup.Errors,
            PaintLimit: Window(columns, window, cellX, strip, rowY),
            TrimmedColumns: trimmed,
            Scale: page.ScaleFactor,
            Look: Look(facets.For(sheet, cell.Ref), style, format));

        // Laid out once without a record first: a text that ends before the band is not printed here.
        CellContent? probe = _unrecorded.Layout(site);
        _measured[place] = (cell, OverPt(probe, step, width));
        if (probe is not null
            && Shows(probe)
            && (step > 0 || first.IsReached(window, cell, probe))
            && _cells.Layout(site) is { } content)
        {
            Emit(content, page, cellX, rowY, setup.BlackAndWhite, ops);
            RunOver(content, cell.Ref, window, columns, cellX, over);
        }
    }

    /// <summary>
    /// A text that is repeated or centred across columns, on a page behind the one its cell stands on or beside a print area
    /// that begins after it (§8.2).
    /// </summary>
    /// <remarks>
    /// Of a repeated text Excel draws the copies from the first one on that has no room before the first column with a value
    /// (<see cref="FirstValues"/>), in step with the cell and from the column before it on, and nothing where there is no such
    /// value. Of a centred one it draws all that falls on the page, if its columns or its letters reach that column (measured).
    /// </remarks>
    private void PaintAcross(
        Sheet sheet,
        Row row,
        Cell cell,
        int style,
        CellFormat format,
        PageBand window,
        FirstValues first,
        SheetGrid grid,
        PageAxis columns,
        MergeLayout merges,
        ResolvedPageSetup setup,
        PagePlacement page,
        double rowY,
        double height,
        RowStrip strip,
        PageBand? trimmed,
        EdgesUnderText over,
        ICellFacets facets,
        List<IrOp> ops)
    {
        bool repeated = format.Alignment.Horizontal == HorizontalAlignment.Fill;
        if (repeated && first.From(window.First) is null)
        {
            return;
        }

        // One copy is drawn whatever the run has room for, and that one may reach the column although its run does not: then a
        // value of its own row stops it like any other text (measured).
        int from = first.Asked(window);
        CellRun run = RunOf(sheet, row, cell, format, grid, merges.Index);
        if (repeated && run.LastColumn < from && NearestValue(row, run.LastColumn, step: 1, grid) is { } stop && stop.Ref.Col1 <= from)
        {
            return;
        }

        // How far the letters run is asked once, as for any other text (PaintBeside).
        double width = CellContentLayout.ColumnWidth(grid, cell.Ref.Col1);
        (int, bool, int) place = (row.Index1, window != columns.Bands[^1], -1);
        bool reached = run.LastColumn >= (repeated ? window.First : from);

        // Of a text that wraps Excel asks how far it would run on one line, and shows those of its lines that fall on the page
        // (measured). Behind its columns none does.
        bool wraps = cell.Value is CellValue.Text && CellContentLayout.WrapApplies(format.Alignment);
        CellFormat asked = wraps
            ? format with { Alignment = format.Alignment with { WrapText = false, ShrinkToFit = false, Vertical = VerticalAlignment.Bottom } }
            : format;
        if (!reached
            && (repeated
                || cell.Value is not CellValue.Text text
                || (wraps && run.LastColumn < window.First)
                || !RunsTowards(asked.Alignment, side: 1)
                || first.BeforePt(from) - run.BeforePt > EndPt(text) + (CellContentLayout.ClipInsetPt / page.ScaleFactor)))
        {
            return;
        }

        columns.TryLocate(window.First, out double edgeX, out _, out _);
        double cellX = edgeX - (first.BeforePt(window.First) - run.BeforePt);
        var site = new CellSite(
            sheet,
            row,
            cell,
            format,
            width,
            height,
            window.First,
            window.Last,
            grid,
            merges.Index,
            setup.Errors,
            PaintLimit: Window(columns, window, cellX, strip, rowY),
            TrimmedColumns: trimmed,
            Scale: page.ScaleFactor,
            Look: Look(facets.For(sheet, cell.Ref), style, format),
            Later: new LaterPart(run.LastColumn, run.WidthPt, first.BeforePt(from) - run.BeforePt, first.BeforePt(ShownBefore(from)) - run.BeforePt));

        // Laid out once without a record first: a text that ends before the page is not printed here.
        // How far its own lines run says nothing of one that wraps.
        bool onOneLine = wraps && !reached;
        CellContent? probe = _unrecorded.Layout(onOneLine ? site with { Format = asked, TrimmedColumns = null } : site);
        if (onOneLine || !wraps)
        {
            _measured[place] = (cell, OverPt(probe, step: -1, width));
        }

        if (probe is not null
            && (reached || first.IsReached(window, cell, probe))
            && _cells.Layout(site) is { } content)
        {
            Emit(content, page, cellX, rowY, setup.BlackAndWhite, ops);
            RunOver(content, cell.Ref, window, columns, cellX, over);
        }

        double EndPt(CellValue.Text text) => _measured.TryGetValue(place, out (Cell Cell, double OverPt) known) && ReferenceEquals(known.Cell, cell)
            ? width + known.OverPt
            : (run.WidthPt + LongestPt(sheet, cell, text, format, facets)) / 2.0;

        int ShownBefore(int column)
        {
            int before = column - 1;
            while (before > 1 && !(CellContentLayout.ColumnWidth(grid, before) > 0.0))
            {
                before = CellContentLayout.NextShown(grid, before - 1, step: -1);
            }

            return Math.Max(1, before);
        }
    }

    // Once for each cell and not for each page: a run over a whole row stands on a thousand of them.
    private CellRun RunOf(Sheet sheet, Row row, Cell cell, CellFormat format, SheetGrid grid, MergeIndex merges)
    {
        if (!ReferenceEquals(_runsOf, grid))
        {
            _runs.Clear();
            _runsOf = grid;
        }

        if (!_runs.TryGetValue(cell.Ref, out CellRun run))
        {
            int last = format.Alignment.Horizontal == HorizontalAlignment.Fill
                ? CenterContinuousRuns.LastFilledColumn(
                    sheet, _styles, row, cell, merges, column => CellContentLayout.ColumnWidth(grid, column) <= 0.0)
                : CenterContinuousRuns.LastColumn(
                    sheet, _styles, row, cell, row.Cells[^1].Ref.Col1, merges, column => CellContentLayout.ColumnWidth(grid, column) <= 0.0);
            run = new CellRun(
                last,
                CellContentLayout.RunWidth(grid, cell.Ref.Col1, last),
                CellContentLayout.RunWidth(grid, 1, cell.Ref.Col1 - 1));
            _runs.Add(cell.Ref, run);
        }

        return run;
    }

    /// <summary>A run of cells that a text is repeated or centred over.</summary>
    /// <param name="LastColumn">Its last column.</param>
    /// <param name="WidthPt">How wide it is.</param>
    /// <param name="BeforePt">How wide the columns before it are.</param>
    private readonly record struct CellRun(int LastColumn, double WidthPt, double BeforePt);

    /// <summary>The first column that values count in for the rows of a page, from its left edge on (§8.2).</summary>
    /// <remarks>
    /// A text that begins on a page before shows on this one only if it reaches that column. Excel looks for it on the pages
    /// behind and outside the print area too (measured).
    /// </remarks>
    private readonly record struct FirstValues(ValueColumns Values, PageBand Band, PageAxis Rows)
    {
        /// <summary>The column a text has to reach to show on a page.</summary>
        /// <remarks>
        /// Where no value counts from the left edge of the page on, it is the last column of the page, or the one behind the
        /// last that the sheet has a cell in where that is further right (measured).
        /// </remarks>
        internal int Asked(PageBand window) => From(window.First) ?? Math.Min(CellRef.MaxColumn, Math.Max(window.Last, Values.LastStated + 1));

        /// <summary>Whether a text that runs to the right over its own cells reaches the column.</summary>
        internal bool IsReached(PageBand window, Cell cell, CellContent content) => content.Reach is CellReach reach
            && Values.BeforePt(cell.Ref.Col1) + reach.ToPt > Values.BeforePt(Asked(window)) + LayoutConstants.Eps;

        /// <summary>The column, or <see langword="null"/> where no value counts from there on.</summary>
        internal int? From(int column) => Values.From(column, Band, Rows);

        /// <summary>How wide the columns before this one are.</summary>
        internal double BeforePt(int column) => Values.BeforePt(column);
    }

    /// <summary>The columns of a sheet that hold a value, for the rows of a page (§8.2).</summary>
    /// <remarks>
    /// <para>
    /// Measured: an empty text is a value, one in a hidden row or column counts, and so does a merged range, in every column of
    /// it. A border or a fill does not, and what the pages above or below hold only where it hangs together with a value of the
    /// page (<see cref="ValueBlocks"/>); repeated title rows and columns are asked by themselves.
    /// </para>
    /// <para>
    /// Asked only where such a text arrives at a page, and read once for a band of rows: a thousand pages can stand beside
    /// each other, and each of them asks the same rows.
    /// </para>
    /// </remarks>
    private sealed class ValueColumns(Sheet sheet, MergeIndex merges, SheetGrid grid, ValueColumns? before)
    {
        private const int Behind = CellRef.MaxColumn + 1;

        private readonly Dictionary<PageBand, (int First, int Last)[]> _held = [];
        private readonly Dictionary<(int Column, PageBand Band), int?> _from = [];

        // The areas of a sheet are laid out one behind the other, and all of them stand on the same cells.
        private readonly Lazy<ValueBlocks> _blocks = ReferenceEquals(before?.Sheet, sheet) ? before!._blocks : new(() => new ValueBlocks(sheet, merges));
        private double[]? _beforePt;
        private int? _lastStated;

        /// <summary>The sheet whose values these are.</summary>
        private Sheet Sheet => sheet;

        /// <summary>The grid whose columns these are.</summary>
        internal SheetGrid Grid => grid;

        /// <summary>The last column the sheet has a cell or a merged range in, with a value or without.</summary>
        internal int LastStated => _lastStated ??= Math.Max(
            sheet.Rows.Max(static row => row.Cells.Count == 0 ? 0 : row.Cells[^1].Ref.Col1),
            sheet.Merges.Count == 0 ? 0 : sheet.Merges.Max(static merge => merge.To.Col1));

        internal double BeforePt(int column)
        {
            if (_beforePt is null)
            {
                _beforePt = new double[Behind + 1];
                for (int at = 1; at < Behind; at++)
                {
                    _beforePt[at + 1] = _beforePt[at] + CellContentLayout.ColumnWidth(grid, at);
                }
            }

            return _beforePt[column];
        }

        internal int? From(int column, PageBand band, PageAxis rows)
        {
            if (_from.TryGetValue((column, band), out int? known))
            {
                return known;
            }

            // Hidden rows at either end of the page are not on it (measured).
            int top = band.First;
            int last = band.Last;
            while (last > top && !(rows.ExtentPt(last) > 0.0))
            {
                last--;
            }

            while (top < last && !(rows.ExtentPt(top) > 0.0))
            {
                top++;
            }

            if (!_held.TryGetValue(band, out (int First, int Last)[]? held))
            {
                held = Held(top, last);
                _held.Add(band, held);
            }

            // Nor are hidden columns at its head (measured).
            int edge = Shown(column);
            int low = 0;
            int high = held.Length;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (held[middle].Last < edge)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            // A hidden column has no place of its own: what follows it stands there.
            int found = low < held.Length ? Math.Max(held[low].First, edge) : Behind;
            found = found > edge ? Shown(_blocks.Value.From(edge, top, last, found)) : found;
            known = found < Behind ? found : null;
            _from.Add((column, band), known);
            return known;
        }

        // This column, or the first one behind it that shows.
        private int Shown(int column)
        {
            while (column < Behind && !(CellContentLayout.ColumnWidth(grid, column) > 0.0))
            {
                column = CellContentLayout.NextShown(grid, column + 1, step: 1);
            }

            return column;
        }

        // The stretches of columns with a value, from the left to the right.
        private (int First, int Last)[] Held(int top, int last)
        {
            // How many begin in a column, less those that ended before it.
            int[] changes = new int[Behind + 1];
            foreach (CellRange merge in sheet.Merges)
            {
                if (merge.From.Row1 <= last
                    && merge.To.Row1 >= top
                    && RowAt(sheet.Rows, merge.From.Row1) is Row anchored
                    && CenterContinuousRuns.CellAt(anchored, merge.From.Col1) is { } anchor
                    && PrintRegions.HasContent(anchor.Value))
                {
                    changes[merge.From.Col1]++;
                    changes[merge.To.Col1 + 1]--;
                }
            }

            for (int at = ValueBlocks.FirstRowFrom(sheet.Rows, top); at < sheet.Rows.Count && sheet.Rows[at].Index1 <= last; at++)
            {
                Row row = sheet.Rows[at];
                foreach (Cell cell in row.Cells)
                {
                    if (PrintRegions.HasContent(cell.Value) && merges.Covering(row.Index1, cell.Ref.Col1) is null)
                    {
                        changes[cell.Ref.Col1]++;
                        changes[cell.Ref.Col1 + 1]--;
                    }
                }
            }

            List<(int First, int Last)> held = [];
            int open = 0;
            int first = 0;
            for (int column = 1; column <= Behind; column++)
            {
                int before = open;
                open += changes[column];
                if (before == 0 && open > 0)
                {
                    first = column;
                }
                else if (before > 0 && open == 0)
                {
                    held.Add((first, column - 1));
                }
            }

            return [.. held];
        }
    }

    /// <summary>The texts at a slant that run into a band of columns from the cells beside it (§8.6).</summary>
    /// <remarks>
    /// No value stops them, so every one of the row is asked that is near enough. One goes on where the page before it ended,
    /// and one outside the print area runs into it (both measured).
    /// </remarks>
    private void PaintSlantedBeside(
        Sheet sheet,
        Row row,
        PageBand window,
        SheetGrid grid,
        PageAxis columns,
        MergeLayout merges,
        ResolvedPageSetup setup,
        PagePlacement page,
        double rowY,
        double height,
        RowStrip strip,
        EdgesUnderText over,
        ICellFacets facets,
        LeaningCells? leaning,
        List<IrOp> ops)
    {
        if (leaning is null || leaning.Row(row.Index1).IsEmpty)
        {
            return;
        }

        columns.TryLocate(window.First, out double edgeX, out _, out _);
        foreach ((SlantedCell slanted, double xPt) in leaning.Beside(row.Index1, window, grid, Reaches))
        {
            Cell cell = CenterContinuousRuns.CellAt(row, slanted.Column)!;
            int style = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
            CellFormat format = _styles.Resolve(style);
            var site = new CellSite(
                sheet,
                row,
                cell,
                format,
                CellContentLayout.ColumnWidth(grid, slanted.Column),
                height,
                window.First,
                window.Last,
                grid,
                merges.Index,
                setup.Errors,
                PaintLimit: Window(columns, window, edgeX + xPt, strip, rowY),
                Scale: page.ScaleFactor,
                Look: Look(facets.For(sheet, cell.Ref), style, format),
                Leans: slanted.Leans);

            // Laid out once without a record first: a text that ends before the band is not printed here.
            IrRect shown = Window(columns, window, edgeX + xPt, strip, rowY);
            if (Slanted(site) is CellReach reach
                && reach.FromPt < shown.X + shown.W
                && reach.ToPt > shown.X
                && _cells.Layout(site) is { } content)
            {
                Emit(content, page, edgeX + xPt, rowY, setup.BlackAndWhite, ops);
                RunOver(content, cell.Ref, window, columns, edgeX + xPt, over);
            }
        }

        // Once for each cell and not for each page: at one degree a row of high cells stands beside hundreds of them.
        CellReach? Slanted(CellSite site)
        {
            if (!ReferenceEquals(_slantedOf, sheet))
            {
                _slanted.Clear();
                _slantedOf = sheet;
            }

            if (!_slanted.TryGetValue(site.Cell.Ref, out CellReach? reach))
            {
                CellContent? probe = _unrecorded.Layout(site with { PaintLimit = null });
                IrRect? ink = probe?.Ink;
                double from = Math.Max(ink?.X ?? 0.0, probe?.Clip?.X ?? double.NegativeInfinity);
                double to = Math.Min(ink?.X + ink?.W ?? 0.0, probe?.Clip?.X + probe?.Clip?.W ?? double.PositiveInfinity);
                reach = to > from + LayoutConstants.Eps ? new CellReach(from, to) : null;
                _slanted.Add(site.Cell.Ref, reach);
            }

            return reach;
        }

        // Never less than the text goes to the side: twice the lean of the row, for a cell that leans itself, and its lines.
        bool Reaches(SlantedCell slanted, double awayPt)
        {
            Cell cell = CenterContinuousRuns.CellAt(row, slanted.Column)!;
            CellFormat format = _styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns));
            double linePt = LinesEm * _fonts.Of(format.FontId).SizePt / Math.Abs(DegreeTrig.Sin(slanted.Angle));
            int lines = 2;
            if (cell.Value is CellValue.Text text)
            {
                foreach (RichRun run in text.Value.Runs)
                {
                    linePt = Math.Max(linePt, LinesEm * (run.Props?.SizePt ?? 0.0) / Math.Abs(DegreeTrig.Sin(slanted.Angle)));
                    lines += CellContentLayout.WrapApplies(format.Alignment) ? run.Text.Length : 0;
                }
            }

            return Math.Abs(awayPt) < (2.0 * Math.Abs(TurnedFrame.LeanPt(height, slanted.Angle))) + (lines * linePt);
        }
    }

    /// <summary>The nearest cell of a row beside a column that is shown and holds a value.</summary>
    internal static Cell? NearestValue(Row row, int edge, int step, SheetGrid grid)
    {
        IReadOnlyList<Cell> cells = row.Cells;
        for (int at = step < 0 ? FirstCellFrom(row, edge) - 1 : FirstCellFrom(row, edge + 1); at >= 0 && at < cells.Count; at += step)
        {
            if (cells[at].Value is not CellValue.Blank && CellContentLayout.ColumnWidth(grid, cells[at].Ref.Col1) > 0.0)
            {
                return cells[at];
            }
        }

        return null;
    }

    // Where the cells of a row begin that stand in a column or behind it.
    private static int FirstCellFrom(Row row, int column)
    {
        int low = 0;
        int high = row.Cells.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (row.Cells[middle].Ref.Col1 < column)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Whether a text in this alignment runs over its cell on one side (§8.8 step 1).</summary>
    private static bool RunsTowards(CellAlignment alignment, int side) =>
        alignment.TextRotation == 0
        && !alignment.ShrinkToFit
        && !CellContentLayout.WrapApplies(alignment)
        && alignment.Horizontal switch
        {
            HorizontalAlignment.General or HorizontalAlignment.Left => side > 0,
            HorizontalAlignment.Right => side < 0,
            HorizontalAlignment.Center or HorizontalAlignment.CenterContinuous => true,
            _ => false,
        };

    /// <summary>More than the text can be long, without measuring it.</summary>
    private double LongestPt(Sheet sheet, Cell cell, CellValue.Text text, CellFormat format, ICellFacets facets)
    {
        // A format may add characters of its own, the one a rule gives the cell too.
        if (format.NumberFormatId != 0 || facets.For(sheet, cell.Ref).Claim(CfFacet.NumberFormat) is not null)
        {
            return double.MaxValue;
        }

        double sizePt = _fonts.Of(format.FontId).SizePt;
        double longest = 0.0;
        foreach (RichRun run in OneLineText.Of(text.Value).Runs)
        {
            longest += run.Text.Length * WidestEm * Math.Max(sizePt, run.Props?.SizePt ?? 0.0);
        }

        return longest;
    }

    /// <summary>How far a text runs over the right edge of its cell, or for a <paramref name="step"/> of 1 over the left one.</summary>
    private static double OverPt(CellContent? content, int step, double widthPt)
    {
        double over = double.NegativeInfinity;
        foreach (IrTextOp text in (content?.Ops ?? []).OfType<IrTextOp>())
        {
            over = Math.Max(over, step < 0 ? text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt) - widthPt : -text.XPt);
        }

        return over;
    }

    /// <summary>Whether a text shows in the part of it that is painted.</summary>
    private static bool Shows(CellContent content) => content.Clip is IrRect clip
        && clip.W > LayoutConstants.Eps
        && content.Ops.OfType<IrTextOp>().Any(text =>
            text.XPt < clip.X + clip.W - LayoutConstants.Eps
            && text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt) > clip.X + LayoutConstants.Eps);

    /// <summary>§8.9's anchor content over one merged range's union rect, clipped to this page's slice.</summary>
    /// <remarks>
    /// The anchor supplies "content, alignment, wrap, rotation … only", so the site is the anchor's
    /// cell and its row with the <em>union's</em> width and height — which is also how "wrapping
    /// width = union inner width" reaches §8.5 without a second rule. A range whose anchor cell the
    /// sheet does not state has nothing to draw here; its fill and its perimeter borders are layers
    /// 3 and 5 and are drawn from the range either way.
    /// </remarks>
    private void PaintMerge(
        Sheet sheet,
        MergePlacement placement,
        SheetGrid grid,
        MergeLayout merges,
        ResolvedPageSetup setup,
        PagePlacement page,
        PageBand? trimmed,
        ICellFacets facets,
        List<IrOp> ops)
    {
        Row? anchorRow = RowAt(sheet.Rows, placement.Merge.From.Row1);
        Cell? anchor = anchorRow is null ? null : CenterContinuousRuns.CellAt(anchorRow, placement.Merge.From.Col1);
        if (anchorRow is null || anchor is null)
        {
            return;
        }

        int style = StyleTable.StyleIndexFor(anchor, anchorRow, sheet.Columns);
        CellFormat format = _styles.Resolve(style);
        CfTextLook? look = Conditional(
            facets.For(sheet, anchor.Ref),
            style,
            format,
            placement.UnionRect,
            page,
            placement.PaintLimit is IrRect limit
                ? new IrRect(placement.XPt + limit.X, placement.YPt + limit.Y, limit.W, limit.H)
                : null,
            setup.PrintsCellFills,
            ops);
        CellContent? content = _cells.Layout(new CellSite(
            sheet,
            anchorRow,
            anchor,
            format,
            placement.WidthPt,
            placement.HeightPt,
            placement.Merge.From.Col1,
            placement.Merge.To.Col1,
            grid,
            merges.Index,
            setup.Errors,
            placement.Merge,
            placement.PaintLimit,
            trimmed,
            Scale: page.ScaleFactor,
            Look: look));

        if (content is not null)
        {
            Emit(BegunAnew(content, placement, page), page, placement.XPt, placement.YPt, setup.BlackAndWhite, ops);
        }
    }

    /// <summary>
    /// How far left of the paper a filled display may begin until Excel begins it anew: 65,536 pixels of the printer.
    /// </summary>
    private const double FarthestStartPt = 65536 * PrintedGrid.PrinterPixelPt;

    /// <summary>§8.9: a display that its format fills, on a page far from where it begins.</summary>
    /// <remarks>
    /// Excel draws it there once more from the left edge of the page on, every page the same, and what follows the fill is
    /// not to be seen. Only an upright one in a cell that neither wraps nor repeats: every other text keeps its place
    /// (measured, on both sides of the border, at two margins and at half the scale).
    /// </remarks>
    private static CellContent BegunAnew(CellContent content, MergePlacement placement, PagePlacement page) =>
        content.FilledFromPt is double start
        && placement.PaintLimit is IrRect slice
        && page.OriginXPt + (page.ScaleFactor * (placement.XPt + start)) < -FarthestStartPt
            ? content with { Ops = [.. content.Ops.Select(op => Place(op, slice.X - start, 0.0, 1.0))] }
            : content;

    /// <summary>
    /// What a cell's rules do to its text, with the icon they give it drawn on the way: FS-04 §7 puts
    /// the icon under the text.
    /// </summary>
    /// <param name="resolved">What the rules decided for the cell.</param>
    /// <param name="style">The cell's style index.</param>
    /// <param name="format">The format it selects.</param>
    /// <param name="rect">The cell's rectangle in sheet space, or its merged range's.</param>
    /// <param name="page">The page.</param>
    /// <param name="limit">The part of a merged range this page shows, or <see langword="null"/>.</param>
    /// <param name="printsIcons">Whether the sheet prints icons (§5.5). Without one the text stands where it stands beside it.</param>
    /// <param name="ops">The page's layer-6 ops.</param>
    /// <returns>The look, or <see langword="null"/> when the rules change nothing about the text.</returns>
    private CfTextLook? Conditional(
        CfResolvedFacets resolved,
        int style,
        CellFormat format,
        IrRect rect,
        PagePlacement page,
        IrRect? limit,
        bool printsIcons,
        List<IrOp> ops)
    {
        if (resolved.IsEmpty)
        {
            return null;
        }

        double sizePt = _fonts.Of(format.FontId).SizePt;
        if (printsIcons && resolved.Icon is CfIconPlan icon)
        {
            IReadOnlyList<IrOp> glyph = CfCellPaint.Icon(rect, icon, format.Alignment, sizePt);
            if (limit is IrRect clip && glyph.Count > 0)
            {
                glyph = [new IrSaveOp(), new IrClipRectOp(clip), .. glyph, new IrRestoreOp()];
            }

            ops.AddRange(glyph.Select(op => Place(op, page.OriginXPt, page.OriginYPt, page.ScaleFactor)));
        }

        return Look(resolved, style, format);
    }

    /// <summary>What a cell's rules do to its text, and nothing drawn: its icon stands on the page of its cell.</summary>
    private CfTextLook? Look(CfResolvedFacets resolved, int style, CellFormat format) => resolved.IsEmpty
        ? null
        : new CfTextLook(
            CfComposition.Compose(resolved, CfComposition.Base(_styles, style, _regional), _styles, _regional),
            resolved.Claim(CfFacet.FontColor) is not null,
            resolved.Claim(CfFacet.NumberFormat) is not null,
            resolved.SuppressTextOps,
            resolved.Icon is null ? 0.0 : CfIconBox.SidePt(_fonts.Of(format.FontId).SizePt));

    /// <summary>One cell's content through §6.5's translation and §5.3's scale, wrapped per §8.10.</summary>
    private static void Emit(CellContent content, PagePlacement page, double columnX, double rowY, bool isBlack, List<IrOp> into)
    {
        double scale = page.ScaleFactor;
        double originX = page.OriginXPt + (scale * columnX);
        double originY = page.OriginYPt + (scale * rowY);

        if (content.Clip is IrRect clip)
        {
            into.Add(new IrSaveOp());
            into.Add(new IrClipRectOp(new IrRect(
                originX + (scale * clip.X),
                originY + (scale * clip.Y),
                scale * clip.W,
                scale * clip.H)));
        }

        foreach (IrOp op in content.Ops)
        {
            IrOp placed = Place(op, originX, originY, scale);
            into.Add(isBlack ? BlackAndWhite.Ink(placed) : placed);
        }

        if (content.Clip is not null)
        {
            into.Add(new IrRestoreOp());
        }
    }

    /// <summary>A cell-local op at the page: translated, and every length multiplied by §5.3's scale.</summary>
    /// <param name="op">
    /// One op of <see cref="CellContent.Ops"/> — §8.5's <c>text</c>, one of FS-06 §8's decoration
    /// <c>fillRect</c>s, or §8.6 step 5's flattened <c>fillPath</c> — or one of an icon or a sparkline
    /// (FS-04 §5.10, §9.4), which are laid out in sheet space as a cell's text is.
    /// </param>
    /// <param name="originX">The page x the cell rect's left edge sits at.</param>
    /// <param name="originY">The page y its top edge sits at.</param>
    /// <param name="scale">§5.3's <c>s/100</c>.</param>
    /// <returns>The op in page coordinates.</returns>
    /// <remarks>
    /// <para>
    /// <b>The one way text reaches the page's scale, for every layer that draws text.</b> Internal
    /// rather than private because FS-19 §7's text body is the second caller: a shape's body is laid
    /// out in sheet points like a cell's content and is emitted per page like a frame, and
    /// <c>ShapeFramePlan.Paint</c> hands this method the page's <see cref="FrameTransform"/> — whose
    /// own remarks say it is this arithmetic, <c>origin + scale × coordinate</c>. A second spelling
    /// of "every coordinate, font size and glyph advance is multiplied by <c>s/100</c>" would be two
    /// rules free to disagree about one page.
    /// </para>
    /// <para>
    /// At scale 1 the glyph list is shared rather than copied — a multiplication by exactly one
    /// changes no double, so the shared list is the scaled list and a copy would only cost.
    /// </para>
    /// <para>
    /// <b>A rule scales with the run it crosses because both go through here.</b> FS-06 §8's rects
    /// are derived from the run's baseline, advance and size in cell-local sheet space, so §5.3's
    /// "every coordinate, font size and glyph advance is multiplied by <c>s/100</c>" reaches them by
    /// the same multiplication that reaches the glyphs — a fillRect left unscaled beside a scaled
    /// run would sit at the unscaled cell's baseline, which on a 50 % page is half a cell away.
    /// </para>
    /// <para>
    /// A cell emits nothing else: §8.10's <c>save</c>/<c>clipRect</c>/<c>restore</c> are this
    /// method's caller's, and every other layer of §12 is assembled elsewhere.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The op is a kind none of them produces.</exception>
    internal static IrOp Place(IrOp op, double originX, double originY, double scale) => op switch
    {
        IrTextOp text => Place(text, originX, originY, scale),
        IrFillRectOp rect => rect with
        {
            Rect = new IrRect(
                originX + (scale * rect.Rect.X),
                originY + (scale * rect.Rect.Y),
                scale * rect.Rect.W,
                scale * rect.Rect.H),
        },
        IrFillPathOp path => path with { Path = Place(path.Path, originX, originY, scale) },
        IrStrokePathOp stroke => stroke with
        {
            Path = Place(stroke.Path, originX, originY, scale),
            WidthPt = scale * stroke.WidthPt,
            Dash = Place(stroke.Dash, scale),
        },
        IrLineOp line => line with
        {
            X1 = originX + (scale * line.X1),
            Y1 = originY + (scale * line.Y1),
            X2 = originX + (scale * line.X2),
            Y2 = originY + (scale * line.Y2),
            WidthPt = scale * line.WidthPt,
            Dash = Place(line.Dash, scale),
        },
        IrClipRectOp clip => new IrClipRectOp(new IrRect(
            originX + (scale * clip.Rect.X),
            originY + (scale * clip.Rect.Y),
            scale * clip.Rect.W,
            scale * clip.Rect.H)),
        IrSaveOp or IrRestoreOp => op,
        _ => throw new InvalidOperationException(
            $"No layer that lays a cell or a text body out in sheet space draws a {op.Op}."),
    };

    /// <summary>A dash pattern at the page's scale; the list itself where the scale changes nothing.</summary>
    private static IReadOnlyList<double>? Place(IReadOnlyList<double>? dash, double scale) =>
        dash is null || scale == 1.0 ? dash : [.. dash.Select(length => scale * length)];

    /// <summary>
    /// §8.6 step 5's flattened outline at the page — <see cref="Place(IrOp, double, double, double)"/>'s
    /// path arm.
    /// </summary>
    /// <param name="path">The segments in cell-local sheet space.</param>
    /// <param name="originX">The page x the cell rect's left edge sits at.</param>
    /// <param name="originY">The page y its top edge sits at.</param>
    /// <param name="scale">§5.3's <c>s/100</c>.</param>
    /// <returns>The segments in page coordinates.</returns>
    /// <remarks>
    /// <para>
    /// <b>Every argument is a coordinate, which is what makes one loop right for all four commands.</b>
    /// FS-08 §3.1's path language is <c>M</c>, <c>L</c>, <c>C</c> and <c>Z</c> — two, two, six and
    /// zero arguments, all of them points in pt — so a walk in pairs places each of them without a
    /// switch, and a command carrying a length rather than a point would need one. There is none.
    /// </para>
    /// <para>
    /// §5.3's "every coordinate … multiplied by <c>s/100</c>" reaches a turned glyph the same way it
    /// reaches an upright one's advances: the outline was scaled to the run's size in cell-local
    /// space, and the page's scale multiplies that whole geometry. A path left unscaled beside a
    /// scaled run would draw a full-size word inside a half-size cell.
    /// </para>
    /// <para>
    /// At scale 1 with the page at the origin the segments would be unchanged, and they are still
    /// rebuilt: <see cref="IrPathSeg.Args"/> is a mutable array, and handing the page the cell's own
    /// arrays would let one page's placement move another page's copy of a repeated title row.
    /// </para>
    /// </remarks>
    private static IrPathSeg[] Place(
        IReadOnlyList<IrPathSeg> path,
        double originX,
        double originY,
        double scale)
    {
        var placed = new IrPathSeg[path.Count];
        for (int at = 0; at < placed.Length; at++)
        {
            IrPathSeg segment = path[at];
            double[] args = new double[segment.Args.Length];
            for (int arg = 0; arg + 1 < args.Length; arg += 2)
            {
                args[arg] = originX + (scale * segment.Args[arg]);
                args[arg + 1] = originY + (scale * segment.Args[arg + 1]);
            }

            placed[at] = new IrPathSeg(segment.Cmd, args);
        }

        return placed;
    }

    /// <summary>One <c>text</c> op at the page — <see cref="Place(IrOp, double, double, double)"/>'s glyph arm.</summary>
    private static IrTextOp Place(IrTextOp op, double originX, double originY, double scale)
    {
        IReadOnlyList<IrGlyph> glyphs = op.Glyphs;
        if (scale != 1.0)
        {
            var scaled = new IrGlyph[glyphs.Count];
            for (int index = 0; index < scaled.Length; index++)
            {
                IrGlyph glyph = glyphs[index];
                scaled[index] = new IrGlyph(glyph.Gid, scale * glyph.AdvPt, scale * glyph.DxPt, scale * glyph.DyPt);
            }

            glyphs = scaled;
        }

        return op with
        {
            SizePt = scale * op.SizePt,
            XPt = originX + (scale * op.XPt),
            YBaselinePt = originY + (scale * op.YBaselinePt),
            Glyphs = glyphs,
        };
    }

    /// <summary>The <c>row</c> element a sheet states at an index, or <see langword="null"/> — rows ascend by index (FS-01 §4.1).</summary>
    internal static Row? RowAt(IReadOnlyList<Row> rows, int index)
    {
        int low = 0;
        int high = rows.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int at = rows[middle].Index1;
            if (at == index)
            {
                return rows[middle];
            }

            if (at < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }
}
