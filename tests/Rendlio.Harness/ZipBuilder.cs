using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Harness;

/// <summary>How an entry's bytes are stored.</summary>
internal enum ZipMethod
{
    Stored = 0,
    Deflate = 8,
}

/// <summary>
/// One entry to write. The knobs exist so a test can build the archives an attacker would:
/// forged local headers, encryption flags, unsupported methods, traversal names.
/// </summary>
/// <param name="Name">Entry name, written verbatim.</param>
/// <param name="Content">Uncompressed bytes.</param>
/// <param name="Method">Storage method.</param>
/// <param name="ExtraFlags">General-purpose bits to set beyond the UTF-8 bit.</param>
/// <param name="ForgedLocalCompressedSize">A compressed size to write into the local header only.</param>
/// <param name="ForgedLocalUncompressedSize">An uncompressed size to write into the local header only.</param>
/// <param name="ForgedLocalCrc">A CRC to write into the local header only.</param>
/// <param name="ForgedCentralMethod">A method to write into the central directory only.</param>
/// <param name="RawNameBytes">Name bytes to write instead of encoding <paramref name="Name"/>.</param>
/// <param name="RawPayload">
/// Bytes to store verbatim instead of compressing <paramref name="Content"/>. Both headers still
/// describe <paramref name="Content"/>'s length and CRC, so the entry is structurally sound and
/// only its payload is wrong — which is how an undecodable stream is reached without tripping an
/// earlier guard, and equally how an entry that declares a harmless size and decompresses to
/// gigabytes is reached (<c>HostileFileFactory</c>'s two bomb fixtures).
/// </param>
/// <param name="Zip64OffsetInExtra">
/// Write the central record's local-header offset as the ZIP64 placeholder and carry the real
/// value in a ZIP64 extra field. Only the offset is placeholdered, which is the shape a producer
/// emits for an archive past 4 GB and the case a positional reader of the extra field gets wrong.
/// </param>
/// <param name="UseDataDescriptor">
/// Write the entry the way a streaming producer does: general-purpose bit 3 set, the local
/// header's CRC and both sizes written as zero, and the true values repeated in a data
/// descriptor after the payload (APPNOTE 4.3.9/4.4.4). The central record still carries the
/// real values.
/// </param>
/// <param name="ForgedCentralDiskStart">
/// A disk-start number to write into the central record. Non-zero means the entry's data lives
/// on another volume, which FS-12 §3.1 step 3 refuses.
/// </param>
/// <param name="Zip64DiskInExtra">
/// Write the central record's disk-start as the ZIP64 0xFFFF placeholder and carry this disk
/// number in a ZIP64 extra field, the way APPNOTE 4.5.3 says a multi-volume archive past
/// 65,535 disks is written. <see langword="null"/> leaves the placeholder unused. Zero is a
/// meaningful value, not "off": placeholder-in-header with zero-in-extra is the archive that
/// tells apart a reader which refuses on the stored field from one which resolves it first.
/// </param>
/// <param name="LocalExtra">Extra fields to write into the local header, headers of their own included.</param>
internal sealed record ZipEntrySpec(
    string Name,
    byte[] Content,
    ZipMethod Method = ZipMethod.Deflate,
    ushort ExtraFlags = 0,
    uint? ForgedLocalCompressedSize = null,
    uint? ForgedLocalUncompressedSize = null,
    uint? ForgedLocalCrc = null,
    ushort? ForgedCentralMethod = null,
    byte[]? RawNameBytes = null,
    byte[]? RawPayload = null,
    bool Zip64OffsetInExtra = false,
    bool UseDataDescriptor = false,
    ushort? ForgedCentralDiskStart = null,
    uint? Zip64DiskInExtra = null,
    byte[]? LocalExtra = null)
{
    internal static ZipEntrySpec Text(string name, string content, ZipMethod method = ZipMethod.Deflate) =>
        new(name, Encoding.UTF8.GetBytes(content), method);

    /// <summary>
    /// The room Excel leaves in a local header for a part to grow in (extra field 0xA220): the
    /// field's own header, its signature, the size it began with, and zeros.
    /// </summary>
    /// <param name="size">The field's stated size: the signature, the initial size and the zeros.</param>
    /// <returns>A value for <see cref="LocalExtra"/>.</returns>
    internal static byte[] ExcelPadding(ushort size)
    {
        byte[] field = new byte[4 + size];
        BinaryPrimitives.WriteUInt16LittleEndian(field, 0xA220);
        BinaryPrimitives.WriteUInt16LittleEndian(field.AsSpan(2), size);
        BinaryPrimitives.WriteUInt16LittleEndian(field.AsSpan(4), 0xA028);
        BinaryPrimitives.WriteUInt16LittleEndian(field.AsSpan(6), size);
        return field;
    }
}

/// <summary>
/// A ZIP writer with no opinions: it emits exactly what it is told, including archives no
/// well-behaved producer would write. <c>ZipArchive</c> cannot do that, which is the whole
/// point — the guards under test exist for archives that break the rules.
/// </summary>
/// <remarks>
/// Timestamps are pinned to 1980-01-01 (DOS zero date) so the bytes are reproducible, matching
/// the convention the PARSE fixture already uses.
/// </remarks>
internal static class ZipBuilder
{
    private const ushort Utf8NameFlag = 0x0800;
    private const ushort DataDescriptorFlag = 0x0008;
    private const ushort DosDate1980 = 0x0021;
    private const ushort DosTimeMidnight = 0x0000;
    private const uint Zip64Placeholder = uint.MaxValue;
    private const ushort Zip64DiskPlaceholder = ushort.MaxValue;
    private const ushort Zip64ExtraFieldId = 0x0001;
    private const uint DataDescriptorSignature = 0x0807_4B50;

    private static readonly uint[] Crc32Table = BuildCrc32Table();

    internal static byte[] Build(params ZipEntrySpec[] entries) => Build((IReadOnlyList<ZipEntrySpec>)entries);

    internal static byte[] Build(IReadOnlyList<ZipEntrySpec> entries) =>
        Build(entries, forgedZip64EntryCount: null);

    internal static byte[] BuildStored(params ZipEntrySpec[] entries) =>
        BuildStored((IReadOnlyList<ZipEntrySpec>)entries);

    /// <summary>
    /// The same archive with every entry <b>stored</b> — the shape a fixture committed under
    /// <c>spec/</c> has to be in.
    /// </summary>
    /// <param name="entries">
    /// The entries to write. None may carry a <c>RawPayload</c> or a <c>ForgedCentralMethod</c>.
    /// </param>
    /// <returns>The archive bytes.</returns>
    /// <exception cref="ArgumentException">
    /// An entry carries a <c>RawPayload</c>, whose bytes describe a compressed stream that storing
    /// would relabel rather than re-encode; or a <c>ForgedCentralMethod</c>, which would leave the
    /// central directory declaring a method the local record contradicts.
    /// </exception>
    /// <remarks>
    /// <para><b><see cref="ZipEntrySpec.Method"/> is overwritten, not validated</b>, and that
    /// asymmetry with the two guards above is forced rather than chosen:
    /// <see cref="ZipEntrySpec"/> defaults <c>Method</c> to <see cref="ZipMethod.Deflate"/>, so an
    /// entry that asked for deflate and an entry that said nothing are the same value and no guard
    /// here can tell them apart. Refusing <c>Deflate</c> would refuse every caller. An entry whose
    /// compressed stream really is the subject therefore does not come through this method at all
    /// — it goes to <see cref="Build(IReadOnlyList{ZipEntrySpec})"/> with its method set, which is
    /// how <c>SEC/undecodable-deflate</c> and <c>SEC/ratio-bomb</c> are written, and
    /// <c>CommittedWorkbookCompressionTests</c> is what holds the pair of them to exactly that
    /// list.</para>
    /// </remarks>
    /// <remarks>
    /// <para>
    /// <see cref="Deflate"/>'s output is a property of the runtime that produced it and not of the
    /// content: the same byte-identical 5 782-byte <c>xl/worksheets/sheet1.xml</c> compresses to
    /// 1 004 bytes under net10.0 and 1 003 under net8.0 at
    /// <see cref="CompressionLevel.SmallestSize"/> — measured on this repository, RE-620. Parts
    /// below roughly a kilobyte of compressed output happen to agree, which is why it stayed
    /// invisible until a fixture grew.
    /// </para>
    /// <para>
    /// So an archive from <see cref="Build(IReadOnlyList{ZipEntrySpec})"/> has bytes that are a
    /// function of which target framework the developer happened to regenerate under. That is
    /// fatal for a *committed* fixture twice over: every SHA-256 citing it — a
    /// <c>spec/excel-verdicts.json</c> row, a fixture README, an oracle-probe record — goes stale
    /// on a regeneration that changed nothing (`XLV032`), and a "the committed bytes still match
    /// the generator" assertion in a multi-targeting test project becomes *unsatisfiable* rather
    /// than merely failing, because no one byte sequence answers both runtimes.
    /// </para>
    /// <para>
    /// A stored entry has no compressor in it, so the container is a function of the content
    /// alone. Every committed workbook under <c>spec/</c> is packed this way, and
    /// <c>CommittedWorkbookCompressionTests</c> holds it there — including the two entries that are
    /// deliberately not, which it names.
    /// </para>
    /// </remarks>
    internal static byte[] BuildStored(IReadOnlyList<ZipEntrySpec> entries)
    {
        foreach (ZipEntrySpec entry in entries)
        {
            if (entry.RawPayload is not null)
            {
                throw new ArgumentException(
                    $"Entry '{entry.Name}' carries a RawPayload, which storing would mislabel rather "
                    + "than re-encode. Build it with Build and set Method per entry.",
                    nameof(entries));
            }

            if (entry.ForgedCentralMethod is not null)
            {
                throw new ArgumentException(
                    $"Entry '{entry.Name}' forges a central-directory method, which storing would "
                    + "leave contradicting the local record. Build it with Build and set Method "
                    + "per entry.",
                    nameof(entries));
            }
        }

        return Build([.. entries.Select(static entry => entry with { Method = ZipMethod.Stored })]);
    }

    /// <summary>
    /// Builds an archive whose ZIP64 end-of-central-directory record declares
    /// <paramref name="forgedZip64EntryCount"/> entries, whatever it actually holds. The 32-bit
    /// record is written with the 0xFFFF entry-count placeholder so the reader is forced down the
    /// ZIP64 path and reads the forged count.
    /// </summary>
    /// <param name="forgedZip64EntryCount">The count to declare — may be negative.</param>
    /// <param name="entries">The entries actually written.</param>
    /// <returns>The archive bytes.</returns>
    internal static byte[] BuildWithForgedZip64EntryCount(
        long forgedZip64EntryCount,
        params ZipEntrySpec[] entries) =>
        Build(entries, forgedZip64EntryCount);

    private static byte[] Build(IReadOnlyList<ZipEntrySpec> entries, long? forgedZip64EntryCount)
    {
        var output = new MemoryStream();
        var records =
            new List<(ZipEntrySpec Spec, byte[] RawName, byte[] Payload, uint Crc, long Offset, ushort Flags)>();
        Span<byte> header = stackalloc byte[46];
        Span<byte> trailer = stackalloc byte[16];

        byte[]? summed = null;
        uint checksum = 0;
        foreach (ZipEntrySpec spec in entries)
        {
            byte[] rawName = spec.RawNameBytes ?? Encoding.UTF8.GetBytes(spec.Name);
            byte[] payload = spec.RawPayload
                ?? (spec.Method == ZipMethod.Stored ? spec.Content : Deflate(spec.Content));

            // The total bomb hands over one array of 128 MiB fifteen times.
            if (!ReferenceEquals(spec.Content, summed))
            {
                summed = spec.Content;
                checksum = Crc32(summed);
            }

            uint crc = checksum;

            long offset = output.Position;
            ushort flags = (ushort)(Utf8NameFlag
                | spec.ExtraFlags
                | (spec.UseDataDescriptor ? DataDescriptorFlag : 0));

            // A streaming producer cannot know the CRC or the sizes when it writes the local
            // header, so it writes zeros and repeats the truth in a descriptor after the data.
            bool asserted = !spec.UseDataDescriptor;

            header.Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x0403_4B50);
            BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[6..], flags);
            BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)spec.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(header[10..], DosTimeMidnight);
            BinaryPrimitives.WriteUInt16LittleEndian(header[12..], DosDate1980);
            BinaryPrimitives.WriteUInt32LittleEndian(header[14..], asserted ? spec.ForgedLocalCrc ?? crc : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(
                header[18..],
                asserted ? spec.ForgedLocalCompressedSize ?? (uint)payload.Length : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(
                header[22..],
                asserted ? spec.ForgedLocalUncompressedSize ?? (uint)spec.Content.Length : 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[26..], (ushort)rawName.Length);
            byte[] localExtra = spec.LocalExtra ?? [];
            BinaryPrimitives.WriteUInt16LittleEndian(header[28..], (ushort)localExtra.Length);
            output.Write(header[..30]);
            output.Write(rawName);
            output.Write(localExtra);
            output.Write(payload);

            if (spec.UseDataDescriptor)
            {
                trailer.Clear();
                BinaryPrimitives.WriteUInt32LittleEndian(trailer, DataDescriptorSignature);
                BinaryPrimitives.WriteUInt32LittleEndian(trailer[4..], crc);
                BinaryPrimitives.WriteUInt32LittleEndian(trailer[8..], (uint)payload.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(trailer[12..], (uint)spec.Content.Length);
                output.Write(trailer);
            }

            records.Add((spec, rawName, payload, crc, offset, flags));
        }

        long directoryStart = output.Position;
        foreach ((ZipEntrySpec spec, byte[] rawName, byte[] payload, uint crc, long offset, ushort flags) in records)
        {
            byte[] extra = spec.Zip64OffsetInExtra ? Zip64OffsetExtra(offset)
                : spec.Zip64DiskInExtra is uint disk ? Zip64DiskExtra(disk)
                : [];

            header.Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x0201_4B50);
            BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[6..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[8..], flags);
            BinaryPrimitives.WriteUInt16LittleEndian(header[10..], spec.ForgedCentralMethod ?? (ushort)spec.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(header[12..], DosTimeMidnight);
            BinaryPrimitives.WriteUInt16LittleEndian(header[14..], DosDate1980);
            BinaryPrimitives.WriteUInt32LittleEndian(header[16..], crc);
            BinaryPrimitives.WriteUInt32LittleEndian(header[20..], (uint)payload.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header[24..], (uint)spec.Content.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[28..], (ushort)rawName.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[30..], (ushort)extra.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 0);
            BinaryPrimitives.WriteUInt16LittleEndian(
                header[34..],
                spec.Zip64DiskInExtra is not null ? Zip64DiskPlaceholder : spec.ForgedCentralDiskStart ?? 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[36..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(header[38..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(
                header[42..],
                spec.Zip64OffsetInExtra ? Zip64Placeholder : (uint)offset);
            output.Write(header);
            output.Write(rawName);
            output.Write(extra);
        }

        long directorySize = output.Position - directoryStart;

        if (forgedZip64EntryCount is long forged)
        {
            WriteZip64End(output, forged, directoryStart, directorySize);
        }

        Span<byte> end = header[..22];
        end.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(end, 0x0605_4B50);
        BinaryPrimitives.WriteUInt16LittleEndian(end[4..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end[6..], 0);

        // The 0xFFFF placeholder is what sends the reader to the ZIP64 record written above.
        ushort declared = forgedZip64EntryCount is null ? (ushort)records.Count : ushort.MaxValue;
        BinaryPrimitives.WriteUInt16LittleEndian(end[8..], declared);
        BinaryPrimitives.WriteUInt16LittleEndian(end[10..], declared);
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], (uint)directorySize);
        BinaryPrimitives.WriteUInt32LittleEndian(end[16..], (uint)directoryStart);
        BinaryPrimitives.WriteUInt16LittleEndian(end[20..], 0);
        output.Write(end);

        return output.ToArray();
    }

    // APPNOTE 4.3.14 / 4.3.15: the ZIP64 record, then the locator that points at it, both
    // immediately ahead of the 32-bit end record.
    private static void WriteZip64End(MemoryStream output, long entryCount, long directoryStart, long directorySize)
    {
        long recordOffset = output.Position;

        Span<byte> record = stackalloc byte[56];
        record.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x0606_4B50);
        BinaryPrimitives.WriteInt64LittleEndian(record[4..], 44);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record[14..], 45);
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(record[20..], 0);
        BinaryPrimitives.WriteInt64LittleEndian(record[24..], entryCount);
        BinaryPrimitives.WriteInt64LittleEndian(record[32..], entryCount);
        BinaryPrimitives.WriteInt64LittleEndian(record[40..], directorySize);
        BinaryPrimitives.WriteInt64LittleEndian(record[48..], directoryStart);
        output.Write(record);

        Span<byte> locator = stackalloc byte[20];
        locator.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x0706_4B50);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[4..], 0);
        BinaryPrimitives.WriteInt64LittleEndian(locator[8..], recordOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1);
        output.Write(locator);
    }

    // APPNOTE 4.5.3: only the placeholdered values appear, in the order uncompressed,
    // compressed, offset, disk. Here that is the offset alone.
    private static byte[] Zip64OffsetExtra(long offset)
    {
        byte[] extra = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(extra, Zip64ExtraFieldId);
        BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), 8);
        BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(4), offset);
        return extra;
    }

    // APPNOTE 4.5.3 again: with only the disk number placeholdered, the body is that value
    // alone — and it is 4 bytes wide, not 8 like the three that precede it.
    private static byte[] Zip64DiskExtra(uint disk)
    {
        byte[] extra = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(extra, Zip64ExtraFieldId);
        BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(extra.AsSpan(4), disk);
        return extra;
    }

    private static byte[] Deflate(byte[] content)
    {
        var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(content, 0, content.Length);
        }

        return compressed.ToArray();
    }

    /// <summary>
    /// The ZIP CRC-32 (IEEE 802.3, reflected). <c>System.IO.Hashing</c> would add a package
    /// reference for twenty lines of test-only arithmetic.
    /// </summary>
    /// <param name="data">The bytes to sum.</param>
    /// <returns>Their CRC-32.</returns>
    /// <remarks>
    /// Table-driven rather than per-bit: FS-12's scale fixtures put tens of megabytes through
    /// here, where eight shifts a byte costs seconds. Same polynomial and same reflected
    /// algorithm, so the same values — <c>ZipBuilderTests</c> pins one against the CRC-32 check
    /// value published with the algorithm.
    /// </remarks>
    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFF;
        foreach (byte value in data)
        {
            crc = Crc32Table[(byte)(crc ^ value)] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildCrc32Table()
    {
        uint[] table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            uint entry = index;
            for (int bit = 0; bit < 8; bit++)
            {
                entry = (entry >> 1) ^ (0xEDB8_8320 & (uint)-(int)(entry & 1));
            }

            table[index] = entry;
        }

        return table;
    }
}
