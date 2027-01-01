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
/// <para><strong>What decodes is edited too.</strong> A cropped or turned photograph is written again from
/// its own coefficients (<see cref="JpegEdits"/>, FS-03 §14.1), and every block of a hostile file reaches
/// that writer. So the target turns the whole picture, cuts its middle and cuts that once more in grey, and
/// holds the results to what they promise: the turn decodes to exactly the turned samples, and a cut to its
/// own size. The windows come from <see cref="ImageHeader"/>, as the layout's do, and its size is held to the
/// decoder's: a file that shows the two readers different pictures is a finding.</para>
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
        byte[] bytes = ReadAll(jpeg);
        DecodedImage image = JpegDecoder.Decode(bytes, MaxPixels);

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

        if (JpegDecoder.Verify(bytes, MaxPixels) != (image.Width, image.Height))
        {
            throw new InvalidOperationException("JpegDecoder.Verify read another picture than Decode.");
        }

        // A header nobody can read is a picture nobody asks an edit of.
        if (!ImageHeader.TryRead(bytes, out ImageHeader header))
        {
            return;
        }

        if (header.Width != image.Width || header.Height != image.Height)
        {
            throw new InvalidOperationException("ImageHeader reported another size than JpegDecoder decoded.");
        }

        Edit(bytes, image);
    }

    private static void Edit(byte[] bytes, DecodedImage image)
    {
        var whole = new PixelWindow(0, 0, image.Width, image.Height);
        var turned = new ImageOrientation(Mirrored: true, QuarterTurns: 1);
        if (JpegEdits.Rearrange(bytes, image.Width, image.Height, whole, turned, MaxPixels) is { } turn)
        {
            DecodedImage expected = ImageEdits.Apply(image, whole, turned);
            DecodedImage found = Kept(turn);
            if (found.Width != expected.Width || found.Height != expected.Height || !found.Rgb.AsSpan().SequenceEqual(expected.Rgb))
            {
                throw new InvalidOperationException("JpegEdits turned a photograph into another picture.");
            }
        }

        var middle = new PixelWindow(image.Width / 3, image.Height / 3, (image.Width + 2) / 3, (image.Height + 2) / 3);
        if (JpegEdits.Rearrange(bytes, image.Width, image.Height, middle, default, MaxPixels) is { } cut)
        {
            DecodedImage found = Kept(cut);
            if (found.Width != middle.Width || found.Height != middle.Height)
            {
                throw new InvalidOperationException("JpegEdits cut a photograph to another size.");
            }
        }

        if (JpegEdits.Grey(bytes, image.Width, image.Height, middle, turned, MaxPixels) is { } grey)
        {
            DecodedImage found = Kept(grey);
            if (found.Width != middle.Height || found.Height != middle.Width)
            {
                throw new InvalidOperationException("JpegEdits made a photograph of another size grey.");
            }
        }
    }

    /// <summary>The picture inside an edited file: what it decodes to, without the filling before it.</summary>
    private static DecodedImage Kept(JpegEdit edit)
    {
        // Up to one MCU of filling stands before the picture and one behind it, on each axis.
        DecodedImage all = JpegDecoder.Decode(edit.Bytes, 4 * MaxPixels);
        if (all.Width != edit.Width || all.Height != edit.Height)
        {
            throw new InvalidOperationException("JpegEdits wrote a frame of another size than it says.");
        }

        return ImageEdits.Apply(
            all,
            new PixelWindow(edit.Left, edit.Top, all.Width - edit.Left, all.Height - edit.Top),
            default);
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
