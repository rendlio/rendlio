using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>FS-03 §14.1's arithmetic for a picture's blip effects, over 8-bit sRGB samples.</summary>
/// <remarks>
/// <para>
/// <b>The order is Excel's and not the markup's</b> (measured, FS-03 §14.1): the colour key first, on the
/// samples the part holds; then the grey or the two levels; then <c>a:lum</c>; and the alpha last.
/// </para>
/// <para>
/// <b>Whole numbers throughout</b>, so every machine computes the same samples (FS-00 §3 R4). Every rule
/// gives each sample Excel's export of the probe holds.
/// </para>
/// </remarks>
internal static class RecolouredSamples
{
    /// <summary>100 % in thousandths of a percent.</summary>
    private const long Whole = 100_000;

    /// <summary>How far a sample may lie from the keyed colour, per component, and still be it.</summary>
    private const int KeyTolerance = 1;

    /// <summary>65536 × 127.5: the middle of the 8-bit range, in <c>a:lum</c>'s fixed point.</summary>
    private const long Middle = 8_355_840;

    /// <summary>The effects as a suffix of a part name (<see cref="PictureEdit.Key"/>).</summary>
    /// <param name="recolour">The effects.</param>
    /// <returns>The suffix.</returns>
    internal static string Key(PictureRecolour recolour) => string.Create(
        CultureInfo.InvariantCulture,
        $"|k{recolour.Key?.From.Value:x8}{recolour.Key?.To.Value:x8}g{(recolour.Greyscale ? 1 : 0)}b{recolour.Threshold}l{recolour.Luminance?.Bright},{recolour.Luminance?.Contrast}a{recolour.Alpha}");

    /// <summary>A raster in the colours the effects give it.</summary>
    /// <param name="image">The raster, whose samples are its own and may be written over.</param>
    /// <param name="recolour">The effects.</param>
    /// <returns>The recoloured raster.</returns>
    internal static DecodedImage Of(DecodedImage image, PictureRecolour recolour)
    {
        byte[] rgb = image.Rgb;
        int pixels = image.Width * image.Height;
        bool fades = recolour.Alpha is < (int)Whole || recolour.Key is { To: { A: < 255 } };
        byte[]? alpha = image.Alpha;
        if (alpha is null && fades)
        {
            alpha = new byte[pixels];
            Array.Fill(alpha, byte.MaxValue);
        }

        byte[]? tone = recolour.Luminance is { } luminance ? Tone(luminance) : null;

        for (int pixel = 0; pixel < pixels; pixel++)
        {
            int at = pixel * 3;
            (int r, int g, int b) = (rgb[at], rgb[at + 1], rgb[at + 2]);

            if (recolour.Key is { } key && Near(r, key.From.R) && Near(g, key.From.G) && Near(b, key.From.B))
            {
                (r, g, b) = (key.To.R, key.To.G, key.To.B);
                if (alpha is not null)
                {
                    alpha[pixel] = (byte)(((alpha[pixel] * key.To.A) + 127) / 255);
                }
            }

            if (recolour.Threshold is { } threshold)
            {
                // Rec. 709's own weights here, and not the eighths of a byte a:grayscl rounds them to.
                r = ((2126 * r) + (7152 * g) + (722 * b)) * 10L >= threshold * 255L ? 255 : 0;
                (g, b) = (r, r);
            }
            else if (recolour.Greyscale)
            {
                r = ((54 * r) + (183 * g) + (18 * b) + 128) >> 8;
                (g, b) = (r, r);
            }

            rgb[at] = tone?[r] ?? (byte)r;
            rgb[at + 1] = tone?[g] ?? (byte)g;
            rgb[at + 2] = tone?[b] ?? (byte)b;

            if (alpha is not null && recolour.Alpha is { } amount)
            {
                alpha[pixel] = (byte)(((alpha[pixel] * (long)amount) + (Whole / 2)) / Whole);
            }
        }

        // A plane that hides nothing is no plane (DecodedImage's own rule): a key no sample has.
        return new DecodedImage(image.Width, image.Height, rgb, alpha.AsSpan().ContainsAnyExcept(byte.MaxValue) ? alpha : null);
    }

    /// <summary>Gives a raster the greys of a sheet in black and white (<see cref="Rgba.ToGrey"/>).</summary>
    /// <param name="image">The raster, whose samples are its own and are written over.</param>
    internal static void MakeGrey(DecodedImage image)
    {
        byte[] rgb = image.Rgb;
        for (int at = 0; at < rgb.Length; at += 3)
        {
            Rgba grey = Rgba.FromRgb(rgb[at], rgb[at + 1], rgb[at + 2]).ToGrey();
            (rgb[at], rgb[at + 1], rgb[at + 2]) = (grey.R, grey.G, grey.B);
        }
    }

    private static bool Near(int sample, int keyed) => Math.Abs(sample - keyed) <= KeyTolerance;

    /// <summary>
    /// <c>a:lum</c> as a table: <c>(⌊65536·s⌋·c + ⌊65536·K⌋) >> 16</c>, held to 0 to 255, where <c>s</c>
    /// is <c>1 + contrast</c> up to zero and <c>1 / (1 − contrast)</c> above it, and
    /// <c>K = 127.5·(1 − s) + bright·127.5·(1 + s)</c>.
    /// </summary>
    private static byte[] Tone(PictureLuminance luminance)
    {
        long bright = luminance.Bright;
        long contrast = luminance.Contrast;
        long slope;
        long offset;

        if (contrast <= 0)
        {
            slope = Floor(65_536 * (Whole + contrast), Whole);
            offset = Floor(Middle * ((-contrast * Whole) + (bright * ((2 * Whole) + contrast))), Whole * Whole);
        }
        else
        {
            long rest = Whole - contrast;
            slope = 65_536 * Whole / rest;
            offset = Floor(Middle * (((rest - Whole) * Whole) + (bright * (rest + Whole))), Whole * rest);
        }

        byte[] table = new byte[256];
        for (int sample = 0; sample < table.Length; sample++)
        {
            table[sample] = (byte)Math.Clamp(((slope * sample) + offset) >> 16, 0, 255);
        }

        return table;
    }

    /// <summary>The quotient rounded down, for a positive divisor.</summary>
    private static long Floor(long dividend, long divisor) =>
        dividend >= 0 ? dividend / divisor : -((-dividend + divisor - 1) / divisor);
}
