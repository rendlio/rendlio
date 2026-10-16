namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// One read-only, single-blob, time-boxed grant: everything a SAS URL is allowed to be here.
/// </summary>
/// <param name="Container">One of the two FS-16 §6 containers.</param>
/// <param name="BlobName">The blob within it. One blob — never a prefix and never the container.</param>
/// <param name="ExpiresAt">
/// When the grant stops working. FS-16 §3.2 fixes this at one hour from the GET that minted it, and
/// FAMILY-CONTRACTS states the consequence as a product promise: "result links die at 1h TTL by
/// design".
/// </param>
/// <remarks>
/// There is no permission member, and that is the design: read is the only thing this record can
/// express, so no caller of <see cref="IArtefactSasMinter"/> is in a position to ask for write or
/// delete on a container that also holds another visitor's workbook.
/// </remarks>
internal readonly record struct ArtefactGrant(string Container, string BlobName, DateTimeOffset ExpiresAt);

/// <summary>
/// Mints the per-GET SAS URLs a <c>done</c> job answers with (FS-16 §3.2, §6).
/// </summary>
/// <remarks>
/// <para><b>User-delegation SAS, never an account key.</b> §6 puts both containers behind
/// "per-job read-only 1h SAS minted by <c>playground-api</c>", and the plan spells the mechanism:
/// the app's managed identity holds <c>Storage Blob Delegator</c>, asks the account for a user
/// delegation key, and signs with that. An account key would be a credential this service must
/// hold, rotate and leak; a delegation key is scoped to the identity and expires on its own.</para>
/// <para><b>Minted per GET, so the port is a call and not a cache.</b> Two polls of the same job
/// return two URLs with two expiries. That is what makes the one-hour TTL a property of the link the
/// caller is holding rather than of the job.</para>
/// <para><b>Why it is a port at all.</b> Whether Azure ACCEPTS a signature is the one part of this
/// endpoint that cannot be exercised without a storage account, and the lane's emulator cannot
/// stand in: Azurite implements <c>getUserDelegationKey</c>, but only in OAuth mode, which it
/// serves over HTTPS and only against a bearer token carrying <c>oid</c> and <c>tid</c> claims —
/// measured against Azurite 3.36.0, whose handler decodes exactly those. So the policy — read-only,
/// one blob, one hour — lives above this line where the endpoint's grants are asserted on every
/// build, <see cref="UserDelegationSasMinter"/> below it has its produced query string asserted
/// against a fabricated key on every build too, and what is left for the staging leg (B2-18/B2-20)
/// is the acceptance. The two blob READS on <see cref="IJobStore"/> are not in that position: they
/// run against Azurite on every CI run.</para>
/// </remarks>
internal interface IArtefactSasMinter
{
    /// <summary>Mints a read-only URL for one blob.</summary>
    /// <param name="grant">What the URL may reach, and until when.</param>
    /// <param name="cancellationToken">Abandons the mint.</param>
    /// <returns>An absolute URL carrying the signature.</returns>
    /// <exception cref="ArgumentException"><paramref name="grant"/> names no container or no blob.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public ValueTask<Uri> MintReadOnlyAsync(ArtefactGrant grant, CancellationToken cancellationToken);
}
