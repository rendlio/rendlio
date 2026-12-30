namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="ImageEdits"/> and <see cref="ImageOrientation"/>: which source pixel lands where, for
/// every window and every one of the eight orientations.
/// </summary>
public sealed class ImageEditsTests
{
    public static TheoryData<bool, int> Orientations
    {
        get
        {
            var rows = new TheoryData<bool, int>();
            for (int turns = 0; turns < 4; turns++)
            {
                rows.Add(false, turns);
                rows.Add(true, turns);
            }

            return rows;
        }
    }

    /// <summary>
    /// Each kept pixel is where the orientation's own geometry puts its centre: mirrored about the
    /// window's upright axis, then turned clockwise. The expectation is worked out per pixel from that
    /// sentence and shares no arithmetic with the strides the edit walks by.
    /// </summary>
    [Theory]
    [MemberData(nameof(Orientations))]
    public void Every_pixel_lands_where_a_mirror_and_then_a_turn_put_it(bool mirrored, int turns)
    {
        DecodedImage source = Ramp(7, 5, alpha: true);
        var window = new PixelWindow(2, 1, 4, 3);

        DecodedImage edited = ImageEdits.Apply(source, window, new ImageOrientation(mirrored, turns));

        (int width, int height) = turns % 2 == 0 ? (4, 3) : (3, 4);
        Assert.Equal((width, height), (edited.Width, edited.Height));

        for (int v = 0; v < window.Height; v++)
        {
            for (int u = 0; u < window.Width; u++)
            {
                double x = (mirrored ? window.Width - 1 - u : u) - ((window.Width - 1) / 2.0);
                double y = v - ((window.Height - 1) / 2.0);
                for (int turn = 0; turn < turns; turn++)
                {
                    (x, y) = (-y, x);
                }

                int column = (int)(x + ((width - 1) / 2.0));
                int row = (int)(y + ((height - 1) / 2.0));
                int at = (row * width) + column;
                Assert.Equal((byte)(u + window.X), edited.Rgb[at * 3]);
                Assert.Equal((byte)(v + window.Y), edited.Rgb[(at * 3) + 1]);
                Assert.Equal(source.Alpha![((v + window.Y) * source.Width) + u + window.X], edited.Alpha![at]);
            }
        }
    }

    [Fact]
    public void An_opaque_source_stays_opaque_and_the_whole_window_upright_is_a_copy()
    {
        DecodedImage source = Ramp(3, 2, alpha: false);
        DecodedImage edited = ImageEdits.Apply(source, new PixelWindow(0, 0, 3, 2), ImageOrientation.Upright);

        Assert.Null(edited.Alpha);
        Assert.Equal(source.Rgb, edited.Rgb);
        Assert.NotSame(source.Rgb, edited.Rgb);
    }

    [Theory]
    [InlineData(-1, 0, 1, 1)]
    [InlineData(0, -1, 1, 1)]
    [InlineData(0, 0, 0, 1)]
    [InlineData(0, 0, 1, 0)]
    [InlineData(1, 0, 3, 1)]
    [InlineData(0, 1, 1, 2)]
    [InlineData(0, 0, int.MaxValue, 1)]
    public void A_window_outside_the_source_is_refused(int x, int y, int width, int height) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ImageEdits.Apply(Ramp(3, 2, alpha: false), new PixelWindow(x, y, width, height), ImageOrientation.Upright));

    [Fact]
    public void Null_and_an_impossible_turn_are_refused()
    {
        Assert.Throws<ArgumentNullException>(() => ImageEdits.Apply(null!, new PixelWindow(0, 0, 1, 1), ImageOrientation.Upright));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ImageEdits.Apply(Ramp(1, 1, alpha: false), new PixelWindow(0, 0, 1, 1), new ImageOrientation(false, 4)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ImageEdits.Apply(Ramp(1, 1, alpha: false), new PixelWindow(0, 0, 1, 1), new ImageOrientation(false, -1)));
    }

    /// <summary>
    /// The matrix of a mirror followed by quarter turns, at any scale, reads back as that orientation,
    /// and a turn that is no quarter turn reads back as none.
    /// </summary>
    [Theory]
    [MemberData(nameof(Orientations))]
    public void A_transform_reads_back_as_its_orientation(bool mirrored, int turns)
    {
        (double x, double y)[] axes = [(mirrored ? -3.0 : 3.0, 0.0), (0.0, 0.5)];
        for (int turn = 0; turn < turns; turn++)
        {
            axes = [.. axes.Select(static axis => (-axis.y, axis.x))];
        }

        Assert.Equal(new ImageOrientation(mirrored, turns), ImageOrientation.Of(axes[0].x, axes[0].y, axes[1].x, axes[1].y));

        // The noise a composed quarter turn carries is no turn; the smallest @rot, 1/60000°, is one.
        Assert.Equal(new ImageOrientation(false, 1), ImageOrientation.Of(6e-17, 1.0, -1.0, 6e-17));
        double least = Math.PI / 180.0 / 60_000.0;
        Assert.Null(ImageOrientation.Of(Math.Cos(least), Math.Sin(least), -Math.Sin(least), Math.Cos(least)));
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0, 1.0)]
    [InlineData(1.0, 0.0, 0.0, 0.0)]
    [InlineData(double.NaN, 0.0, 0.0, 1.0)]
    [InlineData(1.0, 0.0, 1.0, 0.0)]
    [InlineData(1.0, 1.0, -1.0, 1.0)]
    public void A_transform_that_loses_an_axis_has_no_orientation(double a, double b, double c, double d) =>
        Assert.Null(ImageOrientation.Of(a, b, c, d));

    /// <summary>
    /// What a decode is registered for, against what <see cref="PngDecoder"/> and
    /// <see cref="JpegDecoder"/> hold: the scanlines with their filter bytes, and four bytes a pixel.
    /// </summary>
    [Theory]
    [InlineData(6, 16, 13)]
    [InlineData(2, 16, 11)]
    [InlineData(4, 16, 9)]
    [InlineData(6, 8, 9)]
    [InlineData(2, 8, 8)]
    [InlineData(0, 8, 8)]
    [InlineData(3, 1, 8)]
    public void A_png_is_registered_for_its_scanlines_and_its_planes(int colourType, int depth, int perPixel)
    {
        ImageHeader header = Png(100, 7, colourType, depth, interlaced: false);
        Assert.Equal(700L * perPixel, header.PeakDecodeBytes);

        long rowBytes = ((100L * header.Components * depth) + 7) / 8;
        Assert.True(header.PeakDecodeBytes >= (7 * (1 + rowBytes)) + (700 * 4), "the figure bounds what the decode holds");
    }

    [Fact]
    public void The_figure_saturates_and_a_jpeg_is_registered_by_its_components()
    {
        Assert.Equal(long.MaxValue, Png(int.MaxValue, int.MaxValue, 6, 16, interlaced: true).PeakDecodeBytes);

        foreach ((int components, long perPixel) in new[] { (1, 8L), (3, 18L), (4, 23L) })
        {
            Assert.True(ImageHeader.TryRead(
                JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof0, 10, 10, components), JpegBuilder.Segment(JpegBuilder.Sos, [0])),
                out ImageHeader header));
            // Ten pixels a side, filled to 32: a decoder holds whole MCUs, and four blocks of eight is the largest.
            Assert.Equal(32 * 32 * perPixel, header.PeakDecodeBytes);
        }

        Assert.True(ImageHeader.TryRead(
            JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof0, 1, 65_500, 3), JpegBuilder.Segment(JpegBuilder.Sos, [0])),
            out ImageHeader narrow));
        Assert.Equal(32L * 65_504 * 18, narrow.PeakDecodeBytes);
    }

    /// <summary>
    /// A component sampled three or four times as densely as another is laid over the frame block by
    /// block, and the sparse one repeats across it — T.81's 4:1:1 and its relatives, whose expected
    /// samples are worked out here: a flat block of DC <c>d</c> is <c>128 + d/8</c> everywhere.
    /// </summary>
    [Theory]
    [InlineData(4, 1)]
    [InlineData(1, 4)]
    [InlineData(3, 1)]
    [InlineData(1, 3)]
    [InlineData(4, 2)]
    public void A_luma_sampled_up_to_four_times_as_densely_is_placed_block_by_block(int h, int v)
    {
        int[] luma = [.. Enumerable.Range(0, h * v).Select(static block => (block * 80) - 240)];
        DecodedImage image = JpegDecoder.Decode(
            JpegWriter.Sampled([(h, v), (1, 1), (1, 1)], [luma, [0], [0]]),
            1_000_000);

        Assert.Equal((8 * h, 8 * v), (image.Width, image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                int expected = 128 + (luma[(y / 8 * h) + (x / 8)] / 8);
                int at = ((y * image.Width) + x) * 3;
                Assert.Equal((expected, expected, expected), (image.Rgb[at], image.Rgb[at + 1], image.Rgb[at + 2]));
            }
        }
    }

    private static ImageHeader Png(int width, int height, int colourType, int depth, bool interlaced) => new(
        ImageCodec.Png,
        width,
        height,
        depth,
        Components: colourType switch { 0 or 3 => 1, 2 => 3, 4 => 2, _ => 4 },
        HasAlpha: false,
        interlaced,
        colourType,
        JpegProcess.None,
        JpegPrecision: 0,
        JpegAdobeApp14: null,
        JpegExifOrientation: null,
        PngGamma: null,
        PngHasSrgbChunk: false,
        PngHasIccp: false);

    /// <summary>A raster whose red is the column, whose green is the row and whose alpha is neither.</summary>
    private static DecodedImage Ramp(int width, int height, bool alpha)
    {
        byte[] rgb = new byte[width * height * 3];
        byte[] opacity = new byte[width * height];
        for (int at = 0; at < opacity.Length; at++)
        {
            rgb[at * 3] = (byte)(at % width);
            rgb[(at * 3) + 1] = (byte)(at / width);
            opacity[at] = (byte)(200 - at);
        }

        return new DecodedImage(width, height, rgb, alpha ? opacity : null);
    }
}
