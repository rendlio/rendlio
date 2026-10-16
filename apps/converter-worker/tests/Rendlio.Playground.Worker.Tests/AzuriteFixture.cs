using System.Globalization;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Queues;
using Rendlio.Playground.Worker.Storage;
using Testcontainers.Azurite;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// Real storage for the storage-backed rows: an Azurite this fixture starts, or one that is already
/// running when the environment names it.
/// </summary>
/// <remarks>
/// <para><b>Reachable Azurite, or a loud failure. Never a skip.</b> A storage test that quietly does
/// not run is the one outcome worse than a red one: the round trip through a real queue and a real
/// container is the only thing that checks <see cref="AzureJobQueue"/> and
/// <see cref="AzureJobBlobStore"/> at all, and a suite that reported green without ever asking the
/// service would be reporting on nothing.
/// </para>
/// <para><b>Testcontainers here.</b> An earlier <c>SSH.NET</c> 2024.2.0 in its closure restored with
/// <c>NU1903</c>, and warnings are errors repo-wide. ADR-010 re-measured the closure for Lane B: the
/// pinned <c>SSH.NET</c> is 2026.0.0, the advisory is gone, and every id is a
/// <c>spec/dependency-policy.json</c> row naming this directory. So this lane gets the rung that lane
/// could not have, and the consequence is that <c>apps-ci.yml</c>'s <c>playground</c> job needs no
/// service container and no new plumbing.</para>
/// <para><b>An already-running emulator wins.</b> <see cref="ConnectionVariable"/> in the environment
/// is used as-is and no container is started — which is what makes this suite work behind a CI service
/// container, and on a developer box whose Azurite is on non-default ports. Whatever it names, it
/// still reaches the worker through <c>PLAY_STORAGE_EMULATOR</c> and so through
/// <c>WorkerSettings.Read</c>, which refuses any connection that is not the emulator's — so this is
/// not a way to point the suite at a real account.</para>
/// <para><b>And it is deliberately NOT spelled <c>PLAY_STORAGE_EMULATOR</c>.</b> That name is a live
/// configuration key for BOTH Lane B services, and <c>Host.CreateApplicationBuilder</c> reads
/// environment variables — so a developer who exported it to point this fixture at their own Azurite
/// would silently change what every other row in the lane sees. Measured, not predicted: exporting it
/// for one Linux run of <c>apps/apps.sln</c> reddened fourteen <c>Rendlio.Playground.Api.Tests</c> rows
/// whose subject is "no storage configured", and this suite's own
/// <c>StorageSettingsTests.Given_no_storage_setting…</c> with them. A test-only variable in no
/// service's namespace is the fix, and it is the same call
/// <c>apps/cli-conformance</c> makes with <c>CLI_UNDER_TEST</c>.</para>
/// <para><b>The container names are the real ones and this fixture does not rename them.</b>
/// <c>uploads</c> and <c>results</c> belong to FS-16 §6 and to
/// <see cref="AzureJobBlobStore"/>; a fixture that could rename them would let the suite pass against
/// names production never uses. Isolation comes from the job id instead — a GUID per row, so no two
/// runs and no developer's own local job can collide. The QUEUE is renamed per run, because the queue
/// name is a setting the worker itself reads (<c>PLAY_CONVERSIONS_QUEUE</c>): renaming it exercises
/// that seam rather than bypassing one.</para>
/// </remarks>
public sealed class AzuriteFixture : IAsyncLifetime
{
    /// <summary>
    /// The Azurite image, pinned to the version <c>apps-ci.yml</c> already names.
    /// </summary>
    /// <remarks>
    /// 3.34.0 is also the emulator whose API-version ceiling
    /// <see cref="StorageClients.BlobServiceVersion"/> was chosen to sit under, so a fixture on a newer
    /// image would stop checking the thing that pin exists for.
    /// </remarks>
    private const string AzuriteImage = "mcr.microsoft.com/azure-storage/azurite:3.34.0";

    /// <summary>
    /// The environment variable naming an emulator that is already running. Test-only, and in no
    /// service's configuration namespace — see the type's remarks for what happens when it is a
    /// <c>PLAY_*</c> key instead.
    /// </summary>
    internal const string ConnectionVariable = "AZURITE_CONNECTION";

    /// <summary>
    /// How much of a row name goes into a queue name. <c>conv-</c> + this + <c>-</c> + a 32-character
    /// GUID is 58, inside Azure's 63-character ceiling.
    /// </summary>
    private const int SlugLength = 20;

    private readonly List<string> _queues = [];
    private readonly List<string> _blobs = [];

    private AzuriteContainer? _container;

    /// <summary>The connection the suite is running against. Set by <see cref="InitializeAsync"/>.</summary>
    /// <remarks>
    /// Always an emulator connection — <see cref="WorkerSettings.Read"/> would refuse anything else,
    /// and this is the value the storage-backed rows put in <c>PLAY_STORAGE_EMULATOR</c>. Azurite's
    /// account key is a published development value and appears in it; nothing in this suite writes it
    /// to a log, and no default anywhere in <c>src</c> carries it.
    /// </remarks>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Starts or finds an emulator, and fails loudly with the fix if it cannot.</summary>
    public async Task InitializeAsync()
    {
        string? configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            ConnectionString = configured.Trim();
            await ProbeAsync().ConfigureAwait(false);
            return;
        }

        try
        {
            _container = new AzuriteBuilder(AzuriteImage).Build();
            await _container.StartAsync().ConfigureAwait(false);
            ConnectionString = _container.GetConnectionString();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            throw Unreachable(failure);
        }

        await ProbeAsync().ConfigureAwait(false);
    }

    /// <summary>Removes what this run created, so an emulator it did not start does not accumulate.</summary>
    /// <remarks>
    /// The queues go, and so do the blobs — but never a container: an ambient Azurite's <c>results</c>
    /// may be holding a job a developer submitted through the local loop five minutes ago. A started
    /// container takes everything with it and the per-object cleanup is then redundant, which is fine:
    /// it costs milliseconds and it keeps the ambient-emulator path from being the untested one.
    /// </remarks>
    public async Task DisposeAsync()
    {
        if (ConnectionString.Length != 0)
        {
            // ROUND 1 [Medium]: Queues(), not `new QueueServiceClient(ConnectionString)`. An unpinned
            // client sends an x-ms-version no released Azurite accepts and answers 400
            // InvalidHeaderValue — this file and StorageClients both record that as a measured fact —
            // and the catch below then swallowed it, so nothing was ever deleted. That defeated the one
            // case the teardown exists for: the ambient AZURITE_CONNECTION emulator, where every run
            // used to leave a conv-<guid> queue behind. The blob loop below always used the pinned
            // Blobs(), which is what made the asymmetry easy to miss.
            QueueServiceClient queues = Queues();
            foreach (string queue in _queues)
            {
                try
                {
                    await queues.DeleteQueueAsync(queue).ConfigureAwait(false);
                }
                catch (RequestFailedException)
                {
                    // Best effort. A leftover queue under this run's unique name is inert, and failing
                    // teardown would turn a green run red for nothing.
                }
            }

            foreach (string blob in _blobs)
            {
                try
                {
                    (string container, string name) = AzureJobBlobStore.Split(blob);
                    await Blobs().GetBlobContainerClient(container)
                        .GetBlobClient(name)
                        .DeleteIfExistsAsync()
                        .ConfigureAwait(false);
                }
                catch (RequestFailedException)
                {
                    // Same.
                }
            }
        }

        if (_container is { } started)
        {
            await started.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A queue name unique to this run, registered for teardown.</summary>
    /// <remarks>
    /// ROUND 1 [Low]: <paramref name="row"/> used to be validated and then discarded, so the doc and the
    /// inline comment promised a name the caller could recognise and every call site's
    /// <c>nameof(...)</c> went nowhere. It is now a sanitised, truncated prefix of the returned name.
    /// Azure queue names are 3-63 characters of lower-case alphanumerics and dashes and may not start or
    /// end with one, which is what <see cref="Slug"/> enforces; the GUID after it is the isolation.
    /// </remarks>
    /// <param name="row">The calling row, so a leftover queue says which one left it behind.</param>
    /// <returns>The name, which no queue holds yet.</returns>
    public string QueueName(string row)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(row);

        string name = string.Concat(
            "conv-",
            Slug(row),
            "-",
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        lock (_queues)
        {
            _queues.Add(name);
        }

        return name;
    }

    /// <summary>A row name as a queue-name-legal fragment: lower case, dashes, and short.</summary>
    /// <remarks>
    /// Truncated to <see cref="SlugLength"/> so <c>conv-</c> + slug + <c>-</c> + a 32-character GUID
    /// stays inside the 63-character ceiling with room to spare. Trailing dashes are trimmed because a
    /// queue name may not end in one, and a truncation lands on a dash often enough to matter.
    /// </remarks>
    private static string Slug(string row)
    {
        int length = Math.Min(row.Length, SlugLength);
        char[] slug = new char[length];

        for (int index = 0; index < length; index++)
        {
            char character = char.ToLowerInvariant(row[index]);
            slug[index] = char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character)
                ? character
                : '-';
        }

        return new string(slug).Trim('-');
    }

    /// <summary>A job id unique to this run. Blob isolation, since the containers are the real ones.</summary>
    /// <returns>A GUID in the canonical form <c>JobMessageParser</c> accepts.</returns>
    public static string JobId() => Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

    /// <summary>
    /// A blob service client on the production API version, which is the only version an emulator
    /// answers on.
    /// </summary>
    /// <remarks>
    /// <see cref="StorageClients.BlobServiceVersion"/>, not a version of the fixture's own: the SDK
    /// default is ahead of every released Azurite, so a client built without it 400s — and a fixture
    /// that pinned its own would be reading the container over a protocol the production adapter does
    /// not speak.
    /// </remarks>
    /// <returns>The client.</returns>
    public BlobServiceClient Blobs() =>
        new(ConnectionString, new BlobClientOptions(StorageClients.BlobServiceVersion));

    /// <summary>
    /// A queue client that encodes exactly as the API's producer does, for the rows that play the
    /// producing side.
    /// </summary>
    /// <param name="base64">
    /// Whether to base64-encode the body. <see langword="true"/> is FS-16 §4's convention and what the
    /// API sends; <see langword="false"/> is the producer bug one row exists to pin the consequence of.
    /// </param>
    /// <returns>The client.</returns>
    public QueueServiceClient Queues(bool base64 = true) =>
        new(
            ConnectionString,
            new QueueClientOptions(StorageClients.QueueServiceVersion)
            {
                MessageEncoding = base64 ? QueueMessageEncoding.Base64 : QueueMessageEncoding.None,
            });

    /// <summary>
    /// Puts a workbook where a message's <c>inputBlob</c> will find it — the API's own step 10, played
    /// by the suite.
    /// </summary>
    /// <param name="jobId">The job.</param>
    /// <param name="content">The bytes.</param>
    /// <returns>The <c>inputBlob</c> path to put on the message.</returns>
    public async Task<string> PutInputAsync(string jobId, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(content);

        string path = string.Concat(AzureJobBlobStore.UploadsContainer, "/", jobId, "/", "in.xlsx");
        (string container, string name) = AzureJobBlobStore.Split(path);

        BlobContainerClient client = Blobs().GetBlobContainerClient(container);
        await client.CreateIfNotExistsAsync(PublicAccessType.None).ConfigureAwait(false);
        await client.GetBlobClient(name)
            .UploadAsync(BinaryData.FromBytes(content), overwrite: true)
            .ConfigureAwait(false);

        Track(path);
        return path;
    }

    /// <summary>Registers a blob for teardown. The status document the worker writes goes here too.</summary>
    /// <param name="blobPath">A full blob path.</param>
    public void Track(string blobPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobPath);
        lock (_blobs)
        {
            _blobs.Add(blobPath);
        }
    }

    /// <summary>Reads a blob, or <see langword="null"/> when it is not there yet.</summary>
    /// <param name="blobPath">A full blob path.</param>
    /// <returns>The properties and content, or null.</returns>
    public async Task<(string Text, string? ContentType)?> ReadAsync(string blobPath)
    {
        (string container, string name) = AzureJobBlobStore.Split(blobPath);
        BlobClient client = Blobs().GetBlobContainerClient(container).GetBlobClient(name);

        try
        {
            BlobDownloadResult downloaded = await client.DownloadContentAsync().ConfigureAwait(false);
            return (downloaded.Content.ToString(), downloaded.Details.ContentType);
        }
        catch (RequestFailedException failure) when (failure.Status == 404)
        {
            return null;
        }
    }

    /// <summary>Fails with the command that fixes it if nothing answers on the connection.</summary>
    private async Task ProbeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        try
        {
            // Blobs AND queues, in one probe: Azurite serves them on different ports, so an emulator
            // started with only one answering would give the round-trip row a raw
            // RequestFailedException instead of the message below.
            await Blobs().GetPropertiesAsync(timeout.Token).ConfigureAwait(false);
            await Queues().GetPropertiesAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception failure)
            when (failure is RequestFailedException or OperationCanceledException or AggregateException)
        {
            throw Unreachable(failure);
        }
    }

    private static InvalidOperationException Unreachable(Exception failure) =>
        new(
            "the storage-backed rows need a reachable Azurite — blobs AND queues. These tests are NOT"
            + " skipped when storage is missing: AzureJobQueue and AzureJobBlobStore have no other"
            + " coverage, so a suite that went green without asking the service would be reporting on"
            + " nothing.\n"
            + "  This fixture starts one itself with Testcontainers, which needs a running Docker"
            + " daemon. If there is none — inside tools/linux-gate's container, for instance, which"
            + " mounts no docker socket — either start a daemon, or point "
            + ConnectionVariable
            + " at an emulator that is already running:\n"
            + "    azurite --silent --location ./.azurite\n"
            + "  or, with Docker:\n"
            + "    docker run --rm -p 10000-10002:10000-10002 " + AzuriteImage + "\n"
            + "  and then set " + ConnectionVariable + "=UseDevelopmentStorage=true.\n"
            + "  To take a Linux verdict on everything else, exclude these rows:"
            + " dotnet test --filter 'Storage!=" + AzuriteRows.Trait + "'.",
            failure);
}

/// <summary>
/// The collection every storage-backed test class joins, so one emulator serves the whole suite.
/// </summary>
/// <remarks>
/// One Azurite per run rather than per class: starting a container costs seconds, and the whole point
/// of the fixture is that the rows are cheap enough to run on every push.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class AzuriteSuite : ICollectionFixture<AzuriteFixture>
{
    /// <summary>The collection name, so a test class cannot mistype it.</summary>
    public const string Name = "azurite";
}

/// <summary>
/// The trait every storage-backed row carries, so a leg that cannot reach a Docker daemon can exclude
/// exactly those rows and still return a verdict on the rest.
/// </summary>
/// <remarks>
/// <c>tools/linux-gate</c> is the case this exists for: it mounts this checkout read-only into
/// <c>mcr.microsoft.com/dotnet/sdk:10.0</c> and no docker socket, so Testcontainers cannot start
/// anything there. <c>dotnet test --filter 'Storage!=azurite'</c> is the documented way to take the
/// Linux leg's verdict on the hermetic suite, and <c>apps-ci.yml</c> excludes nothing — GitHub's
/// <c>ubuntu-latest</c> has a daemon, so CI runs the whole thing.
/// </remarks>
internal static class AzuriteRows
{
    /// <summary>The trait name.</summary>
    internal const string Name = "Storage";

    /// <summary>The trait value.</summary>
    internal const string Trait = "azurite";
}
