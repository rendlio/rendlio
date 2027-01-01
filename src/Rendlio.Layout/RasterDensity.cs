using System.Buffers.Binary;

namespace Rendlio.Layout;

/// <summary>
/// The pixels a raster has on an inch, by its own word: what gives a tile its natural size (FS-19 §4.2).
/// </summary>
internal static class RasterDensity
{
    /// <summary>What a picture has that states nothing (measured).</summary>
    private const double Unstated = 96.0;

    /// <summary>The most a picture is believed; one that says more would be laid beside itself without end.</summary>
    private const double Most = 9_600.0;

    private const double InchesPerMetre = 39.370078740157481;

    /// <summary>Reads the density of one payload.</summary>
    /// <param name="bytes">A PNG or a JPEG.</param>
    /// <returns>The pixels on an inch, across and down; 96 where the file states none or none that can be.</returns>
    internal static (double Across, double Down) Of(ReadOnlySpan<byte> bytes)
    {
        (double across, double down) = bytes is [0x89, 0x50, 0x4E, 0x47, ..] ? Png(bytes) : Jpeg(bytes);
        return across is >= 1.0 and <= Most && down is >= 1.0 and <= Most ? (across, down) : (Unstated, Unstated);
    }

    /// <summary><c>pHYs</c>, which stands before the first <c>IDAT</c> (PNG 1.2 §4.2.4.2).</summary>
    private static (double Across, double Down) Png(ReadOnlySpan<byte> bytes)
    {
        int at = 8;
        while (at + 8 <= bytes.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
            ReadOnlySpan<byte> type = bytes.Slice(at + 4, 4);
            if (type.SequenceEqual("pHYs"u8) && length == 9 && at + 17 <= bytes.Length && bytes[at + 16] == 1)
            {
                return (
                    BinaryPrimitives.ReadUInt32BigEndian(bytes[(at + 8)..]) / InchesPerMetre,
                    BinaryPrimitives.ReadUInt32BigEndian(bytes[(at + 12)..]) / InchesPerMetre);
            }

            if (type.SequenceEqual("IDAT"u8) || length > bytes.Length)
            {
                break;
            }

            at += 12 + (int)length;
        }

        return default;
    }

    /// <summary>The <c>JFIF</c> segment, which stands first (JFIF 1.02).</summary>
    private static (double Across, double Down) Jpeg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 18 || !bytes[2..4].SequenceEqual<byte>([0xFF, 0xE0]) || !bytes[6..11].SequenceEqual("JFIF\0"u8))
        {
            return default;
        }

        double units = bytes[13] switch
        {
            1 => 1.0,
            2 => 2.54,
            _ => 0.0,
        };
        return (
            BinaryPrimitives.ReadUInt16BigEndian(bytes[14..]) * units,
            BinaryPrimitives.ReadUInt16BigEndian(bytes[16..]) * units);
    }
}
