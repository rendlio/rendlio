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
    public Task<long?> ApproximateDepthAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (FailNextDepth is { } failure)
        {
            FailNextDepth = null;
            throw failure;
        }

        return Task.FromResult<long?>(_pending.Count);
    }
}
