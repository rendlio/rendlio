using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>Frames for the tests of FS-03 §4.2(e): a picture that states where it stands and how large it is.</summary>
internal static class AnchoredFrames
{
    internal static DrawingFrame At(IrRect rect) => On(new DrawingAnchor(
        DrawingAnchorKind.Absolute,
        From: null,
        To: null,
        new EmuVector(Emu(rect.X), Emu(rect.Y)),
        new EmuVector(Emu(rect.W), Emu(rect.H))));

    internal static DrawingFrame On(DrawingAnchor anchor) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        anchor,
        "Picture 1",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>The cells a picture takes that stands on so many points of a sheet.</summary>
    internal static CellRange? Cells(IrRect rect, SheetAxisMetrics metrics) => AnchorGeometry.Block(At(rect), metrics)?.Cells;

    private static long Emu(double points) => (long)Math.Round(points * 12700.0);
}
