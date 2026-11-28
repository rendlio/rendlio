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
/// <b>It is §3.1's base heights, not §3.2's grown ones</b>, and that is a stated deviation rather
/// than an oversight: §3.2's auto-height measures the cells of a grid that does not exist yet, and
/// §14's parenthesis "including auto-grown rows" describes the rectangle a <em>renderer</em> will
/// paint, after §4 has chosen a range and §3.2 has run over it. The one consumer here is §4.2(e),
/// which asks only which cells a rectangle covers. FS-03 <b>OPEN-51</b> carries the question and
/// the two readings; a <c>twoCellAnchor</c> — every frame Excel writes for a picture or a chart it
/// places on the grid — is unaffected either way, because its corners name cells outright and no
/// height enters the answer.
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

    private SheetAxisMetrics(double[] columnOffsets, RowRun[] rowRuns, double sheetHeightPt)
    {
        _columnOffsets = columnOffsets;
        _rowRuns = rowRuns;
        _sheetHeightPt = sheetHeightPt;
    }

    /// <summary>
    /// Builds the metrics for one sheet: §2.4 for every addressable column, §3.1 and §3.3 for
    /// every addressable row.
    /// </summary>
    /// <param name="sheet">The sheet, as FS-01 §4.1 produced it.</param>
    /// <param name="normalFace">The Normal cell style's resolved font (see <see cref="SheetGridBuilder.MeasureMdw"/>).</param>
    /// <param name="normalSizePt">The size the Normal font record states, in points.</param>
    /// <returns>The metrics.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The face's bytes cannot be read as an sfnt.</exception>
    internal static SheetAxisMetrics For(Sheet sheet, ResolvedFont normalFace, double normalSizePt)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);

        int mdwPx = SheetGridBuilder.MeasureMdw(normalFace, normalSizePt);
        double defaultColumnWidthPt = GridMath.PointsFromPixels(GridMath.DefaultColumnWidthPx(
            sheet.Format.DefaultColumnWidthChars,
            sheet.Format.BaseColumnWidth,
            mdwPx));
        double defaultRowHeightPt = SheetGridBuilder.DefaultRowHeightPt(
            sheet.Format,
            normalFace,
            normalSizePt);

        return new SheetAxisMetrics(
            ColumnOffsets(sheet, mdwPx, defaultColumnWidthPt),
            RowRuns(sheet, defaultRowHeightPt, out double sheetHeightPt),
            sheetHeightPt);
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
    /// The first column whose own extent reaches past <paramref name="offsetPt"/> — the column a
    /// point at that offset lands in, under the half-open reading FS-03 <b>OPEN-49</b> records.
    /// </summary>
    /// <param name="offsetPt">A distance from the sheet's left edge, in points.</param>
    /// <returns>A 1-based column, clamped to <see cref="CellRef.MaxColumn"/>.</returns>
    /// <remarks>
    /// A hidden column is zero wide, so no offset is ever <em>inside</em> one and this never
    /// returns it: "hidden rows/cols contribute 0" (§14) falls out of the arithmetic rather than
    /// being a case.
    /// </remarks>
    internal int ColumnAt(double offsetPt)
    {
        if (offsetPt < 0.0)
        {
            return 1;
        }

        // The first boundary strictly greater than the offset; its index is the column whose span
        // [left, right) holds it, because _columnOffsets[i] is column i+1's left edge.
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
    /// <returns>A 1-based row, clamped to <see cref="CellRef.MaxRow"/>.</returns>
    internal int RowAt(double offsetPt)
    {
        if (offsetPt < 0.0)
        {
            return 1;
        }

        if (offsetPt >= _sheetHeightPt)
        {
            return CellRef.MaxRow;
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
            // Kept because the invariant lives in two methods and the arm below divides by this.
            return run.First;
        }

        double inside = (offsetPt - run.OffsetPt) / run.HeightPt;
        int span = run.Last - run.First;
        return inside >= span ? run.Last : run.First + (int)inside;
    }

    /// <summary>
    /// §2.4 for every addressable column, as a prefix sum: entry <c>i</c> is the left edge of
    /// column <c>i + 1</c>, and the last entry is the sheet's full width.
    /// </summary>
    private static double[] ColumnOffsets(Sheet sheet, int mdwPx, double defaultWidthPt)
    {
        ColumnSpan?[] winners = SheetGridBuilder.WinningSpans(
            sheet.Columns,
            new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)));

        double[] offsets = new double[CellRef.MaxColumn + 1];
        double running = 0.0;
        for (int index = 1; index <= CellRef.MaxColumn; index++)
        {
            offsets[index - 1] = running;
            running += SheetGridBuilder.ColumnMetric(index, winners[index - 1], mdwPx, defaultWidthPt).WidthPt;
        }

        offsets[CellRef.MaxColumn] = running;
        return offsets;
    }

    /// <summary>
    /// §3.1 and §3.3 for every addressable row, as runs of equal height: one run per stated
    /// <see cref="Row"/> and one per gap between them.
    /// </summary>
    private static RowRun[] RowRuns(Sheet sheet, double defaultHeightPt, out double sheetHeightPt)
    {
        // §3.1's zeroHeight bullet decides what a row with no entry of its own is: hidden at 0 pt
        // with the flag set, the sheet default without it. A gap run is exactly that case.
        double gapHeightPt = sheet.Format.ZeroHeight ? 0.0 : defaultHeightPt;

        List<RowRun> runs = new(Math.Max(1, (2 * sheet.Rows.Count) + 1));
        double offset = 0.0;
        int next = 1;

        foreach (Row row in sheet.Rows)
        {
            // Sheet.Rows is sparse and ascending (FS-01 §4.1). A duplicate or out-of-order index
            // cannot happen — FS-01 §3 normalises one (W1030) — and is stepped over rather than
            // trusted, because this class is reachable from a hand-built model.
            if (row.Index1 < next || row.Index1 > CellRef.MaxRow)
            {
                continue;
            }

            if (row.Index1 > next)
            {
                runs.Add(new RowRun(next, row.Index1 - 1, gapHeightPt, offset));
                offset += (row.Index1 - next) * gapHeightPt;
            }

            double heightPt = RowHeightPt(row, defaultHeightPt);
            runs.Add(new RowRun(row.Index1, row.Index1, heightPt, offset));
            offset += heightPt;
            next = row.Index1 + 1;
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
    /// §3.1 for one stated row — the same ladder <see cref="SheetGridBuilder"/> applies, minus
    /// §3.2's growth and minus the occurrences, which that builder owns.
    /// </summary>
    private static double RowHeightPt(Row row, double defaultHeightPt) => row switch
    {
        // @hidden wins over every height the entry states (§3.1, §3.3).
        { Hidden: true } => 0.0,

        // A row that sets @customHeight but no @ht has no height to use exactly and falls to the
        // default, exactly as it does in the grid builder. A stated ht="0" is NOT hidden — §3.1
        // gives rows no counterpart to §2.4's width="0" rule.
        { HeightPt: double stated } => GridMath.ClampStoredHeight(stated),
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

    /// <summary>A maximal block of consecutive rows sharing one height.</summary>
    /// <param name="First">The first row of the run, 1-based.</param>
    /// <param name="Last">The last row of the run, inclusive.</param>
    /// <param name="HeightPt">The height every row of the run has, in points.</param>
    /// <param name="OffsetPt">The distance from the sheet's top edge to <paramref name="First"/>'s top.</param>
    private readonly record struct RowRun(int First, int Last, double HeightPt, double OffsetPt);
}
