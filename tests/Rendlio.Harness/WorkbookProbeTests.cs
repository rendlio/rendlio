namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 4's workbook probe source: the mapping from a cell box or a drawing anchor to a
/// rectangle on every page it paints, and the recorded-empty rule when a half of the source cannot
/// run.
/// </summary>
/// <remarks>
/// <para><strong>The grid and the pagination are inputs here, deliberately.</strong> FS-03 §2's
/// metrics and §6.3's slices are the layout module's arithmetic; what step 4 owns is the mapping
/// through them, and that is what these rows measure. Every expected rectangle below is computed by
/// hand from the stated grid — the arithmetic is written out in
/// <c>tests/Rendlio.Harness.Pipeline/README.md</c> §10 — so a mapping that agreed with itself and
/// with nothing else would fail here. Deriving the expectations from a <c>SheetGrid</c> the engine
/// built would be a fixture following the code under test, which is this project's own rule
/// (README §2).</para>
/// <para>The reader half is exercised over real committed workbooks in
/// <c>tests/Rendlio.Harness.Cli.Tests/WorkbookProbeReaderTests</c>, which is where the
/// <c>Rendlio.Ooxml</c> edge lives; this assembly reaches no engine project.</para>
/// </remarks>
public sealed class WorkbookProbeTests
{
    /// <summary>The sheet every row below uses.</summary>
    private const string Sheet = "Dups";

    /// <summary>
    /// Eight 48 pt columns and twelve 15 pt rows — README §10's grid.
    /// </summary>
    /// <remarks>
    /// 48 and 15 are exact in binary and their prefix sums are exact too, so an expected rectangle
    /// is a rectangle and not a rectangle-to-within-a-tolerance. FS-03 §2.4 resolves a column width
    /// to points through whole 96-dpi pixels, so 48 pt = 64 px is a width the module can produce;
    /// 15 pt is the row height FS-06 §5 derives for a single line of the default face.
    /// </remarks>
    private static SheetProbeGrid Grid => new(
        [48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0, 48.0],
        [15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0, 15.0]);

    /// <summary>
    /// Two pages, split on the row axis between rows 6 and 7, each anchored at (72, 90) at 100 %.
    /// </summary>
    /// <remarks>
    /// The row split is what makes the spill case reachable: page 1 shows sheet y ∈ [0, 90) and
    /// page 2 shows y ∈ [90, 180), so a range from row 1 to row 8 is on both.
    /// </remarks>
    private static IReadOnlyList<SheetProbePage> Pages =>
    [
        new SheetProbePage(1, 1, 6, 1, 8, 72.0, 90.0, 1.0),
        new SheetProbePage(2, 7, 12, 1, 8, 72.0, 90.0, 1.0),
    ];

    [Fact]
    public void The_offsets_of_an_axis_are_its_prefix_sums_with_the_trailing_edge_addressable()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);

        // Nine offsets for eight columns: the ninth is the trailing edge of column 8, which is what
        // a cell box ending at column 8 needs and what a page slice ending there needs too.
        columns.ShouldBe([0.0, 48.0, 96.0, 144.0, 192.0, 240.0, 288.0, 336.0, 384.0]);
        WorkbookProbeMapping.Offsets(Grid.RowHeightsPt).Length.ShouldBe(13);
        WorkbookProbeMapping.Offsets([]).ShouldBe([0.0]);

        // A hidden column is zero-extent and stays in the axis (FS-03 §2.4 step 2, §6.3 step 1), so
        // the columns after it keep their indices and the offsets simply repeat.
        WorkbookProbeMapping.Offsets([48.0, 0.0, 48.0]).ShouldBe([0.0, 48.0, 48.0, 96.0]);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-0.5)]
    public void An_extent_that_is_not_a_length_is_refused_rather_than_summed(double extent)
    {
        // A negative width would make every offset after it smaller than the one before, so a range
        // past it would map to a rectangle with a negative width — which FS-08 §7 refuses and which
        // RectPt.IsEmpty would then silently drop.
        Should.Throw<ArgumentOutOfRangeException>(
            () => WorkbookProbeMapping.Offsets([48.0, extent, 48.0]));
    }

    [Fact]
    public void A_cell_box_maps_to_the_leading_edge_of_its_first_line_and_the_trailing_edge_of_its_last()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // A1:A8 — column 1 (x 0 to 48), rows 1..8 (y 0 to 8 x 15 = 120).
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 8, 1))
            .ShouldBe(new RectPt(0.0, 0.0, 48.0, 120.0));

        // C1:C4 — column 3 starts at 2 x 48 = 96; rows 1..4 are 4 x 15 = 60 tall.
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 3, 4, 3))
            .ShouldBe(new RectPt(96.0, 0.0, 48.0, 60.0));

        // One cell.
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(2, 2, 2, 2))
            .ShouldBe(new RectPt(48.0, 15.0, 48.0, 15.0));

        // The far corner of the grid: column 8 ends at 384, row 12 at 180.
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 12, 8))
            .ShouldBe(new RectPt(0.0, 0.0, 384.0, 180.0));
    }

    [Fact]
    public void A_cell_box_the_metrics_do_not_reach_is_null_rather_than_clamped()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // A whole-column @sqref expands to row 1 048 576 (FS-01 §4.6), which no probe grid reaches.
        // This mapper refuses it rather than clamping, and the clamp lives in `TryClipCfBox` alone:
        // FS-13 OPEN-27 is a decision about CF ranges, so a chart frame or a page's own slice must
        // not acquire it by sharing this code. What the clamp costs where it does apply is OPEN-27's
        // to state — over an extent wider than the cells the engine paints CF on, the box is wider
        // too, and FS-13 §3.1 attributes findings there to CF.
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 1_048_576, 1)).ShouldBeNull();
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 9, 1, 9)).ShouldBeNull();
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(0, 1, 1, 1)).ShouldBeNull();
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 0, 1, 1)).ShouldBeNull();
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(4, 1, 2, 1)).ShouldBeNull();
        WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 4, 1, 2)).ShouldBeNull();
    }

    [Theory]
    // A whole-column `@sqref` — FS-01 §4.6 expands `A:A` to 1 048 576 rows, and this grid has 12.
    [InlineData(1, 1, 1_048_576, 1, 1, 1, 12, 1)]
    [InlineData(1, 1, 1_048_576, 3, 1, 1, 12, 3)]
    // A whole-row one, clipping the other axis.
    [InlineData(2, 1, 4, 16_384, 2, 1, 4, 8)]
    // Both axes at once.
    [InlineData(1, 1, 1_048_576, 16_384, 1, 1, 12, 8)]
    // A range that already fits is returned unchanged, which is the control: a clip that always
    // clamped to the grid's corner would satisfy every row above and fail this one.
    [InlineData(2, 3, 4, 3, 2, 3, 4, 3)]
    [InlineData(1, 1, 12, 8, 1, 1, 12, 8)]
    public void A_cf_range_past_the_metrics_is_clipped_to_the_extent_the_engine_paints(
        int row1,
        int col1,
        int row2,
        int col2,
        int clippedRow1,
        int clippedCol1,
        int clippedRow2,
        int clippedCol2)
    {
        // FS-13 OPEN-27. What is taken from the engine is that a whole-column CF range is
        // INTERSECTED rather than refused — FS-04 §4 intersects a rule's ranges with FS-01 §3's used
        // range, and W2509 publishes it as "evaluated over rendered cells only". What is not taken
        // is the extent: these metrics are the grid the sheet was paginated over, which FS-03 §4
        // builds per print area, so the two rectangles need not agree and OPEN-27 states the
        // difference. Refusing over the range — which is what this did before — threw away every
        // region in the workbook over the commonest real CF shape.
        WorkbookProbeMapping.TryClipCfBox(
            WorkbookProbeMapping.Offsets(Grid.ColWidthsPt),
            WorkbookProbeMapping.Offsets(Grid.RowHeightsPt),
            new CellBox(row1, col1, row2, col2),
            out CellBox? clipped)
            .ShouldBeTrue();

        clipped.ShouldBe(new CellBox(clippedRow1, clippedCol1, clippedRow2, clippedCol2));
    }

    [Fact]
    public void A_cf_range_beginning_past_the_metrics_is_no_region_rather_than_a_gap()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // It meets no page of this sheet, so there is no region to measure — a fact about the
        // workbook, not a gap in the apparatus. `true` with a null box is how the two are told
        // apart.
        WorkbookProbeMapping.TryClipCfBox(columns, rows, new CellBox(13, 1, 20, 1), out CellBox? below)
            .ShouldBeTrue();
        below.ShouldBeNull();

        WorkbookProbeMapping.TryClipCfBox(columns, rows, new CellBox(1, 9, 1, 9), out CellBox? right)
            .ShouldBeTrue();
        right.ShouldBeNull();

        // And a box that is not a box at all is refused, which the caller turns into an HRN013. The
        // `@sqref` grammar cannot produce one, so reaching it is a defect rather than a workbook.
        WorkbookProbeMapping.TryClipCfBox(columns, rows, new CellBox(4, 1, 2, 1), out _).ShouldBeFalse();
        WorkbookProbeMapping.TryClipCfBox(columns, rows, new CellBox(1, 0, 1, 1), out _).ShouldBeFalse();
        WorkbookProbeMapping.TryClipCfBox(columns, rows, new CellBox(0, 1, 1, 1), out _).ShouldBeFalse();

        Should.Throw<ArgumentNullException>(
            () => WorkbookProbeMapping.TryClipCfBox(null!, rows, new CellBox(1, 1, 1, 1), out _));
    }

    [Fact]
    public void A_whole_column_cf_range_still_yields_its_per_page_rectangles()
    {
        // What the clip is for, through the seam: `A:A` over README §10.1's two pages is the same
        // two rectangles `A1:A12` gives — column 1, the full height of each page's band — and the
        // source stays Available. Before OPEN-27 this returned no region at all and an HRN013.
        var source = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [],
                [
                    new CfRange(Sheet, new CellBox(1, 1, 1_048_576, 1)),
                    new CfRange(Sheet, new CellBox(1, 3, 4, 3)),
                ])),
            new StubGeometry(new SheetProbeGeometry(Grid, Pages)));

        RegionSourceOutcome outcome = source.Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Regions.Select(region => (region.Page, region.Bounds)).ShouldBe(
        [
            (1, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (1, new RectPt(168.0, 90.0, 48.0, 60.0)),
        ]);
    }

    [Fact]
    public void A_chart_frame_past_the_metrics_is_still_refused_and_not_clipped()
    {
        // The asymmetry OPEN-27 turns on. Since RE-1162 phase 4a layer 7 draws FS-19's autoshapes,
        // connectors and groups, and since RE-1244 a chart as well — WorkbookConversion composes
        // FS-05's painter on every conversion — so the premise this refusal used to rest on is
        // gone. It stands without it: a frame outside the metrics is on no page at all, so clipping
        // it to them would not trim a rectangle but move one, onto the edge of the grid where
        // nothing is drawn, whatever the frame's family renders.
        // A CF range beside it on the same sheet does not rescue the run.
        //
        // Column 10 and row 14, not 9 and 13: an anchor may legitimately sit on the TRAILING edge
        // of the last line, so `Corner` accepts column 9 of an eight-column grid — offset index 8
        // is column 8's far edge. One past that is the first index no offset holds.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet(
                        [new ChartFrame(Sheet, new AnchorCell(1, 0.0, 1, 0.0), new AnchorCell(10, 0.0, 14, 0.0), null, null)],
                        [new CfRange(Sheet, new CellBox(1, 1, 1_048_576, 1))])),
                    new StubGeometry(new SheetProbeGeometry(Grid, Pages))),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("chart frame anchored at r1c1");
        set.Diagnostics[0].Line.ShouldContain("outside the grid metrics");
    }

    [Fact]
    public void A_two_cell_anchor_maps_to_its_two_corners_and_a_one_cell_anchor_to_its_extent()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // xdr:from col 3 row 1 (0-based) is column 4, row 2 (1-based): x = 3 x 48 = 144, y = 15.
        // xdr:to col 6 row 5 is column 7, row 6: x = 6 x 48 = 288, y = 5 x 15 = 75.
        WorkbookProbeMapping.SheetRect(
            columns,
            rows,
            new ChartFrame(Sheet, new AnchorCell(4, 0.0, 2, 0.0), new AnchorCell(7, 0.0, 6, 0.0), null, null))
            .ShouldBe(new RectPt(144.0, 15.0, 144.0, 60.0));

        // The offsets are added to the cells' leading edges: 914 400 EMU is 72 pt exactly, so a
        // frame anchored one and a half columns in starts at 48 + 72 = 120.
        WorkbookProbeMapping.SheetRect(
            columns,
            rows,
            new ChartFrame(
                Sheet,
                new AnchorCell(2, DrawingUnits.ToPoints(914_400), 2, DrawingUnits.ToPoints(190_500)),
                new AnchorCell(4, DrawingUnits.ToPoints(457_200), 4, 0.0),
                null,
                null))
            .ShouldBe(new RectPt(120.0, 30.0, 60.0, 15.0));

        // A oneCellAnchor's extent is absolute: 914 400 x 457 200 EMU is 72 x 36 pt from (48, 15).
        WorkbookProbeMapping.SheetRect(
            columns,
            rows,
            new ChartFrame(Sheet, new AnchorCell(2, 0.0, 2, 0.0), null, 72.0, 36.0))
            .ShouldBe(new RectPt(48.0, 15.0, 72.0, 36.0));
    }

    [Fact]
    public void Emu_becomes_points_by_the_exact_integer_fs00_states()
    {
        DrawingUnits.EmuPerPoint.ShouldBe(12_700.0);

        // 914 400 EMU to the inch and 72 pt to the inch, so a point is 12 700 EMU exactly. The four
        // below are whole multiples of it, which is all this asserts and all that is exact: 1/12 700
        // is not a dyadic rational, so an offset that is not a multiple converts to the nearest
        // double rather than to its true quotient.
        DrawingUnits.ToPoints(914_400).ShouldBe(72.0);
        DrawingUnits.ToPoints(12_700).ShouldBe(1.0);
        DrawingUnits.ToPoints(0).ShouldBe(0.0);
        DrawingUnits.ToPoints(-12_700).ShouldBe(-1.0);
    }

    [Fact]
    public void A_range_crossing_a_page_break_yields_a_rectangle_on_each_page()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // A1:A8 is sheet y 0..120. Page 1 shows y 0..90 and page 2 shows y 90..180, so the range is
        // 90 pt of page 1 and the remaining 30 pt of page 2 — and page 2's slice starts at sheet
        // y = 90, so the second rectangle sits at the page's own origin, not 90 pt below it.
        IReadOnlyList<ProbeRegion> regions = WorkbookProbeMapping.Regions(
            Pages,
            Windows(Pages),
            WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 8, 1))!.Value,
            RegionKind.Cf,
            "workbook-probes");

        regions.Count.ShouldBe(2);
        regions[0].ShouldBe(new ProbeRegion(1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0), "workbook-probes"));
        regions[1].ShouldBe(new ProbeRegion(2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0), "workbook-probes"));

        // One rectangle spanning both pages would be 120 pt tall and would measure 30 pt of page 1
        // that the range does not cover.
        regions.Sum(region => region.Bounds.HeightPt).ShouldBe(120.0);
    }

    [Fact]
    public void A_range_wholly_on_one_page_is_on_that_page_only()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        IReadOnlyList<ProbeRegion> regions = WorkbookProbeMapping.Regions(
            Pages,
            Windows(Pages),
            WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 3, 4, 3))!.Value,
            RegionKind.Cf,
            "workbook-probes");

        // C1:C4 is x 96..144, y 0..60 — inside page 1's window and clear of page 2's.
        regions.ShouldHaveSingleItem()
            .ShouldBe(new ProbeRegion(1, RegionKind.Cf, new RectPt(168.0, 90.0, 48.0, 60.0), "workbook-probes"));
    }

    [Fact]
    public void A_range_that_only_touches_a_page_boundary_is_not_on_that_page()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // A1:A6 ends exactly where page 2 begins, at sheet y = 90. The two numbers are the same
        // element of the same prefix-sum array, so the comparison is exact and needs no tolerance —
        // and a zero-height rectangle on page 2 would be a region with no pixels whose colour error
        // is undefined.
        IReadOnlyList<ProbeRegion> regions = WorkbookProbeMapping.Regions(
            Pages,
            Windows(Pages),
            WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 6, 1))!.Value,
            RegionKind.Cf,
            "workbook-probes");

        regions.ShouldHaveSingleItem().Page.ShouldBe(1);
        regions[0].Bounds.HeightPt.ShouldBe(90.0);
    }

    [Fact]
    public void A_page_at_a_scale_carries_the_scale_into_the_rectangle_and_not_into_the_origin()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // FS-03 §5.3's s/100 multiplies every sheet-space coordinate on the page; §6.5's origin is
        // already a page coordinate, so it is added afterwards and never scaled. C2:C4 is sheet
        // x 96..144, y 15..60, and at 50 % that is 48..72 x 7.5..30 from the origin.
        IReadOnlyList<SheetProbePage> half = [new SheetProbePage(3, 1, 12, 1, 8, 36.0, 24.0, 0.5)];

        IReadOnlyList<ProbeRegion> regions = WorkbookProbeMapping.Regions(
            half,
            Windows(half),
            WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(2, 3, 4, 3))!.Value,
            RegionKind.Chart,
            "workbook-probes");

        regions.ShouldHaveSingleItem()
            .ShouldBe(new ProbeRegion(3, RegionKind.Chart, new RectPt(84.0, 31.5, 24.0, 22.5), "workbook-probes"));
    }

    [Fact]
    public void A_column_strip_clips_on_the_other_axis_too()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // Two column strips, columns 1..4 and 5..8, one row band. A1:H2 spans both: 192 pt of the
        // first strip and 192 pt of the second, and the second rectangle is at the strip's own
        // origin because its slice starts at sheet x = 192.
        IReadOnlyList<SheetProbePage> strips =
        [
            new SheetProbePage(1, 1, 12, 1, 4, 20.0, 30.0, 1.0),
            new SheetProbePage(2, 1, 12, 5, 8, 20.0, 30.0, 1.0),
        ];

        IReadOnlyList<ProbeRegion> regions = WorkbookProbeMapping.Regions(
            strips,
            Windows(strips),
            WorkbookProbeMapping.SheetRect(columns, rows, new CellBox(1, 1, 2, 8))!.Value,
            RegionKind.Cf,
            "workbook-probes");

        regions.Select(region => (region.Page, region.Bounds)).ShouldBe(
        [
            (1, new RectPt(20.0, 30.0, 192.0, 30.0)),
            (2, new RectPt(20.0, 30.0, 192.0, 30.0)),
        ]);
    }

    [Fact]
    public void A_page_whose_own_slice_is_outside_the_metrics_names_the_page_it_could_not_place()
    {
        double[] columns = WorkbookProbeMapping.Offsets(Grid.ColWidthsPt);
        double[] rows = WorkbookProbeMapping.Offsets(Grid.RowHeightsPt);

        // Page 2 claims rows 7..99 over a twelve-row grid. Asked once for the sheet, so a
        // per-range answer cannot disagree with it, and answered by NAME: the caller has to be able
        // to say which page, and "no regions" is the one answer it must not give.
        WorkbookProbeMapping.TryPageWindows(
            columns,
            rows,
            [new SheetProbePage(1, 1, 6, 1, 8, 72.0, 90.0, 1.0), new SheetProbePage(2, 7, 99, 1, 8, 72.0, 90.0, 1.0)],
            out RectPt[] windows,
            out int unplaceable)
            .ShouldBeFalse();

        unplaceable.ShouldBe(2);
        windows.ShouldBeEmpty("a partial window list would be read by index against the full page list");

        // The control: the same two pages with page 2 inside the grid place, and their windows are
        // the two slices in page order.
        WorkbookProbeMapping.TryPageWindows(columns, rows, Pages, out windows, out unplaceable)
            .ShouldBeTrue();

        unplaceable.ShouldBe(0);
        windows.ShouldBe([new RectPt(0.0, 0.0, 384.0, 90.0), new RectPt(0.0, 90.0, 384.0, 90.0)]);
    }

    [Fact]
    public void A_sheet_with_an_unplaceable_page_makes_the_whole_source_unavailable()
    {
        // What the mapping's refusal is *for*, asserted through the seam rather than through the
        // arithmetic: a page contributing nothing looks exactly like a page with nothing on it, so
        // the source records that it measured nothing and names the sheet and the page. Two ranges,
        // one of them wholly on the page that does place, so a source that reported what it could
        // would come back Available with one region — measured, and wrong.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet(
                        [],
                        [
                            new CfRange(Sheet, new CellBox(1, 1, 6, 1)),
                            new CfRange(Sheet, new CellBox(1, 3, 4, 3)),
                        ])),
                    new StubGeometry(new SheetProbeGeometry(
                        Grid,
                        [
                            new SheetProbePage(1, 1, 6, 1, 8, 72.0, 90.0, 1.0),
                            new SheetProbePage(2, 7, 99, 1, 8, 72.0, 90.0, 1.0),
                        ]))),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Sources.ShouldHaveSingleItem().Available.ShouldBeFalse();
        set.Sources[0].RegionCount.ShouldBe(0);

        string line = set.Diagnostics.ShouldHaveSingleItem().Line;

        line.ShouldStartWith("HRN013: Region source workbook-probes unavailable for PUB-0001: ");
        line.ShouldContain("page 2's own row/column slice");
        line.ShouldContain("on sheet 'Dups'");
        line.ShouldContain("outside the grid metrics");
    }

    [Fact]
    public void A_window_list_that_does_not_match_the_page_list_is_refused()
    {
        // The two are read by index, so a mismatch would clip a range to another page's window —
        // a rectangle in the wrong place rather than an exception, which is the failure this guard
        // exists for.
        Should.Throw<ArgumentException>(() => WorkbookProbeMapping.Regions(
            Pages,
            [new RectPt(0.0, 0.0, 384.0, 90.0)],
            new RectPt(0.0, 0.0, 48.0, 120.0),
            RegionKind.Cf,
            "workbook-probes"));

        Should.Throw<ArgumentNullException>(() => WorkbookProbeMapping.Regions(
            Pages,
            null!,
            new RectPt(0.0, 0.0, 48.0, 120.0),
            RegionKind.Cf,
            "workbook-probes"));

        Should.Throw<ArgumentNullException>(() => WorkbookProbeMapping.TryPageWindows(
            null!,
            [0.0],
            Pages,
            out _,
            out _));
    }

    [Fact]
    public void The_source_maps_every_range_the_workbook_holds_onto_every_page_it_paints()
    {
        // spec/fixtures/CF/dup-unique's own two blocks: `A1:A8 C1:C4` and `A1:A8` (OPEN-25 keeps the
        // repeat). Over README §10's two pages that is 2 + 1 + 2 = five regions.
        var source = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [],
                [
                    new CfRange(Sheet, new CellBox(1, 1, 8, 1)),
                    new CfRange(Sheet, new CellBox(1, 3, 4, 3)),
                    new CfRange(Sheet, new CellBox(1, 1, 8, 1)),
                ])),
            new StubGeometry(new SheetProbeGeometry(Grid, Pages)));

        source.Name.ShouldBe(RegionSources.WorkbookProbesName);

        RegionSourceOutcome outcome = source.Collect();

        outcome.Available.ShouldBeTrue();
        outcome.Regions.Select(region => (region.Page, region.Kind, region.Bounds)).ShouldBe(
        [
            (1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0)),
            (1, RegionKind.Cf, new RectPt(168.0, 90.0, 48.0, 60.0)),
            (1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0)),
        ]);

        outcome.Regions.ShouldAllBe(region => region.Source == RegionSources.WorkbookProbesName);
    }

    [Fact]
    public void A_chart_frame_and_a_cf_range_on_one_sheet_are_two_kinds_of_region()
    {
        var source = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [new ChartFrame(Sheet, new AnchorCell(4, 0.0, 2, 0.0), new AnchorCell(7, 0.0, 6, 0.0), null, null)],
                [new CfRange(Sheet, new CellBox(1, 1, 4, 1))])),
            new StubGeometry(new SheetProbeGeometry(Grid, Pages)));

        RegionSourceOutcome outcome = source.Collect();

        // Chart frames first, then CF ranges, sheet by sheet — the order the source consults them,
        // so the region list is a pure function of the package (FS-00 §3 R4).
        outcome.Regions.Select(region => (region.Kind, region.Bounds)).ShouldBe(
        [
            (RegionKind.Chart, new RectPt(216.0, 105.0, 144.0, 60.0)),
            (RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 60.0)),
        ]);
    }

    [Fact]
    public void A_workbook_that_holds_neither_is_a_measured_empty_set_and_not_a_diagnostic()
    {
        // The distinction the seam exists for, on the workbook source: a workbook with no chart and
        // no conditional formatting has no probe region, and that is a statement about the workbook.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [new WorkbookProbeSource(new StubReader(WorkbookProbeSet.Empty), new StubGeometry(null))]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldBeEmpty();
        set.Sources.ShouldBe([new RegionSourceRecord(RegionSources.WorkbookProbesName, true, null, 0)]);
    }

    [Fact]
    public void An_unreadable_workbook_is_an_hrn013_carrying_the_readers_own_reason()
    {
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [new WorkbookProbeSource(new StubReader(null, "there is no workbook at corpus/PUB-0001"), new StubGeometry(null))]);

        set.Regions.ShouldBeEmpty();
        set.Sources.ShouldHaveSingleItem().Available.ShouldBeFalse();
        set.Diagnostics.ShouldHaveSingleItem().Line.ShouldBe(
            "HRN013: Region source workbook-probes unavailable for PUB-0001: there is no workbook at "
            + "corpus/PUB-0001");
    }

    [Fact]
    public void An_absent_geometry_half_is_an_hrn013_that_still_reports_what_the_workbook_held()
    {
        // The case FS-13 §3 step 4's recorded-empty rule is for today. The count is the part that
        // matters: an empty region list over a workbook holding three charts and an empty one over a
        // workbook holding none produce identical measurements and mean opposite things.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet(
                        [
                            new ChartFrame(Sheet, new AnchorCell(4, 0.0, 2, 0.0), new AnchorCell(7, 0.0, 6, 0.0), null, null),
                            new ChartFrame(Sheet, new AnchorCell(1, 0.0, 1, 0.0), new AnchorCell(2, 0.0, 2, 0.0), null, null),
                        ],
                        [new CfRange(Sheet, new CellBox(1, 1, 8, 1))])),
                    new StubGeometry(null, "the grid metrics are not published")),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Sources.ShouldHaveSingleItem().RegionCount.ShouldBe(0);

        string line = set.Diagnostics.ShouldHaveSingleItem().Line;

        line.ShouldStartWith("HRN013: Region source workbook-probes unavailable for PUB-0001: ");
        line.ShouldContain("the grid metrics are not published");
        line.ShouldContain("2 chart frame(s) and 1 CF range(s)");
        set.Diagnostics[0].IsError.ShouldBeFalse("FS-13's Severity column reads 'warn' for HRN013");
    }

    [Fact]
    public void A_cf_range_that_is_not_a_box_names_itself_in_the_diagnostic()
    {
        // Since OPEN-27 a CF range PAST the metrics is clipped, so the one arm of the CF path that
        // still refuses is a box that is not a box. The `@sqref` grammar orders its corners and
        // cannot produce this, which is why it is a defect rather than a workbook — and why it is
        // still worth a diagnostic that names the box instead of an exception.
        //
        // The reason is its own and not the out-of-metrics one: nothing is wrong with where this
        // box is, so a reader sent to look at the grid would be looking in the wrong place.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet([], [new CfRange(Sheet, new CellBox(8, 1, 2, 1))])),
                    new StubGeometry(new SheetProbeGeometry(Grid, Pages))),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("r8c1:r2c1");
        set.Diagnostics[0].Line.ShouldContain("is not a rectangle");
        set.Diagnostics[0].Line.ShouldNotContain("outside the grid metrics");
    }

    [Fact]
    public void A_chart_frame_the_supplied_metrics_do_not_reach_names_its_anchor()
    {
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet(
                        [new ChartFrame(Sheet, new AnchorCell(0, 0.0, 17, 0.0), new AnchorCell(2, 0.0, 18, 0.0), null, null)],
                        [])),
                    new StubGeometry(new SheetProbeGeometry(Grid, Pages))),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("chart frame anchored at r17c0");
    }

    [Fact]
    public void A_chart_frame_on_a_sheet_that_printed_no_page_is_no_region_rather_than_a_refusal()
    {
        // The row above is the refusal, and this is the one case it does not cover. A sheet the
        // document never printed answers Found with an empty page list — the geometry half's own
        // contract for a sheet FS-10's selection excluded or FS-03 §4.2 emitted no page for — and a
        // provider that derives its grid from the pages it printed hands back an empty grid with
        // it, which puts EVERY anchor on that sheet past the metrics. Refusing there would discard
        // the other sheet's regions too, this source being never partially available, under a
        // diagnostic that sends the reader to the grid instead of to a sheet nobody printed.
        //
        // Not a contrived shape, though RE-1147 changed which shape it is. FS-03 §4.2 clause (e) —
        // "(M1S) a drawing anchor rectangle (FS-05) intersects it" — is implemented now, over
        // `Sheet.Drawings`, so a worksheet whose only content is an embedded chart HAS a
        // significant cell and does paginate. A sheet
        // with no pages is one §4.3 gave none: FS-10's `--sheets` excluded it, or it is hidden, or
        // nothing on it is significant. The workbook half still reads its frame off the drawing
        // relationship in every one of those cases, because it reads the package and not the pages.
        RegionSourceOutcome outcome = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [new ChartFrame("Chartless", new AnchorCell(3, 0.0, 4, 0.0), new AnchorCell(5, 0.0, 6, 0.0), null, null)],
                [new CfRange(Sheet, new CellBox(1, 1, 2, 1))])),
            new PerSheetGeometry(new Dictionary<string, SheetProbeGeometry>(StringComparer.Ordinal)
            {
                // Chart frames before CF ranges in first-mention order, so the sheet with no pages
                // is the FIRST one visited — which is what made the old refusal reach the second.
                ["Chartless"] = new SheetProbeGeometry(new SheetProbeGrid([], []), []),
                [Sheet] = new SheetProbeGeometry(Grid, Pages),
            })).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        // The frame contributes nothing — it is on no page of the document — and `Dups`'s A1:A2 is
        // still mapped, which is the half the refusal used to take with it.
        outcome.Regions.Select(region => (region.Kind, region.Bounds)).ShouldBe(
        [
            (RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0)),
        ]);
    }

    [Fact]
    public void The_geometry_half_is_asked_once_per_sheet_the_probe_has_something_on()
    {
        var geometry = new StubGeometry(new SheetProbeGeometry(Grid, Pages));

        _ = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [new ChartFrame("Two", new AnchorCell(1, 0.0, 1, 0.0), new AnchorCell(2, 0.0, 2, 0.0), null, null)],
                [new CfRange("One", new CellBox(1, 1, 2, 1)), new CfRange("Two", new CellBox(1, 1, 2, 1))])),
            geometry).Collect();

        // First-mention order, chart frames before CF ranges — and "Two" is asked once even though
        // it carries one of each.
        geometry.Asked.ShouldBe(["Two", "One"]);
    }

    [Fact]
    public void Each_sheet_is_placed_against_its_own_grid_and_not_the_first_sheets()
    {
        // The source asks the geometry half once per sheet, and the answer belongs to the sheet it
        // was asked about: FS-03 §2.4 resolves widths per sheet and two sheets of one workbook
        // rarely share them. A source that kept the first sheet's answer and reused it would put
        // every rectangle after the first sheet at the wrong x, on the wrong page, and still report
        // `Available` — a rectangle in the wrong place that reads as measured, which is the one
        // outcome `SheetProbeGrid`'s own remarks say this seam exists to prevent.
        //
        // `StubGeometry` cannot see this: it answers every sheet name with the same record, which is
        // exactly what a source reusing one grid for another needs in order to look right.
        var wide = new SheetProbeGeometry(
            new SheetProbeGrid([96.0, 96.0], [30.0, 30.0]),
            [new SheetProbePage(1, 1, 2, 1, 2, 10.0, 20.0, 1.0)]);
        var narrow = new SheetProbeGeometry(
            new SheetProbeGrid([12.0, 12.0], [5.0, 5.0]),
            [new SheetProbePage(2, 1, 2, 1, 2, 40.0, 50.0, 1.0)]);

        RegionSourceOutcome outcome = new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [],
                [
                    new CfRange("Wide", new CellBox(1, 2, 2, 2)),
                    new CfRange("Narrow", new CellBox(1, 2, 2, 2)),
                ])),
            new PerSheetGeometry(new Dictionary<string, SheetProbeGeometry>(StringComparer.Ordinal)
            {
                ["Wide"] = wide,
                ["Narrow"] = narrow,
            })).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        // One box, `B1:B2`, against two grids. On Wide it is sheet x 96..192 and y 0..60, whose page
        // slice starts at the sheet origin, so it lands at that page's own corner plus the delta:
        // (10 + 96, 20 + 0) 96 x 60. On Narrow the same box is x 12..24 and y 0..10, so (40 + 12,
        // 50 + 0) 12 x 10 — and on page 2, because that is the page Narrow printed. Reusing Wide's
        // answer gives two 96 x 60 rectangles, both on page 1.
        outcome.Regions.Select(region => (region.Page, region.Bounds)).ShouldBe(
        [
            (1, new RectPt(106.0, 20.0, 96.0, 60.0)),
            (2, new RectPt(52.0, 50.0, 12.0, 10.0)),
        ]);
    }

    [Fact]
    public void Cancellation_between_two_sheets_stops_before_the_second_is_asked_for()
    {
        // The check on entry is not the whole contract. A corpus workbook has many sheets and each
        // one costs a geometry computation, so cancellation has to be observed BETWEEN them —
        // otherwise a cancelled run still walks every sheet of the workbook it was cancelled on and
        // only the last ask refuses.
        //
        // The geometry half cancels the run once it has answered for the first sheet, and it records
        // the ask BEFORE observing the token: that is what tells the two apart. With the in-loop
        // check the second sheet is never asked; without it the second ask happens and refuses
        // itself, which produces the same exception from a walk that did the work anyway.
        using var source = new CancellationTokenSource();
        var geometry = new CancellingGeometry(new SheetProbeGeometry(Grid, Pages), source);

        Should.Throw<OperationCanceledException>(() => new WorkbookProbeSource(
            new StubReader(new WorkbookProbeSet(
                [],
                [
                    new CfRange("One", new CellBox(1, 1, 2, 1)),
                    new CfRange("Two", new CellBox(1, 1, 2, 1)),
                ])),
            geometry).Collect(source.Token));

        geometry.Asked.ShouldBe(["One"]);
    }

    [Fact]
    public void A_frame_that_states_no_far_edge_is_refused_when_the_set_is_built()
    {
        // Not silently dropped: a frame with neither a far corner nor an extent maps to a
        // zero-extent rectangle, which the page clip discards, and the run would then hold one
        // chart probe fewer than the workbook does with nothing said.
        Should.Throw<ArgumentException>(() => WorkbookProbeOutcome.Found(new WorkbookProbeSet(
            [new ChartFrame(Sheet, new AnchorCell(1, 0.0, 1, 0.0), null, null, null)],
            [])));

        Should.Throw<ArgumentException>(() => WorkbookProbeOutcome.Found(new WorkbookProbeSet(
            [new ChartFrame(Sheet, new AnchorCell(1, 0.0, 1, 0.0), new AnchorCell(2, 0.0, 2, 0.0), 72.0, 36.0)],
            [])));
    }

    [Fact]
    public void A_run_with_no_workbook_still_records_the_third_source()
    {
        // FS-13 §Fixtures: a HARNESS pair's inputs are prepared PDFs, so the reason is that there is
        // no workbook — not that the layout surface is missing, which would be a false sentence
        // about a run that never had anything to place.
        RegionSourceOutcome outcome = RegionSources.WorkbookProbes().Collect();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("no workbook to probe");
    }

    [Fact]
    public void Cancellation_is_observed_before_either_half_runs()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var reader = new StubReader(WorkbookProbeSet.Empty);
        var geometry = new StubGeometry(new SheetProbeGeometry(Grid, Pages));

        Should.Throw<OperationCanceledException>(
            () => new WorkbookProbeSource(reader, geometry).Collect(cancelled.Token));

        reader.Reads.ShouldBe(0);
        geometry.Asked.ShouldBeEmpty();
    }

    [Fact]
    public void Neither_half_may_be_null()
    {
        Should.Throw<ArgumentNullException>(
            () => new WorkbookProbeSource(null!, new StubGeometry(null)));
        Should.Throw<ArgumentNullException>(
            () => new WorkbookProbeSource(new StubReader(WorkbookProbeSet.Empty), null!));
        Should.Throw<ArgumentNullException>(() => WorkbookProbeOutcome.Found(null!));
        Should.Throw<ArgumentNullException>(() => SheetGeometryOutcome.Found(null!));
        Should.Throw<ArgumentException>(() => WorkbookProbeOutcome.Unavailable("  "));
        Should.Throw<ArgumentException>(() => SheetGeometryOutcome.Unavailable("  "));
    }

    [Fact]
    public void Attribution_reports_the_kinds_a_findings_region_intersects_and_orders_none_of_them()
    {
        // FS-13 §3.1: "a finding whose Region intersects a chart probe box is chart-attributed;
        // likewise CF." A chart anchored over a conditionally formatted range makes both true, and
        // §3.1 states no order — so the seam measures and step 6 chooses.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new WorkbookProbeSource(
                    new StubReader(new WorkbookProbeSet(
                        [new ChartFrame(Sheet, new AnchorCell(3, 0.0, 1, 0.0), new AnchorCell(5, 0.0, 3, 0.0), null, null)],
                        [new CfRange(Sheet, new CellBox(1, 1, 4, 1)), new CfRange(Sheet, new CellBox(1, 4, 2, 4))])),
                    new StubGeometry(new SheetProbeGeometry(Grid, Pages))),
            ]);

        // Chart: columns 3..5 -> x 96..192; rows 1..3 -> y 0..30. On page 1 that is (168, 90) 96x30.
        // A1:A4 is (72, 90) 48x60. D1:D2 is (216, 90) 48x30 — under the chart.
        set.AttributionOf(1, new RectPt(80.0, 100.0, 10.0, 10.0)).ShouldBe(new RegionAttribution(false, true));
        set.AttributionOf(1, new RectPt(180.0, 100.0, 4.0, 4.0)).ShouldBe(new RegionAttribution(true, false));
        set.AttributionOf(1, new RectPt(220.0, 95.0, 4.0, 4.0)).ShouldBe(new RegionAttribution(true, true));
        set.AttributionOf(1, new RectPt(330.0, 95.0, 4.0, 4.0)).ShouldBe(new RegionAttribution(false, false));
        set.AttributionOf(1, new RectPt(330.0, 95.0, 4.0, 4.0)).Unattributed.ShouldBeTrue();

        // Another page's boxes are not this page's.
        set.AttributionOf(2, new RectPt(180.0, 100.0, 4.0, 4.0)).Unattributed.ShouldBeTrue();
    }

    [Fact]
    public void Touching_a_probe_box_is_not_intersecting_it()
    {
        // Neighbouring CF ranges share their edges by construction — they are prefix sums over one
        // grid — so attributing a finding to the box next door would make every finding on a shared
        // edge two attributions.
        var box = new RectPt(100.0, 100.0, 50.0, 20.0);

        box.Intersects(new RectPt(150.0, 100.0, 50.0, 20.0)).ShouldBeFalse();
        box.Intersects(new RectPt(100.0, 120.0, 50.0, 20.0)).ShouldBeFalse();
        box.Intersects(new RectPt(149.9, 100.0, 50.0, 20.0)).ShouldBeTrue();
        box.Intersects(box).ShouldBeTrue();
        box.Intersects(new RectPt(0.0, 0.0, 1000.0, 1000.0)).ShouldBeTrue();
        box.Intersects(new RectPt(100.0, 100.0, 0.0, 20.0)).ShouldBeFalse();
    }

    /// <summary>The stated grid's page windows, with the placement asserted before it is used.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>One window per page, in the same order.</returns>
    /// <remarks>
    /// Asserted rather than assumed: a row that mistyped a page's slice would otherwise get an
    /// empty window array and then a rectangle-list mismatch from <c>Regions</c>, which reads as
    /// a defect in the mapping rather than in the row.
    /// </remarks>
    private static RectPt[] Windows(IReadOnlyList<SheetProbePage> pages)
    {
        WorkbookProbeMapping.TryPageWindows(
            WorkbookProbeMapping.Offsets(Grid.ColWidthsPt),
            WorkbookProbeMapping.Offsets(Grid.RowHeightsPt),
            pages,
            out RectPt[] windows,
            out int unplaceable)
            .ShouldBeTrue($"page {unplaceable} of this row's pagination is outside the stated grid");

        return windows;
    }

    /// <summary>A workbook half that answers with what it was given.</summary>
    /// <remarks>
    /// Written by hand rather than derived from a package: the mapping is what these rows measure,
    /// and a set read out of a workbook would make the expected rectangles depend on the reader too.
    /// The reader itself is measured over committed workbooks in
    /// <c>tests/Rendlio.Harness.Cli.Tests</c>.
    /// </remarks>
    private sealed class StubReader(WorkbookProbeSet? set, string? reason = null) : IWorkbookProbeReader
    {
        /// <summary>How many times the source asked.</summary>
        internal int Reads { get; private set; }

        public string Describe => "spec/fixtures/CF/dup-unique/input.xlsx";

        public WorkbookProbeOutcome Read(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Reads++;

            return reason is null
                ? WorkbookProbeOutcome.Found(set!)
                : WorkbookProbeOutcome.Unavailable(reason);
        }
    }

    /// <summary>A layout half with a different answer for each sheet.</summary>
    /// <remarks>
    /// <see cref="StubGeometry"/> answers every sheet name with one record, so it cannot tell a
    /// source that looks its sheet up from one that reuses whatever it computed first. This one can.
    /// A sheet it was given no answer for is unavailable rather than absent, so a row that misspelt
    /// a sheet name fails as a refusal it can read instead of as a missing rectangle.
    /// </remarks>
    private sealed class PerSheetGeometry(IReadOnlyDictionary<string, SheetProbeGeometry> bySheet)
        : ISheetProbeGeometry
    {
        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            return bySheet.TryGetValue(sheetName, out SheetProbeGeometry? geometry)
                ? SheetGeometryOutcome.Found(geometry)
                : SheetGeometryOutcome.Unavailable($"no geometry was supplied for sheet '{sheetName}'");
        }
    }

    /// <summary>A layout half that cancels the run once it has answered for one sheet.</summary>
    /// <remarks>
    /// The ask is recorded <em>before</em> the token is observed, deliberately: what the row using
    /// this needs to see is whether the second sheet was asked about at all, and a stub that
    /// refused before recording would look identical either way.
    /// </remarks>
    private sealed class CancellingGeometry(SheetProbeGeometry geometry, CancellationTokenSource source)
        : ISheetProbeGeometry
    {
        private readonly List<string> asked = [];

        /// <summary>The sheets the source asked about, in order.</summary>
        internal IReadOnlyList<string> Asked => asked;

        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            asked.Add(sheetName);
            ct.ThrowIfCancellationRequested();
            source.Cancel();

            return SheetGeometryOutcome.Found(geometry);
        }
    }

    /// <summary>A layout half that answers with the geometry it was given, and records who asked.</summary>
    private sealed class StubGeometry(SheetProbeGeometry? geometry, string? reason = null) : ISheetProbeGeometry
    {
        private readonly List<string> asked = [];

        /// <summary>The sheets the source asked about, in order.</summary>
        internal IReadOnlyList<string> Asked => asked;

        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            asked.Add(sheetName);

            return geometry is null
                ? SheetGeometryOutcome.Unavailable(reason ?? "no geometry was supplied")
                : SheetGeometryOutcome.Found(geometry);
        }
    }
}
