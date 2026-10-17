using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests.Fakes;

/// <summary>
/// An <see cref="IJobQueue"/> backed by a list, so every FS-16 §4 queue state is a fixture.
/// </summary>
/// <remarks>
/// Hand-written rather than a mocking framework: the whole of it is below, and this lane's dependency
/// rule asks for an M1-queue item per package (apps/README.md, "Dependencies"). It also records what
/// was deleted, which is half of what the poison and step-9 rows assert.
/// </remarks>
internal sealed class InMemoryJobQueue : IJobQueue
{
    private readonly Queue<QueueMessageLease> _pending = new();
    private readonly List<QueueMessageLease> _deleted = [];
    private readonly TaskCompletionSource _depthEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Messages deleted, in the order they were deleted.</summary>
    internal IReadOnlyList<QueueMessageLease> Deleted => _deleted;

    /// <summary>How many messages are still waiting.</summary>
    internal int PendingCount => _pending.Count;

    /// <summary>Set to have <see cref="ReceiveAsync"/> throw once, then behave normally.</summary>
    internal Exception? FailNextReceive { get; set; }

    /// <summary>
    /// Set to have <see cref="ApproximateDepthAsync"/> throw once, then behave normally — the FS-16
    /// §9 gauge's "the depth could not be read" path.
    /// </summary>
    internal Exception? FailNextDepth { get; set; }

    /// <summary>
    /// Set to have <see cref="ApproximateDepthAsync"/> block until its token is cancelled, which is
    /// the shape a metadata request still in flight when the host shuts down takes.
    /// </summary>
    internal bool HangDepthUntilCancelled { get; set; }

    /// <summary>
    /// Completes the first time <see cref="ApproximateDepthAsync"/> is entered.
    /// </summary>
    /// <remarks>
    /// A caller that stops the poller has to know the poll actually STARTED, or it proves nothing: a
    /// stopping token cancelled before the loop's condition is first evaluated takes no reading at
    /// all, and a row asserting "no reading" would then be green for a reason that has nothing to do
    /// with the code under test. Continuations run asynchronously so a waiter cannot resume inside
    /// the fake and re-enter it.
    /// </remarks>
    internal Task DepthEntered => _depthEntered.Task;

    /// <summary>Enqueues a message.</summary>
    /// <param name="body">The (already base64-decoded) JSON body.</param>
    /// <param name="dequeueCount">FS-16 §4's <c>dequeueCount</c>; 1 on first delivery.</param>
    /// <returns>The lease that <see cref="ReceiveAsync"/> will hand out.</returns>
    internal QueueMessageLease Enqueue(string body, long dequeueCount = 1)
    {
        var lease = new QueueMessageLease(
            $"message-{_pending.Count + _deleted.Count + 1}",
            "pop-receipt",
            body,
            dequeueCount);

        _pending.Enqueue(lease);
        return lease;
    }

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (FailNextReceive is { } failure)
        {
            FailNextReceive = null;
            throw failure;
        }

        return Task.FromResult(_pending.Count == 0 ? null : _pending.Dequeue());
    }

    /// <inheritdoc />
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lease);

        cancellationToken.ThrowIfCancellationRequested();
        _deleted.Add(lease);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<long?> ApproximateDepthAsync(CancellationToken cancellationToken)
    {
        _depthEntered.TrySetResult();
        cancellationToken.ThrowIfCancellationRequested();

        if (FailNextDepth is { } failure)
        {
            FailNextDepth = null;
            throw failure;
        }

        if (HangDepthUntilCancelled)
        {
            // Never completes on its own: the only way out is the caller's own shutdown, which is
            // exactly the OperationCanceledException the monitor treats differently from a fault.
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }

        return _pending.Count;
    }
}
