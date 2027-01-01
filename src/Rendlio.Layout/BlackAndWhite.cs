using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What a colour becomes on a sheet that prints in black and white (FS-03 §5.5).</summary>
/// <remarks>
/// Excel does not turn such a page into greys as a printer would. What is written and every line is black, also what
/// was white before, a fill of a shape is white, and only pictures, charts and what stands behind a picture or a form
/// control are grey (<see cref="Rgba.ToGrey"/>). A colour that is seen through stays so.
/// </remarks>
internal static class BlackAndWhite
{
    /// <summary>Black, as opaque as the colour.</summary>
    /// <param name="rgba">The colour, <c>0xRRGGBBAA</c>.</param>
    /// <returns>The black.</returns>
    internal static uint Black(uint rgba) => rgba & 0x0000_00FFu;

    /// <summary>One op of a picture made of paths in grey.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The op in the grey of its colour, or the op itself when it has none.</returns>
    internal static IrOp Grey(IrOp op) => op switch
    {
        IrFillPathOp path => path with { Rgba = new Rgba(path.Rgba).ToGrey().Value },
        IrStrokePathOp stroke => stroke with { Rgba = new Rgba(stroke.Rgba).ToGrey().Value },
        _ => op,
    };

    /// <summary>One op of a text in black: its glyphs, a turned one's outlines, or the rule under or through it.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The op in black, or the op itself when it draws nothing.</returns>
    internal static IrOp Ink(IrOp op) => op switch
    {
        IrTextOp text => text with { Rgba = Black(text.Rgba) },
        IrFillRectOp rect => rect with { Rgba = Black(rect.Rgba) },
        IrFillPathOp path => path with { Rgba = Black(path.Rgba) },
        IrStrokePathOp stroke => stroke with { Rgba = Black(stroke.Rgba) },
        IrLineOp line => line with { Rgba = Black(line.Rgba) },
        _ => op,
    };
}
