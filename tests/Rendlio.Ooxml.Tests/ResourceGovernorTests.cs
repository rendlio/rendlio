using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §6–§9: what a checkpoint enforces, in what order, and which report entry each
/// outcome becomes. The clock and the memory probe are injected, so none of this is timing
/// -dependent — a security guard whose test suite is flaky is a guard nobody trusts.
/// </summary>
public sealed class ResourceGovernorTests
{
    private static ResourceGovernor Governor(
        ResourceLimits limits,
        FakeTimeProvider time,
        Func<long>? memory = null,
        Action? collect = null,
        CancellationToken token = default) =>
        new(limits, time, memory ?? (static () => 0L), collect ?? (static () => { }), token);

    [Fact]
    public void A_checkpoint_inside_the_deadline_does_nothing()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(ResourceLimits.Defaults, time);

        time.Advance(TimeSpan.FromSeconds(299));

        Should.NotThrow(() => governor.Checkpoint(PipelineStage.Parse));
    }

    [Fact]
    public void Passing_the_deadline_is_a_resource_limit_naming_the_timeout()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(2) },
            time);

        time.Advance(TimeSpan.FromSeconds(2));

        ResourceLimitException exception =
            Should.Throw<ResourceLimitException>(() => governor.Checkpoint(PipelineStage.Layout));
        exception.Kind.ShouldBe(LimitKind.Timeout);
        exception.Fault.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        exception.Fault.ExitCode.ShouldBe(4);
        exception.Message.ShouldContain("2-second timeout");
    }

    [Fact]
    public void Host_cancellation_is_reported_as_cancellation_not_as_a_timeout()
    {
        // Both trip Token. FS-12 §9 is W8111 (info) and §8 is W8109 (error), so a checkpoint
        // that could not tell them apart would file the wrong entry every time a host aborts.
        var time = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(2) },
            time,
            token: cancellation.Token);

        cancellation.Cancel();
        time.Advance(TimeSpan.FromSeconds(30));

        Should.Throw<OperationCanceledException>(() => governor.Checkpoint(PipelineStage.Parse));
    }

    [Fact]
    public void The_watchdog_cancels_the_token_at_the_deadline()
    {
        // FS-12 §8 item 3: code between checkpoints still has to unwind.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(2) },
            time);

        governor.Token.IsCancellationRequested.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(2));
        governor.Token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void No_memory_cap_means_no_memory_check()
    {
        var time = new FakeTimeProvider();
        int samples = 0;
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults,
            time,
            memory: () =>
            {
                samples++;
                return long.MaxValue;
            });

        governor.Checkpoint(PipelineStage.Render);

        samples.ShouldBe(0);
    }

    [Fact]
    public void Crossing_ninety_percent_forces_one_collection_and_re_samples()
    {
        var time = new FakeTimeProvider();
        int collections = 0;
        long[] readings = [950, 500];
        int index = 0;
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { MaxMemoryBytes = 1000 },
            time,
            memory: () => readings[Math.Min(index++, readings.Length - 1)],
            collect: () => collections++);

        Should.NotThrow(() => governor.Checkpoint(PipelineStage.Model));

        collections.ShouldBe(1);
    }

    [Fact]
    public void Still_over_the_cap_after_collecting_is_a_resource_limit()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { MaxMemoryBytes = 1000 },
            time,
            memory: static () => 1200);

        ResourceLimitException exception =
            Should.Throw<ResourceLimitException>(() => governor.Checkpoint(PipelineStage.Model));
        exception.Kind.ShouldBe(LimitKind.Memory);
        exception.Fault.Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        exception.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void Collections_are_rate_limited_to_one_every_five_seconds()
    {
        var time = new FakeTimeProvider();
        int collections = 0;
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { MaxMemoryBytes = 1000 },
            time,
            memory: static () => 950,
            collect: () => collections++);

        governor.Checkpoint(PipelineStage.Layout);
        time.Advance(TimeSpan.FromSeconds(1));
        governor.Checkpoint(PipelineStage.Layout);
        collections.ShouldBe(1);

        time.Advance(ResourceGovernor.MemoryCollectCooldown);
        governor.Checkpoint(PipelineStage.Layout);
        collections.ShouldBe(2);
    }

    [Fact]
    public void A_native_buffer_that_would_not_fit_is_refused_before_it_is_allocated()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(
            ResourceLimits.Defaults with { MaxMemoryBytes = 1_000_000 },
            time,
            memory: static () => 900_000);

        Should.Throw<ResourceLimitException>(() => governor.AddTrackedNativeBytes(200_000))
            .Kind.ShouldBe(LimitKind.Memory);
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    [Fact]
    public void A_native_buffer_that_fits_is_tracked_and_released()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(ResourceLimits.Defaults, time);

        governor.AddTrackedNativeBytes(4096);
        governor.TrackedNativeBytes.ShouldBe(4096);

        governor.AddTrackedNativeBytes(-4096);
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    [Fact]
    public void A_disposed_governor_refuses_to_be_used()
    {
        var time = new FakeTimeProvider();
        ResourceGovernor governor = Governor(ResourceLimits.Defaults, time);
        governor.Dispose();
        governor.Dispose();

        Should.Throw<ObjectDisposedException>(() => governor.Checkpoint(PipelineStage.Report));
    }

    [Fact]
    public void The_public_constructor_uses_the_system_clock()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);

        governor.Limits.ShouldBe(ResourceLimits.Defaults);
        governor.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
        Should.NotThrow(() => governor.Checkpoint(PipelineStage.Parse));
    }

    /// <summary>
    /// W8109 is raised from two places — here, cooperatively, and from the top-level handler that
    /// classifies a watchdog cancellation as the timeout that caused it (FS-12 §8 item 2, §10.4).
    /// <see cref="ResourceLimitException.Timeout(TimeSpan)"/> is the single spelling both use, so
    /// its argument is pinned at the site that owns it rather than at each consumer.
    /// </summary>
    /// <param name="milliseconds">The configured deadline.</param>
    /// <param name="expected">The seconds as W8109's template must render them.</param>
    [Theory]
    [InlineData(2000, "2")]
    [InlineData(300_000, "300")]
    [InlineData(500, "0.5")]
    [InlineData(62.5, "0.063")]
    [InlineData(0, "0")]
    public void The_timeout_factory_spells_the_deadline_once_for_every_caller(
        double milliseconds,
        string expected)
    {
        var timeout = TimeSpan.FromMilliseconds(milliseconds);

        var exception = ResourceLimitException.Timeout(timeout);

        exception.Kind.ShouldBe(LimitKind.Timeout);
        exception.Fault.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        exception.Fault.Severity.ShouldBe(WarningSeverity.Error);
        exception.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        exception.Fault.ExitCode.ShouldBe(4);
        exception.Fault.MessageArgs.ShouldBe([expected]);
        SecurityWarnings.Messages
            .Format(exception.Fault.Code, exception.Fault.MessageArgs)
            .ShouldBe($"Conversion exceeded the {expected}-second timeout");
    }

    [Fact]
    public void A_checkpoint_past_the_deadline_raises_exactly_what_the_factory_builds()
    {
        var time = new FakeTimeProvider();
        var timeout = TimeSpan.FromMilliseconds(62.5);
        using ResourceGovernor governor = Governor(ResourceLimits.Defaults with { Timeout = timeout }, time);

        time.Advance(timeout);

        ResourceLimitException thrown =
            Should.Throw<ResourceLimitException>(() => governor.Checkpoint(PipelineStage.Render));
        GuardFault expected = ResourceLimitException.Timeout(timeout).Fault;
        thrown.Fault.Code.ShouldBe(expected.Code);
        thrown.Fault.MessageArgs.ShouldBe(expected.MessageArgs);
        thrown.Message.ShouldContain("0.063-second timeout");
    }

    /// <summary>
    /// The factory formats a <see cref="double"/>, which makes it the one culture-sensitive step
    /// on the §10.4 report path: a deadline that reads "0,063" on a German host is not the
    /// machine-readable value FS-09 §6 promises, and CA1305 is satisfied by
    /// <c>CultureInfo.CurrentCulture</c> just as happily as by the invariant one. de-DE swaps the
    /// decimal separator, tr-TR carries the dotless-i casing rule and ar-SA can select
    /// Arabic-Indic digits.
    /// </summary>
    /// <param name="culture">The ambient culture to format under.</param>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_timeout_factory_spells_the_deadline_the_same_under_any_culture(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var timeout = TimeSpan.FromMilliseconds(62.5);
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Self-check: a host whose ICU data is missing collapses every culture onto the
            // invariant one and would make the assertions below vacuous. This project opts out of
            // InvariantGlobalization (its .csproj says why) precisely so that it is not.
            CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator.ShouldNotBe(".");

            GuardFault fault = ResourceLimitException.Timeout(timeout).Fault;

            fault.MessageArgs.ShouldBe(["0.063"]);
            SecurityWarnings.Messages
                .Format(fault.Code, fault.MessageArgs)
                .ShouldBe("Conversion exceeded the 0.063-second timeout");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}

/// <summary>
/// A monotonic clock the test drives by hand, including the timers scheduled against it — the
/// governor's watchdog is one, and a watchdog tested against the wall clock is a slow, flaky
/// test. <c>Microsoft.Extensions.TimeProvider.Testing</c> would do this, but adding a package
/// needs an ADR (FS-00 §5) and this is fifty lines.
/// </summary>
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
