using Rendlio.Ir;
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

    /// <summary>
    /// Its <c>head.unitsPerEm</c>, transcribed from <c>spec/fixtures/PNG/text-placement/README.md</c>
    /// and <c>tests/Rendlio.Text.Tests/CarlitoTables.cs</c> rather than read off the face, so the em
    /// the <c>glyf</c> reader reads for itself is checked against a copy it did not produce.
    /// </summary>
    internal const int CarlitoUnitsPerEm = 2048;

    private static readonly byte[] Face = File.ReadAllBytes(SpecFixtures.RepositoryPath(CarlitoRegular));

    private readonly List<int> _asked = [];

    /// <summary>The face's bytes, for a test that builds its own typeface over them.</summary>
    internal static ReadOnlySpan<byte> Bytes => Face;

    /// <summary>The font ids this source has been asked for, in order, including repeats.</summary>
    internal IReadOnlyList<int> Asked => _asked;

    /// <summary>
    /// What FS-06 §14 makes this back-end synthesise for the one face, answered for every id.
    /// <see cref="SyntheticStyle.None"/> unless a row sets it, which is what keeps every row
    /// written before RE-1150 measuring the same pixels.
    /// </summary>
    internal SyntheticStyle Synthetic { get; init; }

    /// <inheritdoc/>
    public SyntheticStyle SyntheticStyleOf(int fontId) => Synthetic;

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

/// <summary>
/// An <see cref="IFontFaceSource"/> that answers <em>every</em> id with the one vendored face.
/// </summary>
/// <remarks>
/// For a committed display list whose <c>fonts[]</c> carries more than one entry — <c>zorder</c>
/// declares Carlito at two weights — where what is under test is not the text at all. The seam's
/// contract is one face per id and nothing about their being different faces, so answering them
/// alike draws the page without pretending to a second face this project has no business
/// resolving: FS-07 §11 makes the lookup the Engine's, and <c>FontResolver</c> is what a real run
/// wires in. <see cref="CarlitoFaceSource"/> is still the right source for a row about the lookup
/// itself, because it refuses an id it was not given and that refusal is one of §11's claims.
/// </remarks>
internal sealed class EveryIdCarlitoFaceSource : IFontFaceSource
{
    /// <inheritdoc/>
    public SyntheticStyle SyntheticStyleOf(int fontId) => SyntheticStyle.None;

    /// <inheritdoc/>
    public ReadOnlyMemory<byte> FaceBytes(int fontId) => CarlitoFaceSource.Bytes.ToArray();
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

    /// <inheritdoc/>
    public SyntheticStyle SyntheticStyleOf(int fontId) => SyntheticStyle.None;
}

/// <summary>
/// A page drawn with SkiaSharp directly, against which a rasterised page is compared.
/// </summary>
/// <remarks>
/// <para>
/// The positions handed to <see cref="Draw"/> are always transcribed from a fixture README or from
/// FS-07 §4's formula worked by hand — never taken from <c>GlyphPlacement</c>. That is what makes
/// the comparison an oracle rather than a mirror: a reference built from the same function the
/// rasteriser calls would agree with it however wrong both were.
/// </para>
/// <para>
/// The outline step is <em>not</em> shared with the rasteriser, and that is the other half of the
/// oracle: the rasteriser reads each glyph's outline out of the face's own <c>glyf</c> record
/// (<see cref="TrueTypeFace"/>), while this reference takes it from the platform's scaler through
/// <see cref="SKFont.GetGlyphPath(ushort)"/> — a second, independent decoder of the same bytes.
/// The two agree to the pixel on every glyph these tests draw, on both platforms: for a 2048-unit
/// em the scaler lands on the design grid exactly (FreeType) or within a few binary32 ulps of it
/// (DirectWrite), and RE-937 measured that those ulps move no pixel of these pages.
/// <c>TrueTypeFaceTests</c> makes the same comparison over every glyph of every vendored face.
/// </para>
/// </remarks>
internal static class ReferenceText
{
    /// <summary>
    /// The sRGB colour space, held once for the reason <c>PngRasteriser</c>'s own remarks give:
    /// <c>SKColorSpace.CreateSrgb()</c> hands back a cached instance, so disposing it would tear
    /// down a colour space every other surface in the process is still using.
    /// </summary>
    private static readonly SKColorSpace SrgbColorSpace = SKColorSpace.CreateSrgb();

    /// <summary>Leaves the reference font as constructed — FS-07 §11's row sets nothing on it.</summary>
    /// <param name="font">The font, untouched.</param>
    internal static void Unconfigured(SKFont font)
    {
        // Nothing: the row's SKFont is over the face at the run's size and carries no setting,
        // because an outline is unaffected by every rendering setting the font has.
        _ = font;
    }

    /// <summary>
    /// Draws one run of glyphs at given absolute positions, on a white page, the way FS-07 §11's
    /// TextRun row does — each glyph's outline, translated to its position, through
    /// <see cref="SKCanvas.DrawPath(SKPath, SKPaint)"/> — with the outline taken from the
    /// platform's scaler rather than from the row's own <c>glyf</c> reader.
    /// </summary>
    /// <param name="widthPt">Page width, pt.</param>
    /// <param name="heightPt">Page height, pt.</param>
    /// <param name="dpi">The resolution, applied as FS-07 §10.2's canvas prefix.</param>
    /// <param name="gids">The glyph ids, in draw order.</param>
    /// <param name="positions">One absolute position per glyph, in points.</param>
    /// <param name="sizePt">The em size.</param>
    /// <param name="rgba">The text colour, 0xRRGGBBAA.</param>
    /// <param name="font">
    /// Configures the <see cref="SKFont"/> the outlines are taken from — <see cref="Unconfigured"/>
    /// for the row as specified, or a deliberate departure from it.
    /// </param>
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
        SKSurface surface = Page(widthPt, heightPt, dpi);

        try
        {
            SKCanvas canvas = surface.Canvas;

            using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
            using var typeface = SKTypeface.FromData(data, 0);
            using SKFont skFont = new(typeface, (float)sizePt);
            font(skFont);

            using SKPaint paint = Fill(rgba);
            using SKPath translated = new();

            for (int k = 0; k < gids.Length; k++)
            {
                using SKPath? outline = skFont.GetGlyphPath(gids[k]);
                if (outline is null || outline.IsEmpty)
                {
                    continue;
                }

                outline.Transform(SKMatrix.CreateTranslation(positions[k].X, positions[k].Y), translated);
                canvas.DrawPath(translated, paint);
            }

            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Draws the same run the way FS-07 §11's <em>retired</em> row did — a positioned
    /// <see cref="SKTextBlob"/> of raw gids under <c>Hinting=None</c>, <c>Subpixel=true</c>,
    /// <c>Edging=Antialias</c> — so a test can show the two rows are different pictures.
    /// </summary>
    /// <param name="widthPt">Page width, pt.</param>
    /// <param name="heightPt">Page height, pt.</param>
    /// <param name="dpi">The resolution, applied as FS-07 §10.2's canvas prefix.</param>
    /// <param name="gids">The glyph ids, in draw order.</param>
    /// <param name="positions">One absolute position per glyph, in points.</param>
    /// <param name="sizePt">The em size.</param>
    /// <param name="rgba">The text colour, 0xRRGGBBAA.</param>
    /// <returns>The surface. The caller disposes it.</returns>
    /// <remarks>
    /// This is the route that rasterised the same run to different bytes on win-x64 and linux-x64
    /// (RE-679; FS-07 OPEN-14): the blob hands each glyph to the platform's own scaler. It is kept
    /// only as the firing control for the outline comparison, which would otherwise pass against
    /// any picture of the right glyphs in roughly the right place.
    /// </remarks>
    internal static SKSurface DrawAsBlob(
        double widthPt,
        double heightPt,
        int dpi,
        ReadOnlySpan<ushort> gids,
        ReadOnlySpan<SKPoint> positions,
        double sizePt,
        uint rgba)
    {
        SKSurface surface = Page(widthPt, heightPt, dpi);

        try
        {
            SKCanvas canvas = surface.Canvas;

            using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
            using var typeface = SKTypeface.FromData(data, 0);
            using SKFont skFont = new(typeface, (float)sizePt)
            {
                Hinting = SKFontHinting.None,
                Subpixel = true,
                Edging = SKFontEdging.Antialias,
            };

            using SKTextBlobBuilder builder = new();
            SKPositionedRunBuffer run = builder.AllocatePositionedRun(skFont, gids.Length);
            gids.CopyTo(run.Glyphs);
            positions.CopyTo(run.Positions);

            using SKTextBlob blob = builder.Build()
                ?? throw new InvalidOperationException("Skia built no reference blob.");

            using SKPaint paint = Fill(rgba);
            canvas.DrawText(blob, 0f, 0f, paint);
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>A white page of FS-07 §10.1's dimensions, carrying §10.2's canvas prefix.</summary>
    /// <param name="widthPt">Page width, pt.</param>
    /// <param name="heightPt">Page height, pt.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The surface. The caller disposes it.</returns>
    private static SKSurface Page(double widthPt, double heightPt, int dpi)
    {
        SKImageInfo info = new(
            (int)Math.Ceiling(widthPt * dpi / 72.0),
            (int)Math.Ceiling(heightPt * dpi / 72.0),
            SKColorType.Rgba8888,
            SKAlphaType.Premul,
            SrgbColorSpace);

        SKSurface surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException("Skia refused the reference surface.");

        surface.Canvas.Clear(PngRasteriser.PageBackground);
        surface.Canvas.Scale(dpi / 72f);
        return surface;
    }

    /// <summary>The fill paint FS-07 §11's FillRect and TextRun rows share: antialiased, one colour.</summary>
    /// <param name="rgba">The colour, 0xRRGGBBAA.</param>
    /// <returns>The paint. The caller disposes it.</returns>
    private static SKPaint Fill(uint rgba) => new()
    {
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
        Color = new SKColor(
            (byte)(rgba >> 24),
            (byte)(rgba >> 16),
            (byte)(rgba >> 8),
            (byte)rgba),
    };
}
