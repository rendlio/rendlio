namespace Rendlio.Ir;

/// <summary>A rectangle of whole pixels inside a decoded raster.</summary>
/// <param name="X">The first column.</param>
/// <param name="Y">The first row.</param>
/// <param name="Width">How many columns; at least one.</param>
/// <param name="Height">How many rows; at least one.</param>
public readonly record struct PixelWindow(int X, int Y, int Width, int Height);

/// <summary>
/// One of the eight ways a raster lies on an axis-aligned page: mirrored left to right or not, and
/// then turned clockwise by a whole number of quarter turns.
/// </summary>
/// <param name="Mirrored">Whether left and right change places, before any turn.</param>
/// <param name="QuarterTurns">Clockwise quarter turns, 0 to 3.</param>
/// <remarks>
/// A mirror top to bottom is a mirror left to right and two quarter turns, so the pair covers every
/// combination of DrawingML's <c>@flipH</c>, <c>@flipV</c> and a <c>@rot</c> that is a multiple of
/// 90°, on one frame or down a chain of groups. Each of the eight moves whole pixels and changes
/// none, which is what makes an oriented raster the same picture and not a resampled one.
/// </remarks>
public readonly record struct ImageOrientation(bool Mirrored, int QuarterTurns)
{
    /// <summary>The raster as it is stored.</summary>
    public static ImageOrientation Upright => default;

    /// <summary>Whether width and height change places.</summary>
    public bool Transposes => (QuarterTurns & 1) != 0;

    /// <summary>
    /// The orientation of the linear part of a transform, in a space whose y axis points down:
    /// <c>(x, y) → (a·x + c·y, b·x + d·y)</c>.
    /// </summary>
    /// <param name="a">The x axis' x.</param>
    /// <param name="b">The x axis' y.</param>
    /// <param name="c">The y axis' x.</param>
    /// <param name="d">The y axis' y.</param>
    /// <returns>
    /// The orientation, or <see langword="null"/> when the transform does not take the axes onto the
    /// axes — a turn that is no multiple of 90°, which no permutation of pixels expresses.
    /// </returns>
    /// <remarks>
    /// Scale is ignored and a coefficient a billionth of its axis' length is read as zero: the turns
    /// of a group chain are composed in floating point, and a quarter turn whose cosine came out at
    /// 1e-17 is still a quarter turn.
    /// </remarks>
    public static ImageOrientation? Of(double a, double b, double c, double d)
    {
        const double slack = 1e-9;

        double x = Math.Max(Math.Abs(a), Math.Abs(b));
        double y = Math.Max(Math.Abs(c), Math.Abs(d));
        if (!double.IsFinite(x) || !double.IsFinite(y) || x == 0.0 || y == 0.0)
        {
            return null;
        }

        bool upright = Math.Abs(b) <= slack * x && Math.Abs(c) <= slack * y;
        bool transposed = Math.Abs(a) <= slack * x && Math.Abs(d) <= slack * y;
        if (upright == transposed)
        {
            return null;
        }

        // The mirror acts first, so it turns the x axis round and leaves the y axis alone: the turn
        // is read off the y axis, and the x axis says whether there was a mirror. Upright, y points
        // down; a clockwise quarter turn takes down to left.
        int turns = upright ? (d > 0.0 ? 0 : 2) : (c < 0.0 ? 1 : 3);
        bool mirrored = turns switch
        {
            0 => a < 0.0,
            1 => b < 0.0,
            2 => a > 0.0,
            _ => b > 0.0,
        };

        return new ImageOrientation(mirrored, turns);
    }
}

/// <summary>
/// Whole-pixel edits of a decoded raster: the part of it a window shows, mirrored and turned.
/// </summary>
/// <remarks>
/// FS-03 §14.1 draws a crop, a mirror and a quarter turn this way because FS-08 §3.1's <c>image</c>
/// op states a rectangle and nothing else. No sample is ever computed: every pixel of the result is
/// one pixel of the source, so the edit is exact and the same on every machine (FS-00 §3 R4).
/// </remarks>
public static class ImageEdits
{
    /// <summary>Cuts <paramref name="window"/> out of <paramref name="source"/> and lays it as <paramref name="orientation"/> says.</summary>
    /// <param name="source">The decoded raster.</param>
    /// <param name="window">The pixels to keep, in the source's own columns and rows.</param>
    /// <param name="orientation">How the kept pixels lie in the result.</param>
    /// <returns>
    /// The new raster: the window's size, or that size with its sides exchanged for an odd number of
    /// quarter turns. It has an alpha plane exactly when the source has one.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The window has no pixel or reaches outside the source, or the turn is not 0 to 3.
    /// </exception>
    public static DecodedImage Apply(DecodedImage source, PixelWindow window, ImageOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Width, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Height, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(window.X, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(window.Y, nameof(window));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window.Width, source.Width - window.X, nameof(window));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window.Height, source.Height - window.Y, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(orientation.QuarterTurns, nameof(orientation));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(orientation.QuarterTurns, 3, nameof(orientation));

        int width = orientation.Transposes ? window.Height : window.Width;
        int height = orientation.Transposes ? window.Width : window.Height;

        // Where the result's first pixel comes from, and how far one step along each of its axes
        // moves through the source: a pixel index plus two strides says all eight orientations.
        (int firstColumn, int firstRow, int alongX, int alongY) = orientation.QuarterTurns switch
        {
            0 => (0, 0, 1, source.Width),
            1 => (0, window.Height - 1, -source.Width, 1),
            2 => (window.Width - 1, window.Height - 1, -1, -source.Width),
            _ => (window.Width - 1, 0, source.Width, -1),
        };

        if (orientation.Mirrored)
        {
            firstColumn = window.Width - 1 - firstColumn;
            (alongX, alongY) = orientation.Transposes ? (alongX, -alongY) : (-alongX, alongY);
        }

        int start = ((window.Y + firstRow) * source.Width) + window.X + firstColumn;

        byte[] rgb = new byte[width * height * 3];
        byte[]? alpha = source.Alpha is null ? null : new byte[width * height];

        int to = 0;
        for (int row = 0; row < height; row++)
        {
            int from = start + (row * alongY);
            for (int column = 0; column < width; column++)
            {
                rgb[to * 3] = source.Rgb[from * 3];
                rgb[(to * 3) + 1] = source.Rgb[(from * 3) + 1];
                rgb[(to * 3) + 2] = source.Rgb[(from * 3) + 2];
                if (alpha is not null)
                {
                    alpha[to] = source.Alpha![from];
                }

                to++;
                from += alongX;
            }
        }

        return new DecodedImage(width, height, rgb, alpha);
    }
}
