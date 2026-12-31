using Rendlio.Ir;

namespace Rendlio.Charts;

/// <summary>
/// The outlines a data label's box can have (FS-05 §4.8): the rounded rectangle, the oval, and the three callouts,
/// whose pointer ends at what the label belongs to.
/// </summary>
/// <remarks>
/// They are DrawingML's own presets, with the corner, the foot of the pointer and its place on the side where
/// <c>presetShapeDefinitions.xml</c> has them (ECMA-376 Part 1), and Excel's page has the same points.
/// </remarks>
internal static class LabelShape
{
    /// <summary>The outline of one box.</summary>
    /// <param name="preset">The preset's name.</param>
    /// <param name="box">The box.</param>
    /// <param name="tip">Where a callout's pointer ends, or <see langword="null"/>; one inside the box is not seen.</param>
    /// <returns>A closed path, or <see langword="null"/> for a preset that is not drawn.</returns>
    internal static IReadOnlyList<IrPathSeg>? Of(string preset, IrRect box, (double X, double Y)? tip)
    {
        bool outside = tip is { } at && !(at.X >= box.X && at.X <= box.X + box.W && at.Y >= box.Y && at.Y <= box.Y + box.H);
        (double X, double Y)? pointer = outside && box is { W: > 0.0, H: > 0.0 } ? tip : null;
        double corner = ChartDefaults.RoundedBoxCorner * Math.Min(box.W, box.H);
        return preset switch
        {
            "roundRect" => Box(box, corner, null),
            "ellipse" => Oval(box, null),
            "wedgeRectCallout" => Box(box, 0.0, pointer),
            "wedgeRoundRectCallout" => Box(box, corner, pointer),
            "wedgeEllipseCallout" => Oval(box, pointer),
            _ => null,
        };
    }

    /// <summary>A rectangle clockwise from its top left corner, with a pointer on the side its tip is off.</summary>
    private static List<IrPathSeg> Box(IrRect box, double corner, (double X, double Y)? tip)
    {
        (double left, double top, double right, double bottom) = (box.X, box.Y, box.X + box.W, box.Y + box.H);
        double k = corner * (1.0 - ChartDefaults.MarkerCircleKappa);
        (double dx, double dy) = tip is { } at ? (at.X - box.X - (box.W / 2.0), at.Y - box.Y - (box.H / 2.0)) : (0.0, 0.0);
        bool level = Math.Abs(dx * box.H / box.W) >= Math.Abs(dy);

        // The pointer's foot is a quarter of the side, in the half its tip is over: from 2 to 5 twelfths or from 7 to 10.
        (double fromX, double toX) = dx > 0.0 ? (left + (box.W * 7.0 / 12.0), left + (box.W * 10.0 / 12.0)) : (left + (box.W * 2.0 / 12.0), left + (box.W * 5.0 / 12.0));
        (double fromY, double toY) = dy > 0.0 ? (top + (box.H * 7.0 / 12.0), top + (box.H * 10.0 / 12.0)) : (top + (box.H * 2.0 / 12.0), top + (box.H * 5.0 / 12.0));

        List<IrPathSeg> path = [new('M', [left + corner, top])];
        Pointer(!level && dy < 0.0, (fromX, top), (toX, top));
        path.Add(new('L', [right - corner, top]));
        Corner([right - k, top, right, top + k, right, top + corner]);
        Pointer(level && dx > 0.0, (right, fromY), (right, toY));
        path.Add(new('L', [right, bottom - corner]));
        Corner([right, bottom - k, right - k, bottom, right - corner, bottom]);
        Pointer(!level && dy > 0.0, (toX, bottom), (fromX, bottom));
        path.Add(new('L', [left + corner, bottom]));
        Corner([left + k, bottom, left, bottom - k, left, bottom - corner]);
        Pointer(level && dx < 0.0, (left, toY), (left, fromY));
        if (corner > 0.0)
        {
            path.Add(new('L', [left, top + corner]));
            Corner([left, top + k, left + k, top, left + corner, top]);
        }

        path.Add(new('Z', []));
        return path;

        void Corner(double[] arc)
        {
            if (corner > 0.0)
            {
                path.Add(new('C', arc));
            }
        }

        void Pointer(bool here, (double X, double Y) from, (double X, double Y) to)
        {
            if (here && tip is { } end)
            {
                path.Add(new('L', [from.X, from.Y]));
                path.Add(new('L', [end.X, end.Y]));
                path.Add(new('L', [to.X, to.Y]));
            }
        }
    }

    /// <summary>An oval, and for a callout the two lines to its tip from 11° to either side of it.</summary>
    private static List<IrPathSeg> Oval(IrRect box, (double X, double Y)? tip)
    {
        (double w, double h) = (box.W / 2.0, box.H / 2.0);
        (double x, double y) = (box.X + w, box.Y + h);

        // On the circle the oval is a flattened picture of.
        (double sin, double cos) = tip is { } at ? Direction((at.X - x) / w, (at.Y - y) / h) : (0.0, -1.0);
        double open = tip is null ? 0.0 : ChartDefaults.OvalPointerDeg;
        double sweep = (ChartMath.FullTurnDegrees - (2.0 * open)) / 4.0;
        double reach = PieGeometry.ControlFactor(sweep);

        (double X, double Y) from = Turned(open);
        var path = new List<IrPathSeg>(7) { new('M', [x + (w * from.X), y + (h * from.Y)]) };
        for (int quarter = 1; quarter <= 4; quarter++)
        {
            (double X, double Y) to = Turned(open + (quarter * sweep));
            path.Add(new(
                'C',
                [
                    x + (w * (from.X - (reach * from.Y))),
                    y + (h * (from.Y + (reach * from.X))),
                    x + (w * (to.X + (reach * to.Y))),
                    y + (h * (to.Y - (reach * to.X))),
                    x + (w * to.X),
                    y + (h * to.Y),
                ]));
            from = to;
        }

        if (tip is { } end)
        {
            path.Add(new('L', [end.X, end.Y]));
        }

        path.Add(new('Z', []));
        return path;

        // The unit vector to the tip, turned clockwise on the page.
        (double X, double Y) Turned(double degrees) => (
            (sin * ChartMath.Cos(degrees)) - (cos * ChartMath.Sin(degrees)),
            (cos * ChartMath.Cos(degrees)) + (sin * ChartMath.Sin(degrees)));

        static (double X, double Y) Direction(double dx, double dy)
        {
            double far = Math.Sqrt((dx * dx) + (dy * dy));
            return (dx / far, dy / far);
        }
    }
}
