using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// The rectangle an outline actually covers, measured from the flattened curve rather than from the
/// control points — the extent a bounds test over an outline takes. FS-19 §4's gradient bands do not
/// take it: they span the shape's own box, which is ECMA-376's "bounding box of the shape".
/// </summary>
/// <remarks>
/// <para>
/// <b>Flattened, not hulled.</b> A cubic's control points bound it but do not touch it: the hull of
/// <c>ellipse</c>'s four arcs is the frame box grown by 10 % on every side, because each arc's
/// control legs stand outside the curve. A bounds test that used the hull would report a shape
/// intersecting a page it does not reach (FS-19 §10.1). So the measurement goes through
/// <see cref="BezierFlattening"/>, whose tolerance is stated and whose polyline is the same one the
/// clipper sees — one geometry, one answer.
/// </para>
/// <para>
/// <b>It does not include the stroke.</b> A stroke is centred on the path and extends half its
/// width to each side (FS-19 §5), and the width belongs to <c>a:ln</c> rather than to the geometry.
/// Whoever needs the inked extent grows this rectangle by half the resolved width; doing it here
/// would make a pure geometry function depend on a line property.
/// </para>
/// </remarks>
internal static class PathBounds
{
    /// <summary>Measures one path.</summary>
    /// <param name="segments">The path — <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>.</param>
    /// <param name="bounds">The rectangle, or a zero one when the path has no point.</param>
    /// <returns><see langword="false"/> for a path with no point, or one holding a non-finite coordinate.</returns>
    internal static bool TryMeasure(ImmutableArray<IrPathSeg> segments, out IrRect bounds)
        => TryMeasure(BezierFlattening.Flatten(segments, BezierFlattening.TolerancePt), out bounds);

    /// <summary>Measures a whole outline.</summary>
    /// <param name="subpaths">The outline.</param>
    /// <param name="bounds">The rectangle, or a zero one when nothing is measurable.</param>
    /// <returns><see langword="false"/> when the outline has no point, or holds a non-finite one.</returns>
    internal static bool TryMeasure(ImmutableArray<ShapeSubpath> subpaths, out IrRect bounds)
        => TryMeasure(BezierFlattening.Flatten(subpaths), out bounds);

    /// <summary>Measures a set of already-flattened runs.</summary>
    /// <param name="runs">The polylines.</param>
    /// <param name="bounds">The rectangle, or a zero one when nothing is measurable.</param>
    /// <returns><see langword="false"/> when there is no point, or one is not finite.</returns>
    internal static bool TryMeasure(
        ImmutableArray<ImmutableArray<(double X, double Y)>> runs,
        out IrRect bounds)
    {
        bounds = new IrRect(0.0, 0.0, 0.0, 0.0);

        if (runs.IsDefaultOrEmpty)
        {
            return false;
        }

        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        bool any = false;

        foreach (ImmutableArray<(double X, double Y)> run in runs)
        {
            foreach ((double x, double y) in run)
            {
                if (!double.IsFinite(x) || !double.IsFinite(y))
                {
                    // Refused rather than skipped: a path with a non-finite point has no extent to
                    // report, and reporting the extent of the rest would be a smaller rectangle
                    // than the geometry, stated as if it were the geometry's.
                    return false;
                }

                if (x < minX)
                {
                    minX = x;
                }

                if (y < minY)
                {
                    minY = y;
                }

                if (x > maxX)
                {
                    maxX = x;
                }

                if (y > maxY)
                {
                    maxY = y;
                }

                any = true;
            }
        }

        if (!any)
        {
            return false;
        }

        bounds = new IrRect(minX, minY, maxX - minX, maxY - minY);
        return true;
    }
}
