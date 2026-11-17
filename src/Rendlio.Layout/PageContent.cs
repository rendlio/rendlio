using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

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

    private PageAxis(PageBand[] bands, double[][] offsets, double[][] extents)
    {
        _bands = bands;
        _offsets = offsets;
        _extents = extents;
    }

    /// <summary>The bands of the axis, in draw order: the title band when repeated, then the body.</summary>
    internal IReadOnlyList<PageBand> Bands => _bands;

    /// <summary>Builds the axis for one page.</summary>
    /// <param name="titles">§6.1's title band, when the page repeats it; otherwise <see langword="null"/>.</param>
    /// <param name="body">The page's body slice on this axis.</param>
    /// <param name="extentOf">An entry's §2 width or §3 height in sheet space, hidden entries at zero.</param>
    /// <returns>The axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extentOf"/> is <see langword="null"/>.</exception>
    internal static PageAxis Of(PageBand? titles, PageBand body, Func<int, double> extentOf)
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

        return new PageAxis(bands, offsets, extents);
    }

    /// <summary>Where an entry sits on the page's block, if the page draws it.</summary>
    /// <param name="index">The 1-based column or row.</param>
    /// <param name="offset">The entry's offset from the block's edge, in sheet-space points.</param>
    /// <param name="extent">The entry's extent, in sheet-space points; zero when hidden.</param>
    /// <param name="lastInBand">The last index of the band the entry is in — §8.2's strip edge.</param>
    /// <returns>Whether the page draws the entry at all.</returns>
    internal bool TryLocate(int index, out double offset, out double extent, out int lastInBand)
    {
        for (int at = 0; at < _bands.Length; at++)
        {
            if (_bands[at].Contains(index))
            {
                offset = _offsets[at][index - _bands[at].First];
                extent = _extents[at][index - _bands[at].First];
                lastInBand = _bands[at].Last;
                return true;
            }
        }

        offset = 0.0;
        extent = 0.0;
        lastInBand = 0;
        return false;
    }
}

/// <summary>
/// FS-03 §12's layer 6 for one page — the cell content, row-major over the page slice — and the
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
internal sealed class PageContent
{
    private readonly CellContentLayout _cells;
    private readonly StyleTable _styles;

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
        _cells = new CellContentLayout(
            shaper,
            new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt),
            new CellDisplayFormatter(inputs.Styles, culture, dateSystem, report),
            inputs.Styles,
            report);
    }

    /// <summary>The layer-6 ops of one page, in paint order.</summary>
    /// <param name="sheet">The paginated sheet the page belongs to.</param>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <returns>The ops; empty for a page whose cells draw nothing.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sheet was never laid out (§4.3: no page setup).</exception>
    internal IReadOnlyList<IrOp> Paint(SheetPages sheet, PagePlacement page)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(page);

        ResolvedPageSetup setup = sheet.Setup
            ?? throw new InvalidOperationException("A page exists for a sheet §4.3 never laid out.");
        AreaPages area = sheet.Areas[page.Slice.AreaIndex];
        SheetGrid grid = area.Grid;
        PageSlice slice = page.Slice;

        var columns = PageAxis.Of(
            slice.TitleCols ? sheet.Titles.Columns : null,
            new PageBand(slice.C1, slice.C2),
            column => CellContentLayout.ColumnWidth(grid, column));
        var rows = PageAxis.Of(
            slice.TitleRows ? sheet.Titles.Rows : null,
            new PageBand(slice.R1, slice.R2),
            row => RowHeight(grid, row));

        var merges = new MergeIndex(sheet.Sheet.Merges);
        List<IrOp> ops = [];

        foreach (PageBand band in rows.Bands)
        {
            for (int index = band.First; index <= band.Last; index++)
            {
                Row? row = RowAt(sheet.Sheet.Rows, index);
                if (row is null || !rows.TryLocate(index, out double rowY, out double height, out _) || height <= 0.0)
                {
                    continue;
                }

                foreach (Cell cell in row.Cells)
                {
                    if (!columns.TryLocate(cell.Ref.Col1, out double columnX, out double width, out int lastColumn) || width <= 0.0)
                    {
                        continue;
                    }

                    CellFormat format = _styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Sheet.Columns));
                    CellContent? content = _cells.Layout(new CellSite(
                        sheet.Sheet,
                        row,
                        cell,
                        format,
                        width,
                        height,
                        lastColumn,
                        grid,
                        merges,
                        setup.Errors));

                    if (content is not null)
                    {
                        Emit(content, page, columnX, rowY, ops);
                    }
                }
            }
        }

        return ops;
    }

    /// <summary>One cell's content through §6.5's translation and §5.3's scale, wrapped per §8.10.</summary>
    private static void Emit(CellContent content, PagePlacement page, double columnX, double rowY, List<IrOp> into)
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

        foreach (IrTextOp op in content.Ops)
        {
            into.Add(Place(op, originX, originY, scale));
        }

        if (content.Clip is not null)
        {
            into.Add(new IrRestoreOp());
        }
    }

    /// <summary>A cell-local op at the page: translated, and every length multiplied by §5.3's scale.</summary>
    /// <remarks>
    /// At scale 1 the glyph list is shared rather than copied — a multiplication by exactly one
    /// changes no double, so the shared list is the scaled list and a copy would only cost.
    /// </remarks>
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

    /// <summary>A row's §3 height from the grid, or zero for one the grid does not carry.</summary>
    private static double RowHeight(SheetGrid grid, int row)
    {
        int at = row - grid.Rows[0].Index;
        return at >= 0 && at < grid.Rows.Count ? grid.Rows[at].HeightPt : 0.0;
    }

    /// <summary>The <c>row</c> element a sheet states at an index, or <see langword="null"/> — rows ascend by index (FS-01 §4.1).</summary>
    private static Row? RowAt(IReadOnlyList<Row> rows, int index)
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
