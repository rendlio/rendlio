using System.Globalization;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The two FS-16 §8.2 windows: where they start, where they end, and the <c>Retry-After</c> they
/// produce.
/// </summary>
/// <remarks>
/// Fixed windows on wall-clock boundaries, so the arithmetic is worth pinning at the boundaries
/// themselves — the first second of an hour, the last second of a UTC day, and the day the clocks
/// would move in a zone this code deliberately never reads.
/// </remarks>
public sealed class RateLimitWindowTests
{
    [Fact]
    public void The_hour_window_is_the_wall_clock_hour()
    {
        var window = RateLimitWindow.Hour(At("2026-08-24T13:20:31.5Z"));

        window.Kind.ShouldBe(RateLimitWindowKind.Hour);
        window.Start.ShouldBe(At("2026-08-24T13:00:00Z"));
        window.End.ShouldBe(At("2026-08-24T14:00:00Z"));
        window.RowKey.ShouldBe("h-2026082413");
    }

    [Fact]
    public void The_day_window_is_the_utc_calendar_day()
    {
        var window = RateLimitWindow.Day(At("2026-08-24T13:20:31.5Z"));

        window.Kind.ShouldBe(RateLimitWindowKind.Day);
        window.Start.ShouldBe(At("2026-08-24T00:00:00Z"));
        window.End.ShouldBe(At("2026-08-25T00:00:00Z"));
        window.RowKey.ShouldBe("d-20260824");
    }

    [Fact]
    public void A_non_utc_instant_is_read_as_the_instant_it_names()
    {
        // The limiter converts before calling, and this is the belt to that braces — so the offset
        // instant goes in AS the offset instant, unconverted, or the belt is never tested. An
        // instant names a moment, so the window it falls in is the UTC one and not the one its own
        // offset would suggest: 2026-08-25T01:30+03:00 is 22:30 on the 24th. Read without
        // converting, the calendar components say 01:00 on the 25th, which is the wrong row twice.
        var eastOfUtc = DateTimeOffset.Parse(
            "2026-08-25T01:30:00+03:00", CultureInfo.InvariantCulture, DateTimeStyles.None);

        eastOfUtc.Offset.ShouldBe(TimeSpan.FromHours(3), "an already-UTC value would prove nothing");

        RateLimitWindow.Day(eastOfUtc).RowKey.ShouldBe("d-20260824");
        RateLimitWindow.Hour(eastOfUtc).RowKey.ShouldBe("h-2026082422");

        // And the window's own boundaries are UTC, not the caller's offset carried through.
        RateLimitWindow.Hour(eastOfUtc).Start.Offset.ShouldBe(TimeSpan.Zero);
        RateLimitWindow.Hour(eastOfUtc).Start.ShouldBe(At("2026-08-24T22:00:00Z"));
        RateLimitWindow.Day(eastOfUtc).End.ShouldBe(At("2026-08-25T00:00:00Z"));
    }

    [Fact]
    public void The_two_windows_have_different_row_keys_and_sort_apart()
    {
        // Both live in one partition, so the prefixes are what keeps them distinct — and keeps a
        // day counter from ever answering for an hour counter.
        DateTimeOffset now = At("2026-08-24T13:20:00Z");

        RateLimitWindow.Hour(now).RowKey.ShouldNotBe(RateLimitWindow.Day(now).RowKey);
        RateLimitWindow.Hour(now).RowKey.ShouldStartWith("h-");
        RateLimitWindow.Day(now).RowKey.ShouldStartWith("d-");
    }

    [Fact]
    public void Consecutive_windows_are_consecutive_rows()
    {
        RateLimitWindow.Hour(At("2026-08-24T13:59:59Z")).RowKey.ShouldBe("h-2026082413");
        RateLimitWindow.Hour(At("2026-08-24T14:00:00Z")).RowKey.ShouldBe("h-2026082414");
        RateLimitWindow.Day(At("2026-08-24T23:59:59Z")).RowKey.ShouldBe("d-20260824");
        RateLimitWindow.Day(At("2026-08-25T00:00:00Z")).RowKey.ShouldBe("d-20260825");
    }

    [Fact]
    public void Retry_after_is_the_whole_seconds_to_the_end_of_the_window()
    {
        RateLimitWindow.Hour(At("2026-08-24T13:00:00Z"))
            .RetryAfterSeconds(At("2026-08-24T13:00:00Z")).ShouldBe(3600);

        RateLimitWindow.Hour(At("2026-08-24T13:59:30Z"))
            .RetryAfterSeconds(At("2026-08-24T13:59:30Z")).ShouldBe(30);

        RateLimitWindow.Day(At("2026-08-24T00:00:00Z"))
            .RetryAfterSeconds(At("2026-08-24T00:00:00Z")).ShouldBe(86400);
    }

    [Fact]
    public void Retry_after_rounds_up_rather_than_down()
    {
        // Rounding down would name an instant the window is still open at, so a caller obeying the
        // header exactly would be refused a second time — and would reasonably conclude the header
        // is not to be trusted.
        RateLimitWindow.Hour(At("2026-08-24T13:59:59.400Z"))
            .RetryAfterSeconds(At("2026-08-24T13:59:59.400Z")).ShouldBe(1);

        RateLimitWindow.Hour(At("2026-08-24T13:58:59.400Z"))
            .RetryAfterSeconds(At("2026-08-24T13:58:59.400Z")).ShouldBe(61);
    }

    [Fact]
    public void Retry_after_is_never_zero_or_negative()
    {
        // Retry-After: 0 is a legal delay-seconds value that reads as "come straight back", which
        // is the one thing a refused caller must not do. The negative case is a clock that moved
        // past the window between the refusal and the header — vanishingly rare, and a header of
        // "-1" would be a protocol error rather than a small mistake.
        var hour = RateLimitWindow.Hour(At("2026-08-24T13:20:00Z"));

        hour.RetryAfterSeconds(At("2026-08-24T14:00:00Z")).ShouldBe(1);
        hour.RetryAfterSeconds(At("2026-08-24T18:00:00Z")).ShouldBe(1);
    }

    private static DateTimeOffset At(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
