using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The OPC relationship types and part content types a corpus workbook is assembled from.
/// </summary>
/// <remarks>
/// Spelled out here rather than borrowed from <c>Rendlio.Ooxml.RelationshipRegistry</c> on purpose:
/// this project references no engine project (see the csproj), and a generator whose part graph
/// followed the reader's table could not falsify it. A relationship type that stops being
/// recognised has to show up as a *changed verdict* on a generated workbook, not as a silently
/// co-moving constant.
/// </remarks>
internal static class Opc
{
    /// <summary>The ECMA-376 relationship-type prefix.</summary>
    internal const string RelPrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The OPC package relationship-type prefix.</summary>
    internal const string PackageRelPrefix = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The Microsoft Office relationship-type prefix.</summary>
    internal const string MicrosoftRelPrefix = "http://schemas.microsoft.com/office/";

    /// <summary>SpreadsheetML's main namespace.</summary>
    internal const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>DrawingML's main namespace.</summary>
    internal const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The SpreadsheetML drawing namespace.</summary>
    internal const string SpreadsheetDrawing =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>The DrawingML chart namespace.</summary>
    internal const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>The OPC relationships namespace, for a <c>.rels</c> part's own root element.</summary>
    internal const string RelationshipsXmlns =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Content type of an ordinary (non macro-enabled) workbook part.</summary>
    internal const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    /// <summary>Content type of a macro-enabled workbook part.</summary>
    internal const string MacroWorkbookType = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";

    /// <summary>Content type of a worksheet part.</summary>
    internal const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>Content type of the style table.</summary>
    internal const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>Content type of the shared-string table.</summary>
    internal const string SharedStringsType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    /// <summary>Content type of a table (listObject) part.</summary>
    internal const string TableType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";

    /// <summary>Content type of a comments part.</summary>
    internal const string CommentsType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.comments+xml";

    /// <summary>Content type of an external-link part.</summary>
    internal const string ExternalLinkType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml";

    /// <summary>Content type of a pivot-cache definition part.</summary>
    internal const string PivotCacheType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.pivotCacheDefinition+xml";

    /// <summary>Content type of a connections part.</summary>
    internal const string ConnectionsType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.connections+xml";

    /// <summary>Content type of a worksheet drawing part.</summary>
    internal const string DrawingType = "application/vnd.openxmlformats-officedocument.drawing+xml";

    /// <summary>Content type of a chart part.</summary>
    internal const string ChartType = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";

    /// <summary>Content type of a VBA project part.</summary>
    internal const string VbaProjectType = "application/vnd.ms-office.vbaProject";

    /// <summary>Content type of the OPC core-properties part.</summary>
    internal const string CorePropertiesType =
        "application/vnd.openxmlformats-package.core-properties+xml";

    /// <summary>An <c>officeDocument</c>-prefixed relationship type.</summary>
    /// <param name="name">The type's last segment.</param>
    /// <returns>The full type URI.</returns>
    internal static string Rel(string name) => RelPrefix + "/" + name;
}

/// <summary>One relationship of a <c>.rels</c> part.</summary>
/// <param name="Id">The <c>Id</c> attribute, unique within its part.</param>
/// <param name="Type">The relationship type URI.</param>
/// <param name="Target">The target, relative to the owning part's directory unless external.</param>
/// <param name="External">Whether <c>TargetMode="External"</c> is written.</param>
internal sealed record CorpusRel(string Id, string Type, string Target, bool External = false);

/// <summary>One part of a corpus workbook package.</summary>
/// <param name="Name">The part name, without a leading slash — the ZIP entry name.</param>
/// <param name="ContentType">
/// The content type to write as an <c>Override</c>, or <see langword="null"/> when the part is
/// covered by a <c>Default</c> for its extension.
/// </param>
/// <param name="Bytes">The part's bytes.</param>
internal sealed record CorpusPart(string Name, string? ContentType, byte[] Bytes);

/// <summary>
/// Assembles the parts of one corpus workbook into a deterministic OPC package.
/// </summary>
/// <remarks>
/// <para><strong>Every entry is stored, never deflated.</strong> The sidecar pins the workbook's
/// SHA-256 (FS-13 §1.3 rule 2) and the batch's own rule is that a regenerated file is byte-identical
/// or gets a new id. Deflate output is a property of the runtime's compressor, not of this
/// generator: the same bytes through two .NET versions can differ by a byte or two, which would
/// break the pin for a reason nothing in this repository changed. Stored entries cost a few KiB on
/// files that are all size class S and remove the question entirely.</para>
/// <para>Part order is the order given, and <see cref="ZipBuilder"/> pins every timestamp, so two
/// runs write identical archives.</para>
/// </remarks>
internal static class CorpusPackage
{
    /// <summary>The XML declaration every part opens with.</summary>
    internal const string Declaration = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";

    /// <summary>Builds the package.</summary>
    /// <param name="parts">
    /// Every part except <c>[Content_Types].xml</c>, which is written from this list. The package
    /// relationship part <c>_rels/.rels</c> is one of these, like any other.
    /// </param>
    /// <param name="defaults">Extension → content type pairs beyond <c>rels</c> and <c>xml</c>.</param>
    /// <returns>The archive bytes.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static byte[] Build(
        IReadOnlyList<CorpusPart> parts,
        IReadOnlyList<(string Extension, string ContentType)> defaults)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(defaults);

        var entries = new List<ZipEntrySpec>
        {
            new("[Content_Types].xml", Encoding.UTF8.GetBytes(ContentTypes(parts, defaults)), ZipMethod.Stored),
        };

        foreach (CorpusPart part in parts)
        {
            entries.Add(new ZipEntrySpec(part.Name, part.Bytes, ZipMethod.Stored));
        }

        return ZipBuilder.Build(entries);
    }

    /// <summary>An XML part carrying UTF-8 text.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="contentType">Its content type, or null when a default covers it.</param>
    /// <param name="xml">The part's XML, without the declaration.</param>
    /// <returns>The part.</returns>
    internal static CorpusPart Xml(string name, string? contentType, string xml) =>
        new(name, contentType, Encoding.UTF8.GetBytes(Declaration + xml));

    /// <summary>A <c>.rels</c> part.</summary>
    /// <param name="name">The part name, e.g. <c>xl/_rels/workbook.xml.rels</c>.</param>
    /// <param name="relationships">Its relationships, in document order.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is null.</exception>
    internal static CorpusPart Rels(string name, IReadOnlyList<CorpusRel> relationships)
    {
        ArgumentNullException.ThrowIfNull(relationships);

        var xml = new StringBuilder();
        xml.Append("<Relationships xmlns=\"").Append(Opc.RelationshipsXmlns).Append("\">");
        foreach (CorpusRel one in relationships)
        {
            xml.Append("<Relationship Id=\"").Append(one.Id)
                .Append("\" Type=\"").Append(one.Type)
                .Append("\" Target=\"").Append(Escape(one.Target)).Append('"');
            if (one.External)
            {
                xml.Append(" TargetMode=\"External\"");
            }

            xml.Append("/>");
        }

        xml.Append("</Relationships>");
        return Xml(name, null, xml.ToString());
    }

    /// <summary>XML-escapes text for an element body or a double-quoted attribute value.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);
    }

    private static string ContentTypes(
        IReadOnlyList<CorpusPart> parts,
        IReadOnlyList<(string Extension, string ContentType)> defaults)
    {
        var xml = new StringBuilder();
        xml.Append(Declaration);
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        foreach ((string extension, string contentType) in defaults)
        {
            xml.Append("<Default Extension=\"").Append(extension)
                .Append("\" ContentType=\"").Append(contentType).Append("\"/>");
        }

        foreach (CorpusPart part in parts.Where(static part => part.ContentType is not null))
        {
            xml.Append("<Override PartName=\"/").Append(part.Name)
                .Append("\" ContentType=\"").Append(part.ContentType).Append("\"/>");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }
}

/// <summary>
/// The two raster images the batch embeds, written byte by byte so they are identical on every
/// machine.
/// </summary>
/// <remarks>
/// <para>Neither is produced by an imaging library. A PNG encoder chooses filter bytes and a
/// compression level, and a BMP writer chooses padding and a header flavour — all of them free
/// choices that a library version bump is allowed to change, and all of them inside the SHA-256 the
/// sidecar pins.</para>
/// <para>The PNG's <c>IDAT</c> is a zlib stream made of <em>stored</em> deflate blocks, which is
/// what removes the compressor from the picture: RFC 1951 §3.2.4 admits an uncompressed block, and
/// RFC 1950's Adler-32 is arithmetic over the raw scanlines. The image is deliberately trivial —
/// nothing here is testing an image, only that a package legitimately holds one.</para>
/// </remarks>
internal static class CorpusImages
{
    private const int Side = 4;

    /// <summary>A 4×4 opaque-red 8-bit RGB PNG.</summary>
    /// <returns>The file bytes.</returns>
    internal static byte[] Png()
    {
        // One filter byte (0 = None) then Side RGB triples, per scanline (PNG 1.2 §9).
        byte[] raw = new byte[Side * ((Side * 3) + 1)];
        for (int row = 0; row < Side; row++)
        {
            int at = row * ((Side * 3) + 1);
            raw[at] = 0;
            for (int column = 0; column < Side; column++)
            {
                raw[at + 1 + (column * 3)] = 0xC0;
                raw[at + 2 + (column * 3)] = 0x30;
                raw[at + 3 + (column * 3)] = 0x30;
            }
        }

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Side);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Side);
        header[8] = 8;    // bit depth
        header[9] = 2;    // colour type: truecolour
        header[10] = 0;   // deflate
        header[11] = 0;   // adaptive filtering
        header[12] = 0;   // no interlace
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", Zlib(raw));
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A 4×4 opaque-blue 24-bit BITMAPINFOHEADER bitmap.</summary>
    /// <returns>The file bytes.</returns>
    /// <remarks>
    /// The batch needs one raster that is neither JPEG nor PNG for
    /// <c>F-IMG-transcode</c>'s construct, and BMP is the one raster format whose bytes are fully
    /// determined by the pixels: rows bottom-up, each padded to a multiple of four bytes.
    /// </remarks>
    internal static byte[] Bmp()
    {
        const int stride = ((Side * 3) + 3) / 4 * 4;
        const int pixelOffset = 14 + 40;
        int length = pixelOffset + (stride * Side);

        byte[] bmp = new byte[length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), pixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), Side);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), Side);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(34), stride * Side);

        for (int row = 0; row < Side; row++)
        {
            int at = pixelOffset + (row * stride);
            for (int column = 0; column < Side; column++)
            {
                bmp[at + (column * 3)] = 0xC0;      // blue
                bmp[at + (column * 3) + 1] = 0x40;  // green
                bmp[at + (column * 3) + 2] = 0x20;  // red
            }
        }

        return bmp;
    }

    private static void Chunk(MemoryStream png, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);

        byte[] typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typed);
        data.CopyTo(typed.AsSpan(4));
        png.Write(typed);

        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32Big(typed));
        png.Write(crc);
    }

    // PNG and ZIP share the CRC-32 polynomial, so the table-driven routine ZipBuilder already
    // carries is the same arithmetic; only the byte order of the stored result differs.
    private static uint Crc32Big(ReadOnlySpan<byte> data) => ZipBuilder.Crc32(data);

    private static byte[] Zlib(byte[] raw)
    {
        var stream = new MemoryStream();
        stream.WriteByte(0x78);  // CM=8, CINFO=7
        stream.WriteByte(0x01);  // FCHECK making the header a multiple of 31, no preset dictionary

        // RFC 1951 §3.2.4: a stored block is BFINAL+BTYPE=00, then LEN and its one's complement.
        Span<byte> sizes = stackalloc byte[4];
        int at = 0;
        while (at < raw.Length)
        {
            int block = Math.Min(0xFFFF, raw.Length - at);
            stream.WriteByte((byte)(at + block == raw.Length ? 1 : 0));
            BinaryPrimitives.WriteUInt16LittleEndian(sizes, (ushort)block);
            BinaryPrimitives.WriteUInt16LittleEndian(sizes[2..], (ushort)~block);
            stream.Write(sizes);
            stream.Write(raw, at, block);
            at += block;
        }

        Span<byte> adler = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(adler, Adler32(raw));
        stream.Write(adler);
        return stream.ToArray();
    }

    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint modulus = 65521;
        uint low = 1;
        uint high = 0;
        foreach (byte value in data)
        {
            low = (low + value) % modulus;
            high = (high + low) % modulus;
        }

        return (high << 16) | low;
    }
}
