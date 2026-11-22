namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The numbers FS-13 §3 step 4 fixes for SSIM. Every one of them is specification, not a knob.
/// </summary>
/// <remarks>
/// <para><strong>FS-13 §3 step 4, first bullet, verbatim:</strong> "Global SSIM per page on the
/// grayscale rasters: 11×11 Gaussian window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, stride 1, mean
/// over all window positions, no downsampling." RUBRIC §2's <em>SSIM</em> definition restates the
/// same five parameters, and RUBRIC §4 puts a signed floor at the fourth decimal of the number they
/// produce. Moving any of them re-bands every file in <c>spec/corpus-baseline.json</c>.</para>
/// <para><strong>These are not the sweep's to move either.</strong> FS-13 OPEN-7 is a sensitivity
/// study over window size and σ against the fixed 0.9700 floor; its own wording says the floor does
/// not move, and until it runs the FS parameters ship verbatim. A change to a number here is a pull
/// request against <c>docs/FS/FS-13-corpus-oracle-harness.md</c> and <c>docs/RUBRIC.md</c>, never an
/// edit made because a measurement came out awkward.</para>
/// <para><strong>Not in <c>spec/harness-config.yaml</c>, deliberately.</strong> OPEN-7's discovery
/// task ends "fix parameters in harness config", and that is the state after the sweep, not before
/// it: the config file is FS-13 §1.2's pin list, <c>HarnessConfigReader</c> rejects a key it does
/// not declare, and <c>Fs07DoubleRunGateTests</c> reddens on any top-level key the file does not
/// already carry. Declaring the parameters there before anyone has measured them would put a
/// movable face on a number nobody may move.</para>
/// </remarks>
internal static class SsimParameters
{
    /// <summary>The window's side, in pixels — FS-13 §3 step 4's <c>11×11</c>.</summary>
    internal const int WindowPx = 11;

    /// <summary>The Gaussian's standard deviation, in pixels.</summary>
    internal const double Sigma = 1.5;

    /// <summary>The luminance stabiliser's coefficient.</summary>
    internal const double K1 = 0.01;

    /// <summary>The contrast stabiliser's coefficient.</summary>
    internal const double K2 = 0.03;

    /// <summary>
    /// The dynamic range of the grayscale rasters FS-13 §3 step 2 derives — an 8-bit plane, so 255.
    /// </summary>
    internal const double DynamicRange = 255.0;

    /// <summary>
    /// FS-13 §3 step 4's <c>stride 1</c>: every window position, one pixel apart, in both axes.
    /// </summary>
    internal const int StridePx = 1;

    /// <summary><c>(K1·L)²</c> = 6.5025, the luminance term's stabiliser.</summary>
    internal const double C1 = K1 * DynamicRange * (K1 * DynamicRange);

    /// <summary><c>(K2·L)²</c> = 58.5225, the contrast-structure term's stabiliser.</summary>
    internal const double C2 = K2 * DynamicRange * (K2 * DynamicRange);

    /// <summary>
    /// The window's one-dimensional Gaussian weights, normalised to sum to 1.
    /// </summary>
    /// <value>Eleven weights, symmetric about the centre.</value>
    /// <remarks>
    /// <para>The 11×11 window is the outer product of this with itself, which is what makes the
    /// filter separable and the whole measurement two passes rather than one hundred and
    /// twenty-one. Separability is a property of a Gaussian, not an approximation of one: the
    /// two-dimensional weight of the offset <c>(i, j)</c> is <c>w[i]·w[j]</c> exactly, and because
    /// each marginal sums to 1 the two-dimensional kernel does too.</para>
    /// <para>Normalised rather than left as raw <c>exp</c> values, because every statistic below is
    /// a weighted <em>mean</em> and a kernel that summed to 3.759 would scale each of them by that
    /// factor.</para>
    /// </remarks>
    internal static IReadOnlyList<double> Window => Weights.ToArray();

    /// <summary>The same weights, for the two loops that read them once per pixel.</summary>
    /// <value>Eleven weights.</value>
    /// <remarks>
    /// A span rather than <see cref="Window"/>'s list, because the inner loops read a weight per
    /// element of a two-million-pixel plane and an <c>IReadOnlyList&lt;double&gt;</c> indexer is an
    /// interface call. Measured: this and hoisting the ring-buffer modulo out of the inner loop took
    /// <c>SsimTests</c> plus <c>RegionAnalysisTests</c> — three fixture pages at 150 dpi, plus their
    /// rasterisation — from 26 s to 4 s. <see cref="Window"/> stays the shape a test or a reader
    /// wants, and hands out a copy so no caller can write into the kernel.
    /// </remarks>
    internal static ReadOnlySpan<double> Weights => WindowWeights;

    /// <summary>The window, once.</summary>
    private static readonly double[] WindowWeights = BuildWindow();

    /// <summary>Builds the normalised one-dimensional window.</summary>
    /// <returns>The weights.</returns>
    private static double[] BuildWindow()
    {
        double[] weights = new double[WindowPx];
        int centre = WindowPx / 2;
        double total = 0.0;

        for (int index = 0; index < WindowPx; index++)
        {
            double offset = index - centre;
            weights[index] = Math.Exp(-(offset * offset) / (2.0 * Sigma * Sigma));
            total += weights[index];
        }

        for (int index = 0; index < WindowPx; index++)
        {
            weights[index] /= total;
        }

        return weights;
    }
}

/// <summary>What one SSIM measurement produced.</summary>
/// <param name="Mean">
/// The mean over every window position, or null when the area admits none — which is not zero and
/// is not one: a region narrower than the window has no structural similarity to report, and a
/// number invented for it would be indistinguishable from a measured one.
/// </param>
/// <param name="Windows">How many window positions the mean is over.</param>
internal readonly record struct SsimMeasurement(double? Mean, long Windows)
{
    /// <summary>An area with no window position wholly inside it.</summary>
    internal static SsimMeasurement None => new(null, 0);
}

/// <summary>
/// FS-13 §3 step 4's structural similarity, over a whole page or over one region of it.
/// </summary>
/// <remarks>
/// <para><strong>Implemented here rather than taken from a package</strong>, per this change's
/// rails and FS-00 §5: an imaging or maths dependency would need an ADR and a licence chain of its
/// own, and what is needed is a hundred lines of weighted sums whose every constant has to be
/// traceable to the FS anyway. The arithmetic is Wang, Bovik, Sheikh &amp; Simoncelli (2004) as
/// FS-13's parameter list names it — the same five constants, the same Gaussian window.</para>
/// <para><strong>Windows lie wholly inside the area, and that is what "all window positions"
/// means.</strong> A window overhanging the edge would be averaging pixels that do not exist
/// against a padding rule FS-13 states for page-size mismatch and not for the metric. Over a
/// 1275 × 1650 px page that gives <c>(1275 − 10) × (1650 − 10) = 2 074 600</c> positions, which is
/// the count <c>spec/fixtures/HARNESS/harness-ssim-degraded/README.md</c> derives its bound from —
/// so the convention is the fixtures', not this file's.</para>
/// <para><strong>Two identical rasters give exactly 1.0, not nearly.</strong> The five weighted
/// sums are accumulated in the same order from the same values, so <c>μx</c> and <c>μy</c> are
/// bit-identical and so are the three second moments; the numerator and the denominator are then
/// the same two products and the ratio is 1.0 exactly. Summing <em>n</em> exact ones and dividing
/// by <em>n</em> is exact as well. <c>spec/fixtures/HARNESS/harness-identical-pair/</c> commits
/// <c>exactly 1.0</c> and means it.</para>
/// <para><strong>No downsampling</strong>, which FS-13 says outright. The usual SSIM
/// implementations shrink the image until its shorter side is about 256 px, and at 150 dpi that
/// would throw away the difference between a hairline and a 2 pt rule before measuring it.</para>
/// </remarks>
internal static class Ssim
{
    /// <summary>
    /// Measures SSIM between two grayscale planes over every window position inside an area.
    /// </summary>
    /// <param name="oracle">The oracle plane, one byte per pixel, row-major from the top-left.</param>
    /// <param name="candidate">The candidate plane, same layout and same extent.</param>
    /// <param name="widthPx">The planes' pixel width.</param>
    /// <param name="heightPx">The planes' pixel height.</param>
    /// <param name="area">
    /// The area window positions must lie wholly inside. Pass the whole plane for FS-13 §3 step 4's
    /// per-page SSIM and a region for its per-region one.
    /// </param>
    /// <param name="ct">Cancellation, observed once per output row.</param>
    /// <returns>The mean and the window count.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An extent is not positive, a plane is not <paramref name="widthPx"/> × <paramref name="heightPx"/>
    /// bytes, or the area is not inside the planes.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static SsimMeasurement Compute(
        ReadOnlySpan<byte> oracle,
        ReadOnlySpan<byte> candidate,
        int widthPx,
        int heightPx,
        PixelRect area,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthPx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightPx);

        long pixels = (long)widthPx * heightPx;
        if (oracle.Length != pixels || candidate.Length != pixels)
        {
            throw new ArgumentOutOfRangeException(
                nameof(candidate),
                "The two grayscale planes must both be " + widthPx + "×" + heightPx + " bytes. "
                    + "FS-13 §3 step 2 pads a page pair to a common extent before it is compared, so "
                    + "a pair that arrives here unequal was not paired.");
        }

        if (area.Left < 0 || area.Top < 0 || area.Right > widthPx || area.Bottom > heightPx)
        {
            throw new ArgumentOutOfRangeException(
                nameof(area),
                area,
                "The area must lie inside the planes; clamp it to the raster before measuring.");
        }

        int columns = area.Width - SsimParameters.WindowPx + 1;
        int rows = area.Height - SsimParameters.WindowPx + 1;
        if (columns <= 0 || rows <= 0)
        {
            return SsimMeasurement.None;
        }

        ReadOnlySpan<double> weights = SsimParameters.Weights;

        // One ring-buffer row per window row, five planes: the two weighted first moments and the
        // three weighted second moments. Rolling rather than materialised, because the maps for a
        // full page are five arrays of two million doubles apiece and the vertical pass only ever
        // reads eleven rows at a time.
        int stride = columns;
        double[] rowOracle = new double[SsimParameters.WindowPx * stride];
        double[] rowCandidate = new double[SsimParameters.WindowPx * stride];
        double[] rowOracleSquared = new double[SsimParameters.WindowPx * stride];
        double[] rowCandidateSquared = new double[SsimParameters.WindowPx * stride];
        double[] rowProduct = new double[SsimParameters.WindowPx * stride];

        // The eleven ring slots one output row reads, in window order. Resolved once per row
        // instead of a modulo per weight per pixel, and allocated once rather than per row: a
        // stackalloc inside the loop would grow the frame by a band.
        Span<int> bases = stackalloc int[SsimParameters.WindowPx];

        double total = 0.0;
        long windows = 0;

        for (int band = 0; band < rows + SsimParameters.WindowPx - 1; band++)
        {
            ct.ThrowIfCancellationRequested();

            int slot = band % SsimParameters.WindowPx;
            int source = (area.Top + band) * widthPx + area.Left;

            for (int column = 0; column < columns; column++)
            {
                double sumOracle = 0.0;
                double sumCandidate = 0.0;
                double sumOracleSquared = 0.0;
                double sumCandidateSquared = 0.0;
                double sumProduct = 0.0;

                int at = source + column;
                for (int k = 0; k < SsimParameters.WindowPx; k++)
                {
                    double weight = weights[k];
                    double x = oracle[at + k];
                    double y = candidate[at + k];

                    sumOracle += weight * x;
                    sumCandidate += weight * y;
                    sumOracleSquared += weight * x * x;
                    sumCandidateSquared += weight * y * y;
                    sumProduct += weight * x * y;
                }

                int write = (slot * stride) + column;
                rowOracle[write] = sumOracle;
                rowCandidate[write] = sumCandidate;
                rowOracleSquared[write] = sumOracleSquared;
                rowCandidateSquared[write] = sumCandidateSquared;
                rowProduct[write] = sumProduct;
            }

            if (band < SsimParameters.WindowPx - 1)
            {
                continue;
            }

            int outputRow = band - (SsimParameters.WindowPx - 1);
            for (int k = 0; k < SsimParameters.WindowPx; k++)
            {
                bases[k] = ((outputRow + k) % SsimParameters.WindowPx) * stride;
            }

            for (int column = 0; column < columns; column++)
            {
                double meanOracle = 0.0;
                double meanCandidate = 0.0;
                double momentOracle = 0.0;
                double momentCandidate = 0.0;
                double momentProduct = 0.0;

                for (int k = 0; k < SsimParameters.WindowPx; k++)
                {
                    double weight = weights[k];
                    int read = bases[k] + column;

                    meanOracle += weight * rowOracle[read];
                    meanCandidate += weight * rowCandidate[read];
                    momentOracle += weight * rowOracleSquared[read];
                    momentCandidate += weight * rowCandidateSquared[read];
                    momentProduct += weight * rowProduct[read];
                }

                double varianceOracle = momentOracle - (meanOracle * meanOracle);
                double varianceCandidate = momentCandidate - (meanCandidate * meanCandidate);
                double covariance = momentProduct - (meanOracle * meanCandidate);

                double numerator =
                    ((2.0 * meanOracle * meanCandidate) + SsimParameters.C1)
                    * ((2.0 * covariance) + SsimParameters.C2);
                double denominator =
                    ((meanOracle * meanOracle) + (meanCandidate * meanCandidate) + SsimParameters.C1)
                    * (varianceOracle + varianceCandidate + SsimParameters.C2);

                total += numerator / denominator;
                windows++;
            }
        }

        return new SsimMeasurement(total / windows, windows);
    }

    /// <summary>
    /// Measures SSIM between two grayscale planes over the whole of them.
    /// </summary>
    /// <param name="oracle">The oracle plane.</param>
    /// <param name="candidate">The candidate plane.</param>
    /// <param name="widthPx">The planes' pixel width.</param>
    /// <param name="heightPx">The planes' pixel height.</param>
    /// <param name="ct">Cancellation, observed once per output row.</param>
    /// <returns>The mean and the window count.</returns>
    internal static SsimMeasurement Compute(
        ReadOnlySpan<byte> oracle,
        ReadOnlySpan<byte> candidate,
        int widthPx,
        int heightPx,
        CancellationToken ct = default) =>
        Compute(oracle, candidate, widthPx, heightPx, new PixelRect(0, 0, widthPx, heightPx), ct);
}
