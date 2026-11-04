using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// One rasterised page, held open for pixel assertions.
/// </summary>
/// <remarks>
/// <see cref="PngRasteriser.RasterisePage"/> hands the surface to its caller (FS-07 §10: the
/// rasteriser writes no file), so every test owns and disposes one. This wrapper exists so a test
/// reads as a claim about pixels rather than as three lines of Skia lifetime management, and so the
/// surface's own image info — the half of §10.2 that is not a pixel — is reachable in one place.
/// </remarks>
internal sealed class RasterisedPage : IDisposable
{
    private readonly SKSurface _surface;
    private readonly SKPixmap _pixels;

    /// <summary>Rasterises a page and opens its pixels for reading.</summary>
    /// <param name="page">The page to draw.</param>
    /// <param name="dpi">The resolution.</param>
    internal RasterisedPage(IrPage page, int dpi)
    {
        _surface = PngRasteriser.RasterisePage(page, dpi);

        // PeekPixels borrows the surface's own memory rather than copying it, which is what makes
        // Info below the surface's image info and not a bitmap's re-description of it.
        _pixels = _surface.PeekPixels()
            ?? throw new InvalidOperationException(
                "The rasteriser returned a surface whose pixels cannot be read directly, so it is "
                + "not the raster surface FS-07 §10.2 describes.");
    }

    /// <summary>The surface's pixel width.</summary>
    internal int Width => _pixels.Width;

    /// <summary>The surface's pixel height.</summary>
    internal int Height => _pixels.Height;

    /// <summary>The surface's colour type, alpha type and colour space.</summary>
    internal SKImageInfo Info => _pixels.Info;

    /// <summary>Reads one pixel, un-premultiplied.</summary>
    /// <param name="x">Column, 0-based from the left.</param>
    /// <param name="y">Row, 0-based from the <b>top</b> — the IR's own y direction (FS-00 §6).</param>
    /// <returns>The colour at that pixel.</returns>
    internal SKColor At(int x, int y) => _pixels.GetPixelColor(x, y);

    /// <summary>Releases the pixmap and the surface.</summary>
    public void Dispose()
    {
        _pixels.Dispose();
        _surface.Dispose();
    }
}
