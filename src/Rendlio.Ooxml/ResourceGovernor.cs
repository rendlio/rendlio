using System.Globalization;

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
/// object a host may create several of.</para>
/// </remarks>
public sealed class ResourceGovernor : IDisposable
{
    /// <summary>FS-12 §6: nodes between checkpoints inside a guarded XML reader.</summary>
    public const int XmlNodeCheckpointInterval = 10_000;

    /// <summary>FS-12 §6: rows between checkpoints inside worksheet parsing and layout.</summary>
    public const int RowCheckpointInterval = 1_000;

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
            throw new ResourceLimitException(
                LimitKind.Timeout,
                Limits.Timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
        }

        CheckMemory(stage);
    }

    /// <summary>
    /// Registers a native buffer an image decode is about to allocate (FS-12 §7 item 4), and
    /// refuses up front when the cap cannot absorb it. Pass a negative value to release the
    /// registration once the decode's IR op has been emitted.
    /// </summary>
    /// <param name="bytes">Bytes to register, or a negative value to release.</param>
    /// <exception cref="ResourceLimitException">The registration would pass the memory cap (W8110).</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    public void AddTrackedNativeBytes(long bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (bytes > 0 && Limits.MaxMemoryBytes is long cap && _sampleMemory() + bytes > cap)
        {
            throw new ResourceLimitException(LimitKind.Memory, cap);
        }

        Interlocked.Add(ref _trackedNativeBytes, bytes);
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

    // §7 item 1: the working set captures the managed heap and the native Skia/HarfBuzz
    // allocations alike, which the GC heap size alone does not. Final rule is FS-12 OPEN-1.
    // FS-12 §7 spells the API "Environment.WorkingSet64"; the member is Environment.WorkingSet,
    // and the only other route to that number is System.Diagnostics.Process, which FS-12 §13's
    // RENDLIO001 bans outright.
    private static long SampleWorkingSet() => Environment.WorkingSet;

    private static void ForceCompactingCollection() =>
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
}
