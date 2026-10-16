namespace Rendlio.Playground.Email.Storage;

/// <summary>
/// The <see cref="IEmailQueue"/> registered until the <c>Azure.Storage.Queues</c> adapter lands:
/// every call fails with an explanation.
/// </summary>
/// <remarks>
/// <para><b>Why the job ships without its queue adapter.</b> Everything FS-16 §7 asks for — the
/// message shape, the dedupe rule, the retirement threshold, the template, the Postmark request and
/// the reading of its response — is here and tested. What is missing is the
/// <c>Azure.Storage.Queues</c> implementation of one port, and it is missing for a reason outside
/// this service: <c>apps/playground-email/</c> is named in no <c>spec/dependency-policy.json</c>
/// <c>projects</c> list, so the first <c>PackageReference</c> from this tree is <c>DEP008</c> and
/// fails the <em>engine's</em> <c>build.yml</c> for every open PR (apps/README.md, "Dependencies":
/// "Filing the lane PR first just makes the engine's CI red for everyone"). <c>spec/</c> is M1-owned
/// and this lane may not edit it, so the widening is an M1-queue item and the adapter is the work
/// item that consumes it. The converter worker's own storage sat behind exactly this shape for the
/// same reason.</para>
/// <para><b>Why a throwing implementation rather than no registration.</b> An unregistered dependency
/// fails as an <see cref="InvalidOperationException"/> from the container naming an interface, which
/// reads like a wiring bug. This fails at the first call with the reason, so the state of the service
/// is legible from its own output. It is also what makes the composition testable in full —
/// <see cref="EmailJobHost"/> builds the real graph and the suite replaces exactly this one
/// registration.</para>
/// <para>The failure leaves nothing behind: a <see cref="ReceiveAsync"/> that throws means the drain
/// reports a failed execution and no message was taken, so ACA retries the execution and the queue is
/// untouched.</para>
/// </remarks>
internal sealed class UnconfiguredEmailQueue : IEmailQueue
{
    /// <summary>The message every member fails with.</summary>
    internal const string Explanation =
        "The playground-email job has no queue adapter yet: Azure.Storage.Queues cannot be "
        + "referenced from apps/playground-email/ until spec/dependency-policy.json names its "
        + "project directories (DEP008), which is an M1-queue change this lane may not make. Until "
        + "the adapter lands this job composes and starts, and the FS-16 §7 contract runs only "
        + "against an injected port.";

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken) => throw NotYet();

    /// <inheritdoc />
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken) => throw NotYet();

    private static NotSupportedException NotYet() => new(Explanation);
}
