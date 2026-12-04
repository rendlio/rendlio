using Rendlio.Ir;

namespace Rendlio.Fuzz;

/// <summary>
/// The body shared by the three raster targets — FS-12 §14.1's <c>fuzz-bmp-decode</c>,
/// <c>fuzz-gif-decode</c> and <c>fuzz-tiff-decode</c> rows. Each drives its decoder over the input
/// bytes and reads every plane it returns.
/// </summary>
/// <remarks>
/// <para><strong>Why these are fuzzed at all, when §14.3 says image codecs are not.</strong> That
/// clause is about <em>Skia's</em> codecs, and it stands. These three are this repository's own:
/// FS-01 §2.1's transcode is implemented by <see cref="BmpDecoder"/>, <see cref="GifDecoder"/> and
/// <see cref="TiffDecoder"/> because Skia has no TIFF codec, because the model stage carries no
/// SkiaSharp, and because a re-encode through a native zlib would not be byte-stable
/// (<see cref="BmpDecoder"/>'s remarks carry the whole argument). So the reason not to fuzz them
/// does not apply, and the reason to fuzz them is the one that put the six part-bytes targets here:
/// they parse attacker-controlled bytes out of a workbook.</para>
/// <para><strong>The declared refusal set is one type, for all three.</strong> Each decoder answers
/// a malformed file with <see cref="InvalidDataException"/> and nothing else — every structural
/// rule, every out-of-range field, the pixel cap and the inflater's own refusals are restated as
/// that type with the structure named. So anything else escaping is the finding, and there is no
/// framework exception to tolerate beside it.</para>
/// <para><strong>The pixel cap is these targets', not the registry's.</strong> FS-12 §5 puts
/// <c>RENDLIO_MAX_IMAGE_PIXELS</c> at 100 000 000, and a one-byte mutation of a BMP header under
/// that cap is a legal 300 MB decode — which AFL, running under a memory limit, files as a crash it
/// did not find. The cap below keeps a worst-case iteration in the low tens of megabytes. The
/// registry's value is not left untested: <c>BmpDecoderTests</c>, <c>GifDecoderTests</c> and
/// <c>TiffDecoderTests</c> each drive their decoder at exactly 100 000 000 and measure what a
/// refusal above it costs.</para>
/// </remarks>
internal static class RasterDecode
{
    /// <summary>
    /// The most pixels an iteration may ask for — 1 024 × 1 024, matching <see cref="PngDecode"/>.
    /// Chosen for the fuzzer's memory budget rather than from the FS.
    /// </summary>
    internal const long MaxPixels = 1L << 20;

    /// <summary>Decodes one candidate BMP.</summary>
    /// <param name="bmp">The raw bytes, seekable and rewound.</param>
    internal static void Bmp(Stream bmp) => Observe(BmpDecoder.Decode(ReadAll(bmp), MaxPixels), "BmpDecoder");

    /// <summary>Decodes one candidate GIF.</summary>
    /// <param name="gif">The raw bytes, seekable and rewound.</param>
    internal static void Gif(Stream gif)
    {
        GifDecodeResult result = GifDecoder.Decode(ReadAll(gif), MaxPixels);
        Observe(result.Image, "GifDecoder");

        // A frame count below one would mean the decode returned without reading an image
        // descriptor, which its own contract forbids — and this is where a fuzzer would meet it.
        if (result.FrameCount < 1)
        {
            throw new InvalidOperationException("GifDecoder returned an image with no frames.");
        }
    }

    /// <summary>Decodes one candidate TIFF.</summary>
    /// <param name="tiff">The raw bytes, seekable and rewound.</param>
    internal static void Tiff(Stream tiff)
    {
        TiffDecodeResult result = TiffDecoder.Decode(ReadAll(tiff), MaxPixels);
        Observe(result.Image, "TiffDecoder");

        if (result.PageCount < 1)
        {
            throw new InvalidOperationException("TiffDecoder returned an image with no pages.");
        }
    }

    /// <summary>Reads both planes of a decode to the end, and holds it to its own contract.</summary>
    /// <param name="image">What the decoder returned.</param>
    /// <param name="decoder">Which decoder, for the diagnostic.</param>
    private static void Observe(DecodedImage image, string decoder)
    {
        // These reads have teeth: the arrays are the decode's own output, so a wrong length or a
        // plane sized from the wrong row count is an IndexOutOfRangeException here rather than a
        // silent pass.
        long sum = 0;
        for (long index = 0; index < (long)image.Width * image.Height * 3; index++)
        {
            sum += image.Rgb[index];
        }

        if (image.Alpha is byte[] alpha)
        {
            for (long index = 0; index < (long)image.Width * image.Height; index++)
            {
                sum += alpha[index];
            }
        }

        // A decode of an all-black opaque image sums to zero, so the guard is on the dimensions
        // rather than on the sum: an image with no pixels is a contract violation the type's
        // documentation forbids.
        if (image.Width <= 0 || image.Height <= 0 || sum < 0)
        {
            throw new InvalidOperationException(decoder + " returned an image with no pixels.");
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
