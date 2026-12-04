using System.Globalization;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's image row: a separable Mitchell–Netravali (<c>B = C = 1/3</c>) resample from a
/// decoded raster's own pixel grid onto the whole device pixels it is drawn into.
/// </summary>
/// <remarks>
/// <para>
/// <b>First-party, and the reason is a toolchain fact rather than a preference.</b> §11's row names
/// <c>SKSamplingOptions(SKCubicResampler.Mitchell)</c> — the same kernel this file implements — and
/// Skia's raster pipeline dispatches its float sampling stages by CPU feature, which FS-00 §3 R4
/// does not admit for output bytes and FS-07 §8's cross-platform byte identity would catch as a
/// failure with no local repro. That is the argument <c>Rendlio.Ir.PngDecoder</c> already made
/// against Skia's PNG decoder and §11's <c>TextRun</c> row made against the platform scalers
/// (OPEN-14); this is its third application, and it changes the filter's <em>implementation</em>
/// and not the filter. What reaches Skia afterwards is a 1:1 blit at integer device coordinates
/// under <see cref="SkiaSharp.SKFilterMode.Nearest"/>, where no sample is interpolated at all.
/// </para>
/// <para>
/// <b>The kernel, from Mitchell and Netravali's own paper (SIGGRAPH 1988), at <c>B = C = 1/3</c>.</b>
/// For <c>|x| &lt; 1</c> it is <c>(7|x|³ − 12|x|² + 16/3) / 6</c>, for <c>1 ≤ |x| &lt; 2</c> it is
/// <c>(−7/3·|x|³ + 12|x|² − 20|x| + 32/3) / 6</c>, and zero beyond. The coefficients are written as
/// the paper's <c>B</c>/<c>C</c> expressions rather than as the eight numbers they evaluate to, so
/// the two constants are the only place either parameter appears.
/// </para>
/// <para>
/// <b>It is an approximating filter, so a 1:1 draw is a copy by construction and not by
/// arithmetic.</b> At unit scale the taps are <c>[1/18, 8/9, 1/18]</c> — <c>B ≠ 0</c> is what makes
/// the family approximating — so filtering an image onto a device rect of its own pixel dimensions
/// would soften it. Skia's own implementation of the call §11 names short-circuits an
/// identity-scale integer-translate draw to a copy, so <see cref="Resample"/> does too: the
/// equal-size case returns the source samples unchanged. Anything else is filtered, minification
/// included — the same kernel over a wider support, with no mip chain (§11).
/// </para>
/// <para>
/// <b>Premultiplied, because a filter over straight alpha bleeds the colour of transparent
/// pixels.</b> A fully transparent pixel still carries some RGB triple, and a weighted average of
/// straight samples mixes it into its neighbours — the classic halo around a cut-out. The samples
/// are therefore premultiplied on the way in, filtered, and un-premultiplied on the way out; the
/// arithmetic is <see cref="double"/> throughout and the accumulation order is ascending tap index,
/// fixed, so the result is a function of the input bytes alone on every host. IEEE-754 forbids the
/// JIT from reassociating those additions, which is what makes "fixed order" a property of the
/// compiled code rather than a hope about it.
/// </para>
/// <para>
/// <b>Edges are clamped, not zero-padded.</b> A destination pixel near a border has taps outside
/// the source, and the two answers differ visibly: zero-padding fades an image's own edge towards
/// transparent black, while clamping repeats the edge sample. Clamping is also what Skia's
/// <c>drawImageRect</c> does for the call §11 names, so the two agree on the one part of the
/// picture where a filter has to invent something.
/// </para>
/// <para>
/// <b>The passes share a band, not a grid — which is what makes the arithmetic affordable as well
/// as exact.</b> A separable filter's second pass reads only the source rows the destination row's
/// own window covers, and those windows advance monotonically, so the two passes need a ring of
/// <see cref="BandRows"/> filtered rows between them rather than one filtered row per source row.
/// The difference is not a micro-optimisation: a pixel of that buffer is four
/// <see cref="double"/>s, <b>thirty-two bytes</b>, eight times what a pixel of either grid the
/// image-pixel budget bounds costs — so holding the whole grid made the largest allocation on this
/// path a cross-product of two pictures' dimensions that neither of those two budgets bounds at
/// all. Banded, it is proportionate to the kernel's own support instead. What remains a function
/// of the shape rather than of the support — this band and the two tap tables — is one number,
/// <see cref="WorkingSetBytes"/>, which the caller holds against one ceiling before calling in
/// (FS-12 §11's backstop). The band changes no sample: every destination pixel accumulates the
/// same taps, from the same filtered rows, in the same ascending order.
/// </para>
/// </remarks>
internal static class MitchellResampler
{
    /// <summary>Mitchell and Netravali's <c>B</c>, at the value §11's row names.</summary>
    internal const double B = 1.0 / 3.0;

    /// <summary>Mitchell and Netravali's <c>C</c>, at the value §11's row names.</summary>
    internal const double C = 1.0 / 3.0;

    /// <summary>The kernel's support radius in source samples at unit scale: it is a cubic over ±2.</summary>
    internal const double Support = 2.0;

    /// <summary>Bytes per pixel on both sides — RGBA, one byte per channel (FS-07 §10.2).</summary>
    internal const int BytesPerPixel = 4;

    /// <summary>
    /// Bytes in one accumulated sample: the filter's arithmetic is binary64 (see the remarks), so a
    /// pixel of the band between the passes costs <see cref="BytesPerPixel"/> of these.
    /// </summary>
    internal const int SampleBytes = sizeof(double);

    /// <summary>Bytes in one tap window's origin — a tap table holds one per destination index.</summary>
    private const int IndexBytes = sizeof(int);

    /// <summary>
    /// Filters one decoded raster onto a target pixel grid.
    /// </summary>
    /// <param name="source">
    /// The decoded samples: RGBA, <b>un-premultiplied</b>, row-major from the top-left, exactly
    /// <paramref name="sourceWidth"/> × <paramref name="sourceHeight"/> × 4 bytes.
    /// </param>
    /// <param name="sourceWidth">The decoded width in pixels; positive.</param>
    /// <param name="sourceHeight">The decoded height in pixels; positive.</param>
    /// <param name="targetWidth">The device rect's width in whole pixels; positive.</param>
    /// <param name="targetHeight">The device rect's height in whole pixels; positive.</param>
    /// <returns>
    /// The filtered samples in the same layout and the same alpha convention, exactly
    /// <paramref name="targetWidth"/> × <paramref name="targetHeight"/> × 4 bytes. The equal-size
    /// case is a copy of <paramref name="source"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A side is not positive, or <paramref name="source"/> is not exactly as long as its two sides
    /// describe. Every one of those is a wiring fault rather than a document — the caller derives
    /// the source sides from the decode and the target sides from the page — so it is raised here
    /// instead of being answered with a smaller picture.
    /// </exception>
    /// <remarks>
    /// <b>The caller has already refused the shapes this cannot afford.</b> The two grids are the
    /// image-pixel budget's, and what this method holds besides them is
    /// <see cref="WorkingSetBytes"/> against <see cref="BudgetBytes"/> — checked before the call,
    /// because a resample too large to attempt is FS-07 §6's recorded fallback and not an exception
    /// out of a page the rest of the engine renders (FS-00 §10). Past those, every allocation below
    /// is bounded; without them, the buffers are as large as the four numbers say.
    /// </remarks>
    internal static byte[] Resample(
        ReadOnlySpan<byte> source,
        int sourceWidth,
        int sourceHeight,
        int targetWidth,
        int targetHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetHeight);

        long expected = (long)sourceWidth * sourceHeight * BytesPerPixel;
        if (source.Length != expected)
        {
            throw new ArgumentOutOfRangeException(
                nameof(source),
                source.Length,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "A {0}x{1} px RGBA raster is {2:N0} bytes and this one is {3:N0}.",
                    sourceWidth,
                    sourceHeight,
                    expected,
                    source.Length));
        }

        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            // §11's row through Skia is a copy here (see the type's remarks), so this is the filter
            // the FS names and not a shortcut around it: the kernel is approximating, and applying
            // it at unit scale would soften an image drawn at its own pixel size.
            return source.ToArray();
        }

        // The two tables, then the band the passes share and the answer itself. One intermediate
        // rather than two: the source stays bytes until it is read and the target is written once
        // at the end, so the only buffers this holds beyond its two ends are the band and the two
        // tables — WorkingSetBytes, whose backstop ceiling decides whether this method is called
        // at all (FS-12 §11).
        var horizontal = Taps.Build(sourceWidth, targetWidth);
        var vertical = Taps.Build(sourceHeight, targetHeight);
        int band = BandRows(sourceHeight, targetHeight);
        double[] intermediate = new double[(long)band * targetWidth * BytesPerPixel];
        byte[] target = new byte[(long)targetWidth * targetHeight * BytesPerPixel];

        // How many source rows the horizontal pass has filtered, ascending and without gaps. Row r
        // lives in slot r % band, so filtering it evicts row r - band — which is below the first
        // row any window still open reaches, because a window spans at most `band` distinct rows
        // (BandRows) and the windows only move right (Taps.First is non-decreasing: it is a
        // ceiling of a strictly increasing function of the destination index).
        int filtered = 0;

        for (int y = 0; y < targetHeight; y++)
        {
            // Filtering up to this row's last tap is the whole of what it needs: every other tap
            // reads at or below it, and nothing below has been evicted.
            int last = Math.Clamp(vertical.First(y) + vertical.Count - 1, 0, sourceHeight - 1);
            while (filtered <= last)
            {
                FilterRow(
                    source,
                    sourceWidth,
                    filtered,
                    horizontal,
                    intermediate,
                    filtered % band,
                    targetWidth);
                filtered++;
            }

            int targetRow = y * targetWidth * BytesPerPixel;

            for (int x = 0; x < targetWidth; x++)
            {
                double red = 0.0;
                double green = 0.0;
                double blue = 0.0;
                double alpha = 0.0;

                for (int t = 0; t < vertical.Count; t++)
                {
                    double weight = vertical.WeightAt(y, t);
                    int slot = vertical.SourceAt(y, t, sourceHeight) % band;
                    int sample = ((slot * targetWidth) + x) * BytesPerPixel;

                    red += weight * intermediate[sample];
                    green += weight * intermediate[sample + 1];
                    blue += weight * intermediate[sample + 2];
                    alpha += weight * intermediate[sample + 3];
                }

                int at = targetRow + (x * BytesPerPixel);
                byte opacity = Quantise(alpha);
                target[at + 3] = opacity;

                if (opacity == 0)
                {
                    // Un-premultiplying by zero has no answer, and the pixel is invisible whatever
                    // the three channels say. Transparent black is the one value that cannot depend
                    // on how a divide-by-zero happened to round, so it is written rather than
                    // derived — and it is what the source's own fully transparent pixels carry
                    // after a premultiplied filter.
                    continue;
                }

                // Un-premultiplied against the *quantised* alpha rather than the accumulated one,
                // so the three channels and the byte a consumer reads beside them describe one
                // pixel. Dividing by `alpha` instead would leave a colour that is only correct
                // against an alpha the file does not carry.
                double coverage = opacity / 255.0;
                target[at] = Quantise(red / coverage);
                target[at + 1] = Quantise(green / coverage);
                target[at + 2] = Quantise(blue / coverage);
            }
        }

        return target;
    }

    /// <summary>One source row through the horizontal pass, into its slot of the band.</summary>
    /// <param name="source">The decoded samples, as <see cref="Resample"/> documents them.</param>
    /// <param name="sourceWidth">The decoded width in pixels.</param>
    /// <param name="sourceRow">The row to filter, <c>0</c>-based from the top.</param>
    /// <param name="horizontal">The horizontal axis' tap table.</param>
    /// <param name="band">The ring the two passes share.</param>
    /// <param name="slot">The ring slot this row occupies — <c>sourceRow % BandRows(…)</c>.</param>
    /// <param name="targetWidth">The device rect's width in whole pixels.</param>
    private static void FilterRow(
        ReadOnlySpan<byte> source,
        int sourceWidth,
        int sourceRow,
        Taps horizontal,
        double[] band,
        int slot,
        int targetWidth)
    {
        int read = sourceRow * sourceWidth * BytesPerPixel;
        int write = slot * targetWidth * BytesPerPixel;

        for (int x = 0; x < targetWidth; x++)
        {
            double red = 0.0;
            double green = 0.0;
            double blue = 0.0;
            double alpha = 0.0;

            for (int t = 0; t < horizontal.Count; t++)
            {
                double weight = horizontal.WeightAt(x, t);
                int sample = read + (horizontal.SourceAt(x, t, sourceWidth) * BytesPerPixel);

                // Premultiplied on the way in, on the channels' own 0..255 scale: the alpha
                // factor is a/255 so an opaque pixel contributes its colour unchanged.
                double coverage = source[sample + 3] / 255.0;
                red += weight * source[sample] * coverage;
                green += weight * source[sample + 1] * coverage;
                blue += weight * source[sample + 2] * coverage;
                alpha += weight * source[sample + 3];
            }

            int at = write + (x * BytesPerPixel);
            band[at] = red;
            band[at + 1] = green;
            band[at + 2] = blue;
            band[at + 3] = alpha;
        }
    }

    /// <summary>
    /// How many filtered source rows <see cref="Resample"/>'s two passes hold at once: the span of
    /// one vertical window, which is the kernel's support in source rows and never more of the
    /// picture than it has.
    /// </summary>
    /// <param name="sourceHeight">The decoded height in pixels; positive.</param>
    /// <param name="targetHeight">The device rect's height in whole pixels; positive.</param>
    /// <returns>The ring's row count.</returns>
    /// <remarks>
    /// A window is <see cref="Taps.Count"/> taps wide before clamping and the picture is
    /// <paramref name="sourceHeight"/> rows tall, so the distinct rows one destination row reads
    /// are the smaller of the two — and clamping only folds taps onto rows already inside that
    /// span. This is what the ring is sized from and what makes <c>row % band</c> address it: two
    /// rows in one window differ by less than the span, so no slot holds two of them.
    /// </remarks>
    internal static int BandRows(int sourceHeight, int targetHeight) =>
        (int)Math.Min(Taps.TapCount(sourceHeight, targetHeight), (long)sourceHeight);

    /// <summary>
    /// Every byte <see cref="Resample"/> allocates that is not one of the two grids the image-pixel
    /// budget already bounds — the band between its passes and the two tap tables — for the ceiling
    /// the caller holds it against before calling in (FS-12 §11, FS-07 §11).
    /// </summary>
    /// <param name="sourceWidth">The decoded width in pixels; positive.</param>
    /// <param name="sourceHeight">The decoded height in pixels; positive.</param>
    /// <param name="targetWidth">The device rect's width in whole pixels; positive.</param>
    /// <param name="targetHeight">The device rect's height in whole pixels; positive.</param>
    /// <returns>
    /// The byte count, saturating at <see cref="long.MaxValue"/> rather than wrapping — a shape
    /// whose working set does not fit in a <see langword="long"/> must read as over every ceiling,
    /// not as a small number.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Bytes, because these are the buffers whose pixel is not four bytes.</b> The decoded image
    /// and the destination rectangle are held against <c>RENDLIO_MAX_IMAGE_PIXELS</c> in the pixels
    /// FS-12 §11.2 states it in, and for those two the unit also describes the cost. Neither is
    /// true here: a band pixel is four <see cref="double"/>s and a tap table is
    /// <see cref="Taps.Count"/> of them per destination index, where that count grows with the
    /// <em>ratio</em> of the two extents. So these are counted in bytes and held against what the
    /// budget buys — <see cref="BudgetBytes"/>, the same number of pixels at
    /// <see cref="BytesPerPixel"/> — which is one ceiling in one unit over everything this method's
    /// caller does not already bound.
    /// </para>
    /// <para>
    /// <b>The identity case is zero</b> because <see cref="Resample"/> copies rather than filters:
    /// no table is built and no band is held, so there is nothing for a ceiling to refuse.
    /// </para>
    /// <para>
    /// Exposed because the number is the caller's to refuse, not this method's: a resample too
    /// large to attempt is FS-07 §6's fallback — the image is not drawn and the occurrence is
    /// recorded — where a throw from here would be FS-00 §10's "never throws for content" broken on
    /// a document the rest of the engine renders.
    /// </para>
    /// </remarks>
    internal static long WorkingSetBytes(
        int sourceWidth,
        int sourceHeight,
        int targetWidth,
        int targetHeight)
    {
        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            return 0L;
        }

        long band = MulSat(
            MulSat(BandRows(sourceHeight, targetHeight), targetWidth),
            BytesPerPixel * SampleBytes);

        long across = TableBytes(sourceWidth, targetWidth);
        long down = TableBytes(sourceHeight, targetHeight);

        return AddSat(band, AddSat(across, down));
    }

    /// <summary>
    /// The image-pixel budget as the byte ceiling <see cref="WorkingSetBytes"/> is held against:
    /// what that many pixels occupy as an image.
    /// </summary>
    /// <param name="maxImagePixels">FS-12 §11.2's <c>RENDLIO_MAX_IMAGE_PIXELS</c>.</param>
    /// <returns>The ceiling in bytes, saturating, and never negative.</returns>
    /// <remarks>
    /// <b>The conversion is <see cref="BytesPerPixel"/> and it is written once, here.</b> It is not
    /// a second budget: it is the operator's own number in the unit the buffers on this path have,
    /// so an operator who raises the pixel budget for a larger picture raises what resampling that
    /// picture is allowed to hold by exactly as much.
    /// </remarks>
    internal static long BudgetBytes(long maxImagePixels) =>
        MulSat(Math.Max(0L, maxImagePixels), BytesPerPixel);

    /// <summary>One axis' tap table, in bytes: one window origin and <c>Count</c> weights per index.</summary>
    /// <param name="sourceSize">The source extent along the axis, in pixels.</param>
    /// <param name="targetSize">The destination extent along the axis, in pixels.</param>
    /// <returns>The byte count, saturating.</returns>
    private static long TableBytes(int sourceSize, int targetSize) =>
        AddSat(
            MulSat(targetSize, IndexBytes),
            MulSat(MulSat(targetSize, Taps.TapCount(sourceSize, targetSize)), SampleBytes));

    /// <summary>A product of two non-negative counts that saturates instead of wrapping.</summary>
    /// <param name="left">The left operand; not negative.</param>
    /// <param name="right">The right operand; not negative.</param>
    /// <returns>The product, or <see cref="long.MaxValue"/>.</returns>
    private static long MulSat(long left, long right) =>
        right == 0L || left <= long.MaxValue / right ? left * right : long.MaxValue;

    /// <summary>A sum of two non-negative counts that saturates instead of wrapping.</summary>
    /// <param name="left">The left operand; not negative.</param>
    /// <param name="right">The right operand; not negative.</param>
    /// <returns>The sum, or <see cref="long.MaxValue"/>.</returns>
    private static long AddSat(long left, long right) =>
        left <= long.MaxValue - right ? left + right : long.MaxValue;

    /// <summary>The kernel at one offset, in source samples.</summary>
    /// <param name="x">The distance from the filter's centre.</param>
    /// <returns>The weight, which may be negative — the two outer lobes are what make it sharpen.</returns>
    internal static double Kernel(double x)
    {
        double t = Math.Abs(x);

        if (t < 1.0)
        {
            return (((12.0 - (9.0 * B) - (6.0 * C)) * t * t * t)
                + ((-18.0 + (12.0 * B) + (6.0 * C)) * t * t)
                + (6.0 - (2.0 * B))) / 6.0;
        }

        if (t < 2.0)
        {
            return ((((-B) - (6.0 * C)) * t * t * t)
                + (((6.0 * B) + (30.0 * C)) * t * t)
                + (((-12.0 * B) - (48.0 * C)) * t)
                + ((8.0 * B) + (24.0 * C))) / 6.0;
        }

        return 0.0;
    }

    /// <summary>One sample value from a filter accumulation, as the byte a consumer reads.</summary>
    /// <param name="value">The accumulated sample, on the 0..255 scale.</param>
    /// <returns>The byte.</returns>
    /// <remarks>
    /// <b>Round half to even, then clamp — in that order.</b> The kernel's outer lobes are negative,
    /// so a filtered sample can land below 0 or above 255 beside a hard edge (the overshoot that
    /// makes a cubic look sharp), and both ends have to be brought back into range. Half-to-even is
    /// <see cref="MidpointRounding.ToEven"/> and is the rule FS-08 §6.1 already uses for the
    /// canonical form of a number, taken here rather than a second one invented for pixels;
    /// half-away-from-zero would bias every exact .5 upwards.
    /// </remarks>
    private static byte Quantise(double value) =>
        (byte)Math.Clamp(Math.Round(value, MidpointRounding.ToEven), 0.0, 255.0);

    /// <summary>
    /// One axis' filter table: for each destination index, the first source sample of its window
    /// and one normalised weight per tap.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rectangular, with the same tap count for every destination index: the windows differ in
    /// length by one at some scales, and padding to the maximum costs a tap whose weight the kernel
    /// already makes exactly zero. Uniform strides are what let the two passes above read the table
    /// without a per-index bound of their own.
    /// </para>
    /// <para>
    /// The weights are normalised when the table is built rather than at each pixel. The two are the
    /// same arithmetic — one division per tap instead of one per accumulation — and normalising here
    /// is also what makes the clamped edge windows sum to one, since a repeated edge sample keeps
    /// its own weight.
    /// </para>
    /// </remarks>
    private readonly struct Taps
    {
        private readonly int[] _first;
        private readonly double[] _weights;

        private Taps(int[] first, double[] weights, int count)
        {
            _first = first;
            _weights = weights;
            Count = count;
        }

        /// <summary>Taps per destination index.</summary>
        internal int Count { get; }

        /// <summary>Builds the table for one axis.</summary>
        /// <param name="sourceSize">The source extent along the axis, in pixels.</param>
        /// <param name="targetSize">The destination extent along the axis, in pixels.</param>
        /// <returns>The table.</returns>
        internal static Taps Build(int sourceSize, int targetSize)
        {
            // The filter is stretched to the *source* spacing when minifying and left at unit
            // spacing when magnifying: a destination pixel of a downscale averages the source
            // pixels that fall inside it, and one of an upscale interpolates the four around it.
            // `max(1, ...)` is the whole of that rule, and without it a minification would sample
            // four source pixels out of however many it covers — aliasing, not filtering (§11 has
            // no mip chain, so this is where scale is answered).
            double step = sourceSize / (double)targetSize;
            double spacing = Math.Max(1.0, step);
            double radius = Support * spacing;

            // The same arithmetic TapCount reports to WorkingSetBytes, taken from it rather than
            // repeated, so the table the caller's ceiling was computed over and the table built
            // here cannot be two different sizes. Checked rather than narrowed silently: a count
            // an int cannot hold is a table of at least 8 x targetSize x count bytes, orders above
            // any ceiling that admitted it, so this can only fire for a caller that skipped the
            // guard — and failing loudly is what that is (the guard is documented on Resample).
            int count = checked((int)TapCount(sourceSize, targetSize));

            int[] first = new int[targetSize];
            double[] weights = new double[(long)targetSize * count];

            for (int i = 0; i < targetSize; i++)
            {
                // The destination pixel's centre, mapped into source space: index i covers
                // [i, i+1) so its centre is i + 0.5, and source sample s covers [s, s+1).
                double centre = (i + 0.5) * step;
                int start = (int)Math.Ceiling(centre - radius - 0.5);
                first[i] = start;

                double total = 0.0;
                int at = i * count;
                for (int t = 0; t < count; t++)
                {
                    double weight = Kernel((start + t + 0.5 - centre) / spacing);
                    weights[at + t] = weight;
                    total += weight;
                }

                // Mitchell's taps sum to one at unit spacing and only to about one when the filter
                // is stretched, and a clamped window keeps every weight it had — so dividing by the
                // sum is what keeps a flat region of the source a flat region of the target at every
                // scale and at every edge. `total` cannot be zero: the centre tap of every window is
                // inside the support, where the kernel is positive.
                for (int t = 0; t < count; t++)
                {
                    weights[at + t] /= total;
                }
            }

            return new Taps(first, weights, count);
        }

        /// <summary>
        /// How many taps one destination index gets, without building the table — the number
        /// <see cref="WorkingSetBytes"/> sizes a table from and <see cref="BandRows"/> sizes the
        /// band from.
        /// </summary>
        /// <param name="sourceSize">The source extent along the axis, in pixels; positive.</param>
        /// <param name="targetSize">The destination extent along the axis, in pixels; positive.</param>
        /// <returns>
        /// The tap count, in <see langword="long"/> because it grows with the ratio of the two
        /// extents: a minification by more than half a billion overflows an <see langword="int"/>,
        /// and a count that wrapped would size a table the guard never saw.
        /// </returns>
        internal static long TapCount(int sourceSize, int targetSize)
        {
            double step = sourceSize / (double)targetSize;
            double spacing = Math.Max(1.0, step);
            double radius = Support * spacing;
            return (long)Math.Ceiling(2.0 * radius) + 2L;
        }

        /// <summary>The first source sample of one destination index's window, before clamping.</summary>
        /// <param name="index">The destination index along the axis.</param>
        /// <returns>
        /// The index of the window's first tap, which may be negative — it is
        /// <see cref="SourceAt"/> that clamps. Non-decreasing in <paramref name="index"/>, which is
        /// what lets <see cref="Resample"/> hold a band rather than a grid.
        /// </returns>
        internal int First(int index) => _first[index];

        /// <summary>The normalised weight of one tap.</summary>
        /// <param name="index">The destination index along the axis.</param>
        /// <param name="tap">The tap, 0-based, ascending — the accumulation order.</param>
        /// <returns>The weight.</returns>
        internal double WeightAt(int index, int tap) => _weights[(index * Count) + tap];

        /// <summary>The source sample one tap reads, clamped to the raster.</summary>
        /// <param name="index">The destination index along the axis.</param>
        /// <param name="tap">The tap, 0-based.</param>
        /// <param name="sourceSize">The source extent along the axis, in pixels.</param>
        /// <returns>A sample index inside <c>[0, sourceSize)</c>.</returns>
        internal int SourceAt(int index, int tap, int sourceSize) =>
            Math.Clamp(_first[index] + tap, 0, sourceSize - 1);
    }
}
