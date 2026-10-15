namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// What the FS-16 §3.1 step 3 rate check answered.
/// </summary>
/// <remarks>
/// A refusal names the window that refused as well as the delay, because the two say different
/// things to an operator: an hour refusal is a caller going too fast, a day refusal is a caller who
/// has had their share. Neither the address nor its digest is in here — the ladder gets a decision,
/// not a caller.
/// </remarks>
internal readonly record struct RateLimitDecision
{
    private RateLimitDecision(bool isAllowed, RateLimitWindowKind window, int retryAfterSeconds)
    {
        IsAllowed = isAllowed;
        Window = window;
        RetryAfterSeconds = retryAfterSeconds;
    }

    /// <summary>Whether the request may proceed down the ladder.</summary>
    internal bool IsAllowed { get; }

    /// <summary>
    /// The window that refused. Meaningless when <see cref="IsAllowed"/> — a request that was
    /// allowed was allowed by both.
    /// </summary>
    internal RateLimitWindowKind Window { get; }

    /// <summary>
    /// Whole seconds until the refusing window closes — the FS-16 §3.1 <c>Retry-After</c> value.
    /// Zero when <see cref="IsAllowed"/>.
    /// </summary>
    internal int RetryAfterSeconds { get; }

    /// <summary>The request may proceed, and both windows have counted it.</summary>
    /// <returns>The decision.</returns>
    internal static RateLimitDecision Allowed() => new(true, RateLimitWindowKind.Hour, 0);

    /// <summary>The request is refused, and nothing has counted it.</summary>
    /// <param name="window">Which window is full.</param>
    /// <param name="retryAfterSeconds">Seconds until that window closes; at least 1.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retryAfterSeconds"/> is not positive.</exception>
    internal static RateLimitDecision Refused(RateLimitWindowKind window, int retryAfterSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retryAfterSeconds);
        return new RateLimitDecision(false, window, retryAfterSeconds);
    }
}

/// <summary>
/// The FS-16 §8.2 app-layer rate limit: 10 an hour and 30 a UTC day per caller, conversions and
/// diagnoses combined.
/// </summary>
/// <remarks>
/// <para><b>Defence in depth, not the authoritative layer.</b> FS-16 §8.1 makes Cloudflare's rule
/// authoritative — 10 requests an hour per IP on the two POST routes combined, block one hour — and
/// §8.2 puts this behind it. That ordering decides what this component does when it cannot reach
/// its own storage: it allows the request. The outer layer is still counting, and taking the
/// playground down (and with it the §3.3 gallery the site island falls back to) because a table was
/// briefly unreachable would trade the authoritative protection's backstop for an outage. See
/// <see cref="FixedWindowRateLimiter"/>.</para>
/// <para><b>Why not <c>System.Threading.RateLimiting</c>.</b> The BCL's partitioned limiters — and
/// ASP.NET Core's <c>AddRateLimiter</c> over them — hold their counters in the process. §8.2 says
/// "multi-replica safe", and an ACA app scales to more than one replica, so an in-process counter
/// would multiply the effective limit by the replica count and change it silently on every scale
/// event. The counters have to be somewhere both replicas can see, which is what the
/// <see cref="IRateLimitCounterStore"/> is.</para>
/// </remarks>
internal interface IRateLimiter
{
    /// <summary>
    /// Counts one request against <paramref name="clientIp"/>'s two windows, if both have room.
    /// </summary>
    /// <param name="clientIp">
    /// The caller's normalised address (<see cref="ClientIp.Resolve"/>). Hashed immediately; never
    /// stored and never logged.
    /// </param>
    /// <param name="cancellationToken">Abandons the check.</param>
    /// <returns>
    /// The decision. A refusal decided on a read has counted nothing — a request turned away does
    /// not spend the caller's quota, so ten refusals in a minute cannot cost a legitimate caller
    /// their day. The single exception is the interleaving
    /// <see cref="FixedWindowRateLimiter"/>'s remarks set out: when the day window fills between the
    /// two increments the caller has spent an hour slot on a refused request, which is why the hour
    /// is the window incremented first — an hour slot is returned within the hour.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="clientIp"/> is null or blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public Task<RateLimitDecision> TryAcquireAsync(string clientIp, CancellationToken cancellationToken);
}
