using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// Real containers in the emulator, under a prefix unique to this run, removed when it ends.
/// </summary>
/// <remarks>
/// <para><b>Why the semantic rows use prefixed names.</b> <see cref="BlobTtlCleaner.SweepAsync"/>
/// takes the container list as an argument, so the rows that establish the TTL semantics — 59
/// survives, 61 is deleted, a rewrite refuses the delete, a second run deletes nothing — run
/// against containers no other process shares. Two runs on one machine, or a developer's own
/// playground scratch, cannot influence each other's counts.</para>
/// <para><b>And why one row does not.</b> The container names themselves are a contract
/// (<see cref="PlaygroundContainers"/>), and a suite that only ever swept prefixed copies could
/// pass against names production never uses. <see cref="CleanupJobTests"/> therefore drives the job
/// end to end over the real <c>uploads</c> / <c>results</c> / <c>samples</c> names, which is the
/// FS-16 §13 <c>play-ttl-cleanup</c> row; it takes its isolation from the blob names instead, which
/// are GUID job ids.</para>
/// <para>Nothing here creates or deletes an unprefixed container: one may be holding a blob a
/// developer's own local playground put there a minute ago.</para>
/// </remarks>
public sealed class ScratchStorage : IAsyncLifetime
{
    private readonly List<string> _created = [];
    private readonly string _prefix = "c" + Guid.NewGuid().ToString("N")[..12];

    /// <summary>A client for the configured emulator, on the job's pinned service version.</summary>
    public BlobServiceClient Service { get; } = Azurite.Service();

    /// <summary>Nothing to do — the emulator is taken as given, and may be absent.</summary>
    /// <returns>A completed task.</returns>
    /// <remarks>
    /// Deliberately not a probe: a fixture that threw here would turn every storage row into an
    /// error on a machine with no emulator, where <see cref="AzuriteFactAttribute"/> means them to
    /// skip. <see cref="StorageCoverageTests"/> is what stops that being silent.
    /// </remarks>
    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>Removes every container this run created.</summary>
    /// <returns>A task that completes when teardown has been attempted for each.</returns>
    public async Task DisposeAsync()
    {
        foreach (string container in _created)
        {
            try
            {
                await Service.DeleteBlobContainerAsync(container).ConfigureAwait(false);
            }
            catch (RequestFailedException)
            {
                // Best effort. A leftover container under this run's unique prefix is inert, and a
                // failing teardown would turn a green run red for nothing.
            }
        }
    }

    /// <summary>The prefixed name of a scratch container.</summary>
    /// <param name="suffix">A name that reads like the container it stands in for, e.g. "uploads".</param>
    /// <returns>The prefixed name.</returns>
    public string Name(string suffix) => _prefix + suffix;

    /// <summary>Creates a scratch container and registers it for teardown.</summary>
    /// <param name="suffix">A name that reads like the container it stands in for.</param>
    /// <returns>The container client.</returns>
    public async Task<BlobContainerClient> CreateAsync(string suffix)
    {
        string name = Name(suffix);
        BlobContainerClient container = Service.GetBlobContainerClient(name);
        await container.CreateIfNotExistsAsync(PublicAccessType.None).ConfigureAwait(false);

        lock (_created)
        {
            if (!_created.Contains(name, StringComparer.Ordinal))
            {
                _created.Add(name);
            }
        }

        return container;
    }

    /// <summary>Writes a blob and returns the <c>LastModified</c> the service stamped on it.</summary>
    /// <param name="container">The container to write into.</param>
    /// <param name="name">The blob name.</param>
    /// <param name="content">The bytes, defaulting to a short marker.</param>
    /// <returns>The stamped <c>LastModified</c>.</returns>
    public static async Task<DateTimeOffset> WriteAsync(
        BlobContainerClient container,
        string name,
        string content = "x")
    {
        ArgumentNullException.ThrowIfNull(container);

        Response<BlobContentInfo> written = await container
            .GetBlobClient(name)
            .UploadAsync(BinaryData.FromString(content), overwrite: true)
            .ConfigureAwait(false);

        return written.Value.LastModified;
    }

    /// <summary>The names of the blobs in a container, sorted.</summary>
    /// <param name="container">The container to list.</param>
    /// <returns>The blob names.</returns>
    public static async Task<IReadOnlyList<string>> NamesAsync(BlobContainerClient container)
    {
        ArgumentNullException.ThrowIfNull(container);

        List<string> names = [];
        await foreach (BlobItem item in container.GetBlobsAsync().ConfigureAwait(false))
        {
            names.Add(item.Name);
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }
}

/// <summary>
/// The collection every storage-backed class joins, so one probe and one scratch prefix serve the
/// whole suite.
/// </summary>
/// <remarks>
/// A collection also serialises the classes in it, which
/// <see cref="CleanupMetricsTests"/> relies on: a <see cref="System.Diagnostics.Metrics.MeterListener"/>
/// sees every instrument in the process, so two classes counting deletions at once would each read
/// the other's.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class StorageSuite : ICollectionFixture<ScratchStorage>
{
    /// <summary>The collection name, so a test class cannot mistype it.</summary>
    public const string Name = "storage";
}
