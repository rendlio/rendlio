using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Harness.Pipeline;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/pdf-raster-agreement</c> — the raster half. FS-07's Fixtures row asks for
/// "PNG at 600 dpi vs rasterised PDF page: pixel diff below harness threshold, over a display list
/// carrying all three <c>cap</c> and all three <c>join</c> values". The rasterised-PDF side of that
/// comparison is FS-13 §3 step 2's, and it is not written yet — though since RE-1099 it is
/// reachable from here, this project referencing <c>tests/Rendlio.Harness.Pipeline</c> for step 2's
/// renderer and step 4's SSIM definitions; RE-976 owns the diff itself. What this suite owns is the
/// PNG side — the page at 600 dpi, pinned, with its glyphs measured against the very positions
/// <see cref="GlyphPlacement.Resolve(IrTextOp)"/> hands the vector back-end.
/// </summary>
/// <remarks>
/// <para>
/// <b>The oracle is the fixture's README, and it is shared.</b>
/// <c>tests/Rendlio.Render.Pdf.Tests/PdfRasterAgreementFixtureTests</c> transcribes the same glyph
/// table out of the same file and holds it against <c>GlyphPlacement.Resolve</c>; this suite
/// transcribes it and holds the ink against it. Neither side compares itself with the other — the
/// two compare themselves with one written-down answer, which is what "used identically by the PDF
/// and PNG paths" reduces to while there is no pixel diff between them.
/// </para>
/// <para>
/// <b>What is pinned, and at which resolution.</b> The row's own resolution is 600 dpi and the
/// digests below are taken there, because that is the page the gated half will diff. The structural
/// probes run at 288 dpi (4 px per pt, so every probe point in this file is a whole pixel) and the
/// glyph comparison at 144 dpi, for the reason <c>Fs07TextPlacementFixtureTests</c> gives for its
/// own two resolutions: a claim about where ink lands does not need the resolution a byte pin does,
/// and a 2400 × 1800 surface per assertion would buy nothing.
/// </para>
/// <para>
/// <b>The cap and join values are carried by the display list and drawn.</b> §11's per-value
/// mapping is measured on purpose-built geometry by <c>Fs07OpMappingTests</c> and is not re-proved
/// here; what this fixture adds is that all six reach ONE page, that the three caps are separable
/// on it by pixel, and that every one of the six is inside the pinned digest — so a back-end that
/// started drawing a bevel as a miter moves the pin whether or not a probe was aimed at it.
/// </para>
/// </remarks>
public sealed class Fs07RasterAgreementFixtureTests
{
    /// <summary>FS-07's row for this fixture: the resolution the pinned page is taken at.</summary>
    private const int RowDpi = 600;

    /// <summary>Four pixels per point, so every probe below is a whole pixel.</summary>
    private const int ProbeDpi = 288;

    /// <summary>Two pixels per point — the glyph comparison's resolution.</summary>
    private const int GlyphDpi = 144;

    /// <summary>The page the README describes.</summary>
    private const double WidthPt = 288.0;

    private const double HeightPt = 216.0;

    /// <summary>The run's em size and colour, from the README's "The run".</summary>
    private const double SizePt = 32.0;

    private const uint Ink = 0x1F3864FFu;

    /// <summary>The gids of the run, in the README's order.</summary>
    private static readonly ushort[] Gids = [33, 59, 109, 111];

    /// <summary>The <c>xAbs</c> column of the README's glyph table — transcribed, never resolved.</summary>
    private static readonly double[] AbsoluteX = [20.0, 35.375, 53.2969, 72.6094];

    /// <summary>Its <c>yAbs</c> column.</summary>
    private static readonly double[] AbsoluteY = [192.0, 192.0, 186.0, 192.0];

    /// <summary>The advances the README tabulates, in points.</summary>
    private static readonly double[] Advances = [17.375, 15.9219, 16.8125, 16.875];

    /// <summary>The even-odd fill's colour, and the clipped rectangle's — the README's op table.</summary>
    private static readonly SKColor Star = new(0xED, 0x7D, 0x31, 0xFF);

    private static readonly SKColor Clipped = new(0xFF, 0xC0, 0x00, 0xFF);

    /// <summary>
    /// The committed page at the row's own resolution: SHA-256 of the raw <c>Rgba8888</c> surface,
    /// and the length and SHA-256 of its §10.3 encode. <b>One table, both platforms.</b>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not an oracle — nothing outside this repository knows what SkiaSharp 3.119.0 should
    /// rasterise this display list to. A change detector, for exactly what FS-07 §8 forbids: bytes
    /// moving without a commit, and bytes that depend on the platform. It is also the only
    /// assertion in this file that covers every one of the six cap and join values at once, and the
    /// dash phase, the nested clip and the alpha composite besides — anything that moves a pixel of
    /// this page moves it.
    /// </para>
    /// <para>
    /// <b>The miter <em>limit</em> is not in that list, and its absence is deliberate.</b> A limit
    /// is only visible where a join's miter ratio exceeds it, and no join on this page is close: the
    /// chevron's sharpest vertex (48, 20) meets at an interior angle of 126.87°, ratio
    /// <c>1/sin(63.435°)</c> = 1.118, and the <c>L</c>→<c>C</c> join at (84, 38) is 1.0006. Every
    /// limit from about 1.12 upward draws this page identically, so a rasteriser that stopped
    /// reading <see cref="EmitterStrokeState.MiterLimit"/> and took Skia's own default of 4 would
    /// not move a byte here — measured, not reasoned: <c>StrokeMiter = 4.0f</c> leaves this suite
    /// green and only a gross <c>1.0f</c> moves a pixel. Filed as RE-982. What IS covered: the
    /// constant's value, by the vector suite's literal <c>" 10 M"</c> beside the operand it spells
    /// from the same field, and the six cap/join values themselves — at ratio 1.118 with a 4 pt
    /// half-width a miter↔bevel swap moves a sliver about 3.9 px deep at 600 dpi.
    /// </para>
    /// </remarks>
    private static readonly (int Dpi, string RasterDigest, int EncodedLength, string EncodedDigest)[] Pinned =
    [
        (RowDpi, "99be10f35d6bfc4257faff6c4458f7386b5c543cbc5f357e1a9c96ce6c8b4843", 80927, "15012a7001550249907428421d55235912bb2dc050b7ac7ee997862cfd530d6f"),
    ];

    [Fact]
    public void Every_glyph_rests_where_the_shared_placement_puts_it()
    {
        // The raster half of the fixture's subject. The right-hand side is the fixture's own run
        // played by the rasteriser, which resolves positions through GlyphPlacement.Resolve; the
        // left is the same four gids drawn directly at the README's transcribed positions, through
        // a second, independent decoder of the same face (ReferenceText takes its outlines from the
        // platform's scaler, not from §11's glyf reader). Either of §4's wrong readings — the
        // advance applied before its glyph, or an offset moving the pen — puts glyphs somewhere the
        // transcription does not, and the two pages differ.
        using RasterisedPage drawn = Rasterise(TextOnly(), GlyphDpi);
        using RasterisedPage reference = Reference();

        AssertSamePicture(reference, drawn, "the resolved run and the README's positions");
    }

    [Fact]
    public void The_readmes_glyph_table_is_what_the_shared_placement_resolves()
    {
        // The transcription is only an oracle while it still is the shared function's answer. The
        // vector half of this fixture asserts the same thing over the same README table, which is
        // the whole of what "used identically by the PDF and PNG paths" can be measured as while
        // the pixel diff is gated: two back-ends, one written-down set of origins, each side held
        // against it rather than against the other.
        GlyphOrigin[] resolved = GlyphPlacement.Resolve(Run());

        Assert.Equal(AbsoluteX.Length, resolved.Length);
        for (int k = 0; k < resolved.Length; k++)
        {
            Assert.Equal(AbsoluteX[k], resolved[k].XPt, 4);
            Assert.Equal(AbsoluteY[k], resolved[k].YPt, 4);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Every_number_the_README_tabulates_is_the_number_this_suite_transcribed(int k)
    {
        // Two copies of one set of numbers is how an oracle rots: the table could be edited to
        // whatever a wrong implementation produced and every assertion above would stay green,
        // because what gates them is the arrays in this file. Located by its index and gid, with
        // every number on the one line, so cells that appear in the file in different rows cannot
        // satisfy it while describing a pairing that is wrong.
        string cell = FormattableString.Invariant($"| {k} | {Gids[k]} |");
        string row = Assert.Single(
            Readme().Split('\n'),
            line => line.StartsWith(cell, StringComparison.Ordinal));

        foreach (string number in new[]
        {
            FormattableString.Invariant($"| {Advances[k]} |"),
            FormattableString.Invariant($"| **{AbsoluteX[k]}** |"),
            FormattableString.Invariant($"| **{AbsoluteY[k]}** |"),
        })
        {
            Assert.Contains(number, row, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Each_glyphs_ink_rests_on_the_baseline_its_dy_puts_it_on()
    {
        // The readable form of the claim above, and the one that says what the picture looks like.
        // None of "Reno"'s four letters has a descender, so the bottom-most ink under each glyph is
        // that glyph's own baseline; the round letters overshoot it by a fraction of a point, which
        // is what the tolerance is for. The raised glyph is 6 pt — 12 px here — off the run's
        // baseline, so a run drawn flat is nowhere near.
        using RasterisedPage raster = Rasterise(TextOnly(), GlyphDpi);

        for (int k = 0; k < Gids.Length; k++)
        {
            // A band inset 2 pt from each end of the glyph's advance, so a neighbour pulled left by
            // its own dx cannot put ink in this glyph's column.
            int from = Pixels(AbsoluteX[k] + 2.0, GlyphDpi);
            int to = Pixels(AbsoluteX[k] + Advances[k] - 2.0, GlyphDpi);

            int bottom = BottomMostInkRow(raster, from, to);
            int expected = Pixels(AbsoluteY[k], GlyphDpi);

            Assert.True(
                Math.Abs(bottom - expected) <= 2,
                FormattableString.Invariant(
                    $"glyph {k} (gid {Gids[k]}) rests at row {bottom}; its dy puts its baseline at row {expected}, from yAbs {AbsoluteY[k]} pt."));
        }
    }

    [Fact]
    public void The_nested_clip_intersects_and_is_given_back()
    {
        // §11's ClipRect row is canvas.ClipRect(rect, SKClipOperation.Intersect) inside a
        // Save/Restore pair; §4's is `q`/`re W n`/`Q`. The fixture's inner clip is the left half of
        // the outer one and the even-odd fill straddles both, so a back-end that replaced the clip
        // instead of intersecting it, or that failed to pop, draws a different page while every op
        // is still present. Measured as a bounding box rather than at a point: a leak of any size
        // in any direction moves it.
        using RasterisedPage raster = Rasterise(Page(), ProbeDpi);

        (int MinX, int MinY, int MaxX, int MaxY) box = BoundingBox(raster, Star);

        // The inner clip is x ∈ [186, 222] and y ∈ [24, 72] pt; the star's own extent is wider and
        // taller than that on all four sides, so all four edges of the box are the clip's.
        Assert.InRange(box.MinX, Pixels(186.0, ProbeDpi), Pixels(186.0, ProbeDpi) + 2);
        Assert.InRange(box.MaxX, Pixels(222.0, ProbeDpi) - 2, Pixels(222.0, ProbeDpi));
        Assert.InRange(box.MinY, Pixels(24.0, ProbeDpi), Pixels(24.0, ProbeDpi) + 2);
        Assert.InRange(box.MaxY, Pixels(72.0, ProbeDpi) - 2, Pixels(72.0, ProbeDpi));

        // The rectangle drawn after the inner `Q` reaches past the inner clip's right edge, so it
        // is only visible at all if the inner clip was given back — and it stops at the OUTER
        // clip's right edge at 258 pt although the op itself runs to 268, so the outer one is still
        // in force. One op, both halves of the nesting rule.
        (int MinX, int MinY, int MaxX, int MaxY) rect = BoundingBox(raster, Clipped);

        Assert.InRange(rect.MinX, Pixels(228.0, ProbeDpi), Pixels(228.0, ProbeDpi) + 2);
        Assert.InRange(rect.MaxX, Pixels(258.0, ProbeDpi) - 2, Pixels(258.0, ProbeDpi));
        Assert.True(
            rect.MinX > Pixels(222.0, ProbeDpi),
            "the clipped rectangle starts left of the inner clip's right edge, so this proves nothing about the pop.");
    }

    [Fact]
    public void The_even_odd_fill_leaves_the_pentagrams_core_unpainted()
    {
        // PDF has no operand for the winding rule, it has two operators; Skia spells the same
        // choice as SKPathFillType.EvenOdd. The fixture's fill is a pentagram, whose core has
        // winding number 2 and crossing count 4 — inside under nonzero, outside under even-odd — so
        // the two rules are different pixels here rather than two spellings of one picture, and a
        // back-end that defaulted to the other one paints the core.
        using RasterisedPage raster = Rasterise(Page(), ProbeDpi);

        // The core's centre, 4 pt from the pentagram's own centre and well inside a core whose
        // circumradius is 17.5 pt — and inside both clips, so the check is about the fill rule.
        Assert.Equal(PngRasteriser.PageBackground, At(raster, 218.0, 52.0));

        // The firing control: the arm that reaches out towards the same side IS painted, so the
        // probe above is reading an unpainted core rather than an unpainted page.
        Assert.Equal(Star, At(raster, 198.0, 44.0));
    }

    [Fact]
    public void The_three_caps_are_three_different_pictures_on_this_page()
    {
        // The three strokePaths are one path 40 pt apart, so everything but the cap, the join, the
        // dash and the colour is held constant — which is what makes a probe behind the shared
        // start point a measurement of the cap alone. A butt cap ends at the endpoint; a round one
        // reaches half the stroke width past it in a semicircle; a square one reaches the same
        // distance but fills the corners the semicircle does not.
        using RasterisedPage raster = Rasterise(Page(), ProbeDpi);

        // 2 pt back along the path's own direction: outside a butt cap, inside the other two.
        Assert.Equal(PngRasteriser.PageBackground, At(raster, 10.2111, 38.8944));
        Assert.NotEqual(PngRasteriser.PageBackground, At(raster, 10.2111, 78.8944));
        Assert.NotEqual(PngRasteriser.PageBackground, At(raster, 10.2111, 118.8944));

        // 3.4 pt back AND 3.4 pt to the side: 4.81 pt from the endpoint, so outside a round cap of
        // radius 4 and inside the square cap's corner. This is what separates round from square.
        Assert.Equal(PngRasteriser.PageBackground, At(raster, 10.4795, 42.5616));
        Assert.Equal(PngRasteriser.PageBackground, At(raster, 10.4795, 82.5616));
        Assert.NotEqual(PngRasteriser.PageBackground, At(raster, 10.4795, 122.5616));

        // And the strokes are where the probes assume: same path, 40 pt apart, one stroke width.
        List<IrStrokePathOp> strokes = [.. Page().Ops.OfType<IrStrokePathOp>()];
        Assert.Equal([IrLineCap.Butt, IrLineCap.Round, IrLineCap.Square], [.. strokes.Select(stroke => stroke.Cap)]);
        Assert.All(strokes, stroke => Assert.Equal(8.0, stroke.WidthPt));
        Assert.Equal(
            [40.0, 40.0],
            [
                strokes[1].Path[0].Args[1] - strokes[0].Path[0].Args[1],
                strokes[2].Path[0].Args[1] - strokes[1].Path[0].Args[1],
            ]);
    }

    [Fact]
    public void The_translucent_band_composites_over_the_glyphs_it_covers()
    {
        // FS-07 §5's alpha, from the raster side: §11 paints the colour with its alpha and Skia
        // composites, where §4 names an ExtGState and a viewer does. The fixture's band covers the
        // lower part of the run and not its ascenders, so the same ink appears twice on one page —
        // once as itself and once under the band — and a back-end that dropped the alpha, or that
        // painted the band opaque, changes one of the two.
        using RasterisedPage raster = Rasterise(Page(), ProbeDpi);

        SKColor ink = new(0x1F, 0x38, 0x64, 0xFF);
        int bandTop = Pixels(176.0, ProbeDpi);

        Assert.Contains(
            Rows(raster, 0, bandTop - 1),
            row => row.Any(colour => colour == ink));

        // Under the band the same ink is composited with a half-opaque blue, so nothing inside it
        // is the ink itself...
        Assert.DoesNotContain(
            Rows(raster, bandTop + 1, Pixels(204.0, ProbeDpi) - 1),
            row => row.Any(colour => colour == ink));

        // ...and the band over the bare page is the blend of its own colour with white, which is
        // what says the alpha reached the paint rather than being dropped to opaque.
        SKColor blended = At(raster, 130.0, 200.0);
        Assert.NotEqual(new SKColor(0x44, 0x72, 0xC4, 0xFF), blended);
        Assert.InRange(blended.Red, 159, 163);
        Assert.InRange(blended.Green, 182, 186);
        Assert.InRange(blended.Blue, 223, 227);
    }

    [Fact]
    public void The_page_rasterises_to_the_same_pixels_twice()
    {
        // FS-00 §3 R4 in the sense this front owns: nothing carried between two rasterisations
        // changes the second one. This page adds the two things most likely to become state that
        // survives an op — the per-page face and outline caches, and the dash path effect — to the
        // ones PNG/text-placement already covers.
        IrPage page = Page();

        using RasterisedPage first = Rasterise(page, ProbeDpi);
        using RasterisedPage second = Rasterise(page, ProbeDpi);

        AssertSamePicture(first, second, "one page rasterised twice");
    }

    [Fact]
    public void The_page_rasterises_and_encodes_to_the_bytes_both_platforms_assert_against()
    {
        // FS-07 §8's cross-compare at this row's own resolution, in the form
        // Fs07TextPlacementFixtureTests gives it at 144 and 300: one table of constants that the
        // win-x64 run and the linux-x64 run each assert against — never against each other, for the
        // reason spec/fixtures/TXT/subset-determinism's README gives.
        List<string> moved = [];
        foreach ((int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            (string raster, byte[] encoded) = Digests(dpi);
            string encodedSha = Sha256(encoded);

            if (!string.Equals(raster, rasterDigest, StringComparison.Ordinal)
                || encoded.Length != encodedLength
                || !string.Equals(encodedSha, encodedDigest, StringComparison.Ordinal))
            {
                moved.Add(FormattableString.Invariant(
                    $"({dpi}, \"{raster}\", {encoded.Length}, \"{encodedSha}\"),"));
            }
        }

        Assert.True(
            moved.Count == 0,
            "PNG/pdf-raster-agreement's pinned raster moved. A deliberate change — the fixture, the "
            + "glyf reader, the encoder options, or a SkiaSharp bump — replaces the whole Pinned "
            + "table below AND the table in the fixture's README, and the Linux leg "
            + "(tools/linux-gate/linux-gate.ps1 engine) re-runs before it is believed. A move that "
            + "is red on ONE platform only is not a stale pin: it is the disagreement this fixture "
            + "exists to catch, and it is reported with both digests rather than tolerated.\n"
            + string.Join("\n", moved));
    }

    [Fact]
    public void The_fixtures_readme_quotes_the_same_pins_this_suite_asserts()
    {
        // The README carries the table as prose, a second copy of Pinned that nothing else keeps in
        // step: whoever re-blesses the constants leaves the prose describing bytes that no longer
        // exist. A reader of the fixture meets the prose first, so it is asserted against the
        // constants rather than trusted alongside them — one row at a time, all four values on one
        // line, so two values that appear in different rows cannot satisfy it.
        string[] lines = Readme().Split('\n');

        foreach ((int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            string bare = encodedLength.ToString(CultureInfo.InvariantCulture);
            string grouped = encodedLength.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', ' ');
            string dpiCell = FormattableString.Invariant($"| {dpi} |");

            Assert.True(
                lines.Any(line =>
                    line.StartsWith(dpiCell, StringComparison.Ordinal)
                    && line.Contains(rasterDigest, StringComparison.Ordinal)
                    && line.Contains(encodedDigest, StringComparison.Ordinal)
                    && (line.Contains(grouped, StringComparison.Ordinal)
                        || line.Contains(bare, StringComparison.Ordinal))),
                FormattableString.Invariant(
                    $"spec/fixtures/PNG/pdf-raster-agreement/README.md has no row starting {dpiCell} that carries {rasterDigest}, {grouped} and {encodedDigest}, so its pinned table no longer describes the bytes this suite asserts."));
        }
    }

    [Fact]
    public void The_pinned_page_is_the_row_s_own_resolution_and_the_top_of_section_10_1s_range()
    {
        // FS-07's row says 600 dpi and §10.1's range stops there, so this is the page the gated
        // half will diff and the most demanding one either back-end draws. Stated rather than left
        // implicit because the pin above would be just as green at 96.
        Assert.Equal(600, Assert.Single(Pinned).Dpi);
        Assert.True(PngGeometry.IsSupportedDpi(RowDpi));
        Assert.False(PngGeometry.IsSupportedDpi(RowDpi + 1));

        Assert.Contains("600 dpi", Readme(), StringComparison.Ordinal);
    }

    /// <summary>The fixture's page reduced to its background and its one text run.</summary>
    /// <returns>The page.</returns>
    /// <remarks>
    /// The strokes are dropped so that a claim about where the run's ink stops cannot be answered
    /// by a line drawn across the page, and the translucent band so that the ink under it is the
    /// ink. The ops are the committed ones, not rebuilt: what is under test is what the rasteriser
    /// does with the display list on disk.
    /// </remarks>
    private static IrPage TextOnly()
    {
        IrPage page = Page();

        return new IrPage(page.WidthPt, page.HeightPt, [page.Ops[0], page.Ops.OfType<IrTextOp>().First()]);
    }

    /// <summary>The oracle: the four gids at the README's transcribed positions, drawn directly.</summary>
    /// <returns>The reference page.</returns>
    private static RasterisedPage Reference()
    {
        SKPoint[] positions =
        [
            .. AbsoluteX.Zip(AbsoluteY, static (x, y) => new SKPoint((float)x, (float)y)),
        ];

        return new RasterisedPage(ReferenceText.Draw(
            WidthPt,
            HeightPt,
            GlyphDpi,
            Gids,
            positions,
            SizePt,
            Ink,
            ReferenceText.Unconfigured));
    }

    /// <summary>Rasterises a page through the Carlito seam at a resolution.</summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The rasterised page.</returns>
    private static RasterisedPage Rasterise(IrPage page, int dpi) => new(page, dpi, new CarlitoFaceSource());

    /// <summary>
    /// The committed page rasterised at a resolution: the raw surface's SHA-256 and its §10.3
    /// encode.
    /// </summary>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The raw digest and the encoded PNG.</returns>
    private static (string RasterDigest, byte[] Encoded) Digests(int dpi)
    {
        using SKSurface surface = PngRasteriser.RasterisePage(Page(), dpi, new CarlitoFaceSource());

        using SKPixmap pixels = surface.PeekPixels()
            ?? throw new InvalidOperationException("the rasterised surface's pixels cannot be read directly.");

        return (Convert.ToHexStringLower(SHA256.HashData(pixels.GetPixelSpan())), PngEncoding.Encode(surface));
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A length in points as a whole pixel at a resolution.</summary>
    /// <param name="valuePt">The length.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The pixel index.</returns>
    private static int Pixels(double valuePt, int dpi) => (int)Math.Round(valuePt * dpi / 72.0);

    /// <summary>The colour at a point given in points.</summary>
    /// <param name="raster">The page.</param>
    /// <param name="xPt">The x coordinate, pt.</param>
    /// <param name="yPt">The y coordinate, pt.</param>
    /// <returns>The colour.</returns>
    private static SKColor At(RasterisedPage raster, double xPt, double yPt) =>
        raster.At(Pixels(xPt, ProbeDpi), Pixels(yPt, ProbeDpi));

    /// <summary>The tightest box holding every pixel of one exact colour.</summary>
    /// <param name="raster">The page.</param>
    /// <param name="colour">The colour, matched exactly so anti-aliased edges are excluded.</param>
    /// <returns>The box, in pixels, inclusive.</returns>
    private static (int MinX, int MinY, int MaxX, int MaxY) BoundingBox(RasterisedPage raster, SKColor colour)
    {
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;

        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                if (raster.At(x, y) != colour)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        Assert.True(minX <= maxX, FormattableString.Invariant($"no pixel of the page is {colour}."));

        return (minX, minY, maxX, maxY);
    }

    /// <summary>The page's rows over an inclusive band, each as its colours left to right.</summary>
    /// <param name="raster">The page.</param>
    /// <param name="fromY">First row.</param>
    /// <param name="toY">Last row.</param>
    /// <returns>One entry per row.</returns>
    private static IEnumerable<SKColor[]> Rows(RasterisedPage raster, int fromY, int toY)
    {
        for (int y = Math.Max(0, fromY); y <= Math.Min(raster.Height - 1, toY); y++)
        {
            var row = new SKColor[raster.Width];
            for (int x = 0; x < raster.Width; x++)
            {
                row[x] = raster.At(x, y);
            }

            yield return row;
        }
    }

    /// <summary>The lowest row carrying ink within a column range, or −1 when the range is blank.</summary>
    /// <param name="raster">The page.</param>
    /// <param name="fromX">First column, inclusive.</param>
    /// <param name="toX">Last column, inclusive.</param>
    /// <returns>The row index.</returns>
    private static int BottomMostInkRow(RasterisedPage raster, int fromX, int toX)
    {
        for (int y = raster.Height - 1; y >= 0; y--)
        {
            for (int x = Math.Max(0, fromX); x <= Math.Min(raster.Width - 1, toX); x++)
            {
                if (raster.At(x, y) != PngRasteriser.PageBackground)
                {
                    return y;
                }
            }
        }

        return -1;
    }

    private static void AssertSamePicture(RasterisedPage left, RasterisedPage right, string because)
    {
        Assert.Equal(left.Width, right.Width);
        Assert.Equal(left.Height, right.Height);

        for (int y = 0; y < left.Height; y++)
        {
            for (int x = 0; x < left.Width; x++)
            {
                Assert.True(
                    left.At(x, y) == right.At(x, y),
                    FormattableString.Invariant($"{because}, but they differ at ({x}, {y})."));
            }
        }
    }

    /// <summary>The fixture's README, as committed.</summary>
    /// <returns>Its text.</returns>
    private static string Readme() =>
        SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.RasterAgreementReadme);

    /// <summary>
    /// The harness seam the gated half will diff across is crossable from here, and the threshold
    /// it defers to is read rather than retyped.
    /// </summary>
    /// <remarks>
    /// <para>RE-1099 gave this project a <c>ProjectReference</c> to
    /// <c>tests/Rendlio.Harness.Pipeline</c> so that FS-07's row can compare a PNG against a
    /// rasterised PDF page in one process. Nothing compiled against it yet, which made the edge
    /// and its <c>InternalsVisibleTo</c> look like an unused reference a later cleanup would
    /// delete — and the same change withholds PdfPig's <b>compile</b> asset from this project, so
    /// "the grant composes" was a hand check rather than a gate. This row is the gate: it binds
    /// the members RE-976 needs and runs one of them.</para>
    /// <para>The threshold half is the part that earns its keep beyond the seam. FS-07's Fixtures
    /// row defers to "harness threshold" and FS-13 §3 step 4 states it; the fixture's README
    /// quotes it as <c>0.9700</c>. A number retyped beside a fixture is the drift FS-00 §10 calls
    /// silent approximation, so the README's copy is held against
    /// <c>RubricThresholds.SsimFloor</c> itself — which is the whole reason the row takes a
    /// project reference instead of a local <c>const</c>.</para>
    /// </remarks>
    [Fact]
    public void The_harness_threshold_and_ssim_primitives_are_reachable_across_the_new_seam()
    {
        // The README's number and the harness's number are one number. Searched as a token in the
        // whole file rather than matched per line, because the paragraph reflows and a line-shaped
        // predicate would go quietly true-of-nothing the next time it does.
        string token = "**" + RubricThresholds.SsimFloor.ToString("0.0000", CultureInfo.InvariantCulture) + "**";

        Assert.Equal(1, Readme().Split(token).Length - 1);

        // And the primitive runs, not merely binds: two identical planes are perfectly similar, so
        // a reachable-but-broken seam cannot pass as a reachable one. SsimParameters.WindowPx is
        // the window the measurement needs to fit inside.
        int side = SsimParameters.WindowPx;
        byte[] plane = [.. Enumerable.Range(0, side * side).Select(static i => (byte)(i * 7 % 256))];

        SsimMeasurement identical = Ssim.Compute(plane, plane, side, side);

        Assert.NotNull(identical.Mean);
        Assert.Equal(1.0, identical.Mean!.Value, 6);
        Assert.True(identical.Windows > 0, "the SSIM window did not fit the probe plane");

        // The two remaining members RE-976 crosses for. Named through the seam so that deleting
        // the reference is a build failure here rather than a discovery over there.
        Assert.Equal(typeof(Ssim).Assembly, typeof(RasterPairing).Assembly);
        Assert.Equal(
            1.0,
            RasterConstants.LumaRed + RasterConstants.LumaGreen + RasterConstants.LumaBlue,
            6);
    }

    private static IrPage Page() => Assert.Single(SpecFixtures.RasterAgreementInputDocument().Pages);

    private static IrTextOp Run() => Assert.Single(Page().Ops.OfType<IrTextOp>());
}
