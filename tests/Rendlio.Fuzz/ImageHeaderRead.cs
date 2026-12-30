using Rendlio.Ir;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of the <c>ImageHeader</c> target — FS-12 §14.1's <c>fuzz-image-header</c> row. Drives
/// <see cref="Rendlio.Ir.ImageHeader.TryRead"/> over the input bytes and reads every member of
/// whatever it reports.
/// </summary>
/// <remarks>
/// <para><strong>The second target whose declared refusal set is EMPTY, and for a stronger reason
/// than <c>fuzz-numfmt</c>'s.</strong> FS-02 answers hostile input by returning a diagnostic;
/// <see cref="Rendlio.Ir.ImageHeader.TryRead"/> answers it by returning
/// <see langword="false"/>, and its documented contract is that it never throws at all — FS-12
/// §11.2's guard calls it on bytes that may be anything, before any decode, so a throw there would
/// be a denial of service in the one place the FS put to stop one. Every exception out of this
/// target is therefore a finding, with nothing in front of it and nothing tolerated beside it.
/// </para>
/// <para><strong>What the fuzzer is looking for here is an index, not a crash of the usual
/// kind.</strong> A header reader is a walk over length fields an attacker writes: a PNG chunk
/// length, a JPEG segment length, an Exif IFD entry count and the TIFF offsets inside it. Each is
/// bounds-checked against the input, and this target is what keeps that true — an
/// <see cref="IndexOutOfRangeException"/> or an
/// <see cref="ArgumentOutOfRangeException"/> out of a span slice is precisely the bug the checks
/// exist to prevent, and both escape to AFL untouched.</para>
/// <para><strong>Every codec shares one target.</strong> The entry point takes a single span and
/// decides from the first bytes what it is looking at — a PNG or a JPEG, and since RE-1253 the BMP,
/// GIF and TIFF that FS-01 §2.1 transcodes — so splitting this into a target per codec would fuzz the
/// same method five times and divide the budget between them. The mutation AFL cares about most is
/// the one that flips a seed from one codec's recognition to another's, and only a shared corpus can
/// produce it; the TIFF branch's IFD walk is the other half worth the seed, being a directory of
/// offsets a hostile file writes.</para>
/// </remarks>
internal static class ImageHeaderRead
{
    /// <summary>Reads one candidate image header.</summary>
    /// <param name="image">The raw bytes, seekable and rewound.</param>
    internal static void Exercise(Stream image)
    {
        byte[] bytes = ReadAll(image);

        if (!Rendlio.Ir.ImageHeader.TryRead(bytes, out ImageHeader header))
        {
            // The contract says the out parameter is left at default on a false return. Reading it
            // is what makes the fuzzer able to falsify that: a reader that filled some of the
            // struct and then bailed would leave a caller acting on numbers no header carried.
            if (header != default)
            {
                throw new InvalidOperationException("A refused header was not left at its default.");
            }

            return;
        }

        // Every member, so a value the reader computes but no current caller looks at is still
        // inside the fuzzer's reach.
        _ = header.Codec;
        _ = header.BitDepth;
        _ = header.Components;
        _ = header.HasAlpha;
        _ = header.Interlaced;
        _ = header.PngColorType;
        _ = header.JpegProcess;
        _ = header.JpegPrecision;
        _ = header.JpegAdobeApp14;
        _ = header.JpegExifOrientation;
        _ = header.PngGamma;
        _ = header.PngHasSrgbChunk;
        _ = header.PngHasIccp;

        // The two the FS-12 §11.2 guard multiplies, and the one invariant it rests on: a true
        // return means both are inside the range the guard's arithmetic assumes.
        if (header.Width <= 0 || header.Height <= 0)
        {
            throw new InvalidOperationException("A header was accepted with a dimension of zero or less.");
        }

        if (header.Codec == ImageCodec.Unknown)
        {
            throw new InvalidOperationException("A header was accepted without naming a codec.");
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
