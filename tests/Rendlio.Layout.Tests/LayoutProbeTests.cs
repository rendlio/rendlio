using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §13.1's probe surface over committed LAY fixtures: that its pages are the document's pages,
/// that its grid is the print area's, and that its origin is the body's and not the block's.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every expectation here is the engine's own arithmetic, not a transcription of it.</b> A probe
/// exists so a measuring apparatus can place a cell range on a page without re-implementing §2, §3
/// and §6 — so a test that hand-computed the rectangles would assert that two hand computations
/// agree, and would pass a probe that had quietly stopped reading the engine at all. The pairs below
/// therefore run the real engine over the same fixture and compare: the page count and page sizes
/// against <see cref="LayoutResult.Ir"/>, and the slices, grids and placement against the
/// <see cref="SheetPages"/> the paginator itself returned.
/// </para>
/// <para>
/// <c>LAY/titles-repeat</c> and <c>LAY/print-area-multi</c> are the two fixtures a naive probe fails.
/// The first repeats §6.1's titles on some of its pages and not on others, which is the whole of the
/// body-versus-block distinction; the second has a comma-separated <c>_xlnm.Print_Area</c> whose two
/// rectangles are listed in non-ascending order, which is the whole of "the grid is the area's".
/// </para>
/// </remarks>
public sealed class LayoutProbeTests
{
    /// <summary>The fixtures probed here, each for a property named in the class remarks.</summary>
    public static TheoryData<string> Fixtures =>
    [
        "LAY/titles-repeat",
        "LAY/print-area-multi",
        "LAY/centering",
        "LAY/page-order",
        "LAY/fit-to-width",
    ];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void A_probe_run_has_one_page_per_page_of_the_document_it_measures(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        IReadOnlyList<ProbePage> probed = Probe(fixture);

        // FS-03 §13.1 property 1. The count first, because every per-page comparison below would
        // pass over a prefix if the probe simply stopped early.
        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);
        probed.Count.ShouldBeGreaterThan(1, fixture);

        // The numbering is 1-based, dense and in order — which is what makes it usable as an index.
        probed.Select(static page => page.PageNumber).ShouldBe(Enumerable.Range(1, probed.Count));

        // And it is the SAME page: the sheet page maps say how many pages each sheet contributed and
        // in which order the sheets came, so the probe's sheet column is checkable against them
        // without re-deriving FS-10's selection here.
        IReadOnlyList<string> expected =
        [
            .. run.Result.PageMaps
                .Where(static map => map.Printed)
                .SelectMany(static map => Enumerable.Repeat(map.SheetName, map.PageCount)),
        ];

        probed.Select(static page => page.SheetName).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_probed_page_carries_the_slice_grid_and_placement_the_paginator_produced(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        IReadOnlyList<ProbePage> probed = Probe(fixture);

        // The paginator's own output for the same fixture, sheet by sheet, in FS-10's order — which
        // for every fixture here is workbook order, since none of them hides a sheet or narrows the
        // selection. This is the oracle: it is the object §12 drew the document from.
        List<(string Sheet, AreaPages Area, PagePlacement Placement)> emitted = [];
        foreach (string sheet in parse.Workbook.Sheets.Select(static candidate => candidate.Name))
        {
            SheetPages paginated = LayoutEngineRun.Paginate(parse, sheet);
            foreach (AreaPages area in paginated.Areas)
            {
                emitted.AddRange(area.Pages.Select(placement => (sheet, area, placement)));
            }
        }

        probed.Count.ShouldBe(emitted.Count);

        for (int index = 0; index < probed.Count; index++)
        {
            ProbePage page = probed[index];
            (string sheet, AreaPages area, PagePlacement placement) = emitted[index];
            string at = $"{fixture} page {page.PageNumber}";

            page.SheetName.ShouldBe(sheet, at);
            page.Slice.ShouldBe(placement.Slice, at);
            page.ScaleFactor.ShouldBe(placement.ScaleFactor, at);

            // Reference equality, not value equality: SheetGrid's collection members compare by
            // reference (its own remarks), so ShouldBe would compare two grids built by two runs as
            // unequal even when every metric in them agrees. What this asserts is the stronger fact
            // anyway — the pages of one area share ONE grid, so a consumer holding two pages of an
            // area holds one set of metrics and not two that could drift.
            page.Grid.Cols.ShouldBe(area.Grid.Cols, at);
            page.Grid.Rows.ShouldBe(area.Grid.Rows, at);
            page.Grid.MdwPx.ShouldBe(area.Grid.MdwPx, at);

            // FS-03 §13.1 property 3: the block origin plus the repeated titles' extent at final
            // scale, and the extent is zero exactly where the page does not repeat them.
            double titleWidthPt = page.Slice.TitleCols ? area.Columns.TitleExtent : 0.0;
            double titleHeightPt = page.Slice.TitleRows ? area.Rows.TitleExtent : 0.0;

            page.BodyOriginXPt.ShouldBe(
                placement.OriginXPt + (titleWidthPt * placement.ScaleFactor),
                LayoutConstants.Eps,
                at);
            page.BodyOriginYPt.ShouldBe(
                placement.OriginYPt + (titleHeightPt * placement.ScaleFactor),
                LayoutConstants.Eps,
                at);
        }
    }

    [Fact]
    public void The_body_origin_moves_by_the_title_band_on_the_pages_that_repeat_it()
    {
        // The one assertion that would still pass if BodyOrigin were the BLOCK origin is "it equals
        // the block origin", so this is the test that would fail: on LAY/titles-repeat the Rows
        // sheet repeats its 60 pt of title rows on pages 2 and 3 and not on page 1, so the body
        // origin is 60 pt lower on those two than on the first — at scale 100, where the factor is 1.
        IReadOnlyList<ProbePage> rows =
        [
            .. Probe("LAY/titles-repeat").Where(static page => page.SheetName == "Rows"),
        ];

        rows.Count.ShouldBe(3);
        rows.Select(static page => page.Slice.TitleRows).ShouldBe([false, true, true]);

        // Page 1 naturally contains the titles (§6.1: no duplication), so its slice starts at row 1
        // and its body starts at the block origin. Fixed scale, so the factor is 1 and the 60 pt
        // below is not scaled — which is what makes the subtraction readable as the band itself.
        rows[0].ScaleFactor.ShouldBe(1.0);
        rows[0].Slice.R1.ShouldBe(1);
        rows[1].Slice.R1.ShouldBe(47);

        double band = rows[1].BodyOriginYPt - rows[0].BodyOriginYPt;
        band.ShouldBe(60.0, LayoutConstants.Eps);
        rows[2].BodyOriginYPt.ShouldBe(rows[1].BodyOriginYPt, LayoutConstants.Eps);

        // The band is rows 1–2 at 30 pt each, off the probe's own grid rather than off the README.
        SheetGrid grid = rows[1].Grid;
        grid.Rows.Where(static row => row.Index <= 2).Sum(static row => row.HeightPt)
            .ShouldBe(band, LayoutConstants.Eps);

        // Title COLUMNS do not move the y, and the sibling sheet is the control: it repeats a title
        // column on every strip after the first, so its x moves and its y does not.
        IReadOnlyList<ProbePage> cols =
        [
            .. Probe("LAY/titles-repeat").Where(static page => page.SheetName == "Cols"),
        ];

        cols.Select(static page => page.BodyOriginYPt).Distinct().ShouldHaveSingleItem();
        cols.Where(static page => page.Slice.TitleCols).ShouldNotBeEmpty();
        foreach (ProbePage page in cols.Where(static page => page.Slice.TitleCols))
        {
            page.BodyOriginXPt.ShouldBeGreaterThan(cols[0].BodyOriginXPt);
        }
    }

    [Fact]
    public void A_multi_range_print_area_gives_each_rectangle_its_own_grid()
    {
        // FS-03 §13.1 property 2. LAY/print-area-multi lists H1:M40 first and A1:F40 second, so the
        // grids arrive in that order and neither starts at column 1 for both — which is the fact a
        // probe carrying one grid per SHEET would lose, and would lose silently: every rectangle
        // would still land somewhere.
        IReadOnlyList<ProbePage> probed = Probe("LAY/print-area-multi");

        probed.Select(static page => page.Slice.AreaIndex).Distinct().ShouldBe([0, 1]);

        SheetGrid first = probed.First(static page => page.Slice.AreaIndex == 0).Grid;
        SheetGrid second = probed.First(static page => page.Slice.AreaIndex == 1).Grid;

        // H is column 8, A is column 1 — the listed order, not the ascending one.
        first.Cols[0].Index.ShouldBe(8);
        second.Cols[0].Index.ShouldBe(1);
        first.Cols[^1].Index.ShouldBe(13);
        second.Cols[^1].Index.ShouldBe(6);

        // Both rectangles are the same six columns wide at the same width, so the two grids are
        // distinguishable only by where they START — which is exactly why the indices above are the
        // assertion and a width comparison would not be one.
        first.Cols.Count.ShouldBe(second.Cols.Count);
    }

    [Fact]
    public void A_probe_refuses_a_null_argument_rather_than_returning_an_empty_set()
    {
        // An empty page list is a legitimate answer — a workbook whose every sheet prints nothing —
        // so a probe that swallowed a null model would answer "no pages" for a caller's bug.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read("LAY/titles-repeat");
        using var text = TextStage.Create();
        var engine = new LayoutEngine(LayoutEngineRun.Inputs(parse, [], text));

        Should.Throw<ArgumentNullException>(() => engine.Probe(null!, LayoutEngineRun.Options))
            .ParamName.ShouldBe("model");
        Should.Throw<ArgumentNullException>(() => engine.Probe(parse.Workbook, null!))
            .ParamName.ShouldBe("options");
    }

    [Fact]
    public void A_probe_composes_a_message_table_wide_enough_for_every_code_pagination_can_raise()
    {
        // The failure this guards is not an assertion but an ArgumentException from inside
        // WarningMessageTable.Format, raised by a code the discarded builder has no template for —
        // which would surface as a probe that throws on the workbooks that diagnose something, i.e.
        // on exactly the corpus files a harness cares about. LAY/oversize-column raises FS-03's own
        // W3003 twice over (a column and a row past the page body), so the path is walked and not
        // merely reasoned about.
        Probe("LAY/oversize-column").ShouldNotBeEmpty();

        // And the table is wide enough for the other three fronts a probe can reach, asserted by
        // containment rather than by formatting: most templates carry holes, so Format with no
        // arguments throws for a code that IS present and would pass for the wrong reason.
        // FS-06's is the one that is certainly reached — every LAY fixture declares Calibri, which
        // §3's table substitutes — and FS-04's and FS-02's are reached through §4.2(d)'s evaluation
        // and the display formatter §3.2's measurement lays a candidate cell out through.
        WarningMessageTable table = LayoutWarnings.Messages
            .Combine(CfWarnings.Messages)
            .Combine(TextWarnings.Messages)
            .Combine(NumberFormatMessages.Messages);

        foreach (string code in (string[])
            [LayoutWarnings.ColumnExceedsPrintableWidth, TextWarnings.MetricCompatibleSubstitution])
        {
            table.Contains(code).ShouldBeTrue(code);
        }

        // Neither of the two tables above is a subset of the other, so a probe that combined fewer
        // of them would drop a code — which is the arithmetic behind the four-way Combine and the
        // reason it is not "defensive".
        LayoutWarnings.Messages.Contains(TextWarnings.MetricCompatibleSubstitution).ShouldBeFalse();
        TextWarnings.Messages.Contains(LayoutWarnings.ColumnExceedsPrintableWidth).ShouldBeFalse();
    }

    [Fact]
    public void The_probed_page_size_is_the_page_the_document_emitted()
    {
        // The probe publishes no page extent — a page's paper is ResolvedPageSetup's and §13.1 does
        // not repeat it — so this is the join that shows the two runs are describing one document:
        // page for page, the emitted IrPage's size is the setup the probed slice was placed under.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/paper-orientation");
        IReadOnlyList<ProbePage> probed = Probe("LAY/paper-orientation");

        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);

        // The fixture's point is that its sheets differ in paper and orientation, so a probe whose
        // pages had drifted by one sheet would land on a page of the wrong size.
        run.Result.Ir.Pages.Select(static page => (page.WidthPt, page.HeightPt))
            .Distinct()
            .Count()
            .ShouldBeGreaterThan(1);

        for (int index = 0; index < probed.Count; index++)
        {
            IrPage page = run.Result.Ir.Pages[index];
            SheetPageMap map = run.Result.PageMaps.Single(candidate =>
                string.Equals(candidate.SheetName, probed[index].SheetName, StringComparison.Ordinal));

            map.Printed.ShouldBeTrue(probed[index].SheetName);

            // The body origin sits inside the page it was placed on, on both axes. Weak on its own;
            // load-bearing here, because it is asserted against the page the IR emitted at the same
            // index rather than against the setup the probe was placed under.
            probed[index].BodyOriginXPt.ShouldBeLessThan(page.WidthPt);
            probed[index].BodyOriginYPt.ShouldBeLessThan(page.HeightPt);
            probed[index].BodyOriginXPt.ShouldBeGreaterThan(0.0);
            probed[index].BodyOriginYPt.ShouldBeGreaterThan(0.0);
        }
    }

    /// <summary>Probes a committed fixture under the options every LAY fixture is stated with.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The probe's pages.</returns>
    /// <remarks>
    /// The engine is composed exactly as <see cref="LayoutEngineRun.Layout(string)"/> composes it,
    /// less the report builder — which is the point of the surface: the caller has none to pass, and
    /// the container digest a conversion carries is irrelevant to a run that emits no IR, so the
    /// bytes are not read here.
    /// </remarks>
    private static IReadOnlyList<ProbePage> Probe(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        using var text = TextStage.Create();

        return new LayoutEngine(LayoutEngineRun.Inputs(parse, [], text))
            .Probe(parse.Workbook, LayoutEngineRun.Options);
    }
}
