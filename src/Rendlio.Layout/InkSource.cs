using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What an outline is painted with where that is no single colour: a picture, a pattern or a gradient.</summary>
internal abstract class InkSource
{
    /// <summary>Whether it has a size on the sheet.</summary>
    internal abstract bool IsDrawn { get; }

    /// <summary>How many pixels of its own lie on a point, on the axis that has more, or 0 where it has none.</summary>
    internal abstract double PerPoint { get; }

    /// <summary>A corner of one of its pixels on the sheet, where they lie upright there.</summary>
    internal virtual (double X, double Y)? Corner => null;

    /// <summary>The same as a target sees it whose pixels are larger than its own.</summary>
    /// <param name="perPoint">The target's pixels on a point.</param>
    /// <returns>This source where nothing has to be put together.</returns>
    internal virtual InkSource For(double perPoint) => this;

    /// <summary>The same elsewhere on the sheet.</summary>
    /// <param name="by">What takes the sheet to itself.</param>
    internal abstract InkSource Moved(ShapeTransform by);

    /// <summary>Writes down everything its colours follow from (<see cref="FrameLook"/>).</summary>
    /// <param name="to">Where to.</param>
    /// <returns>Whether it can: two gradients are never taken for the same.</returns>
    internal virtual bool Describe(BinaryWriter to) => false;

    /// <summary>The colour of one target pixel, multiplied by its alpha.</summary>
    /// <param name="x">The sheet abscissa of the pixel's middle.</param>
    /// <param name="y">Its ordinate.</param>
    /// <param name="side">The pixel's side in points.</param>
    /// <returns>Red, green and blue from 0 to 255 times the alpha, and the alpha from 0 to 1.</returns>
    internal abstract (float R, float G, float B, float A) At(double x, double y, double side);
}

/// <summary>
/// A gradient asked for its colour at any place (FS-19 §4): what <see cref="GradientBands"/> cuts into flat bands,
/// without the bands. It paints what they cannot, because the page shows through the line between two of them: a
/// colour with an alpha, circles, contours of an outline, and a tile that is laid again.
/// </summary>
internal sealed class GradientField : InkSource
{
    /// <summary>How many steps the colours from the first stop to the last are kept in.</summary>
    private const int Steps = 1024;

    // Four numbers a step: red, green and blue times the alpha, and the alpha.
    private readonly float[] _ramp;
    private readonly Func<double, double, double> _position;
    private readonly IrRect _bounds;
    private readonly ShapeTransform _toSheet;
    private readonly ShapeTransform? _fromSheet;

    private GradientField(float[] ramp, Func<double, double, double> position, IrRect bounds, ShapeTransform toSheet)
    {
        _ramp = ramp;
        _position = position;
        _bounds = bounds;
        _toSheet = toSheet;
        _fromSheet = toSheet.Inverse();
    }

    /// <summary>The field of one gradient.</summary>
    /// <param name="gradient">Its stops and its layout.</param>
    /// <param name="bounds">What is painted, in the gradient's own frame: no place outside it is asked for.</param>
    /// <param name="tile">The rectangle it is laid over, which has an area.</param>
    /// <param name="toSheet">What takes that frame to the sheet.</param>
    /// <returns>The field.</returns>
    internal static GradientField Of(BandedGradient gradient, IrRect bounds, IrRect tile, ShapeTransform toSheet)
    {
        float[] ramp = new float[(Steps + 1) * 4];
        int at = 0;
        foreach (Rgba colour in GradientBands.Ramp(gradient.Stops, Steps))
        {
            float alpha = colour.A / 255.0f;
            ramp[at++] = colour.R * alpha;
            ramp[at++] = colour.G * alpha;
            ramp[at++] = colour.B * alpha;
            ramp[at++] = alpha;
        }

        return new GradientField(ramp, Position(gradient.Layout, bounds, tile), bounds, toSheet);
    }

    /// <inheritdoc/>
    internal override bool IsDrawn => _fromSheet is not null;

    /// <inheritdoc/>
    internal override double PerPoint => 0.0;

    /// <inheritdoc/>
    internal override InkSource Moved(ShapeTransform by) =>
        new GradientField(_ramp, _position, _bounds, ShapeTransform.Compose(by, _toSheet));

    /// <inheritdoc/>
    internal override (float R, float G, float B, float A) At(double x, double y, double side)
    {
        (double u, double v) = _fromSheet!.Value.Apply(x, y);
        if (!double.IsFinite(u) || !double.IsFinite(v))
        {
            return default;
        }

        double along = _position(
            Math.Clamp(u, _bounds.X, _bounds.X + _bounds.W),
            Math.Clamp(v, _bounds.Y, _bounds.Y + _bounds.H));
        int at = along > 0.0 ? (int)((Math.Min(along, 1.0) * Steps) + 0.5) * 4 : 0;
        return (_ramp[at], _ramp[at + 1], _ramp[at + 2], _ramp[at + 3]);
    }

    /// <summary>Where on the way from the first colour to the last a place lies.</summary>
    private static Func<double, double, double> Position(GradientBandLayout layout, IrRect bounds, IrRect tile)
    {
        switch (layout)
        {
            case GradientBandLayout.Linear linear:
                (double dx, double dy, double first, double span) = GradientBands.Along(linear, tile);
                return (x, y) =>
                {
                    // Beyond the tile the colours run back again, and so on: Excel mirrors it (measured).
                    double along = ((dx * x) + (dy * y) - first) / span;
                    double turns = Math.Floor(along / 2.0);
                    return 1.0 - Math.Abs(1.0 - (along - (2.0 * turns)));
                };

            case GradientBandLayout.Circular:
                double middleX = tile.X + (tile.W / 2.0);
                double middleY = tile.Y + (tile.H / 2.0);
                double radius = Math.Sqrt((tile.W * tile.W) + (tile.H * tile.H)) / 2.0;
                return (x, y) => Math.Sqrt(((x - middleX) * (x - middleX)) + ((y - middleY) * (y - middleY))) / radius;

            case GradientBandLayout.Concentric concentric:
                IrRect focus = concentric.Focus.Of(tile) ?? tile;
                double focusX = focus.X + (focus.W / 2.0);
                double focusY = focus.Y + (focus.H / 2.0);
                return (x, y) => Math.Max(
                    Away(Within(x, tile.X, tile.W), focusX, tile.X, tile.W),
                    Away(Within(y, tile.Y, tile.H), focusY, tile.Y, tile.H));

            case GradientBandLayout.Contoured contoured:
                OutlineRays? rays = null;
                return (x, y) =>
                    (rays ??= new OutlineRays(contoured.Outline, contoured.X, contoured.Y)).Share(x - contoured.X, y - contoured.Y);

            default:
                throw new ArgumentOutOfRangeException(nameof(layout), layout, "FS-19 §4 has no rule for this gradient.");
        }

        // The tile beside itself (measured). Its edges belong to it: what is painted ends on one.
        static double Within(double at, double from, double length) =>
            at >= from && at <= from + length ? at : at - (Math.Floor((at - from) / length) * length);

        static double Away(double at, double focus, double from, double length)
        {
            double reach = at < focus ? focus - from : from + length - focus;
            return reach > 0.0 ? Math.Abs(at - focus) / reach : 0.0;
        }
    }
}

/// <summary>
/// An outline seen from a point inside it: of every place, how far on the way from the point to the outline it lies.
/// </summary>
internal sealed class OutlineRays
{
    /// <summary>The directions a whole turn is divided into.</summary>
    private const int Directions = 4096;

    // For each direction the side of the outline that is met last, as what a place's distance is multiplied by.
    private readonly (double X, double Y)[] _sides = new (double, double)[Directions];

    /// <summary>Looks at an outline.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="x">The abscissa of the point.</param>
    /// <param name="y">Its ordinate.</param>
    internal OutlineRays(ImmutableArray<ImmutableArray<(double X, double Y)>> outline, double x, double y)
    {
        double[] reach = new double[Directions];
        foreach (ImmutableArray<(double X, double Y)> run in outline)
        {
            (double X, double Y) from = (run[^1].X - x, run[^1].Y - y);
            foreach ((double cornerX, double cornerY) in run)
            {
                (double X, double Y) to = (cornerX - x, cornerY - y);
                Side(from, to, reach);
                from = to;
            }
        }
    }

    /// <summary>How far on the way to the outline a place lies: 0 at the point, 1 on the outline and beyond it.</summary>
    /// <param name="x">Its distance from the point to the right.</param>
    /// <param name="y">Its distance downwards.</param>
    /// <returns>The share.</returns>
    internal double Share(double x, double y)
    {
        if (x == 0.0 && y == 0.0)
        {
            return 0.0;
        }

        (double sideX, double sideY) = _sides[(int)(Turn(x, y) * Directions / 4.0) % Directions];
        return sideX == 0.0 && sideY == 0.0 ? 1.0 : Math.Clamp((sideX * x) + (sideY * y), 0.0, 1.0);
    }

    private void Side((double X, double Y) from, (double X, double Y) to, double[] reach)
    {
        double cross = (from.X * to.Y) - (from.Y * to.X);
        if (cross == 0.0 || !double.IsFinite(cross))
        {
            // It points at the place it is seen from.
            return;
        }

        // The line through the two is where this is 1.
        (double X, double Y) line = ((to.Y - from.Y) / cross, (from.X - to.X) / cross);
        ((double X, double Y) first, (double X, double Y) last) = cross > 0.0 ? (from, to) : (to, from);
        double begins = Turn(first.X, first.Y) * Directions / 4.0;
        double ends = Turn(last.X, last.Y) * Directions / 4.0;
        if (ends < begins)
        {
            ends += Directions;
        }

        for (int at = (int)Math.Floor(begins); at <= (int)Math.Floor(ends); at++)
        {
            // The direction's own middle, or the end of the side that lies in it.
            (double x, double y) = Towards(Math.Clamp(at + 0.5, begins, ends));
            double away = 1.0 / ((line.X * x) + (line.Y * y));
            if (away > reach[at % Directions])
            {
                reach[at % Directions] = away;
                _sides[at % Directions] = line;
            }
        }
    }

    /// <summary>
    /// A direction as a number from 0 to 4 that grows with its turn, without a function whose last digit a platform
    /// is free to choose.
    /// </summary>
    private static double Turn(double x, double y)
    {
        double sum = Math.Abs(x) + Math.Abs(y);
        return y >= 0.0
            ? x > 0.0 ? y / sum : 1.0 - (x / sum)
            : x < 0.0 ? 2.0 - (y / sum) : 3.0 + (x / sum);
    }

    private static (double X, double Y) Towards(double direction)
    {
        double turn = direction % Directions * 4.0 / Directions;
        double part = turn - Math.Floor(turn);
        return (int)turn switch
        {
            0 => (1.0 - part, part),
            1 => (-part, 1.0 - part),
            2 => (part - 1.0, -part),
            _ => (part, part - 1.0),
        };
    }
}
