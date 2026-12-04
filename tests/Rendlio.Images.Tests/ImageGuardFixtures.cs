using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Images.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/SEC/image-100mp</c> and
/// <c>spec/fixtures/SEC/images-count</c> — FS-12 §2's threat <b>T11</b>, whose two guards are §11
/// item 1's per-sheet image cap (<b>W8105</b>, exit 4) and §11 item 2's pre-decode pixel cap
/// (<b>W8106</b>, image skipped, exit ≥ 1).
/// </summary>
/// <remarks>
/// <para><b>Both workbooks are one builder with two parameters</b> — how many anchors, and how big
/// the PNG says it is — because the two threats are the same file shape pushed along different
/// axes. T11's damage is a decode, and a decode is bounded by two numbers: how many images a sheet
/// asks for, and how many pixels each one claims.</para>
/// <para><b>The PNG's header lies and its payload does not.</b> <see cref="ImagePixels"/>'
/// <c>IHDR</c> declares 12 000 × 12 000 — 144 MP, comfortably past the 100 MP default — while its
/// <c>IDAT</c> carries one scanline of one pixel. That mismatch <em>is</em> the fixture: FS-12
/// §11.2 requires the bounds to be read from the codec header before any decode, so a file whose
/// header claims a bomb the payload cannot deliver is refused for what it claims, and the whole
/// package stays under two kilobytes. A real 144 MP PNG would prove the same thing and cost
/// 400 MB.</para>
/// <para><b>Nothing here reads the engine.</b> The caps the two workbooks are measured against come
/// from <c>ResourceLimitRegistry</c> at assertion time, so the generator cannot be tuned to the
/// limit it is meant to breach; 1 500 anchors and 12 000 px are round numbers half again and
/// roughly half again past their defaults, chosen so that a modest change to either default leaves
/// the fixture hostile.</para>
/// <para><b>One of the two is committed and one is generated, and the line is size.</b>
/// <see cref="ImagePixels"/> is about two kilobytes and lands in the tree with its
/// <c>spec/excel-verdicts.json</c> row. <see cref="ImageCount"/>'s drawing part is 1 500 anchors of
/// roughly 450 bytes each — some 650 KB stored, several times <c>spec/fixtures/README.md</c>'s
/// 200 KB ceiling for a committed input — so its directory holds <c>README.md</c> + <c>gen.json</c>
/// and this type writes the bytes at test time. Deflating it to fit would make the committed bytes
/// a function of the .NET runtime that produced them, which is the defect the stored rule exists
/// for.</para>
/// <para><b>Every image is hand-authored</b>, for the reason <c>ImageFixtures</c> gives: an image
/// produced by a library is an image whose bytes move when the library moves, and FS-00 §3 R4
/// makes a committed package a pure function of this file.</para>
/// </remarks>
internal static class ImageGuardFixtures
{
    /// <summary>FS-12 §11 item 2 — one anchored PNG whose header claims 144 MP.</summary>
    internal const string ImagePixels = "SEC/image-100mp";

    /// <summary>FS-12 §11 item 1 — 1 500 anchored pictures on one sheet over one media part.</summary>
    internal const string ImageCount = "SEC/images-count";

    /// <summary>The one sheet of <see cref="ImagePixels"/>.</summary>
    internal const string PixelSheet = "Bomb";

    /// <summary>The one sheet of <see cref="ImageCount"/>.</summary>
    internal const string CountSheet = "Swarm";

    /// <summary>The media part both fixtures carry, and the only one either of them declares.</summary>
    internal const string MediaPartName = "xl/media/image1.png";

    /// <summary>The <c>xdr:cNvPr/@name</c> of <see cref="ImagePixels"/>' one picture.</summary>
    internal const string PixelPictureName = "Bomb Picture";

    /// <summary>
    /// The width and the height <see cref="ImagePixels"/>' <c>IHDR</c> declares. 144 MP against
    /// FS-12 §5's 100 MP default.
    /// </summary>
    internal const int BombEdge = 12_000;

    /// <summary>
    /// How many <c>oneCellAnchor</c> pictures <see cref="ImageCount"/>'s one sheet carries. Half
    /// again FS-12 §5's 1 000 default, so the cap is breached at the thousand-and-first anchor and
    /// 499 more remain to prove the reader stopped rather than finished.
    /// </summary>
    internal const int CountAnchors = 1_500;

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [ImagePixels, ImageCount];

    /// <summary>The ones whose <c>input.xlsx</c> is committed to git.</summary>
    /// <remarks>
    /// <see cref="ImageCount"/> is absent, and its directory still exists: a generated fixture
    /// holds <c>README.md</c> + <c>gen.json</c> and its input is produced at test time
    /// (FS-12 §Fixtures).
    /// </remarks>
    internal static IReadOnlyList<string> CommittedFixtures => [ImagePixels];

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        ImagePixels => MediaPackages.Build(
            PixelSheet,
            [Part(Png(BombEdge, BombEdge))],
            [new PictureFrame(PixelPictureName, MediaPart.EmbedId(0))]),

        // One media part however many anchors, deliberately: FS-12 §11 item 1's cap counts what a
        // sheet ANCHORS, and a file that reached it by carrying a thousand distinct payloads would
        // be a container-budget test as much as an image one.
        ImageCount => MediaPackages.Build(
            CountSheet,
            [Part(Png(1, 1))],
            [.. Enumerable.Range(0, CountAnchors).Select(static index => new PictureFrame(
                string.Create(CultureInfo.InvariantCulture, $"Picture {index + 2}"),
                MediaPart.EmbedId(0)))]),

        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown SEC image fixture."),
    };

    /// <summary>The one media part both fixtures declare.</summary>
    /// <param name="png">The payload.</param>
    /// <returns>The part.</returns>
    internal static MediaPart Part(byte[] png) => new(MediaPartName, "png", "image/png", png);

    /// <summary>
    /// A truecolour PNG whose <c>IHDR</c> declares <paramref name="width"/> ×
    /// <paramref name="height"/> and whose <c>IDAT</c> carries one scanline of one pixel.
    /// </summary>
    /// <param name="width">The width the header claims.</param>
    /// <param name="height">The height the header claims.</param>
    /// <returns>The encoded image.</returns>
    /// <remarks>
    /// <para>For <c>Png(1, 1)</c> the payload matches the header and the image is an ordinary red
    /// pixel. For <c>Png(12000, 12000)</c> it does not, and that is the fixture: FS-12 §11.2's
    /// guard reads <c>IHDR</c> and stops, so a header claiming a bomb is refused whatever the
    /// payload would have decoded to — which is what lets the whole workbook be two kilobytes
    /// instead of four hundred megabytes. A decoder handed those bytes would fail at the second
    /// scanline; none ever is, and the guard is why.</para>
    /// <para>The <c>IDAT</c> is a <b>stored</b> deflate block rather than a compressed one, so the
    /// payload is a pure function of this method: deflate output is a property of the runtime that
    /// produced it (.NET 8 and .NET 10 disagree at <c>CompressionLevel.SmallestSize</c>), and a
    /// committed fixture's bytes may not depend on which one regenerated it. A stored block is
    /// legal deflate (RFC 1951 §3.2.4).</para>
    /// <para>PNG's chunk CRC is CRC-32/ISO-HDLC — the same polynomial, reflection and final
    /// complement the ZIP central directory uses (PNG 1.2 Annex D) — so
    /// <c>ZipBuilder.Crc32</c> computes it rather than a second copy of the same table living
    /// here.</para>
    /// </remarks>
    internal static byte[] Png(int width, int height)
    {
        // One scanline: the filter-type byte (0 = None) then one RGB triple, red.
        byte[] raw = [0x00, 0xFF, 0x00, 0x00];

        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;    // bit depth
        ihdr[9] = 2;    // colour type 2 = truecolour, three channels, no palette
        ihdr[10] = 0;   // compression method 0 = deflate, the only one PNG defines
        ihdr[11] = 0;   // filter method 0
        ihdr[12] = 0;   // interlace method 0 = none

        return Assemble(ihdr, Zlib(raw));
    }

    /// <summary>
    /// A 1 × 1 truecolour-with-alpha PNG — colour type 6, so <c>ImageHeader.HasAlpha</c> is true
    /// off the <c>IHDR</c> alone and no <c>tRNS</c> chunk is needed to reach the same answer.
    /// </summary>
    /// <returns>The encoded image.</returns>
    internal static byte[] PngWithAlpha()
    {
        // The filter-type byte then one RGBA quad: opaque red.
        byte[] raw = [0x00, 0xFF, 0x00, 0x00, 0xFF];

        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, 1);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), 1);
        ihdr[8] = 8;
        ihdr[9] = 6;    // colour type 6 = truecolour + alpha
        return Assemble(ihdr, Zlib(raw));
    }

    private static byte[] Assemble(byte[] ihdr, byte[] idat)
    {
        List<byte> png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", idat);
        Chunk(png, "IEND", []);
        return [.. png];

        static void Chunk(List<byte> png, string type, byte[] data)
        {
            byte[] length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
            png.AddRange(length);

            // The CRC covers the type and the data, and not the length field (PNG 1.2 §5.3).
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            png.AddRange(body);

            byte[] crc = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crc, ZipBuilder.Crc32(body));
            png.AddRange(crc);
        }
    }

    /// <summary>
    /// A baseline JPEG carrying its <c>SOF0</c> and nothing after it: <c>SOI</c>, a JFIF
    /// <c>APP0</c>, the frame header, then <c>EOI</c>.
    /// </summary>
    /// <param name="width">The width the frame header states.</param>
    /// <param name="height">The height it states.</param>
    /// <returns>The encoded image.</returns>
    /// <remarks>
    /// No entropy-coded scan, because nothing in this assembly decodes one: FS-12 §11.2's read
    /// stops at <c>SOS</c>, so a file that reaches <c>SOF0</c> is exactly as much JPEG as the guard
    /// and the model ever see. That is also what keeps it hand-authorable — a real scan would need
    /// Huffman tables and would put the bytes at the mercy of an encoder.
    /// </remarks>
    internal static byte[] Jpeg(int width, int height)
    {
        List<byte> jpeg =
        [
            0xFF, 0xD8,                                     // SOI
            0xFF, 0xE0, 0x00, 0x10,                         // APP0, length 16
            (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00,
            0x01, 0x02,                                     // version 1.02
            0x00,                                           // density units: none
            0x00, 0x01, 0x00, 0x01,                         // X and Y density
            0x00, 0x00,                                     // no thumbnail
            0xFF, 0xC0, 0x00, 0x11,                         // SOF0, length 17
            0x08,                                           // sample precision, bits
        ];

        // Height then width, both big-endian two-byte fields (ITU-T T.81 §B.2.2).
        jpeg.Add((byte)((height >> 8) & 0xFF));
        jpeg.Add((byte)(height & 0xFF));
        jpeg.Add((byte)((width >> 8) & 0xFF));
        jpeg.Add((byte)(width & 0xFF));

        // Three components — Y, Cb, Cr — each an id, a sampling-factor byte and a quantisation
        // table selector.
        jpeg.AddRange([0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01]);
        jpeg.AddRange([0xFF, 0xD9]);                        // EOI
        return [.. jpeg];
    }

    /// <summary>Wraps bytes in a zlib stream that stores them rather than compressing them.</summary>
    private static byte[] Zlib(byte[] raw)
    {
        // 0x78 0x01 — deflate with a 32 KiB window, no preset dictionary, and a check byte chosen
        // so that (0x78 << 8 | 0x01) % 31 == 0, which is the header's own validity rule
        // (RFC 1950 §2.2).
        List<byte> stream = [0x78, 0x01];

        // One final stored block: BFINAL=1, BTYPE=00, then LEN and its one's complement, both
        // little-endian (RFC 1951 §3.2.4).
        stream.Add(0x01);
        stream.Add((byte)(raw.Length & 0xFF));
        stream.Add((byte)((raw.Length >> 8) & 0xFF));
        stream.Add((byte)(~raw.Length & 0xFF));
        stream.Add((byte)((~raw.Length >> 8) & 0xFF));
        stream.AddRange(raw);

        // Adler-32 of the uncompressed data, big-endian (RFC 1950 §2.2, §9).
        uint a = 1;
        uint b = 0;
        foreach (byte value in raw)
        {
            a = (a + value) % 65_521;
            b = (b + a) % 65_521;
        }

        byte[] adler = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(adler, (b << 16) | a);
        stream.AddRange(adler);
        return [.. stream];
    }
}
