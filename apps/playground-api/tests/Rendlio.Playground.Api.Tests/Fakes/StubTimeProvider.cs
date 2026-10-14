namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// A clock the test sets, so "expiry now+1h" is an equality and not a tolerance.
/// </summary>
/// <remarks>
/// Hand-written rather than <c>Microsoft.Extensions.TimeProvider.Testing</c>: the whole of it is the
/// dozen lines below, and this lane may reference only packages already pinned and already recorded
/// (apps/README.md, "Dependencies").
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

    /// <summary>Moves the clock to <paramref name="now"/> — forwards or, deliberately, back.</summary>
    /// <param name="now">The instant to report from here on.</param>
    internal void Set(DateTimeOffset now) => _now = now;
}
