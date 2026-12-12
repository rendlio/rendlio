using System.Globalization;
using System.Runtime.ExceptionServices;
using Azure;
using Azure.Storage.Queues;
using Rendlio.Playground.Email.Storage;
using Rendlio.Testing;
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
/// <para><b>Loud, but not on the first try.</b> Refusing to skip means one transient failure in
/// provisioning fails every row in the collection at once, and on a box carrying a second
/// solution-wide run that is what happened — see <see cref="ProvisioningAttempts"/> for the measured
/// failure, which was Testcontainers' own cleanup sidecar and never reached this emulator. The stance
/// is unchanged and the guard is not softened: a fixture that cannot reach storage still fails every
/// row. It just has to fail to reach it more than once first.</para>
/// <para><b>This fixture is one of two that start a container, and there is no third.</b> The
/// converter worker's is the other, and it carries this same hazard; the cleanup job's and the
/// playground API's take an emulator as given and start nothing, so they cannot meet it. Those two
/// refuse Testcontainers because <c>tools/linux-gate</c> runs with no docker socket — so the shared
/// thing here is a hazard, not a design, and consolidating the four into one would mean overruling
/// that reason.</para>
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

    /// <summary>
    /// How many times a container is started before the rows are failed.
    /// </summary>
    /// <remarks>
    /// <para><b>The failure this budget exists for was measured, and it is not the emulator's.</b>
    /// Under a second solution-wide run competing for the box, one start in nine came back as
    /// <c>DotNet.Testcontainers.Containers.ResourceReaperException: Initialization has been
    /// cancelled</c>, thrown from <c>ResourceReaper.GetAndStartNewAsync</c> before
    /// <see cref="AzuriteContainer"/> was ever asked for. Ryuk — Testcontainers' own cleanup sidecar,
    /// one container per test-host process — has an initialisation deadline it does not expose as a
    /// setting, and four Ryuks and five Azurites were up on the box at the time. The Azurite image was
    /// already local, the daemon was answering, and <see cref="ProbeAsync"/> never ran: nothing about
    /// this lane, this emulator or this connection had failed.</para>
    /// <para><b>So the retry is around the whole attempt, not around a step.</b> A start that failed
    /// this way leaves nothing usable behind, and the next one re-enters Ryuk's own start — its
    /// instance is cached per process only once it succeeds, so a second attempt really does try
    /// again. Three of them, because a contended sidecar is over in seconds while a daemon that is
    /// not there fails each attempt at once rather than burning a deadline — so the budget costs an
    /// absent daemon the waits and nothing else. Measured on <c>tools/linux-gate</c>, which mounts no
    /// docker socket: each attempt ends immediately in <c>DockerUnavailableException</c> ("Docker is
    /// either not running or misconfigured"), the failure says "A container was started 3 times", and
    /// the whole assembly — 223 hermetic rows plus these nine failing this way — finishes in 4 s. The
    /// added cost there is <see cref="BetweenAttempts"/> twice, not three deadlines.</para>
    /// <para><b>Internal so it can be pinned.</b> Every row in
    /// <c>AzuriteProvisioningTests</c> passes <see cref="ProvisionAsync"/> a budget of its own, so
    /// none of them notices this dropping back to 1 — which is the single regression that would put
    /// the nine storage rows back where they were.
    /// <c>The_provisioning_budget_is_more_than_one_attempt_and_waits_between_them</c> is what makes
    /// that visible, in the shape <c>StorageSettingsTests</c> already pins
    /// <c>EmailJobSettings.VisibilityTimeout</c> in.</para>
    /// </remarks>
    internal const int ProvisioningAttempts = 3;

    /// <summary>How long to wait between provisioning attempts.</summary>
    /// <remarks>
    /// Long enough that a sidecar the previous attempt was queued behind has finished starting, short
    /// enough that three attempts against an absent daemon are still a prompt answer. Internal for the
    /// same reason as <see cref="ProvisioningAttempts"/>: an immediate retry has not waited for the
    /// thing that was in the way, and no delegate-driven row would see it become zero.
    /// </remarks>
    internal static readonly TimeSpan BetweenAttempts = TimeSpan.FromSeconds(2);

    /// <summary>How long the service has to answer the probe.</summary>
    /// <remarks>
    /// Unchanged, and deliberately: the measured failure is above, before any request was made. Under
    /// <see cref="ProvisioningAttempts"/> a probe that does time out now costs one attempt rather than
    /// the suite, which is the other half of the same fix.
    /// </remarks>
    private static readonly TimeSpan ProbeDeadline = TimeSpan.FromSeconds(30);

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
    /// <remarks>
    /// The ambient emulator is probed once and the started one is attempted
    /// <see cref="ProvisioningAttempts"/> times, which is not an inconsistency: a connection string
    /// somebody put in <see cref="ConnectionVariable"/> either names something that answers or does
    /// not, and repeating the question would only make the wrong answer slower to arrive.
    /// </remarks>
    public async Task InitializeAsync()
    {
        // Before either path: it latches whether the engine was answering when this suite reached
        // it, which is the only thing that lets Unreachable tell an engine that WENT AWAY from one
        // that was never started. Once per assembly — this is a collection fixture — and it is one
        // connect, never an API call.
        ContainerEngine.Observe();

        string? configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            ConnectionString = configured.Trim();

            try
            {
                await ProbeAsync().ConfigureAwait(false);
            }
            catch (Exception failure)
                when (failure is RequestFailedException or OperationCanceledException or AggregateException)
            {
                throw Unreachable(failure, attempts: 1);
            }

            return;
        }

        try
        {
            await ProvisionAsync(ProvisioningAttempts, BetweenAttempts, StartAsync).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            throw Unreachable(failure, ProvisioningAttempts);
        }
    }

    /// <summary>
    /// Runs <paramref name="attempt"/> until it succeeds, or gives up carrying every failure.
    /// </summary>
    /// <remarks>
    /// <para>Separate from the fixture's own state, and internal rather than private, so
    /// <c>AzuriteProvisioningTests</c> can pin the policy without a Docker daemon: that a transient
    /// failure is survived, that a success is not repeated, and — the part that matters most when
    /// somebody is reading a red — that giving up reports what every attempt said rather than only
    /// the last one.</para>
    /// <para><see cref="OutOfMemoryException"/> is not retried and not collected. A box that is out of
    /// memory will not provision a container on the second ask, and swallowing it to try again is how
    /// the real failure gets reported as something else.</para>
    /// </remarks>
    /// <param name="attempts">How many times to run <paramref name="attempt"/>. At least one.</param>
    /// <param name="between">How long to wait after a failure before the next attempt.</param>
    /// <param name="attempt">
    /// The provisioning work. Responsible for discarding whatever a previous attempt left behind — the
    /// alternative is a second delegate here for a step only the caller can perform.
    /// </param>
    /// <returns>A task that completes when an attempt has succeeded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="attempt"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="attempts"/> is less than one.</exception>
    /// <exception cref="AggregateException">
    /// Every attempt failed and there was more than one. A single attempt's failure is rethrown as
    /// itself, so a one-attempt budget reports exactly what no budget used to.
    /// </exception>
    internal static async Task ProvisionAsync(int attempts, TimeSpan between, Func<Task> attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);

        List<Exception> failures = [];

        for (int remaining = attempts; remaining > 0; remaining--)
        {
            try
            {
                await attempt().ConfigureAwait(false);
                return;
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                failures.Add(failure);
            }

            if (remaining > 1)
            {
                await Task.Delay(between).ConfigureAwait(false);
            }
        }

        if (failures.Count == 1)
        {
            // Capture().Throw() rather than `throw failures[0]`, which would rewrite the stack trace
            // to start here — and the stack of a one-attempt failure is the whole of what it has to
            // say. The aggregate below keeps each attempt's own by construction.
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        }

        throw new AggregateException(failures);
    }

    /// <summary>One attempt at a started emulator: discard the last one, start, and ask it a question.</summary>
    /// <remarks>
    /// The discard is first rather than last so that the whole method is one attempt with no cleanup
    /// owed to a caller, and on the first attempt it is a no-op. The probe is inside the attempt for
    /// the same reason: a container the daemon started but whose queue service never answered is a
    /// failed attempt, not a fixture the rows should be handed.
    /// </remarks>
    private async Task StartAsync()
    {
        await DiscardAsync().ConfigureAwait(false);

        _container = new AzuriteBuilder(AzuriteImage).Build();
        await _container.StartAsync().ConfigureAwait(false);
        ConnectionString = _container.GetConnectionString();

        await ProbeAsync().ConfigureAwait(false);
    }

    /// <summary>Throws away whatever a failed attempt left running.</summary>
    /// <remarks>
    /// Best effort, and it has to be: the reason the previous attempt failed is often the reason its
    /// disposal will too, and a fixture that reported the teardown of a failed attempt instead of the
    /// attempt would be naming the second-most-interesting thing that happened.
    /// </remarks>
    private async Task DiscardAsync()
    {
        ConnectionString = string.Empty;

        if (_container is not { } started)
        {
            return;
        }

        _container = null;

        try
        {
            await started.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // Swallowed on purpose — see the remarks.
        }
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
    public QueueServiceClient Queues(bool base64 = true) => Client(base64, retries: true, watched: true);

    /// <summary>
    /// The same client with the transport forbidden from repeating a request, for the rows that count
    /// what the service did.
    /// </summary>
    /// <remarks>
    /// <para><b>A retried receive is a real second hand-out.</b> The SDK's default policy repeats a
    /// receive-message up to three times with an exponential backoff that starts around 0.8 s, and a
    /// repeat that reaches Azurite dequeues the message again and increments the count the service
    /// keeps. So on a loaded box a row holding a lease SHORTER than that backoff can read a dequeue
    /// count of 3 for what it believes was its first receive — which is not the service miscounting,
    /// it is the row counting attempts it never made. Derived by elimination, not guessed: the queue
    /// name is unique per row, sending never dequeues, and the consumer makes one logical call, so
    /// the transport is the only thing left that can ask twice.</para>
    /// <para>The rows on the production 90-second timeout are not exposed — the backoff is spent long
    /// before the lease is — which is exactly why only the row that shortens the lease needs this.
    /// Turning retries off there does not soften anything: it makes every hand-out attributable to a
    /// line in the row, so the count really is the service's own, and a transport that does fail says
    /// so as itself instead of as a wrong number.</para>
    /// </remarks>
    /// <returns>The client.</returns>
    public QueueServiceClient QueuesWithoutRetries() => Client(base64: true, retries: false, watched: true);

    private QueueServiceClient Client(bool base64, bool retries, bool watched)
    {
        var options = new QueueClientOptions(EmailStorageClients.QueueServiceVersion)
        {
            MessageEncoding = base64 ? QueueMessageEncoding.Base64 : QueueMessageEncoding.None,
        };

        if (!retries)
        {
            options.Retry.MaxRetries = 0;
        }

        // Every client this fixture hands to a ROW, because the shape it names is the one no report
        // below can reach: the fixture provisions perfectly, minutes of rows pass, the engine then
        // dies and takes the emulator's published port with it, and individual rows fail with
        // nothing but the Azure SDK on the stack. Measured — and in the same leg it took rows in
        // two other lanes with it. It changes nothing that passes and no exception type; see
        // ContainerEnginePolicy.
        //
        // ROUND 1 [Medium]: and NOT the client ProbeAsync uses, which is what `watched` is for. A
        // probe has Unreachable waiting for it, and Unreachable already appends Engine() — so a
        // watched probe put the same paragraph on the inner exception xUnit prints underneath it,
        // and paid a second engine probe to produce the copy. The policy belongs to the callers
        // with no fixture on the stack, which is the rows and only the rows; the Cleanup lane's
        // Azurite.Probe() drew the same line first.
        if (watched)
        {
            ContainerEnginePolicy.AddTo(options);
        }

        return new QueueServiceClient(ConnectionString, options);
    }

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

    /// <summary>Asks the queue service one question, and lets the answer stand as it came.</summary>
    /// <remarks>
    /// <para>It throws what the service threw rather than <see cref="Unreachable"/>: this is one step
    /// of an attempt now, so a probe that fails is a failure to be retried and collected, and a probe
    /// that wrapped its own would put that message inside itself once per attempt.
    /// <see cref="InitializeAsync"/> is the single place a failure becomes the one with the fix in
    /// it.</para>
    /// <para>Unwatched, for the same reason: <see cref="Unreachable"/> is that place and it already
    /// appends <see cref="Engine"/>, so a probe carrying <see cref="ContainerEnginePolicy"/> would
    /// hand it a failure whose own message is the engine paragraph — printed again by xUnit under
    /// the report that just appended it.</para>
    /// </remarks>
    private async Task ProbeAsync()
    {
        using var timeout = new CancellationTokenSource(ProbeDeadline);

        await Client(base64: true, retries: true, watched: false)
            .GetPropertiesAsync(timeout.Token)
            .ConfigureAwait(false);
    }

    /// <summary>The failure the rows are given, with what was tried and what fixes it.</summary>
    /// <param name="failure">
    /// What went wrong. An <see cref="AggregateException"/> when more than one attempt was spent, so
    /// the reader gets every attempt rather than only the one that happened to be last.
    /// </param>
    /// <param name="attempts">How many attempts are behind <paramref name="failure"/>.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException Unreachable(Exception failure, int attempts) =>
        new(
            "the storage-backed rows need a reachable Azurite. These tests are NOT skipped when storage"
            + " is missing: AzureEmailQueue and EmailStorageClients have no other coverage, so a suite"
            + " that went green without asking the service would be reporting on nothing.\n"
            + Engine()
            + Tried(attempts)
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

    /// <summary>The container engine's own state, when it is what failed. Empty when it is not.</summary>
    /// <remarks>
    /// <para>An engine that goes away mid-run does not arrive here as itself. It arrives as three
    /// attempts that could not reach a daemon, or as Testcontainers' own cleanup sidecar vanishing
    /// mid-readiness followed by two probe deadlines — and that second shape is exactly what a retry
    /// that did not work looks like, so it reads as this fixture's own mechanism failing when the box
    /// was fifteen minutes from losing its engine entirely. Measured over twelve solution-wide legs
    /// and recorded in the project's unpublished test-results notes (RE-550).</para>
    /// <para>Empty whenever the engine answers, which is every ordinary failure: no daemon at all
    /// under <c>tools/linux-gate</c>, an emulator nobody started, ports already held. Those reports
    /// keep their own remedy and it still leads.</para>
    /// </remarks>
    /// <returns>The sentence, or an empty string.</returns>
    private static string Engine() => ContainerEngine.Note() ?? string.Empty;

    /// <summary>The line that says how hard the fixture tried, which differs by which path it took.</summary>
    /// <remarks>
    /// One attempt means <see cref="ConnectionVariable"/> named the emulator: a connection string
    /// somebody set either answers or does not, and saying "tried three times" there would be false.
    /// </remarks>
    private static string Tried(int attempts) =>
        attempts == 1
            ? "  " + ConnectionVariable + " is set, so that is the emulator that was asked, once.\n"
            : "  A container was started "
                + attempts.ToString(CultureInfo.InvariantCulture)
                + " times and every attempt failed. All of them are in this exception — read them"
                + " before believing the last one.\n";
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
