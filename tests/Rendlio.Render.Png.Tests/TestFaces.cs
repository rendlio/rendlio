using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The <see cref="IFontFaceSource"/> these tests wire in, standing where <c>Rendlio.Engine</c>
/// stands in a real run.
/// </summary>
/// <remarks>
/// <para>
/// It reads the vendored <c>Carlito-Regular.ttf</c> off disk by repository path rather than through
/// <c>FontResolver</c>, and that is the point of the seam: this project must not reference
/// <c>Rendlio.Text</c> (FS-07 §11, FS-00 §3 R1), so a test that could only be written with the
/// resolver in hand would be evidence the seam is too narrow. The sibling front does the same —
/// <c>tests/Rendlio.Render.Pdf.Tests/Fs07FlatePinBreadthTests.cs</c> reads the same file the same
/// way.
/// </para>
/// <para>
/// Every call is recorded, because two of FS-07 §11's claims are about the calls rather than about
/// the pixels: that the id asked for is the run's own, and that a page builds each face once
/// however many runs use it.
/// </para>
/// </remarks>
internal sealed class CarlitoFaceSource : IFontFaceSource
{
    /// <summary>The vendored face, repository-relative.</summary>
    internal const string CarlitoRegular = "src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf";

    /// <summary>
    /// Its digest, which <c>src/Rendlio.Text/Assets/manifest.json</c> records and
    /// <c>spec/fixtures/PNG/text-placement/input.ir.json</c> names as <c>fonts[0].sourceSha256</c>.
    /// </summary>
    internal const string CarlitoRegularSha256 =
        "f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595";

    private static readonly byte[] Face = File.ReadAllBytes(SpecFixtures.RepositoryPath(CarlitoRegular));

    private readonly List<int> _asked = [];

    /// <summary>The font ids this source has been asked for, in order, including repeats.</summary>
    internal IReadOnlyList<int> Asked => _asked;

    /// <inheritdoc/>
    public ReadOnlyMemory<byte> FaceBytes(int fontId)
    {
        _asked.Add(fontId);

        if (fontId != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fontId),
                fontId,
                "This source carries one face, at id 0.");
        }

        return Face;
    }
}

/// <summary>An <see cref="IFontFaceSource"/> whose bytes are not a font.</summary>
/// <remarks>
/// FS-07 §11 says nothing about malformed bytes because FS-06 §11 fills the seam with a complete
/// sfnt; what this pins is that the rasteriser raises rather than falling back to a face the
/// document never named, which is FS-00 §10's rule reached from the one direction the seam adds.
/// </remarks>
internal sealed class NotAFontSource : IFontFaceSource
{
    /// <inheritdoc/>
    public ReadOnlyMemory<byte> FaceBytes(int fontId) => "not an sfnt"u8.ToArray();
}

/// <summary>
/// A page drawn with SkiaSharp directly, against which a rasterised page is compared.
/// </summary>
/// <remarks>
/// The positions handed to <see cref="Draw"/> are always transcribed from a fixture README or from
/// FS-07 §4's formula worked by hand — never taken from <c>GlyphPlacement</c>. That is what makes
/// the comparison an oracle rather than a mirror: a reference built from the same function the
/// rasteriser calls would agree with it however wrong both were.
/// </remarks>
internal static class ReferenceText
{
    /// <summary>
    /// The sRGB colour space, held once for the reason <c>PngRasteriser</c>'s own remarks give:
    /// <c>SKColorSpace.CreateSrgb()</c> hands back a cached instance, so disposing it would tear
    /// down a colour space every other surface in the process is still using.
    /// </summary>
    private static readonly SKColorSpace SrgbColorSpace = SKColorSpace.CreateSrgb();

    /// <summary>The vendored face's bytes, read once.</summary>
    private static readonly byte[] FaceBytes =
        File.ReadAllBytes(SpecFixtures.RepositoryPath(CarlitoFaceSource.CarlitoRegular));

    /// <summary>Draws one run of glyphs at given absolute positions, on a white page.</summary>
    /// <param name="widthPt">Page width, pt.</param>
    /// <param name="heightPt">Page height, pt.</param>
    /// <param name="dpi">The resolution, applied as FS-07 §10.2's canvas prefix.</param>
    /// <param name="gids">The glyph ids, in draw order.</param>
    /// <param name="positions">One absolute position per glyph, in points.</param>
    /// <param name="sizePt">The em size.</param>
    /// <param name="rgba">The text colour, 0xRRGGBBAA.</param>
    /// <param name="font">Applies FS-07 §11's font constants, or a deliberate departure from them.</param>
    /// <returns>The surface. The caller disposes it.</returns>
    internal static SKSurface Draw(
        double widthPt,
        double heightPt,
        int dpi,
        ReadOnlySpan<ushort> gids,
        ReadOnlySpan<SKPoint> positions,
        double sizePt,
        uint rgba,
        Action<SKFont> font)
    {
        SKImageInfo info = new(
            (int)Math.Ceiling(widthPt * dpi / 72.0),
            (int)Math.Ceiling(heightPt * dpi / 72.0),
            SKColorType.Rgba8888,
            SKAlphaType.Premul,
            SrgbColorSpace);

        SKSurface surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException("Skia refused the reference surface.");

        try
        {
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(PngRasteriser.PageBackground);
            canvas.Scale(dpi / 72f);

            using var data = SKData.CreateCopy(FaceBytes);
            using var typeface = SKTypeface.FromData(data, 0);
            using SKFont skFont = new(typeface, (float)sizePt);
            font(skFont);

            using SKTextBlobBuilder builder = new();
            SKPositionedRunBuffer run = builder.AllocatePositionedRun(skFont, gids.Length);
            gids.CopyTo(run.Glyphs);
            positions.CopyTo(run.Positions);

            using SKTextBlob blob = builder.Build()
                ?? throw new InvalidOperationException("Skia built no reference blob.");

            using SKPaint paint = new()
            {
                Style = SKPaintStyle.Fill,
                IsAntialias = true,
                Color = new SKColor(
                    (byte)(rgba >> 24),
                    (byte)(rgba >> 16),
                    (byte)(rgba >> 8),
                    (byte)rgba),
            };

            canvas.DrawText(blob, 0f, 0f, paint);
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>FS-07 §11's three <see cref="SKFont"/> constants for the TextRun row.</summary>
    /// <param name="font">The font to configure.</param>
    internal static void Section11Constants(SKFont font)
    {
        font.Hinting = SKFontHinting.None;
        font.Subpixel = true;
        font.Edging = SKFontEdging.Antialias;
    }
}
