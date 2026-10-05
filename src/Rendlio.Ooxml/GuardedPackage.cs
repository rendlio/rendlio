using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;

namespace Rendlio.Ooxml;

/// <summary>One validated OPC part. Its bytes are read on demand, never up front.</summary>
/// <param name="Name">The validated part name (FS-12 §3.2).</param>
/// <param name="CompressedSize">Compressed bytes the central directory declares.</param>
/// <param name="UncompressedSize">Uncompressed bytes the central directory declares.</param>
public sealed record OpcPart(string Name, long CompressedSize, long UncompressedSize);

/// <summary>
/// The guarded ZIP/OPC container walk of FS-12 §3. Opening one of these performs steps 1–4
/// (size, magic, single central-directory read, entry-count cap, part-name validation,
/// duplicate detection); <see cref="OpenPart(OpcPart)"/> performs steps 5–6 (local-header
/// cross-check and streaming decompression under the per-entry, total and ratio counters).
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

    /// <summary>A validated part paired with the central-directory record it came from.</summary>
    private sealed record PartEntry(ZipEntryRecord Entry, OpcPart Part);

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
    public MemoryStream OpenPart(OpcPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_byName.TryGetValue(part.Name, out PartEntry? found) || !ReferenceEquals(found.Part, part))
        {
            throw new ArgumentException($"Part '{part.Name}' does not belong to this package.", nameof(part));
        }

        _governor.Checkpoint(PipelineStage.Parse);
        long dataOffset = ZipCentralDirectory.VerifyLocalHeaderAndFindData(_stream, found.Entry, part.Name);
        return Inflate(found.Entry, part.Name, dataOffset);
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

    private MemoryStream Inflate(ZipEntryRecord entry, string name, long dataOffset)
    {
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
            using Stream source = entry.CompressionMethod == ZipCentralDirectory.MethodStored
                ? window
                : new DeflateStream(window, CompressionMode.Decompress, leaveOpen: true);

            byte[] buffer = new byte[81_920];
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
            // an internal design note.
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
