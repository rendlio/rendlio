namespace Rendlio.Harness;

/// <summary>
/// Self-tests for the hand-rolled clock the FS-12 §8 watchdog tests are driven by. Nothing in the
/// engine calls <see cref="ITimer.Change"/> today — <c>Rendlio.Ooxml.ResourceGovernor</c> hands
/// its timeout to a <see cref="CancellationTokenSource"/>, which only reschedules on
/// <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/> — so these assertions guard the
/// double rather than the engine. That is the point: a double that is silently wrong about
/// rescheduling would mislead the first watchdog test that needs it rather than fail, and
/// <c>Microsoft.Extensions.TimeProvider.Testing</c> was traded away for these fifty lines.
/// </summary>
/// <remarks>
/// Beside the clock rather than inside a consumer, for the reason <c>ZipBuilderTests</c> and
/// <c>DeflateBombTests</c> sit here: the source is compiled into <c>Rendlio.Ooxml.Tests</c> and
/// <c>Rendlio.Engine.Tests</c> too, so self-tests parked in either would be dropped along with
/// that project's <c>Compile Include</c> the day it stops needing the clock — leaving the double
/// live in the other two with nothing asserting it. The cross-project name above is <c>c</c>
/// rather than <c>see cref</c> because this harness deliberately references no engine project.
/// </remarks>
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

    [Fact]
    public void Successive_reschedules_each_measure_from_the_moment_they_are_made()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromMinutes(1),
            Timeout.InfiniteTimeSpan);

        time.Advance(TimeSpan.FromSeconds(10));
        timer.Change(TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan).ShouldBeTrue();

        time.Advance(TimeSpan.FromSeconds(10));
        timer.Change(TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan).ShouldBeTrue();

        // 0:40 was the first reschedule's deadline. Passing it unfired is what proves the second
        // reschedule REPLACED that deadline instead of being folded into it.
        time.Advance(TimeSpan.FromSeconds(20));
        fired.ShouldBe(0);

        // 0:50 — thirty seconds past the second reschedule, made at 0:20.
        time.Advance(TimeSpan.FromSeconds(10));
        fired.ShouldBe(1);
    }

    [Fact]
    public void A_rescheduled_timer_fires_on_the_tick_it_comes_due_and_not_before()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromSeconds(10),
            Timeout.InfiniteTimeSpan);

        timer.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan).ShouldBeTrue();

        // The boundary is inclusive and exact: one tick short is not yet due, the tick itself is.
        // An off-by-one in the due-time arithmetic would shift every watchdog test by a tick.
        time.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));
        fired.ShouldBe(0);
        time.Advance(TimeSpan.FromTicks(1));
        fired.ShouldBe(1);
    }

    [Fact]
    public void A_timer_rescheduled_to_zero_comes_due_at_once_and_fires_on_the_next_advance()
    {
        var time = new FakeTimeProvider();
        int fired = 0;
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.FromMinutes(1),
            Timeout.InfiniteTimeSpan);

        timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan).ShouldBeTrue();

        // Due now, but this clock only fires on a pump: Change schedules, Advance delivers.
        fired.ShouldBe(0);
        time.Advance(TimeSpan.FromTicks(1));
        fired.ShouldBe(1);
    }

    [Fact]
    public void Creating_a_timer_too_far_out_to_count_saturates_to_never_rather_than_wrapping()
    {
        var time = new FakeTimeProvider();
        int fired = 0;

        // The same saturation the reschedule path needs, at the other call site: CreateTimer
        // reads the clock live too, so once now is past zero an unbounded due time overflows
        // there as well.
        time.Advance(TimeSpan.FromTicks(1));
        using ITimer timer = time.CreateTimer(
            _ => fired++,
            state: null,
            TimeSpan.MaxValue,
            Timeout.InfiniteTimeSpan);

        time.Advance(TimeSpan.FromDays(1));
        fired.ShouldBe(0);
    }
}
