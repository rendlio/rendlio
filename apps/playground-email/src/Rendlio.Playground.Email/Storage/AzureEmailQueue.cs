using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

namespace Rendlio.Playground.Email.Storage;

/// <summary>
/// The <see cref="IEmailQueue"/> the deployed job runs on: one Storage queue, two verbs.
/// </summary>
/// <remarks>
/// <para><b>The base64 decode is the client's, not this type's.</b>
/// <see cref="EmailStorageClients.Queues"/> builds the client with
/// <c>MessageEncoding = QueueMessageEncoding.Base64</c>, so <see cref="QueueMessage.Body"/> is already
/// the JSON FS-16 §7 quotes and <see cref="QueueMessageLease.Body"/> can be handed straight to
/// <see cref="Jobs.EmailJobMessageParser"/>. That is what the port promises ("already base64-decoded")
/// and this is the one place responsible for it.</para>
/// <para><b>This consumer does not create the queue, and that is deliberate.</b> The producing side
/// does — the converter worker's <c>emails</c> adapter create-if-absents on first send — and FS-16 §7
/// gives this job no such step. It matters more than it looks: a consumer that created its own would
/// turn a producer and a consumer configured onto two different queue names into an empty queue
/// drained forever in silence, with every conversion notification piling up unread on the other one.
/// One that does not makes it a <c>QueueNotFound</c> on the first receive, which
/// <see cref="Jobs.EmailDrain"/> logs and answers with a failed execution. Loud beats tidy, and here
/// the silent shape is a user who is never told their conversion finished.</para>
/// <para><b>A body the SDK cannot decode surfaces as a fault, not as a message.</b> No
/// <c>MessageDecodingFailed</c> handler is registered, so a message that is not valid base64 — a
/// producer bug, since the encoding is pinned on both sides — throws out of
/// <see cref="ReceiveAsync"/> and is logged by the drain. The alternative shapes are both worse: a
/// handler that swallowed it would hide the message behind an apparently empty queue, and one that
/// deleted it would invent a disposition FS-16 does not describe (see <see cref="IEmailQueue"/> on why
/// there is no <c>Abandon</c>). The cost is bounded — the message is invisible for
/// <see cref="EmailJobSettings.VisibilityTimeout"/> after each attempt, and this drain ends on the
/// fault rather than spinning, so KEDA's next execution is the retry.</para>
/// <para><b>Nothing here is retried by hand.</b> The SDK's own pipeline retries a transient transport
/// failure; past that, a receive that fails ends the execution and a delete that fails is recorded by
/// <see cref="Jobs.EmailDrain"/> as the faulted outcome. Neither is a place to add attempts: the whole
/// redelivery ladder — including the <c>dequeueCount</c> threshold that eventually retires a message —
/// is the queue's, and a retry loop inside one lease would spend that ladder without the service ever
/// counting it.</para>
/// </remarks>
internal sealed class AzureEmailQueue : IEmailQueue
{
    private readonly QueueClient _client;
    private readonly TimeSpan _visibilityTimeout;

    /// <summary>Binds the consumer to one queue on one account.</summary>
    /// <param name="service">The service client, built by <see cref="EmailStorageClients.Queues"/>.</param>
    /// <param name="queueName">
    /// The queue — <c>PLAY_EMAILS_QUEUE</c>, <see cref="EmailJobSettings.DefaultEmailsQueue"/> by
    /// default.
    /// </param>
    /// <param name="visibilityTimeout">
    /// How long a received message stays invisible. <see cref="EmailJobSettings.VisibilityTimeout"/> in
    /// every deployed path — a parameter rather than a reach into that static so what the adapter is
    /// actually held to is visible at the composition and therefore assertable there, and so a test can
    /// shorten it to watch a redelivery.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queueName"/> is null or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="visibilityTimeout"/> is not positive.
    /// </exception>
    internal AzureEmailQueue(QueueServiceClient service, string queueName, TimeSpan visibilityTimeout)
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
        // The singular receive, not ReceiveMessages(1). FS-16 §7's rule is ONE transactional email per
        // conversion and the drain enforces it one message at a time, so a batch would be messages held
        // under lease that nothing is yet working on — every one of them burning its visibility window
        // while the first is at the provider.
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
            // unusable body — EmailJobMessageParser refuses it, the drain counts it dropped as
            // `malformed`, and the message is deleted. One line, and the §7 ladder stays reachable.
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
}
