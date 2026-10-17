using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// The FS-16 §4 queue consumer: take a message, run <see cref="JobRunner"/>, repeat.
/// </summary>
/// <remarks>
/// <para><b>One message at a time, deliberately.</b> The KEDA azure-queue scaler is configured
/// <c>queueLength: 1</c> — one message per replica — and the container is sized 2 vCPU / 4 GiB with
/// the CLI capped at 3072 MB inside it. A replica that took two messages would exceed the memory it
/// was given and would make the scaler's arithmetic wrong. Concurrency here is replicas, not
/// threads.</para>
/// <para><b>No assumption about dequeue latency.</b> B2-OPEN-3 (KEDA's 10 s polling versus ACA's
/// fixed 30 s) is an infrastructure question for B2-15; this loop asks for a message, and when there
/// is none it waits <see cref="DefaultIdleDelay"/> and asks again. Nothing here breaks at either
/// polling interval, and nothing here needs changing when that decision lands.</para>
/// </remarks>
internal sealed partial class ConversionWorker : BackgroundService
{
    /// <summary>How long to wait before asking an empty queue again.</summary>
    /// <remarks>
    /// Short, because it costs one metadata request against a queue that is idle precisely when the
    /// service is scaled to zero — and long enough that a replica waiting for work is not spinning.
    /// </remarks>
    internal static readonly TimeSpan DefaultIdleDelay = TimeSpan.FromSeconds(1);

    private readonly IJobQueue _queue;
    private readonly JobRunner _runner;
    private readonly IOpsAlerter _alerter;
    private readonly ILogger<ConversionWorker> _logger;
    private readonly TimeSpan _idleDelay;

    /// <summary>Creates the consumer.</summary>
    /// <param name="queue">The FS-16 §4 queue.</param>
    /// <param name="runner">The FS-16 §5 contract.</param>
    /// <param name="alerter">Where an unexpected failure is reported.</param>
    /// <param name="logger">Where the loop's own log goes.</param>
    /// <param name="idleDelay">
    /// How long to wait on an empty queue. <see cref="DefaultIdleDelay"/> in every deployed path; the
    /// suite shortens it so a test that drains a queue finishes in milliseconds.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal ConversionWorker(
        IJobQueue queue,
        JobRunner runner,
        IOpsAlerter alerter,
        ILogger<ConversionWorker> logger,
        TimeSpan? idleDelay = null)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(alerter);
        ArgumentNullException.ThrowIfNull(logger);

        _queue = queue;
        _runner = runner;
        _alerter = alerter;
        _logger = logger;
        _idleDelay = idleDelay ?? DefaultIdleDelay;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ConsumerStarted(_logger);

        while (!stoppingToken.IsCancellationRequested)
        {
            QueueMessageLease? lease;
            try
            {
                lease = await _queue.ReceiveAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            // Broad on purpose: a consumer that died on a transient storage fault would stop the
            // queue draining at all, and every FS-16 §4 retry mechanism assumes it is still running.
            catch (Exception e)
            {
                ReceiveFailed(_logger, e);
                if (!await IdleAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }

                continue;
            }

            if (lease is null)
            {
                if (!await IdleAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }

                continue;
            }

            try
            {
                await _runner.RunAsync(lease, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutdown mid-job. The message was not deleted, so the FS-16 §4 visibility timeout
                // hands it to the next replica; JobRunner's finally already removed the tmpfs
                // directory. Nothing to alert about — this is what a rolling deployment looks like.
                break;
            }
            catch (Exception e)
            {
                // NOT a terminal outcome: the message is still on the queue with its lease expiring,
                // so it is redelivered and the FS-16 §4 dequeueCount ladder retires it if the cause
                // persists. That is the difference between "storage blipped" and "this job is bad",
                // and it is why nothing here writes a status document or deletes a message.
                JobFailedUnexpectedly(_logger, e);
                await AlertAsync(e, stoppingToken).ConfigureAwait(false);
            }
        }

        ConsumerStopped(_logger);
    }

    /// <summary>Waits out an idle poll.</summary>
    /// <returns><see langword="false"/> when the wait was cut short by shutdown.</returns>
    private async Task<bool> IdleAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(_idleDelay, stoppingToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task AlertAsync(Exception failure, CancellationToken stoppingToken)
    {
        try
        {
            // The exception TYPE only. A message can carry a path, a blob name or a connection
            // string fragment, and an ops alert is a place content must never reach (FS-16 §5).
            await _alerter.AlertAsync(
                    "a conversion job failed outside the CLI; the message was left for redelivery",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [AlertContext.Failure] = failure.GetType().Name,
                    },
                    stoppingToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutting down. The failure is already in the log.
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "conversion consumer started")]
    private static partial void ConsumerStarted(ILogger logger);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "conversion consumer stopped")]
    private static partial void ConsumerStopped(ILogger logger);

    /// <summary>
    /// A receive that threw. Logged with the exception object rather than its message: the logging
    /// pipeline records the type and stack, and no field of this line is composed from a message body.
    /// </summary>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "could not receive from the conversions queue")]
    private static partial void ReceiveFailed(ILogger logger, Exception failure);

    /// <summary>
    /// A job that failed for a reason the FS-16 §5 step 4 table does not cover — storage unreachable,
    /// the tmpfs full, a bug here. The message is deliberately left on the queue.
    /// </summary>
    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Error,
        Message = "a conversion job failed outside the CLI; its message was left for redelivery")]
    private static partial void JobFailedUnexpectedly(ILogger logger, Exception failure);
}
