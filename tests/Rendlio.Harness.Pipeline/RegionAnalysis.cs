namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The RUBRIC numbers FS-13 §3's measurements and §3 step 6's classification are held against.
/// </summary>
/// <remarks>
/// <para><strong>Written down once, and traceable to the rubric.</strong> Every constant here cites
/// the RUBRIC section that fixes it. The harness measures and never redefines: a measurement that
/// seems to disagree with a band is an Open row and an escalation, not an edit to a number here —
/// <c>docs/RUBRIC.md</c> is amended by version bump and re-signature (RUBRIC §12) and never from
/// this front.</para>
/// <para><strong>Step 4 reads one of them; step 6 reads the rest.</strong>
/// <see cref="SsimFloor"/> appears in step 4 only as <see cref="PageSsim.BelowFloor"/>, the raw
/// comparison with none of RUBRIC §11's precedence on it. The colour thresholds turn a measurement
/// into a finding and are <see cref="RubricClassifier"/>'s alone: applying them in step 4 would put
/// one rule in two places and would make that step's output a verdict rather than a measurement.
/// The two drift numbers are not here because they are not measured here — <c>EdgeDrift</c> owns
/// RUBRIC M1's 4.0 pt and N2's 0.5 pt noise floor, beside the measurement they classify.</para>
/// </remarks>
internal static class RubricThresholds
{
    /// <summary>RUBRIC §4: "The per-page SSIM floor is <b>0.9700</b>."</summary>
    internal const double SsimFloor = 0.9700;

    /// <summary>
    /// RUBRIC §3.2 M4 and M7, and §3.3 N3: a colour error <em>above</em> 5.0 is MAJOR, at or below
    /// it MINOR.
    /// </summary>
    /// <remarks>
    /// Strictly above, in both directions. M7 reads "> 5.0" and N3 reads "≤ 5.0", so exactly 5.0 is
    /// N3's and the two rules partition the measurement with no gap and no overlap.
    /// </remarks>
    internal const double ColourError = 5.0;

    /// <summary>
    /// RUBRIC §3.2 M4: "region SSIM &lt; 0.90 over a CF probed region".
    /// </summary>
    /// <remarks>
    /// M4's second arm, and the only rule in the rubric stated over a <em>region's</em> SSIM rather
    /// than a page's. It is not a second page floor: §4's 0.9700 is the page's, this is one
    /// conditional-formatting range's, and the two are compared against different measurements.
    /// </remarks>
    internal const double CfRegionSsimFloor = 0.90;

    /// <summary>
    /// RUBRIC §5: a file renders acceptably with "zero CRITICAL findings and at most 2 MAJOR
    /// findings".
    /// </summary>
    internal const int AcceptableMajors = 2;
}

/// <summary>One page's global SSIM — FS-13 §3 step 4's first bullet.</summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Ssim">
/// The mean over every window position, or null when the page admits none (a page under 11 px in
/// either axis). Null rather than a stand-in: RUBRIC §4's floor is a comparison, and a page with no
/// measurement is on neither side of it.
/// </param>
/// <param name="Windows">How many window positions the mean is over.</param>
/// <param name="BelowFloor">
/// Whether <paramref name="Ssim"/> is strictly below RUBRIC §4's floor — the raw
/// <c>M-SSIM-FLOOR</c> measurement, <em>without</em> RUBRIC §11 rule 2's suppression. A page already
/// carrying a CRITICAL adds no M6 finding, but that is a fact about the page's other findings and
/// is applied where findings are classified; a measurement that had already been suppressed could
/// not be reproduced from the rasters, which RUBRIC §1.3 requires of everything a verdict cites.
/// </param>
internal sealed record PageSsim(int Page, double? Ssim, long Windows, bool BelowFloor);

/// <summary>
/// What FS-13 §3 step 4's last bullet measured over one probed region.
/// </summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Kind">Which of RUBRIC §2's four kinds the region is.</param>
/// <param name="Source">The <see cref="IRegionSource.Name"/> that produced it.</param>
/// <param name="Bounds">The region in points, as the seam carried it.</param>
/// <param name="Pixels">The region in raster pixels, after clipping to the raster.</param>
/// <param name="Clipped">
/// Whether the mapped rectangle ran past the raster and was clipped. Recorded rather than absorbed:
/// FS-13 §3 step 2 states the point-to-pixel factor and not the page extent, and pdfium's raster is
/// one pixel short of the factor at the bottom of a page.
/// </param>
/// <param name="Ssim">
/// Region SSIM over the windows lying wholly inside <paramref name="Pixels"/>, or null when there
/// are none — a region under 11 px in either axis, which a table mask over a hairline rule always
/// is.
/// </param>
/// <param name="SsimWindows">How many such windows there were.</param>
/// <param name="MaskPixels">How many pixels of the region are in its kind's mask.</param>
/// <param name="ErodedPixels">How many survive the 1-px erosion of that mask.</param>
/// <param name="DifferingPixels">
/// How many mask pixels differ between the two 24-bit rasters, before erosion.
/// </param>
/// <param name="ErodedDifferingPixels">How many differ after it.</param>
/// <param name="MeanColourError">
/// Mean CIEDE2000 over the eroded pixels, or null when none survive.
/// </param>
/// <remarks>
/// The four pixel counts are what RUBRIC §3.3 N1 is stated in terms of — "pixel diffs eliminated by
/// 1-px erosion" — so anti-aliasing is classifiable from this record without going back to the
/// rasters: a region with <paramref name="DifferingPixels"/> above zero and
/// <paramref name="ErodedDifferingPixels"/> at zero is exactly N1's condition. N3 needs the other
/// half, "colour error ≤ 5.0 <em>with a visible pixel diff</em>", which is the same two counts read
/// the other way round.
/// </remarks>
internal sealed record RegionMeasurement(
    int Page,
    RegionKind Kind,
    string Source,
    RectPt Bounds,
    PixelRect Pixels,
    bool Clipped,
    double? Ssim,
    long SsimWindows,
    int MaskPixels,
    int ErodedPixels,
    int DifferingPixels,
    int ErodedDifferingPixels,
    double? MeanColourError);

/// <summary>
/// Everything FS-13 §3 step 4 measured for one file.
/// </summary>
/// <param name="Pages">One entry per paired page, in page order.</param>
/// <param name="Regions">One entry per probed region, in page then kind then collection order.</param>
/// <param name="Sources">Where the regions came from, and which sources could not run.</param>
internal sealed record RegionAnalysisResult(
    IReadOnlyList<PageSsim> Pages,
    IReadOnlyList<RegionMeasurement> Regions,
    IReadOnlyList<RegionSourceRecord> Sources)
{
    /// <summary>
    /// FS-13 §3.1's <c>SsimPerPage</c>, in page order — or null when some page admits no window.
    /// </summary>
    /// <value>One value per page, or null.</value>
    /// <remarks>
    /// §3.1 types the field <c>IReadOnlyList&lt;double&gt;</c>, which has no way to say "this page
    /// has no measurement". Rather than invent a value for that page or silently shorten the list —
    /// which would misalign every page after it — the whole list is unavailable and
    /// <see cref="Pages"/> says which page it was. Composing the serialised field is step 6's, and
    /// this is the shape it composes from.
    /// </remarks>
    internal IReadOnlyList<double>? SsimPerPage =>
        Pages.All(static page => page.Ssim is not null)
            ? [.. Pages.Select(static page => page.Ssim!.Value)]
            : null;
}

/// <summary>
/// FS-13 §3 step 4 — per-page SSIM, and region SSIM plus colour error over every probed region.
/// </summary>
/// <remarks>
/// <para><strong>Measurements, not findings.</strong> Step 4 produces numbers; RUBRIC §3's rules
/// turn numbers into findings and that is step 6. The one place the two nearly touch is
/// <see cref="PageSsim.BelowFloor"/>, which is the raw comparison against RUBRIC §4 and carries
/// none of §11's precedence — see that member for why the suppression cannot live here.</para>
/// <para><strong>The region set arrives through the seam and nothing else.</strong> This type knows
/// rectangles in points and does not know what a workbook, a word box or a stroked rule is; the
/// three sources FS-13 §3 step 4 names are <see cref="IRegionSource"/> implementations, and one of
/// them reports itself unavailable today. That absence is a recorded fact with an <c>HRN013</c>
/// beside it, never an empty list.</para>
/// <para><strong>The mask is the union; the region is the rectangle.</strong> FS-13 §3 step 4 says
/// "union of oracle word bounding boxes inflated by 1.5 pt" and then asks for a measurement over
/// "each text region", so the two are different things: the mask eroded is the union of that page's
/// regions <em>of that kind</em>, and each region's measurement is taken over what survives inside
/// its own rectangle. The difference is not cosmetic — two words whose inflated boxes touch share an
/// interior boundary, and eroding them separately would discard a band of pixels down the middle of
/// a run of text that no anti-aliasing ever touched. Per kind rather than across all four, because a
/// CF fill sitting under a word is two regions of two kinds and merging their masks would make each
/// one's erosion depend on the other's presence.</para>
/// <para><strong>Region SSIM is over the rectangle; colour error is over the eroded mask.</strong>
/// That is the FS's own split — "region SSIM (same parameters, windows fully inside the region) and
/// mean colour error = mean CIEDE2000 over region pixels after 1-px erosion of the mask" — and it
/// is why both are reported with their populations beside them.</para>
/// </remarks>
internal static class RegionAnalysis
{
    /// <summary>
    /// Runs step 4 over a run that reached it, and folds the result into the run state.
    /// </summary>
    /// <param name="state">
    /// The state <see cref="DiffPipeline.RunAsync"/> produced — FS-13 §3 steps 1–3 and step 5. Step
    /// 5's measurements are carried through unchanged, because this returns <c>state with</c> and
    /// not a new record; nothing here reads them. The text-region masks step 4 needs come from
    /// <paramref name="sources"/> instead, and <see cref="OracleRegionMasks"/> is the one that reads
    /// them out of the oracle with the same <see cref="PdfTextExtraction"/> step 5 used.
    /// </param>
    /// <param name="sources">
    /// The region sources, in the order they should be consulted. FS-13 §3 step 4 names three;
    /// <see cref="RegionSources.WorkbookProbes()"/> is how a run with no workbook still accounts
    /// for the third, and <see cref="WorkbookProbeSource"/> is that source when there is one.
    /// </param>
    /// <param name="ct">Cancellation, observed per source, per page and per SSIM output row.</param>
    /// <returns>
    /// The state with <see cref="DiffPipelineState.Regions"/> filled and any <c>HRN013</c> merged
    /// into its diagnostics — or the state unchanged when step 4 was skipped, which
    /// <see cref="DiffPipelineState.StepsSkipped"/> already records.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static DiffPipelineState Run(
        DiffPipelineState state,
        IEnumerable<IRegionSource> sources,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sources);
        ct.ThrowIfCancellationRequested();

        if (!state.ReachedRegionAnalysis)
        {
            // FS-13 §3 steps 1 and 3 both say "skip steps 4-5" on their stopping conditions, and
            // stepsSkipped is where that is written down. Running anyway would produce measurements
            // the FS has said must not exist; recording a second refusal beside the one already
            // there would say the same thing twice.
            return state;
        }

        RegionSet set = RegionSources.Collect(state.CorpusId, sources, ct);

        var pages = new List<PageSsim>(state.Pairs.Count);
        var regions = new List<RegionMeasurement>();

        foreach (RasterPagePair pair in state.Pairs)
        {
            ct.ThrowIfCancellationRequested();

            // RasterPairing pads both halves to a common extent, so one pair of dimensions
            // describes both planes; Ssim.Compute refuses a pair that disagrees.
            int width = pair.Oracle.WidthPx;
            int height = pair.Oracle.HeightPx;

            SsimMeasurement page = Ssim.Compute(
                pair.Oracle.Gray.Span,
                pair.Candidate.Gray.Span,
                width,
                height,
                ct);

            pages.Add(new PageSsim(
                pair.Page,
                page.Mean,
                page.Windows,
                page.Mean is { } mean && mean < RubricThresholds.SsimFloor));

            regions.AddRange(Measure(pair, set.OnPage(pair.Page), width, height, ct));
        }

        return state with
        {
            Regions = new RegionAnalysisResult(pages, regions, set.Sources),
            Diagnostics = [.. state.Diagnostics, .. set.Diagnostics],
        };
    }

    /// <summary>Measures every probed region on one page.</summary>
    /// <param name="pair">The page pair.</param>
    /// <param name="onPage">The regions on it.</param>
    /// <param name="width">The rasters' pixel width.</param>
    /// <param name="height">Their pixel height.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>One measurement per region, in kind then collection order.</returns>
    private static List<RegionMeasurement> Measure(
        RasterPagePair pair,
        IReadOnlyList<ProbeRegion> onPage,
        int width,
        int height,
        CancellationToken ct)
    {
        var measurements = new List<RegionMeasurement>(onPage.Count);
        var raster = new PixelRect(0, 0, width, height);

        foreach (RegionKind kind in Enum.GetValues<RegionKind>())
        {
            ProbeRegion[] ofKind = [.. onPage.Where(region => region.Kind == kind)];
            if (ofKind.Length == 0)
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();

            PixelRect[] mapped = [.. ofKind.Select(region => region.Bounds.ToPixels())];
            bool[] mask = Mask(mapped, raster, width, height);
            bool[] eroded = Erode(mask, width, height);

            for (int index = 0; index < ofKind.Length; index++)
            {
                ct.ThrowIfCancellationRequested();

                PixelRect clipped = mapped[index].Intersect(raster);

                measurements.Add(Measure(
                    pair,
                    ofKind[index],
                    mapped[index],
                    clipped,
                    mask,
                    eroded,
                    width,
                    height,
                    ct));
            }
        }

        return measurements;
    }

    /// <summary>Measures one region against its kind's mask.</summary>
    /// <param name="pair">The page pair.</param>
    /// <param name="region">The region.</param>
    /// <param name="mapped">Its rectangle in pixels, before clipping.</param>
    /// <param name="clipped">The same rectangle clipped to the raster.</param>
    /// <param name="mask">The kind's mask over the whole page.</param>
    /// <param name="eroded">That mask, eroded by one pixel.</param>
    /// <param name="width">The rasters' pixel width.</param>
    /// <param name="height">Their pixel height.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The measurement.</returns>
    private static RegionMeasurement Measure(
        RasterPagePair pair,
        ProbeRegion region,
        PixelRect mapped,
        PixelRect clipped,
        bool[] mask,
        bool[] eroded,
        int width,
        int height,
        CancellationToken ct)
    {
        SsimMeasurement ssim = clipped.IsEmpty
            ? SsimMeasurement.None
            : Ssim.Compute(pair.Oracle.Gray.Span, pair.Candidate.Gray.Span, width, height, clipped, ct);

        ReadOnlySpan<byte> oracle = pair.Oracle.Rgb.Span;
        ReadOnlySpan<byte> candidate = pair.Candidate.Rgb.Span;

        int maskPixels = 0;
        int erodedPixels = 0;
        int differing = 0;
        int erodedDiffering = 0;
        double total = 0.0;

        // A one-entry memo over the colour pair. Every pixel of a flat fill is the same pair, so a
        // region of one is a single evaluation; a region of a thousand colours degrades to one
        // comparison per pixel and never to something slower. Bounded by construction, which a
        // dictionary over 2^48 possible pairs would not be.
        long lastPair = -1L;
        double lastError = 0.0;

        for (int y = clipped.Top; y < clipped.Bottom; y++)
        {
            for (int x = clipped.Left; x < clipped.Right; x++)
            {
                int at = (y * width) + x;
                if (!mask[at])
                {
                    continue;
                }

                int rgb = at * RasterConstants.RgbBytesPerPixel;
                bool differs = oracle[rgb] != candidate[rgb]
                    || oracle[rgb + 1] != candidate[rgb + 1]
                    || oracle[rgb + 2] != candidate[rgb + 2];

                maskPixels++;
                if (differs)
                {
                    differing++;
                }

                if (!eroded[at])
                {
                    continue;
                }

                erodedPixels++;
                if (differs)
                {
                    erodedDiffering++;
                }

                if (!differs)
                {
                    // ΔE₀₀ of a colour with itself is zero exactly — every difference in the formula
                    // is zero and the root of zero is zero — so this is the value, not a shortcut
                    // around computing it.
                    continue;
                }

                // The two triples packed whole, not hashed: a hash collision here would hand one
                // colour pair the other's ΔE₀₀ with nothing to notice it.
                long key = ((long)((oracle[rgb] << 16) | (oracle[rgb + 1] << 8) | oracle[rgb + 2]) << 24)
                    | (uint)((candidate[rgb] << 16) | (candidate[rgb + 1] << 8) | candidate[rgb + 2]);

                if (key != lastPair)
                {
                    lastError = Ciede2000.Difference(
                        oracle[rgb],
                        oracle[rgb + 1],
                        oracle[rgb + 2],
                        candidate[rgb],
                        candidate[rgb + 1],
                        candidate[rgb + 2]);
                    lastPair = key;
                }

                total += lastError;
            }
        }

        return new RegionMeasurement(
            region.Page,
            region.Kind,
            region.Source,
            region.Bounds,
            clipped,
            clipped != mapped,
            ssim.Mean,
            ssim.Windows,
            maskPixels,
            erodedPixels,
            differing,
            erodedDiffering,
            erodedPixels > 0 ? total / erodedPixels : null);
    }

    /// <summary>The union of one kind's rectangles, as a per-pixel mask over the page.</summary>
    /// <param name="rectangles">The rectangles, before clipping.</param>
    /// <param name="raster">The raster's own extent.</param>
    /// <param name="width">The raster's pixel width.</param>
    /// <param name="height">Its pixel height.</param>
    /// <returns>One flag per pixel.</returns>
    private static bool[] Mask(IReadOnlyList<PixelRect> rectangles, PixelRect raster, int width, int height)
    {
        bool[] mask = new bool[width * height];

        foreach (PixelRect rectangle in rectangles)
        {
            PixelRect clipped = rectangle.Intersect(raster);

            for (int y = clipped.Top; y < clipped.Bottom; y++)
            {
                Array.Fill(mask, true, (y * width) + clipped.Left, clipped.Width);
            }
        }

        return mask;
    }

    /// <summary>
    /// FS-13 §3 step 4's 1-px erosion: a pixel survives when it and all eight of its neighbours are
    /// in the mask.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <param name="width">The raster's pixel width.</param>
    /// <param name="height">Its pixel height.</param>
    /// <returns>The eroded mask.</returns>
    /// <remarks>
    /// <para>Eight neighbours — the 3×3 structuring element — rather than four. Over a rectangle the
    /// two agree exactly, which is the only shape a single region has; they differ at the concave
    /// corner where two rectangles of one union meet, and there the 3×3 element is the one that
    /// removes every pixel touching the boundary, which is what "discards anti-aliased edges"
    /// asks for: an anti-aliased corner bleeds diagonally too.</para>
    /// <para>A pixel on the raster's own edge has neighbours that do not exist and cannot survive.
    /// That is the same rule, not a special case: the mask ends there.</para>
    /// </remarks>
    internal static bool[] Erode(bool[] mask, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(mask);

        bool[] eroded = new bool[mask.Length];

        for (int y = 1; y < height - 1; y++)
        {
            int row = y * width;
            for (int x = 1; x < width - 1; x++)
            {
                int at = row + x;
                if (!mask[at])
                {
                    continue;
                }

                eroded[at] = mask[at - width - 1] && mask[at - width] && mask[at - width + 1]
                    && mask[at - 1] && mask[at + 1]
                    && mask[at + width - 1] && mask[at + width] && mask[at + width + 1];
            }
        }

        return eroded;
    }
}
