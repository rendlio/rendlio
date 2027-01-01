using Rendlio.Ir;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.3's slice construction — a wedge from the centre, an arc split into segments of at most
/// 90°, each one cubic Bézier with control-point factor <c>k = 4/3 × tan(θseg/4)</c> — and §3.7's, whose
/// slice is a piece of a ring.
/// </summary>
/// <remarks>
/// <para>
/// <b>Angles are degrees, clockwise from 12 o'clock</b> — FS-00 §6's convention and the one
/// <c>c:firstSliceAng</c> is written in. In a y-down coordinate system that puts angle <c>α</c> at
/// <c>(cx + r·sin α, cy − r·cos α)</c>, and the unit tangent in the direction the arc travels at
/// <c>(cos α, sin α)</c> — the derivative of the position with respect to <c>α</c>, divided by
/// <c>r</c>. §3.3's "tangent(α)" is that vector.
/// </para>
/// <para>
/// <b>Every coordinate comes from <see cref="ChartMath"/></b>, never from the C runtime, so a slice
/// lands on the same double on every platform and the canonical IR's 1e-4 pt quantum rounds it the
/// same way on both legs.
/// </para>
/// <para>
/// <b>How an arc is split is a reading.</b> §3.3 says "split into ≤ 90° segments" and not where the
/// cuts go. Implemented as <c>m = ⌈θ / 90°⌉</c> equal segments — so a sweep of exactly 90° is one
/// segment and never a 90° one plus an empty remainder, and a full circle is four quarter-turns that
/// start and end on the same point. FS-05 <c>OPEN-38</c>(m) carries it.
/// </para>
/// </remarks>
internal static class PieGeometry
{
    /// <summary>§3.3's numerator of the control-point factor, <c>4/3</c>.</summary>
    private const double ControlFactorScale = 4.0 / 3.0;

    /// <summary>The point at <paramref name="degrees"/> on a circle, clockwise from 12 o'clock.</summary>
    /// <param name="centreX">The circle's centre, x, in points.</param>
    /// <param name="centreY">The circle's centre, y, in points (y grows downward).</param>
    /// <param name="radius">The radius, in points.</param>
    /// <param name="degrees">The angle, in degrees.</param>
    /// <returns>The point.</returns>
    internal static (double X, double Y) Point(double centreX, double centreY, double radius, double degrees) =>
        (centreX + (radius * ChartMath.Sin(degrees)), centreY - (radius * ChartMath.Cos(degrees)));

    /// <summary>§3.3's control-point factor for one segment: <c>k = 4/3 × tan(θseg/4)</c>.</summary>
    /// <param name="sweepDegrees">The segment's sweep, in degrees — at most 90.</param>
    /// <returns>The factor; 0.5523 for a quarter turn, the constant FS-05 §8's circle marker uses.</returns>
    internal static double ControlFactor(double sweepDegrees) =>
        ControlFactorScale * ChartMath.Tan(sweepDegrees / 4.0);

    /// <summary>How many segments of at most 90° an arc of <paramref name="sweepDegrees"/> is split into.</summary>
    /// <param name="sweepDegrees">The arc's sweep, in degrees; positive and finite.</param>
    /// <returns><c>⌈θ / 90°⌉</c>, and never less than one.</returns>
    internal static int SegmentCount(double sweepDegrees) =>
        Math.Max(1, (int)Math.Ceiling(sweepDegrees / ChartDefaults.PieMaxSegmentDegrees));

    /// <summary>
    /// One slice: <c>MoveTo(centre) → LineTo(arc start) → the arc → close</c>, as §3.3 writes it.
    /// </summary>
    /// <param name="centreX">The pie's centre, x, in points.</param>
    /// <param name="centreY">The pie's centre, y, in points.</param>
    /// <param name="radius">The radius, in points; positive.</param>
    /// <param name="fromDegrees">Where the slice starts, clockwise from 12 o'clock.</param>
    /// <param name="toDegrees">
    /// Where it ends. Greater than <paramref name="fromDegrees"/>, and by no more than a full turn.
    /// The caller passes the running boundary it will start the next slice from, so two adjacent
    /// slices share their edge to the last bit rather than to a rounding.
    /// </param>
    /// <param name="fromCentre">
    /// <see langword="true"/> for §3.3's wedge. <see langword="false"/> drops the centre and the
    /// radius to the arc start and closes the arc on itself — the outline of a slice that is the
    /// whole pie, whose radius is a construction line of the fill and not an edge it has.
    /// </param>
    /// <returns>The path, or an empty one when the sweep is not a positive number.</returns>
    /// <remarks>
    /// A full circle closes on itself exactly when <paramref name="toDegrees"/> is
    /// <paramref name="fromDegrees"/> + 360 and both are whole numbers: <see cref="ChartMath"/>
    /// reduces modulo a full turn exactly, so the last segment's end is computed from the same reduced
    /// angle as the first segment's start. The radius drawn from the centre to the start of that arc
    /// lies inside the fill and draws nothing a filled path can show.
    /// </remarks>
    internal static IReadOnlyList<IrPathSeg> Slice(
        double centreX,
        double centreY,
        double radius,
        double fromDegrees,
        double toDegrees,
        bool fromCentre = true)
    {
        double sweep = toDegrees - fromDegrees;
        if (!double.IsFinite(sweep) || sweep <= 0.0)
        {
            return [];
        }

        var path = new List<IrPathSeg>(SegmentCount(sweep) + 3);
        (double startX, double startY) = Point(centreX, centreY, radius, fromDegrees);
        if (fromCentre)
        {
            path.Add(new IrPathSeg('M', [centreX, centreY]));
            path.Add(new IrPathSeg('L', [startX, startY]));
        }
        else
        {
            path.Add(new IrPathSeg('M', [startX, startY]));
        }

        AddArc(path, centreX, centreY, radius, fromDegrees, toDegrees);
        path.Add(new IrPathSeg('Z', []));
        return path;
    }

    /// <summary>
    /// §3.7's slice: the outer arc clockwise, the edge inwards, the inner arc back, and the edge outwards that closes it.
    /// </summary>
    /// <param name="centreX">The ring's centre, x, in points.</param>
    /// <param name="centreY">The ring's centre, y, in points.</param>
    /// <param name="inner">The inner radius, in points; zero or less makes it <see cref="Slice"/>'s wedge.</param>
    /// <param name="outer">The outer radius, in points; positive.</param>
    /// <param name="fromDegrees">Where the slice starts, clockwise from 12 o'clock.</param>
    /// <param name="toDegrees">Where it ends, as <see cref="Slice"/> has it.</param>
    /// <param name="whole">Whether it is the whole ring, which is two circles — the inner one the other way round — and has no edge between them.</param>
    /// <returns>The path, or an empty one when the sweep is not a positive number.</returns>
    internal static IReadOnlyList<IrPathSeg> Sector(
        double centreX,
        double centreY,
        double inner,
        double outer,
        double fromDegrees,
        double toDegrees,
        bool whole)
    {
        double sweep = toDegrees - fromDegrees;
        if (!(inner > 0.0) || !double.IsFinite(sweep) || sweep <= 0.0)
        {
            return Slice(centreX, centreY, outer, fromDegrees, toDegrees, fromCentre: !whole);
        }

        var path = new List<IrPathSeg>((2 * SegmentCount(sweep)) + 4);
        (double startX, double startY) = Point(centreX, centreY, outer, fromDegrees);
        path.Add(new IrPathSeg('M', [startX, startY]));
        AddArc(path, centreX, centreY, outer, fromDegrees, toDegrees);
        if (whole)
        {
            path.Add(new IrPathSeg('Z', []));
        }

        (double turnX, double turnY) = Point(centreX, centreY, inner, toDegrees);
        path.Add(new IrPathSeg(whole ? 'M' : 'L', [turnX, turnY]));
        AddArc(path, centreX, centreY, inner, toDegrees, fromDegrees);
        path.Add(new IrPathSeg('Z', []));
        return path;
    }

    /// <summary>One arc, from the point the path stands at; backwards where <paramref name="toDegrees"/> is the smaller.</summary>
    private static void AddArc(List<IrPathSeg> path, double centreX, double centreY, double radius, double fromDegrees, double toDegrees)
    {
        double sweep = toDegrees - fromDegrees;
        int segments = SegmentCount(Math.Abs(sweep));
        double step = sweep / segments;
        (double startX, double startY) = Point(centreX, centreY, radius, fromDegrees);
        double at = fromDegrees;
        double atX = startX;
        double atY = startY;
        for (int segment = 0; segment < segments; segment++)
        {
            // The last segment ends on the boundary the caller named, not on fromDegrees + m·step,
            // which can differ from it in the last place — and the next slice starts from it.
            double next = segment == segments - 1 ? toDegrees : fromDegrees + ((segment + 1) * step);
            (double nextX, double nextY) = Point(centreX, centreY, radius, next);

            // §3.3: control points p0 + k·r·tangent(α) and p3 − k·r·tangent(α + θseg), with the
            // unit tangent at α being (cos α, sin α) under the clockwise-from-12 convention.
            double reach = ControlFactor(next - at) * radius;
            path.Add(new IrPathSeg(
                'C',
                [
                    atX + (reach * ChartMath.Cos(at)),
                    atY + (reach * ChartMath.Sin(at)),
                    nextX - (reach * ChartMath.Cos(next)),
                    nextY - (reach * ChartMath.Sin(next)),
                    nextX,
                    nextY,
                ]));

            (at, atX, atY) = (next, nextX, nextY);
        }
    }
}
