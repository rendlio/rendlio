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

    private static ShapePaintOp[] Painted(ShapeEffects effects)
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
                ModelShapeLine.Empty with { Width = 25_400, Fill = blue },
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
