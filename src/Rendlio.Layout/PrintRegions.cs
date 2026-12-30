using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Which of FS-03 §4's rules produced a sheet's print rectangles — the one fact about them that
/// their coordinates cannot state.
/// </summary>
/// <remarks>
/// It is not decoration: §4.1's areas are <b>never trimmed</b> and §4.2's rectangle ends at the last
/// significant cell, so two runs that happen to agree on the coordinates still did different things,
/// and only this says which. §6.1's print titles and §6.4's page order are both stated per area,
/// so the child that paginates reads it too.
/// </remarks>
internal enum PrintRegionSource
{
    /// <summary>
    /// Nothing is printed: a sheet with no significant cell (§4.2), or one this milestone does not
    /// render at all (§4.3). The default, so a value that was never assigned means "no pages"
    /// rather than a page of something.
    /// </summary>
    None,

    /// <summary>
    /// §4.1 — the sheet's <c>_xlnm.Print_Area</c>, clamped and otherwise verbatim. Several
    /// rectangles is a union the name declared, each paginated separately in the order listed.
    /// </summary>
    PrintArea,

    /// <summary>
    /// §4.2 — one rectangle, from <c>A1</c> to the last row and the last column that hold a significant
    /// cell. Also what §4.1's W3006 path falls back to.
    /// </summary>
    UsedRange,
}

/// <summary>
/// What FS-03 §4 decides for one sheet: the ordered rectangles the pagination of §6 runs over, or
/// none.
/// </summary>
/// <param name="Areas">
/// The rectangles, in the order §4.1's name listed them — §6.4 concatenates their pages in this
/// order, so it is part of the output and not an implementation detail. Exactly one entry for a
/// §4.2 used range, and empty for a sheet that prints nothing.
/// </param>
/// <param name="Source">Which of §4's rules produced them.</param>
internal sealed record SheetPrintRegions(IReadOnlyList<CellRange> Areas, PrintRegionSource Source)
{
    /// <summary>
    /// A sheet that contributes no pages — §4.2's "no significant cells" and §4.3's chartsheet.
    /// </summary>
    internal static SheetPrintRegions None { get; } = new([], PrintRegionSource.None);

    /// <summary>
    /// Whether the sheet contributes pages — FS-09's <c>sheets[].printed</c> and FS-03 §13's
    /// <see cref="SheetPageMap.Printed"/>.
    /// </summary>
    /// <remarks>
    /// Derived rather than stored, so the two can never disagree. Every rectangle covers at least
    /// one cell, so a non-empty <see cref="Areas"/> paginates to at least one page — including an
    /// explicit area over an empty block, which §4.1 prints as blank pages on purpose.
    /// </remarks>
    internal bool Printed => Areas.Count > 0;
}

/// <summary>
/// FS-03 §4 — "What gets printed": per sheet, the ordered list of print rectangles, decided before
/// anything is paginated.
/// </summary>
/// <remarks>
/// <para>
/// A pure function of its arguments (FS-03 §1): no clock, no locale, no randomness, and the model
/// is walked in its own stored order — rows ascending, cells ascending within a row, merges and
/// print-area rectangles in document order — so the result is the same on every run and every host.
/// </para>
/// <para>
/// <b>It takes the style table as an argument rather than reading it off the model.</b> §4.2(b) is
/// stated over a resolved <c>@s</c>, and <c>WorkbookModel</c> does not carry a
/// <see cref="StyleTable"/> yet — FS-01 §4.1 lists the member and the model omits it "until the
/// styles front lands them", deliberately, rather than stubbing a type every consumer would then
/// compile against. Passing it in is what lets this child land now and costs the caller one
/// argument when it arrives.
/// </para>
/// </remarks>
internal static class PrintRegions
{
    /// <summary>The detail beside a <c>F-LAY-print-area</c> occurrence that fell back (§4.1).</summary>
    internal const string PrintAreaFallbackDetail =
        "The sheet's print area could not be read; its used range was printed instead.";

    /// <summary>
    /// Decides what one sheet prints (§4.1, §4.2, §4.3).
    /// </summary>
    /// <param name="sheet">The sheet, as FS-10's selection handed it over.</param>
    /// <param name="definedNames">
    /// The workbook's defined names (<c>WorkbookModel.DefinedNames</c>). Resolved through
    /// <see cref="PrintNames.For"/>, which is FS-01 §4.6's own reader — nothing here re-parses a
    /// reference union.
    /// </param>
    /// <param name="styles">The workbook's style tables, for §4.2(b)'s fills and borders.</param>
    /// <param name="drawings">
    /// §4.2(e)'s drawing contribution: <see cref="DrawingAnchorBounds"/> over FS-03 §14, or
    /// <see cref="NoDrawingFacets.Instance"/> for a caller with no grid metrics to resolve an
    /// anchor against.
    /// </param>
    /// <param name="report">The accumulator, written to at the moment each decision is made.</param>
    /// <param name="printRanges">
    /// FS-10 §2's <c>--range</c> for the run, already parsed (<c>RenderOptions.PrintRanges</c>).
    /// <see langword="null"/> or empty is a run that passed none.
    /// </param>
    /// <param name="reach">
    /// §4.2(f): how far the texts of the sheet run (<see cref="TextReach"/>). <see langword="null"/> for a caller
    /// with no fonts, to whom every text stays in its cell.
    /// </param>
    /// <returns>The sheet's print rectangles, or <see cref="SheetPrintRegions.None"/>.</returns>
    /// <exception cref="ArgumentNullException">Any non-optional argument is <see langword="null"/>.</exception>
    internal static SheetPrintRegions For(
        Sheet sheet,
        IReadOnlyList<DefinedName> definedNames,
        StyleTable styles,
        IDrawingFacets drawings,
        ReportBuilder report,
        IReadOnlyList<NameArea>? printRanges = null,
        ITextReach? reach = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(definedNames);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(drawings);
        ArgumentNullException.ThrowIfNull(report);

        reach ??= NoTextReach.Instance;
        if (sheet.Kind != SheetKind.Worksheet)
        {
            // §4.3 at M1. A chartsheet's one full page of chart is M1S, so it contributes none
            // here; a dialog or macro sheet reaches this only out of contract, because §4.3 takes
            // the sheet list from FS-10 and its default is "all visible worksheets". Zero pages and
            // `printed=false` is the whole of §4's answer for all three kinds.
            //
            // Nothing is reported, deliberately. FS-01 §4.9 owns the flag for every one of the
            // three and has already raised it against this very selection — Rendlio.Ooxml's
            // UnrenderedSheets records (F-LAY-chartsheet, unsupported) at ReportLocation.ForSheet
            // for a chartsheet that is IN the print selection, which is exactly the set of
            // chartsheets that reach this method. A second occurrence under the same id, status and
            // location would not be additive: ReportBuilder's feature accumulator does not dedupe,
            // so the sheet would publish `"count": 2` naming itself twice, and a detail written
            // here would be dropped anyway because the first non-null one wins and the parse stage
            // records first. §4.3's honest flag for G1 criterion 2 is that occurrence.
            //
            // No W3021 either: its template is §4.2's claim about a worksheet's contents, not about
            // a sheet that has no cells to have.
            return SheetPrintRegions.None;
        }

        if (Overrides(printRanges, sheet) is { Count: > 0 } overridden)
        {
            // §4.1's first bullet as FS-10 §2's --range amends it: the flag REPLACES this sheet's
            // print area for the run. The stored _xlnm.Print_Area is not read at all — not unioned
            // with the override, and not consulted when the override covers nothing — which is the
            // only reading under which the flag can print a region the file's own area excludes.
            //
            // So W3006 cannot fire for an overridden sheet either, and that is right rather than an
            // omission: the warning says "print area '{0}' invalid; used range substituted", and no
            // used range was substituted here. A sheet whose stored area is unreadable and whose
            // override is fine printed exactly what was asked for, and had nothing approximated.
            //
            // Through ExplicitAreas, so the override goes through the same clamp, the same
            // no-trimming rule and the same F-LAY-print-area `rendered` occurrence per rectangle as
            // a stored area does — one implementation of §4.1, reached by two routes.
            return ExplicitAreas(sheet, overridden, styles, reach, drawings, report);
        }

        var names = PrintNames.For(definedNames, sheet.Index);

        if (names.AreaUnresolved)
        {
            // §4.1: "Unresolvable/#REF!/malformed value → W3006, fall back to §4.2". Which of the
            // two states the sheet is in is PrintNames' to say — FS-01 §4.6 carries the flag for
            // exactly this — and only the {ref} hole is read back off the name list, because
            // PrintNames carries the areas a name produced and not the text they came from.
            Warn(
                report,
                LayoutWarnings.InvalidPrintArea,
                [DeclaredPrintAreaText(definedNames, sheet.Index)],
                ReportLocation.ForSheet(sheet.Name));

            // FS-03 states no status for this row, so it is FS-09 §3's definitions applied to what
            // happened: the sheet still prints, over a rectangle the file did not ask for, and the
            // detail says which — `approximated`. It changes no exit code (the warning above
            // already reaches 1); what it changes is that F-LAY-print-area is not silent on a sheet
            // where the print area decided something.
            report.Add(
                Features.F_LAY_PrintArea,
                FeatureStatus.Approximated,
                ReportLocation.ForSheet(sheet.Name),
                PrintAreaFallbackDetail);
        }
        else if (names.Area.Count > 0)
        {
            return ExplicitAreas(sheet, names.Area, styles, reach, drawings, report);
        }

        return UsedRange(sheet, styles, reach, drawings, report);
    }

    /// <summary>
    /// The <c>--range</c> entries that name this sheet, in the order the command line wrote them.
    /// </summary>
    /// <param name="printRanges">The run's overrides, or <see langword="null"/> when it passed none.</param>
    /// <param name="sheet">The sheet being decided.</param>
    /// <returns>Its overrides, or an empty list.</returns>
    /// <remarks>
    /// <para>
    /// <b><see cref="NameArea.Sheet"/> is the selector here, and FS-03 <b>OPEN-21</b> does not reach
    /// this list.</b> That row is about a <em>stored</em> <c>_xlnm.Print_Area</c>, which is already
    /// bound to its sheet by <c>@localSheetId</c> — so its qualifier is redundant and is ignored. A
    /// <c>--range</c> entry has no other binding at all: the qualifier is the whole of what says
    /// which sheet it is for, and ignoring it would apply every override to every sheet.
    /// </para>
    /// <para>
    /// Matched ordinally, which is FS-10 §2's "exact, case-sensitive" for <c>--sheets</c> applied to
    /// the flag beside it — one matching rule for the two places a command line names a sheet. An
    /// entry naming no sheet of the workbook never reaches here: FS-10 §2 refuses that run with
    /// exit 3 before LAYOUT, so a name that matches nothing here would be a host that skipped the
    /// check, and the sheet then paginates over its own print area rather than over an invented
    /// rectangle.
    /// </para>
    /// </remarks>
    private static List<NameArea> Overrides(IReadOnlyList<NameArea>? printRanges, Sheet sheet)
    {
        if (printRanges is null || printRanges.Count == 0)
        {
            return [];
        }

        List<NameArea> mine = [];
        foreach (NameArea range in printRanges)
        {
            if (string.Equals(range.Sheet, sheet.Name, StringComparison.Ordinal))
            {
                mine.Add(range);
            }
        }

        return mine;
    }

    /// <summary>
    /// §4.1 — the sheet's own print area, clamped, whole-axis members ended where their content ends, in the
    /// order the name listed.
    /// </summary>
    private static SheetPrintRegions ExplicitAreas(
        Sheet sheet,
        IReadOnlyList<NameArea> declared,
        StyleTable styles,
        ITextReach reach,
        IDrawingFacets drawings,
        ReportBuilder report)
    {
        // Built at most once and only when a whole-axis member asks: a name of ordinary rectangles
        // — which is most of them — walks the sheet's rows not at all, and T18's union of 2 500
        // whole-column members walks them once rather than 2 500 times.
        BandEnds? ends = null;

        List<CellRange> areas = new(declared.Count);
        foreach (NameArea area in declared)
        {
            // "Ranges are clamped to sheet limits (XFD / 1048576)." FS-01 §4.6 already applies the
            // clamp when it builds a NameArea — a row range spans columns 1..16 384 and a column
            // range rows 1..1 048 576 — so this is idempotent for every area a parse produces. It
            // is here because §4.1 asks this module for it, and because a NameArea can also be
            // constructed by a caller that is not the parser.
            //
            // Nothing else is done to a *rectangle*: "Explicit print areas are not trimmed", so an
            // area over empty cells keeps its full extent and pages out blank, and a union that
            // repeats or overlaps a rectangle keeps both — §4.1 paginates each separately.
            //
            // FS-03 OPEN-21 — NameArea.Sheet is not read. FS-01 §4.6 parses the sheet qualifier and
            // declines to match it ("resolution belongs to the module that consumes the name",
            // DefinedName's own doc comment), and this is that module; §4.1 selects the name by
            // @localSheetId and states nothing about a ref that then names a different sheet. The
            // reading implemented is that the qualifier is ignored, so 'Other'!$A$1:$B$2 on this
            // sheet's Print_Area is applied to this sheet's grid — which prints something rather
            // than nothing, and is the only arm that needs no rule §4.1 does not state. The row's
            // discovery task is in FS-03's Open-decisions table.
            CellRange clamped = Clamp(area.Range);

            if (area.Kind is not (NameAreaKind.ColumnRange or NameAreaKind.RowRange))
            {
                areas.Add(clamped);
                report.Add(
                    Features.F_LAY_PrintArea,
                    FeatureStatus.Rendered,
                    ReportLocation.ForCell(sheet.Name, Describe(clamped)));
                continue;
            }

            // §4.1's whole-axis rule. `$A:$H` states eight columns and no rows at all, and FS-01 §4.6
            // filled the silence with the grid's own height. Excel prints such an area from row 1 to the
            // last cell that counts in those eight columns, and all eight columns of it, empty ones too.
            ends ??= new BandEnds(sheet, styles, reach, drawings);
            if (ends.Trim(clamped, area.Kind) is not CellRange kept)
            {
                // Nothing in those columns counts: the member prints nothing, in Excel as here.
                report.Add(
                    Features.F_LAY_PrintArea,
                    FeatureStatus.Rendered,
                    ReportLocation.ForSheet(sheet.Name));
                continue;
            }

            areas.Add(kept);
            report.Add(
                Features.F_LAY_PrintArea,
                FeatureStatus.Rendered,
                ReportLocation.ForCell(sheet.Name, Describe(kept)));
        }

        if (areas.Count == 0)
        {
            // Every member was a whole-axis one with nothing in it. The sheet prints nothing, which is the
            // state W3021 already describes. One warning for the sheet however many members produced it.
            Warn(
                report,
                LayoutWarnings.SheetHasNoPrintableContent,
                [sheet.Name],
                ReportLocation.ForSheet(sheet.Name));
        }

        return new SheetPrintRegions(areas, PrintRegionSource.PrintArea);
    }

    /// <summary>§4.1's whole-axis members: where the content of a band of whole columns or whole rows ends.</summary>
    /// <remarks>
    /// The same cells, merged ranges and frames count as in §4.2, but only those that stand in the band: a
    /// value further down in another column adds no row, and a band that nothing stands in prints nothing. A
    /// band of rows is as wide as its texts run. The band itself is what the name says and is not trimmed. All
    /// measured (build 16.0.20625).
    /// </remarks>
    private sealed class BandEnds(Sheet sheet, StyleTable styles, ITextReach reach, IDrawingFacets drawings)
    {
        private readonly int[] _shown = NextShownColumn(sheet);
        private List<CellRange>? _blocks;
        private int[]? _lastRow;
        private int[]? _lastColumn;

        /// <summary>The member with its open axis ended, or <see langword="null"/> when nothing stands in it.</summary>
        internal CellRange? Trim(CellRange area, NameAreaKind kind)
        {
            bool columns = kind == NameAreaKind.ColumnRange;
            int from = columns ? area.From.Col1 : area.From.Row1;
            int to = columns ? area.To.Col1 : area.To.Row1;
            int[] last = columns
                ? _lastRow ??= Last(ShownCells(sheet, styles, _shown), CellRef.MaxColumn, static cell => (cell.Col1, cell.Row1))
                : _lastColumn ??= Last(
                    ShownCells(sheet, styles, _shown).Concat(ReachedCells(sheet, _shown, reach)),
                    CellRef.MaxRow,
                    static cell => (cell.Row1, cell.Col1));

            int end = 0;
            for (int at = from; at <= to; at++)
            {
                end = Math.Max(end, last[at]);
            }

            foreach (CellRange block in _blocks ??= [.. ShownBlocks(sheet, _shown, drawings)])
            {
                (int first, int past, int far) = columns
                    ? (block.From.Col1, block.To.Col1, block.To.Row1)
                    : (block.From.Row1, block.To.Row1, block.To.Col1);
                if (first <= to && past >= from)
                {
                    end = Math.Max(end, far);
                }
            }

            return end == 0
                ? null
                : new CellRange(area.From, columns ? new CellRef(end, area.To.Col1) : new CellRef(area.To.Row1, end));
        }

        /// <summary>For every line of one axis, how far along the other its last cell that counts stands.</summary>
        private static int[] Last(IEnumerable<CellRef> cells, int lines, Func<CellRef, (int Line, int Along)> split)
        {
            int[] last = new int[lines + 1];
            foreach (CellRef cell in cells)
            {
                (int line, int along) = split(cell);
                last[line] = Math.Max(last[line], along);
            }

            return last;
        }
    }

    /// <summary>§4.2 — the block from <c>A1</c> to the sheet's last significant row and column.</summary>
    /// <remarks>
    /// Excel's automatic range begins at <c>A1</c> however far down and to the right the first cell is: a
    /// value alone in <c>D4</c> prints three rows and three columns into the page, a sheet fitted to one page
    /// is scaled over the empty part too, and a centred one is centred with it. A sheet that runs from right
    /// to left and one that holds nothing but a picture begin there as well. What stands in a hidden row or
    /// column counts for nothing: the range ends before it, and a sheet that holds nothing else prints no page,
    /// however many visible empty rows it has. Conditional formatting does not move the end: a rule that fills
    /// <c>A1:H9</c> round a value in <c>D4</c> is printed over <c>A1:D4</c> (all measured, build 16.0.20625).
    /// </remarks>
    private static SheetPrintRegions UsedRange(
        Sheet sheet,
        StyleTable styles,
        ITextReach reach,
        IDrawingFacets drawings,
        ReportBuilder report)
    {
        int[] shown = NextShownColumn(sheet);
        CellRange? bounds = null;
        foreach (CellRef cell in ShownCells(sheet, styles, shown).Concat(ReachedCells(sheet, shown, reach)))
        {
            Extend(ref bounds, new CellRange(cell, cell));
        }

        // (d) A sparkline's host cell, whatever the group states: Excel prints a column that holds nothing
        // but sparklines (measured, build 16.0.20625), and it prints it for a sparkline this engine
        // refuses as well, so the page keeps its extent and only the marks are missing.
        foreach (Sparkline sparkline in sheet.SparklineGroups.SelectMany(static group => group.Sparklines))
        {
            var host = new CellRange(sparkline.Host, sparkline.Host);
            if (IsShown(sheet, shown, host))
            {
                Extend(ref bounds, host);
            }
        }

        // (c) and (e): the merged ranges, and the cells every frame of the
        // sheet covers — resolved by FS-03 §14 against §2's and §3's cumulative offsets over the whole
        // sheet, so a picture anchored below the last stated row covers cells (a)–(d) can say nothing about.
        foreach (CellRange block in ShownBlocks(sheet, shown, drawings))
        {
            Extend(ref bounds, block);
        }

        // (g) The rows that are formatted as a whole and stand close below what was found so far.
        if (bounds is { } found)
        {
            Extend(ref bounds, LastFormattedRow(sheet, styles, found.To.Row1));
        }

        // "No significant cells → the sheet emits zero pages, sheets[].printed=false, W3021". It is §4.2's rule
        // and not pagination's: the same hidden rows under an explicit §4.1 print area print one blank page.
        if (bounds is not { } used)
        {
            Warn(
                report,
                LayoutWarnings.SheetHasNoPrintableContent,
                [sheet.Name],
                ReportLocation.ForSheet(sheet.Name));
            report.Add(
                Features.F_LAY_UsedRange,
                FeatureStatus.Rendered,
                ReportLocation.ForSheet(sheet.Name));

            return SheetPrintRegions.None;
        }

        var printed = new CellRange(new CellRef(1, 1), used.To);

        // `rendered` in both arms: the range is faithful either way, and an empty sheet printing
        // nothing is what the file says rather than a deviation from it. The warning above is what
        // makes the skipped sheet visible; the status says the rule was applied as FS-03 states it.
        report.Add(
            Features.F_LAY_UsedRange,
            FeatureStatus.Rendered,
            ReportLocation.ForCell(sheet.Name, Describe(printed)));

        return new SheetPrintRegions([printed], PrintRegionSource.UsedRange);
    }

    /// <summary>Whether some row and some column of a block have extent.</summary>
    private static bool IsShown(Sheet sheet, int[] shown, CellRange block) =>
        HasShownRow(sheet, block) && shown[block.From.Col1] <= block.To.Col1;

    /// <summary>Whether a row the file states has height: not hidden, and not stated to be 0 pt high.</summary>
    private static bool IsShown(Row row, bool zeroHeight) =>
        !SheetGridBuilder.RowIsHidden(row, zeroHeight) && row is not { CustomHeight: true, HeightPt: <= 0.0 };

    /// <summary>For every column of the sheet the first one at or after it that has width, by 1-based number.</summary>
    /// <remarks>
    /// Through <see cref="SheetGridBuilder.WinningSpans"/> rather than by asking whether some span covering the
    /// column hides it: §2.4 step 1's tie-break is document order, so a later visible <c>col</c> overrides an
    /// earlier hidden one. A column no span covers takes §2.3's default width and has extent.
    /// </remarks>
    private static int[] NextShownColumn(Sheet sheet)
    {
        ColumnSpan?[] spans = SheetGridBuilder.WinningSpans(
            sheet.Columns, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)));
        int[] next = new int[CellRef.MaxColumn + 2];
        next[CellRef.MaxColumn + 1] = CellRef.MaxColumn + 1;
        for (int column = CellRef.MaxColumn; column > 0; column--)
        {
            next[column] = SheetGridBuilder.ColumnIsHidden(spans[column - 1]) ? next[column + 1] : column;
        }

        return next;
    }

    /// <summary>Whether any row of the rectangle has height.</summary>
    /// <remarks>
    /// The stated rows inside the rectangle are walked and nothing else: a row the file does not
    /// state is hidden exactly when <c>sheetFormatPr/@zeroHeight</c> is set, so one comparison of
    /// counts settles every unstated row at once — a merged range or a picture may span a million of them.
    /// </remarks>
    private static bool HasShownRow(Sheet sheet, CellRange range)
    {
        long stated = 0;
        for (int cursor = FirstAtOrAfter(sheet.Rows, range.From.Row1, static row => row.Index1);
            cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 <= range.To.Row1;
            cursor++)
        {
            stated++;
            if (IsShown(sheet.Rows[cursor], sheet.Format.ZeroHeight))
            {
                return true;
            }
        }

        // Every row the file states inside the rectangle is hidden. What is left is the rows it
        // states nothing about, which §3.1's zeroHeight bullet answers for all of them at once.
        long rows = (long)range.To.Row1 - range.From.Row1 + 1;
        return stated < rows && !sheet.Format.ZeroHeight;
    }

    /// <summary>Every cell significant under §4.2 (a) or (b) that stands in a row and a column with extent.</summary>
    private static IEnumerable<CellRef> ShownCells(Sheet sheet, StyleTable styles, int[] shown)
    {
        foreach (Row row in sheet.Rows)
        {
            if (!IsShown(row, sheet.Format.ZeroHeight))
            {
                continue;
            }

            foreach (Cell cell in row.Cells)
            {
                if (shown[cell.Ref.Col1] == cell.Ref.Col1 && IsSignificant(cell, styles))
                {
                    yield return cell.Ref;
                }
            }
        }
    }

    /// <summary>§4.2 (f): for every row, the last cell that the text of its last value touches.</summary>
    /// <remarks>
    /// The last value alone: the text of an earlier one ends before the next, which counts itself. A value in a
    /// hidden column stops no text.
    /// </remarks>
    private static IEnumerable<CellRef> ReachedCells(Sheet sheet, int[] shown, ITextReach reach)
    {
        foreach (Row row in sheet.Rows)
        {
            if (!IsShown(row, sheet.Format.ZeroHeight))
            {
                continue;
            }

            for (int at = row.Cells.Count - 1; at >= 0; at--)
            {
                Cell cell = row.Cells[at];
                if (cell.Value is not CellValue.Blank && shown[cell.Ref.Col1] == cell.Ref.Col1)
                {
                    yield return new CellRef(row.Index1, reach.LastColumn(sheet, row, cell));
                    break;
                }
            }
        }
    }

    /// <summary>§4.2 (g): the last row with a fill or a border of its own in the block of 16 rows the range ends in.</summary>
    /// <remarks>
    /// Excel keeps its rows in blocks of 16, and a formatted row counts where its block has something in it: under a
    /// value in row 1 it prints such rows down to 16, under one in row 20 down to 32, and a row 40 alone not at all.
    /// Such a row adds no column.
    /// </remarks>
    private static CellRange? LastFormattedRow(Sheet sheet, StyleTable styles, int lastRow)
    {
        const int rowsPerBlock = 16;
        int blockEnd = (((lastRow - 1) / rowsPerBlock) + 1) * rowsPerBlock;
        CellRange? last = null;
        for (int cursor = FirstAtOrAfter(sheet.Rows, lastRow + 1, static row => row.Index1);
            cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 <= blockEnd;
            cursor++)
        {
            Row row = sheet.Rows[cursor];
            if (row.CustomFormat && IsShown(row, sheet.Format.ZeroHeight) && Paints(row.StyleXf, styles))
            {
                var first = new CellRef(row.Index1, 1);
                last = new CellRange(first, first);
            }
        }

        return last;
    }

    /// <summary>The blocks that count as a whole while a part of them is shown: §4.2 (c) and (e).</summary>
    /// <remarks>
    /// A merged range counts though nothing stands in it (measured). One whose first row is hidden still shows its
    /// value in the rows that are left, and Excel prints them.
    /// </remarks>
    private static IEnumerable<CellRange> ShownBlocks(Sheet sheet, int[] shown, IDrawingFacets drawings) =>
        sheet.Merges
            .Concat(drawings.AnchoredBlocks(sheet))
            .Where(block => IsShown(sheet, shown, block));

    /// <summary>§4.2 (a) and (b) for one cell that exists in <c>sheetData</c>.</summary>
    /// <remarks>
    /// A formula counts also when the file carries no result of it: Excel has one as soon as it opens the file.
    /// </remarks>
    private static bool IsSignificant(Cell cell, StyleTable styles) =>
        HasContent(cell.Value) || cell.Formula is not null || StatesPaintedStyle(cell, styles);

    /// <summary>
    /// §4.2(a): "it exists in <c>sheetData</c> with a cached value, inline string, or non-empty
    /// rich text (whitespace-only counts)".
    /// </summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>Whether §4.2(a) counts the cell as carrying a value.</returns>
    /// <remarks>
    /// <para>
    /// <b>FS-03 OPEN-22 — a cached <em>empty</em> string.</b> §4.2(a) is three items and hangs
    /// "non-empty" on the third, so a cached value with no characters is inside the first item's
    /// words and outside the third's. The model cannot separate them — <c>CellValue.Text</c> is
    /// what a shared string, an inline string and a formula's cached string all reach it as (FS-01
    /// §4.3) — so one reading has to cover all three, and the one implemented applies "non-empty"
    /// to every text cell. It decides a case real producers write constantly:
    /// <c>=IF(A1="","",…)</c> caches <c>t="str"</c> with an empty <c>&lt;v&gt;</c>. The row's
    /// discovery task is in FS-03's Open-decisions table.
    /// </para>
    /// <para>
    /// <b>Internal because §4.2 is not the only section that asks.</b> §8.2's <c>centerContinuous</c>
    /// row admits a cell to a run only if it "has no value", which is this question and not a second
    /// one — and two spellings of "has a value" is how a cell a print area trims could nonetheless
    /// stop a run, or the reverse. <see cref="CenterContinuousRuns"/> is the second caller, so
    /// OPEN-22's reading is one reading for both sections.
    /// </para>
    /// </remarks>
    internal static bool HasContent(CellValue value) => value switch
    {
        // A cached value, however the cell came by it — a literal or a formula's cached result are
        // the same fact to §4.2, which asks only whether one is there.
        CellValue.Number or CellValue.Boolean or CellValue.Error => true,

        // A shared string, an inline string or a formula's cached string, all of which reach the
        // model as text (FS-01 §4.3). "Whitespace-only counts", so the test is for characters and
        // not for content: only text with no characters at all fails it, which is what an empty
        // `<t/>` and a shared-string entry of "" are — OPEN-22 above.
        CellValue.Text text => HasCharacters(text.Value.Runs),

        // Blank — an empty `c` element, a shared-string index out of range (W1017), or a formula
        // whose cached value is missing (§4.5 rule 3). (b) may still make the cell significant.
        _ => false,
    };

    /// <summary>Whether any run carries a character.</summary>
    /// <remarks>
    /// Indexed rather than <see cref="Enumerable.Any{TSource}(IEnumerable{TSource}, Func{TSource, bool})"/>
    /// or <c>foreach</c>, both of which ask an <see cref="IReadOnlyList{T}"/> for an enumerator and
    /// so allocate once per text cell. This is the pass FS-12 §5 sizes at a million cells, and
    /// <see cref="RichText.Runs"/> is an interface, so there is no struct enumerator to be had.
    /// </remarks>
    private static bool HasCharacters(IReadOnlyList<RichRun> runs)
    {
        for (int index = 0; index < runs.Count; index++)
        {
            if (runs[index].Text.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// §4.2(b): "its cell-level <c>@s</c> style resolves to fill patternType ≠ none, or any of its
    /// four borders ≠ none (font-only or number-format-only styling does not count)".
    /// </summary>
    /// <remarks>
    /// <b>The cell's own <c>@s</c>, and nothing else.</b> Not
    /// <see cref="StyleTable.StyleIndexFor"/>, which would fall back to the row's <c>@s</c> and
    /// then to the column's <c>@style</c> — §4.2's carve-out is normative and says so in its own
    /// words: "Row/column default styles (<c>col/@style</c>, <c>row/@s</c> with
    /// <c>customFormat</c>) do NOT make their cells significant — otherwise fully-styled columns
    /// would explode the range". <see cref="Cell.XfIndex"/> is nullable precisely because FS-01
    /// §6.2's <c>s(cell)</c> turns on presence, so "cell-level <c>@s</c>" is exactly a non-null one.
    /// </remarks>
    private static bool StatesPaintedStyle(Cell cell, StyleTable styles)
    {
        return cell.XfIndex is int xf && Paints(xf, styles);
    }

    /// <summary>Whether a format has a fill or a border: a diagonal line is one too (measured).</summary>
    private static bool Paints(int xf, StyleTable styles)
    {
        CellFormat format = styles.Resolve(xf);
        return StatesAFill(styles, format.FillId) || styles.ResolveBorder(format.BorderId).IsDrawn;
    }

    /// <summary>Whether the fill an <c>xf</c>'s <c>@fillId</c> names paints anything at M1.</summary>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="fillId">An <c>xf</c>'s <c>@fillId</c>.</param>
    /// <returns><see langword="true"/> when the record it names puts ink on the page.</returns>
    /// <remarks>
    /// <para>
    /// <b>Internal because §7 asks the same sub-question.</b> §4.2(b) asks it to decide whether a
    /// cell extends the printed rectangle and §7's suppression rule (b) asks it to decide whether a
    /// fill would bleed over a gridline, and both turn on one fact: does this <c>fills/fill</c>
    /// record paint. <b>OPEN-20</b> below is open on one arm of it, so a second spelling in
    /// <see cref="SheetFills"/> would let a ruling on that row move one section and leave the other
    /// behind. What the two sections do <em>not</em> share is which style index they ask about —
    /// §4.2(b)'s carve-out is the cell's own <c>@s</c> alone (<see cref="StatesPaintedStyle"/>) and
    /// §7's is FS-01 §6.2's full ladder — and each caller supplies its own.
    /// </para>
    /// <para>
    /// The range check is here rather than on <see cref="StyleTable"/>, which publishes
    /// <see cref="StyleTable.Fills"/> as a list and a <see cref="StyleTable.TryResolveBorder"/> for
    /// borders but no counterpart for fills. An id past the table names no <c>fills/fill</c> record,
    /// and the reading taken is the one the model itself takes for the sibling tables — the record
    /// that states nothing, <see cref="Fill.None"/>. FS-01 §6.5 gives that case no warning code
    /// (the same silence §6.2 leaves for a style index past <c>cellXfs</c>), and it is the
    /// conservative side of §4.2(b): a cell whose only claim to significance is a fill slot that
    /// does not exist does not extend the printed range.
    /// </para>
    /// <para>
    /// <b>FS-03 OPEN-20 — a <c>gradientFill</c>.</b> §4.2(b) is stated over <c>patternType</c> and a
    /// gradient states none, so the section neither includes nor excludes one; the reading
    /// implemented is that a fill which paints something makes its cell significant. For a
    /// <c>patternFill</c> that is §4.2(b) verbatim — FS-01 §6.5 gives every pattern but
    /// <c>none</c> an <see cref="Fill.M1Solid"/> and gives <c>none</c> nothing — and for a gradient
    /// it keeps the cell whose colour would otherwise be trimmed away. Both directions are wrong
    /// for some file and only one of them loses paint. The row's discovery task is in FS-03's
    /// Open-decisions table.
    /// </para>
    /// </remarks>
    internal static bool StatesAFill(StyleTable styles, int fillId)
    {
        if (fillId < 0 || fillId >= styles.Fills.Count)
        {
            return false;
        }

        return styles.Fills[fillId] switch
        {
            Fill.Pattern pattern => pattern.Type != PatternType.None,
            Fill.Gradient gradient => gradient.M1Solid is not null,
            _ => false,
        };
    }

    /// <summary>
    /// The text of the sheet-scoped <c>_xlnm.Print_Area</c>, for W3006's <c>{ref}</c> hole.
    /// </summary>
    /// <remarks>
    /// The same rule <see cref="PrintNames.For"/> selects the name by — sheet-scoped, matched on
    /// <c>@localSheetId</c>, first in document order — because it has to be the same name the flag
    /// was raised about. The empty string is unreachable from the one call site: it asks only when
    /// <see cref="PrintNames.AreaUnresolved"/> is true, which is true only when that very name is
    /// on the list.
    /// </remarks>
    private static string DeclaredPrintAreaText(IReadOnlyList<DefinedName> names, int sheetIndex)
    {
        foreach (DefinedName name in names)
        {
            if (name.LocalSheetId == sheetIndex
                && string.Equals(name.Name, DefinedName.PrintArea, StringComparison.Ordinal))
            {
                return name.Text;
            }
        }

        return string.Empty;
    }

    /// <summary>§4.1's clamp: every corner inside the sheet's addressable range.</summary>
    private static CellRange Clamp(CellRange range) => new(
        new CellRef(
            Math.Clamp(range.From.Row1, 1, CellRef.MaxRow),
            Math.Clamp(range.From.Col1, 1, CellRef.MaxColumn)),
        new CellRef(
            Math.Clamp(range.To.Row1, 1, CellRef.MaxRow),
            Math.Clamp(range.To.Col1, 1, CellRef.MaxColumn)));

    /// <summary>Unions one rectangle into a running bounding box.</summary>
    /// <remarks>
    /// Both operands carry ordered corners — FS-01 §4.6 and §4.7 order theirs, a single cell is
    /// trivially ordered, and <see cref="IDrawingFacets.AnchoredBlocks"/> is declared to
    /// return a bounding rectangle — so the union is a min of the tops and a max of the bottoms
    /// rather than a sort. Normalising here instead would hide a provider that answered with a
    /// rectangle inside out.
    /// </remarks>
    private static void Extend(ref CellRange? bounds, CellRange? addition)
    {
        if (addition is not { } add)
        {
            return;
        }

        bounds = bounds is not { } current
            ? add
            : new CellRange(
                new CellRef(
                    Math.Min(current.From.Row1, add.From.Row1),
                    Math.Min(current.From.Col1, add.From.Col1)),
                new CellRef(
                    Math.Max(current.To.Row1, add.To.Row1),
                    Math.Max(current.To.Col1, add.To.Col1)));
    }

    /// <summary>A rectangle as FS-09 §2's <c>ref</c> — <c>B7</c> for one cell, <c>A1:C30</c> otherwise.</summary>
    private static string Describe(CellRange range) => range.From == range.To
        ? range.From.ToA1()
        : range.From.ToA1() + ":" + range.To.ToA1();

    /// <summary>
    /// The index of the first item whose key is at or after <paramref name="key"/>, or the list's
    /// length when there is none.
    /// </summary>
    /// <remarks>
    /// A plain binary search over an ascending key. <see cref="IReadOnlyList{T}"/> carries none of
    /// its own, and the two lists this runs over are the model's — copying them into a
    /// <see cref="List{T}"/> per merge to borrow one would cost more than the scan it replaces.
    /// </remarks>
    private static int FirstAtOrAfter<T>(IReadOnlyList<T> items, int key, Func<T, int> keyOf)
    {
        int low = 0;
        int high = items.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (keyOf(items[middle]) < key)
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

    /// <summary>Raises a W3xxx at the severity FS-03's own table assigns it.</summary>
    /// <remarks>
    /// Deliberately the same helper <c>PageSetupResolver</c> carries, for the reason
    /// <see cref="LayoutWarnings"/> states on the row type itself: FS-03's table owns the severity
    /// column, so a <see cref="WarningSeverity"/> spelled beside a <see cref="ReportBuilder.Warn"/>
    /// call would be a second, unversioned copy of it. Copied rather than shared because the
    /// sibling's is private to the other §5 emitter, and widening it into assembly surface to save
    /// eight lines would be a change to another child's file for no behavioural gain.
    /// </remarks>
    /// <param name="report">The run accumulator.</param>
    /// <param name="code">The code.</param>
    /// <param name="messageArgs">The template's arguments, in FS order.</param>
    /// <param name="location">The sheet.</param>
    private static void Warn(
        ReportBuilder report,
        string code,
        IReadOnlyList<object?> messageArgs,
        ReportLocation location) =>
        report.Warn(code, LayoutWarnings.Severity(code), messageArgs, location);
}
