namespace Rendlio.Render.Png.Tests;

/// <summary>
/// <see cref="MitchellResampler"/>: the kernel's own numbers, and the five properties FS-07 §11's
/// image row rests on — unit scale is a copy, a flat field stays flat at every scale, a transparent
/// pixel's colour does not bleed, an edge's overshoot is clamped rather than wrapped, and two calls
/// produce one answer.
/// </summary>
/// <remarks>
/// <para>
/// Measured here rather than through a page, because a resample defect at the pixel level is
/// indistinguishable from a geometry defect once it is inside a rasterised page: a picture one
/// pixel to the left and a picture filtered with the wrong phase both read as "the image moved".
/// The row's own pixels are <c>Fs07ImageRowTests</c>', and the committed page is
/// <c>Fs07ImageResampleFixtureTests</c>'.
/// </para>
/// <para>
/// The kernel's values are written as fractions of the numbers Mitchell and Netravali's paper
/// gives — <c>8/9</c> and <c>1/18</c> at <c>B = C = 1/3</c> — rather than as decimals copied out of
/// a run of the code, so a coefficient edited in the implementation cannot be blessed by editing
/// this file to match.
/// </para>
/// </remarks>
public sealed class MitchellResamplerTests
{
    /// <summary>How close two <see cref="double"/> values have to be to count as the same number.</summary>
    /// <remarks>
    /// The kernel is four multiplies and three adds over exact fractions, so the error is a few
    /// ulps and not a tolerance the assertions need room in. 1e-12 is that, stated.
    /// </remarks>
    private const double Epsilon = 1e-12;

    [Fact]
    public void The_kernel_is_Mitchell_and_Netravalis_cubic_at_B_and_C_of_one_third()
    {
        // B = C = 1/3 is what SKCubicResampler.Mitchell is, and it is what §11's row names. The
        // three values below are the whole of the unit-scale filter: a coefficient transposed in
        // either branch of the piecewise definition moves at least one of them.
        Assert.Equal(1.0 / 3.0, MitchellResampler.B, Epsilon);
        Assert.Equal(1.0 / 3.0, MitchellResampler.C, Epsilon);

        Assert.Equal(8.0 / 9.0, MitchellResampler.Kernel(0.0), Epsilon);
        Assert.Equal(1.0 / 18.0, MitchellResampler.Kernel(1.0), Epsilon);
        Assert.Equal(1.0 / 18.0, MitchellResampler.Kernel(-1.0), Epsilon);

        // Support is ±2, closed at neither end by a value: the cubic's second branch reaches zero
        // at 2 and the function is zero beyond it.
        Assert.Equal(0.0, MitchellResampler.Kernel(2.0), Epsilon);
        Assert.Equal(0.0, MitchellResampler.Kernel(-2.0), Epsilon);
        Assert.Equal(0.0, MitchellResampler.Kernel(2.5), Epsilon);
        Assert.Equal(MitchellResampler.Support, 2.0);

        // Symmetric, which is what makes an image's own left and right edges filter alike.
        foreach (double x in new[] { 0.25, 0.5, 0.75, 1.25, 1.5, 1.75 })
        {
            Assert.Equal(MitchellResampler.Kernel(x), MitchellResampler.Kernel(-x), Epsilon);
        }
    }

    [Fact]
    public void The_kernel_is_a_partition_of_unity_at_every_phase()
    {
        // The property that makes normalisation a correction for stretched and clamped windows
        // rather than the thing holding the filter together: at unit spacing the taps around any
        // phase already sum to 1. A wrong coefficient that kept the three values above would still
        // break this at a fractional phase.
        foreach (double phase in new[] { 0.0, 0.1, 0.25, 0.5, 0.75, 0.9 })
        {
            double total = 0.0;
            for (int offset = -3; offset <= 3; offset++)
            {
                total += MitchellResampler.Kernel(offset - phase);
            }

            Assert.Equal(1.0, total, Epsilon);
        }
    }

    [Fact]
    public void A_resample_onto_the_sources_own_size_is_the_source()
    {
        // §11's row through Skia short-circuits an identity-scale integer-translate draw to a copy,
        // and the kernel is approximating — its unit-scale taps are [1/18, 8/9, 1/18] — so a
        // resampler that filtered anyway would soften an image drawn at its own pixel size. The
        // assertion is byte equality, which no amount of filtering produces.
        byte[] source = Ramp(4, 3);

        byte[] resampled = MitchellResampler.Resample(source, 4, 3, 4, 3);

        Assert.Equal(source, resampled);
    }

    [Fact]
    public void A_flat_field_stays_flat_at_every_scale()
    {
        // What normalisation buys, measured at the three cases that exercise it differently: an
        // upscale (the filter at unit spacing), a downscale (stretched to the source spacing) and
        // a non-integer ratio. Every window is clamped at the borders, so an un-normalised filter
        // would darken or fade the edge rows and columns while leaving the middle right.
        byte[] source = Uniform(6, 6, 0x40, 0x80, 0xC0, 0xFF);

        foreach ((int Width, int Height) target in new[] { (24, 24), (3, 3), (17, 5) })
        {
            byte[] resampled = MitchellResampler.Resample(source, 6, 6, target.Width, target.Height);

            Assert.Equal(target.Width * target.Height * 4, resampled.Length);
            for (int at = 0; at < resampled.Length; at += 4)
            {
                Assert.Equal(0x40, resampled[at]);
                Assert.Equal(0x80, resampled[at + 1]);
                Assert.Equal(0xC0, resampled[at + 2]);
                Assert.Equal(0xFF, resampled[at + 3]);
            }
        }
    }

    [Fact]
    public void A_single_pixel_source_upscales_to_that_pixel_everywhere()
    {
        // Clamp-to-edge at its extreme: every window of every destination pixel is the one source
        // sample, repeated. Zero-padding instead would fade the whole image towards transparent
        // black and would still produce a picture.
        byte[] resampled = MitchellResampler.Resample(
            [0x12, 0x34, 0x56, 0xFF],
            1,
            1,
            9,
            7);

        Assert.Equal(9 * 7 * 4, resampled.Length);
        for (int at = 0; at < resampled.Length; at += 4)
        {
            Assert.Equal(0x12, resampled[at]);
            Assert.Equal(0x34, resampled[at + 1]);
            Assert.Equal(0x56, resampled[at + 2]);
            Assert.Equal(0xFF, resampled[at + 3]);
        }
    }

    [Fact]
    public void A_transparent_pixels_colour_does_not_bleed_into_its_neighbours()
    {
        // The premultiply, and the one defect it exists to prevent. The right-hand source pixel is
        // fully transparent and carries pure blue; filtering straight samples would average that
        // blue into the opaque red beside it, which is the halo every cut-out image gets from a
        // naive resampler. Premultiplied, a transparent pixel contributes nothing but its alpha.
        byte[] source =
        [
            0xFF, 0x00, 0x00, 0xFF,
            0x00, 0x00, 0xFF, 0x00,
        ];

        byte[] resampled = MitchellResampler.Resample(source, 2, 1, 16, 1);

        // The left edge is entirely inside the opaque pixel's own clamped window, so it is that
        // pixel exactly — blue there would be the bleed.
        Assert.Equal(0xFF, resampled[0]);
        Assert.Equal(0x00, resampled[1]);
        Assert.Equal(0x00, resampled[2]);
        Assert.Equal(0xFF, resampled[3]);

        // And nowhere on the row does blue appear at all: the only source of it is a pixel with no
        // coverage. Green likewise, which catches a channel that slid one place.
        for (int at = 0; at < resampled.Length; at += 4)
        {
            Assert.Equal(0x00, resampled[at + 1]);
            Assert.Equal(0x00, resampled[at + 2]);
        }
    }

    [Fact]
    public void An_edges_overshoot_is_clamped_rather_than_wrapped()
    {
        // The kernel's outer lobes are negative — that is what makes a cubic look sharp — so a
        // hard edge filtered with it undershoots below 0 on the dark side and overshoots above 255
        // on the light side. Both have to be brought back into range by a clamp; a cast that
        // wrapped instead would put a bright pixel inside the dark half and a dark one inside the
        // light half, which is the failure this measures rather than the values themselves.
        byte[] source =
        [
            0x00, 0x00, 0x00, 0xFF,
            0x00, 0x00, 0x00, 0xFF,
            0xFF, 0xFF, 0xFF, 0xFF,
            0xFF, 0xFF, 0xFF, 0xFF,
        ];

        byte[] resampled = MitchellResampler.Resample(source, 4, 1, 32, 1);

        for (int x = 0; x < 6; x++)
        {
            Assert.Equal(0x00, resampled[x * 4]);
        }

        for (int x = 26; x < 32; x++)
        {
            Assert.Equal(0xFF, resampled[x * 4]);
        }

        // Monotone across the edge, which a wrap in the middle would also break while leaving both
        // ends right.
        for (int x = 1; x < 32; x++)
        {
            Assert.True(
                resampled[x * 4] >= resampled[(x - 1) * 4],
                FormattableString.Invariant(
                    $"pixel {x} is {resampled[x * 4]} after {resampled[(x - 1) * 4]}"));
        }
    }

    [Fact]
    public void Two_resamples_of_one_input_are_the_same_bytes()
    {
        // FS-00 §3 R4 in this method's own terms. It cannot see across machines — the fixture's
        // pinned digests are that — but it does catch state carried between calls, which is the
        // one way a pure function of its arguments stops being one.
        byte[] source = Ramp(7, 5);

        Assert.Equal(
            MitchellResampler.Resample(source, 7, 5, 23, 11),
            MitchellResampler.Resample(source, 7, 5, 23, 11));
    }

    [Fact]
    public void A_side_that_is_not_positive_and_a_buffer_of_the_wrong_length_are_refused()
    {
        // Every one of these is a wiring fault: the caller takes the source sides off a decode and
        // the target sides off a page. Answering them with a smaller picture would make a wrong
        // rect look like a correct one at another size.
        byte[] source = Ramp(2, 2);

        Assert.Throws<ArgumentOutOfRangeException>(() => MitchellResampler.Resample(source, 0, 2, 4, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => MitchellResampler.Resample(source, 2, 0, 4, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => MitchellResampler.Resample(source, 2, 2, 0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => MitchellResampler.Resample(source, 2, 2, 4, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MitchellResampler.Resample(source, 3, 2, 4, 4));
    }

    [Fact]
    public void The_intermediate_is_a_grid_for_the_caller_and_a_buffer_for_the_allocation()
    {
        // The buffer the two passes share is one grid counted in two units, and only one of them
        // is the budget's: FS-12 §11.2 states RENDLIO_MAX_IMAGE_PIXELS in pixels, so what the
        // caller's backstop holds against it is target width x source height — while what the
        // allocation is made from is that same grid at four samples a pixel. Both in long, because
        // the product of an off-page device rect and a tall source does not fit in an int.
        Assert.Equal(4L * 100, MitchellResampler.IntermediatePixels(100, 4));
        Assert.Equal(4L * 100 * 4, MitchellResampler.IntermediateSamples(100, 4));

        Assert.Equal(
            (long)int.MaxValue * 4,
            MitchellResampler.IntermediatePixels(int.MaxValue, 4));
        Assert.Equal(
            (long)int.MaxValue * 4 * 4,
            MitchellResampler.IntermediateSamples(int.MaxValue, 4));
    }

    /// <summary>A uniform RGBA raster.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="red">The red sample every pixel carries.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The alpha sample.</param>
    /// <returns>The raster.</returns>
    private static byte[] Uniform(int width, int height, byte red, byte green, byte blue, byte alpha)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int at = 0; at < pixels.Length; at += 4)
        {
            pixels[at] = red;
            pixels[at + 1] = green;
            pixels[at + 2] = blue;
            pixels[at + 3] = alpha;
        }

        return pixels;
    }

    /// <summary>An opaque raster whose channels vary per pixel, so a lost channel is visible.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>The raster.</returns>
    private static byte[] Ramp(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = ((y * width) + x) * 4;
                pixels[at] = (byte)(x * 37);
                pixels[at + 1] = (byte)(y * 53);
                pixels[at + 2] = (byte)((x + y) * 29);
                pixels[at + 3] = 0xFF;
            }
        }

        return pixels;
    }
}
