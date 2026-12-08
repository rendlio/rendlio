using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// <see cref="JpegDecoder"/> against <see cref="SKCodec"/> over the committed case corpus —
/// the outside oracle for FS-07 §6 row 2's decode, and the measurement behind FS-07 §11's
/// statement about chroma upsampling.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the differential lives here and not beside the decoder.</b>
/// <c>tests/Rendlio.Ir.Tests</c> pins what can be worked out on paper — a DC-only block's one
/// sample value, the four-component inversion's arithmetic — and nothing there references
/// SkiaSharp, which FS-07 §1 and FS-00 §4 both want to stay true. This assembly already carries
/// the reference for the raster back-end's own reasons, so the comparison against somebody else's
/// libjpeg-turbo is sited where the dependency already is.
/// </para>
/// <para>
/// <b>What "agrees" means, and where it stops.</b> Two conforming decoders differ by up to a count
/// on any sample: T.81 Annex A specifies the inverse DCT as a real-valued transform and admits any
/// implementation inside §A.3.3's accuracy limits. Six of the twelve cases meet that, including
/// the Adobe CMYK one — which is what says row 2's four-component arm is right rather than merely
/// self-consistent. <see cref="Cases"/> carries the other six and the measured reason each is
/// allowed more: YCCK rounds twice, and the four subsampled colour cases are where this
/// decoder's chroma <em>replication</em> parts company with libjpeg's triangle filter.
/// </para>
/// <para>
/// <b>The control is in the corpus rather than in an argument.</b>
/// <c>baseline-420-flat-chroma.jpg</c> is 4:2:0, 32 × 32, quality 90 — the same encoder run and
/// the same MCU grid as <c>baseline-420-colour.jpg</c> — and its chroma planes are constant. It
/// agrees within one count, so the divergence on its varying-chroma sibling is in the chroma
/// reconstruction and not in the transform, the Huffman decode or the MCU walk, all of which the
/// two files share.
/// <see cref="Subsampling_is_the_only_thing_the_two_decoders_disagree_about"/> asserts that pair
/// rather than describing it.
/// </para>
/// </remarks>
public sealed class JpegDecoderDifferentialTests
{
    /// <summary>FS-12 §11.2's registry value, which both decoders are asked for the whole image at.</summary>
    private const long MaxPixels = 100_000_000L;

    /// <summary>What two conforming inverse DCTs may differ by on one pixel sample.</summary>
    private const int TransformTolerance = 1;

    /// <summary>
    /// Every case, with the largest per-channel difference from <see cref="SKCodec"/> it is
    /// allowed — each one the value measured on 2026-12-04 against SkiaSharp's libjpeg-turbo, not
    /// a budget.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>1 — the ordinary case, and six of the twelve reach it.</b> T.81 Annex A specifies the inverse
    /// transform as a real-valued one and admits any implementation inside §A.3.3's accuracy
    /// limits, so two conforming decoders differ by up to a count on any sample and by no more.
    /// Everything with no chroma to reconstruct is here: 4:4:4, both greyscale frames, the Adobe
    /// RGB frame, the Adobe CMYK frame, and the 4:2:0 frame whose chroma planes are constant.
    /// </para>
    /// <para>
    /// <b>2 — YCCK, because its arithmetic rounds twice.</b> The four-component path with
    /// <c>transform = 2</c> goes through the YCbCr inverse (one fixed-point rounding, where this
    /// decoder's 16-bit coefficients and libjpeg's need not land on the same side of a half) and
    /// then through <c>c × k / 255</c> (a second, where this decoder rounds half up and Skia's
    /// swizzle rounds to nearest). One sample of the 768 reaches 2; the <c>transform = 0</c>
    /// sibling, which takes only the second rounding, stays at 1.
    /// </para>
    /// <para>
    /// <b>7 and 20 — the chroma upsampling choice, and nothing else.</b>
    /// <see cref="JpegDecoder"/> replicates a subsampled chroma sample across the pixels it
    /// covers, which is what T.81's own definition of a subsampled component gives and is a
    /// decision its remarks and FS-07 §11 both state; libjpeg's default is a triangle filter.
    /// On a smooth ramp the two differ by half a chroma step, so the number tracks how steep the
    /// ramp is per pixel rather than anything about the decode: the 32 × 32 and 16 × 16 cases
    /// climb 255 counts over their whole width and reach 7, and <c>baseline-420-odd-size.jpg</c>
    /// climbs the same 255 over thirteen pixels and reaches 20. Both are far above what a
    /// photograph's chroma would produce and are the worst case on purpose.
    /// </para>
    /// <para>
    /// These are ceilings rather than expectations because their job is to stop some
    /// <em>other</em> divergence — a wrong MCU order, a dropped restart, a sign-extension defect —
    /// from hiding inside the upsampling difference. The control below is what says the difference
    /// really is the upsampling.
    /// </para>
    /// </remarks>
    public static TheoryData<string, int> Cases => new()
    {
        { "adobe-cmyk.jpg", TransformTolerance },
        { "adobe-rgb-444.jpg", TransformTolerance },
        { "baseline-420-flat-chroma.jpg", TransformTolerance },
        { "baseline-444-colour.jpg", TransformTolerance },
        { "baseline-grey.jpg", TransformTolerance },
        { "progressive-grey.jpg", TransformTolerance },
        { "ycck-adobe.jpg", 2 },
        { "baseline-420-colour.jpg", 7 },
        { "baseline-422-colour.jpg", 7 },
        { "progressive-420-colour.jpg", 7 },
        { "restart-420-colour.jpg", 7 },
        { "baseline-420-odd-size.jpg", 20 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_case_agrees_with_libjpeg_as_closely_as_its_chroma_reconstruction_allows(
        string name,
        int ceiling)
    {
        Comparison comparison = Compare(name);

        Assert.Equal(comparison.SkiaWidth, comparison.Width);
        Assert.Equal(comparison.SkiaHeight, comparison.Height);
        Assert.True(
            comparison.MaxDifference <= ceiling,
            $"'{name}' differs from SKCodec by {comparison.MaxDifference} counts at most, above the "
                + $"{ceiling} measured for it. If this case's ceiling is 1 or 2 the difference is "
                + "arithmetic and the Huffman decode, the MCU order, the colour transform or the "
                + "four-component inversion is where to look; if it is higher the difference was "
                + "chroma upsampling and is now something else besides — the flat-chroma control "
                + "says which half.");
    }

    [Fact]
    public void Subsampling_is_the_only_thing_the_two_decoders_disagree_about()
    {
        // The control, and the reason the ceiling above is not a licence. Both files are 4:2:0, 16
        // x 16, quality 90, written by the same encoder in the same run; the only difference is
        // that one carries constant chroma planes. If the divergence came from the transform, the
        // entropy decode or the MCU walk, it would be in both.
        Comparison flat = Compare("baseline-420-flat-chroma.jpg");
        Comparison varying = Compare("baseline-420-colour.jpg");

        Assert.True(
            flat.MaxDifference <= TransformTolerance,
            $"the flat-chroma 4:2:0 control differs by {flat.MaxDifference} counts, so the divergence "
                + "on its varying-chroma sibling is no longer attributable to upsampling alone and "
                + "the ceiling this suite states is measuring the wrong thing.");
        Assert.True(
            varying.MaxDifference > TransformTolerance,
            "the varying-chroma 4:2:0 case now agrees with libjpeg within a count, which would mean "
                + "this decoder has acquired an interpolating upsampler. That is a change FS-07 §11 "
                + "states the opposite of — re-read it before widening this test.");
    }

    [Fact]
    public void The_payload_the_raster_back_end_draws_decodes_identically_under_both_decoders()
    {
        // The load-bearing measurement behind RE-1249's back-end swap. FS-07 §11's `Image` row used
        // SKCodec for a `jpeg` payload until this change; `PNG/image-resample`'s own JPEG is the
        // only one any committed fixture draws, and it is a 32 x 32 single-component baseline frame
        // — no chroma to reconstruct, so the two decoders produce the same bytes and the fixture's
        // cross-platform surface digests did not move when the decoder underneath them did. A
        // future fixture carrying a subsampled colour JPEG would move them, and this is where that
        // would first be seen.
        DocumentIr document = IrJson.ReadUtf8(SpecFixtures.ReadAllBytes("PNG/image-resample/input.ir.json"));
        byte[] payload = Assert.Single(document.Images, image => image.Codec == "jpeg").Bytes;

        DecodedImage mine = JpegDecoder.Decode(payload, MaxPixels);
        byte[] theirs = SkiaRgb(payload, out int width, out int height);

        Assert.Equal(width, mine.Width);
        Assert.Equal(height, mine.Height);
        Assert.Equal(theirs, mine.Rgb);
    }

    [Fact]
    public void Every_committed_case_has_a_row_in_the_ceiling_table()
    {
        // The corpus is read from disk rather than listed, so a thirteenth case committed without
        // a row here fails instead of going unchecked — the mirror of the seeds README's rule, and
        // the reason the two TheoryData above can be plain lists.
        string[] committed =
        [
            .. Directory
                .EnumerateFiles(SpecFixtures.RepositoryPath("spec/jpeg-cases"), "*.jpg")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        string[] covered = [.. Cases.Select(row => (string)row[0]!).Order(StringComparer.Ordinal)];

        Assert.Equal(committed, covered);
    }

    /// <summary>One case decoded both ways, reduced to the numbers the assertions read.</summary>
    /// <param name="Width">What <see cref="JpegDecoder"/> made of the frame's extent.</param>
    /// <param name="Height">Likewise.</param>
    /// <param name="SkiaWidth">What <see cref="SKCodec"/> made of it.</param>
    /// <param name="SkiaHeight">Likewise.</param>
    /// <param name="MaxDifference">The largest absolute per-channel difference over the raster.</param>
    private sealed record Comparison(int Width, int Height, int SkiaWidth, int SkiaHeight, int MaxDifference);

    /// <summary>Decodes one case through both decoders and measures the gap.</summary>
    /// <param name="name">The file name under <c>spec/jpeg-cases/</c>.</param>
    /// <returns>The comparison.</returns>
    private static Comparison Compare(string name)
    {
        byte[] jpeg = File.ReadAllBytes(SpecFixtures.RepositoryPath("spec/jpeg-cases/" + name));

        DecodedImage mine = JpegDecoder.Decode(jpeg, MaxPixels);
        byte[] theirs = SkiaRgb(jpeg, out int width, out int height);

        // A size disagreement is MAXIMAL disagreement, not none. Skipping the loop and returning
        // zero would report the strongest possible agreement for the case where the two decoders
        // agree least — and `Subsampling_is_the_only_thing_the_two_decoders_disagree_about` reads
        // this figure without asserting the dimensions, so its flat-chroma half would pass
        // vacuously on a decoder that had started producing the wrong extent.
        if (mine.Rgb.Length != theirs.Length)
        {
            return new Comparison(mine.Width, mine.Height, width, height, int.MaxValue);
        }

        int maximum = 0;
        for (int index = 0; index < theirs.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(mine.Rgb[index] - theirs[index]));
        }

        return new Comparison(mine.Width, mine.Height, width, height, maximum);
    }

    /// <summary>Decodes through <see cref="SKCodec"/> into the same three-bytes-a-pixel layout.</summary>
    /// <param name="jpeg">The encoded image.</param>
    /// <param name="width">The codec's own width.</param>
    /// <param name="height">The codec's own height.</param>
    /// <returns>The cases, RGB, row-major.</returns>
    /// <remarks>
    /// The alpha channel <see cref="SKColorType.Rgba8888"/> forces is dropped rather than compared:
    /// no process T.81 defines carries one, <see cref="DecodedImage"/> reports none for a JPEG, and
    /// Skia fills it with 255. The colour space is left null so skcms performs no transform — this
    /// comparison is about two entropy decoders and two inverse DCTs, and a colour-managed reference
    /// would be measuring a third thing.
    /// </remarks>
    private static byte[] SkiaRgb(byte[] jpeg, out int width, out int height)
    {
        using var data = SKData.CreateCopy(jpeg);
        using SKCodec codec = SKCodec.Create(data)
            ?? throw new InvalidOperationException("SKCodec did not recognise the file.");

        width = codec.Info.Width;
        height = codec.Info.Height;

        SKImageInfo info = new(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using SKBitmap bitmap = new(info);
        SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new InvalidOperationException("SKCodec refused the file: " + result);
        }

        ReadOnlySpan<byte> pixels = bitmap.GetPixelSpan();
        byte[] rgb = new byte[width * height * 3];
        for (int index = 0; index < width * height; index++)
        {
            rgb[index * 3] = pixels[index * 4];
            rgb[(index * 3) + 1] = pixels[(index * 4) + 1];
            rgb[(index * 3) + 2] = pixels[(index * 4) + 2];
        }

        return rgb;
    }
}
