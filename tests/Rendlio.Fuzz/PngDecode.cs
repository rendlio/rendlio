using Rendlio.Ir;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of the <c>PngDecode</c> target — FS-12 §14.1's <c>fuzz-png-decode</c> row. Drives
/// <see cref="PngDecoder.Decode"/> over the input bytes and reads every plane it returns.
/// </summary>
/// <remarks>
/// <para><strong>Why this one is fuzzed at all, when §14.3 says image codecs are not.</strong>
/// That clause is about <em>Skia's</em> codecs, and it stands: Rendlio does not fuzz somebody
/// else's decoder, it tracks their CVEs (§15.4). <see cref="PngDecoder"/> is this repository's own
/// — written for FS-07 §11's pixel agreement between the two back-ends, which a platform decoder
/// cannot give (see the type's own remarks) — so the argument for not fuzzing it does not apply,
/// and the argument for fuzzing it is the same one that put the six part-bytes targets here: it
/// parses attacker-controlled bytes out of a workbook.</para>
/// <para><strong>The declared refusal set is one type.</strong> FS-07 §6's decoder answers a
/// malformed image with <see cref="InvalidDataException"/> and nothing else — every structural
/// rule, every out-of-range field, the pixel cap and the inflater's own refusals are restated as
/// that type with the chunk named. So anything else escaping is the finding, and unlike the
/// container and XML targets there is no framework exception to tolerate beside it:
/// <see cref="System.IO.Compression.ZLibStream"/>'s own
/// <see cref="InvalidDataException"/> is caught and re-thrown by the decoder rather than
/// propagating raw, which is what makes one type enough.</para>
/// <para><strong>The pixel cap is this target's, not the registry's.</strong> FS-12 §5 puts
/// <c>RENDLIO_MAX_IMAGE_PIXELS</c> at 100 000 000, and a one-byte mutation of an <c>IHDR</c> under
/// that cap is a legal 300 MB decode — which AFL, running under a memory limit, files as a crash
/// it did not find. The cap below keeps a worst-case iteration in the low tens of megabytes, so
/// what this target reports is parser behaviour rather than the allocator's. The registry's value
/// is not left untested: <c>PngDecoderHostileTests</c> drives the decoder at exactly 100 000 000
/// and measures what a refusal above it costs.</para>
/// </remarks>
internal static class PngDecode
{
    /// <summary>
    /// The most pixels an iteration may ask for — 1 024 × 1 024. Chosen for the fuzzer's memory
    /// budget rather than from the FS: at 16-bit RGBA that is 8 MB of scanlines and 4 MB of
    /// output, and a seed that wanted more would be testing <c>new byte[]</c>.
    /// </summary>
    internal const long MaxPixels = 1L << 20;

    /// <summary>Decodes one candidate PNG.</summary>
    /// <param name="png">The raw bytes, seekable and rewound.</param>
    internal static void Exercise(Stream png)
    {
        DecodedImage image = PngDecoder.Decode(ReadAll(png), MaxPixels);

        // Read both planes to the end. Unlike the format-code target's Observe, these reads have
        // teeth: the arrays are the decode's own output, so a wrong length or a plane the decoder
        // sized from the wrong pass is an IndexOutOfRangeException here rather than a silent pass.
        long sum = 0;
        for (int index = 0; index < (long)image.Width * image.Height * 3; index++)
        {
            sum += image.Rgb[index];
        }

        if (image.Alpha is byte[] alpha)
        {
            for (int index = 0; index < (long)image.Width * image.Height; index++)
            {
                sum += alpha[index];
            }
        }

        // A decode of an all-black opaque image sums to zero, so the guard is on the dimensions
        // rather than on the sum: an image with no pixels is a contract violation the type's
        // documentation forbids, and this is where a fuzzer would meet it.
        if (image.Width <= 0 || image.Height <= 0 || sum < 0)
        {
            throw new InvalidOperationException("PngDecoder returned an image with no pixels.");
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
