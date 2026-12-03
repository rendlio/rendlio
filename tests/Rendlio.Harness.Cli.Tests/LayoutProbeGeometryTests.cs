using System.Globalization;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §3 step 4's layout half over FS-03 §13.1's real probe: <see cref="LayoutProbeGeometry"/>
/// against committed workbooks, with every expectation taken from the engine's own metrics.
/// </summary>
/// <remarks>
/// <para><strong>Why the expectations are not written out.</strong>
/// <c>WorkbookProbeReaderTests</c> maps the same two workbooks through a <em>stated</em> grid, which
/// is the right shape for testing the arithmetic — every number is in the assertion. It is the wrong
/// shape for testing this type, because the thing that can go wrong here is the adapter reading the
/// engine differently from the engine: a body origin taken for a block origin, a scale dropped, a
/// per-area grid flattened at the wrong index. A hand-written rectangle cannot see any of those, so
/// the rows below run <c>LayoutProbe.Pages</c> and compute what the region must be from the
/// <c>ProbePage</c>'s own grid, slice, scale and origin. That is FS-13 §3 step 4's "one end-to-end
/// case whose expected rectangles come from the engine's own metrics".</para>
/// <para><strong>This suite composes the FS-01 read twice over, and that is deliberate.</strong>
/// <see cref="Read"/> reaches <c>WorkbookReader.Read</c> and <c>StyleTableReader.Read</c> with a
/// <c>ReportBuilder</c> of its own, which this project may bind and
/// <c>tests/Rendlio.Harness.Cli</c> may not
/// (<c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c>). The tool reaches the same model
/// through FS-01 §3.1's report-free form instead, and
/// <see cref="The_hosted_half_reads_the_workbook_itself_and_answers_what_the_composed_half_does"/>
/// holds the two against each other — so a report-free intake that quietly read a different
/// workbook would redden here rather than move a score.</para>
/// <para><strong>The read is not <c>WorkbookLoading.Load</c>.</strong> That call is FS-00 §3 stages
/// 1–2 in one place and lives in <c>src/Rendlio.Engine</c>, which this project does not reference;
/// the sequence below is the subset a probe needs, in the order
/// <c>tests/Rendlio.Layout.Tests/LayoutFixtureRun</c> takes it. What it leaves out is report-only
/// (the detect-only, media and chart rows, FS-11's two passes) and cannot move a page boundary —
/// and it does not need to be a faithful render either, because both sides of every comparison
/// below read the same model.</para>
/// </remarks>
public sealed class LayoutProbeGeometryTests
{
    /// <summary>Two <c>conditionalFormatting</c> blocks, three rectangles, one sheet.</summary>
    private const string CfWorkbook = "spec/fixtures/CF/dup-unique/input.xlsx";

    /// <summary>Its only sheet.</summary>
    private const string CfSheet = "Dups";

    /// <summary>
    /// <c>_xlnm.Print_Area</c> = <c>Areas!$H$1:$M$40,Areas!$A$1:$F$40</c> — two grids, and column 7
    /// measured by neither.
    /// </summary>
    private const string MultiAreaWorkbook = "spec/fixtures/LAY/print-area-multi/input.xlsx";

    /// <summary>Its only sheet.</summary>
    private const string MultiAreaSheet = "Areas";

    /// <summary>The one column of that fixture no §2 pass measures.</summary>
    private const int GapColumn = 7;

    /// <summary>
    /// Sixteen rows of one to four hard-LF lines under a <c>defaultRowHeight</c> of 6 pt — the one
    /// committed fixture in these rows whose pagination actually reaches FS-03 §3.2's measurement.
    /// </summary>
    private const string RowAutoWorkbook = "spec/fixtures/LAY/row-auto-metrics/input.xlsx";

    /// <summary>
    /// Its first sheet: a (family, size) × line-count grid, four families crossed with one to four
    /// hard-LF lines. The fixture's own README says which row is which; nothing here depends on
    /// that beyond the line counts rising across each band of four.
    /// </summary>
    private const string RowAutoSheet = "Probe";

    /// <summary>That sheet's stated <c>sheetFormatPr/@defaultRowHeight</c>, in points.</summary>
    /// <remarks>
    /// Deliberately tiny in the fixture, which is what makes it a usable floor here: every one of
    /// its sixteen rows carries text, so §3.2 grows every one of them well past this and a
    /// pagination that skipped the measurement would come back at exactly this on all sixteen.
    /// </remarks>
    private const double RowAutoDefaultHeightPt = 6.0;

    /// <summary>
    /// The <c>referenceDate</c> pin a run scores under — <c>spec/harness-config.yaml</c>'s in a real
    /// run, a fixed value here, never a clock (FS-13 §1.2).
    /// </summary>
    private static readonly DateOnly ReferenceDate = new(2026, 3, 14);

    /// <summary>
    /// The materialised font-profile directory a run passes as <c>--fonts-dir</c>.
    /// </summary>
    /// <remarks>
    /// A path this box does not hold: <c>fonts/</c> is git-ignored (ADR-014) and no profile is
    /// materialised in a unit-test run, so FS-06 §1's scan finds nothing there and the bundled set
    /// answers — which is the same face <see cref="Options"/>' default
    /// <c>FontResolverOptions</c> resolves, and why the hosted and composed halves can be compared
    /// at all. What is under test here is that the directory the render was given is the directory
    /// the probe is given, not what is inside it.
    /// </remarks>
    private static readonly string FontsDirectory =
        Path.Combine(HarnessRepoPaths.Root, "fonts", "ofl-only");

    /// <summary>The options the probe runs under: deterministic, en-US, a fixed date.</summary>
    /// <remarks>
    /// The same four values <c>tests/Rendlio.Layout.Tests/LayoutEngineRun.Options</c> uses, so a page
    /// boundary that moves between the two suites is the engine changing rather than the options.
    /// </remarks>
    private static readonly RenderOptions Options = new(
        deterministic: true,
        referenceDateTime: new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        culture: CultureSpec.EnUs,
        inputFileName: "input.xlsx");

    [Fact]
    public void Every_page_the_engine_probed_reaches_the_seam_member_for_member()
    {
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);
        IReadOnlyList<ProbePage> probed = Probe(model, styles);

        // A control before anything is compared: a workbook that paginated to nothing would make
        // every ShouldBe below an assertion over two empty lists.
        probed.ShouldNotBeEmpty();
        probed.ShouldAllBe(page => page.SheetName == CfSheet);

        SheetGeometryOutcome outcome = Geometry(model, styles).For(CfSheet);

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        IReadOnlyList<SheetProbePage> pages = outcome.Geometry.ShouldNotBeNull().Pages;

        // All eight members, in one comparison, so a transposed pair cannot hide behind a member
        // nobody checked. The origin is ProbePage's, unmodified: it is already the BODY corner after
        // FS-03 §6.1's repeated titles and §6.5's centering and scale, which is what SheetProbePage
        // asks for, so an adapter that "helpfully" re-applied either would show up right here.
        pages.ShouldBe(
        [
            .. probed.Select(page => new SheetProbePage(
                page.PageNumber,
                page.Slice.R1,
                page.Slice.R2,
                page.Slice.C1,
                page.Slice.C2,
                page.BodyOriginXPt,
                page.BodyOriginYPt,
                page.ScaleFactor)),
        ]);
    }

    [Fact]
    public void A_committed_workbooks_ranges_land_where_the_engine_s_own_metrics_put_their_cells()
    {
        // The whole path over real bytes and the real engine: CF/dup-unique's own three @sqref
        // rectangles, through FS-03 §13.1's pagination, to one region per page each paints.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);
        IReadOnlyList<ProbePage> probed = Probe(model, styles);

        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(Absolute(CfWorkbook)),
            Geometry(model, styles)).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        // The reader's own three rectangles, in document order — A1:A8 twice, FS-13 OPEN-25's
        // implemented reading — each expanded to the pages it paints by the engine's slices.
        List<(int Page, RegionKind Kind, RectPt Bounds)> expected =
        [
            .. new[]
            {
                new CellBox(1, 1, 8, 1),
                new CellBox(1, 3, 4, 3),
                new CellBox(1, 1, 8, 1),
            }.SelectMany(box => Expected(probed, box)),
        ];

        expected.ShouldNotBeEmpty("a comparison against no expectation would pass over anything");
        outcome.Regions
            .Select(region => (region.Page, region.Kind, region.Bounds))
            .ShouldBe(expected);

        // And the source is the one FS-13 §3 step 4 names, on every region — the field step 3.1's
        // chart/CF attribution reads.
        outcome.Regions.ShouldAllBe(region => region.Source == RegionSources.WorkbookProbesName);

        // The same, over the exact pair `ScoreRun` wires: a path and the render's pins, with FS-01
        // §3.1's report-free intake supplying the model. Nothing about the rectangles may depend on
        // which of the two reads produced the workbook, and this is where that is measured — the
        // composition root itself has no artefact carrying a region list, so `ScoreVerbTests` can
        // only see the absence of an HRN013.
        RegionSourceOutcome wired = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(Absolute(CfWorkbook)),
            Hosted(CfWorkbook)).Collect();

        wired.Available.ShouldBeTrue(wired.UnavailableReason);
        wired.Regions
            .Select(region => (region.Page, region.Kind, region.Bounds, region.Source))
            .ShouldBe(
            [
                .. outcome.Regions.Select(
                    region => (region.Page, region.Kind, region.Bounds, region.Source)),
            ]);
    }

    [Fact]
    public void A_range_covering_a_page_s_body_slice_starts_at_the_engine_s_own_body_origin()
    {
        // The assertion with no arithmetic in it at all. A CF range whose box IS a page's body slice
        // must be placed at that page's own BodyOriginXPt/BodyOriginYPt — the number the engine
        // computed — and must be as wide as that slice's columns at final scale. Anything the
        // adapter got wrong about the origin, the scale or the flattening moves this rectangle.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);
        ProbePage page = Probe(model, styles)[0];

        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new StubReader(new CfRange(
                CfSheet,
                new CellBox(page.Slice.R1, page.Slice.C1, page.Slice.R2, page.Slice.C2))),
            Geometry(model, styles)).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        ProbeRegion region = outcome.Regions.First(region => region.Page == page.PageNumber);

        region.Bounds.LeftPt.ShouldBe(page.BodyOriginXPt);
        region.Bounds.TopPt.ShouldBe(page.BodyOriginYPt);
        region.Bounds.WidthPt.ShouldBe(Extent(page.Grid.Cols, page.Slice.C1, page.Slice.C2) * page.ScaleFactor);
        region.Bounds.HeightPt.ShouldBe(Extent(page.Grid.Rows, page.Slice.R1, page.Slice.R2) * page.ScaleFactor);
    }

    [Fact]
    public void A_multi_area_sheet_flattens_to_the_engine_s_widths_with_the_unmeasured_column_at_zero()
    {
        // FS-03 §13.1 property 2, as this seam has to live with it. `Areas!$H$1:$M$40,Areas!$A$1:$F$40`
        // is two grids: columns 8-13 and columns 1-6. No §2 pass ever asks about column 7, so the
        // dense-from-1 array SheetProbeGrid asks for has an index nothing measured, and this records
        // what went there.
        (WorkbookModel model, StyleTable styles) = Read(MultiAreaWorkbook);
        IReadOnlyList<ProbePage> probed = Probe(model, styles);

        // The premise, measured rather than assumed from the fixture README: two areas, so two grids.
        IReadOnlyList<SheetGrid> grids = [.. probed.Select(page => page.Grid).Distinct()];
        grids.Count.ShouldBe(2);

        SheetGeometryOutcome outcome = Geometry(model, styles).For(MultiAreaSheet);

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        IReadOnlyList<double> widths = outcome.Geometry.ShouldNotBeNull().Grid.ColWidthsPt;

        // Dense from column 1 to the last column either area measured.
        widths.Count.ShouldBe(grids.SelectMany(grid => grid.Cols).Max(col => col.Index));

        // Every index either grid measured carries that grid's own width, bit for bit.
        foreach (ColMetric col in grids.SelectMany(grid => grid.Cols))
        {
            widths[col.Index - 1].ShouldBe(col.WidthPt);
        }

        // And the one index neither did carries zero — the value this seam gives a hidden line, so a
        // reader of the array alone cannot tell the two apart. LayoutProbeGeometry's remarks say so.
        grids.SelectMany(grid => grid.Cols).ShouldNotContain(col => col.Index == GapColumn);
        widths[GapColumn - 1].ShouldBe(0.0);
    }

    [Fact]
    public void The_collapsed_gap_moves_no_rectangle_on_either_area_s_pages()
    {
        // The claim the row above leaves open, and the reason zero is safe rather than merely
        // recorded: every offset the mapping reads is subtracted from another offset on the same
        // page, and a page's slice lies wholly inside one area — so the collapsed column cancels.
        // Asserted on BOTH areas, because the second area's pages are the ones whose absolute
        // offsets the collapse actually moves.
        (WorkbookModel model, StyleTable styles) = Read(MultiAreaWorkbook);
        IReadOnlyList<ProbePage> probed = Probe(model, styles);

        probed.Count.ShouldBeGreaterThan(1, MultiAreaWorkbook);
        probed.Select(page => page.Slice.AreaIndex).Distinct().Count().ShouldBe(2);

        foreach (ProbePage page in probed)
        {
            RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
                new StubReader(new CfRange(
                    MultiAreaSheet,
                    new CellBox(page.Slice.R1, page.Slice.C1, page.Slice.R2, page.Slice.C2))),
                Geometry(model, styles)).Collect();

            outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

            ProbeRegion region = outcome.Regions.First(region => region.Page == page.PageNumber);

            region.Bounds.LeftPt.ShouldBe(page.BodyOriginXPt);
            region.Bounds.WidthPt.ShouldBe(
                Extent(page.Grid.Cols, page.Slice.C1, page.Slice.C2) * page.ScaleFactor);
        }
    }

    [Fact]
    public void A_sheet_the_document_never_printed_has_no_pages_rather_than_no_geometry()
    {
        // FS-10's selection and FS-03 §4.2 both leave sheets off the document, and a sheet that is
        // on no page shows none of its ranges — which is a measurement. Answering Unavailable would
        // void every region in the workbook over a sheet that correctly contributes none, because
        // WorkbookProbeSource is never partially available.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);

        SheetGeometryOutcome outcome = Unprinted(model, styles).For(CfSheet);

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Geometry.ShouldNotBeNull().Pages.ShouldBeEmpty();

        // The control: the same sheet under the same options with no selection DOES print, so the
        // empty list above is FS-10's filter and not a probe that stopped working.
        Geometry(model, styles).For(CfSheet).Geometry.ShouldNotBeNull().Pages.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_chart_frame_on_a_never_printed_sheet_does_not_void_the_workbook()
    {
        // The consumer half of the row above, and the reason that row's Found is the right answer
        // rather than a technicality. A sheet with no pages composes an EMPTY grid — Compose derives
        // the grids from the pages — so every drawing anchor on it is past the metrics. A chart arm
        // that refused over one would discard every region in the workbook, because the source is
        // never partially available, under a diagnostic naming the grid instead of the sheet nobody
        // printed. Since RE-1147 FS-03 §4.2 clause (e) is implemented, so a chart-only worksheet is
        // no longer this shape — its frame's rectangle joins the used range and the sheet
        // paginates. The shape this arm takes is the one `Unprinted` below builds and FS-10 §2
        // makes ordinary: a `--sheets` selection naming no sheet this workbook has.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);

        // Anchored far past any grid this workbook can produce, so nothing places it either way and
        // the two arms below differ only in whether the sheet printed.
        var frame = new ChartFrame(
            CfSheet,
            new AnchorCell(200, 0.0, 5_000, 0.0),
            new AnchorCell(204, 0.0, 5_010, 0.0),
            null,
            null);

        RegionSourceOutcome unprinted = RegionSources.WorkbookProbes(
            new StubReader(new WorkbookProbeSet([frame], [])),
            Unprinted(model, styles)).Collect();

        unprinted.Available.ShouldBeTrue(unprinted.UnavailableReason);
        unprinted.Regions.ShouldBeEmpty();

        // The control, and what keeps OPEN-27 where it was: the same frame on the same sheet when
        // the document DOES print it is still refused, because there a page exists that the frame is
        // missing from and no clip could say where on it the chart belongs.
        RegionSourceOutcome printed = RegionSources.WorkbookProbes(
            new StubReader(new WorkbookProbeSet([frame], [])),
            Geometry(model, styles)).Collect();

        printed.Available.ShouldBeFalse();
        printed.UnavailableReason.ShouldNotBeNull().ShouldContain("chart frame anchored at r5000c200");
    }

    [Fact]
    public void A_workbook_past_an_fs12_cap_is_refused_for_every_sheet_and_names_the_cap()
    {
        // FS-12 §5's layout-stage caps are charged to a probe by the same code that charges a
        // conversion, so a workbook the engine refuses is a workbook this refuses. MaxGridEntries is
        // the reachable one on a small fixture: GridBudget commits a sheet's rows x columns before
        // its first grid, so one entry is under any sheet this tree holds.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);

        var capped = new LayoutProbeGeometry(
            model,
            Options,
            styles,
            new FontResolverOptions(),
            ResourceLimits.Defaults with { MaxGridEntries = 1L },
            CfReferenceDate.DeterministicReferenceDate);

        SheetGeometryOutcome held = capped.For(CfSheet);

        held.Available.ShouldBeFalse();
        held.Geometry.ShouldBeNull();
        held.UnavailableReason.ShouldNotBeNull().ShouldContain("FS-12 §5 layout-stage cap");
        held.UnavailableReason.ShouldContain("no sheet of it has grid metrics or pages");

        // Every sheet, not the sheets that would have printed: the cap fired during pagination, so
        // which those are is not known. A sheet the model does not hold takes the refusal too — the
        // cap outranks the halves-disagree arm, which would otherwise blame the workbook reader for
        // a workbook that was never paginated.
        SheetGeometryOutcome unknown = capped.For("Invented");

        unknown.Available.ShouldBeFalse();
        unknown.UnavailableReason.ShouldBe(held.UnavailableReason);
        unknown.UnavailableReason.ShouldNotBeNull().ShouldNotContain("the two halves disagree");

        // The control: the same workbook under the registry's own defaults paginates, so the refusal
        // above is the cap and not a probe that cannot run at all.
        Geometry(model, styles).For(CfSheet).Available.ShouldBeTrue();
    }

    [Fact]
    public void A_sheet_the_workbook_model_does_not_hold_is_refused_rather_than_answered_empty()
    {
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);

        SheetGeometryOutcome outcome = Geometry(model, styles).For("Invented");

        outcome.Available.ShouldBeFalse();
        outcome.Geometry.ShouldBeNull();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("'Invented'");
        outcome.UnavailableReason.ShouldContain("the two halves disagree");
    }

    [Fact]
    public void The_hosted_half_reads_the_workbook_itself_and_answers_what_the_composed_half_does()
    {
        // FS-01 §3.1's whole claim, measured rather than argued: the report-free intake and the read
        // this suite composes with a ReportBuilder of its own produce the same pages for the same
        // workbook. If the two ever diverged — a reader dropped, a pass reordered — a `score` run
        // would measure a document nobody rendered, and no other row here could see it.
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);

        SheetGeometryOutcome composed = Geometry(model, styles).For(CfSheet);
        SheetGeometryOutcome hosted = Hosted(CfWorkbook).For(CfSheet);

        composed.Available.ShouldBeTrue(composed.UnavailableReason);
        hosted.Available.ShouldBeTrue(hosted.UnavailableReason);

        SheetProbeGeometry expected = composed.Geometry.ShouldNotBeNull();
        SheetProbeGeometry actual = hosted.Geometry.ShouldNotBeNull();

        // Member by member rather than ShouldBe on the record: SheetProbeGeometry holds
        // IReadOnlyList members, so the record's own equality is reference equality on them and
        // would pass over two entirely different grids.
        expected.Pages.ShouldNotBeEmpty("a comparison over no pages would pass over anything");
        actual.Pages.ShouldBe(expected.Pages);
        actual.Grid.ColWidthsPt.ShouldBe(expected.Grid.ColWidthsPt);
        actual.Grid.RowHeightsPt.ShouldBe(expected.Grid.RowHeightsPt);

        // Both halves of the multi-area case too, because that fixture is the one whose grid the
        // adapter has to flatten — the arithmetic most likely to differ between two reads.
        (WorkbookModel areas, StyleTable areaStyles) = Read(MultiAreaWorkbook);

        Hosted(MultiAreaWorkbook).For(MultiAreaSheet).Geometry.ShouldNotBeNull()
            .Grid.ColWidthsPt
            .ShouldBe(Geometry(areas, areaStyles).For(MultiAreaSheet).Geometry.ShouldNotBeNull()
                .Grid.ColWidthsPt);
    }

    [Fact]
    public void The_hosted_half_reaches_the_row_measurement_that_shapes_text()
    {
        // WHY THIS ROW EXISTS, and it is not "more coverage". Every other fixture these rows probe
        // — CF/dup-unique, LAY/print-area-multi — comes back with every row at its sheet default:
        // FS-03 §3.2's `CannotRaise` prunes every cell before `AutoHeightCells` lays one out, so the
        // probe never enters FS-06's shaper and never touches HarfBuzz. That made the whole suite
        // blind to the one part of pass 1 with a native dependency, and RE-1086's review found it:
        // `tests/Rendlio.Harness.Cli` had become a caller of HarfBuzz with no Linux native asset,
        // which is a DllNotFoundException on the runner and green on every Windows gate
        // (docs/DEVELOPMENT.md §6 row 7). This row is the one that would have reddened.
        //
        // It is asserted through the measurement's own OUTPUT rather than by inspecting loaded
        // modules: a module probe would be spelled differently per platform and would say nothing
        // about whether the height that reached the seam was the engine's. A grown row cannot be
        // produced without the shaping pass having run.
        SheetProbeGeometry probe = Hosted(RowAutoWorkbook)
            .For(RowAutoSheet)
            .Geometry
            .ShouldNotBeNull();

        IReadOnlyList<double> heights = probe.Grid.RowHeightsPt;

        // The fixture's sixteen rows, all of them present in the flattened per-sheet array.
        heights.Count.ShouldBeGreaterThanOrEqualTo(16);

        // Every one of them grew. The floor is the sheet's own stated default, so this fails as a
        // whole if §3.2 stopped being reached rather than only for the row that changed.
        heights.Take(16).ShouldAllBe(height => height > RowAutoDefaultHeightPt);

        // And it grew BY LINE COUNT, which a measurement that merely returned some constant could
        // not do. The fixture's four bands are (Calibri 8, Calibri 11, Arial 10, Times New Roman 12)
        // × 1..4 hard-LF lines, so within each band the height is strictly increasing.
        foreach (int band in new[] { 0, 4, 8, 12 })
        {
            for (int line = 1; line < 4; line++)
            {
                heights[band + line].ShouldBeGreaterThan(
                    heights[band + line - 1],
                    $"rows {band + 1}..{band + 4} carry 1..4 hard-LF lines, so row {band + line + 1} "
                        + "must be taller than the one above it");
            }
        }

        // The control the rest of this suite gives from the other side, restated here so this row
        // carries its own: the fixtures the other rows use do NOT reach the measurement, which is
        // why they could not have caught what this catches.
        Hosted(CfWorkbook)
            .For(CfSheet)
            .Geometry
            .ShouldNotBeNull()
            .Grid.RowHeightsPt
            .Distinct()
            .Count()
            .ShouldBe(1, "CF/dup-unique paginates with every row at its default — nothing is grown");
    }

    [Fact]
    public void The_hosted_half_reads_nothing_until_a_sheet_is_asked_for()
    {
        // FS-13 §3 step 4 consequence (a) has the geometry asked once per sheet the WORKBOOK half
        // named, so a workbook with neither a chart frame nor a CF range never asks — and `Hosted`
        // must not read the package anyway. A path that does not exist is the cheapest way to see
        // it: composing over one is silent, and asking for a sheet is what raises the refusal.
        ISheetProbeGeometry absent = Hosted("no-such-workbook.xlsx");

        SheetGeometryOutcome outcome = absent.For(CfSheet);

        outcome.Available.ShouldBeFalse();
        outcome.Geometry.ShouldBeNull();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("FS-01 §3.1's intake");
    }

    [Fact]
    public void A_package_the_intake_refuses_is_recorded_rather_than_thrown()
    {
        // The bytes a corpus entry can actually carry that the render also refused: not a package at
        // all. FS-01 §1.1's sniffer answers that with an InvalidContainerException, and the seam owes
        // an HRN013 rather than an exception out of ScoreRun's composition root.
        string path = Path.Combine(
            Path.GetTempPath(),
            "rh-intake-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        File.WriteAllText(path, "not a package");

        try
        {
            SheetGeometryOutcome outcome = LayoutProbeGeometry
                .Hosted(path, Render("en-US"))
                .For(CfSheet);

            outcome.Available.ShouldBeFalse();
            outcome.Geometry.ShouldBeNull();
            outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("FS-01 §3.1's read");
            outcome.UnavailableReason.ShouldContain("no sheet of it has a model");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_locale_outside_the_engine_s_cultures_is_recorded_rather_than_defaulted()
    {
        // The sidecar's `locale` is free text (FS-13 §1.3) and FS-02 §15.4's snapshot is closed, so a
        // tag outside it is a tag the candidate render itself refused with exit 3. Substituting
        // en-US would answer about a document nobody produced, and would do it silently.
        SheetGeometryOutcome outcome = LayoutProbeGeometry
            .Hosted(Absolute(CfWorkbook), Render("xx-XX"))
            .For(CfSheet);

        outcome.Available.ShouldBeFalse();
        outcome.Geometry.ShouldBeNull();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("'xx-XX'");
        outcome.UnavailableReason.ShouldContain("FS-02 §15.4");

        // The control: the same call with a tag the snapshot does carry answers.
        Hosted(CfWorkbook).For(CfSheet).Available.ShouldBeTrue();
    }

    [Fact]
    public void Every_pin_the_probe_runs_under_is_the_candidate_render_s_own()
    {
        // FS-03 §13.1 makes the font sources a parameter and not a default because the Normal face
        // decides §2.1's MDW and therefore every column width and every page boundary; the reference
        // date reaches §4.2(d)'s painted bounds and the culture reaches FS-02's display formatting
        // and through it §3.2's auto row heights. So the mapping is asserted field by field rather
        // than through its effect: on any one committed fixture a dropped pin produces identical
        // pages, which is precisely the mutation a behavioural row cannot see.
        var render = new CandidateRenderOptions("de-DE", ReferenceDate, "ms-fonts", FontsDirectory);

        EngineCultures.TryGet(render.Culture, out CultureSpec? culture).ShouldBeTrue();

        RenderOptions options = LayoutProbeGeometry.ProbeOptions(
            Absolute(CfWorkbook),
            render,
            culture!);

        options.Culture.ShouldBeSameAs(culture);
        options.ReferenceDateTime.ShouldBe(new DateTime(2026, 3, 14, 0, 0, 0, DateTimeKind.Utc));
        options.ReferenceDateTime.Kind.ShouldBe(DateTimeKind.Utc);
        options.Deterministic.ShouldBeTrue("the argument vector passes --deterministic always");
        options.InputFileName.ShouldBe("input.xlsx");

        // The two the vector does not state: --sheets is absent so FS-10 §4.3's default selection
        // stands, and Title reaches FS-08 §3's metadata only.
        options.Sheets.ShouldBeNull();
        options.Title.ShouldBeNull();
        options.Watermark.ShouldBeFalse();

        FontResolverOptions fonts = LayoutProbeGeometry.ProbeFonts(render);

        fonts.FontDirectories.ShouldBe([FontsDirectory]);
        fonts.UseSystemFonts.ShouldBeFalse("FS-06 §1 step 2, and the vector never passes --use-system-fonts");
    }

    [Fact]
    public void The_adapter_guards_its_arguments_and_observes_cancellation()
    {
        (WorkbookModel model, StyleTable styles) = Read(CfWorkbook);
        var fonts = new FontResolverOptions();
        DateOnly reference = CfReferenceDate.DeterministicReferenceDate;

        Should.Throw<ArgumentNullException>(() =>
            new LayoutProbeGeometry(null!, Options, styles, fonts, ResourceLimits.Defaults, reference));
        Should.Throw<ArgumentNullException>(() =>
            new LayoutProbeGeometry(model, null!, styles, fonts, ResourceLimits.Defaults, reference));
        Should.Throw<ArgumentNullException>(() =>
            new LayoutProbeGeometry(model, Options, null!, fonts, ResourceLimits.Defaults, reference));
        Should.Throw<ArgumentNullException>(() =>
            new LayoutProbeGeometry(model, Options, styles, null!, ResourceLimits.Defaults, reference));
        Should.Throw<ArgumentNullException>(() =>
            new LayoutProbeGeometry(model, Options, styles, fonts, null!, reference));

        LayoutProbeGeometry geometry = Geometry(model, styles);

        Should.Throw<ArgumentNullException>(() => geometry.For(null!));

        Should.Throw<ArgumentNullException>(() => LayoutProbeGeometry.Hosted(null!, Render("en-US")));
        Should.Throw<ArgumentNullException>(() => LayoutProbeGeometry.Hosted(Absolute(CfWorkbook), null!));
        // Both arms the doc names, because ThrowIfNullOrWhiteSpace splits them: null is an
        // ArgumentNullException and blank is an ArgumentException, and the first derives from
        // the second, so a row asserting only the base type would pass over either.
        Should.Throw<ArgumentNullException>(() => LayoutProbeGeometry.Unavailable(null!));
        Should.Throw<ArgumentException>(() => LayoutProbeGeometry.Unavailable(" "));

        ISheetProbeGeometry refused = LayoutProbeGeometry.Unavailable("nothing composed it");

        refused.For(CfSheet).UnavailableReason.ShouldBe("nothing composed it");
        Should.Throw<ArgumentNullException>(() => refused.For(null!));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        // Both before the probe has run and after it has: the token is honoured at the boundaries,
        // which is what WorkbookProbeSource's per-sheet walk needs of it — and for the hosted half
        // it is also the token FS-01 §3.1's read runs its governor under.
        Should.Throw<OperationCanceledException>(() => geometry.For(CfSheet, cancelled.Token));
        geometry.For(CfSheet).Available.ShouldBeTrue();
        Should.Throw<OperationCanceledException>(() => geometry.For(CfSheet, cancelled.Token));
        Should.Throw<OperationCanceledException>(
            () => Hosted(CfWorkbook).For(CfSheet, cancelled.Token));
        Should.Throw<OperationCanceledException>(() => refused.For(CfSheet, cancelled.Token));
    }

    /// <summary>The adapter over one workbook, under <see cref="Options"/>.</summary>
    /// <param name="model">The model.</param>
    /// <param name="styles">Its style table.</param>
    /// <returns>The adapter.</returns>
    private static LayoutProbeGeometry Geometry(WorkbookModel model, StyleTable styles) => new(
        model,
        Options,
        styles,
        new FontResolverOptions(),
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate);

    /// <summary>The adapter over one workbook that FS-10's selection leaves entirely unprinted.</summary>
    /// <param name="model">The model.</param>
    /// <param name="styles">Its style table.</param>
    /// <returns>The adapter, whose every sheet answers Found with no pages.</returns>
    /// <remarks>
    /// <see cref="Options"/> with a <c>sheets</c> filter naming a sheet the workbook does not have.
    /// FS-03 §4.2's own route to the same state — a sheet with no significant cell — needs a fixture
    /// this tree does not hold, and RE-1147 moved it further away rather than nearer: clause (e) is
    /// implemented, so a sheet carrying a drawing anchor is now one that <em>does</em> paginate.
    /// Both routes arrive at the same empty page list, which is all this helper needs.
    /// </remarks>
    private static LayoutProbeGeometry Unprinted(WorkbookModel model, StyleTable styles) => new(
        model,
        new RenderOptions(
            deterministic: true,
            referenceDateTime: new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            culture: CultureSpec.EnUs,
            inputFileName: "input.xlsx",
            sheets: ["a sheet this workbook does not have"]),
        styles,
        new FontResolverOptions(),
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate);

    /// <summary>The engine's own probe over one workbook, under the same six arguments.</summary>
    /// <param name="model">The model.</param>
    /// <param name="styles">Its style table.</param>
    /// <returns>One record per printed page.</returns>
    private static IReadOnlyList<ProbePage> Probe(WorkbookModel model, StyleTable styles) =>
        LayoutProbe.Pages(
            model,
            Options,
            styles,
            new FontResolverOptions(),
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate);

    /// <summary>
    /// What FS-13 §3 step 4 owes for one cell box, computed from the engine's per-area grids rather
    /// than from the flattened sheet array the adapter builds.
    /// </summary>
    /// <param name="pages">The probed pages.</param>
    /// <param name="box">The box, 1-based and inclusive.</param>
    /// <returns>One entry per page the box paints, in page order.</returns>
    /// <remarks>
    /// The independent path, and the reason this is not a second copy of
    /// <c>WorkbookProbeMapping</c>: it indexes each page's <em>own</em> grid by
    /// <c>ColMetric.Index</c>, so it never sees the sheet-wide array, its gaps, or the order the
    /// areas were flattened in. Anything the flattening got wrong shows up as a disagreement here.
    /// </remarks>
    private static IEnumerable<(int Page, RegionKind Kind, RectPt Bounds)> Expected(
        IReadOnlyList<ProbePage> pages,
        CellBox box)
    {
        foreach (ProbePage page in pages)
        {
            double left = Leading(page.Grid.Cols, box.Col1);
            double right = Leading(page.Grid.Cols, box.Col2 + 1);
            double top = Leading(page.Grid.Rows, box.Row1);
            double bottom = Leading(page.Grid.Rows, box.Row2 + 1);

            double windowLeft = Leading(page.Grid.Cols, page.Slice.C1);
            double windowRight = Leading(page.Grid.Cols, page.Slice.C2 + 1);
            double windowTop = Leading(page.Grid.Rows, page.Slice.R1);
            double windowBottom = Leading(page.Grid.Rows, page.Slice.R2 + 1);

            double clippedLeft = Math.Max(left, windowLeft);
            double clippedTop = Math.Max(top, windowTop);
            double clippedRight = Math.Min(right, windowRight);
            double clippedBottom = Math.Min(bottom, windowBottom);

            if (clippedRight <= clippedLeft || clippedBottom <= clippedTop)
            {
                continue;
            }

            yield return (
                page.PageNumber,
                RegionKind.Cf,
                new RectPt(
                    page.BodyOriginXPt + ((clippedLeft - windowLeft) * page.ScaleFactor),
                    page.BodyOriginYPt + ((clippedTop - windowTop) * page.ScaleFactor),
                    (clippedRight - clippedLeft) * page.ScaleFactor,
                    (clippedBottom - clippedTop) * page.ScaleFactor));
        }
    }

    /// <summary>The distance from a grid's own origin to a column's leading edge.</summary>
    /// <param name="cols">The grid's columns, ascending by index.</param>
    /// <param name="index">The 1-based column; one past the last is the grid's trailing edge.</param>
    /// <returns>The offset in sheet-space points.</returns>
    private static double Leading(IReadOnlyList<ColMetric> cols, int index) =>
        cols.Where(col => col.Index < index).Sum(col => col.WidthPt);

    /// <summary>The distance from a grid's own origin to a row's leading edge.</summary>
    /// <param name="rows">The grid's rows, ascending by index.</param>
    /// <param name="index">The 1-based row; one past the last is the grid's trailing edge.</param>
    /// <returns>The offset in sheet-space points.</returns>
    private static double Leading(IReadOnlyList<RowMetric> rows, int index) =>
        rows.Where(row => row.Index < index).Sum(row => row.HeightPt);

    /// <summary>The total width of a run of columns, inclusive.</summary>
    /// <param name="cols">The grid's columns.</param>
    /// <param name="first">The first column, 1-based.</param>
    /// <param name="last">The last column, 1-based.</param>
    /// <returns>The extent in sheet-space points.</returns>
    private static double Extent(IReadOnlyList<ColMetric> cols, int first, int last) =>
        cols.Where(col => col.Index >= first && col.Index <= last).Sum(col => col.WidthPt);

    /// <summary>The total height of a run of rows, inclusive.</summary>
    /// <param name="rows">The grid's rows.</param>
    /// <param name="first">The first row, 1-based.</param>
    /// <param name="last">The last row, 1-based.</param>
    /// <returns>The extent in sheet-space points.</returns>
    private static double Extent(IReadOnlyList<RowMetric> rows, int first, int last) =>
        rows.Where(row => row.Index >= first && row.Index <= last).Sum(row => row.HeightPt);

    /// <summary>The pins a candidate render of one of these fixtures is invoked with.</summary>
    /// <param name="culture">The BCP-47 tag, which the sidecar's <c>locale</c> supplies in a real run.</param>
    /// <returns>The record <c>ScoreRun</c> hands <c>LayoutProbeGeometry.Hosted</c>.</returns>
    private static CandidateRenderOptions Render(string culture) =>
        new(culture, ReferenceDate, "ofl-only", FontsDirectory);

    /// <summary>The hosted adapter over one committed workbook, under <see cref="Render"/>'s pins.</summary>
    /// <param name="relativePath">The workbook, repo-relative.</param>
    /// <returns>The adapter, which has read nothing yet.</returns>
    private static ISheetProbeGeometry Hosted(string relativePath) =>
        LayoutProbeGeometry.Hosted(Absolute(relativePath), Render("en-US"));

    /// <summary>FS-00 §3 stages 1–2, as much of them as a probe reads.</summary>
    /// <param name="relativePath">The workbook, repo-relative.</param>
    /// <returns>The model with its sheets streamed, and the style table beside it.</returns>
    /// <remarks>
    /// <para>The worksheet parts are matched to sheets by position among the worksheet
    /// relationships — the shortcut <c>LayoutFixtureRun</c> and <c>Rendlio.Ooxml.Tests</c>'
    /// <c>WorksheetRun</c> both take, and for the same reason: FS-01 §4.1 has no member for the
    /// <c>r:id</c> that binds them. Without this pass <c>Sheet.Print</c> is null for every sheet and
    /// a probe measures nothing.</para>
    /// <para>Sound only while a workbook states its worksheets in the order its workbook part states
    /// their relationships — a property of the bytes in this tree rather than of the format, and one
    /// <c>CF/defined-name-today</c> does not have: desktop Excel saved it with <c>rId2</c> before
    /// <c>rId1</c>, so a positional loop hands each of its two sheets the other's part, silently and
    /// with the sheet names still reading right. The case does not arise here, because the two
    /// workbooks this helper is called with — <see cref="CfWorkbook"/> and
    /// <see cref="MultiAreaWorkbook"/> — state one worksheet each, so the pairing is the identity.
    /// <c>Rendlio.Layout.Tests</c>' <c>FixtureWorksheetOrderTests</c> holds the set of committed
    /// fixtures whose two orders disagree entire — this workbook and RE-1163's six chart probes, none
    /// of which is read through here — so a further workbook read through here is checked against
    /// that list rather than assumed safe. <see cref="Hosted(string)"/> is immune
    /// either way: it reads through <c>WorkbookIntakeReader</c>, which binds each part by its own
    /// sheet's <c>r:id</c>, and <see cref="RowAutoWorkbook"/>'s three sheets are read only that
    /// way.</para>
    /// </remarks>
    private static (WorkbookModel Model, StyleTable Styles) Read(string relativePath)
    {
        var report = new ReportBuilder(ParseWarnings.Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Absolute(relativePath), governor);

        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookModel workbook = WorkbookReader.Read(package, graph, governor, report);
        ResolvedTheme? theme = ThemeReader.Read(package, graph, governor, report);
        StyleTable styles = StyleTableReader.Read(package, graph, governor, report, theme);

        var budget = UsedRangeBudget.For(ResourceLimits.Defaults);
        List<OpcPart> parts =
        [
            .. graph.OfRole(PartRole.Worksheet)
                .Where(static part => part.Part is not null)
                .Select(static part => part.Part!),
        ];

        int at = 0;
        List<Sheet> sheets = [];
        foreach (Sheet sheet in workbook.Sheets)
        {
            sheets.Add(sheet.Kind == SheetKind.Worksheet && at < parts.Count
                ? WorksheetReader.Read(package, graph, governor, report, budget, sheet, parts[at++])
                : sheet);
        }

        return (workbook with { Sheets = sheets }, styles);
    }

    /// <summary>One committed fixture's absolute path.</summary>
    /// <param name="relativePath">The repo-relative path, with forward slashes.</param>
    /// <returns>The absolute path.</returns>
    private static string Absolute(string relativePath) => Path.Combine(
        HarnessRepoPaths.Root,
        relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A workbook half that answers with the set it was given.</summary>
    /// <param name="set">The chart frames and CF ranges.</param>
    /// <remarks>
    /// For the rows whose subject is a rectangle no committed workbook states — a page's own body
    /// slice, and a chart frame on a sheet the tree has no chart-only fixture for. The real reader
    /// is exercised by the end-to-end row above and by <c>WorkbookProbeReaderTests</c>; what is
    /// stubbed here is the input, never the geometry.
    /// </remarks>
    private sealed class StubReader(WorkbookProbeSet set) : IWorkbookProbeReader
    {
        /// <summary>The CF-only shape the rows over a body slice want.</summary>
        /// <param name="ranges">The CF ranges.</param>
        internal StubReader(params CfRange[] ranges)
            : this(new WorkbookProbeSet([], ranges))
        {
        }

        /// <inheritdoc/>
        public string Describe => "a stated probe set";

        /// <inheritdoc/>
        public WorkbookProbeOutcome Read(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            return WorkbookProbeOutcome.Found(set);
        }
    }
}
