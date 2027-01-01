using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>FS-07 §11's fill with a repeated picture (<see cref="IrTile"/>).</summary>
/// <remarks>
/// <para>
/// <b>A pixel shows the share of either colour that lies under it.</b> The dots of a cell's hatch are 0.12 pt
/// wide, a sixth of a pixel at 96 dots per inch: whoever picks one of them for the pixel draws broad stripes
/// that are not in the picture. The share is worked out here, in binary64, and not by Skia's own filters, so
/// that the pixels are the same on every platform (FS-00 §3 R4).
/// </para>
/// <para>
/// The picture is made for the part of the page that is filled, a band of rows at a time, so that a hatch over
/// a whole page at 600 dots per inch holds no second page in memory.
/// </para>
/// </remarks>
internal static class PngTileDraw
{
    /// <summary>The most rows of pixels made at once.</summary>
    private const int BandRows = 256;

    /// <summary>
    /// From how many dots a pixel is wide the share is the whole picture's own: the pixel then holds eight
    /// pictures or more, side by side, and no eye finds the rest.
    /// </summary>
    private const double ManyDots = 64.0;

    /// <summary>Fills what <paramref name="draw"/> draws with the picture.</summary>
    /// <param name="canvas">The canvas, in points at <paramref name="scale"/>.</param>
    /// <param name="fill">The page's fill paint; its colour is set, and its shader is taken off again.</param>
    /// <param name="front">The colour of the dots that are set, 0xRRGGBBAA.</param>
    /// <param name="tile">The picture.</param>
    /// <param name="bounds">What the shape lies within, in points.</param>
    /// <param name="scale">Device pixels to a point.</param>
    /// <param name="draw">Draws the shape with the fill paint; called once for each band of rows.</param>
    internal static void Draw(
        SKCanvas canvas, SKPaint fill, uint front, IrTile tile, SKRect bounds, double scale, Action<SKCanvas, SKPaint> draw)
    {
        SKRectI device = canvas.DeviceClipBounds;
        int left = Within(Math.Floor(bounds.Left * scale), device.Left, device.Right);
        int right = Within(Math.Ceiling(bounds.Right * scale), device.Left, device.Right);
        int top = Within(Math.Floor(bounds.Top * scale), device.Top, device.Bottom);
        int bottom = Within(Math.Ceiling(bounds.Bottom * scale), device.Top, device.Bottom);
        if (right <= left || bottom <= top)
        {
            return;
        }

        double[] across = Shares(tile.X, tile.SizePt, left, right - left, scale);
        double[] down = Shares(tile.Y, tile.SizePt, top, bottom - top, scale);
        SKMatrix points = canvas.TotalMatrix;
        fill.Color = SKColors.Black;
        try
        {
            for (int from = top; from < bottom; from += BandRows)
            {
                int to = Math.Min(from + BandRows, bottom);
                using SKBitmap band = Band(front, tile, across, down, from - top, to - from);
                using var shader = SKShader.CreateBitmap(
                    band,
                    SKShaderTileMode.Clamp,
                    SKShaderTileMode.Clamp,
                    SKMatrix.CreateScaleTranslation((float)(1.0 / scale), (float)(1.0 / scale), (float)(left / scale), (float)(from / scale)));

                canvas.Save();
                canvas.ResetMatrix();
                canvas.ClipRect(new SKRect(left, from, right, to), SKClipOperation.Intersect, antialias: false);
                canvas.SetMatrix(points);
                fill.Shader = shader;
                draw(canvas, fill);
                canvas.Restore();
                fill.Shader = null;
            }
        }
        finally
        {
            fill.Shader = null;
        }
    }

    /// <summary>
    /// For each pixel in a row, or in a column, how much of it lies over each of the picture's eight dots: eight
    /// numbers a pixel, which come to one.
    /// </summary>
    private static double[] Shares(double origin, double size, int first, int count, double scale)
    {
        double[] shares = new double[count * IrTile.Side];
        double dot = size / IrTile.Side;
        double pixel = 1.0 / scale / dot;
        for (int at = 0; at < count; at++)
        {
            Span<double> own = shares.AsSpan(at * IrTile.Side, IrTile.Side);
            if (!(pixel < ManyDots))
            {
                own.Fill(1.0 / IrTile.Side);
                continue;
            }

            double from = (((first + at) / scale) - origin) / dot;
            double to = from + pixel;
            for (double edge = Math.Floor(from); edge < to; edge++)
            {
                double covered = Math.Min(to, edge + 1.0) - Math.Max(from, edge);
                if (covered > 0.0)
                {
                    int which = (int)(edge - (Math.Floor(edge / IrTile.Side) * IrTile.Side));
                    own[which] += covered / pixel;
                }
            }
        }

        return shares;
    }

    private static SKBitmap Band(uint front, IrTile tile, double[] across, double[] down, int first, int rows)
    {
        int width = across.Length / IrTile.Side;
        var band = new SKBitmap(new SKImageInfo(width, rows, SKColorType.Rgba8888, SKAlphaType.Premul));
        Span<byte> pixels = band.GetPixelSpan();
        int stride = band.RowBytes;
        Span<double> columns = stackalloc double[IrTile.Side];
        for (int y = 0; y < rows; y++)
        {
            ReadOnlySpan<double> vertical = down.AsSpan((first + y) * IrTile.Side, IrTile.Side);
            for (int column = 0; column < IrTile.Side; column++)
            {
                double set = 0.0;
                for (int row = 0; row < IrTile.Side; row++)
                {
                    if (((tile.Dots >> (63 - (row * IrTile.Side) - column)) & 1) != 0)
                    {
                        set += vertical[row];
                    }
                }

                columns[column] = set;
            }

            for (int x = 0; x < width; x++)
            {
                double share = 0.0;
                for (int column = 0; column < IrTile.Side; column++)
                {
                    share += across[(x * IrTile.Side) + column] * columns[column];
                }

                Mix(front, tile.Rgba, share, pixels.Slice((y * stride) + (x * 4), 4));
            }
        }

        return band;
    }

    /// <summary>The two colours in their shares, each weighted with its alpha: the premultiplied form Skia keeps.</summary>
    private static void Mix(uint front, uint back, double share, Span<byte> pixel)
    {
        double one = Math.Clamp(share, 0.0, 1.0) * (front & 0xFF) / 255.0;
        double other = (1.0 - Math.Clamp(share, 0.0, 1.0)) * (back & 0xFF) / 255.0;
        for (int channel = 0; channel < 3; channel++)
        {
            int shift = 24 - (channel * 8);
            pixel[channel] = Rounded((((front >> shift) & 0xFF) * one) + (((back >> shift) & 0xFF) * other));
        }

        pixel[3] = Rounded((one + other) * 255.0);
    }

    private static byte Rounded(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0.0, 255.0);

    /// <summary>A pixel's number inside the part of the page that is drawn; what is not a number is its beginning.</summary>
    private static int Within(double pixel, int least, int most) =>
        pixel >= most ? most : pixel > least ? (int)pixel : least;
}
