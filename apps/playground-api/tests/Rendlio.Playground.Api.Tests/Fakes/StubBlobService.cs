using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// One <c>GetUserDelegationKeyAsync</c> call, as <see cref="StubBlobService"/> saw it.
/// </summary>
/// <param name="StartsOn">The window start asked for — the clock reading less the start skew.</param>
/// <param name="ExpiresOn">The window end asked for — the clock reading plus the key lifetime.</param>
/// <param name="Token">
/// The token the caller passed. The delegation-key fetch is shared between callers, so this is
/// expected to be <see cref="CancellationToken.None"/> and never any one caller's.
/// </param>
internal sealed record DelegationKeyRequest(
    DateTimeOffset? StartsOn,
    DateTimeOffset ExpiresOn,
    CancellationToken Token);

/// <summary>
/// A <see cref="BlobServiceClient"/> that hands out delegation keys from a test instead of from an
/// account — the seam that makes <c>UserDelegationSasMinter</c>'s key cache executable with no
/// network.
/// </summary>
/// <remarks>
/// <para><b>The SDK's own mocking seam, verified against the pin rather than assumed.</b>
/// <see cref="BlobServiceClient"/> is unsealed and
/// <see cref="BlobServiceClient.GetUserDelegationKeyAsync(DateTimeOffset?, DateTimeOffset, CancellationToken)"/>
/// is <see langword="virtual"/> and not sealed on <c>Azure.Storage.Blobs</c> 12.29.1 — checked by
/// reflection over the pinned assembly, because a base method that turned out to be non-virtual
/// would make every assertion below vacuous rather than red.</para>
/// <para><b>Constructed over a real service URI, not the protected empty constructor.</b> The
/// anonymous-access <c>BlobServiceClient(Uri, BlobClientOptions)</c> overload gives the stub a real
/// <see cref="BlobServiceClient.Uri"/> and <see cref="BlobServiceClient.AccountName"/> without a
/// credential, which is what lets a test drive <c>MintReadOnlyAsync</c> all the way to a signed URL
/// — the fetch and the signing joined up, rather than each half proved on its own. No request is
/// ever put on a pipeline: the one method the minter calls is overridden here.</para>
/// <para><b>Every response is decided by the caller, per call ordinal.</b> That is what lets one
/// test fault the first fetch and satisfy the second, and another hold the first open on a
/// <see cref="TaskCompletionSource{TResult}"/> until it has proved a second caller joined it.</para>
/// </remarks>
internal sealed class StubBlobService : BlobServiceClient
{
    private readonly Func<int, Task<UserDelegationKey>> _respond;
    private readonly List<DelegationKeyRequest> _requests = [];
    private readonly TaskCompletionSource _firstFetchStarted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Lock _gate = new();

    /// <summary>Creates a stub over <paramref name="serviceUri"/>.</summary>
    /// <param name="serviceUri">
    /// The account endpoint. It is real enough to name an account and to be signed against, and it
    /// is never dialled.
    /// </param>
    /// <param name="respond">
    /// What the account answers, by 1-based call ordinal. Return a pending task to hold a fetch
    /// open; return a faulted one to make it fail.
    /// </param>
    internal StubBlobService(Uri serviceUri, Func<int, Task<UserDelegationKey>> respond)
        : base(serviceUri)
    {
        ArgumentNullException.ThrowIfNull(respond);

        _respond = respond;
    }

    /// <summary>Every delegation-key request the stub has been asked for, in order.</summary>
    /// <remarks>
    /// A snapshot under the lock: the tests that matter here start two callers at once, and a list
    /// read while another thread appends to it is a flake rather than a finding.
    /// </remarks>
    internal IReadOnlyList<DelegationKeyRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Completes once the first fetch has entered the stub.</summary>
    /// <remarks>
    /// The alternative is a sleep, and a sleep is what turns "the second caller joined the fetch
    /// already in flight" into a test that passes for the wrong reason on a loaded box. Awaiting
    /// this means the fetch is provably in flight before the second caller is started — and the
    /// second caller's decision to join it is taken synchronously, before its <c>ValueTask</c> is
    /// returned, so no second wait is needed after it.
    /// </remarks>
    internal Task FirstFetchStarted => _firstFetchStarted.Task;

    /// <inheritdoc />
    public override async Task<Response<UserDelegationKey>> GetUserDelegationKeyAsync(
        DateTimeOffset? startsOn,
        DateTimeOffset expiresOn,
        CancellationToken cancellationToken = default)
    {
        int ordinal;
        lock (_gate)
        {
            _requests.Add(new DelegationKeyRequest(startsOn, expiresOn, cancellationToken));
            ordinal = _requests.Count;
        }

        _firstFetchStarted.TrySetResult();

        return new KeyResponse(await _respond(ordinal).ConfigureAwait(false));
    }

    /// <summary>The delegation key, wrapped in the shape the SDK returns it in.</summary>
    /// <remarks>
    /// <c>Response.FromValue</c> needs a raw <see cref="Response"/> and <c>Azure.Core</c>'s mock one
    /// lives in a test-framework package this lane does not reference (a new package is an M1-queue
    /// item — <c>apps/README.md</c>, "Dependencies"). Subclassing <see cref="Response{T}"/> costs
    /// two members instead, and the raw response is genuinely absent rather than faked: the minter
    /// reads <see cref="Response{T}.Value"/> and nothing else, so a caller that reached for the
    /// transport should say so loudly.
    /// </remarks>
    /// <param name="value">The key the account answered with.</param>
    private sealed class KeyResponse(UserDelegationKey value) : Response<UserDelegationKey>
    {
        /// <inheritdoc />
        public override UserDelegationKey Value { get; } = value;

        /// <inheritdoc />
        public override Response GetRawResponse() =>
            throw new NotSupportedException("The stub answers no HTTP request, so there is no raw response.");
    }
}
