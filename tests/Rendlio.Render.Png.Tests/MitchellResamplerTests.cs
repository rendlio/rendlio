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
    public void The_band_between_the_passes_is_the_filters_support_and_not_the_picture()
    {
        // What the two passes share is the span of one vertical window — the kernel's support in
        // source rows — and never more of the picture than it has. An upscale's window is the six
        // taps of a filter at unit spacing whatever the source's height; a minification's stretches
        // with the ratio and is then capped by the picture itself.
        Assert.Equal(6, MitchellResampler.BandRows(64, 96));
        Assert.Equal(6, MitchellResampler.BandRows(4096, 8192));

        // 64 -> 32 is a two-fold minification: spacing 2, radius 4, ceil(8) + 2 = 10 taps.
        Assert.Equal(10, MitchellResampler.BandRows(64, 32));

        // And 8 -> 1 wants 34 taps over a picture 8 rows tall, so the picture is the answer.
        Assert.Equal(8, MitchellResampler.BandRows(8, 1));
    }

    [Fact]
    public void A_source_taller_than_the_band_resamples_as_one_picture()
    {
        // The ring's own correctness, at the one shape the other tests in this file do not reach:
        // 64 source rows through a band of 6 wraps it ten times, so a slot addressed wrongly folds
        // a distant row into a window and a row never filtered leaves zeros behind. A flat field
        // could not show either — every row of one is the same row — so the source is two-tone and
        // the assertions are on the destination rows whose windows lie wholly inside one tone.
        //
        // 64 -> 96 upscales at step 2/3 with radius 2, so destination row y reads source rows
        // [ceil((y + 0.5) * 2/3 - 2.5), +5]: rows 0..42 read only black rows (the window's last is
        // at most 31) and rows 50..95 only white ones (its first is at least 32).
        byte[] source = new byte[64 * 4];
        for (int y = 32; y < 64; y++)
        {
            source[(y * 4) + 0] = 0xFF;
            source[(y * 4) + 1] = 0xFF;
            source[(y * 4) + 2] = 0xFF;
        }

        for (int y = 0; y < 64; y++)
        {
            source[(y * 4) + 3] = 0xFF;
        }

        Assert.Equal(6, MitchellResampler.BandRows(64, 96));

        byte[] resampled = MitchellResampler.Resample(source, 1, 64, 1, 96);

        Assert.Equal(96 * 4, resampled.Length);
        for (int y = 0; y <= 42; y++)
        {
            Assert.Equal(0x00, resampled[y * 4]);
            Assert.Equal(0xFF, resampled[(y * 4) + 3]);
        }

        for (int y = 50; y < 96; y++)
        {
            Assert.Equal(0xFF, resampled[y * 4]);
            Assert.Equal(0xFF, resampled[(y * 4) + 3]);
        }
    }

    [Fact]
    public void The_working_set_is_every_buffer_the_two_grid_guards_do_not_bound()
    {
        // The number the caller holds against its ceiling, derived rather than transcribed: the
        // band at four doubles a pixel, and one tap table per axis at an int and Count doubles per
        // destination index. A 4 x 4 source into a 32 x 2 rect bands to 4 rows (10 taps capped by
        // the picture), takes 6 taps across (an upscale) and 10 down.
        Assert.Equal(
            (4L * 32 * 4 * 8) + ((32L * 4) + (32L * 6 * 8)) + ((2L * 4) + (2L * 10 * 8)),
            MitchellResampler.WorkingSetBytes(4, 4, 32, 2));

        // The identity case builds no table and holds no band, so there is nothing to refuse.
        Assert.Equal(0L, MitchellResampler.WorkingSetBytes(4, 4, 4, 4));

        // And a shape whose working set does not fit in a long reads as over every ceiling rather
        // than as a small number: 2^31 - 1 rows banded against a 2^31 - 1 wide rect is 1.5e20
        // bytes, which a wrapping product would report as something a budget admits.
        Assert.Equal(
            long.MaxValue,
            MitchellResampler.WorkingSetBytes(1, int.MaxValue, int.MaxValue, 1));

        // The ceiling itself is the operator's own number in the unit these buffers have.
        Assert.Equal(400_000_000L, MitchellResampler.BudgetBytes(100_000_000L));
        Assert.Equal(0L, MitchellResampler.BudgetBytes(-1L));
        Assert.Equal(long.MaxValue, MitchellResampler.BudgetBytes(long.MaxValue));
    }

    [Fact]
    public void The_band_is_what_keeps_a_picture_inside_the_operators_limit_drawable()
    {
        // The two halves of FS-07 §11's backstop, at the default budget of 100 MP, on the two
        // shapes that separate them.
        //
        // A 6000 x 6000 source into a 5000 x 200 rect is inside the operator's limit on the image
        // (36 MP) and on the page (1 MP), and the grid the passes used to share was 5000 x 6000 at
        // thirty-two bytes a pixel — 960 MB, over the ceiling on its own. Banded to the 122 rows
        // one window spans it is 19.5 MB, and the picture is drawn. The band is what makes that
        // true: the assertion below is the full grid, and it is over.
        long working = MitchellResampler.WorkingSetBytes(6000, 6000, 5000, 200);
        long ceiling = MitchellResampler.BudgetBytes(100_000_000L);

        Assert.Equal(122, MitchellResampler.BandRows(6000, 200));
        Assert.True(working < ceiling, $"{working:N0} bytes against a ceiling of {ceiling:N0}.");
        Assert.True(5000L * 6000 * 4 * 8 > ceiling, "the unbanded grid is what the ceiling refuses.");

        // And the shape a pixel-denominated ceiling admitted: a 1 x 1 source into a rect 100
        // million device pixels wide is one band row of 3.2 GB and a tap table of 5.2 GB, against
        // the 400 MB the budget's own pixels buy. Both are cross-products of two pictures'
        // dimensions that neither grid guard bounds — the rect is exactly at the destination
        // budget and the image is one pixel.
        Assert.Equal(
            (1L * 100_000_000 * 4 * 8)
                + ((100_000_000L * 4) + (100_000_000L * 6 * 8))
                + ((1L * 4) + (1L * 6 * 8)),
            MitchellResampler.WorkingSetBytes(1, 1, 100_000_000, 1));
        Assert.True(
            MitchellResampler.WorkingSetBytes(1, 1, 100_000_000, 1) > ceiling,
            "the 1 x 1 picture stretched across the whole destination budget is refused.");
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
