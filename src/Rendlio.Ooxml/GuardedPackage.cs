using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>One validated OPC part. Its bytes are read on demand, never up front.</summary>
/// <param name="Name">The validated part name (FS-12 §3.2).</param>
/// <param name="CompressedSize">Compressed bytes the central directory declares.</param>
/// <param name="UncompressedSize">Uncompressed bytes the central directory declares.</param>
public sealed record OpcPart(string Name, long CompressedSize, long UncompressedSize);

/// <summary>
/// The guarded ZIP/OPC container walk of FS-12 §3. Opening one of these performs steps 1–4
/// (size, magic, single central-directory read, entry-count cap, part-name validation,
/// duplicate detection); <see cref="OpenPart(OpcPart, ReportBuilder)"/> performs steps 5–6
/// (local-header cross-check and streaming decompression under the per-entry, total and ratio
/// counters) and step 8, which holds the part against its checksum;
/// <see cref="CheckUnreadParts"/> does step 8 for the parts nobody opened.
/// </summary>
/// <remarks>
/// <para>Parts are decompressed to memory only. Nothing in this type writes to the file
/// system, so there is no path by which a hostile part name can place bytes anywhere
/// (FS-12 §3.7, threat T1).</para>
/// <para>Nested archives are never opened: this type is constructed over the input stream and
/// never over a part's content (FS-01 §1.2 item 3).</para>
/// </remarks>
public sealed class GuardedPackage : IDisposable
{
    private const int CopyBufferBytes = 81_920;

    private readonly Stream _stream;
    private readonly bool _ownsStream;
    private readonly ResourceGovernor _governor;
    private readonly Dictionary<string, PartEntry> _byName;
    private readonly List<OpcPart> _parts;

    private long _totalUncompressed;
    private bool _disposed;

    private GuardedPackage(
        Stream stream,
        bool ownsStream,
        ResourceGovernor governor,
        Dictionary<string, PartEntry> byName,
        List<OpcPart> parts)
    {
        _stream = stream;
        _ownsStream = ownsStream;
        _governor = governor;
        _byName = byName;
        _parts = parts;
    }

    /// <summary>What holding a part against the file's own records of it found (FS-12 §3.1 step 8).</summary>
    private enum PartCondition
    {
        /// <summary>The content matches its checksum, and so does everything else the file says about it.</summary>
        Sound,

        /// <summary>The content matches its checksum; a field that decides nothing is not what it should be.</summary>
        RecordDamaged,

        /// <summary>The content has the stated length and does not match its checksum.</summary>
        ContentDiffers,

        /// <summary>The content is not where the file says, or does not decompress to the stated length.</summary>
        Unreadable,
    }

    /// <summary>A validated part paired with the central-directory record it came from.</summary>
    private sealed class PartEntry(ZipEntryRecord entry, OpcPart part)
    {
        internal ZipEntryRecord Entry { get; } = entry;

        internal OpcPart Part { get; } = part;

        /// <summary>What the checks found, or <see langword="null"/> while nobody has read the part.</summary>
        internal PartCondition? Condition { get; set; }

        /// <summary>Whether the report has the condition already: a part may be opened twice.</summary>
        internal bool Reported { get; set; }
    }

    /// <summary>The validated parts, in central-directory order.</summary>
    public IReadOnlyList<OpcPart> Parts => _parts;

    /// <summary>Uncompressed bytes this package has produced so far, across all parts.</summary>
    public long TotalUncompressedBytes => _totalUncompressed;

    /// <summary>
    /// Opens a workbook file and walks its container under the governor's limits.
    /// </summary>
    /// <param name="path">Path to the <c>.xlsx</c>/<c>.xlsm</c> file.</param>
    /// <param name="governor">The run's governor, carrying the FS-12 §5 registry.</param>
    /// <returns>The opened package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="governor"/> is null.</exception>
    /// <exception cref="ResourceLimitException">A quantitative limit was breached (exit 4).</exception>
    /// <exception cref="InvalidContainerException">The container is not a workbook, or is structurally hostile (exit 3).</exception>
    public static GuardedPackage Open(string path, ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(governor);

        // §3.1 step 1: the size check happens before the file is opened for reading, so a
        // 40 GB input costs one stat call rather than a walk.
        long length = new FileInfo(path).Length;
        if (length > governor.Limits.MaxFileSizeBytes)
        {
            throw new ResourceLimitException(LimitKind.FileSize, length, governor.Limits.MaxFileSizeBytes);
        }

        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return Open(stream, governor, ownsStream: true);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Walks an already-open container. The stream must be seekable: every access goes through
    /// central-directory offsets (FS-12 §3.1 step 6), which a forward-only stream cannot serve.
    /// </summary>
    /// <param name="stream">The container. The caller keeps ownership.</param>
    /// <param name="governor">The run's governor, carrying the FS-12 §5 registry.</param>
    /// <returns>The opened package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="governor"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot seek.</exception>
    /// <exception cref="ResourceLimitException">A quantitative limit was breached (exit 4).</exception>
    /// <exception cref="InvalidContainerException">The container is not a workbook, or is structurally hostile (exit 3).</exception>
    public static GuardedPackage Open(Stream stream, ResourceGovernor governor) =>
        Open(stream, governor, ownsStream: false);

    /// <summary>Finds a part by OPC name equivalence (ASCII case-insensitive).</summary>
    /// <param name="name">The part name.</param>
    /// <param name="part">The part, when found.</param>
    /// <returns>Whether the package holds it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetPart(string name, [NotNullWhen(true)] out OpcPart? part)
    {
        ArgumentNullException.ThrowIfNull(name);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_byName.TryGetValue(name, out PartEntry? found))
        {
            part = found.Part;
            return true;
        }

        part = null;
        return false;
    }

    /// <summary>
    /// Decompresses a part into memory under the FS-12 §3.1 step 5 counters, cross-checking its
    /// local header (step 6) first.
    /// </summary>
    /// <param name="part">A part from <see cref="Parts"/>.</param>
    /// <returns>A rewound, seekable stream over the part's bytes. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="part"/> does not belong to this package.</exception>
    /// <exception cref="ResourceLimitException">The entry, total, or ratio cap was breached (exit 4).</exception>
    /// <exception cref="InvalidContainerException">
    /// The local header contradicts the central directory, or the entry's data does not decode
    /// (exit 3). These are the only two ways this method fails: a hostile entry never leaves the
    /// walk as a framework exception type (FS-12 §1.4).
    /// </exception>
    /// <remarks>
    /// For a caller that has no report. Content that does not match its checksum is handed over
    /// without a word here, so a conversion takes the other overload.
    /// </remarks>
    public MemoryStream OpenPart(OpcPart part) => Open(part).Content;

    /// <summary>
    /// The same read for a conversion: a part whose content does not match its checksum is named in
    /// the report (W8015) and handed over like any other. It is never refused, because the workbook
    /// may still print as its author saw it (FS-12 §3.1 step 8).
    /// </summary>
    /// <param name="part">A part from <see cref="Parts"/>.</param>
    /// <param name="report">The run accumulator. A part is named once, however often it is opened.</param>
    /// <returns>A rewound, seekable stream over the part's bytes. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> or <paramref name="report"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="part"/> does not belong to this package.</exception>
    /// <exception cref="ResourceLimitException">The entry, total, or ratio cap was breached (exit 4).</exception>
    /// <exception cref="InvalidContainerException">See <see cref="OpenPart(OpcPart)"/>.</exception>
    public MemoryStream OpenPart(OpcPart part, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        (MemoryStream content, PartEntry found) = Open(part);
        ReportCondition(report, found, printed: true);
        return content;
    }

    /// <summary>
    /// Holds every part nobody has opened against the file's own records of it, so that a damaged
    /// file is called damaged wherever the damage is (FS-12 §3.1 step 8). Called once, when a
    /// conversion has read everything it prints from.
    /// </summary>
    /// <param name="report">The run accumulator: W8015 for each damaged part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <exception cref="ResourceLimitException">The deadline or the memory cap was reached (exit 4).</exception>
    /// <remarks>
    /// Nothing is printed from these parts, so nothing about them ends a run: their bytes go through
    /// the checksum and nowhere else, are never kept and are not charged to the step 5 counters.
    /// <see cref="ResourceLimits.MaxUncompressedTotal"/> over their stated sizes bounds the work, and
    /// W8016 counts the parts beyond it.
    /// </remarks>
    public void CheckUnreadParts(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        ObjectDisposedException.ThrowIf(_disposed, this);

        long remaining = _governor.Limits.MaxUncompressedTotal;
        int leftOut = 0;
        foreach (OpcPart part in _parts)
        {
            PartEntry found = _byName[part.Name];
            bool read = found.Condition is not null;
            if (!read)
            {
                found.Condition = Examine(found.Entry, part.Name, ref remaining);
                if (found.Condition is null)
                {
                    leftOut++;
                    continue;
                }
            }

            ReportCondition(report, found, printed: read);
        }

        if (leftOut > 0)
        {
            report.Warn(
                SecurityWarnings.PartsNotChecked,
                WarningSeverity.Warn,
                [leftOut, _governor.Limits.MaxUncompressedTotal]);
        }
    }

    /// <summary>Closes the container if this package opened it.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsStream)
        {
            _stream.Dispose();
        }
    }

    private static GuardedPackage Open(Stream stream, ResourceGovernor governor, bool ownsStream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(governor);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("The container stream must be seekable.", nameof(stream));
        }

        governor.Checkpoint(PipelineStage.Parse);

        if (stream.Length > governor.Limits.MaxFileSizeBytes)
        {
            throw new ResourceLimitException(LimitKind.FileSize, stream.Length, governor.Limits.MaxFileSizeBytes);
        }

        // §3.1 step 2. File identity is FS-01 §1.1's rule and its codes, and it runs before a
        // single ZIP structure is read.
        FileSniffer.RequireZipContainer(stream);

        List<ZipEntryRecord> entries = ZipCentralDirectory.Read(stream, governor.Limits);
        var byName = new Dictionary<string, PartEntry>(entries.Count, OpcPartName.Comparer);
        var parts = new List<OpcPart>(entries.Count);

        foreach (ZipEntryRecord entry in entries)
        {
            // §3.1 step 4. A ZIP directory entry is a marker, not an OPC part: it is empty and
            // its name ends in '/'. FS-12 §3.2 rule 2 spells its empty-segment clause "(//)",
            // so a trailing slash is not what that rule is aimed at — these are dropped before
            // validation rather than refused as hostile.
            if (IsDirectoryEntry(entry))
            {
                continue;
            }

            PartNameRejection rejection = OpcPartName.Validate(entry.RawName, entry.Utf8Names, out string name);
            if (rejection != PartNameRejection.None)
            {
                throw InvalidContainerException.Security(SecurityWarnings.InvalidPartName, DescribeName(entry.RawName));
            }

            var part = new OpcPart(name, entry.CompressedSize, entry.UncompressedSize);
            if (!byName.TryAdd(name, new PartEntry(entry, part)))
            {
                throw InvalidContainerException.Security(SecurityWarnings.DuplicatePartName, name);
            }

            parts.Add(part);
        }

        return new GuardedPackage(stream, ownsStream, governor, byName, parts);
    }

    private static bool IsDirectoryEntry(ZipEntryRecord entry) =>
        entry.UncompressedSize == 0 && entry.RawName.Length > 0 && entry.RawName[^1] == (byte)'/';

    // The raw bytes of a rejected name are by definition not trustworthy text, so the message
    // shows a printable-ASCII rendering rather than pushing attacker bytes into a log line.
    private static string DescribeName(ReadOnlySpan<byte> rawName)
    {
        int length = Math.Min(rawName.Length, OpcPartName.MaxLength);
        return string.Create(length, rawName.ToArray(), static (span, bytes) =>
        {
            for (int index = 0; index < span.Length; index++)
            {
                byte value = bytes[index];
                span[index] = value is >= 0x20 and < 0x7F ? (char)value : '?';
            }
        });
    }

    private (MemoryStream Content, PartEntry Found) Open(OpcPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_byName.TryGetValue(part.Name, out PartEntry? found) || !ReferenceEquals(found.Part, part))
        {
            throw new ArgumentException($"Part '{part.Name}' does not belong to this package.", nameof(part));
        }

        _governor.Checkpoint(PipelineStage.Parse);
        (long dataOffset, bool recordSound) =
            ZipCentralDirectory.VerifyLocalHeaderAndFindData(_stream, found.Entry, part.Name);
        MemoryStream content = Inflate(found.Entry, part.Name, dataOffset, out uint crc);
        found.Condition = Judge(found.Entry, crc, recordSound);
        return (content, found);
    }

    private static PartCondition Judge(ZipEntryRecord entry, uint crc, bool recordSound)
    {
        if (crc != entry.Crc32)
        {
            return PartCondition.ContentDiffers;
        }

        return recordSound ? PartCondition.Sound : PartCondition.RecordDamaged;
    }

    /// <summary>Reads an unprinted part for its checksum alone. Damage is an answer here, never a refusal.</summary>
    /// <param name="entry">The part's central-directory record.</param>
    /// <param name="name">The part's name.</param>
    /// <param name="remaining">How many more bytes this pass may decompress.</param>
    /// <returns>What was found, or <see langword="null"/> when the part is larger than that.</returns>
    private PartCondition? Examine(ZipEntryRecord entry, string name, ref long remaining)
    {
        try
        {
            (long dataOffset, bool recordSound) =
                ZipCentralDirectory.VerifyLocalHeaderAndFindData(_stream, entry, name);

            // The headers come first: a damaged size is most often an enormous one, and a part that
            // states two sizes is damaged and not large.
            if (entry.UncompressedSize > remaining)
            {
                return recordSound ? null : PartCondition.Unreadable;
            }

            remaining -= entry.UncompressedSize;
            using var window = new SubStream(_stream, dataOffset, entry.CompressedSize);
            using Stream source = Decompress(entry, window);

            byte[] buffer = new byte[CopyBufferBytes];
            uint crc = 0;
            long bytesOut = 0;
            int read;

            // An entry that states little and produces much is dropped at its stated size, which is
            // what lets the caller bound this pass by the stated sizes.
            while (bytesOut <= entry.UncompressedSize && (read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                bytesOut += read;
                crc = Crc32.Append(crc, buffer.AsSpan(0, read));
                _governor.Checkpoint(PipelineStage.Parse);
            }

            return bytesOut == entry.UncompressedSize
                ? Judge(entry, crc, recordSound)
                : PartCondition.Unreadable;
        }
        catch (Exception fault) when (fault is InvalidContainerException or InvalidDataException)
        {
            return PartCondition.Unreadable;
        }
    }

    private static void ReportCondition(ReportBuilder report, PartEntry found, bool printed)
    {
        if (found.Reported)
        {
            return;
        }

        found.Reported = true;
        string? detail = (found.Condition, printed) switch
        {
            (PartCondition.ContentDiffers, true) => SecurityWarnings.PrintedContentDiffersDetail,
            (PartCondition.ContentDiffers, false) => SecurityWarnings.UnprintedContentDiffersDetail,
            (PartCondition.Unreadable, _) => SecurityWarnings.UnprintedUnreadableDetail,
            (PartCondition.RecordDamaged, _) => SecurityWarnings.RecordDamagedDetail,
            _ => null,
        };

        if (detail is not null)
        {
            report.Warn(
                SecurityWarnings.DamagedPart,
                WarningSeverity.Warn,
                [found.Part.Name, detail],
                ReportLocation.ForObject(null, found.Part.Name));
        }
    }

    private static Stream Decompress(ZipEntryRecord entry, SubStream window) =>
        entry.CompressionMethod == ZipCentralDirectory.MethodStored
            ? window
            : new DeflateStream(window, CompressionMode.Decompress, leaveOpen: true);

    private MemoryStream Inflate(ZipEntryRecord entry, string name, long dataOffset, out uint crc)
    {
        crc = 0;
        ResourceLimits limits = _governor.Limits;

        // §3.1 step 5 declares the caps against the produced bytes, so the declared sizes are
        // checked first only to avoid allocating a buffer the caps already forbid; the live
        // counters below are what actually enforce them.
        if (entry.UncompressedSize > limits.MaxEntryUncompressed)
        {
            throw new ResourceLimitException(
                LimitKind.EntryUncompressed, name, limits.MaxEntryUncompressed);
        }

        var output = new MemoryStream(
            entry.UncompressedSize is > 0 and <= 1024 * 1024 ? (int)entry.UncompressedSize : 0);
        try
        {
            _stream.Position = dataOffset;
            using var window = new SubStream(_stream, dataOffset, entry.CompressedSize);
            using Stream source = Decompress(entry, window);

            byte[] buffer = new byte[CopyBufferBytes];
            long bytesOut = 0;
            while (true)
            {
                int read = source.Read(buffer, 0, buffer.Length);
                if (read == 0)
                {
                    break;
                }

                bytesOut += read;
                _totalUncompressed += read;

                if (bytesOut > limits.MaxEntryUncompressed)
                {
                    throw new ResourceLimitException(
                        LimitKind.EntryUncompressed, name, limits.MaxEntryUncompressed);
                }

                if (_totalUncompressed > limits.MaxUncompressedTotal)
                {
                    throw new ResourceLimitException(LimitKind.UncompressedTotal, limits.MaxUncompressedTotal);
                }

                // The ratio is measured against bytes actually consumed from the archive, not
                // against the declared compressed size, which is attacker-controlled. Below the
                // 1 MB floor the ratio is not consulted at all (§3.1 step 5).
                long bytesIn = window.BytesRead;
                if (bytesOut > ResourceLimits.CompressionRatioFloorBytes
                    && bytesIn > 0
                    && bytesOut / bytesIn > limits.MaxCompressionRatio)
                {
                    throw new ResourceLimitException(
                        LimitKind.CompressionRatio, name, limits.MaxCompressionRatio);
                }

                crc = Crc32.Append(crc, buffer.AsSpan(0, read));
                output.Write(buffer, 0, read);
                _governor.Checkpoint(PipelineStage.Parse);
            }

            // §3.1 step 5, last clause: the produced count must equal the size the central
            // directory declares. Without it a payload that is a valid deflate prefix and simply
            // stops decodes "successfully" — the loop sees read == 0, breaks, and the walk hands
            // the engine a short part with no report entry at all, which FS-00 §7 makes a defect
            // in its own right ("silence is a defect"). Equality rather than a floor, because the
            // other direction is a differential attack: the declared size is what the entry cap
            // is pre-checked against above, so an entry that declares little and produces much
            // slips past that pre-check and is caught here.
            if (bytesOut != entry.UncompressedSize)
            {
                throw InvalidContainerException.Security(SecurityWarnings.UndecodableEntryData, name);
            }

            output.Position = 0;
            return output;
        }
        catch (InvalidDataException)
        {
            // The entry passed every structural check and still will not inflate: its declared
            // method is Deflate and its bytes are not a deflate stream. FS-12 §3.1 gives that
            // outcome its own code — W8014, exit 3 — rather than folding it into W8008, because
            // it is not the same message to an operator: W8008 says "we decline to read this
            // container", W8014 says "this container is damaged, fetch an intact copy". The
            // corruption sweep behind that split is in
            // An internal design note.
            //
            // This is the "damaged" half of W8014's message. The "truncated" half is the length
            // check above: a truncated payload never throws here, because a valid deflate prefix
            // that stops early is end-of-stream to the decoder, not an error.
            output.Dispose();
            throw InvalidContainerException.Security(SecurityWarnings.UndecodableEntryData, name);
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A read-only window over the container at one entry's data range, counting the bytes the
    /// decompressor actually consumes. That count is the denominator of the ratio guard, which
    /// is why it is measured here and not taken from the central directory.
    /// </summary>
    private sealed class SubStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _start;
        private readonly long _length;
        private long _position;

        internal SubStream(Stream inner, long start, long length)
        {
            _inner = inner;
            _start = start;
            _length = length;
        }

        internal long BytesRead => _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            long remaining = _length - _position;
            if (remaining <= 0)
            {
                return 0;
            }

            _inner.Position = _start + _position;
            int read = _inner.Read(buffer[..(int)Math.Min(buffer.Length, remaining)]);
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
