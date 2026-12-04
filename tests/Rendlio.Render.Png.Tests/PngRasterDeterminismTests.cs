using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-00 §3 R4: the same input produces the same output. Measured on the pixels of a surface, which
/// is what this front produces — twice in a row, and across the refusals FS-07 §11 leaves as holes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two runs of one process, and deliberately not a pinned digest.</b> The sibling front's
/// <c>Fs07FlateDeterminismTests</c> pins constants read on both platforms, because §8.4's claim is
/// about bytes crossing an OS boundary. That claim for the raster path is FS-07 §10.3's — the encoder
/// options and the byte-stability the CI double-run verifies — and §10.3 is a separate child, so
/// pinning a pixel digest here would pre-empt it and hand that child a constant it never measured.
/// What is this front's, and what a digest would not isolate anyway, is the weaker and more
/// immediately breakable property: that nothing carried between two rasterisations changes the second
/// one.
/// </para>
/// <para>
/// <b>Why that property needs a test at all.</b> <see cref="PngRasteriser"/> allocates two
/// <see cref="SKPaint"/> objects per page rather than per op and mutates them as the ops go by, and it
/// holds the sRGB colour space in a static field. Both are deliberate — the remarks on each say why —
/// and both are the shape of thing that makes run <em>n</em> depend on run <em>n−1</em>.
/// </para>
/// <para>
/// <b>Today nothing in this front can actually break it, and that is measured rather than assumed.</b>
/// The two obvious routes are both closed: the paints are per-call locals, so no op of page <em>n+1</em>
/// can read a field page <em>n</em> wrote; and adding <c>SrgbColorSpace.Dispose()</c> to
/// <c>RasterisePage</c>'s <c>catch</c> — the CA2000-shaped edit that looks like a leak fix — leaves
/// this whole suite green, because <c>SKColorSpace.CreateSrgb()</c> returns SkiaSharp's
/// <c>SKColorSpaceStatic</c> and disposing one is a no-op. So these are <em>forward</em> guards, not
/// live-hazard tests: what they cost is a second rasterisation, and what they buy is that hoisting
/// either paint to a static field, or moving to a colour space SkiaSharp does own, reddens here
/// instead of silently making one page's output depend on the page drawn before it.
/// </para>
/// </remarks>
public sealed class PngRasterDeterminismTests
{
    private const uint Red = 0xE01020FFu;
    private const uint Black = 0x000000FFu;

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    public void The_fixtures_pages_rasterise_to_the_same_pixels_twice(int dpi)
    {
        // Every pixel of both committed pages, not a sample: a difference confined to the region no
        // probe happens to look at is exactly the kind R4 exists to forbid. The two resolutions are
        // the minimum and the default; 300 and 600 are the same claim over sixteen times the pixels
        // and are left to the §10.3 child, which has to read them all anyway.
        DocumentIr document = SpecFixtures.DpiScalingInput();

        foreach (IrPage page in document.Pages)
        {
            AssertPixelIdentical(page, page, dpi);
        }
    }

    [Fact]
    public void A_page_of_every_drawable_op_rasterises_to_the_same_pixels_twice()
    {
        // The fixture's pages are three ops of two kinds, so on their own they leave the paint reuse
        // barely exercised. This page walks every §11 row that draws, and puts the two mutated fields
        // of the shared stroke paint — the dash and the colour — on both sides of a solid op, which is
        // the order in which a leak shows up.
        IrOp[] ops =
        [
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(5.0, 5.0, 90.0, 90.0)),
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), 0xFFFFFFFFu),
            new IrFillPathOp(
                [
                    new IrPathSeg('M', [10.0, 10.0]),
                    new IrPathSeg('C', [40.0, 0.0, 60.0, 20.0, 90.0, 10.0]),
                    new IrPathSeg('L', [90.0, 40.0]),
                    new IrPathSeg('Z', []),
                ],
                Red,
                IrFillRule.Evenodd),
            new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 2.0, [6.0, 3.0]),
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [10.0, 60.0]),
                    new IrPathSeg('L', [50.0, 80.0]),
                    new IrPathSeg('L', [90.0, 60.0]),
                ],
                Black,
                3.0,
                Dash: null,
                Cap: IrLineCap.Round,
                Join: IrLineJoin.Bevel),
            new IrLineOp(0.0, 90.0, 100.0, 90.0, Red, 1.0, [5.0]),
            new IrRestoreOp(),
        ];

        IrPage page = new(100.0, 100.0, ops);

        AssertPixelIdentical(page, page, 144);
    }

    [Fact]
    public void A_refused_op_leaves_the_next_rasterisation_untouched()
    {
        // FS-07 §11's remaining refusals throw after the surface is created, so every one here runs
        // the `catch` that disposes it. Draw, provoke both refusals, draw again, compare — the point
        // being that a throw path is where cleanup code goes, and cleanup code is where something
        // shared gets torn down by mistake.
        //
        // Measured: no edit tried against this reddens it today (see the class remarks — the
        // colour-space disposal is inert), so this is a forward guard on the throw paths rather than
        // a live hazard. It was written when §11 had two rows to fill and both were throws; one of
        // them — the `image` row — landed as drawing code with its own cleanup (RE-1232), and the
        // fallback it takes when it cannot draw is deliberately NOT a throw, so it is measured
        // below as the op that leaves the page alone rather than as a third refusal.
        IrPage page = new(
            100.0,
            100.0,
            [
                new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), 0xFFFFFFFFu),
                new IrFillRectOp(new IrRect(20.0, 20.0, 60.0, 60.0), Red),
            ]);

        SKColor[] before = Pixels(page, 144);

        // FS-07 §11's TextRun row, refused with its owner named.
        Assert.Throws<NotSupportedException>(() => Rasterise(page, new IrTextOp(
            FontId: 0,
            SizePt: 11.0,
            Rgba: Black,
            XPt: 10.0,
            YBaselinePt: 20.0,
            Dir: IrTextDirection.Ltr,
            Unicode: "Rendlio Sheets",
            Glyphs: [new IrGlyph(53, 6.0, 0.0, 0.0)])));

        // And the path-language refusal, which throws from inside a half-built SKPath.
        Assert.Throws<InvalidOperationException>(() => Rasterise(
            page,
            new IrFillPathOp([new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('Q', [1.0, 2.0])], Red, IrFillRule.Nonzero)));

        // §6's image fallback is the third thing this test used to provoke and is no longer a
        // throw: an `image` op the rasteriser cannot resolve draws nothing and records the
        // occurrence, so the page comes back intact by the ordinary path rather than through the
        // `catch`. Rasterised here because what the comparison below is about is state carried out
        // of a rasterisation, and a fallback that disposed something shared would show up in it
        // exactly the way a refusal would.
        PngImageTable images = new([]);
        using (SKSurface fallback = PngRasteriser.RasterisePage(
            new IrPage(page.WidthPt, page.HeightPt, [.. page.Ops, new IrImageOp(0, new IrRect(10.0, 10.0, 20.0, 20.0))]),
            144,
            new CarlitoFaceSource(),
            images))
        {
            Assert.Equal(
                new PngImageOutcome(0, PngImageFallback.Unresolved),
                Assert.Single(images.Outcomes));
        }

        SKColor[] after = Pixels(page, 144);

        Assert.Equal(before.Length, after.Length);
        Assert.Equal(-1, FirstDifference(before, after));
    }

    [Fact]
    public void A_surface_is_a_fresh_one_per_call_and_not_a_reused_buffer()
    {
        // The counterpart to the test above: two pages drawn in the same process must not share
        // pixels. If the rasteriser ever cached a surface per size, the second page here would come
        // back carrying the first one's rectangle — and every determinism assertion in this file
        // would still pass, because they all compare a page against itself.
        IrPage left = new(
            100.0,
            100.0,
            [new IrFillRectOp(new IrRect(0.0, 0.0, 50.0, 100.0), Red)]);

        IrPage right = new(100.0, 100.0, []);

        using RasterisedPage first = new(left, 144);
        using RasterisedPage second = new(right, 144);

        Assert.Equal(first.Width, second.Width);
        Assert.NotEqual(PngRasteriser.PageBackground, first.At(50, 100));
        Assert.Equal(PngRasteriser.PageBackground, second.At(50, 100));
    }

    /// <summary>Rasterises <paramref name="page"/> with one extra op appended, and discards it.</summary>
    /// <param name="page">The page whose ops come first.</param>
    /// <param name="extra">The op expected to be refused.</param>
    private static void Rasterise(IrPage page, IrOp extra)
    {
        IrOp[] ops = [.. page.Ops, extra];
        using SKSurface surface = PngRasteriser.RasterisePage(new IrPage(page.WidthPt, page.HeightPt, ops), 144);
    }

    private static void AssertPixelIdentical(IrPage left, IrPage right, int dpi)
    {
        SKColor[] first = Pixels(left, dpi);
        SKColor[] second = Pixels(right, dpi);

        Assert.Equal(first.Length, second.Length);

        int difference = FirstDifference(first, second);

        Assert.True(
            difference < 0,
            string.Format(
                CultureInfo.InvariantCulture,
                "two rasterisations of the same page at {0} dpi differ at pixel index {1}, so the "
                + "output depends on something other than the input (FS-00 §3 R4).",
                dpi,
                difference));
    }

    private static SKColor[] Pixels(IrPage page, int dpi)
    {
        using RasterisedPage raster = new(page, dpi);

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

    /// <summary>The index of the first differing pixel, or −1 when the two are identical.</summary>
    /// <param name="left">One page's pixels.</param>
    /// <param name="right">The other's, of the same length.</param>
    /// <returns>The differing index, or −1.</returns>
    private static int FirstDifference(SKColor[] left, SKColor[] right)
    {
        for (int index = 0; index < left.Length; index++)
        {
            if (left[index] != right[index])
            {
                return index;
            }
        }

        return -1;
    }
}
