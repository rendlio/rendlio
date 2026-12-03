using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli;

/// <summary>
/// What the FS-13 §1.8 intake census decided one file of a battery directory is.
/// </summary>
/// <remarks>
/// Only <see cref="InScope"/> reaches the sample. Every other value is a skip bucket and every
/// bucket is counted, so a population is never quietly narrowed: §1.8's aggregate reports the
/// denominator rather than hiding it.
/// </remarks>
internal enum BatteryFileClass
{
    /// <summary>A macro-free spreadsheet package — the battery's whole population.</summary>
    InScope,

    /// <summary>
    /// A spreadsheet package carrying <c>xl/vbaProject.bin</c>. Excluded by FS-13 §1.8, and this is
    /// the one skip bucket that is a rig-safety rule rather than a scope rule: §2.1's amendment
    /// admits the battery on the rig only for files that are macro-free by container inspection.
    /// </summary>
    MacroEnabled,

    /// <summary>An OLE2 / compound-file container — the BIFF <c>.xls</c> family. FS-13 Scope: OUT.</summary>
    Ole2,

    /// <summary>A ZIP container with no <c>xl/workbook.xml</c> entry name: a <c>.docx</c>, a JAR.</summary>
    ZipNonSpreadsheet,

    /// <summary>Neither a ZIP nor an OLE2 container.</summary>
    UnknownBinary,

    /// <summary>Shorter than the longer of the two container magics, so no magic can be read.</summary>
    TooShort,

    /// <summary>
    /// Larger than <c>ResourceLimits.MaxFileSizeBytes</c>. FS-12 §3.1 step 1 refuses such a file
    /// after one stat call and before it is opened, so the census does the same: the bytes are never
    /// read, which means the file is never sniffed and no finer class is available.
    /// </summary>
    Oversize,

    /// <summary>
    /// The census could not read the file — it vanished between enumeration and open, or the host
    /// refused it. A fact about the machine, not about the population.
    /// </summary>
    Unreadable,
}

/// <summary>One file of a battery directory, as the census saw it.</summary>
/// <param name="RelativePath">Forward-slashed, ordinal, relative to the <c>--dir</c> root.</param>
/// <param name="Class">What the sniff concluded.</param>
internal sealed record BatteryFile(string RelativePath, BatteryFileClass Class);

/// <summary>
/// FS-13 §1.8's population: what is under <c>--dir</c>, what each file is, and which <c>n</c> of the
/// in-scope files a <c>(seed, n)</c> pair selects.
/// </summary>
/// <remarks>
/// <para><strong>The sniff is <c>tools/zoo-sweep</c> §5.1's, re-implemented rather than
/// referenced.</strong> That tool is a robustness battery over the same populations and its intake
/// rule — two container magics and one literal byte search, no ZIP walk — is exactly the rule §1.8
/// states. It is written again here for two reasons and not out of preference: <c>tools/zoo-sweep</c>
/// is a tool project outside <c>rendlio.sln</c>'s harness cluster and a reference from here would
/// put its dependency graph into the <c>harness</c> binary, and the pre-filter deliberately shares
/// no code with the reader it screens for — a filter that used the guarded ZIP walk could not fail
/// independently of it, which is the argument zoo-sweep's own README makes and which holds a second
/// time here.</para>
/// <para><strong>Two differences from zoo-sweep's rule, both stated by FS-13 §1.8.</strong> There is
/// no extension arm: a battery directory is web-crawled input keyed by GUID, so a name says nothing
/// and taking one at its word would admit a three-byte <c>.xlsx</c> to a rig the FS admits only
/// screened files to. And a macro-enabled package is <em>excluded</em> rather than split into its own
/// in-scope row: §2.1's amendment admits this population on the rig on the condition that it is
/// macro-free by container inspection, so the split is a refusal here and not a label.</para>
/// <para><strong>Nothing here reads a clock, a network or a random number.</strong> The walk is
/// ordinal-sorted, the sample is a pure function of <c>(seed, relative paths)</c>, and the run id is
/// a hash of the ledger — so two plans over one directory write identical bytes, which is what makes
/// a ledger something a second reader can reproduce rather than something only the run that wrote it
/// knows.</para>
/// </remarks>
internal static class BatteryPopulation
{
    /// <summary>
    /// The two bytes every ZIP signature opens with — a local file header (<c>PK 03 04</c>), the
    /// end-of-central-directory record of an empty archive (<c>PK 05 06</c>), or a spanning marker
    /// (<c>PK 07 08</c>). The third and fourth bytes are left alone: this census separates a ZIP
    /// from an OLE2 file and from noise, and FS-01 §1.1 owns the identity rule.
    /// </summary>
    private static readonly byte[] ZipMagic = "PK"u8.ToArray();

    /// <summary>The OLE2 / compound-file magic: <c>D0 CF 11 E0 A1 B1 1A E1</c>.</summary>
    private static readonly byte[] Ole2Magic = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>
    /// The part name every spreadsheet package holds. ZIP stores entry names uncompressed in both
    /// the local header and the central directory, so a literal byte search over the container finds
    /// it without decoding anything.
    /// </summary>
    private static readonly byte[] WorkbookMarker = "xl/workbook.xml"u8.ToArray();

    /// <summary>Present exactly when the package carries a macro project — §1.8's exclusion.</summary>
    private static readonly byte[] VbaProjectMarker = "xl/vbaProject.bin"u8.ToArray();

    /// <summary>
    /// How the root is walked. <c>IgnoreInaccessible</c> is spelled out rather than left to
    /// <see cref="SearchOption.AllDirectories"/>, whose compatibility default is
    /// <see langword="false"/>: one subdirectory the process cannot list would otherwise throw out of
    /// the enumeration and out of the plan, and a census of a quarter of a million files would be
    /// lost to a single ACL. The per-file case is already survivable —
    /// <see cref="BatteryFileClass.Unreadable"/> — and this makes the per-directory case survivable
    /// the same way: those files were not seen, rather than the plan did not happen.
    /// </summary>
    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
    };

    /// <summary>
    /// How much of a file is read at once while sniffing, and the overlap carried between chunks.
    /// </summary>
    /// <remarks>
    /// Streamed rather than read whole, which is the one place this census does <em>not</em> follow
    /// zoo-sweep: the FS-12 file-size cap is 500 MiB, and a plan that materialised every candidate
    /// at that size to search sixteen bytes in it would be a memory profile nobody chose. The
    /// overlap is one byte short of the longer marker, so a marker straddling a chunk boundary is
    /// still found — an off-by-one here would make the class of a file depend on its offset in it.
    /// </remarks>
    private const int ChunkBytes = 64 * 1024;

    /// <summary>Every file under a root, ordinally by relative path.</summary>
    /// <param name="root">Absolute path of the <c>--dir</c> root.</param>
    /// <returns>Forward-slashed relative paths, ordinal-sorted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    /// <remarks>
    /// Ordinal and not the host's collation: the enumeration order of a directory is unspecified and
    /// the two operating systems this repo gates on do not agree on it, so the run order, the
    /// ledger's order and the handle a file gets all have to be decided by the bytes of its name.
    /// </remarks>
    internal static IReadOnlyList<string> Enumerate(string root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var paths = new List<string>();
        foreach (string absolute in Directory.EnumerateFiles(root, "*", Walk))
        {
            paths.Add(Relative(root, absolute));
        }

        paths.Sort(StringComparer.Ordinal);
        return paths;
    }

    /// <summary>The forward-slashed, ordinal relative path of a file under a root.</summary>
    /// <param name="root">Absolute path of the root.</param>
    /// <param name="absolute">Absolute path of the file.</param>
    /// <returns>The relative path, forward-slashed.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static string Relative(string root, string absolute)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(absolute);

        return Path.GetRelativePath(root, absolute).Replace('\\', '/');
    }

    /// <summary>Classifies one file from its length and its first bytes.</summary>
    /// <param name="path">Absolute path of the file.</param>
    /// <param name="maxFileSizeBytes">FS-12 §3.1 step 1's cap, past which the bytes are never read.</param>
    /// <returns>The census verdict.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static BatteryFileClass Classify(string path, long maxFileSizeBytes)
    {
        ArgumentNullException.ThrowIfNull(path);

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return BatteryFileClass.Unreadable;
            }

            if (info.Length > maxFileSizeBytes)
            {
                return BatteryFileClass.Oversize;
            }

            if (info.Length < Ole2Magic.Length)
            {
                return BatteryFileClass.TooShort;
            }

            using FileStream stream = File.OpenRead(path);
            return Sniff(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return BatteryFileClass.Unreadable;
        }
    }

    /// <summary>The two magics and the two literal searches, over an open stream.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <returns>The census verdict.</returns>
    private static BatteryFileClass Sniff(Stream stream)
    {
        int overlap = Math.Max(WorkbookMarker.Length, VbaProjectMarker.Length) - 1;
        byte[] buffer = new byte[ChunkBytes + overlap];

        int filled = Fill(stream, buffer.AsSpan(0, buffer.Length));
        if (filled < Ole2Magic.Length)
        {
            return BatteryFileClass.TooShort;
        }

        if (buffer.AsSpan(0, Ole2Magic.Length).SequenceEqual(Ole2Magic))
        {
            return BatteryFileClass.Ole2;
        }

        if (!buffer.AsSpan(0, ZipMagic.Length).SequenceEqual(ZipMagic))
        {
            return BatteryFileClass.UnknownBinary;
        }

        bool workbook = false;
        bool macros = false;

        while (filled > 0)
        {
            ReadOnlySpan<byte> window = buffer.AsSpan(0, filled);
            workbook |= window.IndexOf(WorkbookMarker) >= 0;
            macros |= window.IndexOf(VbaProjectMarker) >= 0;

            if (workbook && macros)
            {
                // Both answers are in: a macro-enabled package is excluded whatever else it holds,
                // so there is nothing further a later chunk could change.
                return BatteryFileClass.MacroEnabled;
            }

            if (filled < buffer.Length)
            {
                break;
            }

            // Carry the tail forward so a marker lying across the boundary is still one run of
            // bytes when it is searched for.
            buffer.AsSpan(buffer.Length - overlap, overlap).CopyTo(buffer);
            filled = overlap + Fill(stream, buffer.AsSpan(overlap, ChunkBytes));
        }

        return workbook
            ? macros ? BatteryFileClass.MacroEnabled : BatteryFileClass.InScope
            : BatteryFileClass.ZipNonSpreadsheet;
    }

    /// <summary>Reads until the span is full or the stream ends.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="destination">Where the bytes go.</param>
    /// <returns>How many bytes were read.</returns>
    /// <remarks>
    /// <see cref="Stream.Read(Span{byte})"/> is free to return fewer bytes than asked for, and a
    /// short read treated as end-of-file would classify a spreadsheet package as a
    /// <see cref="BatteryFileClass.ZipNonSpreadsheet"/> — a wrong class from a correct stream, which
    /// is the failure a census cannot afford.
    /// </remarks>
    private static int Fill(Stream stream, Span<byte> destination)
    {
        int total = 0;
        while (total < destination.Length)
        {
            int read = stream.Read(destination[total..]);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    /// <summary>
    /// FS-13 §1.8's sample: the <c>n</c> in-scope files with the smallest
    /// <c>SHA-256(seed + "\n" + relativePath)</c>, ties broken by ordinal path.
    /// </summary>
    /// <param name="inScope">The in-scope relative paths, in any order.</param>
    /// <param name="seed">The <c>--seed</c> value, verbatim.</param>
    /// <param name="count">The <c>--sample</c> value.</param>
    /// <returns>The selected paths, ordinal-sorted — which is the order handles are minted in.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <remarks>
    /// <para><strong>A pure function, and that is the requirement rather than a property.</strong>
    /// A battery run is not reproducible from its inputs unless a reader who has the directory, the
    /// seed and the count can recompute exactly which files were measured — there is no id, no
    /// sidecar and no committed manifest to check it against. <see cref="Random"/> with a seed would
    /// be reproducible only against one framework's generator; a digest is reproducible against the
    /// definition.</para>
    /// <para><strong>Ordered by the digest's bytes, not by its hex string.</strong> Lower-case hex
    /// happens to sort the same way under an ordinal comparison, so the two agree — and the bytes
    /// are the definition, so nothing here depends on that coincidence continuing to hold.</para>
    /// <para><strong>The tie-break is written even though SHA-256 will not tie.</strong> The rule is
    /// what makes the selection a definition rather than a description of what one sort happened to
    /// do: <see cref="Enumerable.OrderBy{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/>
    /// is stable, so without a stated second key the answer would be a property of the input order.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<string> Sample(
        IReadOnlyList<string> inScope,
        string seed,
        int count)
    {
        ArgumentNullException.ThrowIfNull(inScope);
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        return
        [
            .. inScope
                .Select(path => (Path: path, Key: SelectionKey(seed, path)))
                .OrderBy(candidate => candidate.Key, ByteOrder.Instance)
                .ThenBy(candidate => candidate.Path, StringComparer.Ordinal)
                .Take(count)
                .Select(candidate => candidate.Path)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>The selection key of one candidate: <c>SHA-256(seed + "\n" + relativePath)</c>.</summary>
    /// <param name="seed">The <c>--seed</c> value.</param>
    /// <param name="relativePath">The forward-slashed, ordinal relative path.</param>
    /// <returns>The digest.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The newline is a separator and not decoration: without one, seed <c>ab</c> over path
    /// <c>c</c> and seed <c>a</c> over path <c>bc</c> hash the same bytes, so two runs that named
    /// different seeds could select the same files and a reader could not tell which run a ledger
    /// came from. UTF-8 because a relative path is text and the encoding has to be stated somewhere.
    /// </remarks>
    internal static byte[] SelectionKey(string seed, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(relativePath);

        return SHA256.HashData(Encoding.UTF8.GetBytes(seed + "\n" + relativePath));
    }

    /// <summary>FS-13 §1.8's handle for a position in one run's sample.</summary>
    /// <param name="position">The 1-based position, ordinal by relative path.</param>
    /// <returns><c>BAT-nnnn</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is not in <c>1..9999</c>.</exception>
    /// <remarks>
    /// <para><strong>A position, not an id.</strong> FS-13 §1.3 rule 1's grammar is
    /// <c>^(PUB|CNF)-\d{4}$</c> and this is deliberately outside it —
    /// <c>CorpusValidator.IsWellFormedId</c> refuses <c>BAT-0001</c>, and a test holds that it does.
    /// A handle is meaningless outside the ledger that minted it: the same file gets a different one
    /// in the next run, and no two runs' <c>BAT-0001</c> are the same file.</para>
    /// <para>Four digits for the corpus grammar's reason and not for a capacity estimate: the two
    /// shapes are read side by side in a run directory, and a handle that was three digits wide
    /// would be the one string in the tree that looked like an id and was not.</para>
    /// </remarks>
    internal static string Handle(int position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, MaxPosition);

        return HandlePrefix + position.ToString("0000", CultureInfo.InvariantCulture);
    }

    /// <summary>The prefix every handle carries — outside FS-13 §1.3 rule 1's grammar by design.</summary>
    internal const string HandlePrefix = "BAT-";

    /// <summary>Digits following the prefix in a handle.</summary>
    internal const int HandleDigits = 4;

    /// <summary>
    /// The largest position <see cref="HandleDigits"/> can mint a handle for, and so the largest
    /// <c>--sample</c> one run can take.
    /// </summary>
    /// <remarks>
    /// Named rather than written twice: <see cref="Handle"/> throws above it, and
    /// <c>BatteryRun</c>'s <c>--plan</c> refuses a <c>--sample</c> above it at parse time so that
    /// the throw is unreachable from the command line. A ceiling enforced only by the throw would
    /// be enforced after the walk and the screen — which over FS-13 §1.8's named population is the
    /// expensive half of the verb — and would arrive as a stack trace rather than as a diagnostic.
    /// </remarks>
    internal const int MaxPosition = 9999;

    /// <summary>Whether a string is a handle of this grammar.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> when it is <c>BAT-</c> followed by four digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <remarks>
    /// Hand-scanned rather than by <c>Regex</c>, the reason <c>CorpusValidator.IsWellFormedId</c>
    /// gives: the shape is four characters and four digits, and a regular expression in this tree is
    /// a decision with a timeout policy attached to it.
    /// </remarks>
    internal static bool IsHandle(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length != HandlePrefix.Length + HandleDigits
            || !value.StartsWith(HandlePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        for (int index = HandlePrefix.Length; index < value.Length; index++)
        {
            if (!char.IsAsciiDigit(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Orders two digests by their bytes, unsigned and left to right.</summary>
    private sealed class ByteOrder : IComparer<byte[]>
    {
        /// <summary>The single instance — the comparer is stateless.</summary>
        internal static ByteOrder Instance { get; } = new();

        /// <inheritdoc/>
        public int Compare(byte[]? x, byte[]? y) =>
            x is null || y is null
                ? Comparer<object>.Default.Compare(x, y)
                : x.AsSpan().SequenceCompareTo(y.AsSpan());
    }
}
