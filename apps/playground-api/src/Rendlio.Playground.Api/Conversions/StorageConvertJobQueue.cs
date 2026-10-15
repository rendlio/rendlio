using Azure.Storage.Queues;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The default <see cref="IConvertJobQueue"/>: one Storage queue, created once per process on first
/// use.
/// </summary>
/// <remarks>
/// <para><b>Base64, and it has to be said out loud.</b> FS-16 §4 specifies a "base64 body per Azure
/// queue convention", and <c>Azure.Storage.Queues</c> 12.x sends the bytes as they are unless told
/// otherwise — while the Functions queue extension on a consuming side decodes base64 by default.
/// Two halves of one queue disagreeing about that is a message the worker cannot read, so the
/// encoding is pinned here on the producing side.</para>
/// <para><b>The service version is pinned, and not for taste.</b> See
/// <see cref="PinnedServiceVersion"/>: unpinned, this client speaks a version no released Azurite
/// answers, which takes the whole developer loop out.</para>
/// <para><b>No visibility timeout and no time-to-live are set.</b> FS-16 §4 puts the 120-second
/// visibility timeout on the CONSUMER ("visibility timeout 120 s is the consumer's concern"), which
/// is where it belongs — it is how long the worker gets before the message comes back, and a
/// producer that set it would be deciding that on the worker's behalf. The message is visible at
/// once and lives for the queue's own default.</para>
/// <para><b>The create-if-absent is shared and carries no caller's cancellation</b>, the same shape
/// as <see cref="BlobUploadStore"/>.</para>
/// </remarks>
internal sealed class StorageConvertJobQueue : IConvertJobQueue
{
    /// <summary>
    /// The Queue Storage REST version this producer speaks, stated rather than inherited from the
    /// SDK default.
    /// </summary>
    /// <remarks>
    /// <para><b>Without this, the documented developer loop cannot enqueue at all.</b> Left to
    /// itself <c>Azure.Storage.Queues</c> 12.27.1 sends its own newest default and every released
    /// Azurite answers <c>400 InvalidHeaderValue</c> (measured). <c>Azure.Data.Tables</c> happens to default
    /// lower, which is why this lane's rate-limit counters have always worked against the emulator
    /// and nothing here caught it.</para>
    /// <para><b>2025-05-05 rather than the newest an emulator understands</b>, because the floor is
    /// what has to hold: it is the ceiling of the oldest Azurite this repo names (3.34.0, the image
    /// <c>apps-ci.yml</c> runs), so it works on that one and on every newer
    /// one, and Azure keeps accepting superseded API versions indefinitely. Create-if-absent and
    /// send-message are the whole surface here and both long predate it.</para>
    /// </remarks>
    internal const QueueClientOptions.ServiceVersion PinnedServiceVersion =
        QueueClientOptions.ServiceVersion.V2025_05_05;

    private readonly QueueServiceClient _service;
    private readonly string _queueName;
    private readonly Lock _gate = new();

    private Task<QueueClient>? _ensured;

    /// <summary>Binds the producer to one queue on one account.</summary>
    /// <param name="service">The service client, built from whichever connection shape is configured.</param>
    /// <param name="queueName">The queue — <c>PLAY_JOBS_QUEUE</c>, <c>convert-jobs</c> by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="queueName"/> is null or blank.</exception>
    internal StorageConvertJobQueue(QueueServiceClient service, string queueName)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);

        _service = service;
        _queueName = queueName;
    }

    /// <inheritdoc />
    public async ValueTask EnqueueAsync(BinaryData payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);

        QueueClient client = await ClientAsync(cancellationToken).ConfigureAwait(false);

        // The four-argument overload, because the two-argument one takes the message as a string:
        // handing it BinaryData would bind the text overload and re-encode the payload.
        await client
            .SendMessageAsync(payload, visibilityTimeout: null, timeToLive: null, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The queue's client, with the create-if-absent done once for the process.</summary>
    private async ValueTask<QueueClient> ClientAsync(CancellationToken cancellationToken)
    {
        Task<QueueClient> ensure;
        lock (_gate)
        {
            ensure = _ensured ??= EnsureAsync();
        }

        try
        {
            // The caller's token is applied to the wait, not to the shared work.
            return await ensure.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch when (ensure.IsFaulted || ensure.IsCanceled)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_ensured, ensure))
                {
                    _ensured = null;
                }
            }

            throw;
        }
    }

    private async Task<QueueClient> EnsureAsync()
    {
        QueueClient client = _service.GetQueueClient(_queueName);

        // CancellationToken.None, deliberately: this task is shared, so a token from whichever
        // caller happened to be first would cancel the others' work too.
        await client.CreateIfNotExistsAsync(cancellationToken: CancellationToken.None).ConfigureAwait(false);
        return client;
    }
}
