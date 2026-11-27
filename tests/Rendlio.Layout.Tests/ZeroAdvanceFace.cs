using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// One synthetic sfnt: a face whose digits all measure zero, so FS-03 §2.1 step 3's
/// <c>max(1, …)</c> has something to floor.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it has to be built rather than found.</b> FS-06 §4's formula is
/// <c>ceil(advance / upem × sizePt × 96 / 72)</c>, and the ceiling of any positive number is at
/// least 1 — so no size, however small, reaches zero from a face whose digits carry a real advance.
/// All twenty-six bundled faces do. Zero is reachable only from a font whose digit advances are
/// themselves zero, and the FS's floor is the line that stops that font dividing by zero in §2.2's
/// <c>Truncate(128 / MDW)</c>.
/// </para>
/// <para>
/// <b>Deliberately not <c>Rendlio.Text.Tests.SyntheticSfnt</c>.</b> That builder is the general one
/// — every field a parameter, forty kilobytes of it — and it belongs to the project whose reader it
/// pins. This is one face for one assertion, so it is written here rather than compiled in from
/// another test project, and it writes only what <c>SfntFont</c> and <c>SfntHorizontalMetrics</c>
/// actually read: five tables, no outlines, no names.
/// </para>
/// <para>
/// Checksums are written as zero. The reader does not verify them (nothing in <c>SfntFont</c> reads
/// the field), and a face this file is the only consumer of has no other reader to satisfy — the
/// alternative would be encoding a checksum algorithm nobody checks.
/// </para>
/// </remarks>
internal static class ZeroAdvanceFace
{
    /// <summary>The em square the face declares. Any non-zero value; 1000 keeps the arithmetic per-mille.</summary>
    private const ushort UnitsPerEm = 1000;

    /// <summary>Bytes in the offset table that precedes the directory.</summary>
    private const int OffsetTableLength = 12;

    /// <summary>Bytes in one directory record: tag, checksum, offset, length.</summary>
    private const int DirectoryRecordLength = 16;

    /// <summary>
    /// The face's bytes: one glyph, of advance zero, and a <c>cmap</c> that maps nothing — so every
    /// digit resolves to glyph 0 (FS-06 §4's stated behaviour) and glyph 0's advance is zero.
    /// </summary>
    /// <returns>A complete, readable sfnt whose MDW is 0 px at every size.</returns>
    internal static byte[] Build()
    {
        // Tag order in the directory is ASCII ascending, which is what a well-formed sfnt states
        // and what a binary-searching reader would need. Written sorted rather than sorted at
        // build time so the order is visible here.
        (string Tag, byte[] Content)[] tables =
        [
            ("cmap", Cmap()),
            ("head", Head()),
            ("hhea", Hhea()),
            ("hmtx", Hmtx()),
            ("maxp", Maxp()),
        ];

        int directoryEnd = OffsetTableLength + (tables.Length * DirectoryRecordLength);
        byte[] font = new byte[directoryEnd + tables.Sum(static table => Padded(table.Content.Length))];

        // sfntVersion 1.0 — TrueType outlines — then the three binary-search hints, written to
        // their correct values for a five-table directory even though nothing here reads them.
        BinaryPrimitives.WriteUInt32BigEndian(font, 0x0001_0000);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)tables.Length);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(6), 4 * DirectoryRecordLength);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt16BigEndian(
            font.AsSpan(10), (ushort)((tables.Length * DirectoryRecordLength) - (4 * DirectoryRecordLength)));

        int record = OffsetTableLength;
        int content = directoryEnd;
        foreach ((string tag, byte[] bytes) in tables)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(font.AsSpan(record));
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(record + 4), 0);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(record + 8), (uint)content);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(record + 12), (uint)bytes.Length);

            bytes.CopyTo(font.AsSpan(content));
            record += DirectoryRecordLength;
            content += Padded(bytes.Length);
        }

        return font;
    }

    /// <summary>A table length rounded up to the four-byte boundary the format aligns tables on.</summary>
    /// <param name="length">The table's own length.</param>
    /// <returns>The space it occupies.</returns>
    private static int Padded(int length) => (length + 3) & ~3;

    /// <summary>
    /// A <c>head</c> whose only field this reader looks at is <c>unitsPerEm</c>, at offset 18.
    /// </summary>
    /// <returns>The table.</returns>
    private static byte[] Head()
    {
        byte[] table = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x0001_0000);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(4), 0x0001_0000);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(12), 0x5F0F_3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(18), UnitsPerEm);
        return table;
    }

    /// <summary>
    /// An <c>hhea</c> whose only field this reader looks at is <c>numberOfHMetrics</c>, its last,
    /// at offset 34.
    /// </summary>
    /// <returns>The table.</returns>
    private static byte[] Hhea()
    {
        byte[] table = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x0001_0000);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(34), 1);
        return table;
    }

    /// <summary>A <c>maxp</c> declaring one glyph, at offset 4.</summary>
    /// <returns>The table.</returns>
    private static byte[] Maxp()
    {
        byte[] table = new byte[6];
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x0000_5000);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), 1);
        return table;
    }

    /// <summary>
    /// An <c>hmtx</c> of one <c>longHorMetric</c>: advance <b>zero</b>, left side bearing zero.
    /// The whole point of the face.
    /// </summary>
    /// <returns>The table.</returns>
    private static byte[] Hmtx() => new byte[4];

    /// <summary>
    /// A <c>cmap</c> with one Windows BMP format-4 subtable covering nothing but the required
    /// terminating segment — so every digit misses and resolves to glyph 0.
    /// </summary>
    /// <returns>The table.</returns>
    private static byte[] Cmap()
    {
        // Format 4 with segCount 1: the mandatory 0xFFFF → 0xFFFF segment mapping to glyph 0, and
        // nothing else. 16 bytes of subtable header, then four arrays of one entry each plus the
        // reservedPad.
        const ushort segCount = 1;
        byte[] subtable = new byte[16 + (2 * ((4 * segCount) + 1))];

        BinaryPrimitives.WriteUInt16BigEndian(subtable, 4);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(2), (ushort)subtable.Length);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(6), segCount * 2);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(10), 0);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(12), 0);

        // endCode[0], reservedPad, startCode[0], idDelta[0], idRangeOffset[0]. idDelta 1 maps
        // 0xFFFF to 0 by the format's own modulo-65536 arithmetic, which is what every real font
        // writes for the terminator.
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(14), 0xFFFF);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(16), 0);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(18), 0xFFFF);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16BigEndian(subtable.AsSpan(22), 0);

        byte[] table = new byte[12 + subtable.Length];
        BinaryPrimitives.WriteUInt16BigEndian(table, 0);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(8), 12);
        subtable.CopyTo(table.AsSpan(12));
        return table;
    }
}
