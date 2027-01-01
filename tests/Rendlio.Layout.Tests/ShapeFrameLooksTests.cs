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

    private static (byte R, byte G, byte B, byte A) Pixel(ShapePaintOp op, double x, double y)
    {
        ShapePictureOp picture = op.ShouldBeOfType<ShapePictureOp>();
        DecodedImage image = PngDecoder.Decode(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray(), 1_000_000);
        int column = (int)((x - picture.Box.X) * image.Width / picture.Box.W);
        int row = (int)((y - picture.Box.Y) * image.Height / picture.Box.H);
        int at = (row * image.Width) + column;
        return (image.Rgb[at * 3], image.Rgb[(at * 3) + 1], image.Rgb[(at * 3) + 2], image.Alpha is { } alpha ? alpha[at] : (byte)255);
    }

    private static ShapePaintOp[] Painted(ShapeEffects effects, bool lined = true)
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
                new ShapeGeometry.Preset("rect", []),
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
                    frame,
                    Frame,
                    new ReportLocation("Sheet1", "A1", "Box"),
                    report,
                    text.Layout,
                    TestPictures.None with { Governor = governor })
                .ShouldNotBeNull().Ops,
        ];
    }
}
