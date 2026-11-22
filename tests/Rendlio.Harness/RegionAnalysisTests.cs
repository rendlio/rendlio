using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 4 over the three <c>spec/fixtures/HARNESS/</c> pairs whose content it is, plus the
/// semantics the fixtures cannot reach: erosion, windows fully inside a region, and a region source
/// that could not run.
/// </summary>
/// <remarks>
/// The fixture rows are asserted from their own committed <c>expected.score.json</c> rather than
/// from literals repeated here — the same rule <c>DiffPipelineTests</c> states for steps 2–3, and
/// for the same reason: FS-13 §Fixtures fixes what each pair must conclude, so a test that restated
/// those numbers would be checking this file against itself.
/// </remarks>
public sealed class RegionAnalysisTests
{
    /// <summary>
    /// FS-13 §Fixtures row 1 — "ssimPerPage all 1.0; zero findings; band A".
    /// </summary>
    [Fact]
    public async Task The_identical_pair_scores_exactly_the_one_its_fragment_commits()
    {
        double expected = Bound(HarnessPairs.IdenticalPair, "exactly");

        DiffPipelineState state = await Step4(HarnessPairs.IdenticalPair);
        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        regions.Pages.Count.ShouldBe(1);
        regions.Pages[0].Page.ShouldBe(1);
        regions.Pages[0].Ssim.ShouldNotBeNull().ShouldBe(expected);
        regions.Pages[0].BelowFloor.ShouldBeFalse();
        regions.SsimPerPage.ShouldBe([expected]);

        // Not "to within a tolerance": two identical rasters give 1.0 exactly, and the fragment says
        // `exactly`. See Ssim's remarks for why that is arithmetic rather than luck.
        expected.ShouldBe(1.0);

        // Every window position on the page, at stride 1. The raster is one pixel short of the
        // FS's own factor on the height — PdfRaster records the measurement — so the count is taken
        // from the raster this run produced rather than from 1275 × 1650.
        RasterPagePair pair = state.Pairs[0];
        regions.Pages[0].Windows.ShouldBe((long)(pair.Oracle.WidthPx - 10) * (pair.Oracle.HeightPx - 10));

        // The text regions are real and every one of them is identical between the two halves, so
        // the colour error over each is zero and no pixel differs at any stage.
        regions.Regions.ShouldNotBeEmpty();
        foreach (RegionMeasurement region in regions.Regions)
        {
            region.Kind.ShouldBe(RegionKind.Text);
            region.DifferingPixels.ShouldBe(0);
            region.ErodedDifferingPixels.ShouldBe(0);
            region.MeanColourError.ShouldNotBeNull().ShouldBe(0.0);
            region.ErodedPixels.ShouldBeGreaterThan(0, "an inflated word box is wider than two pixels");
            region.Ssim.ShouldNotBeNull().ShouldBe(1.0);
        }
    }

    /// <summary>
    /// FS-13 §Fixtures row 9 — "Blurred page, SSIM ≈ 0.95 → <c>M-SSIM-FLOOR</c>".
    /// </summary>
    [Fact]
    public async Task The_ssim_degraded_pair_falls_below_the_rubric_floor()
    {
        double atMost = Bound(HarnessPairs.SsimDegraded, "atMost");

        DiffPipelineState state = await Step4(HarnessPairs.SsimDegraded);
        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        double measured = regions.Pages[0].Ssim.ShouldNotBeNull();

        measured.ShouldBeLessThanOrEqualTo(
            atMost,
            "the fixture's README derives ≤ 0.9529 under the FS's Gaussian window and commits "
                + "0.96 with headroom for the stripes' anti-aliasing");
        measured.ShouldBeGreaterThan(
            0.90,
            "and the derivation puts it near 0.95, not near zero — a value far below the bound "
                + "would satisfy the fragment while measuring something else");

        regions.Pages[0].BelowFloor.ShouldBeTrue(
            "RUBRIC §4's floor is 0.9700 and the page is under it");
        RubricThresholds.SsimFloor.ShouldBe(0.9700);

        // The stripe field is painted with `re … f` and is on none of RUBRIC §2's four kinds, so
        // step 4 measures no region over it — which is what the fragment's forbidden `M-COLOUR`
        // says from the other side.
        regions.Regions.ShouldNotContain(static region =>
            region.Kind == RegionKind.Table || region.Kind == RegionKind.Cf);
    }

    /// <summary>
    /// FS-13 §Fixtures row 10 — "CF probe region CIEDE2000 ≈ 8 → <c>M-CF-VISUAL</c> candidate flagged".
    /// </summary>
    [Fact]
    public async Task The_colour_delta_pairs_cf_probe_carries_the_colour_error_its_fragment_commits()
    {
        (double expected, double tolerance) = ColourError(HarnessPairs.ColourDelta);

        DiffPipelineState state = await Step4(
            HarnessPairs.ColourDelta,
            new FixtureRegionFile(
                HarnessFixturePaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName)));

        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        RegionMeasurement probe = regions.Regions
            .Single(static region => region.Kind == RegionKind.Cf);

        probe.Source.ShouldBe(
            FixtureRegionFile.SourceName,
            "the region came through the fixture-data arm of the seam, which is what row 10 needs "
                + "because a HARNESS pair has no workbook to probe");
        probe.Page.ShouldBe(1);
        probe.Pixels.ShouldBe(new PixelRect(150, 500, 375, 100), "the README's '375 × 100 px'");
        probe.Clipped.ShouldBeFalse();

        probe.MeanColourError.ShouldNotBeNull().ShouldBe(expected, tolerance);

        // The erosion is what makes that number the pair's own colour difference rather than one
        // diluted by the anti-aliased boundary: exactly one pixel comes off each side.
        probe.MaskPixels.ShouldBe(375 * 100);
        probe.ErodedPixels.ShouldBe((375 - 2) * (100 - 2));
        probe.ErodedDifferingPixels.ShouldBe(
            probe.ErodedPixels,
            "the eroded mask is interior only, so every pixel of it is one of the two flat fills");

        // The pre-erosion count is left as an inequality on purpose: the outermost ring is the
        // rasteriser's anti-aliasing of the fill's edge, and how many of those pixels happen to
        // land on the same byte in both halves is pdfium's business rather than the metric's.
        probe.DifferingPixels.ShouldBeGreaterThanOrEqualTo(probe.ErodedDifferingPixels);
        probe.DifferingPixels.ShouldBeLessThanOrEqualTo(probe.MaskPixels);

        // Region SSIM over two flat fills is ~1: the fills differ by one grey level and by nothing
        // structural. The colour metric sees the difference; the structural one does not, which is
        // what the fixture was built to hold apart.
        probe.Ssim.ShouldNotBeNull().ShouldBeGreaterThan(0.999);
        probe.SsimWindows.ShouldBe((375 - 10) * (100 - 10), "the README's 32 850 windows");

        // And the page as a whole stays above the floor — the fixture's README derives ≥ 0.9908 —
        // so the row cannot be satisfied by an SSIM finding it forbids.
        regions.Pages[0].BelowFloor.ShouldBeFalse();
        regions.Pages[0].Ssim.ShouldNotBeNull().ShouldBeGreaterThan(RubricThresholds.SsimFloor);
    }

    [Fact]
    public async Task An_unavailable_region_source_is_recorded_on_the_run_state_with_its_hrn()
    {
        // Every HARNESS pair takes this path: there is no workbook behind a prepared PDF, so step
        // 4's third source cannot run and the run has to say so rather than measure nothing.
        DiffPipelineState state = await Step4(HarnessPairs.IdenticalPair);
        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        RegionSourceRecord workbook = regions.Sources
            .Single(static source => source.Name == RegionSources.WorkbookProbesName);

        workbook.Available.ShouldBeFalse();
        workbook.RegionCount.ShouldBe(0);
        workbook.UnavailableReason.ShouldNotBeNullOrWhiteSpace();

        regions.Sources.ShouldContain(source =>
            source.Name == OracleRegionMasks.SourceName && source.Available && source.RegionCount > 0);

        // The diagnostic is on the run state, where FS-13 §4.2 reads them — not only inside the
        // step-4 result.
        HarnessDiagnostic entry = state.Diagnostics.Single(static line => line.Code.Id == "HRN013");
        entry.IsError.ShouldBeFalse();
        entry.Message.ShouldContain(HarnessPairs.IdenticalPair);
        entry.Message.ShouldContain(RegionSources.WorkbookProbesName);
    }

    [Fact]
    public async Task A_run_that_skipped_step_4_is_returned_untouched()
    {
        // FS-13 §3 step 3 skips steps 4–5 on a page-count mismatch, and stepsSkipped is where that
        // is recorded. Running anyway would produce measurements the FS has said must not exist.
        DiffPipelineState before = await RunPair(HarnessPairs.PageCountMismatch);
        before.ReachedRegionAnalysis.ShouldBeFalse();

        DiffPipelineState after = RegionAnalysis.Run(before, Sources(HarnessPairs.PageCountMismatch));

        after.ShouldBeSameAs(before);
        after.Regions.ShouldBeNull();
        after.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_difference_confined_to_a_masks_boundary_survives_nowhere_after_erosion()
    {
        // RUBRIC §3.3 N1's condition, stated as two counts: "pixel diffs eliminated by 1-px
        // erosion". No fixture pair can produce it — the pairs differ by construction across whole
        // regions — so it is built here from two planes that differ only on the mask's outermost
        // ring, which is the shape an anti-aliased edge has.
        var region = new PixelRect(10, 8, 20, 14);
        byte[] oracle = Plane(200, 40, 30);
        byte[] candidate = Plane(200, 40, 30);

        foreach ((int x, int y) in Ring(region))
        {
            candidate[((y * 40) + x) * RasterConstants.RgbBytesPerPixel] = 40;
        }

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic(oracle, candidate, 40, 30, region),
            [new StubSource("stub", RegionKind.Cf, region)]);

        RegionMeasurement measured = state.Regions.ShouldNotBeNull().Regions.Single();

        measured.MaskPixels.ShouldBe(region.Area);
        measured.DifferingPixels.ShouldBe(Ring(region).Count, "the whole boundary ring differs");
        measured.ErodedPixels.ShouldBe((region.Width - 2) * (region.Height - 2));
        measured.ErodedDifferingPixels.ShouldBe(0, "and nothing inside it does");
        measured.MeanColourError.ShouldNotBeNull().ShouldBe(0.0);
    }

    [Fact]
    public void A_region_thinner_than_the_window_reports_no_ssim_rather_than_a_number()
    {
        // The shape a table mask over a hairline rule always has. Reported as an absence with the
        // window count beside it, never as a 0.0 that would read as a total structural mismatch.
        var rule = new PixelRect(4, 12, 30, 2);
        byte[] oracle = Plane(200, 40, 30);
        byte[] candidate = Plane(200, 40, 30);

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic(oracle, candidate, 40, 30, rule),
            [new StubSource("stub", RegionKind.Table, rule)]);

        RegionMeasurement measured = state.Regions.ShouldNotBeNull().Regions.Single();

        measured.Ssim.ShouldBeNull();
        measured.SsimWindows.ShouldBe(0);

        // Two pixels tall, so the 1-px erosion takes both rows and leaves the colour error with no
        // population either — also an absence, also recorded.
        measured.MaskPixels.ShouldBe(rule.Area);
        measured.ErodedPixels.ShouldBe(0);
        measured.MeanColourError.ShouldBeNull();
    }

    [Fact]
    public void A_region_running_past_the_raster_is_clipped_and_says_so()
    {
        var beyond = new PixelRect(30, 20, 20, 20);
        byte[] oracle = Plane(200, 40, 30);
        byte[] candidate = Plane(200, 40, 30);

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic(oracle, candidate, 40, 30, beyond),
            [new StubSource("stub", RegionKind.Chart, beyond)]);

        RegionMeasurement measured = state.Regions.ShouldNotBeNull().Regions.Single();

        measured.Clipped.ShouldBeTrue();
        measured.Pixels.ShouldBe(new PixelRect(30, 20, 10, 10));
    }

    [Fact]
    public void The_mask_of_two_touching_regions_is_eroded_as_one()
    {
        // FS-13 §3 step 4 says "union of oracle word bounding boxes", and this is what the word
        // "union" buys: two boxes sharing an edge have no eroded seam down the middle, so a
        // difference between two adjacent words is measured rather than discarded.
        var left = new PixelRect(6, 6, 12, 12);
        var right = new PixelRect(18, 6, 12, 12);

        byte[] oracle = Plane(200, 40, 30);
        byte[] candidate = Plane(200, 40, 30);

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic(oracle, candidate, 40, 30, left),
            [new StubSource("stub", RegionKind.Text, left, right)]);

        IReadOnlyList<RegionMeasurement> measured = state.Regions.ShouldNotBeNull().Regions;
        measured.Count.ShouldBe(2);

        // Eroded separately each box would keep 10 × 10; as one 24 × 12 mask the shared edge
        // survives and each half keeps a full 12 columns of its own interior.
        measured[0].ErodedPixels.ShouldBe(11 * 10);
        measured[1].ErodedPixels.ShouldBe(11 * 10);
        (measured[0].ErodedPixels + measured[1].ErodedPixels).ShouldBe((24 - 2) * (12 - 2));
    }

    [Fact]
    public void Erosion_takes_one_pixel_off_every_side_including_the_rasters_own_edge()
    {
        bool[] mask = new bool[10 * 8];
        for (int y = 2; y < 6; y++)
        {
            for (int x = 3; x < 8; x++)
            {
                mask[(y * 10) + x] = true;
            }
        }

        bool[] eroded = RegionAnalysis.Erode(mask, 10, 8);

        eroded.Count(static value => value).ShouldBe((5 - 2) * (4 - 2));
        eroded[(3 * 10) + 4].ShouldBeTrue("interior");
        eroded[(2 * 10) + 4].ShouldBeFalse("top row of the mask");
        eroded[(3 * 10) + 3].ShouldBeFalse("left column of the mask");

        // A mask that runs to the raster's own edge loses that edge too: the neighbours are not
        // there, and the mask ends where the image does.
        bool[] full = new bool[10 * 8];
        Array.Fill(full, true);
        RegionAnalysis.Erode(full, 10, 8).Count(static value => value).ShouldBe(8 * 6);

        // And a mask two pixels across erodes to nothing at all.
        bool[] thin = new bool[10 * 8];
        thin[(4 * 10) + 4] = true;
        thin[(4 * 10) + 5] = true;
        RegionAnalysis.Erode(thin, 10, 8).ShouldAllBe(static value => !value);
    }

    [Fact]
    public void Step_4_refuses_a_null_state_or_a_null_source_list()
    {
        Should.Throw<ArgumentNullException>(() => RegionAnalysis.Run(null!, []));
        Should.Throw<ArgumentNullException>(
            () => RegionAnalysis.Run(Synthetic(Plane(0, 12, 12), Plane(0, 12, 12), 12, 12, default), null!));
    }

    /// <summary>A source that hands back a fixed list of pixel rectangles, converted to points.</summary>
    /// <param name="Name">Its name.</param>
    /// <param name="Kind">The kind every region it produces has.</param>
    /// <param name="Rectangles">The rectangles, in pixels.</param>
    private sealed record StubSource(string Name, RegionKind Kind, params PixelRect[] Rectangles) : IRegionSource
    {
        public RegionSourceOutcome Collect(CancellationToken ct = default) =>
            RegionSourceOutcome.Found(
                [.. Rectangles.Select(rectangle => new ProbeRegion(1, Kind, Points(rectangle), Name))]);
    }

    /// <summary>Runs FS-13 §3 steps 1–3 over a committed pair, then step 4 over the result.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="extra">Any source beyond the oracle masks and the workbook probes.</param>
    /// <returns>The run state, with step 4's measurements on it.</returns>
    private static async Task<DiffPipelineState> Step4(string fixtureId, params IRegionSource[] extra)
    {
        DiffPipelineState state = await RunPair(fixtureId);
        state.ReachedRegionAnalysis.ShouldBeTrue();

        return RegionAnalysis.Run(state, [.. Sources(fixtureId), .. extra]);
    }

    /// <summary>The two sources every HARNESS pair has: the oracle's masks, and the absent workbook.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The sources, in the order step 4 consults them.</returns>
    private static IRegionSource[] Sources(string fixtureId) =>
    [
        new OracleRegionMasks(
            File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName))),
        RegionSources.WorkbookProbes(),
    ];

    /// <summary>FS-13 §3 steps 1–3 over one committed pair, step 1 skipped.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The run state.</returns>
    private static Task<DiffPipelineState> RunPair(string fixtureId) =>
        DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                fixtureId,
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName)),
            adapter: null);

    /// <summary>One fragment's <c>ssimPerPage</c> bound for page 1.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="kind"><c>exactly</c> or <c>atMost</c>.</param>
    /// <returns>The value the fragment commits.</returns>
    private static double Bound(string fixtureId, string kind)
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        JsonElement entry = document.RootElement.GetProperty("ssimPerPage").EnumerateArray().Single();
        entry.GetProperty("page").GetInt32().ShouldBe(1);

        return entry.GetProperty(kind).GetDouble();
    }

    /// <summary>One fragment's <c>regionColourError</c>.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The value it commits and the tolerance it allows.</returns>
    private static (double Expected, double Tolerance) ColourError(string fixtureId)
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        JsonElement error = document.RootElement.GetProperty("regionColourError");

        return (error.GetProperty("expected").GetDouble(), error.GetProperty("tolerance").GetDouble());
    }

    /// <summary>A run state over two hand-built rasters, as if steps 1–3 had produced it.</summary>
    /// <param name="oracle">The oracle's 24-bit plane.</param>
    /// <param name="candidate">The candidate's.</param>
    /// <param name="width">Their pixel width.</param>
    /// <param name="height">Their pixel height.</param>
    /// <param name="region">Unused by the state; kept so a caller reads as one statement.</param>
    /// <returns>The state.</returns>
    private static DiffPipelineState Synthetic(
        byte[] oracle,
        byte[] candidate,
        int width,
        int height,
        PixelRect region)
    {
        _ = region;

        RasterPage Page(byte[] rgb) => new(
            width,
            height,
            width / RasterConstants.PixelsPerPoint,
            height / RasterConstants.PixelsPerPoint,
            rgb,
            PdfRaster.Luma(rgb));

        var pair = new RasterPagePair(1, Page(oracle), Page(candidate), new MediaBoxDelta(1, 0.0, 0.0));

        return new DiffPipelineState(
            "synthetic",
            null,
            new PageCounts(1, 1),
            [pair.Delta],
            [],
            [],
            [],
            RasterCacheOutcome.None,
            RasterCacheOutcome.None)
        {
            Pairs = [pair],
        };
    }

    /// <summary>A 24-bit plane of one grey level.</summary>
    /// <param name="value">The level, written to all three channels.</param>
    /// <param name="width">The plane's width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>The plane.</returns>
    private static byte[] Plane(byte value, int width, int height)
    {
        byte[] plane = new byte[width * height * RasterConstants.RgbBytesPerPixel];
        Array.Fill(plane, value);

        return plane;
    }

    /// <summary>The outermost ring of pixels of a rectangle.</summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>Its boundary pixels.</returns>
    private static List<(int X, int Y)> Ring(PixelRect rectangle)
    {
        List<(int X, int Y)> ring = [];
        for (int y = rectangle.Top; y < rectangle.Bottom; y++)
        {
            for (int x = rectangle.Left; x < rectangle.Right; x++)
            {
                if (x == rectangle.Left || x == rectangle.Right - 1
                    || y == rectangle.Top || y == rectangle.Bottom - 1)
                {
                    ring.Add((x, y));
                }
            }
        }

        return ring;
    }

    /// <summary>The point rectangle that maps to a given pixel rectangle at FS-13 §3 step 2's scale.</summary>
    /// <param name="rectangle">The pixel rectangle.</param>
    /// <returns>The points it comes from.</returns>
    private static RectPt Points(PixelRect rectangle) => new(
        rectangle.Left / RasterConstants.PixelsPerPoint,
        rectangle.Top / RasterConstants.PixelsPerPoint,
        rectangle.Width / RasterConstants.PixelsPerPoint,
        rectangle.Height / RasterConstants.PixelsPerPoint);
}
