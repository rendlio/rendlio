using Azure.Identity;
using Azure.Storage.Blobs;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// Wires the FS-16 §3.2 status route to a real storage account: one authenticated
/// <see cref="BlobServiceClient"/>, the two ports over it, and nothing at all when no storage is
/// configured.
/// </summary>
/// <remarks>
/// <para><b>One client, both ports.</b> A <see cref="BlobServiceClient"/> is thread-safe, holds the
/// HTTP pipeline and caches the credential's tokens, so a second one would be a second token cache
/// and a second connection pool for the same account. The store and the minter get the same
/// instance.</para>
/// <para><b>Managed identity in the cloud, and no way to configure anything else there.</b>
/// <see cref="DefaultAzureCredential"/> comes from <c>Azure.Core</c>, which absorbed the credential
/// types — <c>Azure.Identity</c> is pinned but must NOT be referenced, because both assemblies then
/// define the type and every use of it is <c>CS0433</c> (measured).
/// <see cref="PlaygroundSettings.StorageAccountKey"/> is a name and cannot express a key or a
/// connection string, so there is no value an operator can set that gives a deployed revision a
/// storage credential to hold.</para>
/// <para><b>The emulator is the one shared-key shape, and it is local-only by construction.</b>
/// <see cref="PlaygroundSettings.StorageEmulator"/> is refused at boot unless it names
/// <see cref="PlaygroundSettings.EmulatorAccountName"/> — Azurite's published development account —
/// so the connection string this arm hands to the SDK can carry no credential but a public one. It
/// serves the containers exactly as it already serves the §8.2 counter table: one Azurite, one
/// variable.</para>
/// <para><b>The emulator arm registers a minter that cannot sign, and that is the documented
/// boundary.</b> Azurite implements <c>getUserDelegationKey</c> only in OAuth mode, which it serves
/// over HTTPS against a real bearer token; the local loop runs it in neither. So the blob READS —
/// every arm of the FS-16 §3.2 resolution, and the four job states — work locally end to end, and
/// minting the <c>done</c> body's SAS fails at request time as a 500 on that one arm. Proving a real
/// signature is the staging leg's (B2-18/B2-20), which is where B2-09 routed it and where a managed
/// identity actually exists. The fixture suite does not depend on this: it supplies
/// <see cref="IArtefactSasMinter"/> through <c>PlaygroundApiHost.Build</c>'s service seam and builds
/// its own emulator client (<c>AzuriteStorage</c>), so what it asserts about the SAS is
/// <c>ArtefactSasPolicyTests</c>' policy and <c>UserDelegationSasTests</c>' signature, neither of
/// which needs a live delegation key.</para>
/// <para><b>Nothing registered is the supported "no storage" state.</b> It leaves
/// <c>GET /v1/conversions/{jobId}</c> answering <c>501 not_implemented</c> for every identifier
/// alike, which is what B2-09 shipped. See <see cref="PlaygroundSettings.BlobServiceUri"/> for why
/// an unset account is not a boot failure and a malformed one is.</para>
/// </remarks>
internal static class JobStorageRegistration
{
    /// <summary>Registers the two FS-16 §3.2 ports when storage is configured.</summary>
    /// <param name="services">The service collection being composed.</param>
    /// <param name="settings">
    /// The validated settings. <see cref="PlaygroundSettings.BlobServiceUri"/> is used when a cloud
    /// account is configured and <see cref="PlaygroundSettings.StorageEmulator"/> when the developer
    /// loop's emulator is; the two are mutually exclusive by boot-time refusal.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Returns nothing on purpose. Whether the adapters were registered is already observable where
    /// it matters — in the container, which is what <c>JobStorageRegistrationTests</c> asserts on,
    /// and at the route, which answers <c>501</c> for every identifier alike when they were not. A
    /// <see cref="bool"/> here would be a second answer to the same question with no caller.
    /// </remarks>
    internal static void AddBlobStorage(IServiceCollection services, PlaygroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        BlobServiceClient? client = settings.BlobServiceUri is not null
            ? CreateClient(settings.BlobServiceUri)
            : settings.StorageEmulator is not null ? CreateEmulatorClient(settings.StorageEmulator) : null;

        if (client is null)
        {
            return;
        }

        services.AddSingleton<IJobStore>(new BlobJobStore(client));
        services.AddSingleton<IArtefactSasMinter>(provider =>
            new UserDelegationSasMinter(client, provider.GetRequiredService<TimeProvider>()));
    }

    /// <summary>The account client both adapters share.</summary>
    /// <param name="blobServiceUri">The blob service endpoint.</param>
    /// <returns>A client authenticated with the app's managed identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blobServiceUri"/> is <see langword="null"/>.</exception>
    internal static BlobServiceClient CreateClient(Uri blobServiceUri)
    {
        ArgumentNullException.ThrowIfNull(blobServiceUri);

        return new BlobServiceClient(
            blobServiceUri,
            new DefaultAzureCredential(),
            new BlobClientOptions(BlobJobStore.ServiceVersion));
    }

    /// <summary>The developer loop's client, over the emulator connection string.</summary>
    /// <param name="connectionString">
    /// The already-validated <see cref="PlaygroundSettings.StorageEmulator"/>. It names Azurite's
    /// published development account or nothing at all — <c>PlaygroundSettings.ReadStorage</c>
    /// refuses every other shape at boot, which is what keeps this overload from becoming a way for
    /// a real account key to reach the SDK.
    /// </param>
    /// <returns>A client over the emulator, speaking the same pinned wire version as the cloud one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connectionString"/> is <see langword="null"/>.</exception>
    internal static BlobServiceClient CreateEmulatorClient(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);

        return new BlobServiceClient(
            connectionString,
            new BlobClientOptions(BlobJobStore.ServiceVersion));
    }
}
