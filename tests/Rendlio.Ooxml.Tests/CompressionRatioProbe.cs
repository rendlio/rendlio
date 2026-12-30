using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// What one entry's bytes measured, at every point the FS-12 §3.1 step 5 guard looks. The
/// guard's decision is not a property of the whole part — it compares the running
/// <c>bytesOut / bytesIn</c> after every buffer it fills — so a part is characterised by the
/// worst prefix ratio it ever shows past a given floor, not by its overall ratio.
/// </summary>
/// <param name="Name">The part name as the central directory stores it.</param>
/// <param name="Method">ZIP compression method (0 Stored, 8 Deflate).</param>
/// <param name="BytesIn">Compressed bytes the decompressor consumed, the guard's denominator.</param>
/// <param name="BytesOut">Uncompressed bytes produced.</param>
/// <param name="WorstPerFloor">
/// Worst running ratio seen while <c>bytesOut</c> was past each floor in
/// <see cref="CompressionRatioProbe.FloorLadder"/>, aligned to that list, computed with the
/// guard's own integer division. −1 means the part never reached that floor, so the guard could
/// not have fired at it.
/// </param>
internal sealed record PartRatio(
    string Name,
    ushort Method,
    long BytesIn,
    long BytesOut,
    IReadOnlyList<long> WorstPerFloor)
{
    /// <summary>The ratio over the whole entry, for reporting. Zero when nothing was consumed.</summary>
    internal double OverallRatio => BytesIn == 0 ? 0d : (double)BytesOut / BytesIn;

    /// <summary>The worst running ratio past one floor, or −1 when the part never reached it.</summary>
    /// <param name="floorBytes">A floor from <see cref="CompressionRatioProbe.FloorLadder"/>.</param>
    /// <returns>The worst ratio the guard would have compared against its cap.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The floor is not on the ladder.</exception>
    internal long WorstAt(long floorBytes) => WorstPerFloor[CompressionRatioProbe.FloorIndex(floorBytes)];

    /// <summary>Whether the guard would refuse this part at one floor/cap pair.</summary>
    /// <param name="floorBytes">A floor from <see cref="CompressionRatioProbe.FloorLadder"/>.</param>
    /// <param name="maxRatio">The <c>RENDLIO_MAX_COMPRESSION_RATIO</c> value.</param>
    /// <returns><see langword="true"/> when W8004 would fire.</returns>
    internal bool TripsAt(long floorBytes, int maxRatio) => WorstAt(floorBytes) > maxRatio;
}

/// <summary>
/// Everything one container measured, including the parts that could not be measured because a
/// structural guard refused them first. FS-12's discovery rule is that a coverage gap is
/// recorded, never silently dropped, so a refusal is a result here rather than an omission.
/// </summary>
/// <param name="Label">A stable, non-identifying label for the container.</param>
/// <param name="FileBytes">Size of the container on disk.</param>
/// <param name="Parts">The parts measured end to end.</param>
/// <param name="Refusals">
/// Part name — or <c>*</c> for the whole container — paired with the W-code that refused it.
/// </param>
internal sealed record ContainerRatios(
    string Label,
    long FileBytes,
    IReadOnlyList<PartRatio> Parts,
    IReadOnlyList<PartRefusal> Refusals);

/// <summary>One thing the walk refused before it could be measured.</summary>
/// <param name="Part">The part name, or <c>*</c> when the container itself was refused.</param>
/// <param name="Code">The W-code that refused it.</param>
internal sealed record PartRefusal(string Part, string Code);

/// <summary>
/// The FS-12 OPEN-2 measurement rig: replays the ratio arithmetic of FS-12 §3.1 step 5 over a
/// container and reports what the guard would have seen, for a ladder of candidate floors, in
/// one pass and without allocating any part.
/// </summary>
/// <remarks>
/// <para>It reads the container through <see cref="ZipCentralDirectory"/> — the walk's own
/// reader — so the probe cannot drift from the guard by parsing the archive differently. The
/// arithmetic it duplicates is the six lines of <see cref="GuardedPackage"/>'s inflate loop;
/// <c>CompressionRatioFloorTests</c> pins the two against each other on every input it
/// measures, so a divergence is a test failure rather than a wrong number in a report.</para>
/// <para>Nothing is written and no part is materialised: the loop counts bytes and discards
/// them, which is what makes it usable over a corpus of arbitrarily large workbooks.</para>
/// </remarks>
internal static class CompressionRatioProbe
{
    /// <summary>The read buffer the guard uses, and therefore where its sample points fall.</summary>
    internal const int GuardBufferBytes = 81_920;

    /// <summary>The name used for a whole-container refusal.</summary>
    internal const string WholeContainer = "*";

    private static readonly long[] Ladder =
    [
        64L * 1024,
        128L * 1024,
        256L * 1024,
        512L * 1024,
        1024L * 1024,
        2048L * 1024,
        4096L * 1024,
        8192L * 1024,
        16384L * 1024,
    ];

    /// <summary>
    /// Candidate values for the floor, from four doublings below the shipped 1 MiB to four
    /// above. The worst ratio past a floor is non-increasing in the floor — a larger floor
    /// admits a subset of the smaller floor's sample points — so this ladder brackets the
    /// trade-off OPEN-2 has to settle.
    /// </summary>
    internal static IReadOnlyList<long> FloorLadder => Ladder;

    /// <summary>Position of a floor on <see cref="FloorLadder"/>.</summary>
    /// <param name="floorBytes">The floor.</param>
    /// <returns>Its index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The floor is not on the ladder.</exception>
    internal static int FloorIndex(long floorBytes)
    {
        int index = Array.IndexOf(Ladder, floorBytes);
        return index >= 0
            ? index
            : throw new ArgumentOutOfRangeException(nameof(floorBytes), floorBytes, "Not a ladder floor.");
    }

    /// <summary>Measures every part of one container held in memory.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="label">A non-identifying label for the container.</param>
    /// <returns>The measurement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="container"/> is null.</exception>
    internal static ContainerRatios Measure(byte[] container, string label)
    {
        ArgumentNullException.ThrowIfNull(container);
        using var stream = new MemoryStream(container, writable: false);
        return Measure(stream, label, container.Length);
    }

    /// <summary>Measures every part of one container on disk.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="label">A non-identifying label for the container.</param>
    /// <returns>The measurement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static ContainerRatios MeasureFile(string path, string label)
    {
        ArgumentNullException.ThrowIfNull(path);
        using FileStream stream = File.OpenRead(path);
        return Measure(stream, label, stream.Length);
    }

    /// <summary>Formats a ratio for a ledger row, invariantly.</summary>
    /// <param name="ratio">The ratio, or a negative value for "never reached".</param>
    /// <returns>Two decimal places, or an em dash.</returns>
    internal static string Format(double ratio) =>
        ratio < 0 ? "—" : ratio.ToString("F2", CultureInfo.InvariantCulture);

    private static ContainerRatios Measure(Stream stream, string label, long fileBytes)
    {
        var parts = new List<PartRatio>();
        var refusals = new List<PartRefusal>();

        // The entry-count cap is the one limit the directory read enforces, and it is not what
        // is under measurement here: lifting it means a 12,000-entry workbook contributes its
        // ratios instead of collapsing into a single W8002 with nothing measured.
        ResourceLimits measuring = ResourceLimits.Defaults with { MaxZipEntries = int.MaxValue };

        List<ZipEntryRecord> entries;
        try
        {
            FileSniffer.RequireZipContainer(stream);
            entries = ZipCentralDirectory.Read(stream, measuring);
        }
        catch (ContainerGuardException exception)
        {
            return new ContainerRatios(label, fileBytes, parts, [new PartRefusal(WholeContainer, exception.Fault.Code)]);
        }

        foreach (ZipEntryRecord entry in entries)
        {
            string name = Name(entry);

            // A ZIP directory marker is not a part (FS-12 §3.2) and has nothing to measure.
            if (entry.UncompressedSize == 0 && name.EndsWith('/'))
            {
                continue;
            }

            try
            {
                (long dataOffset, _) = ZipCentralDirectory.VerifyLocalHeaderAndFindData(stream, entry, name);
                parts.Add(MeasureEntry(stream, entry, name, dataOffset));
            }
            catch (ContainerGuardException exception)
            {
                refusals.Add(new PartRefusal(name, exception.Fault.Code));
            }
            catch (InvalidDataException)
            {
                // The guard's OPEN-7 fallback: an entry that declares Deflate and is not one.
                refusals.Add(new PartRefusal(name, SecurityWarnings.UnsupportedZipFeature));
            }
        }

        return new ContainerRatios(label, fileBytes, parts, refusals);
    }

    private static PartRatio MeasureEntry(Stream stream, ZipEntryRecord entry, string name, long dataOffset)
    {
        long[] worst = new long[Ladder.Length];
        Array.Fill(worst, -1L);

        stream.Position = dataOffset;
        using var window = new CountingWindow(stream, dataOffset, entry.CompressedSize);
        using Stream source = entry.CompressionMethod == ZipCentralDirectory.MethodStored
            ? window
            : new DeflateStream(window, CompressionMode.Decompress, leaveOpen: true);

        byte[] buffer = new byte[GuardBufferBytes];
        long bytesOut = 0;
        while (true)
        {
            int read = source.Read(buffer, 0, buffer.Length);
            if (read == 0)
            {
                break;
            }

            bytesOut += read;
            long bytesIn = window.BytesRead;
            if (bytesIn <= 0)
            {
                continue;
            }

            // The guard's own comparison, integer division included: it fires at 201:1, not at
            // 200.4:1, and a probe that used floating point would mis-predict the boundary.
            long ratio = bytesOut / bytesIn;
            for (int index = 0; index < Ladder.Length; index++)
            {
                if (bytesOut > Ladder[index] && ratio > worst[index])
                {
                    worst[index] = ratio;
                }
            }
        }

        return new PartRatio(name, entry.CompressionMethod, window.BytesRead, bytesOut, worst);
    }

    // Names here are only ever reported, never matched against a rule, so undecodable bytes
    // become replacement characters rather than an exception. OpcPartName owns the strict path.
    private static string Name(ZipEntryRecord entry) =>
        (entry.Utf8Names ? Encoding.UTF8 : Encoding.Latin1).GetString(entry.RawName);

    /// <summary>
    /// A forward-only window over one entry's compressed range that counts what the
    /// decompressor pulls through it — the same shape, and the same denominator, as the guard's
    /// own private substream.
    /// </summary>
    private sealed class CountingWindow : Stream
    {
        private readonly Stream _inner;
        private readonly long _start;
        private readonly long _length;
        private long _position;

        internal CountingWindow(Stream inner, long start, long length)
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
            int wanted = (int)Math.Min(buffer.Length, remaining);
            int read = _inner.Read(buffer[..wanted]);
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
