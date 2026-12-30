using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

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
/// <para>
/// <b>Each case is asked both ways.</b> A conversion asks <see cref="PictureFramePainter.Plan"/> and
/// a diagnose asks <see cref="PictureFramePainter.Grade"/> (FS-09 §5), and the two must write the
/// same rows; <see cref="Grade_writes_what_Plan_writes"/> holds them equal over every disposition,
/// so the cases below can each assert through one of them.
/// </para>
/// </remarks>
public sealed class PictureFramePainterTests
{
    private const string Name = "Picture 1";

    private const string PngPart = "xl/media/image1.png";

    private const string JpegPart = "xl/media/image2.jpeg";

    /// <summary>A frame rectangle in sheet points: B2:C3 on a 56.25 × 20 pt grid.</summary>
    private static readonly IrRect SheetRect = new(56.25, 20.0, 112.5, 40.0);

    /// <summary>A page transform with an origin and a scale that are both not the identity.</summary>
    private static readonly FrameTransform Page = new(50.4, 54.0, 0.5);

    private static readonly ReportLocation Where = new("Sheet1", "B2", Name);

    /// <summary>PNG's eight-byte signature: the payload every admitted PNG part here carries.</summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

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

        PictureFramePlan plan = PictureFramePainter.Plan(Picture(), SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ShouldBe(Where);
        entry.Detail.ShouldNotBeNull().ShouldContain("on every page that rectangle reaches");

        // The clip handed in is the page's, and the op ignores it: §14.1's "whole frame under a
        // per-page clip" is the layer's clip around an op that is the whole frame.
        IrImageOp op = plan.Paint(Page, new IrRect(0, 0, 1, 1)).ShouldHaveSingleItem().ShouldBeOfType<IrImageOp>();
        op.ImageId.ShouldBe(0);
        op.Rect.ShouldBe(new IrRect(50.4 + (56.25 * 0.5), 54.0 + (20.0 * 0.5), 112.5 * 0.5, 40.0 * 0.5));
        images.Images.ShouldHaveSingleItem().Codec.ShouldBe("png");
    }

    /// <summary>
    /// A picture with no usable bytes is <c>unsupported</c>, draws nothing, and is worded by how it
    /// reached none — keyed on a phrase nothing else in the four details carries.
    /// </summary>
    /// <param name="source">How the frame names its bytes.</param>
    /// <param name="part">The part it resolved to, if any.</param>
    /// <param name="phrase">The phrase only its detail carries.</param>
    [Theory]
    [InlineData(PictureSource.Embedded, "xl/media/image9.bmp", "not a payload layer 7 draws")]
    [InlineData(PictureSource.Embedded, null, "not a payload layer 7 draws")]
    [InlineData(PictureSource.Dangling, null, "does not hold the bytes")]
    [InlineData(PictureSource.Linked, null, "@r:link")]
    [InlineData(PictureSource.None, null, "states no a:blip")]
    public void A_picture_with_no_usable_bytes_is_unsupported_in_the_words_its_source_earns(
        PictureSource source,
        string? part,
        string phrase)
    {
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();

        PictureFramePainter.Plan(Picture(source, part), SheetRect, Where, images, NoSvg(), builder).ShouldBeNull();

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Detail.ShouldNotBeNull().ShouldContain(phrase);

        images.Images.ShouldBeEmpty();
    }

    /// <summary>
    /// The three byteless arms say they are the final reading — the claim that separates them from
    /// a payload this milestone merely does not draw yet, whose detail does not make it.
    /// </summary>
    [Fact]
    public void A_byteless_picture_is_the_final_reading_and_says_so()
    {
        foreach (PictureSource source in new[] { PictureSource.Dangling, PictureSource.Linked, PictureSource.None })
        {
            Graded(Picture(source, part: null)).Features.ShouldHaveSingleItem().Detail
                .ShouldNotBeNull()
                .ShouldContain("final reading rather than a milestone gap", customMessage: source.ToString());
        }

        Graded(Picture(PictureSource.Embedded, "xl/media/image9.bmp")).Features.ShouldHaveSingleItem().Detail
            .ShouldNotBeNull()
            .ShouldNotContain("final reading");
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

        PictureFramePainter.Plan(frame, SheetRect, Where, images, NoSvg(), builder).ShouldBeNull();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Detail.ShouldNotBeNull().ShouldContain("fPrintsWithSheet");
        report.Warnings.ShouldBeEmpty();
        images.Images.ShouldBeEmpty();
    }

    /// <summary>
    /// Every construct the arm cannot paint takes the documented fallback — the picture drawn
    /// untransformed in its rectangle — and is named in one W3023, in a fixed order: the turn, the
    /// two mirrors, the tile, then the rest as the reader listed them. A crop beside them is drawn
    /// and named nowhere.
    /// </summary>
    [Fact]
    public void Every_unapplied_construct_is_named_in_one_W3023_in_a_fixed_order()
    {
        var images = new ImageTable(Media(PngPart));
        ReportBuilder builder = LayoutReport.Builder();
        var crop = new PictureCrop(0, 0, 0, -500);
        DrawingFrame frame = Picture() with
        {
            Transform = new PictureTransform(1_800_000, FlipHorizontal: true, FlipVertical: true),
            Crop = crop,
            Tiled = true,
            Constructs = new PictureConstructs(["a:lum", "a:ln"]),
        };

        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldNotBeNull().ShouldContain("documented fallback");

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.PictureConstructNotApplied);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Location.ShouldBe(Where);
        warning.Message.ShouldBe(
            "Picture 'Picture 1': a:xfrm/@rot (30°), a:xfrm/@flipH, a:xfrm/@flipV, a:tile, a:lum, a:ln "
            + "not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)");

        // The fallback is drawn, not dropped — and drawn through the crop's window, which is the one
        // construct here the arm reproduces.
        plan.Paint(Page, SheetRect).ShouldBe(
        [
            new IrClipRectOp(Page.Map(SheetRect)),
            new IrImageOp(0, Page.Map(PictureFramePainter.Uncropped(SheetRect, crop))),
        ]);
    }

    /// <summary>
    /// A crop is drawn rather than approximated (§14.1): <c>rendered</c>, no W3023, and the whole
    /// raster over the rectangle the section's inverse recovers, under a clip to the frame — both
    /// mapped through the same page transform, so the window lands where an uncropped picture would.
    /// </summary>
    [Fact]
    public void A_crop_is_drawn_as_its_whole_source_under_a_clip_to_the_frame()
    {
        // The orientation raster's own 64 × 32, so the window is 16 × 16 pixels — well over one.
        var images = new ImageTable(MediaSized(PngPart, 64, 32));
        ReportBuilder builder = LayoutReport.Builder();

        // RE-1241's crop: a quarter off the left, an eighth off the top, half off the right and three
        // eighths off the bottom, so the window is a quarter of the source's width and half its height.
        DrawingFrame frame = Picture() with { Crop = new PictureCrop(25_000, 12_500, 50_000, 37_500) };

        PictureFramePlan plan = PictureFramePainter.Plan(frame, SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldBeEmpty();

        // frameRect (56.25, 20, 112.5, 40) is the window: the source is 112.5 / 0.25 = 450 wide and
        // 40 / 0.5 = 80 tall, and starts a quarter of 450 left of the window and an eighth of 80
        // above it — (-56.25, 10, 450, 80) in sheet points, then halved onto the page.
        plan.UncroppedRect.ShouldBe(new IrRect(-56.25, 10.0, 450.0, 80.0));
        plan.Paint(Page, new IrRect(0, 0, 1, 1)).ShouldBe(
        [
            new IrClipRectOp(new IrRect(50.4 + (56.25 * 0.5), 54.0 + (20.0 * 0.5), 112.5 * 0.5, 40.0 * 0.5)),
            new IrImageOp(0, new IrRect(50.4 - (56.25 * 0.5), 54.0 + (10.0 * 0.5), 450.0 * 0.5, 80.0 * 0.5)),
        ]);
    }

    /// <summary>
    /// The uncropped rectangle is §14.1's inverse over the measured cells: Excel's own markup for a
    /// crop, fed through it, gives back where Excel's export puts the whole raster.
    /// </summary>
    /// <remarks>
    /// The inset is RE-1241's cell (the unpublished oracle-probe record <c>FS-03-pictures</c> §3): the
    /// window <c>a:off</c> 3175000 × 603250, <c>a:ext</c> 381000 × 381000 recovers the untouched
    /// control's 2794000 × 508000 and 1524000 × 762000. The outset and the all-negative crop are
    /// RE-1298's (<c>FS-03-picture-crop.md</c> §3): the object model's own outset grows a 120 × 60
    /// picture at (30, 160) into a 150 × 75 frame at (0, 145) and the raster stays where it was, and
    /// a −50 % crop on every side halves the raster about the frame's centre.
    /// </remarks>
    [Fact]
    public void The_uncropped_rectangle_is_section_14_1s_inverse_over_the_measured_cells()
    {
        (string Cell, IrRect Frame, PictureCrop Crop, IrRect Uncropped)[] cells =
        [
            ("inset", Points(3_175_000, 603_250, 381_000, 381_000), new PictureCrop(25_000, 12_500, 50_000, 37_500), Points(2_794_000, 508_000, 1_524_000, 762_000)),
            ("outset", Points(0, 1_841_500, 1_905_000, 952_500), new PictureCrop(-25_000, -25_000, 0, 0), new IrRect(30.0, 160.0, 120.0, 60.0)),
            ("all-negative", new IrRect(62.5, 310.0, 117.5, 60.0), new PictureCrop(-50_000, -50_000, -50_000, -50_000), new IrRect(91.875, 325.0, 58.75, 30.0)),
        ];

        foreach ((string cell, IrRect frame, PictureCrop crop, IrRect uncropped) in cells)
        {
            IrRect actual = PictureFramePainter.Uncropped(frame, crop);

            actual.X.ShouldBe(uncropped.X, 1e-9, cell);
            actual.Y.ShouldBe(uncropped.Y, 1e-9, cell);
            actual.W.ShouldBe(uncropped.W, 1e-9, cell);
            actual.H.ShouldBe(uncropped.H, 1e-9, cell);
        }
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

        PictureFramePainter.Plan(frame, SheetRect, Where, images, NoSvg(), builder).ShouldBeNull();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Detail.ShouldNotBeNull().ShouldContain("less than one pixel of its source visible");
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

        PictureFramePlan plan = PictureFramePainter.Plan(Picture() with { Crop = crop }, SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();

        LayoutReport.Seal(builder).Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        plan.UncroppedRect.ShouldBe(PictureFramePainter.Uncropped(SheetRect, crop));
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

        PictureFramePlan plan = PictureFramePainter.Plan(Picture() with { Crop = crop }, SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();

        IrRect uncropped = plan.UncroppedRect.ShouldNotBeNull();
        uncropped.W.ShouldBeGreaterThan(0.0);
        uncropped.W.ShouldBeLessThan(SheetRect.W);
        uncropped.H.ShouldBeGreaterThan(0.0);
        uncropped.H.ShouldBeLessThan(SheetRect.H);
        uncropped.X.ShouldBeGreaterThan(SheetRect.X);
        (uncropped.X + uncropped.W).ShouldBeLessThan(SheetRect.X + SheetRect.W);
    }

    /// <summary>
    /// A turn that is a whole number of turns leaves the picture where it was, so drawing it
    /// unturned is faithful and it is no construct; any other turn is named, in degrees, to as many
    /// places as it needs.
    /// </summary>
    /// <param name="rotation">The <c>@rot</c>, in 60000ths of a degree.</param>
    /// <param name="named">The construct W3023 names, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(0, null)]
    [InlineData(21_600_000, null)]
    [InlineData(-21_600_000, null)]
    [InlineData(43_200_000, null)]
    [InlineData(5_400_000, "a:xfrm/@rot (90°)")]
    [InlineData(-5_400_000, "a:xfrm/@rot (-90°)")]
    [InlineData(21_600_001, "a:xfrm/@rot (360.000017°)")]
    [InlineData(1, "a:xfrm/@rot (0.000017°)")]
    [InlineData(20_000, "a:xfrm/@rot (0.333333°)")]
    public void A_whole_number_of_turns_is_no_turn(int rotation, string? named)
    {
        CompatibilityReport report = Graded(Picture() with
        {
            Transform = new PictureTransform(rotation, FlipHorizontal: false, FlipVertical: false),
        });

        if (named is null)
        {
            report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
            report.Warnings.ShouldBeEmpty();
            return;
        }

        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);
        report.Warnings.ShouldHaveSingleItem().Message.ShouldBe(
            $"Picture 'Picture 1': {named} not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)");
    }

    /// <summary>
    /// W3023 spells a turn in the invariant culture whatever the host's: a fraction keeps its dot
    /// and a negative turn its hyphen-minus (FS-00 §3 R4) — the one number the arm formats into a
    /// message.
    /// </summary>
    /// <param name="rotation">The <c>@rot</c>, in 60000ths of a degree.</param>
    /// <param name="degrees">How W3023 spells it.</param>
    /// <remarks>
    /// <c>IMG/anchored-pictures</c>' culture theory cannot see this: its one turn is 30°, which
    /// every culture spells alike. The culture here separates fractions with a comma and signs a
    /// negative with <c>!</c>, so a turn formatted in the current culture cannot pass.
    /// </remarks>
    [Theory]
    [InlineData(20_000, "0.333333°")]
    [InlineData(-20_000, "-0.333333°")]
    [InlineData(-5_400_000, "-90°")]
    public void A_turn_is_spelled_in_the_invariant_culture_whatever_the_hosts(int rotation, string degrees)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile this theory becomes a no-op.
            (-1.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!1,5");

            Graded(Picture() with { Transform = new PictureTransform(rotation, FlipHorizontal: false, FlipVertical: false) })
                .Warnings.ShouldHaveSingleItem().Message.ShouldBe(
                    $"Picture 'Picture 1': a:xfrm/@rot ({degrees}) not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// A crop of nothing is no crop — one op over the frame, no clip — and a crop is never a
    /// construct whichever side moves and in whichever direction: each is drawn, and none is named.
    /// </summary>
    [Fact]
    public void A_crop_of_nothing_is_no_crop_and_no_crop_is_ever_named()
    {
        var images = new ImageTable(Media(PngPart));
        PictureFramePlan plain = PictureFramePainter.Plan(
            Picture() with { Crop = new PictureCrop(0, 0, 0, 0) }, SheetRect, Where, images, NoSvg(), LayoutReport.Builder())
            .ShouldBeOfType<PictureFramePlan>();

        plain.UncroppedRect.ShouldBeNull();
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
    /// <param name="phrase">A phrase only that grade's detail carries.</param>
    [Theory]
    [InlineData(nameof(ShapeFrameSkip.Hidden), true, FeatureStatus.Skipped, "xdr:cNvPr/@hidden")]
    [InlineData(nameof(ShapeFrameSkip.Hidden), false, FeatureStatus.Skipped, "xdr:cNvPr/@hidden")]
    [InlineData(nameof(ShapeFrameSkip.NoRectangle), true, FeatureStatus.Unsupported, "gives it no rectangle")]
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
    /// FS-09 §5: the diagnose's reading writes exactly what the conversion's writes — every field of
    /// every row — over every disposition the arm decides.
    /// </summary>
    [Fact]
    public void Grade_writes_what_Plan_writes()
    {
        DrawingFrame[] frames =
        [
            Picture(),
            Picture(PictureSource.Embedded, JpegPart) with { Crop = new PictureCrop(5, 0, 0, 0) },
            Picture() with { Crop = new PictureCrop(25_000, 0, 25_000, 0), Transform = new PictureTransform(0, FlipHorizontal: true, FlipVertical: false) },
            Picture() with { Crop = new PictureCrop(50_000, 0, 60_000, 0) },
            Picture() with { Transform = new PictureTransform(1_800_000, FlipHorizontal: true, FlipVertical: false) },
            Picture() with { Constructs = new PictureConstructs(["a14:imgProps"]) },
            Picture() with { PrintsWithSheet = false },
            Picture(PictureSource.Embedded, "xl/media/image9.bmp"),
            Picture(PictureSource.Dangling, part: null),
            Picture(PictureSource.Linked, part: null),
            Picture(PictureSource.None, part: null),
        ];

        foreach (DrawingFrame frame in frames)
        {
            ReportBuilder planned = LayoutReport.Builder();
            _ = PictureFramePainter.Plan(frame, SheetRect, Where, new ImageTable(Media(PngPart, JpegPart)), NoSvg(), planned);

            ReportBuilder graded = LayoutReport.Builder();
            PictureFramePainter.Grade(frame, Where, Media(PngPart, JpegPart), NoSvg(), graded);

            Rows(LayoutReport.Seal(graded)).ShouldBe(Rows(LayoutReport.Seal(planned)), frame.ToString());
        }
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
        PictureFramePainter.Grade(Picture(PictureSource.Embedded, "xl/media/image9.bmp"), Where, Media(), NoSvg(), builder);
        PictureFramePainter.Grade(Picture(PictureSource.Dangling, part: null), new ReportLocation("Sheet1", "D2", Name), Media(), NoSvg(), builder);

        FeatureEntry entry = LayoutReport.Seal(builder).Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["B2", "D2"]);
        entry.Detail.ShouldNotBeNull().ShouldContain("not a payload layer 7 draws");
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

        PictureFramePlan png = PictureFramePainter.Plan(Picture(), SheetRect, Where, images, NoSvg(), builder)
            .ShouldBeOfType<PictureFramePlan>();
        PictureFramePlan jpeg = PictureFramePainter.Plan(Picture(PictureSource.Embedded, JpegPart), SheetRect, Where, images, NoSvg(), builder)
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

        SvgPictureTranslations svgs = NoSvg();

        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(null!, SheetRect, Where, images, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, null!, images, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, Where, null!, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, Where, images, null!, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Plan(frame, SheetRect, Where, images, svgs, null!));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Grade(null!, Where, images.Media, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Grade(frame, null!, images.Media, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Grade(frame, Where, null!, svgs, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Grade(frame, Where, images.Media, null!, builder));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Grade(frame, Where, images.Media, svgs, null!));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(null!, Where, builder, ShapeFrameSkip.Hidden));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(frame, null!, builder, ShapeFrameSkip.Hidden));
        Should.Throw<ArgumentNullException>(() => PictureFramePainter.Skip(frame, Where, null!, ShapeFrameSkip.Hidden));
    }

    /// <summary>
    /// A media table over the parts given, keyed as <see cref="WorkbookModel.Media"/> keys it. The
    /// payloads are PNG and JPEG signatures and nothing more: the arm never decodes a payload —
    /// FS-01 §2.1's images module did, at MODEL — so what a test needs is that a part is admitted.
    /// </summary>
    internal static IReadOnlyDictionary<string, MediaImage> Media(params string[] parts)
    {
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in parts)
        {
            bool png = part.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            byte[] payload = png ? PngSignature : JpegMarkers;
            media.Add(part, new MediaImage(part, png ? "png" : "jpeg", payload, Width: 2, Height: 2, HasAlpha: png));
        }

        return media;
    }

    /// <summary>
    /// A media table over one PNG part whose header declares the bounds given — the one fact about a
    /// payload §14.1's crop rule reads (<see cref="PictureFramePainter.LeavesAPixel"/>).
    /// </summary>
    private static Dictionary<string, MediaImage> MediaSized(string part, int width, int height) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            [part] = new MediaImage(part, "png", PngSignature, width, height, HasAlpha: false),
        };

    /// <summary>A rectangle stated in EMU, as a drawing part states one, in points (FS-00 §6).</summary>
    private static IrRect Points(long x, long y, long width, long height) => new(
        x / AnchorGeometry.EmuPerPoint,
        y / AnchorGeometry.EmuPerPoint,
        width / AnchorGeometry.EmuPerPoint,
        height / AnchorGeometry.EmuPerPoint);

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

    /// <summary>One frame graded the diagnose's way, over a table admitting both parts.</summary>
    private static CompatibilityReport Graded(DrawingFrame frame)
    {
        ReportBuilder builder = LayoutReport.Builder();
        PictureFramePainter.Grade(frame, Where, Media(PngPart, JpegPart), NoSvg(), builder);
        return LayoutReport.Seal(builder);
    }

    /// <summary>
    /// A sheet's SVG translations with no governor: every picture here is a raster one, which never
    /// asks for a translation, and a raster picture that did would fail loudly rather than pass.
    /// </summary>
    private static SvgPictureTranslations NoSvg() => new(theme: null, governor: null, SvgLimits.Defaults);

    /// <summary>A report's rows as text, every field a reader sees.</summary>
    private static IReadOnlyList<string> Rows(CompatibilityReport report) =>
    [
        .. report.Features.Select(static entry =>
            $"{entry.Id} {entry.Status} x{entry.Count} [{string.Join("; ", entry.Locations)}] :: {entry.Detail}"),
        .. report.Warnings.Select(static warning => $"{warning.Code} {warning.Severity} [{warning.Location}] :: {warning.Message}"),
    ];

    /// <summary>The hostile culture: comma fractions, dot groups, and foreign signs.</summary>
    /// <returns>The culture.</returns>
    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
