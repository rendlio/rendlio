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
        var transform = new FrameTransform(100.0, 200.0, 0.5);

        IrFillPathOp fill = SvgPicturePlan.Place(
                new IrFillPathOp([new IrPathSeg('M', [10, 20]), new IrPathSeg('C', [1, 2, 3, 4, 5, 6]), new IrPathSeg('Z', [])], 0x11223344u, IrFillRule.Evenodd),
                transform)
            .ShouldBeOfType<IrFillPathOp>();
        fill.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'C', 'Z']);
        fill.Path[0].Args.ShouldBe([105.0, 210.0]);
        fill.Path[1].Args.ShouldBe([100.5, 201.0, 101.5, 202.0, 102.5, 203.0]);
        fill.Path[2].Args.ShouldBeEmpty();
        (fill.Rgba, fill.FillRule).ShouldBe((0x11223344u, IrFillRule.Evenodd));

        IrStrokePathOp stroke = SvgPicturePlan.Place(
                new IrStrokePathOp([new IrPathSeg('M', [0, 0]), new IrPathSeg('L', [8, 8])], 0xFF0000FFu, 4.0, [6.0, 2.0], IrLineCap.Round, IrLineJoin.Bevel),
                transform)
            .ShouldBeOfType<IrStrokePathOp>();
        stroke.Path[1].Args.ShouldBe([104.0, 204.0]);
        stroke.WidthPt.ShouldBe(2.0);
        stroke.Dash.ShouldNotBeNull().ShouldBe([3.0, 1.0]);
        (stroke.Cap, stroke.Join, stroke.Rgba).ShouldBe((IrLineCap.Round, IrLineJoin.Bevel, 0xFF0000FFu));

        SvgPicturePlan.Place(new IrStrokePathOp([new IrPathSeg('M', [0, 0])], 0u, 1.0), transform)
            .ShouldBeOfType<IrStrokePathOp>().Dash.ShouldBeNull("a solid stroke stays solid");

        SvgPicturePlan.Place(new IrClipRectOp(new IrRect(10, 20, 30, 40)), transform)
            .ShouldBe(new IrClipRectOp(new IrRect(105, 210, 15, 20)));

        var save = new IrSaveOp();
        SvgPicturePlan.Place(save, transform).ShouldBeSameAs(save);

        // The translator writes five op kinds and nothing else; a sixth here is a translator change
        // this mapping has not been taught, and is refused rather than passed through unplaced.
        Should.Throw<InvalidOperationException>(() =>
            SvgPicturePlan.Place(new IrFillRectOp(new IrRect(0, 0, 1, 1), 0u), transform));
    }

    /// <summary>
    /// A plan places its translation at its own frame: the translation's origin is the frame's corner,
    /// on the page, under the page's scale.
    /// </summary>
    [Fact]
    public void A_plan_moves_its_translation_to_its_frame()
    {
        var translation = new SvgTranslation([new IrClipRectOp(new IrRect(0, 0, 40, 40))], [], SvgOutcome.Rendered);
        var plan = new SvgPicturePlan(translation, new IrRect(56.25, 20.0, 40, 40));

        plan.Paint(new FrameTransform(50.4, 54.0, 2.0), new IrRect(0, 0, 1000, 1000))
            .ShouldHaveSingleItem()
            .ShouldBe(new IrClipRectOp(new IrRect(50.4 + 112.5, 54.0 + 40.0, 80, 80)));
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
    [InlineData("preserveAspectRatio", "viewport rule")]
    [InlineData("overflow", "inside the frame's clip")]
    [InlineData("MsftOfcThm_Accent1_satMod_150_Fill", "OPEN-40")]
    [InlineData("something-new", "FS-01 §2.1.1's table")]
    public void An_in_place_construct_names_its_rule(string construct, string phrase) =>
        SvgPictureArm.InPlaceRule(construct).ShouldContain(phrase);

    /// <summary>Each construct the not-carried path names reads why it was not carried.</summary>
    /// <param name="construct">The construct, as the translator names it.</param>
    /// <param name="phrase">A phrase only its reason carries.</param>
    [Theory]
    [InlineData("xml", "not well-formed XML")]
    [InlineData("svg", "root is not an SVG element")]
    [InlineData("fill", "url() reference")]
    [InlineData("stroke", "url() reference")]
    [InlineData("clip-path", "single axis-aligned rectangle")]
    [InlineData("limit:path-segments", "translator's limits")]
    [InlineData("value:non-finite", "out of range")]
    [InlineData("text", "does not carry it")]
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
