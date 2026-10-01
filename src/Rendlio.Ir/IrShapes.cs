namespace Rendlio.Ir;

/// <summary>
/// An axis-aligned rectangle in points: top-left origin, +x right, +y down (FS-00 §6).
/// </summary>
/// <param name="X">Left edge, pt.</param>
/// <param name="Y">Top edge, pt.</param>
/// <param name="W">Width, pt (never negative).</param>
/// <param name="H">Height, pt (never negative).</param>
public readonly record struct IrRect(double X, double Y, double W, double H);

/// <summary>
/// One positioned glyph inside an <see cref="IrTextOp"/>. The pen starts at the run origin;
/// this glyph draws at <c>pen + (DxPt, DyPt)</c> and the pen then advances by
/// <see cref="AdvPt"/> along +x (FS-08 §3.1).
/// </summary>
/// <param name="Gid">Glyph id in the font identified by <see cref="IrTextOp.FontId"/>.</param>
/// <param name="AdvPt">Advance applied to the pen after this glyph, pt.</param>
/// <param name="DxPt">Horizontal offset of this glyph from the pen, pt.</param>
/// <param name="DyPt">Vertical offset of this glyph from the pen, pt (+y down).</param>
public sealed record IrGlyph(ushort Gid, double AdvPt, double DxPt, double DyPt);

/// <summary>
/// One segment of an IR path. The path language is an SVG subset: only
/// <c>M</c> (move, 2 args), <c>L</c> (line, 2 args), <c>C</c> (cubic, 6 args) and
/// <c>Z</c> (close, 0 args). Producers pre-flatten arcs to cubics (FS-08 §3.1).
/// </summary>
/// <param name="Cmd">The command letter: <c>'M'</c>, <c>'L'</c>, <c>'C'</c> or <c>'Z'</c>.</param>
/// <param name="Args">Coordinates in pt; the count is fixed by <paramref name="Cmd"/>.</param>
public sealed record IrPathSeg(char Cmd, double[] Args);
