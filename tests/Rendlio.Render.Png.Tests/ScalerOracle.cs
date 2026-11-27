using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The platform scaler's outline for a glyph, normalised to the spelling and — for a 2048-unit em —
/// the grid <see cref="TrueTypeFace"/> produces: the oracle the reader is held exactly equal to,
/// pixel for pixel, over every glyph of the Carlito faces, and — unsnapped — coordinate for
/// coordinate within the scaler's own rounding over every glyph of all twenty-six.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SKFont.GetGlyphPath(ushort)"/> hands back the outline DirectWrite or FreeType decoded
/// from the same <c>glyf</c> record the rasteriser now reads for itself — an independent
/// implementation of the same format, which is what makes agreement between the two a measurement.
/// But the scaler's outline is not the record's numbers, and not the record's spelling either.
/// </para>
/// <para>
/// <b>Numbers.</b> DirectWrite spells every quadratic as a cubic and lands a control point a few
/// binary32 ulps off its design coordinate, and for larger coordinates Skia's single-precision check
/// declines to fold the cubic back — 150 of Carlito-Regular's 2754 outlines arrive so on win-x64,
/// none on FreeType (RE-937, 2026-11-08). A cubic whose two quadratic estimates agree on one grid
/// point is read as that quadratic in either mode: a raised quadratic is a spelling, not a number.
/// With <c>snap</c> on, <see cref="Normalise"/> also puts every coordinate back on the grid
/// <c>sizePt / (2 × unitsPerEm)</c> that a 2048-unit em's outlines lie on — integers and
/// TrueType's implied half-integer midpoints — half-to-even, and the recovered control point is
/// the grid point. A 1000-unit em is off that grid by up to half a step on FreeType and no snap
/// recovers it, so the eight-face comparison in <c>TrueTypeFaceTests</c> runs with <c>snap</c>
/// off — the numbers as the scaler reported them, the recovered control point the two estimates'
/// mean — and measures each coordinate's distance from the reader's directly, in design units.
/// </para>
/// <para>
/// <b>Spelling.</b> FreeType's outline carries an explicit line back to a contour's start before
/// the close (FS-15 OPEN-10 (a); six of them on the seven glyphs of <c>PNG/text-placement</c>),
/// where DirectWrite's and <see cref="TrueTypeFace"/>'s carry none. And a record may spell its own
/// closing edge as a last point repeating the first — 48 to 71 glyphs of each Carlito face do,
/// none of Caladea's — which DirectWrite passes on as a line to the start, FreeType's decomposer
/// follows with a zero-length line Skia's sink drops, and the reader drops outright, since Close
/// draws that edge. Skia draws the same edges from every one of these spellings, but it does not
/// draw them the same way: <c>SkScan::AntiFillPath</c> chooses between its analytic anti-aliaser
/// and its supersampling one by comparing the path's point count with its bounds
/// (<c>countPoints() &lt; max(width, height) / 2 − 10</c>), so an extra point per contour flips a
/// small polygon from one to the other. Measured 2026-11-12 on linux-x64 with hand-built paths of
/// Carlito-Regular's own coordinates: the 'F' (gid 13) rasterises 98 bytes differently, by up to
/// 16 levels, with a line back to each contour's start than without, while the '=' (gid 439)
/// rasterises identically both ways. So this normaliser drops a trailing line back to the start
/// when a close follows it — FreeType's own or the record's — and a contour left with nothing to
/// draw, before the comparison. The reader itself spells every contour one way, which is what
/// makes its pixels a function of the glyph and the size alone on every platform.
/// </para>
/// <para>
/// The snap was the shipped row for one round of RE-937; it is test code now for the reason the
/// rasteriser's own remarks give.
/// </para>
/// </remarks>
internal static class ScalerOracle
{
    /// <summary>
    /// How far, in grid steps, each of a cubic's two quadratic estimates may sit from the grid point
    /// they agree on and still be read as DirectWrite's spelling of that quadratic. Measured: the
    /// estimates land within 5.3e-4 of a step over every cubic of the twenty-six vendored faces, and
    /// a cubic that is not a raised quadratic shows as a third of a step.
    /// </summary>
    internal const double RecoveryToleranceSteps = 1.0 / 256.0;

    /// <summary>
    /// Writes the normalised copy of a scaler outline into a path the caller owns: the spelling
    /// <see cref="TrueTypeFace"/> uses, and — when <paramref name="snap"/> is on — every coordinate
    /// on the design grid and every raised quadratic folded back; the fill type carried over.
    /// </summary>
    /// <param name="raw">The outline as the scaler reported it, in points.</param>
    /// <param name="into">The path to fill; reset first.</param>
    /// <param name="unitsPerEm">The face's em.</param>
    /// <param name="sizePt">The em size the outline was taken at.</param>
    /// <param name="snap">Whether to put coordinates on the half-design-unit grid; raised quadratics are folded back in either mode.</param>
    internal static void Normalise(SKPath raw, SKPath into, int unitsPerEm, double sizePt, bool snap)
    {
        double stepsPerPt = 2.0 * unitsPerEm / sizePt;
        into.Reset();
        into.FillType = raw.FillType;

        // One contour at a time, so the last line can be looked at before the close that follows it.
        List<(SKPathVerb Verb, SKPoint[] Points, float Weight)> contour = [];
        bool closed = false;
        Span<SKPoint> points = stackalloc SKPoint[4];
        using SKPath.RawIterator segments = raw.CreateRawIterator();

        bool done = false;
        while (!done)
        {
            SKPathVerb verb = segments.Next(points);
            switch (verb)
            {
                case SKPathVerb.Move:
                    Flush(into, contour, closed, stepsPerPt, unitsPerEm, sizePt, snap);
                    contour.Clear();
                    closed = false;
                    contour.Add((verb, points[..1].ToArray(), 0f));
                    break;

                case SKPathVerb.Line:
                case SKPathVerb.Quad:
                case SKPathVerb.Cubic:
                    contour.Add((verb, points.ToArray(), 0f));
                    break;

                case SKPathVerb.Conic:
                    contour.Add((verb, points.ToArray(), segments.ConicWeight()));
                    break;

                case SKPathVerb.Close:
                    closed = true;
                    break;

                case SKPathVerb.Done:
                    done = true;
                    break;

                default:
                    throw new InvalidOperationException("SkiaSharp's path iterator returned a verb outside SKPathVerb.");
            }
        }

        Flush(into, contour, closed, stepsPerPt, unitsPerEm, sizePt, snap);
    }

    private static void Flush(
        SKPath into,
        List<(SKPathVerb Verb, SKPoint[] Points, float Weight)> contour,
        bool closed,
        double stepsPerPt,
        int unitsPerEm,
        double sizePt,
        bool snap)
    {
        if (contour.Count == 0)
        {
            return;
        }

        SKPoint start = contour[0].Points[0];
        int last = contour.Count - 1;
        if (closed && last >= 1 && contour[last].Verb == SKPathVerb.Line && contour[last].Points[1] == start)
        {
            // A line back to the start — FreeType's own, or a record's last point repeating its
            // first: the close draws exactly that edge.
            last--;
        }

        if (last < 1)
        {
            // A contour left with nothing to draw.
            return;
        }

        into.MoveTo(One(start.X, stepsPerPt, unitsPerEm, sizePt, snap), One(start.Y, stepsPerPt, unitsPerEm, sizePt, snap));
        for (int index = 1; index <= last; index++)
        {
            (SKPathVerb verb, SKPoint[] p, float weight) = contour[index];
            switch (verb)
            {
                case SKPathVerb.Line:
                    into.LineTo(One(p[1].X, stepsPerPt, unitsPerEm, sizePt, snap), One(p[1].Y, stepsPerPt, unitsPerEm, sizePt, snap));
                    break;

                case SKPathVerb.Quad:
                    into.QuadTo(
                        One(p[1].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[1].Y, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].Y, stepsPerPt, unitsPerEm, sizePt, snap));
                    break;

                case SKPathVerb.Conic:
                    into.ConicTo(
                        One(p[1].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[1].Y, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].Y, stepsPerPt, unitsPerEm, sizePt, snap),
                        weight);
                    break;

                case SKPathVerb.Cubic:
                    if (TryRecoverQuadratic(p, stepsPerPt, snap, out double controlX, out double controlY))
                    {
                        into.QuadTo(
                            (float)(controlX * sizePt / (2.0 * unitsPerEm)),
                            (float)(controlY * sizePt / (2.0 * unitsPerEm)),
                            One(p[3].X, stepsPerPt, unitsPerEm, sizePt, snap),
                            One(p[3].Y, stepsPerPt, unitsPerEm, sizePt, snap));
                        break;
                    }

                    into.CubicTo(
                        One(p[1].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[1].Y, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[2].Y, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[3].X, stepsPerPt, unitsPerEm, sizePt, snap),
                        One(p[3].Y, stepsPerPt, unitsPerEm, sizePt, snap));
                    break;

                default:
                    throw new InvalidOperationException("a contour holds a verb that is not a segment.");
            }
        }

        if (closed)
        {
            into.Close();
        }
    }

    private static float One(float value, double stepsPerPt, int unitsPerEm, double sizePt, bool snap)
    {
        if (!snap)
        {
            return value;
        }

        double steps = Math.Round(value * stepsPerPt, MidpointRounding.ToEven);
        return (float)(steps * sizePt / (2.0 * unitsPerEm));
    }

    /// <summary>
    /// Reads a cubic as DirectWrite's spelling of a quadratic when it is one: the control point
    /// estimated from either end — <c>p0 + 1.5 (c1 − p0)</c> and <c>p3 + 1.5 (c2 − p3)</c> — rounds
    /// to the same grid point, and each estimate lies within <see cref="RecoveryToleranceSteps"/> of it.
    /// The control point handed back is that grid point when <paramref name="snap"/> is on and the
    /// two estimates' mean when it is off — the raw numbers' own reading of the quadratic, off the
    /// grid by whatever the scaler left there, as every other coordinate is left in that mode.
    /// </summary>
    private static bool TryRecoverQuadratic(ReadOnlySpan<SKPoint> points, double stepsPerPt, bool snap, out double controlStepsX, out double controlStepsY)
    {
        double p0X = points[0].X, p0Y = points[0].Y;
        double p3X = points[3].X, p3Y = points[3].Y;

        double fromStartX = (p0X + (1.5 * (points[1].X - p0X))) * stepsPerPt;
        double fromStartY = (p0Y + (1.5 * (points[1].Y - p0Y))) * stepsPerPt;
        double fromEndX = (p3X + (1.5 * (points[2].X - p3X))) * stepsPerPt;
        double fromEndY = (p3Y + (1.5 * (points[2].Y - p3Y))) * stepsPerPt;

        double gridX = Math.Round(fromStartX, MidpointRounding.ToEven);
        double gridY = Math.Round(fromStartY, MidpointRounding.ToEven);
        double noise = Math.Max(
            Math.Max(Math.Abs(fromStartX - gridX), Math.Abs(fromStartY - gridY)),
            Math.Max(Math.Abs(fromEndX - gridX), Math.Abs(fromEndY - gridY)));

        bool raised = gridX == Math.Round(fromEndX, MidpointRounding.ToEven)
            && gridY == Math.Round(fromEndY, MidpointRounding.ToEven)
            && noise <= RecoveryToleranceSteps;
        if (!raised)
        {
            controlStepsX = 0.0;
            controlStepsY = 0.0;
            return false;
        }

        controlStepsX = snap ? gridX : (fromStartX + fromEndX) * 0.5;
        controlStepsY = snap ? gridY : (fromStartY + fromEndY) * 0.5;
        return true;
    }
}
