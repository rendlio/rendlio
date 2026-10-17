using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The <see cref="IJobQueue"/> the deployed worker runs on: one Storage queue, two verbs.
/// </summary>
/// <remarks>
/// <para><b>The base64 decode is the client's, not this type's.</b>
/// <see cref="StorageClients.Queues"/> builds the client with
/// <c>MessageEncoding = QueueMessageEncoding.Base64</c>, so <see cref="QueueMessage.Body"/> is already
/// the JSON FS-16 §4 quotes and <see cref="QueueMessageLease.Body"/> can be handed straight to
/// <see cref="Jobs.JobMessageParser"/>. That is what the port promises ("already base64-decoded") and
/// this is the one place responsible for it.</para>
/// <para><b>This consumer does not create the queue, and that is deliberate.</b> The producing side
/// does (the API's <c>StorageConvertJobQueue</c> create-if-absents on first send), and FS-16 gives the
/// worker no such step. It matters more than it looks: the two halves of this lane do not currently
/// agree on a default queue name — the API's <c>PLAY_JOBS_QUEUE</c> defaults to <c>convert-jobs</c>
/// as an FS-16 [OPEN], this worker's <c>PLAY_CONVERSIONS_QUEUE</c> to FS-16 §4's <c>conversions</c>
/// (W-OPEN-6 in the lane README) — so a revision that left both at their defaults has a producer and
/// a consumer on two different queues. A consumer that created its own would make that an empty queue
/// polled forever in silence; one that does not makes it a <c>QueueNotFound</c> on the first receive,
/// which <see cref="Jobs.ConversionWorker"/> logs as an error and retries. Loud beats tidy.</para>
/// <para><b>A body the SDK cannot decode surfaces as a fault, not as a message.</b> No
/// <c>MessageDecodingFailed</c> handler is registered, so a message that is not valid base64 — a
/// producer bug, since FS-16 §4 fixes the encoding — throws out of <see cref="ReceiveAsync"/> and is
/// logged by the consumer loop. The alternative shapes are both worse: a handler that swallowed it
/// would hide the message behind an apparently empty queue, and one that deleted it would invent a
/// disposition FS-16 does not describe (see <see cref="IJobQueue"/> on why there is no
/// <c>Abandon</c>). The cost is bounded — the message is invisible for the visibility timeout after
/// each attempt, so it costs one failed receive every <see cref="WorkerSettings.VisibilityTimeout"/>
/// and the queue keeps draining around it.</para>
/// </remarks>
internal sealed class AzureJobQueue : IJobQueue
{
    private readonly QueueClient _client;
    private readonly TimeSpan _visibilityTimeout;

    /// <summary>Binds the consumer to one queue on one account.</summary>
    /// <param name="service">The service client, built by <see cref="StorageClients.Queues"/>.</param>
    /// <param name="queueName">
    /// The queue — <c>PLAY_CONVERSIONS_QUEUE</c>, <see cref="WorkerSettings.DefaultConversionsQueue"/>
    /// by default.
    /// </param>
    /// <param name="visibilityTimeout">
    /// How long a received message stays invisible. <see cref="WorkerSettings.VisibilityTimeout"/> in
    /// every deployed path — a parameter rather than a reach into that static for the reason
    /// <c>WorkerHost</c>'s <see cref="Cli.CliRunner"/> registration gives: what the adapter is actually
    /// held to should be visible at the composition, and therefore assertable there.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queueName"/> is null or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="visibilityTimeout"/> is not positive.
    /// </exception>
    internal AzureJobQueue(QueueServiceClient service, string queueName, TimeSpan visibilityTimeout)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(visibilityTimeout, TimeSpan.Zero);

        _client = service.GetQueueClient(queueName);
        _visibilityTimeout = visibilityTimeout;
    }

    /// <inheritdoc />
    public async Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken)
    {
        // The singular receive, not ReceiveMessages(1): one message per replica is the KEDA contract
        // (queueLength: 1) and the memory budget, so asking for one is the honest request.
        QueueMessage? message = await _client
            .ReceiveMessageAsync(_visibilityTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (message is null)
        {
            return null;
        }

        return new QueueMessageLease(
            message.MessageId,
            message.PopReceipt,

            // A message with no body at all is not a shape FS-16 describes, and it must not become a
            // NullReferenceException here: as the empty string it goes down the same path as any other
            // unusable body — JobMessageParser refuses it, the job is retired with a written status,
            // and the message is deleted. One line, and the §4 ladder stays reachable.
            message.Body?.ToString() ?? string.Empty,
            message.DequeueCount);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lease);

        await _client
            .DeleteMessageAsync(lease.MessageId, lease.PopReceipt, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A fault is thrown rather than answered as <see langword="null"/>, which is the same judgement
    /// the rest of this adapter makes: <see cref="Diagnostics.QueueDepthMonitor"/> is the one place
    /// that decides what an unreadable depth does to the gauge, and it withdraws it and logs. An
    /// adapter that swallowed the fault here would make a queue that cannot be reached
    /// indistinguishable from one whose count is genuinely unknown, and take the log with it.
    /// </remarks>
    public async Task<long?> ApproximateDepthAsync(CancellationToken cancellationToken)
    {
        // Queue metadata, not a message read: no lease is taken and nothing becomes invisible, which
        // is why polling it on a timer is safe next to the consumer's own receive loop.
        QueueProperties properties = await _client
            .GetPropertiesAsync(cancellationToken)
            .ConfigureAwait(false);

        return properties.ApproximateMessagesCountLong;
    }
}
