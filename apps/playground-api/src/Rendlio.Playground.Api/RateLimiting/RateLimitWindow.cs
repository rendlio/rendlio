using System.Globalization;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>The two fixed windows FS-16 §8.2 counts in.</summary>
internal enum RateLimitWindowKind
{
    /// <summary>The hour window — <c>PLAY_RATE_PER_HOUR</c>, 10 by default.</summary>
    Hour,

    /// <summary>The UTC-day window — <c>PLAY_RATE_PER_DAY</c>, 30 by default.</summary>
    Day,
}

/// <summary>
/// One fixed window: which kind it is, when it ends, and the row key its counter lives under.
/// </summary>
/// <remarks>
/// <para><b>Fixed, not sliding.</b> FS-16 §8.2 says "fixed-window counters", so the hour window is
/// the wall-clock hour and the day window is the UTC calendar day. Both therefore reset on a
/// boundary rather than on the caller's first request, which is what makes a counter a single
/// table row two replicas can agree on without holding any history.</para>
/// <para><b>UTC throughout.</b> The day window is the UTC day because §8.2's key salt is "the UTC
/// date"; a local day would put the salt and the window on different calendars for most of the
/// world, so a counter would outlive its own key. Nothing here ever reads a local clock.</para>
/// <para><b>An offset instant is converted, not trusted.</b> <see cref="Hour"/> and <see cref="Day"/>
/// read the calendar components of what they are given, and those are offset-local — so a
/// <see cref="DateTimeOffset"/> at <c>+03:00</c> would otherwise be filed under the hour its own
/// zone names rather than the hour it happened in. Both callers already normalise; converting here
/// as well is what makes that a property of the window rather than of both call sites.</para>
/// </remarks>
internal readonly record struct RateLimitWindow
{
    /// <summary>The <c>RowKey</c> prefix of an hour counter.</summary>
    private const string HourPrefix = "h-";

    /// <summary>The <c>RowKey</c> prefix of a day counter.</summary>
    private const string DayPrefix = "d-";

    private RateLimitWindow(RateLimitWindowKind kind, DateTimeOffset start, DateTimeOffset end, string rowKey)
    {
        Kind = kind;
        Start = start;
        End = end;
        RowKey = rowKey;
    }

    /// <summary>Which of the two windows this is.</summary>
    internal RateLimitWindowKind Kind { get; }

    /// <summary>The instant the window opened, in UTC. Always on an hour or a day boundary.</summary>
    internal DateTimeOffset Start { get; }

    /// <summary>The instant the window closes, in UTC — exclusive, so it is the next window's start.</summary>
    internal DateTimeOffset End { get; }

    /// <summary>
    /// The counter's <c>RowKey</c>: the window's kind and its start, e.g. <c>h-2026082413</c> or
    /// <c>d-20260824</c>.
    /// </summary>
    /// <remarks>
    /// The window start is IN the key rather than in a column, which is what makes the counter for
    /// a window that has closed a different row rather than a stale value — no expiry check runs at
    /// request time, and a boundary crossing needs no write at all. The date is redundant with the
    /// partition key (both derive from the same UTC date) and is kept anyway: a row nobody can read
    /// the window of is a row an operator cannot reason about during an incident.
    /// </remarks>
    internal string RowKey { get; }

    /// <summary>The wall-clock hour <paramref name="utcNow"/> falls in.</summary>
    /// <param name="utcNow">The current instant. Converted to UTC before the window is taken.</param>
    /// <returns>The hour window.</returns>
    internal static RateLimitWindow Hour(DateTimeOffset utcNow)
    {
        utcNow = utcNow.ToUniversalTime();

        DateTimeOffset start = new(
            utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, 0, 0, TimeSpan.Zero);

        return new RateLimitWindow(
            RateLimitWindowKind.Hour,
            start,
            start.AddHours(1),
            HourPrefix + start.ToString("yyyyMMddHH", CultureInfo.InvariantCulture));
    }

    /// <summary>The UTC calendar day <paramref name="utcNow"/> falls in.</summary>
    /// <param name="utcNow">The current instant. Converted to UTC before the window is taken.</param>
    /// <returns>The day window.</returns>
    internal static RateLimitWindow Day(DateTimeOffset utcNow)
    {
        utcNow = utcNow.ToUniversalTime();

        DateTimeOffset start = new(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, TimeSpan.Zero);

        return new RateLimitWindow(
            RateLimitWindowKind.Day,
            start,
            start.AddDays(1),
            DayPrefix + start.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Whole seconds from <paramref name="utcNow"/> until this window closes — the FS-16 §3.1
    /// <c>Retry-After</c> value.
    /// </summary>
    /// <remarks>
    /// Rounded UP, and never below 1. Rounding down would name an instant the window is still open
    /// at, so a caller obeying the header exactly would be refused a second time; and
    /// <c>Retry-After: 0</c> is a legal delay-seconds value that reads as "retry immediately",
    /// which is the one thing a refused caller must not do.
    /// </remarks>
    /// <param name="utcNow">The current instant, in UTC.</param>
    /// <returns>The delay in seconds, at least 1.</returns>
    internal int RetryAfterSeconds(DateTimeOffset utcNow)
    {
        double seconds = Math.Ceiling((End - utcNow).TotalSeconds);
        return seconds < 1 ? 1 : (int)seconds;
    }
}
