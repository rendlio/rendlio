namespace Rendlio.Playground.Email.Storage;

/// <summary>
/// One message this job holds a lease on.
/// </summary>
/// <remarks>
/// The same four fields the converter worker's own lease carries, because they are the same four
/// things a consumer of an Azure queue needs. Deliberately a separate declaration rather than a
/// shared type: linking the two services would put a <c>ProjectReference</c> across two container
/// images and two deployment lifetimes for four properties.
/// </remarks>
/// <param name="MessageId">The queue's identifier for the message. Needed to delete it.</param>
/// <param name="PopReceipt">
/// The receipt proving this consumer holds the current lease. A delete without it is refused by the
/// service, which is what stops a job execution whose visibility timeout expired from deleting a
/// message another execution is now sending.
/// </param>
/// <param name="Body">
/// The message body as JSON text, <b>already base64-decoded</b>.
/// <para>The encoding is the transport's business, not the contract's: the producer's adapter sets
/// <c>QueueClientOptions.MessageEncoding = QueueMessageEncoding.Base64</c> and the SDK encodes, so
/// the adapter behind this port sets the same option and the SDK decodes. Putting the decode here
/// keeps <see cref="Jobs.EmailJobMessageParser"/> testable against the JSON FS-16 §7 actually
/// quotes, and keeps exactly one place responsible for the encoding.</para>
/// </param>
/// <param name="DequeueCount">
/// How many times this message has been handed out, including now. Azure counts from 1 on first
/// delivery, so a message on its fourth attempt reads 4 and the strict comparison against the
/// default threshold of 3 is what makes that the retiring delivery.
/// </param>
internal sealed record QueueMessageLease(string MessageId, string PopReceipt, string Body, long DequeueCount);

/// <summary>
/// The FS-16 §7 <c>emails</c> queue, as this job needs it: take one, then delete it.
/// </summary>
/// <remarks>
/// <para>A port, not an <c>Azure.Storage.Queues</c> call, and it stays one now that
/// <see cref="AzureEmailQueue"/> exists. The reason is testing: every disposition this job has — sent,
/// duplicate, retired, left for redelivery — is a queue state, and a suite that needed a container to
/// assert them would be run rarely and trusted less. So the branch rows run against a fake and the
/// boundary rows run against a real Azurite, which is the split the converter worker's suite settled
/// on. (There was a second reason once: <c>apps/playground-email/</c> was named in no
/// <c>spec/dependency-policy.json</c> <c>projects</c> list, so a <c>PackageReference</c> from this
/// tree was <c>DEP008</c> and failed the <em>engine's</em> CI. RE-442 widened those rows in the same
/// change that added the reference, which is the rule apps/README.md states.)</para>
/// <para>There is deliberately no <c>Abandon</c> and no <c>Send</c>. Leaving a message alone until its
/// visibility timeout expires is how a failed send is redelivered, and a third verb would invite a
/// redelivery path nothing describes; producing onto this queue is the converter worker's job and
/// never this one's, which is what makes "this service never enqueues a second notification" a fact
/// about the port rather than a claim about its call sites.</para>
/// </remarks>
internal interface IEmailQueue
{
    /// <summary>
    /// Takes the next message, or returns <see langword="null"/> when the queue is empty.
    /// </summary>
    /// <remarks>
    /// An empty queue is what ends a job execution: this is an ACA Job rather than a long-lived
    /// service (FS-16 §1), so the drain runs to completion and the container exits instead of
    /// polling. KEDA starts the next execution when the queue is non-empty again.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the receive.</param>
    /// <returns>The lease, or <see langword="null"/>.</returns>
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a message — the last thing that happens to one this job is finished with.
    /// </summary>
    /// <remarks>
    /// Only ever called for a message that reached a terminal disposition: sent, recognised as a
    /// duplicate of one already sent in this run, retired at the <c>dequeueCount</c> threshold, or
    /// unreadable. A send that failed deliberately leaves the message alone, so the visibility
    /// timeout redelivers it and the threshold is what eventually retires it. Deleting on every path
    /// would make that ladder unreachable and turn one provider outage into one lost notification.
    /// </remarks>
    /// <param name="lease">The lease returned by <see cref="ReceiveAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>A task that completes when the message is gone.</returns>
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken);
}
