using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The four claims FS-07 §11's <c>TextRun</c> row makes about the seam and the cache behind it,
/// rather than about the picture: the overload's argument contract, that a cached font is a font
/// <em>and a size</em>, that the run length does not change the answer, and that a lookup which
/// refuses is not answered with a substitute.
/// </summary>
/// <remarks>
/// <para>
/// Each of these is a way the row can be wrong while <c>Fs07TextRunTests</c> and
/// <c>Fs07TextPlacementFixtureTests</c> stay green, because both of those draw one face at one
/// size through a short run. Two of the four are stated as an <em>order</em> or a <em>length</em>
/// making no difference, which is what lets them be exact comparisons: the oracle is the same
/// rasteriser over a page it cannot tell apart, so neither side can be wrong in the same way as
/// the other.
/// </para>
/// <para>
/// 144 dpi throughout — 2 px per pt, the convention the rest of this project's pixel assertions
/// use.
/// </para>
/// </remarks>
public sealed class Fs07TextSeamContractTests
{
    private const int TwoPixelsPerPoint = 144;

    private const uint Ink = 0x1F3864FFu;

    /// <summary>Carlito's <c>R</c>, read from the face's own <c>cmap</c> (<c>PNG/text-placement</c>'s README).</summary>
    private const ushort R = 33;

    [Fact]
    public void The_overload_that_takes_the_seam_validates_both_of_its_reference_arguments()
    {
        // The seam is a public argument of a public method, so its contract is one: FS-07 §11 has
        // the Engine wire the resolver in, and a null one is a wiring fault to be raised at the
        // boundary rather than a NullReferenceException from inside a page of text.
        ArgumentNullException nullFaces = Assert.Throws<ArgumentNullException>(
            () => PngRasteriser.RasterisePage(new IrPage(100.0, 60.0, []), 150, null!));
        Assert.Equal("faces", nullFaces.ParamName);

        ArgumentNullException nullPage = Assert.Throws<ArgumentNullException>(
            () => PngRasteriser.RasterisePage(null!, 150, new CarlitoFaceSource()));
        Assert.Equal("page", nullPage.ParamName);
    }

    [Fact]
    public void A_cached_font_is_a_face_and_a_size_so_the_order_of_two_runs_cannot_change_the_page()
    {
        // FS-07 §11's SKFont is "over the face for the run's fontId at sizePt" — both halves — and
        // the rasteriser caches one per page. A cache keyed on the fontId alone would hand the
        // second run whichever size the first one happened to build, so a page's text would depend
        // on the order its runs appear in. Both pages carry the same two runs; if the order can be
        // read off the pixels, the key is wrong.
        //
        // Asserted this way rather than by measuring a glyph's height because the two pages are
        // the same document and an exact comparison is available: no tolerance, and no second
        // implementation of the row to disagree with.
        using RasterisedPage inOrder = Rasterise(Large(), Small());
        using RasterisedPage reversed = Rasterise(Small(), Large());

        AssertSamePicture(inOrder, reversed, "the two runs' order reached the pixels");

        // And each run is at its own size, not at some size both agreed on: a page carrying one
        // run can only have built one font, so the two single-run pages are the oracle. The runs
        // do not overlap — 32 pt R spans 10 to 27.4 pt, 12 pt R spans 60 to 66.5 pt — so the pair
        // composites exactly.
        using RasterisedPage largeAlone = Rasterise(Large());
        using RasterisedPage smallAlone = Rasterise(Small());

        AssertComposite(inOrder, largeAlone, smallAlone);

        // Firing control: the two sizes are actually different pictures. Two runs that rasterised
        // alike would satisfy every comparison above with any key at all.
        Assert.NotNull(FirstDifference(largeAlone, smallAlone));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    [InlineData(160)]
    public void A_run_longer_than_the_stack_buffer_lands_where_the_shorter_ones_do(int count)
    {
        // The rasteriser resolves a short run's positions on the stack and rents a pooled buffer
        // for a long one, and 128 glyphs is where it switches. A rented array is longer than the
        // run asks for and arrives carrying another run's numbers, so the two arms are not the
        // same code even though they call the same function — and a cell holding a sentence is on
        // the far side of the switch.
        //
        // The oracle is FS-07 §4 worked as a closed form: with one repeated advance,
        // xAbs_k = 4 + 1.5k + dx_k, which is not the running sum the implementation computes. Every
        // value is a multiple of 0.5, so the sum is exact in binary64 and in single precision and
        // the transcription is the same number the rasteriser narrows to.
        var glyphs = new IrGlyph[count];
        var positions = new SKPoint[count];

        for (int k = 0; k < count; k++)
        {
            // Offsets on alternating glyphs, so the long run exercises both terms of §4 and not
            // just the advance: an every-dy-zero run cannot tell the formula from a pen walk.
            double dx = k % 2 == 0 ? 0.0 : 0.5;
            double dy = k % 3 == 0 ? 0.0 : -2.0;

            glyphs[k] = new IrGlyph(R, AdvancePt, dx, dy);
            positions[k] = new SKPoint(
                (float)(OriginXPt + (AdvancePt * k) + dx),
                (float)(BaselinePt + dy));
        }

        IrTextOp run = new(
            FontId: 0,
            SizePt: LongRunSizePt,
            Rgba: Ink,
            XPt: OriginXPt,
            YBaselinePt: BaselinePt,
            Dir: IrTextDirection.Ltr,
            Unicode: new string('R', count),
            Glyphs: glyphs);

        using RasterisedPage drawn = new(
            new IrPage(LongPageWidthPt, LongPageHeightPt, [run]),
            TwoPixelsPerPoint,
            new CarlitoFaceSource());

        using RasterisedPage reference = new(ReferenceText.Draw(
            LongPageWidthPt,
            LongPageHeightPt,
            TwoPixelsPerPoint,
            glyphs.Select(static glyph => glyph.Gid).ToArray(),
            positions,
            LongRunSizePt,
            Ink,
            ReferenceText.Section11Constants));

        AssertSamePicture(reference, drawn, "the run's length reached its positions");

        // Firing control: the run drew something. A page that refused to draw compares equal to a
        // reference that also drew nothing only if both are blank, so this is what excludes it.
        Assert.NotNull(FirstInk(drawn));
    }

    [Fact]
    public void A_font_id_the_seam_refuses_is_raised_rather_than_answered_with_another_face()
    {
        // FS-07 §11's lookup is over the run's own fontId and the ids come out of the same document
        // the ops do, so a miss is a wiring fault. IFontFaceSource documents ArgumentOutOfRange-
        // Exception for it, and the rasteriser has to let it through: catching it and drawing in
        // whatever face were to hand is a page silently rendered in a font the document never
        // asked for, which is the deviation FS-00 §10 forbids.
        CarlitoFaceSource faces = new();

        IrTextOp run = Run(fontId: 1, sizePt: 32.0, xPt: 10.0);

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => PngRasteriser.RasterisePage(new IrPage(100.0, 60.0, [run]), TwoPixelsPerPoint, faces));

        Assert.Equal("fontId", failure.ParamName);

        // And the seam really was asked for the run's own id — the refusal is the source's and not
        // a guard the rasteriser applied before reaching it.
        Assert.Equal([1], faces.Asked);
    }

    /// <summary>The origin, advance, size and page of the long-run theory.</summary>
    private const double OriginXPt = 4.0;

    private const double AdvancePt = 1.5;

    private const double BaselinePt = 40.0;

    private const double LongRunSizePt = 10.0;

    private const double LongPageWidthPt = 260.0;

    private const double LongPageHeightPt = 60.0;

    /// <summary>A one-glyph run of Carlito's <c>R</c>.</summary>
    /// <param name="fontId">The run's <c>fontId</c>.</param>
    /// <param name="sizePt">Its em size.</param>
    /// <param name="xPt">Its pen origin x; the baseline is always 40 pt.</param>
    /// <returns>The op.</returns>
    private static IrTextOp Run(int fontId, double sizePt, double xPt) => new(
        FontId: fontId,
        SizePt: sizePt,
        Rgba: Ink,
        XPt: xPt,
        YBaselinePt: BaselinePt,
        Dir: IrTextDirection.Ltr,
        Unicode: "R",
        Glyphs: [new IrGlyph(R, 17.375, 0.0, 0.0)]);

    /// <summary>The 32 pt run of the cache-key case, on the page's left.</summary>
    /// <returns>The op.</returns>
    private static IrTextOp Large() => Run(fontId: 0, sizePt: 32.0, xPt: 10.0);

    /// <summary>The 12 pt run of the cache-key case, clear of the other one.</summary>
    /// <returns>The op.</returns>
    private static IrTextOp Small() => Run(fontId: 0, sizePt: 12.0, xPt: 60.0);

    /// <summary>Rasterises a 100 × 60 pt page carrying the given ops, through the Carlito seam.</summary>
    /// <param name="ops">The ops, in draw order.</param>
    /// <returns>The rasterised page.</returns>
    private static RasterisedPage Rasterise(params IrOp[] ops) =>
        new(new IrPage(100.0, 60.0, ops), TwoPixelsPerPoint, new CarlitoFaceSource());

    /// <summary>
    /// Asserts that a page carrying two non-overlapping runs is exactly the two single-run pages
    /// laid over each other.
    /// </summary>
    /// <param name="both">The page carrying both runs.</param>
    /// <param name="first">The page carrying only the first.</param>
    /// <param name="second">The page carrying only the second.</param>
    private static void AssertComposite(RasterisedPage both, RasterisedPage first, RasterisedPage second)
    {
        for (int y = 0; y < both.Height; y++)
        {
            for (int x = 0; x < both.Width; x++)
            {
                SKColor left = first.At(x, y);
                SKColor expected = left == PngRasteriser.PageBackground ? second.At(x, y) : left;

                Assert.True(
                    both.At(x, y) == expected,
                    FormattableString.Invariant(
                        $"the two-run page is not the two single-run pages composited, at ({x}, {y})."));
            }
        }
    }

    private static void AssertSamePicture(RasterisedPage left, RasterisedPage right, string because)
    {
        Assert.Equal(left.Width, right.Width);
        Assert.Equal(left.Height, right.Height);

        (int X, int Y)? difference = FirstDifference(left, right);

        Assert.True(
            difference is null,
            FormattableString.Invariant(
                $"{because}: the two pages differ at ({difference?.X}, {difference?.Y})."));
    }

    /// <summary>The first pixel at which two pages of the same size disagree.</summary>
    /// <param name="left">One page.</param>
    /// <param name="right">The other.</param>
    /// <returns>Its coordinates, or <see langword="null"/> when the two are identical.</returns>
    private static (int X, int Y)? FirstDifference(RasterisedPage left, RasterisedPage right)
    {
        for (int y = 0; y < left.Height; y++)
        {
            for (int x = 0; x < left.Width; x++)
            {
                if (left.At(x, y) != right.At(x, y))
                {
                    return (x, y);
                }
            }
        }

        return null;
    }

    /// <summary>The first pixel of a page that is not the background, scanning rows top-down.</summary>
    /// <param name="raster">The page to scan.</param>
    /// <returns>Its coordinates, or <see langword="null"/> when the page is blank.</returns>
    private static (int X, int Y)? FirstInk(RasterisedPage raster)
    {
        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                if (raster.At(x, y) != PngRasteriser.PageBackground)
                {
                    return (x, y);
                }
            }
        }

        return null;
    }
}
