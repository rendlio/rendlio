namespace Rendlio.Ir.Tests;

/// <summary>
/// Hand-assembled JPEG marker sequences: <c>SOI</c>, whichever segments a case is about, and
/// <c>EOI</c>.
/// </summary>
/// <remarks>
/// <para>
/// No encoder and no entropy-coded data. <see cref="ImageHeader"/> reads frame headers and
/// application segments and stops at <c>SOS</c>, so a case only has to carry the markers it is
/// about — which is what lets a test state a 12-bit precision, an arithmetic-coded frame or a
/// second disagreeing <c>SOFn</c> without needing an encoder that can produce one. Half of these
/// shapes have no encoder in common use at all.
/// </para>
/// <para>
/// The segment lengths are computed here rather than written out, because a length that a test
/// spelled wrong would be testing the reader's tolerance of a malformed file while claiming to
/// test something else. The cases that <em>are</em> about a wrong length say so in their names.
/// </para>
/// </remarks>
internal static class JpegBuilder
{
    /// <summary>Baseline sequential, Huffman.</summary>
    internal const byte Sof0 = 0xC0;

    /// <summary>Extended sequential, Huffman.</summary>
    internal const byte Sof1 = 0xC1;

    /// <summary>Progressive, Huffman.</summary>
    internal const byte Sof2 = 0xC2;

    /// <summary>Lossless sequential, Huffman.</summary>
    internal const byte Sof3 = 0xC3;

    /// <summary>Differential sequential, Huffman — a hierarchical-mode frame.</summary>
    internal const byte Sof5 = 0xC5;

    /// <summary>Extended sequential, arithmetic.</summary>
    internal const byte Sof9 = 0xC9;

    /// <summary>Define Huffman tables — inside the <c>SOFn</c> block and not a frame.</summary>
    internal const byte Dht = 0xC4;

    /// <summary>Define quantization tables.</summary>
    internal const byte Dqt = 0xDB;

    /// <summary>Define restart interval.</summary>
    internal const byte Dri = 0xDD;

    /// <summary>Start of scan: the first entropy-coded byte follows it.</summary>
    internal const byte Sos = 0xDA;

    /// <summary>JFIF and other <c>APP0</c> payloads.</summary>
    internal const byte App0 = 0xE0;

    /// <summary>Exif lives here.</summary>
    internal const byte App1 = 0xE1;

    /// <summary>Adobe's colour-transform marker.</summary>
    internal const byte App14 = 0xEE;

    /// <summary>A comment.</summary>
    internal const byte Com = 0xFE;

    /// <summary>Assembles a whole file: <c>SOI</c>, the segments, <c>EOI</c>.</summary>
    /// <param name="parts">The segments, in order.</param>
    /// <returns>The file.</returns>
    internal static byte[] File(params byte[][] parts)
    {
        List<byte> jpeg = [0xFF, 0xD8];
        foreach (byte[] part in parts)
        {
            jpeg.AddRange(part);
        }

        jpeg.AddRange([0xFF, 0xD9]);
        return [.. jpeg];
    }

    /// <summary>One marker segment: <c>FF</c>, the marker, a two-byte length, the payload.</summary>
    /// <param name="marker">The marker byte.</param>
    /// <param name="payload">The payload, without the length.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Segment(byte marker, ReadOnlySpan<byte> payload)
    {
        int length = payload.Length + 2;
        byte[] segment = new byte[payload.Length + 4];
        segment[0] = 0xFF;
        segment[1] = marker;
        segment[2] = (byte)(length >> 8);
        segment[3] = (byte)length;
        payload.CopyTo(segment.AsSpan(4));
        return segment;
    }

    /// <summary>A frame header (ITU-T T.81 §B.2.2).</summary>
    /// <param name="marker">Which <c>SOFn</c>.</param>
    /// <param name="width">Frame width <c>X</c>.</param>
    /// <param name="height">Frame height <c>Y</c>.</param>
    /// <param name="components">Component count <c>Nf</c>.</param>
    /// <param name="precision">Sample precision <c>P</c>.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Frame(byte marker, int width, int height, int components, int precision = 8)
    {
        List<byte> payload =
        [
            (byte)precision,
            (byte)(height >> 8),
            (byte)height,
            (byte)(width >> 8),
            (byte)width,
            (byte)components,
        ];

        for (int component = 1; component <= components; component++)
        {
            payload.AddRange([(byte)component, 0x11, 0x00]);
        }

        return Segment(marker, [.. payload]);
    }

    /// <summary>An Adobe <c>APP14</c> carrying one transform flag.</summary>
    /// <param name="transform">0 for none, 1 for YCbCr, 2 for YCCK.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Adobe(byte transform) =>
        Segment(App14, [0x41, 0x64, 0x6F, 0x62, 0x65, 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, transform]);

    /// <summary>
    /// An Exif <c>APP1</c> whose IFD0 carries the orientation tag, in either byte order.
    /// </summary>
    /// <param name="orientation">The value to put in tag <c>0x0112</c>.</param>
    /// <param name="littleEndian">Whether to write an <c>II</c>-ordered TIFF header.</param>
    /// <param name="type">The tag's type; 3 (<c>SHORT</c>) is the only one Exif defines for it.</param>
    /// <param name="count">The tag's count; 1 is the only one Exif defines for it.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Exif(int orientation, bool littleEndian = true, int type = 3, int count = 1)
    {
        List<byte> tiff = littleEndian ? [0x49, 0x49] : [0x4D, 0x4D];
        tiff.AddRange(Short(42, littleEndian));
        tiff.AddRange(Word(8, littleEndian));

        // One directory entry, then the four bytes of "next IFD offset" that close a directory.
        tiff.AddRange(Short(1, littleEndian));
        tiff.AddRange(Short(0x0112, littleEndian));
        tiff.AddRange(Short(type, littleEndian));
        tiff.AddRange(Word(count, littleEndian));

        // A SHORT sits in the first two bytes of the four-byte value field, in the TIFF header's
        // own byte order, with the rest padded.
        tiff.AddRange(Short(orientation, littleEndian));
        tiff.AddRange(Short(0, littleEndian));
        tiff.AddRange(Word(0, littleEndian));

        return Segment(App1, [0x45, 0x78, 0x69, 0x66, 0x00, 0x00, .. tiff]);
    }

    private static byte[] Short(int value, bool littleEndian) =>
        littleEndian ? [(byte)value, (byte)(value >> 8)] : [(byte)(value >> 8), (byte)value];

    private static byte[] Word(int value, bool littleEndian) =>
        littleEndian
            ? [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]
            : [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
