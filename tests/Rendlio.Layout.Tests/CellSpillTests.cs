using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.8's preconditions, its direction table and its admission walk, as expressions — the
/// clauses <c>spec/fixtures/LAY/spill</c> cannot each have a row for, and the walk's own edges.
/// </summary>
/// <remarks>
/// The fixture pins what a page draws; this pins the section clause by clause, including the
/// preconditions no workbook here declares (a shrink-to-fit cell, a rotated one, a stacked one, a
/// <c>justify</c> one) and the two rows of step 1's table — <c>fill</c> and <c>centerContinuous</c> —
/// that are "never" rather than a direction.
/// </remarks>
public sealed class CellSpillTests
{
    /// <summary>A column of this fixture-free sheet, in points.</summary>
    private const double WidthPt = 50.0;

    [Fact]
    public void The_preconditions_are_section_8_8s_six()
    {
        // "Applies only to: FS-02-classified text …, wrapText=0, no shrink, rotation = 0, not
        // merged, cell's own value non-empty". Each conjunct is negated on its own below, against a
        // base case that satisfies all six.
        Applies(CellAlignment.Default).ShouldBeTrue();

        foreach (ValueClass other in (ValueClass[])[ValueClass.Number, ValueClass.Date, ValueClass.Boolean, ValueClass.Error])
        {
            Applies(CellAlignment.Default, valueClass: other).ShouldBeFalse(other.ToString());
        }

        Applies(CellAlignment.Default with { WrapText = true }).ShouldBeFalse();
        Applies(CellAlignment.Default with { ShrinkToFit = true }).ShouldBeFalse();
        Applies(CellAlignment.Default with { TextRotation = 45 }).ShouldBeFalse();
        Applies(CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation }).ShouldBeFalse();
        Applies(CellAlignment.Default, merged: true).ShouldBeFalse();
        Applies(CellAlignment.Default, hasValue: false).ShouldBeFalse();
    }

    [Fact]
    public void An_alignment_that_implies_wrap_never_spills_although_it_states_no_wrapText()
    {
        // §8.2's `justify` row: "wraps (implies wrap even if wrapText=0)", and `distributed` is
        // "like justify". §8.8's own precondition is the flag, which both of these satisfy — and
        // §8.5 step 4 says "wrapped cells never spill", which is the sentence that decides them.
        Applies(CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify }).ShouldBeFalse();
        Applies(CellAlignment.Default with { Horizontal = HorizontalAlignment.Distributed }).ShouldBeFalse();

        // The flag alone would have said yes to both, which is what makes this a decision and not a
        // restatement of the clause above.
        CellAlignment justify = CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify };
        justify.WrapText.ShouldBeFalse();
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, false, true)]
    [InlineData(HorizontalAlignment.Right, true, false)]
    [InlineData(HorizontalAlignment.Center, true, true)]
    [InlineData(HorizontalAlignment.General, false, true)]
    [InlineData(HorizontalAlignment.Fill, false, false)]
    [InlineData(HorizontalAlignment.CenterContinuous, false, false)]
    public void Step_1s_direction_table_is_read_off_the_resolved_alignment(
        HorizontalAlignment alignment, bool left, bool right)
    {
        // "left-aligned → right; right-aligned → left; center → both …; fill/centerContinuous →
        // never." `general` is on the table through §8.2's classification, and §8.8's first
        // precondition makes its answer `left` every time it is reached: only text gets this far.
        SpillSides sides = CellSpill.SidesOf(
            CellContentLayout.HorizontalRule.Of(alignment, ValueClass.Text));

        sides.Left.ShouldBe(left);
        sides.Right.ShouldBe(right);
    }

    [Fact]
    public void The_walk_admits_an_absent_cell_and_a_style_only_one_and_stops_at_a_value()
    {
        // Step 2's first clause. B is absent from the row, C is present with a style and no
        // characters, D holds one — so two columns are admitted and the walk stops before the third.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Blank("C1", style: 3), TestSheets.Text("D1", "stop"));
        SpillExtent extent = CellSpill.Extend(Site(row, column: 1, last: 6), Right);

        extent.RightColumns.ShouldBe(2);
        extent.RightPt.ShouldBe(2.0 * WidthPt, LayoutConstants.Eps);
        extent.LeftColumns.ShouldBe(0);
        extent.LeftPt.ShouldBe(0.0);
    }

    [Fact]
    public void A_cell_of_whitespace_holds_a_value_and_stops_the_walk()
    {
        // §4.2(a)'s reading of a value, which step 2 borrows: "whitespace-only counts". A cell of
        // one space therefore stops the walk, and a cell of no characters at all does not — the one
        // whose text is empty stops nothing, so the walk runs on to the segment's edge.
        Row spaces = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("B1", " "));
        CellSpill.Extend(Site(spaces, column: 1, last: 6), Right).RightColumns.ShouldBe(0);

        Row empty = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("B1", string.Empty));
        CellSpill.Extend(Site(empty, column: 1, last: 6), Right).RightColumns.ShouldBe(5);
    }

    [Fact]
    public void A_member_of_any_merged_range_stops_the_walk_whatever_it_holds()
    {
        // Step 2's second clause. C1:D1 holds no value at all, so nothing but the range can be what
        // ends the extension at B.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 1, last: 6, merges: [TestSheets.Range("C1", "D1")]),
            Right);

        extent.RightColumns.ShouldBe(1);
    }

    [Fact]
    public void A_column_of_no_width_is_skipped_rather_than_admitted_or_blocking()
    {
        // Step 2's parenthesis: "width 0 blocks nothing — skip over it, it contributes 0 width."
        // Column C is hidden and holds a value, which is the shape the two clauses read opposite
        // ways (FS-03 OPEN-42): the parenthesis is the more specific sentence and wins, so the walk
        // passes over C and admits D beyond it.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("C1", "hidden"), TestSheets.Text("E1", "stop"));
        SheetGrid grid = Grid(hidden: 3);
        SpillExtent extent = CellSpill.Extend(Site(row, column: 1, last: 6, grid: grid), Right);

        extent.RightColumns.ShouldBe(2);
        extent.RightPt.ShouldBe(2.0 * WidthPt, LayoutConstants.Eps);
    }

    [Fact]
    public void The_walk_never_passes_the_page_segments_edges()
    {
        // "until the first non-admitting cell or the edge of the page strip." Nothing is in the way
        // on either side, so what stops each walk is the segment the page draws.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("D1", "wide"));

        CellSpill.Extend(Site(row, column: 4, first: 2, last: 6), Both).ShouldBe(
            new SpillExtent(2.0 * WidthPt, 2.0 * WidthPt, 2, 2));

        // A cell at either edge of its segment has nowhere to go on that side.
        CellSpill.Extend(Site(row, column: 4, first: 4, last: 4), Both).ShouldBe(SpillExtent.None);
    }

    [Fact]
    public void A_direction_the_table_withholds_is_never_walked()
    {
        // The walk is only run for the sides step 1 named, so a `fill` cell surrounded by empty
        // columns admits nothing — not because the neighbours refused, but because the section gives
        // it no direction.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("D1", "wide"));

        CellSpill.Extend(Site(row, column: 4, first: 1, last: 6), SpillSides.None).ShouldBe(SpillExtent.None);
        CellSpill.Extend(Site(row, column: 4, first: 1, last: 6), Right).RightColumns.ShouldBe(2);
    }

    [Fact]
    public void A_walk_that_ran_out_of_columns_at_a_trimmed_ranges_edge_says_so()
    {
        // FS-03 OPEN-46. Step 2 ends the extension "at the first non-admitting cell or the edge of
        // the page strip", and this is the second ending on a strip whose edge is also the outer
        // edge of a print range §4.2 trimmed — a rectangle derived from which cells are significant,
        // and one no clause of §4.2 widens for overflow text. Both sides are the same question, and
        // the flags are per side because a centred cell can meet a different ending on each.
        //
        // The range is B..F and not A..F, because A..F would not have been trimmed on the left at
        // all: the row's subject is the cells the overflow reaches, and there are none left of
        // column A. That case is the pair of rows below.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("D1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 4, first: 2, last: 6, trimmed: new PageBand(2, 6)),
            Both);

        extent.ShouldBe(new SpillExtent(2.0 * WidthPt, 2.0 * WidthPt, 2, 2, LeftAtTrimEdge: true, RightAtTrimEdge: true));
    }

    [Fact]
    public void A_range_that_starts_at_column_A_was_not_trimmed_on_the_left_and_reports_nothing()
    {
        // OPEN-46 asks whether an overflowing cell makes "the cells its overflow reaches"
        // significant, so it needs a cell out there to ask about. Leftwards from a range that
        // begins at column A there is none: A is the first column the format has, §4.2 removed
        // nothing on that side, and every one of the row's candidate answers — widen to the end of
        // the text, widen to the last column touched, do not widen — leaves this clip where it is.
        // An edge the FORMAT draws is as faithful as one the workbook drew.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 1, first: 1, last: 6, trimmed: new PageBand(1, 6)),
            Both);

        extent.LeftAtTrimEdge.ShouldBeFalse("column A has nothing to its left for §4.2 to have trimmed.");

        // The right side of the same walk is the control: same cell, same call, same range — and
        // there F IS followed by columns §4.2 left out, so the row's question has a subject.
        extent.RightAtTrimEdge.ShouldBeTrue();
        extent.RightColumns.ShouldBe(5);
    }

    [Fact]
    public void A_range_that_ends_at_the_last_column_the_format_has_reports_nothing_either()
    {
        // The mirror, at the other bound: a range ending at XFD has nothing past it, so a rightward
        // overflow there reaches no cell and OPEN-46's question has no subject. One clause per side,
        // and this is the one that says the right arm is not simply "the walk reached its bound".
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 1, first: 1, last: CellRef.MaxColumn, trimmed: new PageBand(1, CellRef.MaxColumn)),
            Right);

        extent.RightAtTrimEdge.ShouldBeFalse("XFD is the last column the format has.");

        // …and the walk did run to that bound rather than stopping early, so the silence above is
        // the new clause and not a refusal: the five stated columns admitted, and the columns past
        // the grid contribute nothing because they have no width (§8.8 step 2's parenthesis).
        extent.RightColumns.ShouldBe(5);
    }

    [Fact]
    public void A_range_that_ends_one_column_short_of_the_grid_still_has_a_cell_out_there()
    {
        // The mirror of `first: 2` above, at the other bound. One column past the range is all
        // OPEN-46's question needs to have a subject, so a range ending at XFC records where the
        // same range ending at XFD is silent — and this is the row that says so, because without
        // it the right clause is pinned only AT the bound: widening it to
        // `< CellRef.MaxColumn - 1` leaves every other row of this file, every OPEN-46 row of
        // `CellContentLayoutTests` and all three whole-pipeline fixtures green while silencing the
        // last column the format really has. The left side has this pair already (`first: 2`
        // records, `first: 1` does not); the right side did not.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 1, first: 1, last: CellRef.MaxColumn - 1, trimmed: new PageBand(1, CellRef.MaxColumn - 1)),
            Right);

        extent.RightAtTrimEdge.ShouldBeTrue("XFD lies past XFC, so §4.2 did leave a column out on this side.");

        // Same walk as the two rows above, so the silence there is the clause and not the width:
        // five stated columns admitted and the zero-width ones past the grid added nothing.
        extent.RightColumns.ShouldBe(5);
    }

    [Fact]
    public void A_cell_already_standing_on_the_ranges_last_column_ran_out_at_it()
    {
        // The degenerate walk, and the shape the three shipped whole-pipeline fixtures have: the
        // cell IS the last significant column, so the walk never enters its loop. That is still
        // step 2's second ending — it ran out of columns at the first one it looked at — and it is
        // the arm OPEN-46 was filed for, so it must not read as "a neighbour refused".
        Row row = TestSheets.PlainRow(1, TestSheets.Text("F1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 6, first: 6, last: 6, trimmed: new PageBand(1, 6)),
            Right);

        extent.RightColumns.ShouldBe(0);
        extent.RightAtTrimEdge.ShouldBeTrue();
        extent.LeftAtTrimEdge.ShouldBeFalse("step 1 gave this cell no leftward direction to walk.");
    }

    [Fact]
    public void A_strip_boundary_inside_the_range_is_not_the_ranges_edge()
    {
        // The other half of step 2's second ending, and the reason the flag is not simply "the walk
        // reached `stop`": a page break inside the print range is a boundary Excel prints against
        // too, so the text is cut there faithfully and nothing is owed. Same walk, same admitted
        // width — only the range's own last column moves.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));

        CellSpill.Extend(Site(row, column: 1, last: 4, trimmed: new PageBand(1, 6)), Right)
            .ShouldBe(new SpillExtent(0.0, 3.0 * WidthPt, 0, 3));

        // …and the same strip when the range does end there.
        CellSpill.Extend(Site(row, column: 1, last: 4, trimmed: new PageBand(1, 4)), Right)
            .RightAtTrimEdge.ShouldBeTrue();
    }

    [Fact]
    public void A_neighbour_that_refused_is_never_the_ranges_edge()
    {
        // Step 2's FIRST ending, standing on the range's own last column. A cell that holds a value
        // is an edge the workbook drew, so Excel stops there as well and the clip is faithful
        // however the range was decided — which is why the refusal has to win over the bound rather
        // than merely happen before it.
        Row valued = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("F1", "stop"));

        CellSpill.Extend(Site(valued, column: 1, last: 6, trimmed: new PageBand(1, 6)), Right)
            .ShouldBe(new SpillExtent(0.0, 4.0 * WidthPt, 0, 4));

        // A merged member at the edge is the same answer through step 2's other clause.
        Row merged = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));
        CellSpill.Extend(
                Site(merged, column: 1, last: 6, merges: [TestSheets.Range("F1", "F1")], trimmed: new PageBand(1, 6)),
                Right)
            .RightAtTrimEdge.ShouldBeFalse();
    }

    [Fact]
    public void An_explicit_print_area_has_no_trimmed_edge_to_report()
    {
        // §4.1's rectangle came from the workbook, so its edge is one the file drew and step 3's
        // "then clipped to the page body" already decides it. `TrimmedColumns` is null for such an
        // area, and that null is what keeps OPEN-46 to the shape §4.2 derives.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));

        CellSpill.Extend(Site(row, column: 1, last: 6, trimmed: null), Right)
            .ShouldBe(new SpillExtent(0.0, 5.0 * WidthPt, 0, 5));
    }

    [Fact]
    public void A_direction_the_table_withholds_reaches_no_edge_either()
    {
        // Step 1's two "never" rows do not walk, so they cannot run out of columns: a `fill` cell on
        // the range's last column is not an OPEN-46 occurrence, it is a cell §8.8 never reached.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("F1", "wide"));

        CellSpill.Extend(Site(row, column: 6, first: 6, last: 6, trimmed: new PageBand(1, 6)), SpillSides.None)
            .ShouldBe(SpillExtent.None);
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Should.Throw<ArgumentNullException>(() => CellSpill.Applies(null!, ValueClass.Text, merged: false, hasValue: true));
        Should.Throw<ArgumentNullException>(() => CellSpill.Extend(null!, Right));
    }

    private static SpillSides Right => new(Left: false, Right: true);

    private static SpillSides Both => new(Left: true, Right: true);

    private static bool Applies(
        CellAlignment alignment,
        ValueClass valueClass = ValueClass.Text,
        bool merged = false,
        bool hasValue = true) =>
        CellSpill.Applies(alignment, valueClass, merged, hasValue);

    /// <summary>Six columns of <see cref="WidthPt"/>, with one of them optionally at zero.</summary>
    private static SheetGrid Grid(int hidden = 0) => new(
        [.. Enumerable.Range(1, 6).Select(index => new ColMetric(
            index,
            index == hidden ? 0.0 : WidthPt,
            Hidden: index == hidden))],
        [new RowMetric(1, 15.0, Hidden: false, AutoGrown: false)],
        WidthPt,
        15.0,
        MdwPx: 7);

    private static CellSite Site(
        Row row,
        int column,
        int last,
        int first = 1,
        IReadOnlyList<CellRange>? merges = null,
        SheetGrid? grid = null,
        PageBand? trimmed = null)
    {
        Sheet sheet = TestSheets.Of([row], merges);
        Cell cell = row.Cells.Single(candidate => candidate.Ref.Col1 == column);

        return new CellSite(
            sheet,
            row,
            cell,
            CellFormat.Default,
            WidthPt,
            15.0,
            first,
            last,
            grid ?? Grid(),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed,
            TrimmedColumns: trimmed);
    }
}
