using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/drawing-extent</c> — FS-03 §4.2(e) and §14 over a workbook whose printed
/// rectangle is decided entirely by <c>xl/drawings/drawing1.xml</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The A/B is the assertion</b>, exactly as it is for clause (d) in
/// <see cref="UsedRangeCfFixtureTests"/>: the same parsed sheet through
/// <see cref="PrintRegions.For"/> twice, with <see cref="NoDrawingFacets"/> and with
/// <see cref="DrawingAnchorBounds"/>, and nothing else different. §4.2(e) is not a rectangle a
/// reader can derive from <c>sheetData</c> — it is whatever §14 resolves the anchors to — so the
/// claim worth making is that swapping the seam, and nothing else, moves the answer from
/// <c>A1:D5</c> to <c>A1:N17</c>.
/// </para>
/// <para>
/// <b>The run is a real parse.</b> <see cref="LayoutFixtureRun"/> opens the committed bytes through
/// <c>Rendlio.Ooxml</c>, so these assertions run over the frames <c>DrawingReader</c> actually took
/// out of the package rather than over the declaration they were written from — which is what makes
/// the reader, the relationship resolution and §14's arithmetic one claim instead of three.
/// </para>
/// </remarks>
public sealed class DrawingExtentFixtureTests
{
    private static readonly Sheet Parsed = Read();

    /// <summary>
    /// The A/B. One seam swapped, one rectangle moved — and the two arms are asserted as a
    /// difference, so a fixture edit that moved both together cannot leave it green.
    /// </summary>
    [Fact]
    public void Drawing_anchors_alone_move_the_trimmed_rectangle()
    {
        SheetPrintRegions without = Run(NoDrawingFacets.Instance);
        SheetPrintRegions with = Run(Bounds());

        without.Source.ShouldBe(PrintRegionSource.UsedRange);
        with.Source.ShouldBe(PrintRegionSource.UsedRange);

        without.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.DrawingExtentWithoutFacets);
        with.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.DrawingExtentExpected);
        with.Areas[0].ShouldNotBe(without.Areas[0]);
    }

    /// <summary>(e)'s contribution on its own, before §4.2 unions it with anything.</summary>
    [Fact]
    public void The_anchored_blocks_are_those_of_the_three_visible_frames()
    {
        Bounds()
            .AnchoredBlocks(Parsed)
            .ShouldBe([TestSheets.Range("K8", "N12"), TestSheets.Range("J2", "K5"), TestSheets.Range("A15", "A17")]);
    }

    /// <summary>
    /// §14 resolved per frame: each anchor kind's own rectangle, and which cells it covers.
    /// </summary>
    /// <remarks>
    /// The union in the test above cannot see a frame that resolved to the wrong rectangle as long
    /// as another frame covers the same edge, so each is taken on its own. Every number here is the
    /// fixture's printed grid — 60.36 pt per column, 19.92 pt per row — applied to the anchor the
    /// package writes, and is arithmetic rather than an observation of Excel.
    /// </remarks>
    [Theory]
    [InlineData(0, "K8", "N12")]
    [InlineData(1, "J2", "K5")]
    [InlineData(2, "A15", "A17")]
    public void Each_anchor_kind_resolves_to_the_cells_section_14_puts_it_over(
        int index,
        string from,
        string to)
    {
        var metrics = SheetAxisMetrics.For(
            Parsed,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt);

        DrawingFrame frame = Parsed.Drawings[index];
        AnchorGeometry.Cells(AnchorGeometry.Rect(frame.Anchor, metrics)!.Value, metrics)
            .ShouldBe(TestSheets.Range(from, to));
    }

    /// <summary>
    /// The hidden frame is read, is the fourth of four, and contributes nothing — FS-03 OPEN-50.
    /// </summary>
    /// <remarks>
    /// Both halves matter. That it is <em>read</em> is what makes the exclusion a decision rather
    /// than a reader that dropped an anchor it did not understand, and the rectangle it would have
    /// produced is stated here so the negative is a claim about a real frame.
    /// </remarks>
    [Fact]
    public void A_hidden_frame_is_read_and_extends_nothing()
    {
        Parsed.Drawings.Count.ShouldBe(4);

        DrawingFrame hidden = Parsed.Drawings[3];
        hidden.Hidden.ShouldBeTrue();
        hidden.Name.ShouldBe("Picture 4");

        var metrics = SheetAxisMetrics.For(
            Parsed,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt);

        // What it would have added: seventeen columns and twenty-three rows past the answer.
        AnchorGeometry.Cells(AnchorGeometry.Rect(hidden.Anchor, metrics)!.Value, metrics)
            .ShouldBe(TestSheets.Range("Z30", "AE40"));

        LayoutFixtures.DrawingExtentExpected.To.Col1.ShouldBeLessThan(26);
        LayoutFixtures.DrawingExtentExpected.To.Row1.ShouldBeLessThan(30);
    }

    /// <summary>A frame that is set not to print contributes nothing either, whatever its kind.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_frame_that_is_not_printed_extends_nothing(int index)
    {
        CellRange[] all = [.. Bounds().AnchoredBlocks(Parsed)];

        Bounds()
            .AnchoredBlocks(Parsed with { Drawings = [.. Parsed.Drawings.Select((frame, at) => at == index ? frame with { PrintsWithSheet = false } : frame)] })
            .ShouldBe(all.Where((_, at) => at != index));
    }

    /// <summary>
    /// The two pictures resolve to one <c>xl/media/image1.png</c>, and the shapes resolve to
    /// nothing — the relationship half of the read.
    /// </summary>
    [Fact]
    public void A_pictures_blip_resolves_to_the_part_the_drawings_own_relationships_name()
    {
        Parsed.Drawings[0].ImagePartName.ShouldBe(LayoutFixtures.DrawingImagePart);
        Parsed.Drawings[3].ImagePartName.ShouldBe(LayoutFixtures.DrawingImagePart);

        Parsed.Drawings[1].ImagePartName.ShouldBeNull();
        Parsed.Drawings[2].ImagePartName.ShouldBeNull();

        // No frame of this fixture holds a chart, so every one of them resolves no chart part —
        // the negative that separates "the reader looked" from "the reader guessed".
        Parsed.Drawings.ShouldAllBe(frame => frame.ChartPartName == null);
        Parsed.Drawings.ShouldAllBe(frame => frame.Graphic == GraphicFrameContent.None);
    }

    /// <summary>
    /// The two frames that resolve to no image part are <em>shapes</em> — the construct
    /// <c>F-LAY-shape</c> lists this directory for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing asserted this until RE-784 gave the construct an id. The test above reads the same
    /// two frames and says only that their <c>ImagePartName</c> is null, which a connector, a group
    /// shape or an anchor child the reader did not recognise would satisfy just as well, and
    /// <see cref="DrawingFrame.Graphic"/> being <c>None</c> rules a chart and a diagram out rather
    /// than ruling a shape in. So the id whose one fixture is this directory rested on a property
    /// of the committed bytes that no test read.
    /// </para>
    /// <para>
    /// Three sentences go false together if it drifts, and the registry gate sees none of them: the
    /// entry's own <c>fixtures: [LAY/drawing-extent]</c>, FS-03 §14's "whose committed
    /// <c>drawing1.xml</c> carries two <c>xdr:sp</c> beside its two <c>xdr:pic</c>", and the
    /// directory README's copy of that sentence. <c>REG002</c> counts a listed directory and never
    /// opens it — and this fixture's package is generated from <see cref="LayoutFixtures"/>, so a
    /// frame declaration changed from <c>Shape</c> to <c>Picture</c> and regenerated would leave
    /// the suite green with an id registered against a workbook that no longer carries it.
    /// </para>
    /// <para>
    /// The whole sequence is asserted rather than the two shapes alone, because the claim is about
    /// what this package is composed of — two pictures and two shapes, in the document order §14
    /// reads them in — and a sequence cannot be satisfied by a frame that moved.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_shapes_F_LAY_shape_is_registered_against_are_in_the_committed_package()
    {
        IReadOnlyList<DrawingFrameKind> kinds =
            [.. Parsed.Drawings.Select(static frame => frame.Kind)];

        DrawingFrameKind[] expected =
        [
            DrawingFrameKind.Picture,
            DrawingFrameKind.Shape,
            DrawingFrameKind.Shape,
            DrawingFrameKind.Picture,
        ];

        kinds.ShouldBe(expected);
    }

    /// <summary>
    /// §4.2(e) is what moves the rectangle, and not the sheet's grid or its two cells: the same
    /// sheet with its frames removed answers the control arm through the wired seam too.
    /// </summary>
    /// <remarks>
    /// The control arm above swaps the <em>seam</em>; this one swaps the <em>model</em>. Together
    /// they rule out an implementation whose real input is something else about the sheet — the
    /// stated column widths, say — because that half is identical in both runs here.
    /// </remarks>
    [Fact]
    public void A_sheet_with_the_same_grid_and_no_frames_is_trimmed_to_its_cells()
    {
        Sheet bare = Parsed with { Drawings = [] };

        PrintRegions.For(
                bare,
                [],
                LayoutFixtures.Styles(),
                Bounds(),
                LayoutReport.Builder())
            .Areas.ShouldHaveSingleItem()
            .ShouldBe(LayoutFixtures.DrawingExtentWithoutFacets);
    }

    /// <summary>
    /// The wired run records <c>F-LAY-used-range</c> <c>rendered</c> once, located at the rectangle
    /// it actually produced — so the report names the answer (e) gave rather than the one the cells
    /// alone would have.
    /// </summary>
    [Fact]
    public void The_used_range_occurrence_names_the_rectangle_the_anchors_produced()
    {
        ReportBuilder report = LayoutReport.Builder();
        _ = Run(Bounds(), report);

        FeatureEntry entry = LayoutReport.Seal(report)
            .Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe(
            [ReportLocation.ForCell(LayoutFixtures.DrawingSheetName, "A1:N17")]);
    }

    /// <summary>
    /// Two independent parses and two independent metric builds produce the same rectangle
    /// (FS-03 §1, FS-00 §3 R4).
    /// </summary>
    [Fact]
    public void The_answer_is_a_function_of_the_workbook()
    {
        Sheet first = Read();
        Sheet second = Read();

        Bounds().AnchoredBlocks(first).ShouldBe(Bounds().AnchoredBlocks(second));
    }

    /// <summary>
    /// The pages the engine really emits, and why there are two of them: <c>A1:N17</c> is 14
    /// columns of 60.36 pt, wider than a US Letter portrait body, so §6.3 cuts it into two column
    /// strips. The control arm's <c>A1:D5</c> is one page.
    /// </summary>
    /// <remarks>
    /// The claim the WI is about, taken end to end rather than at the seam: an anchored frame
    /// changes how many pages the document has. <see cref="LayoutEngineRun"/> runs the whole stage,
    /// so this is the wiring in <see cref="SheetPaginator"/> as well as the clause — a run that
    /// resolved (e) correctly and never passed it to §4.2 would emit one page here.
    /// </remarks>
    [Fact]
    public void The_anchors_put_the_sheet_on_a_second_page()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(LayoutFixtures.DrawingExtent);

        run.Result.Ir.Pages.Count.ShouldBe(2);
        run.Map(LayoutFixtures.DrawingSheetName).Printed.ShouldBeTrue();

        // The same sheet through §4–§6 with the frames taken away: one page. Nothing else about the
        // model differs, so the second page is the anchors' and not the grid's.
        Sheet bare = Parsed with { Drawings = [] };
        SheetPaginator.Paginate(
                bare,
                [],
                LayoutFixtures.Styles(),
                LayoutEngineRun.NormalFace,
                LayoutEngineRun.NormalSizePt,
                LayoutReport.Builder(),
                LayoutReport.Budget(),
                LayoutReport.Grids(),
                NoAutoHeightCells.Instance)
            .Pages.Count().ShouldBe(1);
    }

    /// <summary>The sheet as <c>Rendlio.Ooxml</c> reads it out of the committed bytes.</summary>
    private static Sheet Read() => LayoutFixtureRun.Read(LayoutFixtures.DrawingExtent)
        .Workbook.Sheets.Single(static sheet =>
            string.Equals(sheet.Name, LayoutFixtures.DrawingSheetName, StringComparison.Ordinal));

    /// <summary>§4.2(e)'s seam, wired the way <see cref="SheetPaginator"/> wires it.</summary>
    private static DrawingAnchorBounds Bounds() =>
        new(LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);

    private static SheetPrintRegions Run(IDrawingFacets drawings, ReportBuilder? report = null) =>
        PrintRegions.For(
            Parsed,
            [],
            LayoutFixtures.Styles(),
            drawings,
            report ?? LayoutReport.Builder());
}
