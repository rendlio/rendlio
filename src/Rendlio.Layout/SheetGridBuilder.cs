using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2 and §3: one sheet's model plus its Normal font become a <see cref="SheetGrid"/>.
/// </summary>
/// <remarks>
/// <para>
/// The whole of §2's arithmetic happens here, once per sheet, and nothing downstream sees a stored
/// <c>col/@width</c> again. §3's precedence happens here too; the part of the row model that does
/// <b>not</b> is §3.2's fit, which is <see cref="RowAutoHeight"/>, applied by <see cref="SheetPaginator"/>
/// to every grid this method produces. The grid returned here holds §3.1's heights, which are final only
/// for a row that states <c>@customHeight</c>.
/// </para>
/// <para>
/// <b>Internal.</b> FS-03 §13's published surface is the records and <see cref="ILayoutEngine"/>;
/// a grid producer is a step inside the module, and its consumers are the sibling §4–§6 children in
/// this assembly. The test project reaches it through the same <c>InternalsVisibleTo</c> grant
/// <see cref="LayoutConstants"/> already needs.
/// </para>
/// <para>
/// <b>Pure.</b> A function of (sheet, range, font, size) — no clock, no locale, no randomness
/// (FS-03 §1, FS-00 §3 R4). The two lists come out in index order because
/// <see cref="SheetGrid"/> makes that part of its contract, and the report entries are recorded in
/// that same order so a diagnose report is a function of the input too.
/// </para>
/// </remarks>
internal static class SheetGridBuilder
{
    /// <summary>
    /// Builds the grid for one sheet over one rectangular range.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The range is the caller's</b>, because a <see cref="SheetGrid"/> "may describe a print
    /// area rather than the whole sheet" (<see cref="ColMetric"/>'s own remarks) and choosing it is
    /// §4's job — §4.1's <c>_xlnm.Print_Area</c> or §4.2's used-range trimming, both sibling
    /// children. Every column and row of it is materialised, hidden ones included at zero extent,
    /// because §6.3 step 1 paginates over them.
    /// </para>
    /// <para>
    /// So the cost is the range's area in metrics, and a caller that hands it the whole addressable
    /// sheet gets 16 384 + 1 048 576 of them. That is the caller's decision to make and this is the
    /// place it shows up.
    /// </para>
    /// </remarks>
    /// <param name="sheet">The sheet, as FS-01 §4.1 produced it.</param>
    /// <param name="range">
    /// The inclusive 1-based rectangle to describe. <c>From</c> is its top-left cell and <c>To</c>
    /// its bottom-right; both must be addressable and <c>From</c> must not be past <c>To</c> on
    /// either axis.
    /// </param>
    /// <param name="normalFace">The workbook's resolved grid font (<see cref="NormalFont"/>).</param>
    /// <param name="normalSizePt">The size its record states, in points.</param>
    /// <param name="report">
    /// The accumulator. Every column and row this method resolves is recorded at the moment of
    /// decision (FS-00 §3 R2) — all of it <see cref="FeatureStatus.Rendered"/>, because §2 and §3
    /// state rules and this follows them: neither section defines a W3xxx row, and the two clamps
    /// are silent by specification.
    /// </param>
    /// <returns>The sheet's grid.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="range"/> is not an addressable rectangle, or <paramref name="normalSizePt"/>
    /// is not a finite number above zero.
    /// </exception>
    /// <exception cref="FormatException">The face's bytes cannot be read as an sfnt.</exception>
    internal static SheetGrid Build(
        Sheet sheet,
        CellRange range,
        ResolvedFont normalFace,
        double normalSizePt,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);
        ArgumentNullException.ThrowIfNull(report);
        ValidateRange(range);

        PrintedGrid printed = PrintedGrid.For(normalFace, normalSizePt).On(sheet);
        var location = ReportLocation.ForSheet(sheet.Name);

        // Recorded before the widths that depend on it, and once for the sheet rather than once per
        // column: the MDW is a single decision, and SheetGrid carries it so the fixtures can say which
        // measure was in force.
        report.Add(Features.F_LAY_Mdw, FeatureStatus.Rendered, location);

        double defaultColumnWidthPt = printed.DefaultColumnWidthPt(
            sheet.Format.DefaultColumnWidthChars,
            sheet.Format.BaseColumnWidth);
        report.Add(Features.F_LAY_ColDefault, FeatureStatus.Rendered, location);

        double defaultRowHeightPt = DefaultRowHeightPt(sheet.Format, printed);
        report.Add(Features.F_LAY_RowHeight, FeatureStatus.Rendered, location);

        return new SheetGrid(
            Columns(sheet, range, printed, defaultColumnWidthPt, report),
            Rows(sheet, range, printed, defaultRowHeightPt, report),
            defaultColumnWidthPt,
            defaultRowHeightPt,
            printed.DisplayDigitPx);
    }

    /// <summary>
    /// §3.1's default row height: <c>sheetFormatPr/@defaultRowHeight</c> where <c>@customHeight</c> fixes
    /// it, else one line of the grid font.
    /// </summary>
    /// <remarks>
    /// Without <c>@customHeight</c> Excel does not read the stored number at all: a sheet stating 20 pt and
    /// one stating none open with the same rows. A stated value that is not a finite number of points above
    /// zero becomes zero, because <see cref="RowMetric"/> is never negative, and none is higher than the
    /// 409.5 pt of a stated row: 1000 and 1e300 give that in Excel.
    /// </remarks>
    /// <param name="format">The sheet's <c>sheetFormatPr</c> defaults.</param>
    /// <param name="printed">The workbook's printed grid.</param>
    /// <returns>The default row height in points; finite and never negative.</returns>
    internal static double DefaultRowHeightPt(SheetFormat format, PrintedGrid printed) =>
        format is { CustomHeight: true, DefaultRowHeightPt: double stated }
            ? printed.RowHeightPt(GridMath.ClampStoredHeight(double.IsFinite(stated) ? stated : 0.0))
            : printed.FittedRowHeightPt(printed.DisplayLinePx);

    /// <summary>§2.4, applied to every column of the range in ascending order.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="range">The range being described.</param>
    /// <param name="printed">The workbook's printed grid.</param>
    /// <param name="defaultWidthPt">§2.3's default column width, in points.</param>
    /// <param name="report">The accumulator.</param>
    /// <returns>The column metrics, left→right.</returns>
    private static List<ColMetric> Columns(
        Sheet sheet,
        CellRange range,
        PrintedGrid printed,
        double defaultWidthPt,
        ReportBuilder report)
    {
        List<ColMetric> columns = new(range.To.Col1 - range.From.Col1 + 1);
        ColumnSpan?[] winners = WinningSpans(sheet.Columns, range);

        for (int index = range.From.Col1; index <= range.To.Col1; index++)
        {
            ColumnSpan? span = winners[index - range.From.Col1];
            ColMetric metric = ColumnMetric(index, span, printed, defaultWidthPt);
            columns.Add(metric);

            // The report is this method's and not ColumnMetric's: a grid records a column once per
            // AREA, and the other caller of that arithmetic — SheetColumnWidths, for §3.2 — answers
            // about columns no grid describes and must record nothing at all.
            //
            // Two of §2.4's three branches are occurrences and the third is not: step 4's sheet
            // default was recorded once for the sheet by the caller, and a second entry per column
            // would count the columns that said nothing, which is every column of an ordinary sheet.
            if (metric.Hidden)
            {
                report.Add(Features.F_LAY_ColHidden, FeatureStatus.Rendered, ColumnAt(sheet.Name, range, index));
            }
            else if (span?.WidthChars is not null)
            {
                report.Add(Features.F_LAY_ColWidth, FeatureStatus.Rendered, ColumnAt(sheet.Name, range, index));
            }
        }

        return columns;
    }

    /// <summary>§2.4 steps 2–4 for one column, given the span step 1 chose for it.</summary>
    /// <remarks>
    /// <para>
    /// Step 2's two tests are on what the file <b>states</b>: <c>@hidden</c>, or a width written as
    /// zero. A width that merely converts to zero pixels — a very small one, or one the clamp
    /// floored — is a legitimately zero-width column and not an occurrence of
    /// <c>F-LAY-col-hidden</c>, which is the distinction <see cref="ColMetric"/> carries
    /// <see cref="ColMetric.Hidden"/> beside <see cref="ColMetric.WidthPt"/> for. Outline collapse
    /// needs nothing here: Excel writes <c>hidden="1"</c> on the members of a collapsed group, and
    /// <c>@collapsed</c> marks only the summary column and hides nothing (§2.4's closing paragraph),
    /// which is why the model carries no such flag to read.
    /// </para>
    /// <para>
    /// Step 3 consults neither <c>@customWidth</c> nor <c>@bestFit</c> — both are UI metadata and
    /// change nothing; <see cref="ColumnSpan"/> carries the first and the model carries no second.
    /// </para>
    /// <para>
    /// <b>Extracted so that §2.4 has one spelling.</b> <see cref="SheetColumnWidths"/> answers the
    /// same question for a column outside any one area's grid, which is what FS-03 §3.2's
    /// sheet-level candidate set needs; two copies of these three steps would be free to disagree
    /// about a width that a row height and a page slice are both computed from.
    /// </para>
    /// </remarks>
    /// <param name="index">The column's 1-based number.</param>
    /// <param name="span">The <c>cols/col</c> entry §2.4 step 1 chose, or <see langword="null"/>.</param>
    /// <param name="printed">The workbook's printed grid.</param>
    /// <param name="defaultWidthPt">§2.3's default column width, in points.</param>
    /// <returns>The column's metric.</returns>
    internal static ColMetric ColumnMetric(int index, ColumnSpan? span, PrintedGrid printed, double defaultWidthPt) =>
        ColumnIsHidden(span)
            ? new ColMetric(index, 0.0, Hidden: true)
            : span switch
            {
                { WidthChars: double stated } => new ColMetric(
                    index,
                    printed.ColumnWidthPt(GridMath.ClampStoredWidth(stated)),
                    Hidden: false),
                _ => new ColMetric(index, defaultWidthPt, Hidden: false),
            };

    /// <summary>§2.4 step 2 alone — whether the column the span describes is hidden.</summary>
    /// <remarks>
    /// Split out of <see cref="ColumnMetric"/> so that a caller who needs only the flag does not
    /// have to hold the two grid metrics a width needs. <see cref="PrintRegions"/> is that caller:
    /// FS-03 §4.2's closing rule asks whether the trimmed rectangle has any column left, which is a
    /// question about the file rather than about the Normal font's digits, and it runs before any
    /// grid exists to have measured them. The extraction is the same one
    /// <see cref="SheetColumnWidths"/>' remarks argue for — §2.4 gets one spelling, and a column a
    /// print range was kept for and a column a page slice was cut from cannot disagree.
    /// </remarks>
    /// <param name="span">The <c>cols/col</c> entry §2.4 step 1 chose, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the file states <c>@hidden</c>, a width of zero, or a span without a width: Excel gives
    /// such a column none (measured).
    /// </returns>
    internal static bool ColumnIsHidden(ColumnSpan? span) =>
        span is { Hidden: true } or { WidthChars: null or 0.0 };

    /// <summary>§3.1's two hidden rules for one row of a range — <c>@hidden</c>, and the
    /// <c>zeroHeight</c> bullet for a row the file does not state at all.</summary>
    /// <remarks>
    /// The row half of <see cref="ColumnIsHidden"/>, extracted for the same caller and the same
    /// reason. A stated <c>ht="0"</c> is <b>not</b> hidden: §3.1 gives rows no counterpart to §2.4
    /// step 2's <c>width="0"</c> rule, and the asymmetry is the document's.
    /// </remarks>
    /// <param name="entry">The <c>row</c> element, or <see langword="null"/> when the file states none.</param>
    /// <param name="zeroHeight"><c>sheetFormatPr/@zeroHeight</c>.</param>
    /// <returns><see langword="true"/> when the row has no height at all.</returns>
    internal static bool RowIsHidden(Row? entry, bool zeroHeight) =>
        entry is null ? zeroHeight : entry.Hidden;

    /// <summary>§3.1 and §3.3, applied to every row of the range in ascending order.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="range">The range being described.</param>
    /// <param name="printed">The workbook's printed grid.</param>
    /// <param name="defaultHeightPt">§3.1's default row height, in points.</param>
    /// <param name="report">The accumulator.</param>
    /// <returns>The row metrics, top→bottom.</returns>
    private static List<RowMetric> Rows(
        Sheet sheet,
        CellRange range,
        PrintedGrid printed,
        double defaultHeightPt,
        ReportBuilder report)
    {
        List<RowMetric> rows = new(range.To.Row1 - range.From.Row1 + 1);

        // Sheet.Rows is sparse and ascending (FS-01 §4.1), and the range is walked ascending too,
        // so one forward cursor visits each entry once instead of searching the list per row —
        // which at a million rows is the difference between linear and quadratic.
        int cursor = 0;
        while (cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 < range.From.Row1)
        {
            cursor++;
        }

        for (int index = range.From.Row1; index <= range.To.Row1; index++)
        {
            while (cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 < index)
            {
                cursor++;
            }

            Row? entry = cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 == index
                ? sheet.Rows[cursor]
                : null;

            // Both of §3.1's hidden bullets, in one test (see RowIsHidden): @hidden wins over every
            // height the entry states — and §3.3 is what follows from it — while the zeroHeight
            // bullet is the only rule whose subject is a row that is not in the file at all.
            // @collapsed is not read, for the reason §2.4's closing paragraph gives for columns and
            // extends to rows in the same sentence.
            if (RowIsHidden(entry, sheet.Format.ZeroHeight))
            {
                rows.Add(new RowMetric(index, 0.0, Hidden: true, AutoGrown: false));
                report.Add(Features.F_LAY_RowHidden, FeatureStatus.Rendered, RowAt(sheet.Name, range, index));
                continue;
            }

            if (entry is null)
            {
                // Not zeroHeight, so a row with no entry of its own takes the sheet default —
                // recorded once for the sheet, not once per row.
                rows.Add(new RowMetric(index, defaultHeightPt, Hidden: false, AutoGrown: false));
                continue;
            }

            // @customHeight="1" keeps the stated height; without it §3.2 fits the row and this number is
            // only what stands until then. A row that sets @customHeight but no @ht has no height to keep
            // and falls to the default like any other row that states none.
            double heightPt = entry.HeightPt is double stated
                ? printed.RowHeightPt(GridMath.ClampStoredHeight(stated))
                : defaultHeightPt;

            // A stated ht="0" is NOT hidden. §3.1 gives columns an explicit width="0" → hidden rule
            // (§2.4 step 2) and gives rows no counterpart, so the two axes are asymmetric here and
            // the asymmetry is the document's.
            rows.Add(new RowMetric(index, heightPt, Hidden: false, AutoGrown: false));
            report.Add(Features.F_LAY_RowHeight, FeatureStatus.Rendered, RowAt(sheet.Name, range, index));
        }

        return rows;
    }

    /// <summary>
    /// §2.4 step 1 for the whole range at once: the <c>cols/col</c> entry covering each column,
    /// <b>last</b> in document order when writers overlap ranges.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One stamping pass over the spans in document order, each clipped to the range, with later
    /// spans overwriting earlier ones. That is the tie-break exactly — <c>Sheet.Columns</c> is in
    /// document order (FS-01 §4.1) and that order is the whole of the rule; a span is not narrower
    /// or wider for winning — and it cannot get the direction backwards, because the overwrite
    /// <em>is</em> "last wins".
    /// </para>
    /// <para>
    /// <b>Why a pass rather than a search per column.</b> Searching the span list for each column of
    /// the range costs range-width × spans, and nothing bounds the span count: one <c>col</c> per
    /// column is legal markup, so a full-width sheet described column by column is ~2.7 × 10⁸
    /// comparisons. The row loop above was written with a forward cursor for the same reason and
    /// says so. This is the column side of that argument, landed now because the §4 and §6 children
    /// inherit whatever shape it has.
    /// </para>
    /// <para>
    /// The residual cost is the sum of the <em>clipped</em> span widths, so the ordinary file — where
    /// Excel writes disjoint runs that partition the columns — is linear in the range. Spans that
    /// each cover the whole range still multiply, which is a bound on the markup rather than on the
    /// algorithm and is a resource-limit question (FS-12 §5 caps sheets, merged ranges, styles and
    /// cells, but not <c>cols/col</c> entries).
    /// </para>
    /// </remarks>
    /// <param name="spans">The sheet's <c>cols</c> spans, in document order.</param>
    /// <param name="range">The range being described.</param>
    /// <returns>
    /// One entry per column of the range, in ascending order: the winning span, or
    /// <see langword="null"/> where none covers the column.
    /// </returns>
    internal static ColumnSpan?[] WinningSpans(IReadOnlyList<ColumnSpan> spans, CellRange range)
    {
        var winners = new ColumnSpan?[range.To.Col1 - range.From.Col1 + 1];

        foreach (ColumnSpan span in spans)
        {
            int from = Math.Max(span.Min, range.From.Col1);
            int to = Math.Min(span.Max, range.To.Col1);

            for (int index = from; index <= to; index++)
            {
                winners[index - range.From.Col1] = span;
            }
        }

        return winners;
    }

    /// <summary>
    /// A whole column of the range as a report location — <c>C1:C40</c> for column C of a grid
    /// spanning rows 1 to 40.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A range rather than a single cell, because the fact being reported is about the column and
    /// not about any cell in it, and rather than a bare <c>C:C</c> because the grid may describe a
    /// print area: the rows it names are the rows this metric was computed for.
    /// </para>
    /// <para>
    /// <b>And the sheet, always.</b> A grid location without one reads <c>B1:B3</c> with nothing
    /// saying where — which is the state <see cref="ReportLocation"/>'s own summary says the type
    /// refuses to exist in ("a report entry without a location tells the user nothing actionable"),
    /// and on a multi-sheet workbook two sheets hiding the same column would emit two
    /// indistinguishable retained locations. FS-09 §6 also orders locations ordinally by
    /// <c>(sheet, ref, objectId)</c> with an absent component first, so a sheetless grid entry would
    /// sort ahead of every located entry any other stage records.
    /// </para>
    /// </remarks>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="range">The range being described.</param>
    /// <param name="column">The 1-based column index.</param>
    /// <returns>The location.</returns>
    private static ReportLocation ColumnAt(string sheet, CellRange range, int column) =>
        ReportLocation.ForCell(
            sheet,
            $"{new CellRef(range.From.Row1, column).ToA1()}:{new CellRef(range.To.Row1, column).ToA1()}");

    /// <summary>A whole row of the range as a report location — <c>A5:F5</c>.</summary>
    /// <remarks>Carries the sheet for the reasons <see cref="ColumnAt"/> gives.</remarks>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="range">The range being described.</param>
    /// <param name="row">The 1-based row index.</param>
    /// <returns>The location.</returns>
    private static ReportLocation RowAt(string sheet, CellRange range, int row) =>
        ReportLocation.ForCell(
            sheet,
            $"{new CellRef(row, range.From.Col1).ToA1()}:{new CellRef(row, range.To.Col1).ToA1()}");

    /// <summary>
    /// Rejects a range this method cannot describe: one naming a cell outside FS-01 §4.2's
    /// addressable sheet, or one whose corners are the wrong way round.
    /// </summary>
    /// <remarks>
    /// Loudly rather than by clamping. A caller that passed a transposed rectangle has a defect,
    /// and a silently empty or silently widened grid would move page breaks with nothing recorded
    /// anywhere — the failure mode CONTRIBUTING.md's "no silent approximation" rule is about.
    /// </remarks>
    /// <param name="range">The range.</param>
    private static void ValidateRange(CellRange range)
    {
        if (!range.From.IsAddressable || !range.To.IsAddressable)
        {
            throw new ArgumentOutOfRangeException(
                nameof(range), range, "A grid range must name addressable cells (FS-01 §4.2).");
        }

        if (range.From.Col1 > range.To.Col1 || range.From.Row1 > range.To.Row1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(range), range, "A grid range must run top-left to bottom-right.");
        }
    }
}
