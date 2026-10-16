namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The FS-16 §7 <c>emails</c> queue, as FS-16 §5 step 8 needs it: put one message on it.
/// </summary>
/// <remarks>
/// <para>A second queue port and not a member on <see cref="IJobQueue"/>. That one is the consumer of
/// <c>conversions</c> — receive, then delete — and its own text says why it has no third verb: "FS-16
/// gives the worker two dispositions … and a third would invite a redelivery path the FS does not
/// describe". Producing onto a different queue is a different capability with a different failure
/// meaning, and keeping it separate is what lets a dropped notification be handled differently from a
/// lost job.</para>
/// <para>There is deliberately no receive: the consumer of <c>emails</c> is B2-13, in another service.
/// This worker only ever produces.</para>
/// </remarks>
internal interface IEmailQueue
{
    /// <summary>
    /// Step 8 — enqueues the notification for a job that reached <c>done</c> and asked for one.
    /// </summary>
    /// <remarks>
    /// <para>JSON text, not base64. The encoding is the transport's business exactly as it is on the
    /// way in (<see cref="QueueMessageLease.Body"/>): the adapter sets
    /// <c>QueueClientOptions.MessageEncoding = QueueMessageEncoding.Base64</c> and the SDK encodes, so
    /// the shape B2-13 reads is the shape <see cref="Outputs.EmailMessage"/> writes.</para>
    /// <para><b>The body carries the submitter's e-mail address</b> — it is the whole point of the
    /// message (FS-16 §7) and the one place in this worker where that value goes anywhere. It must
    /// therefore never reach a log, a metric dimension, an ops alert or a status document, and the
    /// privacy suite holds that.</para>
    /// </remarks>
    /// <param name="body">From <see cref="Outputs.EmailMessage.Compose"/>.</param>
    /// <param name="cancellationToken">Cancels the enqueue.</param>
    /// <returns>A task that completes when the message is on the queue.</returns>
    public Task SendAsync(string body, CancellationToken cancellationToken);
}
