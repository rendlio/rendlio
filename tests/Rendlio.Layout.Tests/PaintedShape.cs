using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>One blue shape of 100 by 50 points at (10, 20), painted, for the tests that look at what its looks leave of it.</summary>
internal static class PaintedShape
{
    /// <summary>Where it stands.</summary>
    internal static IrRect Frame { get; } = new(10.0, 20.0, 100.0, 50.0);

    /// <summary>Its colour.</summary>
    internal static ModelShapeFill Blue { get; } = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x4472_C4FFu)));

    /// <summary>What is painted for it.</summary>
    /// <param name="effects">Its effects.</param>
    /// <param name="lined">Whether it has a line of two points in its own colour.</param>
    /// <param name="change">What else the shape states, or null.</param>
    /// <param name="sources">What the shapes of a workbook have together, or null for a workbook of this one.</param>
    /// <param name="limits">The limits, or null for the usual ones.</param>
    /// <param name="reports">What takes the report, or null.</param>
    /// <param name="blackAndWhite">Whether its sheet prints in black and white.</param>
    /// <returns>The ops, the lowest first.</returns>
    internal static ShapePaintOp[] Painted(
        ShapeEffects effects,
        bool lined = true,
        Func<ShapeContent, ShapeContent>? change = null,
        PictureSources? sources = null,
        ResourceLimits? limits = null,
        ReportBuilder? reports = null,
        bool blackAndWhite = false)
    {
        ReportBuilder report = reports ?? new ReportBuilder(LayoutStageMessages.Messages);
        using var governor = new ResourceGovernor(limits ?? ResourceLimits.Defaults, CancellationToken.None);
        using var text = ShapeTextStage.Create(report);
        var content = new ShapeContent(
            new ShapeGeometry.Preset("rect", []),
            null,
            Blue,
            lined ? ModelShapeLine.Empty with { Width = 25_400, Fill = Blue } : ModelShapeLine.Empty,
            effects,
            StyleReferences: null,
            Text: null);
        var frame = new DrawingFrame(
            DrawingFrameKind.Shape,
            GraphicFrameContent.None,
            new DrawingAnchor(DrawingAnchorKind.TwoCell, From: null, To: null, Position: null, Extent: null),
            "Box",
            Hidden: false,
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None,
            change is null ? content : change(content),
            PrintsWithSheet: true);

        return
        [
            .. ShapeFramePainter.Plan(
                    blackAndWhite ? PrintedDrawings.InBlackAndWhite(frame) : frame,
                    Frame,
                    new ReportLocation("Sheet1", "A1", "Box"),
                    report,
                    text.Layout,
                    (sources ?? TestPictures.None) with { Governor = governor })
                .ShouldNotBeNull().Ops,
        ];
    }

    /// <summary>A pixel of a picture that was painted.</summary>
    /// <param name="op">The picture.</param>
    /// <param name="x">Where, on the sheet.</param>
    /// <param name="y">How far down.</param>
    /// <returns>Its colour; nothing at all beside the picture.</returns>
    internal static (byte R, byte G, byte B, byte A) Pixel(ShapePaintOp op, double x, double y)
    {
        ShapePictureOp picture = op.ShouldBeOfType<ShapePictureOp>();
        DecodedImage image = PngDecoder.Decode(((PictureFramePlan)picture.Picture).Image.Bytes.ToArray(), 1_000_000);
        int column = (int)Math.Floor((x - picture.Box.X) * image.Width / picture.Box.W);
        int row = (int)Math.Floor((y - picture.Box.Y) * image.Height / picture.Box.H);
        if (column < 0 || row < 0 || column >= image.Width || row >= image.Height)
        {
            return default;
        }

        int at = (row * image.Width) + column;
        return (image.Rgb[at * 3], image.Rgb[(at * 3) + 1], image.Rgb[(at * 3) + 2], image.Alpha is { } alpha ? alpha[at] : (byte)255);
    }
}
