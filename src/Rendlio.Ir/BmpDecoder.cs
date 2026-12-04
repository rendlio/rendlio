using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace Rendlio.Ir;

/// <summary>
/// A Windows BMP / DIB decoder: the four header versions Win32 defines, every bit count from 1 to
/// 32, both run-length encodings, and <c>BI_BITFIELDS</c> channel masks — written against the
/// format specification and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the three raster decoders and the encoder beside them are first-party.</b> FS-01 §2.1
/// says a BMP, GIF or TIFF media part is "decoded by <c>Rendlio.Ir</c>'s first-party decoders and
/// re-encoded as PNG with stored deflate". That clause read "decoded via SkiaSharp" until RE-1234,
/// and four facts make the earlier wording unimplementable, none of them a reading of Excel's
/// behaviour — they are facts about this toolchain, so the FS <em>rule</em> (lossless re-encode to
/// PNG, W4101, <c>rendered</c>) did not move and only the means did. §2.1 carries them; they are
/// restated here because they are what this file's shape is for:
/// </para>
/// <list type="number">
/// <item><description>
/// <b>Skia has no TIFF codec.</b> <c>SkCodec</c> handles BMP, GIF, ICO, JPEG, PNG, WBMP, WebP and
/// the platform's HEIF/AVIF, and that is the whole list — so one of the three formats §2.1 names
/// has no decoder behind that sentence at all.
/// </description></item>
/// <item><description>
/// <b>The model stage carries no SkiaSharp and must not gain one.</b> The transcode happens where a
/// media part is classified — <c>Rendlio.Ooxml</c> and the images module above it — and FS-00 §4's
/// module graph does not let either reference the rasteriser. That is the same argument FS-12 §11.2
/// already made when it replaced its own "query <c>SKCodec</c>" clause with
/// <see cref="ImageHeader"/>.
/// </description></item>
/// <item><description>
/// <b>A re-encode through a native zlib is not byte-stable.</b> ADR-015 §A measured compression
/// diverging across {win-x64, linux-x64} × {net8.0, net10.0} while decompression stayed exact. The
/// transcoded payload lands in an <c>--emit-ir</c> golden as base64 (FS-08 §3), so a compressor's
/// tuning would be a golden that differs between two machines running the same build — which FS-00
/// §3 R4 does not allow. <see cref="PngEncoder"/> writes stored deflate blocks for that reason.
/// </description></item>
/// <item><description>
/// <b>First-party code is fuzzable in process.</b> FS-12 §14.3's non-target clause is about whose
/// code it is, not about what the format is; these three decoders parse attacker-controlled bytes
/// out of a workbook (§2) with no guard in front of them, so they are targets —
/// <c>fuzz-bmp-decode</c>, <c>fuzz-gif-decode</c> and <c>fuzz-tiff-decode</c> in §14.1's table.
/// </description></item>
/// </list>
/// <para>
/// They live in <c>Rendlio.Ir</c> beside <see cref="PngDecoder"/> and <see cref="ImageHeader"/> for
/// the reason that type's remarks give: FS-00 §4 makes <c>Rendlio.Render.Pdf</c> and
/// <c>Rendlio.Render.Png</c> siblings that may not reference each other, so anything both back-ends
/// and the model stage need sits below all three.
/// </para>
/// <para>
/// <b>Structure strict.</b> Every field this decoder reads is validated against the format, every
/// offset is checked against the input's own length before it is used, and every refusal is an
/// <see cref="InvalidDataException"/> naming the structure it is about — the same contract
/// <see cref="PngDecoder"/> states, and what keeps the fuzz target's declared set a single type.
/// Nothing is tolerated on the grounds that a viewer tolerates it: a file this decoder refuses is
/// one FS-01 §2.1's caller reports as unsupported with the detail, which is a sentence in the
/// compatibility report rather than a guess at pixels.
/// </para>
/// <para>
/// <b>What it does not do.</b> <c>BI_JPEG</c> and <c>BI_PNG</c> (compression 4 and 5) carry a whole
/// other file inside the pixel array and are refused by name rather than delegated; the OS/2 2.x
/// header (<c>BITMAPCOREHEADER2</c>, 64 bytes) is refused by name as well, because its field layout
/// diverges from Win32's after <c>biCompression</c> and reading it as a
/// <c>BITMAPINFOHEADER</c> would silently produce a different image. The colour-space fields a V4 or
/// V5 header carries — <c>bV4CSType</c>, the endpoints, the three gammas, V5's rendering intent and
/// embedded ICC profile — never alter a sample here; FS-00 §6 resolves colour to sRGB before the IR,
/// and what a non-sRGB source profile owes a renderer is not this decoder's question.
/// </para>
/// </remarks>
public static class BmpDecoder
{
    /// <summary><c>BITMAPFILEHEADER</c> is this long, and the DIB header follows it.</summary>
    private const int FileHeaderLength = 14;

    /// <summary><c>BITMAPCOREHEADER</c> — OS/2 1.x, 16-bit extents, <c>RGBTRIPLE</c> palette.</summary>
    private const int CoreHeader = 12;

    /// <summary><c>BITMAPINFOHEADER</c> — the ordinary Win32 header.</summary>
    private const int InfoHeader = 40;

    /// <summary><c>BITMAPCOREHEADER2</c> — OS/2 2.x, refused by name (see the type's remarks).</summary>
    private const int Os2Header = 64;

    /// <summary><c>BITMAPV4HEADER</c> — adds the four channel masks and the colour space.</summary>
    private const int V4Header = 108;

    /// <summary><c>BITMAPV5HEADER</c> — adds the rendering intent and the embedded profile.</summary>
    private const int V5Header = 124;

    /// <summary>Uncompressed.</summary>
    private const uint BiRgb = 0;

    /// <summary>8-bit run-length encoding.</summary>
    private const uint BiRle8 = 1;

    /// <summary>4-bit run-length encoding.</summary>
    private const uint BiRle4 = 2;

    /// <summary>The three (or four) channel masks follow the header, or sit inside a V4/V5 one.</summary>
    private const uint BiBitfields = 3;

    /// <summary>A whole JPEG inside the pixel array — refused by name.</summary>
    private const uint BiJpeg = 4;

    /// <summary>A whole PNG inside the pixel array — refused by name.</summary>
    private const uint BiPng = 5;

    /// <summary>
    /// The <see cref="System.Exception.Data"/> key marking a refusal as one this decoder already
    /// worded, so a caller can tell it from a framework throw. Mirrors
    /// <see cref="PngDecoder"/>'s.
    /// </summary>
    private const string StructureKey = "Rendlio.Ir.BmpDecoder.Structure";

    /// <summary>
    /// Decodes a BMP to 8-bit sRGB samples.
    /// </summary>
    /// <param name="bmp">The encoded image. Attacker-controlled; nothing here trusts it.</param>
    /// <param name="maxPixels">
    /// The most pixels this decoder will admit, compared against <c>width × height</c> before a
    /// single buffer is allocated. Defence in depth rather than the product's limit, exactly as on
    /// <see cref="PngDecoder.Decode"/>: FS-12 §11.2's guard never hands an oversized image this far.
    /// </param>
    /// <returns>The decoded raster, top-down and row-major whatever the file's own row order was.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes do not open with <c>BM</c>, declare a header version or a compression this decoder
    /// does not implement, state a bit count the format does not define, carry channel masks that
    /// are not contiguous or that overlap, place the pixel array or the palette outside the file,
    /// run a compressed row past its own width, name a palette entry that is not there, or describe
    /// more pixels than <paramref name="maxPixels"/>. Every message names the structure the
    /// violation is in.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Sub-8-bit channels are rescaled to eight bits by rounding, and that agrees with
    /// <see cref="PngDecoder"/> wherever the two meet.</b> A channel of <c>n</c> bits holding
    /// <c>v</c> becomes <c>(v × 255 + (2ⁿ−1)/2) / (2ⁿ−1)</c>, which is exact at both ends (0 stays
    /// 0, the maximum becomes 255) and reduces to PNG 1.2 §13.12's own ×255, ×85 and ×17 for the
    /// depths PNG defines. A 5-bit channel — the default 16-bit BMP — has no exact factor, so a rule
    /// had to be chosen; this is the one that makes one formula serve every mask width
    /// <c>BI_BITFIELDS</c> admits rather than a table of special cases.
    /// </para>
    /// <para>
    /// <b>Alpha exists only where a mask says so, because BMP alpha is otherwise ambiguous.</b> The
    /// fourth byte of a 32-bit <c>BI_RGB</c> pixel is padding in the format's own description and is
    /// zero in a large share of real files, so reading it as opacity would make those images
    /// invisible. So: the alpha plane is produced when — and only when — a V4 or V5 header states a
    /// non-zero <c>bV4AlphaMask</c>. That mask is honoured whatever the compression field says,
    /// because <c>BI_RGB</c> carries no masks of its own and a V4 header stating one has no other
    /// way to mean it. A <c>BITMAPCOREHEADER</c> or <c>BITMAPINFOHEADER</c> image is opaque by
    /// construction, and so is a V4/V5 image whose alpha mask is zero.
    /// </para>
    /// <para>
    /// <b>A pixel no run-length stream writes keeps palette entry 0.</b> The format's delta and
    /// end-of-line escapes move the cursor without writing, so an RLE bitmap need not cover its own
    /// rectangle, and it states no fill for what it skips. Entry 0 is what this decoder leaves
    /// there — a definite value, chosen once, rather than whatever an uninitialised buffer held.
    /// </para>
    /// </remarks>
    public static DecodedImage Decode(ReadOnlySpan<byte> bmp, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        if (bmp.Length < FileHeaderLength + 4 || bmp[0] != 'B' || bmp[1] != 'M')
        {
            throw Refuse("signature", "the file does not open with the two bytes 'BM'.");
        }

        Shape shape = ReadShape(bmp, maxPixels);

        long pixels = (long)shape.Width * shape.Height;
        byte[] rgb = new byte[pixels * 3];
        byte[]? alpha = shape.AlphaMask != 0 ? new byte[pixels] : null;
        alpha?.AsSpan().Fill(byte.MaxValue);

        if (shape.Compression is BiRle4 or BiRle8)
        {
            ExpandRunLength(bmp, shape, rgb);
        }
        else
        {
            ExpandRows(bmp, shape, rgb, alpha);
        }

        return new DecodedImage(shape.Width, shape.Height, rgb, IsOpaque(alpha) ? null : alpha);
    }

    /// <summary>One channel's place in a packed pixel.</summary>
    /// <param name="Shift">How far right to move the masked bits.</param>
    /// <param name="Max">The largest value the channel can hold — <c>2ⁿ−1</c>.</param>
    private readonly record struct Channel(int Shift, int Max);

    /// <summary>What the file header and the DIB header said, validated.</summary>
    /// <param name="Width">Pixel width, positive.</param>
    /// <param name="Height">Pixel height, positive — the row order is <paramref name="TopDown"/>.</param>
    /// <param name="TopDown">Whether the first row in the file is the image's top row.</param>
    /// <param name="BitCount">Bits per pixel — 1, 4, 8, 16, 24 or 32.</param>
    /// <param name="Compression">The <c>biCompression</c> value, one of <c>BI_RGB</c>/<c>BI_RLE8</c>/<c>BI_RLE4</c>/<c>BI_BITFIELDS</c>.</param>
    /// <param name="PixelOffset">Where the pixel array starts, inside the input.</param>
    /// <param name="Stride">Bytes one stored row occupies, padded to four.</param>
    /// <param name="PaletteOffset">Where the colour table starts, inside the input.</param>
    /// <param name="PaletteEntries">How many entries it holds.</param>
    /// <param name="PaletteEntrySize">Four for an <c>RGBQUAD</c> table, three for an <c>RGBTRIPLE</c> one.</param>
    /// <param name="RedMask">The red channel's mask, for 16- and 32-bit images.</param>
    /// <param name="GreenMask">The green channel's mask.</param>
    /// <param name="BlueMask">The blue channel's mask.</param>
    /// <param name="AlphaMask">The alpha channel's mask, or zero when the image is opaque.</param>
    private readonly record struct Shape(
        int Width,
        int Height,
        bool TopDown,
        int BitCount,
        uint Compression,
        int PixelOffset,
        long Stride,
        int PaletteOffset,
        int PaletteEntries,
        int PaletteEntrySize,
        uint RedMask,
        uint GreenMask,
        uint BlueMask,
        uint AlphaMask);

    /// <summary>Reads and validates both headers, the channel masks and the colour table's extent.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="maxPixels">The pixel cap, applied before anything else the headers describe.</param>
    /// <returns>The shape.</returns>
    /// <exception cref="InvalidDataException">Any field is one this decoder does not implement.</exception>
    private static Shape ReadShape(ReadOnlySpan<byte> bmp, long maxPixels)
    {
        uint pixelOffset = U32(bmp, 10);
        uint headerSize = U32(bmp, FileHeaderLength);

        if (headerSize is not (CoreHeader or InfoHeader or V4Header or V5Header))
        {
            throw Refuse(
                "DIB header",
                headerSize == Os2Header
                    ? "it is 64 bytes — an OS/2 2.x BITMAPCOREHEADER2, whose fields diverge from "
                        + "BITMAPINFOHEADER's after the compression member."
                    : "its size is " + Count(headerSize)
                        + "; this decoder implements 12 (CORE), 40 (INFO), 108 (V4) and 124 (V5).");
        }

        if (bmp.Length < FileHeaderLength + headerSize)
        {
            throw Refuse(
                "DIB header",
                "it declares " + Count(headerSize) + " bytes and the file holds " + Count(bmp.Length) + ".");
        }

        bool core = headerSize == CoreHeader;
        long width;
        long height;
        int planes;
        int bitCount;
        uint compression;
        uint declaredPaletteEntries;

        if (core)
        {
            width = U16(bmp, 18);
            height = U16(bmp, 20);
            planes = U16(bmp, 22);
            bitCount = U16(bmp, 24);
            compression = BiRgb;
            declaredPaletteEntries = 0;
        }
        else
        {
            width = I32(bmp, 18);
            height = I32(bmp, 22);
            planes = U16(bmp, 26);
            bitCount = U16(bmp, 28);
            compression = U32(bmp, 30);
            declaredPaletteEntries = U32(bmp, 46);
        }

        // int.MinValue has no positive counterpart, so the negation is done in long and the range
        // check follows it rather than the other way round.
        bool topDown = height < 0;
        height = Math.Abs(height);

        if (width <= 0 || width > int.MaxValue || height <= 0 || height > int.MaxValue)
        {
            throw Refuse(
                "DIB header",
                "its dimensions are " + Count(width) + " x " + Count(height) + "; both have to be positive.");
        }

        // Before any allocation, and before any other field is judged: a header describing more
        // pixels than the caller admits hears about that rather than about whichever of its other
        // fields happened to be validated first. In long, because the format lets each extent
        // reach 2^31-1 and their product does not fit in one int.
        long pixels = width * height;
        if (pixels > maxPixels)
        {
            throw Refuse(
                "DIB header",
                Count(width) + " x " + Count(height) + " is " + Count(pixels)
                    + " pixels, above the cap of " + Count(maxPixels) + ".");
        }

        if (pixels > Array.MaxLength / 3)
        {
            throw Refuse(
                "DIB header",
                Count(width) + " x " + Count(height) + " needs more bytes than one array can hold.");
        }

        if (planes != 1)
        {
            throw Refuse("DIB header", "it declares " + Count(planes) + " planes; the format defines only 1.");
        }

        if (bitCount is not (1 or 4 or 8 or 16 or 24 or 32))
        {
            throw Refuse(
                "DIB header",
                "it declares " + Count(bitCount) + " bits per pixel; the format defines 1, 4, 8, 16, 24 and 32.");
        }

        ValidateCompression(compression, bitCount, topDown);

        (uint red, uint green, uint blue, uint alphaMask) = ReadMasks(bmp, headerSize, compression, bitCount);
        (int paletteOffset, int paletteEntries, int paletteEntrySize) =
            ReadPaletteExtent(bmp, headerSize, bitCount, declaredPaletteEntries, core);

        long stride = ((((long)width * bitCount) + 31) / 32) * 4;
        int start = ValidatePixelArray(bmp, pixelOffset, headerSize, compression, (int)height, stride);

        return new Shape(
            (int)width,
            (int)height,
            topDown,
            bitCount,
            compression,
            start,
            stride,
            paletteOffset,
            paletteEntries,
            paletteEntrySize,
            red,
            green,
            blue,
            alphaMask);
    }

    /// <summary>Holds <c>biCompression</c> to the values this decoder implements, for this bit count.</summary>
    /// <param name="compression">The declared compression.</param>
    /// <param name="bitCount">Bits per pixel.</param>
    /// <param name="topDown">Whether the height was negative.</param>
    /// <exception cref="InvalidDataException">The pair is one the format does not admit.</exception>
    private static void ValidateCompression(uint compression, int bitCount, bool topDown)
    {
        switch (compression)
        {
            case BiJpeg:
                throw Refuse(
                    "biCompression",
                    "it is BI_JPEG (4) — the pixel array is a whole JPEG file, which this decoder does not open.");

            case BiPng:
                throw Refuse(
                    "biCompression",
                    "it is BI_PNG (5) — the pixel array is a whole PNG file, which this decoder does not open.");

            case BiRgb:
                break;

            case BiRle8 when bitCount != 8:
                throw Refuse(
                    "biCompression",
                    "it is BI_RLE8 (1) at " + Count(bitCount) + " bits per pixel; that encoding is 8-bit only.");

            case BiRle4 when bitCount != 4:
                throw Refuse(
                    "biCompression",
                    "it is BI_RLE4 (2) at " + Count(bitCount) + " bits per pixel; that encoding is 4-bit only.");

            case BiBitfields when bitCount is not (16 or 32):
                throw Refuse(
                    "biCompression",
                    "it is BI_BITFIELDS (3) at " + Count(bitCount)
                        + " bits per pixel; channel masks are defined for 16 and 32 only.");

            case BiRle4 or BiRle8 when topDown:
                throw Refuse(
                    "biHeight",
                    "it is negative on a run-length encoded bitmap; the format admits top-down rows "
                        + "only in an uncompressed one.");

            case BiRle4 or BiRle8 or BiBitfields:
                break;

            default:
                throw Refuse(
                    "biCompression",
                    "it is " + Count(compression)
                        + "; this decoder implements 0 (BI_RGB), 1 (BI_RLE8), 2 (BI_RLE4) and 3 (BI_BITFIELDS).");
        }
    }

    /// <summary>
    /// Resolves the four channel masks: the format's defaults for <c>BI_RGB</c>, the header's or the
    /// twelve bytes behind it for <c>BI_BITFIELDS</c>, and a V4/V5 alpha mask wherever one is stated.
    /// </summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="headerSize">Which DIB header version.</param>
    /// <param name="compression">The declared compression.</param>
    /// <param name="bitCount">Bits per pixel.</param>
    /// <returns>The red, green, blue and alpha masks; all zero for a palette or 24-bit image.</returns>
    /// <exception cref="InvalidDataException">A mask is empty, non-contiguous, overlapping or outside the pixel.</exception>
    private static (uint Red, uint Green, uint Blue, uint Alpha) ReadMasks(
        ReadOnlySpan<byte> bmp,
        uint headerSize,
        uint compression,
        int bitCount)
    {
        if (bitCount <= 8)
        {
            return (0, 0, 0, 0);
        }

        bool extended = headerSize is V4Header or V5Header;

        // The alpha mask is the V4/V5 header's whatever the compression says, for the reason
        // Decode's remarks give: BI_RGB carries no masks, so a header that states one means it.
        uint alpha = extended ? U32(bmp, FileHeaderLength + 52) : 0;

        uint red;
        uint green;
        uint blue;
        if (compression == BiBitfields)
        {
            // One offset serves both header versions, and that is arithmetic rather than a
            // coincidence: V4 and V5 keep `bV4RedMask` at the first byte past BITMAPINFOHEADER's
            // last member, and a 40-byte INFO header puts the same three masks in the twelve bytes
            // immediately behind itself. Behind an INFO header that is where a palette would start,
            // which is no conflict — BI_BITFIELDS is 16- and 32-bit only and neither has one.
            const int at = FileHeaderLength + InfoHeader;
            if (bmp.Length < at + 12)
            {
                throw Refuse("BI_BITFIELDS masks", "the file ends before the three channel masks.");
            }

            red = U32(bmp, at);
            green = U32(bmp, at + 4);
            blue = U32(bmp, at + 8);
        }
        else if (bitCount == 16)
        {
            // BI_RGB at 16 bits is 5-5-5 with the top bit unused (Win32 `BITMAPINFOHEADER`).
            red = 0x7C00;
            green = 0x03E0;
            blue = 0x001F;
        }
        else if (bitCount == 32)
        {
            red = 0x00FF0000;
            green = 0x0000FF00;
            blue = 0x000000FF;
        }
        else
        {
            // 24-bit is three bytes in B, G, R order and carries no masks at all.
            return (0, 0, 0, 0);
        }

        uint pixelMask = bitCount == 32 ? uint.MaxValue : (1u << bitCount) - 1;
        ValidateMask(red, pixelMask, "red");
        ValidateMask(green, pixelMask, "green");
        ValidateMask(blue, pixelMask, "blue");
        if (alpha != 0)
        {
            ValidateMask(alpha, pixelMask, "alpha");
        }

        if (((red & green) | (red & blue) | (green & blue) | (alpha & (red | green | blue))) != 0)
        {
            throw Refuse("BI_BITFIELDS masks", "two channel masks claim the same bit.");
        }

        return (red, green, blue, alpha);
    }

    /// <summary>Holds one mask to a single contiguous run of bits inside the pixel.</summary>
    /// <param name="mask">The mask.</param>
    /// <param name="pixelMask">Every bit the pixel has.</param>
    /// <param name="channel">Which channel, for the diagnostic.</param>
    /// <exception cref="InvalidDataException">It is empty, outside the pixel, or has a hole in it.</exception>
    private static void ValidateMask(uint mask, uint pixelMask, string channel)
    {
        if (mask == 0 || (mask & ~pixelMask) != 0)
        {
            throw Refuse(
                "BI_BITFIELDS masks",
                "the " + channel + " mask is 0x" + mask.ToString("X8", CultureInfo.InvariantCulture)
                    + ", which is empty or reaches outside the pixel.");
        }

        // A contiguous mask is its own lowest bit times a run of ones: shifting it down by the
        // trailing zeros has to leave a value one below a power of two.
        uint shifted = mask >> BitOperations.TrailingZeroCount(mask);
        if ((shifted & (shifted + 1)) != 0)
        {
            throw Refuse(
                "BI_BITFIELDS masks",
                "the " + channel + " mask is 0x" + mask.ToString("X8", CultureInfo.InvariantCulture)
                    + ", which is not one contiguous run of bits.");
        }
    }

    /// <summary>Locates the colour table and decides how many entries it holds.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="headerSize">Which DIB header version.</param>
    /// <param name="bitCount">Bits per pixel.</param>
    /// <param name="declared">What <c>biClrUsed</c> said, or zero for a CORE header.</param>
    /// <param name="core">Whether the header is a <c>BITMAPCOREHEADER</c>.</param>
    /// <returns>The table's offset, its entry count and its entry size.</returns>
    /// <exception cref="InvalidDataException">The table is over-long for the bit count, or runs past the file.</exception>
    private static (int Offset, int Entries, int EntrySize) ReadPaletteExtent(
        ReadOnlySpan<byte> bmp,
        uint headerSize,
        int bitCount,
        uint declared,
        bool core)
    {
        if (bitCount > 8)
        {
            return (0, 0, 0);
        }

        int capacity = 1 << bitCount;
        if (declared > capacity)
        {
            throw Refuse(
                "colour table",
                "biClrUsed is " + Count(declared) + " for a " + Count(bitCount)
                    + "-bit image, which can name " + Count(capacity) + " entries.");
        }

        // biClrUsed == 0 means the full 2^bpp table is present (Win32 BITMAPINFOHEADER), and a
        // CORE header has no such field at all.
        int entries = declared == 0 ? capacity : (int)declared;
        int entrySize = core ? 3 : 4;

        // The table starts at the first byte past the header: nothing sits between them except
        // BI_BITFIELDS' masks, which cannot occur here — they are 16- and 32-bit only, and this
        // method has already returned for those.
        int offset = FileHeaderLength + (int)headerSize;

        if (offset + ((long)entries * entrySize) > bmp.Length)
        {
            throw Refuse(
                "colour table",
                Count(entries) + " entries of " + Count(entrySize) + " bytes at offset " + Count(offset)
                    + " run past the end of a " + Count(bmp.Length) + "-byte file.");
        }

        return (offset, entries, entrySize);
    }

    /// <summary>Checks that the pixel array starts inside the file and, when uncompressed, ends inside it.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="pixelOffset">What <c>bfOffBits</c> said.</param>
    /// <param name="headerSize">Which DIB header version.</param>
    /// <param name="compression">The declared compression.</param>
    /// <param name="height">Rows.</param>
    /// <param name="stride">Bytes one stored row occupies.</param>
    /// <returns>The validated offset.</returns>
    /// <exception cref="InvalidDataException">It is inside the headers, past the end, or short of its own rows.</exception>
    private static int ValidatePixelArray(
        ReadOnlySpan<byte> bmp,
        uint pixelOffset,
        uint headerSize,
        uint compression,
        int height,
        long stride)
    {
        long headerEnd = FileHeaderLength + headerSize;
        if (pixelOffset < headerEnd || pixelOffset > bmp.Length)
        {
            throw Refuse(
                "bfOffBits",
                "it puts the pixel array at offset " + Count(pixelOffset) + " of a " + Count(bmp.Length)
                    + "-byte file whose headers end at " + Count(headerEnd) + ".");
        }

        // A run-length bitmap's length is its escapes' business, not arithmetic's: the stream ends
        // at its end-of-bitmap escape or at the end of the file, and ExpandRunLength bounds every
        // read it makes. An uncompressed one has to carry all of its rows.
        if (compression is BiRle4 or BiRle8)
        {
            return (int)pixelOffset;
        }

        return pixelOffset + (stride * height) <= bmp.Length
            ? (int)pixelOffset
            : throw Refuse(
                "pixel array",
                Count(height) + " rows of " + Count(stride) + " bytes from offset " + Count(pixelOffset)
                    + " run past the end of a " + Count(bmp.Length) + "-byte file.");
    }

    /// <summary>Expands an uncompressed pixel array into the image planes.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="shape">What the headers said.</param>
    /// <param name="rgb">The colour plane being written.</param>
    /// <param name="alpha">The alpha plane, when a mask asked for one.</param>
    /// <exception cref="InvalidDataException">A palette index has no entry behind it.</exception>
    private static void ExpandRows(ReadOnlySpan<byte> bmp, Shape shape, byte[] rgb, byte[]? alpha)
    {
        Channel red = ChannelOf(shape.RedMask);
        Channel green = ChannelOf(shape.GreenMask);
        Channel blue = ChannelOf(shape.BlueMask);
        Channel opacity = ChannelOf(shape.AlphaMask);

        for (int row = 0; row < shape.Height; row++)
        {
            // A positive biHeight stores the bottom row first (Win32 `BITMAPINFOHEADER`), so the
            // file's row r is the image's row (height - 1 - r).
            int imageRow = shape.TopDown ? row : shape.Height - 1 - row;
            int at = shape.PixelOffset + (int)(row * shape.Stride);
            long target = (long)imageRow * shape.Width;

            for (int column = 0; column < shape.Width; column++)
            {
                (byte red8, byte green8, byte blue8, byte opacity8) = shape.BitCount switch
                {
                    24 => Triple(bmp, at + (column * 3)),
                    32 => Unpack(U32(bmp, at + (column * 4)), red, green, blue, opacity),
                    16 => Unpack(U16(bmp, at + (column * 2)), red, green, blue, opacity),
                    _ => Palette(bmp, shape, Index(bmp, at, column, shape.BitCount)),
                };

                long into = (target + column) * 3;
                rgb[into] = red8;
                rgb[into + 1] = green8;
                rgb[into + 2] = blue8;
                if (alpha is not null)
                {
                    alpha[target + column] = opacity8;
                }
            }
        }
    }

    /// <summary>
    /// Expands a <c>BI_RLE4</c> or <c>BI_RLE8</c> pixel array, bounds-checking every read and every
    /// write (Win32 <c>BITMAPINFOHEADER</c>, the compression section).
    /// </summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="shape">What the headers said.</param>
    /// <param name="rgb">The colour plane being written, pre-filled with palette entry 0.</param>
    /// <exception cref="InvalidDataException">The stream ends mid-escape, runs past a row, or names a missing entry.</exception>
    private static void ExpandRunLength(ReadOnlySpan<byte> bmp, Shape shape, byte[] rgb)
    {
        // Entry 0 for everything the stream does not reach — see Decode's remarks.
        FillWith(rgb, Palette(bmp, shape, 0));

        bool nibbles = shape.Compression == BiRle4;
        int at = shape.PixelOffset;
        int column = 0;
        int row = 0;

        while (true)
        {
            if (at + 2 > bmp.Length)
            {
                throw Refuse("RLE stream", "it ends without an end-of-bitmap escape.");
            }

            int first = bmp[at];
            int second = bmp[at + 1];
            at += 2;

            if (first != 0)
            {
                // Encoded mode: `first` pixels of the one index (RLE8), or of the two nibbles of
                // `second` alternating from the high one (RLE4).
                WriteRun(bmp, shape, rgb, row, ref column, first, second, nibbles, literal: false);
                continue;
            }

            switch (second)
            {
                case 0:
                    column = 0;
                    row++;
                    break;

                case 1:
                    return;

                case 2:
                    if (at + 2 > bmp.Length)
                    {
                        throw Refuse("RLE stream", "a delta escape runs past the end of the file.");
                    }

                    column += bmp[at];
                    row += bmp[at + 1];
                    at += 2;
                    if (column > shape.Width || row > shape.Height)
                    {
                        throw Refuse(
                            "RLE stream",
                            "a delta escape moves the cursor to column " + Count(column) + ", row " + Count(row)
                                + " of a " + Count(shape.Width) + " x " + Count(shape.Height) + " bitmap.");
                    }

                    break;

                default:
                    // Absolute mode: `second` literal indices follow, packed at the bit count and
                    // padded to a 16-bit boundary.
                    int packed = nibbles ? (second + 1) / 2 : second;
                    int padded = packed + (packed & 1);
                    if (at + padded > bmp.Length)
                    {
                        throw Refuse(
                            "RLE stream",
                            "an absolute run of " + Count(second) + " pixels runs past the end of the file.");
                    }

                    WriteRun(bmp, shape, rgb, row, ref column, second, at, nibbles, literal: true);
                    at += padded;
                    break;
            }
        }
    }

    /// <summary>Writes one run of palette indices into the image, refusing one that leaves its row.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="shape">What the headers said.</param>
    /// <param name="rgb">The colour plane being written.</param>
    /// <param name="row">The file row the cursor is on.</param>
    /// <param name="column">The cursor's column; advanced by the run.</param>
    /// <param name="length">How many pixels the run covers.</param>
    /// <param name="source">
    /// The packed byte every pixel of an encoded run takes its index from, or — when
    /// <paramref name="literal"/> is set — the offset of the run's first literal byte inside
    /// <paramref name="bmp"/>. One <see cref="int"/> rather than a delegate per mode because a
    /// lambda cannot close over a <see cref="ReadOnlySpan{T}"/>, and the span is what the literal
    /// reading indexes into.
    /// </param>
    /// <param name="nibbles">Whether an index is four bits (<c>BI_RLE4</c>) rather than eight.</param>
    /// <param name="literal">Whether the run is absolute mode rather than encoded mode.</param>
    /// <exception cref="InvalidDataException">The run leaves the bitmap, or names a missing entry.</exception>
    private static void WriteRun(
        ReadOnlySpan<byte> bmp,
        Shape shape,
        byte[] rgb,
        int row,
        ref int column,
        int length,
        int source,
        bool nibbles,
        bool literal)
    {
        if (row >= shape.Height || column + length > shape.Width)
        {
            throw Refuse(
                "RLE stream",
                "a run of " + Count(length) + " pixels at column " + Count(column) + ", row " + Count(row)
                    + " leaves a " + Count(shape.Width) + " x " + Count(shape.Height) + " bitmap.");
        }

        // Run-length bitmaps are bottom-up by construction: ValidateCompression has already refused
        // a negative height beside one.
        long target = ((long)(shape.Height - 1 - row) * shape.Width) + column;
        for (int pixel = 0; pixel < length; pixel++)
        {
            int packed = literal ? bmp[source + (nibbles ? pixel / 2 : pixel)] : source;
            int index = !nibbles ? packed : (pixel & 1) == 0 ? packed >> 4 : packed & 0x0F;

            (byte red, byte green, byte blue, byte _) = Palette(bmp, shape, index);
            long into = (target + pixel) * 3;
            rgb[into] = red;
            rgb[into + 1] = green;
            rgb[into + 2] = blue;
        }

        column += length;
    }

    /// <summary>Reads one 24-bit pixel — three bytes in blue, green, red order — as an opaque colour.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="at">Where the pixel starts.</param>
    /// <returns>The pixel.</returns>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Triple(ReadOnlySpan<byte> bmp, int at) =>
        (bmp[at + 2], bmp[at + 1], bmp[at], byte.MaxValue);

    /// <summary>Paints every pixel of a plane one colour.</summary>
    /// <param name="rgb">The colour plane.</param>
    /// <param name="colour">The colour.</param>
    private static void FillWith(byte[] rgb, (byte Red, byte Green, byte Blue, byte Opacity) colour)
    {
        for (long at = 0; at < rgb.LongLength; at += 3)
        {
            rgb[at] = colour.Red;
            rgb[at + 1] = colour.Green;
            rgb[at + 2] = colour.Blue;
        }
    }

    /// <summary>Reads one packed palette index out of a stored row.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="rowStart">Where the row's bytes begin.</param>
    /// <param name="column">Which pixel of the row.</param>
    /// <param name="bitCount">1, 4 or 8.</param>
    /// <returns>The index.</returns>
    private static int Index(ReadOnlySpan<byte> bmp, int rowStart, int column, int bitCount)
    {
        // Packed most-significant first, left to right, exactly as a PNG scanline is.
        if (bitCount == 8)
        {
            return bmp[rowStart + column];
        }

        int perByte = 8 / bitCount;
        int shift = 8 - bitCount - (bitCount * (column % perByte));
        return (bmp[rowStart + (column / perByte)] >> shift) & ((1 << bitCount) - 1);
    }

    /// <summary>Resolves one palette index to a colour.</summary>
    /// <param name="bmp">The encoded image.</param>
    /// <param name="shape">What the headers said.</param>
    /// <param name="index">The index.</param>
    /// <returns>The colour, opaque.</returns>
    /// <exception cref="InvalidDataException">The table has no entry behind the index.</exception>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Palette(
        ReadOnlySpan<byte> bmp,
        Shape shape,
        int index)
    {
        if (index >= shape.PaletteEntries)
        {
            throw Refuse(
                "colour table",
                "a pixel names entry " + Count(index) + " and the table holds " + Count(shape.PaletteEntries) + ".");
        }

        // RGBQUAD and RGBTRIPLE are both blue, green, red; the quad's fourth byte is reserved and
        // is not alpha (see Decode's remarks).
        int at = shape.PaletteOffset + (index * shape.PaletteEntrySize);
        return (bmp[at + 2], bmp[at + 1], bmp[at], byte.MaxValue);
    }

    /// <summary>Turns a mask into the shift and range its channel occupies.</summary>
    /// <param name="mask">The mask, already validated as contiguous — or zero for "no channel".</param>
    /// <returns>The channel.</returns>
    private static Channel ChannelOf(uint mask) => mask == 0
        ? new Channel(0, 0)
        : new Channel(
            BitOperations.TrailingZeroCount(mask),
            (int)(mask >> BitOperations.TrailingZeroCount(mask)));

    /// <summary>Pulls the four channels out of one packed pixel and rescales each to eight bits.</summary>
    /// <param name="pixel">The packed pixel.</param>
    /// <param name="red">The red channel's place.</param>
    /// <param name="green">The green channel's place.</param>
    /// <param name="blue">The blue channel's place.</param>
    /// <param name="alpha">The alpha channel's place, or a zero-range one for an opaque image.</param>
    /// <returns>The pixel.</returns>
    private static (byte Red, byte Green, byte Blue, byte Opacity) Unpack(
        uint pixel,
        Channel red,
        Channel green,
        Channel blue,
        Channel alpha) =>
        (
            ToEightBit(pixel, red),
            ToEightBit(pixel, green),
            ToEightBit(pixel, blue),
            alpha.Max == 0 ? byte.MaxValue : ToEightBit(pixel, alpha));

    /// <summary>
    /// Brings one channel of a packed pixel to eight bits by rounding — see <see cref="Decode"/>'s
    /// remarks for why this formula and not bit replication.
    /// </summary>
    /// <param name="pixel">The packed pixel.</param>
    /// <param name="channel">Where the channel sits and how wide it is.</param>
    /// <returns>The 8-bit sample.</returns>
    private static byte ToEightBit(uint pixel, Channel channel)
    {
        long value = (pixel >> channel.Shift) & (uint)channel.Max;
        return (byte)(((value * byte.MaxValue) + (channel.Max / 2)) / channel.Max);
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

    private static ushort U16(ReadOnlySpan<byte> bmp, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bmp[at..]);

    private static uint U32(ReadOnlySpan<byte> bmp, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bmp[at..]);

    private static int I32(ReadOnlySpan<byte> bmp, int at) => BinaryPrimitives.ReadInt32LittleEndian(bmp[at..]);

    /// <summary>Builds the one exception type this decoder raises, naming the structure it is about.</summary>
    /// <param name="structure">The header, field or stream the refusal is about.</param>
    /// <param name="detail">What is wrong with it, as a sentence.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException Refuse(string structure, string detail)
    {
        var refusal = new InvalidDataException("BMP " + structure + ": " + detail);
        refusal.Data[StructureKey] = structure;
        return refusal;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
}
