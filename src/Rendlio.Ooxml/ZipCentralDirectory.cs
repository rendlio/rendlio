using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml;

/// <summary>
/// One central-directory record, as stored. Every field is attacker-controlled; nothing here
/// has been trusted yet beyond being structurally readable.
/// </summary>
/// <param name="Index">Position in the central directory, which is also the order parts are listed in.</param>
/// <param name="RawName">The name bytes exactly as stored, before any decoding.</param>
/// <param name="GeneralPurposeFlags">The general-purpose bit flag word.</param>
/// <param name="CompressionMethod">0 (Stored) or 8 (Deflate); anything else is refused.</param>
/// <param name="VersionNeeded">The ZIP version a reader needs. Read only to compare the two headers.</param>
/// <param name="LastModified">MS-DOS time and date as stored. Read only to compare the two headers.</param>
/// <param name="Crc32">The declared CRC-32 of the uncompressed data.</param>
/// <param name="CompressedSize">The declared compressed size, after ZIP64 resolution.</param>
/// <param name="UncompressedSize">The declared uncompressed size, after ZIP64 resolution.</param>
/// <param name="LocalHeaderOffset">Offset of the entry's local header, after ZIP64 resolution.</param>
internal sealed record ZipEntryRecord(
    int Index,
    byte[] RawName,
    ushort GeneralPurposeFlags,
    ushort CompressionMethod,
    ushort VersionNeeded,
    uint LastModified,
    uint Crc32,
    long CompressedSize,
    long UncompressedSize,
    long LocalHeaderOffset)
{
    /// <summary>General-purpose bit 0 — the entry is encrypted.</summary>
    internal bool Encrypted => (GeneralPurposeFlags & 0x0001) != 0;

    /// <summary>General-purpose bit 3 — sizes and CRC follow the data in a descriptor.</summary>
    internal bool HasDataDescriptor => (GeneralPurposeFlags & 0x0008) != 0;

    /// <summary>General-purpose bit 6 — strong encryption.</summary>
    internal bool StronglyEncrypted => (GeneralPurposeFlags & 0x0040) != 0;

    /// <summary>General-purpose bit 13 — the local header's metadata is masked.</summary>
    internal bool MaskedLocalHeader => (GeneralPurposeFlags & 0x2000) != 0;

    /// <summary>General-purpose bit 11 — the name and comment are UTF-8.</summary>
    internal bool Utf8Names => (GeneralPurposeFlags & 0x0800) != 0;
}

/// <summary>
/// The single central-directory-driven walk of FS-12 §3.1. The central directory is read once
/// and every later access is by the offsets it declares — there is no second parser and no
/// local-header scan, so the overlapping-entry and forged-directory tricks of threat T3 either
/// resolve one way or are refused, never both.
/// </summary>
internal static class ZipCentralDirectory
{
    internal const ushort MethodStored = 0;
    internal const ushort MethodDeflate = 8;

    private const uint EndOfCentralDirectorySignature = 0x0605_4B50;
    private const uint Zip64EndOfCentralDirectorySignature = 0x0606_4B50;
    private const uint Zip64LocatorSignature = 0x0706_4B50;
    private const uint CentralFileHeaderSignature = 0x0201_4B50;
    private const uint LocalFileHeaderSignature = 0x0403_4B50;
    private const uint DataDescriptorSignature = 0x0807_4B50;

    private const int EndOfCentralDirectoryLength = 22;
    private const int LocalFileHeaderLength = 30;
    private const int CentralFileHeaderLength = 46;

    /// <summary>The longest data descriptor: signature, CRC and two ZIP64 sizes (APPNOTE 4.3.9).</summary>
    private const int MaxDataDescriptorLength = 24;

    private const ushort Zip64ExtraFieldId = 0x0001;

    /// <summary>General-purpose bits 1 and 2: how hard a compressed part was packed (APPNOTE 4.4.4).</summary>
    private const ushort CompressionLevelFlags = 0x0006;

    /// <summary>General-purpose bit 11: the name and the comment are UTF-8 (APPNOTE 4.4.4).</summary>
    private const ushort Utf8NamesFlag = 0x0800;

    /// <summary>The version a header states when it needs ZIP64 (APPNOTE 4.4.3.2).</summary>
    private const ushort Zip64Version = 45;

    /// <summary>
    /// The extra field Excel keeps room in, so that a part can grow in place: a signature, the size
    /// it began with, and zeros (ECMA-376 Part 2 calls it the growth hint; APPNOTE 4.6.10).
    /// </summary>
    private const ushort PaddingExtraFieldId = 0xA220;
    private const ushort PaddingSignature = 0xA028;

    /// <summary>The largest trailing window an end-of-central-directory record can hide in.</summary>
    private const int MaxEndOfCentralDirectorySearch = EndOfCentralDirectoryLength + ushort.MaxValue;

    /// <summary>
    /// Reads and structurally validates the central directory.
    /// </summary>
    /// <param name="stream">The seekable container.</param>
    /// <param name="limits">The FS-12 §5 registry for this run.</param>
    /// <returns>The records, in central-directory order.</returns>
    /// <exception cref="InvalidContainerException">
    /// The archive is unreadable, multi-disk, encrypted, or uses a compression method other
    /// than Stored/Deflate (W8008, exit 3).
    /// </exception>
    /// <exception cref="ResourceLimitException">The entry count exceeds the cap (W8002, exit 4).</exception>
    internal static List<ZipEntryRecord> Read(Stream stream, ResourceLimits limits)
    {
        (long directoryOffset, long directorySize, long entryCount) = ReadDirectoryLocation(stream);

        // A ZIP64 record's counts are 64-bit reads of attacker bytes, so they can be negative.
        // The cap check below compares against a positive limit and would wave a negative count
        // straight through to the allocation, which throws a framework exception the guarded
        // walk never declares — a fail-open. FS-12 §1.4 requires the opposite, so the sign is
        // rejected before the count is used for anything.
        if (entryCount < 0)
        {
            throw Unsupported("negative entry count");
        }

        if (entryCount > limits.MaxZipEntries)
        {
            throw new ResourceLimitException(LimitKind.ZipEntries, entryCount, limits.MaxZipEntries);
        }

        if (directoryOffset < 0
            || directorySize < 0
            || directoryOffset > stream.Length
            || directorySize > stream.Length - directoryOffset)
        {
            throw Unsupported("central directory outside the file");
        }

        // The directory is buffered in one array, so it has to fit one. Only reachable once an
        // operator raises RENDLIO_MAX_FILE_SIZE past 2 GB; refusing it is honest, where the
        // `checked` cast it replaces would have escaped as an OverflowException.
        if (directorySize > int.MaxValue)
        {
            throw Unsupported("central directory larger than 2 GB");
        }

        byte[] directory = ReadExactly(stream, directoryOffset, (int)directorySize);
        var entries = new List<ZipEntryRecord>(checked((int)entryCount));
        int cursor = 0;

        for (int index = 0; index < entryCount; index++)
        {
            entries.Add(ReadEntry(directory, ref cursor, index));
        }

        return entries;
    }

    /// <summary>
    /// FS-12 §3.1 step 6: the local header must say the same thing the central directory does.
    /// </summary>
    /// <param name="stream">The seekable container.</param>
    /// <param name="entry">The central-directory record.</param>
    /// <param name="name">The validated part name, for the warning message.</param>
    /// <returns>
    /// The absolute offset of the entry's compressed data, and whether the fields that decide
    /// nothing are sound as well: the time stamp and the data descriptor repeat the central record, the
    /// version is explained, and the padding is empty. Anything else is damage to name (W8015) and no
    /// reason to refuse, because the data is found and checked without them.
    /// </returns>
    /// <exception cref="InvalidContainerException">The headers disagree (W8007, exit 3).</exception>
    internal static (long DataOffset, bool RecordSound) VerifyLocalHeaderAndFindData(
        Stream stream,
        ZipEntryRecord entry,
        string name)
    {
        if (entry.LocalHeaderOffset < 0 || entry.LocalHeaderOffset > stream.Length - LocalFileHeaderLength)
        {
            throw Mismatch(name);
        }

        byte[] header = ReadExactly(stream, entry.LocalHeaderOffset, LocalFileHeaderLength);
        if (ReadUInt32(header, 0) != LocalFileHeaderSignature
            || !FlagsAgree(ReadUInt16(header, 6), entry)
            || ReadUInt16(header, 8) != entry.CompressionMethod)
        {
            throw Mismatch(name);
        }

        int nameLength = ReadUInt16(header, 26);
        int extraLength = ReadUInt16(header, 28);
        if (nameLength != entry.RawName.Length)
        {
            throw Mismatch(name);
        }

        long dataOffset = entry.LocalHeaderOffset + LocalFileHeaderLength + nameLength + extraLength;
        if (dataOffset > stream.Length || entry.CompressedSize > stream.Length - dataOffset)
        {
            throw Mismatch(name);
        }

        byte[] localName = ReadExactly(stream, entry.LocalHeaderOffset + LocalFileHeaderLength, nameLength);
        if (!localName.AsSpan().SequenceEqual(entry.RawName))
        {
            throw Mismatch(name);
        }

        ushort localVersion = ReadUInt16(header, 4);
        bool recordSound = ReadUInt32(header, 10) == entry.LastModified
            && PaddingIsEmpty(ReadExactly(stream, dataOffset - extraLength, extraLength));

        // APPNOTE 4.3.9/4.4.4: with the data-descriptor bit set the true CRC and sizes stand behind the
        // data. A streaming producer writes zeros here; EPPlus 4 writes the true values as well, and
        // other packers the uncompressed size alone. A field that says nothing and one that says what
        // the directory says both hide nothing, so each may do either; Excel holds them to the same.
        // The ZIP64 placeholder is neither, and Excel refuses it here too.
        if (entry.HasDataDescriptor)
        {
            if (!IsSilentOrTrue(ReadUInt32(header, 14), entry.Crc32)
                || !IsSilentOrTrue(ReadUInt32(header, 18), entry.CompressedSize)
                || !IsSilentOrTrue(ReadUInt32(header, 22), entry.UncompressedSize))
            {
                throw Mismatch(name);
            }

            int sizeBytes = DataDescriptorSizeBytes(stream, entry, dataOffset + entry.CompressedSize);
            return (dataOffset, recordSound
                && sizeBytes != 0
                && VersionIsExplained(localVersion, entry, localUsesZip64: sizeBytes == sizeof(long)));
        }

        uint localCompressed = ReadUInt32(header, 18);
        uint localUncompressed = ReadUInt32(header, 22);
        bool localUsesZip64 = localCompressed == uint.MaxValue || localUncompressed == uint.MaxValue;
        if (ReadUInt32(header, 14) != entry.Crc32)
        {
            throw Mismatch(name);
        }

        // A ZIP64 local header stores 0xFFFFFFFF placeholders and the true sizes in its own
        // extra field; the sizes are then compared from there.
        if (localUsesZip64)
        {
            byte[] extra = ReadExactly(stream, entry.LocalHeaderOffset + LocalFileHeaderLength + nameLength, extraLength);

            // APPNOTE 4.5.3: a *local* header's ZIP64 extra field MUST carry both sizes, even
            // when only one slot held the placeholder — unlike the central record above, where
            // presence tracks the placeholders. So both are always requested here.
            (long? zip64Uncompressed, long? zip64Compressed, _) = ReadZip64Extra(
                extra,
                wantUncompressed: true,
                wantCompressed: true,
                wantOffset: false);
            long resolvedCompressed = localCompressed == uint.MaxValue ? zip64Compressed ?? -1 : localCompressed;
            long resolvedUncompressed = localUncompressed == uint.MaxValue ? zip64Uncompressed ?? -1 : localUncompressed;
            if (resolvedCompressed != entry.CompressedSize || resolvedUncompressed != entry.UncompressedSize)
            {
                throw Mismatch(name);
            }
        }
        else if (localCompressed != entry.CompressedSize || localUncompressed != entry.UncompressedSize)
        {
            throw Mismatch(name);
        }

        return (dataOffset, recordSound && VersionIsExplained(localVersion, entry, localUsesZip64));
    }

    /// <summary>
    /// Whether the two headers' general-purpose bits say the same about how the entry is read. Three
    /// bits say nothing about that and may differ: 1 and 2 tell how hard the data was packed, and 11
    /// changes nothing in a name of ASCII characters. Excel opens a workbook whose headers differ so.
    /// </summary>
    private static bool FlagsAgree(ushort local, ZipEntryRecord entry)
    {
        int silent = CompressionLevelFlags;
        if (Ascii.IsValid(entry.RawName))
        {
            silent |= Utf8NamesFlag;
        }

        return ((local ^ entry.GeneralPurposeFlags) & ~silent) == 0;
    }

    /// <summary>
    /// Whether a field that a data descriptor repeats is left at zero in the local header, or states
    /// what the central directory records.
    /// </summary>
    private static bool IsSilentOrTrue(uint stated, long recorded) => stated == 0 || stated == recorded;

    /// <summary>
    /// Whether the local header states a version the file accounts for: the directory's, or ZIP64's
    /// where the local header itself uses ZIP64. Each header states what it needs itself (APPNOTE
    /// 4.4.3.2), and a producer that does not know the sizes when it begins writes ZIP64 there and
    /// finds in the directory that it needs none.
    /// </summary>
    private static bool VersionIsExplained(ushort localVersion, ZipEntryRecord entry, bool localUsesZip64) =>
        localVersion == entry.VersionNeeded || (localUsesZip64 && localVersion == Zip64Version);

    /// <summary>
    /// How many bytes each size of the data descriptor takes, or 0 when the descriptor does not repeat
    /// the central record. APPNOTE 4.3.9 leaves its signature optional and its two sizes 4 or, with
    /// ZIP64, 8 bytes long, so all four spellings are read.
    /// </summary>
    private static int DataDescriptorSizeBytes(Stream stream, ZipEntryRecord entry, long offset)
    {
        byte[] descriptor = ReadExactly(
            stream,
            offset,
            (int)Math.Min(MaxDataDescriptorLength, stream.Length - offset));

        int unsigned = SizeBytes(descriptor);
        return unsigned == 0
            && descriptor.Length > 4
            && ReadUInt32(descriptor, 0) == DataDescriptorSignature
                ? SizeBytes(descriptor.AsSpan(4))
                : unsigned;

        // The long spelling first: the short one also fits the long one of an empty part, whose
        // uncompressed size is zero like the upper half of its compressed size.
        int SizeBytes(ReadOnlySpan<byte> fields)
        {
            if (fields.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(fields) != entry.Crc32)
            {
                return 0;
            }

            if (fields.Length >= 20
                && BinaryPrimitives.ReadInt64LittleEndian(fields[4..]) == entry.CompressedSize
                && BinaryPrimitives.ReadInt64LittleEndian(fields[12..]) == entry.UncompressedSize)
            {
                return sizeof(long);
            }

            return BinaryPrimitives.ReadUInt32LittleEndian(fields[4..]) == entry.CompressedSize
                && BinaryPrimitives.ReadUInt32LittleEndian(fields[8..]) == entry.UncompressedSize
                    ? sizeof(uint)
                    : 0;
        }
    }

    /// <summary>
    /// Whether a local header's padding holds what the format says it does, which is nothing. Every
    /// other extra field is stepped over: what stands in one is its producer's own business.
    /// </summary>
    private static bool PaddingIsEmpty(ReadOnlySpan<byte> extra)
    {
        while (extra.Length >= 4)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
            extra = extra[4..];
            if (id == PaddingExtraFieldId
                && (size < 4
                    || size > extra.Length
                    || BinaryPrimitives.ReadUInt16LittleEndian(extra) != PaddingSignature
                    || extra[4..size].ContainsAnyExcept((byte)0)))
            {
                return false;
            }

            extra = extra[Math.Min(size, extra.Length)..];
        }

        return true;
    }

    private static (long Offset, long Size, long Count) ReadDirectoryLocation(Stream stream)
    {
        int windowLength = (int)Math.Min(stream.Length, MaxEndOfCentralDirectorySearch);
        if (windowLength < EndOfCentralDirectoryLength)
        {
            throw Unsupported("no end-of-central-directory record");
        }

        long windowStart = stream.Length - windowLength;
        byte[] window = ReadExactly(stream, windowStart, windowLength);

        int found = -1;
        for (int index = windowLength - EndOfCentralDirectoryLength; index >= 0; index--)
        {
            if (ReadUInt32(window, index) == EndOfCentralDirectorySignature)
            {
                found = index;
                break;
            }
        }

        if (found < 0)
        {
            throw Unsupported("no end-of-central-directory record");
        }

        ushort disk = ReadUInt16(window, found + 4);
        ushort directoryDisk = ReadUInt16(window, found + 6);
        ushort entriesOnDisk = ReadUInt16(window, found + 8);
        ushort totalEntries = ReadUInt16(window, found + 10);
        uint directorySize = ReadUInt32(window, found + 12);
        uint directoryOffset = ReadUInt32(window, found + 16);

        if (disk != 0 || directoryDisk != 0 || entriesOnDisk != totalEntries)
        {
            throw Unsupported("multi-disk archive");
        }

        bool needsZip64 = totalEntries == ushort.MaxValue
            || directorySize == uint.MaxValue
            || directoryOffset == uint.MaxValue;

        return needsZip64
            ? ReadZip64DirectoryLocation(stream, window, windowStart, found)
            : (directoryOffset, directorySize, totalEntries);
    }

    private static (long Offset, long Size, long Count) ReadZip64DirectoryLocation(
        Stream stream,
        byte[] window,
        long windowStart,
        int endOfCentralDirectory)
    {
        const int locatorLength = 20;
        int locator = endOfCentralDirectory - locatorLength;
        if (locator < 0 || ReadUInt32(window, locator) != Zip64LocatorSignature)
        {
            throw Unsupported("ZIP64 locator missing");
        }

        if (ReadUInt32(window, locator + 4) != 0 || ReadUInt32(window, locator + 16) != 1)
        {
            throw Unsupported("multi-disk archive");
        }

        long recordOffset = ReadInt64(window, locator + 8);
        _ = windowStart;
        if (recordOffset < 0 || recordOffset > stream.Length - 56)
        {
            throw Unsupported("ZIP64 end-of-central-directory record outside the file");
        }

        byte[] record = ReadExactly(stream, recordOffset, 56);
        if (ReadUInt32(record, 0) != Zip64EndOfCentralDirectorySignature)
        {
            throw Unsupported("ZIP64 end-of-central-directory record missing");
        }

        if (ReadUInt32(record, 16) != 0 || ReadUInt32(record, 20) != 0)
        {
            throw Unsupported("multi-disk archive");
        }

        long entriesOnDisk = ReadInt64(record, 24);
        long totalEntries = ReadInt64(record, 32);
        if (entriesOnDisk != totalEntries)
        {
            throw Unsupported("multi-disk archive");
        }

        return (ReadInt64(record, 48), ReadInt64(record, 40), totalEntries);
    }

    private static ZipEntryRecord ReadEntry(byte[] directory, ref int cursor, int index)
    {
        if (cursor > directory.Length - CentralFileHeaderLength
            || ReadUInt32(directory, cursor) != CentralFileHeaderSignature)
        {
            throw Unsupported("truncated central directory");
        }

        ushort versionNeeded = ReadUInt16(directory, cursor + 6);
        ushort flags = ReadUInt16(directory, cursor + 8);
        ushort method = ReadUInt16(directory, cursor + 10);
        uint lastModified = ReadUInt32(directory, cursor + 12);
        uint crc = ReadUInt32(directory, cursor + 16);
        uint compressed = ReadUInt32(directory, cursor + 20);
        uint uncompressed = ReadUInt32(directory, cursor + 24);
        int nameLength = ReadUInt16(directory, cursor + 28);
        int extraLength = ReadUInt16(directory, cursor + 30);
        int commentLength = ReadUInt16(directory, cursor + 32);
        ushort startDisk = ReadUInt16(directory, cursor + 34);
        uint localOffset = ReadUInt32(directory, cursor + 42);

        int total = CentralFileHeaderLength + nameLength + extraLength + commentLength;
        if (total > directory.Length - cursor)
        {
            throw Unsupported("truncated central directory");
        }

        byte[] rawName = directory.AsSpan(cursor + CentralFileHeaderLength, nameLength).ToArray();
        ReadOnlySpan<byte> extra = directory.AsSpan(cursor + CentralFileHeaderLength + nameLength, extraLength);
        cursor += total;

        // FS-12 §3.1 step 3: multi-disk archives are refused, and that is decided on the field
        // as stored, before any ZIP64 resolution. A single-volume archive's disk-start is 0, so
        // APPNOTE 4.5.3's 0xFFFF placeholder — "the real disk number is in the extra field" —
        // can only appear on an archive of at least 65,536 volumes: the placeholder is itself
        // sufficient grounds, and 0xFFFF is caught by this comparison without a special case.
        // Reading the extra field's 4-byte disk slot would only add an attacker-controlled path
        // to a conclusion already reached, and rewriting the placeholder to 0 first — which is
        // what this used to do — made the refusal unreachable on exactly the ZIP64 form.
        if (startDisk != 0)
        {
            throw Unsupported("multi-disk archive");
        }

        // The ZIP64 extra field supplies whichever of the three remaining values the 32-bit
        // slots could not hold; the placeholders are read in APPNOTE 4.5.3's fixed order.
        long resolvedUncompressed = uncompressed;
        long resolvedCompressed = compressed;
        long resolvedOffset = localOffset;
        if (uncompressed == uint.MaxValue || compressed == uint.MaxValue || localOffset == uint.MaxValue)
        {
            (long? zip64Uncompressed, long? zip64Compressed, long? zip64Offset) = ReadZip64Extra(
                extra,
                wantUncompressed: uncompressed == uint.MaxValue,
                wantCompressed: compressed == uint.MaxValue,
                wantOffset: localOffset == uint.MaxValue);
            resolvedUncompressed = uncompressed == uint.MaxValue
                ? zip64Uncompressed ?? throw Unsupported("ZIP64 extra field missing a size")
                : uncompressed;
            resolvedCompressed = compressed == uint.MaxValue
                ? zip64Compressed ?? throw Unsupported("ZIP64 extra field missing a size")
                : compressed;
            resolvedOffset = localOffset == uint.MaxValue
                ? zip64Offset ?? throw Unsupported("ZIP64 extra field missing an offset")
                : localOffset;
        }

        var entry = new ZipEntryRecord(
            index,
            rawName,
            flags,
            method,
            versionNeeded,
            lastModified,
            crc,
            resolvedCompressed,
            resolvedUncompressed,
            resolvedOffset);

        if (entry.Encrypted || entry.StronglyEncrypted || entry.MaskedLocalHeader)
        {
            throw Unsupported("encrypted entry");
        }

        if (method is not (MethodStored or MethodDeflate))
        {
            throw Unsupported(string.Create(
                CultureInfo.InvariantCulture,
                $"compression method {method}"));
        }

        if (method == MethodStored && resolvedCompressed != resolvedUncompressed)
        {
            throw Unsupported("stored entry with mismatched sizes");
        }

        if (resolvedCompressed < 0 || resolvedUncompressed < 0)
        {
            throw Unsupported("negative entry size");
        }

        return entry;
    }

    // APPNOTE 4.5.3: the ZIP64 extra field holds only those values whose 32-bit slot held the
    // 0xFFFFFFFF placeholder, in the fixed order uncompressed, compressed, offset, disk. Which
    // ones are present is therefore a property of the *record*, not of the extra field, so the
    // caller names the slots it is filling and the body is consumed in that order. Reading the
    // body positionally instead would mis-assign every archive that placeholders only some of
    // them — an offset-only record (what a producer writes past 4 GB) would be read as a size.
    private static (long? Uncompressed, long? Compressed, long? Offset) ReadZip64Extra(
        ReadOnlySpan<byte> extra,
        bool wantUncompressed,
        bool wantCompressed,
        bool wantOffset)
    {
        int cursor = 0;
        while (cursor + 4 <= extra.Length)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(extra[cursor..]);
            ushort size = BinaryPrimitives.ReadUInt16LittleEndian(extra[(cursor + 2)..]);
            cursor += 4;
            if (size > extra.Length - cursor)
            {
                break;
            }

            if (id != Zip64ExtraFieldId)
            {
                cursor += size;
                continue;
            }

            ReadOnlySpan<byte> body = extra.Slice(cursor, size);
            int at = 0;
            long? uncompressed = Next(body, ref at, wantUncompressed);
            long? compressed = Next(body, ref at, wantCompressed);
            long? offset = Next(body, ref at, wantOffset);
            return (uncompressed, compressed, offset);
        }

        return (null, null, null);

        // Null when the field is shorter than the record claimed it would be; the caller turns
        // that into the "ZIP64 extra field missing a …" refusal rather than reading past it.
        static long? Next(ReadOnlySpan<byte> body, ref int at, bool wanted)
        {
            if (!wanted || body.Length - at < 8)
            {
                return null;
            }

            long value = BinaryPrimitives.ReadInt64LittleEndian(body[at..]);
            at += 8;
            return value;
        }
    }

    private static byte[] ReadExactly(Stream stream, long offset, int length)
    {
        if (offset < 0 || length < 0 || offset > stream.Length - length)
        {
            throw Unsupported("truncated archive");
        }

        byte[] buffer = new byte[length];
        stream.Position = offset;
        stream.ReadExactly(buffer, 0, length);
        return buffer;
    }

    private static ushort ReadUInt16(byte[] buffer, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(offset));

    private static uint ReadUInt32(byte[] buffer, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset));

    private static long ReadInt64(byte[] buffer, int offset) =>
        BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset));

    private static InvalidContainerException Unsupported(string feature) =>
        InvalidContainerException.Security(SecurityWarnings.UnsupportedZipFeature, feature);

    private static InvalidContainerException Mismatch(string name) =>
        InvalidContainerException.Security(SecurityWarnings.LocalHeaderMismatch, name);
}
