using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8's opening paragraph where the page walk is the subject: the shapes that tell a cadence
/// of "the cell" apart from one of "the drawing", for the per-cell records the section writes.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RotationPageWalkTests"/> asks this of <b>W3017</b>, whose cadence §16 words over the
/// sheet. These rows ask it of everything else §8 records — the entries whose cadence is the cell —
/// and no committed fixture can, for that suite's reason: a fixture stating A4 portrait and a fixed
/// row height is <b>one page</b>, and on a single page every cadence agrees. The pass runs per cell
/// <em>and per page</em>, so a count taken where the ops are emitted would make every number this
/// section contributes a property of the paper: the same sheet at another <c>@paperSize</c>,
/// <c>@scale</c> or print area would publish different counts for identical ink.
/// </para>
/// <para>
/// Each row is written so that the number a per-drawing count would produce is <em>different</em>
/// from the number the row states, and each asserts the drawing count beside the record count — the
/// ink really is on both pages, and the assertion says so rather than leaving the two readings to
/// agree by accident. The answer is decided in <see cref="CellRecordLedger"/> and
/// <see cref="CellRecord"/> and nowhere else.
/// </para>
/// <para>
/// <c>F-LAY-halign</c> and <c>F-LAY-valign</c> are the probes for the first rows because §8.2 and
/// §8.3 record them for <em>every</em> drawn cell, which makes the expected count a cell census of
/// the sheet and leaves no room for a shape that happens to record nothing. The fourth moves to the
/// pair of records that could not be fixed by de-duplicating entries — <b>W3010</b>, which one cell
/// legitimately owes twice.
/// </para>
/// <para>
/// <b>The last six rows are the other half of the paragraph</b>, and they need two different shapes.
/// Those rows are about <see cref="CellRecordArm"/>: the records owed by the drawings that
/// <em>take</em> them, because their trigger or their status reads what the page handed the drawing.
/// <b>Four read the box</b>, which FS-03 <b>OPEN-43</b>'s rect can hand one anchor cell two of; the
/// rows above cannot reach that — every shape but that rect's gives each drawing the same width — so
/// those four lay one merged anchor out twice through one pass at two stated widths
/// (<see cref="TwoWidths"/>), three of them proving a drawing that takes no arm does not answer for
/// the one that does, and the fourth that two drawings taking one arm still write one record.
/// <b>Two read the page segment</b>, which §6.1's repeated title columns hand one <em>ordinary</em>
/// cell two of, and those go through the engine like the rows above rather than through
/// <see cref="TwoWidths"/>: <c>CellSpill.Applies</c> excludes merged cells outright, so the seam that
/// reaches the other four cannot reach these, and the shape that does is a workbook the real
/// paginator cuts into two column strips.
/// </para>
/// <para>
/// The models are built by hand in <see cref="RotationPageWalkTests"/>' shape — Letter portrait with
/// the Normal margin preset, every row stating a fixed height so that a manual break, and not §3.2's
/// auto height, decides where a page ends.
/// </para>
/// </remarks>
public sealed class CellRecordPageWalkTests
{
    /// <summary>The height every row of these models states.</summary>
    private const double RowPt = 60.0;

    /// <summary>The <c>cellXfs</c> index of the one justified format these models use.</summary>
    private const int JustifiedXf = 1;

    /// <summary>The <c>cellXfs</c> index of the one right-aligned format these models use.</summary>
    private const int RightXf = 2;

    /// <summary>The <c>cellXfs</c> index of the one wrapped format these models use.</summary>
    private const int WrappedXf = 3;

    /// <summary>The merged anchor the seam rows lay out twice.</summary>
    private const string Anchor = "B3";

    /// <summary>How many columns that range spans — <c>B3:G3</c>.</summary>
    private const int MergedColumns = 7;

    /// <summary>Each member column's own width, which only the grid reads: the site carries the range's.</summary>
    private const double MemberWidthPt = 60.0;

    /// <summary>The MDW these models state, as <c>LAY/hash-hinting-budget</c>'s do.</summary>
    private const int MdwPx = 7;

    /// <summary>The <c>WidthPt</c> of the drawing that holds the range's middle members.</summary>
    private const double WideWidthPt = 303.0;

    /// <summary>The <c>WidthPt</c> of the drawing that holds only its two ends, across the seam.</summary>
    private const double NarrowWidthPt = 24.0;

    /// <summary>A <c>numFmtId</c> for a code that is one digit and ten FS-02 §17 skips.</summary>
    private const int SkipFormatId = 165;

    /// <summary>That code. <c>W</c> is the skip subject <c>CellContentLayoutTests</c> also uses.</summary>
    private const string SkipCode = "@_W_W_W_W_W_W_W_W_W_W";

    /// <summary>The script <c>LineBreaker</c> names for <see cref="ThaiRun"/>.</summary>
    private const string ThaiScript = "Thai";

    /// <summary>Twelve Thai characters — <c>CellContentLayoutTests</c>' dictionary run.</summary>
    private const string ThaiRun = "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09";

    /// <summary><see cref="SkipFormatId"/>'s code, as a workbook's <c>numFmts</c>.</summary>
    private static readonly Dictionary<int, string> SkipCodes = new() { [SkipFormatId] = SkipCode };

    /// <summary>The pass whose report-writing route the last row censuses.</summary>
    private const string Pass = "src/Rendlio.Layout/CellContentLayout.cs";

    /// <summary>Text several columns wider than the ten-character columns these models state.</summary>
    private static readonly string Wide = new('W', 40);

    [Fact]
    public void A_cell_in_a_repeated_title_band_is_drawn_on_every_page_and_recorded_once()
    {
        // §6.1's band is the cheapest way to draw one sheet cell on two pages: row 1 is repeated at
        // the top of every page, so A1 is laid out — and recorded — once per page. The sheet holds
        // five cells and the pages draw six.
        Sheet sheet = Sheet5() with { Print = Breaks(rowsAfter: 3) };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // The precondition the claim rests on: A1's ink really is on both pages. Rows 1-3 on the
        // first, the repeated band plus rows 4-5 on the second.
        run.Texts(0).Count.ShouldBe(3);
        run.Texts(1).Count.ShouldBe(3);

        // The claim. Five cells, not the six that were drawn.
        run.Count(Features.F_LAY_Halign).ShouldBe(5);
        run.Count(Features.F_LAY_Valign).ShouldBe(5);

        // And the drawing count really is the larger number, so the two readings are told apart here
        // rather than agreeing by accident the way they do on a one-page fixture.
        (run.Texts(0).Count + run.Texts(1).Count).ShouldBe(6);
    }

    [Fact]
    public void A_merge_crossing_a_row_band_boundary_is_laid_out_by_both_pages_and_recorded_once()
    {
        // §8.9's other half of the same trap: "every page draws it clipped to that page's slice", and
        // each of those pages lays the anchor's content out again from the union rect. B2:B5 spans a
        // manual break after row 3, so the anchor is laid out twice and the sheet still holds six
        // cells — A1-A5 and the anchor B2.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, TestSheets.Text("A1", "body")),
                Row(2, TestSheets.Text("A2", "body"), TestSheets.Text("B2", "merged")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body")),
            ],
            [TestSheets.Range("B2", "B5")],
            Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet]);

        run.Pages.ShouldBe(2);

        // The range really did cross, which is what made the second layout of B2 happen at all (§8.9).
        run.Report.Warnings(LayoutWarnings.MergeCrossesPageBreak).ShouldHaveSingleItem();

        // B2's ink is on both pages: rows 1-3 plus the anchor on the first, rows 4-5 plus the anchor
        // again on the second.
        run.Texts(0).Count.ShouldBe(4);
        run.Texts(1).Count.ShouldBe(3);

        // Six cells, not the seven that were drawn.
        run.Count(Features.F_LAY_Halign).ShouldBe(6);
        run.Count(Features.F_LAY_Valign).ShouldBe(6);
    }

    [Fact]
    public void The_same_reference_on_two_sheets_is_two_cells()
    {
        // The shape a ledger keyed on the cell reference alone would swallow: one A1 reference names
        // a cell on every sheet of the workbook, so the second sheet's A1 would read as a cell
        // already recorded and the workbook would publish one occurrence where it owes two.
        Sheet first = TestSheets.Of([Row(1, TestSheets.Text("A1", "body"))], columns: Columns(2));
        Sheet second = TestSheets.Of(
            [Row(1, TestSheets.Text("A1", "body"))],
            columns: Columns(2),
            name: "Sheet2",
            index: 1);

        Run run = Lay([first, second]);

        run.Pages.ShouldBe(2);
        run.Count(Features.F_LAY_Halign).ShouldBe(2);

        // And each occurrence is attributed to its own sheet, which is the half a bare count cannot
        // show: two entries at one location would also count two.
        FeatureEntry halign = run.Report.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered)!;
        halign.Locations.Select(where => where.Sheet).ShouldBe(["Sheet1", "Sheet2"]);
        halign.Locations.Select(where => where.Ref).ShouldBe(["A1", "A1"]);
    }

    [Fact]
    public void A_cell_owing_W3010_on_both_axes_writes_the_pair_once_and_not_once_per_page()
    {
        // The record a fix that de-duplicated *entries* would break instead of mend. §8.2 and §8.3
        // each own their axis, so a cell whose horizontal AND vertical alignment both take their M4
        // fallback owes W3010 twice — two rows at one location, naming two different fallbacks — and
        // `F-LAY-halign-justify` once, the id covering "horizontal & vertical". Put that cell in
        // §6.1's band and the two readings separate: a per-drawing count writes four rows, a set of
        // (code, location) pairs writes one, and the section's own cadence writes two.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, TestSheets.Text("A1", "justified", JustifiedXf)),
                Row(2, TestSheets.Text("A2", "body")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body")),
            ],
            columns: Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // A1 is drawn on both pages, as the band and as its own row.
        (run.Texts(0).Count + run.Texts(1).Count).ShouldBe(6);

        // Two rows, one per axis, and the fallbacks are the two the section names — so this is the
        // legitimate pair and not one row counted twice.
        IReadOnlyList<ReportWarning> fallbacks = run.Report.Warnings(LayoutWarnings.AlignmentApproximated);
        fallbacks.Count.ShouldBe(2);
        fallbacks[0].Message.ShouldContain(CellContentLayout.HorizontalFallback);
        fallbacks[1].Message.ShouldContain(CellContentLayout.VerticalFallback);
        fallbacks.Select(warning => warning.Location!.Ref).ShouldBe(["A1", "A1"]);

        // One occurrence of the id however many axes fell back, and once for the cell however many
        // pages drew it.
        run.Report.Feature(Features.F_LAY_HalignJustify, FeatureStatus.Approximated)!.Count.ShouldBe(1);

        // The four cells that aligned normally still each record their own, so the gate drops
        // repeats rather than everything after the first cell.
        run.Count(Features.F_LAY_Halign).ShouldBe(4);
    }

    [Fact]
    public void A_drawing_that_fits_does_not_answer_for_a_narrower_ones_shrink_floor()
    {
        // §8.7 step 4, across FS-03 OPEN-43's seam. The rect a range spanning a repeated title
        // COLUMN seam projects to is the box its drawn members occupy and not its sheet-space union,
        // so one anchor cell is handed a different `wIn` on each page — and `ShrinkFit.Search` is
        // given `innerWidth − indentPt`, so the search's OUTCOME is a function of the page. The wide
        // drawing shrinks and fits; the narrow one reaches OPEN-4's floor with the text still too
        // wide, which is the section's one deviation.
        //
        // Gated on the cell's first drawing, the narrow page's `F-LAY-shrink approximated` and its
        // W3011 would BOTH be dropped: the report would publish `rendered` for a cell that on the
        // page which drew it was clipped at the floor, with no warning row anywhere. That is the
        // silence FS-00 §3 R2 forbids, and it is why `CellRecordArm.ShrinkFloor` is asked its own
        // question. RE-1401 review round 1 found this arm riding §8.1's gate.
        CompatibilityReport two = TwoWidths(Long(), Shrink(), WideWidthPt, NarrowWidthPt);

        // The premise, read off the report rather than transcribed: the wide drawing really did fit
        // — only the `Fits` arm writes `rendered` — so the entry below is the narrow drawing's.
        two.Feature(Features.F_LAY_Shrink, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);

        FeatureEntry floor = two.Feature(Features.F_LAY_Shrink, FeatureStatus.Approximated).ShouldNotBeNull();
        floor.Count.ShouldBe(1);
        floor.Detail.ShouldBe(CellContentLayout.ShrinkFloorApproximatedDetail);
        floor.Locations.ShouldHaveSingleItem().Ref.ShouldBe(Anchor);

        // …and the deviation carries its warning. One row, at the anchor: the arm was taken once.
        two.Warnings(LayoutWarnings.ShrinkToFitFloorReached)
            .ShouldHaveSingleItem()
            .Location.ShouldNotBeNull()
            .Ref.ShouldBe(Anchor);
    }

    [Fact]
    public void A_drawing_that_needed_no_break_does_not_answer_for_a_narrower_ones_dictionary_spill()
    {
        // §8.5's closing paragraph across the same seam. UAX #14 gives Thai class SA and leaves its
        // breaking to a dictionary this engine has none of, so the run comes back as ONE break-unit;
        // whether step 2 then has to place it alone and let it overflow is a question about THIS
        // drawing's box. The wide drawing holds the run outright — no break taken, nothing placed
        // over the box, nothing to report — and the narrow one spills it.
        //
        // So the record is the SECOND drawing's, and the cell's first drawing would have answered
        // for it: FS-06 §12's deviation would then be recorded nowhere at all, for a page that
        // clipped a Thai run where a dictionary would have divided it.
        CompatibilityReport two = TwoWidths(Thai(), Wrapped(), WideWidthPt, NarrowWidthPt);

        FeatureEntry entry = two.Feature(Features.F_TXT_Linebreak, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail([ThaiScript]));
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe(Anchor);

        // The premise the claim rests on, and the half that makes it an assertion about WHICH
        // drawing wrote: the wide drawing wrapped faithfully — `F-LAY-wrap rendered`, which only a
        // drawing no line of which was pushed out of its box writes — so the entry above is not its.
        two.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_drawing_whose_lines_fit_does_not_answer_for_a_narrower_ones_forced_spill()
    {
        // §8.5 step 4 and OPEN-41, across the same seam. A line over `wIn − indentPt` whose OWN TEXT
        // fits is a line the FS-02 §17 skips on it pushed out — forced rather than chosen, and the
        // one thing §8.5 licenses nothing about. Both halves of that subtraction are measured
        // against this drawing's box, so the wide drawing holds the whole line and the narrow one
        // has the skips carry it outside.
        //
        // `F-LAY-wrap`'s TRIGGER rides the drawing's gate — "wrapped, or more than one line" reads
        // the flag and the hard breaks — and its STATUS does not. Sharing the one gate would publish
        // `rendered` from the wide drawing and drop the narrow one's `approximated`, so the report
        // would say a cell whose line was pushed out of its box was wrapped faithfully.
        CompatibilityReport two = TwoWidths(
            Skipped(),
            Wrapped(SkipFormatId),
            WideWidthPt,
            NarrowWidthPt,
            SkipCodes);

        FeatureEntry entry = two.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CellContentLayout.WrapSkipOverflowApproximatedDetail);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe(Anchor);

        // The premise: the wide drawing wrote the `rendered` entry, so its line was inside its box
        // and the `approximated` one above is the narrow drawing's.
        two.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);

        // And no warning beside it: FS-03 §16 has no row for a wrapped line that overflows and
        // FS-00 §15 rule 2 bans inventing one. The occurrence is the whole of what R2 asks for.
        two.Warnings(LayoutWarnings.ShrinkToFitFloorReached).ShouldBeEmpty();
    }

    [Fact]
    public void An_arm_two_drawings_of_one_cell_both_take_is_still_one_record()
    {
        // The complement of the three rows above, and what stops them passing on a ledger that
        // answered every arm `true`. Both drawings are handed the SAME width — which is what every
        // shape but OPEN-43's rect does, since a repeated title row's cells carry their own column's
        // §2 width and a merged range carries its union's — so both take the arm and the count is
        // one. A per-drawing write publishes two here, which is the inflation the gate exists to
        // remove; the three rows above cannot see it, because there only one drawing takes the arm.
        CompatibilityReport floor = TwoWidths(Long(), Shrink(), NarrowWidthPt, NarrowWidthPt);
        floor.Feature(Features.F_LAY_Shrink, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        floor.Warnings(LayoutWarnings.ShrinkToFitFloorReached).ShouldHaveSingleItem();

        CompatibilityReport dictionary = TwoWidths(Thai(), Wrapped(), NarrowWidthPt, NarrowWidthPt);
        dictionary.Feature(Features.F_TXT_Linebreak, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        CompatibilityReport skips = TwoWidths(
            Skipped(),
            Wrapped(SkipFormatId),
            NarrowWidthPt,
            NarrowWidthPt,
            SkipCodes);
        skips.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        // And the arms really are separate memories rather than one: the cell above took the forced
        // spill on both drawings and never took the floor, so nothing the wrap arm remembered can
        // have been what silenced a second `F-LAY-shrink`.
        skips.Feature(Features.F_LAY_Shrink, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void A_drawing_whose_band_reached_no_neighbour_does_not_answer_for_the_title_bands_spill()
    {
        // §8.8 across §6.1's title-COLUMN seam — the other page-scoped input §8's opening paragraph
        // names, and the one that reaches ORDINARY cells: OPEN-43's rect needs a merged range and
        // `CellSpill.Applies` excludes merged cells, so no shape above can reach this one.
        //
        // The two segments this cell is handed are NOT nested, which is the whole of the mechanism.
        // §6.1's titles are taken from the sheet "even when the print area excludes them"
        // (SheetPaginator.GridRange widens the area's grid for exactly that), so with titles $A:$B
        // over a print area that starts at B, `RepeatsTitles` is `first > LastTitleIndex` and the two
        // strips fall either side of it:
        //
        //   page 1  the strip [B..B] STARTS the area, so it repeats no titles and B1 is drawn in its
        //           body band. The leftward walk is bounded at B and never enters its loop: no
        //           neighbour is admitted and there is nothing to record.
        //   page 2  the strip [C..D] repeats them, so B1 is drawn in the band [A..B], whose left edge
        //           is A. The walk admits the empty A and the cell spills into it — `rendered`.
        //
        // On the drawing's gate the second page's `rendered` is dropped: the first drawing has spoken
        // for the cell, and the report would never say that its text reached a neighbour.
        Sheet sheet = TestSheets.Of(
            [Row(1, TestSheets.Text("B1", Wide, RightXf), TestSheets.Text("D1", "body"))],
            columns: Columns(4)) with
        {
            Print = ColumnBreaks(colsAfter: 2),
        };

        Run run = Lay([sheet], TitleColumns(first: 1, last: 2), PrintArea("B1", "D1"));

        // The premises, read off the run rather than transcribed. Two strips, the titles really
        // resolved (§6.1's own entry), and B1's ink on both pages — alone in the body strip on the
        // first, in the repeated band beside D1 on the second.
        run.Pages.ShouldBe(2);
        run.Count(Features.F_LAY_Titles).ShouldBe(1);
        run.Texts(0).Count.ShouldBe(1);
        run.Texts(1).Count.ShouldBe(2);

        // The claim, which the cell's gate would have swallowed.
        FeatureEntry spilled = run.Report.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).ShouldNotBeNull();
        spilled.Count.ShouldBe(1);
        spilled.Locations.ShouldHaveSingleItem().Ref.ShouldBe("B1");
    }

    [Fact]
    public void Two_drawings_of_one_cell_that_both_spill_are_still_one_record_each()
    {
        // The anti-vacuity control for the row above, and what stops it passing on a ledger that
        // answered every arm `true`. §6.1's repeated title ROW draws one cell on every page at the
        // SAME column band, so both drawings take both §8.8 arms and each count is one; a per-drawing
        // write publishes two. A1 overflows into the empty B1 — admitted on both pages — and is drawn wider
        // than Excel counts it, so that the end of the range cuts it on both.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, new Cell(
                    new CellRef(1, 1),
                    new ModelValue.Text(new RichText([new RichRun(Wide, new RunProperties("Arial Narrow", null, null, null, null, null, null, null, null))])),
                    XfIndex: null,
                    Formula: null)),
                Row(2, TestSheets.Text("A2", "body")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body"), TestSheets.Text("B5", "body")),
            ],
            columns: Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // A1's ink is on both pages: rows 1-3 on the first, the repeated band plus rows 4-5 on the
        // second, where row 5 carries the cell that puts column B inside the used range at all.
        run.Texts(0).Count.ShouldBe(3);
        run.Texts(1).Count.ShouldBe(4);

        // One record each, not two.
        run.Report.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Report.Feature(Features.F_LAY_Spill, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_letter_from_another_font_is_counted_where_it_is_drawn_and_not_where_a_row_is_measured()
    {
        // Two wrapped headings in a row that states no height, so §3.2 lays both out to measure the row before
        // the page does; and the row is a title, so the second page draws them again. Carlito has no Hebrew
        // letter and Liberation Sans has, so each of the three passes takes the letter from there. FS-06 §6.4
        // counts the cell once, where it is drawn first.
        const string Heading = "heading over two lines: א";
        Sheet sheet = TestSheets.Of(
            [
                TestSheets.PlainRow(1, TestSheets.Text("A1", Heading, WrappedXf), TestSheets.Text("B1", Heading, WrappedXf)),
                Row(2, TestSheets.Text("A2", "body")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
            ],
            columns: Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };
        ReportBuilder fonts = new(LayoutEngineRun.Messages);

        Run run = LayWithFonts([sheet], fonts, TitleRows(first: 1, last: 1));

        // The premises: the row grew to lines §8.5 broke, and both headings are on both pages.
        run.Pages.ShouldBe(2);
        foreach (int page in (ReadOnlySpan<int>)[0, 1])
        {
            run.Texts(page).Count(static op => op.Unicode.Contains('א', StringComparison.Ordinal)).ShouldBe(2);
            run.Texts(page).Select(static op => op.YBaselinePt).Distinct().Count().ShouldBeGreaterThan(3 - page);
        }

        FeatureEntry hops = LayoutReport.Seal(fonts)
            .Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        hops.Locations.Select(static location => location.Ref).ShouldBe(["A1", "B1"]);
        hops.Count.ShouldBe(2);
    }

    [Fact]
    public void A_letter_from_another_font_is_counted_once_in_a_text_that_is_tried_on_the_next_page()
    {
        // Two texts beside the edge of the first page, each with a Hebrew letter that Carlito lacks. The second
        // page tries both: one ends before the edge and the other runs over it.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, TestSheets.Text("A1", "א ends in column B")),
                Row(2, TestSheets.Text("A2", "א runs over the edge of the page and on to the next one")),
                Row(3, TestSheets.Text("A3", "body"), TestSheets.Text("D3", "body")),
            ],
            columns: Columns(4)) with
        {
            Print = ColumnBreaks(colsAfter: 2),
        };
        ReportBuilder fonts = new(LayoutEngineRun.Messages);

        Run run = LayWithFonts([sheet], fonts);

        run.Pages.ShouldBe(2);
        run.Texts(0).Count(static op => op.Unicode.Contains('א', StringComparison.Ordinal)).ShouldBe(2);
        run.Texts(1).Count(static op => op.Unicode.Contains('א', StringComparison.Ordinal)).ShouldBe(1);

        FeatureEntry hops = LayoutReport.Seal(fonts)
            .Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        hops.Locations.Select(static location => location.Ref).ShouldBe(["A1", "A2"]);
        hops.Count.ShouldBe(2);
    }

    [Fact]
    public void A_merged_range_whose_columns_are_all_hidden_says_nothing_of_its_text()
    {
        // The text is longer than the range by all of its length, and nobody misses it: Excel shows none of it either.
        Sheet sheet = TestSheets.Of(
            [Row(1, TestSheets.Text("A1", Wide), TestSheets.Text("C1", "body"))],
            merges: [TestSheets.Range("A1", "B1")],
            columns: [TestSheets.HiddenColumns(1, 2)]);

        Run run = Lay([sheet]);

        run.Texts(0).ShouldHaveSingleItem();
        run.Report.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).ShouldBeNull();
        run.Report.Feature(Features.F_LAY_Spill, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void The_pass_reaches_the_accumulator_only_for_the_record_whose_cadence_is_not_the_cell()
    {
        // The rows above assert the cadence of the records that exist. This one asserts it of the
        // records that do not yet, and it is the half the class cannot express in C#: `_report` is a
        // field of `CellContentLayout`, so every method in the file can still reach the accumulator
        // directly, and a per-cell entry written that way would be back at one occurrence per page
        // that drew the cell with nothing above it going red.
        //
        // That is not a hypothetical. RE-1368 found the class at `F-NUM-hash-fill` and guarded that
        // one record; RE-1401 had to generalise the same guard to the other thirteen sites, and its
        // own review round 1 found four arms riding the wrong gate. The invariant is stated in
        // `CellRecord`'s remarks — "expressed as the only writer the pass holds, it is a rule a later
        // record cannot help but obey" — and holds only while nothing in the pass takes the other
        // route. So the route is what is asserted.
        //
        // Comments are cut first: this file discusses `_report` in prose three times, and a census
        // its own commentary satisfies would pass for the wrong reason.
        string[] lines = RepoPaths.Lines(Pass);
        string[] code = [.. lines.Select(static line =>
        {
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? line : line[..comment];
        })];

        // The defect itself, named the way it would be written.
        code.Where(static line =>
                line.Contains("_report.Add(", StringComparison.Ordinal)
                || line.Contains("_report.Warn(", StringComparison.Ordinal))
            .ShouldBeEmpty(
                $"A per-cell record in '{Pass}' writes to the accumulator directly. FS-03 §8's pass "
                + "runs per cell AND per page, so such an entry counts the cell once per page that "
                + "drew it and the number becomes a property of the paper. Write it through the "
                + "`CellRecord` the pass already builds — and if its cadence is genuinely not the "
                + "cell, say so in FS-03's own row the way §16's W3017 and §8.9's W3013 do.");

        // And the routes by which it could be reached indirectly, pinned by shape. A new line here
        // is not a failure to fix by editing this list: it is the cadence question being asked
        // again, and it wants the answer written in FS-03 before the list grows.
        code.Where(static line => line.Contains("_report", StringComparison.Ordinal))
            .Select(static line => line.Trim())
            .ShouldBe(
                [
                    "private readonly ReportBuilder _report;",
                    "_report = report;",
                    "new(_report, location, _cellRecords, sheet, cellRef, _draws);",
                    "_rotatedRuns.Report(_report, sheetName);",
                ],
                "The pass reaches `ReportBuilder` somewhere new. The two sanctioned reaches are "
                + "`RotatedRunLedger` (§16's W3017, whose cadence is the sheet) and the `CellRecord` "
                + "every per-cell entry is written through (§8's, whose cadence is the cell). A third "
                + "needs its own FS-03 row saying which cadence it has.");
    }

    /// <summary>One merged anchor laid out twice through one pass, as two pages of a seam reach it.</summary>
    /// <param name="value">What the anchor holds.</param>
    /// <param name="format">Its effective format.</param>
    /// <param name="first">The <c>WidthPt</c> of the drawing the walk reaches first (§6.4's order).</param>
    /// <param name="second">The second drawing's.</param>
    /// <param name="numberFormats">The codes the workbook declares, or <see langword="null"/> for none.</param>
    /// <returns>The sealed report both drawings wrote into.</returns>
    /// <remarks>
    /// <para>
    /// Through <see cref="CellContentLayout"/> directly rather than through the engine: what has to differ
    /// between the two calls is <c>CellSite.WidthPt</c> and nothing else, and driving it from a
    /// paginating workbook would need a paper size chosen to cut FS-03 <b>OPEN-43</b>'s title-column
    /// seam — which would assert the pagination as much as the record. The site is
    /// <c>PageContent.PaintMerge</c>'s: the anchor, the range as <c>Merge</c>, and the projected
    /// width. That the seam yields two widths for one anchor is
    /// <c>MergeLayoutTests.A_page_that_repeats_titles_projects_from_the_band_the_range_reaches</c>'
    /// and is not re-measured here; what these rows are for is what §8 then records from them.
    /// </para>
    /// <para>
    /// The FS-06 stage keeps a builder of its own, as <see cref="Lay"/> does, so that the
    /// substitution FS-06 §3 makes for the Calibri this table declares does not land in the report a
    /// §8 assertion reads.
    /// </para>
    /// </remarks>
    private static CompatibilityReport TwoWidths(
        ModelValue value,
        CellFormat format,
        double first,
        double second,
        IReadOnlyDictionary<int, string>? numberFormats = null)
    {
        ReportBuilder builder = LayoutReport.Builder();
        using var text = TextStage.Create();

        StyleTable styles = Table(format, numberFormats);
        var pass = new CellContentLayout(
            text.Shaper,
            new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, builder),
            styles,
            builder);

        var anchor = new Cell(TestSheets.Ref(Anchor), value, XfIndex: 0, Formula: null);
        var merge = new CellRange(new CellRef(3, 2), new CellRef(3, MergedColumns));
        Sheet sheet = TestSheets.Of([TestSheets.PlainRow(3, anchor)], merges: [merge]);
        var grid = new SheetGrid(
            [.. Enumerable.Range(1, MergedColumns).Select(static at => new ColMetric(at, MemberWidthPt, Hidden: false))],
            [new RowMetric(3, RowPt, Hidden: false, AutoGrown: false)],
            MemberWidthPt,
            RowPt,
            MdwPx);

        CellSite Site(double widthPt) => new(
            sheet,
            sheet.Rows[0],
            anchor,
            format,
            widthPt,
            RowPt,
            FirstColumn: 2,
            LastColumn: MergedColumns,
            grid,
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed,
            Merge: merge);

        // In §6.4's page emission order, and the order is the whole point: the record each arm keeps
        // is the first of these two drawings that takes it.
        _ = pass.Layout(Site(first));
        _ = pass.Layout(Site(second));

        return LayoutReport.Seal(builder);
    }

    /// <summary>A style table of one <c>cellXfs</c> entry, over the codes a row declares.</summary>
    /// <param name="cellXf">The entry every cell here addresses as 0.</param>
    /// <param name="numberFormats">The workbook's <c>numFmts</c>, or <see langword="null"/> for none.</param>
    /// <returns>The table.</returns>
    private static StyleTable Table(CellFormat cellXf, IReadOnlyDictionary<int, string>? numberFormats) => new(
        [cellXf],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats ?? new Dictionary<int, string>(),
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

    /// <summary>An <c>xf</c> whose only claim is §8.7's <c>shrinkToFit</c>.</summary>
    /// <returns>The format.</returns>
    private static CellFormat Shrink() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { ShrinkToFit = true },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>An <c>xf</c> whose only claims are §8.5's <c>wrapText</c> and a number format.</summary>
    /// <param name="numberFormatId">The code's id, or <c>0</c> for <c>General</c>.</param>
    /// <returns>The format.</returns>
    private static CellFormat Wrapped(int numberFormatId = 0) => new(
        numberFormatId,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { WrapText = true },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>Text no size above §8.7's 1 pt floor fits into the narrow box.</summary>
    /// <returns>The value.</returns>
    private static ModelValue.Text Long() => new ModelValue.Text(RichText.Plain(new string('W', 120)));

    /// <summary>A Thai run UAX&#160;#14 offers no interior break opportunity inside.</summary>
    /// <returns>The value.</returns>
    /// <summary>One digit of text, which <see cref="SkipCode"/> gives nine skips.</summary>
    private static ModelValue.Text Skipped() => new ModelValue.Text(RichText.Plain("7"));

    private static ModelValue.Text Thai() => new ModelValue.Text(RichText.Plain(ThaiRun));

    /// <summary>One laid-out hand-built workbook: the document, its pages' ops and the stage's report.</summary>
    /// <param name="Ir">The document.</param>
    /// <param name="Report">The layout stage's report, sealed.</param>
    private sealed record Run(DocumentIr Ir, CompatibilityReport Report)
    {
        /// <summary>How many pages the document holds.</summary>
        internal int Pages => Ir.Pages.Count;

        /// <summary>The <c>text</c> ops on one page — one per cell this page drew.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <returns>The ops.</returns>
        internal IReadOnlyList<IrTextOp> Texts(int page) => [.. Ir.Pages[page].Ops.OfType<IrTextOp>()];

        /// <summary>How many occurrences one <c>rendered</c> feature id was recorded for.</summary>
        /// <param name="featureId">A generated <see cref="Features"/> constant.</param>
        /// <returns>The count, or <c>0</c> where the id has no entry at all.</returns>
        internal int Count([FeatureId] string featureId) =>
            Report.Feature(featureId, FeatureStatus.Rendered)?.Count ?? 0;
    }

    /// <summary>Lays a workbook out through the real engine, under the standing deterministic options.</summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <param name="names">The workbook's defined names.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The FS-06 stage keeps a builder of its own, as <see cref="RotationPageWalkTests"/> does, so
    /// that the substitution FS-06 §3 makes for the Calibri these models declare does not land in the
    /// report a §8 assertion reads.
    /// </remarks>
    private static Run Lay(IReadOnlyList<Sheet> sheets, params DefinedName[] names) => LayWithFonts(sheets, fonts: null, names);

    /// <summary>The same, with the FS-06 stage's own builder in the caller's hand.</summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <param name="fonts">What the FS-06 stage reports into, or <see langword="null"/> where no row reads it.</param>
    /// <param name="names">The workbook's defined names.</param>
    /// <returns>The run.</returns>
    private static Run LayWithFonts(IReadOnlyList<Sheet> sheets, ReportBuilder? fonts, params DefinedName[] names)
    {
        ReportBuilder builder = LayoutReport.Builder();
        var model = new WorkbookModel(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create(fonts);
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf(), Justified(), RightAligned(), Wrapped()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(model, LayoutEngineRun.Options, builder);

        return new Run(result.Ir, LayoutReport.Seal(builder));
    }

    /// <summary>Five rows of one cell each — the sheet the title-band row paginates.</summary>
    private static Sheet Sheet5() => TestSheets.Of(
        [
            Row(1, TestSheets.Text("A1", "body")),
            Row(2, TestSheets.Text("A2", "body")),
            Row(3, TestSheets.Text("A3", "body")),
            Row(4, TestSheets.Text("A4", "body")),
            Row(5, TestSheets.Text("A5", "body")),
        ],
        columns: Columns(2));

    /// <summary>Uniform columns of the width the pagination fixtures state.</summary>
    private static IReadOnlyList<ColumnSpan> Columns(int count) =>
        [new ColumnSpan(1, count, PaginationFixtures.TenChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)];

    /// <summary>A row stating a fixed height — what keeps §3.2's auto height out of the page count.</summary>
    private static Row Row(int index1, params Cell[] cells) => new(
        index1,
        RowPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>An <c>xf</c> whose only claim is §8.2's and §8.3's M4 values, on both axes.</summary>
    private static CellFormat Justified() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with
        {
            Horizontal = HorizontalAlignment.Justify,
            Vertical = VerticalAlignment.Justify,
        },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>An <c>xf</c> whose only claim is §8.2's <c>right</c>, which §8.8 step 1 spills left.</summary>
    private static CellFormat RightAligned() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { Horizontal = HorizontalAlignment.Right },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>§6.1's row band, as a defined name states it.</summary>
    private static DefinedName TitleRows(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        $"Sheet1!${first}:${last}",
        [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn)))]);

    /// <summary>§6.1's column band, the transpose of <see cref="TitleRows"/>.</summary>
    /// <param name="first">The band's first column, 1-based.</param>
    /// <param name="last">Its last, inclusive.</param>
    /// <returns>The name.</returns>
    /// <remarks>
    /// FS-01 §4.6 clamps a column range to rows 1..<see cref="CellRef.MaxRow"/>, which is what
    /// <see cref="NameAreaKind.ColumnRange"/> means and what <c>PrintNames.ResolveTitles</c> sorts
    /// this into.
    /// </remarks>
    private static DefinedName TitleColumns(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        $"Sheet1!${ColumnName(first)}:${ColumnName(last)}",
        [new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, first), new CellRef(CellRef.MaxRow, last)))]);

    /// <summary>A stated print area of one row (§4.1).</summary>
    private static DefinedName PrintArea(string from, string to) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        $"Sheet1!{from}:{to}",
        [new NameArea("Sheet1", NameAreaKind.Rectangle, TestSheets.Range(from, to))]);

    /// <summary>A column's A1 letters, for the text a defined name carries.</summary>
    private static string ColumnName(int column) => new CellRef(1, column).ToA1()[..^1];

    /// <summary>Print markup stating one manual row break and nothing else (§6.2).</summary>
    private static PrintSettings Breaks(int rowsAfter) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        PrintOptions: null,
        PageMargins: null,
        HeaderFooter: null,
        [new PageBreak(Id: rowsAfter, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
        ColumnBreaks: []);

    /// <summary>Print markup stating one manual column break and nothing else — <see cref="Breaks"/>' transpose.</summary>
    private static PrintSettings ColumnBreaks(int colsAfter) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        PrintOptions: null,
        PageMargins: null,
        HeaderFooter: null,
        RowBreaks: [],
        [new PageBreak(Id: colsAfter, Min: 0, Max: CellRef.MaxRow - 1, Manual: true)]);
}
