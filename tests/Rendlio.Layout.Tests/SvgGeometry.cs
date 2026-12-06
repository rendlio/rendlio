using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Reads an emitted <c>IrPathSeg</c> list back as geometry, so the FS-01 §2.1.1 suites can hold the
/// translator to a curve rather than to a list of numbers.
/// </summary>
/// <remarks>
/// Written from the definition of a cubic Bézier rather than from anything in
/// <c>src/Rendlio.Layout</c>: an oracle that shared the code under test would agree with it by
/// construction. The one thing it does take from the engine is the arc rule's own quantum, which is
/// the bound the assertions are written against.
/// </remarks>
internal static class SvgGeometry
{
    /// <summary>Samples per segment used when a test measures a curve against a shape.</summary>
    internal const int SamplesPerSegment = 16;

    /// <summary>Every point the path passes through, sampled.</summary>
    /// <param name="path">The emitted segments.</param>
    /// <param name="samplesPerSegment">How finely each cubic is sampled.</param>
    /// <returns>The sampled points, in path order.</returns>
    internal static List<(double X, double Y)> Sample(
        IReadOnlyList<IrPathSeg> path,
        int samplesPerSegment = SamplesPerSegment)
    {
        var points = new List<(double X, double Y)>();
        double x = 0;
        double y = 0;
        double startX = 0;
        double startY = 0;

        foreach (IrPathSeg segment in path)
        {
            switch (segment.Cmd)
            {
                case 'M':
                    (x, y) = (segment.Args[0], segment.Args[1]);
                    (startX, startY) = (x, y);
                    points.Add((x, y));
                    break;

                case 'L':
                    (x, y) = (segment.Args[0], segment.Args[1]);
                    points.Add((x, y));
                    break;

                case 'C':
                    for (int i = 1; i <= samplesPerSegment; i++)
                    {
                        double t = (double)i / samplesPerSegment;
                        points.Add(Cubic(
                            x, y,
                            segment.Args[0], segment.Args[1],
                            segment.Args[2], segment.Args[3],
                            segment.Args[4], segment.Args[5],
                            t));
                    }

                    (x, y) = (segment.Args[4], segment.Args[5]);
                    break;

                case 'Z':
                    (x, y) = (startX, startY);
                    points.Add((x, y));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"'{segment.Cmd}' is not one of FS-08 §3.1's four commands.");
            }
        }

        return points;
    }

    /// <summary>The endpoints of every segment — where the pen actually lands.</summary>
    /// <param name="path">The emitted segments.</param>
    /// <returns>The on-curve points, in path order.</returns>
    internal static List<(double X, double Y)> Endpoints(IReadOnlyList<IrPathSeg> path)
    {
        var points = new List<(double X, double Y)>();

        foreach (IrPathSeg segment in path)
        {
            switch (segment.Cmd)
            {
                case 'M':
                case 'L':
                    points.Add((segment.Args[0], segment.Args[1]));
                    break;

                case 'C':
                    points.Add((segment.Args[4], segment.Args[5]));
                    break;

                default:
                    break;
            }
        }

        return points;
    }

    /// <summary>
    /// The largest distance by which the path departs from the ellipse centred at
    /// (<paramref name="cx"/>, <paramref name="cy"/>).
    /// </summary>
    /// <param name="path">The emitted segments.</param>
    /// <param name="cx">The ellipse's centre x.</param>
    /// <param name="cy">The ellipse's centre y.</param>
    /// <param name="rx">The x semi-axis.</param>
    /// <param name="ry">The y semi-axis.</param>
    /// <returns>
    /// The worst radial residual, in the same units as the path — measured in the unrotated unit
    /// circle's own parameter space and scaled by <c>max(rx, ry)</c>, which is the space FS-01
    /// §2.1.1's arc rule states its bound in and an over-estimate of the true distance for any
    /// ellipse that is not a circle.
    /// </returns>
    internal static double WorstEllipseResidual(
        IReadOnlyList<IrPathSeg> path,
        double cx,
        double cy,
        double rx,
        double ry)
    {
        double worst = 0;
        double radius = Math.Max(rx, ry);

        foreach ((double x, double y) in Sample(path))
        {
            double dx = (x - cx) / rx;
            double dy = (y - cy) / ry;
            worst = Math.Max(worst, Math.Abs(Math.Sqrt((dx * dx) + (dy * dy)) - 1.0) * radius);
        }

        return worst;
    }

    /// <summary>
    /// The path as one comparable string — the only way two separately-built paths can be held
    /// equal.
    /// </summary>
    /// <remarks>
    /// <see cref="IrPathSeg"/> is a record over a <c>double[]</c>, and a record's generated equality
    /// compares an array by REFERENCE. Two paths with identical coordinates are therefore never
    /// equal to each other, and an assertion written as <c>a.ShouldBe(b)</c> fails with a diff
    /// showing two identical lists. Round-tripped through <c>"R"</c> so the comparison is over the
    /// exact binary64 values rather than over a rounded rendering of them.
    /// </remarks>
    /// <param name="path">The emitted segments.</param>
    /// <returns>The description.</returns>
    internal static string Describe(IReadOnlyList<IrPathSeg> path)
    {
        var text = new System.Text.StringBuilder();

        foreach (IrPathSeg segment in path)
        {
            text.Append(segment.Cmd);
            foreach (double value in segment.Args)
            {
                text.Append(' ').Append(
                    value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }

            text.Append(';');
        }

        return text.ToString();
    }

    /// <summary>Whether the path passes within <paramref name="tolerance"/> of a point.</summary>
    /// <param name="path">The emitted segments.</param>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="tolerance">How close counts.</param>
    /// <returns>Whether any segment endpoint is that close.</returns>
    internal static bool PassesThrough(
        IReadOnlyList<IrPathSeg> path,
        double x,
        double y,
        double tolerance = 1e-9)
    {
        foreach ((double px, double py) in Endpoints(path))
        {
            if (Math.Abs(px - x) <= tolerance && Math.Abs(py - y) <= tolerance)
            {
                return true;
            }
        }

        return false;
    }

    private static (double X, double Y) Cubic(
        double x0,
        double y0,
        double x1,
        double y1,
        double x2,
        double y2,
        double x3,
        double y3,
        double t)
    {
        double u = 1 - t;
        double a = u * u * u;
        double b = 3 * u * u * t;
        double c = 3 * u * t * t;
        double d = t * t * t;

        return ((a * x0) + (b * x1) + (c * x2) + (d * x3), (a * y0) + (b * y1) + (c * y2) + (d * y3));
    }
}
