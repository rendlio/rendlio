using System.Globalization;
using System.Net.Sockets;
using Azure;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Queues;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The storage every row in this suite runs against: one emulator serving blobs, queues AND tables,
/// with the same reachability rule the rest of this assembly already uses.
/// </summary>
/// <remarks>
/// <para><b>An emulator that is already running, never one this suite starts.</b> That is the lane's
/// standing decision and it is measured rather than preferred: <c>apps/**</c> diffs go through
/// <c>tools/linux-gate/linux-gate.ps1 apps</c>, whose SDK container mounts no Docker socket, so a
/// Testcontainers rung here would paint that gate red on every later change in this lane for a
/// reason none of them caused. <c>apps-ci.yml</c>'s <c>playground</c> job supplies Azurite as a
/// service container on the three default ports, which is exactly what
/// <c>UseDevelopmentStorage=true</c> resolves to, and
/// <see cref="AzuriteStorage.OverrideVariable"/> points the suite at one on other ports. The B2 plan
/// wrote "Testcontainers/Azurite"; the emulator is the same emulator either way and only who starts
/// it differs — see this suite's README for the deviation as the PR records it.</para>
/// <para><b>Three services, one probe.</b> <see cref="AzuriteStorage.IsReachable"/> asks the blob
/// endpoint only, and Azurite serves blobs, queues and tables on three different ports: an emulator
/// started blob-only would let this suite past the skip and then fail every queue row with a raw
/// <see cref="RequestFailedException"/>. So the probe here asks all three, and hands the ANSWER to
/// <see cref="AzuriteStorage.SkipReasonFor"/> so that the RULE — never skip in CI — has one spelling
/// in this assembly and not two.</para>
/// <para><b>The container names are the real ones; the queue and table names are not.</b>
/// <c>uploads</c> and <c>results</c> are FS-16 §6's own and a suite able to rename them could pass
/// against names production never uses, so isolation inside them comes from the job id — a GUID per
/// row. The QUEUE and the TABLE are renamed per run precisely because their names ARE settings the
/// services read (<c>PLAY_JOBS_QUEUE</c>, <c>PLAY_CONVERSIONS_QUEUE</c>,
/// <c>PLAY_RATELIMITS_TABLE</c>): renaming them exercises that seam instead of bypassing one, and it
/// is what lets two rows — or two runs on one developer box — share an emulator without sharing a
/// rate-limit counter.</para>
/// </remarks>
public sealed class ServiceEmulator : IAsyncLifetime
{
    /// <summary>How much of a row name goes into a queue or table name.</summary>
    /// <remarks>
    /// <c>itq-</c> + this + a 32-character GUID is 55, inside Azure's 63-character queue ceiling and
    /// its 63-character table ceiling alike.
    /// </remarks>
    private const int SlugLength = 18;

    private readonly List<string> _queues = [];
    private readonly List<string> _tables = [];
    private readonly List<(string Container, string Name)> _blobs = [];
    private readonly Dictionary<string, Task<ServiceStack>> _shared = new(StringComparer.Ordinal);
    private HttpClient? _deployedClient;
    private Task<PlaygroundUnderTest>? _deployed;
    private readonly Lock _gate = new();

    private static readonly Lazy<bool> Probe =
        new(Reach, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// How long <see cref="Reach"/> waits for blobs, queues and tables to answer before it reports
    /// the emulator as absent and every §13 row skips.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured: the twenty seconds this replaces skipped all fifteen rows against an
    /// emulator that was up.</b> On a box carrying fifty-nine competing <c>dotnet</c> processes the
    /// gate reported <c>Failed: 0, Passed: 41, Skipped: 37</c> and exit 0, while the emulator's own
    /// log showed it answering <c>200</c> on <c>?restype=service&amp;comp=properties</c> inside the
    /// same window. Nothing was wrong with storage; the budget was spent on scheduling.</para>
    /// <para><b>And it lapses more easily here than anywhere else in this tree.</b>
    /// <see cref="AzuriteStorage.Reach"/> spends its budget on ONE service call; this one covers
    /// three, because Azurite serves blobs, queues and tables on three ports and a suite that probed
    /// only the first would pass discovery and then fail every queue row on a raw
    /// <see cref="RequestFailedException"/>. Three calls under one clock is three chances to lose the
    /// same race.</para>
    /// <para><b>One number for the assembly, and this is the side that needs it most.</b> It IS
    /// <see cref="AzuriteStorage.ProbeDeadline"/> rather than a second constant sitting beside it:
    /// the two probes ask the same emulator on the same box under the same load, and two numbers
    /// that have to move together are two numbers that drift apart. That one carries the arithmetic
    /// and the RE-540 argument behind it — in short, the common failure (no emulator at all) never
    /// reaches this clock, because nothing is listening and the SDK gives up on its own retry policy
    /// in seconds, so the number is chosen against the load rather than against the failure. What is
    /// written here is only why this side can never want LESS: three calls where that one makes a
    /// single call is three chances to lose the same race, which makes a budget adequate there the
    /// floor here and not the ceiling.</para>
    /// <para><b>And the old number was worse than its size suggests.</b> One unlucky twenty-second
    /// window did not cost twenty seconds — it disabled the entire suite for the rest of the
    /// process, permanently, and the run still exited 0.
    /// <see cref="IntegrationSuiteGuardTests"/> is the other half of that answer.</para>
    /// </remarks>
    internal static TimeSpan ProbeDeadline => AzuriteStorage.ProbeDeadline;

    /// <summary>The connection every client in this suite is built on.</summary>
    /// <remarks>
    /// Azurite's published development token, or whatever
    /// <see cref="AzuriteStorage.OverrideVariable"/> names. Never a real account: nothing in this
    /// suite reads a credential, and <c>LaneCredentialTests</c> scans this tree for one.
    /// </remarks>
    internal static string ConnectionString => AzuriteStorage.ConnectionString;

    /// <summary>Whether blobs, queues and tables all answered. Asked once for the process.</summary>
    internal static bool IsReachable => Probe.Value;

    /// <summary>
    /// Set by whoever is using this suite as a gate, to make a skipped row a failure.
    /// </summary>
    /// <remarks>
    /// <para><b>The hole this closes.</b> <see cref="AzuriteStorage.RunsInCi"/> already makes a skip
    /// impossible under <c>GITHUB_ACTIONS</c>, which covers <c>apps-ci.yml</c>. It does not cover the
    /// ops workflow that promotes <c>play-staging</c> to <c>play-prod</c> — whether that runner sets
    /// <c>GITHUB_ACTIONS</c> is not something this repository can see — and it does not cover a
    /// developer running the gate by hand. Measured on this branch: a probe that lapsed under load
    /// skipped all fifteen rows and the run exited <b>0</b>. A gate that answers "pass" over the
    /// question never being asked is the failure <see cref="FixtureLedgerTests"/> exists against,
    /// arriving by a different door.</para>
    /// <para>Deliberately outside the <c>PLAY_*</c> family, which is the deployed service's own
    /// namespace: this is the suite's configuration, the same category as
    /// <see cref="AzuriteStorage.OverrideVariable"/> and the cleanup lane's
    /// <c>CLEANUP_REQUIRE_STORAGE</c>, whose shape this copies. <c>PLAY_IT_BASE_URL</c> is the one
    /// exception in this suite and <see cref="StagingLeg"/> says why.</para>
    /// </remarks>
    internal const string RequireVariable = "PLAYGROUND_API_REQUIRE_INTEGRATION";

    /// <summary>Whether this run was asked for the §13 rows rather than merely offered them.</summary>
    internal static bool Required =>
        Environment.GetEnvironmentVariable(RequireVariable) is { Length: > 0 } value
        && !string.Equals(value, "0", StringComparison.Ordinal);

    /// <summary>Why a row in this suite should not run, or <see langword="null"/> when it must.</summary>
    /// <remarks>
    /// <see cref="AzuriteStorage.RunsInCi"/> first, so a CI run never spends discovery on a probe
    /// whose answer cannot change the outcome — the same ordering, for the same reason, as
    /// <see cref="AzuriteStorage.SkipReason"/>.
    /// </remarks>
    internal static string? SkipReason =>
        AzuriteStorage.RunsInCi ? null : AzuriteStorage.SkipReasonFor(IsReachable, runsInCi: false);

    /// <summary>Creates the two FS-16 §6 containers, which every row in this suite shares.</summary>
    /// <returns>A task that completes once both exist.</returns>
    /// <remarks>
    /// <para>The containers and nothing else. Queues and tables are created per <b>stack</b> rather
    /// than per run — see <see cref="CreateQueueAsync"/> — because a queue shared between two rows
    /// carries one row's leftover message into the other's count, and a rate-limit table shared
    /// between two rows makes the eleventh POST arrive on the fourth.</para>
    /// <para>A no-op when no emulator answered: xUnit builds a collection fixture even when every test
    /// in the collection is skipped, so throwing here would turn the one skip this lane allows into a
    /// failure — which is precisely what <see cref="AzuriteStorage"/> argues against.</para>
    /// </remarks>
    public async Task InitializeAsync()
    {
        // Nothing on the deployed leg: no row that reads storage runs there, and creating this
        // suite's containers against whatever emulator the runner happens to have would be work
        // nobody asked for. See StagingLeg.
        if (StagingLeg.IsConfigured || SkipReason is not null)
        {
            return;
        }

        BlobServiceClient blobs = Blobs();
        foreach (string container in (string[])[JobBlobs.UploadsContainer, JobBlobs.ResultsContainer])
        {
            await blobs.GetBlobContainerClient(container)
                .CreateIfNotExistsAsync(PublicAccessType.None)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The composed stack a row shares across its assertions, built once and kept for the collection.
    /// </summary>
    /// <param name="key">
    /// What makes this composition different from another. Two callers passing the same key get the
    /// same stack, so it has to name the CONFIGURATION and not the row.
    /// </param>
    /// <param name="options">How to compose it, used only on the first call for a key.</param>
    /// <returns>The stack. The caller must NOT dispose it — this fixture does, at the end.</returns>
    /// <remarks>
    /// <para><b>Why a row's assertions share one stack.</b> A stack is two hosts, an emulator queue,
    /// a counter table and a set of Azure SDK clients whose connections live until the process ends;
    /// building one per assertion put forty-six of them against one emulator, and the run degraded
    /// until requests that normally answer in milliseconds stalled past a caller's hundred-second
    /// timeout. Measured on a full pass, which took nineteen minutes and lost three rows to it. A
    /// composition is not what a §13 row varies — the row varies the INPUT — so sharing it costs no
    /// coverage.</para>
    /// <para><b>What a shared stack does NOT give a row, and what to do instead.</b> Its recorders
    /// accumulate across the row's assertions, so anything counted must be counted per JOB:
    /// <c>ServiceStack.GrantsFor</c> and <c>RecordingEmailQueue.BodiesFor</c> exist for that, and
    /// blobs are already job-scoped by name. A row that needs an untouched queue, its own counter
    /// table, or a setting it mutates at run time builds its own stack and disposes it —
    /// <c>play-rate-limit-11th</c>, <c>play-killswitch-body</c> and <c>play-poison-message</c> all do.
    /// </para>
    /// </remarks>
    internal Task<ServiceStack> SharedAsync(string key, ServiceStackOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(options);

        // The TASK is cached rather than the stack, which is what lets one short lock cover the whole
        // decision: two callers racing on a key both get the same in-flight build instead of one of
        // them starting a second pair of hosts. Nothing is awaited while the lock is held.
        lock (_gate)
        {
            if (!_shared.TryGetValue(key, out Task<ServiceStack>? building))
            {
                building = ServiceStack.StartAsync(this, options);
                _shared[key] = building;
            }

            return building;
        }
    }

    /// <summary>
    /// The playground a both-legs row talks to: this suite's own host, or the deployed one.
    /// </summary>
    /// <param name="key">Which shared composition to use in process. Ignored on the deployed leg.</param>
    /// <param name="options">What that key means. Ignored on the deployed leg.</param>
    /// <returns>The service under test.</returns>
    /// <remarks>
    /// <para>Only the three rows FS-16 §13 leaves reachable without a credential go through here —
    /// <see cref="StagingLeg"/> lists them and says why the rest cannot. Everything else takes a
    /// <see cref="ServiceStack"/> directly and carries <see cref="ServiceFactAttribute"/>, which
    /// skips on the deployed leg with a reason that names the variable.</para>
    /// <para>One client for the whole process on the deployed leg, probed once against
    /// <c>/health</c>: a base URL that is wrong should fail saying so, rather than turning every row
    /// into its own confusing refusal. In process there is nothing to cache — <see cref="SharedAsync"/>
    /// already holds the stack, and the wrapper is a field and a bool.</para>
    /// </remarks>
    internal async Task<PlaygroundUnderTest> PlaygroundAsync(string key, ServiceStackOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(options);

        if (!StagingLeg.IsConfigured)
        {
            return PlaygroundUnderTest.InProcess(await SharedAsync(key, options).ConfigureAwait(false));
        }

        Task<PlaygroundUnderTest> opening;
        lock (_gate)
        {
            _deployedClient ??= StagingLeg.CreateClient();
            _deployed ??= PlaygroundUnderTest.DeployedAsync(_deployedClient);
            opening = _deployed;
        }

        return await opening.ConfigureAwait(false);
    }

    /// <summary>Creates a queue nothing else in this process will touch, and registers it.</summary>
    /// <param name="role">What the queue is for, so a leftover says which row left it.</param>
    /// <returns>The queue's name.</returns>
    internal async Task<string> CreateQueueAsync(string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        string name = Name("itq", role);
        await Queues().GetQueueClient(name).CreateIfNotExistsAsync().ConfigureAwait(false);
        Track(name);
        return name;
    }

    /// <summary>Creates a rate-limit counter table nothing else in this process will touch.</summary>
    /// <returns>The table's name.</returns>
    /// <remarks>
    /// Alphanumeric, because an Azure table name admits no dash — which is why this does not go
    /// through <see cref="Name"/>.
    /// </remarks>
    internal async Task<string> CreateTableAsync()
    {
        string name = "itr" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        await Tables().GetTableClient(name).CreateIfNotExistsAsync().ConfigureAwait(false);

        lock (_gate)
        {
            _tables.Add(name);
        }

        return name;
    }

    /// <summary>Removes what this run created, and nothing an ambient emulator already held.</summary>
    /// <returns>A task that completes once the sweep is done.</returns>
    /// <remarks>
    /// The queues, the table and the blobs this run named go; the two CONTAINERS never do — an
    /// ambient Azurite's <c>results</c> may be holding a job a developer submitted through the local
    /// loop five minutes ago, and a suite that dropped it would be a suite nobody runs twice.
    /// </remarks>
    public async Task DisposeAsync()
    {
        // The shared stacks first and unconditionally: they hold two hosts each, and a leaked host
        // keeps a Kestrel socket and a queue consumer alive for the rest of the process.
        foreach (Task<ServiceStack> building in _shared.Values)
        {
            if (building.IsCompletedSuccessfully)
            {
                await building.Result.DisposeAsync().ConfigureAwait(false);
            }
        }

        _shared.Clear();

        if (_deployedClient is { } deployed)
        {
            deployed.Dispose();
            _deployedClient = null;
            _deployed = null;
        }

        if (SkipReason is not null)
        {
            return;
        }

        (string[] queues, string[] tables, (string Container, string Name)[] blobs) = Taken();

        foreach (string queue in queues)
        {
            await SwallowAsync(() => Queues().DeleteQueueAsync(queue)).ConfigureAwait(false);
        }

        foreach (string table in tables)
        {
            await SwallowAsync(() => Tables().DeleteTableAsync(table)).ConfigureAwait(false);
        }

        foreach ((string container, string name) in blobs)
        {
            await SwallowAsync(() =>
                Blobs().GetBlobContainerClient(container).GetBlobClient(name).DeleteIfExistsAsync())
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A blob client at the API's own pinned wire version — the only version an emulator answers on.
    /// </summary>
    /// <returns>
    /// The client. <b>One for the process</b>, and that is load-bearing rather than tidy: an Azure SDK
    /// service client owns a connection pool, and this suite asks for one on nearly every assertion.
    /// Handing back a fresh client each time put hundreds of pools against one emulator, and the run
    /// degraded until a POST that normally answers in milliseconds stalled past the caller's
    /// hundred-second timeout — measured, on a full pass of this suite, which took nineteen minutes
    /// and lost two rows to it before this became a <see cref="Lazy{T}"/>. The clients are thread-safe;
    /// <c>AzuriteStorage</c> made the same call for the same reason.
    /// </returns>
    internal static BlobServiceClient Blobs() => LazyBlobs.Value;

    /// <summary>
    /// A queue client encoding exactly as the API's producer does, so what this suite reads off the
    /// queue is what the worker would read.
    /// </summary>
    /// <returns>The client. One for the process — see <see cref="Blobs"/>.</returns>
    internal static QueueServiceClient Queues() => LazyQueues.Value;

    /// <summary>A table client on the emulator.</summary>
    /// <returns>The client. One for the process — see <see cref="Blobs"/>.</returns>
    internal static TableServiceClient Tables() => LazyTables.Value;

    private static readonly Lazy<BlobServiceClient> LazyBlobs = new(
        () => new BlobServiceClient(ConnectionString, new BlobClientOptions(BlobJobStore.ServiceVersion)),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<QueueServiceClient> LazyQueues = new(
        () => new QueueServiceClient(
            ConnectionString,
            new QueueClientOptions(StorageConvertJobQueue.PinnedServiceVersion)
            {
                MessageEncoding = QueueMessageEncoding.Base64,
            }),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<TableServiceClient> LazyTables = new(
        () => new TableServiceClient(ConnectionString),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>A job identifier unique to this run.</summary>
    /// <returns>A GUID in the canonical form <see cref="JobId.IsWellFormed"/> accepts.</returns>
    internal static string NewJobId() => Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

    /// <summary>Registers a job's whole prefix for teardown.</summary>
    /// <param name="jobId">The job.</param>
    /// <remarks>
    /// Every blob FS-16 §6 gives a job, named rather than enumerated: a prefix listing would race
    /// with a worker that is still writing, and the names are a contract this suite is entitled to
    /// know.
    /// </remarks>
    internal void TrackJob(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        lock (_gate)
        {
            _blobs.Add((JobBlobs.UploadsContainer, JobBlobs.Upload(jobId)));
            _blobs.Add((JobBlobs.ResultsContainer, JobBlobs.Status(jobId)));
            _blobs.Add((JobBlobs.ResultsContainer, JobBlobs.Result(jobId)));
            _blobs.Add((JobBlobs.ResultsContainer, JobBlobs.Report(jobId)));

            for (int page = 1; page <= 3; page++)
            {
                _blobs.Add((JobBlobs.ResultsContainer, JobBlobs.Thumbnail(jobId, page)));
            }
        }
    }

    /// <summary>Registers one blob for teardown.</summary>
    /// <param name="container">The container.</param>
    /// <param name="name">The blob name inside it.</param>
    internal void TrackBlob(string container, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(container);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        lock (_gate)
        {
            _blobs.Add((container, name));
        }
    }

    /// <summary>Registers a queue this run created outside <see cref="InitializeAsync"/>.</summary>
    /// <param name="queue">The queue name.</param>
    internal void Track(string queue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);

        lock (_gate)
        {
            _queues.Add(queue);
        }
    }

    /// <summary>Reads a blob's bytes, or <see langword="null"/> when it is not there.</summary>
    /// <param name="container">The container.</param>
    /// <param name="name">The blob name inside it.</param>
    /// <returns>The bytes, or null.</returns>
    internal static async Task<byte[]?> ReadAsync(string container, string name)
    {
        try
        {
            BlobDownloadResult content = await Blobs()
                .GetBlobContainerClient(container)
                .GetBlobClient(name)
                .DownloadContentAsync()
                .ConfigureAwait(false);

            return content.Content.ToArray();
        }
        catch (RequestFailedException failure) when (failure.Status == 404)
        {
            return null;
        }
    }

    /// <summary>Whether a blob exists.</summary>
    /// <param name="container">The container.</param>
    /// <param name="name">The blob name inside it.</param>
    /// <returns>Whether the service holds it.</returns>
    internal static async Task<bool> ExistsAsync(string container, string name) =>
        await Blobs().GetBlobContainerClient(container).GetBlobClient(name).ExistsAsync()
            .ConfigureAwait(false);

    /// <summary>A queue name unique to this run, prefixed so a leftover says which suite left it.</summary>
    /// <param name="prefix">A short family prefix.</param>
    /// <param name="row">What the queue is for.</param>
    /// <returns>The name, which no queue holds yet.</returns>
    private static string Name(string prefix, string row)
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

        return string.Concat(
            prefix,
            "-",
            new string(slug).Trim('-'),
            "-",
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
    }

    private (string[] Queues, string[] Tables, (string Container, string Name)[] Blobs) Taken()
    {
        lock (_gate)
        {
            return ([.. _queues], [.. _tables], [.. _blobs]);
        }
    }

    private static async Task SwallowAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (RequestFailedException)
        {
            // Best effort. A leftover object under this run's unique name is inert, and failing
            // teardown would turn a green run red for nothing.
        }
    }

    private static bool Reach()
    {
        using var timeout = new CancellationTokenSource(ProbeDeadline);

        try
        {
            // Sync-over-async, at discovery: xUnit v2 computes a skip reason in an attribute
            // constructor and offers no asynchronous seam there. Discovery carries no
            // synchronisation context, so this cannot deadlock, and the Lazy makes it one probe for
            // the process.
            Blobs().GetPropertiesAsync(timeout.Token).GetAwaiter().GetResult();
            Queues().GetPropertiesAsync(timeout.Token).GetAwaiter().GetResult();

            // Tables has no service-level GetProperties an emulator answers, so the probe is a query
            // that touches the same port and needs no table to exist.
            Tables().QueryAsync(filter: default(string), maxPerPage: 1, cancellationToken: timeout.Token)
                .AsPages()
                .GetAsyncEnumerator(timeout.Token)
                .MoveNextAsync()
                .AsTask()
                .GetAwaiter()
                .GetResult();

            return true;
        }
        catch (Exception failure) when (failure
            is RequestFailedException
            or OperationCanceledException
            or AggregateException
            or HttpRequestException
            or SocketException
            or IOException)
        {
            // A malformed override is deliberately NOT caught, the same call AzuriteStorage makes:
            // a developer who mistyped PLAYGROUND_API_TEST_STORAGE wants to hear about it.
            return false;
        }
    }
}

/// <summary>
/// The collection every row in this suite joins, so one emulator and one set of names serve them all.
/// </summary>
/// <remarks>
/// A collection also serialises the rows against each other, which this suite wants: several of them
/// run a worker that drains a queue, and two draining at once would each take the other's message.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class ServiceIntegrationSuite : ICollectionFixture<ServiceEmulator>
{
    /// <summary>The collection name, so a row class cannot mistype it.</summary>
    public const string Name = "playground-service-integration";
}

/// <summary>
/// A <see cref="FactAttribute"/> for a §13 row: skipped when no emulator answered, never in CI.
/// </summary>
/// <remarks>
/// Distinct from <c>AzuriteFactAttribute</c> because the probe behind it is wider — blobs, queues and
/// tables rather than blobs alone. The skip DECISION is the same function; see
/// <see cref="ServiceEmulator.SkipReason"/>. It also skips on the promote gate's DEPLOYED leg, where
/// the three rows that can still run carry <see cref="DeployedFactAttribute"/> instead.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ServiceFactAttribute : FactAttribute
{
    /// <summary>Initialises the attribute, reading both decisions once for the process.</summary>
    public ServiceFactAttribute()
    {
        // The deployed leg first: on it the emulator's answer is irrelevant, and the reason a row
        // does not run there is not "no storage" but "a caller of a deployed service cannot see what
        // this row asserts about".
        Skip = StagingLeg.InProcessSkipReason ?? ServiceEmulator.SkipReason;
    }
}
