using System.Collections.Frozen;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The fifty-four patterns of <c>a:pattFill</c> (FS-19 §4.1): eight rows of eight pixels each, laid beside themselves
/// over the paper.
/// </summary>
internal static class PatternTiles
{
    /// <summary>The pixels of a side.</summary>
    internal const int Side = 8;

    /// <summary>
    /// The side of one pixel on the paper, in points. Excel prints it at that size whatever the sheet is scaled to and
    /// however the shape is turned (measured).
    /// </summary>
    internal const double PixelPt = 0.75;

    /// <summary>What a pattern without a name is.</summary>
    private const string Unnamed = "pct5";

    // A bit a pixel, row by row from the top, the highest for the leftmost; set for the foreground. Read out of the
    // tiles in Excel's own export (31 December 2026, 16.0 build 20625).
    private static readonly FrozenDictionary<string, ulong> Rows = new Dictionary<string, ulong>(StringComparer.Ordinal)
    {
        ["pct5"] = 0x80000000_08000000,
        ["pct10"] = 0x80000800_80000800,
        ["pct20"] = 0x88002200_88002200,
        ["pct25"] = 0x88228822_88228822,
        ["pct30"] = 0xAA44AA11_AA44AA11,
        ["pct40"] = 0xAA55AA51_AA55AA15,
        ["pct50"] = 0xAA55AA55_AA55AA55,
        ["pct60"] = 0xEE55BB55_EE55BB55,
        ["pct70"] = 0x77DD77DD_77DD77DD,
        ["pct75"] = 0x77FFDDFF_77FFDDFF,
        ["pct80"] = 0xEFFFFEFF_EFFFFEFF,
        ["pct90"] = 0xFFFFFFF7_FFFFFF7F,
        ["horz"] = 0xFF000000_00000000,
        ["vert"] = 0x80808080_80808080,
        ["ltHorz"] = 0xFF000000_FF000000,
        ["ltVert"] = 0x88888888_88888888,
        ["dkHorz"] = 0xFFFF0000_FFFF0000,
        ["dkVert"] = 0xCCCCCCCC_CCCCCCCC,
        ["narHorz"] = 0xFF00FF00_FF00FF00,
        ["narVert"] = 0x55555555_55555555,
        ["dashHorz"] = 0xF0000000_0F000000,
        ["dashVert"] = 0x80808080_08080808,
        ["cross"] = 0xFF808080_80808080,
        ["dnDiag"] = 0x80402010_08040201,
        ["upDiag"] = 0x01020408_10204080,
        ["ltDnDiag"] = 0x88442211_88442211,
        ["ltUpDiag"] = 0x11224488_11224488,
        ["dkDnDiag"] = 0xCC663399_CC663399,
        ["dkUpDiag"] = 0x3366CC99_3366CC99,
        ["wdDnDiag"] = 0xC1E07038_1C0E0783,
        ["wdUpDiag"] = 0x83070E1C_3870E0C1,
        ["dashDnDiag"] = 0x00008844_22110000,
        ["dashUpDiag"] = 0x00001122_44880000,
        ["diagCross"] = 0x81422418_18244281,
        ["smCheck"] = 0x99666699_99666699,
        ["lgCheck"] = 0xF0F0F0F0_0F0F0F0F,
        ["smGrid"] = 0xFF888888_FF888888,
        ["lgGrid"] = 0xFF808080_80808080,
        ["dotGrid"] = 0xAA008000_80008000,
        ["smConfetti"] = 0x80084002_10012004,
        ["lgConfetti"] = 0xB130031B_D8C00C8D,
        ["horzBrick"] = 0xFF808080_FF080808,
        ["diagBrick"] = 0x01020408_18244281,
        ["solidDmnd"] = 0x10387CFE_7C381000,
        ["openDmnd"] = 0x82442810_28448201,
        ["dotDmnd"] = 0x80002200_08002200,
        ["plaid"] = 0xAA55AA55_F0F0F0F0,
        ["sphere"] = 0x77898F8F_7798F8F8,
        ["weave"] = 0x88542245_88142251,
        ["divot"] = 0x00100810_00800180,
        ["shingle"] = 0x03844830_0C020101,
        ["wave"] = 0x001825C0_001825C0,
        ["trellis"] = 0xFF66FF99_FF66FF99,
        ["zigZag"] = 0x81422418_81422418,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // These three have soft edges in Excel: their pixels cover so much, and the ones beside them the rest.
    private static readonly FrozenSet<string> Soft = new[] { "dnDiag", "upDiag", "diagCross" }.ToFrozenSet(StringComparer.Ordinal);
    private const double SoftInk = 0.918;
    private const double SoftEdge = 0.251;

    /// <summary>Whether a name is one of the fifty-four; none is the first of them.</summary>
    /// <param name="preset">The <c>@prst</c> value, or null.</param>
    /// <returns>Whether it is.</returns>
    internal static bool Has(string? preset) => Rows.ContainsKey(preset ?? Unnamed);

    /// <summary>One pattern in two colours.</summary>
    /// <param name="preset">The <c>@prst</c> value, or null.</param>
    /// <param name="foreground">The colour of the set pixels, its alpha with it.</param>
    /// <param name="background">The colour of the others.</param>
    /// <returns>The tile, or null for a name that is none of the fifty-four.</returns>
    internal static DecodedImage? Of(string? preset, Rgba foreground, Rgba background)
    {
        string name = preset ?? Unnamed;
        if (!Rows.TryGetValue(name, out ulong rows))
        {
            return null;
        }

        bool soft = Soft.Contains(name);
        byte[] rgb = new byte[Side * Side * 3];
        byte[] alpha = new byte[Side * Side];
        for (int at = 0; at < alpha.Length; at++)
        {
            double share = Set(at, 0) ? soft ? SoftInk : 1.0
                : soft && (Set(at, 1) || Set(at, Side - 1)) ? SoftEdge
                : 0.0;

            // Each colour counts as much as it covers.
            double over = foreground.A * share;
            double under = background.A * (1.0 - share);
            alpha[at] = Byte(over + under);
            if (over + under > 0.0)
            {
                rgb[at * 3] = Byte(((foreground.R * over) + (background.R * under)) / (over + under));
                rgb[(at * 3) + 1] = Byte(((foreground.G * over) + (background.G * under)) / (over + under));
                rgb[(at * 3) + 2] = Byte(((foreground.B * over) + (background.B * under)) / (over + under));
            }
        }

        return new DecodedImage(Side, Side, rgb, alpha);

        // Whether the pixel so many columns further is set; beyond the last one stands the first.
        bool Set(int pixel, int further)
        {
            int column = (pixel + further) % Side;
            return ((rows >> (63 - ((pixel / Side * Side) + column))) & 1UL) != 0;
        }
    }

    private static byte Byte(double value) => (byte)Math.Clamp((int)(value + 0.5), 0, 255);
}
