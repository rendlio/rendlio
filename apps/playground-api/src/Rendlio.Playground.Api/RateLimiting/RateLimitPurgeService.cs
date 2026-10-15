using Azure;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// FS-16 §8.2's "rows purged after 48 h", as a timer inside the API.
/// </summary>
/// <remarks>
/// <para><b>Here rather than in the B2-12 cleanup job, and why.</b> B2-12 sweeps the artefacts —
/// blobs and job records — on a schedule that exists because those have a retention promise made to
/// a user. These rows have no user: they are two integers behind an unguessable digest, and the
/// only thing that has to be true of them is that they stop existing. Putting the sweep beside the
/// code that writes the rows keeps the table's whole lifecycle in one file's worth of reading, and
/// costs the ops repo no second schedule. The lane README states this so B2-12 does not land a
/// second sweep over the same table.</para>
/// <para><b>Every replica sweeps, and that is not a mistake.</b> Nominating one would need a lease,
/// and a lease is a thing that can be held by a replica that has stopped. Concurrent sweeps cost a
/// duplicate scan of a small table and nothing else: a delete is unconditional, and a row another
/// replica already deleted is a 404 the sweep counts as done.</para>
/// <para><b>A storage failure is a logged warning, not a stopped host.</b> An unhandled exception
/// out of <see cref="BackgroundService.ExecuteAsync"/> stops the whole app by default — which for a
/// retention sweep would mean one unreachable table taking down <c>GET /v1/samples</c>. Only
/// <see cref="RequestFailedException"/> is caught, so a genuine bug in the sweep still stops the
/// host loudly, which is where a bug belongs.</para>
/// <para><b>The first sweep is one interval in, not at startup.</b> Nothing is urgent about a row
/// that has already outlived its window by two days, and a cold start has better things to do than
/// scan a table. A replica that lives less than one interval therefore never sweeps — harmless,
/// because the next replica sweeps the whole table rather than its own share of it.</para>
/// </remarks>
internal sealed partial class RateLimitPurgeService : BackgroundService
{
    /// <summary>How often the sweep runs.</summary>
    /// <remarks>
    /// Six hours against a 48-hour retention: a row therefore lives at most 54 hours rather than
    /// exactly 48, which is the slack a timer buys instead of a cron. Anything shorter is a scan
    /// nobody needed; anything much longer makes the retention number a rounding of itself.
    /// </remarks>
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(6);

    private readonly IRateLimitCounterStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RateLimitPurgeService> _logger;

    /// <summary>Creates the sweep.</summary>
    /// <param name="store">The table to sweep.</param>
    /// <param name="timeProvider">The clock, for both the timer and the cutoff.</param>
    /// <param name="logger">Where a sweep's result and a failed sweep are recorded.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public RateLimitPurgeService(
        IRateLimitCounterStore store,
        TimeProvider timeProvider,
        ILogger<RateLimitPurgeService> logger)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval, _timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                int deleted = await _store
                    .PurgeAsync(_timeProvider.GetUtcNow().ToUniversalTime(), stoppingToken)
                    .ConfigureAwait(false);

                Swept(_logger, deleted);
            }
            catch (RequestFailedException failure)
            {
                // Not fatal, and not retried sooner: the next tick is the retry, and a table that
                // is unreachable now is unlikely to be reachable in a second.
                SweepFailed(_logger, failure.Status, failure);
            }
        }
    }

    [LoggerMessage(
        EventId = 20,
        Level = LogLevel.Information,
        Message = "The rate-limit retention sweep deleted {Deleted} expired counter rows.")]
    private static partial void Swept(ILogger logger, int deleted);

    [LoggerMessage(
        EventId = 21,
        Level = LogLevel.Warning,
        Message = "The rate-limit retention sweep could not reach the table ({Status}); the next sweep will try again.")]
    private static partial void SweepFailed(ILogger logger, int status, Exception exception);
}
