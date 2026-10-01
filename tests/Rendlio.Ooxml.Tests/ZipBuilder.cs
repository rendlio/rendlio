using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Ooxml.Tests;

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
/// <param name="ForgedLocalCrc">A CRC to write into the local header only.</param>
/// <param name="ForgedCentralMethod">A method to write into the central directory only.</param>
/// <param name="RawNameBytes">Name bytes to write instead of encoding <paramref name="Name"/>.</param>
internal sealed record ZipEntrySpec(
    string Name,
    byte[] Content,
    ZipMethod Method = ZipMethod.Deflate,
    ushort ExtraFlags = 0,
    uint? ForgedLocalCompressedSize = null,
    uint? ForgedLocalCrc = null,
    ushort? ForgedCentralMethod = null,
    byte[]? RawNameBytes = null)
{
    internal static ZipEntrySpec Text(string name, string content, ZipMethod method = ZipMethod.Deflate) =>
        new(name, Encoding.UTF8.GetBytes(content), method);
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
    private const ushort DosDate1980 = 0x0021;
    private const ushort DosTimeMidnight = 0x0000;

    internal static byte[] Build(params ZipEntrySpec[] entries) => Build((IReadOnlyList<ZipEntrySpec>)entries);

    internal static byte[] Build(IReadOnlyList<ZipEntrySpec> entries)
    {
        var output = new MemoryStream();
        var records = new List<(ZipEntrySpec Spec, byte[] RawName, byte[] Payload, uint Crc, long Offset)>();
        Span<byte> header = stackalloc byte[46];

        foreach (ZipEntrySpec spec in entries)
        {
            byte[] rawName = spec.RawNameBytes ?? Encoding.UTF8.GetBytes(spec.Name);
            byte[] payload = spec.Method == ZipMethod.Stored ? spec.Content : Deflate(spec.Content);
            uint crc = Crc32(spec.Content);
            long offset = output.Position;

            header.Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x0403_4B50);
            BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)(Utf8NameFlag | spec.ExtraFlags));
            BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)spec.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(header[10..], DosTimeMidnight);
            BinaryPrimitives.WriteUInt16LittleEndian(header[12..], DosDate1980);
            BinaryPrimitives.WriteUInt32LittleEndian(header[14..], spec.ForgedLocalCrc ?? crc);
            BinaryPrimitives.WriteUInt32LittleEndian(
                header[18..],
                spec.ForgedLocalCompressedSize ?? (uint)payload.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header[22..], (uint)spec.Content.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[26..], (ushort)rawName.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[28..], 0);
            output.Write(header[..30]);
            output.Write(rawName);
            output.Write(payload);

            records.Add((spec, rawName, payload, crc, offset));
        }

        long directoryStart = output.Position;
        foreach ((ZipEntrySpec spec, byte[] rawName, byte[] payload, uint crc, long offset) in records)
        {
            header.Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x0201_4B50);
            BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[6..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)(Utf8NameFlag | spec.ExtraFlags));
            BinaryPrimitives.WriteUInt16LittleEndian(header[10..], spec.ForgedCentralMethod ?? (ushort)spec.Method);
            BinaryPrimitives.WriteUInt16LittleEndian(header[12..], DosTimeMidnight);
            BinaryPrimitives.WriteUInt16LittleEndian(header[14..], DosDate1980);
            BinaryPrimitives.WriteUInt32LittleEndian(header[16..], crc);
            BinaryPrimitives.WriteUInt32LittleEndian(header[20..], (uint)payload.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header[24..], (uint)spec.Content.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[28..], (ushort)rawName.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[30..], 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 0);
            BinaryPrimitives.WriteUInt16LittleEndian(header[36..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(header[38..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(header[42..], (uint)offset);
            output.Write(header);
            output.Write(rawName);
        }

        long directorySize = output.Position - directoryStart;

        Span<byte> end = header[..22];
        end.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(end, 0x0605_4B50);
        BinaryPrimitives.WriteUInt16LittleEndian(end[4..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end[6..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end[8..], (ushort)records.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(end[10..], (ushort)records.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], (uint)directorySize);
        BinaryPrimitives.WriteUInt32LittleEndian(end[16..], (uint)directoryStart);
        BinaryPrimitives.WriteUInt16LittleEndian(end[20..], 0);
        output.Write(end);

        return output.ToArray();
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

    // The ZIP CRC-32 (IEEE 802.3, reflected). System.IO.Hashing would add a package reference
    // for fifteen lines of test-only arithmetic.
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ (0xEDB8_8320 & (uint)-(int)(crc & 1));
            }
        }

        return ~crc;
    }
}
