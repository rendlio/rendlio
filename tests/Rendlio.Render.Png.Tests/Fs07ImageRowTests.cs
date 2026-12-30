using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's <c>Image</c> row and §6's raster fallback, rule by rule: what a payload draws, that
/// it is decoded once per <c>imageId</c>, how the device rect is derived, and that every one of the
/// five ways the row can fail is a report entry rather than a throw.
/// </summary>
/// <remarks>
/// <para>
/// The subject here is a rule per row, not a document — the committed pages are
/// <c>spec/fixtures/PNG/image-resample</c>'s and <c>Fs07ImageResampleFixtureTests</c> owns them, and
/// the filter's own arithmetic is <c>MitchellResamplerTests</c>'. What this file adds is everything
/// between the two: the table lookup, the two decoders, the snap, the caching, the fallbacks and
/// the report.
/// </para>
/// <para>
/// <b>Every page here is 96 × 72 pt and every rect edge is a multiple of 12 pt</b>, which lands on
/// a whole device pixel at 96, 150 and 300 dpi alike (12 × dpi/72 is 16, 25 and 50). So a probe
/// reads as a claim about points, and no assertion depends on which way OPEN-24's snap rounded.
/// </para>
/// <para>
/// <b>The counting seam is the native-bytes hook.</b> FS-12 §7.4 has it called once with the
/// decoded raster's own size before each decode, so the number of positive calls <em>is</em> the
/// number of decodes — which is how "decoded once, cached per imageId" is measured without
/// widening anything for a test.
/// </para>
/// </remarks>
public sealed class Fs07ImageRowTests
{
    private const int Dpi = 96;

    private const double PageWidthPt = 96.0;

    private const double PageHeightPt = 72.0;

    /// <summary>The backdrop a translucent payload is composited over.</summary>
    private const uint Amber = 0xFFCC00FFu;

    private const uint White = 0xFFFFFFFFu;

    [Fact]
    public void An_image_op_is_drawn_and_no_overload_refuses_one()
    {
        // The throw this row replaced: until RE-1232 every route through this front raised
        // NotSupportedException for an `image` op, naming F-PDF-images and OPEN-7. Both halves are
        // asserted — that the table-bearing overload draws the payload's own colour, and that the
        // overloads without a table no longer throw for the op they cannot resolve.
        IrImageOp op = new(0, new IrRect(12.0, 12.0, 24.0, 24.0));
        PngImageTable images = Table(Payloads.Grey(0x40, 0x60, 0x80));

        using RasterisedPage drawn = Rasterise(images, op);

        // 12 pt at 96 dpi is device pixel 16, and 24 pt is 32 wide — so the rect is 16..48 and a
        // probe at its middle is inside it by 16 pixels on every side.
        Assert.Equal(new SKColor(0x40, 0x60, 0x80, 0xFF), drawn.At(32, 32));

        // A 1 × 1 payload upscales to one colour everywhere, so the rect's own corners carry it too
        // — which is what makes the probe above a claim about the rect and not about its centre.
        Assert.Equal(new SKColor(0x40, 0x60, 0x80, 0xFF), drawn.At(16, 16));
        Assert.Equal(new SKColor(0x40, 0x60, 0x80, 0xFF), drawn.At(47, 47));
        Assert.Equal(PngRasteriser.PageBackground, drawn.At(48, 48));

        using SKSurface seamless = PngRasteriser.RasterisePage(Page(op), Dpi);
        using SKSurface faced = PngRasteriser.RasterisePage(Page(op), Dpi, new CarlitoFaceSource());
        Assert.NotNull(seamless);
        Assert.NotNull(faced);
    }

    [Fact]
    public void The_op_the_frozen_nine_already_carried_draws_the_grey_its_payload_holds()
    {
        // FS-07 §6 names `spec/fixtures/IR/zorder-standard` as the fixture that already carries an
        // `image` op, and it has carried one since FS-08 §3.1 froze the nine — a real 1 × 1
        // truecolour PNG, mid-grey, inside a save/clipRect/restore over an A4 page. This is that
        // op drawn: the region the clip and the rect agree on is the payload's own colour, at
        // 150 dpi, which is FS-07 §10.1's default resolution.
        DocumentIr document = SpecFixtures.ZOrderStandardDocument();
        IrImage payload = Assert.Single(document.Images);
        Assert.Equal("png", payload.Codec);

        IrImageOp op = Assert.Single(document.Pages[0].Ops.OfType<IrImageOp>());
        Assert.Equal(new IrRect(220.0, 42.5, 160.0, 120.0), op.Rect);

        using RasterisedPage page = new(
            document.Pages[0],
            150,
            new EveryIdCarlitoFaceSource(),
            new PngImageTable(document.Images));

        // The payload's own pixel, decoded here rather than transcribed: the fixture's README calls
        // it mid-grey and the file is the authority on which grey.
        DecodedImage decoded = PngDecoder.Decode(payload.Bytes, 1_000_000L);
        Assert.Equal(1, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Null(decoded.Alpha);
        SKColor grey = new(decoded.Rgb[0], decoded.Rgb[1], decoded.Rgb[2], byte.MaxValue);

        // The rect is 458..792 x 89..339 in device pixels at 150 dpi (220 pt is 458.33 and 42.5 pt
        // is 88.54, each edge rounded half to even — OPEN-24's rule, whose own measurement is
        // below). Both probes are well inside it and both are clear of the dashed `strokePath` the
        // z-order draws OVER the image at layer 7, which spans 500..750 x 145..312: that op is
        // painted after this one and a probe under it would be measuring the chart series.
        Assert.Equal(grey, page.At(500, 120));
        Assert.Equal(grey, page.At(770, 100));

        // Opaque, so the composite is the payload and not a blend of it with the page background.
        Assert.Equal(byte.MaxValue, page.At(500, 120).Alpha);
    }

    [Fact]
    public void The_same_imageId_drawn_twice_decodes_once()
    {
        // §11's row: "decoded once, cached per imageId". Two ops, two rects, one decode — measured
        // through FS-12 §7.4's hook, which is called once per decode with the raster's own size.
        List<long> tracked = [];
        PngImageTable images = Table(Payloads.Grey(0x10, 0x20, 0x30), tracked.Add);

        using RasterisedPage page = Rasterise(
            images,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrImageOp(0, new IrRect(48.0, 12.0, 12.0, 12.0)));

        // One registration and one release: a second decode would have added a second pair. Eight bytes
        // for the one pixel: the decoded planes beside the RGBA copy made of them.
        Assert.Equal([8L, -8L], tracked);

        // And both ops drew, which is what keeps the count above from being satisfied by a page
        // that drew nothing.
        Assert.Equal(2, images.Outcomes.Count);
        Assert.All(images.Outcomes, outcome => Assert.Null(outcome.Fallback));
        Assert.Equal(new SKColor(0x10, 0x20, 0x30, 0xFF), page.At(32, 32));
        Assert.Equal(new SKColor(0x10, 0x20, 0x30, 0xFF), page.At(68, 20));
    }

    [Fact]
    public void One_payload_drawn_twice_at_one_size_rasterises_to_the_same_pixels()
    {
        // The other half of the cache's claim: decoding once must not make the second draw a
        // different picture from the first. The two rects are the same size and 36 pt apart, which
        // at 96 dpi is exactly 48 px — so the comparison is exact rather than approximate.
        PngImageTable images = Table(Payloads.AlphaQuad());

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrImageOp(0, new IrRect(12.0, 48.0, 24.0, 24.0)));

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Assert.Equal(page.At(16 + x, 16 + y), page.At(16 + x, 64 + y));
            }
        }

        // A firing control: the band is not two identical blank rectangles.
        Assert.NotEqual(page.At(16, 16), page.At(47, 47));
    }

    [Fact]
    public void A_translucent_payload_composites_over_what_is_already_there()
    {
        // FS-07 §5's alpha from the image side, and the rule §11's 1:1 blit inherits: SrcOver, the
        // page's only blend mode. The payload's bottom-left pixel is blue at alpha 128 and its
        // bottom-right is fully transparent, so the same backdrop shows through the two differently
        // — half-blended under one and untouched under the other.
        PngImageTable images = Table(Payloads.AlphaQuad());

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrFillRectOp(new IrRect(12.0, 12.0, 24.0, 24.0), Amber),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        // The rect is 16..48 in both axes; each source pixel covers a 16 px quadrant, and a probe
        // 4 px inside a quadrant's own corner is far enough from the filter's transition band to
        // be that pixel's colour.
        SKColor topLeft = page.At(19, 19);
        SKColor bottomRight = page.At(44, 44);
        SKColor bottomLeft = page.At(19, 44);

        // Opaque red over amber is red: a rasteriser that dropped the image would leave amber here.
        Assert.Equal(new SKColor(0xFF, 0x00, 0x00, 0xFF), topLeft);

        // Fully transparent over amber is amber, exactly — the one probe that would go black if a
        // transparent pixel's own RGB reached the page.
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), bottomRight);

        // Blue at alpha 128 over amber is neither: it keeps amber's red, loses its green and gains
        // blue, and every channel ends strictly between the two.
        Assert.Equal(byte.MaxValue, bottomLeft.Alpha);
        Assert.InRange(bottomLeft.Red, 0x70, 0x90);
        Assert.InRange(bottomLeft.Green, 0x50, 0x70);
        Assert.InRange(bottomLeft.Blue, 0x70, 0x90);
    }

    [Fact]
    public void An_opaque_payload_with_no_alpha_plane_draws_opaque()
    {
        // `PngDecoder` hands back a null alpha plane for an image every pixel of which is opaque —
        // FS-07 §6 row 4's SMask question asked from the decoder's side — and reading that as an
        // absent channel rather than as 255 would draw the picture as a hole. The gradient payload
        // is colour type 2 and takes exactly that branch.
        PngImageTable images = Table(Payloads.Gradient());

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Null(PngDecoder.Decode(Payloads.Gradient().Bytes, 1_000_000L).Alpha);

        for (int y = 17; y < 47; y++)
        {
            for (int x = 17; x < 47; x++)
            {
                Assert.Equal(byte.MaxValue, page.At(x, y).Alpha);
            }
        }

        // And it is a gradient rather than a flat field, so the assertion above is about a drawn
        // picture: blue is constant at 128 across the payload while red and green ramp.
        Assert.NotEqual(page.At(20, 20).Red, page.At(44, 20).Red);
        Assert.NotEqual(page.At(20, 20).Green, page.At(20, 44).Green);
    }

    [Theory]
    [InlineData(24.0)]
    [InlineData(24.2)]
    [InlineData(24.375)]
    [InlineData(24.6)]
    public void Two_crops_that_touch_leave_no_line_between_them(double seam)
    {
        // A cropped photograph is laid under a clip of its own, because its blocks begin before its
        // window. The clip lies on whole device pixels like the picture itself: with a soft edge, two
        // that meet at a fraction of a pixel would each cover a part of it and leave the paper through.
        SKColor ink = new(0x20, 0x40, 0x60, 0xFF);
        using RasterisedPage page = Rasterise(
            Table(Payloads.Grey(0x20, 0x40, 0x60)),
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(12.0, 12.0, seam - 12.0, 24.0)),
            new IrImageOp(0, new IrRect(6.0, 6.0, 42.0, 42.0)),
            new IrRestoreOp(),
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(seam, 12.0, 12.0, 24.0)),
            new IrImageOp(0, new IrRect(6.0, 6.0, 42.0, 42.0)),
            new IrRestoreOp());

        for (int x = 16; x < 46; x++)
        {
            Assert.Equal(ink, page.At(x, 30));
        }

        // The windows' own edges are where a picture's would be: 12 pt is device pixel 16.
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), page.At(15, 30));
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), page.At((int)Math.Round((seam + 12.0) * Dpi / 72.0) + 1, 30));
    }

    [Fact]
    public void The_clip_the_ops_before_it_established_still_bounds_an_image()
    {
        // §11's row blits at integer device coordinates, so the row resets the canvas' matrix for
        // the draw — and a reset matrix is the one operation on this path that could widen a clip.
        // It does not: a clip is in device space once it is set, and the row's own Save/Restore
        // pair sits inside whatever nesting the display list established (FS-08 §5). So the half of
        // the rectangle the clip excludes keeps exactly what was painted beneath it.
        //
        // `IR/zorder-standard` — the committed page that has carried an `image` op since FS-08 §3.1
        // froze the nine — sets a `clipRect` EQUAL to the image's own rect, so it cannot tell a
        // clipped draw from an unclipped one. This clip is half the rect, which can.
        PngImageTable images = Table(Payloads.Grey(0x20, 0x40, 0x60));

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(12.0, 12.0, 12.0, 24.0)),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrRestoreOp(),
            new IrFillRectOp(new IrRect(48.0, 12.0, 12.0, 12.0), Amber));

        SKColor ink = new(0x20, 0x40, 0x60, 0xFF);

        // The rect is 16..48 in both axes and the clip is its left half, 16..32.
        Assert.Equal(ink, page.At(20, 32));
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), page.At(44, 32));

        // The op drew, which is what stops the probe above from being satisfied by an image that
        // was never decoded: a clip excluding all of the rect and one excluding none of it report
        // the same outcome, and only one of them leaves white at that pixel.
        Assert.Equal(new PngImageOutcome(0, null), Assert.Single(images.Outcomes));

        // And the clip was given back: this fillRect is 64..80, outside the clip and outside the
        // image's rect, and it is painted after the document's own `restore`.
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), page.At(68, 20));

        // The control page, which carries two claims the page above cannot make.
        //
        // The first is the firing control, and it is the whole of what makes the second probe a
        // claim about the clip rather than about the rect: without the `clipRect` the payload is
        // drawn at that same pixel.
        //
        // The second is the row's own Save/Restore pair. §10.2's scale prefix is on the canvas for
        // every other row, and this one resets the matrix to blit at integer device coordinates —
        // so the pair has to put the prefix back. On the page above it would not have to: a
        // document `restore` re-establishes the matrix its `save` captured, which would hide a leak
        // from anything painted after it. Here there is no `save` to hide behind, and the trailing
        // fillRect is 48 pt → 64..80 device px under the prefix and 48..60 without it.
        using RasterisedPage unclipped = Rasterise(
            Table(Payloads.Grey(0x20, 0x40, 0x60)),
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrFillRectOp(new IrRect(48.0, 12.0, 12.0, 12.0), Amber));

        Assert.Equal(ink, unclipped.At(44, 32));
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), unclipped.At(68, 20));
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), unclipped.At(52, 16));
    }

    [Fact]
    public void A_jpeg_registers_what_its_decode_actually_holds_and_not_the_rasters_four_bytes()
    {
        // FS-12 §7 item 4's cap is denominated in bytes and §11.2's is denominated in pixels, so
        // the conversion between them is load-bearing — and for a JPEG it is not four. RE-1249's
        // decoder is not a row-at-a-time one and cannot be: a progressive frame's coefficients are
        // complete only after its last scan, so every block of every component is live before one
        // sample exists. `(5 × components) + 3` is the arithmetic (4 bytes a component of
        // coefficients, 1 a component of sample planes, 3 for the RGB plane) and PngImageDraw
        // carries it; FS-12 §11.2 carries the table.
        //
        // The fixture's JPEG is 32 × 32 and single-component, so this is 1024 × 8 = 8192 — against
        // the 4096 the raster's own four bytes a pixel would have registered. Pinned because the
        // whole point of the number is that it is not the obvious one: a later edit that "tidied"
        // it back to the raster's own four bytes would restore a four-fold understatement of
        // an attacker-controlled allocation, and nothing else in the tree would notice.
        IrImage baseline = Jpeg();
        List<long> tracked = [];
        PngImageTable images = Table(new IrImage(0, "jpeg", baseline.Sha256, baseline.Bytes), tracked.Add);

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal([8192L, -8192L], tracked);

        // The control: the registration is for a decode that happened. A refused payload registers
        // nothing, so an assertion about the number is only about the JPEG route if the route ran.
        Assert.Equal(new PngImageOutcome(0, null), Assert.Single(images.Outcomes));
        Assert.Equal(new SKColor(8, 8, 8, byte.MaxValue), page.At(20, 20));
    }

    [Fact]
    public void A_jpeg_payload_is_drawn_through_JpegDecoder_and_carries_its_own_grey_levels()
    {
        // §11's second decoder, which since RE-1249 is `Rendlio.Ir.JpegDecoder` rather than
        // `SKCodec`: FS-07 §6 row 2 needed a four-component frame's pixels for the PDF, so the
        // decode became first-party and this row calls the same one. The committed payload is
        // built so that the levels below hold whoever performs the inverse DCT: every 8 × 8 block
        // is uniform, so each is DC-only and its samples are `DC/8 + 128` with no rounding. That
        // is what makes this test a claim about the ROW rather than about either decoder — it
        // asserted the same sixteen levels before the swap and asserts them after it, which is
        // the property `JpegDecoderDifferentialTests` measures directly on this payload.
        // The sixteen levels are the sixteen the fixture's README tabulates.
        IrImage jpeg = Assert.Single(
            SpecFixtures.ImageResampleDocument().Images,
            image => image.Codec == "jpeg");

        // Over the fixture's own table, so the op names the id the committed document gave the
        // payload rather than one re-numbered for a test.
        PngImageTable images = new(SpecFixtures.ImageResampleDocument().Images);

        // 32 source pixels into 24 pt at 96 dpi is 32 device pixels: exactly 1:1, so the blocks
        // land on 8 px boundaries and each probe reads one block's own level.
        using RasterisedPage page = Rasterise(
            images,
            new IrImageOp(jpeg.Id, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Single(images.Outcomes);
        Assert.Null(images.Outcomes[0].Fallback);

        for (int block = 0; block < 16; block++)
        {
            int x = 16 + ((block % 4) * 8) + 4;
            int y = 16 + ((block / 4) * 8) + 4;
            byte level = (byte)(8 + (16 * block));

            SKColor pixel = page.At(x, y);
            Assert.Equal(new SKColor(level, level, level, byte.MaxValue), pixel);
        }
    }

    [Fact]
    public void A_jpeg_stream_the_decoder_refuses_is_not_drawn_and_is_recorded()
    {
        // The `jpeg` branch's own refusal, which none of the theory rows above reaches: those are
        // a `png` entry's, answered by its decoder or by the header check, and a payload the JPEG
        // decoder refuses arrives here instead. Since RE-1249 that refusal is
        // `Rendlio.Ir.JpegDecoder`'s `InvalidDataException`, caught in `PngImageDraw.DecodeOnce`,
        // rather than `SKCodec.Create` returning null — the same fallback reached through this
        // front's own code, which is what makes the message a diagnosis a reader can act on.
        //
        // Thirty-two bytes off the fixture's baseline JPEG leaves its markers still describing a
        // 32 × 32 picture — asserted, so this case cannot quietly become the header check's — while
        // leaving the scan short of the blocks the frame declares.
        IrImage baseline = Jpeg();
        byte[] truncated = baseline.Bytes[..(baseline.Bytes.Length - 32)];

        Assert.True(ImageHeader.TryRead(truncated, out ImageHeader header));
        Assert.Equal(ImageCodec.Jpeg, header.Codec);
        Assert.Equal(32, header.Width);
        Assert.Equal(32, header.Height);

        PngImageTable images = Table(new IrImage(0, "jpeg", new string('0', 64), truncated));

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.Undecodable),
            Assert.Single(images.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
    }

    [Fact]
    public void A_jpeg_whose_scan_stops_short_is_not_drawn_rather_than_half_drawn()
    {
        // THIS ASSERTION WAS THE OTHER WAY ROUND UNTIL RE-1249, and the change is the decoder
        // underneath it rather than a reading of FS-00 §10. While the `jpeg` branch was SKCodec's,
        // a truncated scan came back as SKCodecResult.IncompleteInput over a bitmap Skia had filled
        // as far as it got and left transparent after — so the branch admitted it, and §10's
        // "prefer the part that decoded" had a part to prefer.
        //
        // Rendlio.Ir.JpegDecoder refuses instead, and three things say that is the right answer
        // rather than a capability lost. (a) There is no longer a part to prefer that any rule
        // names: this decoder's undecoded blocks are zero coefficients, which the level shift makes
        // mid-grey, not transparent — so "draw what decoded" would mean painting a grey rectangle
        // over the backdrop, and choosing between grey, transparent and nothing would be a rule
        // FS-07 does not state. (b) PngDecoder already refuses a truncated PNG, so admitting one
        // codec's partial output and not the other's was a difference between two decoders rather
        // than between two formats. (c) The old test's own remark said it was "the one assertion in
        // this file about Skia's behaviour rather than about this front's", and pinned it on both
        // platforms because a codec that stopped at a different scanline would put the host into
        // the page's bytes — a risk that goes away with the dependency.
        //
        // What the page shows is therefore §6's fallback: no ink, the backdrop exactly as the op
        // beneath it painted it, one W7005 and one `unsupported` occurrence. Sixteen bytes off the
        // baseline JPEG is what stops the scan short of its last block rows.
        IrImage baseline = Jpeg();
        PngImageTable images = Table(new IrImage(
            0,
            "jpeg",
            new string('0', 64),
            baseline.Bytes[..(baseline.Bytes.Length - 16)]));

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), Amber),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.Undecodable),
            Assert.Single(images.Outcomes));

        // Both probes are the backdrop now — the one the first block used to paint and the one no
        // scanline ever reached — which is what "the space it would have covered is left exactly as
        // the ops beneath it painted it" looks like.
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), page.At(20, 20));
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), page.At(44, 47));
    }

    [Fact]
    public void A_whole_jpeg_still_draws_the_level_its_first_block_carries()
    {
        // The firing control for the refusal above: the same payload, untruncated, at the same
        // place and the same 1:1 scale. Without it "the backdrop shows" would also be true of a
        // build that had stopped drawing JPEGs altogether.
        IrImage baseline = Jpeg();
        PngImageTable images = Table(new IrImage(0, "jpeg", baseline.Sha256, baseline.Bytes));

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), Amber),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(new PngImageOutcome(0, null), Assert.Single(images.Outcomes));
        Assert.Equal(new SKColor(8, 8, 8, byte.MaxValue), page.At(20, 20));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void The_device_rect_is_each_edge_scaled_and_rounded_and_the_sides_are_the_differences(int dpi)
    {
        // OPEN-24's rule in force, measured at all three pinned resolutions. The rect's edges are
        // multiples of 12 pt, which land on whole device pixels at each of them, so the drawn
        // region is exactly `edge × dpi/72` and one pixel outside it is the background. A rule that
        // rounded the origin and the size separately would agree here and differ on the rect below.
        PngImageTable images = Table(Payloads.Grey(0x11, 0x22, 0x33));

        using RasterisedPage page = new(
            Page(new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0))),
            dpi,
            new CarlitoFaceSource(),
            images);

        int left = (int)Math.Round(12.0 * dpi / 72.0, MidpointRounding.ToEven);
        int right = (int)Math.Round(36.0 * dpi / 72.0, MidpointRounding.ToEven);
        SKColor ink = new(0x11, 0x22, 0x33, 0xFF);

        Assert.Equal(ink, page.At(left, left));
        Assert.Equal(ink, page.At(right - 1, right - 1));
        Assert.Equal(PngRasteriser.PageBackground, page.At(left - 1, left - 1));
        Assert.Equal(PngRasteriser.PageBackground, page.At(right, right));
    }

    [Fact]
    public void A_rect_keeps_its_device_width_as_it_moves()
    {
        // Why the four edges are rounded rather than the origin and the sides: a rect of constant
        // width whose left edge moves by a third of a device pixel has to stay the same number of
        // pixels wide. At 96 dpi a point is 4/3 px, so these three rects are 0.5 px apart and each
        // is 32 px wide by the rule in force.
        PngImageTable images = Table(Payloads.Grey(0x00, 0x00, 0x00));

        foreach (double x in new[] { 12.0, 12.375, 12.75 })
        {
            using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(x, 12.0, 24.0, 24.0)));

            int drawn = 0;
            for (int column = 0; column < page.Width; column++)
            {
                if (page.At(column, 32) != PngRasteriser.PageBackground)
                {
                    drawn++;
                }
            }

            Assert.Equal(32, drawn);
        }
    }

    [Fact]
    public void A_rect_covering_no_whole_device_pixel_draws_nothing_and_is_recorded()
    {
        // §11's row: "a rect covering no whole device pixel draws nothing". 0.3 pt at 96 dpi is
        // 0.4 px, so both rounded edges land on the same pixel and there is nowhere to draw.
        PngImageTable images = Table(Payloads.Grey(0x00, 0x00, 0x00));

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 0.3, 0.3)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.SubPixelRect),
            Assert.Single(images.Outcomes));

        for (int y = 0; y < page.Height; y++)
        {
            for (int x = 0; x < page.Width; x++)
            {
                Assert.Equal(PngRasteriser.PageBackground, page.At(x, y));
            }
        }
    }

    [Fact]
    public void An_unresolved_imageId_is_not_drawn_and_is_recorded()
    {
        // FS-08 §7 reports such a document as ImageIdOutOfRange, so IrValidator refuses it — and
        // the rasteriser still meets one, from a hand-built display list or from a caller that
        // supplied no table at all. Both take the same branch.
        PngImageTable images = new([]);

        using RasterisedPage page = Rasterise(images, new IrImageOp(3, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(3, PngImageFallback.Unresolved),
            Assert.Single(images.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
    }

    [Fact]
    public void An_unknown_codec_is_not_drawn_and_is_recorded()
    {
        // FS-08 §3 admits `png` and `jpeg` and IrValidator reports anything else as
        // UnsupportedImageCodec. Answered with the fallback rather than a throw, because the
        // refusal FS-00 §10 wants for a malformed document is upstream of this front.
        PngImageTable images = Table(
            new IrImage(0, "tiff", new string('0', 64), Payloads.Grey(0, 0, 0).Bytes));

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.UnsupportedCodec),
            Assert.Single(images.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
    }

    [Theory]
    [MemberData(nameof(UndecodableBytes))]
    public void Bytes_that_do_not_decode_are_not_drawn_and_are_recorded(string because, byte[] bytes)
    {
        // Three shapes of the same fallback: bytes that are not an image at all, a PNG truncated
        // inside its own data, and a `png` entry whose payload is a JPEG. The third is the one a
        // header check catches and a decoder would answer with a different message; all three are
        // one outcome to a reader of the report.
        PngImageTable images = Table(new IrImage(0, "png", new string('0', 64), bytes));

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.Undecodable),
            Assert.Single(images.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
        Assert.NotEmpty(because);
    }

    /// <summary>The three payloads <see cref="Bytes_that_do_not_decode_are_not_drawn_and_are_recorded"/> walks.</summary>
    public static TheoryData<string, byte[]> UndecodableBytes
    {
        get
        {
            byte[] png = Payloads.Gradient().Bytes;
            TheoryData<string, byte[]> data = [];
            data.Add("not an image at all", [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
            data.Add("a PNG truncated inside its IDAT", png[..(png.Length - 20)]);
            data.Add("a png entry carrying JPEG bytes", Jpeg().Bytes);
            return data;
        }
    }

    [Theory]
    [InlineData("png", ImageCodec.Bmp)]
    [InlineData("png", ImageCodec.Gif)]
    [InlineData("png", ImageCodec.Tiff)]
    [InlineData("jpeg", ImageCodec.Bmp)]
    [InlineData("jpeg", ImageCodec.Gif)]
    [InlineData("jpeg", ImageCodec.Tiff)]
    public void A_raster_FS_01_transcodes_reaches_no_decoder_under_either_token(string token, ImageCodec codec)
    {
        // RE-1253 taught ImageHeader.TryRead the BMP, GIF and TIFF headers FS-01 §2.1's guard has
        // to measure, so the header check no longer fails on these bytes — asserted first, because
        // it is what lets this row fail. What keeps them from a decoder now is that the codec the
        // header names is not the one the token does, and the hook is how that is seen: FS-12 §7.4
        // registers a payload's raster before either decoder runs, so a payload that reached one
        // would have been registered. The outcome is the one such bytes have always had here.
        byte[] payload = Raster(codec);
        Assert.True(ImageHeader.TryRead(payload, out ImageHeader header));
        Assert.Equal(codec, header.Codec);

        var registered = new List<long>();
        PngImageTable images = Table(new IrImage(0, token, new string('0', 64), payload), registered.Add);

        using RasterisedPage page = Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.Undecodable),
            Assert.Single(images.Outcomes));
        Assert.Empty(registered);
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
    }

    [Fact]
    public void A_resample_above_the_image_pixel_budget_is_not_drawn_and_is_recorded()
    {
        // FS-12 §11's backstop, over each of the three grids it bounds. The real guards are
        // upstream — the parse stage checks a codec header against the same budget before an image
        // reaches the IR — so a refusal here means that guard was bypassed, or a hand-authored
        // display list carried the bytes directly.
        //
        // The three cases reach three different guards, and each one's arithmetic is what says
        // which: all three report the same cause, so a case whose earlier grids were over the cap
        // as well would measure the first guard three times over. Every case draws the 4 x 4
        // gradient (16 decoded pixels) at 96 dpi, where 24 pt is 32 device pixels, 2.25 pt is 3
        // and 1.5 pt is 2.

        // The destination grid: 32 x 32 device pixels is 1024 against a cap of 64. The decode is
        // never reached, which is what checking the target before allocating for it is for.
        PngImageTable destination = new([Payloads.Gradient()]) { MaxImagePixels = 64L };

        using RasterisedPage page = Rasterise(
            destination,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.BudgetExceeded),
            Assert.Single(destination.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));

        // The decoded image: 16 source pixels against a cap of 10, behind a 3 x 3 destination that
        // is 9 — inside the cap, so the guard above admitted it and this one is what refused.
        PngImageTable decoded = new([Payloads.Gradient()]) { MaxImagePixels = 10L };

        using RasterisedPage second = Rasterise(
            decoded,
            new IrImageOp(0, new IrRect(12.0, 12.0, 2.25, 2.25)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.BudgetExceeded),
            Assert.Single(decoded.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, second.At(17, 17));

        // What the resample holds that neither grid above is: a 32 x 2 destination from a 4 x 4
        // source bands to 4 rows of 32 pixels at thirty-two bytes each (4,096), and its two tap
        // tables are 1,664 across and 168 down — 5,928 bytes against the 400 that a cap of 100
        // pixels buys. The destination is 64 and the decode is 16, so both guards above admitted
        // it, and this one is measured in bytes because these are the buffers whose pixel is not
        // four of them.
        PngImageTable intermediate = new([Payloads.Gradient()]) { MaxImagePixels = 100L };

        using RasterisedPage third = Rasterise(
            intermediate,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 1.5)));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.BudgetExceeded),
            Assert.Single(intermediate.Outcomes));
        Assert.Equal(PngRasteriser.PageBackground, third.At(32, 17));
    }

    [Fact]
    public void A_picture_inside_the_budget_is_drawn_because_a_band_is_held_and_not_a_grid()
    {
        // The other half of the backstop above, and the reason the resample bands: a ceiling that
        // refuses a picture inside the operator's own limit is a picture withheld from a document
        // the operator admits, reported `unsupported` for it.
        //
        // A 1 x 64 column into a 32 x 32 device rect is inside the limit on the image (64 decoded
        // pixels) and on the page (1,024), and it is the shape that separates the band from the
        // grid: the grid the two passes would otherwise share is 32 x 64 at thirty-two bytes a
        // pixel, 65,536 on its own and over the 16,384 a cap of 4,096 pixels buys. The band is the
        // ten rows one vertical window spans, 10,240, and with the two tap tables (1,664 across,
        // 2,688 down) the working set is 14,592 — inside it, and the picture is drawn.
        PngImageTable images = new([Payloads.Column()]) { MaxImagePixels = 4_096L };

        using RasterisedPage page = Rasterise(
            images,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)));

        Assert.Equal(new PngImageOutcome(0, null), Assert.Single(images.Outcomes));

        // And drawn as this payload rather than as anything: the column's blue channel is 128 in
        // every pixel it has, and a filter whose taps sum to one leaves a constant channel
        // constant.
        Assert.Equal(128, page.At(32, 32).Blue);
    }

    [Fact]
    public void A_rect_that_stretches_one_pixel_across_the_whole_budget_is_refused_not_allocated_for()
    {
        // At the DEFAULT budget, which is what makes this a document rather than a test fixture:
        // a 1 x 1 PNG of about seventy bytes and one rect whose device width is most of the 100 MP
        // the destination guard admits. IrValidator accepts it — FS-08 §7 bounds an op's rect by
        // finiteness and sign and by nothing else — and each grid guard admits it too: the decode
        // is one pixel, and 54,000,000 pt at 96 dpi is 72,000,002 device pixels by 1, whose
        // product is inside 100,000,000.
        //
        // What it is not inside is what the resample would hold to fill it: one band row of
        // 72 million pixels at thirty-two bytes each, and a tap table with six weights for every
        // one of those destination columns — gigabytes, for a picture whose payload is one pixel,
        // and neither of them a grid either guard above measures. Measured in the pixels FS-12
        // §11.2 states the budget in they were both inside it, which is what this rect is here to
        // keep true: the answer is FS-07 §6's recorded fallback, taken before anything is
        // allocated, and not an OutOfMemoryException out of a page the rest of the engine renders.
        PngImageTable images = Table(Payloads.Grey(0x40, 0x60, 0x80));

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrImageOp(0, new IrRect(0.0, 0.0, 54_000_000.0, 0.75)),
            new IrFillRectOp(new IrRect(84.0, 60.0, 12.0, 12.0), Amber));

        Assert.Equal(
            new PngImageOutcome(0, PngImageFallback.BudgetExceeded),
            Assert.Single(images.Outcomes));

        // The rest of the page is the rest of the page: the fallback is one op's, not the run's.
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), page.At(48, 48));
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), page.At(118, 88));
    }

    [Fact]
    public void No_fallback_throws_and_none_of_them_touches_the_rest_of_the_page()
    {
        // FS-00 §10's "never throws for content", over every cause at once — and the other half of
        // the same rule: the ops around a fallback still draw. A page whose image is missing is a
        // page, which is what "the space it would occupy follows the FS rule" means (FS-09 §3).
        PngImageTable images = new(
        [
            new IrImage(0, "tiff", new string('0', 64), Payloads.Grey(0, 0, 0).Bytes),
            new IrImage(1, "png", new string('0', 64), [0x00, 0x01, 0x02]),
            Payloads.Grey(0x40, 0x60, 0x80) with { Id = 2 },
        ]);

        using RasterisedPage page = Rasterise(
            images,
            new IrFillRectOp(new IrRect(0.0, 0.0, PageWidthPt, PageHeightPt), White),
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrImageOp(1, new IrRect(48.0, 12.0, 24.0, 24.0)),
            new IrImageOp(9, new IrRect(12.0, 48.0, 24.0, 24.0)),
            new IrImageOp(0, new IrRect(48.0, 48.0, 0.2, 0.2)),

            // The fifth cause, and the only one here whose payload decodes, on purpose: a rect
            // this wide reaches the resample through both budget guards unless the device sides
            // are carried at the width they really have, and the resample raises for a target no
            // buffer can hold. IrValidator admits the document — FS-08 §7 bounds an op's rect by
            // finiteness and sign and by nothing else — so FS-00 §10 makes the answer a recorded
            // fallback, not an exception out of a page the rest of the engine renders.
            new IrImageOp(2, new IrRect(-1e300, 12.0, 2e300, 24.0)),
            new IrFillRectOp(new IrRect(84.0, 60.0, 12.0, 12.0), Amber));

        Assert.Equal(
            [
                PngImageFallback.UnsupportedCodec,
                PngImageFallback.Undecodable,
                PngImageFallback.Unresolved,
                PngImageFallback.SubPixelRect,
                PngImageFallback.BudgetExceeded,
            ],
            images.Outcomes.Select(outcome => outcome.Fallback));

        // The op after all four of them drew, and the page is still the white the first op painted.
        Assert.Equal(new SKColor(0xFF, 0xCC, 0x00, 0xFF), page.At(118, 88));
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), page.At(32, 32));
    }

    [Fact]
    public void An_op_with_no_table_takes_the_fallback_into_a_tally_nobody_reads()
    {
        // The documented behaviour of the two overloads that take no table: not drawn, recorded
        // nowhere, and never a throw. A caller with a ReportBuilder passes a table; these are the
        // geometry assertions and the pages of PNG/dpi-scaling, which have neither.
        using SKSurface surface = PngRasteriser.RasterisePage(
            Page(new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0))),
            Dpi);

        using RasterisedPage page = new(surface);
        Assert.Equal(PngRasteriser.PageBackground, page.At(32, 32));
    }

    [Fact]
    public void The_report_half_is_the_one_section_6_states()
    {
        // FS-07 §6's fallback reaching a report, end to end: one `unsupported` F-PDF-images
        // occurrence per op that fell back, one `rendered` per op that drew, and W7005 once per
        // image-and-reason. Diagnose mode, because FS-09 §6 drops `rendered` entries from a
        // convert report and this asserts both statuses.
        PngImageTable images = new(
        [
            Payloads.Grey(0x40, 0x40, 0x40),
            new IrImage(1, "png", new string('0', 64), [0x01, 0x02, 0x03]),
        ]);

        using (Rasterise(
            images,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrImageOp(1, new IrRect(48.0, 12.0, 24.0, 24.0)),
            new IrImageOp(1, new IrRect(12.0, 48.0, 24.0, 24.0))))
        {
        }

        var report = new ReportBuilder(PngWarnings.Messages);
        PngImageReport.Record(images, report);
        CompatibilityReport built = Seal(report);

        FeatureEntry rendered = Assert.Single(
            built.Features,
            entry => entry.Status == FeatureStatus.Rendered);
        Assert.Equal(Features.F_PDF_Images, rendered.Id);
        Assert.Equal(1, rendered.Count);
        Assert.Null(rendered.Detail);

        FeatureEntry unsupported = Assert.Single(
            built.Features,
            entry => entry.Status == FeatureStatus.Unsupported);
        Assert.Equal(Features.F_PDF_Images, unsupported.Id);

        // Two occurrences, because FS-09 §6 counts occurrences and the document asked for that
        // picture twice — and one detail, because §6 forbids varying the wording per occurrence.
        Assert.Equal(2, unsupported.Count);
        Assert.Equal(PngImageReport.NotDrawnDetail, unsupported.Detail);

        // Two locations for the two occurrences — FS-09 §6 appends one per occurrence while there
        // is room — and both name the resource slot the finding is about, which is the only term
        // the IR gives (FS-08 §2 rule 1).
        Assert.Equal(2, unsupported.Locations.Count);
        Assert.All(
            unsupported.Locations,
            location =>
            {
                Assert.Equal("images[1]", location.ObjectId);
                Assert.Null(location.Sheet);
                Assert.Null(location.Ref);
            });

        // One warning for the two occurrences: the pair (imageId, reason) is what an operator can
        // act on, and four identical sentences would be the same information four times.
        ReportWarning warning = Assert.Single(built.Warnings);
        Assert.Equal(PngWarnings.ImageNotDrawn, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(
            "Image '1' not drawn: " + PngWarnings.ImageNotDrawnReasons(PngImageFallback.Undecodable) + ".",
            warning.Message);
        Assert.Equal("images[1]", warning.Location?.ObjectId);

        // FS-09 §4: one `unsupported` occurrence is exit 2, which is what makes a lost picture a
        // fact about the run rather than a line in a log.
        Assert.Equal(ReportStatus.UnsupportedContent, built.Result.Status);
    }

    [Fact]
    public void A_report_over_a_page_that_drew_everything_says_nothing_in_convert_mode()
    {
        // The other side of the rule above, which is what keeps a report honest about silence:
        // FS-09 §6 drops `rendered` entries from a convert report, so a document whose every image
        // drew carries no feature row and no warning at all.
        PngImageTable images = Table(Payloads.Gradient());

        using (Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0))))
        {
        }

        var report = new ReportBuilder(PngWarnings.Messages);
        PngImageReport.Record(images, report);

        CompatibilityReport built = report.Build(Envelope(ReportMode.Convert));

        Assert.Empty(built.Features);
        Assert.Empty(built.Warnings);
        Assert.Equal(ReportStatus.Success, built.Result.Status);
    }

    [Fact]
    public void A_table_with_nothing_in_its_tally_records_nothing()
    {
        // The usual case — most documents carry no images — and the one a driver calls Record for
        // unconditionally. A method that wrote a zero-count row would put a feature in every
        // report in the tree.
        var report = new ReportBuilder(PngWarnings.Messages);
        PngImageReport.Record(new PngImageTable([]), report);

        CompatibilityReport built = Seal(report);
        Assert.Empty(built.Features);
        Assert.Empty(built.Warnings);
    }

    [Fact]
    public void The_seam_refuses_a_null_table_and_a_null_report()
    {
        Assert.Throws<ArgumentNullException>(() => new PngImageTable(null!));
        Assert.Throws<ArgumentNullException>(
            () => PngRasteriser.RasterisePage(Page(), Dpi, new CarlitoFaceSource(), null!));
        Assert.Throws<ArgumentNullException>(
            () => PngRasteriser.RasterisePage(null!, Dpi, new CarlitoFaceSource(), new PngImageTable([])));
        Assert.Throws<ArgumentNullException>(
            () => PngImageReport.Record(null!, new ReportBuilder(PngWarnings.Messages)));
        Assert.Throws<ArgumentNullException>(() => PngImageReport.Record(new PngImageTable([]), null!));
    }

    [Fact]
    public void An_exception_out_of_the_native_bytes_hook_ends_the_run_rather_than_the_image()
    {
        // FS-12 §7 item 4's registration refuses a decode the memory cap cannot absorb, and that
        // refusal is FS-09 §4's ResourceLimit — a run that stops, not a page with a picture
        // missing. So the one thing this front does NOT catch is an exception out of the hook.
        PngImageTable images = Table(
            Payloads.Grey(0, 0, 0),
            _ => throw new InvalidOperationException("the cap refused it"));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => Rasterise(images, new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0))).Dispose());

        Assert.Equal("the cap refused it", failure.Message);
        Assert.Empty(images.Outcomes);
    }

    [Fact]
    public void The_table_resolves_an_id_by_index_and_by_search()
    {
        // FS-08 §3 makes the ids dense and 0-based, so the index is the fast path — and a
        // hand-authored display list can carry them in another order, which IrValidator reports as
        // NonDenseResourceId. Resolving that one by index would hand back the wrong picture rather
        // than none, which is the defect the search exists to prevent.
        PngImageTable shuffled = new(
        [
            new IrImage(1, "png", new string('0', 64), Payloads.Grey(0x11, 0x11, 0x11).Bytes),
            new IrImage(0, "png", new string('0', 64), Payloads.Grey(0x22, 0x22, 0x22).Bytes),
        ]);

        using RasterisedPage page = Rasterise(
            shuffled,
            new IrImageOp(0, new IrRect(12.0, 12.0, 24.0, 24.0)),
            new IrImageOp(1, new IrRect(48.0, 12.0, 24.0, 24.0)));

        Assert.Equal(new SKColor(0x22, 0x22, 0x22, 0xFF), page.At(32, 32));
        Assert.Equal(new SKColor(0x11, 0x11, 0x11, 0xFF), page.At(80, 32));
    }

    [Fact]
    public void Every_fallback_cause_has_a_published_reason_and_an_unknown_one_is_refused()
    {
        // FS-09 §6 requires a warning's wording to come from the table, so W7005's second hole
        // takes one of a closed set. A cause added to the enum without a phrase would otherwise
        // reach a user as an empty clause; this is what makes that a throw at the call site.
        foreach (PngImageFallback fallback in Enum.GetValues<PngImageFallback>())
        {
            string reason = PngWarnings.ImageNotDrawnReasons(fallback);
            Assert.NotEmpty(reason);
            Assert.DoesNotContain('.', reason);
        }

        Assert.Throws<ArgumentOutOfRangeException>(
            () => PngWarnings.ImageNotDrawnReasons((PngImageFallback)99));
    }

    /// <summary>A table over one payload, with no hook.</summary>
    /// <param name="image">The payload, whose id the ops name.</param>
    /// <returns>The table.</returns>
    private static PngImageTable Table(IrImage image) => new([image]);

    /// <summary>A table over one payload, with FS-12 §7.4's hook wired to a probe.</summary>
    /// <param name="image">The payload.</param>
    /// <param name="track">The probe.</param>
    /// <returns>The table.</returns>
    private static PngImageTable Table(IrImage image, Action<long> track) =>
        new([image]) { TrackNativeBytes = track };

    /// <summary>One page of the given ops, at this file's size.</summary>
    /// <param name="ops">The ops, in paint order.</param>
    /// <returns>The page.</returns>
    private static IrPage Page(params IrOp[] ops) => new(PageWidthPt, PageHeightPt, ops);

    /// <summary>Rasterises one page of the given ops at 96 dpi through a table.</summary>
    /// <param name="images">The image seam.</param>
    /// <param name="ops">The ops.</param>
    /// <returns>The page, which the caller disposes.</returns>
    private static RasterisedPage Rasterise(PngImageTable images, params IrOp[] ops) =>
        new(Page(ops), Dpi, new CarlitoFaceSource(), images);

    /// <summary>The fixture's hand-assembled baseline JPEG.</summary>
    /// <returns>Its table entry.</returns>
    private static IrImage Jpeg() => SpecFixtures.ImageResampleDocument()
        .Images
        .Single(image => image.Codec == "jpeg");

    /// <summary>
    /// A 2 × 2 header of one of the three rasters FS-01 §2.1 transcodes, written field by field: a
    /// BMP's file header and <c>BITMAPINFOHEADER</c> over its 24-bit rows, a GIF89a logical screen
    /// descriptor with a two-entry global table and the trailer, and a little-endian TIFF whose
    /// first IFD states <c>ImageWidth</c> and <c>ImageLength</c>.
    /// </summary>
    /// <param name="codec"><see cref="ImageCodec.Bmp"/>, <see cref="ImageCodec.Gif"/> or <see cref="ImageCodec.Tiff"/>.</param>
    /// <returns>The bytes, which carry exactly what <see cref="ImageHeader.TryRead"/> reads for that format.</returns>
    private static byte[] Raster(ImageCodec codec) => codec switch
    {
        ImageCodec.Bmp =>
        [
            0x42, 0x4D, 70, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0,
            40, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 16, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0, 0, 0xFF, 0, 0, 0, 0, 0, 0, 0xFF, 0, 0, 0xFF, 0, 0,
        ],
        ImageCodec.Gif =>
        [
            .. "GIF89a"u8, 2, 0, 2, 0, 0x80, 0, 0,
            0, 0, 0, 0xFF, 0xFF, 0xFF,
            0x3B,
        ],
        ImageCodec.Tiff =>
        [
            0x49, 0x49, 42, 0, 8, 0, 0, 0,
            2, 0,
            0x00, 0x01, 3, 0, 1, 0, 0, 0, 2, 0, 0, 0,
            0x01, 0x01, 3, 0, 1, 0, 0, 0, 2, 0, 0, 0,
            0, 0, 0, 0,
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, "Not a transcode format."),
    };

    /// <summary>Seals a builder in diagnose mode, where FS-09 §6 keeps <c>rendered</c> rows.</summary>
    /// <param name="report">The accumulator.</param>
    /// <returns>The sealed report.</returns>
    private static CompatibilityReport Seal(ReportBuilder report) => report.Build(Envelope(ReportMode.Diagnose));

    /// <summary>The envelope a report over one rasterisation is sealed with.</summary>
    /// <param name="mode">Convert or diagnose.</param>
    /// <returns>The envelope.</returns>
    private static ReportEnvelope Envelope(ReportMode mode) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.ir.json"),
        new JsonObject(),
        mode,
        PageCount: 1,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);

    /// <summary>The synthetic payloads this file's rules are measured over.</summary>
    /// <remarks>
    /// Built here rather than committed, because their subject is a rule and not a document: the
    /// committed payloads are <c>spec/fixtures/PNG/image-resample</c>'s and are documented byte for
    /// byte in its README. Every PNG below is written with stored deflate blocks, so the bytes are
    /// readable in a hex dump and nothing here depends on a compressor.
    /// </remarks>
    private static class Payloads
    {
        /// <summary>A 1 × 1 opaque truecolour PNG.</summary>
        /// <param name="red">Its red sample.</param>
        /// <param name="green">Its green sample.</param>
        /// <param name="blue">Its blue sample.</param>
        /// <returns>The table entry, at id 0.</returns>
        internal static IrImage Grey(byte red, byte green, byte blue) =>
            Entry(SyntheticPng.Truecolour(1, 1, [0x00, red, green, blue]));

        /// <summary>
        /// A 2 × 2 RGBA PNG: opaque red, opaque green, blue at half alpha, and one fully
        /// transparent pixel whose own RGB is black.
        /// </summary>
        /// <returns>The table entry, at id 0.</returns>
        internal static IrImage AlphaQuad() => Entry(SyntheticPng.Rgba(
            2,
            2,
            [
                0x00, 0xFF, 0x00, 0x00, 0xFF, 0x00, 0x80, 0x00, 0xFF,
                0x00, 0x00, 0x00, 0xFF, 0x80, 0x00, 0x00, 0x00, 0x00,
            ]));

        /// <summary>
        /// A 1 × 64 opaque truecolour column, whose blue channel is constant and whose green
        /// varies by row — tall enough that the resample's band is smaller than the picture.
        /// </summary>
        /// <returns>The table entry, at id 0.</returns>
        internal static IrImage Column()
        {
            byte[] raw = new byte[64 * ((1 * 3) + 1)];
            int at = 0;
            for (int y = 0; y < 64; y++)
            {
                raw[at++] = 0x00;
                raw[at++] = 0x20;
                raw[at++] = (byte)(y * 4);
                raw[at++] = 128;
            }

            return Entry(SyntheticPng.Truecolour(1, 64, raw));
        }

        /// <summary>A 4 × 4 opaque truecolour ramp, whose blue channel is constant.</summary>
        /// <returns>The table entry, at id 0.</returns>
        internal static IrImage Gradient()
        {
            byte[] raw = new byte[4 * ((4 * 3) + 1)];
            int at = 0;
            for (int y = 0; y < 4; y++)
            {
                raw[at++] = 0x00;
                for (int x = 0; x < 4; x++)
                {
                    raw[at++] = (byte)(x * 85);
                    raw[at++] = (byte)(y * 85);
                    raw[at++] = 128;
                }
            }

            return Entry(SyntheticPng.Truecolour(4, 4, raw));
        }

        /// <summary>One payload as a table entry at id 0, with its true digest.</summary>
        /// <param name="bytes">The encoded image.</param>
        /// <returns>The entry.</returns>
        private static IrImage Entry(byte[] bytes) => new(
            0,
            "png",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant(),
            bytes);
    }
}
