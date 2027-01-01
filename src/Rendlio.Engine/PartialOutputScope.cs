using Rendlio.Ooxml;

namespace Rendlio.Engine;

/// <summary>
/// The FS-12 §10 no-partial-output protocol as a write primitive. Every output document —
/// the PDF, the PDF/A, each PNG page — is written to a fixed-suffix temp file beside its
/// destination, and no byte reaches a final path until every document in the scope has been
/// written and flushed. One scope per conversion; it is the single write site FS-10's convert
/// path adopts.
/// </summary>
/// <remarks>
/// <para>Usage is three steps: construct the scope in a <see langword="using"/>, call
/// <see cref="Write(string, Action{Stream})"/> (or
/// <see cref="WriteBuffered(Stream, Action{Stream})"/>) once per document, then call
/// <see cref="CommitAll"/>. Skipping the commit — because a limit fired, the host cancelled,
/// or the code threw — is the failure path, and disposal then deletes every temp file. That
/// is §10.3's "top-level <see langword="finally"/>" expressed as a type, so a caller cannot
/// forget it.</para>
/// <para>Not thread-safe. Documents are written in sequence by the emitting stage; a scope
/// shared across threads would race its own commit. The one exception is <see cref="Dispose"/>: the
/// FS-12 §8 item 4 backstop calls it from its own thread while the pipeline is stuck.</para>
/// <para>Determinism: nothing here reads the clock, the environment or a random source. The
/// temp suffix is a compile-time constant (§10.1) — the reason a leftover from a crashed
/// prior run can be found and deleted at all, and the reason this survives the
/// no-clock/no-random rule of FS-00 §9 (RENDLIO002). A refused rename or delete is waited out
/// and retried (<see cref="TransientLockRetry"/>), which changes how long an operation takes
/// and never what it produces: no elapsed value is read, and none can reach an output byte.</para>
/// </remarks>
public sealed class PartialOutputScope : IDisposable
{
    /// <summary>
    /// The fixed temp-file suffix of FS-12 §10.1, appended to the output's full final path.
    /// Fixed rather than random on purpose: determinism is a product feature (FS-00 §3 R4),
    /// and a name nobody can predict is a name nobody can clean up after a crash.
    /// </summary>
    public const string PartialSuffix = ".rendlio-partial";

    /// <summary>What a refusal calls the workbook this run reads.</summary>
    public const string InputWorkbook = "the input workbook itself";

    /// <summary>
    /// How two output paths are compared for "would these be the same file?". Case-insensitive
    /// unconditionally, and deliberately not <c>OperatingSystem.IsWindows() ? … : Ordinal</c>:
    /// case folding is a property of the <em>volume</em>, not of the platform — NTFS can be made
    /// case-sensitive per directory, APFS is case-insensitive by default, and ext4 supports
    /// casefolding — so a platform test would still miss the case it exists to catch. Refusing a
    /// pair of outputs that differ only in case costs nothing real (a page file name comes from
    /// the <c>{page}</c> token of FS-10 §2's <c>--png-pattern</c>, which never varies by case)
    /// and is loud rather than silent, which is the trade FS-12 §1.4 asks for.
    /// </summary>
    private const StringComparison PathComparison = StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// How much of a document is stored between two looks at the run's limits. A busy disk takes a few tenths of a
    /// second for it, and half a minute for the largest documents whole.
    /// </summary>
    internal const int CheckpointBytes = 2 * 1024 * 1024;

    private readonly ResourceGovernor? _governor;
    private readonly TransientLockRetry _retry;
    private readonly FileSystemQuestions _ask;
    private readonly PlaceReader _places;
    private readonly List<PendingDocument> _documents = [];
    private readonly List<BufferedDocument> _buffered = [];
    private readonly List<ReservedFile> _reserved = [];
    private bool _committed;
    private volatile bool _disposed;

    /// <summary>Creates a scope that enforces the protocol and nothing else.</summary>
    public PartialOutputScope()
        : this(null)
    {
    }

    /// <summary>Creates a scope that also checkpoints the run's governor as documents complete.</summary>
    /// <param name="governor">
    /// The run's governor, or <see langword="null"/>. When supplied, one
    /// <see cref="ResourceGovernor.Checkpoint(PipelineStage)"/> is taken after each completed
    /// document — the per-page render cadence of FS-12 §6 item 4. This is what gives §10.5 its
    /// teeth: a stdout document buffered in memory is only *counted* against the memory cap if
    /// something samples memory while the buffer is growing.
    /// </param>
    public PartialOutputScope(ResourceGovernor? governor)
        : this(governor, TransientLockRetry.Default)
    {
    }

    /// <summary>Creates a scope whose refused renames and deletes are retried on a chosen schedule.</summary>
    /// <param name="governor">The run's governor, or <see langword="null"/>.</param>
    /// <param name="retry">The FS-12 §10 retry the scope's file operations run through.</param>
    /// <param name="ask">Who answers the scope's questions about names; the file system when omitted.</param>
    internal PartialOutputScope(
        ResourceGovernor? governor, TransientLockRetry retry, FileSystemQuestions? ask = null)
    {
        ArgumentNullException.ThrowIfNull(retry);

        _governor = governor;
        _retry = retry;
        _ask = ask ?? FileSystemQuestions.Direct;
        _places = new PlaceReader(_ask);
    }

    /// <summary>Whether <see cref="CommitAll"/> has completed for this scope.</summary>
    public bool IsCommitted => _committed;

    /// <summary>
    /// The destination paths of the file-backed documents written into this scope, in write
    /// order, normalised to full paths. Before <see cref="CommitAll"/> none of them exists yet.
    /// </summary>
    public IReadOnlyList<string> FinalPaths => [.. _documents.Select(static document => document.FinalPath)];

    /// <summary>
    /// The temp path FS-12 §10.1 assigns to an output: its full final path plus
    /// <see cref="PartialSuffix"/>, which keeps the temp file in the destination directory
    /// (the same volume, so the commit rename is a rename and not a copy).
    /// </summary>
    /// <param name="finalPath">The output's destination path, absolute or relative.</param>
    /// <returns>The temp path.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="finalPath"/> is null, empty, whitespace, not a valid path, or already
    /// carries <see cref="PartialSuffix"/>.
    /// </exception>
    public static string PartialPathFor(string finalPath) => Resolve(finalPath).Partial;

    /// <summary>
    /// The output the operating system refused, and the exception it refused with; null while every
    /// write has gone through.
    /// </summary>
    /// <remarks>
    /// The exception itself still propagates unchanged. This is what lets
    /// <see cref="OutputProtocol"/> tell "the place named by -o cannot be written", which the user
    /// can mend, from an I/O failure anywhere else in the run, which is a bug (FS-12 §10).
    /// <c>Replaced</c> counts the older files a set had already taken the place of when one of its
    /// renames was refused. They are gone, and the message must not say otherwise.
    /// </remarks>
    internal (string? Path, Exception Cause, int Replaced)? RefusedWrite { get; private set; }

    /// <summary>
    /// Names a file no output of this run may replace: the input workbook, or a file the host writes
    /// itself once the run is over (FS-10 §2, "A run never writes over its input").
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="what">What it is, as the refusal calls it: "the input workbook itself".</param>
    /// <exception cref="ArgumentException">Either argument is null or blank.</exception>
    /// <remarks>
    /// Asked per output and not of the destination, because the names of a page set are known only
    /// once the workbook has been paginated. The set is promoted whole or not at all (item 2), so a
    /// refusal on its last page leaves the directory as it was. Asked again by <see cref="CommitAll"/>
    /// immediately before each rename.
    /// </remarks>
    public void Reserve(string path, string what)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(what);

        _reserved.Add(new ReservedFile(path, what, _places.Read(path)));
    }

    /// <summary>
    /// Writes one output document to its temp file (FS-12 §10.1–§10.2). Any leftover temp file
    /// from a crashed prior run is deleted first; the stream is flushed to disk before this
    /// returns; the destination path is untouched until <see cref="CommitAll"/>.
    /// </summary>
    /// <param name="finalPath">Where the document belongs once the whole set succeeds. Its directory must exist.</param>
    /// <param name="writeDocument">Writes the complete document to the supplied stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writeDocument"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="finalPath"/> is not a usable output path (see
    /// <see cref="PartialPathFor(string)"/>).
    /// </exception>
    /// <exception cref="ReservedOutputPathException">
    /// The path is a file this run must keep (<see cref="Reserve"/>), or one this scope already writes.
    /// </exception>
    /// <exception cref="InvalidOperationException">The scope is already committed.</exception>
    /// <exception cref="ObjectDisposedException">The scope has been disposed.</exception>
    /// <exception cref="IOException">The temp file could not be created, written or closed.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A leftover temp file could not be deleted — it is held open by another process, it is
    /// read-only, or the path is a directory — or the temp file could not be opened for writing.
    /// The delete is retried first (see <see cref="CommitAll"/>'s remarks).
    /// </exception>
    /// <exception cref="ResourceLimitException">A governor checkpoint refused the run (§7, §8).</exception>
    /// <exception cref="OperationCanceledException">A governor checkpoint observed cancellation (§9).</exception>
    public void Write(string finalPath, Action<Stream> writeDocument)
    {
        ArgumentNullException.ThrowIfNull(writeDocument);
        WriteFile(finalPath, writeDocument);
    }

    /// <summary>
    /// Writes one output document that stands in memory whole, as <see cref="Write"/> does, and
    /// takes a governor checkpoint (FS-12 §6) between its parts as well as behind it.
    /// </summary>
    /// <param name="finalPath">Where the document belongs once the whole set succeeds. Its directory must exist.</param>
    /// <param name="document">The document.</param>
    /// <inheritdoc cref="Write" path="/exception"/>
    public void WriteWhole(string finalPath, ReadOnlyMemory<byte> document) =>
        WriteFile(finalPath, stream =>
        {
            for (int at = 0; at < document.Length; at += CheckpointBytes)
            {
                if (at > 0)
                {
                    // Stored, and not only handed to the operating system: else the flush at the end would do all
                    // the waiting in one go.
                    stream.Flush(flushToDisk: true);
                    _governor?.Checkpoint(PipelineStage.Render);
                }

                stream.Write(document.Span.Slice(at, Math.Min(CheckpointBytes, document.Length - at)));
            }
        });

    private void WriteFile(string finalPath, Action<FileStream> writeDocument)
    {
        (string final, string partial) = Resolve(finalPath);
        EnsureWritable();

        // Two writers would share one temp file. A refusal and not a wiring fault: the names of a page
        // set come from the workbook, so only here is it seen that --emit-ir names one of its pages.
        if (_documents.Exists(document => string.Equals(document.FinalPath, final, PathComparison)))
        {
            throw new ReservedOutputPathException(
                Path.GetFileName(final), ReservedOutputPathException.AnotherOutput);
        }

        // The temp name as well as the final one, because the delete below is the other way to lose
        // a file.
        RefuseReserved(_places.Read(final), final);
        FilePlace leftover = _places.Read(final, PartialSuffix);
        RefuseReserved(leftover, final);
        if (leftover.IsThere)
        {
            // Two names of one set can be one file on this volume in a way no comparison of names
            // sees: an accent as one character and as two, on macOS. Their temp names are then one
            // file too, which shows here, before the delete takes the first document's temp file.
            if (leftover.Key is { } key && _documents.Exists(document => document.Temp.Value == key))
            {
                throw new ReservedOutputPathException(
                    Path.GetFileName(final), ReservedOutputPathException.AnotherOutput);
            }

            // Something is about to be deleted, so the files this run must keep are looked for anew.
            LookForReservedAgain();
            RefuseReserved(leftover, final);
        }

        // §10.1: a leftover from a crashed prior run is deleted before writing. Through the
        // retry, because the process most likely to be holding that leftover open is the scanner
        // that watched the crashed run write it. CreateNew rather than Create so that a leftover
        // which survives even the retried delete fails loudly instead of being silently appended
        // to.
        FileStream stream;
        try
        {
            _retry.Run(() => File.Delete(partial));
            stream = new(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (Exception refusal) when (Refused(final, refusal))
        {
            throw;
        }

        try
        {
            // Registered before the body runs: if the body throws half way through a document,
            // the temp file exists and §10.3 has to be able to find it.
            Register(final, partial, stream);
            writeDocument(stream);

            // §10.2: written *and flushed* is the precondition for a rename, so the commit
            // cannot promote a document the operating system has not finished storing.
            stream.Flush(flushToDisk: true);
        }
        catch (Exception failure)
        {
            // Closed here rather than by a `using`, because a `using`'s implicit Dispose also
            // flushes: on a full disk it would throw an IOException *over* the
            // ResourceLimitException the body was unwinding, and the top-level handler would
            // then file the run as an internal error instead of the limit it was. The handle
            // still has to be released — Windows cannot delete an open file — so closing it is
            // best-effort and never displaces the pending exception.
            Refused(final, failure);
            TryDispose(stream);
            throw;
        }

        // On the success path a failure closing the handle *is* this document's failure, so it
        // propagates: the scope stays uncommitted and disposal deletes the temp file.
        try
        {
            stream.Dispose();
        }
        catch (Exception refusal) when (Refused(final, refusal))
        {
            throw;
        }

        _governor?.Checkpoint(PipelineStage.Render);
    }

    /// <summary>
    /// Buffers one output document in memory and emits it to <paramref name="destination"/>
    /// only from <see cref="CommitAll"/> (FS-12 §10.5 — the <c>-o -</c> stdout case, where
    /// there is no temp file to rename because there is no file at all).
    /// </summary>
    /// <param name="destination">The stream the document is emitted to on success. The caller keeps ownership.</param>
    /// <param name="writeDocument">Writes the complete document to the supplied buffer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> or <paramref name="writeDocument"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not writable.</exception>
    /// <exception cref="InvalidOperationException">The scope is already committed.</exception>
    /// <exception cref="ObjectDisposedException">The scope has been disposed.</exception>
    /// <exception cref="ResourceLimitException">A governor checkpoint refused the run — the buffer counts against the memory cap (§7).</exception>
    /// <exception cref="OperationCanceledException">A governor checkpoint observed cancellation (§9).</exception>
    public void WriteBuffered(Stream destination, Action<Stream> writeDocument)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(writeDocument);
        EnsureWritable();

        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream is not writable.", nameof(destination));
        }

        // The buffer is ordinary managed memory, so it is inside the working set FS-12 §7.1
        // samples: the checkpoint below is where a document too large for the cap is refused,
        // and it happens before a single byte has been handed to the destination.
        _buffered.Add(BufferedDocument.Capture(destination, writeDocument));
        _governor?.Checkpoint(PipelineStage.Render);
    }

    /// <summary>
    /// Promotes every document at once (FS-12 §10.2): each temp file is atomically renamed
    /// onto its final path, overwriting whatever was there, and only then are the buffered
    /// documents emitted. Nothing is promoted until every document in the scope is complete,
    /// which is what makes multi-page PNG output all-or-nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scope is already committed.</exception>
    /// <exception cref="ObjectDisposedException">The scope has been disposed.</exception>
    /// <exception cref="IOException">A rename or a buffered emit failed; the destination is rolled back as far as it can be (see remarks).</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// A final path could not be replaced even after the retry — another process still holds it
    /// open, or it is read-only, or it is a directory. Rolled back the same way (see remarks).
    /// </exception>
    /// <remarks>
    /// <para>No file system offers one atomic rename across several files, so a set is looked at
    /// whole first: every temp file is there, no destination is a file this run must keep, and none
    /// refuses to be replaced (<see cref="NativeFile.RefusesReplacement"/>). A set that cannot be
    /// finished therefore ends before its first rename, and an earlier run's files stay as they
    /// were.</para>
    /// <para>A failure after that look is still possible: a program opens page 20 while page 3 is
    /// renamed. A half-promoted set is itself a partial output, so the already-renamed paths are
    /// deleted again on a best-effort basis, the scope stays uncommitted (disposal deletes the
    /// remaining temp files) and the failure is rethrown. The older files those paths had replaced
    /// are gone, and <see cref="RefusedWrite"/> counts them. Bytes already handed to a buffered
    /// document's destination stream cannot be recalled — that stream belongs to the caller. FS-12
    /// OPEN-9.</para>
    /// <para>The run's limits and its cancellation are asked about for the last time immediately before
    /// the first rename. From there on nothing of this run ends it but a refusal of the file system, or
    /// the end of the process (FS-12 §8 item 5).</para>
    /// <para>Each rename — and each rollback delete — is retried while the operating system's
    /// refusal looks like a lock rather than a verdict, because
    /// <c>MoveFileEx</c>/<c>MOVEFILE_REPLACE_EXISTING</c> is refused for as long as any process
    /// holds the <em>destination</em> open without <c>FILE_SHARE_DELETE</c>: a scanner, a sync
    /// client, a viewer with the previous output open. See <see cref="TransientLockRetry"/> for
    /// the schedule, what is not retried, and why a permanent refusal pays the budget before
    /// failing unchanged. FS-12 OPEN-10.</para>
    /// </remarks>
    public void CommitAll() => Promote(null);

    /// <summary><see cref="CommitAll"/>, for a caller that must stand back while files are renamed.</summary>
    /// <param name="beforeFirstRename">
    /// Called once, when everything has been looked at and the next step is the first rename: the
    /// FS-12 §8 item 4 backstop is switched off here, because it would delete the temp files a rename
    /// is about to need, and the older files already replaced would be lost with them. Not called for
    /// a run that also emits to a stream: who reads a stream can stop reading, and only the backstop
    /// ends that wait. Such a run has no set to break, only the one file of <c>--emit-ir</c>.
    /// </param>
    internal void Promote(Action? beforeFirstRename)
    {
        EnsureWritable();

        List<string> promoted = new(_documents.Count);
        int replaced = 0;
        string? current = null;
        try
        {
            // All of them before the first rename, so that a refusal leaves every file as it was. One
            // document needs no such look: its rename happens or it does not.
            if (_documents.Count > 1)
            {
                LookForReservedAgain();
                foreach (PendingDocument document in _documents)
                {
                    _governor?.Checkpoint(PipelineStage.Render);

                    current = document.FinalPath;
                    _retry.Run(() => RequireRename(document));
                }
            }

            if (_documents.Count > 0)
            {
                current = null;
                LookForReservedAgain();
                _governor?.Checkpoint(PipelineStage.Render);
                if (_buffered.Count == 0)
                {
                    beforeFirstRename?.Invoke();
                }

                EnsureWritable();
            }

            foreach (PendingDocument document in _documents)
            {
                current = document.FinalPath;
                bool older = false;
                _retry.Run(() =>
                {
                    FilePlace place = _places.Read(document.FinalPath);
                    older = place.IsThere;
                    RefuseReserved(place, document.FinalPath, replaced);
                    File.Move(document.PartialPath, document.FinalPath, overwrite: true);
                });
                promoted.Add(document.FinalPath);
                replaced += older ? 1 : 0;
            }

            // Last, because a rename can be undone and a write to someone else's stream cannot.
            current = null;
            foreach (BufferedDocument buffered in _buffered)
            {
                buffered.Emit();
            }
        }
        catch (Exception failure)
        {
            Refused(current, failure, replaced, renaming: current is not null);
            foreach (string path in promoted)
            {
                TryDelete(path);
            }

            throw;
        }

        _committed = true;
    }

    /// <summary>
    /// FS-12 §10.3: deletes every temp file the scope still owns. On a committed scope there
    /// is nothing left to delete; on any other — a limit, a cancellation, an internal error —
    /// this is the top-level <see langword="finally"/> that guarantees a truncated document is
    /// never left behind.
    /// </summary>
    /// <remarks>
    /// <para>Deletion is retried (see <see cref="CommitAll"/>'s remarks) and then best-effort. A
    /// disposal that threw would replace the exception the run is already unwinding — losing the
    /// very <see cref="ResourceLimitException"/> the report has to name — and a temp file that
    /// survives is deleted by the next write to the same path anyway (§10.1). The retry is worth
    /// paying here because §10.3's promise is that a truncated document is never left behind, and
    /// FS-12's abort fixtures assert exactly that: no leftover, not "usually no leftover".</para>
    /// <para>The retry budget is per file, so a scope abandoning documents whose temp files are
    /// all held open pays <see cref="TransientLockRetry.DefaultTotalDelay"/> for each of them.
    /// Whether that should instead be one budget for the whole run — §8 item 4 allows the
    /// watchdog ten seconds of grace — is part of FS-12 OPEN-10.</para>
    /// </remarks>
    public void Dispose()
    {
        PendingDocument[] left;
        lock (_documents)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            left = _committed ? [] : [.. _documents];
        }

        foreach (PendingDocument document in left)
        {
            TryDelete(document.PartialPath);
        }
    }

    /// <summary>Puts a temp file that was just created on the list <see cref="Dispose"/> works from.</summary>
    /// <remarks>
    /// Under a lock with it, because the FS-12 §8 item 4 backstop disposes from its own thread. A temp
    /// file created after that belongs to nobody, so it goes at once.
    /// </remarks>
    private void Register(string final, string partial, FileStream stream)
    {
        lock (_documents)
        {
            if (!_disposed)
            {
                _documents.Add(new PendingDocument(
                    final, partial, new Lazy<FileKey?>(() => _ask.KeyOf(partial))));
                return;
            }
        }

        TryDispose(stream);
        TryDelete(partial);
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    /// <summary>
    /// Reads where the files this run must keep are now, and forgets what is known about folders.
    /// </summary>
    /// <remarks>
    /// Done before anything can be lost: once before a set is looked at, once before its first rename,
    /// and before a leftover is deleted. Not once per file, because on a network folder that is several
    /// round trips for every page.
    /// </remarks>
    private void LookForReservedAgain()
    {
        _places.Forget();
        foreach (ReservedFile reserved in _reserved)
        {
            reserved.Now = _places.Read(reserved.Path);
        }
    }

    /// <summary>Refuses to touch a file this run must keep.</summary>
    /// <remarks>
    /// A host asks from the command line, <see cref="Write"/> asks before the temp file is made, and
    /// <see cref="CommitAll"/> asks once more immediately before each rename, which is the only moment
    /// at which the file can still be lost: a way of naming a file that got past the first two ends
    /// there. A reserved file is compared twice, as the file it was when it was reserved and as the one
    /// its path led to when <see cref="LookForReservedAgain"/> last asked, because a program may have
    /// saved it anew in between.
    /// </remarks>
    private void RefuseReserved(FilePlace place, string final, int replaced = 0)
    {
        foreach (ReservedFile reserved in _reserved)
        {
            if (place.Is(reserved.Place) || place.Is(reserved.Now))
            {
                throw new ReservedOutputPathException(Path.GetFileName(final), reserved.What, replaced);
            }
        }
    }

    /// <summary>Fails as the rename of a document would, when it is already certain that it would.</summary>
    private void RequireRename(PendingDocument document)
    {
        FilePlace place = _places.Read(document.FinalPath);
        RefuseReserved(place, document.FinalPath);

        if (!_ask.Exists(document.PartialPath))
        {
            throw new FileNotFoundException(null, document.PartialPath);
        }

        // Nothing there needs no leave to be replaced.
        if (place.Attributes is { } attributes && _ask.RefusesReplacement(document.FinalPath, attributes))
        {
            throw new UnauthorizedAccessException($"Access to the path '{document.FinalPath}' is denied.");
        }
    }

    /// <summary>Records a write the operating system refused, and says whether this was one.</summary>
    /// <remarks>
    /// A missing file is one only while renaming: the file is then this scope's own temp file, and
    /// what takes it is a second run writing the same output, whose first act is to delete a leftover
    /// of that name (§10.1). While a document is being written a missing file is some other file, and
    /// a fault of the engine.
    /// </remarks>
    private bool Refused(string? path, Exception failure, int replaced = 0, bool renaming = false)
    {
        if (failure is not (IOException or UnauthorizedAccessException)
            || (failure is FileNotFoundException && !renaming))
        {
            return false;
        }

        RefusedWrite = (path, failure, replaced);
        return true;
    }

    private static (string Final, string Partial) Resolve(string finalPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(finalPath);

        string full;
        try
        {
            full = Path.GetFullPath(finalPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException($"'{finalPath}' is not a usable output path.", nameof(finalPath), exception);
        }

        // Under PathComparison, because on a case-insensitive volume 'out.RENDLIO-PARTIAL' and
        // the suffix this scope generates are the same file: an output named for the temp suffix
        // would make one document's final path another document's leftover, and §10.1's
        // pre-write delete would then eat it.
        if (full.EndsWith(PartialSuffix, PathComparison))
        {
            throw new ArgumentException(
                $"An output path may not end in '{PartialSuffix}' — that suffix is reserved for the FS-12 §10 temp files.",
                nameof(finalPath));
        }

        return (full, full + PartialSuffix);
    }

    private void TryDelete(string path)
    {
        try
        {
            _retry.Run(() => File.Delete(path));
        }
        catch (IOException)
        {
            // Best-effort, per Dispose's remarks — and only after the retry has had its turn,
            // because a rollback that gives up on the first refusal leaves the half-promoted set
            // §10.3 exists to prevent.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }

    // Releases a temp file's handle while another exception is unwinding. Same reasoning as
    // TryDelete: the pending exception is the one the run has to report, so a second failure
    // here is absorbed rather than allowed to replace it. Disposal flushes, which is why this
    // can fail at all.
    private static void TryDispose(FileStream stream)
    {
        try
        {
            stream.Dispose();
        }
        catch (IOException)
        {
            // Absorbed; the handle leaks until the process exits and the temp file's deletion
            // then also fails best-effort, which §10.1's pre-write delete recovers from.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }

    private void EnsureWritable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_committed)
        {
            throw new InvalidOperationException(
                "This output scope is already committed; start a new scope for a new conversion.");
        }
    }

    /// <summary>A file no output may replace, and where it was when it was named.</summary>
    private sealed class ReservedFile(string path, string what, FilePlace place)
    {
        internal string Path { get; } = path;

        internal string What { get; } = what;

        internal FilePlace Place { get; } = place;

        /// <summary>Where it was when it was last looked for.</summary>
        internal FilePlace Now { get; set; } = place;
    }

    /// <summary>
    /// One document written to a temp file and awaiting promotion. <c>Temp</c> is that file's key,
    /// asked for when a later name of the set turns out to exist already, and not before.
    /// </summary>
    private sealed record PendingDocument(string FinalPath, string PartialPath, Lazy<FileKey?> Temp);

    /// <summary>One document held in memory for a destination stream (FS-12 §10.5).</summary>
    private sealed record BufferedDocument(Stream Destination, byte[] Bytes, int Length)
    {
        internal static BufferedDocument Capture(Stream destination, Action<Stream> writeDocument)
        {
            using MemoryStream buffer = new();
            writeDocument(buffer);

            // GetBuffer rather than ToArray: ToArray would double the peak for a document that
            // is already being held whole in memory, and the stream is dead after this method,
            // so nothing else can observe the slack past Length.
            return new BufferedDocument(destination, buffer.GetBuffer(), (int)buffer.Length);
        }

        internal void Emit()
        {
            Destination.Write(Bytes, 0, Length);
            Destination.Flush();
        }
    }
}
