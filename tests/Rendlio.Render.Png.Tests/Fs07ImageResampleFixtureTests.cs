using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07's Fixtures row for <c>PNG/image-resample</c>: the committed display list's two pages at
/// 96, 150 and 300 dpi, each raw surface and §10.3 encode hashed to <b>one table both platforms
/// assert against</b>, plus the two properties the pages were laid out to make measurable — one
/// payload drawn twice is one decode and one picture, and a payload drawn at exactly its own pixel
/// size is a copy.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this fixture is pinned at all.</b> FS-07 §8's acceptance has a deterministic emission
/// "emitted on linux-x64 and win-x64 … and cross-compared", and §11's <c>Image</c> row is the
/// third place a platform could get into the page's bytes: the first was the encoder
/// (<c>PNG/deterministic-encode</c>), the second the glyph scalers (<c>PNG/text-placement</c>,
/// OPEN-14), and this row's resample would have been the third had it stayed
/// <c>SKCubicResampler.Mitchell</c> — Skia's float sampling stages dispatch by CPU feature. The
/// filter is first-party for exactly that reason, and these digests are what turns that argument
/// into a measurement.
/// </para>
/// <para>
/// <b>Two pages, and the split is still diagnostic though both halves are now first-party.</b>
/// Page 1's payloads go through <c>Rendlio.Ir.PngDecoder</c> and this front's own resampler. Page
/// 2's is a DCT stream, and its decode was <see cref="SKCodec"/>'s until RE-1249 because nothing in
/// this tree decoded one; <c>Rendlio.Ir.JpegDecoder</c> decodes it now, for FS-07 §6 row 2's
/// four-component transcode and for §11's row. A divergence between the two platforms still says
/// which half it is in before anyone opens a debugger — what it no longer says is "and that half is
/// the vendor's". The JPEG is built so that this half is exact: every 8 × 8 block is uniform, so
/// each is DC-only and its samples are <c>DC/8 + 128</c> with nothing left for an inverse DCT to
/// round, which is also why the digests below did not move when the decoder under them did
/// (<c>JpegDecoderDifferentialTests</c> asserts byte equality on this payload specifically).
/// </para>
/// <para>
/// <b>Not an oracle.</b> Nothing outside this repository knows what this display list should
/// rasterise to. They are change detectors for the two things FS-07 §8 forbids — bytes moving
/// without a commit, and bytes that depend on the platform. A SkiaSharp bump, a resampler edit or a
/// fixture edit moves them and is expected to: whoever takes it replaces the constants <b>and the
/// table in the fixture's README</b> together (a test below holds the two in step) and re-runs the
/// Linux leg before believing either. A move that is red on one platform only is not a stale pin.
/// </para>
/// </remarks>
public sealed class Fs07ImageResampleFixtureTests
{
    /// <summary>The page size the README states and the fixture carries.</summary>
    private const double WidthPt = 96.0;

    private const double HeightPt = 72.0;

    /// <summary>The payload ids the README's table gives the three payloads.</summary>
    private const int AlphaQuad = 0;

    private const int Gradient = 1;

    private const int Jpeg = 2;

    /// <summary>
    /// The committed pages at each pinned resolution: SHA-256 of the raw <c>Rgba8888</c> surface,
    /// and the length and SHA-256 of its §10.3 encode. <b>One table, both platforms.</b>
    /// </summary>
    private static readonly (int Page, int Dpi, string RasterDigest, int EncodedLength, string EncodedDigest)[] Pinned =
    [
        (0, 96, "c4c7f7d4b9519af709059e9e1116bd10d8140805183390330870505a31dcb672", 1849, "970553c84f155bde19ef96db9271a8077adc5ee804f14b9f8501b6f0f606d845"),
        (0, 150, "2b0ba35dfa247d21b38baa1f9b30a0b53b61769b7e4f8545ce1877483ff818fc", 5605, "bc21b62c3dadddd043b1a93a7bc35f043753332ecfbda10e68893a6248d488a2"),
        (0, 300, "b28b1a74dbce61534f7b6f6c64b08bab342f9762421a01da964872a4ed6dedb6", 15807, "5ba329a3aa99dc66dd418e25ad9173ab9a48cb4adc67cdf56f308e59e56233f7"),
        (1, 96, "43698125cef770af71ce14abede645f0f1f807be6cd35c55283f263cb7f0a7b9", 509, "a7312237e662a75f9f48557572a94279d9b435b4140907934c6b85f26c89bb67"),
        (1, 150, "3576033317c4325f6a6dae0e8f41c552158aedc1bcd21ef32a91892451a615fe", 945, "4870536700a56f5ecc1ead00822f23b0f0fde301e247054e7df1f15b61e0f774"),
        (1, 300, "93b1a4d799c51f208a2c2f2f94d7bf8ceeb868e83cb4c2c4b5c552f149280af0", 1999, "9a35b940bdc3153ed944c0b633795c0fb2c3258d4be6b9be4253ac04e17ff215"),
    ];

    /// <summary>The sixteen grey levels the JPEG's sixteen blocks carry, in raster-block order.</summary>
    /// <remarks>
    /// Transcribed from the fixture's README rather than computed from the block index, so the
    /// arithmetic that produced the payload and the arithmetic that checks it are not the same
    /// expression. A test below holds the README's own list to this one.
    /// </remarks>
    private static readonly byte[] JpegLevels =
        [8, 24, 40, 56, 72, 88, 104, 120, 136, 152, 168, 184, 200, 216, 232, 248];

    [Fact]
    public void The_committed_document_is_the_two_pages_its_README_describes()
    {
        // The input contract this suite's every other assertion rests on. The kind-wide checks —
        // valid IR, its own canonical form, LF and no BOM — are
        // tests/Rendlio.Ir.Tests/EmitterFixtureInputTests', which discovers this file by name; what
        // is here is the shape the pixel assertions below index into.
        DocumentIr document = SpecFixtures.ImageResampleDocument();

        Assert.Equal(2, document.Pages.Count);
        Assert.All(
            document.Pages,
            page =>
            {
                Assert.Equal(WidthPt, page.WidthPt);
                Assert.Equal(HeightPt, page.HeightPt);
            });

        Assert.Empty(document.Fonts);
        Assert.Equal(3, document.Images.Count);
        Assert.Equal(["png", "png", "jpeg"], document.Images.Select(image => image.Codec));

        // Every payload's declared digest is the digest of its own bytes. A fixture that lied about
        // one would still decode, and every pin below would still hold — and the README's
        // provenance would be describing a file that is not there.
        Assert.All(
            document.Images,
            image => Assert.Equal(Sha256(image.Bytes), image.Sha256));

        // Page 1: the background, the first backdrop, the two PNG payloads, the second backdrop and
        // the repeat. Page 2: the background and the JPEG twice.
        Assert.Equal(
            [AlphaQuad, Gradient, AlphaQuad],
            document.Pages[0].Ops.OfType<IrImageOp>().Select(op => op.ImageId));
        Assert.Equal(
            [Jpeg, Jpeg],
            document.Pages[1].Ops.OfType<IrImageOp>().Select(op => op.ImageId));

        // The two draws of payload 0 are the same size and 36 pt apart, which is what makes the
        // repeat comparison below exact at every pinned resolution.
        IrImageOp[] repeats = [.. document.Pages[0].Ops.OfType<IrImageOp>().Where(op => op.ImageId == AlphaQuad)];
        Assert.Equal(2, repeats.Length);
        Assert.Equal(repeats[0].Rect.W, repeats[1].Rect.W);
        Assert.Equal(repeats[0].Rect.H, repeats[1].Rect.H);
        Assert.Equal(repeats[0].Rect.X, repeats[1].Rect.X);
        Assert.Equal(36.0, repeats[1].Rect.Y - repeats[0].Rect.Y);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void Every_payload_of_the_committed_pages_is_drawn(int dpi)
    {
        // The control that keeps every digest below from being satisfiable by a pair of blank
        // pages: five ops across two pages, every one of them drawn, and no fallback recorded.
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        PngImageTable images = new(document.Images);

        foreach (IrPage page in document.Pages)
        {
            using SKSurface surface = PngRasteriser.RasterisePage(
                page,
                dpi,
                new CarlitoFaceSource(),
                images);
            Assert.NotNull(surface);
        }

        Assert.Equal(5, images.Outcomes.Count);
        Assert.All(images.Outcomes, outcome => Assert.Null(outcome.Fallback));
    }

    [Fact]
    public void The_pages_rasterise_and_encode_to_the_bytes_both_platforms_assert_against()
    {
        // FS-07 §8's cross-compare for an image-bearing page: one table of constants the win-x64
        // run and the linux-x64 run each assert against, never against each other. The three
        // resolutions are three different questions — at 96 dpi page 2's payload lands at exactly
        // 1:1 and takes the resampler's copy path, at 150 the scale is 25/12 and every edge goes
        // through an inexact multiply, and at 300 the payload is upscaled more than three times —
        // so a divergence that only one of them can show has somewhere to appear.
        List<string> moved = [];
        foreach ((int index, int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            (string raster, byte[] encoded) = Digests(index, dpi);
            string encodedSha = Sha256(encoded);

            if (!string.Equals(raster, rasterDigest, StringComparison.Ordinal)
                || encoded.Length != encodedLength
                || !string.Equals(encodedSha, encodedDigest, StringComparison.Ordinal))
            {
                moved.Add(FormattableString.Invariant(
                    $"({index}, {dpi}, \"{raster}\", {encoded.Length}, \"{encodedSha}\"),"));
            }
        }

        Assert.True(
            moved.Count == 0,
            "PNG/image-resample's pinned raster moved. A deliberate change — the fixture, the "
            + "Mitchell resampler, the PNG decoder, the encoder options, or a SkiaSharp bump — "
            + "replaces the whole Pinned table below AND the table in the fixture's README, and the "
            + "Linux leg (tools/linux-gate/linux-gate.ps1 engine) re-runs before it is believed. A "
            + "move that is red on ONE platform only is not a stale pin: it is the determinism "
            + "claim FS-07 §11's image row rests on, and it is reported with both digests rather "
            + "than tolerated.\n"
            + string.Join("\n", moved));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void The_encoded_pages_carry_no_text_or_timestamp_chunk(int dpi)
    {
        // FS-07 §10.3, over the one page kind that had not been walked for it: an image-bearing
        // one. The chunk list is read rather than the file searched for a four-letter string,
        // because `tEXt` occurs inside compressed IDAT data by chance — Fs07PngEncodingTests'
        // own rule, applied to this fixture.
        for (int index = 0; index < 2; index++)
        {
            (_, byte[] encoded) = Digests(index, dpi);
            IReadOnlyList<string> types = PngChunks.TypesOf(encoded);

            Assert.DoesNotContain("tEXt", types);
            Assert.DoesNotContain("zTXt", types);
            Assert.DoesNotContain("iTXt", types);
            Assert.DoesNotContain("tIME", types);
            Assert.Equal("IHDR", types[0]);
            Assert.Equal("IEND", types[^1]);
        }
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void One_payload_drawn_twice_is_one_decode_and_one_picture(int dpi)
    {
        // §11's "decoded once, cached per imageId", over the committed page rather than over a
        // synthetic one — and the property that makes the cache safe: the second draw is the same
        // picture as the first. The two rects are 36 pt apart, which is a whole number of device
        // pixels at each pinned resolution (48, 75 and 150), so the band comparison is exact.
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        List<long> tracked = [];
        PngImageTable images = new(document.Images) { TrackNativeBytes = tracked.Add };

        using RasterisedPage page = new(
            document.Pages[0],
            dpi,
            new CarlitoFaceSource(),
            images);

        // Two payloads on the page and three ops, so three decodes would be the un-cached count:
        // two registrations and one release is what "once per imageId" looks like from the hook.
        // Each is ImageHeader.PeakDecodeBytes: nine bytes a pixel for the 2 × 2 with alpha, eight for the
        // 4 × 4 without.
        Assert.Equal([36L, 128L, -164L], tracked);

        IrImageOp[] repeats = [.. document.Pages[0].Ops.OfType<IrImageOp>().Where(op => op.ImageId == AlphaQuad)];
        int left = Device(repeats[0].Rect.X, dpi);
        int first = Device(repeats[0].Rect.Y, dpi);
        int second = Device(repeats[1].Rect.Y, dpi);
        int side = Device(repeats[0].Rect.X + repeats[0].Rect.W, dpi) - left;

        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                Assert.Equal(page.At(left + x, first + y), page.At(left + x, second + y));
            }
        }

        // A firing control: the band is not two identical blank squares, and the payload's own
        // transparent quadrant really is the backdrop showing through.
        Assert.NotEqual(page.At(left, first), page.At(left + side - 1, first + side - 1));
    }

    [Fact]
    public void The_payload_drawn_at_its_own_pixel_size_is_a_copy_of_its_samples()
    {
        // Page 2 at 96 dpi: 24 pt is 32 device pixels and the JPEG is 32 × 32, so the draw is the
        // resampler's identity case. The kernel is approximating — its unit-scale taps are
        // [1/18, 8/9, 1/18] — so a resampler that filtered anyway would blur the block boundaries
        // and every probe one pixel inside a boundary would be a blend of two levels.
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        PngImageTable images = new(document.Images);

        using RasterisedPage page = new(
            document.Pages[1],
            96,
            new CarlitoFaceSource(),
            images);

        IrImageOp op = document.Pages[1].Ops.OfType<IrImageOp>().First();
        int left = Device(op.Rect.X, 96);
        int top = Device(op.Rect.Y, 96);
        Assert.Equal(32, Device(op.Rect.X + op.Rect.W, 96) - left);

        for (int block = 0; block < JpegLevels.Length; block++)
        {
            byte level = JpegLevels[block];
            int blockLeft = left + ((block % 4) * 8);
            int blockTop = top + ((block / 4) * 8);

            // Every pixel of the block, corners included: a copy is the only thing that makes the
            // sample on a block boundary its own block's level rather than a blend with its
            // neighbour's.
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    Assert.Equal(
                        new SKColor(level, level, level, byte.MaxValue),
                        page.At(blockLeft + x, blockTop + y));
                }
            }
        }
    }

    [Fact]
    public void The_minified_draw_keeps_the_payloads_own_range()
    {
        // The second op on page 2 is 12 pt — 16 device pixels at 96 dpi, from a 32 px payload — so
        // it is the minification half of §11's row, filtered by the same kernel over a wider
        // support and with no mip chain. The claim is not a per-pixel oracle: it is that the
        // sixteen levels are still there, darkest block to lightest, which a filter that aliased
        // instead of averaging would break by dropping whole blocks.
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        PngImageTable images = new(document.Images);

        using RasterisedPage page = new(
            document.Pages[1],
            96,
            new CarlitoFaceSource(),
            images);

        IrImageOp op = document.Pages[1].Ops.OfType<IrImageOp>().Last();
        int left = Device(op.Rect.X, 96);
        int top = Device(op.Rect.Y, 96);
        Assert.Equal(16, Device(op.Rect.X + op.Rect.W, 96) - left);

        // Each source block covers four destination pixels, so a probe at a block's own centre is
        // the level it carries to within the filter's own transition band. Monotone along the
        // diagonal of blocks, which is how the payload's raster order runs.
        byte previous = 0;
        for (int block = 0; block < 4; block++)
        {
            byte sampled = page.At(left + (block * 4) + 2, top + (block * 4) + 2).Red;
            Assert.True(
                sampled > previous,
                FormattableString.Invariant($"block {block} sampled {sampled} after {previous}"));
            previous = sampled;
        }

        Assert.InRange(page.At(left + 1, top + 1).Red, 0, JpegLevels[0] + 24);
        Assert.InRange(page.At(left + 14, top + 14).Red, JpegLevels[^1] - 24, 255);
    }

    [Fact]
    public void A_transparent_sample_leaves_the_backdrop_and_a_translucent_one_blends_over_it()
    {
        // FS-07 §5's alpha through an image, over the committed page: the payload's fourth quadrant
        // is fully transparent and its third is blue at half alpha, and both sit over a `fillRect`
        // the display list paints first. The exact bytes are the pins' business; what is here is
        // that the two quadrants differ from each other and from the payload's opaque half, which
        // is what a rasteriser that dropped the alpha byte or premultiplied twice would lose.
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        PngImageTable images = new(document.Images);

        using RasterisedPage page = new(
            document.Pages[0],
            96,
            new CarlitoFaceSource(),
            images);

        IrImageOp op = document.Pages[0].Ops.OfType<IrImageOp>().First();
        int left = Device(op.Rect.X, 96);
        int top = Device(op.Rect.Y, 96);

        // The backdrop the display list paints under this op, read off the fixture rather than
        // retyped: the fillRect immediately before it covers the same rectangle.
        IrFillRectOp backdrop = document.Pages[0].Ops.OfType<IrFillRectOp>().Last(
            fill => fill.Rect == op.Rect);
        SKColor amber = new(
            (byte)(backdrop.Rgba >> 24),
            (byte)(backdrop.Rgba >> 16),
            (byte)(backdrop.Rgba >> 8),
            (byte)backdrop.Rgba);

        SKColor opaque = page.At(left + 4, top + 4);
        SKColor transparent = page.At(left + 27, top + 27);
        SKColor translucent = page.At(left + 4, top + 27);

        Assert.Equal(amber, transparent);
        Assert.NotEqual(amber, opaque);
        Assert.NotEqual(amber, translucent);
        Assert.NotEqual(opaque, translucent);

        // Every pixel of the composited region is opaque: the surface is prefilled white and the
        // backdrop is opaque, so nothing an image does to it may leave a hole (FS-07 §10.2).
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Assert.Equal(byte.MaxValue, page.At(left + x, top + y).Alpha);
            }
        }
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void The_pages_rasterise_to_the_same_pixels_twice(int dpi)
    {
        // Byte-stability in the sense this front owns (FS-00 §3 R4): nothing carried between two
        // rasterisations changes the second. The same-process half of the claim the pins make
        // across platforms, and the half that catches a decode cache or a filter table that
        // outlived its page.
        DocumentIr document = SpecFixtures.ImageResampleDocument();

        for (int index = 0; index < document.Pages.Count; index++)
        {
            (string first, byte[] firstEncoded) = Digests(index, dpi);
            (string second, byte[] secondEncoded) = Digests(index, dpi);

            Assert.Equal(first, second);
            Assert.Equal(firstEncoded, secondEncoded);
        }
    }

    [Fact]
    public void The_fixtures_readme_quotes_the_same_pins_this_suite_asserts()
    {
        // The README carries the pinned table as prose, a second copy of Pinned that nothing else
        // keeps in step: whoever re-blesses the constants leaves the prose describing bytes that no
        // longer exist. A reader of the fixture meets the prose first, so it is asserted against
        // the constants — one row at a time, with all four values on the line, so a row that
        // matched three of them and drifted on the fourth still reds.
        string readme = SpecFixtures.ReadText(SpecFixtures.ImageResampleReadme);

        foreach ((int index, int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            string row = Assert.Single(
                readme.Split('\n'),
                line => line.StartsWith(
                    FormattableString.Invariant($"| {index + 1} | {dpi} |"),
                    StringComparison.Ordinal));

            Assert.Contains(rasterDigest, row, StringComparison.Ordinal);
            Assert.Contains(encodedDigest, row, StringComparison.Ordinal);
            Assert.Contains(
                encodedLength.ToString("N0", CultureInfo.InvariantCulture),
                row,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_readme_lists_the_grey_levels_this_suite_transcribed()
    {
        // The other prose copy: the JPEG's sixteen block levels, which the payload's own hand
        // assembly produced and which this suite checks the decode against. Edit either and both
        // red; without this the README could be edited to whatever a wrong decode produced.
        string readme = SpecFixtures.ReadText(SpecFixtures.ImageResampleReadme);

        for (int block = 0; block < JpegLevels.Length; block++)
        {
            // The block index is spelled `b0`..`b15` in the README rather than as a bare number, so
            // a row of that table cannot be mistaken for a row of the pinned one above — whose
            // first cell is a page number.
            string row = Assert.Single(
                readme.Split('\n'),
                line => line.StartsWith(
                    FormattableString.Invariant($"| b{block} |"),
                    StringComparison.Ordinal));

            Assert.Contains(
                FormattableString.Invariant($"| {JpegLevels[block]} |"),
                row,
                StringComparison.Ordinal);
        }
    }

    /// <summary>One device coordinate, by OPEN-24's rule in force.</summary>
    /// <param name="valuePt">The coordinate in points.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The whole device pixel.</returns>
    /// <remarks>
    /// Every rect edge in this fixture is a multiple of 12 pt, which is a whole device pixel at 96,
    /// 150 and 300 alike, so this rounding is exact here and no assertion above depends on which
    /// way a half landed. The rule itself is <c>Fs07ImageRowTests</c>'.
    /// </remarks>
    private static int Device(double valuePt, int dpi) =>
        (int)Math.Round(valuePt * dpi / 72.0, MidpointRounding.ToEven);

    /// <summary>The raw-surface digest and the §10.3 encode of one committed page.</summary>
    /// <param name="index">The page, 0-based.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The digest and the encoded file.</returns>
    private static (string Raster, byte[] Encoded) Digests(int index, int dpi)
    {
        DocumentIr document = SpecFixtures.ImageResampleDocument();
        PngImageTable images = new(document.Images);

        using SKSurface surface = PngRasteriser.RasterisePage(
            document.Pages[index],
            dpi,
            new CarlitoFaceSource(),
            images);

        using SKPixmap pixels = surface.PeekPixels()
            ?? throw new InvalidOperationException("the rasteriser's surface has no readable pixels.");

        return (Sha256(Raw(pixels)), PngEncoding.Encode(surface));
    }

    /// <summary>A surface's pixels as one buffer, row by row and without its padding.</summary>
    /// <param name="pixels">The surface's pixmap.</param>
    /// <returns>Exactly <c>width × height × 4</c> bytes.</returns>
    /// <remarks>
    /// The row stride can exceed the row's own bytes, and hashing the padding would pin
    /// whatever the allocator left in it. <c>Fs07TextPlacementFixtureTests</c> reads a surface the
    /// same way and for the same reason.
    /// </remarks>
    private static byte[] Raw(SKPixmap pixels)
    {
        int rowBytes = pixels.Width * 4;
        byte[] raw = new byte[rowBytes * pixels.Height];
        ReadOnlySpan<byte> all = pixels.GetPixelSpan();

        for (int y = 0; y < pixels.Height; y++)
        {
            all.Slice(y * pixels.RowBytes, rowBytes).CopyTo(raw.AsSpan(y * rowBytes));
        }

        return raw;
    }

    /// <summary>Lowercase hex SHA-256, the spelling every pinned digest in this tree uses.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The digest.</returns>
    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
