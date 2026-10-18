namespace Rendlio.Playground.Email.Storage;

/// <summary>
/// The <see cref="IEmailQueue"/> registered when no storage connection is configured: every call
/// fails with an explanation.
/// </summary>
/// <remarks>
/// <para><b>Why an unconfigured job boots at all.</b> Neither <c>PLAY_STORAGE_ACCOUNT</c> nor
/// <c>PLAY_STORAGE_EMULATOR</c> being set is not a boot failure — see
/// <see cref="EmailJobSettings.HasStorage"/> — so the host composes, starts, and registers this. The
/// direction is the converter worker's and it is deliberate: a job with no queue to read cannot do
/// anything useful, but it CAN say so once, in the execution log a human reads, whereas refusing to
/// boot inside Azure Container Apps leaves the reason buried in the platform's own diagnostics. That
/// is the opposite call from the Postmark token, which IS a boot failure, and the difference is what
/// each mistake costs: a job without a token would dequeue every message and spend a delivery of each
/// on it, while a job without a queue consumes nothing.</para>
/// <para><b>Why a throwing implementation rather than no registration.</b> An unregistered dependency
/// fails as an <see cref="InvalidOperationException"/> from the container naming an interface, which
/// reads like a wiring bug. This fails at the first call with the reason, so the state of the service
/// is legible from its own output. It is also what makes the composition testable in full —
/// <see cref="EmailJobHost"/> builds the real graph and the suite replaces exactly this one
/// registration.</para>
/// <para>The failure leaves nothing behind: a <see cref="ReceiveAsync"/> that throws means the drain
/// reports a failed execution and no message was taken, so ACA retries the execution and the queue is
/// untouched.</para>
/// <para>Until RE-442 this type was registered in EVERY configuration, because the adapter behind it
/// could not exist: <c>apps/playground-email/</c> was named in no <c>spec/dependency-policy.json</c>
/// <c>projects</c> list, so the first <c>PackageReference</c> from this tree was <c>DEP008</c> and
/// failed the <em>engine's</em> <c>build.yml</c> for every open PR. That widening and
/// <see cref="AzureEmailQueue"/> landed in one change, which is the rule apps/README.md states —
/// widen in the same change that adds the reference, never after it.</para>
/// </remarks>
internal sealed class UnconfiguredEmailQueue : IEmailQueue
{
    /// <summary>The message every member fails with.</summary>
    internal const string Explanation =
        "The playground-email job has no storage connection, so the FS-16 section 7 'emails' queue "
        + "cannot be reached. Set PLAY_STORAGE_ACCOUNT to the storage account name — the job's "
        + "managed identity needs Storage Queue Data Message Processor on it — or, in the developer "
        + "loop, set PLAY_STORAGE_EMULATOR to an Azurite connection string. Exactly one of the two, "
        + "never both. This is not a boot failure by design: the job starts and says so here rather "
        + "than failing an execution with the reason buried in the platform's diagnostics.";

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken) => throw NotYet();

    /// <inheritdoc />
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken) => throw NotYet();

    private static NotSupportedException NotYet() => new(Explanation);
}
