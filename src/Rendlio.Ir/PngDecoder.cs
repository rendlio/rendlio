using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace Rendlio.Ir;

/// <summary>
/// One decoded raster: 8-bit sRGB samples, top-down, row-major, with alpha beside them when the
/// image is not fully opaque.
/// </summary>
/// <remarks>
/// The two planes are separate rather than interleaved because that is the shape both consumers
/// want. FS-07 §6 row 4 writes an image XObject's RGB samples and its alpha as two streams — the
/// second an <c>SMask</c> — so an interleaved buffer would be de-interleaved on the way out; and
/// the PNG back-end's <c>SKImage</c> takes a colour plane it can hand a row stride for.
/// </remarks>
/// <param name="Width">Pixel width, never zero.</param>
/// <param name="Height">Pixel height, never zero.</param>
/// <param name="Rgb">
/// Three bytes per pixel — red, green, blue — row-major from the top-left, so pixel
/// <c>(x, y)</c> starts at <c>((y * Width) + x) * 3</c>. Exactly <c>Width * Height * 3</c> bytes.
/// </param>
/// <param name="Alpha">
/// One byte per pixel, same order, or <see langword="null"/> when every pixel of the image is
/// opaque. Null rather than an all-255 plane: FS-07 §6's table puts an <c>SMask</c> on the
/// with-alpha row only, so "is there an alpha channel to write" is a question the emitter has to
/// be able to ask, and an image whose <c>tRNS</c> chunk happens to make nothing transparent must
/// answer it the same way an image without one does.
/// </param>
public sealed record DecodedImage(int Width, int Height, byte[] Rgb, byte[]? Alpha);

/// <summary>
/// A complete PNG 1.2 decoder: every colour type, every bit depth, both interlace methods, all
/// five scanline filters, written against the format specification and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is first-party, and why it lives in <c>Rendlio.Ir</c>.</b> FS-07 §11 makes the PDF
/// and PNG fronts agree pixel for pixel, and FS-07 §6 row 3 turns a source PNG into
/// <c>FlateDecode</c>'d raw samples inside the PDF — so the samples the two back-ends draw have to
/// be the same numbers, not two decodes that usually agree. FS-00 §4 makes
/// <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> siblings that must not reference each
/// other, so a shared decoder has to sit below both, and FS-07 §1 requires a second
/// <c>IPdfEmitter</c> to be writable against <c>Rendlio.Ir</c> alone. That is the argument RE-691
/// already made for <see cref="SfntGlyphOutlines"/> and FS-07 §4 made before it for
/// <see cref="GlyphPlacement"/>; this is its third application, and the reasoning is the FS's
/// rather than this file's.
/// </para>
/// <para>
/// <b>Skia's decoder is the alternative, and it is ruled out on determinism.</b> Skia's PNG path
/// may colour-manage through skcms, whose transforms are CPU-dispatched SIMD — so the samples that
/// reach a <c>FlateDecode</c> stream could differ between two machines running the same build,
/// which FS-00 §3 R4 does not allow and FS-07 §8's cross-platform byte identity would catch as a
/// failure with no local repro. The code below is integer arithmetic over the file's own bytes,
/// identical on every host by construction. It also costs no package: FS-00 §5's dependency policy
/// and ADR-016's licence gate have nothing new to see.
/// </para>
/// <para>
/// <b>Inflating is the platform's, and that is not a contradiction.</b>
/// <see cref="ZLibStream"/> is the runtime's zlib-ng, and ADR-015 §A measured it across
/// {win-x64, linux-x64} × {net8.0, net10.0}: it is <em>compression</em> that diverges — net8.0
/// spells the same buffer three ways — while decompression is exact, because RFC 1951 leaves a
/// decoder no freedom at all. Every byte this file produces is therefore a function of the input
/// bytes alone.
/// </para>
/// <para>
/// <b>Structure strict, CRC tolerant.</b> The chunk walk refuses a file whose structure the format
/// forbids — <c>IHDR</c> not first, <c>IEND</c> not last, <c>IDAT</c> chunks not contiguous, a
/// chunk length reaching past the end of the input, a palette index with no palette entry behind
/// it — and each refusal names the chunk it is about. It does <em>not</em> recompute a chunk's
/// CRC-32. Nothing downstream of a decode depends on the chunk framing being intact in a way the
/// structural rules do not already establish, and a wrong CRC over otherwise well-formed bytes
/// would cost a renderable image its render for a checksum the format itself calls a detector
/// rather than a gate. The zlib stream's own Adler-32 <em>is</em> checked, because there the
/// checksum covers the samples: <see cref="ZLibStream"/> validates it as the trailer is read, and
/// this decoder reads to the trailer on every image.
/// </para>
/// <para>
/// <b>What it does not do.</b> <c>gAMA</c>, <c>sRGB</c>, <c>iCCP</c>, <c>cHRM</c>, <c>bKGD</c> and
/// <c>pHYs</c> never alter a sample here — <see cref="ImageHeader"/> exposes their presence and
/// what a renderer owes them is FS-07's images question, not this decoder's. Text chunks are
/// skipped by length and never interpreted. JPEG is not decoded here: FS-07 §6 row 1 copies a
/// DCT stream's bytes verbatim rather than re-encoding them, and everything that reads JPEG pixels
/// — row 1's check that its payload decodes, §6 row 2's four-component transcode and §11's
/// raster draw — is <see cref="JpegDecoder"/>'s, which sits beside this type for the same reason.
/// </para>
/// </remarks>
public static class PngDecoder
{
    /// <summary>The eight bytes every PNG opens with (PNG 1.2 §12.11).</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Length, type and CRC — what a chunk costs beyond its payload.</summary>
    private const int ChunkOverhead = 12;

    /// <summary><c>IHDR</c>'s payload is exactly this long (PNG 1.2 §11.2.2).</summary>
    private const int IhdrLength = 13;

    private const uint IhdrTag = ((uint)'I' << 24) | ((uint)'H' << 16) | ((uint)'D' << 8) | 'R';
    private const uint PlteTag = ((uint)'P' << 24) | ((uint)'L' << 16) | ((uint)'T' << 8) | 'E';
    private const uint IdatTag = ((uint)'I' << 24) | ((uint)'D' << 16) | ((uint)'A' << 8) | 'T';
    private const uint IendTag = ((uint)'I' << 24) | ((uint)'E' << 16) | ((uint)'N' << 8) | 'D';
    private const uint TrnsTag = ((uint)'t' << 24) | ((uint)'R' << 16) | ((uint)'N' << 8) | 'S';

    /// <summary>
    /// The <see cref="System.Exception.Data"/> key marking a refusal as one this decoder already
    /// worded, so <see cref="Inflate"/> can tell its own throw from the framework's and restate
    /// only the framework's.
    /// </summary>
    private const string ChunkKey = "Rendlio.Ir.PngDecoder.Chunk";

    /// <summary>
    /// One byte more than an array can hold — what <see cref="RawLength"/> returns in place of a
    /// sum it declined to finish. Not a <c>const</c>, because <see cref="Array.MaxLength"/> is a
    /// property rather than a compile-time constant.
    /// </summary>
    private static readonly long TooLongForAnArray = Array.MaxLength + 1L;

    /// <summary>Adam7's seven passes: first column, first row, column step, row step (PNG 1.2 §8.2).</summary>
    private static readonly (int X, int Y, int XStep, int YStep)[] Adam7 =
    [
        (0, 0, 8, 8),
        (4, 0, 8, 8),
        (0, 4, 4, 8),
        (2, 0, 4, 4),
        (0, 2, 2, 4),
        (1, 0, 2, 2),
        (0, 1, 1, 2),
    ];

    /// <summary>
    /// Decodes a PNG to 8-bit sRGB samples.
    /// </summary>
    /// <param name="png">The encoded image. Attacker-controlled; nothing here trusts it.</param>
    /// <param name="maxPixels">
    /// The most pixels this decoder will admit, compared against <c>width × height</c> before a
    /// single buffer is allocated. Defence in depth rather than the product's limit: FS-12 §11.2's
    /// guard reads <see cref="ImageHeader"/> and never hands an oversized image this far, so a
    /// refusal here means that guard was bypassed.
    /// </param>
    /// <returns>The decoded raster.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes are not a PNG, break one of the format's structural rules, declare a
    /// colour-type/bit-depth pair the format does not define, carry a filter byte above 4, carry a
    /// palette index with no entry behind it, carry image data that is not a decodable zlib stream
    /// or whose Adler-32 does not hold, do not inflate to exactly the samples the header describes,
    /// describe more pixels than <paramref name="maxPixels"/>, or — within a cap large enough to
    /// admit them — need more bytes for their scanlines or their samples than a single array can
    /// hold. Every message names the chunk, or the signature, the violation is in.
    /// </exception>
    /// <remarks>
    /// <b>16-bit samples are reduced to 8-bit by taking the high byte, and that is the FS's
    /// rule rather than this file's choice.</b> FS-07 §6 row 3 states the reduction as
    /// <c>out = v16 >> 8</c> and names the candidate it is not, <c>round(v16 / 257)</c>;
    /// FS-07 OPEN-22, which carried the question while the row named no rounding rule at all,
    /// is resolved on the measurement behind that sentence — desktop Excel's own PDF export
    /// was asked for a 16-bit PNG whose samples straddle the two rules and returned every one
    /// of them truncated. The high byte is truncation — <c>0xFFFF</c> and <c>0xFF7F</c> both
    /// become <c>0xFF</c> — where rounding to nearest (<c>round(v * 255 / 65535)</c>, which is
    /// <c>round(v / 257)</c> and is PNG 1.2 §13.12's rescaling formula) would differ by one count
    /// on 16 256 of the 65 536 values: those whose low byte differs from their high byte by 129
    /// or more, in either direction. Sample depths <em>below</em> 8 are not in that question:
    /// §13.12's formula is exact for 1, 2 and 4 bits — <c>×255</c>, <c>×85</c>, <c>×17</c> — so
    /// there is no choice to make.
    /// </remarks>
    public static DecodedImage Decode(ReadOnlySpan<byte> png, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        if (png.Length < Signature.Length || !png[..Signature.Length].SequenceEqual(Signature))
        {
            throw Refuse("signature", "the eight-byte PNG signature is missing.");
        }

        int at = Signature.Length;
        if (!TryReadChunkHeader(png, at, out int ihdrLength, out uint ihdrType))
        {
            throw Refuse("IHDR", "the file ends before the first chunk.");
        }

        if (ihdrType != IhdrTag)
        {
            throw Refuse("IHDR", "the first chunk is '" + TypeName(ihdrType) + "'; PNG 1.2 §5.6 makes it IHDR.");
        }

        if (ihdrLength != IhdrLength)
        {
            throw Refuse(
                "IHDR",
                "its payload is " + Count(ihdrLength) + " bytes; the format makes it exactly 13.");
        }

        ImageShape shape = ReadShape(png.Slice(at + 8, IhdrLength));

        // Before any allocation, and in long: the product of two ints the format lets reach
        // 2^31-1 each does not fit in one. `checked` is belt and braces over operands this method
        // has already bounded, so the multiplication cannot be the thing that goes wrong quietly.
        long pixels = checked((long)shape.Width * shape.Height);
        if (pixels > maxPixels)
        {
            throw Refuse(
                "IHDR",
                Count(shape.Width) + " x " + Count(shape.Height) + " is " + Count(pixels)
                    + " pixels, above the cap of " + Count(maxPixels) + ".");
        }

        // Divided rather than multiplied: `pixels` is bounded only by the cap the caller chose, and
        // `pixels * 3` overflows a long above one third of its range — where the product of the
        // format's own two limits already sits.
        long rawLength = RawLength(shape);
        if (pixels > Array.MaxLength / 3 || rawLength > Array.MaxLength)
        {
            throw Refuse(
                "IHDR",
                Count(shape.Width) + " x " + Count(shape.Height) + " at " + Count(shape.BitDepth)
                    + " bits needs more bytes than one array can hold.");
        }

        Chunks chunks = WalkChunks(png, at + ChunkOverhead + IhdrLength, shape);
        byte[] raw = Inflate(png, chunks.Idat, (int)rawLength);

        return Expand(raw, shape, chunks);
    }

    /// <summary>What <c>IHDR</c> said, validated.</summary>
    /// <param name="Width">Pixel width.</param>
    /// <param name="Height">Pixel height.</param>
    /// <param name="BitDepth">Bits per sample.</param>
    /// <param name="ColorType">The colour type.</param>
    /// <param name="Interlaced">Whether Adam7 is in force.</param>
    private readonly record struct ImageShape(int Width, int Height, int BitDepth, int ColorType, bool Interlaced)
    {
        /// <summary>Samples per pixel — one for an indexed image, the index.</summary>
        internal int Channels => ImageHeader.PngComponents(ColorType);

        /// <summary>Bits one pixel occupies in a scanline.</summary>
        internal int BitsPerPixel => Channels * BitDepth;
    }

    /// <summary>The chunks a decode needs, gathered by the walk.</summary>
    /// <param name="Idat">Every <c>IDAT</c> payload, in file order, as (offset, length) into the input.</param>
    /// <param name="Palette">The <c>PLTE</c> payload, or empty.</param>
    /// <param name="Transparency">The <c>tRNS</c> payload, or empty.</param>
    private readonly record struct Chunks(
        List<(int Offset, int Length)> Idat,
        byte[] Palette,
        byte[] Transparency);

    /// <summary>Reads and validates an <c>IHDR</c> payload.</summary>
    /// <param name="ihdr">The thirteen bytes.</param>
    /// <returns>The shape.</returns>
    /// <exception cref="InvalidDataException">Any field is one the format does not define.</exception>
    private static ImageShape ReadShape(ReadOnlySpan<byte> ihdr)
    {
        uint width = BinaryPrimitives.ReadUInt32BigEndian(ihdr);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(ihdr[4..]);
        int bitDepth = ihdr[8];
        int colorType = ihdr[9];
        int compression = ihdr[10];
        int filterMethod = ihdr[11];
        int interlace = ihdr[12];

        if (width == 0 || width > int.MaxValue || height == 0 || height > int.MaxValue)
        {
            throw Refuse(
                "IHDR",
                "its dimensions are " + Count(width) + " x " + Count(height)
                    + "; the format admits 1 to 2147483647 in each.");
        }

        if (!ImageHeader.IsPngColorTypeAndDepth(colorType, bitDepth))
        {
            throw Refuse(
                "IHDR",
                "colour type " + Count(colorType) + " with bit depth " + Count(bitDepth)
                    + " is not a pair PNG 1.2 §11.2.2 defines.");
        }

        if (compression != 0)
        {
            throw Refuse("IHDR", "compression method " + Count(compression) + "; the format defines only 0.");
        }

        if (filterMethod != 0)
        {
            throw Refuse("IHDR", "filter method " + Count(filterMethod) + "; the format defines only 0.");
        }

        if (interlace > 1)
        {
            throw Refuse("IHDR", "interlace method " + Count(interlace) + "; the format defines 0 and 1.");
        }

        return new ImageShape((int)width, (int)height, bitDepth, colorType, interlace == 1);
    }

    /// <summary>
    /// Walks every chunk after <c>IHDR</c>, enforcing the structural rules and collecting what a
    /// decode needs.
    /// </summary>
    /// <param name="png">The encoded image.</param>
    /// <param name="start">Offset of the chunk after <c>IHDR</c>.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <returns>The gathered chunks.</returns>
    /// <exception cref="InvalidDataException">A structural rule is broken.</exception>
    private static Chunks WalkChunks(ReadOnlySpan<byte> png, int start, ImageShape shape)
    {
        List<(int Offset, int Length)> idat = [];
        byte[] palette = [];
        byte[] transparency = [];
        bool sawPalette = false;
        bool sawTransparency = false;
        bool sawEnd = false;
        bool idatClosed = false;

        int at = start;
        while (!sawEnd)
        {
            if (!TryReadChunkHeader(png, at, out int length, out uint type))
            {
                throw Refuse(
                    "IEND",
                    at >= png.Length
                        ? "the file ends without one; PNG 1.2 §5.6 makes it the last chunk."
                        : "a chunk at offset " + Count(at) + " declares a length that runs past the end of the file.");
            }

            int payloadOffset = at + 8;
            ReadOnlySpan<byte> payload = png.Slice(payloadOffset, length);
            at += ChunkOverhead + length;

            switch (type)
            {
                case IhdrTag:
                    throw Refuse("IHDR", "a second one; the format admits exactly one.");

                case PlteTag:
                    if (sawPalette)
                    {
                        throw Refuse("PLTE", "a second one; the format admits at most one.");
                    }

                    if (idat.Count > 0)
                    {
                        throw Refuse("PLTE", "it follows IDAT; the format puts it before the image data.");
                    }

                    sawPalette = true;
                    palette = ReadPalette(payload, shape);
                    break;

                case TrnsTag:
                    if (sawTransparency)
                    {
                        throw Refuse("tRNS", "a second one; the format admits at most one.");
                    }

                    if (idat.Count > 0)
                    {
                        throw Refuse("tRNS", "it follows IDAT; the format puts it before the image data.");
                    }

                    sawTransparency = true;
                    transparency = ReadTransparency(payload, shape, palette.Length / 3);
                    break;

                case IdatTag:
                    if (idatClosed)
                    {
                        throw Refuse("IDAT", "the IDAT chunks are not contiguous; the format requires they be.");
                    }

                    idat.Add((payloadOffset, length));
                    break;

                case IendTag:
                    if (length != 0)
                    {
                        throw Refuse("IEND", "its payload is " + Count(length) + " bytes; the format makes it empty.");
                    }

                    sawEnd = true;
                    break;

                default:
                    // Every other chunk — ancillary colour, timestamps, text of any length — is
                    // skipped by its declared length and never interpreted. Its only bound is the
                    // one TryReadChunkHeader already applied: it has to fit inside the input.
                    break;
            }

            if (type != IdatTag && idat.Count > 0)
            {
                idatClosed = true;
            }
        }

        if (at != png.Length)
        {
            throw Refuse(
                "IEND",
                Count(png.Length - at) + " bytes follow it; PNG 1.2 §5.6 makes IEND the last chunk of the file.");
        }

        if (idat.Count == 0)
        {
            throw Refuse("IDAT", "the file carries none; there is no image data to decode.");
        }

        if (shape.ColorType == 3 && !sawPalette)
        {
            throw Refuse("PLTE", "an indexed image (colour type 3) carries none; the format requires one.");
        }

        return new Chunks(idat, palette, transparency);
    }

    /// <summary>Validates a <c>PLTE</c> payload against the colour type that has to live with it.</summary>
    /// <param name="payload">The chunk payload.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <returns>The payload, copied out of the input.</returns>
    /// <exception cref="InvalidDataException">The palette is one this colour type cannot have.</exception>
    private static byte[] ReadPalette(ReadOnlySpan<byte> payload, ImageShape shape)
    {
        if (shape.ColorType is 0 or 4)
        {
            throw Refuse(
                "PLTE",
                "a greyscale image (colour type " + Count(shape.ColorType) + ") carries one; the format forbids it.");
        }

        if (payload.Length == 0 || payload.Length % 3 != 0 || payload.Length > 256 * 3)
        {
            throw Refuse(
                "PLTE",
                "its payload is " + Count(payload.Length)
                    + " bytes; the format makes it three bytes per entry, 1 to 256 entries.");
        }

        // An indexed image's indices are bounded by the entry count, so a palette with fewer
        // entries than the bit depth can address is legal and an index past its end is not.
        return payload.ToArray();
    }

    /// <summary>Validates a <c>tRNS</c> payload against the colour type that has to live with it.</summary>
    /// <param name="payload">The chunk payload.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <param name="paletteEntries">How many entries <c>PLTE</c> declared, when there is one.</param>
    /// <returns>The payload, copied out of the input.</returns>
    /// <exception cref="InvalidDataException">The chunk is one this colour type cannot have.</exception>
    private static byte[] ReadTransparency(ReadOnlySpan<byte> payload, ImageShape shape, int paletteEntries)
    {
        // The last arm is the legal case, the short tRNS included: a palette's remaining entries
        // are opaque (PNG 1.2 §11.3.2.1), read at the point of use rather than padded here.
        return shape.ColorType switch
        {
            0 when payload.Length != 2 => throw Refuse(
                "tRNS",
                "its payload is " + Count(payload.Length)
                    + " bytes; for a greyscale image the format makes it one two-byte sample."),

            2 when payload.Length != 6 => throw Refuse(
                "tRNS",
                "its payload is " + Count(payload.Length)
                    + " bytes; for a truecolour image the format makes it three two-byte samples."),

            3 when payload.Length > paletteEntries => throw Refuse(
                "tRNS",
                "it carries " + Count(payload.Length) + " alpha values for a palette of "
                    + Count(paletteEntries) + " entries; the format admits no more than one each."),

            4 or 6 => throw Refuse(
                "tRNS",
                "colour type " + Count(shape.ColorType)
                    + " already carries an alpha channel; the format forbids it."),

            _ => payload.ToArray(),
        };
    }

    /// <summary>
    /// How many bytes the concatenated <c>IDAT</c> streams have to inflate to, exactly: one filter
    /// byte plus a packed scanline per row, over the one image or over Adam7's seven passes.
    /// </summary>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <returns>
    /// The byte count when an array could hold it, and otherwise a value above
    /// <see cref="Array.MaxLength"/> — the sum is abandoned at the first step that clears that bar,
    /// which is the only question <see cref="Decode"/> asks of an over-long image. Saturating is
    /// what keeps this arithmetic in range rather than a shortcut: the format admits a row of
    /// 2<sup>34</sup> bytes (2<sup>31</sup>−1 pixels at 64 bits each) and 2<sup>31</sup>−1 of them,
    /// whose exact product is about 3.7 × 10<sup>19</sup> and does not fit in a
    /// <see cref="long"/> either.
    /// </returns>
    private static long RawLength(ImageShape shape)
    {
        if (!shape.Interlaced)
        {
            return PassLength(shape.Height, RowBytes(shape.Width, shape.BitsPerPixel));
        }

        long total = 0;
        for (int pass = 0; pass < Adam7.Length; pass++)
        {
            int width = PassExtent(shape.Width, Adam7[pass].X, Adam7[pass].XStep);
            int height = PassExtent(shape.Height, Adam7[pass].Y, Adam7[pass].YStep);

            // A pass narrower or shorter than its starting offset contributes nothing at all — not
            // even a filter byte (PNG 1.2 §8.2). Every image below 8 pixels in one axis has such
            // passes, and a decoder that allowed them a row would be off by that many bytes for the
            // whole rest of the stream.
            if (width > 0 && height > 0)
            {
                total += PassLength(height, RowBytes(width, shape.BitsPerPixel));
                if (total > Array.MaxLength)
                {
                    return TooLongForAnArray;
                }
            }
        }

        return total;

        // One pass: its rows, each a filter byte plus the packed scanline. Saturates instead of
        // multiplying whenever the product would pass the bar, so neither operand's size can turn
        // the answer into a small number — which is exactly how a 66-byte header used to buy
        // itself a two-gigabyte allocation.
        static long PassLength(int height, long rowBytes)
        {
            long stride = 1 + rowBytes;
            return stride > Array.MaxLength || height > Array.MaxLength / stride
                ? TooLongForAnArray
                : height * stride;
        }
    }

    /// <summary>How many pixels of one axis an Adam7 pass covers.</summary>
    /// <param name="extent">The image's width or height.</param>
    /// <param name="first">The pass's first column or row.</param>
    /// <param name="step">The pass's column or row step.</param>
    /// <returns>The pass's width or height, possibly zero.</returns>
    private static int PassExtent(int extent, int first, int step) =>
        extent > first ? ((extent - first - 1) / step) + 1 : 0;

    /// <summary>Bytes one packed scanline of <paramref name="width"/> pixels occupies.</summary>
    /// <param name="width">Pixels in the row.</param>
    /// <param name="bitsPerPixel">Bits one pixel occupies.</param>
    /// <returns>
    /// The byte count, rounded up. <see cref="long"/>, and not narrowed here: at the format's own
    /// limits a row is up to 2<sup>34</sup> bytes — 2<sup>31</sup>−1 pixels of colour type 6 at
    /// depth 16 — so an <see cref="int"/> is the wrong width for the answer even though every row
    /// this decoder goes on to allocate for fits in one.
    /// </returns>
    private static long RowBytes(int width, int bitsPerPixel) =>
        (((long)width * bitsPerPixel) + 7) / 8;

    /// <summary>
    /// Inflates the concatenated <c>IDAT</c> payloads to exactly the length the header describes.
    /// </summary>
    /// <param name="png">The encoded image.</param>
    /// <param name="idat">The <c>IDAT</c> payload ranges, in file order.</param>
    /// <param name="rawLength">What <see cref="RawLength"/> computed.</param>
    /// <returns>The filtered scanlines.</returns>
    /// <exception cref="InvalidDataException">
    /// The stream is not a zlib stream, its Adler-32 does not hold, or it does not produce exactly
    /// <paramref name="rawLength"/> bytes.
    /// </exception>
    /// <remarks>
    /// <b>Exactly, in both directions, and that is the decompression-bomb guard as well as a
    /// correctness check.</b> One byte fewer than the header describes is a truncated image; one
    /// byte more is a header that disagrees with its data. Reading <c>rawLength + 1</c> and no
    /// further means a stream that claims to inflate to a terabyte costs this decoder the buffer
    /// the header already justified and not a byte more — and reading that one extra byte is also
    /// what drives <see cref="ZLibStream"/> through its trailer, so the Adler-32 over the samples
    /// is checked rather than skipped.
    /// </remarks>
    private static byte[] Inflate(ReadOnlySpan<byte> png, List<(int Offset, int Length)> idat, int rawLength)
    {
        int total = 0;
        foreach ((int _, int length) in idat)
        {
            total += length;
        }

        byte[] compressed = new byte[total];
        int written = 0;
        foreach ((int offset, int length) in idat)
        {
            png.Slice(offset, length).CopyTo(compressed.AsSpan(written));
            written += length;
        }

        byte[] raw = new byte[rawLength];
        try
        {
            using var source = new MemoryStream(compressed, writable: false);
            using var inflater = new ZLibStream(source, CompressionMode.Decompress);

            int read = inflater.ReadAtLeast(raw, rawLength, throwOnEndOfStream: false);
            if (read != rawLength)
            {
                throw Refuse(
                    "IDAT",
                    "it inflates to " + Count(read) + " bytes; the header describes " + Count(rawLength) + ".");
            }

            Span<byte> beyond = stackalloc byte[1];
            if (inflater.Read(beyond) != 0)
            {
                throw Refuse(
                    "IDAT",
                    "it inflates to more than the " + Count(rawLength) + " bytes the header describes.");
            }
        }
        catch (InvalidDataException ex) when (ex.Data.Contains(ChunkKey))
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // ZLibStream's own refusals — a bad zlib header, a broken deflate stream, a trailer
            // whose Adler-32 does not match — arrive with a message that names none of this, so
            // they are restated against the chunk they came out of and carried as the cause. A header
            // that asks for a preset dictionary is an IOException and not an InvalidDataException.
            throw Refuse("IDAT", "its zlib stream does not decode: " + ex.Message, ex);
        }

        return raw;
    }

    /// <summary>
    /// Un-filters the scanlines and expands them to 8-bit RGB, with alpha beside it when anything
    /// in the image is not opaque.
    /// </summary>
    /// <param name="raw">The inflated, still-filtered scanlines.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <param name="chunks">The palette and transparency chunks, when there are any.</param>
    /// <returns>The decoded raster.</returns>
    /// <exception cref="InvalidDataException">A filter byte or a palette index is out of range.</exception>
    private static DecodedImage Expand(byte[] raw, ImageShape shape, Chunks chunks)
    {
        byte[] rgb = new byte[(long)shape.Width * shape.Height * 3];

        // The alpha plane is allocated only where one can exist. For colour types 0, 2 and 3 that
        // is exactly "there is a tRNS chunk"; for 4 and 6 the channel is in the samples. An image
        // whose plane turns out to be all-255 loses it again at the end of this method.
        bool mayHaveAlpha = shape.ColorType is 4 or 6 || chunks.Transparency.Length > 0;
        byte[]? alpha = mayHaveAlpha ? new byte[(long)shape.Width * shape.Height] : null;
        if (alpha is not null)
        {
            alpha.AsSpan().Fill(byte.MaxValue);
        }

        int filterBpp = Math.Max(1, shape.BitsPerPixel / 8);
        int consumed = 0;

        if (shape.Interlaced)
        {
            for (int pass = 0; pass < Adam7.Length; pass++)
            {
                (int firstX, int firstY, int stepX, int stepY) = Adam7[pass];
                int passWidth = PassExtent(shape.Width, firstX, stepX);
                int passHeight = PassExtent(shape.Height, firstY, stepY);
                if (passWidth == 0 || passHeight == 0)
                {
                    continue;
                }

                consumed += ExpandPass(
                    raw.AsSpan(consumed),
                    shape,
                    chunks,
                    rgb,
                    alpha,
                    filterBpp,
                    passWidth,
                    passHeight,
                    firstX,
                    firstY,
                    stepX,
                    stepY);
            }
        }
        else
        {
            _ = ExpandPass(
                raw.AsSpan(),
                shape,
                chunks,
                rgb,
                alpha,
                filterBpp,
                shape.Width,
                shape.Height,
                firstX: 0,
                firstY: 0,
                stepX: 1,
                stepY: 1);
        }

        return new DecodedImage(shape.Width, shape.Height, rgb, IsOpaque(alpha) ? null : alpha);
    }

    /// <summary>Whether every byte of the plane is 255 — or there is no plane at all.</summary>
    /// <param name="alpha">The alpha plane, or null.</param>
    /// <returns>Whether the image is fully opaque.</returns>
    private static bool IsOpaque(byte[]? alpha)
    {
        if (alpha is null)
        {
            return true;
        }

        foreach (byte value in alpha)
        {
            if (value != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Un-filters and expands one pass — the whole image when the file is not interlaced, in which
    /// case the pass steps by one from the origin.
    /// </summary>
    /// <param name="raw">The pass's scanlines, from its first filter byte.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <param name="chunks">The palette and transparency chunks.</param>
    /// <param name="rgb">The colour plane being written.</param>
    /// <param name="alpha">The alpha plane, when one exists.</param>
    /// <param name="filterBpp">The filter's byte distance to the pixel on the left.</param>
    /// <param name="passWidth">Pixels per row of this pass.</param>
    /// <param name="passHeight">Rows in this pass.</param>
    /// <param name="firstX">The pass's first image column.</param>
    /// <param name="firstY">The pass's first image row.</param>
    /// <param name="stepX">Image columns between two pass pixels.</param>
    /// <param name="stepY">Image rows between two pass rows.</param>
    /// <returns>How many raw bytes the pass consumed.</returns>
    /// <exception cref="InvalidDataException">A filter byte or a palette index is out of range.</exception>
    private static int ExpandPass(
        ReadOnlySpan<byte> raw,
        ImageShape shape,
        Chunks chunks,
        byte[] rgb,
        byte[]? alpha,
        int filterBpp,
        int passWidth,
        int passHeight,
        int firstX,
        int firstY,
        int stepX,
        int stepY)
    {
        // `checked` asserts an invariant rather than guarding an input: Decode has already had
        // RawLength agree that every row of every pass, plus its filter byte, fits inside one
        // array. If that ever stops being true this throws where the old narrowing silently
        // wrapped, and the wrap is what this line is here to make impossible.
        int rowBytes = checked((int)RowBytes(passWidth, shape.BitsPerPixel));
        byte[] current = new byte[rowBytes];
        byte[] previous = new byte[rowBytes];
        int offset = 0;

        for (int row = 0; row < passHeight; row++)
        {
            byte filter = raw[offset];
            raw.Slice(offset + 1, rowBytes).CopyTo(current);
            offset += 1 + rowBytes;

            Unfilter(filter, current, previous, filterBpp);
            EmitRow(current, shape, chunks, rgb, alpha, passWidth, firstX, firstY + (row * stepY), stepX);

            (previous, current) = (current, previous);
        }

        return offset;
    }

    /// <summary>Reverses one of PNG 1.2 §9.2's five scanline filters, in place.</summary>
    /// <param name="filter">The filter byte that preceded the row.</param>
    /// <param name="current">The filtered row, unfiltered on return.</param>
    /// <param name="previous">The row above, already unfiltered; all zero for the first row.</param>
    /// <param name="bpp">Bytes to the pixel on the left — <c>max(1, bitsPerPixel / 8)</c>.</param>
    /// <exception cref="InvalidDataException">The filter byte is above 4.</exception>
    private static void Unfilter(byte filter, Span<byte> current, ReadOnlySpan<byte> previous, int bpp)
    {
        switch (filter)
        {
            case 0:
                break;

            case 1:
                for (int index = bpp; index < current.Length; index++)
                {
                    current[index] = (byte)(current[index] + current[index - bpp]);
                }

                break;

            case 2:
                for (int index = 0; index < current.Length; index++)
                {
                    current[index] = (byte)(current[index] + previous[index]);
                }

                break;

            case 3:
                for (int index = 0; index < current.Length; index++)
                {
                    int left = index >= bpp ? current[index - bpp] : 0;
                    current[index] = (byte)(current[index] + ((left + previous[index]) / 2));
                }

                break;

            case 4:
                for (int index = 0; index < current.Length; index++)
                {
                    int left = index >= bpp ? current[index - bpp] : 0;
                    int upLeft = index >= bpp ? previous[index - bpp] : 0;
                    current[index] = (byte)(current[index] + Paeth(left, previous[index], upLeft));
                }

                break;

            default:
                throw Refuse(
                    "IDAT",
                    "a scanline carries filter type " + Count(filter) + "; PNG 1.2 §9.2 defines 0 to 4.");
        }
    }

    /// <summary>PNG 1.2 §9.4's Paeth predictor.</summary>
    /// <param name="left">The byte to the left.</param>
    /// <param name="above">The byte above.</param>
    /// <param name="upperLeft">The byte above and to the left.</param>
    /// <returns>Whichever of the three the estimate is closest to.</returns>
    private static int Paeth(int left, int above, int upperLeft)
    {
        int estimate = left + above - upperLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceAbove = Math.Abs(estimate - above);
        int distanceUpperLeft = Math.Abs(estimate - upperLeft);

        // The order of the comparisons is the specification's and is not a tie-break to tidy: on a
        // tie the predictor takes left, then above, then upper-left, and an encoder that filtered
        // with one order cannot be undone with another.
        if (distanceLeft <= distanceAbove && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceAbove <= distanceUpperLeft ? above : upperLeft;
    }

    /// <summary>Expands one unfiltered scanline into the image planes.</summary>
    /// <param name="row">The unfiltered, still packed scanline.</param>
    /// <param name="shape">What <c>IHDR</c> said.</param>
    /// <param name="chunks">The palette and transparency chunks.</param>
    /// <param name="rgb">The colour plane being written.</param>
    /// <param name="alpha">The alpha plane, when one exists.</param>
    /// <param name="passWidth">Pixels in this row.</param>
    /// <param name="firstX">The image column the row's first pixel lands on.</param>
    /// <param name="imageRow">The image row this pass row lands on.</param>
    /// <param name="stepX">Image columns between two pass pixels.</param>
    /// <exception cref="InvalidDataException">A palette index has no entry behind it.</exception>
    private static void EmitRow(
        ReadOnlySpan<byte> row,
        ImageShape shape,
        Chunks chunks,
        byte[] rgb,
        byte[]? alpha,
        int passWidth,
        int firstX,
        int imageRow,
        int stepX)
    {
        int depth = shape.BitDepth;
        int channels = shape.Channels;

        for (int pixel = 0; pixel < passWidth; pixel++)
        {
            int column = firstX + (pixel * stepX);
            long target = ((long)imageRow * shape.Width) + column;
            int first = pixel * channels;

            (byte red, byte green, byte blue, byte opacity) = shape.ColorType switch
            {
                0 => Greyscale(row, first, depth, chunks.Transparency),
                2 => Truecolour(row, first, depth, chunks.Transparency),
                3 => Indexed(row, first, depth, chunks),
                4 => GreyscaleAlpha(row, first, depth),
                _ => Rgba(row, first, depth),
            };

            rgb[target * 3] = red;
            rgb[(target * 3) + 1] = green;
            rgb[(target * 3) + 2] = blue;
            if (alpha is not null)
            {
                alpha[target] = opacity;
            }
        }
    }

    /// <summary>Colour type 0 — one grey sample, transparent where a colour key matches it.</summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="first">The pixel's first sample index.</param>
    /// <param name="depth">Bits per sample.</param>
    /// <param name="transparency">The <c>tRNS</c> payload, or empty.</param>
    /// <returns>The pixel.</returns>
    /// <remarks>
    /// The key is matched on the <em>source</em> sample, before the reduction to eight bits: two
    /// distinct 16-bit greys share a high byte, so matching afterwards would make a neighbouring
    /// grey transparent as well (PNG 1.2 §11.3.2.1).
    /// </remarks>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Greyscale(
        ReadOnlySpan<byte> row,
        int first,
        int depth,
        ReadOnlySpan<byte> transparency)
    {
        int grey = Sample(row, first, depth);
        byte value = ToEightBit(grey, depth);
        bool keyed = transparency.Length == 2 && grey == BinaryPrimitives.ReadUInt16BigEndian(transparency);
        return (value, value, value, keyed ? (byte)0 : byte.MaxValue);
    }

    /// <summary>Colour type 2 — three samples, transparent where a colour key matches all three.</summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="first">The pixel's first sample index.</param>
    /// <param name="depth">Bits per sample.</param>
    /// <param name="transparency">The <c>tRNS</c> payload, or empty.</param>
    /// <returns>The pixel.</returns>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Truecolour(
        ReadOnlySpan<byte> row,
        int first,
        int depth,
        ReadOnlySpan<byte> transparency)
    {
        int sourceRed = Sample(row, first, depth);
        int sourceGreen = Sample(row, first + 1, depth);
        int sourceBlue = Sample(row, first + 2, depth);

        // Matched on the source samples, for the reason Greyscale gives.
        bool keyed = transparency.Length == 6 &&
            sourceRed == BinaryPrimitives.ReadUInt16BigEndian(transparency) &&
            sourceGreen == BinaryPrimitives.ReadUInt16BigEndian(transparency[2..]) &&
            sourceBlue == BinaryPrimitives.ReadUInt16BigEndian(transparency[4..]);

        return (
            ToEightBit(sourceRed, depth),
            ToEightBit(sourceGreen, depth),
            ToEightBit(sourceBlue, depth),
            keyed ? (byte)0 : byte.MaxValue);
    }

    /// <summary>Colour type 3 — one palette index, with <c>tRNS</c> as a per-entry alpha table.</summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="first">The pixel's first sample index.</param>
    /// <param name="depth">Bits per sample.</param>
    /// <param name="chunks">The palette and transparency chunks.</param>
    /// <returns>The pixel.</returns>
    /// <exception cref="InvalidDataException">The index has no entry behind it.</exception>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Indexed(
        ReadOnlySpan<byte> row,
        int first,
        int depth,
        Chunks chunks)
    {
        int index = Sample(row, first, depth);
        if (index * 3 >= chunks.Palette.Length)
        {
            throw Refuse(
                "PLTE",
                "a pixel names palette entry " + Count(index) + " and the palette has "
                    + Count(chunks.Palette.Length / 3) + ".");
        }

        // A tRNS shorter than the palette leaves the entries past its end fully opaque
        // (PNG 1.2 §11.3.2.1), which is the legal case rather than a tolerance.
        byte opacity = index < chunks.Transparency.Length ? chunks.Transparency[index] : byte.MaxValue;

        return (
            chunks.Palette[index * 3],
            chunks.Palette[(index * 3) + 1],
            chunks.Palette[(index * 3) + 2],
            opacity);
    }

    /// <summary>Colour type 4 — a grey sample and an alpha sample.</summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="first">The pixel's first sample index.</param>
    /// <param name="depth">Bits per sample.</param>
    /// <returns>The pixel.</returns>
    private static (byte Red, byte Green, byte Blue, byte Opacity) GreyscaleAlpha(
        ReadOnlySpan<byte> row,
        int first,
        int depth)
    {
        byte value = ToEightBit(Sample(row, first, depth), depth);
        return (value, value, value, ToEightBit(Sample(row, first + 1, depth), depth));
    }

    /// <summary>Colour type 6 — three colour samples and an alpha sample.</summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="first">The pixel's first sample index.</param>
    /// <param name="depth">Bits per sample.</param>
    /// <returns>The pixel.</returns>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Rgba(
        ReadOnlySpan<byte> row,
        int first,
        int depth) =>
        (
            ToEightBit(Sample(row, first, depth), depth),
            ToEightBit(Sample(row, first + 1, depth), depth),
            ToEightBit(Sample(row, first + 2, depth), depth),
            ToEightBit(Sample(row, first + 3, depth), depth));

    /// <summary>
    /// Reads one sample out of a packed scanline, at the file's own depth.
    /// </summary>
    /// <param name="row">The unfiltered scanline.</param>
    /// <param name="index">The sample's index across the row, counting every channel.</param>
    /// <param name="bitDepth">Bits per sample.</param>
    /// <returns>The sample, 0 to <c>2^bitDepth - 1</c>.</returns>
    private static int Sample(ReadOnlySpan<byte> row, int index, int bitDepth) => bitDepth switch
    {
        16 => BinaryPrimitives.ReadUInt16BigEndian(row[(index * 2)..]),
        8 => row[index],

        // Sub-byte samples are packed most-significant first, left to right (PNG 1.2 §7.2).
        _ => (row[index / (8 / bitDepth)] >> (8 - bitDepth - (bitDepth * (index % (8 / bitDepth))))) & ((1 << bitDepth) - 1),
    };

    /// <summary>
    /// Brings a sample to eight bits: PNG 1.2 §13.12's rescaling, exact below eight bits, and the
    /// high byte at sixteen (FS-07 OPEN-22 — see <see cref="Decode"/>).
    /// </summary>
    /// <param name="sample">The sample at its source depth.</param>
    /// <param name="bitDepth">That depth.</param>
    /// <returns>The 8-bit sample.</returns>
    private static byte ToEightBit(int sample, int bitDepth) => bitDepth switch
    {
        16 => (byte)(sample >> 8),
        8 => (byte)sample,
        4 => (byte)(sample * 17),
        2 => (byte)(sample * 85),
        _ => (byte)(sample * 255),
    };

    /// <summary>Reads the length and type of the chunk at <paramref name="at"/>, when one fits.</summary>
    /// <param name="png">The encoded image.</param>
    /// <param name="at">Offset of the chunk's four length bytes.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="type">The four type bytes as one big-endian word.</param>
    /// <returns>Whether a whole chunk — length, type, payload and CRC — is inside the input.</returns>
    private static bool TryReadChunkHeader(ReadOnlySpan<byte> png, int at, out int length, out uint type)
    {
        length = 0;
        type = 0;

        // 8L rather than 8: the negative case is settled to the left, so an int sum that wrapped —
        // `at` above int.MaxValue - 8 — would come out negative, clear this comparison, and leave
        // the slice below, or the read behind it, to throw rather than returning false. Out of
        // reach of a byte[] and in reach of a span over native memory. Both sums of this method are
        // formed in long, this one and the one below. The copy in
        // ImageHeader.TryReadChunkHeader is the same; the two are a pair.
        if (at < 0 || at + 8L > png.Length)
        {
            return false;
        }

        uint declared = BinaryPrimitives.ReadUInt32BigEndian(png[at..]);
        if (declared > int.MaxValue || at + (long)ChunkOverhead + declared > png.Length)
        {
            return false;
        }

        length = (int)declared;
        type = BinaryPrimitives.ReadUInt32BigEndian(png[(at + 4)..]);
        return true;
    }

    /// <summary>Builds the one exception type this decoder raises, naming the chunk it is about.</summary>
    /// <param name="chunk">The chunk type, or <c>signature</c>.</param>
    /// <param name="detail">What is wrong with it, as a sentence.</param>
    /// <param name="cause">The framework exception underneath, when there is one.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException Refuse(string chunk, string detail, Exception? cause = null)
    {
        var refusal = new InvalidDataException("PNG " + chunk + ": " + detail, cause);
        refusal.Data[ChunkKey] = chunk;
        return refusal;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Spells a walked chunk type back as its four ASCII letters, for a diagnostic.</summary>
    /// <param name="type">The type word.</param>
    /// <returns>The four letters, with anything unprintable shown as a question mark.</returns>
    private static string TypeName(uint type)
    {
        Span<char> letters = stackalloc char[4];
        for (int index = 0; index < letters.Length; index++)
        {
            int value = (int)((type >> (8 * (3 - index))) & 0xFF);
            letters[index] = value is >= 0x20 and < 0x7F ? (char)value : '?';
        }

        return new string(letters);
    }
}
