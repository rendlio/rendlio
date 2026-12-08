using Rendlio.Ir;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of the <c>JpegDecode</c> target — FS-12 §14.1's <c>fuzz-jpeg-decode</c> row. Drives
/// <see cref="JpegDecoder.Decode"/> over the input bytes and reads the plane it returns.
/// </summary>
/// <remarks>
/// <para><strong>This is the row §14.3 item 3 used to exclude, and the exclusion moved rather than
/// being waived.</strong> That clause is about <em>Skia's</em> codecs and it still stands; what it
/// named as staying Skia's was JPEG pixel decoding, in the PNG back-end and nowhere else. RE-1249
/// made that first-party — FS-07 §6 row 2 needs a CMYK JPEG's pixels for the PDF and §11 needs the
/// two back-ends to draw one decode read twice — so the argument for not fuzzing it went with the
/// dependency, and the argument for fuzzing it is the one that put the five other image targets
/// here: it parses attacker-controlled bytes out of a workbook (§2) with no guard in front of
/// it.</para>
/// <para><strong>The declared refusal set is one type.</strong>
/// <see cref="InvalidDataException"/> and nothing else: every marker the decoder does not
/// implement, every field outside its range, every over-subscribed Huffman table, the pixel cap
/// and entropy data that stops short are all restated as that type with the marker or the table
/// named. So anything else escaping is the finding, and there is no framework exception to
/// tolerate beside it — unlike <see cref="PngDecode"/>'s decoder this one calls no framework
/// decompressor at all, so there is not even one to re-throw.</para>
/// <para><strong>The pixel cap is this target's, not the registry's.</strong> FS-12 §5 puts
/// <c>RENDLIO_MAX_IMAGE_PIXELS</c> at 100 000 000, and a two-byte mutation of a <c>SOFn</c> under
/// that cap is a legal multi-gigabyte decode — a JPEG holds every block's coefficients before the
/// inverse transform, so it costs more per pixel than the PNG path does, which AFL under a memory
/// limit would file as a crash it did not find. The cap below keeps a worst-case iteration in the
/// low tens of megabytes. The registry's value is not left untested:
/// <c>JpegDecoderHostileTests</c> drives the decoder at exactly 100 000 000 and measures what a
/// refusal above it costs.</para>
/// </remarks>
internal static class JpegDecode
{
    /// <summary>
    /// The most pixels an iteration may ask for — 1 024 × 1 024, matching <see cref="PngDecode"/>
    /// and <see cref="RasterDecode"/>. Chosen for the fuzzer's memory budget rather than from the
    /// FS.
    /// </summary>
    internal const long MaxPixels = 1L << 20;

    /// <summary>Decodes one candidate JPEG.</summary>
    /// <param name="jpeg">The raw bytes, seekable and rewound.</param>
    internal static void Exercise(Stream jpeg)
    {
        DecodedImage image = JpegDecoder.Decode(ReadAll(jpeg), MaxPixels);

        // Read the plane to the end. The array is the decode's own output, so a raster sized from
        // the wrong MCU count or a component whose samples were written past their own rows is an
        // IndexOutOfRangeException here rather than a silent pass.
        long sum = 0;
        for (long index = 0; index < (long)image.Width * image.Height * 3; index++)
        {
            sum += image.Rgb[index];
        }

        // Two contract violations a fuzzer would meet here and nowhere else: an image with no
        // pixels, and an alpha plane — no coding process ITU-T T.81 defines carries one, so a
        // JPEG that produced a second plane would mean the decoder had returned somebody else's
        // raster. A decode of an all-black image sums to zero, so the guard is on the dimensions.
        if (image.Width <= 0 || image.Height <= 0 || sum < 0)
        {
            throw new InvalidOperationException("JpegDecoder returned an image with no pixels.");
        }

        if (image.Alpha is not null)
        {
            throw new InvalidOperationException("JpegDecoder returned an alpha plane for a JPEG.");
        }
    }

    /// <summary>Reads the whole input into memory.</summary>
    /// <param name="input">The buffered, rewound input <c>FuzzTarget</c> hands over.</param>
    /// <returns>The bytes.</returns>
    private static byte[] ReadAll(Stream input)
    {
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }
}
