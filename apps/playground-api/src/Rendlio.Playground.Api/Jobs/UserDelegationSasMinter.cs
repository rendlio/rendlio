using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The <see cref="IArtefactSasMinter"/> the deployed service runs on: a user-delegation SAS, signed
/// with a key the app's managed identity asks the account for.
/// </summary>
/// <remarks>
/// <para><b>No account key, and none to hold.</b> FS-16 §6 puts both containers behind "per-job
/// read-only 1h SAS minted by <c>playground-api</c>", and the delegation key is what makes that
/// possible without a credential this service must store, rotate and be trusted not to leak: the
/// identity holds <c>Storage Blob Delegator</c>, the account hands back a key scoped to that
/// identity, and the key expires on its own.</para>
/// <para><b>The key is cached; the signature is not.</b> A delegation key is an account-wide,
/// time-boxed secret that says nothing about which blob is being signed, so fetching one per URL
/// would put a round trip in front of every link in every poll — five of them for a three-page job,
/// on a route an island polls. Each <em>signature</em> is still computed per grant from the
/// caller's own expiry, so "minted per GET" (§3.2) stays a property of the link and not of the
/// key.</para>
/// <para><b>Read-only, one blob, https.</b> <c>sp=r</c> and <c>sr=b</c> come out of
/// <see cref="ArtefactGrant"/> having no permission member and naming exactly one blob, which is
/// where FS-16 §6's policy is decided; <c>spr=https</c> is added here, because a capability URL
/// handed to a browser must not be one a network can read off the wire. <c>UserDelegationSasTests</c>
/// asserts all three against a fabricated key, so the policy is checked on every build even though
/// a real signature needs a storage account (B2-18/B2-20).</para>
/// </remarks>
internal sealed class UserDelegationSasMinter : IArtefactSasMinter
{
    /// <summary>
    /// The <c>sv</c> the pinned SDK puts in the query string — a tripwire, not a setting.
    /// </summary>
    /// <remarks>
    /// <para><b>It cannot be chosen here, and that was measured rather than assumed.</b> Setting
    /// <c>BlobSasBuilder.Version</c> to <see cref="BlobJobStore.ServiceVersion"/>'s wire spelling
    /// produced a URL carrying <c>sv=2026-06-06</c> anyway on <c>Azure.Storage.Blobs</c> 12.29.1:
    /// the builder emits its own default whatever a caller assigns, which also means a SAS version
    /// cannot be downgraded from this side. So the version is a property of the pin, and the pin is
    /// a reviewed decision in the root <c>Directory.Packages.props</c>.</para>
    /// <para><b>Which is why it is written down here.</b> Without the constant, the next package
    /// bump would silently change the format of a capability URL handed to visitors and nothing
    /// would say so; with it, that bump is a red test in <c>UserDelegationSasTests</c> and a line
    /// in a diff. Re-measure and update it together.</para>
    /// <para><b>It is deliberately NOT <see cref="BlobJobStore.ServiceVersion"/>, and the two mean
    /// different things.</b> That one is the REST version this service speaks to the account, held
    /// down to the ceiling of the oldest emulator this repo names so the developer loop works.
    /// This one is the version AZURE uses to validate a signature a browser presents, and Azure
    /// accepts its own current version by construction. The consequence worth knowing: a SAS minted
    /// here would not validate against an emulator, which is one more reason the signature is the
    /// staging leg's to prove (B2-18/B2-20).</para>
    /// </remarks>
    internal const string EmittedSasVersion = "2026-06-06";

    /// <summary>How long a fetched delegation key is asked to live.</summary>
    /// <remarks>
    /// Comfortably longer than <see cref="JobStatusResolver.SasLifetime"/> plus
    /// <see cref="KeyMargin"/> plus <see cref="KeyStartSkew"/> — which is the invariant that lets a
    /// fetch already in flight be reused without re-checking its window, since every window this
    /// minter asks for is the same one hour ahead. Well under the seven days Azure allows: a key
    /// is a secret held in this process's memory, and a shorter one is a smaller thing to hold.
    /// </remarks>
    internal static readonly TimeSpan KeyLifetime = TimeSpan.FromHours(6);

    /// <summary>How far before now a fetched key is asked to start.</summary>
    /// <remarks>
    /// Clock skew between this app and the account: a key that began exactly now would be refused
    /// for the seconds either side of the boundary on which the two disagree.
    /// </remarks>
    internal static readonly TimeSpan KeyStartSkew = TimeSpan.FromMinutes(5);

    /// <summary>How much of a key's remaining life must outlast the SAS it signs.</summary>
    /// <remarks>
    /// A SAS whose expiry is past its delegation key's is refused by the service at the moment the
    /// caller uses it, not at the moment it is minted — so the caller holds a link that simply does
    /// not work. The margin is what keeps a key that only just covers an expiry out of use.
    /// </remarks>
    internal static readonly TimeSpan KeyMargin = TimeSpan.FromMinutes(5);

    private readonly BlobServiceClient _service;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();

    private Task<UserDelegationKey>? _key;

    /// <summary>Creates the minter over an already-authenticated service client.</summary>
    /// <param name="service">
    /// The blob service the grants name containers in. Its credential must be able to ask for a
    /// delegation key — in Azure, the <c>Storage Blob Delegator</c> role on the account.
    /// </param>
    /// <param name="time">The clock a delegation key's own window is measured from.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal UserDelegationSasMinter(BlobServiceClient service, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(time);

        _service = service;
        _time = time;
    }

    /// <inheritdoc />
    public async ValueTask<Uri> MintReadOnlyAsync(ArtefactGrant grant, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(grant.Container);
        ArgumentException.ThrowIfNullOrWhiteSpace(grant.BlobName);

        UserDelegationKey key = await KeyAsync(grant.ExpiresAt, cancellationToken).ConfigureAwait(false);

        return Sign(_service.Uri, _service.AccountName, key, grant);
    }

    /// <summary>Signs one grant into one URL.</summary>
    /// <param name="blobServiceUri">The account's blob service endpoint.</param>
    /// <param name="accountName">The account the delegation key was issued for.</param>
    /// <param name="key">The delegation key.</param>
    /// <param name="grant">What the URL may reach, and until when.</param>
    /// <returns>An absolute URL carrying the signature.</returns>
    /// <remarks>
    /// Separated from the fetch above so that the policy — which permission, which resource, which
    /// protocol, which expiry — is a pure function of the grant and can be asserted without a
    /// storage account. That is the half a code change could silently get wrong; the fetch is the
    /// half only a real account can prove.
    /// </remarks>
    internal static Uri Sign(Uri blobServiceUri, string accountName, UserDelegationKey key, ArtefactGrant grant)
    {
        var blob = new BlobUriBuilder(blobServiceUri)
        {
            BlobContainerName = grant.Container,
            BlobName = grant.BlobName,
        };

        var sas = new BlobSasBuilder(BlobSasPermissions.Read, grant.ExpiresAt)
        {
            BlobContainerName = grant.Container,
            BlobName = grant.BlobName,

            // "b" — one blob. Never "c" (the container, which holds every other visitor's output)
            // and never a directory. The builder would infer it from BlobName; it is stated because
            // this is the line FS-16 §6's "per-job" lives on.
            Resource = "b",
            Protocol = SasProtocol.Https,

            // No Version: 12.29.1's builder emits its own whatever is assigned here — measured, and
            // recorded on EmittedSasVersion, which is what turns a package bump into a red test.
        };

        // No StartsOn: a grant carries an expiry and nothing else, so the URL is valid from the
        // moment it is minted. Adding a start would need a second clock reading and a second skew
        // allowance to protect a caller from a link that does not work yet.
        blob.Sas = sas.ToSasQueryParameters(key, accountName);

        return blob.ToUri();
    }

    /// <summary>A delegation key whose window covers <paramref name="expiresAt"/>.</summary>
    private async ValueTask<UserDelegationKey> KeyAsync(
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        Task<UserDelegationKey> fetch;
        lock (_gate)
        {
            if (_key is null || !Covers(_key, expiresAt))
            {
                _key = FetchAsync();
            }

            fetch = _key;
        }

        // The caller's token is applied to the wait, not to the shared fetch: a caller that gave up
        // must leave the fetch alone, because it is still the right answer for everyone waiting on
        // it. A fetch that FAILED is not remembered — Covers answers false for a faulted task, so
        // the next caller starts a new one and a transient 503 does not take signing out for the
        // life of the process.
        return await fetch.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a fetch can be reused for a SAS expiring at <paramref name="expiresAt"/>.</summary>
    /// <remarks>
    /// A fetch still in flight counts, and that is sound rather than optimistic: every window this
    /// minter asks for is <see cref="KeyLifetime"/> ahead of a fetch that started moments ago,
    /// while every expiry it is asked to cover is <see cref="JobStatusResolver.SasLifetime"/> ahead
    /// of now — and the first exceeds the second by more than <see cref="KeyMargin"/> plus
    /// <see cref="KeyStartSkew"/>. <c>UserDelegationSasTests</c> pins that inequality.
    /// </remarks>
    private static bool Covers(Task<UserDelegationKey> fetch, DateTimeOffset expiresAt) =>
        !fetch.IsCompleted
        || (fetch.IsCompletedSuccessfully && fetch.Result.SignedExpiresOn >= expiresAt + KeyMargin);

    private async Task<UserDelegationKey> FetchAsync()
    {
        DateTimeOffset now = _time.GetUtcNow();

        // CancellationToken.None, deliberately: this task is shared, so a token from whichever
        // caller happened to be first would abandon the others' work too.
        Response<UserDelegationKey> fetched = await _service
            .GetUserDelegationKeyAsync(now - KeyStartSkew, now + KeyLifetime, CancellationToken.None)
            .ConfigureAwait(false);

        return fetched.Value;
    }
}
