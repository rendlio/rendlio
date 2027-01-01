using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The pieces of FS-01 §2.1.1's layer-7 arm (RE-1254) below the decision
/// <see cref="DrawingLayerSvgPictureTests"/> drives end to end: how a translation is placed on a page,
/// what the per-sheet cache keys on, the W4105 rule each construct names, and the one door into
/// <c>images[]</c> an SVG payload may not pass.
/// </summary>
public sealed class SvgPictureArmTests
{
    private const string Part = "xl/media/image2.svg";

    /// <summary>
    /// Positions move and scale, lengths only scale: a path's coordinates and a clip's corners go
    /// through the page transform, a stroke's width and dash entries are multiplied by its scale
    /// alone, and the colour, rule, cap and join are untouched.
    /// </summary>
    [Fact]
    public void A_translated_op_is_placed_with_positions_moved_and_lengths_scaled()
    {
        const double Scale = 0.5;
        var transform = new Layout.ShapeTransform(Scale, 0.0, 0.0, Scale, 100.0, 200.0);

        IrFillPathOp fill = SvgPicturePlan.Place(
                new IrFillPathOp([new IrPathSeg('M', [10, 20]), new IrPathSeg('C', [1, 2, 3, 4, 5, 6]), new IrPathSeg('Z', [])], 0x11223344u, IrFillRule.Evenodd),
                transform,
                Scale)
            .ShouldBeOfType<IrFillPathOp>();
        fill.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'C', 'Z']);
        fill.Path[0].Args.ShouldBe([105.0, 210.0]);
        fill.Path[1].Args.ShouldBe([100.5, 201.0, 101.5, 202.0, 102.5, 203.0]);
        fill.Path[2].Args.ShouldBeEmpty();
        (fill.Rgba, fill.FillRule).ShouldBe((0x11223344u, IrFillRule.Evenodd));

        IrStrokePathOp stroke = SvgPicturePlan.Place(
                new IrStrokePathOp([new IrPathSeg('M', [0, 0]), new IrPathSeg('L', [8, 8])], 0xFF0000FFu, 4.0, [6.0, 2.0], IrLineCap.Round, IrLineJoin.Bevel),
                transform,
                Scale)
            .ShouldBeOfType<IrStrokePathOp>();
        stroke.Path[1].Args.ShouldBe([104.0, 204.0]);
        stroke.WidthPt.ShouldBe(2.0);
        stroke.Dash.ShouldNotBeNull().ShouldBe([3.0, 1.0]);
        (stroke.Cap, stroke.Join, stroke.Rgba).ShouldBe((IrLineCap.Round, IrLineJoin.Bevel, 0xFF0000FFu));

        SvgPicturePlan.Place(new IrStrokePathOp([new IrPathSeg('M', [0, 0])], 0u, 1.0), transform, Scale)
            .ShouldBeOfType<IrStrokePathOp>().Dash.ShouldBeNull("a solid stroke stays solid");

        SvgPicturePlan.Place(new IrClipRectOp(new IrRect(10, 20, 30, 40)), transform, Scale)
            .ShouldBe(new IrClipRectOp(new IrRect(105, 210, 15, 20)));

        var save = new IrSaveOp();
        SvgPicturePlan.Place(save, transform, Scale).ShouldBeSameAs(save);

        // The translator writes five op kinds and nothing else; a sixth here is a translator change
        // this mapping has not been taught, and is refused rather than passed through unplaced.
        Should.Throw<InvalidOperationException>(() =>
            SvgPicturePlan.Place(new IrFillRectOp(new IrRect(0, 0, 1, 1), 0u), transform, Scale));
    }

    /// <summary>
    /// FS-03 §14.5: a clip stays upright, so a picture turned aslant keeps none. It loses nothing by that where all of
    /// it lies inside its clips; where something stands out it cannot be drawn as paths.
    /// </summary>
    [Fact]
    public void A_clip_that_cuts_nothing_is_left_out_and_one_that_cuts_is_not()
    {
        var view = new IrClipRectOp(new IrRect(0.0, 0.0, 40.0, 40.0));
        IrOp inside = Square(2.0, 30.0);
        IrOp corner = Square(20.0, 50.0);

        SvgPictureArm.Unclipped([new IrSaveOp(), view, inside, new IrRestoreOp()]).ShouldBe([inside]);
        SvgPictureArm.Unclipped([view, corner]).ShouldBeNull();

        // The narrower clip counts between its save and its restore, and nowhere else.
        var narrow = new IrClipRectOp(new IrRect(0.0, 0.0, 10.0, 10.0));
        SvgPictureArm.Unclipped([view, new IrSaveOp(), narrow, inside, new IrRestoreOp()]).ShouldBeNull();
        SvgPictureArm.Unclipped([view, new IrSaveOp(), narrow, new IrRestoreOp(), inside]).ShouldBe([inside]);

        static IrFillPathOp Square(double from, double to) => new(
            [new IrPathSeg('M', [from, from]), new IrPathSeg('L', [to, from]), new IrPathSeg('L', [to, to]), new IrPathSeg('Z', [])],
            0xFFu,
            IrFillRule.Nonzero);
    }

    /// <summary>
    /// A plan places its translation at its own frame: the translation's origin is the frame's corner,
    /// on the page, under the page's scale.
    /// </summary>
    [Fact]
    public void A_plan_moves_its_translation_to_its_frame()
    {
        var translation = new SvgTranslation([new IrClipRectOp(new IrRect(0, 0, 40, 40))], [], SvgOutcome.Rendered);
        var plan = new SvgPicturePlan(
            translation,
            PictureBox.Of(new IrRect(56.25, 20.0, 40, 40), turn: null, Layout.ShapeTransform.Identity));

        plan.Paint(new FrameTransform(50.4, 54.0, 2.0), new IrRect(0, 0, 1000, 1000))
            .ShouldHaveSingleItem()
            .ShouldBe(new IrClipRectOp(new IrRect(50.4 + 112.5, 54.0 + 40.0, 80, 80)));
    }

    /// <summary>
    /// A mirrored or quarter-turned SVG picture stays paths: the translation is made for the unturned
    /// box and every coordinate is taken through the turn, lengths unchanged.
    /// </summary>
    /// <param name="rotation">The picture's <c>@rot</c>.</param>
    /// <param name="flipH">Its <c>@flipH</c>.</param>
    /// <param name="x">Where the box's own (10, 0) lands, x.</param>
    /// <param name="y">And y.</param>
    [Theory]
    [InlineData(0, false, 110.0, 200.0)]
    [InlineData(0, true, 170.0, 200.0)]
    [InlineData(10_800_000, false, 170.0, 240.0)]
    [InlineData(5_400_000, false, 160.0, 190.0)]
    [InlineData(16_200_000, false, 120.0, 250.0)]
    public void A_plan_turns_its_paths_with_its_picture(int rotation, bool flipH, double x, double y)
    {
        var translation = new SvgTranslation(
            [new IrClipRectOp(new IrRect(0, 0, 80, 40)), new IrFillPathOp([new IrPathSeg('M', [10, 0])], 0u, IrFillRule.Nonzero)],
            [],
            SvgOutcome.Rendered);

        // An 80 × 40 box at (100, 200); turned by 90° it covers 40 × 80 about the same centre.
        var plan = new SvgPicturePlan(
            translation,
            PictureBox.Of(new IrRect(100, 200, 80, 40), new PictureTransform(rotation, flipH, false), Layout.ShapeTransform.Identity));

        IReadOnlyList<IrOp> ops = plan.Paint(new FrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));

        IrRect clip = ops[0].ShouldBeOfType<IrClipRectOp>().Rect;
        IrRect covered = rotation % 10_800_000 == 0 ? new IrRect(100, 200, 80, 40) : new IrRect(120, 180, 40, 80);
        (clip.X, clip.Y).ShouldBe((covered.X, covered.Y));
        (clip.W, clip.H).ShouldBe((covered.W, covered.H));

        double[] point = ops[1].ShouldBeOfType<IrFillPathOp>().Path[0].Args;
        point[0].ShouldBe(x, 1e-9);
        point[1].ShouldBe(y, 1e-9);
    }

    /// <summary>
    /// The cache keys on the part and the frame's size and on nothing else: the same answer for the
    /// same pair, a new translation for a new size or a new part, and the count says how many ran.
    /// </summary>
    [Fact]
    public void A_translation_is_made_once_per_part_and_frame_size()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var translations = new SvgPictureTranslations(theme: null, governor, SvgLimits.Defaults);
        MediaImage square = Svg(Part, DrawingLayerSvgPictureTests.SquareSvg);

        SvgTranslation first = translations.Translate(square, 40.0, 40.0);
        translations.Translate(square, 40.0, 40.0).ShouldBeSameAs(first);
        translations.Count.ShouldBe(1);

        translations.Translate(square, 80.0, 40.0).ShouldNotBeSameAs(first);
        translations.Count.ShouldBe(2);

        translations.Translate(Svg("xl/media/image3.svg", DrawingLayerSvgPictureTests.SquareSvg), 40.0, 40.0)
            .ShouldNotBeSameAs(first);
        translations.Count.ShouldBe(3);

        first.Outcome.ShouldBe(SvgOutcome.Rendered);
        Should.Throw<ArgumentNullException>(() => translations.Translate(null!, 1.0, 1.0));
    }

    /// <summary>
    /// With no governor there is nothing to read the part under (FS-12 §4), and a payload that only
    /// a governed run can have admitted is a host's composition error — refused, naming the part.
    /// </summary>
    [Fact]
    public void A_translation_without_a_governor_is_refused()
    {
        var translations = new SvgPictureTranslations(theme: null, governor: null, SvgLimits.Defaults);

        Should.Throw<InvalidOperationException>(() => translations.Translate(Svg(Part, DrawingLayerSvgPictureTests.SquareSvg), 1.0, 1.0))
            .Message.ShouldContain(Part);
        translations.Count.ShouldBe(0);
    }

    /// <summary>Each construct the middle table names reads its own rule in W4105.</summary>
    /// <param name="construct">The construct, as the translator names it.</param>
    /// <param name="phrase">A phrase only its rule carries.</param>
    [Theory]
    [InlineData("opacity", "folded into each child's own alpha")]
    [InlineData("stroke-dashoffset", "drawn from phase 0")]
    [InlineData("stroke-miterlimit", "miter limit of 10 is drawn")]
    [InlineData("stroke-width", "geometric mean of the two axis scales")]
    [InlineData("MsftOfcThm_Accent1_satMod_150_Fill", "the colour the file declares is painted")]
    [InlineData("something-new", "drawn approximately")]
    public void An_in_place_construct_names_its_rule(string construct, string phrase) =>
        SvgPictureArm.InPlaceRule(construct).ShouldContain(phrase);

    /// <summary>Each construct the not-carried path names reads why it was not carried.</summary>
    /// <param name="construct">The construct, as the translator names it.</param>
    /// <param name="phrase">A phrase only its reason carries.</param>
    [Theory]
    [InlineData("xml", "not well-formed XML")]
    [InlineData("preserveAspectRatio", "none the SVG specification spells")]
    [InlineData("svg", "root is not an SVG element")]
    [InlineData("fill", "url() reference")]
    [InlineData("stroke", "url() reference")]
    [InlineData("clip-path", "single axis-aligned rectangle")]
    [InlineData("limit:path-segments", "translator's limits")]
    [InlineData("value:non-finite", "out of range")]
    [InlineData("text", "it is not read")]
    public void A_not_carried_construct_names_why(string construct, string phrase) =>
        SvgPictureArm.NotCarriedReason(construct).ShouldContain(phrase);

    /// <summary>
    /// <c>images[]</c> carries a JPEG or a PNG and nothing else: an SVG payload — which the media
    /// table holds since RE-1254 — is refused at the door rather than reaching the IR as an
    /// <c>IrImage</c> the validator would reject far from the op that named it.
    /// </summary>
    [Fact]
    public void The_image_table_refuses_an_svg_payload()
    {
        MediaImage svg = Svg(Part, DrawingLayerSvgPictureTests.SquareSvg);
        var table = new ImageTable(new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase) { [Part] = svg });

        ImageTable.IsRaster(svg).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => table.Use(svg)).Message.ShouldContain(Part);
        table.Images.ShouldBeEmpty();

        foreach (MediaImage raster in PictureFramePainterTests.Media("xl/media/image1.png", "xl/media/image2.jpeg").Values)
        {
            ImageTable.IsRaster(raster).ShouldBeTrue(raster.Codec);
        }

        Should.Throw<ArgumentNullException>(() => ImageTable.IsRaster(null!));
    }

    private static MediaImage Svg(string part, string text) =>
        new(part, MediaParts.SvgCodec, Encoding.UTF8.GetBytes(text), Width: 0, Height: 0, HasAlpha: false);
}
