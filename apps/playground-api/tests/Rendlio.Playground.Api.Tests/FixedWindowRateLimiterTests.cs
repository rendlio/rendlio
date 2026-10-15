using System.Globalization;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §8.2's two limits, as the limiter enforces them: 10 an hour, 30 a UTC day, both windows
/// fixed, both counters shared by every route, and nothing about the caller written down.
/// </summary>
/// <remarks>
/// Every test here drives the deployed limiter over an in-memory store — the transport is faked and
/// nothing else is, so a limit these tests prove is the limit the service enforces. The clock is
/// stopped and moved by hand: a fixed window's whole behaviour is at its boundaries, and a suite
/// that waited for one would take an hour to run and still not reach the day.
/// </remarks>
public sealed class FixedWindowRateLimiterTests
{
    private const string Address = "203.0.113.7";
    private const string Midday = "2026-08-24T13:20:00Z";

    [Fact]
    public async Task The_default_limits_are_the_ones_fs16_names()
    {
        // Read off the settings rather than restated here: a default that drifted from FS-16 §8.2
        // would otherwise be a change nothing in this suite noticed.
        PlaygroundSettings.DefaultRatePerHour.ShouldBe(10);
        PlaygroundSettings.DefaultRatePerDay.ShouldBe(30);

        (FixedWindowRateLimiter limiter, _, _) = Limiter(Midday);

        for (int i = 1; i <= PlaygroundSettings.DefaultRatePerHour; i++)
        {
            (await limiter.TryAcquireAsync(Address, default)).IsAllowed
                .ShouldBeTrue($"request {i} is inside the hour limit");
        }

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed
            .ShouldBeFalse("the 11th request in one hour is refused");
    }

    [Fact]
    public async Task The_eleventh_request_in_one_hour_is_refused_with_the_seconds_to_the_hour_end()
    {
        // FS-16 §13 fixture play-rate-limit-11th, at the limiter. The HTTP half of the same row is
        // in RateLimitFixtureTests.
        (FixedWindowRateLimiter limiter, _, _) = Limiter("2026-08-24T13:59:00Z");

        await AllowAsync(limiter, 10);

        RateLimitDecision refused = await limiter.TryAcquireAsync(Address, default);

        refused.IsAllowed.ShouldBeFalse();
        refused.Window.ShouldBe(RateLimitWindowKind.Hour);
        refused.RetryAfterSeconds.ShouldBe(60, "13:59:00 is a minute from the end of the 13:00 window");
    }

    [Fact]
    public async Task The_next_hour_is_a_new_window()
    {
        (FixedWindowRateLimiter limiter, _, TestClock clock) = Limiter(Midday);

        await AllowAsync(limiter, 10);
        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();

        clock.Set("2026-08-24T14:00:00Z");

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed
            .ShouldBeTrue("a fixed window resets on the boundary, not on the caller's first request");
    }

    [Fact]
    public async Task The_day_limit_binds_across_hours()
    {
        // Three full hours is thirty requests, which is the whole day. The point of the test is the
        // fourth hour: the hour window has room and the caller still gets nothing.
        (FixedWindowRateLimiter limiter, _, TestClock clock) = Limiter("2026-08-24T09:00:00Z");

        foreach (string hour in new[] { "2026-08-24T09:00:00Z", "2026-08-24T10:00:00Z", "2026-08-24T11:00:00Z" })
        {
            clock.Set(hour);
            await AllowAsync(limiter, 10);
        }

        clock.Set("2026-08-24T12:00:00Z");
        RateLimitDecision refused = await limiter.TryAcquireAsync(Address, default);

        refused.IsAllowed.ShouldBeFalse();
        refused.Window.ShouldBe(RateLimitWindowKind.Day);
        refused.RetryAfterSeconds.ShouldBe(12 * 3600, "the UTC day ends twelve hours after noon");
    }

    [Fact]
    public async Task The_next_utc_day_is_a_new_window_for_both_limits()
    {
        (FixedWindowRateLimiter limiter, _, TestClock clock) = Limiter("2026-08-24T21:00:00Z");

        foreach (string hour in new[] { "2026-08-24T21:00:00Z", "2026-08-24T22:00:00Z", "2026-08-24T23:00:00Z" })
        {
            clock.Set(hour);
            await AllowAsync(limiter, 10);
        }

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();

        clock.Set("2026-08-25T00:00:00Z");

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_refused_request_costs_the_caller_nothing()
    {
        // Otherwise ten refusals inside one hour would spend a third of the day's allowance on
        // requests that were never served — and a caller who was merely too fast for one hour would
        // be locked out until midnight.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter(Midday);

        await AllowAsync(limiter, 10);
        for (int i = 0; i < 5; i++)
        {
            (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();
        }

        store.CountAt(PartitionKey(clock), "d-20260824").ShouldBe(10, "the day counted the ten served requests");

        clock.Set("2026-08-24T14:00:00Z");

        // Twenty left in the day, and the next hour is untouched.
        await AllowAsync(limiter, 10);
        store.CountAt(PartitionKey(clock), "d-20260824").ShouldBe(20);
    }

    [Fact]
    public async Task Two_callers_have_two_quotas()
    {
        (FixedWindowRateLimiter limiter, _, _) = Limiter(Midday);

        await AllowAsync(limiter, 10);
        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();

        (await limiter.TryAcquireAsync("198.51.100.4", default)).IsAllowed
            .ShouldBeTrue("the limit is per caller; one caller's exhaustion is not another's");
    }

    [Fact]
    public async Task The_served_path_is_two_reads_and_two_writes()
    {
        // The design claim behind handing the already-read rows to the increments. A regression to
        // read-then-read-again would double the round trips on every request the service serves,
        // and nothing else in this suite would notice.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, _) = Limiter(Midday);

        await AllowAsync(limiter, 1);

        store.Operations.ShouldBe(4);
    }

    [Fact]
    public async Task A_refusal_writes_nothing_at_all()
    {
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, _) = Limiter(Midday);

        await AllowAsync(limiter, 10);
        int beforeRefusal = store.Operations;

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();

        // One read of the day row, one of the hour row, and then the refusal — no write.
        (store.Operations - beforeRefusal).ShouldBe(2);
    }

    [Fact]
    public async Task A_lost_conditional_write_is_retried_rather_than_dropped()
    {
        // The multi-replica case made deterministic: the store rejects the next two writes exactly
        // as the service rejects a stale ETag, and the request must still be counted once.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter(Midday);

        await AllowAsync(limiter, 1);
        store.ConflictsToInject = 2;

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeTrue();

        store.CountAt(PartitionKey(clock), "h-2026082413").ShouldBe(2, "counted once, not twice and not zero");
    }

    [Fact]
    public async Task Concurrent_requests_converge_on_the_limit()
    {
        // What "multi-replica safe" means in one assertion: fifty callers arrive at once against a
        // limit of ten, and exactly ten are served. A limiter whose increment was a read followed by
        // an unconditional write would let far more through, and would do it only under load.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter(Midday);

        RateLimitDecision[] decisions = await Task.WhenAll(
            Enumerable.Range(0, 50).Select(_ => Task.Run(() => limiter.TryAcquireAsync(Address, default))));

        decisions.Count(decision => decision.IsAllowed).ShouldBe(10);
        store.CountAt(PartitionKey(clock), "h-2026082413").ShouldBe(10);
        store.CountAt(PartitionKey(clock), "d-20260824").ShouldBe(10);
    }

    [Fact]
    public async Task Concurrent_requests_inside_the_limit_are_all_counted()
    {
        // The other half of the same property: contention must not lose an increment either. Ten
        // concurrent requests against a limit of ten leave the counter at exactly ten.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter(Midday);

        RateLimitDecision[] decisions = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(_ => Task.Run(() => limiter.TryAcquireAsync(Address, default))));

        decisions.ShouldAllBe(decision => decision.IsAllowed);
        store.CountAt(PartitionKey(clock), "h-2026082413").ShouldBe(10);
    }

    [Fact]
    public async Task An_unreachable_table_allows_the_request_and_says_so()
    {
        // FS-16 §8.1 makes Cloudflare's rule the authoritative layer and §8.2 puts this behind it,
        // so the inner layer failing must not close the product — but it must be loud, because a
        // limiter that has silently stopped limiting is the thing an operator needs told.
        var store = new InMemoryRateLimitCounterStore { Unreachable = true };
        var logger = new RecordingLogger<FixedWindowRateLimiter>();
        var limiter = new FixedWindowRateLimiter(store, new TestClock(Midday), logger, 10, 30);

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeTrue();

        logger.All.ShouldContain("Warning", Case.Sensitive);
        logger.All.ShouldContain("rate-limit table", Case.Insensitive);
        store.Rows.ShouldBeEmpty("a table that cannot be read cannot have been written either");
    }

    [Fact]
    public async Task Nothing_the_limiter_stores_names_the_caller()
    {
        // FS-16 §8.2: "only counts stored, never raw IPs". Read off every key and every column of
        // every row the limiter actually wrote, rather than off the shape it was meant to write.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, _) = Limiter(Midday);

        await AllowAsync(limiter, 3);
        (await limiter.TryAcquireAsync("2001:db8::dead:beef", default)).IsAllowed.ShouldBeTrue();

        store.Rows.ShouldNotBeEmpty();
        foreach (KeyValuePair<(string PartitionKey, string RowKey), InMemoryRateLimitCounterStore.Row> row in store.Rows)
        {
            string written = string.Join(
                '|',
                row.Key.PartitionKey,
                row.Key.RowKey,
                row.Value.Count,
                row.Value.PurgeAfter.ToString("O"));

            written.ShouldNotContain(Address, Case.Insensitive);
            written.ShouldNotContain("2001:db8", Case.Insensitive);

            // And the columns are the two FS-16 §8.2 allows: a count, and when the row may go.
            row.Value.Count.ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public async Task No_log_line_names_the_caller_or_its_digest()
    {
        // A pseudonym that appears in the log has left the table it was scoped to, so neither the
        // address nor its hash may be written — and a refusal is exactly the line somebody would
        // reach for one to put in.
        var logger = new RecordingLogger<FixedWindowRateLimiter>();
        var store = new InMemoryRateLimitCounterStore();
        var clock = new TestClock(Midday);
        var limiter = new FixedWindowRateLimiter(store, clock, logger, 10, 30);

        await AllowAsync(limiter, 10);
        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();

        logger.All.ShouldContain("rate limit refused", Case.Insensitive);
        logger.All.ShouldNotContain(Address, Case.Insensitive);
        logger.All.ShouldNotContain(
            RateLimitKey.Compute(Address, RateLimitWindow.Day(clock.GetUtcNow())),
            Case.Insensitive);
    }

    [Fact]
    public async Task Configured_limits_replace_the_defaults()
    {
        var limiter = new FixedWindowRateLimiter(
            new InMemoryRateLimitCounterStore(),
            new TestClock(Midday),
            new RecordingLogger<FixedWindowRateLimiter>(),
            perHour: 2,
            perDay: 3);

        await AllowAsync(limiter, 2);
        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeFalse();
    }

    [Fact]
    public void The_limiter_refuses_a_null_dependency_or_a_limit_that_is_not_positive()
    {
        var store = new InMemoryRateLimitCounterStore();
        var clock = new TestClock(Midday);
        var logger = new RecordingLogger<FixedWindowRateLimiter>();

        Should.Throw<ArgumentNullException>(() => new FixedWindowRateLimiter(null!, clock, logger, 10, 30));
        Should.Throw<ArgumentNullException>(() => new FixedWindowRateLimiter(store, null!, logger, 10, 30));
        Should.Throw<ArgumentNullException>(() => new FixedWindowRateLimiter(store, clock, null!, 10, 30));
        Should.Throw<ArgumentOutOfRangeException>(() => new FixedWindowRateLimiter(store, clock, logger, 0, 30));
        Should.Throw<ArgumentOutOfRangeException>(() => new FixedWindowRateLimiter(store, clock, logger, 10, -1));
    }

    [Fact]
    public async Task A_blank_address_is_a_programming_error()
    {
        (FixedWindowRateLimiter limiter, _, _) = Limiter(Midday);

        await Should.ThrowAsync<ArgumentException>(() => limiter.TryAcquireAsync(" ", default));
    }

    [Fact]
    public void The_retention_is_the_forty_eight_hours_fs16_names()
    {
        FixedWindowRateLimiter.Retention.ShouldBe(TimeSpan.FromHours(48));
    }

    [Fact]
    public async Task A_row_is_written_with_a_purge_instant_forty_eight_hours_after_its_window_opened()
    {
        // Measured from the WINDOW's start rather than from the write, so a row's retention does not
        // depend on when inside the window its first request happened to arrive.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter("2026-08-24T13:59:00Z");

        await AllowAsync(limiter, 1);

        string partitionKey = PartitionKey(clock);
        store.Rows[(partitionKey, "h-2026082413")].PurgeAfter.ShouldBe(At("2026-08-26T13:00:00Z"));
        store.Rows[(partitionKey, "d-20260824")].PurgeAfter.ShouldBe(At("2026-08-26T00:00:00Z"));
    }

    [Fact]
    public async Task An_increment_leaves_the_purge_instant_alone()
    {
        // A write that also rewrote purgeAfter would slide the row's retention forward on every
        // request, which is how a fixed window quietly becomes a sliding one.
        (FixedWindowRateLimiter limiter, InMemoryRateLimitCounterStore store, TestClock clock) = Limiter("2026-08-24T13:00:00Z");

        await AllowAsync(limiter, 1);
        DateTimeOffset first = store.Rows[(PartitionKey(clock), "h-2026082413")].PurgeAfter;

        clock.Set("2026-08-24T13:45:00Z");
        await AllowAsync(limiter, 1);

        store.Rows[(PartitionKey(clock), "h-2026082413")].PurgeAfter.ShouldBe(first);
    }

    private static (FixedWindowRateLimiter Limiter, InMemoryRateLimitCounterStore Store, TestClock Clock) Limiter(
        string utcNow)
    {
        var store = new InMemoryRateLimitCounterStore();
        var clock = new TestClock(utcNow);

        return (
            new FixedWindowRateLimiter(
                store,
                clock,
                new RecordingLogger<FixedWindowRateLimiter>(),
                PlaygroundSettings.DefaultRatePerHour,
                PlaygroundSettings.DefaultRatePerDay),
            store,
            clock);
    }

    private static async Task AllowAsync(FixedWindowRateLimiter limiter, int count)
    {
        for (int i = 0; i < count; i++)
        {
            (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeTrue();
        }
    }

    private static string PartitionKey(TestClock clock) =>
        RateLimitKey.Compute(Address, RateLimitWindow.Day(clock.GetUtcNow()));

    private static DateTimeOffset At(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
