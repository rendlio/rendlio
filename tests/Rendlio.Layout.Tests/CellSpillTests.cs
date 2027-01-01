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
            CellContentLayout.HorizontalRule.Of(CellAlignment.Default with { Horizontal = alignment }, ValueClass.Text));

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
    public void A_cell_with_an_empty_text_holds_a_value_and_stops_the_walk()
    {
        // A cell of one space stops the walk, and so does one with no characters at all, which is what a formula
        // that answers "" leaves in the file: in Excel the text before it ends there. A cell that holds nothing
        // but a format stops nothing.
        Row spaces = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("B1", " "));
        CellSpill.Extend(Site(spaces, column: 1, last: 6), Right).RightColumns.ShouldBe(0);

        Row empty = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("B1", string.Empty));
        CellSpill.Extend(Site(empty, column: 1, last: 6), Right).RightColumns.ShouldBe(0);

        Row format = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Blank("B1", style: 0));
        CellSpill.Extend(Site(format, column: 1, last: 6), Right).RightColumns.ShouldBe(5);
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
        // Column C is hidden and holds a value: Excel prints the text over D all the same (measured,
        // FS-03 §8.8 step 2).
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"), TestSheets.Text("C1", "hidden"), TestSheets.Text("E1", "stop"));
        SheetGrid grid = Grid(hidden: 3);
        SpillExtent extent = CellSpill.Extend(Site(row, column: 1, last: 6, grid: grid), Right);

        extent.RightColumns.ShouldBe(2);
        extent.RightPt.ShouldBe(2.0 * WidthPt, LayoutConstants.Eps);
    }

    [Fact]
    public void The_walk_passes_the_edge_of_the_page_as_far_as_the_text_goes()
    {
        // Nothing is in the way on either side: up to the edge of the page every column is admitted, and
        // behind it as many as the text needs.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("D1", "wide"));

        CellSpill.Extend(Site(row, column: 4, first: 3, last: 5), Both).ShouldBe(
            new SpillExtent(WidthPt, WidthPt, 1, 1));
        CellSpill.Extend(Site(row, column: 4, first: 3, last: 5), Both, 2.5 * WidthPt, 1.5 * WidthPt).ShouldBe(
            new SpillExtent(3.0 * WidthPt, 2.0 * WidthPt, 3, 2));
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
        // Here the walk ends at the end of the automatic range (FS-03 §4.2). That range takes in every column a text touches in the width Excel gives it,
        // so a walk that ends here with text left over is that of a text drawn wider. Only the right
        // side can be such an edge: the range begins at column A, and the format has none before it.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("D1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 4, first: 1, last: 6, trimmed: new PageBand(1, 6)),
            Both);

        extent.ShouldBe(new SpillExtent(3.0 * WidthPt, 2.0 * WidthPt, 3, 2, RightAtTrimEdge: true));
    }

    [Fact]
    public void A_range_that_ends_at_the_last_column_the_format_has_reports_nothing_either()
    {
        // A range ending at XFD has nothing past it: this is the clause that says the flag is not
        // simply "the walk reached its bound".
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
        // A range ending at XFC records where the same range ending at XFD is silent. Without this
        // row the clause is pinned only at the bound itself.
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
        // The degenerate walk: the cell stands in the last column, so the walk never enters its loop.
        // That is still step 2's second ending and must not read as "a neighbour refused".
        Row row = TestSheets.PlainRow(1, TestSheets.Text("F1", "wide"));
        SpillExtent extent = CellSpill.Extend(
            Site(row, column: 6, first: 6, last: 6, trimmed: new PageBand(1, 6)),
            Right);

        extent.RightColumns.ShouldBe(0);
        extent.RightAtTrimEdge.ShouldBeTrue();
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
        // area.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("A1", "wide"));

        CellSpill.Extend(Site(row, column: 1, last: 6, trimmed: null), Right)
            .ShouldBe(new SpillExtent(0.0, 5.0 * WidthPt, 0, 5));
    }

    [Fact]
    public void A_direction_the_table_withholds_reaches_no_edge_either()
    {
        // Step 1's two "never" rows do not walk, so they cannot run out of columns: a `fill` cell on
        // the range's last column records nothing: §8.8 never reached it.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("F1", "wide"));

        CellSpill.Extend(Site(row, column: 6, first: 6, last: 6, trimmed: new PageBand(1, 6)), SpillSides.None)
            .ShouldBe(SpillExtent.None);
    }

    [Fact]
    public void A_run_of_hidden_columns_gone_over_at_once_changes_no_answer()
    {
        // Every choice of hidden columns beside the third of six, every page and range, and a text of every length.
        Row row = TestSheets.PlainRow(1, TestSheets.Text("C1", "a text"), TestSheets.Text("F1", "stops it"));
        foreach (int mask in Enumerable.Range(0, 64).Where(static mask => (mask & 0b100) == 0))
        {
            var plain = new SheetGrid(
                [.. Enumerable.Range(1, 6).Select(index => (mask >> (index - 1) & 1) == 1
                    ? new ColMetric(index, 0.0, Hidden: true)
                    : new ColMetric(index, WidthPt, Hidden: false))],
                [new RowMetric(1, 15.0, Hidden: false, AutoGrown: false)],
                WidthPt,
                15.0,
                MdwPx: 7);
            SheetGrid grid = plain with { Shown = new ShownColumns(column => CellContentLayout.ColumnWidth(plain, column)) };
            for (int first = 1; first <= 3; first++)
            {
                for (int last = 3; last <= 6; last++)
                {
                    for (int end = last; end <= 6; end++)
                    {
                        for (double over = 0.0; over < 4.0 * WidthPt; over += WidthPt / 2.0)
                        {
                            CellSite one = Site(row, 3, last, first, grid: plain, trimmed: new PageBand(1, end));
                            CellSpill.Extend(one with { Grid = grid }, Both, over, over)
                                .ShouldBe(CellSpill.Extend(one, Both, over, over), $"{mask:b6}, page {first} to {last}, range to {end}, {over} pt");
                        }
                    }
                }
            }
        }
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
