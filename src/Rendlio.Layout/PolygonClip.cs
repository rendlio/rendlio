using System.Collections.Immutable;

namespace Rendlio.Layout;

/// <summary>
/// One closed half-plane, <c>A·x + B·y ≥ C</c> — the unit FS-19 §4's gradient bands are clipped
/// against.
/// </summary>
/// <param name="A">The <c>x</c> coefficient of the boundary's normal, which points inside.</param>
/// <param name="B">The <c>y</c> coefficient of that normal.</param>
/// <param name="C">The offset: a point is inside where <c>A·x + B·y ≥ C</c>.</param>
/// <remarks>
/// <b>Closed, so a point on the boundary is inside both of the half-planes that share it.</b> Two
/// adjacent bands meet along one line, and a vertex lying exactly on it belongs to both; what each
/// band keeps of it is a degenerate sliver at most, which <see cref="PolygonClip"/> drops. A pair
/// of half-planes stated as one another's negation — <c>(A, B, C)</c> and <c>(−A, −B, −C)</c> —
/// evaluates every point to exactly opposite values, because IEEE-754 rounds a negated operation
/// to the negated result, so two bands built that way cut an edge that crosses only their shared line at
/// one crossing. An edge that crosses the band's other line as well has been cut there before, and its
/// second crossing may differ from the neighbour's in the last bits.
/// </remarks>
internal readonly record struct HalfPlane(double A, double B, double C)
{
    /// <summary>How far inside the half-plane a point is, scaled by the normal's length.</summary>
    /// <param name="x">The abscissa.</param>
    /// <param name="y">The ordinate.</param>
    /// <returns>Non-negative inside or on the boundary, negative outside.</returns>
    internal double Side(double x, double y) => (A * x) + (B * y) - C;
}

/// <summary>
/// Sutherland–Hodgman clipping of a closed polygon against a convex region — FS-19 §4's
/// "each strip is clipped producer-side, by polygon-clipping the shape outline flattened at a
/// stated tolerance, because the IR's only clip is an axis-aligned <c>clipRect</c>".
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a convex region and nothing more general.</b> Every region FS-19 §4's banding asks for is
/// an intersection of half-planes: an <c>a:lin</c> strip is two parallel ones, and an
/// <c>a:path</c> band is a rectangle less a rectangle, which <see cref="GradientBands"/> cuts into
/// at most four rectangles of four half-planes each. The <em>subject</em> polygon is the one that
/// may be anything — a flattened run of a preset's outline is concave for a <c>star5</c> and
/// counter-wound for <c>donut</c>'s hole — and Sutherland–Hodgman takes any subject against a convex
/// clip, so the clipper never has to be a general polygon boolean.
/// </para>
/// <para>
/// <b>Clipping by half-planes preserves winding, and that is the property the shapes depend on.</b>
/// Each half-plane pass replaces every excursion the subject makes outside the plane by the stretch
/// of boundary line between where it left and where it came back. The excursion and that stretch
/// together are a closed curve lying wholly on the far side of the line, so it winds around no point
/// on the near side: the winding number of every point inside the region is the subject's own, and
/// every point outside it has none. So a counter-wound run — <c>donut</c>'s inner ring, which FS-19
/// <b>OPEN-32</b>'s nonzero rule reads as a hole — is still counter-wound inside every band it
/// reaches, and still hollows that band, as long as a band's runs reach the fill rule in one
/// operation, which is how <see cref="ShapeFramePainter"/> emits them.
/// </para>
/// <para>
/// <b>What the output may contain.</b> A concave subject that leaves the region and comes back
/// keeps both pieces joined by a zero-width bridge along the boundary — two coincident edges in
/// opposite directions, which a nonzero fill covers with zero area. A result whose every vertex is
/// on one line encloses nothing and is returned empty (<see cref="IsDegenerate"/>), which is what
/// lets a band that only grazes the outline produce no op at all.
/// </para>
/// <para>
/// Pure and deterministic: a fixed number of IEEE-754 multiplications, additions and divisions per
/// edge, in a fixed order, and no search (FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class PolygonClip
{
    /// <summary>
    /// The area, in square points, below which a result is no polygon at all: one square of the
    /// canonical serializer's 1e-4 pt quantum (FS-08 §6).
    /// </summary>
    /// <remarks>
    /// Measured on the sum of the fan's <em>absolute</em> triangle areas rather than on the signed
    /// area, because the signed area of a polygon whose two lobes wind opposite ways is zero and its
    /// ink is not: what is being asked is whether any vertex leaves the line the others are on.
    /// </remarks>
    internal const double DegenerateAreaPt2 = 1e-8;

    /// <summary>Clips one closed polygon against a convex region.</summary>
    /// <param name="polygon">
    /// The subject: its vertices in order, the closing edge from the last back to the first implied
    /// — <see cref="BezierFlattening"/>'s own form for a run. Any shape and either orientation.
    /// </param>
    /// <param name="region">
    /// The region, as the half-planes it is the intersection of. Empty means the whole plane.
    /// </param>
    /// <returns>
    /// The part of <paramref name="polygon"/> inside <paramref name="region"/>, in the subject's own
    /// orientation, or empty where nothing with an area is left.
    /// </returns>
    internal static ImmutableArray<(double X, double Y)> Clip(
        ImmutableArray<(double X, double Y)> polygon,
        ImmutableArray<HalfPlane> region)
    {
        if (polygon.IsDefaultOrEmpty)
        {
            return [];
        }

        List<(double X, double Y)> current = [.. polygon];
        foreach (HalfPlane plane in region.IsDefault ? [] : region)
        {
            current = Against(current, plane);
            if (current.Count == 0)
            {
                return [];
            }
        }

        return Tidied(current);
    }

    /// <summary>
    /// A polygon's signed area by the shoelace formula — positive for a run that turns clockwise on
    /// the page, because the page's <c>+y</c> points down (FS-00 §6).
    /// </summary>
    /// <param name="polygon">The vertices, the closing edge implied.</param>
    /// <returns>The signed area in square points; zero for fewer than three vertices.</returns>
    internal static double SignedArea(IReadOnlyList<(double X, double Y)> polygon)
    {
        ArgumentNullException.ThrowIfNull(polygon);

        if (polygon.Count < 3)
        {
            return 0.0;
        }

        double twice = 0.0;
        (double X, double Y) previous = polygon[^1];
        foreach ((double X, double Y) point in polygon)
        {
            twice += (previous.X * point.Y) - (point.X * previous.Y);
            previous = point;
        }

        return twice / 2.0;
    }

    /// <summary>
    /// Whether a polygon encloses nothing: every vertex on one line, to within
    /// <see cref="DegenerateAreaPt2"/>.
    /// </summary>
    /// <param name="polygon">The vertices, the closing edge implied.</param>
    /// <returns><see langword="true"/> for fewer than three vertices or a collinear set.</returns>
    /// <remarks>
    /// The fan from the first vertex: if every triangle it makes has no area, every vertex lies on
    /// one line through the first, and the polygon is a line however long it is. Absolute values,
    /// so two lobes that cancel in <see cref="SignedArea"/> still count as the ink they are.
    /// </remarks>
    internal static bool IsDegenerate(IReadOnlyList<(double X, double Y)> polygon)
    {
        ArgumentNullException.ThrowIfNull(polygon);

        if (polygon.Count < 3)
        {
            return true;
        }

        (double X, double Y) origin = polygon[0];
        double fan = 0.0;
        for (int at = 1; at + 1 < polygon.Count; at++)
        {
            double ax = polygon[at].X - origin.X;
            double ay = polygon[at].Y - origin.Y;
            double bx = polygon[at + 1].X - origin.X;
            double by = polygon[at + 1].Y - origin.Y;
            fan += Math.Abs((ax * by) - (bx * ay)) / 2.0;
        }

        return !(fan > DegenerateAreaPt2);
    }

    /// <summary>One Sutherland–Hodgman pass: the polygon against one half-plane.</summary>
    private static List<(double X, double Y)> Against(List<(double X, double Y)> polygon, HalfPlane plane)
    {
        List<(double X, double Y)> kept = new(polygon.Count + 2);

        (double X, double Y) previous = polygon[^1];
        double before = plane.Side(previous.X, previous.Y);

        foreach ((double X, double Y) point in polygon)
        {
            double side = plane.Side(point.X, point.Y);

            if (side >= 0.0)
            {
                if (before < 0.0)
                {
                    kept.Add(Crossing(previous, before, point, side));
                }

                kept.Add(point);
            }
            else if (before >= 0.0)
            {
                kept.Add(Crossing(previous, before, point, side));
            }

            previous = point;
            before = side;
        }

        return kept;
    }

    /// <summary>
    /// Where the edge from <paramref name="from"/> to <paramref name="to"/> crosses the boundary.
    /// </summary>
    /// <remarks>
    /// Only ever called with the two sides on opposite sides of zero — one non-negative, one
    /// negative — so the denominator is never zero and the parameter is inside <c>[0, 1]</c>.
    /// </remarks>
    private static (double X, double Y) Crossing(
        (double X, double Y) from,
        double fromSide,
        (double X, double Y) to,
        double toSide)
    {
        double t = fromSide / (fromSide - toSide);
        return (from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t));
    }

    /// <summary>
    /// The pass's output with its repeated vertices removed — a vertex on a boundary is emitted
    /// once as itself and once as the crossing it also is — or empty when nothing with an area is
    /// left.
    /// </summary>
    private static ImmutableArray<(double X, double Y)> Tidied(List<(double X, double Y)> points)
    {
        ImmutableArray<(double X, double Y)>.Builder kept =
            ImmutableArray.CreateBuilder<(double X, double Y)>(points.Count);

        foreach ((double X, double Y) point in points)
        {
            if (kept.Count == 0 || kept[^1] != point)
            {
                kept.Add(point);
            }
        }

        while (kept.Count > 1 && kept[^1] == kept[0])
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return IsDegenerate(kept) ? [] : kept.ToImmutable();
    }
}
