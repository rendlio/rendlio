namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// A clock the test sets, so "this blob is 61 minutes old" is an arrangement rather than a wait.
/// </summary>
/// <remarks>
/// <para>The blobs are real and their <c>LastModified</c> is the emulator's, so age is expressed by
/// moving the job's clock forward instead of by sleeping for an hour: a blob written at <c>T</c>
/// and swept with the clock reading <c>T + 61 min</c> is exactly the FS-16 §13 row's subject.</para>
/// <para>Hand-written rather than <c>Microsoft.Extensions.TimeProvider.Testing</c>: the whole of it
/// is the lines below, and a new package is an M1-queue item first (apps/README.md,
/// "Dependencies"). The other Lane B suite carries the same twelve lines for the same reason.</para>
/// </remarks>
internal sealed class StubTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    /// <summary>Creates a clock reading <paramref name="now"/>.</summary>
    /// <param name="now">The instant to report until it is changed.</param>
    internal StubTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Moves the clock to <paramref name="now"/>.</summary>
    /// <param name="now">The instant to report from here on.</param>
    internal void Set(DateTimeOffset now) => _now = now;

    /// <summary>Moves the clock on by <paramref name="minutes"/>.</summary>
    /// <param name="minutes">How far to advance.</param>
    internal void AdvanceMinutes(double minutes) => _now = _now.AddMinutes(minutes);
}
