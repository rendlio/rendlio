using Rendlio.Ooxml;

namespace Rendlio.Engine;

/// <summary>
/// FS-12 §8 item 4 — the process-level backstop behind the cooperative deadline. Items 2 and 3
/// are the governor's: checkpoints enforce the deadline, and the governor's own token is cancelled
/// when it passes so that code between checkpoints still unwinds. Neither reaches a thread parked
/// inside a native call, which is what this exists for: if the pipeline has not unwound within
/// <see cref="Grace"/> of the deadline, the backstop runs on its own thread and ends the process.
/// </summary>
/// <remarks>
/// <para>Deliberately not part of <see cref="ResourceGovernor"/>: terminating the process is not
/// something a library object a host may create several of gets to do. It is composed instead by
/// the single top-level handler of §10, which already owns the temp files to delete and the report
/// to write — the two things §8 item 4 asks for before the exit.</para>
/// <para>The timer comes from <see cref="ResourceGovernor.Clock"/>, so the backstop measures the
/// same deadline the checkpoints do and a test can drive both from one clock. With
/// <see cref="TimeProvider.System"/> that is a thread-pool timer, which is enough for what §8
/// item 4 describes: one pipeline thread stuck in a native call leaves the pool free to run the
/// callback.</para>
/// <para>Firing and disarming race by construction — the pipeline can finish unwinding in the
/// same instant the grace expires. The race is settled once, in one interlocked exchange, so
/// exactly one of the two wins: the backstop either runs whole or not at all, and never half.</para>
/// <para>When the backstop wins, the pipeline waits for it. A thread that was not stuck but slow would
/// otherwise leave this block, write a verdict of its own and end the process, while the backstop is
/// still deleting temp files: some of them stay, and the exit code is not 4.</para>
/// </remarks>
internal sealed class ConversionWatchdog : IDisposable
{
    /// <summary>
    /// FS-12 §8 item 4's grace period: how long after the deadline the pipeline is given to
    /// unwind on its own before the process is ended for it.
    /// </summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The longest delay a timer can express. Timer due times are unsigned milliseconds, which is
    /// also where <see cref="ResourceLimits.MaxTimeoutSeconds"/> comes from — so a run configured
    /// at the largest accepted deadline, plus <see cref="Grace"/>, is past what a timer can hold.
    /// Clamping keeps that configuration from turning the backstop into an argument exception at
    /// conversion start; a deadline 49 days out has no meaningful grace anyway.
    /// </summary>
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private const int Armed = 0;
    private const int Disarmed = 1;
    private const int Fired = 2;

    private readonly ManualResetEventSlim _finished = new();
    private readonly ITimer _timer;
    private int _state;

    private ConversionWatchdog(ResourceGovernor governor, Action onExpiry)
    {
        // Assigning the timer last is not required for correctness — Fire touches only _state
        // and _finished, which are set before any constructor body runs — but the callback
        // genuinely can run before this assignment completes when the delay is already zero.
        _timer = governor.Clock.CreateTimer(
            _ => Fire(onExpiry),
            state: null,
            DelayFrom(governor),
            Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Arms the backstop for a run: <paramref name="onExpiry"/> runs once, on the timer's thread,
    /// if <see cref="Dispose"/> has not been reached by <see cref="Grace"/> past the deadline.
    /// </summary>
    /// <param name="governor">The run's governor — the deadline and the clock both come from it.</param>
    /// <param name="onExpiry">
    /// What §8 item 4 requires: delete the temp outputs, write the report if its destination is
    /// still writable, end the process with exit 4. It must not throw; nothing above it can react.
    /// </param>
    /// <returns>The armed watchdog. Disposing it disarms.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> or <paramref name="onExpiry"/> is null.</exception>
    internal static ConversionWatchdog Arm(ResourceGovernor governor, Action onExpiry)
    {
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(onExpiry);

        return new ConversionWatchdog(governor, onExpiry);
    }

    /// <summary>
    /// Disarms the backstop. Idempotent, and the only way it is meant to end: the pipeline
    /// unwound — cleanly, or through the exception the report will name — or is about to put its
    /// finished files in place (§8 item 5), so there is nothing left to backstop.
    /// </summary>
    /// <remarks>
    /// Does not return from a backstop that has already begun, because that one ends the process. In a
    /// test, where it does not, this returns when the backstop has done everything else.
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref _state, Disarmed, Armed) == Fired)
        {
            _finished.Wait();
        }

        _timer.Dispose();
    }

    // How long from now until Grace past this run's deadline. A conversion whose governor was
    // created before the pipeline reached this point has already spent some of its deadline, so
    // the delay is what remains of it — and a deadline already behind us fires at once, which is
    // what an over-deadline run that is still running means.
    private static TimeSpan DelayFrom(ResourceGovernor governor)
    {
        TimeSpan remaining = governor.Limits.Timeout + Grace - governor.Elapsed;
        if (remaining <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return remaining > MaxDelay ? MaxDelay : remaining;
    }

    private void Fire(Action onExpiry)
    {
        // One exchange decides the race with Dispose: whoever gets Armed out of it owns the
        // outcome. A disarm that lands first turns this into a no-op; a fire that lands first
        // makes Dispose wait for a process that is already going away.
        if (Interlocked.CompareExchange(ref _state, Fired, Armed) != Armed)
        {
            return;
        }

        try
        {
            onExpiry();
        }
        finally
        {
            _finished.Set();
        }
    }
}
