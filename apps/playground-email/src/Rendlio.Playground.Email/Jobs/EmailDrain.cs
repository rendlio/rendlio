using System.Globalization;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Storage;
using Rendlio.Playground.Email.Templates;

namespace Rendlio.Playground.Email.Jobs;

/// <summary>What one job execution did.</summary>
/// <param name="Sent">Messages the provider accepted.</param>
/// <param name="Dropped">Messages retired without sending — duplicate, past the threshold, unreadable.</param>
/// <param name="Failed">
/// Delivery attempts whose send failed. Attempts and not messages: the message is left on the queue,
/// so the same one can contribute more than once across executions.
/// </param>
/// <param name="Faulted">
/// Whether something outside a single message failed — the queue could not be read, or a message could
/// not be deleted after its email went out. Separate from <paramref name="Failed"/> because it is not a
/// statement about any notification.
/// </param>
internal sealed record DrainOutcome(int Sent, int Dropped, int Failed, bool Faulted)
{
    /// <summary>The process exit code for a clean drain.</summary>
    internal const int Success = 0;

    /// <summary>The process exit code for a drain that left work behind.</summary>
    internal const int Failure = 1;

    /// <summary>
    /// What the process exits with.
    /// </summary>
    /// <remarks>
    /// Non-zero whenever a message was left on the queue for a reason this execution could not resolve,
    /// so the ACA Job execution is recorded as failed and retried. The messages are still there, so a
    /// retry is both safe and the point. A drain cut short by shutdown is <em>not</em> a failure: the
    /// platform is taking the replica away, the messages are untouched, and the next execution picks
    /// them up.
    /// </remarks>
    internal int ExitCode => Failed > 0 || Faulted ? Failure : Success;
}

/// <summary>
/// The FS-16 §7 <c>emails</c> consumer: drain the queue, send one <c>playground-report</c> per job,
/// delete each message it is finished with.
/// </summary>
/// <remarks>
/// <para><b>A drain, not a loop.</b> FS-16 §1 makes <c>playground-email</c> an <em>ACA Job</em>,
/// queue-triggered — not a long-lived app like the converter worker. So this runs to completion: it
/// asks for a message, handles it, and asks again, and an empty queue ends the execution rather than
/// starting a poll. KEDA starts the next execution when the queue is non-empty again, which means the
/// idle cost of this service is zero replicas rather than one replica polling.</para>
/// <para><b>ONE email per job, and this is where that is enforced.</b> FS-16 §7 says the job "sends ONE
/// transactional email"; the producer's own README says why that needs enforcing here: its enqueue
/// precedes its queue delete, so a crash in that window redelivers the conversion and produces a
/// second, byte-identical message, and "two messages with the same <c>jobId</c> are one notification".
/// A <see cref="HashSet{T}"/> of job ids already sent in this execution is the enforcement, which is
/// exactly the scope the work item specifies — "dedupe by jobId within the job run".</para>
/// <para><b>What that scope does not cover, stated rather than implied.</b> A duplicate that arrives in
/// a <em>different</em> execution is not caught: this process keeps nothing across runs, and a durable
/// dedupe store would need a table or blob client, which is a <c>PackageReference</c> this lane cannot
/// make (see <see cref="UnconfiguredEmailQueue"/>). Nor does anything close the window between a
/// successful send and its queue delete — a mail provider and a queue are two systems with no shared
/// transaction. See E-OPEN-5 in this lane's README; the residual is a second copy of a notification,
/// never a wrong one.</para>
/// <para><b>Send, then delete — in that order, deliberately.</b> Deleting first would make a crash lose
/// the notification silently, and a submitter who was told an email is coming and never hears is worse
/// off than one who gets two. The work item says the same thing: "message deleted after send".</para>
/// <para><b>What is left on the queue, and what is not.</b> A failed send leaves its message alone, so
/// the queue's visibility timeout redelivers it and the <see cref="EmailJobSettings.PoisonDequeues"/>
/// threshold retires it if the cause persists. Everything terminal is deleted: a message that was sent,
/// one recognised as a duplicate, one past the threshold, and one that could not be read — re-reading
/// an unreadable message would produce the same refusal three more times.</para>
/// <para><b>The recipient's address never reaches a log line, a metric dimension or an exception
/// message.</b> FS-16 §7 confines it to the queue message and the provider's send log. The job id is
/// not user data (it is what the submitter is shown on the result page) and is logged, which is what
/// makes a "no email arrived" question answerable at all.</para>
/// </remarks>
internal sealed partial class EmailDrain
{
    private readonly EmailJobSettings _settings;
    private readonly IEmailQueue _queue;
    private readonly IEmailSender _sender;
    private readonly IMetrics _metrics;
    private readonly ILogger<EmailDrain> _logger;
    private readonly HashSet<string> _notified = new(StringComparer.Ordinal);
    private int _deleteFailures;

    /// <summary>Creates the drain.</summary>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="queue">The FS-16 §7 queue.</param>
    /// <param name="sender">The configured provider adapter.</param>
    /// <param name="metrics">Where the FS-16 §9 counters go.</param>
    /// <param name="logger">Where this execution's log goes.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal EmailDrain(
        EmailJobSettings settings,
        IEmailQueue queue,
        IEmailSender sender,
        IMetrics metrics,
        ILogger<EmailDrain> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(logger);

        _settings = settings;
        _queue = queue;
        _sender = sender;
        _metrics = metrics;
        _logger = logger;
    }

    /// <summary>Drains the queue once.</summary>
    /// <param name="cancellationToken">
    /// The host's token. Cancellation ends the drain without a failure: nothing was deleted that had not
    /// been handled, so the next execution continues from where this one stopped.
    /// </param>
    /// <returns>What this execution did.</returns>
    internal async Task<DrainOutcome> RunAsync(CancellationToken cancellationToken)
    {
        DrainStarted(_logger, _settings.EmailsQueue);

        int sent = 0;
        int dropped = 0;
        int failed = 0;
        bool faulted = false;

        while (!cancellationToken.IsCancellationRequested)
        {
            QueueMessageLease? lease;
            try
            {
                lease = await _queue.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            // Broad on purpose, and it ENDS the drain rather than retrying: an ACA Job execution that
            // cannot read its queue has nothing to do, and reporting the failure hands the retry to the
            // platform, which is where a backoff belongs. The queue is untouched.
            catch (Exception e)
            {
                ReceiveFailed(_logger, _settings.EmailsQueue, e);
                faulted = true;
                break;
            }

            if (lease is null)
            {
                // Drained. This is how a queue-triggered job ends.
                break;
            }

            Disposition disposition;
            try
            {
                disposition = await HandleAsync(lease, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Shutdown mid-message. The message was not deleted, so it is redelivered — which is
                // what a job execution being taken away looks like, not a failure.
                break;
            }

            switch (disposition)
            {
                case Disposition.Sent:
                    sent++;
                    break;
                case Disposition.Dropped:
                    dropped++;
                    break;
                default:
                    failed++;
                    break;
            }
        }

        DrainOutcome outcome = new(sent, dropped, failed, faulted || _deleteFailures > 0);
        DrainFinished(_logger, outcome.Sent, outcome.Dropped, outcome.Failed, outcome.Faulted);
        return outcome;
    }

    private async Task<Disposition> HandleAsync(QueueMessageLease lease, CancellationToken cancellationToken)
    {
        // The delivery count first, before the body is even read. A message past its threshold is
        // retired whatever it says, and parsing one on the way to the bin is work that could itself
        // fail and hide the retirement. Count-only logging, per the work item: no body, no address, and
        // no job id — the message is not read.
        if (lease.DequeueCount > _settings.PoisonDequeues)
        {
            Retired(_logger, lease.DequeueCount, _settings.PoisonDequeues);
            Dropped(EmailMetrics.PoisonReason);
            return await DeleteAsync(lease, Disposition.Dropped, cancellationToken).ConfigureAwait(false);
        }

        EmailJobMessage message;
        try
        {
            message = EmailJobMessageParser.Parse(lease.Body);
        }
        catch (EmailJobMessageException e)
        {
            // Terminal, not poison: re-reading the same body would produce the same refusal three more
            // times, so it is deleted and counted under its own reason. The exception object is logged
            // rather than its message interpolated, and neither carries the body or the address.
            Malformed(_logger, e.JobId ?? "-", e);
            Dropped(EmailMetrics.MalformedReason);
            return await DeleteAsync(lease, Disposition.Dropped, cancellationToken).ConfigureAwait(false);
        }

        if (!_notified.Add(message.JobId))
        {
            // Already notified in this execution. The producer's at-least-once enqueue is the expected
            // cause (apps/converter-worker/README.md), so this is a redelivery being absorbed and not a
            // defect — the message is deleted, because the notification it asks for has been sent.
            Duplicate(_logger, message.JobId);
            Dropped(EmailMetrics.DuplicateReason);
            return await DeleteAsync(lease, Disposition.Dropped, cancellationToken).ConfigureAwait(false);
        }

        OutboundEmail email = PlaygroundReportTemplate.Render(message, _settings.From);

        EmailSendResult result;
        try
        {
            result = await _sender.SendAsync(email, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The send did not complete, so this job id was not notified after all. Taken back out of
            // the set so a redelivery inside this same execution is not mistaken for a duplicate.
            _notified.Remove(message.JobId);
            throw;
        }
        catch (Exception e)
        {
            _notified.Remove(message.JobId);

            bool transient = e is not EmailSendException { IsTransient: false };
            SendFailed(_logger, message.JobId, transient, e);
            _metrics.Count(
                EmailMetrics.FailedTotal,
                1,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [EmailMetrics.TransientDimension] = transient ? "true" : "false",
                });

            // NOT deleted. The visibility timeout redelivers it and the PoisonDequeues threshold retires
            // it if the cause persists — the same ladder FS-16 §4 gives the conversions queue.
            return Disposition.Failed;
        }

        // Counted and logged before the delete, because the email has gone out: an operator answering
        // "was it sent?" must find the answer even if the line below fails.
        _metrics.Count(
            EmailMetrics.SentTotal,
            1,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [EmailMetrics.TemplateDimension] = EmailJobMessage.Template,
            });
        // Formatted into a local first: CA1873 reads the arguments at the call site and cannot see
        // through a LoggerMessage-generated method.
        string acceptedUtc = result.AcceptedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? "-";
        Sent(_logger, EmailJobMessage.Template, message.JobId, result.ProviderMessageId, acceptedUtc);

        return await DeleteAsync(lease, Disposition.Sent, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes a message this job is finished with, keeping <paramref name="disposition"/> when the
    /// delete succeeds.
    /// </summary>
    /// <remarks>
    /// A delete that fails does not change what happened to the notification — a sent email is still
    /// sent, and is still counted and logged as sent — so it is recorded separately and reported as the
    /// execution's <see cref="DrainOutcome.Faulted"/> rather than folded into the send counters. The
    /// consequence is real and is why it is a fault at all: the message will be redelivered, and after
    /// this execution ends the in-run dedupe set is gone, so a second copy can go out. E-OPEN-5.
    /// </remarks>
    private async Task<Disposition> DeleteAsync(
        QueueMessageLease lease,
        Disposition disposition,
        CancellationToken cancellationToken)
    {
        try
        {
            await _queue.DeleteAsync(lease, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            DeleteFailed(_logger, e);
            _deleteFailures++;
        }

        return disposition;
    }

    private void Dropped(string reason) =>
        _metrics.Count(
            EmailMetrics.DroppedTotal,
            1,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [EmailMetrics.ReasonDimension] = reason,
            });

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "draining queue {Queue}")]
    private static partial void DrainStarted(ILogger logger, string queue);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Information,
        Message = "drain finished: {Sent} sent, {DroppedCount} dropped, {FailedCount} failed, faulted {Faulted}")]
    private static partial void DrainFinished(
        ILogger logger,
        int sent,
        int droppedCount,
        int failedCount,
        bool faulted);

    /// <summary>
    /// A receive that threw. Logged with the exception object rather than its message: the logging
    /// pipeline records the type and stack, and no field of this line is composed from a message body.
    /// </summary>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "could not receive from queue {Queue}")]
    private static partial void ReceiveFailed(ILogger logger, string queue, Exception failure);

    /// <summary>
    /// A message past its delivery threshold. Counts only — the body is never read, so there is no job
    /// id to name and nothing here could carry an address.
    /// </summary>
    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Warning,
        Message = "message retired unsent on delivery {DequeueCount} of a threshold of {Threshold}")]
    private static partial void Retired(ILogger logger, long dequeueCount, int threshold);

    [LoggerMessage(
        EventId = 5,
        Level = LogLevel.Warning,
        Message = "message was not a readable FS-16 §7 notification and was deleted (job {JobId})")]
    private static partial void Malformed(ILogger logger, string jobId, Exception failure);

    [LoggerMessage(
        EventId = 6,
        Level = LogLevel.Information,
        Message = "job {JobId} was already notified in this execution; the redelivery was deleted unsent")]
    private static partial void Duplicate(ILogger logger, string jobId);

    [LoggerMessage(
        EventId = 7,
        Level = LogLevel.Warning,
        Message = "send failed for job {JobId} (transient: {IsTransient}); the message was left for redelivery")]
    private static partial void SendFailed(ILogger logger, string jobId, bool isTransient, Exception failure);

    /// <summary>
    /// One accepted send. The template is FS-16 §9's dimension, the job id is what makes the send
    /// findable, and the provider's own id and timestamp are what make it findable in the provider's
    /// activity feed. No recipient.
    /// </summary>
    [LoggerMessage(
        EventId = 8,
        Level = LogLevel.Information,
        Message = "email accepted by provider: template {Template}, job {JobId}, provider message "
            + "{ProviderMessageId}, accepted {AcceptedUtc}")]
    private static partial void Sent(
        ILogger logger,
        string template,
        string jobId,
        string providerMessageId,
        string acceptedUtc);

    [LoggerMessage(
        EventId = 9,
        Level = LogLevel.Error,
        Message = "a message this execution finished with could not be deleted; it will be redelivered")]
    private static partial void DeleteFailed(ILogger logger, Exception failure);

    /// <summary>What happened to one message.</summary>
    private enum Disposition
    {
        /// <summary>Sent and deleted.</summary>
        Sent,

        /// <summary>Retired unsent and deleted — duplicate, past the threshold, or unreadable.</summary>
        Dropped,

        /// <summary>The send failed; the message was left on the queue.</summary>
        Failed,
    }
}
