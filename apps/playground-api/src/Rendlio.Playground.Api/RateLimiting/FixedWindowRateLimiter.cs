using Azure;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// The FS-16 §8.2 limiter: two fixed windows, a compare-and-swap increment in each, and a
/// <c>Retry-After</c> measured to the end of whichever one refused.
/// </summary>
/// <remarks>
/// <para><b>The order of operations, and why.</b> Both windows are read first and a refusal is
/// answered before anything is written, so a refused request costs the caller nothing — otherwise
/// ten refusals inside one hour would spend a third of the day's allowance on requests that were
/// never served. When both have room the hour is incremented before the day, which is the safe
/// order for the one interleaving this design does not make atomic: if the day fills between the
/// two increments, the caller has spent an hour slot on a refused request, and an hour slot is
/// returned in at most an hour. The other order would have spent a day slot.</para>
/// <para><b>The increment is a loop, and the decision is inside it.</b> The limit is re-checked on
/// every attempt against the row as it stands, not against the row as it stood when the request
/// arrived. A check outside the loop would be a time-of-check/time-of-use gap exactly as wide as
/// the round trip, which under the load a rate limiter exists for is the interesting case rather
/// than a rare one.</para>
/// <para><b>The retry budget is derived, not guessed, and at the FS-16 limits it cannot run
/// out.</b> A conditional write fails only because another write landed after our read, and every
/// attempt re-reads — so k failures imply k distinct increments, and after <c>limit</c> failures the
/// next read finds the window full and refuses outright. One further attempt covers the create
/// losing its race (the row exists for the rest of the window thereafter) and one is slack, which
/// is <see cref="AttemptsFor"/>. The budget is capped all the same, so a limit configured absurdly
/// high cannot turn one request into an unbounded retry loop; above that cap exhaustion becomes
/// reachable again and is answered by allowing the request and logging a warning, because
/// exhaustion means "many concurrent requests, all of them still inside the limit" and the honest
/// answer to that is not an invented refusal.</para>
/// <para><b>A storage failure allows the request too</b>, for the reason
/// <see cref="IRateLimiter"/> gives: FS-16 §8.1's Cloudflare rule is the authoritative layer and is
/// unaffected, while a refusal here would take the playground down for everyone whenever the table
/// blinked. Recorded as an FS-16 [OPEN] — §8.2 does not say which way this layer fails — and logged
/// at warning level every time, because a limiter that has silently stopped limiting is exactly the
/// thing an operator needs told.</para>
/// <para><b>Nothing identifying is logged.</b> Not the address, and not its digest either: no line
/// below needs to name a caller to be actionable, and a pseudonym that appears in the log is a
/// pseudonym that has left the table it was scoped to.</para>
/// </remarks>
internal sealed partial class FixedWindowRateLimiter : IRateLimiter
{
    /// <summary>
    /// How long a counter row is kept after the window it counts opened — FS-16 §8.2's "rows
    /// purged after 48 h".
    /// </summary>
    /// <remarks>
    /// Measured from the window's start, which is the row's own subject, so a row's retention does
    /// not depend on when inside the window the first request happened to arrive. It is comfortably
    /// longer than the longest window, so the sweep can never reach a counter that is still being
    /// written.
    /// </remarks>
    internal static readonly TimeSpan Retention = TimeSpan.FromHours(48);

    /// <summary>
    /// The most attempts any one window's increment is ever given, whatever the limit.
    /// </summary>
    /// <remarks>
    /// Sixty-four covers <see cref="AttemptsFor"/> exactly up to a limit of 62 — two orders of
    /// magnitude above FS-16 §8.2's 10 and 30 — and stops a limit configured in the millions from
    /// becoming a request that runs for millions of round trips.
    /// </remarks>
    private const int AttemptCeiling = 64;

    private readonly IRateLimitCounterStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FixedWindowRateLimiter> _logger;
    private readonly int _perHour;
    private readonly int _perDay;

    /// <summary>Creates the limiter.</summary>
    /// <param name="store">Where the counters live.</param>
    /// <param name="timeProvider">The clock the windows are cut from. Read in UTC only.</param>
    /// <param name="logger">Where a refusal, an exhausted retry and a storage failure are recorded.</param>
    /// <param name="perHour">The hour limit — <c>PLAY_RATE_PER_HOUR</c>, 10 by default.</param>
    /// <param name="perDay">The UTC-day limit — <c>PLAY_RATE_PER_DAY</c>, 30 by default.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    internal FixedWindowRateLimiter(
        IRateLimitCounterStore store,
        TimeProvider timeProvider,
        ILogger<FixedWindowRateLimiter> logger,
        int perHour,
        int perDay)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perHour);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perDay);

        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
        _perHour = perHour;
        _perDay = perDay;
    }

    /// <inheritdoc />
    public async Task<RateLimitDecision> TryAcquireAsync(string clientIp, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientIp);

        DateTimeOffset utcNow = _timeProvider.GetUtcNow().ToUniversalTime();
        var hour = RateLimitWindow.Hour(utcNow);
        var day = RateLimitWindow.Day(utcNow);

        // One digest for both windows: the salt is the UTC date, which an hour inside that date
        // shares, so the two counters are in one partition and neither read is cross-partition.
        string partitionKey = RateLimitKey.Compute(clientIp, day);

        try
        {
            // Both windows are read before either is written, so a request that is going to be
            // refused is refused without spending anything. The day is read first so a caller who
            // is out for the day is told the longer delay rather than the hour's — and both rows
            // are then handed to the increments below, which is what keeps the served path at two
            // reads and two writes rather than four and two.
            RateLimitCounter? dayCounter = await _store
                .ReadAsync(partitionKey, day.RowKey, cancellationToken)
                .ConfigureAwait(false);

            if (dayCounter is { } today && today.Count >= _perDay)
            {
                return Refuse(day, utcNow);
            }

            RateLimitCounter? hourCounter = await _store
                .ReadAsync(partitionKey, hour.RowKey, cancellationToken)
                .ConfigureAwait(false);

            if (hourCounter is { } thisHour && thisHour.Count >= _perHour)
            {
                return Refuse(hour, utcNow);
            }

            if (!await CountAsync(partitionKey, hour, _perHour, hourCounter, cancellationToken).ConfigureAwait(false))
            {
                return Refuse(hour, utcNow);
            }

            if (!await CountAsync(partitionKey, day, _perDay, dayCounter, cancellationToken).ConfigureAwait(false))
            {
                return Refuse(day, utcNow);
            }

            return RateLimitDecision.Allowed();
        }
        catch (RequestFailedException failure)
        {
            // Deliberately narrow: only the storage transport is caught here. A bug in this class
            // is still a 500 through the FS-16 §3 envelope, which is where a bug belongs.
            StorageUnreachable(_logger, failure.Status, failure);
            return RateLimitDecision.Allowed();
        }
    }

    /// <summary>
    /// Adds one to <paramref name="window"/>'s counter if it is still under
    /// <paramref name="limit"/>.
    /// </summary>
    /// <param name="partitionKey">The FS-16 §8.2 key.</param>
    /// <param name="window">The window being counted.</param>
    /// <param name="limit">The limit that window enforces.</param>
    /// <param name="known">
    /// The row as the caller already read it, used for the first attempt. A retry re-reads, because
    /// the only reason a conditional write fails is that the row has moved on.
    /// </param>
    /// <param name="cancellationToken">Abandons the increment.</param>
    /// <returns>
    /// <see langword="false"/> only when the window turned out to be full. An exhausted retry
    /// budget answers <see langword="true"/> — see the type's remarks.
    /// </returns>
    private async Task<bool> CountAsync(
        string partitionKey,
        RateLimitWindow window,
        int limit,
        RateLimitCounter? known,
        CancellationToken cancellationToken)
    {
        RateLimitCounter? counter = known;
        int attempts = AttemptsFor(limit);

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (attempt > 0)
            {
                counter = await _store
                    .ReadAsync(partitionKey, window.RowKey, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (counter is not { } current)
            {
                // No row yet, so this is the window's first request. TryCreate is conditional on
                // the key being free, so of two replicas racing the first request exactly one
                // creates the row; the other comes back round and increments it.
                if (await _store
                    .TryCreateAsync(partitionKey, window.RowKey, window.Start + Retention, cancellationToken)
                    .ConfigureAwait(false))
                {
                    return true;
                }

                continue;
            }

            if (current.Count >= limit)
            {
                return false;
            }

            if (await _store
                .TryUpdateAsync(
                    partitionKey,
                    window.RowKey,
                    current.Count + 1,
                    current.ConcurrencyToken,
                    cancellationToken)
                .ConfigureAwait(false))
            {
                return true;
            }
        }

        RetriesExhausted(_logger, window.Kind, attempts);
        return true;
    }

    /// <summary>
    /// The retry budget for a window enforcing <paramref name="limit"/> — see the type's remarks
    /// for why <c>limit + 2</c> is the exact bound rather than a guess.
    /// </summary>
    private static int AttemptsFor(int limit) => Math.Min(limit + 2, AttemptCeiling);

    private RateLimitDecision Refuse(RateLimitWindow window, DateTimeOffset utcNow)
    {
        int retryAfterSeconds = window.RetryAfterSeconds(utcNow);
        Refused(_logger, window.Kind, retryAfterSeconds);
        return RateLimitDecision.Refused(window.Kind, retryAfterSeconds);
    }

    [LoggerMessage(
        EventId = 10,
        Level = LogLevel.Information,
        Message = "The app-layer rate limit refused a request; the {Window} window is full and closes in {RetryAfterSeconds}s.")]
    private static partial void Refused(ILogger logger, RateLimitWindowKind window, int retryAfterSeconds);

    [LoggerMessage(
        EventId = 11,
        Level = LogLevel.Warning,
        Message = "A {Window} rate-limit counter did not settle in {Attempts} attempts; the request was allowed uncounted.")]
    private static partial void RetriesExhausted(ILogger logger, RateLimitWindowKind window, int attempts);

    [LoggerMessage(
        EventId = 12,
        Level = LogLevel.Warning,
        Message = "The rate-limit table answered {Status}; the request was allowed and only the edge rate-limiting rule counted it.")]
    private static partial void StorageUnreachable(ILogger logger, int status, Exception exception);
}
