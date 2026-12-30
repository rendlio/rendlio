namespace Rendlio.Ir;

/// <summary>
/// Where <see cref="SfntGlyphOutlines.Walk"/> puts one glyph's contours: moves, lines, the quadratics of
/// a <c>glyf</c> record and the cubics of a charstring, in FS-00 §6's coordinates, points with y down.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a sink and not a returned path.</b> Two back-ends draw the same record and neither wants
/// the other's shape. FS-07 §11 hands each glyph to Skia as an <c>SKPath</c> whose quadratics stay
/// quadratics, because Skia's scan converter chooses its anti-aliaser by the path's point count and
/// a re-spelled curve moves pixels; FS-07 §7 row 5 hands gid 0 to the PDF content stream as
/// FS-08 §3.1's <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>, which has no quadratic. A sink lets the walk —
/// the on- and off-curve rule, the implied midpoints, the start-point choice and the closing-edge
/// spelling, which is where the subtlety lives — exist once, and lets each back-end own only the
/// last step.
/// </para>
/// <para>
/// <b>Coordinates are <see cref="double"/>, and the narrowing is the sink's.</b> The scale to points
/// is <c>units × sizePt / unitsPerEm</c> in binary64 over integers read out of the font, so the
/// numbers handed here are the same numbers on every host (FS-07 §11). A sink that needs single
/// precision narrows once, on the value it is given, which is where FS-07 §11's measurement put it.
/// </para>
/// <para>
/// <b>The sequence is a well-formed path.</b> Every contour is a <see cref="MoveTo"/>, zero or more
/// <see cref="LineTo"/>/<see cref="QuadTo"/>/<see cref="CubicTo"/>, then exactly one
/// <see cref="Close"/>; a contour that
/// would draw nothing is not started at all. There is deliberately no line back to a contour's
/// start before its close — <see cref="Close"/> draws that edge — because the alternative spelling
/// changes pixels (FS-07 §11, measured).
/// </para>
/// </remarks>
public interface IGlyphOutlineSink
{
    /// <summary>Starts a contour.</summary>
    /// <param name="x">The start point's x, pt.</param>
    /// <param name="y">The start point's y, pt, y down.</param>
    public void MoveTo(double x, double y);

    /// <summary>Draws a straight edge to a point.</summary>
    /// <param name="x">The end point's x, pt.</param>
    /// <param name="y">The end point's y, pt, y down.</param>
    public void LineTo(double x, double y);

    /// <summary>Draws a quadratic Bézier — TrueType's own curve — to a point.</summary>
    /// <param name="controlX">The off-curve control point's x, pt.</param>
    /// <param name="controlY">The off-curve control point's y, pt, y down.</param>
    /// <param name="x">The end point's x, pt.</param>
    /// <param name="y">The end point's y, pt, y down.</param>
    public void QuadTo(double controlX, double controlY, double x, double y);

    /// <summary>Draws a cubic Bézier — a charstring's own curve — to a point.</summary>
    /// <param name="control1X">The first control point's x, pt.</param>
    /// <param name="control1Y">The first control point's y, pt, y down.</param>
    /// <param name="control2X">The second control point's x, pt.</param>
    /// <param name="control2Y">The second control point's y, pt, y down.</param>
    /// <param name="x">The end point's x, pt.</param>
    /// <param name="y">The end point's y, pt, y down.</param>
    public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y);

    /// <summary>Closes the current contour, drawing the edge back to its start point.</summary>
    public void Close();
}
