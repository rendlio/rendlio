using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11: a fill that repeats a picture (<see cref="IrTile"/>) shows its dots where a pixel is as small as one,
/// and the share of either colour where a pixel holds several.
/// </summary>
public sealed class PngTileTests
{
    private const uint Red = 0xC00000FF;
    private const uint Gold = 0xF0C000FF;

    /// <summary><c>darkUp</c> of FS-01 §6.5: no row and no column of it is like another, mirrored or turned.</summary>
    private const ulong Dots = 0x3C78F0E1C3870F1E;

    [Fact]
    public void Where_a_pixel_is_a_dot_the_page_has_the_dots()
    {
        // 0.96 pt at 600 dots to the inch: a dot is one pixel. The picture begins at 1.2, 0.6 pt, so ten pixels
        // from the left and five from the top.
        using RasterisedPage page = Rasterise(600, new IrFillRectOp(new IrRect(0.0, 0.0, 6.0, 6.0), Red) { Tile = new IrTile(Dots, Gold, 0.96, 1.2, 0.6) });

        for (int y = 0; y < 50; y++)
        {
            for (int x = 0; x < 50; x++)
            {
                int dot = (((y - 5 + 8) % 8) * 8) + ((x - 10 + 16) % 8);
                bool set = ((Dots >> (63 - dot)) & 1) != 0;
                Assert.Equal(set ? new SKColor(0xC0, 0, 0) : new SKColor(0xF0, 0xC0, 0), page.At(x, y));
            }
        }

        Assert.Equal(SKColors.White, page.At(50, 10));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(10)]
    public void Where_a_pixel_holds_whole_pictures_it_has_their_mean(int pictures)
    {
        // A pixel is 0.48 pt wide. 32 of the 64 dots are set, so the mean lies in the middle.
        using RasterisedPage page = Rasterise(
            150, new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), Red) { Tile = new IrTile(Dots, Gold, 0.48 / pictures, 0.0, 0.0) });

        Assert.Equal(new SKColor(0xD8, 0x60, 0), page.At(3, 3));
    }

    [Fact]
    public void Each_colour_shows_the_page_through_by_its_own_alpha()
    {
        // The upper half of the picture is half red, the lower one a quarter blue.
        using RasterisedPage page = Rasterise(
            96, new IrFillRectOp(new IrRect(0.0, 0.0, 60.0, 60.0), 0xFF000080) { Tile = new IrTile(0xFFFFFFFF00000000, 0x0000FF40, 6.0, 0.0, 0.0) });

        Assert.Equal(new SKColor(255, 127, 127), page.At(2, 2));
        Assert.Equal(new SKColor(191, 191, 255), page.At(2, 6));
    }

    [Fact]
    public void A_path_is_filled_with_the_picture_and_its_edge_and_a_clip_hold()
    {
        IrPathSeg[] corner = [new('M', [0.0, 0.0]), new('L', [50.0, 0.0]), new('L', [0.0, 50.0]), new('Z', [])];
        using RasterisedPage page = Rasterise(
            96,
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 0.0, 60.0, 9.0)),
            new IrFillPathOp(corner, Red, IrFillRule.Nonzero) { Tile = new IrTile(0xFFFFFFFF00000000, Gold, 6.0, 0.0, 0.0) },
            new IrRestoreOp());

        Assert.Equal(new SKColor(0xC0, 0, 0), page.At(2, 1));
        Assert.Equal(new SKColor(0xF0, 0xC0, 0), page.At(2, 6));
        Assert.Equal(SKColors.White, page.At(2, 14)); // below the clip
        Assert.Equal(SKColors.White, page.At(65, 6)); // beside the path
    }

    private static RasterisedPage Rasterise(int dpi, params IrOp[] ops) => new(new IrPage(100.0, 100.0, ops), dpi);
}
