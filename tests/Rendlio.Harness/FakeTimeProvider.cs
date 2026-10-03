namespace Rendlio.Harness;

/// <summary>
/// A monotonic clock the test drives by hand, including the timers scheduled against it — the
/// FS-12 §8 watchdogs are timers, and a watchdog tested against the wall clock is a slow, flaky
/// test. <c>Microsoft.Extensions.TimeProvider.Testing</c> would do this, but adding a package
/// needs an ADR (FS-00 §5) and this is fifty lines.
/// </summary>
/// <remarks>
/// Compiled into each test project that needs it rather than referenced, for the reason
/// <c>Rendlio.Ooxml.Tests</c> gives for <c>HostileFileFactory</c>: that project multi-targets
/// net8.0 alongside net10.0, so a <c>ProjectReference</c> to this net10.0 harness cannot resolve
/// for its net8.0 leg. One copy of the source is the point — the governor's deadline and the
/// engine's backstop have to be driven by the same clock semantics or the pair proves nothing.
/// </remarks>
internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private long _timestamp;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_timestamp);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(callback, state, this, dueTime);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    internal void Advance(TimeSpan amount)
    {
        _timestamp += amount.Ticks;

        FakeTimer[] snapshot;
        lock (_timers)
        {
            snapshot = [.. _timers];
        }

        foreach (FakeTimer timer in snapshot)
        {
            timer.FireIfDue(_timestamp);
        }
    }

    private sealed class FakeTimer(TimerCallback callback, object? state, FakeTimeProvider time, TimeSpan dueTime)
        : ITimer
    {
        private long _dueAt = DueAt(time.GetTimestamp(), dueTime);
        private bool _fired;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            // Why: a reschedule is measured from now, not from the due time it replaces. Adding to
            // the old _dueAt would push an unfired timer one dueTime past its previous deadline,
            // and from the long.MaxValue "never" sentinel it would overflow negative — leaving the
            // timer permanently due instead of due in dueTime.
            _dueAt = DueAt(time.GetTimestamp(), dueTime);
            return true;
        }

        public void Dispose() => _fired = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        internal void FireIfDue(long timestamp)
        {
            if (_fired || timestamp < _dueAt)
            {
                return;
            }

            _fired = true;
            callback(state);
        }

        /// <summary>
        /// The timestamp at which a timer scheduled <paramref name="dueTime"/> from
        /// <paramref name="now"/> becomes due, where <see cref="long.MaxValue"/> means never.
        /// Total by construction: a due time far enough out to overflow the tick count saturates
        /// to never rather than wrapping negative and reading as already due.
        /// </summary>
        private static long DueAt(long now, TimeSpan dueTime) =>
            dueTime == Timeout.InfiniteTimeSpan || dueTime.Ticks > long.MaxValue - now
                ? long.MaxValue
                : now + dueTime.Ticks;
    }
}
