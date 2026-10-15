using System.Globalization;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// A clock a test moves, so "the eleventh request in one hour" and "the next hour" are assertions
/// rather than a wait.
/// </summary>
/// <remarks>
/// <para>Hand-written rather than <c>Microsoft.Extensions.TimeProvider.Testing</c>: the whole of it
/// is the lines below, and this lane may not add a package without an M1-queue item first
/// (apps/README.md, "Dependencies").</para>
/// <para><see cref="TimeProvider.LocalTimeZone"/> is UTC and never the machine's. FS-16 §8.2's day
/// window is the UTC day, and on a host far enough east or west a local day is a different day for
/// part of every day — a suite that passed only in Europe would be worse than no suite.</para>
/// </remarks>
internal sealed class TestClock : TimeProvider
{
    private DateTimeOffset _utcNow;

    /// <summary>Creates a clock stopped at an ISO-8601 instant.</summary>
    /// <param name="iso8601">The instant, e.g. <c>2026-08-24T13:20:00Z</c>. Parsed as UTC.</param>
    internal TestClock(string iso8601)
    {
        _utcNow = DateTimeOffset.Parse(
            iso8601,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _utcNow;

    /// <summary>Moves the clock to an ISO-8601 instant.</summary>
    /// <param name="iso8601">The instant to report from here on.</param>
    internal void Set(string iso8601) => _utcNow = DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    /// <summary>Moves the clock on by <paramref name="delta"/>.</summary>
    /// <param name="delta">How far to advance. May be negative.</param>
    internal void Advance(TimeSpan delta) => _utcNow += delta;
}
