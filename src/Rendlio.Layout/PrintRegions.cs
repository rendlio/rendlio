using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Which of FS-03 §4's rules produced a sheet's print rectangles — the one fact about them that
/// their coordinates cannot state.
/// </summary>
/// <remarks>
/// It is not decoration: §4.1's areas are <b>never trimmed</b> and §4.2's rectangle is trimmed on
/// all four sides, so two runs that happen to agree on the coordinates still did different things,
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
    /// §4.2 — one rectangle, the tight bounding box of the sheet's significant cells, trimmed on
    /// all four sides. Also what §4.1's W3006 path falls back to.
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
    /// The <c>detail</c> beside a <c>F-LAY-print-area</c> <c>approximated</c> occurrence whose
    /// whole-column or whole-row area met a sheet with no cells (§4.1).
    /// </summary>
    internal const string WholeAxisEmptyDetail =
        "The sheet's print area names whole columns or whole rows, and §4.1 meets the extent the "
        + "reference left unstated with the sheet's used range (FS-01 §3). This sheet holds no "
        + "cell, so that intersection is empty and the area printed nothing. FS-03 OPEN-48 owns "
        + "the rule and names the probe that would close it.";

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
    /// <param name="facets">
    /// §4.2(d)'s conditional-formatting contribution: <see cref="CfPaintedBounds"/> over the
    /// <see cref="CfEvaluator"/> built for this same sheet, or
    /// <see cref="NoConditionalFormatFacets.Instance"/> for a sheet with no conditional formatting
    /// to evaluate.
    /// </param>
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
    /// <returns>The sheet's print rectangles, or <see cref="SheetPrintRegions.None"/>.</returns>
    /// <exception cref="ArgumentNullException">Any non-optional argument is <see langword="null"/>.</exception>
    internal static SheetPrintRegions For(
        Sheet sheet,
        IReadOnlyList<DefinedName> definedNames,
        StyleTable styles,
        IConditionalFormatFacets facets,
        IDrawingFacets drawings,
        ReportBuilder report,
        IReadOnlyList<NameArea>? printRanges = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(definedNames);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(facets);
        ArgumentNullException.ThrowIfNull(drawings);
        ArgumentNullException.ThrowIfNull(report);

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
            return ExplicitAreas(sheet, overridden, report);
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
            return ExplicitAreas(sheet, names.Area, report);
        }

        return UsedRange(sheet, styles, facets, drawings, report);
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
    /// §4.1 — the sheet's own print area, clamped, whole-axis members intersected with FS-01 §3's
    /// used range, in the order the name listed.
    /// </summary>
    private static SheetPrintRegions ExplicitAreas(
        Sheet sheet,
        IReadOnlyList<NameArea> declared,
        ReportBuilder report)
    {
        // Derived at most once and only when a whole-axis member asks: a name of ordinary rectangles
        // — which is most of them — walks the sheet's rows not at all, and T18's union of 2 500
        // whole-column members walks them once rather than 2 500 times.
        CellRange? used = null;
        bool extentTaken = false;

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

            // §4.1's whole-axis rule (FS-03 OPEN-48). `$A:$H` states eight columns and no rows at
            // all, and FS-01 §4.6 filled the silence with the grid's own height — so those
            // 1 048 576 rows are the format's and not the workbook's, and meeting them with FS-01
            // §3's used range removes nothing the file asked for. The *stated* axis is untouched:
            // §4.1's "not trimmed" governs what the producer wrote, which is why an eight-column
            // area over two used columns still pages out its eight.
            if (!extentTaken)
            {
                used = SheetExtent.Of(sheet);
                extentTaken = true;
            }

            if (WholeAxisIntersection(clamped, area.Kind, used) is not CellRange kept)
            {
                // The intersection is empty exactly when the sheet holds no cell at all, so there
                // is no extent for the filled-in axis to meet. The member yields no rectangle, and
                // when no member of the union leaves one the sheet takes the zero-page path below.
                // `approximated` rather than `rendered`: an area the file declared came to nothing,
                // which is a deviation this rule causes and FS-00 §3 R2 obliges the entry.
                report.Add(
                    Features.F_LAY_PrintArea,
                    FeatureStatus.Approximated,
                    ReportLocation.ForSheet(sheet.Name),
                    WholeAxisEmptyDetail);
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
            // Every member intersected away. The sheet prints nothing, which is the state W3021
            // already describes — "No significant cells → the sheet emits zero pages,
            // sheets[].printed=false, W3021" — reached here because the sheet has no cells for the
            // whole-axis members to meet rather than none §4.2 counts as significant. One warning
            // for the sheet however many members produced it.
            Warn(
                report,
                LayoutWarnings.SheetHasNoPrintableContent,
                [sheet.Name],
                ReportLocation.ForSheet(sheet.Name));
        }

        return new SheetPrintRegions(areas, PrintRegionSource.PrintArea);
    }

    /// <summary>
    /// §4.1's whole-axis clip: the axis FS-01 §4.6 filled in, met with FS-01 §3's used range.
    /// </summary>
    /// <param name="area">The clamped area.</param>
    /// <param name="kind">Which of the two whole-axis productions the name was written as.</param>
    /// <param name="used">FS-01 §3's used range, or <see langword="null"/> for a sheet with no cell.</param>
    /// <returns>The rectangle to paginate, or <see langword="null"/> when nothing is left of it.</returns>
    /// <remarks>
    /// A column range's <em>rows</em> and a row range's <em>columns</em>, and never the other axis:
    /// the other axis is what the name says, and §4.1 does not trim what the name says. The stated
    /// axis is therefore not even compared — an area at <c>$J:$K</c> on a sheet whose cells stop at
    /// column C keeps both columns and pages out blank, exactly as the rectangle <c>$J$1:$K$40</c>
    /// would. Both corners of the clipped axis move, so a used range that begins at row 4 begins the
    /// area at row 4: FS-01 §3's extent is trimmed at the top as well as the bottom, and §4.1 has no
    /// reason to keep the three empty rows above it that a whole-column reference never named.
    /// </remarks>
    private static CellRange? WholeAxisIntersection(CellRange area, NameAreaKind kind, CellRange? used)
    {
        if (used is not { } extent)
        {
            return null;
        }

        return kind == NameAreaKind.ColumnRange
            ? new CellRange(
                new CellRef(Math.Max(area.From.Row1, extent.From.Row1), area.From.Col1),
                new CellRef(Math.Min(area.To.Row1, extent.To.Row1), area.To.Col1))
            : new CellRange(
                new CellRef(area.From.Row1, Math.Max(area.From.Col1, extent.From.Col1)),
                new CellRef(area.To.Row1, Math.Min(area.To.Col1, extent.To.Col1)));
    }

    /// <summary>§4.2 — the tight bounding rectangle of the sheet's significant cells.</summary>
    private static SheetPrintRegions UsedRange(
        Sheet sheet,
        StyleTable styles,
        IConditionalFormatFacets facets,
        IDrawingFacets drawings,
        ReportBuilder report)
    {
        CellRange? bounds = SignificantBounds(sheet, styles);

        // (d) "an evaluated CF rule (FS-04, from cached values) currently applies a fill, border,
        // icon, or data bar to it". A union of one more rectangle, which is the whole of what (d)
        // contributes — CfPaintedBounds is FS-04's evaluation behind this call, and FS-03 OPEN-23
        // records which cells it is taken over and why that clip is not stated by §4.2 itself.
        //
        // Unioned *after* (a), (b) and (c) and not before: the two are order-independent — a
        // bounding box is — but the seam's answer is a function of the model alone, so nothing
        // here is a fixed point being iterated towards. FS-04 §4's statistics read FS-01 §3's used
        // range rather than this one, which is what makes that true and is stated in §4's own text.
        Extend(ref bounds, facets.PaintedBounds(sheet));

        // (e) "(M1S) a drawing anchor rectangle (FS-05) intersects it". The same shape as (d) and
        // for the same reason: the clause contributes a rectangle, so the rectangle joins the
        // union. What is behind the seam is FS-03 §14 applied to Sheet.Drawings — the frames
        // Rendlio.Ooxml's DrawingReader took out of xl/drawings/drawingN.xml — resolved against
        // §2's and §3's cumulative offsets over the whole sheet.
        //
        // Unioned after (a)–(d) and not before, for the reason (d) gives: a bounding box is
        // order-independent, and the seam's answer is a function of the model alone. §14's maths
        // is taken over the sheet's own grid metrics rather than over this rectangle, so nothing
        // here is a fixed point being iterated towards either.
        //
        // A frame's rectangle is NOT intersected with anything first. §4.2's other four clauses
        // ask about a cell that already exists in some sense; (e) asks whether a rectangle covers
        // a cell, and a picture anchored below the last stated row covers cells that (a)–(d) can
        // say nothing about — which is exactly the sheet §4.2(e) exists for.
        Extend(ref bounds, drawings.AnchorBounds(sheet));

        // "No significant cells → the sheet emits zero pages, sheets[].printed=false, W3021" — and
        // the same for a rectangle that survives the trimming with no row or no column left that
        // has any extent. The second arm is measured, not reasoned: at the FS-13 §2 rig on
        // 2026-12-09 a sheet whose four cells all sit in hidden rows exported to a PDF with no page
        // at all, and so did the same sheet with its four columns hidden instead
        // (the unpublished oracle-probe record FS-03-hidden-row-pagination). It is §4.2's rule and not
        // pagination's: the same four hidden rows under an explicit §4.1 print area printed one
        // (blank) page in the same batch, which is that section's "not trimmed" and is left alone.
        if (bounds is not { } used || !HasExtent(sheet, used))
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

        // `rendered` in both arms: the trimming is faithful either way, and an empty sheet printing
        // nothing is what the file says rather than a deviation from it. The warning above is what
        // makes the skipped sheet visible; the status says the rule was applied as FS-03 states it.
        report.Add(
            Features.F_LAY_UsedRange,
            FeatureStatus.Rendered,
            ReportLocation.ForCell(sheet.Name, Describe(used)));

        return new SheetPrintRegions([used], PrintRegionSource.UsedRange);
    }

    /// <summary>
    /// §4.2's closing rule: whether the trimmed rectangle has any row and any column left that has
    /// extent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the trimming needs it at all.</b> None of §4.2's five significance clauses asks
    /// whether the cell's row or column is displayed — they ask what it holds, how it is styled,
    /// what covers it and what is anchored over it — so a sheet whose every content row is hidden
    /// yields a rectangle exactly as one whose rows are visible does. §3.1 then gives each of those
    /// rows 0 pt and the sheet prints one page of nothing, where Excel prints no page.
    /// </para>
    /// <para>
    /// <b>The rows and columns are not removed from the rectangle, only counted.</b> A hidden row
    /// inside the range is already 0 pt and moves no ink, and a cell in one is still significant:
    /// the rig's `hidden-above-visible` — one cell in a hidden row 1, one in a visible row 5, rows
    /// 2–4 visible and empty — printed its 5 three row-heights below the top of the body on
    /// <em>both</em> sides, which kills the A5:A5 a rule that dropped a hidden cell from the
    /// significance clauses would have produced. What that arm does <em>not</em> separate is A1:A5
    /// from A2:A5 — row 1 is 0 pt either way, so both put the 5 at the same 43.8 pt — and A1:A5 is
    /// §4.2's own arithmetic over five unchanged clauses rather than a reading the rig chose. So the
    /// only thing the visibility of a row decides is whether the rectangle has anything left at all.
    /// </para>
    /// <para>
    /// <b>What counts as no extent is §3.1's and §2.4 step 2's four tests, taken whole</b>, through
    /// <see cref="SheetGridBuilder.RowIsHidden"/> and <see cref="SheetGridBuilder.ColumnIsHidden"/>:
    /// <c>row/@hidden</c>, <c>sheetFormatPr/@zeroHeight</c> for a row the file does not state,
    /// <c>col/@hidden</c>, and a <c>col/@width</c> written <c>0</c>. Reading only the two the probe
    /// measured would leave the trimming keeping a rectangle the grid gives no extent to, which is
    /// §4.2 inventing a fifth definition where two other sections own one. A stated <c>ht="0"</c>
    /// row and a column whose width merely <em>converts</em> to zero are outside all four — the
    /// owning sections put them there — so this test leaves them printing.
    /// </para>
    /// <para>
    /// <b>OPEN-58 owns the four arms that are open, and they do not all point the same way.</b> Two
    /// of the tests above are unmeasured and <em>suppress</em> a page today (the <c>zeroHeight</c>
    /// one and the <c>width="0"</c> one); the two spellings outside the list are unmeasured and
    /// <em>print</em> one. "Narrow is safe" is true of the second pair only, and the row states the
    /// direction per arm for that reason.
    /// </para>
    /// </remarks>
    /// <param name="sheet">The sheet the rectangle was trimmed from.</param>
    /// <param name="used">§4.2's trimmed rectangle.</param>
    /// <returns><see langword="false"/> when every row of it, or every column of it, is hidden.</returns>
    private static bool HasExtent(Sheet sheet, CellRange used) =>
        HasVisibleRow(sheet, used) && HasVisibleColumn(sheet, used);

    /// <summary>Whether any row of the rectangle has height under §3.1.</summary>
    /// <remarks>
    /// The stated rows inside the rectangle are walked and nothing else: a row the file does not
    /// state is hidden exactly when <c>sheetFormatPr/@zeroHeight</c> is set, so one comparison of
    /// counts settles every unstated row at once. That matters — §4.2's rectangle is bounded by the
    /// grid and not by the model, so a sheet holding two cells a million rows apart would otherwise
    /// walk a million indices to answer a question its two <c>row</c> elements already decide.
    /// </remarks>
    private static bool HasVisibleRow(Sheet sheet, CellRange used)
    {
        long stated = 0;
        for (int cursor = FirstAtOrAfter(sheet.Rows, used.From.Row1, static row => row.Index1);
            cursor < sheet.Rows.Count && sheet.Rows[cursor].Index1 <= used.To.Row1;
            cursor++)
        {
            stated++;
            if (!SheetGridBuilder.RowIsHidden(sheet.Rows[cursor], sheet.Format.ZeroHeight))
            {
                return true;
            }
        }

        // Every row the file states inside the rectangle is hidden. What is left is the rows it
        // states nothing about, which §3.1's zeroHeight bullet answers for all of them at once.
        long rows = (long)used.To.Row1 - used.From.Row1 + 1;
        return stated < rows && !sheet.Format.ZeroHeight;
    }

    /// <summary>Whether any column of the rectangle has width under §2.4 step 2.</summary>
    /// <remarks>
    /// Through <see cref="SheetGridBuilder.WinningSpans"/> rather than by asking whether some span
    /// covering the column hides it: §2.4 step 1's tie-break is document order, so a later visible
    /// <c>col</c> overrides an earlier hidden one and "any covering span" would answer a different
    /// question. A column no span covers takes §2.3's default width and has extent.
    /// </remarks>
    private static bool HasVisibleColumn(Sheet sheet, CellRange used)
    {
        foreach (ColumnSpan? span in SheetGridBuilder.WinningSpans(sheet.Columns, used))
        {
            if (!SheetGridBuilder.ColumnIsHidden(span))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The bounding rectangle of every cell significant under §4.2 (a), (b) and (c), or
    /// <see langword="null"/> when the sheet has none.
    /// </summary>
    private static CellRange? SignificantBounds(Sheet sheet, StyleTable styles)
    {
        CellRange? bounds = null;

        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                if (IsSignificant(cell, styles))
                {
                    Extend(ref bounds, new CellRange(cell.Ref, cell.Ref));
                }
            }
        }

        // (c) "it lies inside a merged range that contains a cell significant under (a) or (b)" —
        // so the whole merged rectangle joins the union, which is how a merge anchored inside the
        // data block but running past it extends the range. (d) and (e) are deliberately not part
        // of the test: §4.2 names (a) and (b) and no more.
        foreach (CellRange merge in sheet.Merges)
        {
            if (ContainsSignificant(sheet, styles, merge))
            {
                Extend(ref bounds, merge);
            }
        }

        return bounds;
    }

    /// <summary>Whether any cell inside <paramref name="merge"/> is significant under (a) or (b).</summary>
    /// <remarks>
    /// Both walks start from a binary search rather than from the front of the list, because
    /// FS-12 §5 admits 150 000 merged ranges on a sheet that may hold a million cells and a scan
    /// from the front per merge would be quadratic on input the engine is required to survive.
    /// FS-01 §4.1 states the two orderings this leans on — rows ascending by
    /// <see cref="Row.Index1"/>, cells ascending by column — and §3 normalises a file that arrives
    /// otherwise (W1030).
    /// </remarks>
    private static bool ContainsSignificant(Sheet sheet, StyleTable styles, CellRange merge)
    {
        for (int index = FirstAtOrAfter(sheet.Rows, merge.From.Row1, static row => row.Index1);
            index < sheet.Rows.Count && sheet.Rows[index].Index1 <= merge.To.Row1;
            index++)
        {
            IReadOnlyList<Cell> cells = sheet.Rows[index].Cells;
            for (int at = FirstAtOrAfter(cells, merge.From.Col1, static cell => cell.Ref.Col1);
                at < cells.Count && cells[at].Ref.Col1 <= merge.To.Col1;
                at++)
            {
                if (IsSignificant(cells[at], styles))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>§4.2 (a) and (b) for one cell that exists in <c>sheetData</c>.</summary>
    private static bool IsSignificant(Cell cell, StyleTable styles) =>
        HasContent(cell.Value) || StatesPaintedStyle(cell, styles);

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
        if (cell.XfIndex is not int xf)
        {
            return false;
        }

        CellFormat format = styles.Resolve(xf);
        return StatesAFill(styles, format.FillId) || DrawsAnEdge(styles.ResolveBorder(format.BorderId));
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

    /// <summary>Whether a border record draws any of §4.2(b)'s <b>four</b> edges.</summary>
    /// <remarks>
    /// Not <see cref="BorderRecord.IsDrawn"/>, which counts the diagonal as a fifth side. §4.2(b)
    /// says "any of its four borders", and the difference is a real cell: one carrying nothing but
    /// a diagonal stroke is not significant under this rule.
    /// </remarks>
    private static bool DrawsAnEdge(BorderRecord border) =>
        border.Left.IsDrawn || border.Right.IsDrawn || border.Top.IsDrawn || border.Bottom.IsDrawn;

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
    /// trivially ordered, and <see cref="IConditionalFormatFacets.PaintedBounds"/> is declared to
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
