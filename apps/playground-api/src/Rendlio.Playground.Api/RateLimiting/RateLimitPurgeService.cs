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
/// <para><b>The first sweep is shortly after startup, then every interval.</b> A plain
/// <see cref="PeriodicTimer"/> first ticks one whole period in, which would make FS-16 §8.2's "rows
/// purged after 48 h" depend on some replica living six hours — and nothing establishes that. An
/// app that scales to zero when idle, or that deploys more often than that, starts every replica's
/// clock at its own start and would never reach a first tick, so the rows would accumulate with
/// nothing to say so. The first tick is therefore <see cref="StartupDelay"/> and the ones after it
/// are <see cref="SweepInterval"/> apart: still not competing with a cold start, and reached by any
/// replica that served a request. This is what lets the sweep place no minimum-replica requirement
/// on the ops repo.</para>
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

    /// <summary>How long after startup the first sweep runs.</summary>
    /// <remarks>
    /// Thirty seconds: past the cold start, so the scan is not competing with whatever request woke
    /// the replica, and far inside the life of any replica that served one. Only two things have to
    /// be true of it — that it is well short of <see cref="SweepInterval"/>, so a replica shorter
    /// lived than an interval still sweeps, and that it is not zero. Precision beyond that would be
    /// a claim about a scaling profile this repo cannot see.
    /// </remarks>
    internal static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);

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

    /// <summary>How long after startup this instance takes its first sweep.</summary>
    /// <remarks>
    /// The schedule, as two values rather than as two constants read straight out of
    /// <see cref="ExecuteAsync"/>: the deployed service takes the defaults, and the test that
    /// proves the first sweep does not wait a whole interval shortens them so that proving it costs
    /// milliseconds rather than half a minute. Set at construction and never after.
    /// </remarks>
    internal TimeSpan FirstSweepDelay { get; init; } = StartupDelay;

    /// <summary>How long this instance leaves between sweeps after the first.</summary>
    /// <remarks>See <see cref="FirstSweepDelay"/>.</remarks>
    internal TimeSpan SweepPeriod { get; init; } = SweepInterval;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FirstSweepDelay, _timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            // The first tick is the startup one; every tick after it is an interval apart. Assigning
            // the period on every pass is a no-op after the first and needs no "is this the first"
            // state to get wrong.
            timer.Period = SweepPeriod;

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
