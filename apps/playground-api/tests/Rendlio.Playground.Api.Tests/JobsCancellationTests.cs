using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// What the two FS-16 §3.2 ports do with a token that is already cancelled, and why the direction
/// of the answer is the whole point.
/// </summary>
/// <remarks>
/// <para><b>Both ports document an <see cref="OperationCanceledException"/> and neither had a test
/// for it.</b> On <see cref="IJobStore"/> that is not tidiness: the two reads answer absence as
/// <see langword="null"/> / <see langword="false"/>, and FS-16 §3.2 turns those into a <c>404</c>
/// that a caller cannot tell from expiry. So a cancellation that came back as absence rather than
/// as a throw would tell an island its job is gone — while the job is still converting — and it
/// would do it on exactly the requests a loaded service cancels. The assertions below are therefore
/// as much about what is NOT returned as about what is thrown.</para>
/// <para><b>No emulator, and none needed.</b> The pipeline gives up before the transport, so the
/// account named here is never dialled and these run everywhere the suite does — including
/// <c>tools/linux-gate</c>'s container, which stands up no storage.</para>
/// </remarks>
public sealed class JobsCancellationTests
{
    private const string Account = "example";
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly Uri ServiceUri = new("https://" + Account + ".blob.core.windows.net");

    private static readonly DateTimeOffset ExpiresAt = new(2026, 8, 24, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_cancelled_record_read_gives_up_rather_than_reporting_the_job_absent()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        byte[]? read = [];

        await Should.ThrowAsync<OperationCanceledException>(
            async () => read = await Store().ReadStatusAsync(JobIdentifier, cancelled.Token));

        // The other half of the same claim: nothing was assigned, so no caller could have taken the
        // cancellation for "there is no record for this job".
        read.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_cancelled_upload_probe_gives_up_rather_than_reporting_the_job_absent()
    {
        // The read that decides `queued` from `404`. Answering `false` here would retire a job that
        // was accepted seconds ago.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        bool exists = true;

        await Should.ThrowAsync<OperationCanceledException>(
            async () => exists = await Store().UploadExistsAsync(JobIdentifier, cancelled.Token));

        exists.ShouldBeTrue();
    }

    [Fact]
    public async Task A_cancelled_mint_waiting_on_the_account_gives_up_rather_than_signing()
    {
        // The delegation-key fetch is the only wait MintReadOnlyAsync has, so it is the only place a
        // caller's token can be honoured — and it is honoured on the CALLER's wait alone. The fetch
        // itself is shared and deliberately unaffected, which the assertion after the throw is what
        // holds: a caller that gave up must not take the answer away from everyone waiting with it.
        var pending = new TaskCompletionSource<UserDelegationKey>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new StubBlobService(ServiceUri, _ => pending.Task);
        var minter = new UserDelegationSasMinter(service, TimeProvider.System);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await minter.MintReadOnlyAsync(Grant(), cancelled.Token));

        pending.SetResult(Key());

        // The abandoned fetch is still the right answer for the next caller, and it is not re-asked.
        Uri minted = await minter.MintReadOnlyAsync(Grant(), CancellationToken.None);

        minted.Query.ShouldNotBeNullOrWhiteSpace();
        service.Requests.Count.ShouldBe(1);
    }

    [AzuriteFact]
    public async Task The_emulator_arm_cannot_mint_and_fails_loudly_rather_than_signing_a_dead_link()
    {
        // The local loop's documented boundary, measured instead of asserted in prose.
        // JobStorageRegistration, IArtefactSasMinter and the lane README all say the emulator arm
        // registers a minter that cannot sign, because Azurite issues a user delegation key only in
        // its OAuth mode. That claim is only safe while the failure is LOUD: a shared-key client
        // that came back with something signable would have this service handing a visitor a URL
        // that looks minted and 403s when the browser follows it, and every one of those three
        // documents would still say the opposite.
        //
        // Registration-shaped rather than client-shaped: the minter comes out of the real
        // composition, so this also pins that the emulator arm registers THIS minter and not a
        // local-only stand-in nobody would notice was missing in the cloud.
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        JobStorageRegistration.AddBlobStorage(services, EmulatorSettings());

        await using ServiceProvider provider = services.BuildServiceProvider();
        IArtefactSasMinter minter = provider.GetRequiredService<IArtefactSasMinter>();

        RequestFailedException thrown = await Should.ThrowAsync<RequestFailedException>(
            async () => await minter.MintReadOnlyAsync(Grant(), CancellationToken.None));

        // Measured against Azurite 3.36.0, which answers the delegation-key request
        // `AuthenticationFailed` / "Only authentication scheme Bearer is supported". The code is the
        // service's own x-ms-error-code rather than a message this SDK composes, and it names the
        // exact reason the documents give: a shared key cannot ask for a delegation key, only a
        // token holder can. It reaches the route as a 500, which JobStatusResilienceTests pins.
        thrown.ErrorCode.ShouldBe("AuthenticationFailed");
    }

    private static PlaygroundSettings EmulatorSettings() =>
        PlaygroundSettings.Read(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        [PlaygroundSettings.StorageEmulatorKey] = AzuriteStorage.ConnectionString,
                    })
                .Build());

    private static BlobJobStore Store() =>
        new(new BlobServiceClient(ServiceUri, new BlobClientOptions(BlobJobStore.ServiceVersion)));

    private static ArtefactGrant Grant() =>
        new(JobBlobs.ResultsContainer, JobBlobs.Result(JobIdentifier), ExpiresAt);

    /// <summary>A delegation key of the shape the account issues, with a signable value.</summary>
    /// <remarks>
    /// Positional, and it has to be: the factory carries two overloads whose parameters have the
    /// same names in a different order, so every named call is CS0121.
    /// </remarks>
    private static UserDelegationKey Key() =>
        BlobsModelFactory.UserDelegationKey(
            "00000000-0000-0000-0000-00000000dead",           // signedObjectId
            "00000000-0000-0000-0000-00000000beef",           // signedTenantId
            ExpiresAt.AddHours(-1),                           // signedStartsOn
            ExpiresAt.AddHours(5),                            // signedExpiresOn
            "b",                                              // signedService
            UserDelegationSasMinter.EmittedSasVersion,        // signedVersion
            Convert.ToBase64String("nothing-accepts-me"u8));  // value
}
