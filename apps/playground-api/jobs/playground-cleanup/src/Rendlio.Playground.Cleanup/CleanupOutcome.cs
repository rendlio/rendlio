namespace Rendlio.Playground.Cleanup;

/// <summary>
/// What happened to one blob the sweep considered.
/// </summary>
/// <remarks>
/// Every value other than <see cref="Deleted"/> is an ordinary outcome, not a failure: the whole
/// point of re-checking the age at delete time is that a blob the listing called expired may stop
/// being expired, or stop existing, before the delete lands. A storage failure is not in this
/// enum — it leaves the sweep as an exception.
/// </remarks>
internal enum BlobDisposition
{
    /// <summary>The blob was older than the TTL when the delete was evaluated, and is gone.</summary>
    Deleted,

    /// <summary>The listing already showed it inside the TTL window. Never asked about again.</summary>
    RetainedYoung,

    /// <summary>
    /// The listing showed it expired; the service refused the delete because the blob had been
    /// written since. This is the concurrent-conversion case, refused server-side.
    /// </summary>
    RetainedModified,

    /// <summary>
    /// It was gone by the time the delete landed — a second instance of this job, or a caller's
    /// own delete, got there first. Idempotence, observed.
    /// </summary>
    AlreadyGone,

    /// <summary>
    /// The listing carried no <c>LastModified</c>, so its age is unknown and it is left alone. No
    /// released Blob Storage or Azurite omits it; the branch exists because deleting a blob whose
    /// age could not be established would be the one unrecoverable way to be wrong.
    /// </summary>
    Undatable,
}

/// <summary>
/// One container's tally. Counts only — never a blob name.
/// </summary>
/// <remarks>
/// The playground's blob names are <c>{jobId}/…</c> under FS-16 §6, and a job id identifies a
/// caller's upload, so nothing content-derived reaches the log: what is reported is how many blobs
/// fell into each <see cref="BlobDisposition"/>, and the container they were in.
/// </remarks>
internal sealed class ContainerSweep
{
    /// <summary>The container this tally is for.</summary>
    internal required string Container { get; init; }

    /// <summary>
    /// Whether the container exists. A playground that has never taken an upload has no
    /// <c>uploads</c> container, and that is a successful sweep of nothing rather than a failure.
    /// </summary>
    internal required bool Exists { get; init; }

    /// <summary>How many blobs this sweep deleted.</summary>
    internal int Deleted { get; init; }

    /// <summary>How many were inside the TTL window when listed.</summary>
    internal int RetainedYoung { get; init; }

    /// <summary>How many the service refused to delete because they had been written since.</summary>
    internal int RetainedModified { get; init; }

    /// <summary>How many had already been removed by somebody else.</summary>
    internal int AlreadyGone { get; init; }

    /// <summary>How many carried no <c>LastModified</c> and were therefore left alone.</summary>
    internal int Undatable { get; init; }

    /// <summary>How many blobs the listing returned.</summary>
    internal int Considered => Deleted + RetainedYoung + RetainedModified + AlreadyGone + Undatable;
}

/// <summary>
/// The whole run's tally, one <see cref="ContainerSweep"/> per container, in sweep order.
/// </summary>
internal sealed class CleanupOutcome
{
    /// <summary>Creates the outcome.</summary>
    /// <param name="containers">The per-container tallies, in sweep order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="containers"/> is <see langword="null"/>.</exception>
    internal CleanupOutcome(IReadOnlyList<ContainerSweep> containers)
    {
        ArgumentNullException.ThrowIfNull(containers);
        Containers = containers;
    }

    /// <summary>The per-container tallies, in sweep order.</summary>
    internal IReadOnlyList<ContainerSweep> Containers { get; }

    /// <summary>
    /// How many blobs this run deleted — the number
    /// <c>rendlio_play_cleanup_deleted_blobs_total</c> was advanced by.
    /// </summary>
    internal int Deleted => Containers.Sum(container => container.Deleted);

    /// <summary>How many blobs the listings returned across every container.</summary>
    internal int Considered => Containers.Sum(container => container.Considered);

    /// <summary>Whether the run was cut short by cancellation (SIGTERM) rather than finishing.</summary>
    internal bool Cancelled { get; init; }
}
