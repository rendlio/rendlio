using System.Text;
using Azure;
using Azure.Storage.Blobs.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <see cref="UserDelegationSasMinter"/>'s delegation-key cache, executed rather than described —
/// the half of the minter that <see cref="UserDelegationSasTests"/> cannot reach.
/// </summary>
/// <remarks>
/// <para><b>What this covers that the signature tests do not.</b> Those call
/// <c>UserDelegationSasMinter.Sign</c>, which is static and pure by design so the FS-16 §6 policy is
/// asserted with no account at all. Everything above it — asking for a key, sharing one fetch
/// between callers, refusing to remember a failed one, and noticing when a cached one no longer
/// outlasts the SAS it would sign — was reached by no test, and each of those is a real outage if
/// it regresses: a remembered faulted fetch takes signing out for the life of the process, and a
/// stale key that is wrongly reused hands visitors links that are refused at the moment they click
/// them, which surfaces in a browser rather than here.</para>
/// <para><b>No network, no emulator, no skip.</b>
/// <see cref="Fakes.StubBlobService"/> overrides the one <see langword="virtual"/> method the minter
/// calls, so these run on every build — including inside <c>tools/linux-gate</c>, which runs no
/// Azurite. Azurite could not have stood in anyway: it serves <c>getUserDelegationKey</c> only in
/// OAuth mode, over HTTPS, against a real bearer token.</para>
/// </remarks>
public sealed class UserDelegationKeyCacheTests
{
    private const string Account = "placeholderstg";
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";
    private const string ObjectId = "00000000-0000-0000-0000-00000000dead";
    private const string TenantId = "00000000-0000-0000-0000-00000000beef";

    private static readonly Uri ServiceUri = new("https://" + Account + ".blob.core.windows.net");

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ExpiresAt = Now + JobStatusResolver.SasLifetime;

    [Fact]
    public async Task A_fetch_already_in_flight_is_joined_rather_than_repeated()
    {
        // Two polls landing together must cost ONE round trip to the account, not two. The join is
        // decided inside the minter's lock, before its ValueTask is returned, so this is
        // deterministic rather than a race the test hopes to win: the first fetch is provably in
        // flight before the second caller starts, and the second caller has taken its decision by
        // the time MintReadOnlyAsync returns.
        var gate = new TaskCompletionSource<UserDelegationKey>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new StubBlobService(ServiceUri, _ => gate.Task);
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        Task<Uri> first = minter.MintReadOnlyAsync(Grant(), CancellationToken.None).AsTask();
        await service.FirstFetchStarted;
        Task<Uri> second = minter.MintReadOnlyAsync(Grant(), CancellationToken.None).AsTask();

        gate.SetResult(Key(Now + UserDelegationSasMinter.KeyLifetime));
        Uri[] minted = await Task.WhenAll(first, second);

        service.Requests.Count.ShouldBe(1);

        // One key and one grant produce one URL — there is no start time and no nonce in a signature
        // this minter builds, so both callers really were served by the same fetch.
        minted[0].ShouldBe(minted[1]);
    }

    [Fact]
    public async Task A_failed_fetch_is_not_remembered()
    {
        // The cache holds a Task, so a faulted one left in place would fail every later mint with
        // the same stale exception — a transient 503 from the account would take signing out for
        // the life of the process, and the only cure would be a restart. Covers answers false for a
        // faulted task, and this is that claim executed.
        var service = new StubBlobService(
            ServiceUri,
            ordinal => ordinal == 1
                ? Task.FromException<UserDelegationKey>(new RequestFailedException(503, "The service is busy."))
                : Task.FromResult(Key(Now + UserDelegationSasMinter.KeyLifetime)));

        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        await Should.ThrowAsync<RequestFailedException>(
            async () => await minter.MintReadOnlyAsync(Grant(), CancellationToken.None));

        // The failure reached the caller rather than being swallowed into a broken URL, and the next
        // caller starts a new fetch instead of inheriting the corpse of the old one.
        Uri minted = await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);

        minted.Host.ShouldBe(Account + ".blob.core.windows.net");
        service.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_caller_that_gives_up_abandons_its_own_wait_and_not_the_shared_fetch()
    {
        // The fetch belongs to everyone waiting on it, so a client that disconnects must not cancel
        // it out from under the others. That is why FetchAsync passes CancellationToken.None and the
        // caller's token is applied to the wait instead — both halves asserted here.
        var gate = new TaskCompletionSource<UserDelegationKey>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new StubBlobService(ServiceUri, _ => gate.Task);
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        using var abandoned = new CancellationTokenSource();
        Task<Uri> gaveUp = minter.MintReadOnlyAsync(Grant(), abandoned.Token).AsTask();
        await service.FirstFetchStarted;
        Task<Uri> stayed = minter.MintReadOnlyAsync(Grant(), CancellationToken.None).AsTask();

        await abandoned.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(gaveUp);

        gate.SetResult(Key(Now + UserDelegationSasMinter.KeyLifetime));

        // The survivor got its URL from the very fetch the abandoning caller was waiting on — one
        // request, not a second one started after the cancellation.
        (await stayed).AbsolutePath.ShouldBe("/" + JobBlobs.ResultsContainer + "/" + JobBlobs.Result(JobIdentifier));
        service.Requests.Count.ShouldBe(1);

        // CancellationToken.None is the only token with CanBeCanceled false, so this cannot pass
        // with a caller's token in its place.
        service.Requests[0].Token.CanBeCanceled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_key_that_outlasts_the_expiry_by_exactly_the_margin_is_reused()
    {
        // Covers is `>=`, and the boundary is the point of the margin: a key with exactly the margin
        // to spare is still good, so this is the last case that must NOT cost a round trip.
        StubBlobService service = Answering(Key(ExpiresAt + UserDelegationSasMinter.KeyMargin));
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);
        await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);

        service.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_key_that_misses_the_margin_by_a_tick_is_fetched_again()
    {
        // One tick the other side of the same boundary. A SAS whose expiry outruns its delegation
        // key is refused by Azure when the CALLER uses it — nothing fails here, at minting time —
        // so a Covers that rounded this the generous way would hand out links that simply do not
        // work, and no test in this suite would have noticed.
        StubBlobService service = Answering(Key(ExpiresAt + UserDelegationSasMinter.KeyMargin - TimeSpan.FromTicks(1)));
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);
        await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);

        // Twice, because a key that does not cover is never reused — not once cached and then kept.
        service.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task The_window_asked_for_is_the_constants_read_off_the_injected_clock()
    {
        // The two constants only mean anything if they reach the wire, and the clock only means
        // anything if it is the injected one — Now is two years from any real UtcNow, so a minter
        // that read the system clock would miss both assertions by that margin rather than by a
        // tolerance. The start skew is the account and this app disagreeing about "now"; without it
        // a key would be refused for the seconds either side of the boundary.
        StubBlobService service = Answering(Key(Now + UserDelegationSasMinter.KeyLifetime));
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);

        service.Requests[0].StartsOn.ShouldBe(Now - UserDelegationSasMinter.KeyStartSkew);
        service.Requests[0].ExpiresOn.ShouldBe(Now + UserDelegationSasMinter.KeyLifetime);
    }

    [Fact]
    public async Task The_url_is_signed_with_the_key_the_account_actually_answered_with()
    {
        // The join between the two halves: the fetch above and the pure Sign below it. skoid is the
        // delegation key's own object id, so a minter that signed with anything but the key it just
        // fetched could not produce this value.
        const string Fetched = "00000000-0000-0000-0000-0000000fe7c4";

        StubBlobService service = Answering(Key(Now + UserDelegationSasMinter.KeyLifetime, Fetched));
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        Uri minted = await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);
        Dictionary<string, StringValues> query = QueryHelpers.ParseQuery(minted.Query);

        query["skoid"].ToString().ShouldBe(Fetched);
        query["sig"].ToString().ShouldNotBeNullOrWhiteSpace();

        // And the policy survives the trip through MintReadOnlyAsync — read-only, one blob, https.
        // UserDelegationSasTests pins these on Sign directly; here they are asserted on the URL the
        // endpoint would really be handed.
        query["sp"].ToString().ShouldBe("r");
        query["sr"].ToString().ShouldBe("b");
        query["spr"].ToString().ShouldBe("https");
    }

    [Fact]
    public async Task A_grant_naming_no_blob_is_refused_before_the_account_is_asked()
    {
        // The guard is documented on IArtefactSasMinter as an ArgumentException, and it sits ahead
        // of the fetch — so a wiring mistake costs a throw and not a round trip to the account, and
        // no half-built grant can reach a signature.
        StubBlobService service = Answering(Key(Now + UserDelegationSasMinter.KeyLifetime));
        var minter = new UserDelegationSasMinter(service, new StubTimeProvider(Now));

        await Should.ThrowAsync<ArgumentException>(
            async () => await minter.MintReadOnlyAsync(
                new ArtefactGrant(JobBlobs.ResultsContainer, "   ", ExpiresAt),
                CancellationToken.None));

        service.Requests.ShouldBeEmpty();
    }

    /// <summary>A stub that answers every fetch with the same key.</summary>
    /// <param name="key">The key the account hands back.</param>
    /// <returns>The stub service.</returns>
    private static StubBlobService Answering(UserDelegationKey key) =>
        new(ServiceUri, _ => Task.FromResult(key));

    /// <summary>A delegation key of the shape the account issues, with a signable value.</summary>
    /// <param name="signedExpiresOn">
    /// When the key stops working — the value <c>Covers</c> weighs against the SAS expiry plus the
    /// margin, and therefore the only field these tests vary.
    /// </param>
    /// <param name="signedObjectId">The identity the key was issued to; it reaches the URL as <c>skoid</c>.</param>
    /// <returns>A key no service will ever accept a signature from.</returns>
    /// <remarks>
    /// Positional rather than named, and it has to be: the factory carries two overloads whose
    /// parameters have the SAME names in a different order, so every named call is CS0121. The order
    /// below is the one whose third parameter is a time.
    /// </remarks>
    private static UserDelegationKey Key(DateTimeOffset signedExpiresOn, string signedObjectId = ObjectId) =>
        BlobsModelFactory.UserDelegationKey(
            signedObjectId,                                                      // signedObjectId
            TenantId,                                                            // signedTenantId
            Now - UserDelegationSasMinter.KeyStartSkew,                          // signedStartsOn
            signedExpiresOn,                                                     // signedExpiresOn
            "b",                                                                 // signedService
            UserDelegationSasMinter.EmittedSasVersion,                           // signedVersion
            Convert.ToBase64String(Encoding.UTF8.GetBytes("nothing-accepts-me"))); // value

    private static ArtefactGrant Grant() =>
        new(JobBlobs.ResultsContainer, JobBlobs.Result(JobIdentifier), ExpiresAt);
}
