using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's TextRun row, the outline half: one glyph as the <see cref="SKPath"/> Skia's
/// <c>getPath</c> yields for it, with every coordinate put back on the grid its design geometry
/// lies on.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an outline is drawn and a text blob is not.</b> A blob draw hands the glyph to the
/// platform's scaler — DirectWrite on Windows, FreeType on Linux — and those two compute
/// anti-aliasing coverage differently, by a fraction per edge. Measured (RE-679, then RE-937): the
/// same shaped run of <c>PNG/text-placement</c>, the same SkiaSharp 3.119, hashed to different
/// pixels on win-x64 and linux-x64 at 144 and at 300 dpi, while a text-free page hashed the same on
/// both — the divergence was glyph rasterisation alone. FS-07 §8 requires the corpus sample to be
/// emitted on both and cross-compared, and FS-00 §3 R4 makes determinism a product feature, so the
/// row cannot be met through the scalers. It is met by taking the glyph's <em>outline</em> from the
/// scaler and handing it to <see cref="SKCanvas.DrawPath(SKPath, SKPaint)"/>: Skia's own scan
/// converter is the same code on every platform, and it is the converter every other §11 row
/// already goes through.
/// </para>
/// <para>
/// <b>Why the coordinates are snapped, and to what.</b> The two scalers also spell one outline two
/// ways. DirectWrite returns every quadratic as a cubic and Skia recovers the control point, so on
/// Windows a control point sits up to one binary32 ulp off the design coordinate — measured
/// 1.9e-6 pt at 32 pt, on 104 of the 628 coordinates of <c>PNG/text-placement</c>'s seven glyphs,
/// and on none of the line-only <c>l</c>. FreeType works in 26.6 fixed point at Skia's canonical
/// 64 px path size, which is exact for a 2048-unit em and up to 1/8192 em off for any other. Both
/// errors are noise around one true value: every coordinate a <c>glyf</c> or CFF outline can carry
/// is an integer of design units or, for TrueType's implied on-curve midpoints, a half-integer. So
/// <c>sizePt / (2 × unitsPerEm)</c> is the grid the geometry lies on, and rounding to it recovers
/// the same design coordinate on both platforms. FS-15 OPEN-10 found the same two facts on the
/// watermark's outline at 48 pt and took the same snap; this is the second producer of glyph
/// outlines that row anticipated.
/// </para>
/// <para>
/// <b>What the snap is not.</b> Not a quantisation of geometry, on any face this tree ships: a
/// coordinate on the grid moves by the scaler's rounding and nothing more, and
/// <see cref="MaxSnapPt"/> is the bound a test holds that to. A coordinate genuinely off the
/// half-unit grid — a composite component under a fractional transform, a CFF charstring using
/// <c>div</c> — would move by at most a quarter design unit, 1/8192 em, 0.004 pt at 32 pt. FS-07
/// OPEN-12 holds that case open and states this bound as the fallback in force; nothing in the
/// tree produces such a face, so it is stated rather than measured.
/// </para>
/// <para>
/// <b>Hinting, subpixel positioning and edging do not reach an outline.</b> Skia's
/// <c>SkFont::getPath</c> canonicalises the font before it asks the scaler — hinting off, subpixel
/// on, the 64 px path size — so the three constants FS-07 §11's row used to name have no effect on
/// what this type returns. The outline is the unhinted one, which is what those constants bought:
/// FS-06 §11.2 drops the hinting programs from every embedded subset, so the PDF's viewer draws
/// the same outline and <c>PNG/pdf-raster-agreement</c> stays measurable.
/// </para>
/// </remarks>
internal static class GlyphOutline
{
    /// <summary>
    /// The most the snap may move a coordinate of the vendored face before it stops being a
    /// correction of the scaler's rounding and starts being a quantisation of real geometry.
    /// </summary>
    /// <remarks>
    /// Measured 1.9e-6 pt at 32 pt on DirectWrite (RE-937) and 2.6e-6 pt at 48 pt (FS-15 OPEN-10);
    /// FreeType lands on the grid exactly for a 2048-unit em. The bound is a test's rather than a
    /// runtime refusal — a page is not refused for a font's rounding — and it sits below FS-08
    /// §6.1 rule 6's 1e-4 pt, so a move it admits could not be expressed in the IR at all.
    /// </remarks>
    internal const double MaxSnapPt = 1e-5;

    /// <summary>
    /// How many grid steps make one point on the grid a face's outlines lie on at a given size:
    /// two per design unit, because TrueType's implied on-curve points sit halfway between two
    /// off-curve ones.
    /// </summary>
    /// <param name="unitsPerEm">The face's <c>head.unitsPerEm</c>.</param>
    /// <param name="sizePt">The run's em size in points.</param>
    /// <returns>Steps per point — 128 for a 2048-unit em at 32 pt.</returns>
    internal static double GridStepsPerPt(int unitsPerEm, double sizePt) => 2.0 * unitsPerEm / sizePt;

    /// <summary>
    /// One glyph's outline at the font's size, snapped, with the glyph origin at (0, 0).
    /// </summary>
    /// <param name="font">An <see cref="SKFont"/> over the face at the run's size.</param>
    /// <param name="gid">The glyph id, as the IR carries it.</param>
    /// <param name="unitsPerEm">The face's <c>head.unitsPerEm</c>.</param>
    /// <param name="sizePt">The run's em size in points — the size <paramref name="font"/> was built at.</param>
    /// <param name="worstSnapPt">How far the snap moved the coordinate it moved furthest, in points.</param>
    /// <returns>
    /// The outline, which the caller owns and disposes, or <see langword="null"/> for a glyph with
    /// no contours — a space, or an id the face has no outline for — which draws nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="unitsPerEm"/> or <paramref name="sizePt"/> is not positive and finite.
    /// </exception>
    internal static SKPath? Snapped(SKFont font, ushort gid, int unitsPerEm, double sizePt, out double worstSnapPt)
    {
        ArgumentNullException.ThrowIfNull(font);

        using SKPath? raw = font.GetGlyphPath(gid);
        if (raw is null || raw.IsEmpty)
        {
            worstSnapPt = 0.0;
            return null;
        }

        return Snap(raw, unitsPerEm, sizePt, out worstSnapPt);
    }

    /// <summary>
    /// A copy of an outline with every coordinate on <see cref="GridStepsPerPt"/>'s grid, verb for
    /// verb, with the same fill type.
    /// </summary>
    /// <param name="raw">The outline as the scaler reported it, in points.</param>
    /// <param name="unitsPerEm">The face's <c>head.unitsPerEm</c>.</param>
    /// <param name="sizePt">The em size the outline was taken at, in points.</param>
    /// <param name="worstSnapPt">How far the snap moved the coordinate it moved furthest, in points.</param>
    /// <returns>The snapped outline, which the caller owns and disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="raw"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="unitsPerEm"/> or <paramref name="sizePt"/> is not positive and finite.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Half-to-even, the rounding FS-08 §6.1 rule 6 already fixes for the IR's own numbers, so this
    /// file introduces no second convention; and the snapped value is <c>steps × sizePt / (2 ×
    /// unitsPerEm)</c> rather than <c>steps / stepsPerPt</c>, one rounding instead of two. Both
    /// halves are IEEE binary64 arithmetic over the same inputs on every platform, which is the
    /// property the snap exists to restore.
    /// </para>
    /// <para>
    /// Verbs are carried over unchanged — a redundant line back to a contour's start, which
    /// FreeType emits and DirectWrite does not (FS-15 OPEN-10 (a)), is kept. Skia's edge builder
    /// synthesises exactly that edge for a <c>close</c> whose last point is elsewhere and drops the
    /// zero-length one that follows an explicit return, so the two spellings reach the scan
    /// converter as one edge list; the cross-platform pins on <c>PNG/text-placement</c> are what
    /// hold that, and a normalisation nothing measures is one this type does not add.
    /// </para>
    /// </remarks>
    internal static SKPath Snap(SKPath raw, int unitsPerEm, double sizePt, out double worstSnapPt)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unitsPerEm);
        if (!double.IsFinite(sizePt) || sizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt),
                sizePt,
                "An em size is a positive, finite number of points (FS-08 §3.1).");
        }

        double stepsPerPt = GridStepsPerPt(unitsPerEm, sizePt);
        double worst = 0.0;
        SKPath snapped = new() { FillType = raw.FillType };

        try
        {
            Span<SKPoint> points = stackalloc SKPoint[4];
            using SKPath.RawIterator segments = raw.CreateRawIterator();

            bool done = false;
            while (!done)
            {
                switch (segments.Next(points))
                {
                    case SKPathVerb.Move:
                        snapped.MoveTo(
                            SnapOne(points[0].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[0].Y, stepsPerPt, unitsPerEm, sizePt, ref worst));
                        break;

                    case SKPathVerb.Line:
                        snapped.LineTo(
                            SnapOne(points[1].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[1].Y, stepsPerPt, unitsPerEm, sizePt, ref worst));
                        break;

                    case SKPathVerb.Quad:
                        snapped.QuadTo(
                            SnapOne(points[1].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[1].Y, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].Y, stepsPerPt, unitsPerEm, sizePt, ref worst));
                        break;

                    case SKPathVerb.Conic:
                        // No TrueType or CFF outline reaches here — FreeType decomposes to
                        // quadratics and DirectWrite to cubics — so the weight is carried as given.
                        snapped.ConicTo(
                            SnapOne(points[1].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[1].Y, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].Y, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            segments.ConicWeight());
                        break;

                    case SKPathVerb.Cubic:
                        snapped.CubicTo(
                            SnapOne(points[1].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[1].Y, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[2].Y, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[3].X, stepsPerPt, unitsPerEm, sizePt, ref worst),
                            SnapOne(points[3].Y, stepsPerPt, unitsPerEm, sizePt, ref worst));
                        break;

                    case SKPathVerb.Close:
                        snapped.Close();
                        break;

                    case SKPathVerb.Done:
                        done = true;
                        break;

                    default:
                        throw new InvalidOperationException(
                            "SkiaSharp's path iterator returned a verb outside SKPathVerb, so this "
                            + "outline cannot be copied faithfully.");
                }
            }
        }
        catch
        {
            snapped.Dispose();
            throw;
        }

        worstSnapPt = worst;
        return snapped;
    }

    /// <summary>Puts one coordinate on the grid and records how far it moved.</summary>
    /// <param name="value">The coordinate as the scaler reported it, in points.</param>
    /// <param name="stepsPerPt">The grid, as steps per point.</param>
    /// <param name="unitsPerEm">The face's <c>head.unitsPerEm</c>.</param>
    /// <param name="sizePt">The em size, in points.</param>
    /// <param name="worstSnapPt">Running maximum of the distance any coordinate has moved.</param>
    /// <returns>The coordinate on the grid, narrowed to Skia's single precision.</returns>
    private static float SnapOne(float value, double stepsPerPt, int unitsPerEm, double sizePt, ref double worstSnapPt)
    {
        double steps = Math.Round(value * stepsPerPt, MidpointRounding.ToEven);
        double snapped = steps * sizePt / (2.0 * unitsPerEm);
        worstSnapPt = Math.Max(worstSnapPt, Math.Abs(snapped - value));
        return (float)snapped;
    }
}
