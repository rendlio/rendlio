namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Self-tests for the hand-rolled clock the FS-12 §8 watchdog tests are driven by. Nothing in the
/// engine calls <see cref="ITimer.Change"/> today — <see cref="ResourceGovernor"/> hands its
/// timeout to a <see cref="CancellationTokenSource"/>, which only reschedules on
/// <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/> — so these assertions guard the
/// double rather than the engine. That is the point: a double that is silently wrong about
/// rescheduling would mislead the first watchdog test that needs it rather than fail, and
/// <c>Microsoft.Extensions.TimeProvider.Testing</c> was traded away for these fifty lines.
/// </summary>
public sealed class FakeTimeProviderTests
{
    [Fact]
    public void Rescheduling_a_timer_that_has_not_fired_measures_the_new_due_time_from_now()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromMinutes(5),
            Timeout.InfiniteTimeSpan);

        time.Advance(TimeSpan.FromSeconds(30));
        timer.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan).ShouldBeTrue();

        // Due one second from now (0:31), not one second past the 5:00 deadline it replaced.
        fired.ShouldBe(0);
        time.Advance(TimeSpan.FromSeconds(1));
        fired.ShouldBe(1);
    }

    [Fact]
    public void Rescheduling_a_timer_that_was_set_to_never_does_not_make_it_immediately_due()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);

        time.Advance(TimeSpan.FromSeconds(1));
        fired.ShouldBe(0);

        timer.Change(TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan).ShouldBeTrue();

        // The "never" due time is a long.MaxValue sentinel, so adding to it rather than replacing
        // it wraps negative — which reads as a timestamp long past and fires on the next advance.
        time.Advance(TimeSpan.FromSeconds(59));
        fired.ShouldBe(0);
        time.Advance(TimeSpan.FromSeconds(1));
        fired.ShouldBe(1);
    }

    [Fact]
    public void Rescheduling_a_pending_timer_to_never_stops_it_from_firing()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromSeconds(1),
            Timeout.InfiniteTimeSpan);

        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan).ShouldBeTrue();

        time.Advance(TimeSpan.FromDays(1));
        fired.ShouldBe(0);
    }

    [Fact]
    public void A_due_time_too_far_out_to_count_saturates_to_never_rather_than_wrapping()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromSeconds(1),
            Timeout.InfiniteTimeSpan);

        // now + TimeSpan.MaxValue.Ticks overflows once now is past zero. Saturating keeps the
        // sentinel's meaning; wrapping would put the due time in the past and fire at once.
        time.Advance(TimeSpan.FromTicks(1));
        timer.Change(TimeSpan.MaxValue, Timeout.InfiniteTimeSpan).ShouldBeTrue();

        time.Advance(TimeSpan.FromDays(1));
        fired.ShouldBe(0);
    }
}
