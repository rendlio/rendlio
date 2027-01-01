using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="ImageHeader.DotsPerInch"/>: what each format states of a picture's own size, which is how large
/// Excel lays the tiles of a chart's picture fill (FS-05 §7.1).
/// </summary>
public class ImageDensityTests
{
    /// <summary>A PNG counts to the metre, and says nothing of a size where it leaves the unit open.</summary>
    [Theory]
    [InlineData(7559, 3780, 1, 192.0, 96.0)]
    [InlineData(7559, 3780, 0, null, null)]
    [InlineData(0, 3780, 1, null, null)]
    public void A_PNG_states_its_pixels_to_the_metre(int x, int y, int unit, double? across, double? down)
    {
        byte[] payload = new byte[9];
        BinaryPrimitives.WriteInt32BigEndian(payload, x);
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(4), y);
        payload[8] = (byte)unit;

        AssertDensity(Png(PngWriter.Chunk("pHYs", payload)), across, down);
        AssertDensity(Png(PngWriter.Chunk("pHYs", payload.AsSpan(0, 8))), null, null);
        AssertDensity(Png([]), null, null);

        static byte[] Png(byte[] chunk) =>
        [
            .. PngWriter.Signature,
            .. PngWriter.Chunk("IHDR", [0, 0, 0, 2, 0, 0, 0, 2, 8, 2, 0, 0, 0]),
            .. chunk,
            .. PngWriter.Chunk("IEND", []),
        ];
    }

    /// <summary>A JPEG's JFIF segment counts to the inch or to the centimetre; its unit 0 is the shape of a pixel and no size.</summary>
    [Theory]
    [InlineData(1, 192, 72, 192.0, 72.0)]
    [InlineData(2, 100, 50, 254.0, 127.0)]
    [InlineData(0, 1, 1, null, null)]
    [InlineData(1, 0, 96, null, null)]
    public void A_JPEG_states_the_density_of_its_JFIF_segment(int unit, int x, int y, double? across, double? down)
    {
        byte[] jfif = [0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x02, (byte)unit, (byte)(x >> 8), (byte)x, (byte)(y >> 8), (byte)y, 0x00, 0x00];
        AssertDensity(Jpeg(jfif), across, down);
        AssertDensity(Jpeg(jfif[..11]), null, null);

        // A segment of the same marker that is not JFIF's.
        jfif[0] = (byte)'X';
        AssertDensity(Jpeg(jfif), null, null);

        static byte[] Jpeg(byte[] app0) => JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.App0, app0),
            JpegBuilder.Frame(JpegBuilder.Sof0, 16, 9, 3),
            JpegBuilder.Segment(JpegBuilder.Sos, [0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00]));
    }

    [Theory]
    [InlineData(7559, 3780, 192.0, 96.0)]
    [InlineData(0, 0, null, null)]
    [InlineData(-3780, 3780, null, null)]
    public void A_BMP_states_its_pixels_to_the_metre(int x, int y, double? across, double? down)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(3, 5, 24, BmpWriter.Rows(3, 5, 24, new uint[15])));
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(38), x);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(42), y);

        AssertDensity(bmp, across, down);
    }

    /// <summary>A TIFF states two fractions and their unit, the inch where it states none.</summary>
    [Theory]
    [InlineData(true, null, 192L, 1L, 192.0, 72.0)]
    [InlineData(false, 2, 384L, 2L, 192.0, 72.0)]
    [InlineData(true, 3, 100L, 1L, 254.0, 182.88)]
    [InlineData(true, 1, 192L, 1L, null, null)]
    [InlineData(true, 2, 192L, 0L, null, null)]
    public void A_TIFF_states_two_fractions_and_their_unit(bool little, int? unit, long x, long divisor, double? across, double? down)
    {
        List<TiffTag> tags =
        [
            TiffTag.Short(256, 7),
            TiffTag.Short(257, 3),
            TiffTag.Short(258, 8),
            TiffTag.Short(262, 1),
            new TiffTag(282, 5, [(uint)x, (uint)divisor]),
            new TiffTag(283, 5, [72, 1]),
        ];
        if (unit is { } stated)
        {
            tags.Add(TiffTag.Short(296, (ushort)stated));
        }

        AssertDensity(TiffWriter.Write(little, [.. tags], [new byte[21]]), across, down);
    }

    /// <summary>A resolution that is no fraction, or lies behind the end of the file, is none.</summary>
    [Fact]
    public void A_TIFF_resolution_that_cannot_be_read_is_none()
    {
        AssertDensity(
            TiffWriter.Write(
                true,
                [TiffTag.Short(256, 7), TiffTag.Short(257, 3), TiffTag.Short(282, 96), TiffTag.Short(283, 96)],
                [new byte[21]]),
            null,
            null);

        byte[] tiff = TiffWriter.Write(
            true,
            [TiffTag.Short(256, 7), TiffTag.Short(257, 3), new TiffTag(282, 5, [96, 1]), new TiffTag(283, 5, [96, 1])],
            [new byte[21]]);
        AssertDensity(tiff, 96.0, 96.0);

        // Where the first of the two fractions lies: the entry of its tag, 0x011A, says it in its last four bytes.
        int entry = tiff.AsSpan().IndexOf((ReadOnlySpan<byte>)[0x1A, 0x01, 0x05, 0x00]);
        Assert.True(entry > 0);
        foreach (uint outside in (uint[])[uint.MaxValue, (uint)tiff.Length - 7])
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(entry + 8), outside);
            AssertDensity(tiff, null, null);
        }
    }

    private static void AssertDensity(byte[] file, double? across, double? down)
    {
        Assert.True(ImageHeader.TryRead(file, out ImageHeader header));
        Assert.Equal(across is null, header.DotsPerInch is null);
        if (header.DotsPerInch is { } density)
        {
            Assert.Equal(across!.Value, density.X, 1);
            Assert.Equal(down!.Value, density.Y, 1);
        }
    }
}
