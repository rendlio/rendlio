using System.Collections.Immutable;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="PolygonClip"/>: Sutherland–Hodgman against a convex region, the three properties FS-19
/// §4's gradient bands lean on — the part kept is the part inside, a run keeps its orientation, and a
/// result with no area is no result — and the winding argument that makes <c>donut</c>'s hole
/// survive the clip.
/// </summary>
public sealed class PolygonClipTests
{
    /// <summary>A coordinate that is the same point twice.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>A 10 × 10 square at the origin, clockwise on the page (<c>+y</c> down).</summary>
    private static readonly ImmutableArray<(double X, double Y)> Square = [(0, 0), (10, 0), (10, 10), (0, 10)];

    [Fact]
    public void A_half_plane_keeps_exactly_the_part_of_the_polygon_inside_it()
    {
        // x ≥ 4: the right six tenths of the square.
        ImmutableArray<(double X, double Y)> kept = PolygonClip.Clip(Square, [new HalfPlane(1.0, 0.0, 4.0)]);

        kept.Select(static point => point.X).Min().ShouldBe(4.0, Tolerance);
        kept.Select(static point => point.X).Max().ShouldBe(10.0, Tolerance);
        PolygonClip.SignedArea(kept).ShouldBe(60.0, Tolerance);
    }

    [Fact]
    public void A_polygon_wholly_inside_is_returned_unchanged_and_one_wholly_outside_is_dropped()
    {
        PolygonClip.Clip(Square, [new HalfPlane(1.0, 0.0, -5.0)]).ShouldBe(Square);
        PolygonClip.Clip(Square, [new HalfPlane(1.0, 0.0, 50.0)]).ShouldBeEmpty();

        // No half-plane at all is the whole plane — the one-band case of a gradient.
        PolygonClip.Clip(Square, []).ShouldBe(Square);
    }

    [Fact]
    public void A_counter_wound_run_keeps_its_orientation_through_the_clip()
    {
        // The property donut's hole depends on: a run wound the other way is still wound the other
        // way inside every band, so it still subtracts there under the nonzero rule.
        ImmutableArray<(double X, double Y)> anticlockwise = [.. Square.Reverse()];
        HalfPlane[] strip = [new HalfPlane(0.0, 1.0, 2.0), new HalfPlane(0.0, -1.0, -6.0)];

        PolygonClip.SignedArea(PolygonClip.Clip(Square, [.. strip])).ShouldBe(40.0, Tolerance);
        PolygonClip.SignedArea(PolygonClip.Clip(anticlockwise, [.. strip])).ShouldBe(-40.0, Tolerance);
    }

    [Fact]
    public void A_concave_subject_that_leaves_and_re_enters_keeps_both_pieces()
    {
        // A U: two arms joined at the bottom. The strip y ∈ [0, 4] cuts both arms and not the base,
        // so the clip is two disjoint rectangles joined by a zero-width bridge along y = 4 — one
        // polygon whose area is the two arms' and whose winding covers both under nonzero.
        ImmutableArray<(double X, double Y)> u =
            [(0, 0), (3, 0), (3, 7), (7, 7), (7, 0), (10, 0), (10, 10), (0, 10)];
        HalfPlane[] strip = [new HalfPlane(0.0, -1.0, -4.0)];

        ImmutableArray<(double X, double Y)> arms = PolygonClip.Clip(u, [.. strip]);

        PolygonClip.SignedArea(arms).ShouldBe(24.0, Tolerance, "two 3 × 4 arms");
        Winding([arms], 1.5, 2.0).ShouldNotBe(0, "inside the left arm");
        Winding([arms], 8.5, 2.0).ShouldNotBe(0, "inside the right arm");
        Winding([arms], 5.0, 2.0).ShouldBe(0, "between the arms, where the U is open");
    }

    [Fact]
    public void A_result_that_only_grazes_the_region_has_no_area_and_is_dropped()
    {
        // x ≥ 10 meets the square along its right edge and nowhere else: a line, not a polygon.
        PolygonClip.Clip(Square, [new HalfPlane(1.0, 0.0, 10.0)]).ShouldBeEmpty();

        PolygonClip.IsDegenerate([(0, 0), (5, 5), (10, 10)]).ShouldBeTrue("collinear");
        PolygonClip.IsDegenerate([(0, 0), (1, 0)]).ShouldBeTrue("two points");
        PolygonClip.IsDegenerate(Square).ShouldBeFalse();
    }

    [Fact]
    public void Two_lobes_that_cancel_in_the_signed_area_are_still_ink()
    {
        // A bow tie: its two triangles wind opposite ways, so the shoelace sum is zero — and the
        // nonzero rule paints both. Degeneracy is measured on the absolute fan for exactly this.
        ImmutableArray<(double X, double Y)> bowTie = [(0, 0), (10, 10), (10, 0), (0, 10)];

        PolygonClip.SignedArea(bowTie).ShouldBe(0.0, Tolerance);
        PolygonClip.IsDegenerate(bowTie).ShouldBeFalse();
        PolygonClip.Clip(bowTie, []).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_ring_and_its_counter_wound_hole_clipped_to_a_strip_still_leave_the_hole_unpainted()
    {
        // FS-19 OPEN-32's reading, through the clip: an outer square clockwise and an inner one the
        // other way, as donut writes its two runs. Clipped to a strip crossing both, the pieces are
        // read together under nonzero and the hole's centre has winding zero while the ring's band
        // has winding one.
        ImmutableArray<(double X, double Y)> outer = [(0, 0), (12, 0), (12, 12), (0, 12)];
        ImmutableArray<(double X, double Y)> hole = [(4, 4), (4, 8), (8, 8), (8, 4)];
        HalfPlane[] strip = [new HalfPlane(0.0, 1.0, 3.0), new HalfPlane(0.0, -1.0, -9.0)];

        ImmutableArray<(double X, double Y)>[] band =
            [PolygonClip.Clip(outer, [.. strip]), PolygonClip.Clip(hole, [.. strip])];

        Winding(band, 6.0, 6.0).ShouldBe(0, "the hole's centre");
        Winding(band, 2.0, 6.0).ShouldNotBe(0, "the ring beside the hole");
        band.Sum(static piece => PolygonClip.SignedArea(piece)).ShouldBe((12.0 * 6.0) - (4.0 * 4.0), Tolerance);
    }

    [Fact]
    public void A_shared_boundary_stated_with_both_signs_cuts_an_edge_at_one_point()
    {
        // HalfPlane's remarks: two adjacent bands state their common line as each other's negation,
        // and IEEE-754 rounds a negated operation to the negated result — so the crossing each of
        // them computes on an edge is the same double, and the bands neither overlap nor leave a gap.
        ImmutableArray<(double X, double Y)> slanted = [(0.1, 0.3), (9.7, 1.9), (8.3, 9.1), (0.7, 7.7)];
        const double boundary = 3.3;

        ImmutableArray<(double X, double Y)> below = PolygonClip.Clip(slanted, [new HalfPlane(0.3, 0.7, boundary)]);
        ImmutableArray<(double X, double Y)> above = PolygonClip.Clip(slanted, [new HalfPlane(-0.3, -0.7, -boundary)]);

        below.Intersect(above).Count().ShouldBe(2, "the two crossings, as identical doubles");
        (PolygonClip.SignedArea(below) + PolygonClip.SignedArea(above))
            .ShouldBe(PolygonClip.SignedArea(slanted), 1e-12);
    }

    /// <summary>The nonzero winding number of a point over a set of closed polygons.</summary>
    /// <param name="polygons">The polygons, each with its closing edge implied.</param>
    /// <param name="x">The point's abscissa.</param>
    /// <param name="y">The point's ordinate.</param>
    /// <returns>The sum of the polygons' winding numbers about the point.</returns>
    internal static int Winding(IEnumerable<ImmutableArray<(double X, double Y)>> polygons, double x, double y)
    {
        int winding = 0;
        foreach (ImmutableArray<(double X, double Y)> polygon in polygons)
        {
            for (int at = 0; at < polygon.Length; at++)
            {
                (double X, double Y) a = polygon[at];
                (double X, double Y) b = polygon[(at + 1) % polygon.Length];

                // A ray towards +x: an upward crossing to the point's right counts +1, a downward one
                // −1, the half-open test keeping a vertex on the ray from counting twice.
                if (a.Y <= y && b.Y > y && Cross(a, b, x, y) > 0.0)
                {
                    winding++;
                }
                else if (a.Y > y && b.Y <= y && Cross(a, b, x, y) < 0.0)
                {
                    winding--;
                }
            }
        }

        return winding;
    }

    /// <summary>Which side of the line through <paramref name="a"/> and <paramref name="b"/> the point is on.</summary>
    private static double Cross((double X, double Y) a, (double X, double Y) b, double x, double y) =>
        ((b.X - a.X) * (y - a.Y)) - ((x - a.X) * (b.Y - a.Y));
}
