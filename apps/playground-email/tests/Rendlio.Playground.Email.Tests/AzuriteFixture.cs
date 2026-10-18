using System.Globalization;
using Azure;
using Azure.Storage.Queues;
using Rendlio.Playground.Email.Storage;
using Testcontainers.Azurite;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// Real storage for the storage-backed rows: an Azurite this fixture starts, or one that is already
/// running when the environment names it.
/// </summary>
/// <remarks>
/// <para><b>Reachable Azurite, or a loud failure. Never a skip.</b> A storage test that quietly does
/// not run is the one outcome worse than a red one: the round trip through a real queue is the only
/// thing that checks <see cref="AzureEmailQueue"/> and <see cref="EmailStorageClients"/> at all, and a
/// suite that reported green without ever asking the service would be reporting on nothing. Same rule,
/// same words, as the converter worker's own fixture.</para>
/// <para><b>Queues only.</b> The sibling probes blobs as well because its service reads and writes
/// containers; this job touches one queue, so a blob probe here would fail rows for a service the job
/// never opens.</para>
/// <para><b>An already-running emulator wins.</b> <see cref="ConnectionVariable"/> in the environment
/// is used as-is and no container is started — which is what makes this suite work behind a CI service
/// container, and on a developer box whose Azurite is on non-default ports (10000-10002 are commonly
/// held). Whatever it names, it still reaches the job through <c>PLAY_STORAGE_EMULATOR</c> and so
/// through <c>EmailJobSettings.Read</c>, which refuses any connection that is not the emulator's — so
/// this is not a way to point the suite at a real account.</para>
/// <para><b>And it is deliberately NOT spelled <c>PLAY_STORAGE_EMULATOR</c>.</b> That name is now a
/// live configuration key for all three Lane B workloads, and <c>Host.CreateApplicationBuilder</c>
/// reads environment variables — so a developer who exported it to point this fixture at their own
/// Azurite would silently change what every other row in the lane sees. Measured on the sibling, not
/// predicted: exporting it for one Linux run of <c>apps/apps.sln</c> reddened fourteen
/// <c>Rendlio.Playground.Api.Tests</c> rows whose subject is "no storage configured". A test-only
/// variable in no service's namespace is the fix, it is the same spelling the converter worker's
/// fixture uses so one export serves both, and it is the same call <c>apps/cli-conformance</c> makes
/// with <c>CLI_UNDER_TEST</c>.</para>
/// <para><b>The queue is renamed per row and the FS-16 name is not used.</b> Unlike a container name,
/// the queue is a setting the job itself reads (<c>PLAY_EMAILS_QUEUE</c>), so renaming it exercises
/// that seam rather than bypassing one — and it is what keeps two concurrent runs, or a developer's own
/// local <c>emails</c> queue, out of each other's rows.</para>
/// </remarks>
public sealed class AzuriteFixture : IAsyncLifetime
{
    /// <summary>
    /// The Azurite image, pinned to the version <c>apps-ci.yml</c> already names.
    /// </summary>
    /// <remarks>
    /// 3.34.0 is also the emulator whose API-version ceiling
    /// <see cref="EmailStorageClients.QueueServiceVersion"/> was chosen to sit under, so a fixture on a
    /// newer image would stop checking the thing that pin exists for.
    /// </remarks>
    private const string AzuriteImage = "mcr.microsoft.com/azure-storage/azurite:3.34.0";

    /// <summary>
    /// The environment variable naming an emulator that is already running. Test-only, and in no
    /// service's configuration namespace — see the type's remarks for what happens when it is a
    /// <c>PLAY_*</c> key instead.
    /// </summary>
    internal const string ConnectionVariable = "AZURITE_CONNECTION";

    /// <summary>
    /// How much of a row name goes into a queue name. <c>mail-</c> + this + <c>-</c> + a 32-character
    /// GUID is 58, inside Azure's 63-character ceiling.
    /// </summary>
    private const int SlugLength = 20;

    private readonly List<string> _queues = [];

    private AzuriteContainer? _container;

    /// <summary>The connection the suite is running against. Set by <see cref="InitializeAsync"/>.</summary>
    /// <remarks>
    /// Always an emulator connection — <c>EmailJobSettings.Read</c> would refuse anything else, and this
    /// is the value the storage-backed rows put in <c>PLAY_STORAGE_EMULATOR</c>. Azurite's account key
    /// is a published development value and appears in it; nothing in this suite writes it to a log, and
    /// no default anywhere in the job carries it.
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

    /// <summary>Removes the queues this run created, so an emulator it did not start does not accumulate.</summary>
    /// <remarks>
    /// A started container takes everything with it and this loop is then redundant, which is fine: it
    /// costs milliseconds and it keeps the ambient-emulator path from being the untested one.
    /// </remarks>
    public async Task DisposeAsync()
    {
        if (ConnectionString.Length != 0)
        {
            // Queues(), not `new QueueServiceClient(ConnectionString)`. An unpinned client sends an
            // x-ms-version no released Azurite accepts and answers 400 InvalidHeaderValue — the catch
            // below would then swallow it and nothing would ever be deleted, which is exactly the bug
            // the converter worker's fixture carried until its own review found it.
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
        }

        if (_container is { } started)
        {
            await started.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A queue name unique to this run, registered for teardown.</summary>
    /// <remarks>
    /// Azure queue names are 3-63 characters of lower-case alphanumerics and dashes and may not start or
    /// end with one, which is what <see cref="Slug"/> enforces; the GUID after it is the isolation, and
    /// the row name before it is so a leftover queue says which row left it behind.
    /// </remarks>
    /// <param name="row">The calling row.</param>
    /// <returns>The name, which no queue holds yet.</returns>
    public string QueueName(string row)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(row);

        string name = string.Concat(
            "mail-",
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
    /// Truncated to <see cref="SlugLength"/> so <c>mail-</c> + slug + <c>-</c> + a 32-character GUID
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

    /// <summary>
    /// A queue client that encodes exactly as the converter worker's producer does, for the rows that
    /// play the producing side.
    /// </summary>
    /// <remarks>
    /// <see cref="EmailStorageClients.QueueServiceVersion"/>, not a version of the fixture's own: the
    /// SDK default is ahead of every released Azurite, so a client built without it 400s — and a fixture
    /// that pinned its own would be reading the queue over a protocol the production adapter does not
    /// speak.
    /// </remarks>
    /// <param name="base64">
    /// Whether to base64-encode the body. <see langword="true"/> is the convention both halves of this
    /// queue are pinned to; <see langword="false"/> is the producer bug one row exists to pin the
    /// consequence of.
    /// </param>
    /// <returns>The client.</returns>
    public QueueServiceClient Queues(bool base64 = true) =>
        new(
            ConnectionString,
            new QueueClientOptions(EmailStorageClients.QueueServiceVersion)
            {
                MessageEncoding = base64 ? QueueMessageEncoding.Base64 : QueueMessageEncoding.None,
            });

    /// <summary>Creates a queue and puts one message on it — the converter worker's side, played here.</summary>
    /// <param name="queue">The queue name, from <see cref="QueueName"/>.</param>
    /// <param name="body">The FS-16 §7 message body, as JSON text.</param>
    /// <returns>The producing client, so a row can ask the service what is left on the queue.</returns>
    public async Task<QueueClient> SendAsync(string queue, string body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        ArgumentNullException.ThrowIfNull(body);

        QueueClient producer = Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync().ConfigureAwait(false);
        await producer.SendMessageAsync(BinaryData.FromString(body), visibilityTimeout: null, timeToLive: null)
            .ConfigureAwait(false);

        return producer;
    }

    /// <summary>How many messages the service says are on a queue, leased ones included.</summary>
    /// <param name="queue">The producing client.</param>
    /// <returns>The approximate count.</returns>
    public static async Task<int> DepthAsync(QueueClient queue)
    {
        ArgumentNullException.ThrowIfNull(queue);
        return (await queue.GetPropertiesAsync().ConfigureAwait(false)).Value.ApproximateMessagesCount;
    }

    /// <summary>Fails with the command that fixes it if nothing answers on the connection.</summary>
    private async Task ProbeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        try
        {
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
            "the storage-backed rows need a reachable Azurite. These tests are NOT skipped when storage"
            + " is missing: AzureEmailQueue and EmailStorageClients have no other coverage, so a suite"
            + " that went green without asking the service would be reporting on nothing.\n"
            + "  This fixture starts one itself with Testcontainers, which needs a running Docker"
            + " daemon. If there is none — inside tools/linux-gate's container, for instance, which"
            + " mounts no docker socket — either start a daemon, or point "
            + ConnectionVariable
            + " at an emulator that is already running:\n"
            + "    azurite --silent --location ./.azurite\n"
            + "  or, with Docker:\n"
            + "    docker run --rm -p 10000-10002:10000-10002 " + AzuriteImage + "\n"
            + "  and then set " + ConnectionVariable + "=UseDevelopmentStorage=true.\n"
            + "  Azurite's default ports are commonly already held on a developer box; when they are,"
            + " map different ones and put the full connection string in that variable.\n"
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
/// anything there and these rows FAIL rather than skip. <c>dotnet test --filter 'Storage!=azurite'</c>
/// is the documented way to take the Linux leg's verdict on the hermetic suite, and
/// <c>apps-ci.yml</c> excludes nothing — GitHub's <c>ubuntu-latest</c> has a daemon, so CI runs the
/// whole thing. The trait name and value are the converter worker's, so one filter serves both suites.
/// </remarks>
internal static class AzuriteRows
{
    /// <summary>The trait name.</summary>
    internal const string Name = "Storage";

    /// <summary>The trait value.</summary>
    internal const string Trait = "azurite";
}
