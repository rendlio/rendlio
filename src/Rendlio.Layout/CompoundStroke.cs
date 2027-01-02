using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>One of the strips a compound line has side by side, as shares of the line's whole width.</summary>
/// <param name="From">Where it begins: 0 is the left edge of the line, seen along its way.</param>
/// <param name="To">Where it ends.</param>
internal readonly record struct StrokeBand(double From, double To)
{
    /// <summary>The strips of an <c>a:ln/@cmpd</c> (FS-19 §5, measured), or none for a single line.</summary>
    /// <param name="compound">The attribute, or null.</param>
    internal static ImmutableArray<StrokeBand> Of(LineCompound? compound) => compound switch
    {
        LineCompound.DoubleLine => [new(0.0, 1.0 / 3.0), new(2.0 / 3.0, 1.0)],
        LineCompound.ThickThin => [new(0.0, 0.6), new(0.8, 1.0)],
        LineCompound.ThinThick => [new(0.0, 0.2), new(0.4, 1.0)],
        LineCompound.Triple => [new(0.0, 1.0 / 6.0), new(1.0 / 3.0, 2.0 / 3.0), new(5.0 / 6.0, 1.0)],
        _ => [],
    };
}

/// <content>The strips of a compound line as filled polygons: the IR has a single stroke.</content>
internal static partial class StrokeOutline
{
    /// <summary>How far an arc of a corner may run from its chord, in points.</summary>
    private const double ArcTolerancePt = 0.005;

    /// <summary>The longest a pointed corner of a compound line stands out, in half widths.</summary>
    private const double PointLimit = 8.0;

    /// <summary>The farthest from a round corner that its strips still meet on the inner side, in their distances from the line.</summary>
    private const double InnerLimit = 3.0;

    /// <summary>The most halvings of an arc: 2^7 chords on a half turn.</summary>
    private const int MostHalvings = 7;

    /// <summary>How many corners and dashes a line has: what its strips are made of.</summary>
    /// <param name="path">Its path.</param>
    /// <param name="dash">Its dashes, or empty.</param>
    /// <param name="pages">What the pages show of the sheet, to count those of all pages together; or null to count them once.</param>
    /// <param name="widthPt">How wide the line is.</param>
    /// <param name="moved">How far beside its path it is drawn.</param>
    internal static double Pieces(
        ImmutableArray<IrPathSeg> path,
        ImmutableArray<double> dash,
        SheetWindows? pages = null,
        double widthPt = 0.0,
        (double X, double Y) moved = default)
    {
        double period = dash.IsDefaultOrEmpty ? 0.0 : dash.Sum();
        double perPoint = period > 0.0 ? dash.Length / (2.0 * period) : 0.0;
        double reach = widthPt / 2.0 * PointLimit;

        // A page has no more dashes of a side than fit across it, and one at its edge.
        double most = pages is null ? double.PositiveInfinity : 1.0 + (perPoint * (pages.LongestPt + (2.0 * reach)));
        double pieces = 0.0;
        foreach ((List<(double X, double Y)> points, bool closed) in Runs(path))
        {
            pieces += closed ? 0.0 : 1.0;
            for (int at = closed ? 0 : 1; at < points.Count; at++)
            {
                (double X, double Y) from = points[at == 0 ? points.Count - 1 : at - 1];
                (double X, double Y) to = points[at];
                int shown = pages is null ? 1 : Math.Max(1, pages.Count(new IrRect(
                    Math.Min(from.X, to.X) + moved.X - reach,
                    Math.Min(from.Y, to.Y) + moved.Y - reach,
                    Math.Abs(to.X - from.X) + (2.0 * reach),
                    Math.Abs(to.Y - from.Y) + (2.0 * reach))));
                pieces += shown * (1.0 + Math.Min(most, perPoint * Length(to.X - from.X, to.Y - from.Y)));
            }
        }

        return pieces;
    }

    /// <summary>What the strips of a compound line cover, under the nonzero rule.</summary>
    /// <param name="stroke">The line, in points: its path, its whole width, its dashes, its caps and its corners.</param>
    /// <param name="bands">The strips.</param>
    /// <param name="within">
    /// The part of the page that is wanted, or null for all of them: of a line that goes over many pages each page has its own.
    /// </param>
    /// <returns>The path; empty where the line has no length, or nothing of it is wanted.</returns>
    /// <remarks>
    /// Measured (FS-19 §5): a dash is cut out of the middle of the line first and then divided, so that the strips
    /// of one dash begin and end together. Corners on the outer side of a turn are concentric, each strip with its
    /// own; on the inner side the strips meet where their edges cross.
    /// </remarks>
    internal static ImmutableArray<IrPathSeg> Strips(
        IrStrokePathOp stroke, ImmutableArray<StrokeBand> bands, IrRect? within = null)
    {
        ImmutableArray<IrPathSeg>.Builder path = ImmutableArray.CreateBuilder<IrPathSeg>();

        // No strip, no point of a corner and no end reaches farther from the middle of the line than this.
        double reach = stroke.WidthPt / 2.0 * PointLimit;
        IrRect? area = within is { } wanted
            ? new IrRect(wanted.X - reach, wanted.Y - reach, wanted.W + (2.0 * reach), wanted.H + (2.0 * reach))
            : null;
        foreach ((List<(double X, double Y)> points, bool closed, bool returns) in RunsWithTheirEnds([.. stroke.Path]))
        {
            // Measured: the dashes of a compound line begin with the line that closes the path.
            List<(double X, double Y)> dashed = closed && !returns ? [points[^1], .. points.Take(points.Count - 1)] : points;
            if (Dashes(dashed, closed, stroke.Dash, area) is { } dashes)
            {
                foreach (List<(double X, double Y)> dash in dashes.Where(dash => Seen(dash, closed: false, area).Count > 0))
                {
                    Strip(path, dash, closed: false, stroke, bands);
                }

                continue;
            }

            foreach ((List<(double X, double Y)> part, bool whole) in Seen(points, closed, area))
            {
                Strip(path, part, whole, stroke, bands);
            }
        }

        return path.ToImmutable();
    }

    /// <summary>The parts of a run that an area shows, side by side: the run itself where it shows every side.</summary>
    private static List<(List<(double X, double Y)> Points, bool Closed)> Seen(
        List<(double X, double Y)> points, bool closed, IrRect? area)
    {
        int sides = closed ? points.Count : points.Count - 1;
        int unseen = -1;
        for (int side = 0; side < sides && unseen < 0 && area is { } within; side++)
        {
            unseen = Crosses(side, within) ? -1 : side;
        }

        if (unseen < 0)
        {
            return [(points, closed)];
        }

        // A closed run is gone round from a side that is not seen, an open one from its beginning.
        List<(List<(double X, double Y)> Points, bool Closed)> parts = [];
        List<(double X, double Y)>? part = null;
        for (int step = 0; step < sides; step++)
        {
            int side = closed ? (unseen + step) % sides : step;
            if (!Crosses(side, area!.Value))
            {
                part = null;
                continue;
            }

            if (part is null)
            {
                part = [points[side]];
                parts.Add((part, false));
            }

            part.Add(points[(side + 1) % points.Count]);
        }

        return parts;

        bool Crosses(int side, IrRect within)
        {
            (double X, double Y) one = points[side];
            (double X, double Y) other = points[(side + 1) % points.Count];
            return Math.Min(one.X, other.X) <= within.X + within.W && Math.Max(one.X, other.X) >= within.X
                && Math.Min(one.Y, other.Y) <= within.Y + within.H && Math.Max(one.Y, other.Y) >= within.Y;
        }
    }

    private static void Strip(
        ImmutableArray<IrPathSeg>.Builder path,
        List<(double X, double Y)> points,
        bool closed,
        IrStrokePathOp stroke,
        ImmutableArray<StrokeBand> bands)
    {
        double half = stroke.WidthPt / 2.0;
        if (Ways(points, closed) is not { Count: > 0 } ways)
        {
            return;
        }

        (double X, double Y) first = points[0];
        (double X, double Y) last = points[^1];
        if (!closed && stroke.Cap == IrLineCap.Square)
        {
            first = (first.X - (ways[0].X * half), first.Y - (ways[0].Y * half));
            last = (last.X + (ways[^1].X * half), last.Y + (ways[^1].Y * half));
        }

        foreach (StrokeBand band in bands)
        {
            List<(double X, double Y)> left = Beside(half - (band.From * stroke.WidthPt));
            List<(double X, double Y)> right = Beside(half - (band.To * stroke.WidthPt));
            right.Reverse();
            if (closed)
            {
                Close(path, left);
                Close(path, right);
            }
            else
            {
                left.AddRange(right);
                Close(path, left);
            }
        }

        // Measured: the round end of a compound line is one half disc over all its strips.
        if (!closed && stroke.Cap == IrLineCap.Round)
        {
            (double X, double Y) goes = ways[^1];
            (double X, double Y) came = ways[0];
            List<(double X, double Y)> end = [(last.X + (goes.Y * half), last.Y - (goes.X * half))];
            Arc(end, last, (goes.Y, -goes.X), (-goes.Y, goes.X), goes, half);
            Close(path, end);
            List<(double X, double Y)> start = [(first.X - (came.Y * half), first.Y + (came.X * half))];
            Arc(start, first, (-came.Y, came.X), (came.Y, -came.X), (-came.X, -came.Y), half);
            Close(path, start);
        }

        // The line moved to its left by a distance, or to its right by a negative one.
        List<(double X, double Y)> Beside(double by)
        {
            List<(double X, double Y)> beside = [];
            int corners = points.Count;
            for (int at = 0; at < corners; at++)
            {
                bool ends = !closed && (at == 0 || at == corners - 1);
                (double X, double Y) here = !ends ? points[at] : at == 0 ? first : last;
                (double X, double Y) goes = ways[Math.Min(at, ways.Count - 1)];
                if (ends)
                {
                    beside.Add((here.X + (goes.Y * by), here.Y - (goes.X * by)));
                    continue;
                }

                Corner(beside, here, ways[at == 0 ? ways.Count - 1 : at - 1], goes, by, stroke.Join);
            }

            return beside;
        }
    }

    /// <summary>The direction of every side of a run, or null where one of them has none.</summary>
    private static List<(double X, double Y)>? Ways(List<(double X, double Y)> points, bool closed)
    {
        int sides = closed ? points.Count : points.Count - 1;
        List<(double X, double Y)> ways = new(sides);
        for (int side = 0; side < sides; side++)
        {
            if (Direction(points[side], points[(side + 1) % points.Count]) is not { } way)
            {
                return null;
            }

            ways.Add(way);
        }

        return ways;
    }

    private static void Corner(
        List<(double X, double Y)> beside,
        (double X, double Y) at,
        (double X, double Y) came,
        (double X, double Y) goes,
        double by,
        IrLineJoin join)
    {
        double cross = (came.X * goes.Y) - (came.Y * goes.X);
        double cos = (came.X * goes.X) + (came.Y * goes.Y);
        bool outer = cross * by > 0.0;

        // Measured: on the inner side of a round corner sharper than 39 degrees, and of every cut one, each strip runs on
        // past the other; a corner that asks for a point is cut below 14.4 degrees.
        double most = join == IrLineJoin.Miter ? PointLimit : outer || join != IrLineJoin.Round ? 0.0 : InnerLimit;
        bool meets = cos > Straight || 2.0 <= most * most * (1.0 + cos);
        if (meets)
        {
            double reach = by / (1.0 + cos);
            beside.Add((at.X + ((came.Y + goes.Y) * reach), at.Y - ((came.X + goes.X) * reach)));
            return;
        }

        beside.Add((at.X + (came.Y * by), at.Y - (came.X * by)));
        if (outer && join == IrLineJoin.Round)
        {
            double side = Math.Sign(by);
            Arc(beside, at, (came.Y * side, -came.X * side), (goes.Y * side, -goes.X * side), came, Math.Abs(by));
            return;
        }

        beside.Add((at.X + (goes.Y * by), at.Y - (goes.X * by)));
    }

    /// <summary>Adds the corners of an arc behind its first one, by halving: arithmetic every platform agrees on.</summary>
    /// <param name="points">Where to.</param>
    /// <param name="centre">Its middle.</param>
    /// <param name="from">The direction it begins in, of length one.</param>
    /// <param name="to">The direction it ends in.</param>
    /// <param name="over">The direction it runs over where the two are opposite.</param>
    /// <param name="radius">Its radius.</param>
    /// <param name="depth">How often it has been halved.</param>
    private static void Arc(
        List<(double X, double Y)> points,
        (double X, double Y) centre,
        (double X, double Y) from,
        (double X, double Y) to,
        (double X, double Y) over,
        double radius,
        int depth = 0)
    {
        double x = from.X + to.X;
        double y = from.Y + to.Y;
        double length = Length(x, y);
        (double X, double Y) middle = length > 1e-9 ? (x / length, y / length) : over;

        // Half the sum of two directions is as long as the cosine of half the angle between them.
        if (depth < MostHalvings && radius * (1.0 - (length / 2.0)) > ArcTolerancePt)
        {
            Arc(points, centre, from, middle, middle, radius, depth + 1);
            Arc(points, centre, middle, to, middle, radius, depth + 1);
            return;
        }

        points.Add((centre.X + (to.X * radius), centre.Y + (to.Y * radius)));
    }

    private static void Close(ImmutableArray<IrPathSeg>.Builder path, List<(double X, double Y)> points)
    {
        for (int at = 0; at < points.Count; at++)
        {
            path.Add(new IrPathSeg(at == 0 ? 'M' : 'L', [points[at].X, points[at].Y]));
        }

        path.Add(new IrPathSeg('Z', []));
    }
}
