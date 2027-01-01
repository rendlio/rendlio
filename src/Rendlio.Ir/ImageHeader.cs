using System.Buffers.Binary;

namespace Rendlio.Ir;

/// <summary>The encoded form <see cref="ImageHeader.TryRead"/> recognised.</summary>
public enum ImageCodec
{
    /// <summary>
    /// Neither of the two below. It is value zero so that a <c>default</c>
    /// <see cref="ImageHeader"/> — the one a failed <see cref="ImageHeader.TryRead"/> writes —
    /// claims nothing, rather than claiming to be a PNG. <see cref="ImageHeader.TryRead"/> never
    /// returns <see langword="true"/> with this value.
    /// </summary>
    Unknown = 0,

    /// <summary>PNG (ISO/IEC 15948, PNG 1.2). <see cref="IrImage.Codec"/> token <c>"png"</c>.</summary>
    Png = 1,

    /// <summary>JPEG (ITU-T T.81) in JFIF or Exif framing. <see cref="IrImage.Codec"/> token <c>"jpeg"</c>.</summary>
    Jpeg = 2,

    /// <summary>
    /// Windows BMP / DIB — the first of the three raster formats FS-01 §2.1 decodes and
    /// re-encodes as PNG. <b>Never</b> an <see cref="IrImage.Codec"/> token: FS-08 §3 admits
    /// <c>png</c> and <c>jpeg</c> alone, so a payload whose bytes read as this is one the images
    /// module was meant to transcode before it reached the IR.
    /// </summary>
    Bmp = 3,

    /// <summary>GIF87a or GIF89a — FS-01 §2.1's second transcode. Never an IR token, for the same reason.</summary>
    Gif = 4,

    /// <summary>Classic TIFF in either byte order — FS-01 §2.1's third transcode. Never an IR token either.</summary>
    Tiff = 5,
}

/// <summary>
/// Which of ITU-T T.81's coding processes a JPEG's <c>SOFn</c> marker selects (Table B.1).
/// </summary>
/// <remarks>
/// The arithmetic-coded frames collapse into one member rather than repeating the
/// sequential/progressive/lossless split, because what a consumer of this header decides on is
/// whether the entropy coder is Huffman or arithmetic — the second is out of baseline JPEG's
/// decodable set for most decoders, this one included, and the frame's own shape stops mattering
/// once it is. The differential Huffman frames (<c>SOF5</c>, <c>SOF6</c>, <c>SOF7</c>) are
/// <see cref="Other"/> for the mirror-image reason: they are hierarchical-mode frames whose pixels
/// no single frame carries, so naming them "progressive" or "lossless" would describe a decode
/// nobody can perform from this frame alone.
/// </remarks>
public enum JpegProcess
{
    /// <summary>
    /// No <c>SOFn</c> was read. Value zero so that a <c>default</c> <see cref="ImageHeader"/>, and
    /// every PNG header, names no JPEG process. Not one of ITU-T T.81's own values.
    /// </summary>
    None = 0,

    /// <summary>Baseline sequential, Huffman — <c>SOF0</c> (<c>FFC0</c>).</summary>
    Baseline,

    /// <summary>Extended sequential, Huffman — <c>SOF1</c> (<c>FFC1</c>).</summary>
    Extended,

    /// <summary>Progressive, Huffman — <c>SOF2</c> (<c>FFC2</c>).</summary>
    Progressive,

    /// <summary>Lossless sequential, Huffman — <c>SOF3</c> (<c>FFC3</c>).</summary>
    Lossless,

    /// <summary>
    /// Any arithmetic-coded frame — <c>SOF9</c>, <c>SOF10</c>, <c>SOF11</c>, <c>SOF13</c>,
    /// <c>SOF14</c>, <c>SOF15</c> (<c>FFC9</c>–<c>FFCB</c>, <c>FFCD</c>–<c>FFCF</c>).
    /// </summary>
    Arithmetic,

    /// <summary>
    /// A frame marker the four above do not name: the differential Huffman frames <c>SOF5</c>,
    /// <c>SOF6</c> and <c>SOF7</c>, and a stream whose second <c>SOFn</c> disagrees with its first
    /// (see <see cref="ImageHeader.TryRead"/>).
    /// </summary>
    Other,
}

/// <summary>
/// What a PNG's <c>IHDR</c> or a JPEG's <c>SOFn</c> says about an image — and, for the three
/// rasters FS-01 §2.1 transcodes, what a BMP's DIB header, a GIF's logical screen descriptor or a
/// TIFF's first IFD says about its bounds — read out of the encoded bytes without decoding a
/// single pixel.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists, and what asks for it.</b> FS-12 §11.2 guards a hostile file by comparing
/// <c>width × height</c> against <c>RENDLIO_MAX_IMAGE_PIXELS</c> <em>before</em> any decode, which
/// only works if asking for the dimensions is cheaper and safer than decoding — and the clause's
/// own parenthesis used to name SkiaSharp's <c>SKCodec</c> bounds query for the job. That reader
/// cannot be the one: the guard runs in the parse stage, <c>Rendlio.Ooxml</c> carries no SkiaSharp
/// reference and FS-00 §4 does not let it gain one, and FS-07 §1 keeps the PDF front writable
/// against <c>Rendlio.Ir</c> alone. So the header read is first-party and sited here, below both
/// back-ends — the argument FS-07 §4 made for <see cref="GlyphPlacement"/> and FS-07 §7 row 5 made
/// again for <see cref="SfntGlyphOutlines"/>, applied a third time.
/// </para>
/// <para>
/// <b>Header-only is a contract, not a description of the current implementation.</b> No
/// <c>IDAT</c> is inflated and no entropy-coded data is touched. A PNG walk stops at the first
/// <c>IDAT</c>, which is where the format's ordering rules (PNG 1.2 §5.6) put every chunk read
/// here anyway; a JPEG walk stops at <c>SOS</c>, the first byte of entropy-coded data. The cost is
/// therefore a few hundred bytes of the input regardless of how large the image claims to be,
/// which is the property the guard is buying.
/// </para>
/// <para>
/// <b>The three transcode formats are read for their bounds and nothing else (RE-1253).</b> FS-01
/// §2.1 hands a BMP, GIF or TIFF to <see cref="BmpDecoder"/>, <see cref="GifDecoder"/> or
/// <see cref="TiffDecoder"/>, and FS-12 §11.2 puts this reader in front of each exactly as it is
/// in front of <see cref="PngDecoder"/>: the guard multiplies the bounds read here and the decoder
/// is never invoked for an image they put over the cap. So a BMP is read to its DIB header's
/// <c>biWidth</c>/<c>biHeight</c>, a GIF to its logical screen descriptor — the canvas the decoder
/// composites its first frame onto, and so the raster it returns — and a TIFF through one bounded
/// walk of its first IFD to <c>ImageWidth</c> and <c>ImageLength</c>, with no strip read. Every
/// other member of the record stays at its default for these three: what a pixel holds is the
/// decoder's to say, and a field read here only to be read again there would be a second reading
/// free to disagree with the first.
/// </para>
/// <para>
/// <b>It never throws.</b> The input is attacker-controlled by construction — FS-12 §2's threat
/// model puts image bytes inside the workbook — so every read is bounds-checked against the span
/// and a malformed header is <see langword="false"/> with <c>header</c> left at
/// <c>default</c>. There is no exception path to declare and none to test for.
/// </para>
/// <para>
/// <b>What a <see langword="true"/> return does and does not promise.</b> It promises the codec
/// was recognised and its dimensions, depth and component count were read from a well-formed
/// header — nothing about whether the pixel data behind it decodes. The ancillary flags
/// (<see cref="HasAlpha"/>'s <c>tRNS</c> half, <see cref="PngGamma"/>,
/// <see cref="PngHasSrgbChunk"/>, <see cref="PngHasIccp"/>, <see cref="JpegAdobeApp14"/>,
/// <see cref="JpegExifOrientation"/>) are what was readable before the walk stopped: a chunk or
/// segment whose declared length runs past the end of the input ends the walk, and a header whose
/// mandatory part was already read still returns <see langword="true"/>. That is deliberate —
/// FS-12 §11.2's caller needs the dimensions of a truncated file more than it needs a verdict on
/// its truncation, and the decoder that follows (<see cref="PngDecoder"/>) is the one that refuses.
/// </para>
/// </remarks>
/// <param name="Codec">Which encoded form the bytes are.</param>
/// <param name="Width">
/// Pixel width; never zero and never above <see cref="int.MaxValue"/>. For a GIF, the logical
/// screen's — the canvas <see cref="GifDecoder"/> returns — and not the first frame's.
/// </param>
/// <param name="Height">Pixel height; never zero and never above <see cref="int.MaxValue"/>.</param>
/// <param name="BitDepth">
/// Bits per sample: a PNG's <c>IHDR</c> bit depth (1, 2, 4, 8 or 16), or a JPEG's <c>SOFn</c>
/// sample precision — the same number <see cref="JpegPrecision"/> carries, repeated here so a
/// caller that does not care which codec it has still has one field to read. Zero for a BMP, a
/// GIF or a TIFF, which are read for their bounds alone (see the remarks).
/// </param>
/// <param name="Components">
/// Samples per pixel: 1, 2, 3 or 4 for a PNG, by <see cref="PngColorType"/> (an indexed image has
/// one, the palette index); a JPEG's <c>SOFn</c> component count <c>Nf</c>, so 3 for YCbCr and 4
/// for CMYK or YCCK. Zero for a BMP, a GIF or a TIFF.
/// </param>
/// <param name="HasAlpha">
/// Whether the image carries transparency: PNG colour type 4 or 6, or a <c>tRNS</c> chunk before
/// the first <c>IDAT</c>. Always <see langword="false"/> for a JPEG, which has no alpha channel in
/// any process ITU-T T.81 defines. <see langword="false"/> for a BMP, a GIF or a TIFF because it is
/// not read for them: whether one of those carries transparency is the alpha plane its decoder
/// returns, not a header field.
/// </param>
/// <param name="Interlaced">PNG Adam7 interlacing (<c>IHDR</c> interlace method 1).</param>
/// <param name="PngColorType">
/// The <c>IHDR</c> colour type — 0 greyscale, 2 truecolour, 3 indexed, 4 greyscale+alpha, 6
/// truecolour+alpha. Zero and meaningless unless <see cref="Codec"/> is
/// <see cref="ImageCodec.Png"/>.
/// </param>
/// <param name="JpegProcess">
/// The coding process the <c>SOFn</c> marker selects, or <see cref="JpegProcess.None"/> for a PNG.
/// </param>
/// <param name="JpegPrecision">
/// The <c>SOFn</c> sample precision in bits — 8 for baseline, 12 for the extended processes that
/// admit it, 2–16 for lossless. Zero for a PNG.
/// </param>
/// <param name="JpegAdobeApp14">
/// The transform flag of the <c>APP14</c> "Adobe" marker (0 = no transform, so CMYK or RGB by
/// component count; 1 = YCbCr; 2 = YCCK), or <see langword="null"/> when the marker is absent. The
/// distinction FS-07 §6 row 2 calls the "Adobe APP14 inversion ambiguity" is read from here.
/// </param>
/// <param name="JpegExifOrientation">
/// Exif tag <c>0x0112</c> out of the <c>APP1</c> Exif segment's IFD0, or <see langword="null"/>
/// when there is no Exif segment, no such tag, or the tag is not the single <c>SHORT</c> the Exif
/// specification defines it as.
/// </param>
/// <param name="PngGamma">
/// The <c>gAMA</c> chunk's raw value — gamma × 100000, PNG 1.2 §11.3.3.2 — or
/// <see langword="null"/> when there is no such chunk. Raw rather than divided, because this type
/// reports what the file says and converts nothing.
/// </param>
/// <param name="PngHasSrgbChunk">Whether an <c>sRGB</c> chunk precedes the first <c>IDAT</c>.</param>
/// <param name="PngHasIccp">Whether an <c>iCCP</c> chunk precedes the first <c>IDAT</c>.</param>
public readonly record struct ImageHeader(
    ImageCodec Codec,
    int Width,
    int Height,
    int BitDepth,
    int Components,
    bool HasAlpha,
    bool Interlaced,
    int PngColorType,
    JpegProcess JpegProcess,
    int JpegPrecision,
    int? JpegAdobeApp14,
    int? JpegExifOrientation,
    uint? PngGamma,
    bool PngHasSrgbChunk,
    bool PngHasIccp)
{
    /// <summary>
    /// How many pixels the file says go into an inch, across and down, or <see langword="null"/> when it says
    /// nothing or nothing usable: a PNG's <c>pHYs</c> in metres, a JPEG's JFIF density, a BMP's pixels per metre
    /// and a TIFF's two resolutions. A GIF has none to state.
    /// </summary>
    /// <remarks>
    /// What a picture's own size is, where nothing on the page gives it one: Excel lays the tiles of a chart's
    /// picture fill by it (FS-05 §7.1), and takes 96 for a file that says nothing.
    /// </remarks>
    public (double X, double Y)? DotsPerInch { get; init; }

    /// <summary>Centimetres and metres to the inch, the units the formats state their density in.</summary>
    private const double CentimetresPerInch = 2.54;

    private const double MetresPerInch = 0.0254;

    private static (double X, double Y)? Density(double x, double y, double inch) =>
        x > 0.0 && y > 0.0 ? (x * inch, y * inch) : null;

    /// <summary>The eight bytes every PNG opens with (PNG 1.2 §12.11).</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary><c>Exif</c> followed by two NULs — the <c>APP1</c> payload's identifier.</summary>
    private static ReadOnlySpan<byte> ExifIdentifier => [0x45, 0x78, 0x69, 0x66, 0x00, 0x00];

    /// <summary><c>Adobe</c> — the <c>APP14</c> payload's identifier.</summary>
    private static ReadOnlySpan<byte> AdobeIdentifier => [0x41, 0x64, 0x6F, 0x62, 0x65];

    /// <summary><c>JFIF</c> and a NUL — the <c>APP0</c> payload's identifier.</summary>
    private static ReadOnlySpan<byte> JfifIdentifier => [0x4A, 0x46, 0x49, 0x46, 0x00];

    /// <summary>Length, type and CRC — what a PNG chunk costs beyond its payload.</summary>
    private const int PngChunkOverhead = 12;

    // The chunk types this walk looks for, as the big-endian words their four ASCII bytes make —
    // the same shape SfntGlyphOutlines spells its table tags in, and for the same reason: a chunk
    // type is compared against the bytes on the wire, never decoded into a string first.
    private const uint IhdrTag = ((uint)'I' << 24) | ((uint)'H' << 16) | ((uint)'D' << 8) | 'R';
    private const uint IdatTag = ((uint)'I' << 24) | ((uint)'D' << 16) | ((uint)'A' << 8) | 'T';
    private const uint IendTag = ((uint)'I' << 24) | ((uint)'E' << 16) | ((uint)'N' << 8) | 'D';
    private const uint TrnsTag = ((uint)'t' << 24) | ((uint)'R' << 16) | ((uint)'N' << 8) | 'S';
    private const uint SrgbTag = ((uint)'s' << 24) | ((uint)'R' << 16) | ((uint)'G' << 8) | 'B';
    private const uint IccpTag = ((uint)'i' << 24) | ((uint)'C' << 16) | ((uint)'C' << 8) | 'P';
    private const uint GamaTag = ((uint)'g' << 24) | ((uint)'A' << 16) | ((uint)'M' << 8) | 'A';
    private const uint PhysTag = ((uint)'p' << 24) | ((uint)'H' << 16) | ((uint)'Y' << 8) | 's';

    /// <summary><c>IHDR</c>'s payload is exactly this long (PNG 1.2 §11.2.2).</summary>
    private const int IhdrLength = 13;

    /// <summary><c>BITMAPFILEHEADER</c> is this long, and the DIB header's size field follows it.</summary>
    private const int BmpFileHeaderLength = 14;

    /// <summary><c>BITMAPCOREHEADER</c>'s size — the one DIB header whose extents are 16-bit.</summary>
    private const uint BmpCoreHeader = 12;

    /// <summary>
    /// A GIF's signature and its logical screen descriptor: <c>GIF87a</c> or <c>GIF89a</c>, then the
    /// two 16-bit screen extents, the packed field, the background index and the aspect ratio.
    /// </summary>
    private const int GifHeaderLength = 13;

    /// <summary>TIFF's own header: the byte order, 42, and the first IFD's offset.</summary>
    private const int TiffHeaderLength = 8;

    /// <summary>TIFF 6.0's <c>ImageWidth</c> tag.</summary>
    private const int TiffImageWidth = 256;

    /// <summary>TIFF 6.0's <c>ImageLength</c> tag — the image's height.</summary>
    private const int TiffImageLength = 257;

    /// <summary>TIFF 6.0's <c>XResolution</c> and <c>YResolution</c> tags, a fraction each, and the tag of their unit.</summary>
    private const int TiffXResolution = 282;

    private const int TiffYResolution = 283;

    private const int TiffResolutionUnit = 296;

    /// <summary>
    /// The most IFD entries an Exif <c>APP1</c> walk will look at. An <c>APP1</c> payload is at
    /// most 65 533 bytes and a directory entry is 12, so 5 461 is already more than can be there;
    /// the constant is the bound stated rather than derived, so the walk is finite on its own terms
    /// and not only because the segment happens to be short.
    /// </summary>
    private const int MaxIfdEntries = 5461;

    /// <summary>One Exif IFD entry: tag, type, count, value-or-offset.</summary>
    private const int IfdEntryLength = 12;

    /// <summary>The Exif orientation tag.</summary>
    private const int ExifOrientationTag = 0x0112;

    /// <summary>Exif type 3 — a 16-bit unsigned integer.</summary>
    private const int ExifShortType = 3;

    /// <summary>
    /// The most bytes a decode of this image holds at once, for the registration FS-12 §11 item 3
    /// makes before one starts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-12 §11's cap counts pixels and the governor's budget counts bytes, so the two are only as
    /// safe together as this conversion. One place states it and every caller of
    /// <see cref="PngDecoder"/> and <see cref="JpegDecoder"/> registers it, or <see cref="PeakVerifyBytes"/>
    /// where it makes no samples: the two back-ends and the layout stage's picture edits.
    /// </para>
    /// <para>
    /// <b>A JPEG: <c>(5 × components) + 3</c> a pixel</b>, so 8, 18 or 23. No JPEG decoder can work a
    /// row at a time, because a progressive frame's coefficients are complete only after its last
    /// scan. Inside the inverse transform three things are live: a component's coefficients at four
    /// bytes a sample, its transformed plane at one, and the three-byte RGB raster. A subsampled
    /// component's planes are smaller, and the frame is counted as filled to the largest MCU there is,
    /// so this is an upper bound for a frame one pixel wide as well.
    /// </para>
    /// <para>
    /// <b>A PNG: its inflated scanlines and four bytes a pixel for the colour and alpha planes they
    /// are read into</b>, all live together: 13 for 16-bit RGBA, one of them for the filter byte a
    /// one-pixel-wide image pays per pixel. Never under eight, which is the decoded planes beside the
    /// RGBA copy the raster back-end makes of them. A BMP, a GIF or a TIFF is not decoded by either
    /// caller; the transcode registers those itself.
    /// </para>
    /// <para>Saturating: a header may claim more pixels than a byte count can say.</para>
    /// </remarks>
    public long PeakDecodeBytes => Codec == ImageCodec.Jpeg
        ? Bytes(Filled(Width) * Filled(Height), (5L * Components) + 3)
        : Bytes((long)Width * Height, Math.Max(8L, 4L + (((Components * BitDepth) + 7) / 8) + (Interlaced ? 2 : 1)));

    /// <summary>
    /// The most bytes <see cref="JpegDecoder.Verify"/> holds of a JPEG: <see cref="PeakDecodeBytes"/>
    /// without the samples, so four bytes a component of every pixel.
    /// </summary>
    public long PeakVerifyBytes => Bytes(Filled(Width) * Filled(Height), 4L * Components);

    /// <summary>A side of a JPEG frame, filled to whole MCUs of the largest size: four blocks of eight (T.81 §A.1.1).</summary>
    private static long Filled(int side) => (side + 31L) / 32 * 32;

    private static long Bytes(long pixels, long perPixel) =>
        pixels > long.MaxValue / perPixel ? long.MaxValue : pixels * perPixel;

    /// <summary>
    /// Reads what the encoded bytes say about themselves, without decoding them.
    /// </summary>
    /// <param name="bytes">
    /// The encoded image, or a prefix of it long enough to carry the header. Attacker-controlled:
    /// nothing in this method assumes the bytes are well-formed, or that there are any.
    /// </param>
    /// <param name="header">
    /// What the header said, when this returns <see langword="true"/>; <c>default</c> otherwise.
    /// </param>
    /// <returns>
    /// Whether the bytes opened with a PNG signature, a JPEG <c>SOI</c>, a GIF signature, a BMP's
    /// <c>BM</c> or a classic TIFF's byte-order mark <em>and</em> carried a well-formed header
    /// behind it — <c>IHDR</c>, <c>SOFn</c>, a logical screen descriptor, a DIB header, or a first
    /// IFD stating both extents. A recognised codec with a malformed or absent header is
    /// <see langword="false"/>, as is anything else, BigTIFF included.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>A dimension of zero is refused rather than reported.</b> PNG 1.2 §11.2.2 gives
    /// <c>IHDR</c>'s width and height a range of 1 to 2<sup>31</sup>−1, and ITU-T T.81's <c>SOFn</c>
    /// admits <c>Y = 0</c> only for a frame whose true height arrives later in a <c>DNL</c> marker
    /// — which is past the entropy-coded data this walk does not enter. Either way the number
    /// FS-12 §11.2 multiplies is not there, and a guard that multiplied by zero would pass every
    /// such file. The three transcode formats are held to the same rule, which is also the one
    /// their decoders refuse a zero extent by.
    /// </para>
    /// <para>
    /// <b>A BMP's DIB header is read at five sizes, one more than <see cref="BmpDecoder"/>
    /// decodes.</b> OS/2 2.x's 64-byte <c>BITMAPCOREHEADER2</c> keeps its extents where
    /// <c>BITMAPINFOHEADER</c> does and diverges only after <c>biCompression</c>, so its bounds are
    /// read here and FS-12 §11.2 can measure it — and the decoder then refuses it by name, which is
    /// a sentence FS-01 §2.1's report can carry. A header this method could not read would reach
    /// the report only as one that does not read.
    /// </para>
    /// <para>
    /// <b>A JPEG walk does not stop at the first <c>SOFn</c>; it stops at <c>SOS</c>.</b> The
    /// values are the first frame header's, always — but a second <c>SOFn</c> in the same header
    /// that disagrees with the first is a stream no reader can honour on the first one's terms, so
    /// it is reported as <see cref="JpegProcess.Other"/> rather than silently resolved. Continuing
    /// to <c>SOS</c> costs the marker segments between the two and decodes nothing; a hierarchical
    /// stream's later frames sit past that first scan and are not looked for.
    /// </para>
    /// </remarks>
    public static bool TryRead(ReadOnlySpan<byte> bytes, out ImageHeader header)
    {
        header = default;

        if (bytes.Length >= PngSignature.Length && bytes[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return TryReadPng(bytes, out header);
        }

        // SOI. Two bytes is the whole recognition test: JFIF and Exif framing differ only in which
        // APPn segment follows, and a JPEG with neither is still a JPEG.
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            return TryReadJpeg(bytes, out header);
        }

        // The three FS-01 §2.1 transcodes, each recognised by its own signature — none of which any
        // of the others, or either codec above, can open with.
        if (bytes.Length >= 6 && (bytes[..6].SequenceEqual("GIF87a"u8) || bytes[..6].SequenceEqual("GIF89a"u8)))
        {
            return TryReadGif(bytes, out header);
        }

        if (bytes.Length >= 2 && bytes[0] == 'B' && bytes[1] == 'M')
        {
            return TryReadBmp(bytes, out header);
        }

        if (bytes.Length >= 4 && IsTiffSignature(bytes, out bool littleEndian))
        {
            return TryReadTiff(bytes, littleEndian, out header);
        }

        return false;
    }

    /// <summary>Reads a BMP's bounds out of its DIB header.</summary>
    /// <param name="bytes">The encoded image; <c>BM</c> is already matched.</param>
    /// <param name="header">The bounds, when the DIB header was one this reader takes.</param>
    /// <returns>Whether a DIB header of a known size stated two positive extents.</returns>
    private static bool TryReadBmp(ReadOnlySpan<byte> bytes, out ImageHeader header)
    {
        header = default;

        if (bytes.Length < BmpFileHeaderLength + 4)
        {
            return false;
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[BmpFileHeaderLength..]);
        if (size is not (BmpCoreHeader or 40 or 64 or 108 or 124) || bytes.Length < BmpFileHeaderLength + size)
        {
            return false;
        }

        long width;
        long height;
        (double X, double Y)? density = null;
        if (size == BmpCoreHeader)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[18..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[20..]);
        }
        else
        {
            // A negative biHeight is a top-down bitmap of that many rows. Negated in long, because
            // int.MinValue has no positive counterpart — the order BmpDecoder takes the two steps in.
            width = BinaryPrimitives.ReadInt32LittleEndian(bytes[18..]);
            height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(bytes[22..]));
            density = Density(
                BinaryPrimitives.ReadInt32LittleEndian(bytes[38..]),
                BinaryPrimitives.ReadInt32LittleEndian(bytes[42..]),
                MetresPerInch);
        }

        if (width <= 0 || width > int.MaxValue || height <= 0 || height > int.MaxValue)
        {
            return false;
        }

        header = Bounds(ImageCodec.Bmp, (int)width, (int)height) with { DotsPerInch = density };
        return true;
    }

    /// <summary>Reads a GIF's logical screen descriptor.</summary>
    /// <param name="bytes">The encoded image; the signature is already matched.</param>
    /// <param name="header">The screen's bounds, when it states two non-zero extents.</param>
    /// <returns>Whether the descriptor was there and stated a screen with pixels in it.</returns>
    /// <remarks>
    /// The screen and not the first frame, because the screen is what <see cref="GifDecoder"/>
    /// returns — GIF89a §18 makes it the picture's extent and §20 places each frame inside it — so
    /// it is the number of pixels a decode allocates, which is what FS-12 §11.2 is bounding.
    /// </remarks>
    private static bool TryReadGif(ReadOnlySpan<byte> bytes, out ImageHeader header)
    {
        header = default;

        if (bytes.Length < GifHeaderLength)
        {
            return false;
        }

        int width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        int height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        if (width == 0 || height == 0)
        {
            return false;
        }

        header = Bounds(ImageCodec.Gif, width, height);
        return true;
    }

    /// <summary>Whether the first four bytes are a classic TIFF header's: <c>II</c> or <c>MM</c>, then 42.</summary>
    /// <param name="bytes">At least four bytes.</param>
    /// <param name="littleEndian">Whether the file is <c>II</c>-ordered.</param>
    /// <returns>Whether they are; BigTIFF's 43 is not.</returns>
    private static bool IsTiffSignature(ReadOnlySpan<byte> bytes, out bool littleEndian)
    {
        littleEndian = bytes[0] == 0x49 && bytes[1] == 0x49;
        bool bigEndian = bytes[0] == 0x4D && bytes[1] == 0x4D;
        return (littleEndian || bigEndian) && ReadUInt16(bytes[2..], littleEndian) == 42;
    }

    /// <summary>
    /// Walks a TIFF's first IFD — and nothing past it — for <c>ImageWidth</c> and
    /// <c>ImageLength</c>.
    /// </summary>
    /// <param name="bytes">The encoded image; the header's first four bytes are already matched.</param>
    /// <param name="littleEndian">Whether the file is <c>II</c>-ordered.</param>
    /// <param name="header">The bounds, when the directory stated both once each.</param>
    /// <returns>Whether the first IFD lay inside the input and stated two positive extents.</returns>
    /// <remarks>
    /// Bounded twice: the entry count is a 16-bit field, and the whole directory has to lie inside
    /// the input before one entry of it is read — a count running past the end is a directory
    /// whose bounds may sit in the part the walk cannot see. No strip offset is followed and no
    /// later IFD is visited; how many pages the chain holds is <see cref="TiffDecoder"/>'s to count.
    /// </remarks>
    private static bool TryReadTiff(ReadOnlySpan<byte> bytes, bool littleEndian, out ImageHeader header)
    {
        header = default;

        if (bytes.Length < TiffHeaderLength)
        {
            return false;
        }

        // Inside the file and past its own header, as TiffDecoder holds an IFD — and room for the
        // two-byte entry count with it.
        uint offset = ReadUInt32(bytes[4..], littleEndian);
        if (offset < TiffHeaderLength || offset > bytes.Length - 2)
        {
            return false;
        }

        int at = (int)offset;
        int entries = ReadUInt16(bytes[at..], littleEndian);
        at += 2;

        if (at + ((long)entries * IfdEntryLength) > bytes.Length)
        {
            return false;
        }

        long width = 0;
        long height = 0;
        double across = 0.0;
        double down = 0.0;
        long unit = 2;
        for (int index = 0; index < entries; index++)
        {
            ReadOnlySpan<byte> entry = bytes.Slice(at + (index * IfdEntryLength), IfdEntryLength);
            int tag = ReadUInt16(entry, littleEndian);
            switch (tag)
            {
                case TiffXResolution:
                    across = ReadTiffFraction(bytes, entry, littleEndian);
                    break;

                case TiffYResolution:
                    down = ReadTiffFraction(bytes, entry, littleEndian);
                    break;

                case TiffResolutionUnit:
                    _ = TryReadTiffValue(bytes, entry, littleEndian, out unit);
                    break;
            }

            if (tag is not (TiffImageWidth or TiffImageLength))
            {
                continue;
            }

            // A directory that names either tag twice states two bounds, and this walk does not
            // choose between them — TiffDecoder refuses any repeated tag outright. A zero is refused
            // as it is for every other codec, which is also what makes "already seen" a non-zero test.
            if ((tag == TiffImageWidth ? width : height) != 0
                || !TryReadTiffValue(bytes, entry, littleEndian, out long value)
                || value <= 0
                || value > int.MaxValue)
            {
                return false;
            }

            if (tag == TiffImageWidth)
            {
                width = value;
            }
            else
            {
                height = value;
            }
        }

        if (width == 0 || height == 0)
        {
            return false;
        }

        header = Bounds(ImageCodec.Tiff, (int)width, (int)height) with
        {
            DotsPerInch = unit switch
            {
                2 => Density(across, down, 1.0),
                3 => Density(across, down, CentimetresPerInch),
                _ => null,
            },
        };

        return true;
    }

    /// <summary>The fraction an IFD entry points to, or 0 when it is none that can be read.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="entry">The twelve-byte entry, whose type has to be <c>RATIONAL</c>.</param>
    /// <param name="littleEndian">Whether the file is <c>II</c>-ordered.</param>
    private static double ReadTiffFraction(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> entry, bool littleEndian)
    {
        uint offset = ReadUInt32(entry[8..], littleEndian);
        if (ReadUInt16(entry[2..], littleEndian) != 5 || offset + 8L > tiff.Length)
        {
            return 0.0;
        }

        ReadOnlySpan<byte> fraction = tiff.Slice((int)offset, 8);
        uint divisor = ReadUInt32(fraction[4..], littleEndian);
        return divisor == 0 ? 0.0 : (double)ReadUInt32(fraction, littleEndian) / divisor;
    }

    /// <summary>
    /// Reads the first value of one IFD entry the way <see cref="TiffDecoder"/> reads it: a
    /// <c>BYTE</c>, <c>SHORT</c> or <c>LONG</c>, in the entry's own four-byte value field when the
    /// values fit there and behind the offset that field holds otherwise (TIFF 6.0 §Section 2).
    /// </summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="entry">The twelve-byte entry.</param>
    /// <param name="littleEndian">Whether the file is <c>II</c>-ordered.</param>
    /// <param name="value">The first value, when there is one to read.</param>
    /// <returns>
    /// Whether the entry's type is one of the three, it holds at least one value, and every value it
    /// declares lies inside the input — the decoder's own conditions, so a bound read here is one it
    /// reads too.
    /// </returns>
    private static bool TryReadTiffValue(
        ReadOnlySpan<byte> tiff,
        ReadOnlySpan<byte> entry,
        bool littleEndian,
        out long value)
    {
        value = 0;

        int size = ReadUInt16(entry[2..], littleEndian) switch
        {
            1 => 1,
            3 => 2,
            4 => 4,
            _ => 0,
        };

        uint count = ReadUInt32(entry[4..], littleEndian);
        if (size == 0 || count == 0)
        {
            return false;
        }

        long declared = (long)count * size;
        ReadOnlySpan<byte> values = entry[8..];
        if (declared > 4)
        {
            uint offset = ReadUInt32(values, littleEndian);
            if (offset < TiffHeaderLength || offset + declared > tiff.Length)
            {
                return false;
            }

            values = tiff[(int)offset..];
        }

        value = size switch
        {
            1 => values[0],
            2 => ReadUInt16(values, littleEndian),
            _ => ReadUInt32(values, littleEndian),
        };

        return true;
    }

    /// <summary>
    /// A header for one of the three transcode formats: the codec and its bounds, and every other
    /// member at its default (see the type's remarks).
    /// </summary>
    /// <param name="codec"><see cref="ImageCodec.Bmp"/>, <see cref="ImageCodec.Gif"/> or <see cref="ImageCodec.Tiff"/>.</param>
    /// <param name="width">Pixel width, positive.</param>
    /// <param name="height">Pixel height, positive.</param>
    /// <returns>The header.</returns>
    private static ImageHeader Bounds(ImageCodec codec, int width, int height) => new(
        Codec: codec,
        Width: width,
        Height: height,
        BitDepth: 0,
        Components: 0,
        HasAlpha: false,
        Interlaced: false,
        PngColorType: 0,
        JpegProcess: JpegProcess.None,
        JpegPrecision: 0,
        JpegAdobeApp14: null,
        JpegExifOrientation: null,
        PngGamma: null,
        PngHasSrgbChunk: false,
        PngHasIccp: false);

    /// <summary>
    /// Walks a PNG's chunks from the signature to the first <c>IDAT</c>.
    /// </summary>
    /// <param name="bytes">The encoded image; the signature is already matched.</param>
    /// <param name="header">The header, when <c>IHDR</c> was well-formed.</param>
    /// <returns>Whether <c>IHDR</c> was the first chunk and held values the format admits.</returns>
    private static bool TryReadPng(ReadOnlySpan<byte> bytes, out ImageHeader header)
    {
        header = default;

        int at = PngSignature.Length;
        if (!TryReadChunkHeader(bytes, at, out int ihdrLength, out uint ihdrType) ||
            ihdrType != IhdrTag ||
            ihdrLength != IhdrLength)
        {
            return false;
        }

        ReadOnlySpan<byte> ihdr = bytes.Slice(at + 8, IhdrLength);
        uint width = BinaryPrimitives.ReadUInt32BigEndian(ihdr);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(ihdr[4..]);
        int bitDepth = ihdr[8];
        int colorType = ihdr[9];
        int compression = ihdr[10];
        int filter = ihdr[11];
        int interlace = ihdr[12];

        if (width == 0 || width > int.MaxValue || height == 0 || height > int.MaxValue)
        {
            return false;
        }

        if (!IsPngColorTypeAndDepth(colorType, bitDepth) || compression != 0 || filter != 0 || interlace > 1)
        {
            return false;
        }

        bool hasTrns = false;
        bool hasSrgb = false;
        bool hasIccp = false;
        uint? gamma = null;
        (double X, double Y)? density = null;

        at += PngChunkOverhead + IhdrLength;
        while (TryReadChunkHeader(bytes, at, out int length, out uint type))
        {
            if (type == IdatTag || type == IendTag)
            {
                break;
            }

            ReadOnlySpan<byte> payload = bytes.Slice(at + 8, length);
            if (type == TrnsTag)
            {
                hasTrns = true;
            }
            else if (type == SrgbTag)
            {
                hasSrgb = true;
            }
            else if (type == IccpTag)
            {
                hasIccp = true;
            }
            else if (type == GamaTag && payload.Length == 4)
            {
                gamma = BinaryPrimitives.ReadUInt32BigEndian(payload);
            }
            else if (type == PhysTag && payload.Length == 9 && payload[8] == 1)
            {
                density = Density(
                    BinaryPrimitives.ReadUInt32BigEndian(payload),
                    BinaryPrimitives.ReadUInt32BigEndian(payload[4..]),
                    MetresPerInch);
            }

            at += PngChunkOverhead + length;
        }

        header = new ImageHeader(
            Codec: ImageCodec.Png,
            Width: (int)width,
            Height: (int)height,
            BitDepth: bitDepth,
            Components: PngComponents(colorType),
            HasAlpha: colorType is 4 or 6 || hasTrns,
            Interlaced: interlace == 1,
            PngColorType: colorType,
            JpegProcess: JpegProcess.None,
            JpegPrecision: 0,
            JpegAdobeApp14: null,
            JpegExifOrientation: null,
            PngGamma: gamma,
            PngHasSrgbChunk: hasSrgb,
            PngHasIccp: hasIccp)
        {
            DotsPerInch = density,
        };

        return true;
    }

    /// <summary>
    /// Reads the length and type of the chunk at <paramref name="at"/>, when one fits.
    /// </summary>
    /// <param name="bytes">The encoded image.</param>
    /// <param name="at">Offset of the chunk's four length bytes.</param>
    /// <param name="length">The payload length, when the whole chunk is inside the input.</param>
    /// <param name="type">The four type bytes as one big-endian word.</param>
    /// <returns>Whether a whole chunk — length, type, payload and CRC — is inside the input.</returns>
    private static bool TryReadChunkHeader(ReadOnlySpan<byte> bytes, int at, out int length, out uint type)
    {
        length = 0;
        type = 0;

        // 8L rather than 8: the negative case is settled to the left, so an int sum that wrapped —
        // `at` above int.MaxValue - 8 — would come out negative, clear this comparison, and leave
        // the slice below, or the read behind it, to throw rather than returning false. Out of
        // reach of a byte[] and in reach of a span over native memory. Both sums of this method are
        // formed in long, this one and the one below. The copy in
        // PngDecoder.TryReadChunkHeader is the same; the two are a pair.
        if (at < 0 || at + 8L > bytes.Length)
        {
            return false;
        }

        uint declared = BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);

        // PNG 1.2 §5.3 caps a chunk length at 2^31-1, so the cast below is guarded by the comparison
        // before it.
        if (declared > int.MaxValue || at + (long)PngChunkOverhead + declared > bytes.Length)
        {
            return false;
        }

        length = (int)declared;
        type = BinaryPrimitives.ReadUInt32BigEndian(bytes[(at + 4)..]);
        return true;
    }

    /// <summary>Whether PNG 1.2 §11.2.2's table admits this colour type with this bit depth.</summary>
    /// <param name="colorType">The <c>IHDR</c> colour type.</param>
    /// <param name="bitDepth">The <c>IHDR</c> bit depth.</param>
    /// <returns>Whether the pair is one the format defines.</returns>
    internal static bool IsPngColorTypeAndDepth(int colorType, int bitDepth) => colorType switch
    {
        0 => bitDepth is 1 or 2 or 4 or 8 or 16,
        3 => bitDepth is 1 or 2 or 4 or 8,
        2 or 4 or 6 => bitDepth is 8 or 16,
        _ => false,
    };

    /// <summary>Samples per pixel for a PNG colour type — an indexed image has one, the index.</summary>
    /// <param name="colorType">The <c>IHDR</c> colour type.</param>
    /// <returns>The sample count.</returns>
    internal static int PngComponents(int colorType) => colorType switch
    {
        0 or 3 => 1,
        4 => 2,
        2 => 3,
        _ => 4,
    };

    /// <summary>
    /// Walks a JPEG's marker segments from <c>SOI</c> to <c>SOS</c>.
    /// </summary>
    /// <param name="bytes">The encoded image; <c>SOI</c> is already matched.</param>
    /// <param name="header">The header, when a well-formed <c>SOFn</c> was reached.</param>
    /// <returns>Whether a frame header was read.</returns>
    private static bool TryReadJpeg(ReadOnlySpan<byte> bytes, out ImageHeader header)
    {
        header = default;

        bool found = false;
        int width = 0;
        int height = 0;
        int precision = 0;
        int components = 0;
        JpegProcess process = JpegProcess.None;
        int? adobe = null;
        int? orientation = null;
        (double X, double Y)? density = null;

        int at = 2;
        while (at < bytes.Length)
        {
            // A marker is 0xFF followed by a non-zero, non-0xFF byte; 0xFF repeats are fill bytes
            // (ITU-T T.81 §B.1.1.2). Anything else in marker position is a stream this walk cannot
            // follow, and what has been read so far is what is returned.
            if (bytes[at] != 0xFF)
            {
                break;
            }

            while (at < bytes.Length && bytes[at] == 0xFF)
            {
                at++;
            }

            if (at >= bytes.Length)
            {
                break;
            }

            byte marker = bytes[at++];

            // FF 00 is a stuffed byte and never a marker (§B.1.1.5), so no length stands behind it. Taking
            // the next two bytes for one would skip a frame header that JpegDecoder, which steps over the
            // pair, reads: two sizes for one file.
            if (marker == 0x00)
            {
                break;
            }

            // TEM and RST0-7 carry no payload; a repeated SOI is tolerated the same way.
            if (marker is 0x01 or 0xD8 || (marker >= 0xD0 && marker <= 0xD7))
            {
                continue;
            }

            if (marker == 0xD9 || at + 2 > bytes.Length)
            {
                break;
            }

            int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);

            // The length counts its own two bytes, so anything under two is malformed and anything
            // past the end of the input ends the walk.
            if (segmentLength < 2 || at + segmentLength > bytes.Length)
            {
                break;
            }

            ReadOnlySpan<byte> payload = bytes.Slice(at + 2, segmentLength - 2);
            at += segmentLength;

            if (IsStartOfFrame(marker))
            {
                if (!TryReadFrameHeader(payload, out int frameWidth, out int frameHeight, out int framePrecision, out int frameComponents))
                {
                    // A malformed first frame header is a JPEG with no dimensions to report; a
                    // malformed second one is a stream whose frames disagree, which is Other.
                    if (!found)
                    {
                        return false;
                    }

                    process = JpegProcess.Other;
                    continue;
                }

                if (!found)
                {
                    found = true;
                    width = frameWidth;
                    height = frameHeight;
                    precision = framePrecision;
                    components = frameComponents;
                    process = ProcessOf(marker);
                }
                else if (frameWidth != width ||
                    frameHeight != height ||
                    framePrecision != precision ||
                    frameComponents != components ||
                    ProcessOf(marker) != process)
                {
                    process = JpegProcess.Other;
                }

                continue;
            }

            if (marker == 0xE0)
            {
                density ??= ReadJfifDensity(payload);
            }
            else if (marker == 0xEE)
            {
                adobe ??= ReadAdobeTransform(payload);
            }
            else if (marker == 0xE1)
            {
                orientation ??= ReadExifOrientation(payload);
            }
            else if (marker == 0xDA)
            {
                // SOS: entropy-coded data starts at the next byte and this walk does not read it.
                break;
            }
        }

        if (!found)
        {
            return false;
        }

        header = new ImageHeader(
            Codec: ImageCodec.Jpeg,
            Width: width,
            Height: height,
            BitDepth: precision,
            Components: components,
            HasAlpha: false,
            Interlaced: false,
            PngColorType: 0,
            JpegProcess: process,
            JpegPrecision: precision,
            JpegAdobeApp14: adobe,
            JpegExifOrientation: orientation,
            PngGamma: null,
            PngHasSrgbChunk: false,
            PngHasIccp: false)
        {
            DotsPerInch = density,
        };

        return true;
    }

    /// <summary>
    /// The density of an <c>APP0</c> JFIF segment: two versions, a unit, two 16-bit counts. Unit 0 states the shape
    /// of a pixel and no size.
    /// </summary>
    private static (double X, double Y)? ReadJfifDensity(ReadOnlySpan<byte> payload)
    {
        int at = JfifIdentifier.Length;
        if (payload.Length < at + 7 || !payload[..at].SequenceEqual(JfifIdentifier))
        {
            return null;
        }

        double x = BinaryPrimitives.ReadUInt16BigEndian(payload[(at + 3)..]);
        double y = BinaryPrimitives.ReadUInt16BigEndian(payload[(at + 5)..]);
        return payload[at + 2] switch
        {
            1 => Density(x, y, 1.0),
            2 => Density(x, y, CentimetresPerInch),
            _ => null,
        };
    }

    /// <summary>Whether the marker is one of ITU-T T.81 Table B.1's frame headers.</summary>
    /// <param name="marker">The marker byte, without its leading <c>0xFF</c>.</param>
    /// <returns>Whether it starts a frame.</returns>
    /// <remarks>
    /// <c>FFC4</c> is <c>DHT</c>, <c>FFC8</c> is the reserved <c>JPG</c> marker and <c>FFCC</c> is
    /// <c>DAC</c> — the three holes in the <c>C0</c>–<c>CF</c> block that are not frames.
    /// </remarks>
    private static bool IsStartOfFrame(byte marker) =>
        marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);

    /// <summary>Maps a frame marker onto the process it selects.</summary>
    /// <param name="marker">A marker <see cref="IsStartOfFrame"/> accepted.</param>
    /// <returns>The process.</returns>
    private static JpegProcess ProcessOf(byte marker) => marker switch
    {
        0xC0 => JpegProcess.Baseline,
        0xC1 => JpegProcess.Extended,
        0xC2 => JpegProcess.Progressive,
        0xC3 => JpegProcess.Lossless,
        0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF => JpegProcess.Arithmetic,
        _ => JpegProcess.Other,
    };

    /// <summary>
    /// Reads a frame header's payload: <c>P</c>, <c>Y</c>, <c>X</c>, <c>Nf</c> and the component
    /// specifications behind them (ITU-T T.81 §B.2.2).
    /// </summary>
    /// <param name="payload">The segment payload, without the two length bytes.</param>
    /// <param name="width">Frame width <c>X</c>.</param>
    /// <param name="height">Frame height <c>Y</c>.</param>
    /// <param name="precision">Sample precision <c>P</c>.</param>
    /// <param name="components">Component count <c>Nf</c>.</param>
    /// <returns>Whether the payload held a frame header the format admits.</returns>
    private static bool TryReadFrameHeader(
        ReadOnlySpan<byte> payload,
        out int width,
        out int height,
        out int precision,
        out int components)
    {
        width = 0;
        height = 0;
        precision = 0;
        components = 0;

        if (payload.Length < 6)
        {
            return false;
        }

        int declaredPrecision = payload[0];
        int declaredHeight = BinaryPrimitives.ReadUInt16BigEndian(payload[1..]);
        int declaredWidth = BinaryPrimitives.ReadUInt16BigEndian(payload[3..]);
        int declaredComponents = payload[5];

        // Nf is 1 to 255 and each component costs three more bytes; P is 2 to 16 across the
        // processes (§B.2.2's table). Y = 0 is the DNL case this walk cannot resolve.
        if (declaredWidth == 0 ||
            declaredHeight == 0 ||
            declaredComponents == 0 ||
            declaredPrecision is < 2 or > 16 ||
            payload.Length < 6 + (declaredComponents * 3))
        {
            return false;
        }

        width = declaredWidth;
        height = declaredHeight;
        precision = declaredPrecision;
        components = declaredComponents;
        return true;
    }

    /// <summary>Reads the transform flag out of an <c>APP14</c> payload, when it is Adobe's.</summary>
    /// <param name="payload">The segment payload, without the two length bytes.</param>
    /// <returns>The flag, or <see langword="null"/> when this is not an Adobe <c>APP14</c>.</returns>
    /// <remarks>
    /// The payload is <c>Adobe</c>, a two-byte version, two two-byte flag words and the one-byte
    /// transform — twelve bytes. Anything shorter, or identified otherwise, is somebody else's
    /// <c>APP14</c>.
    /// </remarks>
    private static int? ReadAdobeTransform(ReadOnlySpan<byte> payload) =>
        payload.Length >= 12 && payload[..AdobeIdentifier.Length].SequenceEqual(AdobeIdentifier)
            ? payload[11]
            : null;

    /// <summary>
    /// Reads Exif tag <c>0x0112</c> out of an <c>APP1</c> payload's IFD0.
    /// </summary>
    /// <param name="payload">The segment payload, without the two length bytes.</param>
    /// <returns>The orientation, or <see langword="null"/> when it is not there to read.</returns>
    /// <remarks>
    /// Every offset inside an Exif segment is relative to the TIFF header rather than to the file,
    /// which is the one thing a reader of this format has to get right and the one thing a hostile
    /// file will point past the end of the segment. Each is bounds-checked against the payload,
    /// and the directory walk is bounded by <see cref="MaxIfdEntries"/> as well as by the length.
    /// </remarks>
    private static int? ReadExifOrientation(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < ExifIdentifier.Length + 8 ||
            !payload[..ExifIdentifier.Length].SequenceEqual(ExifIdentifier))
        {
            return null;
        }

        ReadOnlySpan<byte> tiff = payload[ExifIdentifier.Length..];
        bool littleEndian = tiff[0] == 0x49 && tiff[1] == 0x49;
        bool bigEndian = tiff[0] == 0x4D && tiff[1] == 0x4D;
        if (!littleEndian && !bigEndian)
        {
            return null;
        }

        if (ReadUInt16(tiff[2..], littleEndian) != 42)
        {
            return null;
        }

        uint directoryOffset = ReadUInt32(tiff[4..], littleEndian);
        if (directoryOffset > tiff.Length - 2)
        {
            return null;
        }

        int at = (int)directoryOffset;
        int entries = ReadUInt16(tiff[at..], littleEndian);
        at += 2;

        if (entries > MaxIfdEntries || (long)at + ((long)entries * IfdEntryLength) > tiff.Length)
        {
            return null;
        }

        for (int index = 0; index < entries; index++)
        {
            ReadOnlySpan<byte> entry = tiff.Slice(at + (index * IfdEntryLength), IfdEntryLength);
            if (ReadUInt16(entry, littleEndian) != ExifOrientationTag)
            {
                continue;
            }

            // A SHORT of count 1 is the only shape the Exif specification gives this tag, and its
            // value sits inline in the first two bytes of the value field rather than behind an
            // offset. Anything else is a tag this reader declines to interpret.
            if (ReadUInt16(entry[2..], littleEndian) != ExifShortType || ReadUInt32(entry[4..], littleEndian) != 1)
            {
                return null;
            }

            return ReadUInt16(entry[8..], littleEndian);
        }

        return null;
    }

    /// <summary>
    /// Reads a 16-bit value in the byte order a TIFF structure declared — an Exif segment's, which
    /// is one, or a TIFF file's own.
    /// </summary>
    /// <param name="source">At least two bytes.</param>
    /// <param name="littleEndian">Whether the structure is <c>II</c>-ordered.</param>
    /// <returns>The value.</returns>
    private static int ReadUInt16(ReadOnlySpan<byte> source, bool littleEndian) =>
        littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(source)
            : BinaryPrimitives.ReadUInt16BigEndian(source);

    /// <summary>Reads a 32-bit value in the byte order a TIFF structure declared.</summary>
    /// <param name="source">At least four bytes.</param>
    /// <param name="littleEndian">Whether the structure is <c>II</c>-ordered.</param>
    /// <returns>The value.</returns>
    private static uint ReadUInt32(ReadOnlySpan<byte> source, bool littleEndian) =>
        littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(source)
            : BinaryPrimitives.ReadUInt32BigEndian(source);
}
