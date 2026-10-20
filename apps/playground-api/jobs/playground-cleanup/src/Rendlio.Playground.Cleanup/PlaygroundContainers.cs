namespace Rendlio.Playground.Cleanup;

/// <summary>
/// The blob containers this job may touch, and the ones it may never touch.
/// </summary>
/// <remarks>
/// <para>Constants rather than settings, deliberately. FS-16 §6 names the two containers the TTL
/// applies to — "deletes every blob under <c>uploads/</c> and <c>results/</c>" — and a job that
/// took its container list from configuration could be pointed at a third one by a typo in a
/// Bicep parameter. The blast radius of this process is a delete, so the list is code that a
/// reviewer reads.</para>
/// <para><see cref="NeverSwept"/> is the same argument from the other side. <c>samples</c> is the
/// FS-16 §3.3 public-read gallery, which is seeded once and read forever, and
/// <c>corpus-inbox</c> accumulates by design (FAMILY-CONTRACTS). Neither is derivable from
/// <see cref="Swept"/> — the point is that the two lists are held against each other by a test,
/// so a future container added to <see cref="Swept"/> has to be a deliberate edit rather than a
/// widened glob.</para>
/// </remarks>
internal static class PlaygroundContainers
{
    /// <summary>The FS-16 §6 upload container: <c>uploads/{jobId}/…</c>.</summary>
    internal const string Uploads = "uploads";

    /// <summary>The FS-16 §6 artefact container: <c>results/{jobId}/…</c>.</summary>
    internal const string Results = "results";

    /// <summary>The FS-16 §3.3 public-read sample gallery. Seeded once; never swept.</summary>
    internal const string Samples = "samples";

    /// <summary>The opt-in corpus drop, which accumulates by design (FAMILY-CONTRACTS).</summary>
    internal const string CorpusInbox = "corpus-inbox";

    /// <summary>The containers the TTL applies to, in sweep order.</summary>
    internal static IReadOnlyList<string> Swept { get; } = [Uploads, Results];

    /// <summary>The playground containers this job must leave alone, whatever their contents' age.</summary>
    internal static IReadOnlyList<string> NeverSwept { get; } = [Samples, CorpusInbox];
}
