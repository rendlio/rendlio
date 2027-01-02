using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>A closed run of corners that a body ends at, in sheet points.</summary>
/// <param name="Points">Its corners.</param>
/// <param name="Closes">Whether the way from the last corner to the first is a side like the others, and no line of the frame otherwise.</param>
/// <param name="Beyond">How far the body stands out over it: half the width of the line along it.</param>
internal readonly record struct BodyEdge(List<(double X, double Y)> Points, bool Closes, double Beyond);

/// <summary>
/// How far each pixel lies inside a body, and which way the nearest edge of it looks. Two sides that meet in a corner
/// have their edges meet on the line between them, inside and outside alike, as a mitred frame has.
/// </summary>
/// <remarks>
/// The nearest side is handed on from pixel to pixel, four times over the grid: what it costs follows the pixels, which
/// are counted before, and not how many sides the body has.
/// </remarks>
internal sealed class EdgeDistances
{
    /// <summary>The cosine of the turn from which on a corner is one, and no place on a curve.</summary>
    private const double Corner = 0.94;

    /// <summary>What the pixels' middles are moved by, so that none lies on an edge that runs along the grid.</summary>
    private const double Aside = 1e-4;

    /// <summary>The shortest side that says which way an edge goes, in pixels.</summary>
    private const double LeastSide = 0.25;

    /// <summary>After how many sides the clock is asked.</summary>
    private const int SidesBetweenLooks = 1024;

    private readonly Side[] _sides;
    private readonly int[] _nearest;
    private readonly bool[] _inside;
    private readonly int _width;
    private readonly double _perPoint;

    private EdgeDistances(Side[] sides, InkGrid grid)
    {
        _sides = sides;
        _nearest = new int[grid.Pixels];
        _inside = new bool[grid.Pixels];
        _width = grid.Width;
        _perPoint = grid.PerPoint;
        Array.Fill(_nearest, -1);
    }

    /// <summary>Measures a body.</summary>
    /// <param name="edges">What it ends at, under the even-odd rule.</param>
    /// <param name="grid">The pixels.</param>
    /// <param name="governor">The run's governor, whose clock runs on.</param>
    /// <param name="covered">
    /// What the body covers of each pixel, for one whose edges run on inside of it, or null: what of an edge has the body on
    /// both its sides is none.
    /// </param>
    /// <returns>The distances, or null for a body without a side.</returns>
    internal static EdgeDistances? Of(IReadOnlyList<BodyEdge> edges, InkGrid grid, ResourceGovernor governor, float[]? covered = null)
    {
        Side[] sides = Sides(edges, grid, covered, governor);
        if (sides.Length == 0)
        {
            return null;
        }

        var distances = new EdgeDistances(sides, grid);
        distances.Mark(grid.Height, governor);
        for (int at = 0; at < (covered?.Length ?? 0); at++)
        {
            distances._inside[at] = covered![at] >= 0.5f;
        }

        distances.HandOn(grid.Height, governor);
        return distances;
    }

    /// <summary>How far a pixel lies inside the body.</summary>
    /// <param name="column">Its column.</param>
    /// <param name="row">Its row.</param>
    /// <returns>The distance in points, negative outside, and the direction out of the body there.</returns>
    internal (double Distance, double OutX, double OutY) At(int column, int row)
    {
        int at = (row * _width) + column;
        int nearest = _nearest[at];
        if (nearest < 0)
        {
            return (double.NegativeInfinity, 0.0, 0.0);
        }

        double x = column + 0.5 + Aside;
        double y = row + 0.5 + Aside;
        bool inside = _inside[at];
        ref readonly Side side = ref _sides[nearest];
        double along = ((x - side.X) * side.WayX) + ((y - side.Y) * side.WayY);
        double off = Off(side, x, y);
        double far = Math.Abs(off);
        double outX;
        double outY;
        if (along > 0.0 && along < side.Length)
        {
            double share = along / side.Length;
            outX = side.FromX + ((side.ToX - side.FromX) * share);
            outY = side.FromY + ((side.ToY - side.FromY) * share);
        }
        else
        {
            bool first = along <= 0.0;
            ref readonly Side other = ref _sides[first ? side.Before : side.After];
            double cornerX = first ? side.X : side.X + (side.WayX * side.Length);
            double cornerY = first ? side.Y : side.Y + (side.WayY * side.Length);
            if (first ? side.RoundFrom : side.RoundTo)
            {
                outX = x - cornerX;
                outY = y - cornerY;
                far = Math.Sqrt((outX * outX) + (outY * outY));
                off = 1.0;
            }
            else
            {
                double beside = Off(other, x, y);
                bool leads = Math.Abs(beside) > far;
                off = leads ? beside : off;
                far = Math.Abs(off);
                outX = leads ? other.WayY : side.WayY;
                outY = leads ? -other.WayX : -side.WayX;
            }
        }

        double length = Math.Sqrt((outX * outX) + (outY * outY));
        double way = (off >= 0.0) == inside ? -1.0 : 1.0;
        return length > 0.0
            ? (((inside ? far : -far) / _perPoint) + side.Beyond, outX / length * way, outY / length * way)
            : (side.Beyond, 0.0, 0.0);
    }

    /// <summary>How far a place lies to the left of a side's line, seen along it.</summary>
    private static double Off(in Side side, double x, double y) => ((x - side.X) * side.WayY) - ((y - side.Y) * side.WayX);

    private static Side[] Sides(IReadOnlyList<BodyEdge> edges, InkGrid grid, float[]? covered, ResourceGovernor governor)
    {
        List<Side> sides = [];
        foreach ((List<(double X, double Y)> points, bool closes, double beyond) in edges)
        {
            int first = sides.Count;
            List<(double X, double Y)> corners = Apart(points, grid.FromSheet);
            for (int at = 0; at < corners.Count; at++)
            {
                (double x, double y) = corners[at];
                (double endX, double endY) = corners[(at + 1) % corners.Count];
                double wayX = endX - x;
                double wayY = endY - y;
                double length = Math.Sqrt((wayX * wayX) + (wayY * wayY));
                if (!(length > 1e-9))
                {
                    continue;
                }

                bool added = at == corners.Count - 1 && !closes;
                var side = new Side(x, y, wayX / length, wayY / length, length, added ? 0.0 : beyond);
                if (covered is null)
                {
                    sides.Add(side);
                }
                else if (Shown(side, covered, grid) is { } shown)
                {
                    sides.Add(shown);
                }

                if (at % SidesBetweenLooks == 0)
                {
                    governor.Checkpoint(PipelineStage.Layout);
                }
            }

            for (int at = first; at < sides.Count; at++)
            {
                Side side = sides[at];
                int before = at == first ? sides.Count - 1 : at - 1;
                int after = at == sides.Count - 1 ? first : at + 1;
                (double fromX, double fromY, bool roundFrom) = Meeting(sides[before], side, side);
                (double toX, double toY, bool roundTo) = Meeting(side, sides[after], side);
                sides[at] = side with
                {
                    Before = before,
                    After = after,
                    FromX = fromX,
                    FromY = fromY,
                    ToX = toX,
                    ToY = toY,
                    RoundFrom = roundFrom,
                    RoundTo = roundTo,
                };
            }
        }

        return [.. sides];

        // The left of a side at one of its ends: halfway to the next one's where the two are one curve.
        static (double X, double Y, bool Round) Meeting(in Side before, in Side after, in Side own)
        {
            bool round = (before.WayX * after.WayX) + (before.WayY * after.WayY) > Corner;
            return round
                ? (before.WayY + after.WayY, -before.WayX - after.WayX, true)
                : (2.0 * own.WayY, -2.0 * own.WayX, false);
        }
    }

    /// <summary>
    /// A run's corners in pixels, without those that stand as good as on the one before: the side between two such says
    /// nothing of where the edge goes.
    /// </summary>
    private static List<(double X, double Y)> Apart(List<(double X, double Y)> points, ShapeTransform toGrid)
    {
        List<(double X, double Y)> corners = [];
        foreach ((double atX, double atY) in points)
        {
            (double x, double y) = toGrid.Apply(atX, atY);
            if (corners.Count == 0 || Far(corners[^1], (x, y)))
            {
                corners.Add((x, y));
            }
        }

        while (corners.Count > 1 && !Far(corners[^1], corners[0]))
        {
            corners.RemoveAt(corners.Count - 1);
        }

        return corners;

        static bool Far((double X, double Y) one, (double X, double Y) other) =>
            ((one.X - other.X) * (one.X - other.X)) + ((one.Y - other.Y) * (one.Y - other.Y)) >= LeastSide * LeastSide;
    }

    /// <summary>A side from the first place to the last that has the body on one side alone, or null without such a place.</summary>
    private static Side? Shown(in Side side, float[] covered, InkGrid grid)
    {
        int steps = (int)Math.Min(Math.Ceiling(side.Length * 2.0), 4.0 * (grid.Width + grid.Height)) + 1;
        (double first, double last) = (double.PositiveInfinity, double.NegativeInfinity);
        for (int step = 0; step < steps; step++)
        {
            double along = side.Length * (step + 0.5) / steps;
            double x = side.X + (side.WayX * along);
            double y = side.Y + (side.WayY * along);
            if (!Covers(x + side.WayY, y - side.WayX) || !Covers(x - side.WayY, y + side.WayX))
            {
                first = Math.Min(first, side.Length * step / steps);
                last = side.Length * (step + 1) / steps;
            }
        }

        return last > first
            ? side with { X = side.X + (side.WayX * first), Y = side.Y + (side.WayY * first), Length = last - first }
            : null;

        bool Covers(double x, double y) =>
            x >= 0.0 && y >= 0.0 && x < grid.Width && y < grid.Height && covered[((int)y * grid.Width) + (int)x] >= 0.5f;
    }

    /// <summary>Gives the pixels along each side that side, and finds out which pixels lie inside.</summary>
    private void Mark(int height, ResourceGovernor governor)
    {
        for (int at = 0; at < _sides.Length; at++)
        {
            if (at % SidesBetweenLooks == 0)
            {
                governor.Checkpoint(PipelineStage.Layout);
            }

            ref readonly Side side = ref _sides[at];
            double endX = side.X + (side.WayX * side.Length);
            double endY = side.Y + (side.WayY * side.Length);
            int steps = (int)Math.Min(Math.Ceiling(side.Length * 2.0), 4.0 * (_width + height)) + 1;
            for (int step = 0; step <= steps; step++)
            {
                // An edge at the very end of the grid belongs to the last pixel before it.
                double share = (double)step / steps;
                double column = Math.Floor(side.X + ((endX - side.X) * share));
                double row = Math.Floor(side.Y + ((endY - side.Y) * share));
                Try(at, (int)Math.Clamp(column, 0.0, _width - 1.0), (int)Math.Clamp(row, 0.0, height - 1.0));
            }

            // Each row the side crosses changes from outside to inside, or back, behind it.
            double top = Math.Min(side.Y, endY);
            double bottom = Math.Max(side.Y, endY);
            int lowest = (int)Math.Min(Math.Ceiling(bottom - 0.5 - Aside) - 1.0, height - 1.0);
            for (int row = (int)Math.Clamp(Math.Ceiling(top - 0.5 - Aside), 0.0, height); row <= lowest; row++)
            {
                double x = side.X + ((endX - side.X) * ((row + 0.5 + Aside - side.Y) / (endY - side.Y)));
                double column = Math.Max(Math.Ceiling(x - 0.5 - Aside), 0.0);
                if (column < _width)
                {
                    _inside[(row * _width) + (int)column] ^= true;
                }
            }
        }

        for (int row = 0; row < height; row++)
        {
            for (int at = (row * _width) + 1; at < (row + 1) * _width; at++)
            {
                _inside[at] ^= _inside[at - 1];
            }
        }
    }

    private void HandOn(int height, ResourceGovernor governor)
    {
        for (int row = 0; row < height; row++)
        {
            governor.Checkpoint(PipelineStage.Layout);
            Row(row, -1, height);
        }

        for (int row = height - 1; row >= 0; row--)
        {
            governor.Checkpoint(PipelineStage.Layout);
            Row(row, 1, height);
        }
    }

    private void Row(int row, int from, int height)
    {
        for (int column = 0; column < _width; column++)
        {
            Ask(column, row, column - 1, row, height);
            Ask(column, row, column - 1, row + from, height);
            Ask(column, row, column, row + from, height);
            Ask(column, row, column + 1, row + from, height);
        }

        for (int column = _width - 2; column >= 0; column--)
        {
            Ask(column, row, column + 1, row, height);
        }
    }

    /// <summary>Takes a neighbour's side where that one is nearer.</summary>
    private void Ask(int column, int row, int besideColumn, int besideRow, int height)
    {
        if (besideColumn >= 0 && besideColumn < _width && besideRow >= 0 && besideRow < height
            && _nearest[(besideRow * _width) + besideColumn] is >= 0 and int side)
        {
            Try(side, column, row);
        }
    }

    private void Try(int side, int column, int row)
    {
        ref int nearest = ref _nearest[(row * _width) + column];
        if (nearest != side && (nearest < 0 || Square(side, column, row) < Square(nearest, column, row)))
        {
            nearest = side;
        }
    }

    private double Square(int at, int column, int row)
    {
        ref readonly Side side = ref _sides[at];
        double x = column + 0.5 + Aside - side.X;
        double y = row + 0.5 + Aside - side.Y;
        double along = Math.Clamp((x * side.WayX) + (y * side.WayY), 0.0, side.Length);
        x -= side.WayX * along;
        y -= side.WayY * along;
        return (x * x) + (y * y);
    }

    /// <summary>One side, in pixels: where it begins, its direction, and the left of it at its two ends.</summary>
    private readonly record struct Side(double X, double Y, double WayX, double WayY, double Length, double Beyond)
    {
        internal int Before { get; init; }

        internal int After { get; init; }

        internal double FromX { get; init; }

        internal double FromY { get; init; }

        internal double ToX { get; init; }

        internal double ToY { get; init; }

        internal bool RoundFrom { get; init; }

        internal bool RoundTo { get; init; }
    }
}
