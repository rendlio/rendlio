using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// Writes the smallest font file <see cref="OpenTypeNames"/> can read: an sfnt header, a table
/// directory, and a <c>name</c> table holding exactly the records a test asks for.
/// </summary>
/// <remarks>
/// <para>Built rather than collected, for the reason <c>Rendlio.Harness.ZipBuilder</c> and
/// <c>HostileFileFactory</c> are: a fixture that has to be malformed in one specific way cannot be
/// found, and a font file committed to make a parser fail is a font file somebody has to licence.
/// Every byte below is a byte the reader looks at; nothing else is in these files, so they are not
/// renderable fonts and are not meant to be.</para>
/// <para>Big-endian throughout, because sfnt is.</para>
/// </remarks>
internal static class SfntBuilder
{
    /// <summary>One <c>name</c> record.</summary>
    /// <param name="Platform">Platform id — 3 Windows, 1 Macintosh.</param>
    /// <param name="Encoding">Encoding id.</param>
    /// <param name="Language">Language id — 0x0409 for Windows US English.</param>
    /// <param name="NameId">The name id: 1 family, 16 typographic family, 4 full name.</param>
    /// <param name="Value">The string.</param>
    internal sealed record NameRecord(int Platform, int Encoding, int Language, int NameId, string Value);

    /// <summary>A Windows US-English record, the shape every shipping font carries.</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="value">The string.</param>
    /// <returns>The record.</returns>
    internal static NameRecord Windows(int nameId, string value) => new(3, 1, 0x0409, nameId, value);

    /// <summary>A Macintosh Roman record — the fallback the reader accepts only where it is ASCII.</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="value">The string.</param>
    /// <returns>The record.</returns>
    internal static NameRecord Macintosh(int nameId, string value) => new(1, 0, 0, nameId, value);

    /// <summary>A single font whose only table is <c>name</c>.</summary>
    /// <param name="records">The name records.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Font(params NameRecord[] records) => Font(records, includeNameTable: true);

    /// <summary>A single font, optionally without a <c>name</c> table at all.</summary>
    /// <param name="records">The name records.</param>
    /// <param name="includeNameTable">Whether to emit the table directory entry and the table.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Font(IReadOnlyList<NameRecord> records, bool includeNameTable) =>
        Font(records, includeNameTable, fileOffset: 0);

    /// <summary>
    /// A single font placed at <paramref name="fileOffset"/> within its container.
    /// </summary>
    /// <param name="records">The name records.</param>
    /// <param name="includeNameTable">Whether to emit the table directory entry and the table.</param>
    /// <param name="fileOffset">Where this font's sfnt header starts within the whole file.</param>
    /// <returns>The font's bytes.</returns>
    /// <remarks>
    /// A table directory's offsets are measured from the start of the FILE, not from the start of
    /// the font — which is invisible in a single font, where the two are the same, and is the whole
    /// of how a <c>ttcf</c> member is addressed. Getting it wrong here produced a collection whose
    /// members all pointed at the first member's bytes and read as "no readable family", which is
    /// exactly the shape a real collection must not have.
    /// </remarks>
    private static byte[] Font(IReadOnlyList<NameRecord> records, bool includeNameTable, int fileOffset)
    {
        byte[] table = NameTable(records);
        var file = new List<byte>();

        int tables = includeNameTable ? 1 : 0;
        WriteU32(file, 0x00010000);            // sfntVersion: TrueType outlines
        WriteU16(file, tables);                // numTables
        WriteU16(file, 0);                     // searchRange   — never read
        WriteU16(file, 0);                     // entrySelector — never read
        WriteU16(file, 0);                     // rangeShift    — never read

        int tableOffset = fileOffset + 12 + (tables * 16);
        if (includeNameTable)
        {
            file.AddRange(Encoding.ASCII.GetBytes("name"));
            WriteU32(file, 0);                 // checkSum — never read
            WriteU32(file, (uint)tableOffset);
            WriteU32(file, (uint)table.Length);
        }

        file.AddRange(table);
        return [.. file];
    }

    /// <summary>A <c>ttcf</c> collection of the given fonts.</summary>
    /// <param name="fonts">Each member's records.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Collection(params NameRecord[][] fonts)
    {
        // Each member's size is independent of where it sits, so the offsets can be laid out first
        // and the members then written knowing them.
        int header = 12 + (fonts.Length * 4);
        var offsets = new List<int>();
        int at = header;
        foreach (NameRecord[] records in fonts)
        {
            offsets.Add(at);
            at += Font(records, includeNameTable: true, fileOffset: 0).Length;
        }

        var file = new List<byte>();
        WriteU32(file, 0x74746366);            // 'ttcf'
        WriteU32(file, 0x00010000);            // version 1.0
        WriteU32(file, (uint)fonts.Length);    // numFonts

        foreach (int offset in offsets)
        {
            WriteU32(file, (uint)offset);
        }

        for (int i = 0; i < fonts.Length; i++)
        {
            file.AddRange(Font(fonts[i], includeNameTable: true, fileOffset: offsets[i]));
        }

        return [.. file];
    }

    /// <summary>
    /// A font whose single <c>name</c> record points past the end of its own table — the malformed
    /// shape the reader skips rather than throwing on.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] FontWithRecordOutsideItsTable()
    {
        byte[] file = Font(Windows(1, "Anything"));

        // The record's string offset is the last-but-one field of the single name record: table
        // start + 6 (header) + 10 (record fields before it). Pushed past the table's length, the
        // reader must drop the record and report "no readable family" rather than read the file.
        int nameTable = 12 + 16;
        int stringOffsetField = nameTable + 6 + 10;
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(stringOffsetField), 0xFFFF);
        return file;
    }

    private static byte[] NameTable(IReadOnlyList<NameRecord> records)
    {
        var strings = new List<byte>();
        var offsets = new List<(int Offset, int Length)>();
        foreach (NameRecord record in records)
        {
            byte[] encoded = record.Platform == 3
                ? Encoding.BigEndianUnicode.GetBytes(record.Value)
                : Encoding.Latin1.GetBytes(record.Value);
            offsets.Add((strings.Count, encoded.Length));
            strings.AddRange(encoded);
        }

        var table = new List<byte>();
        WriteU16(table, 0);                                   // format 0
        WriteU16(table, records.Count);                       // count
        WriteU16(table, 6 + (records.Count * 12));            // stringOffset, relative to the table

        for (int i = 0; i < records.Count; i++)
        {
            NameRecord record = records[i];
            WriteU16(table, record.Platform);
            WriteU16(table, record.Encoding);
            WriteU16(table, record.Language);
            WriteU16(table, record.NameId);
            WriteU16(table, offsets[i].Length);
            WriteU16(table, offsets[i].Offset);
        }

        table.AddRange(strings);
        return [.. table];
    }

    private static void WriteU16(List<byte> into, int value)
    {
        into.Add((byte)(value >> 8));
        into.Add((byte)value);
    }

    private static void WriteU32(List<byte> into, uint value)
    {
        into.Add((byte)(value >> 24));
        into.Add((byte)(value >> 16));
        into.Add((byte)(value >> 8));
        into.Add((byte)value);
    }
}
