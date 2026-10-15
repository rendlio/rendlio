namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The one write FS-16 §3.1 step 11 needs: the §4 message onto the convert-job queue.
/// </summary>
/// <remarks>
/// <para><b>One queue, and the port does not name it.</b> §4 gives the message a <c>mode</c>
/// discriminator rather than giving each ladder a queue, so which queue this is belongs to the
/// adapter's configuration (<c>PLAY_JOBS_QUEUE</c>) and not to a caller's argument. A ladder that
/// could choose its queue would be a ladder that could send a convert job somewhere the worker is
/// not listening.</para>
/// <para><b>The payload arrives composed.</b> Serialising the §4 message is
/// <see cref="ConvertJobMessage"/>'s job, so the adapter under this port cannot change the message's
/// shape while changing how it is sent — the base64 the Azure queue convention wants is an
/// encoding of these bytes, not a second serialisation of the job.</para>
/// <para><b>Who implements it.</b> <see cref="StorageConvertJobQueue"/>, over the app's managed
/// identity, registered only when a storage connection is configured.</para>
/// </remarks>
internal interface IConvertJobQueue
{
    /// <summary>Enqueues one FS-16 §4 message.</summary>
    /// <param name="payload">The message's UTF-8 JSON (<see cref="ConvertJobMessage.ToPayload"/>).</param>
    /// <param name="cancellationToken">Abandons the send.</param>
    /// <returns>A task that completes when the queue has the message.</returns>
    /// <remarks>
    /// Failure is an exception. A 202 promises the job is queued, so a send this service could not
    /// confirm must not become one.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public ValueTask EnqueueAsync(BinaryData payload, CancellationToken cancellationToken);
}
