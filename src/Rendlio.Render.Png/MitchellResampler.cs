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

        // The horizontal pass first, into premultiplied doubles. One intermediate rather than two:
        // the source stays bytes until it is read, and the target is written once at the end, so
        // the only buffer this holds beyond its two ends is targetWidth x sourceHeight x 4 samples
        // — IntermediateSamples, over the grid IntermediatePixels reports to the caller, whose
        // backstop cap decides whether this method is called at all (FS-12 §11).
        double[] intermediate = new double[IntermediateSamples(sourceHeight, targetWidth)];
        var horizontal = Taps.Build(sourceWidth, targetWidth);

        for (int y = 0; y < sourceHeight; y++)
        {
            int sourceRow = y * sourceWidth * BytesPerPixel;
            int targetRow = y * targetWidth * BytesPerPixel;

            for (int x = 0; x < targetWidth; x++)
            {
                double red = 0.0;
                double green = 0.0;
                double blue = 0.0;
                double alpha = 0.0;

                for (int t = 0; t < horizontal.Count; t++)
                {
                    double weight = horizontal.WeightAt(x, t);
                    int sample = sourceRow + (horizontal.SourceAt(x, t, sourceWidth) * BytesPerPixel);

                    // Premultiplied on the way in, on the channels' own 0..255 scale: the alpha
                    // factor is a/255 so an opaque pixel contributes its colour unchanged.
                    double coverage = source[sample + 3] / 255.0;
                    red += weight * source[sample] * coverage;
                    green += weight * source[sample + 1] * coverage;
                    blue += weight * source[sample + 2] * coverage;
                    alpha += weight * source[sample + 3];
                }

                int at = targetRow + (x * BytesPerPixel);
                intermediate[at] = red;
                intermediate[at + 1] = green;
                intermediate[at + 2] = blue;
                intermediate[at + 3] = alpha;
            }
        }

        byte[] target = new byte[(long)targetWidth * targetHeight * BytesPerPixel];
        var vertical = Taps.Build(sourceHeight, targetHeight);

        for (int y = 0; y < targetHeight; y++)
        {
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
                    int sample = ((vertical.SourceAt(y, t, sourceHeight) * targetWidth) + x) * BytesPerPixel;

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

    /// <summary>
    /// The grid <see cref="Resample"/> holds between its two passes, in pixels — the unit FS-12
    /// §11.2's budget is stated in, and so the number the caller's backstop compares (FS-12 §11).
    /// </summary>
    /// <param name="sourceHeight">The decoded height in pixels.</param>
    /// <param name="targetWidth">The device rect's width in whole pixels.</param>
    /// <returns>The intermediate's pixel count, in <see langword="long"/> so it cannot wrap.</returns>
    /// <remarks>
    /// <para>
    /// <b>Pixels, and not the element count <see cref="IntermediateSamples"/> reports</b>, because
    /// the budget it is held against is a pixel budget: FS-12 §11.2 refuses an image whose
    /// <c>width × height</c> exceeds <c>RENDLIO_MAX_IMAGE_PIXELS</c>, and the caller measures the
    /// decoded image and the destination grid against that same number. Counting the four samples
    /// a pixel of this grid costs would make one of those three guards four times tighter than the
    /// other two, and refuse a wide destination from a tall source that neither of the others
    /// refuses — a picture withheld from a document inside the operator's own limit.
    /// </para>
    /// <para>
    /// Exposed because the number is the caller's to refuse, not this method's: a resample too
    /// large to attempt is FS-07 §6's fallback — the image is not drawn and the occurrence is
    /// recorded — where a throw from here would be FS-00 §10's "never throws for content" broken on
    /// a document the rest of the engine renders.
    /// </para>
    /// </remarks>
    internal static long IntermediatePixels(int sourceHeight, int targetWidth) =>
        (long)targetWidth * sourceHeight;

    /// <summary>
    /// How many <see cref="double"/> samples <see cref="Resample"/> allocates between its two
    /// passes — <see cref="IntermediatePixels"/>' grid at four samples a pixel.
    /// </summary>
    /// <param name="sourceHeight">The decoded height in pixels.</param>
    /// <param name="targetWidth">The device rect's width in whole pixels.</param>
    /// <returns>The intermediate's element count, in <see langword="long"/> so it cannot wrap.</returns>
    /// <remarks>
    /// The allocation's own size, and what the allocation above is made from. It is
    /// <see cref="IntermediatePixels"/> that the backstop cap compares, for the reason that method
    /// gives — these two are one buffer counted in the two units, and only one of them is the
    /// budget's.
    /// </remarks>
    internal static long IntermediateSamples(int sourceHeight, int targetWidth) =>
        IntermediatePixels(sourceHeight, targetWidth) * BytesPerPixel;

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
            int count = (int)Math.Ceiling(2.0 * radius) + 2;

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
