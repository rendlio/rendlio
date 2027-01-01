using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>One band of a gradient as an op.</summary>
internal static class BandFill
{
    /// <summary>The fill of some polygons: a rectangle where they are one, else a path of them all.</summary>
    /// <param name="polygons">The polygons, on the page.</param>
    /// <param name="colour">The colour.</param>
    /// <returns>The op.</returns>
    internal static IrOp Op(ImmutableArray<ImmutableArray<(double X, double Y)>> polygons, Rgba colour)
    {
        if (polygons is [var only] && Rectangle(only) is IrRect rectangle)
        {
            return new IrFillRectOp(rectangle, colour.Value);
        }

        List<IrPathSeg> path = [];
        foreach (ImmutableArray<(double X, double Y)> polygon in polygons)
        {
            for (int corner = 0; corner < polygon.Length; corner++)
            {
                path.Add(new IrPathSeg(corner == 0 ? 'M' : 'L', [polygon[corner].X, polygon[corner].Y]));
            }

            path.Add(new IrPathSeg('Z', []));
        }

        return new IrFillPathOp(path, colour.Value, IrFillRule.Nonzero);
    }

    private static IrRect? Rectangle(ImmutableArray<(double X, double Y)> polygon)
    {
        if (polygon.Length != 4)
        {
            return null;
        }

        ((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d) =
            (polygon[0], polygon[1], polygon[2], polygon[3]);
        bool upright = (Same(a.X, b.X) && Same(b.Y, c.Y) && Same(c.X, d.X) && Same(d.Y, a.Y))
            || (Same(a.Y, b.Y) && Same(b.X, c.X) && Same(c.Y, d.Y) && Same(d.X, a.X));

        return upright
            ? new IrRect(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Abs(c.X - a.X), Math.Abs(c.Y - a.Y))
            : null;

        // The two ends of one cut are worked out from different corners and may differ in their last bits.
        static bool Same(double one, double other) => Math.Abs(one - other) < 1e-9;
    }
}
