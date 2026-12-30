using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace Rendlio.Ir;

/// <summary>
/// What <see cref="TiffDecoder.Decode"/> read: the first page, and how many the file carries.
/// </summary>
/// <param name="Image">The first IFD's image, decoded to 8-bit sRGB samples.</param>
/// <param name="PageCount">
/// How many IFDs the chain holds — one for an ordinary image, more for a multi-page document.
/// Reported rather than acted on: which page Excel prints for a multi-page TIFF is a question about
/// Excel, and this decoder does not answer questions about Excel.
/// </param>
public sealed record TiffDecodeResult(DecodedImage Image, int PageCount);

/// <summary>
/// A baseline TIFF 6.0 decoder: both byte orders, the first IFD's image, bit depths 1 to 16, the
/// greyscale, palette and RGB photometrics, an extra alpha sample, and the four compressions a
/// baseline reader owes — none, LZW with horizontal differencing, PackBits and Deflate.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the format that makes the whole thing first-party.</b> FS-01 §2.1 named SkiaSharp as
/// the TIFF decoder until RE-1234, and Skia has no TIFF codec at all: <c>SkCodec</c> handles BMP,
/// GIF, ICO, JPEG, PNG, WBMP, WebP and the platform's HEIF/AVIF. <see cref="BmpDecoder"/>'s remarks
/// carry the full four-part argument and the other three formats' share of it.
/// </para>
/// <para>
/// <b>Everything outside the baseline is refused by name, and that is the product behaviour rather
/// than a gap.</b> CCITT Group 3 and 4 (compressions 2, 3 and 4), JPEG in either of its spellings
/// (6 and 7), tiled images, <c>PlanarConfiguration</c> 2, a non-default <c>Orientation</c> or
/// <c>FillOrder</c>, 32-bit and floating-point samples, and the YCbCr and CMYK photometrics each
/// raise an <see cref="InvalidDataException"/> naming the tag and the value it held. FS-01 §2.1's
/// caller turns that into an <c>F-IMG-transcode</c> <c>unsupported</c> entry carrying the detail and
/// a W4103 — which is what a media part of any of those kinds gets today, so the refusal changes
/// nothing for a reader except that the report can now say <em>why</em>.
/// </para>
/// <para>
/// <b>Structure strict, ordering tolerant.</b> Every offset is checked against the input before it
/// is used and every strip has to lie inside the file. TIFF 6.0 requires a directory's entries be
/// written in ascending tag order, and this decoder reads them into a map instead of relying on it:
/// a reader is <em>entitled</em> to binary-search a directory, not obliged to, and refusing an
/// unsorted one would cost a renderable image its render for a property nothing here depends on. A
/// directory that names one tag twice is refused, because there the two values disagree about the
/// same thing.
/// </para>
/// <para>
/// <b>Deflate is the platform's inflater and that is not a contradiction.</b> ADR-015 §A measured
/// <see cref="ZLibStream"/>'s decompression as exact across OS and TFM — RFC 1951 leaves a decoder
/// no freedom — while compression diverges. Every byte this file produces is a function of the
/// input bytes alone.
/// </para>
/// </remarks>
public static class TiffDecoder
{
    /// <summary>The eight-byte header: byte order, version, first IFD offset.</summary>
    private const int HeaderLength = 8;

    /// <summary>The number that fixes the byte order, and classic TIFF's version.</summary>
    private const int ClassicVersion = 42;

    /// <summary>BigTIFF's version number — refused by name.</summary>
    private const int BigTiffVersion = 43;

    /// <summary>One IFD entry: tag, type, count, value field.</summary>
    private const int EntryLength = 12;

    /// <summary>How many IFDs a chain may hold before this decoder calls it hostile.</summary>
    /// <remarks>
    /// A cap as well as the cycle check below it: a chain that never repeats an offset can still be
    /// as long as the file has room for, and counting pages is not worth an unbounded walk. Well
    /// past any document a spreadsheet embeds.
    /// </remarks>
    private const int MaxPages = 4096;

    /// <summary>
    /// The <see cref="System.Exception.Data"/> key marking a refusal as one this decoder already
    /// worded. Mirrors <see cref="PngDecoder"/>'s.
    /// </summary>
    private const string StructureKey = "Rendlio.Ir.TiffDecoder.Structure";

    private const ushort TagImageWidth = 256;
    private const ushort TagImageLength = 257;
    private const ushort TagBitsPerSample = 258;
    private const ushort TagCompression = 259;
    private const ushort TagPhotometric = 262;
    private const ushort TagFillOrder = 266;
    private const ushort TagStripOffsets = 273;
    private const ushort TagOrientation = 274;
    private const ushort TagSamplesPerPixel = 277;
    private const ushort TagRowsPerStrip = 278;
    private const ushort TagStripByteCounts = 279;
    private const ushort TagPlanarConfiguration = 284;
    private const ushort TagPredictor = 317;
    private const ushort TagColorMap = 320;
    private const ushort TagTileWidth = 322;
    private const ushort TagTileLength = 323;
    private const ushort TagTileOffsets = 324;
    private const ushort TagTileByteCounts = 325;
    private const ushort TagExtraSamples = 338;

    private const long CompressionNone = 1;
    private const long CompressionLzw = 5;
    private const long CompressionDeflate = 8;
    private const long CompressionPackBits = 32773;
    private const long CompressionDeflateOld = 32946;

    /// <summary>LZW's clear code — the table is reset here (TIFF 6.0 §13).</summary>
    private const int LzwClear = 256;

    /// <summary>LZW's end-of-information code.</summary>
    private const int LzwEnd = 257;

    /// <summary>The first code an LZW table assigns.</summary>
    private const int LzwFirst = 258;

    /// <summary>How many codes a full LZW table holds.</summary>
    private const int LzwTableSize = 1 << 12;

    /// <summary>The four tags whose presence makes an image tiled rather than stripped.</summary>
    private static readonly ushort[] TileTags = [TagTileWidth, TagTileLength, TagTileOffsets, TagTileByteCounts];

    /// <summary>
    /// Decodes a TIFF's first page to 8-bit sRGB samples.
    /// </summary>
    /// <param name="tiff">The encoded image. Attacker-controlled; nothing here trusts it.</param>
    /// <param name="maxPixels">
    /// The most pixels this decoder will admit, compared against <c>width × height</c> before a
    /// single buffer is allocated. Defence in depth rather than the product's limit, exactly as on
    /// <see cref="PngDecoder.Decode"/>.
    /// </param>
    /// <returns>The first page's raster and the chain's page count.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes do not open <c>II*\0</c> or <c>MM\0*</c>, declare BigTIFF, place an IFD or a strip
    /// outside the file, carry a circular or absurdly long IFD chain, name one tag twice, omit a tag
    /// the format requires, state a tag value outside the baseline this decoder implements, carry a
    /// strip that does not decompress to its own rows, name a colour-map entry that is not there, or
    /// describe more pixels than <paramref name="maxPixels"/>. Every message names the tag or the
    /// structure the violation is in.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>16-bit samples are reduced by taking the high byte, and sub-8-bit samples are rescaled
    /// exactly</b> — <c>×255</c>, <c>×85</c>, <c>×17</c> for 1, 2 and 4 bits. That is
    /// <see cref="PngDecoder"/>'s rule, restated here rather than re-decided: FS-07 §6 row 3 states
    /// the reduction as <c>out = v16 >> 8</c>, and FS-07 OPEN-22 — which carried the 16-bit question
    /// against Excel's own export — is resolved on that arm, so both files hold one measured rule.
    /// </para>
    /// <para>
    /// <b>Associated alpha is un-premultiplied by rounding.</b> TIFF 6.0's <c>ExtraSamples</c> value
    /// 1 says the colour samples are already multiplied by the alpha, and the IR's are not (FS-07 §6
    /// row 4 writes colour and an <c>SMask</c> as two independent streams). So each 8-bit colour
    /// sample <c>c</c> becomes <c>min(255, (c × 255 + a/2) / a)</c>, and a pixel whose alpha is zero
    /// becomes black — there is no colour to recover there, and the pixel is invisible either way.
    /// The un-premultiplication happens on the scaled sample, before the photometric transform, so a
    /// min-is-white page and a min-is-black one are inverted from the same recovered value.
    /// Un-premultiplying an index would be meaningless, so associated alpha beside a palette
    /// photometric is refused rather than guessed at.
    /// </para>
    /// <para>
    /// <b><c>RowsPerStrip</c> absent means one strip.</b> The tag's default is 2<sup>32</sup>−1 —
    /// "infinity", so every row is in the first strip (TIFF 6.0 §Section 8). libtiff reads it the
    /// same way, and <c>IMG/raster-transcode</c>'s TIFF is written without the tag.
    /// </para>
    /// </remarks>
    public static TiffDecodeResult Decode(ReadOnlySpan<byte> tiff, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        if (tiff.Length < HeaderLength)
        {
            throw Refuse("header", "the file is " + Count(tiff.Length) + " bytes; the header alone is 8.");
        }

        bool little = tiff[0] == 'I' && tiff[1] == 'I';
        if (!little && !(tiff[0] == 'M' && tiff[1] == 'M'))
        {
            throw Refuse("header", "it does not open with the byte-order mark 'II' or 'MM'.");
        }

        int version = U16(tiff, 2, little);
        if (version != ClassicVersion)
        {
            throw Refuse(
                "header",
                version == BigTiffVersion
                    ? "its version is 43 — BigTIFF, whose offsets are 64-bit and whose directory "
                        + "layout this decoder does not implement."
                    : "its version is " + Count(version) + "; classic TIFF's is 42.");
        }

        uint first = U32(tiff, 4, little);
        int pages = CountPages(tiff, little, first);
        Dictionary<ushort, Entry> ifd = ReadDirectory(tiff, little, first);

        Shape shape = ReadShape(tiff, little, ifd, maxPixels);
        return new TiffDecodeResult(Expand(tiff, little, ifd, shape), pages);
    }

    /// <summary>One IFD entry, located rather than read.</summary>
    /// <param name="Type">The field type (TIFF 6.0 §Section 2's table).</param>
    /// <param name="Count">How many values it holds.</param>
    /// <param name="ValueAt">The offset of its four-byte value field.</param>
    private readonly record struct Entry(ushort Type, uint Count, int ValueAt);

    /// <summary>How an extra sample beside the colour ones is to be read (TIFF 6.0 <c>ExtraSamples</c>).</summary>
    private enum Alpha
    {
        /// <summary>There is none, or the file calls it unspecified — the image is opaque.</summary>
        None = 0,

        /// <summary>Value 1: the colour samples are premultiplied and have to be recovered.</summary>
        Associated = 1,

        /// <summary>Value 2: the alpha sits beside the colour samples untouched.</summary>
        Unassociated = 2,
    }

    /// <summary>What the first IFD said, validated.</summary>
    /// <param name="Width">Pixel width.</param>
    /// <param name="Height">Pixel height.</param>
    /// <param name="BitsPerSample">Bits each sample occupies — 1, 2, 4, 8 or 16.</param>
    /// <param name="Samples">Samples per pixel — 1, 3 or 4.</param>
    /// <param name="Photometric">0 min-is-white, 1 min-is-black, 2 RGB, 3 palette.</param>
    /// <param name="Compression">The compression this page's strips use.</param>
    /// <param name="Predictor">1 for none, 2 for horizontal differencing.</param>
    /// <param name="RowsPerStrip">How many rows one strip holds.</param>
    /// <param name="Extra">How the fourth (or second) sample is to be read.</param>
    private readonly record struct Shape(
        int Width,
        int Height,
        int BitsPerSample,
        int Samples,
        int Photometric,
        long Compression,
        long Predictor,
        long RowsPerStrip,
        Alpha Extra)
    {
        /// <summary>How many colour samples the photometric itself accounts for.</summary>
        internal int ColourSamples => Photometric == 2 ? 3 : 1;

        /// <summary>Bytes one stored row occupies — TIFF pads each row to a byte boundary.</summary>
        internal long RowBytes => (((long)Width * Samples * BitsPerSample) + 7) / 8;
    }

    /// <summary>Counts the IFDs the chain holds, refusing a cycle or an offset outside the file.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="first">The header's first-IFD offset.</param>
    /// <returns>The page count, at least one.</returns>
    /// <exception cref="InvalidDataException">The chain is circular, over-long, or leaves the file.</exception>
    private static int CountPages(ReadOnlySpan<byte> tiff, bool little, uint first)
    {
        var seen = new HashSet<uint>();
        uint offset = first;
        int pages = 0;

        while (offset != 0)
        {
            if (!seen.Add(offset))
            {
                throw Refuse(
                    "IFD chain",
                    "it returns to the directory at offset " + Count(offset) + "; the chain is circular.");
            }

            if (++pages > MaxPages)
            {
                throw Refuse("IFD chain", "it holds more than " + Count(MaxPages) + " directories.");
            }

            long next = LocateDirectory(tiff, little, offset, out _);
            offset = U32(tiff, (int)next, little);
        }

        return pages;
    }

    /// <summary>Checks that a whole directory lies inside the file, and says where its next-offset field is.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="offset">The directory's offset.</param>
    /// <param name="count">How many entries it declares.</param>
    /// <returns>The offset of its four-byte next-directory field.</returns>
    /// <exception cref="InvalidDataException">It starts inside the header, or runs past the end.</exception>
    private static long LocateDirectory(ReadOnlySpan<byte> tiff, bool little, uint offset, out int count)
    {
        if (offset < HeaderLength || offset + 2L > tiff.Length)
        {
            throw Refuse(
                "IFD",
                "it is at offset " + Count(offset) + " of a " + Count(tiff.Length)
                    + "-byte file whose header ends at 8.");
        }

        count = U16(tiff, (int)offset, little);
        long next = offset + 2L + ((long)count * EntryLength);
        return next + 4 <= tiff.Length
            ? next
            : throw Refuse(
                "IFD",
                "it declares " + Count(count) + " entries, which run past the end of a " + Count(tiff.Length)
                    + "-byte file.");
    }

    /// <summary>Reads one directory's entries into a map, refusing a repeated tag.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="offset">The directory's offset.</param>
    /// <returns>The entries by tag.</returns>
    /// <exception cref="InvalidDataException">It leaves the file, or names one tag twice.</exception>
    private static Dictionary<ushort, Entry> ReadDirectory(ReadOnlySpan<byte> tiff, bool little, uint offset)
    {
        _ = LocateDirectory(tiff, little, offset, out int count);

        var entries = new Dictionary<ushort, Entry>(count);
        for (int entry = 0; entry < count; entry++)
        {
            int at = (int)offset + 2 + (entry * EntryLength);
            ushort tag = U16(tiff, at, little);

            if (!entries.TryAdd(tag, new Entry(U16(tiff, at + 2, little), U32(tiff, at + 4, little), at + 8)))
            {
                throw Refuse("IFD", "it carries tag " + Count(tag) + " twice.");
            }
        }

        return entries;
    }

    /// <summary>Validates the tags this decoder implements and refuses the ones it does not.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="maxPixels">The pixel cap.</param>
    /// <returns>The shape.</returns>
    /// <exception cref="InvalidDataException">A tag is missing, out of range, or outside the baseline.</exception>
    private static Shape ReadShape(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        long maxPixels)
    {
        foreach (ushort tile in TileTags)
        {
            if (ifd.ContainsKey(tile))
            {
                throw Refuse(
                    "tag " + Count(tile),
                    "the image is tiled; this decoder implements strips only.");
            }
        }

        RefuseUnless(tiff, little, ifd, TagPlanarConfiguration, 1, "PlanarConfiguration", "1 (chunky)");
        RefuseUnless(tiff, little, ifd, TagFillOrder, 1, "FillOrder", "1 (most significant bit first)");
        RefuseUnless(tiff, little, ifd, TagOrientation, 1, "Orientation", "1 (top-left)");

        long width = Required(tiff, little, ifd, TagImageWidth, "ImageWidth");
        long height = Required(tiff, little, ifd, TagImageLength, "ImageLength");
        long photometric = Required(tiff, little, ifd, TagPhotometric, "PhotometricInterpretation");
        long samples = Optional(tiff, little, ifd, TagSamplesPerPixel, 1);
        long compression = Optional(tiff, little, ifd, TagCompression, CompressionNone);
        long predictor = Optional(tiff, little, ifd, TagPredictor, 1);

        // The tag's default is 2^32-1 — "infinity", so the whole image is one strip.
        long rowsPerStrip = Optional(tiff, little, ifd, TagRowsPerStrip, uint.MaxValue);

        if (width <= 0 || width > int.MaxValue || height <= 0 || height > int.MaxValue)
        {
            throw Refuse(
                "ImageWidth/ImageLength",
                "they state " + Count(width) + " x " + Count(height) + "; both have to be positive.");
        }

        long pixels = checked(width * height);
        if (pixels > maxPixels)
        {
            throw Refuse(
                "ImageWidth/ImageLength",
                Count(width) + " x " + Count(height) + " is " + Count(pixels) + " pixels, above the cap of "
                    + Count(maxPixels) + ".");
        }

        if (pixels > Array.MaxLength / 3)
        {
            throw Refuse(
                "ImageWidth/ImageLength",
                Count(width) + " x " + Count(height) + " needs more bytes than one array can hold.");
        }

        if (photometric is not (0 or 1 or 2 or 3))
        {
            throw Refuse(
                "PhotometricInterpretation",
                "it is " + Count(photometric)
                    + "; this decoder implements 0 (min-is-white), 1 (min-is-black), 2 (RGB) and 3 (palette).");
        }

        if (compression is not (CompressionNone or CompressionLzw or CompressionPackBits
            or CompressionDeflate or CompressionDeflateOld))
        {
            throw Refuse(
                "Compression",
                "it is " + Count(compression) + (compression is 2 or 3 or 4
                    ? " — CCITT Group 3/4 fax coding, which this decoder does not implement."
                    : compression is 6 or 7
                        ? " — JPEG coding, whose pixels are not this decoder's to read."
                        : "; this decoder implements 1 (none), 5 (LZW), 8 and 32946 (Deflate) and 32773 (PackBits)."));
        }

        int colours = photometric == 2 ? 3 : 1;
        if (samples != colours && samples != colours + 1)
        {
            throw Refuse(
                "SamplesPerPixel",
                "it is " + Count(samples) + " for photometric " + Count(photometric) + ", which accounts for "
                    + Count(colours) + " — this decoder admits that many, or one more for an alpha sample.");
        }

        int bits = ReadBitsPerSample(tiff, little, ifd, (int)samples);
        Alpha extra = ReadExtraSamples(tiff, little, ifd, (int)samples, colours, (int)photometric);

        if (photometric == 3 && bits > 8)
        {
            throw Refuse(
                "BitsPerSample",
                "it is " + Count(bits) + " beside a palette photometric; a colour map for it would need "
                    + Count(3L * (1L << bits)) + " entries.");
        }

        if (predictor is not (1 or 2))
        {
            throw Refuse(
                "Predictor",
                "it is " + Count(predictor) + "; the format defines 1 (none) and 2 (horizontal differencing).");
        }

        if (predictor == 2 && bits is not (8 or 16))
        {
            throw Refuse(
                "Predictor",
                "it is 2 at " + Count(bits)
                    + " bits per sample; horizontal differencing is defined for whole-byte samples.");
        }

        if (rowsPerStrip <= 0)
        {
            throw Refuse("RowsPerStrip", "it is " + Count(rowsPerStrip) + "; a strip holds at least one row.");
        }

        return new Shape(
            (int)width,
            (int)height,
            bits,
            (int)samples,
            (int)photometric,
            compression,
            predictor,
            Math.Min(rowsPerStrip, height),
            extra);
    }

    /// <summary>Reads <c>BitsPerSample</c>, holding every channel to one depth this decoder implements.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="samples">Samples per pixel.</param>
    /// <returns>The common depth.</returns>
    /// <exception cref="InvalidDataException">The channels disagree, or the depth is outside 1, 2, 4, 8, 16.</exception>
    private static int ReadBitsPerSample(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        int samples)
    {
        if (!ifd.TryGetValue(TagBitsPerSample, out Entry entry))
        {
            // The tag's default (TIFF 6.0 §Section 8): a bilevel image.
            return 1;
        }

        long[] values = Numbers(tiff, little, entry, "BitsPerSample");
        if (values.Length != samples)
        {
            throw Refuse(
                "BitsPerSample",
                "it holds " + Count(values.Length) + " values for " + Count(samples) + " samples per pixel.");
        }

        foreach (long value in values)
        {
            if (value != values[0])
            {
                throw Refuse(
                    "BitsPerSample",
                    "its channels state different depths; this decoder implements one depth per pixel.");
            }
        }

        return values[0] is 1 or 2 or 4 or 8 or 16
            ? (int)values[0]
            : throw Refuse(
                "BitsPerSample",
                "it is " + Count(values[0]) + "; this decoder implements 1, 2, 4, 8 and 16.");
    }

    /// <summary>Reads <c>ExtraSamples</c> and decides how the sample beside the colour ones is read.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="samples">Samples per pixel.</param>
    /// <param name="colours">How many of them the photometric accounts for.</param>
    /// <param name="photometric">The photometric interpretation.</param>
    /// <returns>How to read the extra sample.</returns>
    /// <exception cref="InvalidDataException">The tag is missing where the format requires it, or states a value this decoder does not implement.</exception>
    private static Alpha ReadExtraSamples(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        int samples,
        int colours,
        int photometric)
    {
        if (samples == colours)
        {
            return Alpha.None;
        }

        // TIFF 6.0 §Section 7 makes the tag mandatory once a pixel carries a sample the photometric
        // does not account for: without it the fourth channel could be anything at all.
        if (!ifd.TryGetValue(TagExtraSamples, out Entry entry))
        {
            throw Refuse(
                "ExtraSamples",
                "the file states " + Count(samples) + " samples per pixel beside a photometric accounting for "
                    + Count(colours) + " and carries no ExtraSamples tag to say what the extra one is.");
        }

        long[] values = Numbers(tiff, little, entry, "ExtraSamples");
        if (values.Length != samples - colours)
        {
            throw Refuse(
                "ExtraSamples",
                "it holds " + Count(values.Length) + " values for " + Count(samples - colours)
                    + " extra sample(s).");
        }

        Alpha extra = values[0] switch
        {
            0 => Alpha.None,
            1 => Alpha.Associated,
            2 => Alpha.Unassociated,
            _ => throw Refuse(
                "ExtraSamples",
                "it is " + Count(values[0]) + "; the format defines 0 (unspecified), 1 (associated alpha) "
                    + "and 2 (unassociated alpha)."),
        };

        return extra == Alpha.Associated && photometric == 3
            ? throw Refuse(
                "ExtraSamples",
                "it is 1 (associated alpha) beside a palette photometric; a premultiplied palette index "
                    + "is not a quantity this decoder can recover a colour from.")
            : extra;
    }

    /// <summary>Decodes every strip of the first page and expands it into the image planes.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="shape">What the directory said.</param>
    /// <returns>The decoded raster.</returns>
    /// <exception cref="InvalidDataException">A strip leaves the file, is short, or names a missing colour.</exception>
    private static DecodedImage Expand(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        Shape shape)
    {
        long[] offsets = Numbers(tiff, little, Find(ifd, TagStripOffsets, "StripOffsets"), "StripOffsets");
        long[] counts = Numbers(tiff, little, Find(ifd, TagStripByteCounts, "StripByteCounts"), "StripByteCounts");
        byte[] map = ReadColourMap(tiff, little, ifd, shape);

        long expected = ((shape.Height - 1) / shape.RowsPerStrip) + 1;
        if (offsets.Length != expected || counts.Length != expected)
        {
            throw Refuse(
                "StripOffsets/StripByteCounts",
                "they hold " + Count(offsets.Length) + " and " + Count(counts.Length) + " values for "
                    + Count(expected) + " strip(s) of " + Count(shape.RowsPerStrip) + " row(s).");
        }

        long pixels = (long)shape.Width * shape.Height;
        byte[] rgb = new byte[pixels * 3];
        byte[]? alpha = shape.Extra == Alpha.None ? null : new byte[pixels];

        int row = 0;
        for (int strip = 0; strip < offsets.Length; strip++)
        {
            int rows = (int)Math.Min(shape.RowsPerStrip, shape.Height - row);
            byte[] raw = Decompress(tiff, shape, offsets[strip], counts[strip], strip, rows * shape.RowBytes);

            if (shape.Predictor == 2)
            {
                Undifference(raw, shape, rows, little);
            }

            for (int line = 0; line < rows; line++)
            {
                EmitRow(raw.AsSpan((int)(line * shape.RowBytes), (int)shape.RowBytes), shape, map, rgb, alpha, row + line, little);
            }

            row += rows;
        }

        return new DecodedImage(shape.Width, shape.Height, rgb, IsOpaque(alpha) ? null : alpha);
    }

    /// <summary>Reads <c>ColorMap</c> and reduces its 16-bit entries to eight bits.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="shape">What the directory said.</param>
    /// <returns>Three bytes per entry, or empty when the photometric is not a palette.</returns>
    /// <exception cref="InvalidDataException">The tag is missing, or the wrong length for the bit depth.</exception>
    private static byte[] ReadColourMap(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        Shape shape)
    {
        if (shape.Photometric != 3)
        {
            return [];
        }

        long[] values = Numbers(tiff, little, Find(ifd, TagColorMap, "ColorMap"), "ColorMap");
        int entries = 1 << shape.BitsPerSample;
        if (values.Length != 3 * entries)
        {
            throw Refuse(
                "ColorMap",
                "it holds " + Count(values.Length) + " values; a " + Count(shape.BitsPerSample)
                    + "-bit palette needs " + Count(3 * entries) + " — all reds, then greens, then blues.");
        }

        // The map's values run 0 to 65535 (TIFF 6.0 §Section 8); the high byte is the reduction
        // PngDecoder's 16-bit rule already makes.
        byte[] map = new byte[entries * 3];
        for (int entry = 0; entry < entries; entry++)
        {
            map[entry * 3] = (byte)(values[entry] >> 8);
            map[(entry * 3) + 1] = (byte)(values[entries + entry] >> 8);
            map[(entry * 3) + 2] = (byte)(values[(2 * entries) + entry] >> 8);
        }

        return map;
    }

    /// <summary>Decompresses one strip to exactly the bytes its rows occupy.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="shape">What the directory said.</param>
    /// <param name="offset">The strip's offset.</param>
    /// <param name="count">The strip's stored length.</param>
    /// <param name="strip">Which strip, for the diagnostic.</param>
    /// <param name="expected">How many bytes its rows come to.</param>
    /// <returns>The strip's uncompressed rows.</returns>
    /// <exception cref="InvalidDataException">It leaves the file, or does not produce its own rows.</exception>
    private static byte[] Decompress(
        ReadOnlySpan<byte> tiff,
        Shape shape,
        long offset,
        long count,
        int strip,
        long expected)
    {
        if (offset < HeaderLength || count < 0 || offset + count > tiff.Length)
        {
            throw Refuse(
                "StripOffsets",
                "strip " + Count(strip) + " is " + Count(count) + " bytes at offset " + Count(offset)
                    + " of a " + Count(tiff.Length) + "-byte file whose header ends at 8.");
        }

        if (expected > Array.MaxLength)
        {
            throw Refuse(
                "StripByteCounts",
                "strip " + Count(strip) + " holds more bytes than one array can hold.");
        }

        ReadOnlySpan<byte> stored = tiff.Slice((int)offset, (int)count);
        byte[] raw = new byte[expected];

        int produced = shape.Compression switch
        {
            CompressionNone => Copy(stored, raw),
            CompressionLzw => Lzw(stored, raw),
            CompressionPackBits => PackBits(stored, raw),
            _ => Inflate(stored, raw),
        };

        return produced == raw.Length
            ? raw
            : throw Refuse(
                "StripByteCounts",
                "strip " + Count(strip) + " decompresses to " + Count(produced) + " bytes; its "
                    + Count(expected) + " bytes of rows need all of them.");
    }

    /// <summary>Copies an uncompressed strip, which has to be at least as long as its own rows.</summary>
    /// <param name="stored">The strip's bytes.</param>
    /// <param name="raw">The buffer to fill.</param>
    /// <returns>How many bytes were produced.</returns>
    private static int Copy(ReadOnlySpan<byte> stored, byte[] raw)
    {
        if (stored.Length < raw.Length)
        {
            return stored.Length;
        }

        stored[..raw.Length].CopyTo(raw);
        return raw.Length;
    }

    /// <summary>Inflates a Deflate-compressed strip.</summary>
    /// <param name="stored">The strip's bytes.</param>
    /// <param name="raw">The buffer to fill.</param>
    /// <returns>How many bytes were produced.</returns>
    /// <exception cref="InvalidDataException">The stream is not a decodable zlib stream.</exception>
    private static int Inflate(ReadOnlySpan<byte> stored, byte[] raw)
    {
        try
        {
            using var source = new MemoryStream(stored.ToArray(), writable: false);
            using var inflater = new ZLibStream(source, CompressionMode.Decompress);
            return inflater.ReadAtLeast(raw, raw.Length, throwOnEndOfStream: false);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // ZLibStream's own refusals name none of this file's structure, so they are restated
            // against the strip they came out of and carried as the cause — PngDecoder does the
            // same with an IDAT, and for the same two types.
            throw Refuse("Compression", "a Deflate strip does not decode: " + ex.Message, ex);
        }
    }

    /// <summary>Expands a PackBits strip (TIFF 6.0 §Section 9).</summary>
    /// <param name="stored">The strip's bytes.</param>
    /// <param name="raw">The buffer to fill.</param>
    /// <returns>How many bytes were produced; the run that would overflow the buffer ends the expansion.</returns>
    private static int PackBits(ReadOnlySpan<byte> stored, byte[] raw)
    {
        int at = 0;
        int written = 0;

        while (at < stored.Length && written < raw.Length)
        {
            sbyte control = (sbyte)stored[at++];
            if (control == -128)
            {
                // "No operation" — the one value the format reserves rather than defines.
                continue;
            }

            if (control >= 0)
            {
                int length = control + 1;
                if (at + length > stored.Length || written + length > raw.Length)
                {
                    return written;
                }

                stored.Slice(at, length).CopyTo(raw.AsSpan(written));
                at += length;
                written += length;
                continue;
            }

            int repeat = 1 - control;
            if (at >= stored.Length || written + repeat > raw.Length)
            {
                return written;
            }

            raw.AsSpan(written, repeat).Fill(stored[at++]);
            written += repeat;
        }

        return written;
    }

    /// <summary>
    /// Expands an LZW strip — TIFF 6.0 §Section 13's variant: codes packed most significant bit
    /// first, and the width grown one code early.
    /// </summary>
    /// <param name="stored">The strip's bytes.</param>
    /// <param name="raw">The buffer to fill.</param>
    /// <returns>How many bytes were produced.</returns>
    /// <exception cref="InvalidDataException">A code names an entry the table does not hold.</exception>
    /// <remarks>
    /// <b>The early change is the de-facto format rather than the published one.</b> TIFF 6.0's own
    /// pseudo-code grows the code width when the table reaches 512, 1024 and 2048; every encoder in
    /// circulation — libtiff's included, and therefore every file a spreadsheet is likely to embed —
    /// grows it one code earlier, at 511, 1023 and 2047. Reading a stream at the published widths
    /// desynchronises on the 254th code of a typical strip, so this decoder implements what the
    /// files do.
    /// </remarks>
    private static int Lzw(ReadOnlySpan<byte> stored, byte[] raw)
    {
        short[] prefix = new short[LzwTableSize];
        byte[] suffix = new byte[LzwTableSize];
        byte[] stack = new byte[LzwTableSize + 1];

        int width = 9;
        int next = LzwFirst;
        int previous = -1;
        int firstByte = 0;
        int written = 0;
        long bit = 0;
        long bits = (long)stored.Length * 8;

        while (written < raw.Length && bit + width <= bits)
        {
            int code = ReadCode(stored, bit, width);
            bit += width;

            if (code == LzwClear)
            {
                width = 9;
                next = LzwFirst;
                previous = -1;
                continue;
            }

            if (code == LzwEnd)
            {
                break;
            }

            int top = 0;
            int current;
            if (previous < 0)
            {
                if (code >= LzwClear)
                {
                    throw Refuse(
                        "Compression",
                        "the first LZW code after a clear is " + Count(code) + ", which is not one of the 256 roots.");
                }

                current = code;
            }
            else if (code < next)
            {
                current = code;
            }
            else if (code == next)
            {
                stack[top++] = (byte)firstByte;
                current = previous;
            }
            else
            {
                throw Refuse(
                    "Compression",
                    "an LZW strip reads code " + Count(code) + " with " + Count(next) + " codes defined.");
            }

            while (current >= LzwFirst)
            {
                stack[top++] = suffix[current];
                current = prefix[current];
            }

            stack[top++] = (byte)current;
            firstByte = current;

            while (top > 0 && written < raw.Length)
            {
                raw[written++] = stack[--top];
            }

            if (previous >= 0 && next < LzwTableSize)
            {
                prefix[next] = (short)previous;
                suffix[next] = (byte)firstByte;
                next++;

                // One code early — see this method's remarks.
                if (next + 1 == 1 << width && width < 12)
                {
                    width++;
                }
            }

            previous = code;
        }

        return written;
    }

    /// <summary>Reads one LZW code, most significant bit first (TIFF 6.0 §Section 13).</summary>
    /// <param name="stored">The strip's bytes.</param>
    /// <param name="at">The bit offset to read from.</param>
    /// <param name="width">How many bits the code occupies.</param>
    /// <returns>The code.</returns>
    private static int ReadCode(ReadOnlySpan<byte> stored, long at, int width)
    {
        int value = 0;
        for (int offset = 0; offset < width; offset++)
        {
            long bit = at + offset;
            value = (value << 1) | ((stored[(int)(bit / 8)] >> (int)(7 - (bit % 8))) & 1);
        }

        return value;
    }

    /// <summary>Reverses <c>Predictor</c> 2's horizontal differencing, row by row, in place.</summary>
    /// <param name="raw">The strip's uncompressed rows.</param>
    /// <param name="shape">What the directory said.</param>
    /// <param name="rows">How many rows this strip holds.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    private static void Undifference(byte[] raw, Shape shape, int rows, bool little)
    {
        int samples = shape.Samples;
        for (int row = 0; row < rows; row++)
        {
            int start = (int)(row * shape.RowBytes);

            if (shape.BitsPerSample == 8)
            {
                for (int at = start + samples; at < start + shape.RowBytes; at++)
                {
                    raw[at] = (byte)(raw[at] + raw[at - samples]);
                }

                continue;
            }

            // 16-bit differencing is over the sample values, so it has to be done through the
            // file's own byte order rather than byte by byte.
            int perRow = (int)(shape.RowBytes / 2);
            for (int sample = samples; sample < perRow; sample++)
            {
                Span<byte> here = raw.AsSpan(start + (sample * 2), 2);
                ushort left = little
                    ? BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(start + ((sample - samples) * 2), 2))
                    : BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(start + ((sample - samples) * 2), 2));
                ushort value = little
                    ? BinaryPrimitives.ReadUInt16LittleEndian(here)
                    : BinaryPrimitives.ReadUInt16BigEndian(here);

                if (little)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(here, (ushort)(value + left));
                }
                else
                {
                    BinaryPrimitives.WriteUInt16BigEndian(here, (ushort)(value + left));
                }
            }
        }
    }

    /// <summary>Expands one stored row into the image planes.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="shape">What the directory said.</param>
    /// <param name="map">The colour map, for a palette photometric.</param>
    /// <param name="rgb">The colour plane being written.</param>
    /// <param name="alpha">The alpha plane, when there is one.</param>
    /// <param name="imageRow">Which image row this is.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <exception cref="InvalidDataException">A palette index has no colour-map entry behind it.</exception>
    private static void EmitRow(
        ReadOnlySpan<byte> row,
        Shape shape,
        byte[] map,
        byte[] rgb,
        byte[]? alpha,
        int imageRow,
        bool little)
    {
        int depth = shape.BitsPerSample;
        long target = (long)imageRow * shape.Width;

        for (int column = 0; column < shape.Width; column++)
        {
            int first = column * shape.Samples;
            byte opacity = shape.Extra == Alpha.None
                ? byte.MaxValue
                : ToEightBit(Sample(row, first + shape.ColourSamples, depth, little), depth);

            (byte red, byte green, byte blue) = shape.Photometric switch
            {
                3 => Indexed(map, Sample(row, first, depth, little)),
                2 => (
                    Red: Recover(ToEightBit(Sample(row, first, depth, little), depth), opacity, shape.Extra),
                    Green: Recover(ToEightBit(Sample(row, first + 1, depth, little), depth), opacity, shape.Extra),
                    Blue: Recover(ToEightBit(Sample(row, first + 2, depth, little), depth), opacity, shape.Extra)),
                _ => Grey(
                    Recover(ToEightBit(Sample(row, first, depth, little), depth), opacity, shape.Extra),
                    shape.Photometric == 0),
            };

            long into = (target + column) * 3;
            rgb[into] = red;
            rgb[into + 1] = green;
            rgb[into + 2] = blue;
            if (alpha is not null)
            {
                alpha[target + column] = opacity;
            }
        }
    }

    /// <summary>Resolves a palette index against the colour map.</summary>
    /// <param name="map">The colour map — three bytes per entry.</param>
    /// <param name="index">The index.</param>
    /// <returns>The colour.</returns>
    /// <exception cref="InvalidDataException">The map has no entry behind the index.</exception>
    private static (byte Red, byte Green, byte Blue) Indexed(byte[] map, int index) =>
        (index * 3) + 2 < map.Length
            ? (map[index * 3], map[(index * 3) + 1], map[(index * 3) + 2])
            : throw Refuse(
                "ColorMap",
                "a pixel names entry " + Count(index) + " and the map holds " + Count(map.Length / 3) + ".");

    /// <summary>Turns one grey sample into a colour, inverting it for a min-is-white photometric.</summary>
    /// <param name="grey">The 8-bit sample.</param>
    /// <param name="minIsWhite">Whether photometric 0 is in force.</param>
    /// <returns>The colour.</returns>
    private static (byte Red, byte Green, byte Blue) Grey(byte grey, bool minIsWhite)
    {
        byte value = minIsWhite ? (byte)(byte.MaxValue - grey) : grey;
        return (value, value, value);
    }

    /// <summary>Recovers a colour sample from a premultiplied one — see <see cref="Decode"/>'s remarks.</summary>
    /// <param name="sample">The 8-bit colour sample as stored.</param>
    /// <param name="opacity">The pixel's 8-bit alpha.</param>
    /// <param name="extra">How the file says the alpha relates to the colour.</param>
    /// <returns>The un-premultiplied sample, or the sample itself when nothing is premultiplied.</returns>
    private static byte Recover(byte sample, byte opacity, Alpha extra)
    {
        if (extra != Alpha.Associated)
        {
            return sample;
        }

        if (opacity == 0)
        {
            return 0;
        }

        int recovered = ((sample * byte.MaxValue) + (opacity / 2)) / opacity;
        return (byte)Math.Min(byte.MaxValue, recovered);
    }

    /// <summary>Reads one sample out of a packed row, at the file's own depth and byte order.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="index">The sample's index across the row, counting every channel.</param>
    /// <param name="bitsPerSample">Bits per sample.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <returns>The sample, 0 to <c>2^bitsPerSample - 1</c>.</returns>
    private static int Sample(ReadOnlySpan<byte> row, int index, int bitsPerSample, bool little) => bitsPerSample switch
    {
        16 => little
            ? BinaryPrimitives.ReadUInt16LittleEndian(row[(index * 2)..])
            : BinaryPrimitives.ReadUInt16BigEndian(row[(index * 2)..]),
        8 => row[index],

        // Sub-byte samples are packed most significant first, left to right — FillOrder 1, which
        // ReadShape has already held the file to.
        _ => (row[index / (8 / bitsPerSample)] >> (8 - bitsPerSample - (bitsPerSample * (index % (8 / bitsPerSample)))))
            & ((1 << bitsPerSample) - 1),
    };

    /// <summary>Brings a sample to eight bits — <see cref="PngDecoder"/>'s rule, restated.</summary>
    /// <param name="sample">The sample at its source depth.</param>
    /// <param name="bitsPerSample">That depth.</param>
    /// <returns>The 8-bit sample.</returns>
    private static byte ToEightBit(int sample, int bitsPerSample) => bitsPerSample switch
    {
        16 => (byte)(sample >> 8),
        8 => (byte)sample,
        4 => (byte)(sample * 17),
        2 => (byte)(sample * 85),
        _ => (byte)(sample * 255),
    };

    /// <summary>Holds a tag to one value, treating its absence as that value.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="only">The value this decoder implements.</param>
    /// <param name="name">The tag's name, for the diagnostic.</param>
    /// <param name="meaning">What that value means, for the diagnostic.</param>
    /// <exception cref="InvalidDataException">It is present and states something else.</exception>
    private static void RefuseUnless(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        ushort tag,
        long only,
        string name,
        string meaning)
    {
        long value = Optional(tiff, little, ifd, tag, only);
        if (value != only)
        {
            throw Refuse(name, "it is " + Count(value) + "; this decoder implements " + meaning + " only.");
        }
    }

    /// <summary>Reads a tag that has to be there, as one number.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="name">The tag's name, for the diagnostic.</param>
    /// <returns>Its first value.</returns>
    /// <exception cref="InvalidDataException">It is absent, or holds no value.</exception>
    private static long Required(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        ushort tag,
        string name)
    {
        long[] values = Numbers(tiff, little, Find(ifd, tag, name), name);
        return values.Length > 0
            ? values[0]
            : throw Refuse(name, "it holds no value.");
    }

    /// <summary>Reads a tag that may be absent, as one number.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="fallback">What the format's default is.</param>
    /// <returns>Its first value, or the default.</returns>
    /// <exception cref="InvalidDataException">It is present and holds no value.</exception>
    private static long Optional(
        ReadOnlySpan<byte> tiff,
        bool little,
        Dictionary<ushort, Entry> ifd,
        ushort tag,
        long fallback)
    {
        if (!ifd.TryGetValue(tag, out Entry entry))
        {
            return fallback;
        }

        long[] values = Numbers(tiff, little, entry, "tag " + Count(tag));
        return values.Length > 0 ? values[0] : fallback;
    }

    /// <summary>Looks a tag up, refusing its absence by name.</summary>
    /// <param name="ifd">The first directory's entries.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="name">The tag's name, for the diagnostic.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InvalidDataException">The directory does not carry it.</exception>
    private static Entry Find(Dictionary<ushort, Entry> ifd, ushort tag, string name) =>
        ifd.TryGetValue(tag, out Entry entry)
            ? entry
            : throw Refuse(name, "the directory does not carry tag " + Count(tag) + ".");

    /// <summary>
    /// Reads an entry's values as numbers, from the value field itself when they fit in four bytes
    /// and from the offset it holds otherwise (TIFF 6.0 §Section 2).
    /// </summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="name">The tag's name, for the diagnostic.</param>
    /// <returns>Its values.</returns>
    /// <exception cref="InvalidDataException">Its type is not an unsigned integer one, or its values leave the file.</exception>
    private static long[] Numbers(ReadOnlySpan<byte> tiff, bool little, Entry entry, string name)
    {
        // BYTE, SHORT and LONG are the three unsigned integer types a tag this decoder reads can
        // hold. The signed and rational ones are refused rather than widened: a negative
        // ImageWidth or a rational StripOffset is a file saying something the format does not mean.
        int size = entry.Type switch
        {
            1 => 1,
            3 => 2,
            4 => 4,
            _ => throw Refuse(
                name,
                "its field type is " + Count(entry.Type)
                    + "; this decoder reads BYTE (1), SHORT (3) and LONG (4) values."),
        };

        if (entry.Count > Array.MaxLength)
        {
            throw Refuse(name, "it declares " + Count(entry.Count) + " values, more than one array can hold.");
        }

        long bytes = (long)entry.Count * size;
        int at = entry.ValueAt;
        if (bytes > 4)
        {
            uint offset = U32(tiff, entry.ValueAt, little);
            if (offset < HeaderLength || offset + bytes > tiff.Length)
            {
                throw Refuse(
                    name,
                    "its " + Count(entry.Count) + " values sit at offset " + Count(offset) + " of a "
                        + Count(tiff.Length) + "-byte file whose header ends at 8.");
            }

            at = (int)offset;
        }

        long[] values = new long[entry.Count];
        for (int index = 0; index < values.Length; index++)
        {
            values[index] = size switch
            {
                1 => tiff[at + index],
                2 => U16(tiff, at + (index * 2), little),
                _ => U32(tiff, at + (index * 4), little),
            };
        }

        return values;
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

    private static ushort U16(ReadOnlySpan<byte> tiff, int at, bool little) => little
        ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[at..])
        : BinaryPrimitives.ReadUInt16BigEndian(tiff[at..]);

    private static uint U32(ReadOnlySpan<byte> tiff, int at, bool little) => little
        ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[at..])
        : BinaryPrimitives.ReadUInt32BigEndian(tiff[at..]);

    /// <summary>Builds the one exception type this decoder raises, naming the tag it is about.</summary>
    /// <param name="structure">The tag or structure the refusal is about.</param>
    /// <param name="detail">What is wrong with it, as a sentence.</param>
    /// <param name="cause">The framework exception underneath, when there is one.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException Refuse(string structure, string detail, Exception? cause = null)
    {
        var refusal = new InvalidDataException("TIFF " + structure + ": " + detail, cause);
        refusal.Data[StructureKey] = structure;
        return refusal;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
}
