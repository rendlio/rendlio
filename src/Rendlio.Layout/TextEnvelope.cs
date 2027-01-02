using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// What a pair of paths makes of a block of text (FS-19 §7.7): the block's top lies on the one, its bottom on the other,
/// and every height between them on the straight line from a place on the one to the place as far along the other.
/// </summary>
internal sealed class TextEnvelope
{
    /// <summary>In how many parts a curve is looked at for the places where it goes over a corner.</summary>
    private const int PartsOfACurve = 8;

    /// <summary>How far a fitted curve may lie beside the bent side, in points.</summary>
    private const double FittedWithinPt = 0.02;

    /// <summary>How often a side is halved for that at the most.</summary>
    private const int MostHalvings = 6;

    /// <summary>After how many sides the clock is asked.</summary>
    private const int SidesBetweenLooks = 512;

    private readonly WarpPath _top;
    private readonly WarpPath _bottom;
    private readonly double[] _corners;
    private readonly bool _level;

    /// <summary>Binds the envelope to its paths.</summary>
    /// <param name="top">The upper one.</param>
    /// <param name="bottom">The lower one.</param>
    internal TextEnvelope(WarpPath top, WarpPath bottom)
    {
        _top = top;
        _bottom = bottom;
        _corners = [.. top.Corners.Concat(bottom.Corners).Distinct().Order()];

        // Between two straight lines as long as each other and side by side a straight line stays one.
        (double x, double y, _, _) = top.At(0.0);
        (double endX, double endY, _, _) = top.At(top.Length);
        (double lowX, double lowY, _, _) = bottom.At(0.0);
        (double lowEndX, double lowEndY, _, _) = bottom.At(bottom.Length);
        _level = top.IsStraight && bottom.IsStraight
            && Math.Abs(endX - x - (lowEndX - lowX)) + Math.Abs(endY - y - (lowEndY - lowY)) < 1e-9 * Length;
    }

    /// <summary>How long its paths are on the average.</summary>
    internal double Length => (_top.Length + _bottom.Length) / 2.0;

    /// <summary>Bends an outline.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="toShares">What takes its points to shares of the way along the paths and from the upper to the lower one.</param>
    /// <param name="governor">The run's governor, whose clock runs on, or null.</param>
    /// <returns>The bent outline, in the space of the paths: curves that lie on the bent sides.</returns>
    internal ImmutableArray<IrPathSeg> Bend(
        ImmutableArray<IrPathSeg> outline, ShapeTransform toShares, ResourceGovernor? governor)
    {
        ImmutableArray<IrPathSeg>.Builder bent = ImmutableArray.CreateBuilder<IrPathSeg>(outline.Length);
        (double U, double V) start = default;
        (double U, double V) pen = default;
        for (int at = 0; at < outline.Length; at++)
        {
            if (at % SidesBetweenLooks == 0)
            {
                governor?.Checkpoint(PipelineStage.Layout);
            }

            double[] args = outline[at].Args;
            switch (outline[at].Cmd)
            {
                case 'M':
                    start = pen = toShares.Apply(args[0], args[1]);
                    (double x, double y) = Mapped(pen);
                    bent.Add(new IrPathSeg('M', [x, y]));
                    break;

                case 'L':
                    Side(toShares.Apply(args[0], args[1]));
                    break;

                case 'C':
                    var curve = new Curve(
                        pen,
                        toShares.Apply(args[0], args[1]),
                        toShares.Apply(args[2], args[3]),
                        toShares.Apply(args[4], args[5]));
                    Bend(bent, curve);
                    pen = curve.To;
                    break;

                default:
                    if (Math.Abs(pen.U - start.U) + Math.Abs(pen.V - start.V) > 1e-9)
                    {
                        Side(start);
                    }

                    bent.Add(outline[at]);
                    pen = start;
                    break;
            }
        }

        return bent.ToImmutable();

        void Side((double U, double V) to)
        {
            if (_level || pen.U == to.U)
            {
                (double x, double y) = Mapped(to);
                bent.Add(new IrPathSeg('L', [x, y]));
            }
            else
            {
                Bend(bent, new Curve(pen, Between(pen, to, 1.0 / 3.0), Between(pen, to, 2.0 / 3.0), to));
            }

            pen = to;
        }
    }

    private (double X, double Y) Mapped((double U, double V) point)
    {
        (double x, double y, _, _) = _top.At(point.U * _top.Length);
        (double lowX, double lowY, _, _) = _bottom.At(point.U * _bottom.Length);
        return (x + ((lowX - x) * point.V), y + ((lowY - y) * point.V));
    }

    /// <summary>Bends a curve, piece by piece between the corners of the paths.</summary>
    private void Bend(ImmutableArray<IrPathSeg>.Builder bent, Curve curve)
    {
        double from = 0.0;
        (double X, double Y) pen = Mapped(curve.From);
        foreach (double cut in Cuts(curve).Order())
        {
            (double X, double Y) corner = Mapped(curve.At(cut));
            Piece(bent, curve, from, cut, pen, corner, MostHalvings);
            (from, pen) = (cut, corner);
        }

        Piece(bent, curve, from, 1.0, pen, Mapped(curve.To), MostHalvings);
    }

    /// <summary>
    /// One curve for a piece, through four of its bent places. Where it lies beside one of three others, the piece is halved.
    /// </summary>
    private void Piece(
        ImmutableArray<IrPathSeg>.Builder bent,
        Curve curve,
        double from,
        double to,
        (double X, double Y) start,
        (double X, double Y) end,
        int halvings)
    {
        (double X, double Y) third = Place(1.0 / 3.0);
        (double X, double Y) next = Place(2.0 / 3.0);
        var fitted = new Curve(
            start,
            (First(start.X, third.X, next.X, end.X), First(start.Y, third.Y, next.Y, end.Y)),
            (First(end.X, next.X, third.X, start.X), First(end.Y, next.Y, third.Y, start.Y)),
            end);
        (double X, double Y) half = Place(0.5);
        if (halvings > 0
            && (IsOff(half, 0.5) || IsOff(Place(1.0 / 6.0), 1.0 / 6.0) || IsOff(Place(5.0 / 6.0), 5.0 / 6.0)))
        {
            double middle = (from + to) / 2.0;
            Piece(bent, curve, from, middle, start, half, halvings - 1);
            Piece(bent, curve, middle, to, half, end, halvings - 1);
            return;
        }

        bent.Add(new IrPathSeg('C', [fitted.One.X, fitted.One.Y, fitted.Two.X, fitted.Two.Y, end.X, end.Y]));

        (double X, double Y) Place(double share) => Mapped(curve.At(from + ((to - from) * share)));

        bool IsOff((double X, double Y) place, double share)
        {
            (double x, double y) = fitted.At(share);
            return Math.Abs(x - place.X) + Math.Abs(y - place.Y) > FittedWithinPt;
        }

        // The first control point of the curve that goes through four places at no, one, two and three thirds of its way.
        static double First(double at, double third, double next, double end) =>
            ((-5.0 * at) + (18.0 * third) - (9.0 * next) + (2.0 * end)) / 6.0;
    }

    /// <summary>Where a curve goes over the corners of the paths.</summary>
    private List<double> Cuts(Curve curve)
    {
        List<double> cuts = [];
        foreach (double corner in _corners)
        {
            for (int part = 0; part < PartsOfACurve; part++)
            {
                double low = (double)part / PartsOfACurve;
                double high = (part + 1.0) / PartsOfACurve;
                bool before = curve.At(low).X < corner;
                if (before == curve.At(high).X < corner)
                {
                    continue;
                }

                for (int halving = 0; halving < 40; halving++)
                {
                    double middle = (low + high) / 2.0;
                    (low, high) = curve.At(middle).X < corner == before ? (middle, high) : (low, middle);
                }

                cuts.Add(high);
            }
        }

        return cuts;
    }

    private static (double U, double V) Between((double U, double V) from, (double U, double V) to, double share) =>
        (from.U + ((to.U - from.U) * share), from.V + ((to.V - from.V) * share));

    /// <summary>A curve, in any space.</summary>
    private readonly record struct Curve(
        (double X, double Y) From, (double X, double Y) One, (double X, double Y) Two, (double X, double Y) To)
    {
        /// <summary>A place on it.</summary>
        /// <param name="t">How far along it.</param>
        internal (double X, double Y) At(double t)
        {
            double rest = 1.0 - t;
            double one = 3.0 * rest * rest * t;
            double two = 3.0 * rest * t * t;
            double to = t * t * t;
            rest = rest * rest * rest;
            return (
                (rest * From.X) + (one * One.X) + (two * Two.X) + (to * To.X),
                (rest * From.Y) + (one * One.Y) + (two * Two.Y) + (to * To.Y));
        }
    }
}
