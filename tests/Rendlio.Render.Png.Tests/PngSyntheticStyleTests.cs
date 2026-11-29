using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's TextRun row under FS-06 §14: what this back-end actually draws when the resolved face
/// did not carry the style the workbook asked for.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pixels, and a control page beside every one of them.</b> The PDF sibling can be pinned on the
/// operators it writes; this front writes none, so the only honest oracle is the page. Every case
/// below renders the same run twice — once through a face source reporting the flag and once
/// through one reporting <see cref="SyntheticStyle.None"/> — and measures the difference, so a
/// rasteriser that took the flag and drew the ordinary glyph reddens on ink rather than on a
/// spelling.
/// </para>
/// <para>
/// <b>The geometry is exact, not eyeballed.</b> The face is <c>Fs07TextRecordRouteTests</c>'s: a
/// 512-unit square on the baseline in a 1024-unit em, drawn at 32 pt and 144 dpi, so one design unit
/// is 1/16 px and the upright square covers whole pixels exactly. FS-06 §14.1's pen at 32 pt is
/// <c>32/32 = 1 pt = 2 px</c>, centred on the outline, so the emboldened square grows by exactly one
/// whole pixel on each side — which is why this size was chosen and why the assertions can be
/// integers rather than tolerances.
/// </para>
/// </remarks>
public sealed class PngSyntheticStyleTests
{
    private const int TwoPixelsPerPoint = 144;

    private const ushort Upem = 1024;

    private const double SizePt = 32.0;

    private const double WidthPt = 60.0;

    private const double HeightPt = 50.0;

    private const uint Ink = 0x1F3864FFu;

    private const double OriginXPt = 10.0;

    private const double BaselinePt = 40.0;

    /// <summary>The upright square's pixel box at <see cref="SizePt"/>: x in [20, 52), y in [48, 80).</summary>
    private const int Left = 20;

    private const int Right = 52;

    private const int Top = 48;

    private const int Bottom = 80;

    private const ushort SquareGid = 0;

    private static readonly SyntheticGlyf.Point[] Square =
    [
        new SyntheticGlyf.Point(0, 0, true),
        new SyntheticGlyf.Point(512, 0, true),
        new SyntheticGlyf.Point(512, 512, true),
        new SyntheticGlyf.Point(0, 512, true),
    ];

    private static readonly byte[] Face =
        SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(Square));

    [Fact]
    public void An_unsynthesised_face_draws_the_square_its_record_spells()
    {
        // The control every case below is measured against, and the premise of all of them: with the
        // flag clear the row draws exactly what it drew before RE-1150, to the pixel. A change here
        // is a change to every committed raster golden.
        using RasterisedPage page = Render(SizePt, SyntheticStyle.None);

        Assert.Equal((Left, Right, Top, Bottom), InkBox(page));
        Assert.Equal((Right - Left) * (Bottom - Top), Inked(page));
    }

    [Fact]
    public void Synthetic_bold_grows_the_glyph_by_half_the_pen_on_every_side()
    {
        // FS-06 §14.1: fill, then a stroke of sizePt/32 CENTRED on the outline — so the ink reaches
        // half a pen width beyond the record's own edge, on all four sides. At 32 pt that is exactly
        // one pixel, so the box is the control's grown by one in each direction.
        using RasterisedPage bold = Render(SizePt, SyntheticStyle.Bold);

        Assert.Equal((Left - 1, Right + 1, Top - 1, Bottom + 1), InkBox(bold));

        // And the inside is solid: `StrokeAndFill` keeps the fill, so this is a heavier glyph rather
        // than an outlined one. A back-end that switched to Stroke alone would pass the box above
        // and leave the middle of every letter hollow.
        for (int y = Top; y < Bottom; y++)
        {
            for (int x = Left; x < Right; x++)
            {
                Assert.True(
                    bold.At(x, y) == new SKColor(0x1F, 0x38, 0x64, 0xFF),
                    FormattableString.Invariant($"the emboldened glyph is not solid at ({x}, {y})."));
            }
        }
    }

    [Fact]
    public void The_emboldening_pen_is_the_runs_own_size_and_not_a_fixed_width()
    {
        // Twice the size is twice the pen: at 64 pt FS-06 §14.1 gives 2 pt = 4 px, so the glyph grows
        // by two whole pixels a side rather than one. A rasteriser that fixed the width, or took it
        // off the page rather than the run, gives the same growth for both.
        const double Doubled = SizePt * 2.0;

        using RasterisedPage control = Render(Doubled, SyntheticStyle.None);
        using RasterisedPage bold = Render(Doubled, SyntheticStyle.Bold);

        (int left, int right, int top, int bottom) = InkBox(control);
        Assert.Equal((left - 2, right + 2, top - 2, bottom + 2), InkBox(bold));
    }

    [Fact]
    public void Synthetic_oblique_leans_the_glyph_and_leaves_its_baseline_where_it_was()
    {
        // FS-06 §14.2 in one page: a point h above the baseline moves h·shear towards the lean, and a
        // point ON the baseline does not move at all. The square's bottom edge IS the baseline, so
        // the two pages agree there and part further up — which is what makes this a shear rather
        // than the translation a simpler implementation would produce.
        using RasterisedPage upright = Render(SizePt, SyntheticStyle.None);
        using RasterisedPage leaning = Render(SizePt, SyntheticStyle.Oblique);

        // The bottom row of the glyph is half a pixel above the baseline, so its displacement is
        // 0.1 px — under a pixel, and the left edge is where it was.
        Assert.Equal(Left, LeftmostInk(upright, Bottom - 1));
        Assert.Equal(Left, LeftmostInk(leaning, Bottom - 1));

        // The top row is 31.5 px up, so it has moved 6.7 px to the right: the two pages disagree
        // there by more than six whole pixels, in both directions.
        Assert.Equal(Left, LeftmostInk(upright, Top));
        Assert.True(
            LeftmostInk(leaning, Top) >= Left + 6,
            $"the top of the glyph leaned only {LeftmostInk(leaning, Top) - Left} px.");
    }

    [Fact]
    public void The_lean_is_the_shear_this_front_shares_with_the_other_one()
    {
        // Row by row, against FS-06 §14.2's own constant: the left edge of scanline y sits at
        // `Left + shear × (height of that scanline above the baseline)`. Thirty-two rows of it, so
        // the assertion is the whole linear relationship and not one sample of it — a wrong angle, a
        // constant translation, or a shear about the run's baseline instead of the glyph's origin
        // all fail somewhere in the span.
        using RasterisedPage leaning = Render(SizePt, SyntheticStyle.Oblique);

        for (int y = Top; y < Bottom; y++)
        {
            // The edge is slanted, so within one scanline it sweeps: at the row's BOTTOM it is
            // `shear` px to the left of where it is at the row's top. Ink reaches every pixel that
            // span touches, so the first inked pixel is the one the left end falls in — or, where
            // that end leaves a sliver too thin to survive 8-bit quantisation, at most one past the
            // pixel the right end falls in.
            double lower = Left + (SyntheticStyleGeometry.ObliqueShear * (Bottom - (y + 1)));
            double upper = Left + (SyntheticStyleGeometry.ObliqueShear * (Bottom - y));

            int leftmost = LeftmostInk(leaning, y);
            Assert.InRange(leftmost, (int)Math.Floor(lower), (int)Math.Floor(upper) + 1);
        }

        // The span across the glyph is what makes the rows above a SHEAR rather than an offset: from
        // the baseline row to the top one the left edge travels `31 × shear` px — 31 and not 32
        // because both are measured at their scanline's lower edge, which is where each row's ink
        // reaches furthest left. No translation and no other angle lands on it.
        Assert.Equal(
            (int)Math.Floor(Left + (SyntheticStyleGeometry.ObliqueShear * (Bottom - Top - 1))) - Left,
            LeftmostInk(leaning, Top) - LeftmostInk(leaning, Bottom - 1));
    }

    [Fact]
    public void A_shear_moves_ink_without_creating_or_destroying_it()
    {
        // A shear's determinant is 1, so the leaning glyph covers the same area as the upright one.
        // That is worth pinning because it is what separates FS-06 §14.2's transform from the two
        // things an implementation reaches for by mistake: a scale, which changes the area, and a
        // rotation about the wrong point, which changes it once the glyph is clipped by the page.
        using RasterisedPage upright = Render(SizePt, SyntheticStyle.None);
        using RasterisedPage leaning = Render(SizePt, SyntheticStyle.Oblique);

        // Measured as COVERAGE rather than as touched pixels: the two slanted edges spread their
        // ink over a fringe of partly-covered pixels, so counting pixels would measure the fringe
        // and counting coverage measures the area. The upright square covers exactly 1024 px²; the
        // tolerance is 8-bit rounding over some seventy fringe pixels, and is two orders of
        // magnitude tighter than any scale a mistaken transform would introduce.
        Assert.Equal((Right - Left) * (Bottom - Top), Coverage(upright), 1.0);
        Assert.Equal(Coverage(upright), Coverage(leaning), 2.0);
    }

    [Fact]
    public void Both_flags_at_once_lean_the_glyph_and_thicken_it()
    {
        // `spec/fixtures/TXT/synthetic-oblique`'s Bold Italic cell. The two are applied in different
        // places by this front — the shear into the cached outline, the weight into the paint — so a
        // rasteriser that dropped either would still pass one of the two cases above.
        using RasterisedPage upright = Render(SizePt, SyntheticStyle.None);
        using RasterisedPage both = Render(SizePt, SyntheticStyle.Bold | SyntheticStyle.Oblique);
        using RasterisedPage leaningOnly = Render(SizePt, SyntheticStyle.Oblique);

        (int left, _, int top, int bottom) = InkBox(both);

        // The weight: the box reaches a pixel further out on the sides the shear does not move —
        // below the baseline and above the cap.
        Assert.Equal(Top - 1, top);
        Assert.Equal(Bottom + 1, bottom);
        Assert.Equal(Left - 1, left);

        // The lean: strictly more ink than the emboldening alone would give at the top row, and a
        // right edge past the upright glyph's.
        Assert.True(InkBox(both).Right > InkBox(upright).Right + 1, "the Bold Italic glyph did not lean.");
        Assert.True(Inked(both) > Inked(leaningOnly), "the Bold Italic glyph was not emboldened.");
    }

    [Fact]
    public void The_seam_is_asked_once_per_font_however_many_runs_the_page_carries()
    {
        // FS-06 §11.6 and FS-07 §11 both make the flags a property of the FONT id, so this front
        // asks the seam once per id per page and keeps the answer — the same memo the face bytes
        // get. Three runs of one font is one ask.
        StyledFaceSource faces = new(Face, SyntheticStyle.Bold);
        IrPage page = new(WidthPt, HeightPt, [Run(SizePt, 0.0), Run(SizePt, 16.0), Run(SizePt, 32.0)]);

        using RasterisedPage raster = new(page, TwoPixelsPerPoint, faces);

        Assert.Equal(1, faces.SyntheticAsks);
    }

    private static RasterisedPage Render(double sizePt, SyntheticStyle synthetic) => new(
        new IrPage(WidthPt, HeightPt, [Run(sizePt, 0.0)]),
        TwoPixelsPerPoint,
        new StyledFaceSource(Face, synthetic));

    private static IrTextOp Run(double sizePt, double dxPt) => new(
        FontId: 0,
        SizePt: sizePt,
        Rgba: Ink,
        XPt: OriginXPt + dxPt,
        YBaselinePt: BaselinePt,
        Dir: IrTextDirection.Ltr,
        Unicode: "a",
        Glyphs: [new IrGlyph(SquareGid, sizePt / 2.0, 0.0, 0.0)]);

    /// <summary>The page's ink bounding box, as half-open pixel bounds.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Left and top inclusive, right and bottom exclusive.</returns>
    private static (int Left, int Right, int Top, int Bottom) InkBox(RasterisedPage page)
    {
        int left = int.MaxValue;
        int right = int.MinValue;
        int top = int.MaxValue;
        int bottom = int.MinValue;

        for (int y = 0; y < page.Height; y++)
        {
            for (int x = 0; x < page.Width; x++)
            {
                if (page.At(x, y) == PngRasteriser.PageBackground)
                {
                    continue;
                }

                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        Assert.NotEqual(int.MaxValue, left);
        return (left, right, top, bottom);
    }

    /// <summary>The first pixel of one scanline that is not the page background.</summary>
    /// <param name="page">The page.</param>
    /// <param name="y">The scanline.</param>
    /// <returns>The x, or <c>-1</c> if the row is blank.</returns>
    private static int LeftmostInk(RasterisedPage page, int y)
    {
        for (int x = 0; x < page.Width; x++)
        {
            if (page.At(x, y) != PngRasteriser.PageBackground)
            {
                return x;
            }
        }

        return -1;
    }

    /// <summary>
    /// The page's inked area in whole pixels, anti-aliased fringe included: each pixel contributes
    /// how far it has been carried from the background towards the run's colour.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The area, in pixels.</returns>
    private static double Coverage(RasterisedPage page)
    {
        double background = PngRasteriser.PageBackground.Red;
        double ink = new SKColor(0x1F, 0x38, 0x64, 0xFF).Red;

        double covered = 0.0;
        for (int y = 0; y < page.Height; y++)
        {
            for (int x = 0; x < page.Width; x++)
            {
                covered += (background - page.At(x, y).Red) / (background - ink);
            }
        }

        return covered;
    }

    /// <summary>How many pixels of the page are not the background.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count.</returns>
    private static int Inked(RasterisedPage page)
    {
        int inked = 0;
        for (int y = 0; y < page.Height; y++)
        {
            for (int x = 0; x < page.Width; x++)
            {
                if (page.At(x, y) != PngRasteriser.PageBackground)
                {
                    inked++;
                }
            }
        }

        return inked;
    }

    /// <summary>
    /// An <see cref="IFontFaceSource"/> over one hand-assembled face at id 0, answering FS-06 §14's
    /// flags with whatever the case under test is about and counting how often it is asked.
    /// </summary>
    private sealed class StyledFaceSource(byte[] face, SyntheticStyle synthetic) : IFontFaceSource
    {
        /// <summary>How many times <see cref="SyntheticStyleOf"/> has been called.</summary>
        internal int SyntheticAsks { get; private set; }

        /// <inheritdoc/>
        public ReadOnlyMemory<byte> FaceBytes(int fontId) => fontId == 0
            ? face
            : throw new ArgumentOutOfRangeException(nameof(fontId), fontId, "only font 0 exists here.");

        /// <inheritdoc/>
        public SyntheticStyle SyntheticStyleOf(int fontId)
        {
            if (fontId != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fontId), fontId, "only font 0 exists here.");
            }

            SyntheticAsks++;
            return synthetic;
        }
    }
}
