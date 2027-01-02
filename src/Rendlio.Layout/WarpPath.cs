using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>A path that warped text follows, by the way along it (FS-19 §7.7).</summary>
internal sealed class WarpPath
{
    /// <summary>How many steps a curve is measured in: the longest chord on a page lies a fiftieth of a point from it.</summary>
    private const int StepsOnACurve = 128;

    /// <summary>The cosine of the turn from which on a joint is a corner.</summary>
    private const double Corner = 0.9999;

    private readonly List<Step> _steps;

    private WarpPath(List<Step> steps)
    {
        _steps = steps;
    }

    /// <summary>How long it is, in points.</summary>
    internal double Length => _steps[^1].At;

    /// <summary>Whether it is one straight line.</summary>
    internal bool IsStraight => _steps.Count == 2;

    /// <summary>The places where it has a corner, as shares of its length.</summary>
    internal IEnumerable<double> Corners => _steps.Zip(_steps.Skip(1))
        .Where(static pair => pair.Second.At == pair.First.At
            && (pair.First.WayX * pair.Second.WayX) + (pair.First.WayY * pair.Second.WayY) < Corner)
        .Select(pair => pair.First.At / Length);

    /// <summary>Measures a path of one run.</summary>
    /// <param name="path">The path.</param>
    /// <returns>It, or null for one without a length.</returns>
    internal static WarpPath? Of(ImmutableArray<IrPathSeg> path)
    {
        List<Step> steps = [];
        (double X, double Y) pen = default;
        foreach (IrPathSeg segment in path)
        {
            double[] to = segment.Args;
            switch (segment.Cmd)
            {
                case 'M':
                    pen = (to[0], to[1]);
                    break;

                case 'L':
                    Add(steps, pen.X, pen.Y, to[0] - pen.X, to[1] - pen.Y);
                    Add(steps, to[0], to[1], to[0] - pen.X, to[1] - pen.Y);
                    pen = (to[0], to[1]);
                    break;

                case 'C':
                    for (int step = 0; step <= StepsOnACurve; step++)
                    {
                        double t = (double)step / StepsOnACurve;
                        (double x, double wayX) = OnCurve(pen.X, to[0], to[2], to[4], t);
                        (double y, double wayY) = OnCurve(pen.Y, to[1], to[3], to[5], t);
                        Add(steps, x, y, wayX, wayY);
                    }

                    pen = (to[4], to[5]);
                    break;

                default:
                    break;
            }
        }

        return steps.Count > 1 && steps[^1].At > 0.0 ? new WarpPath(steps) : null;
    }

    /// <summary>A place on it, and the direction there.</summary>
    /// <param name="distance">How far along, in points; before its beginning and behind its end it stays there.</param>
    internal (double X, double Y, double WayX, double WayY) At(double distance)
    {
        int after = 1;
        int last = _steps.Count - 1;
        while (after < last)
        {
            int middle = (after + last) / 2;
            (after, last) = _steps[middle].At < distance ? (middle + 1, last) : (after, middle);
        }

        Step one = _steps[after - 1];
        Step other = _steps[after];
        double share = other.At > one.At ? Math.Clamp((distance - one.At) / (other.At - one.At), 0.0, 1.0) : 1.0;
        double wayX = Between(one.WayX, other.WayX, share);
        double wayY = Between(one.WayY, other.WayY, share);
        double length = Math.Sqrt((wayX * wayX) + (wayY * wayY));
        (wayX, wayY) = length > 0.0 ? (wayX / length, wayY / length) : (one.WayX, one.WayY);
        return (Between(one.X, other.X, share), Between(one.Y, other.Y, share), wayX, wayY);
    }

    /// <summary>The path beside it, everywhere as far away.</summary>
    /// <param name="above">How far to the left of its direction, which is above a path that runs to the right.</param>
    internal WarpPath Beside(double above)
    {
        List<Step> steps = new(_steps.Count);
        foreach (Step step in _steps)
        {
            Add(steps, step.X + (above * step.WayY), step.Y - (above * step.WayX), step.WayX, step.WayY);
        }

        return new WarpPath(steps);
    }

    /// <summary>One more step. A place where a curve stands still has no direction, and is the place before it.</summary>
    private static void Add(List<Step> steps, double x, double y, double wayX, double wayY)
    {
        double length = Math.Sqrt((wayX * wayX) + (wayY * wayY));
        if (length > 0.0)
        {
            double at = 0.0;
            if (steps.Count > 0)
            {
                Step before = steps[^1];
                at = before.At + Math.Sqrt(((x - before.X) * (x - before.X)) + ((y - before.Y) * (y - before.Y)));
            }

            steps.Add(new Step(x, y, wayX / length, wayY / length, at));
        }
    }

    /// <summary>One coordinate of a curve, and how it goes on there.</summary>
    private static (double At, double Way) OnCurve(double from, double one, double two, double to, double t)
    {
        double rest = 1.0 - t;
        return (
            (rest * rest * rest * from) + (3.0 * rest * rest * t * one) + (3.0 * rest * t * t * two) + (t * t * t * to),
            (rest * rest * (one - from)) + (2.0 * rest * t * (two - one)) + (t * t * (to - two)));
    }

    private static double Between(double from, double to, double share) => from + ((to - from) * share);

    /// <summary>A place, its direction, and how far along the path it is.</summary>
    private readonly record struct Step(double X, double Y, double WayX, double WayY, double At);
}
