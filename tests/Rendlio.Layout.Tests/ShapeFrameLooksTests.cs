using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>In which order a shape and its effects are painted (FS-19 §6).</summary>
public sealed class ShapeFrameLooksTests
{
    private static readonly IrRect Frame = new(10.0, 20.0, 100.0, 50.0);

    /// <summary>
    /// The shadow and the glow lie under the shape. A shadow inside it lies over its fill and under its line, which is
    /// as strong as without one.
    /// </summary>
    [Fact]
    public void An_inner_shadow_lies_between_the_fill_and_the_line()
    {
        var black = ShapeColor.Of(Rgba.Black);
        ShapePaintOp[] ops = Painted(ShapeEffects.None with
        {
            Shadow = new ShapeShadow(black, 50_800, 50_800, 2_700_000),
            Glow = new ShapeGlow(black, 63_500),
            InnerShadow = new ShapeShadow(black, 63_500, 50_800, 2_700_000),
        });

        ops.Select(static op => op.GetType()).ShouldBe(
            [typeof(ShapePictureOp), typeof(ShapePictureOp), typeof(ShapeFillOp), typeof(ShapePictureOp), typeof(ShapeStrokeOp)]);

        // Inside the shape, where the shadow and the glow reach out of it.
        IrRect inside = ((ShapePictureOp)ops[3]).Box;
        (inside.X, inside.Y, inside.W, inside.H).ShouldBe((10.0, 20.0, 100.0, 50.0));
        ((ShapePictureOp)ops[0]).Box.W.ShouldBeGreaterThan(108.0);
        ((ShapePictureOp)ops[1]).Box.W.ShouldBeGreaterThan(108.0);
    }

    /// <summary>
    /// A soft edge comes before the other effects: the glow is one about what it leaves of the shape, whose corners it takes
    /// away, and the shadow inside the shape fades with the fill it lies on.
    /// </summary>
    [Fact]
    public void A_soft_edge_comes_before_a_glow_and_a_shadow_inside()
    {
        var red = ShapeColor.Of(new Rgba(0xFF00_00FFu));
        ShapeEffects glow = ShapeEffects.None with { Glow = new ShapeGlow(red, 63_500) };
        ShapeEffects inner = ShapeEffects.None with { InnerShadow = new ShapeShadow(red, 63_500, 101_600, 2_700_000) };

        // One point within the upper left corner, and in the middle of the left edge.
        Pixel(Painted(glow, lined: false)[0], 11.0, 21.0).A.ShouldBeGreaterThan((byte)250);
        ShapePaintOp[] glowing = Painted(glow with { SoftEdge = 127_000 }, lined: false);
        glowing.Length.ShouldBe(2);
        Pixel(glowing[0], 11.0, 21.0).A.ShouldBeLessThan((byte)100);
        Pixel(glowing[0], 11.0, 45.0).A.ShouldBeGreaterThan((byte)250);

        Painted(inner, lined: false).Length.ShouldBe(2);
        ShapePaintOp soft = Painted(inner with { SoftEdge = 25_400 }, lined: false).ShouldHaveSingleItem();
        (byte R, byte G, byte B, byte A)[] across = [Pixel(soft, 13.0, 45.0), Pixel(soft, 60.0, 45.0), Pixel(soft, 107.0, 45.0)];
        across[1].ShouldBe(((byte)0x44, (byte)0x72, (byte)0xC4, (byte)0xFF));
        across.Max(static pixel => pixel.R).ShouldBeGreaterThan((byte)0x90);
    }

    /// <summary>
    /// A shape is mirrored about the lower edge of its own ink, with a shadow that reaches below it as without one, and
    /// whether the reflection turns with the shape or not.
    /// </summary>
    /// <param name="turns">The reflection's <c>@rotWithShape</c>.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_reflection_begins_at_the_shape_and_not_at_its_shadow(bool turns)
    {
        ShapePaintOp[] ops = Painted(
            ShapeEffects.None with
            {
                Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 0, 101_600, 5_400_000),
                Reflection = new ShapeReflection(
                    0, 100_000, 0, 100_000, 100_000, 0, 0, -100_000, RectangleAlignment.Bottom, turns),
            },
            lined: false);

        // The shape ends at 70 and its shadow at 78: two points below the shape is its mirror, and not yet the shadow's.
        ops.Length.ShouldBe(3);
        Pixel(ops[0], 60.0, 72.0).ShouldBe(((byte)0x44, (byte)0x72, (byte)0xC4, (byte)0xFF));
        Pixel(ops[0], 60.0, 118.0).ShouldBe(((byte)0x44, (byte)0x72, (byte)0xC4, (byte)0xFF));
    }

    /// <summary>A reflection is blurred as a shadow is: it reaches beyond the sides of the shape, and fades there.</summary>
    [Fact]
    public void A_reflection_is_as_blurred_as_it_states()
    {
        ShapePaintOp[] ops = Painted(
            ShapeEffects.None with
            {
                Reflection = new ShapeReflection(
                    127_000, 100_000, 0, 100_000, 100_000, 0, 0, -100_000, RectangleAlignment.Bottom, RotatesWithShape: true),
            },
            lined: false);

        Pixel(ops[0], 60.0, 95.0).A.ShouldBe((byte)255);
        Pixel(ops[0], 8.0, 95.0).A.ShouldBeInRange((byte)30, (byte)110);
        Pixel(ops[0], 12.0, 95.0).A.ShouldBeInRange((byte)145, (byte)225);
    }

    /// <summary>A shadow leans downwards by <c>@ky</c> about the middle of the lower side, where it names no point.</summary>
    [Fact]
    public void A_shadow_leans_by_the_angles_it_states()
    {
        ShapePaintOp[] ops = Painted(
            ShapeEffects.None with { Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 0, 0, 0, SkewY: 600_000) },
            lined: false);

        // Fifty points to the right of that middle the tangent of 10° makes 8.8 points, and as many up on the left.
        ops.Length.ShouldBe(2);
        Pixel(ops[0], 107.0, 76.0).A.ShouldBe((byte)255);
        Pixel(ops[0], 107.0, 26.0).A.ShouldBe((byte)0);
        Pixel(ops[0], 13.0, 14.0).A.ShouldBe((byte)255);
        Pixel(ops[0], 13.0, 64.0).A.ShouldBe((byte)0);
    }

    /// <summary>Beside the white shapes of a sheet in black and white lies white and not black, which a viewer would mix into a seam.</summary>
    /// <param name="blackAndWhite">Whether the sheet asks for it.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_lies_beside_a_white_shape_is_white(bool blackAndWhite)
    {
        byte beside = blackAndWhite ? (byte)255 : (byte)0;

        ShapePaintOp soft = Painted(ShapeEffects.None with { SoftEdge = 127_000 }, lined: false, blackAndWhite, "ellipse").ShouldHaveSingleItem();

        Pixel(soft, 10.1, 20.1).ShouldBe((beside, beside, beside, (byte)0));
    }

    private static (byte R, byte G, byte B, byte A) Pixel(ShapePaintOp op, double x, double y)
    {
        ShapePictureOp picture = op.ShouldBeOfType<ShapePictureOp>();
        DecodedImage image = PngDecoder.Decode(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray(), 1_000_000);
        int column = (int)((x - picture.Box.X) * image.Width / picture.Box.W);
        int row = (int)((y - picture.Box.Y) * image.Height / picture.Box.H);
        int at = (row * image.Width) + column;
        return (image.Rgb[at * 3], image.Rgb[(at * 3) + 1], image.Rgb[(at * 3) + 2], image.Alpha is { } alpha ? alpha[at] : (byte)255);
    }

    private static ShapePaintOp[] Painted(ShapeEffects effects, bool lined = true, bool blackAndWhite = false, string preset = "rect")
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var text = ShapeTextStage.Create(report);
        var blue = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x4472_C4FFu)));
        var frame = new DrawingFrame(
            DrawingFrameKind.Shape,
            GraphicFrameContent.None,
            new DrawingAnchor(DrawingAnchorKind.TwoCell, From: null, To: null, Position: null, Extent: null),
            "Box",
            Hidden: false,
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None,
            new ShapeContent(
                new ShapeGeometry.Preset(preset, []),
                null,
                blue,
                lined ? ModelShapeLine.Empty with { Width = 25_400, Fill = blue } : ModelShapeLine.Empty,
                effects,
                StyleReferences: null,
                Text: null),
            PrintsWithSheet: true);

        return
        [
            .. ShapeFramePainter.Plan(
                    blackAndWhite ? PrintedDrawings.InBlackAndWhite(frame) : frame,
                    Frame,
                    new ReportLocation("Sheet1", "A1", "Box"),
                    report,
                    text.Layout,
                    TestPictures.None with { Governor = governor })
                .ShouldNotBeNull().Ops,
        ];
    }
}
