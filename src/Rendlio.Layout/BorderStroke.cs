using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one border style looks like on paper at one print scale (FS-03 §9.2): the lines, their dashes, and
/// the slant of <c>slantDashDot</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Measured, every number of it.</b> Read off Excel's own PDF of <c>tools/oracle-probe/fs03-borders.py</c>
/// at nine scales from 10 to 200 %. A border is a whole number of printer pixels: eight for each step of the
/// style's weight, times the scale, rounded. The dashes are rounded the same way, each length by itself.
/// </para>
/// <para>
/// <b>A dash belongs to the page and not to the line.</b> The pattern begins at the top left corner of the
/// paper and every line shows the part of it that it covers, so the dashes of two cells that follow one
/// another go on without a joint. <see cref="Draw"/> writes what is left of the pattern at the line's
/// beginning as lines of their own, because a dash array of the IR begins with its first dash.
/// </para>
/// </remarks>
internal sealed class BorderStroke
{
    /// <summary>One pixel of the printer Excel lays a PDF out for, 1/600 inch.</summary>
    internal const double PrinterPixelPt = 0.12;

    /// <summary>The printer pixels of one step of a border's weight at 100 %.</summary>
    private const int PixelsPerWeight = 8;

    private readonly ImmutableArray<double> _dash;
    private readonly double _phasePt;
    private readonly bool _slanted;

    private BorderStroke(double linePt, double offsetPt, ImmutableArray<double> dash, double phasePt, bool slanted)
    {
        LinePt = linePt;
        OffsetPt = offsetPt;
        _dash = dash;
        _phasePt = phasePt;
        _slanted = slanted;
    }

    /// <summary>How wide one line of the border is.</summary>
    internal double LinePt { get; }

    /// <summary>How far each line of <c>double</c> is from the edge; 0 for a border of one line.</summary>
    internal double OffsetPt { get; }

    /// <summary>How far the border reaches to each side of its edge.</summary>
    internal double HalfPt => OffsetPt + (LinePt / 2.0);

    /// <summary>Whether the border is the two lines of <c>double</c>.</summary>
    internal bool IsDouble => OffsetPt > 0.0;

    /// <summary>The stroke of a style.</summary>
    /// <param name="style">The style; never <see cref="BorderStyle.None"/>, which draws nothing.</param>
    /// <param name="scale">The print scale, 1 for 100 %.</param>
    /// <returns>The stroke.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> draws nothing or is not one of FS-01 §6.6's fourteen.</exception>
    internal static BorderStroke Of(BorderStyle style, double scale)
    {
        int weight = BorderPrecedence.WeightPx(style);
        ArgumentOutOfRangeException.ThrowIfZero(weight, nameof(style));

        // Lengths are counted in the steps a thin line is wide.
        int one = Pixels(1, scale);
        int width = Pixels(weight, scale);
        return style switch
        {
            // One pixel at every scale, and never dashed.
            BorderStyle.Hair => new BorderStroke(PrinterPixelPt, 0.0, [], 0.0, slanted: false),
            BorderStyle.Double => new BorderStroke(
                Points(one), Points(Math.Max(width - one, 1)) / 2.0, [], 0.0, slanted: false),

            // At 100 %, and only there, Excel writes these two as a pattern of eight by eight pixels.
            BorderStyle.Dotted when scale == 1.0 => Dashed(width, [one / 2, one / 2]),
            BorderStyle.Dashed when scale == 1.0 => Dashed(width, [Pixels(3, scale), one], one / 2),

            BorderStyle.Dotted => Dashed(width, [one, one]),
            BorderStyle.Dashed => Dashed(width, OnOff(3, 4, scale)),
            BorderStyle.MediumDashed => Dashed(width, OnOff(9, 12, scale)),
            BorderStyle.DashDot or BorderStyle.MediumDashDot => Dashed(width, DashDots(1, scale)),
            BorderStyle.DashDotDot or BorderStyle.MediumDashDotDot => Dashed(width, DashDots(2, scale)),
            BorderStyle.SlantDashDot => Dashed(width, DashDots(1, scale), slanted: true),
            _ => new BorderStroke(Points(width), 0.0, [], 0.0, slanted: false),
        };
    }

    /// <summary>The stroke of a style on a side that leans (§9.3).</summary>
    /// <param name="style">The style; never <see cref="BorderStyle.None"/>.</param>
    /// <param name="scale">The print scale, 1 for 100 %.</param>
    /// <param name="stretch">How much longer the side is than its row is high.</param>
    /// <returns>The stroke.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> draws nothing.</exception>
    /// <remarks>
    /// Excel draws such a side otherwise than an upright one (measured, all styles at 29 scales and at three angles): its
    /// width is a whole number of thin lines of 100 %, the nearest one at the scale of the page, and where that is none, as
    /// for <c>thin</c> below 50 %, it is a hair line. The lines of <c>double</c>, of <c>dotted</c> and of <c>dashed</c> are as wide as
    /// <c>thin</c>, and the two of <c>double</c> keep their distance. The dashes are those of an upright side, drawn out with it;
    /// only those of <c>dashed</c> keep their length.
    /// </remarks>
    internal static BorderStroke Leaning(BorderStyle style, double scale, double stretch)
    {
        int weight = BorderPrecedence.WeightPx(style);
        ArgumentOutOfRangeException.ThrowIfZero(weight, nameof(style));

        double line = Width(weight);
        double thin = Width(1);
        double step = Points(Pixels(1, scale)) * stretch;
        BorderStroke upright = Of(style, scale);
        return style switch
        {
            BorderStyle.Hair => upright,
            BorderStyle.Thin or BorderStyle.Medium or BorderStyle.Thick => new BorderStroke(line, 0.0, [], 0.0, slanted: false),
            BorderStyle.Double => new BorderStroke(thin, Points(PixelsPerWeight), [], 0.0, slanted: false),
            BorderStyle.Dotted => new BorderStroke(thin, 0.0, [step, step], 0.0, slanted: false),
            BorderStyle.Dashed => new BorderStroke(thin, 0.0, [.. OnOff(3, 4, scale).Select(Points)], 0.0, slanted: false),
            _ => new BorderStroke(upright.LinePt, 0.0, [.. upright._dash.Select(length => length * stretch)], 0.0, upright._slanted),
        };

        double Width(int lines) => Points(Math.Max(1, PixelsPerWeight * (int)Math.Round(lines * scale, MidpointRounding.AwayFromZero)));
    }

    /// <summary>Draws the border along a track.</summary>
    /// <param name="into">The ops, in paint order.</param>
    /// <param name="track">The line the border is centred on.</param>
    /// <param name="reach">
    /// Where a line of the border begins and ends, asked once for each line with the side of the track it
    /// is on: 0, or −1 and 1 for <c>double</c>.
    /// </param>
    /// <param name="rgba">The colour.</param>
    internal void Draw(List<IrOp> into, BorderTrack track, Func<int, (double From, double To)> reach, uint rgba)
    {
        ReadOnlySpan<int> sides = IsDouble ? [-1, 1] : [0];
        foreach (int side in sides)
        {
            (double from, double to) = reach(side);
            if (_slanted)
            {
                Slanted(into, track, from, to, rgba);
                continue;
            }

            double across = side * OffsetPt;
            foreach ((double start, double end, IReadOnlyList<double>? dash) in Pieces(from, to, track.Diagonal ? 0.0 : _phasePt))
            {
                (double x1, double y1) = track.At(start, across);
                (double x2, double y2) = track.At(end, across);
                into.Add(new IrLineOp(x1, y1, x2, y2, rgba, LinePt, dash));
            }
        }
    }

    /// <summary>The line in pieces: the rest of the pattern that began before it, then the pattern itself.</summary>
    private IEnumerable<(double From, double To, IReadOnlyList<double>? Dash)> Pieces(double from, double to, double phase)
    {
        if (_dash.IsEmpty)
        {
            yield return (from, to, null);
            yield break;
        }

        double period = _dash.Sum();
        double first = phase + (Math.Ceiling((from - phase - LayoutConstants.Eps) / period) * period);
        double at = first - period;
        for (int dash = 0; dash < _dash.Length; dash += 2)
        {
            double start = Math.Max(at, from);
            double end = Math.Min(at + _dash[dash], to);
            if (end - start > LayoutConstants.Eps)
            {
                yield return (start, end, null);
            }

            at += _dash[dash] + _dash[dash + 1];
        }

        if (to - first > LayoutConstants.Eps)
        {
            yield return (first, to, _dash);
        }
    }

    /// <summary>
    /// The dashes of <c>slantDashDot</c>: parallelograms whose far side is as much further along the line as
    /// the line is wide, cut off square where the line ends.
    /// </summary>
    private void Slanted(List<IrOp> into, BorderTrack track, double from, double to, uint rgba)
    {
        ImmutableArray<HalfPlane> line = [new HalfPlane(1.0, 0.0, from), new HalfPlane(-1.0, 0.0, -to)];
        double half = LinePt / 2.0;
        double period = _dash.Sum();
        List<IrPathSeg> path = [];
        double at = Math.Floor((from - LinePt) / period) * period;
        while (at < to)
        {
            for (int dash = 0; dash < _dash.Length; dash += 2)
            {
                double end = at + _dash[dash];
                ImmutableArray<(double Along, double Across)> leaning =
                    [(at, half), (end, half), (end + LinePt, -half), (at + LinePt, -half)];
                char command = 'M';
                foreach ((double along, double across) in
                    at >= from - LayoutConstants.Eps && end + LinePt <= to ? leaning : PolygonClip.Clip(leaning, line))
                {
                    (double x, double y) = track.At(along, across);
                    path.Add(new IrPathSeg(command, [x, y]));
                    command = 'L';
                }

                if (command == 'L')
                {
                    path.Add(new IrPathSeg('Z', []));
                }

                at = end + _dash[dash + 1];
            }
        }

        if (path.Count > 0)
        {
            into.Add(new IrFillPathOp(path, rgba, IrFillRule.Nonzero));
        }
    }

    private static BorderStroke Dashed(int width, int[] dash, int phase = 0, bool slanted = false) =>
        new(Points(width), 0.0, [.. dash.Select(Points)], Points(phase), slanted);

    /// <summary>A dash and the gap that makes the two of them a rounded length together.</summary>
    private static int[] OnOff(int on, int period, double scale) =>
        [Pixels(on, scale), Math.Max(Pixels(period, scale) - Pixels(on, scale), 1)];

    /// <summary>One long dash and one or two short ones, a short one's length apart.</summary>
    private static int[] DashDots(int dots, double scale) =>
        [Pixels(9, scale), .. Enumerable.Repeat(Pixels(3, scale), (2 * dots) + 1)];

    private static int Pixels(int steps, double scale) =>
        Math.Max((int)Math.Round(PixelsPerWeight * steps * scale, MidpointRounding.AwayFromZero), 1);

    private static double Points(int pixels) => pixels * 12 / 100.0;
}

/// <summary>
/// The line a border runs along: a point of it is a length <c>along</c> it, and <c>across</c> how far beside it.
/// </summary>
/// <param name="X">Where <c>along</c> is 0.</param>
/// <param name="Y">The same.</param>
/// <param name="AlongX">The direction of the line, one point long.</param>
/// <param name="AlongY">The same.</param>
/// <param name="AcrossX">The direction beside the line, one point long.</param>
/// <param name="AcrossY">The same.</param>
/// <param name="Diagonal">Whether the line is a cell's diagonal or a side that leans, whose dashes begin where it does.</param>
internal readonly record struct BorderTrack(
    double X,
    double Y,
    double AlongX,
    double AlongY,
    double AcrossX,
    double AcrossY,
    bool Diagonal = false)
{
    /// <summary>A horizontal edge. <c>Along</c> is the page's own x, and <c>across</c> goes down.</summary>
    /// <param name="y">Where the edge is.</param>
    /// <returns>The track.</returns>
    internal static BorderTrack Horizontal(double y) => new(0.0, y, 1.0, 0.0, 0.0, 1.0);

    /// <summary>A vertical edge. <c>Along</c> is the page's own y, and <c>across</c> goes to the right.</summary>
    /// <param name="x">Where the edge is.</param>
    /// <returns>The track.</returns>
    internal static BorderTrack Vertical(double x) => new(x, 0.0, 0.0, 1.0, 1.0, 0.0);

    /// <summary>
    /// A diagonal, from its left end to its right one, or a side that leans, from its top to its foot; <c>across</c> is the
    /// side below a diagonal.
    /// </summary>
    /// <param name="x1">Where it begins.</param>
    /// <param name="y1">The same.</param>
    /// <param name="x2">Where it ends.</param>
    /// <param name="y2">The same.</param>
    /// <param name="lengthPt">How long it is.</param>
    /// <returns>The track.</returns>
    internal static BorderTrack Between(double x1, double y1, double x2, double y2, out double lengthPt)
    {
        lengthPt = Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((y2 - y1) * (y2 - y1)));
        double alongX = (x2 - x1) / lengthPt;
        double alongY = (y2 - y1) / lengthPt;
        return new BorderTrack(x1, y1, alongX, alongY, -alongY, alongX, Diagonal: true);
    }

    /// <summary>A point beside the line.</summary>
    /// <param name="along">How far along it.</param>
    /// <param name="across">How far beside it.</param>
    /// <returns>The point on the page.</returns>
    internal (double X, double Y) At(double along, double across) =>
        (X + (along * AlongX) + (across * AcrossX), Y + (along * AlongY) + (across * AcrossY));
}
