using System.Security.Cryptography;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's guarded temp file for <c>&lt;input&gt; = -</c>: the bytes arriving on standard input,
/// staged where the FS-12 §3.1 walk can seek over them, under the FS-12 §5 size ceiling.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a file and not a buffer.</b> FS-10 §2 says "buffered to a guarded temp file" and FS-12
/// §3.1 step 6 says why it has to be one: every part is read through a central-directory offset, so
/// the container stream must seek — and a pipe does not. Buffering the other candidate, memory,
/// would put the FS-12 §5 file-size ceiling (500 MB by default) into the working set FS-12 §7
/// samples, which is the memory cap's budget and not the file cap's.
/// </para>
/// <para>
/// <b>The ceiling is applied twice, and only once as a rule.</b> This type stops <em>writing</em>
/// one byte past <see cref="ResourceLimits.MaxFileSizeBytes"/>; the refusal itself is
/// <c>GuardedPackage.Open</c>'s, which compares the staged length against the same limit before it
/// sniffs the container or reads a single ZIP structure (FS-12 §3.1 step 1). So the count is checked
/// as the bytes buffer — which is what keeps a hostile pipe from filling the disk — and W8001 is
/// raised in the one place FS-12 §5's rows are enforced, rather than a second time here where it
/// could come to disagree. The consequence is stated in this fixture's README and in FS-10
/// <b>OPEN-17</b>: for the one run that breaches, <see cref="Identity"/> describes the
/// <em>staged</em> bytes — ceiling + 1 of them — and not the whole of what the writer was holding,
/// because those bytes were deliberately never read.
/// </para>
/// <para>
/// <b>Determinism.</b> Nothing here reads the clock or a random source (FS-00 §9, RENDLIO002). The
/// name comes in as a value from <see cref="CliHost.StdinStagingPath"/>, which is where this
/// binary's one ambient read of it happens — the same seam <see cref="CliHost.Today"/> and
/// <see cref="CliHost.Environment"/> already use. Why the name is what it is, and what happens when
/// two conversions want it at once, is FS-10 <b>OPEN-17</b>.
/// </para>
/// </remarks>
internal sealed class StdinStaging : IDisposable
{
    /// <summary>
    /// The prefix of the staging file's fixed name (FS-10 OPEN-17). Short on purpose: a developer's or
    /// a CI runner's temp directory can already be most of a Windows <c>MAX_PATH</c>.
    /// </summary>
    internal const string NamePrefix = "rendlio-stdin-";

    /// <summary>
    /// The staging file's fixed extension. Deliberately <b>not</b> FS-12 §10.1's
    /// <c>.rendlio-partial</c>: that suffix belongs to the output protocol, where the file is a
    /// document waiting to be promoted onto a final path, and a run that found one of these beside
    /// an output would delete it as a leftover. This is an input, it is promoted onto nothing, and
    /// it never sits in a destination directory.
    /// </summary>
    internal const string NameSuffix = ".rendlio-input";

    /// <summary>The copy buffer, the framework's own <c>Stream.CopyTo</c> default.</summary>
    private const int CopyBufferBytes = 81_920;

    private readonly FileStream _staged;
    private bool _disposed;

    private StdinStaging(FileStream staged, InputInfo identity)
    {
        _staged = staged;
        Identity = identity;
    }

    /// <summary>
    /// The staged bytes, rewound and seekable — what <c>GuardedPackage.Open(Stream, …)</c> walks.
    /// </summary>
    /// <remarks>
    /// Handed to the walk as a stream rather than as a path, and that is the whole reason this type
    /// can promise the file is gone afterwards: one handle exists for the life of the run, so
    /// <see cref="FileOptions.DeleteOnClose"/> can own the deletion. Re-opening by path would need
    /// the handle to be shareable, and a shareable temp file is one another process can be holding
    /// when the run tries to remove it.
    /// </remarks>
    internal Stream Bytes => _staged;

    /// <summary>
    /// FS-09 §2's <c>input</c> block for a piped run: the SHA-256 of the staged bytes, their count,
    /// and <see langword="null"/> for the file name — the one case §2 omits it by design.
    /// </summary>
    internal InputInfo Identity { get; }

    /// <summary>Where the bytes were staged.</summary>
    internal string Path => _staged.Name;

    /// <summary>
    /// The staged bytes from the beginning again, as a stream the caller may dispose — FS-07 §8.2's
    /// second pass over the input, for a <c>--deterministic</c> run's document id.
    /// </summary>
    /// <returns>A rewound view over <see cref="Bytes"/>. Disposing it leaves the staging file open.</returns>
    /// <remarks>
    /// <para>
    /// A view and not the handle, because the two have different owners.
    /// <c>WorkbookConversion.For</c>'s second argument is documented as "the stream is disposed by
    /// the pipeline", and this file's handle may not be: it is the only one that exists — see
    /// <see cref="Bytes"/> — and closing it is what deletes the file, which FS-12 §10.3 puts in this
    /// run's top-level <see langword="finally"/> rather than in the middle of PARSE.
    /// </para>
    /// <para>
    /// Rewound here rather than by the reader: the container walk has already read to the central
    /// directory and back, and FS-07 §8.2 hashes the input's bytes from the first one.
    /// </para>
    /// </remarks>
    internal Stream Rewound()
    {
        _staged.Position = 0;
        return new BorrowedStream(_staged);
    }

    /// <summary>
    /// Buffers standard input to the staging file, hashing it on the way through.
    /// </summary>
    /// <param name="standardInput">The process's standard input. Not disposed here — it is the host's.</param>
    /// <param name="path">The staging file's absolute path (<see cref="CliHost.StdinStagingPath"/>).</param>
    /// <param name="ceiling">
    /// <see cref="ResourceLimits.MaxFileSizeBytes"/> for this run. One byte more than this is staged
    /// and the read stops there, so the breach is visible to the walk's own size check and the disk
    /// cost of a hostile pipe is bounded by the limit the operator configured.
    /// </param>
    /// <returns>The staging file, rewound and ready to walk.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="standardInput"/> or <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ceiling"/> is not positive.</exception>
    /// <exception cref="IOException">The staging file could not be created or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The staging directory refused the file.</exception>
    /// <remarks>
    /// Hashed while copying rather than by re-reading the finished file: one pass over the largest
    /// input a run touches, and the digest then covers exactly the bytes that were staged. The value
    /// is the same one <c>ConvertCommand</c>'s file path produces for the same bytes, which is what
    /// makes the FS-10 Fixtures table's <c>CLI/stdin-stdout</c> row assertable at all.
    /// </remarks>
    internal static StdinStaging Capture(Stream standardInput, string path, long ceiling)
    {
        ArgumentNullException.ThrowIfNull(standardInput);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ceiling);

        // FileMode.Create truncates a leftover from a crashed prior run, which is FS-12 §10.1's
        // rule for the output protocol's temp file applied to this one — a fixed name is only
        // cleanable because it is predictable, and it is only safe to reuse because it is truncated.
        //
        // DeleteOnClose is the single deletion mechanism and not a second one beside an explicit
        // File.Delete: on Windows it is a kernel flag on the handle, so the file goes even when the
        // process is terminated where it stands — which is exactly what FS-12 §8 item 4's watchdog
        // does to a pipeline that will not unwind, and the one path a `finally` cannot cover.
        var staged = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.DeleteOnClose,
                BufferSize = CopyBufferBytes,
            });

        try
        {
            return new StdinStaging(staged, Buffer(standardInput, staged, ceiling));
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Closes the staging file, which deletes it — FS-12 §10.3's top-level <see langword="finally"/>
    /// for the one file the output protocol does not own.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _staged.Dispose();
    }

    /// <summary>Copies at most <paramref name="ceiling"/> + 1 bytes, hashing as it goes.</summary>
    private static InputInfo Buffer(Stream standardInput, FileStream staged, long ceiling)
    {
        // One past the ceiling, saturating: FS-12 §5 admits any positive value within the row's
        // type, so a run configured with long.MaxValue must not wrap round to a negative stop.
        long stop = ceiling == long.MaxValue ? long.MaxValue : ceiling + 1;

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[CopyBufferBytes];
        long count = 0;

        while (count < stop)
        {
            int wanted = (int)Math.Min(buffer.Length, stop - count);
            int read = standardInput.Read(buffer, 0, wanted);
            if (read == 0)
            {
                break;
            }

            digest.AppendData(buffer, 0, read);
            staged.Write(buffer, 0, read);
            count += read;
        }

        staged.Flush();
        staged.Position = 0;

        // FS-09 §2's one deliberate omission: no file name, because a pipe has none. The serializer
        // drops the key rather than writing a null, so a consumer reads "this run was piped".
        return new InputInfo(System.Convert.ToHexStringLower(digest.GetCurrentHash()), count, FileName: null);
    }
}
