using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>A part of the sheet as a grid of square pixels: what <see cref="InkCanvas"/> paints on.</summary>
/// <param name="X">The sheet abscissa of its left edge, in points.</param>
/// <param name="Y">The sheet ordinate of its top edge.</param>
/// <param name="PerPoint">How many pixels a point has.</param>
/// <param name="Width">How many columns it has.</param>
/// <param name="Height">How many rows.</param>
internal readonly record struct InkGrid(double X, double Y, double PerPoint, int Width, int Height)
{
    /// <summary>The most pixels one side has, however long the frame is.</summary>
    private const double LongestSide = 20_000.0;

    /// <summary>The rectangle the grid covers, in sheet points.</summary>
    internal IrRect Rect => new(X, Y, Width / PerPoint, Height / PerPoint);

    /// <summary>What takes a sheet point to the grid's columns and rows.</summary>
    internal ShapeTransform FromSheet => new(PerPoint, 0.0, 0.0, PerPoint, -X * PerPoint, -Y * PerPoint);

    /// <summary>How many pixels it has.</summary>
    internal long Pixels => (long)Width * Height;

    /// <summary>The grid over a rectangle: as fine as asked for, or as fine as its size allows.</summary>
    /// <param name="ink">The rectangle, in sheet points.</param>
    /// <param name="perPoint">The pixels a point shall have.</param>
    /// <param name="most">The most pixels it may have.</param>
    /// <param name="corner">
    /// A place where one of its pixels shall have a corner, or null: that of a pixel of what it is made for, so that no
    /// edge of those lies inside a pixel here.
    /// </param>
    /// <returns>The grid. It covers the rectangle and stands out by less than a pixel.</returns>
    internal static InkGrid Over(IrRect ink, double perPoint, long most, (double X, double Y)? corner = null)
    {
        if (corner is { } at)
        {
            double left = Before(ink.X, at.X, perPoint);
            double top = Before(ink.Y, at.Y, perPoint);
            ink = new IrRect(left, top, ink.X + ink.W - left, ink.Y + ink.H - top);
        }

        double fits = Math.Sqrt(most / Math.Max(ink.W * ink.H, 1e-9));
        double longest = LongestSide / Math.Max(Math.Max(ink.W, ink.H), 1e-9);
        double density = Math.Min(perPoint, Math.Min(fits, longest));
        return new InkGrid(ink.X, ink.Y, density, Side(ink.W * density), Side(ink.H * density));
    }

    /// <summary>The pixels around some places, as far as the grid goes.</summary>
    /// <param name="places">The places, in sheet points.</param>
    /// <param name="margin">How many pixels more there are on each side.</param>
    internal PixelWindow Around(IEnumerable<(double X, double Y)> places, int margin)
    {
        (double left, double top) = (double.PositiveInfinity, double.PositiveInfinity);
        (double right, double bottom) = (double.NegativeInfinity, double.NegativeInfinity);
        foreach ((double atX, double atY) in places)
        {
            (double x, double y) = FromSheet.Apply(atX, atY);
            (left, right) = (Math.Min(left, x), Math.Max(right, x));
            (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
        }

        (int firstColumn, int columns) = Within(left, right, Width);
        (int firstRow, int rows) = Within(top, bottom, Height);
        return new PixelWindow(firstColumn, firstRow, columns, rows);

        (int First, int Count) Within(double from, double to, int side)
        {
            int first = (int)Math.Clamp(Math.Floor(from) - margin, 0.0, side - 1.0);
            int last = (int)Math.Clamp(Math.Floor(to) + margin, first, side - 1.0);
            return (first, last - first + 1);
        }
    }

    /// <summary>Some of its pixels as a grid of their own.</summary>
    /// <param name="window">Which ones.</param>
    internal InkGrid Part(PixelWindow window) =>
        new(X + (window.X / PerPoint), Y + (window.Y / PerPoint), PerPoint, window.Width, window.Height);

    // The last corner of a pixel in front of a place, to within what the arithmetic loses on it.
    private static double Before(double at, double corner, double perPoint) =>
        corner + (Math.Floor(((at - corner) * perPoint) + 1e-6) / perPoint);

    // A side is whole to within what the arithmetic loses on it, so that a rectangle of whole pixels keeps its number.
    private static int Side(double pixels) => Math.Max(1, (int)Math.Ceiling(pixels - 1e-6));
}

/// <summary>
/// The area inside a set of closed polygons under the nonzero rule, asked one row of pixels at a time and
/// answered with how much of each pixel it covers.
/// </summary>
/// <remarks>
/// Each row is cut by <see cref="Cuts"/> level lines, and along each the covered part of a pixel is exact. The
/// arithmetic is that of IEEE-754 alone — no function whose last digit a platform is free to choose — so the
/// same outline covers the same pixels everywhere.
/// </remarks>
/// <param name="measures">Whether its <see cref="Bounds"/> are all that is asked for: then it holds no side of any polygon.</param>
internal sealed class InkOutline(bool measures = false)
{
    /// <summary>How many level lines a row of pixels is cut by.</summary>
    private const int Cuts = 8;

    private const float Weight = 1.0f / Cuts;

    private readonly List<Edge> _edges = [];
    private readonly List<int> _active = [];
    private readonly List<(double X, int Turn)> _crossings = [];
    private int _next;
    private bool _sorted;
    private double _left = double.PositiveInfinity;
    private double _top = double.PositiveInfinity;
    private double _right = double.NegativeInfinity;
    private double _bottom = double.NegativeInfinity;

    /// <summary>The rectangle about all its corners, or null where it has none.</summary>
    internal IrRect? Bounds => _right > _left && _bottom > _top ? new IrRect(_left, _top, _right - _left, _bottom - _top) : null;

    /// <summary>One side of a polygon, top end first, in pixels.</summary>
    private readonly record struct Edge(double Top, double Bottom, double X, double Slope, int Turn);

    /// <summary>Adds one polygon, whose last point is joined to its first.</summary>
    /// <param name="points">Its corners.</param>
    /// <param name="toGrid">What takes them to the grid.</param>
    /// <remarks>One with a corner that is no number encloses nothing.</remarks>
    internal void Add(ReadOnlySpan<(double X, double Y)> points, ShapeTransform toGrid)
    {
        int start = _edges.Count;
        if (points.Length < 2)
        {
            return;
        }

        (double fromX, double fromY) = toGrid.Apply(points[^1].X, points[^1].Y);
        foreach ((double x, double y) in points)
        {
            (double toX, double toY) = toGrid.Apply(x, y);
            if (double.IsFinite(toX) && double.IsFinite(toY))
            {
                (_left, _right) = (Math.Min(_left, toX), Math.Max(_right, toX));
                (_top, _bottom) = (Math.Min(_top, toY), Math.Max(_bottom, toY));
            }

            if (!double.IsFinite(toX) || !double.IsFinite(toY) || !double.IsFinite(fromX) || !double.IsFinite(fromY))
            {
                _edges.RemoveRange(start, _edges.Count - start);
                return;
            }

            if (!measures && fromY != toY)
            {
                bool down = toY > fromY;
                (double topX, double topY) = down ? (fromX, fromY) : (toX, toY);
                _edges.Add(new Edge(
                    topY,
                    down ? toY : fromY,
                    topX,
                    (toX - fromX) / (toY - fromY),
                    down ? 1 : -1));
            }

            (fromX, fromY) = (toX, toY);
        }
    }

    /// <summary>What the outline covers of one row of pixels.</summary>
    /// <param name="row">The row: each call's is below the one before.</param>
    /// <param name="coverage">One number from 0 to 1 per column, written over.</param>
    /// <returns>Whether it covers any.</returns>
    internal bool Cover(int row, float[] coverage)
    {
        if (!_sorted)
        {
            _edges.Sort(static (one, other) => one.Top.CompareTo(other.Top));
            _sorted = true;
        }

        Array.Clear(coverage);
        bool any = false;
        for (int cut = 0; cut < Cuts; cut++)
        {
            double y = row + ((cut + 0.5) / Cuts);
            while (_next < _edges.Count && _edges[_next].Top <= y)
            {
                _active.Add(_next++);
            }

            _crossings.Clear();
            int kept = 0;
            for (int at = 0; at < _active.Count; at++)
            {
                Edge edge = _edges[_active[at]];
                if (edge.Bottom > y)
                {
                    _active[kept++] = _active[at];
                    _crossings.Add((edge.X + ((y - edge.Top) * edge.Slope), edge.Turn));
                }
            }

            _active.RemoveRange(kept, _active.Count - kept);
            _crossings.Sort(static (one, other) => one.X.CompareTo(other.X));

            int winding = 0;
            double from = 0.0;
            foreach ((double x, int turn) in _crossings)
            {
                if (winding == 0)
                {
                    from = x;
                }

                winding += turn;
                if (winding == 0)
                {
                    any |= Span(from, x, coverage);
                }
            }
        }

        return any;
    }

    private static bool Span(double from, double to, float[] coverage)
    {
        double left = Math.Max(from, 0.0);
        double right = Math.Min(to, coverage.Length);
        if (!(right > left))
        {
            return false;
        }

        int first = (int)left;
        int last = (int)right;
        if (first == last)
        {
            coverage[first] += (float)(right - left) * Weight;
            return true;
        }

        coverage[first] += (float)(first + 1 - left) * Weight;
        for (int column = first + 1; column < last; column++)
        {
            coverage[column] += Weight;
        }

        if (last < coverage.Length)
        {
            coverage[last] += (float)(right - last) * Weight;
        }

        return true;
    }
}

/// <summary>The area a stroke covers, as polygons that all turn one way round, so that the nonzero rule joins them.</summary>
internal static partial class StrokeOutline
{
    /// <summary>The longest a mitred corner stands out, in half widths: the emitter's own limit.</summary>
    private const double MiterLimit = 10.0;

    /// <summary>A turn whose cosine is above this is closed by a triangle under every join.</summary>
    private const double Straight = 0.995;

    /// <summary>The most dashes one stroke is cut into; a denser one is painted without gaps.</summary>
    private const int MostDashes = 10_000;

    /// <summary>
    /// How far a dash of no length runs, in points: it is its two caps alone (FS-19 §5.1), and this much says which way
    /// they lie.
    /// </summary>
    private const double DotPt = 1e-6;

    /// <summary>A circle of radius one, in as many corners as leave it round to a two-hundredth of its radius.</summary>
    private static readonly ImmutableArray<(double X, double Y)> Circle =
        [.. Enumerable.Range(0, 32).Select(static at => (DegreeTrig.Cos(at * 675_000.0), DegreeTrig.Sin(at * 675_000.0)))];

    /// <summary>Adds what a stroke covers to an outline.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="stroke">The stroke, in points.</param>
    /// <param name="toGrid">What takes its points to the grid.</param>
    internal static void Add(InkOutline outline, IrStrokePathOp stroke, ShapeTransform toGrid)
    {
        double half = stroke.WidthPt / 2.0;
        foreach ((List<(double X, double Y)> points, bool closed) in Runs([.. stroke.Path]))
        {
            if (Dashes(points, closed, stroke.Dash) is { } dashes)
            {
                foreach (List<(double X, double Y)> dash in dashes)
                {
                    Line(outline, dash, closed: false, half, stroke, toGrid);
                }
            }
            else
            {
                Line(outline, points, closed, half, stroke, toGrid);
            }
        }
    }

    /// <summary>A path's runs, flattened, each with whether it is closed, and without two equal points in a row.</summary>
    /// <param name="segments">The path.</param>
    /// <returns>The runs that have a length.</returns>
    internal static IEnumerable<(List<(double X, double Y)> Points, bool Closed)> Runs(ImmutableArray<IrPathSeg> segments) =>
        RunsWithTheirEnds(segments).Select(static run => (run.Points, run.Closed));

    /// <summary>The same with whether a run comes back to where it began before it is closed.</summary>
    private static IEnumerable<(List<(double X, double Y)> Points, bool Closed, bool Returns)> RunsWithTheirEnds(
        ImmutableArray<IrPathSeg> segments)
    {
        int start = 0;
        for (int at = 0; at <= segments.Length; at++)
        {
            bool ends = at == segments.Length || (at > start && segments[at].Cmd == 'M');
            bool closes = !ends && segments[at].Cmd == 'Z';
            if (!ends && !closes)
            {
                continue;
            }

            foreach (ImmutableArray<(double X, double Y)> run in BezierFlattening.Flatten(segments[start..at], BezierFlattening.TolerancePt))
            {
                List<(double X, double Y)> points = [];
                foreach ((double X, double Y) point in run)
                {
                    if (points.Count == 0 || points[^1] != point)
                    {
                        points.Add(point);
                    }
                }

                bool returns = points.Count > 1 && Length(points[^1].X - points[0].X, points[^1].Y - points[0].Y) < SamePlacePt;
                if (closes && points.Count > 1 && points[^1] == points[0])
                {
                    points.RemoveAt(points.Count - 1);
                }

                if (points.Count > 1)
                {
                    yield return (points, closes, returns);
                }
            }

            start = closes ? at + 1 : at;
        }
    }

    /// <summary>Two ends no farther apart than this are one, in points.</summary>
    private const double SamePlacePt = 0.001;

    /// <summary>The dashes of a run, or null for a line without any or with too many to draw.</summary>
    /// <param name="points">The run.</param>
    /// <param name="closed">Whether its last point is joined to its first.</param>
    /// <param name="dash">The pattern.</param>
    /// <param name="within">Where dashes are wanted, or null for all: what of a long side lies elsewhere is stepped over.</param>
    private static List<List<(double X, double Y)>>? Dashes(
        List<(double X, double Y)> points, bool closed, IReadOnlyList<double>? dash, IrRect? within = null)
    {
        double period = dash?.Sum() ?? 0.0;
        if (dash is null || !(period > 0.0))
        {
            return null;
        }

        // After an odd number of lengths a dash stands where a gap did.
        period *= 1 + (dash.Count % 2);
        List<List<(double X, double Y)>> dashes = [];
        List<(double X, double Y)>? open = [points[0]];
        int at = 0;
        double left = dash[0];
        int sides = closed ? points.Count : points.Count - 1;
        for (int side = 0; side < sides; side++)
        {
            (double x, double y) = points[side];
            (double endX, double endY) = points[(side + 1) % points.Count];
            double length = Length(endX - x, endY - y);
            double done = 0.0;
            (double enters, double leaves) = within is { } area ? Inside(points[side], (endX, endY), length, area) : (0.0, length);
            while (true)
            {
                if (open is null && (done < enters || done > leaves))
                {
                    done += Math.Floor(((done < enters ? enters : length) - done) / period) * period;
                }

                if (!(length - done > left))
                {
                    break;
                }

                done += left;
                (double X, double Y) cut = (x + ((endX - x) * done / length), y + ((endY - y) * done / length));
                if (open is null)
                {
                    open = [cut];
                }
                else
                {
                    if (dash[at] > 0.0)
                    {
                        open.Add(cut);
                    }
                    else
                    {
                        open = [cut, (cut.X + ((endX - x) * DotPt / length), cut.Y + ((endY - y) * DotPt / length))];
                    }

                    dashes.Add(open);
                    open = null;
                    if (dashes.Count > MostDashes)
                    {
                        return null;
                    }
                }

                at = (at + 1) % dash.Count;
                left = dash[at];
            }

            left -= length - done;
            open?.Add((endX, endY));
        }

        if (open is { Count: > 1 })
        {
            dashes.Add(open);
        }

        return dashes;
    }

    /// <summary>Which part of a side lies in an area, as distances from its beginning; its end alone where none does.</summary>
    private static (double Enters, double Leaves) Inside(
        (double X, double Y) from, (double X, double Y) to, double length, IrRect area)
    {
        (double enters, double leaves) = (0.0, 1.0);
        Cut(from.X, to.X - from.X, area.X, area.X + area.W);
        Cut(from.Y, to.Y - from.Y, area.Y, area.Y + area.H);
        return enters <= leaves ? (enters * length, leaves * length) : (length, length);

        void Cut(double start, double way, double least, double most)
        {
            if (way == 0.0)
            {
                leaves = start < least || start > most ? -1.0 : leaves;
                return;
            }

            double one = (least - start) / way;
            double other = (most - start) / way;
            enters = Math.Max(enters, Math.Min(one, other));
            leaves = Math.Min(leaves, Math.Max(one, other));
        }
    }

    private static void Line(
        InkOutline outline,
        List<(double X, double Y)> points,
        bool closed,
        double half,
        IrStrokePathOp stroke,
        ShapeTransform toGrid)
    {
        int count = points.Count;
        int sides = closed ? count : count - 1;
        (double X, double Y)? before = closed ? Direction(points[^1], points[0]) : null;
        for (int side = 0; side < sides; side++)
        {
            (double X, double Y) from = points[side];
            (double X, double Y) to = points[(side + 1) % count];
            if (Direction(from, to) is not { } along)
            {
                continue;
            }

            bool first = !closed && side == 0;
            bool last = !closed && side == sides - 1;
            double back = first && stroke.Cap == IrLineCap.Square ? half : 0.0;
            double on = last && stroke.Cap == IrLineCap.Square ? half : 0.0;
            (double X, double Y) a = (from.X - (along.X * back), from.Y - (along.Y * back));
            (double X, double Y) b = (to.X + (along.X * on), to.Y + (along.Y * on));
            (double X, double Y) n = (-along.Y * half, along.X * half);
            Convex(outline, toGrid, [(a.X + n.X, a.Y + n.Y), (b.X + n.X, b.Y + n.Y), (b.X - n.X, b.Y - n.Y), (a.X - n.X, a.Y - n.Y)]);

            if (stroke.Cap == IrLineCap.Round && (first || last))
            {
                Disc(outline, toGrid, first ? from : to, half);
                if (first && last)
                {
                    Disc(outline, toGrid, to, half);
                }
            }

            if (before is { } came)
            {
                Join(outline, toGrid, from, came, along, half, stroke.Join);
            }

            before = along;
        }
    }

    private static void Join(
        InkOutline outline,
        ShapeTransform toGrid,
        (double X, double Y) at,
        (double X, double Y) came,
        (double X, double Y) goes,
        double half,
        IrLineJoin join)
    {
        double cross = (came.X * goes.Y) - (came.Y * goes.X);
        double cos = (came.X * goes.X) + (came.Y * goes.Y);
        if (cross == 0.0 && cos > 0.0)
        {
            return;
        }

        if (join == IrLineJoin.Round && cos < Straight)
        {
            Disc(outline, toGrid, at, half);
            return;
        }

        // The gap is on the outer side of the turn, between the ends of the two sides' own edges.
        double side = cross > 0.0 ? half : -half;
        (double X, double Y) one = (at.X + (came.Y * side), at.Y - (came.X * side));
        (double X, double Y) two = (at.X + (goes.Y * side), at.Y - (goes.X * side));

        // The tip lies 1 / cos(half the turn) half widths out, and 1 + cos(turn) is twice that cosine squared.
        if (join == IrLineJoin.Miter && 2.0 <= MiterLimit * MiterLimit * (1.0 + cos))
        {
            double reach = side / (1.0 + cos);
            (double X, double Y) tip = (at.X + ((came.Y + goes.Y) * reach), at.Y - ((came.X + goes.X) * reach));
            Convex(outline, toGrid, [at, one, tip, two]);
            return;
        }

        Convex(outline, toGrid, [at, one, two]);
    }

    private static void Disc(InkOutline outline, ShapeTransform toGrid, (double X, double Y) centre, double radius)
    {
        Span<(double X, double Y)> corners = stackalloc (double X, double Y)[Circle.Length];
        for (int at = 0; at < corners.Length; at++)
        {
            corners[at] = (centre.X + (Circle[at].X * radius), centre.Y + (Circle[at].Y * radius));
        }

        Convex(outline, toGrid, corners);
    }

    /// <summary>Adds a convex polygon, turned round where it runs against the others.</summary>
    private static void Convex(InkOutline outline, ShapeTransform toGrid, Span<(double X, double Y)> corners)
    {
        double area = 0.0;
        (double X, double Y) from = corners[^1];
        foreach ((double X, double Y) to in corners)
        {
            area += (from.X * to.Y) - (to.X * from.Y);
            from = to;
        }

        if (area < 0.0)
        {
            corners.Reverse();
        }

        outline.Add(corners, toGrid);
    }

    private static (double X, double Y)? Direction((double X, double Y) from, (double X, double Y) to)
    {
        double x = to.X - from.X;
        double y = to.Y - from.Y;
        double length = Length(x, y);
        return length > 0.0 && double.IsFinite(length) ? (x / length, y / length) : null;
    }

    private static double Length(double x, double y) => Math.Sqrt((x * x) + (y * y));
}
