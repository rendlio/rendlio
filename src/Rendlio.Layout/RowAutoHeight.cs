using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §3.2 steps 2 and 3 for one cell — the two numbers the row's rule is a maximum over, and
/// the one fact about the cell that only the §8.5 division knows.
/// </summary>
/// <param name="LineHeightPt">
/// Step 2's <c>lineHeightPt(font)</c> — <c>(ascent + descent + lineGap) / unitsPerEm × sizePt</c>
/// from FS-06 §5's hhea metrics, at the cell font's <b>natural</b> size. Never the size §8.7 shrank
/// to: §3.2 sets the row and §8.7 "never changes row height", so the two are different questions
/// about one cell and this is the first one's.
/// </param>
/// <param name="ContentHeightPt">
/// Step 3's <c>contentH</c>: <c>lines × lineHeightPt</c> for wrapped or LF-divided text, §8.6 step
/// 2's <c>h′</c> for angled text, <c>clusters × lineHeight</c> for a stacked cell (§8.6's own
/// sentence), and <c>1 × lineHeightPt</c> for plain text — which is the same expression with one
/// line.
/// </param>
/// <param name="Divides">
/// Whether §8.5 divided this cell's display into more than one line — step 2's fill taking a break,
/// or step 1's hard LF, which are the first two arms of §3.2's trigger and are one question once
/// the division has run. <see langword="false"/> for a stacked cell, whose unit is the grapheme
/// cluster rather than the line (§8.6): it reaches the trigger through its rotation instead.
/// </param>
internal readonly record struct AutoHeightCell(double LineHeightPt, double ContentHeightPt, bool Divides);

/// <summary>
/// FS-03 §3.2 step 1's per-cell measurement, as <see cref="RowAutoHeight"/> consumes it.
/// </summary>
/// <remarks>
/// <para>
/// An interface rather than a call into the §8 pass directly, because the two have different
/// lifetimes and different reports: §3.2 runs while the grid is built and §8 runs per page, after
/// pagination, and a measuring pass that ran §8's reporting sub-passes over cells §8 will run them
/// over again would double every occurrence they record. <see cref="AutoHeightCells"/> is the
/// implementation that keeps those two apart; a test supplies its own.
/// </para>
/// </remarks>
internal interface IAutoHeightCells
{
    /// <summary>Measures one candidate cell.</summary>
    /// <param name="site">
    /// The cell, with its column's §2 width and its row's <b>base</b> §3.1 height — the height this
    /// pass is deciding whether to grow, which is what the §8 rules that read a cell rect are
    /// entitled to see while it is being decided.
    /// </param>
    /// <returns>
    /// The cell's numbers, or <see langword="null"/> for a cell that cannot change the row — one
    /// that draws nothing (§3.2 step 1's "has a display string", answered by the pass that resolves
    /// the display rather than by a second reading of FS-02), or one an implementation has
    /// <em>proved</em> can neither trigger the section nor raise step 5's maximum above the base it
    /// was handed. The two are one answer here because §3.2's outcome is the same either way, and
    /// keeping them one is what lets the measurement skip the shaping an ordinary cell would
    /// otherwise pay for (<see cref="AutoHeightCells"/>).
    /// </returns>
    public AutoHeightCell? Of(CellSite site);
}

/// <summary>
/// The measurement of a caller that has no §8 pass to offer: every cell answers "nothing to
/// measure", so §3.2 grows no row and every <see cref="RowMetric"/> keeps §3.1's base.
/// </summary>
/// <remarks>
/// The control the §2/§3.1 and §4–§6 assertions are taken with, on the same footing as
/// <see cref="NoConditionalFormatFacets"/>: a page count that moves when the seam is swapped for
/// <see cref="AutoHeightCells"/> is a page count §3.2 changed, and that A/B is what
/// <c>RowAutoMetricsFixtureTests.Pagination_is_charged_the_grown_heights_and_not_the_base_ones</c>
/// asserts. It is <b>not</b> a production configuration — the
/// engine always builds the real one — and it is not the shape of a cell that draws nothing either:
/// that answer is the real seam's, from FS-02.
/// </remarks>
internal sealed class NoAutoHeightCells : IAutoHeightCells
{
    /// <summary>The single instance; the type has no state.</summary>
    internal static NoAutoHeightCells Instance { get; } = new();

    /// <inheritdoc/>
    public AutoHeightCell? Of(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        return null;
    }
}

/// <summary>
/// FS-03 §3.2: a sheet's auto row heights, applied to each area's grid as FS-03 §3.1 produced it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A row height is a fact about the SHEET, and this pass is scoped to say so.</b> §3.2 step 1
/// says "for each visible cell <em>in the row</em>" and step 5 takes the maximum "over cells", both
/// without an area qualifier, and §3.1's two sources are <c>row/@ht</c> and
/// <c>sheetFormatPr/@defaultRowHeight</c> — one number per row each. So the candidate set is the
/// row's own cells, wherever in the sheet they sit, and the answer is memoised per row: a sheet
/// whose <c>_xlnm.Print_Area</c> names two ranges over one row (<c>LAY/print-area-multi</c> is that
/// shape) would otherwise print one <c>row</c> element at two heights in one document, which
/// nothing in FS-03 licenses. It also means a cell outside every print area still counts, which is
/// what §3.1's model says and is why <see cref="SheetColumnWidths"/> exists — the area's grid has
/// no <see cref="ColMetric"/> for such a column.
/// </para>
/// <para>
/// <b>The price of that scope, stated rather than hidden.</b> A cell no area prints is still
/// measured, so its font is resolved through the conversion's own FS-06 §1 resolver and lands in
/// the IR's <c>fonts[]</c> even though no op addresses it. That is the same class of deviation
/// FS-02 §17 rule 2's width measurement already carries on <c>main</c> — a measurement resolving a
/// face the page never draws, which <c>CellContentLayoutTests</c> documents and RE-970 owns — and
/// it is reachable here only for a sheet with an explicit print area whose excluded content uses a
/// family nothing inside the area does. The alternative, a second resolver, would rescan the
/// system font set mid-conversion for that one case.
/// </para>
/// <para>
/// <b>Grow-only, and above §3.1's base.</b> Step 5 is <c>max(baseHeight, max(need over cells))</c>,
/// so a row this pass touches is never shorter than the one it was handed. §3.1's rationale is the
/// whole of why the rule is a maximum rather than an assignment: an Excel-written file carries
/// Excel's own computed heights in <c>@ht</c> and they are trusted as the minimum, while a
/// generator-written file omits <c>@ht</c> entirely and wrapped content has to be able to grow the
/// row. That trust rule is itself what FS-03 <b>OPEN-3</b> validates, together with step 4's
/// padding and quantum — see <see cref="LayoutConstants.AutoRowHeightPaddingPt"/>; neither may be
/// tuned here.
/// </para>
/// <para>
/// <b>Where it sits, and why it has to sit there.</b> Between <see cref="SheetGridBuilder"/> and
/// <see cref="PaginationAxis"/>: §6.3 charges every row's height against the printable height, so
/// the heights it is charged with must be the grown ones or a page would be filled with the row
/// heights of a file that omitted them. <see cref="SheetPaginator"/> applies this to every grid it
/// builds — the fixed-scale branch's and the fit-mode measuring pass's alike — which is what makes
/// §5.3's search and §6.3's split read one set of numbers.
/// </para>
/// <para>
/// <b>What it does not touch.</b> A hidden row (§3.3, height 0), a row stating
/// <c>@customHeight="1"</c> (§3.1: "use it exactly, never auto-grow or shrink") and a row the file
/// does not state at all — the last because §3.2 measures cells and a row with no entry has none.
/// <c>sheetFormatPr/@customHeight</c> is <b>not</b> read: §3.1 names <c>row/@customHeight</c> and
/// states no rule for the sheet-level flag, so none is invented here.
/// </para>
/// <para>
/// <b>Shrink-to-fit and spill never reach it.</b> Neither is asked about and neither can be: a
/// shrunk cell's <see cref="AutoHeightCell.LineHeightPt"/> is its natural size's, and §8.8's spill
/// is a horizontal extent that no step of §3.2 reads. §3.2's closing two sentences say both
/// outright and <c>RowAutoMetricsFixtureTests.Shrink_to_fit_never_affects_row_height</c> and
/// <c>Spill_never_affects_row_height</c> hold them over a committed workbook.
/// </para>
/// <para>
/// <b>A grown row is not clamped, and the absence is the document's.</b> §3.1 states
/// <c>[0, 409.5]</c> for a <em>stored</em> <c>row/@ht</c> — <see cref="GridMath.ClampStoredHeight"/>
/// applies it where the attribute is read — and §3.2 states no bound of its own on what a row may
/// grow to. Importing §3.1's would be a rule this module invented; a row that grows past the
/// printable height is a case §6.3 step 4 already owns, which gives it a band of its own, clips it
/// at the page edge and says so with <b>W3004</b>. So the tall row is reported where the FS reports
/// it rather than silently shortened here.
/// </para>
/// <para>
/// Pure and ordered: rows ascending, and each row's cells in the column order
/// <see cref="Row.Cells"/> carries (FS-01 §4.1: sparse and ascending), so the report entries and
/// the heights are a function of the model (FS-00 §3 R4).
/// </para>
/// </remarks>
internal sealed class RowAutoHeight
{
    private readonly Sheet _sheet;
    private readonly StyleTable _styles;
    private readonly MergeIndex _merges;
    private readonly IAutoHeightCells _cells;
    private readonly ErrorDisplay _errors;
    private readonly ReportBuilder _report;
    private readonly Dictionary<int, double> _heights = [];
    private SheetColumnWidths? _columns;

    /// <summary>Binds the pass to one sheet's model, styles, merges and resolved <c>@errors</c>.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table, for FS-01 §6.2's ladder.</param>
    /// <param name="cells">The per-cell measurement (§3.2 steps 2 and 3).</param>
    /// <param name="errors">The sheet's resolved <c>pageSetup/@errors</c> (§5.5), which an error cell's display reads.</param>
    /// <param name="report">The run's accumulator — where <c>F-LAY-row-auto</c> is recorded.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal RowAutoHeight(
        Sheet sheet,
        StyleTable styles,
        IAutoHeightCells cells,
        ErrorDisplay errors,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(report);

        _sheet = sheet;
        _styles = styles;
        _merges = new MergeIndex(sheet.Merges);
        _cells = cells;
        _errors = errors;
        _report = report;
    }

    /// <summary>Applies the sheet's §3.2 heights to one area's grid.</summary>
    /// <param name="grid">
    /// The grid <see cref="SheetGridBuilder.Build"/> produced for the area. Its
    /// <see cref="SheetGrid.MdwPx"/>, <see cref="SheetGrid.DefaultColWidthPt"/> and
    /// <see cref="SheetGrid.DefaultRowHeightPt"/> are read as the sheet-level constants they are —
    /// every area's grid carries the same three.
    /// </param>
    /// <param name="range">
    /// The range that grid describes — the same one it was built over. It bounds which rows this
    /// call <em>writes</em> and where the report entries are located; it does <b>not</b> bound
    /// which cells §3.2 measures, which is the row's own.
    /// </param>
    /// <returns>
    /// The grid with every grown row's <see cref="RowMetric.HeightPt"/> raised and its
    /// <see cref="RowMetric.AutoGrown"/> set; the same instance when no row grew, because a grid
    /// nothing changed is the grid that was handed over.
    /// </returns>
    /// <remarks>
    /// <b>Call it for every area of one sheet, on one instance.</b> The heights are memoised across
    /// calls, so a row two areas share is measured once and answered identically to both — which is
    /// the whole of what makes §3.2 sheet-level rather than area-local. The
    /// <c>F-LAY-row-auto</c> entry is still recorded once per grown row per <em>area</em>, at that
    /// area's own row range, on the cadence <c>F-LAY-row-height</c> already uses one layer down: a
    /// grid is what a location names, and two areas over one row are two locations.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> is <see langword="null"/>.</exception>
    internal SheetGrid Grow(SheetGrid grid, CellRange range)
    {
        ArgumentNullException.ThrowIfNull(grid);

        List<RowMetric>? grown = null;

        // Sheet.Rows is sparse and ascending (FS-01 §4.1) and the grid's rows ascend too, so one
        // forward cursor visits each entry once — the same walk Rows() makes one layer up, and for
        // the same reason: a search per row is quadratic at a million of them.
        int cursor = 0;
        for (int index = 0; index < grid.Rows.Count; index++)
        {
            RowMetric metric = grid.Rows[index];
            while (cursor < _sheet.Rows.Count && _sheet.Rows[cursor].Index1 < metric.Index)
            {
                cursor++;
            }

            Row? entry = cursor < _sheet.Rows.Count && _sheet.Rows[cursor].Index1 == metric.Index
                ? _sheet.Rows[cursor]
                : null;

            // §3.3's hidden row is 0 pt and paints nothing; §3.1's @customHeight="1" is used exactly;
            // a row with no entry has no cells for step 1 to measure. None of the three is a
            // candidate, and Hidden is tested off the metric rather than off the entry because
            // @zeroHeight hides a row that has no entry at all (§3.1).
            if (metric.Hidden || entry is null || entry.CustomHeight)
            {
                continue;
            }

            // Measured once per sheet, however many of its areas contain the row. Both inputs are
            // sheet-level — the candidate set is the row's cells and the base is §3.1's, which
            // reads only `row/@ht` and `sheetFormatPr/@defaultRowHeight` — so the memo cannot hand
            // a second area an answer computed for a different question, and the areas cannot
            // disagree about how tall one `row` element is.
            if (!_heights.TryGetValue(metric.Index, out double heightPt))
            {
                // The sheet's column axis is resolved here rather than at the top of the method, so
                // that a sheet §3.2 never reaches — every row hidden, `@customHeight`, or absent —
                // pays nothing for the stamping pass SheetColumnWidths makes.
                _columns ??= new SheetColumnWidths(_sheet, grid);
                heightPt = Needed(entry, _columns, grid, metric.HeightPt);
                _heights.Add(metric.Index, heightPt);
            }

            if (heightPt <= metric.HeightPt + LayoutConstants.Eps)
            {
                continue;
            }

            grown ??= [.. grid.Rows];
            grown[index] = metric with { HeightPt = heightPt, AutoGrown = true };
            _report.Add(Features.F_LAY_RowAuto, FeatureStatus.Rendered, RowAt(range, metric.Index));
        }

        return grown is null ? grid : grid with { Rows = grown };
    }

    /// <summary>
    /// §3.2's trigger and steps 1–5 for one row: the height it needs, or its base when nothing in it
    /// triggers.
    /// </summary>
    /// <param name="entry">The row, as the file states it — every cell of it is a candidate.</param>
    /// <param name="columns">§2.4 over the whole sheet, for each candidate column's width.</param>
    /// <param name="grid">
    /// Any area grid of the sheet, for the three sheet-level constants the per-cell site carries.
    /// Its <see cref="SheetGrid.Cols"/> and <see cref="SheetGrid.Rows"/> are deliberately not read:
    /// they are the area's, and this answer is the sheet's.
    /// </param>
    /// <param name="baseHeightPt">§3.1's base height for the row.</param>
    /// <returns>Step 5's <c>max(baseHeight, max(need over cells))</c>, or the base.</returns>
    /// <remarks>
    /// <para>
    /// <b>The trigger is evaluated over step 1's candidate set and no wider.</b> §3.2's opening
    /// sentence says "any cell in the row" and step 1 then says which cells the section is about —
    /// visible, not part of any merged range, with a display string — and states the middle one as
    /// a rule about triggering: "merged cells never trigger auto-height". Read the other way round
    /// a merged cell could trigger a row that then took its height from a different cell, which is
    /// the one outcome that sentence forecloses.
    /// </para>
    /// <para>
    /// <b>Both loops are one walk.</b> The trigger's four arms and step 3's <c>contentH</c> are
    /// answered by the same measurement, so a row is measured once and the maximum is kept while the
    /// trigger accumulates. That also fixes the order of the report entries and the font resolutions
    /// the measurement makes to the model's own (FS-00 §3 R4).
    /// </para>
    /// </remarks>
    private double Needed(Row entry, SheetColumnWidths columns, SheetGrid grid, double baseHeightPt)
    {
        bool triggered = false;
        double needPt = baseHeightPt;

        foreach (Cell cell in entry.Cells)
        {
            int column = cell.Ref.Col1;

            // "Visible", read as §12's paint pass reads it. §2.4 step 2's flag is the first half;
            // the second is a column of no width, which PageContent.PaintCell skips on the same
            // test (`width <= 0.0`), so what cannot make ink cannot make a row tall either. §8.1's
            // wIn is non-positive for that column and for every width up to 3 pt besides, which is
            // why the threshold is the paint pass's and not wIn's: a 2 pt column is narrow, not
            // invisible, and §8.5 step 2 places its lone break-unit and lets §8.10 clip it exactly
            // as it does in a wider one. FS-03 states no rule for the zero-width case; this reading
            // is the documented fallback and the OPEN row for it is filed as a follow-up, to be
            // raised in an FS doc PR of its own (CONTRIBUTING.md's first hard rule).
            ColMetric col = columns.At(column);
            if (col.Hidden || col.WidthPt <= 0.0)
            {
                continue;
            }

            // §8.9 through §3.2's own words: "merged cells never trigger auto-height". Every member
            // of the range, the anchor included — the anchor is the one member §8.9 draws, and it
            // draws it over the union rect, whose height is the sum of the members' rows.
            if (_merges.Covering(cell.Ref.Row1, column) is not null)
            {
                continue;
            }

            // The site is ONE COLUMN wide, and that is what makes the measurement a property of the
            // cell rather than of whichever area asked. §8.2's centerContinuous run and §8.8's spill
            // walk are the only rules that read the neighbourhood, both are bounded by these edges,
            // and neither moves a line count: the fill's width is §8.1's own inner box (§8.5 step 2)
            // and a spill is a horizontal extent no step of §3.2 reads. The height is the row's
            // BASE, which is what the §8 rules that read a cell rect are entitled to see while the
            // final one is being decided, and the merge is null by construction — a merged member
            // never reaches here.
            CellFormat format = _styles.Resolve(StyleTable.StyleIndexFor(cell, entry, _sheet.Columns));
            AutoHeightCell? measured = _cells.Of(new CellSite(
                _sheet,
                entry,
                cell,
                format,
                col.WidthPt,
                baseHeightPt,
                column,
                column,
                new SheetGrid(
                    [col],
                    [new RowMetric(entry.Index1, baseHeightPt, Hidden: false, AutoGrown: false)],
                    grid.DefaultColWidthPt,
                    grid.DefaultRowHeightPt,
                    grid.MdwPx),
                _merges,
                _errors));

            if (measured is not AutoHeightCell content)
            {
                continue;
            }

            // §3.2's four trigger arms. The first two are one question once §8.5 has divided the
            // cell — a soft break the fill took and a hard LF both end a line, and step 1 runs
            // whether or not the cell wraps. The third is read off the stored attribute rather than
            // off an angle, so the stacked 255 is in it: §8.6 states that cell's need as
            // `clusters × lineHeight`, which is what the measurement answered with.
            triggered |= content.Divides
                || format.Alignment.TextRotation != 0
                || content.LineHeightPt > baseHeightPt + LayoutConstants.Eps;

            // Step 4, over every candidate and not only the ones that triggered: step 5's maximum is
            // "over cells", and the row that a tall neighbour opened is still as tall as its own
            // widest content needs.
            needPt = Math.Max(needPt, GridMath.AutoHeightNeedPt(content.ContentHeightPt));
        }

        return triggered ? needPt : baseHeightPt;
    }

    /// <summary>A whole row of the range as a report location — <c>A5:F5</c>.</summary>
    /// <remarks>
    /// The same shape <see cref="SheetGridBuilder"/> locates a row metric at, and for the reasons
    /// its own <c>ColumnAt</c> gives: the fact is about the row rather than about any cell in it,
    /// and a grid location without a sheet name tells the reader nothing.
    /// </remarks>
    /// <param name="range">The range the grid describes.</param>
    /// <param name="row">The 1-based row index.</param>
    /// <returns>The location.</returns>
    private ReportLocation RowAt(CellRange range, int row) =>
        ReportLocation.ForCell(
            _sheet.Name,
            $"{new CellRef(row, range.From.Col1).ToA1()}:{new CellRef(row, range.To.Col1).ToA1()}");
}
