using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="PictureFramePainter"/> — FS-03 §14.1's decision for one anchored picture: whether it
/// is drawn, what is drawn, and the one <c>F-IMG-picture</c> occurrence and W3023 it owes.
/// </summary>
/// <remarks>
/// <para>
/// <b>One status per picture, and a detail that says why.</b> A picture with no usable bytes is
/// <c>unsupported</c> however it reached none, and FS-09 §6 gives an aggregated entry one field to
/// say which: a milestone gap for a payload this build does not draw, a permanent fact for a
/// dangling, a linked or a blip-less one. The wordings that say so were pinned beside the
/// pre-render emitter until RE-1248 took pictures out of it (FS-19 §11), and are pinned here now —
/// the arm that writes them.
/// </para>
/// </remarks>
public sealed class PictureFramePainterTests : IDisposable
{
    /// <summary>What a decode is registered with: a crop, a mirror and a turn each need one.</summary>
    private readonly ResourceGovernor _governor = new(ResourceLimits.Defaults, CancellationToken.None);

    /// <inheritdoc/>
    public void Dispose() => _governor.Dispose();

    private const string Name = "Picture 1";

    private const string PngPart = "xl/media/image1.png";

    private const string JpegPart = "xl/media/image2.jpeg";

    /// <summary>A frame rectangle in sheet points: B2:C3 on a 56.25 × 20 pt grid.</summary>
    private static readonly IrRect SheetRect = new(56.25, 20.0, 112.5, 40.0);

    /// <summary>A page transform with an origin and a scale that are both not the identity.</summary>
    private static readonly FrameTransform Page = new(50.4, 54.0, 0.5);

    private static readonly ReportLocation Where = new("Sheet1", "B2", Name);


    /// <summary>JPEG's SOI and EOI markers: the payload every admitted JPEG part here carries.</summary>
    private static readonly byte[] JpegMarkers = [0xFF, 0xD8, 0xFF, 0xD9];

    /// <summary>
    /// A picture whose bytes FS-01 §2.1 admitted is <c>rendered</c> and painted as one <c>image</c>
    /// op over its rectangle mapped onto the page — the whole rectangle, not the part a clip shows.
    /// </summary>
    [Fact]
    public void An_admitted_picture_is_rendered_as_one_image_op_over_its_mapped_rectangle()
    {
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePlan plan = PictureFramePainter.Plan(Picture(), SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ShouldBe(Where);
        entry.Detail.ShouldNotBeNull().ShouldContain("on every page it reaches");

        // The clip handed in is the page's, and the op ignores it: §14.1's "whole frame under a
        // per-page clip" is the layer's clip around an op that is the whole frame.
        IrImageOp op = plan.Paint(Page, new IrRect(0, 0, 1, 1)).ShouldHaveSingleItem().ShouldBeOfType<IrImageOp>();
        op.ImageId.ShouldBe(0);
        op.Rect.ShouldBe(new IrRect(50.4 + (56.25 * 0.5), 54.0 + (20.0 * 0.5), 112.5 * 0.5, 40.0 * 0.5));
        images.Images.ShouldHaveSingleItem().Codec.ShouldBe("png");
    }

    /// <summary>
    /// A picture with no usable bytes is <c>unsupported</c> and draws nothing, and the one sentence every
    /// such picture shares names how it reached none.
    /// </summary>
    /// <param name="source">How the frame names its bytes.</param>
    /// <param name="part">The part it resolved to, if any.</param>
    /// <param name="phrase">The part of the sentence that is about it.</param>
    [Theory]
    [InlineData(PictureSource.Embedded, "xl/media/image9.bmp", "of a format that is not drawn")]
    [InlineData(PictureSource.Embedded, null, "of a format that is not drawn")]
    [InlineData(PictureSource.Dangling, null, "does not hold its bytes")]
    [InlineData(PictureSource.Linked, null, "only a link to a file outside")]
    [InlineData(PictureSource.None, null, "there is no a:blip")]
    public void A_picture_with_no_usable_bytes_is_unsupported_and_its_cause_is_named(
        PictureSource source,
        string? part,
        string phrase)
    {
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePainter.Plan(Picture(source, part), SheetRect, Where, Sources(images), builder).ShouldBeNull();

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Detail.ShouldNotBeNull().ShouldContain(phrase);

        images.Images.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>@fPrintsWithSheet="0"</c> is <c>skipped</c> before the bytes are asked about: a picture
    /// that does not print is a faithful absence whatever its source, and earns no W3023 for a
    /// construct it is not drawn with either.
    /// </summary>
    /// <param name="source">How the frame names its bytes.</param>
    /// <param name="part">The part it resolved to, if any.</param>
    [Theory]
    [InlineData(PictureSource.Embedded, PngPart)]
    [InlineData(PictureSource.Embedded, "xl/media/image9.bmp")]
    [InlineData(PictureSource.Dangling, null)]
    [InlineData(PictureSource.Linked, null)]
    public void A_picture_that_does_not_print_is_skipped_before_its_bytes_are_asked_about(PictureSource source, string? part)
    {
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();
        DrawingFrame frame = Picture(source, part) with
        {
            PrintsWithSheet = false,
            Transform = new PictureTransform(1_800_000, FlipHorizontal: false, FlipVertical: false),
        };

        PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder).ShouldBeNull();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Detail.ShouldNotBeNull().ShouldContain("fPrintsWithSheet");
        report.Warnings.ShouldBeEmpty();
        images.Images.ShouldBeEmpty();
    }

    /// <summary>
    /// Every construct the arm has no rule for is left out of a picture that is drawn all the same, and is named in
    /// one W3023, in a fixed order: the outline, what the reader listed of the blip, the effects. A turn, a mirror, a
    /// crop and a tile beside them are drawn and named nowhere.
    /// </summary>
    [Fact]
    public void Every_unapplied_construct_is_named_in_one_W3023_in_a_fixed_order()
    {
        var images = new ImageTable(MediaSized(PngPart, 4, 2));
        ReportBuilder builder = LayoutReport.Builder();
        DrawingFrame frame = Picture() with
        {
            Transform = new PictureTransform(1_800_000, FlipHorizontal: true, FlipVertical: true),
            Crop = new PictureCrop(0, 0, 0, -500),
            Constructs = new PictureConstructs(["a:duotone"], new PictureRecolour(Greyscale: true))
            {
                Look = new PictureLook(
                    new ShapeGeometry.Preset("no such preset", []),
                    Effects: new ShapeEffects(HasOtherEffect: true, HasScene3D: true, HasShape3D: true),
                    Tile: new BlipTile()),
            },
        };

        ShapeFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<ShapeFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldNotBeNull().ShouldContain("the picture is drawn without it");

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.PictureConstructNotApplied);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Location.ShouldBe(Where);
        warning.Message.ShouldBe(
            "Picture 'Picture 1': a:prstGeom (no such preset), a:duotone, a:effectLst, a:scene3d, a:sp3d "
            + "not applied; the rest of the picture is drawn");

        // Drawn, not dropped, and in its grey.
        MediaImage drawn = plan.Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>().Picture
            .ShouldBeOfType<PictureFramePlan>().Image;
        Decoded(drawn.Bytes.ToArray()).Rgb.Chunk(3).ShouldAllBe(static sample => sample[0] == sample[1] && sample[1] == sample[2]);
    }

    /// <summary>
    /// A blip effect with a rule is drawn rather than approximated: <c>rendered</c>, no W3023, and one
    /// payload for every picture that states the same effects on the same part.
    /// </summary>
    [Fact]
    public void A_recoloured_picture_is_drawn_in_its_colours()
    {
        var images = new ImageTable(MediaSized(PngPart, 4, 2));
        ReportBuilder builder = LayoutReport.Builder();
        DrawingFrame frame = Picture() with
        {
            Constructs = new PictureConstructs(
                [],
                new PictureRecolour(Luminance: new PictureLuminance(25_000, 0), Alpha: 50_000)),
        };

        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();
        PictureFramePlan same = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();

        same.Image.ShouldBeSameAs(plan.Image);
        plan.Image.HasAlpha.ShouldBeTrue();
        DecodedImage drawn = Decoded(plan.Image.Bytes.ToArray());
        (drawn.Width, drawn.Height).ShouldBe((4, 2));
        drawn.Rgb[0].ShouldBe((byte)63);
        drawn.Alpha.ShouldNotBeNull().ShouldAllBe(static alpha => alpha == 128);
    }

    /// <summary>
    /// A crop is drawn rather than approximated (§14.1): <c>rendered</c>, no W3023, and one op over the
    /// frame whose payload holds the window's pixels and no other — so what the author cropped away is
    /// not in the document (RE-1887).
    /// </summary>
    [Fact]
    public void A_crop_is_drawn_as_its_window_alone()
    {
        var images = new ImageTable(MediaSized(PngPart, 64, 32));
        ReportBuilder builder = LayoutReport.Builder();

        // RE-1241's crop: a quarter off the left, an eighth off the top, half off the right and three
        // eighths off the bottom, so the window is columns 16 to 31 and rows 4 to 19.
        DrawingFrame frame = Picture() with { Crop = new PictureCrop(25_000, 12_500, 50_000, 37_500) };

        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();

        plan.SheetRect.ShouldBe(SheetRect);
        plan.Paint(Page, new IrRect(0, 0, 1, 1)).ShouldBe([new IrImageOp(0, Page.Map(SheetRect))]);

        DecodedImage drawn = Decoded(images.Images.ShouldHaveSingleItem().Bytes);
        (drawn.Width, drawn.Height).ShouldBe((16, 16));
        Pixel(drawn, 0, 0).ShouldBe((16, 4));
        Pixel(drawn, 15, 15).ShouldBe((31, 19));

        // The run's memory account is where it was: the decode's registration was given back.
        _governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// The window is Excel's, over every window its export was read back for: the first column kept is
    /// the left edge rounded, the number kept is the width rounded, and where a side is an outset the
    /// raster ends inside the frame. The last four rows mix an inset with an outset.
    /// </summary>
    /// <param name="left">The crop's <c>@l</c>.</param>
    /// <param name="right">Its <c>@r</c>.</param>
    /// <param name="width">The source's pixel width: a ramp whose red is its column.</param>
    /// <param name="first">The first column Excel kept.</param>
    /// <param name="count">How many it kept.</param>
    /// <param name="start">Where they start, as a fraction of the frame.</param>
    /// <param name="end">Where they end.</param>
    [Theory]
    [InlineData(15_625, 82_500, 256, 40, 5, 0.0, 1.0)]
    [InlineData(15_742, 82_539, 256, 40, 4, 0.0, 1.0)]
    [InlineData(15_859, 82_656, 256, 41, 4, 0.0, 1.0)]
    [InlineData(15_625, 83_984, 256, 40, 1, 0.0, 1.0)]
    [InlineData(15_625, 83_809, 256, 40, 1, 0.0, 1.0)]
    [InlineData(15_625, 83_789, 256, 40, 2, 0.0, 1.0)]
    [InlineData(15_625, 83_398, 256, 40, 3, 0.0, 1.0)]
    [InlineData(15_820, 82_618, 256, 40, 4, 0.0, 1.0)]
    [InlineData(16_211, 82_227, 256, 42, 4, 0.0, 1.0)]
    [InlineData(16_016, 82_617, 256, 41, 3, 0.0, 1.0)]
    [InlineData(20_000, 77_750, 200, 40, 5, 0.0, 1.0)]
    [InlineData(20_000, 78_250, 200, 40, 4, 0.0, 1.0)]
    [InlineData(20_250, 77_500, 200, 41, 5, 0.0, 1.0)]
    [InlineData(20_000, 79_500, 200, 40, 1, 0.0, 1.0)]
    [InlineData(15_625, -25_000, 256, 40, 216, 0.0, 0.84375 / 1.09375)]
    [InlineData(15_742, -25_000, 256, 40, 216, 0.0, 0.84258 / 1.09258)]
    [InlineData(15_859, -25_000, 256, 41, 215, 0.0, 0.84141 / 1.09141)]
    [InlineData(-25_000, 15_781, 256, 0, 216, 0.25 / 1.09219, 1.0)]
    public void A_crop_keeps_the_columns_Excel_keeps(int left, int right, int width, int first, int count, double start, double end)
    {
        var box = new IrRect(0.0, 0.0, 1.0, 1.0);
        MediaImage image = MediaSized(PngPart, width, 3)[PngPart];

        var across = PictureWindow.Of(box, new PictureCrop(left, 0, right, 0), image);
        across.Window.ShouldBe(new PixelWindow(first, 0, count, 3));
        across.Rect.X.ShouldBe(start, 1e-9);
        (across.Rect.X + across.Rect.W).ShouldBe(end, 1e-9);
        (across.Rect.Y, across.Rect.H).ShouldBe((0.0, 1.0));

        // The other axis is the same arithmetic over the height.
        MediaImage tall = MediaSized(PngPart, 3, width)[PngPart];
        var down = PictureWindow.Of(box, new PictureCrop(0, left, 0, right), tall);
        down.Window.ShouldBe(new PixelWindow(0, first, 3, count));
        down.Rect.Y.ShouldBe(across.Rect.X);
        down.Rect.H.ShouldBe(across.Rect.W);
    }

    /// <summary>
    /// An outset cuts nothing, so the part's own bytes are drawn, over the part of the frame Excel's
    /// export draws the raster on: the object model's own outset grows a 120 × 60 picture at (30, 160)
    /// into a 150 × 75 frame at (0, 145) and the raster stays where it was, and a −50 % crop on every
    /// side halves it about the frame's centre.
    /// </summary>
    [Fact]
    public void An_outset_draws_the_part_itself_and_leaves_paper_around_it()
    {
        (IrRect Frame, PictureCrop Crop, IrRect Raster)[] cells =
        [
            (new IrRect(0.0, 145.0, 150.0, 75.0), new PictureCrop(-25_000, -25_000, 0, 0), new IrRect(30.0, 160.0, 120.0, 60.0)),
            (new IrRect(62.5, 310.0, 117.5, 60.0), new PictureCrop(-50_000, -50_000, -50_000, -50_000), new IrRect(91.875, 325.0, 58.75, 30.0)),
        ];

        foreach ((IrRect frame, PictureCrop crop, IrRect raster) in cells)
        {
            var images = new ImageTable(MediaSized(PngPart, 64, 32));
            PictureFramePlan plan = PictureFramePainter.Plan(
                    Picture() with { Crop = crop }, frame, Where, Sources(images), LayoutReport.Builder())
                .ShouldBeOfType<PictureFramePlan>();

            plan.Image.ShouldBeSameAs(images.Media[PngPart]);
            plan.SheetRect.X.ShouldBe(raster.X, 1e-9);
            plan.SheetRect.Y.ShouldBe(raster.Y, 1e-9);
            plan.SheetRect.W.ShouldBe(raster.W, 1e-9);
            plan.SheetRect.H.ShouldBe(raster.H, 1e-9);
        }
    }

    /// <summary>
    /// A mirror and a quarter turn are drawn, not approximated: the payload is the picture's own pixels
    /// rearranged, over the rectangle the frame covers. Two pictures under one edit are one payload.
    /// </summary>
    /// <param name="rotation">The <c>@rot</c>.</param>
    /// <param name="flipH">The <c>@flipH</c>.</param>
    /// <param name="flipV">The <c>@flipV</c>.</param>
    /// <param name="corner">The source's column and row that lie at the drawn payload's top left.</param>
    /// <remarks>
    /// The corners are Excel's: its export draws one raster under the matrix each row's markup makes
    /// (RE-1241's and RE-1857's probe pages), and the corner is where that matrix takes the origin.
    /// </remarks>
    [Theory]
    [InlineData(0, true, false, "3,0")]
    [InlineData(0, false, true, "0,1")]
    [InlineData(10_800_000, false, false, "3,1")]
    [InlineData(5_400_000, false, false, "0,1")]
    [InlineData(16_200_000, false, false, "3,0")]
    [InlineData(-5_400_000, false, false, "3,0")]
    [InlineData(5_400_000, true, false, "3,1")]
    [InlineData(5_400_000, false, true, "0,0")]
    public void A_mirror_and_a_quarter_turn_are_drawn(int rotation, bool flipH, bool flipV, string corner)
    {
        var images = new ImageTable(MediaSized(PngPart, 4, 2));
        ReportBuilder builder = LayoutReport.Builder();
        DrawingFrame frame = Picture() with { Transform = new PictureTransform(rotation, flipH, flipV) };

        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();
        PictureFramePlan again = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();

        // The anchor already spans the turned box, so the picture covers the frame whatever the turn.
        plan.SheetRect.X.ShouldBe(SheetRect.X, 1e-9);
        plan.SheetRect.Y.ShouldBe(SheetRect.Y, 1e-9);
        plan.SheetRect.W.ShouldBe(SheetRect.W, 1e-9);
        plan.SheetRect.H.ShouldBe(SheetRect.H, 1e-9);

        again.Image.ShouldBeSameAs(plan.Image);
        DecodedImage drawn = Decoded(plan.Image.Bytes.ToArray());
        (drawn.Width, drawn.Height).ShouldBe(rotation % 10_800_000 == 0 ? (4, 2) : (2, 4));
        (int column, int row) = Pixel(drawn, 0, 0);
        $"{column},{row}".ShouldBe(corner);
    }

    /// <summary>
    /// A photograph that is turned or cropped stays a photograph: a JPEG about as large as it was, and not
    /// its samples. A turn moves every sample and changes none.
    /// </summary>
    [Fact]
    public void A_turned_photograph_stays_a_JPEG_of_the_same_samples()
    {
        byte[] photograph = Photograph();
        PictureFramePlan plan = PlanOver(photograph, Picture(PictureSource.Embedded, JpegPart) with
        {
            Transform = new PictureTransform(5_400_000, false, false),
        });

        plan.Image.Codec.ShouldBe("jpeg");
        plan.Image.Bytes.Length.ShouldBeLessThan(photograph.Length * 5 / 4);
        (plan.Picture.Left, plan.Picture.Top).ShouldBe((0, 0));
        plan.Paint(Page, SheetRect).ShouldBe([new IrImageOp(0, Page.Map(SheetRect))]);

        DecodedImage before = JpegDecoder.Decode(photograph, 1_000_000);
        DecodedImage after = JpegDecoder.Decode(plan.Image.Bytes.Span, 1_000_000);
        after.Rgb.ShouldBe(ImageEdits.Apply(before, new PixelWindow(0, 0, 32, 32), new ImageOrientation(false, 1)).Rgb);
    }

    /// <summary>
    /// A crop's payload begins where the photograph's blocks do, and a clip cuts the filling off: the
    /// window's first pixel stands at the frame's corner, and one pixel is as large as the frame says.
    /// </summary>
    [Fact]
    public void A_cropped_photograph_is_laid_so_that_its_window_fills_the_frame()
    {
        // Columns 10 to 25 and rows 4 to 19 of 32 by 32, whose blocks of colour are 16 pixels wide.
        PictureFramePlan plan = PlanOver(Photograph(), Picture(PictureSource.Embedded, JpegPart) with
        {
            Crop = new PictureCrop(31_250, 12_500, 18_750, 37_500),
        });

        plan.Image.Codec.ShouldBe("jpeg");
        (plan.Picture.Left, plan.Picture.Top).ShouldBe((10, 4));
        (plan.Image.Width, plan.Image.Height).ShouldBe((26, 20));

        IrRect frame = Page.Map(SheetRect);
        IReadOnlyList<IrOp> ops = plan.Paint(Page, SheetRect);
        ops.Count.ShouldBe(4);
        ops[0].ShouldBe(new IrSaveOp());
        ops[1].ShouldBe(new IrClipRectOp(frame));
        ops[3].ShouldBe(new IrRestoreOp());

        IrRect payload = ops[2].ShouldBeOfType<IrImageOp>().Rect;
        payload.X.ShouldBe(frame.X - (frame.W * 10 / 16), 1e-9);
        payload.Y.ShouldBe(frame.Y - (frame.H * 4 / 16), 1e-9);
        (payload.X + payload.W).ShouldBe(frame.X + frame.W, 1e-9);
        (payload.Y + payload.H).ShouldBe(frame.Y + frame.H, 1e-9);
    }

    /// <summary>
    /// A photograph on a sheet in black and white (FS-03 §5.5) stays a photograph too: a JPEG no larger than it was,
    /// in grey, turned as its frame says.
    /// </summary>
    [Fact]
    public void A_photograph_in_black_and_white_stays_a_JPEG()
    {
        byte[] photograph = Photograph();
        PictureFramePlan plan = PlanOver(photograph, Picture(PictureSource.Embedded, JpegPart) with
        {
            Transform = new PictureTransform(5_400_000, false, false),
            InBlackAndWhite = true,
        });

        plan.Image.Codec.ShouldBe("jpeg");
        plan.Image.Bytes.Length.ShouldBeLessThan(photograph.Length);
        ImageHeader.TryRead(plan.Image.Bytes.Span, out ImageHeader header).ShouldBeTrue();
        header.Components.ShouldBe(1);

        DecodedImage before = ImageEdits.Apply(
            JpegDecoder.Decode(photograph, 1_000_000), new PixelWindow(0, 0, 32, 32), new ImageOrientation(false, 1));
        DecodedImage after = JpegDecoder.Decode(plan.Image.Bytes.Span, 1_000_000);
        for (int at = 0; at < after.Rgb.Length; at += 3)
        {
            Rgba grey = Rgba.FromRgb(before.Rgb[at], before.Rgb[at + 1], before.Rgb[at + 2]).ToGrey();
            ((int)after.Rgb[at]).ShouldBeInRange(grey.R - 3, grey.R + 3);
        }
    }

    /// <summary>
    /// So a report's photographs cost no pixels of the workbook's number on such a sheet either, whatever their
    /// components. A picture that is none costs them.
    /// </summary>
    [Theory]
    [InlineData("baseline-420-colour.jpg")]
    [InlineData("adobe-cmyk.jpg")]
    public void The_grey_of_a_photograph_is_not_counted(string name)
    {
        byte[] bytes = File.ReadAllBytes(RepoPaths.File("spec/jpeg-cases/" + name));
        ImageHeader.TryRead(bytes, out ImageHeader header).ShouldBeTrue();
        var photograph = new MediaImage(JpegPart, "jpeg", bytes, header.Width, header.Height, HasAlpha: false);
        MediaImage screenshot = MediaSized(PngPart, 64, 32)[PngPart];
        using var governor = new ResourceGovernor(ResourceLimits.Defaults with { MaxEditedPixels = 1 }, CancellationToken.None);
        var edits = new PictureEdits();

        EditedPicture made = edits.Make(photograph, Grey(photograph), governor, out bool refused).ShouldNotBeNull();

        refused.ShouldBeFalse();
        made.Image.Codec.ShouldBe("jpeg");
        ReferenceEquals(made.Image, photograph).ShouldBeFalse();
        Should.Throw<ResourceLimitException>(() => edits.Make(screenshot, Grey(screenshot), governor, out _))
            .Kind.ShouldBe(LimitKind.EditedPixels);

        static PictureEdit Grey(MediaImage image) =>
            new(new PixelWindow(0, 0, image.Width, image.Height), ImageOrientation.Upright, IsGrey: true);
    }

    /// <summary>
    /// A photograph that has no colours is the same payload on every sheet: the part itself when it is shown whole,
    /// and one crop of it, not two. What its effects colour is made grey after them.
    /// </summary>
    [Fact]
    public void A_grey_photograph_is_the_same_on_a_sheet_in_black_and_white()
    {
        byte[] bytes = File.ReadAllBytes(RepoPaths.File("spec/jpeg-cases/baseline-grey.jpg"));
        var photograph = new MediaImage(JpegPart, "jpeg", bytes, 16, 16, HasAlpha: false);
        var whole = new PictureEdit(new PixelWindow(0, 0, 16, 16), ImageOrientation.Upright, IsGrey: true);
        PictureEdit cropped = whole with { Window = new PixelWindow(2, 3, 9, 10) };
        PictureEdit coloured = whole with
        {
            Recolour = new PictureRecolour(Key: new PictureColourKey(Rgba.White, Rgba.FromRgb(255, 0, 0))),
        };
        var edits = new PictureEdits();

        edits.Make(photograph, whole, _governor, out _).ShouldNotBeNull().Image.ShouldBeSameAs(photograph);
        edits.Make(photograph, cropped, _governor, out _)
            .ShouldBeSameAs(edits.Make(photograph, cropped with { IsGrey = false }, _governor, out _));
        edits.Make(photograph, coloured, _governor, out _).ShouldNotBeNull().Image.Codec.ShouldBe("png");
    }

    /// <summary>
    /// What a JPEG cannot carry is written without loss, and the workbook has a number of pixels for it:
    /// a photograph in other colours counts, one in its own does not, and one edit counts once.
    /// </summary>
    [Fact]
    public void Only_what_is_written_without_loss_is_counted()
    {
        var images = new ImageTable(new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            [JpegPart] = new MediaImage(JpegPart, "jpeg", Photograph(), 32, 32, HasAlpha: false),
        });
        using var governor = new ResourceGovernor(ResourceLimits.Defaults with { MaxEditedPixels = 1_024 }, CancellationToken.None);
        PictureSources sources = Sources(images) with { Governor = governor };
        DrawingFrame turned = Picture(PictureSource.Embedded, JpegPart) with { Transform = new PictureTransform(5_400_000, false, false) };
        DrawingFrame grey = turned with { Constructs = new PictureConstructs([], new PictureRecolour(Greyscale: true)) };

        PictureFramePlan recoloured = Planned(grey);
        recoloured.Image.Codec.ShouldBe("png");
        Planned(grey).Image.ShouldBeSameAs(recoloured.Image);
        Planned(turned).Image.Codec.ShouldBe("jpeg");

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => Planned(grey with { Crop = new PictureCrop(0, 0, 50_000, 0) }));
        refusal.Kind.ShouldBe(LimitKind.EditedPixels);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.EditedPixelsExceeded);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Message.ShouldBe(
            "W8115: Edited pictures and painted effects total 1536 pixels; limit is 1024 (RENDLIO_MAX_EDITED_PIXELS)");

        PictureFramePlan Planned(DrawingFrame frame) =>
            PictureFramePainter.Plan(frame, SheetRect, Where, sources, LayoutReport.Builder()).ShouldBeOfType<PictureFramePlan>();
    }

    /// <summary>
    /// The first edit of a photograph is free, because it is no larger than the part. Every further crop of
    /// the same photograph is one more payload of its size, and counts; one of another photograph does not.
    /// </summary>
    [Fact]
    public void A_photograph_is_counted_from_its_second_edit_on()
    {
        const string Other = "xl/media/image3.jpeg";
        var images = new ImageTable(new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            [JpegPart] = new MediaImage(JpegPart, "jpeg", Photograph(), 32, 32, HasAlpha: false),
            [Other] = new MediaImage(Other, "jpeg", Photograph(), 32, 32, HasAlpha: false),
        });
        using var governor = new ResourceGovernor(ResourceLimits.Defaults with { MaxEditedPixels = 1_000 }, CancellationToken.None);
        PictureSources sources = Sources(images) with { Governor = governor };

        // 31 by 32 is 992 pixels: the second crop fits under the 1,000, and the third does not.
        Crop(JpegPart, 1).ShouldNotBeNull();
        Crop(Other, 1).ShouldNotBeNull();
        Crop(JpegPart, 1).ShouldNotBeNull();
        Crop(JpegPart, 2).ShouldNotBeNull();
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => Crop(Other, 2));
        refusal.Kind.ShouldBe(LimitKind.EditedPixels);
        refusal.Fault.ExitCode.ShouldBe(4);

        IChartFramePlan? Crop(string part, int side) => PictureFramePainter.Plan(
            Picture(PictureSource.Embedded, part) with
            {
                Crop = side == 1 ? new PictureCrop(3_125, 0, 0, 0) : new PictureCrop(0, 0, 3_125, 0),
            },
            SheetRect,
            Where,
            sources,
            LayoutReport.Builder());
    }

    /// <summary>
    /// A picture that has to be decoded to be drawn and does not decode is drawn by neither back-end:
    /// <c>unsupported</c> once per picture, and W4103 once for the part.
    /// </summary>
    [Fact]
    public void A_cropped_picture_that_does_not_decode_is_refused_once_per_part() => RefusedOnce(
        Picture(PictureSource.Embedded, JpegPart) with { Crop = new PictureCrop(0, 0, 50_000, 0) },
        Picture(PictureSource.Embedded, JpegPart) with { Crop = new PictureCrop(50_000, 0, 0, 0) });

    /// <summary>The same for one that is turned by 33°, and for one that an outline cuts: their pixels are painted.</summary>
    [Fact]
    public void A_turned_or_cut_picture_that_does_not_decode_is_refused_once_per_part() => RefusedOnce(
        Picture(PictureSource.Embedded, JpegPart) with
        {
            Transform = new PictureTransform(1_980_000, FlipHorizontal: false, FlipVertical: false, new EmuVector(1_428_750, 508_000)),
        },
        Picture(PictureSource.Embedded, JpegPart) with
        {
            Constructs = new PictureConstructs([]) { Look = new PictureLook(new ShapeGeometry.Preset("ellipse", [])) },
        });

    private void RefusedOnce(DrawingFrame one, DrawingFrame other)
    {
        var images = new ImageTable(Media(JpegPart));
        var builder = new ReportBuilder(LayoutStageMessages.Messages);

        PictureFramePainter.Plan(one, SheetRect, Where, Sources(images), builder).ShouldBeNull();
        PictureFramePainter.Plan(other, SheetRect, Where, Sources(images), builder).ShouldBeNull();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        (entry.Id, entry.Status, entry.Count).ShouldBe((Features.F_IMG_Picture, FeatureStatus.Unsupported, 2));
        entry.Detail.ShouldNotBeNull().ShouldContain("cannot be decoded");

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        (warning.Code, warning.Severity).ShouldBe((ParseWarnings.MediaNotRendered, WarningSeverity.Warn));
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe(JpegPart);
        _governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// The memory limit is asked before the decoder allocates, and a run composed without a governor is
    /// refused rather than decoding outside every limit.
    /// </summary>
    [Fact]
    public void A_crop_is_registered_before_it_is_decoded()
    {
        var images = new ImageTable(MediaSized(PngPart, 64, 32));
        DrawingFrame frame = Picture() with { Crop = new PictureCrop(50_000, 0, 0, 0) };

        using var tight = new ResourceGovernor(ResourceLimits.Defaults with { MaxMemoryBytes = 1 }, CancellationToken.None);
        Should.Throw<ResourceLimitException>(() => PictureFramePainter.Plan(
                frame, SheetRect, Where, Sources(images) with { Governor = tight }, LayoutReport.Builder()))
            .Kind.ShouldBe(LimitKind.Memory);
        tight.TrackedNativeBytes.ShouldBe(0);

        Should.Throw<InvalidOperationException>(() => PictureFramePainter.Plan(
                frame, SheetRect, Where, Sources(images) with { Governor = null }, LayoutReport.Builder()))
            .Message.ShouldContain(PngPart);
    }

    /// <summary>
    /// A run its host cancelled stops at the picture it is cutting — a PNG written again or a photograph
    /// that stays one — and what the edit had registered is given back.
    /// </summary>
    /// <param name="photograph">Whether the picture is a JPEG.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cancelled_run_stops_at_the_picture_it_is_cutting(bool photograph)
    {
        MediaImage image = photograph
            ? new MediaImage(JpegPart, "jpeg", Photograph(), 32, 32, HasAlpha: false)
            : MediaSized(PngPart, 64, 32)[PngPart];
        var edit = new PictureEdit(new PixelWindow(3, 0, 20, 32), new ImageOrientation(Mirrored: false, 1));
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        new PictureEdits().Make(image, edit, governor, out _).ShouldNotBeNull();

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => new PictureEdits().Make(image, edit, governor, out _));
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// A crop that leaves less than one pixel of the source visible on either axis is not drawn —
    /// Excel paints it on no page — and is <c>skipped</c>, a faithful absence, with no W3023 for the
    /// constructs it also carries: nothing is drawn, so nothing is drawn without them.
    /// </summary>
    /// <param name="left">The crop's <c>@l</c>.</param>
    /// <param name="top">Its <c>@t</c>.</param>
    /// <param name="right">Its <c>@r</c>.</param>
    /// <param name="bottom">Its <c>@b</c>.</param>
    /// <param name="width">The source's pixel width.</param>
    /// <param name="height">Its pixel height.</param>
    /// <remarks>
    /// The rows are the measured cells of <c>FS-03-picture-crop.md</c> §4 and §5: opposite sides
    /// summing to 100 % and to 120 % across, 100 % down, a 0.9907-pixel window across a 256-pixel
    /// source and a 0.16-pixel one down a 32-pixel source.
    /// </remarks>
    [Theory]
    [InlineData(62_500, 0, 37_500, 0, 64, 32)]
    [InlineData(62_500, 0, 57_500, 0, 64, 32)]
    [InlineData(0, 62_500, 0, 37_500, 64, 32)]
    [InlineData(15_625, 0, 83_988, 0, 256, 3)]
    [InlineData(0, 62_500, 0, 37_000, 64, 32)]
    public void A_crop_that_leaves_no_pixel_visible_is_skipped_and_draws_nothing(
        int left,
        int top,
        int right,
        int bottom,
        int width,
        int height)
    {
        var images = new ImageTable(MediaSized(PngPart, width, height));
        ReportBuilder builder = LayoutReport.Builder();
        DrawingFrame frame = Picture() with
        {
            Crop = new PictureCrop(left, top, right, bottom),
            Transform = new PictureTransform(1_800_000, FlipHorizontal: true, FlipVertical: false),
        };

        PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder).ShouldBeNull();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Detail.ShouldNotBeNull().ShouldContain("less than one pixel visible");
        report.Warnings.ShouldBeEmpty();
        images.Images.ShouldBeEmpty();
    }

    /// <summary>
    /// One pixel is enough, and the boundary is taken exactly: half of a two-pixel source is one
    /// pixel and is drawn, and so is the 1.0112-pixel window §5 measured drawing one column.
    /// </summary>
    /// <param name="left">The crop's <c>@l</c>.</param>
    /// <param name="right">Its <c>@r</c>.</param>
    /// <param name="width">The source's pixel width.</param>
    [Theory]
    [InlineData(50_000, 0, 2)]
    [InlineData(0, 50_000, 2)]
    [InlineData(15_625, 83_980, 256)]
    public void A_crop_that_leaves_one_pixel_visible_is_drawn(int left, int right, int width)
    {
        var crop = new PictureCrop(left, 0, right, 0);
        var images = new ImageTable(MediaSized(PngPart, width, 2));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePlan plan = PictureFramePainter.Plan(Picture() with { Crop = crop }, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        LayoutReport.Seal(builder).Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        (plan.Image.Width, plan.Image.Height, plan.SheetRect).ShouldBe((1, 2, SheetRect));
    }

    /// <summary>
    /// The arithmetic is done in 64 bits: four sides near <see cref="int.MinValue"/> overflow a
    /// 32-bit sum, and the frame must still come out as a finite outset rather than a wrapped one.
    /// </summary>
    [Fact]
    public void An_extreme_outset_does_not_overflow()
    {
        var crop = new PictureCrop(int.MinValue, int.MinValue, int.MinValue, int.MinValue);
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePlan plan = PictureFramePainter.Plan(Picture() with { Crop = crop }, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        IrRect uncropped = plan.SheetRect;
        uncropped.W.ShouldBeGreaterThan(0.0);
        uncropped.W.ShouldBeLessThan(SheetRect.W);
        uncropped.H.ShouldBeGreaterThan(0.0);
        uncropped.H.ShouldBeLessThan(SheetRect.H);
        uncropped.X.ShouldBeGreaterThan(SheetRect.X);
        (uncropped.X + uncropped.W).ShouldBeLessThan(SheetRect.X + SheetRect.W);
    }

    /// <summary>
    /// Every turn is drawn and none is a construct: a whole number of quarter turns by moving the picture's own
    /// pixels, any other by painting it (FS-03 §14.5).
    /// </summary>
    /// <param name="rotation">The <c>@rot</c>, in 60000ths of a degree.</param>
    /// <param name="painted">Whether its pixels are new ones.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(21_600_000, false)]
    [InlineData(-21_600_000, false)]
    [InlineData(43_200_000, false)]
    [InlineData(5_400_000, false)]
    [InlineData(-5_400_000, false)]
    [InlineData(27_000_000, false)]
    [InlineData(-1_800_000, true)]
    [InlineData(21_600_001, true)]
    [InlineData(1, true)]
    [InlineData(20_000, true)]
    [InlineData(int.MaxValue, true)]
    [InlineData(int.MinValue, true)]
    public void Every_turn_is_drawn(int rotation, bool painted)
    {
        ReportBuilder builder = LayoutReport.Builder();
        IChartFramePlan? plan = PictureFramePainter.Plan(
            Picture() with { Transform = new PictureTransform(rotation, FlipHorizontal: false, FlipVertical: false) },
            SheetRect,
            Where,
            Sources(new ImageTable(MediaSized(PngPart, 4, 2))),
            builder);

        plan.ShouldNotBeNull().ShouldBeOfType(painted ? typeof(ShapeFramePlan) : typeof(PictureFramePlan));
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// A crop of nothing is no crop — the part itself over the frame — and a crop is never a
    /// construct whichever side moves and in whichever direction: each is drawn, and none is named.
    /// </summary>
    [Fact]
    public void A_crop_of_nothing_is_no_crop_and_no_crop_is_ever_named()
    {
        var images = new ImageTable(Media(PngPart));
        PictureFramePlan plain = PictureFramePainter.Plan(
            Picture() with { Crop = new PictureCrop(0, 0, 0, 0) }, SheetRect, Where, Sources(images), LayoutReport.Builder())
            .ShouldBeOfType<PictureFramePlan>();

        plain.Image.ShouldBeSameAs(images.Media[PngPart]);
        plain.Paint(Page, SheetRect).ShouldHaveSingleItem().ShouldBeOfType<IrImageOp>().Rect.ShouldBe(Page.Map(SheetRect));

        foreach (PictureCrop crop in new[]
                 {
                     new PictureCrop(1, 0, 0, 0),
                     new PictureCrop(0, -1, 0, 0),
                     new PictureCrop(0, 0, 25_000, 0),
                     new PictureCrop(0, 0, 0, 50_000),
                     new PictureCrop(-10_000, 0, 30_000, 0),
                 })
        {
            CompatibilityReport report = Graded(Picture() with { Crop = crop });
            report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered, crop.ToString());
            report.Warnings.ShouldBeEmpty(crop.ToString());
        }
    }

    /// <summary>
    /// The line about a picture stands outside of a path that may be extruded, as every path may that does not say
    /// otherwise, and on the edge of one that may not, as a shape's line does.
    /// </summary>
    [Fact]
    public void The_line_about_a_picture_stands_outside_of_the_paths_that_may_be_extruded()
    {
        ModelShapeLine line = ModelShapeLine.Empty with { Width = 50_800, Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)) };
        ShapeFramePlan plan = Planned(
            new PictureLook(Paths(Box(0, 40), Box(60, 100) with { ExtrusionOk = false })) { Line = line });

        plan.Ops.OfType<ShapeStrokeOp>().Select(Extent).ShouldBe(
            [(SheetRect.X - 2.0, SheetRect.X + 45.0 + 2.0), (SheetRect.X + 67.5, SheetRect.X + 112.5)]);

        // A preset's paths, too: a rectangle's says nothing, and the edges of a can say that they are not.
        Extent(Preset("rect")).ShouldBe((SheetRect.X - 2.0, SheetRect.X + SheetRect.W + 2.0));
        (double left, double right) = Extent(Preset("can"));
        left.ShouldBe(SheetRect.X, 1e-9);
        right.ShouldBe(SheetRect.X + SheetRect.W, 1e-9);

        ShapeStrokeOp Preset(string name) =>
            Planned(new PictureLook(new ShapeGeometry.Preset(name, [])) { Line = line }).Ops.OfType<ShapeStrokeOp>().ShouldHaveSingleItem();

        static (double Left, double Right) Extent(ShapeStrokeOp op)
        {
            double[] across = [.. op.Segments.Where(static to => to.Cmd != 'Z').Select(static to => to.Args[^2])];
            return (across.Min(), across.Max());
        }
    }

    /// <summary>A picture is spread over the paths that are filled: a pointer beside them takes nothing of it.</summary>
    [Fact]
    public void A_picture_is_spread_over_the_paths_that_are_filled()
    {
        ShapeFramePlan plan = Planned(new PictureLook(Paths(
            Box(0, 100),
            Box(-100, 50) with { Fill = PathFillMode.None })));

        ShapePictureOp picture = plan.Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>();
        Column(picture, 1.0).ShouldBeInRange(0, 1);
        Column(picture, 56.0).ShouldBeInRange(39, 40);
        Column(picture, 111.5).ShouldBeInRange(78, 79);
    }

    /// <summary>
    /// What a crop leaves of a tile is as large as the whole picture: sixty points here for forty columns, and thirty for
    /// twenty rows.
    /// </summary>
    [Fact]
    public void A_cropped_tile_has_the_size_of_the_whole_picture()
    {
        ShapeFramePlan plan = Planned(new PictureLook(Tile: new BlipTile()), new PictureCrop(50_000, 50_000, 0, 0));

        ShapePictureOp picture = plan.Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>();
        Column(picture, 1.5).ShouldBeInRange(40, 42);
        Column(picture, 30.0).ShouldBeInRange(59, 61);
        Column(picture, 58.5).ShouldBeInRange(78, 79);
        Column(picture, 61.5).ShouldBeInRange(40, 42);
        Row(picture, 15.0).ShouldBeInRange(29, 31);
        Row(picture, 29.0).ShouldBeInRange(38, 39);
        Row(picture, 31.0).ShouldBeInRange(20, 21);
    }

    /// <summary>A tile is as wide as <c>@sx</c> makes it and as high as <c>@sy</c> does: here sixty points by fifteen.</summary>
    [Fact]
    public void A_tile_has_a_scale_of_its_own_on_each_axis()
    {
        ShapeFramePlan plan = Planned(new PictureLook(Tile: new BlipTile(ScaleY: 50_000)));

        ShapePictureOp picture = plan.Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>();
        Column(picture, 30.0).ShouldBeInRange(39, 41);
        Column(picture, 58.5).ShouldBeInRange(77, 79);
        Row(picture, 7.5).ShouldBeInRange(19, 21);
        Row(picture, 14.5).ShouldBeInRange(37, 39);
        Row(picture, 15.5).ShouldBeInRange(0, 2);
    }

    /// <summary>The preset that cuts a picture has the adjusts the file states, and not the ones of its own.</summary>
    [Fact]
    public void A_picture_is_cut_by_the_adjusts_it_states()
    {
        // Three points from both sides lie within a corner of 6.7 points, the preset's own, and outside of one of twenty.
        Corner().ShouldBe((byte)255);
        Corner(new GeometryGuide("adj", "val 50000")).ShouldBe((byte)0);

        byte Corner(params GeometryGuide[] adjusts)
        {
            ShapePictureOp picture = Planned(new PictureLook(new ShapeGeometry.Preset("roundRect", adjusts)))
                .Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>();
            return Alpha(picture, 3.0, 3.0);
        }
    }

    /// <summary>
    /// The line of a picture lies outside of it whatever <c>@algn</c> says (measured), so that an inset one is drawn as
    /// Excel draws it and is nothing to report. In a shape it would be.
    /// </summary>
    [Fact]
    public void An_inset_line_about_a_picture_is_no_approximation()
    {
        ModelShapeLine line = ModelShapeLine.Empty with
        {
            Width = 50_800,
            Alignment = LineAlignment.Inset,
            Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)),
        };
        ReportBuilder report = LayoutReport.Builder();

        PictureFramePainter.Plan(
                Picture() with { Constructs = new PictureConstructs([]) { Look = new PictureLook { Line = line } } },
                SheetRect,
                Where,
                Sources(new ImageTable(MediaSized(PngPart, 80, 40))),
                report)
            .ShouldNotBeNull();

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        sealed_.Warnings.ShouldBeEmpty();
    }

    /// <summary>A picture that its effects make half transparent throws a shadow of half the strength.</summary>
    [Fact]
    public void A_picture_that_is_made_transparent_throws_a_fainter_shadow()
    {
        Shadow(new PictureRecolour()).ShouldBe((byte)255);
        Shadow(new PictureRecolour { Alpha = 50_000 }).ShouldBeInRange((byte)126, (byte)129);

        byte Shadow(PictureRecolour recolour)
        {
            var look = new PictureLook
            {
                Effects = ShapeEffects.None with { Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 0, 50_800, 0) },
            };
            ShapeFramePlan plan = PictureFramePainter.Plan(
                    Picture() with { Constructs = new PictureConstructs([], recolour) { Look = look } },
                    SheetRect,
                    Where,
                    Sources(new ImageTable(MediaSized(PngPart, 80, 40))),
                    LayoutReport.Builder())
                .ShouldBeOfType<ShapeFramePlan>();

            plan.Ops.Length.ShouldBe(2);
            return Alpha(plan.Ops[0].ShouldBeOfType<ShapePictureOp>(), 60.0, 20.0);
        }
    }

    /// <summary>FS-19 §6.1: the light on a bevelled picture turns with the picture: what is light above is light below when it stands on its head.</summary>
    [Fact]
    public void The_light_on_a_picture_turns_with_it()
    {
        byte[] half = new byte[80 * 40 * 3];
        Array.Fill(half, (byte)128);
        var grey = new MediaImage(PngPart, "png", PngEncoder.Encode(new DecodedImage(80, 40, half, Alpha: null)), 80, 40, HasAlpha: false);
        Above(rotation: 0).ShouldBeGreaterThan(20);
        Above(rotation: 10_800_000).ShouldBeLessThan(-20);

        // How much lighter the bevel is at the upper edge of the frame than at the lower one.
        int Above(int rotation)
        {
            var look = new PictureLook
            {
                Effects = ShapeEffects.None with
                {
                    Light = new ShapeLight(LightRig.ThreePoint),
                    Depth = new ShapeDepth(Bevel: new ShapeBevel(101_600, 101_600, BevelPreset.Circle), Solid: true),
                },
            };
            ShapePictureOp lit = PictureFramePainter.Plan(
                    Picture() with
                    {
                        Constructs = new PictureConstructs([]) { Look = look },
                        Transform = new PictureTransform(rotation, FlipHorizontal: false, FlipVertical: false),
                    },
                    SheetRect,
                    Where,
                    Sources(new ImageTable(new Dictionary<string, MediaImage> { [PngPart] = grey })),
                    LayoutReport.Builder())
                .ShouldBeOfType<ShapeFramePlan>().Ops.ShouldHaveSingleItem().ShouldBeOfType<ShapePictureOp>();
            DecodedImage image = Decoded(((PictureFramePlan)lit.Picture).Image.Bytes.ToArray());
            return Light(2.0) - Light(SheetRect.H - 2.0);

            int Light(double down)
            {
                int row = (int)((SheetRect.Y + down - lit.Box.Y) * image.Height / lit.Box.H);
                int at = ((row * image.Width) + (image.Width / 2)) * 3;
                return image.Rgb[at + 2];
            }
        }
    }

    /// <summary>
    /// The three cases <see cref="DrawingLayer"/> decides before it asks for a plan, each graded as
    /// itself — with a picture that does not print graded as one whatever its anchor says, and a
    /// hidden one graded as hidden first.
    /// </summary>
    /// <param name="reason">
    /// Why the layer planned nothing — a <see cref="ShapeFrameSkip"/> member's name, since a public
    /// theory cannot take the internal enum itself.
    /// </param>
    /// <param name="prints">The frame's <c>@fPrintsWithSheet</c>.</param>
    /// <param name="status">The grade.</param>
    /// <param name="phrase">The part of the grade's one sentence that is about it.</param>
    [Theory]
    [InlineData(nameof(ShapeFrameSkip.Hidden), true, FeatureStatus.Skipped, "xdr:cNvPr/@hidden")]
    [InlineData(nameof(ShapeFrameSkip.Hidden), false, FeatureStatus.Skipped, "xdr:cNvPr/@hidden")]
    [InlineData(nameof(ShapeFrameSkip.NoRectangle), true, FeatureStatus.Unsupported, "nothing places the picture")]
    [InlineData(nameof(ShapeFrameSkip.NoRectangle), false, FeatureStatus.Skipped, "fPrintsWithSheet")]
    [InlineData(nameof(ShapeFrameSkip.NoArea), true, FeatureStatus.Skipped, "no area")]
    [InlineData(nameof(ShapeFrameSkip.NoArea), false, FeatureStatus.Skipped, "fPrintsWithSheet")]
    public void A_picture_the_layer_plans_nothing_for_is_graded_as_itself(
        string reason,
        bool prints,
        FeatureStatus status,
        string phrase)
    {
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePainter.Skip(
            Picture() with { PrintsWithSheet = prints },
            Where,
            builder,
            Enum.Parse<ShapeFrameSkip>(reason));

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(status);
        entry.Detail.ShouldNotBeNull().ShouldContain(phrase);
        report.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// Two pictures of different sources on one sheet are two occurrences of one entry per status,
    /// and the detail is the first one recorded — FS-09 §6's rule, and FS-09 OPEN-7's known cost.
    /// W4106 is what keeps the dangling one visible beside a payload the build does not draw.
    /// </summary>
    [Fact]
    public void Two_byteless_pictures_aggregate_into_one_entry_whose_detail_is_the_first()
    {
        ReportBuilder builder = LayoutReport.Builder();
        _ = PictureFramePainter.Plan(Picture(PictureSource.Embedded, "xl/media/image9.bmp"), SheetRect, Where, Sources(new ImageTable(Media())), builder);
        _ = PictureFramePainter.Plan(Picture(PictureSource.Dangling, part: null), SheetRect, new ReportLocation("Sheet1", "D2", Name), Sources(new ImageTable(Media())), builder);

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["B2", "D2"]);
        entry.Detail.ShouldNotBeNull().ShouldContain("of a format that is not drawn");
    }

    /// <summary>
    /// A plan takes its image id when it paints, not when it is made: FS-08 §3's "first use" is the
    /// op, so the picture a page names first is entry 0 whichever was planned first, and a second op
    /// over one part names the entry it already has.
    /// </summary>
    [Fact]
    public void A_plan_takes_its_image_id_when_it_paints_and_not_when_it_is_made()
    {
        var images = new ImageTable(Media(PngPart, JpegPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePlan png = PictureFramePainter.Plan(Picture(), SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();
        PictureFramePlan jpeg = PictureFramePainter.Plan(Picture(PictureSource.Embedded, JpegPart), SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        images.Images.ShouldBeEmpty("a plan names no image until a page draws it");

        Id(jpeg).ShouldBe(0);
        Id(png).ShouldBe(1);
        Id(jpeg).ShouldBe(0);

        images.Images.Select(static image => image.Codec).ShouldBe(["jpeg", "png"]);

        static int Id(PictureFramePlan plan) =>
            plan.Paint(Page, SheetRect).ShouldHaveSingleItem().ShouldBeOfType<IrImageOp>().ImageId;
    }

    /// <summary>Only an <c>xdr:pic</c> is this arm's.</summary>
    [Fact]
    public void Only_a_picture_is_this_arms()
    {
        foreach (DrawingFrameKind kind in Enum.GetValues<DrawingFrameKind>())
        {
            PictureFramePainter.Draws(kind).ShouldBe(kind == DrawingFrameKind.Picture, kind.ToString());
        }
    }

    /// <summary>Every argument is guarded.</summary>
    [Fact]
    public void Null_arguments_are_refused()
    {
        DrawingFrame frame = Picture();
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureSources sources = Sources(images);

        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(null!, SheetRect, Where, sources, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, null!, sources, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, Where, null!, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, Where, sources, null!));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(null!, Where, builder, ShapeFrameSkip.Hidden));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(frame, null!, builder, ShapeFrameSkip.Hidden));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(frame, Where, null!, ShapeFrameSkip.Hidden));
    }

    /// <summary>
    /// A media table over the parts given, keyed as <see cref="WorkbookModel.Media"/> keys it. The PNG
    /// is a real 2 × 2 raster, because a picture that is cropped or turned is decoded; the JPEG is
    /// markers and nothing more, which is a payload that is admitted and does not decode.
    /// </summary>
    internal static IReadOnlyDictionary<string, MediaImage> Media(params string[] parts)
    {
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in parts)
        {
            bool png = part.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            byte[] payload = png ? Raster(2, 2) : JpegMarkers;
            media.Add(part, new MediaImage(part, png ? "png" : "jpeg", payload, Width: 2, Height: 2, HasAlpha: png));
        }

        return media;
    }

    /// <summary>A media table over one PNG part of the size given, every pixel naming where it is.</summary>
    private static Dictionary<string, MediaImage> MediaSized(string part, int width, int height) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            [part] = new MediaImage(part, "png", Raster(width, height), width, height, HasAlpha: false),
        };

    /// <summary>A PNG whose red is the column and whose green is the row.</summary>
    private static byte[] Raster(int width, int height)
    {
        byte[] rgb = new byte[width * height * 3];
        for (int index = 0; index < width * height; index++)
        {
            rgb[index * 3] = (byte)(index % width);
            rgb[(index * 3) + 1] = (byte)(index / width);
        }

        return PngEncoder.Encode(new DecodedImage(width, height, rgb, Alpha: null));
    }

    /// <summary>A photograph of 32 by 32 pixels in blocks of 16: <c>spec/jpeg-cases</c>.</summary>
    private static byte[] Photograph() => File.ReadAllBytes(RepoPaths.File("spec/jpeg-cases/baseline-420-colour.jpg"));

    /// <summary>One frame planned over one photograph, which is drawn with nothing to report.</summary>
    private PictureFramePlan PlanOver(byte[] photograph, DrawingFrame frame)
    {
        var images = new ImageTable(new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            [JpegPart] = new MediaImage(JpegPart, "jpeg", photograph, 32, 32, HasAlpha: false),
        });
        ReportBuilder builder = LayoutReport.Builder();
        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(images), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();
        _governor.TrackedNativeBytes.ShouldBe(0);
        return plan;
    }

    private static DecodedImage Decoded(byte[] png) => PngDecoder.Decode(png, 1_000_000);

    /// <summary>Which pixel of a <see cref="Raster"/> one pixel of a payload is.</summary>
    private static (int Column, int Row) Pixel(DecodedImage image, int x, int y)
    {
        int at = ((y * image.Width) + x) * 3;
        return (image.Rgb[at], image.Rgb[at + 1]);
    }

    /// <summary>A picture of 80 by 40 pixels, sixty points wide, in the frame and the look given.</summary>
    private ShapeFramePlan Planned(PictureLook look, PictureCrop? crop = null) => PictureFramePainter.Plan(
            Picture() with { Constructs = new PictureConstructs([]) { Look = look }, Crop = crop },
            SheetRect,
            Where,
            Sources(new ImageTable(MediaSized(PngPart, 80, 40))),
            LayoutReport.Builder())
        .ShouldBeOfType<ShapeFramePlan>();

    /// <summary>Which column of the picture is painted so many points from the frame's left edge.</summary>
    private static int Column(ShapePictureOp picture, double fromLeft)
    {
        DecodedImage image = Decoded(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray());
        return Pixel(image, (int)((SheetRect.X + fromLeft - picture.Box.X) * image.Width / picture.Box.W), image.Height / 2).Column;
    }

    /// <summary>Which row of it so many points from the frame's upper edge.</summary>
    private static int Row(ShapePictureOp picture, double fromTop)
    {
        DecodedImage image = Decoded(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray());
        return Pixel(image, 0, (int)((SheetRect.Y + fromTop - picture.Box.Y) * image.Height / picture.Box.H)).Row;
    }

    /// <summary>How opaque a payload is so many points from the frame's left edge and from its upper one.</summary>
    private static byte Alpha(ShapePictureOp picture, double fromLeft, double fromTop)
    {
        DecodedImage image = Decoded(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray());
        int column = (int)((SheetRect.X + fromLeft - picture.Box.X) * image.Width / picture.Box.W);
        int row = (int)((SheetRect.Y + fromTop - picture.Box.Y) * image.Height / picture.Box.H);
        return image.Alpha.ShouldNotBeNull()[(row * image.Width) + column];
    }

    private static ShapeGeometry.Custom Paths(params ModelGeometryPath[] paths) => new([], [], null, paths);

    /// <summary>A rectangle from the top to the bottom of the frame, between two hundredths of its width.</summary>
    private static ModelGeometryPath Box(int left, int right) => new(
        100,
        100,
        PathFillMode.Normal,
        Stroke: true,
        ExtrusionOk: true,
        [
            new PathCommand(PathCommandKind.MoveTo, "moveTo", [Number(left), "0"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [Number(right), "0"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [Number(right), "100"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [Number(left), "100"]),
            new PathCommand(PathCommandKind.Close, "close", []),
        ]);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One anchored picture embedding the PNG part, or the source and part given.</summary>
    private static DrawingFrame Picture(PictureSource source = PictureSource.Embedded, string? part = PngPart) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
            To: null,
            Position: null,
            new EmuVector(1_428_750, 508_000)),
        Name,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: part,
        source,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>What the report says of one frame, over a table admitting both parts.</summary>
    private CompatibilityReport Graded(DrawingFrame frame)
    {
        ReportBuilder builder = LayoutReport.Builder();
        _ = PictureFramePainter.Plan(frame, SheetRect, Where, Sources(new ImageTable(Media(PngPart, JpegPart))), builder);
        return LayoutReport.Seal(builder);
    }

    /// <summary>
    /// A picture's sources over one table. The translations carry no governor: every picture here is a
    /// raster one, which never asks for a translation, and one that did would fail loudly.
    /// </summary>
    private PictureSources Sources(ImageTable images) => new(
        images,
        new SvgPictureTranslations(theme: null, governor: null, SvgLimits.Defaults),
        _governor);

    /// <summary>A report's rows as text, every field a reader sees.</summary>
    private static IReadOnlyList<string> Rows(CompatibilityReport report) =>
    [
        .. report.Features.Select(static entry =>
            $"{entry.Id} {entry.Status} x{entry.Count} [{string.Join("; ", entry.Locations)}] :: {entry.Detail}"),
        .. report.Warnings.Select(static warning => $"{warning.Code} {warning.Severity} [{warning.Location}] :: {warning.Message}"),
    ];
}
