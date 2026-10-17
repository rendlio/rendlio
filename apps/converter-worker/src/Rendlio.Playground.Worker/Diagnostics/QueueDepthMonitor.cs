using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Diagnostics;

/// <summary>
/// Keeps the FS-16 §9 <c>rendlio_play_queue_depth</c> gauge current by asking the queue how deep it
/// is.
/// </summary>
/// <remarks>
/// <para><b>A poll, and not a reading taken at collection time.</b> A
/// <see cref="System.Diagnostics.Metrics.ObservableGauge{T}"/> callback is synchronous and runs on
/// the exporter's collection thread; asking Azure Storage for a queue's message count is a network
/// round trip, so doing it there would either block that thread or need a synchronous wait inside
/// it. Instead this service polls on its own cadence and hands the answer to
/// <see cref="IPlaygroundMetrics.ObserveQueueDepth"/>, and the gauge reports the last answer.</para>
/// <para><b>A depth that could not be read withdraws the gauge rather than reporting zero</b>, and
/// the difference is the whole reason the port returns a nullable: zero is what an autoscaler acts
/// on, and a storage outage that looked like an empty queue would scale the service to nothing at
/// the moment it is most behind. See <see cref="IJobQueue.ApproximateDepthAsync"/>.</para>
/// <para><b>The interval is not the FS-16 §4 dequeue cadence and must not be confused with it.</b>
/// This is a metadata request per replica per interval; the consumer's own polling is
/// <see cref="Jobs.ConversionWorker.DefaultIdleDelay"/> and is a receive. Fifteen seconds is short
/// enough that a scale-up is visible on a dashboard before the queue has drained and long enough
/// that a service scaled to many replicas is not paying for one request a second each.</para>
/// </remarks>
internal sealed partial class QueueDepthMonitor : BackgroundService
{
    /// <summary>How long to wait between depth readings.</summary>
    internal static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(15);

    private readonly IJobQueue _queue;
    private readonly IPlaygroundMetrics _metrics;
    private readonly ILogger<QueueDepthMonitor> _logger;
    private readonly TimeSpan _interval;

    /// <summary>Creates the monitor.</summary>
    /// <param name="queue">The FS-16 §4 queue.</param>
    /// <param name="metrics">Where the reading goes.</param>
    /// <param name="logger">Where a failed reading is reported.</param>
    /// <param name="interval">
    /// How often to read. <see cref="DefaultInterval"/> in every deployed path; the suite shortens
    /// it so a test that watches the gauge finishes in milliseconds.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Public constructor on an internal type, for the same reason
    /// <see cref="Jobs.JobRunner"/>'s is: Microsoft.Extensions.DependencyInjection resolves only
    /// public constructors, and <c>AddHostedService&lt;T&gt;</c> goes through the container.
    /// </remarks>
    public QueueDepthMonitor(
        IJobQueue queue,
        IPlaygroundMetrics metrics,
        ILogger<QueueDepthMonitor> logger,
        TimeSpan? interval = null)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(logger);

        _queue = queue;
        _metrics = metrics;
        _logger = logger;
        _interval = interval ?? DefaultInterval;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await ReadAsync(stoppingToken).ConfigureAwait(false);

            try
            {
                await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ReadAsync(CancellationToken stoppingToken)
    {
        try
        {
            _metrics.ObserveQueueDepth(await _queue.ApproximateDepthAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down mid-request. Nothing to withdraw and nothing to log: the process is
            // going away and the gauge with it.
        }
        // Broad on purpose, and the same judgement ConversionWorker's receive loop makes: a
        // telemetry poll that killed its own hosted service would take the gauge down permanently
        // for one transient storage fault, and a hosted service that faults stops the whole host.
        catch (Exception e)
        {
            _metrics.ObserveQueueDepth(null);
            DepthUnreadable(_logger, e);
        }
    }

    /// <summary>
    /// A depth that could not be read. The exception travels as the <c>LoggerMessage</c> exception
    /// argument, which is the WIDER of the two ways to log it — the message and the stack trace,
    /// where interpolating the message alone would be the narrower — and that is the intent: what a
    /// storage client puts in there is an account name, a queue URL and a status code, which is
    /// infrastructure an operator needs rather than the submitter content PLAY-30 forbids. The
    /// message template itself carries nothing, so the line is legible with the exception stripped.
    /// </summary>
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "the conversions queue depth could not be read; the gauge is withdrawn until it can")]
    private static partial void DepthUnreadable(ILogger logger, Exception failure);
}
