namespace Rendlio.Ooxml;

/// <summary>
/// The single enforcement point for the run-scoped limits of FS-12 §6: cancellation, the
/// wall-clock deadline, and the memory soft cap. One instance is created at conversion start
/// and threaded through every stage, so a limit is measured against the whole run rather than
/// against whichever stage happens to notice first.
/// </summary>
/// <remarks>
/// <para>The size-shaped limits (entry counts, string lengths, pixel counts) are not enforced
/// here — they are checked where the quantity is known, against
/// <see cref="Limits"/>. This class owns only what is a function of elapsed time and
/// measured memory.</para>
/// <para>FS-12 §8 item 4 — the watchdog's 10-second grace period, temp-file deletion and
/// process termination — is deliberately absent: it is a process-level backstop that belongs
/// with the engine's top-level handler and its output protocol (§10), not with a library
/// object a host may create several of. It lives in <c>Rendlio.Engine</c>, arms on
/// <see cref="Clock"/> so it measures the same deadline this class does, and is composed by
/// the single handler that already owns the temp files and the report.</para>
/// <para>The §6 cadence a stage keeps is expressed by <see cref="RunStage{T}(PipelineStage,
/// Func{T})"/> (item 1) and <see cref="CheckpointCounter"/> (items 2 and 3); item 4's per-page
/// and per-decode checkpoints are single <see cref="Checkpoint(PipelineStage)"/> calls at the
/// site that knows a page or a decode finished.</para>
/// </remarks>
public sealed class ResourceGovernor : IDisposable
{
    /// <summary>FS-12 §6: nodes between checkpoints inside a guarded XML reader.</summary>
    public const int XmlNodeCheckpointInterval = 10_000;

    /// <summary>FS-12 §6: rows between checkpoints inside worksheet parsing and layout.</summary>
    public const int RowCheckpointInterval = 1_000;

    /// <summary>
    /// FS-12 §6 item 3: entries between checkpoints inside sharedStrings and styles parsing.
    /// </summary>
    /// <remarks>
    /// The same number as <see cref="XmlNodeCheckpointInterval"/> and a separate constant on
    /// purpose: §6 item 3 names two cadences — table entries and XML nodes — that happen to share
    /// a value today. Aliasing one to the other would make moving either one silently move both.
    /// </remarks>
    public const int EntryCheckpointInterval = 10_000;

    /// <summary>FS-12 §7 item 2: fraction of the cap above which a compacting collection is forced.</summary>
    public const double MemoryCollectThreshold = 0.9;

    /// <summary>FS-12 §7 item 2: shortest interval between two forced collections.</summary>
    public static readonly TimeSpan MemoryCollectCooldown = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;
    private readonly Func<long> _sampleMemory;
    private readonly Action _collect;
    private readonly CancellationToken _hostToken;
    private readonly CancellationTokenSource _watchdog;
    private readonly CancellationTokenSource _linked;
    private readonly long _startTimestamp;

    private long _lastCollectTimestamp;
    private bool _collectedOnce;
    private long _trackedNativeBytes;
    private bool _disposed;

    /// <summary>Creates a governor for one conversion.</summary>
    /// <param name="limits">The resolved FS-12 §5 registry for this run.</param>
    /// <param name="hostToken">The caller's cancellation token (FS-12 §9).</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    public ResourceGovernor(ResourceLimits limits, CancellationToken hostToken)
        : this(limits, TimeProvider.System, hostToken)
    {
    }

    /// <summary>Creates a governor whose deadline is measured against a supplied clock.</summary>
    /// <param name="limits">The resolved FS-12 §5 registry for this run.</param>
    /// <param name="timeProvider">
    /// The monotonic time source. <see cref="TimeProvider.System"/> reads the same counter
    /// FS-12 §8 names (<see cref="System.Diagnostics.Stopwatch"/>); a host that virtualises
    /// time passes its own.
    /// </param>
    /// <param name="hostToken">The caller's cancellation token (FS-12 §9).</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="timeProvider"/> is null.</exception>
    public ResourceGovernor(ResourceLimits limits, TimeProvider timeProvider, CancellationToken hostToken)
        : this(limits, timeProvider, SampleWorkingSet, ForceCompactingCollection, hostToken)
    {
    }

    internal ResourceGovernor(
        ResourceLimits limits,
        TimeProvider timeProvider,
        Func<long> sampleMemory,
        Action collect,
        CancellationToken hostToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(sampleMemory);
        ArgumentNullException.ThrowIfNull(collect);

        Limits = limits;
        _time = timeProvider;
        _sampleMemory = sampleMemory;
        _collect = collect;
        _hostToken = hostToken;
        _startTimestamp = timeProvider.GetTimestamp();
        _lastCollectTimestamp = _startTimestamp;

        // FS-12 §8 item 3: the watchdog cancels at the deadline so code between checkpoints
        // still unwinds. Checkpoints keep enforcing the deadline themselves (item 2) because
        // a cancellation and a timeout are different report entries.
        _watchdog = new CancellationTokenSource(limits.Timeout, timeProvider);
        _linked = CancellationTokenSource.CreateLinkedTokenSource(hostToken, _watchdog.Token);
    }

    /// <summary>The registry this run is measured against.</summary>
    public ResourceLimits Limits { get; }

    /// <summary>
    /// The token every stage, guarded reader and native batch boundary observes (FS-12 §9).
    /// Linked: it trips when the host cancels and when the watchdog fires at the deadline.
    /// </summary>
    public CancellationToken Token => _linked.Token;

    /// <summary>Time consumed by the run so far.</summary>
    public TimeSpan Elapsed => _time.GetElapsedTime(_startTimestamp);

    /// <summary>
    /// The monotonic clock this run's deadline is measured on (FS-12 §8 item 1).
    /// </summary>
    /// <remarks>
    /// Exposed for the process-level backstop of §8 item 4, which this class deliberately does
    /// not own (see the type's remarks): a backstop armed on a second clock could disagree with
    /// the deadline it exists to backstop, and the disagreement would only ever show up on a run
    /// that was already stuck.
    /// </remarks>
    public TimeProvider Clock => _time;

    /// <summary>Native bytes currently registered through <see cref="AddTrackedNativeBytes(long)"/>.</summary>
    public long TrackedNativeBytes => Interlocked.Read(ref _trackedNativeBytes);

    /// <summary>
    /// Enforces the run-scoped limits, in the FS-12 §6 order: host cancellation, then the
    /// wall-clock deadline, then memory.
    /// </summary>
    /// <param name="stage">The stage making the call, for the diagnostic trail.</param>
    /// <exception cref="OperationCanceledException">The host cancelled the run (§9, W8111).</exception>
    /// <exception cref="ResourceLimitException">The deadline (§8, W8109) or the memory cap (§7, W8110) was passed.</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    public void Checkpoint(PipelineStage stage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // The host's own token first, and separately from the linked one: a watchdog trip and
        // a host cancellation both cancel Token, but only the latter is W8111. Reading them in
        // this order is how FS-12 §6 (a) and §8 item 2 stay consistent with each other.
        _hostToken.ThrowIfCancellationRequested();

        TimeSpan elapsed = Elapsed;
        if (elapsed >= Limits.Timeout)
        {
            throw ResourceLimitException.Timeout(Limits.Timeout);
        }

        CheckMemory(stage);
    }

    /// <summary>
    /// Runs one pipeline stage between the two checkpoints FS-12 §6 item 1 requires — one on
    /// entry, one on exit.
    /// </summary>
    /// <param name="stage">The stage being run.</param>
    /// <param name="body">The stage's work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (§9, W8111).</exception>
    /// <exception cref="ResourceLimitException">The deadline (§8, W8109) or the memory cap (§7, W8110) was passed.</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    /// <remarks>
    /// A stage that returns early still gets its exit checkpoint, which is the whole reason this
    /// exists rather than two bare <see cref="Checkpoint(PipelineStage)"/> calls around a call
    /// site. A stage that <em>throws</em> deliberately does not: the run is already ending, and a
    /// checkpoint on the way out could only replace the exception the report has to name with a
    /// second one about the same limit.
    /// </remarks>
    public void RunStage(PipelineStage stage, Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        RunStage<object?>(stage, () =>
        {
            body();
            return null;
        });
    }

    /// <summary>
    /// Runs one pipeline stage between the two checkpoints FS-12 §6 item 1 requires, and returns
    /// what the stage produced.
    /// </summary>
    /// <typeparam name="T">The stage's output type.</typeparam>
    /// <param name="stage">The stage being run.</param>
    /// <param name="body">The stage's work.</param>
    /// <returns>Whatever <paramref name="body"/> returned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (§9, W8111).</exception>
    /// <exception cref="ResourceLimitException">The deadline (§8, W8109) or the memory cap (§7, W8110) was passed.</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    /// <remarks>See <see cref="RunStage(PipelineStage, Action)"/> for why a throwing stage takes no exit checkpoint.</remarks>
    public T RunStage<T>(PipelineStage stage, Func<T> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Checkpoint(stage);
        T result = body();
        Checkpoint(stage);
        return result;
    }

    /// <summary>
    /// Registers a native buffer an image decode is about to allocate (FS-12 §7 item 4), and
    /// refuses up front when the cap cannot absorb it. Pass a negative value to release the
    /// registration once the decode's IR op has been emitted.
    /// </summary>
    /// <param name="bytes">Bytes to register, or a negative value to release.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="bytes"/> releases more than is registered, or registers more than a
    /// <see cref="long"/> can count. The count is left as it was.
    /// </exception>
    /// <exception cref="ResourceLimitException">The registration would pass the memory cap (W8110).</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    public void AddTrackedNativeBytes(long bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Subtracted from the cap and not added to the sample: a sum past long.MaxValue wraps to a
        // negative number, and then the larger the request, the surer it was let through.
        if (bytes > 0 && Limits.MaxMemoryBytes is long cap && bytes > cap - _sampleMemory())
        {
            throw new ResourceLimitException(LimitKind.Memory, cap);
        }

        // The whole range is judged before anything is counted, so a refused call changes nothing.
        long registered = Interlocked.Read(ref _trackedNativeBytes);
        while (true)
        {
            if (bytes > long.MaxValue - registered || bytes < -registered)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(bytes),
                    bytes,
                    FormattableString.Invariant($"{registered} bytes are registered; the count cannot move by this many."));
            }

            long seen = Interlocked.CompareExchange(ref _trackedNativeBytes, registered + bytes, registered);
            if (seen == registered)
            {
                break;
            }

            registered = seen;
        }

        if (bytes > 0)
        {
            GC.AddMemoryPressure(bytes);
        }
        else if (bytes < 0)
        {
            GC.RemoveMemoryPressure(-bytes);
        }
    }

    /// <summary>Releases the watchdog timer and the linked token source.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _linked.Dispose();
        _watchdog.Dispose();
    }

    private void CheckMemory(PipelineStage stage)
    {
        _ = stage;
        if (Limits.MaxMemoryBytes is not long cap)
        {
            return;
        }

        long usage = _sampleMemory();
        if (usage <= (long)(MemoryCollectThreshold * cap))
        {
            return;
        }

        // §7 item 2: one blocking compacting Gen2 collection, then re-sample. Rate-limited,
        // because forcing it at every checkpoint would cost more than the cap saves.
        if (!_collectedOnce || _time.GetElapsedTime(_lastCollectTimestamp) >= MemoryCollectCooldown)
        {
            _collect();
            _collectedOnce = true;
            _lastCollectTimestamp = _time.GetTimestamp();
            usage = _sampleMemory();
        }

        if (usage > cap)
        {
            throw new ResourceLimitException(LimitKind.Memory, cap);
        }
    }

    // §7 item 1, settled by measurement (FS-12 OPEN-1, resolved 2026-10-04): the working set is
    // the only candidate with no blind spot. It captures the managed heap and the native
    // Skia/HarfBuzz allocations alike, and — unlike GC.GetGCMemoryInfo().HeapSizeBytes, which
    // reports the last *completed* collection — it is current at the instant a checkpoint reads
    // it. Measured: a live 343 MiB buffer that the working set saw immediately was still 0.1 MiB
    // to HeapSizeBytes. Against the number a cgroup v2 container charges, this errs high by
    // ~21 MiB, which is the safe direction for a cap. Evidence:
    // An internal design note.
    private static long SampleWorkingSet() => Environment.WorkingSet;

    private static void ForceCompactingCollection() =>
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
}
