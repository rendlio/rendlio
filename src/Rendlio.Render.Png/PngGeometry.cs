using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §10.1: the points → pixels formula, and the <c>--dpi</c> range that formula is defined
/// over.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately free of SkiaSharp. The arithmetic is FS-07 §10.1's and nothing else's — a page side
/// in points, an integer dpi, a whole number of pixels — so it is testable without a surface and
/// readable without knowing what a canvas is. <see cref="PngRasteriser"/> is the only caller that
/// needs both.
/// </para>
/// </remarks>
public static class PngGeometry
{
    /// <summary>Points per inch: the definition of the point (FS-00 §6), not a tunable.</summary>
    public const double PointsPerInch = 72.0;

    /// <summary>FS-07 §10.1's lower bound for <c>--dpi</c>, inclusive.</summary>
    public const int MinimumDpi = 96;

    /// <summary>FS-07 §10.1's upper bound for <c>--dpi</c>, inclusive.</summary>
    public const int MaximumDpi = 600;

    /// <summary>Whether FS-07 §10.1 admits this resolution.</summary>
    /// <param name="dpi">The requested resolution.</param>
    /// <returns><see langword="true"/> when <paramref name="dpi"/> is within 96–600 inclusive.</returns>
    /// <remarks>
    /// The range is closed at both ends, so 96 and 600 are admitted and 95 and 601 are not. FS-10
    /// §2's row prints the same two numbers, and <c>Rendlio.Cli</c>'s reader refuses the same values
    /// on the same rule — both are pinned to the two FS sections rather than to each other, since a
    /// value the CLI admits and the rasteriser refuses would be a run that failed after writing
    /// nothing but a report.
    /// </remarks>
    public static bool IsSupportedDpi(int dpi) => dpi >= MinimumDpi && dpi <= MaximumDpi;

    /// <summary>
    /// Checks a requested resolution against FS-07 §10.1, producing the refusal a caller maps to
    /// FS-10 §4's exit 3.
    /// </summary>
    /// <param name="dpi">The requested resolution.</param>
    /// <returns>
    /// <see cref="PngRequestValidation.Valid"/>, or a
    /// <see cref="PngRequestErrorCode.DpiOutOfRange"/> finding naming the value, the range and the
    /// fact that it is refused.
    /// </returns>
    /// <remarks>
    /// The message says "refused, not clamped" because FS-07 §10.1 says "no silent clamping" and a
    /// user whose 601 became 600 would have no way to tell. Formatted invariant: FS-00 §3 R4 makes
    /// the same input produce the same output on every host, and a refusal sentence is output.
    /// </remarks>
    public static PngRequestValidation ValidateDpi(int dpi) => IsSupportedDpi(dpi)
        ? PngRequestValidation.Valid
        : new PngRequestValidation(
            PngRequestErrorCode.DpiOutOfRange,
            string.Format(
                CultureInfo.InvariantCulture,
                "--dpi {0} is outside the supported range {1}-{2}; the value is refused rather "
                + "than clamped (FS-07 §10.1). Pass a resolution within the range.",
                dpi,
                MinimumDpi,
                MaximumDpi));

    /// <summary>
    /// FS-07 §10.1's formula for one side: <c>px = ceil(lengthPt × dpi / 72)</c>.
    /// </summary>
    /// <param name="lengthPt">A page side in points.</param>
    /// <param name="dpi">A resolution <see cref="IsSupportedDpi"/> admits.</param>
    /// <returns>The side in whole pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="lengthPt"/> is not a number of points above zero and up to
    /// <see cref="IrValidator.MaxPageSidePt"/>, or <paramref name="dpi"/> is outside FS-07 §10.1's range.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The multiplication is written before the division because FS-07 §10.1 writes it that way:
    /// <c>lengthPt × dpi / 72</c> associates left to right, so <c>(lengthPt × dpi) / 72</c> is the
    /// stated expression and <c>lengthPt × (dpi / 72)</c> is a different one. They are not
    /// interchangeable in binary floating point — the second rounds <c>dpi / 72</c> first — and
    /// FS-00 §3 R4 makes the pixel count a reproducible function of the input, so the order is part
    /// of the rule rather than an implementation detail. <c>spec/fixtures/PNG/dpi-scaling</c> pins
    /// the eight values this produces at 96, 150, 300 and 600 dpi.
    /// </para>
    /// <para>
    /// <b>Ceil, and only ceil.</b> A page 200 pt wide at 96 dpi is 266.67 px and is rasterised as
    /// 267: truncating would crop the last column of the page, and rounding to nearest would crop
    /// it for every fraction below .5. Both agree with the formula on a page whose sides are whole
    /// inches, which is why that fixture carries a second page whose sides are not.
    /// </para>
    /// </remarks>
    public static int PixelsFor(double lengthPt, int dpi)
    {
        // The upper bound is here and not left to the caller: a side past int.MaxValue pixels would come back
        // as int.MaxValue, because that is what the conversion below makes of it, and not as a refusal.
        if (!(lengthPt > 0.0 && lengthPt <= IrValidator.MaxPageSidePt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(lengthPt),
                lengthPt,
                "A page side must be a number of points above zero and up to 14400 (FS-08 §7 admits 1 pt to "
                + "14400 pt, and reports anything else as PageSizeOutOfRange or NonFiniteValue).");
        }

        if (!IsSupportedDpi(dpi))
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi),
                dpi,
                ValidateDpi(dpi).Message);
        }

        return (int)Math.Ceiling(lengthPt * dpi / PointsPerInch);
    }

    /// <summary>FS-07 §10.1's <c>pxW</c> for a page.</summary>
    /// <param name="page">The page to size.</param>
    /// <param name="dpi">A resolution <see cref="IsSupportedDpi"/> admits.</param>
    /// <returns>The raster width in whole pixels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The page width or <paramref name="dpi"/> is outside the ranges <see cref="PixelsFor"/> admits.
    /// </exception>
    public static int PixelWidthOf(IrPage page, int dpi)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PixelsFor(page.WidthPt, dpi);
    }

    /// <summary>FS-07 §10.1's <c>pxH</c> for a page.</summary>
    /// <param name="page">The page to size.</param>
    /// <param name="dpi">A resolution <see cref="IsSupportedDpi"/> admits.</param>
    /// <returns>The raster height in whole pixels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The page height or <paramref name="dpi"/> is outside the ranges <see cref="PixelsFor"/> admits.
    /// </exception>
    public static int PixelHeightOf(IrPage page, int dpi)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PixelsFor(page.HeightPt, dpi);
    }

    /// <summary>
    /// FS-07 §10.2's canvas prefix scale: <c>dpi / 72f</c>, so IR points play back verbatim.
    /// </summary>
    /// <param name="dpi">A resolution <see cref="IsSupportedDpi"/> admits.</param>
    /// <returns>The uniform scale factor the canvas is given.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dpi"/> is outside FS-07 §10.1's range.
    /// </exception>
    /// <remarks>
    /// <see langword="float"/> rather than <see langword="double"/> because §10.2 writes
    /// <c>canvas.Scale(dpi / 72f)</c> and Skia's matrix is single precision throughout: widening
    /// here would only round back at the boundary, and the two spellings can differ in the last
    /// pixel of a large page.
    /// </remarks>
    public static float ScaleFor(int dpi)
    {
        if (!IsSupportedDpi(dpi))
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, ValidateDpi(dpi).Message);
        }

        return dpi / 72f;
    }
}
