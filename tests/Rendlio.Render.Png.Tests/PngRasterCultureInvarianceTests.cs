using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-00 §3 R4, under a hostile ambient culture: neither the geometry nor the refusal sentence FS-07
/// §10.1 owes a user may move with the host machine's number formatting.
/// </summary>
/// <remarks>
/// <para>
/// The hostile culture is a clone of the invariant one carrying a comma decimal separator, a dot group
/// separator and a foreign sign — the same construction and the same reason as
/// <c>Rendlio.Ir.Tests.IrCultureInvarianceTests</c>: the repository builds with
/// <c>InvariantGlobalization=true</c>, so the test host cannot construct <c>de-DE</c>, and a clone is
/// hostile in exactly the way that matters while needing no ICU data. A consumer application without
/// invariant globalization gets such a culture for real, and this is a library — it never chooses the
/// culture it runs under.
/// </para>
/// <para>
/// <b>What this actually guards.</b> Every message this front formats passes
/// <see cref="CultureInfo.InvariantCulture"/> explicitly today. That argument is one keystroke from
/// being dropped, and dropping it is invisible on a machine whose culture is already invariant —
/// which is every machine in this project's own gates. So the argument is held from the outside, by
/// running the refusal under a culture that would print <c>!1</c> where FS-10 §4's exit-3 contract
/// needs <c>-1</c>.
/// </para>
/// </remarks>
public sealed class PngRasterCultureInvarianceTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(95)]
    [InlineData(601)]
    [InlineData(1200)]
    [InlineData(int.MinValue)]
    public void The_refusal_sentence_is_the_same_one_under_a_hostile_culture(int dpi)
    {
        // Compared against the sentence the invariant culture produces rather than against a literal:
        // the claim is that the ambient culture cannot change it, and a literal would have to be
        // re-typed every time the wording improved.
        string invariant = PngGeometry.ValidateDpi(dpi).Message ?? string.Empty;
        string hostile = InCommaDecimalCulture(() => PngGeometry.ValidateDpi(dpi).Message ?? string.Empty);

        Assert.Equal(invariant, hostile);

        // And the two characters the hostile culture would have leaked, named so a failure says which
        // one it was: the negative sign reaches the sentence through the refused value itself.
        Assert.DoesNotContain('!', hostile);
        Assert.DoesNotContain('?', hostile);
        Assert.Contains(dpi.ToString(CultureInfo.InvariantCulture), hostile, StringComparison.Ordinal);
    }

    [Fact]
    public void The_out_of_range_exception_carries_the_invariant_sentence_too()
    {
        // PixelsFor and ScaleFor build their ArgumentOutOfRangeException from ValidateDpi's message,
        // so the same guarantee has to survive the trip. Asserted as containment rather than equality
        // because the framework appends its own "Actual value was …" — which IS culture-sensitive, and
        // is the BCL's sentence rather than this front's.
        string invariant = PngGeometry.ValidateDpi(601).Message ?? string.Empty;

        Assert.NotEmpty(invariant);

        InCommaDecimalCulture(() =>
        {
            ArgumentOutOfRangeException fromPixels = Assert.Throws<ArgumentOutOfRangeException>(
                () => PngGeometry.PixelsFor(200.0, 601));
            ArgumentOutOfRangeException fromScale = Assert.Throws<ArgumentOutOfRangeException>(
                () => PngGeometry.ScaleFor(601));
            ArgumentOutOfRangeException fromRasteriser = Assert.Throws<ArgumentOutOfRangeException>(
                () => PngRasteriser.RasterisePage(new IrPage(200.0, 100.0, []), 601));

            foreach (ArgumentOutOfRangeException failure in new[] { fromPixels, fromScale, fromRasteriser })
            {
                Assert.Contains(invariant, failure.Message, StringComparison.Ordinal);
            }

            return 0;
        });
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(600)]
    public void The_geometry_is_the_same_arithmetic_under_a_hostile_culture(int dpi)
    {
        // FS-07 §10.1's formula reads no culture, and this is the assertion that it stays that way —
        // a page side parsed or formatted through the ambient culture anywhere on this path would move
        // a pixel count, which FS-00 §3 R4 forbids outright.
        (int Width, int Height, float Scale) invariant = (
            PngGeometry.PixelsFor(200.0, dpi),
            PngGeometry.PixelsFor(100.0, dpi),
            PngGeometry.ScaleFor(dpi));

        (int Width, int Height, float Scale) hostile = InCommaDecimalCulture(() => (
            PngGeometry.PixelsFor(200.0, dpi),
            PngGeometry.PixelsFor(100.0, dpi),
            PngGeometry.ScaleFor(dpi)));

        Assert.Equal(invariant, hostile);
    }

    [Fact]
    public void The_fixtures_pages_rasterise_to_the_same_pixels_under_a_hostile_culture()
    {
        // The whole front, end to end, over the committed display list: same surface size, same
        // pixels. This is the one test here that would catch a culture leak anywhere between the
        // geometry and the last drawn op rather than only in a message.
        DocumentIr document = SpecFixtures.DpiScalingInput();

        foreach (IrPage page in document.Pages)
        {
            SKColor[] invariant = Pixels(page);
            SKColor[] hostile = InCommaDecimalCulture(() => Pixels(page));

            Assert.Equal(invariant.Length, hostile.Length);
            Assert.Equal(invariant, hostile);
        }
    }

    [Fact]
    public void The_fixtures_pages_encode_to_the_same_bytes_under_a_hostile_culture()
    {
        // The test above stops at the pixels, which was the whole of this front until FS-07 §10.3's
        // encode landed. The encode is a second surface for a culture to leak through and it is the
        // one whose output ships: PngEncoding formats a width, a height and a zlib level into its
        // two refusal sentences, each with an explicit InvariantCulture that is one keystroke from
        // being dropped, and §10.3's byte-stability claim is about the bytes rather than the pixels.
        //
        // Compared invariant-against-hostile rather than against the digests Fs07PngEncodingTests
        // pins: the claim here is that the ambient culture cannot move the bytes, and re-typing two
        // constants that already live one file away would only couple this test to a SkiaSharp bump
        // it has no opinion about.
        DocumentIr document = SpecFixtures.DeterministicEncodeDocument();

        foreach (IrPage page in document.Pages)
        {
            byte[] invariant = Encoded(page);
            byte[] hostile = InCommaDecimalCulture(() => Encoded(page));

            Assert.Equal(invariant.Length, hostile.Length);
            Assert.True(
                invariant.AsSpan().SequenceEqual(hostile),
                "the encoded page differs under a comma-decimal culture, which FS-00 §3 R4 forbids.");
        }
    }

    private static byte[] Encoded(IrPage page)
    {
        // 144 dpi, the resolution Fs07PngEncodingTests takes its pins at, so a leak this catches is
        // a leak in the encode those pins describe.
        using SKSurface surface = PngRasteriser.RasterisePage(page, 144);

        return PngEncoding.Encode(surface);
    }

    [Fact]
    public void A_page_of_text_rasterises_to_the_same_pixels_under_a_hostile_culture()
    {
        // The §11 TextRun row adds a path the test above cannot reach: an SKFont built at a size
        // read off the op, and one SKPoint per glyph narrowed from a resolved position. None of
        // that formats a number today — which is exactly why it is worth a guard, since a size or
        // a coordinate that started going through a string on this path would move glyphs on a
        // German host and nowhere else.
        IrPage page = SpecFixtures.TextPlacementInput().Pages[0];

        SKColor[] invariant = Pixels(page, new CarlitoFaceSource());
        SKColor[] hostile = InCommaDecimalCulture(() => Pixels(page, new CarlitoFaceSource()));

        Assert.Equal(invariant.Length, hostile.Length);
        Assert.Equal(invariant, hostile);

        // Firing control: the page drew something. Two blank pages agree under any culture.
        Assert.Contains(invariant, pixel => pixel != PngRasteriser.PageBackground);
    }

    private static SKColor[] Pixels(IrPage page)
    {
        using RasterisedPage raster = new(page, 96);
        return Read(raster);
    }

    private static SKColor[] Pixels(IrPage page, IFontFaceSource faces)
    {
        using RasterisedPage raster = new(page, 96, faces);
        return Read(raster);
    }

    private static SKColor[] Read(RasterisedPage raster)
    {

        var pixels = new SKColor[raster.Width * raster.Height];
        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                pixels[(y * raster.Width) + x] = raster.At(x, y);
            }
        }

        return pixels;
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body returns.</typeparam>
    /// <param name="body">The code to run under the hostile culture.</param>
    /// <returns>Whatever <paramref name="body"/> returned.</returns>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile these tests become no-ops.
            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
            Assert.Equal("!2,5", (-2.5).ToString(CultureInfo.CurrentCulture));

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
