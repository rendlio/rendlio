using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// What FS-13 §3 step 4 promises the step-6 classifier, in the places the three committed HARNESS
/// pairs cannot reach it: a region of more than one colour, two kinds over one page, a page with no
/// measurement, the order the measurements arrive in, and the two invariances the front owes.
/// </summary>
/// <remarks>
/// <para>Each pair in <c>spec/fixtures/HARNESS/</c> is one page carrying one flat fill, so between
/// them they exercise the metrics but not the aggregation: every region either differs nowhere or
/// differs by a single <c>(oracle, candidate)</c> colour pair, and no fixture has a second page or a
/// second kind. The rows below are the shapes a corpus file has and a fixture does not, and they are
/// the record RUBRIC §3.2 M6/M7 and §3.3 N1/N3 are read off — so a mean that was really a first
/// value, or a page list that had silently shortened, would be a fidelity band nobody could
/// reproduce.</para>
/// <para>Two cross-checks here are independently derived rather than restated from this tree:
/// §6.2 of <c>tests/Rendlio.Harness/README.md</c> gives the plane definition and the reference
/// method behind
/// <see cref="Multi_window_ssim_matches_an_independently_computed_reference"/>, whose value comes
/// from a non-separable implementation of Wang et al. and therefore shares no code path with
/// <see cref="Ssim"/>.</para>
/// </remarks>
public sealed class RegionAnalysisContractTests
{
    /// <summary>The synthetic raster every hand-built case here measures over.</summary>
    private const int Width = 40;

    /// <summary>Its height.</summary>
    private const int Height = 30;

    [Fact]
    public void A_region_of_two_colour_pairs_averages_both_and_not_the_first()
    {
        // FS-13 §3 step 4 asks for the "mean CIEDE2000 over the region's pixels", and step 4
        // memoises the last colour pair it evaluated -- a one-entry memo, correct only if it misses
        // when the pair changes. Every committed region is a flat fill, so no fixture can tell a
        // mean of two pairs from the first pair applied to all of them. Here the two pairs alternate
        // column by column, so the memo misses on every pixel of the eroded interior.
        var region = new PixelRect(6, 6, 12, 12);

        byte[] oracle = Plane(200);
        byte[] candidate = Plane(200);

        for (int y = region.Top; y < region.Bottom; y++)
        {
            for (int x = region.Left; x < region.Right; x++)
            {
                int at = ((y * Width) + x) * RasterConstants.RgbBytesPerPixel;
                if (x % 2 == 0)
                {
                    candidate[at] = 220;
                }
                else
                {
                    candidate[at + 1] = 180;
                }
            }
        }

        double even = Ciede2000.Difference(200, 200, 200, 220, 200, 200);
        double odd = Ciede2000.Difference(200, 200, 200, 200, 180, 200);

        // Self-check: two pairs a memo could confuse have to be far apart, or the assertion below
        // is the same number twice and passes however the mean is formed.
        Math.Abs(even - odd).ShouldBeGreaterThan(
            4.0,
            "the two colour pairs must be distinguishable for this row to discriminate");

        RegionMeasurement measured = Measure(oracle, candidate, (RegionKind.Cf, 1, region));

        // The eroded interior is 10 x 10 and holds five even and five odd columns per row, so the
        // mean is the plain average of the two -- not `odd`, which is what the first eroded pixel
        // (7, 7) evaluates to and what a memo that never missed would return for all one hundred.
        measured.ErodedPixels.ShouldBe(100);
        measured.ErodedDifferingPixels.ShouldBe(100);
        measured.MeanColourError.ShouldNotBeNull().ShouldBe((even + odd) / 2.0, 1e-12);
    }

    [Fact]
    public void Two_kinds_over_one_page_erode_as_two_masks_and_not_one()
    {
        // The mask is the union per KIND, which is the half of the union rule no fixture reaches:
        // a CF fill sitting under a word is two regions of two kinds, and one mask across both
        // would make each one's erosion depend on the other's presence.
        var left = new PixelRect(6, 6, 12, 12);
        var right = new PixelRect(18, 6, 12, 12);

        byte[] oracle = Plane(200);
        byte[] candidate = Plane(200);

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic([(oracle, candidate)]),
            [new MixedSource("stub", (RegionKind.Text, 1, left), (RegionKind.Cf, 1, right))]);

        IReadOnlyList<RegionMeasurement> measured = state.Regions.ShouldNotBeNull().Regions;
        measured.Count.ShouldBe(2);

        foreach (RegionMeasurement region in measured)
        {
            region.ErodedPixels.ShouldBe(
                10 * 10,
                "each kind erodes its own mask, so each box loses all four of its own edges. A mask "
                    + "merged across kinds would keep the shared edge and give 11 x 10 apiece, "
                    + "which is what The_mask_of_two_touching_regions_is_eroded_as_one asserts of "
                    + "two boxes that really are one kind");
        }
    }

    [Fact]
    public void Ssim_per_page_is_unavailable_when_any_page_admits_no_window()
    {
        // FS-13 §3.1 types ssimPerPage without nulls and has no way to say "this page has no
        // measurement", so the whole list goes unavailable and Pages says which page it was.
        // Inventing a value would be a measurement nobody took; shortening the list would misalign
        // every page after it. A one-page fixture cannot tell that rule from its opposite.
        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic(
                [(Plane(200), Plane(200)), (Plane(200, 8, 30), Plane(200, 8, 30))],
                [(Width, Height), (8, 30)]),
            []);

        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        regions.Pages.Count.ShouldBe(2, "one entry per paired page, however few of them measured");
        regions.Pages[0].Ssim.ShouldNotBeNull();
        regions.Pages[0].Windows.ShouldBeGreaterThan(0);

        regions.Pages[1].Ssim.ShouldBeNull("page 2 is eight pixels wide and the window is eleven");
        regions.Pages[1].Windows.ShouldBe(0);
        regions.Pages[1].BelowFloor.ShouldBeFalse(
            "a page with no measurement is on neither side of RUBRIC §4's floor");

        regions.SsimPerPage.ShouldBeNull(
            "the field is one value per page or nothing at all -- never a list a reader would "
                + "align against the wrong pages");
    }

    [Fact]
    public void Ssim_per_page_is_one_value_per_page_in_page_order()
    {
        // The other side of the rule above, and the shape step 6 serialises. The two pages differ
        // from each other, so a list built from one page twice would not pass.
        byte[] second = Plane(200);
        second[((15 * Width) + 20) * RasterConstants.RgbBytesPerPixel] = 20;

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic([(Plane(200), Plane(200)), (Plane(200), second)]),
            []);

        RegionAnalysisResult regions = state.Regions.ShouldNotBeNull();

        regions.Pages.Select(static page => page.Page).ShouldBe([1, 2]);
        regions.SsimPerPage.ShouldNotBeNull().ShouldBe(
            [regions.Pages[0].Ssim!.Value, regions.Pages[1].Ssim!.Value]);

        regions.Pages[0].Ssim.ShouldNotBeNull().ShouldBe(1.0);
        regions.Pages[1].Ssim.ShouldNotBeNull().ShouldBeLessThan(1.0);
    }

    [Fact]
    public void Measurements_come_out_in_page_then_kind_then_collection_order()
    {
        // RegionAnalysisResult documents "page then kind then collection order", and step 6 reads
        // that list. The sources below hand their regions over scrambled across both axes.
        var box = new PixelRect(6, 6, 12, 12);
        var other = new PixelRect(20, 6, 12, 12);

        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic([(Plane(200), Plane(200)), (Plane(200), Plane(200))]),
            [
                new MixedSource(
                    "stub",
                    (RegionKind.Cf, 2, box),
                    (RegionKind.Cf, 1, box),
                    (RegionKind.Text, 1, other),
                    (RegionKind.Text, 2, other),
                    (RegionKind.Table, 1, box)),
            ]);

        state.Regions.ShouldNotBeNull().Regions
            .Select(static region => (region.Page, region.Kind))
            .ShouldBe([
                (1, RegionKind.Text),
                (1, RegionKind.Table),
                (1, RegionKind.Cf),
                (2, RegionKind.Text),
                (2, RegionKind.Cf),
            ]);
    }

    [Fact]
    public void A_region_wholly_outside_the_raster_is_an_absence_and_not_a_zero()
    {
        // A partially clipped region is already pinned; this is the case where nothing survives the
        // clip at all. Every count is zero because nothing was measured, and the two metrics are
        // absent rather than zero -- a 0.0 colour error reads as "identical" and a 0.0 SSIM reads
        // as "nothing in common", and neither was established.
        var beyond = new PixelRect(60, 40, 10, 10);

        RegionMeasurement measured = Measure(Plane(200), Plane(200), (RegionKind.Chart, 1, beyond));

        measured.Clipped.ShouldBeTrue();
        measured.Pixels.IsEmpty.ShouldBeTrue();
        measured.Ssim.ShouldBeNull();
        measured.SsimWindows.ShouldBe(0);
        measured.MaskPixels.ShouldBe(0);
        measured.ErodedPixels.ShouldBe(0);
        measured.DifferingPixels.ShouldBe(0);
        measured.ErodedDifferingPixels.ShouldBe(0);
        measured.MeanColourError.ShouldBeNull();

        // And the rectangle the seam asked for survives on the record, so a reader can still see
        // which region went unmeasured and where it thought it was.
        measured.Bounds.ShouldBe(Points(beyond));
    }

    /// <summary>
    /// FS-00 §3 R4 — determinism is a product feature, and this is the measurement a fidelity band
    /// is read off.
    /// </summary>
    /// <remarks>
    /// The colour metric accumulates a floating-point sum in traversal order through a one-entry
    /// memo, so "same rasters, same numbers" is a property worth asserting rather than assuming.
    /// Step 4 is re-run over one steps-1-3 state rather than the pair being rasterised twice: the
    /// rasteriser's own determinism is <c>RasterCacheTests</c>' subject, and this is step 4's.
    /// </remarks>
    /// <returns>The test's completion.</returns>
    [Fact]
    public async Task Step_4_measures_the_same_numbers_twice_over_the_same_pair()
    {
        DiffPipelineState state = await Steps123(HarnessPairs.ColourDelta);

        string first = Describe(RegionAnalysis.Run(state, ColourDeltaSources()).Regions.ShouldNotBeNull());
        string second = Describe(RegionAnalysis.Run(state, ColourDeltaSources()).Regions.ShouldNotBeNull());

        second.ShouldBe(first);

        // Self-check: a description of nothing would compare equal to a description of nothing.
        first.ShouldContain("kind=");
        first.ShouldContain("colour=");
    }

    /// <summary>
    /// The whole of step 4 under an ambient culture that formats numbers differently.
    /// </summary>
    /// <remarks>
    /// Two culture-sensitive surfaces cross this front: the committed region file is parsed, and a
    /// rectangle is printed into a diagnostic. A comma decimal separator would read <c>150.0</c> as
    /// fifteen hundred or refuse it outright, and would print a region nobody could find again.
    /// Steps 1-3 run outside the hostile culture because they are the rasteriser's, not step 4's;
    /// the sync call under test is the one wrapped.
    /// </remarks>
    /// <returns>The test's completion.</returns>
    [Fact]
    public async Task Step_4_measures_the_same_numbers_under_a_hostile_number_culture()
    {
        DiffPipelineState state = await Steps123(HarnessPairs.ColourDelta);

        string invariant = Describe(
            RegionAnalysis.Run(state, ColourDeltaSources()).Regions.ShouldNotBeNull());
        string hostile = HostileNumberCulture.Run(() => Describe(
            RegionAnalysis.Run(state, ColourDeltaSources()).Regions.ShouldNotBeNull()));

        hostile.ShouldBe(invariant);

        // The description is written invariantly on both sides, so the comparison is about the
        // measurements rather than about how they were printed -- and the region really is there.
        invariant.ShouldContain("kind=" + Enum.GetName(RegionKind.Cf));
    }

    [Fact]
    public void A_rectangle_prints_its_points_the_same_way_in_every_culture()
    {
        var rectangle = new RectPt(1.5, 2.5, 3.5, 4.5);

        string printed = HostileNumberCulture.Run(rectangle.ToString);

        printed.ShouldBe(rectangle.ToString());
        printed.ShouldContain("1.5");
        printed.ShouldNotContain("1,5");
    }

    [Fact]
    public void The_committed_region_file_reads_the_same_in_every_culture()
    {
        string path = HarnessFixturePaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName);

        RegionSourceOutcome invariant = new FixtureRegionFile(path).Collect();
        RegionSourceOutcome hostile = HostileNumberCulture.Run(
            () => new FixtureRegionFile(path).Collect());

        invariant.Available.ShouldBeTrue(invariant.UnavailableReason);
        hostile.Available.ShouldBeTrue(hostile.UnavailableReason);
        hostile.Regions.ShouldBe(invariant.Regions);

        // Not a vacuous comparison: the file states fractional points, which is where a decimal
        // separator would land.
        invariant.Regions.ShouldHaveSingleItem().Bounds.WidthPt.ShouldBe(HarnessPairs.CfProbeWidthPt);
    }

    /// <summary>
    /// The value in this row was computed by an implementation that shares no code with
    /// <see cref="Ssim"/>.
    /// </summary>
    /// <remarks>
    /// <para>Every other multi-window assertion in this project is either exactly 1.0 — which two
    /// identical planes give under any indexing whatsoever — or a loose inequality from a fixture
    /// README; and the three hand-worked cases in <c>SsimTests</c> are exact but are 11 x 11, which
    /// is one window position. So this is the only <em>exact</em> value over more than one window,
    /// and that is what it is for rather than a claim that nothing else can see the rolling window:
    /// measured, a vertical slot shifted by one also reds <c>Hand_case_2</c>, and a ring buffer that
    /// stops wrapping also reds the degraded pair's bound. Both of those are caught here at the
    /// decimal they first move, and there only once they are severe enough to leave an
    /// inequality.</para>
    /// <para>So: two planes defined by integer arithmetic, mean SSIM over all 91 window positions,
    /// and the same over one region of them. The reference is a direct non-separable double loop
    /// applying <c>w[i]·w[j]</c> per pixel, validated first against the three closed forms
    /// <c>SsimTests</c> derives. README §6.2 states the planes and the method so a reviewer can
    /// redo it in any language; the tolerance is the difference between two summation orders and
    /// nothing else.</para>
    /// </remarks>
    [Fact]
    public void Multi_window_ssim_matches_an_independently_computed_reference()
    {
        const int ReferenceWidth = 23;
        const int ReferenceHeight = 17;

        (byte[] oracle, byte[] candidate) = ReferencePlanes(ReferenceWidth, ReferenceHeight);

        SsimMeasurement whole = Ssim.Compute(oracle, candidate, ReferenceWidth, ReferenceHeight);

        whole.Windows.ShouldBe((ReferenceWidth - 10) * (ReferenceHeight - 10));
        whole.Mean.ShouldNotBeNull().ShouldBe(0.8447302468422783, 1e-11);

        SsimMeasurement region = Ssim.Compute(
            oracle,
            candidate,
            ReferenceWidth,
            ReferenceHeight,
            new PixelRect(3, 2, 18, 14));

        region.Windows.ShouldBe((18 - 10) * (14 - 10));
        region.Mean.ShouldNotBeNull().ShouldBe(0.7965690819180155, 1e-11);
    }

    [Fact]
    public void Every_step_4_entry_point_observes_an_already_cancelled_token()
    {
        byte[] oracle = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);
        string regions = HarnessFixturePaths.FixtureFile(
            HarnessPairs.ColourDelta,
            HarnessPairs.RegionsFileName);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => RegionAnalysis.Run(Synthetic([(Plane(200), Plane(200))]), [], cancelled.Token));

        // A SKIPPED run is where step 4's entry-point check is the only observation point: it
        // returns before it consults a source or reads a page, so with the check gone nothing
        // would look at the token at all. Measured: removing it reds this line and nothing else
        // in the assembly.
        DiffPipelineState skipped = Synthetic([(Plane(200), Plane(200))]) with
        {
            StepsSkipped = [(int)DiffStep.RegionAnalysis],
            Pairs = [],
        };

        skipped.ReachedRegionAnalysis.ShouldBeFalse();
        Should.Throw<OperationCanceledException>(
            () => RegionAnalysis.Run(skipped, [RegionSources.WorkbookProbes()], cancelled.Token));

        Should.Throw<OperationCanceledException>(
            () => RegionSources.Collect("PUB-0001", [RegionSources.WorkbookProbes()], cancelled.Token));
        Should.Throw<OperationCanceledException>(
            () => RegionSources.WorkbookProbes().Collect(cancelled.Token));
        Should.Throw<OperationCanceledException>(
            () => new FixtureRegionFile(regions).Collect(cancelled.Token));
        Should.Throw<OperationCanceledException>(
            () => PdfTextExtraction.Extract(oracle, cancelled.Token));

        // The mask source reads the document through the shared extraction, so cancellation has to
        // reach it as a cancellation rather than arriving as an unreadable document -- which is the
        // one way this could fail quietly: an HRN013 saying the oracle's text layer would not read.
        Should.Throw<OperationCanceledException>(
            () => new OracleRegionMasks(oracle).Collect(cancelled.Token));
    }

    [Fact]
    public void The_step_4_surface_refuses_the_arguments_it_documents_as_refused()
    {
        Should.Throw<ArgumentNullException>(() => RegionAnalysis.Erode(null!, 1, 1));
        Should.Throw<ArgumentNullException>(() => RegionSourceOutcome.Found(null!));
        Should.Throw<ArgumentNullException>(() => new OracleRegionMasks(null!));
        Should.Throw<ArgumentNullException>(() => OracleRegionMasks.TableMask(null!));
        Should.Throw<ArgumentNullException>(() => PdfTextExtraction.Extract(null!));
        Should.Throw<ArgumentNullException>(() => new FixtureRegionFile(null!));

        Should.Throw<ArgumentNullException>(() => RegionSources.Collect(null!, []));
        Should.Throw<ArgumentNullException>(() => RegionSources.Collect("PUB-0001", null!));

        // HRN013's helper, which the seam above reaches with the reason a source handed back. Its
        // three guards are the one part of step 4's surface whose failure would be a rendered
        // diagnostic rather than an exception: HrnCode.Format substitutes positionally through
        // StringBuilder.Append(string?), on which a null is a no-op, so a null arriving here would
        // pass the arity check and come out as a row naming no source, no file, or no reason — an
        // absence recorded illegibly, which is the one thing an HRN013 exists not to be.
        Should.Throw<ArgumentNullException>(() => Hrn.RegionSource(null!, "PUB-0001", "reason"));
        Should.Throw<ArgumentNullException>(() => Hrn.RegionSource("name", null!, "reason"));
        Should.Throw<ArgumentNullException>(() => Hrn.RegionSource("name", "PUB-0001", null!));

        // A blank reason is refused rather than recorded: HRN013's message is the whole of what a
        // reader of an absent region set has, so a row carrying nothing after the colon would make
        // the absence visible and useless at once.
        Should.Throw<ArgumentException>(() => RegionSourceOutcome.Unavailable("   "));
        Should.Throw<ArgumentException>(() => RegionSources.Unavailable("name", "   "));
        Should.Throw<ArgumentException>(() => RegionSources.Unavailable("   ", "reason"));
    }

    /// <summary>Region-file shapes no committed row reaches, and the clause each is refused with.</summary>
    /// <param name="body">The file's contents.</param>
    /// <param name="clause">A phrase the reason has to carry.</param>
    [Theory]
    [InlineData("{\"regions\": []}", "does not declare schemaVersion 1")]
    [InlineData("{\"schemaVersion\": \"1\", \"regions\": []}", "does not declare schemaVersion 1")]
    [InlineData("{\"schemaVersion\": 1, \"regions\": []}", "units this reader does not read")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units + "\", \"regions\": [7]}",
        "has no kind of 'cf' or 'chart'")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units
            + "\", \"regions\": [{\"kind\": \"cf\", \"page\": 1.5, \"leftPt\": 0, \"topPt\": 0, "
            + "\"widthPt\": 1, \"heightPt\": 1}]}",
        "has no 1-based page")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units
            + "\", \"regions\": [{\"kind\": \"cf\", \"page\": 1, \"leftPt\": \"0\", \"topPt\": 0, "
            + "\"widthPt\": 1, \"heightPt\": 1}]}",
        "does not state leftPt, topPt, widthPt and heightPt")]
    public void A_region_file_is_refused_for_the_shapes_no_committed_row_reaches(string body, string clause)
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-regions-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, body, new UTF8Encoding(false));

            RegionSourceOutcome outcome = new FixtureRegionFile(path).Collect();

            outcome.Available.ShouldBeFalse(body);
            outcome.Regions.ShouldBeEmpty();
            outcome.UnavailableReason.ShouldNotBeNull().ShouldContain(clause);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A source that hands back regions of several kinds on several pages.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="regions">The regions, as kind, 1-based page and pixel rectangle.</param>
    private sealed class MixedSource(string name, params (RegionKind Kind, int Page, PixelRect Rect)[] regions)
        : IRegionSource
    {
        /// <inheritdoc/>
        public string Name => name;

        /// <inheritdoc/>
        public RegionSourceOutcome Collect(CancellationToken ct = default) =>
            RegionSourceOutcome.Found(
                [.. regions.Select(region => new ProbeRegion(
                    region.Page,
                    region.Kind,
                    Points(region.Rect),
                    name))]);
    }

    /// <summary>Step 4 over one hand-built page, for the single region a case supplies.</summary>
    /// <param name="oracle">The oracle's 24-bit plane.</param>
    /// <param name="candidate">The candidate's.</param>
    /// <param name="region">The region, as kind, page and pixel rectangle.</param>
    /// <returns>The one measurement.</returns>
    private static RegionMeasurement Measure(
        byte[] oracle,
        byte[] candidate,
        (RegionKind Kind, int Page, PixelRect Rect) region)
    {
        DiffPipelineState state = RegionAnalysis.Run(
            Synthetic([(oracle, candidate)]),
            [new MixedSource("stub", region)]);

        return state.Regions.ShouldNotBeNull().Regions.ShouldHaveSingleItem();
    }

    /// <summary>FS-13 §3 steps 1-3 over one committed pair, step 1 skipped.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The run state, with the page pairs on it.</returns>
    private static async Task<DiffPipelineState> Steps123(string fixtureId)
    {
        DiffPipelineState state = await DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                fixtureId,
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName)),
            adapter: null);

        state.ReachedRegionAnalysis.ShouldBeTrue();

        return state;
    }

    /// <summary>The colour-delta pair's three sources, freshly constructed.</summary>
    /// <returns>The sources, in the order step 4 consults them.</returns>
    /// <remarks>
    /// Rebuilt per call rather than shared, so that a second run of step 4 re-reads the oracle and
    /// re-parses the region file instead of being handed a cached answer -- which is the half of
    /// determinism a shared source would hide.
    /// </remarks>
    private static IRegionSource[] ColourDeltaSources() =>
    [
        new OracleRegionMasks(HarnessPairs.OracleBytes(HarnessPairs.ColourDelta)),
        new FixtureRegionFile(
            HarnessFixturePaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName)),
        RegionSources.WorkbookProbes(),
    ];

    /// <summary>Every number step 4 measured, printed invariantly and in order.</summary>
    /// <param name="result">The measurements.</param>
    /// <returns>A stable rendering, for comparing one run against another.</returns>
    /// <remarks>
    /// Round-trip (<c>"R"</c>) formatting under <see cref="CultureInfo.InvariantCulture"/>, so the
    /// comparison is about the measurements and not about how a culture would print them. Every
    /// field of the record is here, including the provenance: a run that measured the same numbers
    /// from a different source has not reproduced.
    /// </remarks>
    private static string Describe(RegionAnalysisResult result)
    {
        var text = new StringBuilder();

        foreach (PageSsim page in result.Pages)
        {
            text.Append("page=").Append(Invariant(page.Page))
                .Append(" ssim=").Append(Exact(page.Ssim))
                .Append(" windows=").Append(Invariant(page.Windows))
                .Append(" below=").Append(page.BelowFloor ? "yes" : "no")
                .Append('\n');
        }

        foreach (RegionMeasurement region in result.Regions)
        {
            text.Append("page=").Append(Invariant(region.Page))
                .Append(" kind=").Append(Enum.GetName(region.Kind))
                .Append(" source=").Append(region.Source)
                .Append(" bounds=").Append(region.Bounds.ToString())
                .Append(" pixels=").Append(Invariant(region.Pixels.Left))
                .Append(',').Append(Invariant(region.Pixels.Top))
                .Append(',').Append(Invariant(region.Pixels.Width))
                .Append(',').Append(Invariant(region.Pixels.Height))
                .Append(" clipped=").Append(region.Clipped ? "yes" : "no")
                .Append(" ssim=").Append(Exact(region.Ssim))
                .Append(" windows=").Append(Invariant(region.SsimWindows))
                .Append(" mask=").Append(Invariant(region.MaskPixels))
                .Append(" eroded=").Append(Invariant(region.ErodedPixels))
                .Append(" differing=").Append(Invariant(region.DifferingPixels))
                .Append(" erodedDiffering=").Append(Invariant(region.ErodedDifferingPixels))
                .Append(" colour=").Append(Exact(region.MeanColourError))
                .Append('\n');
        }

        foreach (RegionSourceRecord source in result.Sources)
        {
            text.Append("source=").Append(source.Name)
                .Append(" available=").Append(source.Available ? "yes" : "no")
                .Append(" count=").Append(Invariant(source.RegionCount))
                .Append(" reason=").Append(source.UnavailableReason ?? "-")
                .Append('\n');
        }

        return text.ToString();
    }

    /// <summary>A measurement, round-trippably, or the absence it is.</summary>
    /// <param name="value">The measurement.</param>
    /// <returns>Its exact decimal form, or <c>none</c>.</returns>
    private static string Exact(double? value) =>
        value is { } number ? number.ToString("R", CultureInfo.InvariantCulture) : "none";

    /// <summary>An integer, invariantly.</summary>
    /// <param name="value">The integer.</param>
    /// <returns>Its decimal form.</returns>
    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A run state over hand-built rasters, as if steps 1-3 had produced it.</summary>
    /// <param name="pages">One oracle/candidate plane pair per page, in page order.</param>
    /// <param name="extents">Each page's pixel extent, or null for the default one throughout.</param>
    /// <returns>The state.</returns>
    private static DiffPipelineState Synthetic(
        IReadOnlyList<(byte[] Oracle, byte[] Candidate)> pages,
        IReadOnlyList<(int Width, int Height)>? extents = null)
    {
        var pairs = new List<RasterPagePair>(pages.Count);

        for (int index = 0; index < pages.Count; index++)
        {
            (int width, int height) = extents is null ? (Width, Height) : extents[index];

            RasterPage Page(byte[] rgb) => new(
                width,
                height,
                width / RasterConstants.PixelsPerPoint,
                height / RasterConstants.PixelsPerPoint,
                rgb,
                PdfRaster.Luma(rgb));

            pairs.Add(new RasterPagePair(
                index + 1,
                Page(pages[index].Oracle),
                Page(pages[index].Candidate),
                new MediaBoxDelta(index + 1, 0.0, 0.0)));
        }

        return new DiffPipelineState(
            "synthetic",
            null,
            new PageCounts(pages.Count, pages.Count),
            [.. pairs.Select(static pair => pair.Delta)],
            [],
            [],
            [],
            RasterCacheOutcome.None,
            RasterCacheOutcome.None)
        {
            Pairs = pairs,
        };
    }

    /// <summary>A 24-bit plane of one grey level.</summary>
    /// <param name="value">The level, written to all three channels.</param>
    /// <param name="width">The plane's width; the default raster's when omitted.</param>
    /// <param name="height">Its height.</param>
    /// <returns>The plane.</returns>
    private static byte[] Plane(byte value, int width = Width, int height = Height)
    {
        byte[] plane = new byte[width * height * RasterConstants.RgbBytesPerPixel];
        Array.Fill(plane, value);

        return plane;
    }

    /// <summary>
    /// The two grayscale planes README §6.2 defines for the independent SSIM cross-check.
    /// </summary>
    /// <param name="width">The planes' width.</param>
    /// <param name="height">Their height.</param>
    /// <returns>The oracle and the candidate.</returns>
    /// <remarks>
    /// Integer arithmetic only, so the planes are reproducible in any language a reference is
    /// written in: the oracle is <c>(17x + 31y + 7) mod 256</c> and the candidate adds
    /// <c>(xy) mod 11</c> to it. The perturbation is structured rather than random, so a
    /// re-derivation needs no shared generator.
    /// </remarks>
    private static (byte[] Oracle, byte[] Candidate) ReferencePlanes(int width, int height)
    {
        byte[] oracle = new byte[width * height];
        byte[] candidate = new byte[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width) + x;
                int value = ((17 * x) + (31 * y) + 7) % 256;

                oracle[at] = (byte)value;
                candidate[at] = (byte)((value + ((x * y) % 11)) % 256);
            }
        }

        return (oracle, candidate);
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
