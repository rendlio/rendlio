using System.Buffers.Binary;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The pixels FS-19 §6 and FS-03 §14.5 are painted with: how much of a pixel an outline covers, what lies over what, how a
/// mask is spread, grown and shrunk, and how fine a grid may be.
/// </summary>
public sealed class InkCanvasTests
{
    private static readonly InkGrid Unit = new(0.0, 0.0, 1.0, 20, 20);

    [Fact]
    public void An_outline_covers_as_much_of_a_pixel_as_lies_in_it()
    {
        // From 2.25 to 5.5 across and from 3.5 to 4 down: a quarter off at the left, a half at the right, half a row.
        float[] mask = Mask(Outline((2.25, 3.5), (5.5, 3.5), (5.5, 4.0), (2.25, 4.0)), Unit);

        Row(mask, 3)[..7].ShouldBe([0.0f, 0.0f, 0.375f, 0.5f, 0.5f, 0.25f, 0.0f]);
        mask.Sum().ShouldBe(1.625f, 1e-5f);

        // A slanted side: the triangle's area, whatever the pixels do on the way.
        Mask(Outline((1.0, 1.0), (13.0, 1.0), (1.0, 10.0)), Unit).Sum().ShouldBe(54.0f, 0.05f);
    }

    /// <summary>Two runs the same way round are one shape; one the other way round inside another is a hole.</summary>
    [Fact]
    public void Runs_that_go_the_other_way_round_are_holes()
    {
        InkOutline both = Outline((2, 2), (12, 2), (12, 12), (2, 12));
        both.Add([(4, 4), (10, 4), (10, 10), (4, 10)], EngineTransform.Identity);
        Mask(both, Unit).Sum().ShouldBe(100.0f, 1e-3f);

        InkOutline holed = Outline((2, 2), (12, 2), (12, 12), (2, 12));
        holed.Add([(4, 4), (4, 10), (10, 10), (10, 4)], EngineTransform.Identity);
        Mask(holed, Unit).Sum().ShouldBe(64.0f, 1e-3f);
    }

    /// <summary>
    /// A line of two units along two sides of a square: with a mitred corner it has the corner's own unit, with a bevelled
    /// one half of it, and dashed one half of its length.
    /// </summary>
    [Fact]
    public void A_line_has_the_corners_and_the_dashes_it_states()
    {
        Covered(IrLineJoin.Miter).ShouldBe(40.0f, 1e-3f);
        Covered(IrLineJoin.Bevel).ShouldBe(39.5f, 1e-3f);
        Covered(IrLineJoin.Round).ShouldBe(39.0f + (float)(Math.PI / 4.0), 0.02f);

        // Five units there and five not: from the first end to 5, and from the corner on to 15.
        Covered(IrLineJoin.Miter, [5.0, 5.0]).ShouldBe(20.0f, 1e-3f);

        static float Covered(IrLineJoin join, double[]? dash = null)
        {
            var outline = new InkOutline();
            IrPathSeg[] path = [new('M', [4.0, 14.0]), new('L', [4.0, 4.0]), new('L', [14.0, 4.0])];
            StrokeOutline.Add(outline, new IrStrokePathOp(path, 0xFFu, 2.0, dash, IrLineCap.Butt, join), EngineTransform.Identity);
            return Mask(outline, Unit).Sum();
        }
    }

    /// <summary>
    /// A dash of no length is its two caps: round ones make a dot, square ones a square, and flat ones nothing. A longer one
    /// has a cap at either end of it, and they are as far apart as it is long.
    /// </summary>
    [Fact]
    public void Dots_are_the_caps_of_dashes_without_a_length()
    {
        // At 0, 5, 10, where the line turns, and 15, two units wide.
        const float Disc = (float)Math.PI;
        Covered(IrLineCap.Round, [0.0, 5.0]).ShouldBe(4.0f * Disc, 0.1f);
        Covered(IrLineCap.Square, [0.0, 5.0]).ShouldBe(4.0f * 4.0f, 1e-3f);
        Covered(IrLineCap.Butt, [0.0, 5.0]).ShouldBe(0.0f, 1e-3f);

        // From 0 to 5, and from the corner on to 15.
        Covered(IrLineCap.Round, [5.0, 5.0]).ShouldBe(2.0f * (10.0f + Disc), 0.1f);
        Covered(IrLineCap.Square, [5.0, 5.0]).ShouldBe(2.0f * (10.0f + 4.0f), 1e-3f);

        // A dash from 4 down to 10 begins and ends with half a disc.
        var lone = new InkOutline();
        IrPathSeg[] upright = [new('M', [10.0, 4.0]), new('L', [10.0, 16.0])];
        StrokeOutline.Add(lone, new IrStrokePathOp(upright, 0xFFu, 2.0, [6.0, 20.0], IrLineCap.Round, IrLineJoin.Miter), EngineTransform.Identity);
        float[] mask = Mask(lone, Unit);
        Row(mask, 3).Sum().ShouldBe(Disc / 2.0f, 0.05f);
        Row(mask, 10).Sum().ShouldBe(Disc / 2.0f, 0.05f);

        static float Covered(IrLineCap cap, double[] dash)
        {
            var outline = new InkOutline();
            IrPathSeg[] path = [new('M', [4.0, 14.0]), new('L', [4.0, 4.0]), new('L', [14.0, 4.0])];
            StrokeOutline.Add(outline, new IrStrokePathOp(path, 0xFFu, 2.0, dash, cap, IrLineJoin.Miter), EngineTransform.Identity);
            return Mask(outline, Unit).Sum();
        }
    }

    /// <summary>A corner that is no number, and one far outside, take nothing else with them.</summary>
    [Fact]
    public void Corners_that_are_no_numbers_enclose_nothing()
    {
        InkOutline outline = Outline((2, 2), (double.NaN, 2), (12, 12));
        outline.Add([(0, 0), (double.PositiveInfinity, 0), (4, 4)], EngineTransform.Identity);
        outline.Add([(5, 5), (7, 5), (7, 7), (5, 7)], EngineTransform.Identity);
        outline.Add([(-1e9, 10), (1e9, 10), (1e9, 11), (-1e9, 11)], EngineTransform.Identity);

        Mask(outline, Unit).Sum().ShouldBe(4.0f + 20.0f, 1e-3f);
    }

    [Fact]
    public void A_layer_lies_over_the_one_before_it()
    {
        using ResourceGovernor governor = Governor();
        DecodedImage painted = InkCanvas.Paint(
            [
                new InkLayer(Outline((0, 0), (10, 0), (10, 10), (0, 10)), new Rgba(0xFF00_00FFu)),
                new InkLayer(Outline((5, 0), (15, 0), (15, 10), (5, 10)), new Rgba(0x0000_FF80u)),
            ],
            Unit,
            governor);

        Pixel(painted, 2, 5).ShouldBe(((byte)255, (byte)0, (byte)0, (byte)255));
        Pixel(painted, 7, 5).ShouldBe(((byte)127, (byte)0, (byte)128, (byte)255));
        Pixel(painted, 12, 5).ShouldBe(((byte)0, (byte)0, (byte)255, (byte)128));
        Pixel(painted, 18, 5).A.ShouldBe((byte)0);
    }

    /// <summary>What lies under no ink is black, or what the caller asks for, and shows in neither.</summary>
    [Fact]
    public void A_pixel_without_ink_holds_what_is_asked_for()
    {
        using ResourceGovernor governor = Governor();

        Pixel(InkCanvas.Paint([new InkLayer(Outline((0, 0), (10, 0), (10, 10), (0, 10)), Rgba.White)], Unit, governor), 15, 5)
            .ShouldBe(((byte)0, (byte)0, (byte)0, (byte)0));
        DecodedImage white = InkCanvas.Paint([new InkLayer(Outline((0, 0), (10, 0), (10, 10), (0, 10)), Rgba.Black)], Unit, governor, bare: 255);
        Pixel(white, 15, 5).ShouldBe(((byte)255, (byte)255, (byte)255, (byte)0));
        Pixel(white, 5, 5).ShouldBe(((byte)0, (byte)0, (byte)0, (byte)255));
    }

    /// <summary>Spreading keeps the ink there is, and has the width of the curve that is asked for.</summary>
    [Theory]
    [InlineData(0.6)]
    [InlineData(3.0)]
    [InlineData(7.3)]
    public void A_blur_has_the_spread_that_is_asked_for(double sigma)
    {
        var grid = new InkGrid(0.0, 0.0, 1.0, 101, 101);
        float[] mask = new float[grid.Pixels];
        mask[(50 * 101) + 50] = 1.0f;

        InkCanvas.Blur(mask, grid, sigma);

        mask.Sum(static value => (double)value).ShouldBe(1.0, 1e-4);
        double across = 0.0;
        double down = 0.0;
        for (int at = 0; at < mask.Length; at++)
        {
            across += mask[at] * Math.Pow((at % 101) - 50, 2);
            down += mask[at] * Math.Pow((at / 101) - 50, 2);
        }

        Math.Sqrt(across).ShouldBe(sigma, 0.02);
        Math.Sqrt(down).ShouldBe(sigma, 0.02);
    }

    /// <summary>A spread that no grid holds leaves nothing that is seen.</summary>
    [Theory]
    [InlineData(1e5)]
    [InlineData(1e300)]
    [InlineData(double.PositiveInfinity)]
    public void A_blur_without_end_leaves_nothing(double sigma)
    {
        float[] mask = [.. Enumerable.Repeat(1.0f, 400)];

        InkCanvas.Blur(mask, Unit, sigma);

        mask.Max().ShouldBeLessThan(0.02f);
    }

    [Fact]
    public void A_mask_grows_and_shrinks_by_a_round_pen()
    {
        var grid = new InkGrid(0.0, 0.0, 1.0, 40, 40);
        float[] mask = Mask(Outline((10, 10), (30, 10), (30, 30), (10, 30)), grid);

        float[] grown = InkCanvas.Grown(mask, grid, 5.0);
        Row(grown, 20)[4..6].ShouldBe([0.0f, 1.0f]);
        Row(grown, 6)[6].ShouldBe(0.3431f, 1e-3f);
        Row(grown, 5)[5].ShouldBe(0.0f);

        float[] shrunk = InkCanvas.Shrunk(mask, grid, 5.0);
        Row(shrunk, 20)[14..16].ShouldBe([0.0f, 1.0f]);
        Row(shrunk, 15)[15].ShouldBe(1.0f);

        // What reaches the edge of the grid has nothing beyond it.
        InkCanvas.Shrunk([.. Enumerable.Repeat(1.0f, 1600)], grid, 5.0).Sum().ShouldBe(900.0f, 1.0f);
    }

    /// <summary>However large a frame is and however fine it is asked for, the grid keeps to its pixels.</summary>
    [Theory]
    [InlineData(100.0, 50.0, 2.0, 200, 100)]
    [InlineData(1e6, 1e6, 3.0, 1000, 1000)]
    [InlineData(1e12, 0.5, 3.0, 20_000, 1)]
    [InlineData(0.0, 0.0, 3.0, 1, 1)]
    public void A_grid_is_no_larger_than_its_limits(double width, double height, double perPoint, int columns, int rows)
    {
        var grid = InkGrid.Over(new IrRect(5.0, 6.0, width, height), perPoint, 1_000_000);

        (grid.Width, grid.Height).ShouldBe((columns, rows));
        grid.Rect.W.ShouldBeGreaterThanOrEqualTo(width * (1.0 - 1e-6));
    }

    /// <summary>
    /// What a tile's natural size counts by (FS-19 §4.2): the density a PNG or a JPEG states, and 96 to the inch where
    /// it states none, in no unit, or one that would lay the picture beside itself without end.
    /// </summary>
    [Fact]
    public void A_raster_has_the_density_it_states()
    {
        RasterDensity.Of(Png(5906, 11811, unit: 1)).ShouldHave((150.0, 300.0), 0.02);
        RasterDensity.Of(Png(5906, 5906, unit: 0)).ShouldHave((96.0, 96.0), 0.0);
        RasterDensity.Of(Png(uint.MaxValue, uint.MaxValue, unit: 1)).ShouldHave((96.0, 96.0), 0.0);
        RasterDensity.Of(Png(0, 5906, unit: 1)).ShouldHave((96.0, 96.0), 0.0);
        RasterDensity.Of(Png(5906, 5906, unit: 1).AsSpan(0, 40)).ShouldHave((96.0, 96.0), 0.0);

        RasterDensity.Of(Jpeg(units: 1, 72, 144)).ShouldHave((72.0, 144.0), 0.0);
        RasterDensity.Of(Jpeg(units: 2, 100, 100)).ShouldHave((254.0, 254.0), 1e-9);
        RasterDensity.Of(Jpeg(units: 0, 2, 1)).ShouldHave((96.0, 96.0), 0.0);
        RasterDensity.Of([0xFF, 0xD8, 0xFF]).ShouldHave((96.0, 96.0), 0.0);
        RasterDensity.Of([]).ShouldHave((96.0, 96.0), 0.0);
    }

    /// <summary>
    /// A run its host cancelled stops while a picture or a mask is painted, and does not go on to its last row: a grid of
    /// twelve thousand rows is looked at once on the way.
    /// </summary>
    [Fact]
    public void A_cancelled_run_stops_inside_of_what_it_paints()
    {
        var tall = new InkGrid(0.0, 0.0, 1.0, 1, ResourceGovernor.EntryCheckpointInterval + 2_000);
        InkLayer[] layers = [new InkLayer(Outline((0, 0), (1, 0), (1, tall.Height), (0, tall.Height)), Rgba.Black)];
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        InkCanvas.Mask(layers, tall, governor).Sum().ShouldBe(tall.Height);

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => InkCanvas.Mask(layers, tall, governor));
        Should.Throw<OperationCanceledException>(() => InkCanvas.Paint(layers, tall, governor));
    }

    private static ResourceGovernor Governor() => new(ResourceLimits.Defaults, CancellationToken.None);

    private static InkOutline Outline(params (double X, double Y)[] corners)
    {
        var outline = new InkOutline();
        outline.Add(corners, EngineTransform.Identity);
        return outline;
    }

    private static float[] Mask(InkOutline outline, InkGrid grid)
    {
        using ResourceGovernor governor = Governor();
        return InkCanvas.Mask([new InkLayer(outline, Rgba.Black)], grid, governor);
    }

    private static float[] Row(float[] mask, int row)
    {
        int width = mask.Length == Unit.Pixels ? Unit.Width : 40;
        return mask[(row * width)..((row + 1) * width)];
    }

    private static (byte R, byte G, byte B, byte A) Pixel(DecodedImage image, int column, int row)
    {
        int at = (row * image.Width) + column;
        return (image.Rgb[at * 3], image.Rgb[(at * 3) + 1], image.Rgb[(at * 3) + 2], image.Alpha.ShouldNotBeNull()[at]);
    }

    private static byte[] Png(uint across, uint down, byte unit)
    {
        byte[] bytes = new byte[8 + 25 + 21 + 12];
        ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13]).CopyTo(bytes);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        bytes[36] = 9;
        "pHYs"u8.CopyTo(bytes.AsSpan(37));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(41), across);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(45), down);
        bytes[49] = unit;
        "IDAT"u8.CopyTo(bytes.AsSpan(58));
        return bytes;
    }

    private static byte[] Jpeg(byte units, ushort across, ushort down)
    {
        byte[] bytes = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, .. "JFIF\0"u8, 1, 2, units, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14), across);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(16), down);
        return bytes;
    }
}

file static class DensityAssertions
{
    internal static void ShouldHave(this (double Across, double Down) found, (double Across, double Down) expected, double within)
    {
        found.Across.ShouldBe(expected.Across, within);
        found.Down.ShouldBe(expected.Down, within);
    }
}
