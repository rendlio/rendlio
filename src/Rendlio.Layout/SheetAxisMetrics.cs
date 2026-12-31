using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §14's <c>colX</c> and <c>rowY</c> — the cumulative grid-metric offsets of §2 and §3 over
/// the <b>whole addressable sheet</b>, and the inverse walk that answers which column or row a
/// point lands in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not a <see cref="SheetGrid"/>.</b> A grid is built over a <em>range</em>, and §4's range
/// is what §4.2(e) is being asked to help decide — a drawing anchored below the last cell moves the
/// very rectangle a grid would have to be built over first. So this walks the sheet instead, which
/// is what §14's "cumulative grid-metric offsets" means when the anchor is an
/// <c>xdr:absoluteAnchor</c> hanging off the sheet origin and there is no range in sight.
/// </para>
/// <para>
/// <b>Both of FS-03 ~~OPEN-51~~'s readings are built here, and the caller chooses which.</b> §14 is
/// read twice and the row settled which reading belongs where: the anchor → <em>cell</em> mapping of
/// §4.2(e) takes §3.1's <b>base</b> heights, because it runs before §4 has chosen a range and there
/// is therefore no grid for §3.2 to have measured; the anchor → <em>page</em> mapping of §14's fourth
/// bullet takes the <b>grown</b> ones the paginated grid carries, which is what §14's parenthesis
/// "including auto-grown rows" describes. The two differ by <see cref="For"/>'s last argument alone —
/// omit it for §4.2(e) (<see cref="DrawingAnchorBounds"/>), pass the paginated sheet's grown rows for
/// the page mapping (<see cref="DrawingLayer"/>) — so the section has one implementation and the row's
/// two readings are one argument apart rather than two walks of a sheet.
/// </para>
/// <para>
/// <b>A grown height is a fact about the sheet, which is what makes one set of metrics serve every
/// area.</b> <see cref="RowAutoHeight"/> memoises §3.2's answer per row across a sheet's print areas
/// — its candidate set is "the row's own cells, wherever in the sheet they sit" — so two areas
/// cannot disagree about how tall one <c>row</c> element is, and the overrides below are a map from
/// row index to height rather than a map per area. A row no area's grid carries was never measured
/// and keeps §3.1's base, which is the honest answer for a row §3.2 never ran over.
/// </para>
/// <para>
/// A <c>twoCellAnchor</c> — every frame Excel writes for a picture or a chart it places on the grid
/// — has the same <em>cell</em> coverage under either reading, because its corners name cells
/// outright and no height enters that answer; its <em>rectangle</em> does differ, and that is the
/// half the page mapping spends.
/// </para>
/// <para>
/// <b>Cost.</b> One <see cref="double"/> per addressable column (16 384, a prefix sum built whole)
/// and one run per <em>stated</em> row plus the gaps between them — never one per addressable row,
/// which at 1 048 576 would be an eight-megabyte array for a sheet with three drawings on it. Both
/// are built lazily on first use and only for a sheet that has a frame to place: see
/// <see cref="DrawingAnchorBounds"/>.
/// </para>
/// <para>
/// A pure function of <c>(sheet, mdwPx, defaults)</c>, and it reports nothing: every occurrence
/// §2 and §3 owe is raised by <see cref="SheetGridBuilder"/> over the range that is finally
/// paginated, and raising them again here would double every <c>F-LAY-col-width</c> on a sheet
/// that happens to anchor a picture.
/// </para>
/// </remarks>
internal sealed class SheetAxisMetrics
{
    private readonly double[] _columnOffsets;
    private readonly RowRun[] _rowRuns;
    private readonly double _sheetHeightPt;
    private readonly ExtentEnds _columnEnds;
    private readonly ExtentEnds _rowEnds;
    private readonly PrintedGrid _printed;

    private SheetAxisMetrics(double[] columnOffsets, RowRun[] rowRuns, double sheetHeightPt, PrintedGrid printed)
    {
        _printed = printed;
        _columnOffsets = columnOffsets;
        _rowRuns = rowRuns;
        _sheetHeightPt = sheetHeightPt;
        _columnEnds = ColumnEnds(columnOffsets);
        _rowEnds = RowEnds(rowRuns);
    }

    /// <summary>
    /// Builds the metrics for one sheet: §2.4 for every addressable column, §3.1 and §3.3 for
    /// every addressable row.
    /// </summary>
    /// <param name="sheet">The sheet, as FS-01 §4.1 produced it.</param>
    /// <param name="normalFace">The workbook's resolved grid font (<see cref="NormalFont"/>).</param>
    /// <param name="normalSizePt">The size the Normal font record states, in points.</param>
    /// <param name="grownHeightsPt">
    /// FS-03 ~~OPEN-51~~'s page-mapping reading: the heights §3.2 grew, by 1-based row index, or
    /// <see langword="null"/> for §4.2(e)'s base-height reading. An entry replaces §3.1's ladder for
    /// that row outright — including its hidden arm, which §3.2 never produces an entry for — so a
    /// caller passes the rows the paginated grid marked <c>AutoGrown</c> and nothing else.
    /// </param>
    /// <param name="scalePercent">The scale the sheet is printed at (§5.3), which the edges follow.</param>
    /// <param name="widestColumnPt">The width no column is wider than (§6.6), in points at 100 %.</param>
    /// <returns>The metrics.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The face's bytes cannot be read as an sfnt.</exception>
    internal static SheetAxisMetrics For(
        Sheet sheet,
        ResolvedFont normalFace,
        double normalSizePt,
        IReadOnlyDictionary<int, double>? grownHeightsPt = null,
        int scalePercent = 100,
        double widestColumnPt = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);

        PrintedGrid printed = PrintedGrid.For(normalFace, normalSizePt).On(sheet);
        double defaultColumnWidthPt = printed.DefaultColumnWidthPt(
            sheet.Format.DefaultColumnWidthChars,
            sheet.Format.BaseColumnWidth);
        double defaultRowHeightPt = SheetGridBuilder.DefaultRowHeightPt(sheet.Format, printed);

        return new SheetAxisMetrics(
            ColumnOffsets(sheet, printed, defaultColumnWidthPt, scalePercent, widestColumnPt),
            RowRuns(sheet, printed, defaultRowHeightPt, grownHeightsPt, scalePercent, out double sheetHeightPt),
            sheetHeightPt,
            printed);
    }

    /// <summary>
    /// §14's <c>colX</c>: the distance from the sheet's left edge to the left edge of a column,
    /// in points.
    /// </summary>
    /// <param name="column1">The column, 1-based. Clamped to the addressable range.</param>
    /// <returns>The offset; 0 for column <c>A</c>, and the sheet's full width past <c>XFD</c>.</returns>
    internal double ColumnOffsetPt(int column1) =>
        _columnOffsets[Math.Clamp(column1, 1, CellRef.MaxColumn + 1) - 1];

    /// <summary>§14's <c>rowY</c>: the distance from the sheet's top edge to a row's top, in points.</summary>
    /// <param name="row1">The row, 1-based. Clamped to the addressable range.</param>
    /// <returns>The offset; 0 for row 1, and the sheet's full height past row 1 048 576.</returns>
    internal double RowOffsetPt(int row1)
    {
        int row = Math.Clamp(row1, 1, CellRef.MaxRow + 1);
        if (row > CellRef.MaxRow)
        {
            return _sheetHeightPt;
        }

        RowRun run = _rowRuns[RunAt(row)];
        return run.OffsetPt + ((row - run.First) * run.HeightPt);
    }

    /// <summary>
    /// Where a corner that hangs on a cell ends on the sheet (§4.2(e)): inside its column, and at the column's far edge
    /// where its offset is as wide as the column is on the display, or wider.
    /// </summary>
    /// <param name="corner">The corner.</param>
    /// <returns>The offset in points; metrics at 100 % only.</returns>
    internal double ColumnEndPt(DrawingAnchorCell corner) => EndPt(
        ColumnOffsetPt(corner.Col1), ColumnOffsetPt(corner.Col1 + 1), corner.ColOffsetEmu, _printed.DisplayDigitPx, _printed.PrintedDigitPx);

    /// <summary>The same for the row of the corner.</summary>
    /// <param name="corner">The corner.</param>
    /// <returns>The offset in points.</returns>
    internal double RowEndPt(DrawingAnchorCell corner) => EndPt(
        RowOffsetPt(corner.Row1), RowOffsetPt(corner.Row1 + 1), corner.RowOffsetEmu, _printed.DisplayLinePx, _printed.PrintedLinePx);

    // A file states the offset for the display, where a column has another width than on paper.
    private static double EndPt(double startPt, double endPt, long offsetEmu, int displayPx, int printedPx)
    {
        double cell = Math.Floor(((endPt - startPt) / PrintedGrid.PrinterPixelPt * displayPx / printedPx) + 0.5);
        double offset = Math.Floor((AnchorGeometry.Points(offsetEmu) * PrintedGrid.DisplayDpi / 72.0) + 0.5);
        return offset >= cell ? endPt : Math.Min(startPt + AnchorGeometry.Points(Math.Max(0L, offsetEmu)), endPt);
    }

    /// <summary>
    /// The first column whose own extent reaches past <paramref name="offsetPt"/> — the column a
    /// point at that offset lands in, the one that begins there when it is an edge.
    /// </summary>
    /// <param name="offsetPt">A distance from the sheet's left edge, in points.</param>
    /// <returns>
    /// A 1-based column of non-zero width, or <c>0</c> when no column of the sheet has any width
    /// at all and there is therefore no column for a point to land in.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A hidden column is zero wide, so no offset is ever <em>inside</em> one and this never
    /// returns it: "hidden rows/cols contribute 0" (§14) falls out of the arithmetic rather than
    /// being a case.
    /// </para>
    /// <para>
    /// <b>Which is what the two clamps have to name as well — FS-03 OPEN-52.</b> Past the far edge
    /// of the sheet's width the answer is the last column that has width and not <c>XFD</c>, and
    /// below the near edge the first that has width and not <c>A</c>: a sheet whose trailing
    /// columns are hidden would otherwise put every frame that hangs off it in a column it overlaps
    /// by zero points, which the paragraph above says it covers nothing of. On a sheet whose
    /// columns all have width — every sheet where the two readings differ by anything — the two
    /// clamps are <c>A</c> and <c>XFD</c> exactly as §4.1's are.
    /// </para>
    /// </remarks>
    internal int ColumnAt(double offsetPt)
    {
        if (_columnEnds.First == 0)
        {
            return 0;
        }

        if (offsetPt < 0.0)
        {
            return _columnEnds.First;
        }

        if (offsetPt >= _columnOffsets[CellRef.MaxColumn])
        {
            return _columnEnds.Last;
        }

        // The first boundary strictly greater than the offset; its index is the column whose span
        // [left, right) holds it, because _columnOffsets[i] is column i+1's left edge. The offset
        // is inside the sheet's own width by the arm above, so that boundary exists and the column
        // it names is one with width.
        int low = 1;
        int high = CellRef.MaxColumn;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_columnOffsets[middle] > offsetPt)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    /// <summary>The first row whose own extent reaches past <paramref name="offsetPt"/>.</summary>
    /// <param name="offsetPt">A distance from the sheet's top edge, in points.</param>
    /// <returns>
    /// A 1-based row of non-zero height, or <c>0</c> when no row of the sheet has any height at
    /// all. Both clamps name the outermost row that has height, for the reason
    /// <see cref="ColumnAt"/> gives — a <c>sheetFormatPr/@zeroHeight</c> sheet is the row half of
    /// it, and there an ordinary frame hangs off the bottom of the whole sheet.
    /// </returns>
    internal int RowAt(double offsetPt)
    {
        if (_rowEnds.First == 0)
        {
            return 0;
        }

        if (offsetPt < 0.0)
        {
            return _rowEnds.First;
        }

        if (offsetPt >= _sheetHeightPt)
        {
            return _rowEnds.Last;
        }

        // The run whose [OffsetPt, OffsetPt + extent) holds the offset, then the row inside it.
        // A zero-height run has an empty interval and so is stepped over by the same comparison
        // that places the offset — the row half of "hidden rows/cols contribute 0".
        int low = 0;
        int high = _rowRuns.Length - 1;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            if (_rowRuns[middle].OffsetPt > offsetPt)
            {
                high = middle - 1;
            }
            else
            {
                low = middle;
            }
        }

        RowRun run = _rowRuns[low];
        if (run.HeightPt <= 0.0)
        {
            // Not reachable from the search above — the LAST run at or before the offset is chosen
            // and a zero-height run's successor starts at the same offset, so a zero-height run is
            // only ever chosen when nothing follows it, which the sheet-height arm already took.
            // Kept because the invariant lives in two methods and the arm below divides by this;
            // it answers what that arm would have, so no path returns a row of no height.
            return _rowEnds.Last;
        }

        double inside = (offsetPt - run.OffsetPt) / run.HeightPt;
        int span = run.Last - run.First;
        return inside >= span ? run.Last : run.First + (int)inside;
    }

    /// <summary>
    /// §2.4 for every addressable column, as a prefix sum: entry <c>i</c> is the left edge of
    /// column <c>i + 1</c>, and the last entry is the sheet's full width.
    /// </summary>
    private static double[] ColumnOffsets(
        Sheet sheet, PrintedGrid printed, double defaultWidthPt, int scalePercent, double widestColumnPt)
    {
        ColumnSpan?[] winners = SheetGridBuilder.WinningSpans(
            sheet.Columns,
            new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)));

        double[] offsets = new double[CellRef.MaxColumn + 1];
        double running = 0.0;
        for (int index = 1; index <= CellRef.MaxColumn; index++)
        {
            offsets[index - 1] = running;
            running += Math.Min(
                PrintedGrid.AtScale(
                    SheetGridBuilder.ColumnMetric(index, winners[index - 1], printed, defaultWidthPt).WidthPt,
                    scalePercent),
                widestColumnPt);
        }

        offsets[CellRef.MaxColumn] = running;
        return offsets;
    }

    /// <summary>The first and last column of non-zero width, read off the prefix sum.</summary>
    /// <param name="offsets">The column offsets, as <see cref="ColumnOffsets"/> built them.</param>
    /// <returns>The two columns, or <c>(0, 0)</c> when the sheet has no column of any width.</returns>
    private static ExtentEnds ColumnEnds(double[] offsets)
    {
        int first = 0;
        int last = 0;
        for (int index = 1; index <= CellRef.MaxColumn; index++)
        {
            if (offsets[index] > offsets[index - 1])
            {
                if (first == 0)
                {
                    first = index;
                }

                last = index;
            }
        }

        return new ExtentEnds(first, last);
    }

    /// <summary>The first and last row of non-zero height, read off the runs.</summary>
    /// <param name="runs">The row runs, as <see cref="RowRuns"/> built them.</param>
    /// <returns>The two rows, or <c>(0, 0)</c> when the sheet has no row of any height.</returns>
    private static ExtentEnds RowEnds(RowRun[] runs)
    {
        int first = 0;
        int last = 0;
        foreach (RowRun run in runs)
        {
            if (run.HeightPt > 0.0)
            {
                if (first == 0)
                {
                    first = run.First;
                }

                last = run.Last;
            }
        }

        return new ExtentEnds(first, last);
    }

    /// <summary>
    /// §3.1 and §3.3 for every addressable row, as runs of equal height: one run per stated
    /// <see cref="Row"/> or overridden index, and one per gap between them.
    /// </summary>
    private static RowRun[] RowRuns(
        Sheet sheet,
        PrintedGrid printed,
        double defaultHeightPt,
        IReadOnlyDictionary<int, double>? grownHeightsPt,
        int scalePercent,
        out double sheetHeightPt)
    {
        // §3.1's zeroHeight bullet decides what a row with no entry of its own is: hidden at 0 pt
        // with the flag set, the sheet default without it. A gap run is exactly that case.
        double gapHeightPt = sheet.Format.ZeroHeight ? 0.0 : PrintedGrid.AtScale(defaultHeightPt, scalePercent);

        List<RowRun> runs = new(Math.Max(1, (2 * (sheet.Rows.Count + (grownHeightsPt?.Count ?? 0))) + 1));
        double offset = 0.0;
        int next = 1;

        foreach ((int index1, Row? row) in Breaks(sheet, grownHeightsPt))
        {
            // Sheet.Rows is sparse and ascending (FS-01 §4.1). A duplicate or out-of-order index
            // cannot happen — FS-01 §3 normalises one (W1030) — and is stepped over rather than
            // trusted, because this class is reachable from a hand-built model.
            if (index1 < next || index1 > CellRef.MaxRow)
            {
                continue;
            }

            if (index1 > next)
            {
                runs.Add(new RowRun(next, index1 - 1, gapHeightPt, offset));
                offset += (index1 - next) * gapHeightPt;
            }

            // An override replaces §3.1's whole ladder for the row — OPEN-51's page-mapping
            // reading is "the height the paginated grid carries", and that grid has already run
            // §3.1's precedence and §3.2's growth over it.
            double heightPt = grownHeightsPt is not null && grownHeightsPt.TryGetValue(index1, out double grown)
                ? grown
                : row is { } stated ? PrintedGrid.AtScale(RowHeightPt(stated, printed, defaultHeightPt), scalePercent) : gapHeightPt;

            runs.Add(new RowRun(index1, index1, heightPt, offset));
            offset += heightPt;
            next = index1 + 1;
        }

        if (next <= CellRef.MaxRow)
        {
            runs.Add(new RowRun(next, CellRef.MaxRow, gapHeightPt, offset));
            offset += (CellRef.MaxRow - next + 1) * gapHeightPt;
        }

        sheetHeightPt = offset;
        return [.. runs];
    }

    /// <summary>
    /// The row indices that break a run, ascending, each with the <see cref="Row"/> the sheet
    /// states for it or <see langword="null"/> where the break is an override's alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With no overrides this is <see cref="Sheet.Rows"/> itself, walked exactly as it was before
    /// the parameter existed — so §4.2(e)'s reading is the same arithmetic over the same sequence
    /// and not a new path that happens to agree.
    /// </para>
    /// <para>
    /// With overrides the two sources are merged, because an override on a row the sheet does not
    /// state has to split the gap run it sits in rather than be dropped. §3.2 never produces such an
    /// index — <see cref="RowAutoHeight.Grow"/> skips a row with no entry, so every height it grows
    /// is a stated row's — but a caller handing over a paginated grid's rows wholesale would, and a
    /// silently ignored override is a frame placed at the wrong height with nothing to show for it.
    /// </para>
    /// </remarks>
    private static IEnumerable<(int Index1, Row? Entry)> Breaks(
        Sheet sheet,
        IReadOnlyDictionary<int, double>? grownHeightsPt)
    {
        if (grownHeightsPt is null || grownHeightsPt.Count == 0)
        {
            foreach (Row row in sheet.Rows)
            {
                yield return (row.Index1, row);
            }

            yield break;
        }

        SortedSet<int> indices = [.. grownHeightsPt.Keys];
        foreach (Row row in sheet.Rows)
        {
            indices.Add(row.Index1);
        }

        // One forward cursor over the ascending Sheet.Rows rather than a search per index — the
        // same walk RowAutoHeight.Grow makes, and for the same reason.
        int cursor = 0;
        foreach (int index1 in indices)
        {
            while (cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 < index1)
            {
                cursor++;
            }

            yield return (
                index1,
                cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 == index1 ? sheet.Rows[cursor] : null);
        }
    }

    /// <summary>
    /// §3.1 for one stated row — the same ladder <see cref="SheetGridBuilder"/> applies, minus
    /// §3.2's growth and minus the occurrences, which that builder owns.
    /// </summary>
    private static double RowHeightPt(Row row, PrintedGrid printed, double defaultHeightPt) => row switch
    {
        // @hidden wins over every height the entry states (§3.1, §3.3).
        { Hidden: true } => 0.0,

        // A row that sets @customHeight but no @ht has no height to use exactly and falls to the
        // default, exactly as it does in the grid builder. A stated ht="0" is NOT hidden — §3.1
        // gives rows no counterpart to §2.4's width="0" rule.
        { HeightPt: double stated } => printed.RowHeightPt(GridMath.ClampStoredHeight(stated)),
        _ => defaultHeightPt,
    };

    private int RunAt(int row1)
    {
        int low = 0;
        int high = _rowRuns.Length - 1;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            if (_rowRuns[middle].First > row1)
            {
                high = middle - 1;
            }
            else
            {
                low = middle;
            }
        }

        return low;
    }

    /// <summary>
    /// The outermost entries of one axis that have any extent — what <see cref="ColumnAt"/>'s and
    /// <see cref="RowAt"/>'s clamps name (FS-03 OPEN-52).
    /// </summary>
    /// <param name="First">The first entry of non-zero extent, 1-based; 0 when the axis has none.</param>
    /// <param name="Last">The last entry of non-zero extent, 1-based; 0 when the axis has none.</param>
    private readonly record struct ExtentEnds(int First, int Last);

    /// <summary>A maximal block of consecutive rows sharing one height.</summary>
    /// <param name="First">The first row of the run, 1-based.</param>
    /// <param name="Last">The last row of the run, inclusive.</param>
    /// <param name="HeightPt">The height every row of the run has, in points.</param>
    /// <param name="OffsetPt">The distance from the sheet's top edge to <paramref name="First"/>'s top.</param>
    private readonly record struct RowRun(int First, int Last, double HeightPt, double OffsetPt);
}
