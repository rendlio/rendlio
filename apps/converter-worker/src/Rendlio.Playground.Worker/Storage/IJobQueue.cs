namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// One message the worker holds a lease on.
/// </summary>
/// <param name="MessageId">The queue's identifier for the message. Needed to delete it.</param>
/// <param name="PopReceipt">
/// The receipt proving this consumer holds the current lease. A delete without it is refused by the
/// service, which is what stops a replica whose visibility timeout expired from deleting a message
/// another replica is now working on.
/// </param>
/// <param name="Body">
/// The message body as JSON text, <b>already base64-decoded</b>.
/// <para>FS-16 §4 says "JSON body (base64 as per Azure queue convention)", and that encoding is the
/// transport's business, not the contract's: the adapter sets
/// <c>QueueClientOptions.MessageEncoding = QueueMessageEncoding.Base64</c> and the SDK decodes.
/// Putting the decode behind this port keeps <see cref="Jobs.JobMessageParser"/> testable against the
/// JSON FS-16 actually quotes, and keeps exactly one place responsible for the encoding.</para>
/// </param>
/// <param name="DequeueCount">
/// How many times this message has been handed out, including now. FS-16 §4: <c>dequeueCount &gt; 3</c>
/// is poison. Azure counts from 1 on first delivery, so a message on its fourth attempt reads 4 and
/// the strict comparison against the default threshold of 3 is what makes that the poison delivery.
/// </param>
internal sealed record QueueMessageLease(string MessageId, string PopReceipt, string Body, long DequeueCount);

/// <summary>
/// The FS-16 §4 <c>conversions</c> queue, as the worker needs it: take one, then delete it.
/// </summary>
/// <remarks>
/// <para>A port, not an <c>Azure.Storage.Queues</c> call, because every FS-16 §5 branch — poison, the
/// hard kill, each exit-code row — is a queue state, and a suite that needed a container to assert
/// them would be run rarely and trusted less. It was also the lane's dependency rule when B2-04
/// landed: <c>apps/converter-worker/</c> was named in no <c>spec/dependency-policy.json</c>
/// <c>projects</c> list, so a <c>PackageReference</c> from this tree was <c>DEP008</c> and failed the
/// <em>engine's</em> CI (apps/README.md, "Dependencies"). RE-358 widened those rows and
/// <see cref="AzureJobQueue"/> is what the deployed worker now gets — the port stayed, because the
/// first reason did not go away.</para>
/// <para>There is deliberately no <c>Abandon</c>. FS-16 gives the worker two dispositions — delete the
/// message (step 9) or leave it alone and let the 120-second visibility timeout redeliver it — and a
/// third verb would invite a redelivery path the FS does not describe. <see cref="ApproximateDepthAsync"/>
/// is not a third disposition: it decides nothing about a message and is here because FS-16 §9's
/// <c>rendlio_play_queue_depth</c> gauge has to come from somewhere, and this port is the only thing
/// in the worker that can see the queue.</para>
/// </remarks>
internal interface IJobQueue
{
    /// <summary>
    /// Takes the next message, or returns <see langword="null"/> when the queue is empty.
    /// </summary>
    /// <remarks>
    /// The lease runs for <see cref="WorkerSettings.VisibilityTimeout"/> — 120 s, which FS-16 §4 pins
    /// above the 90-second hard kill so a message cannot reappear while its own child process is
    /// still alive.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the receive.</param>
    /// <returns>The lease, or <see langword="null"/>.</returns>
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a message — FS-16 §5 step 9, and the last thing the poison path does.
    /// </summary>
    /// <remarks>
    /// Only ever called for a job that reached a terminal outcome: an unexpected worker-side failure
    /// deliberately leaves the message alone, so the visibility timeout redelivers it and the FS-16 §4
    /// <c>dequeueCount</c> ladder is what eventually retires it. Deleting on every path would make
    /// that ladder unreachable and turn one bad minute into one lost job.
    /// </remarks>
    /// <param name="lease">The lease returned by <see cref="ReceiveAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>A task that completes when the message is gone.</returns>
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken);

    /// <summary>
    /// How many messages are waiting, as nearly as the queue can say — the source of FS-16 §9's
    /// <c>rendlio_play_queue_depth</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Approximate is the honest word and not a hedge.</b> Azure Storage reports a queue's
    /// message count from cached metadata, it includes messages that are currently invisible, and it
    /// is stale by the time it is read. A gauge is exactly the right instrument for that kind of
    /// number and a counter would not be.</para>
    /// <para><b><see langword="null"/> means "could not be read", which is not zero.</b> Zero says
    /// the queue is empty, which is what an autoscaling decision is made on; a storage fault that
    /// answered zero would make an outage look like an idle service at the moment the backlog is
    /// growing. <see cref="Diagnostics.QueueDepthMonitor"/> withdraws the gauge for the null and
    /// reports the number for everything else.</para>
    /// </remarks>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The approximate message count, or <see langword="null"/> when it is unknown.</returns>
    public Task<long?> ApproximateDepthAsync(CancellationToken cancellationToken);
}
