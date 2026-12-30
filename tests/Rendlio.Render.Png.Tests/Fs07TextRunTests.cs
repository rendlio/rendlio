using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's <c>TextRun</c> row: the outline draw that replaced the text blob, the positioned raw
/// gids, and the <c>fontId</c> → face seam the row is reached through.
/// </summary>
/// <remarks>
/// <para>
/// Measured through pixels, like the rest of the §11 table: a recording canvas would pin the call
/// shape and nothing about the picture. The oracle is a page drawn with SkiaSharp directly, at
/// positions worked from FS-07 §4's formula by hand — never taken from
/// <c>GlyphPlacement.Resolve</c>, which is the function under test on the other side of the
/// comparison.
/// </para>
/// <para>
/// The row's rendering constants are gone, and two cases below say why in pixels: the retired blob
/// draw is a different picture from the outline draw on this platform — which is the whole of
/// FS-07 OPEN-14, because it was a different picture on each platform — and the three
/// <see cref="SKFont"/> settings the retired row named change nothing about an outline.
/// </para>
/// <para>
/// Every page is rasterised at 144 dpi, 2 px per pt, the same convention
/// <c>Fs07OpMappingTests</c> uses.
/// </para>
/// </remarks>
public sealed class Fs07TextRunTests
{
    private const int TwoPixelsPerPoint = 144;

    private const double WidthPt = 100.0;

    private const double HeightPt = 60.0;

    private const double SizePt = 32.0;

    private const uint Ink = 0x1F3864FFu;

    private const uint Red = 0xE01020FFu;

    /// <summary>
    /// Carlito's space, U+0020 — gid 2, as <c>tests/Rendlio.Text.Tests/CarlitoTables.cs</c> pins it
    /// from the face's own <c>cmap</c>. A glyph with an advance and no contours.
    /// </summary>
    private const ushort Space = 2;

    /// <summary>
    /// Three Carlito gids — <c>R</c>, <c>e</c>, <c>n</c> — read from the vendored face's own
    /// <c>cmap</c>, as <c>spec/fixtures/PNG/text-placement/README.md</c> records.
    /// </summary>
    private static readonly ushort[] Gids = [33, 59, 109];

    /// <summary>
    /// The run those gids are drawn in: origin (10.25, 40.25), advances 20.25 pt, no offsets — so
    /// FS-07 §4 resolves them to 10.25, 30.5 and 50.75 pt, short enough to transcribe rather than
    /// compute.
    /// </summary>
    /// <remarks>
    /// <b>Quarter points, and both halves of that matter.</b> Every value here is exact in binary64
    /// and in single precision, so the transcription below is the same number the rasteriser
    /// narrows to — a run built on tenths would compare two roundings rather than two placements.
    /// And at 144 dpi two of the three land mid-pixel (20.5 px and 101.5 px), so a rasteriser that
    /// snapped glyph origins to whole pixels would move two of them off the oracle.
    /// </remarks>
    private static readonly IrGlyph[] Glyphs =
    [
        new IrGlyph(Gids[0], 20.25, 0.0, 0.0),
        new IrGlyph(Gids[1], 20.25, 0.0, 0.0),
        new IrGlyph(Gids[2], 20.25, 0.0, 0.0),
    ];

    /// <summary>Those three positions, worked from §4's formula by hand.</summary>
    private static readonly SKPoint[] Positions =
    [
        new SKPoint(10.25f, 40.25f),
        new SKPoint(30.5f, 40.25f),
        new SKPoint(50.75f, 40.25f),
    ];

    [Fact]
    public void The_row_draws_the_run_at_section_4s_positions_as_outlines()
    {
        // The whole row in one comparison: each glyph's outline translated to its position and
        // drawn with the fill paint — the oracle's outline the platform scaler's reading of the
        // face, the rasteriser's its own reading of the same glyf record — against the rasteriser
        // playing the same op. Positions are the hand-worked ones above, so a wrong formula in
        // GlyphPlacement moves glyphs off the oracle rather than moving both together.
        using RasterisedPage drawn = Rasterise(Run());
        using RasterisedPage reference = Reference(ReferenceText.Unconfigured);

        AssertSamePicture(reference, drawn, "the TextRun row and §11's own calls");
    }

    [Fact]
    public void The_retired_blob_row_draws_a_different_picture_so_the_comparison_above_can_tell_them_apart()
    {
        // Firing control for the comparison above, which would pass just as well against any
        // reference that put the right glyphs in roughly the right place. The retired row — a
        // positioned SKTextBlob, which hands each glyph to the platform's scaler — is exactly such
        // a reference, and it has to come out as a different picture here: DirectWrite, FreeType
        // and Skia's own scan converter each compute anti-aliasing coverage their own way, which
        // is the fact FS-07 OPEN-14 records (RE-679 measured the first two against each other).
        // A platform on which the blob and the outline agreed pixel for pixel would make this
        // control red and the comparison above vacuous, and either would be worth knowing.
        using RasterisedPage drawn = Rasterise(Run());
        using RasterisedPage blob = new(ReferenceText.DrawAsBlob(
            WidthPt,
            HeightPt,
            TwoPixelsPerPoint,
            Gids,
            Positions,
            SizePt,
            Ink));

        Assert.True(
            FirstDifference(drawn, blob) is not null,
            "the retired blob row and the outline row rasterised to the same pixels, so the "
            + "oracle comparison cannot tell which of the two the rasteriser took.");
    }

    [Fact]
    public void The_fonts_hinting_subpixel_and_edging_settings_do_not_reach_an_outline()
    {
        // The three constants the retired row named, each flipped away from its old value on the
        // oracle's font, and none of them may move a pixel: Skia's getPath canonicalises all
        // three before it asks the scaler, which is why FS-07 §11 no longer names them and why the
        // rasteriser's font carries no setting. This is the measurement behind that sentence —
        // a SkiaSharp whose getPath started honouring one of them would red here rather than
        // silently reopening the platform question the outline route closed.
        using RasterisedPage drawn = Rasterise(Run());

        foreach ((string name, Action<SKFont> departure) in RetiredConstantsFlipped())
        {
            using RasterisedPage other = Reference(departure);

            AssertSamePicture(
                drawn,
                other,
                $"flipping {name} on the oracle's font changed the outline picture, so a rendering "
                + "setting reaches an outline and FS-07 §11's row is wrong to leave it unnamed");
        }
    }

    [Fact]
    public void Raw_gids_are_drawn_and_the_unicode_string_is_never_reshaped()
    {
        // §11's "with raw gids", which is FS-08 §3.1's contract read out: the IR carries shaped
        // glyphs and emitters never reshape or reorder. Drawing the run's `unicode` through one of
        // Skia's string APIs is the obvious way to draw text and would re-itemise and re-shape it,
        // producing a different line from the PDF's. Two runs identical but for that string must
        // therefore be the same picture.
        using RasterisedPage asWritten = Rasterise(Run());
        using RasterisedPage withOtherText = Rasterise(Run() with { Unicode = "中文字" });

        AssertSamePicture(asWritten, withOtherText, "the glyphs are the run and the string is not");
    }

    [Fact]
    public void A_text_op_without_a_face_source_is_refused_and_the_refusal_names_the_seam()
    {
        // The overload that was handed no lookup cannot draw text and does not try. Refused rather
        // than skipped, for FS-00 §10's reason — and the sentence names the seam and the overload,
        // because "not supported" on its own tells a caller nothing about what to pass.
        NotSupportedException failure = Assert.Throws<NotSupportedException>(
            () => new RasterisedPage(Page(Run()), TwoPixelsPerPoint));

        Assert.Contains("FS-07 §11", failure.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(IFontFaceSource), failure.Message, StringComparison.Ordinal);
        Assert.Contains("RasterisePage", failure.Message, StringComparison.Ordinal);
        Assert.Contains("FS-00 §3 R1", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_seam_is_asked_only_for_the_font_ids_the_page_draws_with()
    {
        // §11's lookup is over `text.fontId` and nothing else — no family, no style, no scan of the
        // document's fonts[]. A rasteriser that pre-resolved every declared font would build faces
        // for text the page never draws, which on a workbook is most of them.
        CarlitoFaceSource faces = new();

        using RasterisedPage raster = new(Page(Run()), TwoPixelsPerPoint, faces);

        Assert.Equal([0], faces.Asked);
    }

    [Fact]
    public void A_face_is_built_once_per_page_however_many_runs_use_it()
    {
        // The cache. A page is thousands of short runs over two or three faces, so asking the seam
        // per op — and parsing the sfnt per op — is the shape of thing that turns a page of text
        // into a page of sfnt parsing.
        CarlitoFaceSource faces = new();

        using RasterisedPage raster = new(
            new IrPage(WidthPt, HeightPt, [Run(), Run() with { YBaselinePt = 55.0 }, Run() with { SizePt = 12.0 }]),
            TwoPixelsPerPoint,
            faces);

        Assert.Equal([0], faces.Asked);
    }

    [Fact]
    public void Bytes_that_are_not_a_typeface_are_refused_rather_than_substituted()
    {
        // The seam's one failure mode this front can meet, and the answer FS-00 §10 forces: a page
        // rendered in some other face would be a silent approximation of the document, and a
        // fallback here is the one place a rasteriser could reach for one without noticing.
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => new RasterisedPage(Page(Run()), TwoPixelsPerPoint, new NotAFontSource()));

        Assert.Contains("not a font with outlines", failure.Message, StringComparison.Ordinal);
        Assert.Contains("substitute", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_with_no_glyphs_draws_nothing_and_never_reaches_the_seam()
    {
        // IrValidator admits a run with no glyphs — it ties `unicode` only to a run that has some —
        // so it is a document an emitter meets. It paints nothing, and it must not fail on a
        // lookup it has no glyph to use.
        CarlitoFaceSource faces = new();

        using RasterisedPage raster = new(
            new IrPage(WidthPt, HeightPt, [Run() with { Unicode = string.Empty, Glyphs = [] }]),
            TwoPixelsPerPoint,
            faces);

        Assert.Empty(faces.Asked);
        Assert.Equal(PngRasteriser.PageBackground, raster.At(20, 80));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(60, 80));
    }

    [Fact]
    public void A_glyph_with_no_contours_draws_nothing_and_moves_none_of_the_glyphs_after_it()
    {
        // A space is a glyph with an advance and no outline, and a run of text is full of them.
        // The outline route has to meet it as "nothing to draw" rather than as a failed lookup,
        // and its advance still has to carry into the glyphs after it — so a run of R, space, n
        // is the same picture as a run of R and n in which R's advance covers both.
        IrTextOp withSpace = Run() with
        {
            Unicode = "R n",
            Glyphs = [new IrGlyph(Gids[0], 20.25, 0.0, 0.0), new IrGlyph(Space, 20.25, 0.0, 0.0), new IrGlyph(Gids[2], 20.25, 0.0, 0.0)],
        };

        IrTextOp withoutSpace = Run() with
        {
            Unicode = "Rn",
            Glyphs = [new IrGlyph(Gids[0], 40.5, 0.0, 0.0), new IrGlyph(Gids[2], 20.25, 0.0, 0.0)],
        };

        using RasterisedPage spaced = Rasterise(withSpace);
        using RasterisedPage unspaced = Rasterise(withoutSpace);

        AssertSamePicture(unspaced, spaced, "a space drew something, or moved the glyph after it");

        // Firing control: two pages with an R and an n on them, not two blank pages.
        Assert.NotEqual(PngRasteriser.PageBackground, FirstInk(spaced));
    }

    [Fact]
    public void The_runs_colour_does_not_leak_into_the_op_after_it()
    {
        // The TextRun row sets the page's shared fill paint to the run's colour, the way every
        // other fill row does. The shared paint is deliberate (one allocation per page, not per
        // op) and it is exactly what makes a colour able to outlive its op — so the op after a
        // text run has to paint its own.
        using RasterisedPage raster = new(
            new IrPage(WidthPt, HeightPt, [Run(), new IrFillRectOp(new IrRect(0.0, 50.0, 100.0, 10.0), Red)]),
            TwoPixelsPerPoint,
            new CarlitoFaceSource());

        Assert.Equal(new SKColor(0xE0, 0x10, 0x20, 0xFF), raster.At(50, 110));
    }

    /// <summary>The retired row's three constants, each flipped away from the value it named.</summary>
    /// <returns>A name and the departure it makes.</returns>
    private static (string Name, Action<SKFont> Departure)[] RetiredConstantsFlipped() =>
    [
        ("Hinting", static font => font.Hinting = SKFontHinting.Full),
        ("Subpixel", static font => font.Subpixel = false),
        ("Edging", static font => font.Edging = SKFontEdging.Alias),
    ];

    /// <summary>The run these cases draw: three gids, 20.25 pt advances, origin (10.25, 40.25).</summary>
    /// <returns>The op.</returns>
    private static IrTextOp Run() => new(
        FontId: 0,
        SizePt: SizePt,
        Rgba: Ink,
        XPt: 10.25,
        YBaselinePt: 40.25,
        Dir: IrTextDirection.Ltr,
        Unicode: "Ren",
        Glyphs: Glyphs);

    /// <summary>A page carrying one op.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The page.</returns>
    private static IrPage Page(IrOp op) => new(WidthPt, HeightPt, [op]);

    /// <summary>Rasterises a page carrying one op, through the Carlito seam.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The rasterised page.</returns>
    private static RasterisedPage Rasterise(IrOp op) =>
        new(Page(op), TwoPixelsPerPoint, new CarlitoFaceSource());

    /// <summary>The oracle: the same three gids at the hand-worked positions, drawn directly.</summary>
    /// <param name="font">The font configuration to take the outlines under.</param>
    /// <returns>The reference page.</returns>
    private static RasterisedPage Reference(Action<SKFont> font) => new(
        ReferenceText.Draw(WidthPt, HeightPt, TwoPixelsPerPoint, Gids, Positions, SizePt, Ink, font));

    private static void AssertSamePicture(RasterisedPage left, RasterisedPage right, string because)
    {
        (int X, int Y)? difference = FirstDifference(left, right);

        Assert.True(
            difference is null,
            FormattableString.Invariant(
                $"{because}, but the two pages differ at ({difference?.X}, {difference?.Y})."));
    }

    private static (int X, int Y)? FirstDifference(RasterisedPage left, RasterisedPage right)
    {
        Assert.Equal(left.Width, right.Width);
        Assert.Equal(left.Height, right.Height);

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
    /// <returns>Its colour, or the background when the page is blank.</returns>
    private static SKColor FirstInk(RasterisedPage raster)
    {
        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                if (raster.At(x, y) != PngRasteriser.PageBackground)
                {
                    return raster.At(x, y);
                }
            }
        }

        return PngRasteriser.PageBackground;
    }
}
