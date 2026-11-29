using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's TextRun row reached through its public seam over a face that only the row's own
/// <c>glyf</c> reader can open: the proof that the pixels come out of the record and not out of the
/// platform's scaler, and the two refusals the seam owes for a face or a glyph id the record cannot
/// serve.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a synthetic face and not Carlito.</b> Every other text case in this project draws a
/// vendored face, and on those faces the reader and the scaler agree to the pixel for every glyph
/// drawn — which is what <c>TrueTypeFaceTests</c> measures and exactly why none of them can tell
/// which of the two routes the rasteriser took. A rasteriser that quietly went back to
/// <c>SKFont.GetGlyphPath</c> for every face would pass the digest pins on this platform and the
/// oracle comparisons on both, and FS-07 OPEN-14 would be reopened by the first Caladea glyph on a
/// Linux runner rather than here. A face carrying only the four tables the reader reads —
/// <c>head</c>, <c>maxp</c>, <c>loca</c>, <c>glyf</c> — is one SkiaSharp cannot build a typeface
/// from (no <c>hhea</c>, no <c>cmap</c>), measured below as the firing control, so a page drawn with
/// it was drawn from the record or not at all.
/// </para>
/// <para>
/// <b>The expected picture is a transcription, not a second rendering.</b> The face's em is 1024
/// and the run is 32 pt at 144 dpi, so one design unit is exactly 1/16 px and every edge of every
/// glyph lands on a whole pixel: a 512-unit square is a 32 px square, and an anti-aliased fill of
/// a polygon whose edges sit on pixel boundaries covers each pixel wholly or not at all. The
/// assertion is therefore exact — every pixel of the page is either the run's colour or the
/// background, by a rule written down from the record and FS-07 §4's positions — and it is the same
/// rule on every platform, which is the claim RE-937 makes.
/// </para>
/// </remarks>
public sealed class Fs07TextRecordRouteTests
{
    private const int TwoPixelsPerPoint = 144;

    /// <summary>The face's em: 1024, so that at 32 pt one design unit is 1/32 pt — 1/16 px at 144 dpi.</summary>
    private const ushort Upem = 1024;

    private const double SizePt = 32.0;

    private const double WidthPt = 60.0;

    private const double HeightPt = 50.0;

    private const uint Ink = 0x1F3864FFu;

    /// <summary>The run's pen origin and baseline, in points: (20, 80) px.</summary>
    private const double OriginXPt = 10.0;

    private const double BaselinePt = 40.0;

    /// <summary>A 512-unit square on the baseline, on-curve, in the format's y-up frame: 16 pt, 32 px.</summary>
    private static readonly SyntheticGlyf.Point[] Square =
    [
        new SyntheticGlyf.Point(0, 0, true),
        new SyntheticGlyf.Point(512, 0, true),
        new SyntheticGlyf.Point(512, 512, true),
        new SyntheticGlyf.Point(0, 512, true),
    ];

    /// <summary>The glyph ids of <see cref="Face"/>, by the record each holds.</summary>
    private const ushort SquareGid = 0;

    /// <summary>A composite: <see cref="SquareGid"/> at half scale — 256 units, 8 pt, 16 px.</summary>
    private const ushort HalfSquareGid = 1;

    /// <summary>An empty record: a glyph with an advance and nothing to draw.</summary>
    private const ushort EmptyGid = 2;

    /// <summary>
    /// The face: three records, long <c>loca</c>, and no table beyond the four the reader reads.
    /// </summary>
    private static readonly byte[] Face = SyntheticGlyf.Face(
        Upem,
        longLoca: true,
        SyntheticGlyf.Simple(Square),
        SyntheticGlyf.Composite(new SyntheticGlyf.Component(SquareGid, 0, 0, Transform: [0.5])),
        []);

    [Fact]
    public void A_face_only_the_glyf_reader_can_open_rasterises_to_the_picture_its_records_spell()
    {
        // The firing control first, and it is the premise of the whole case: SkiaSharp declines the
        // face, so the platform scaler cannot have drawn anything below, while the reader accepts
        // it. A platform on which SkiaSharp opened a four-table sfnt would make this case unable to
        // tell the two routes apart, and that is worth a red rather than a quiet pass.
        using (var data = SKData.CreateCopy(Face))
        {
            using var typeface = SKTypeface.FromData(data, 0);
            Assert.True(
                typeface is null,
                "SkiaSharp built a typeface over a face carrying only head, maxp, loca and glyf, so "
                + "this case can no longer tell the record route from the scaler route.");
        }

        Assert.True(TrueTypeFace.TryRead(Face, out _), "the glyf reader declined the synthetic face.");

        // The run: the square, then the empty glyph, then the half square — advances 20, 10 and 10 pt,
        // so FS-07 §4 puts their origins at 10, 30 and 40 pt. The empty glyph is there so that a
        // glyph with nothing to draw is met on this route too, and its advance carries.
        RecordingFaceSource faces = new(Face);
        IrTextOp run = new(
            FontId: 0,
            SizePt: SizePt,
            Rgba: Ink,
            XPt: OriginXPt,
            YBaselinePt: BaselinePt,
            Dir: IrTextDirection.Ltr,
            Unicode: "a b",
            Glyphs: [new IrGlyph(SquareGid, 20.0, 0.0, 0.0), new IrGlyph(EmptyGid, 10.0, 0.0, 0.0), new IrGlyph(HalfSquareGid, 10.0, 0.0, 0.0)]);

        using RasterisedPage raster = new(new IrPage(WidthPt, HeightPt, [run]), TwoPixelsPerPoint, faces);

        Assert.Equal(120, raster.Width);
        Assert.Equal(100, raster.Height);
        Assert.Equal([0], faces.Asked);

        // The expected picture, transcribed: the square's origin is (20, 80) px and it rises 32 px
        // above the baseline, so it covers x in [20, 52) and y in [48, 80); the half square's origin
        // is (80, 80) px and it covers x in [80, 96) and y in [64, 80). Nothing else is ink.
        SKColor ink = new(0x1F, 0x38, 0x64, 0xFF);
        int inked = 0;
        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                bool inSquare = x >= 20 && x < 52 && y >= 48 && y < 80;
                bool inHalfSquare = x >= 80 && x < 96 && y >= 64 && y < 80;
                SKColor expected = inSquare || inHalfSquare ? ink : PngRasteriser.PageBackground;
                SKColor actual = raster.At(x, y);

                Assert.True(
                    actual == expected,
                    FormattableString.Invariant(
                        $"at ({x}, {y}) the page is {actual} where the records spell {expected}: the row did not draw the face's own glyf records at FS-07 §4's positions."));

                if (actual != PngRasteriser.PageBackground)
                {
                    inked++;
                }
            }
        }

        // And the two squares are the whole of the ink: 32 × 32 plus 16 × 16 pixels.
        Assert.Equal(1024 + 256, inked);
    }

    [Fact]
    public void A_face_whose_loca_cannot_index_its_glyphs_is_refused_through_the_seam()
    {
        // RasterisePage documents InvalidOperationException for a malformed glyf or loca, and the
        // refusal has to come out of the public seam with the table named — not out of the scaler
        // fallback as "not a typeface", which is what a rasteriser that handed every declined face
        // to SkiaSharp would say instead. maxp claims three glyphs; loca indexes one.
        (byte[] glyf, byte[] loca) = SyntheticGlyf.Outlines(longLoca: true, [SyntheticGlyf.Simple(Square)]);
        byte[] malformed = SyntheticGlyf.Assemble(
            0x00010000,
            ("head", SyntheticGlyf.Head(Upem, 1)),
            ("maxp", SyntheticGlyf.Maxp(3)),
            ("loca", loca),
            ("glyf", glyf));

        RecordingFaceSource faces = new(malformed);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => new RasterisedPage(new IrPage(WidthPt, HeightPt, [Run(SquareGid)]), TwoPixelsPerPoint, faces));

        Assert.Contains("loca is 8 bytes; 3 glyphs in the long format need 16", failure.Message, StringComparison.Ordinal);
        Assert.Contains("FS-00 §10", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("typeface", failure.Message, StringComparison.Ordinal);
        Assert.Equal([0], faces.Asked);
    }

    [Fact]
    public void A_glyph_id_past_the_face_is_refused_through_the_seam_rather_than_drawn_as_nothing()
    {
        // The IR's glyph ids come from a shaper over the face the fontId names, so an id the face
        // does not have is a wiring fault; a page quietly missing the glyph is the deviation FS-00
        // §10 forbids. The reader refuses it, and the refusal has to reach the caller of the seam.
        RecordingFaceSource faces = new(Face);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => new RasterisedPage(new IrPage(WidthPt, HeightPt, [Run(gid: 7)]), TwoPixelsPerPoint, faces));

        Assert.Contains("Glyph 7 was asked of a face whose loca covers 3 glyphs", failure.Message, StringComparison.Ordinal);
        Assert.Contains("FS-00 §10", failure.Message, StringComparison.Ordinal);
        Assert.Equal([0], faces.Asked);
    }

    /// <summary>A one-glyph run at the origin and size every case here uses.</summary>
    /// <param name="gid">The glyph id.</param>
    /// <returns>The op.</returns>
    private static IrTextOp Run(ushort gid) => new(
        FontId: 0,
        SizePt: SizePt,
        Rgba: Ink,
        XPt: OriginXPt,
        YBaselinePt: BaselinePt,
        Dir: IrTextDirection.Ltr,
        Unicode: "a",
        Glyphs: [new IrGlyph(gid, 20.0, 0.0, 0.0)]);

    /// <summary>An <see cref="IFontFaceSource"/> over one hand-assembled face, at id 0, recording every call.</summary>
    private sealed class RecordingFaceSource(byte[] face) : IFontFaceSource
    {
        private readonly List<int> _asked = [];

        /// <summary>The font ids this source has been asked for, in order, including repeats.</summary>
        internal IReadOnlyList<int> Asked => _asked;

        /// <inheritdoc/>
        public SyntheticStyle SyntheticStyleOf(int fontId) => SyntheticStyle.None;

        /// <inheritdoc/>
        public ReadOnlyMemory<byte> FaceBytes(int fontId)
        {
            _asked.Add(fontId);

            if (fontId != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fontId), fontId, "This source carries one face, at id 0.");
            }

            return face;
        }
    }
}
