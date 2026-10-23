using System.Globalization;
using Azure;
using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Queues;
using Docker.DotNet;
using DotNet.Testcontainers.Builders;
using Rendlio.Playground.Worker.Storage;
using Rendlio.Testing;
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
/// <para><b>Getting to an emulator is bounded twice, and both bounds are decisions.</b>
/// <see cref="ProbeDeadline"/> bounds the round trip that proves one is usable;
/// <see cref="StartAttempts"/> bounds how many times this fixture asks Docker for a container.
/// Each carries the argument for its own number, and one is a deadline where the other is a count
/// because they bound different work — a loopback GET against a service that is already up, and a
/// start that may pull an image and whose failures are races worth re-running. The thirty seconds the
/// first replaces was in nobody's remarks, and the second did not exist:
/// under three concurrent solution-wide runs on Windows both arms breached, this assembly came back
/// with thirty failures, and the one message they shared sent the reader to check a Docker daemon that
/// was up throughout.</para>
/// <para><b>Which is why there are five reports and not one.</b> <see cref="NoEmulator"/>,
/// <see cref="TooSlow"/>, <see cref="NoDaemon"/>, <see cref="Vanished"/> and <see cref="Refused"/> say
/// five different things about what to go and look at, and each leads with the inner exception's own
/// type and message rather than burying it under a remedy for a different problem. A fixture whose
/// failure message is wrong costs more than the failure does — <see cref="Vanished"/> is the proof of
/// that in this file's own history: the shape it names had always been here and was invisible under
/// the one message, and it took being reported precisely to be seen at all.</para>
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

    /// <summary>
    /// How long <see cref="ProbeAsync"/> waits for an emulator to answer before it reports the
    /// connection as unusable.
    /// </summary>
    /// <remarks>
    /// <para><b>Five minutes is a decision; the thirty seconds it replaces was nobody's.</b> The probe
    /// is two metadata GETs against loopback — a service that is going to answer answers in single-digit
    /// milliseconds, so every second past the first is scheduler, not storage. Thirty seconds is ample
    /// against a warm emulator on an idle box and is not ample on a box carrying three concurrent
    /// solution-wide test runs, which is the box this project's local loop actually has: measured
    /// (RE-483's own runs, its evidence document §3), this assembly came back with <b>30 failures</b> in
    /// two of four solution-wide runs and green in the other two when the load dropped, every one of
    /// them the fixture's own message with a <c>TaskCanceledException</c> underneath it.</para>
    /// <para><b>What a longer deadline does NOT cost.</b> The common failure — no emulator at all — never
    /// reaches this clock: nothing is listening, the connection is refused, and the Azure SDK gives up on
    /// its own retry policy in seconds with a <see cref="RequestFailedException"/>. The only case a
    /// deadline can decide is the one where something ACCEPTS the connection and then does not
    /// answer — a stale port forwarder, a WSL listener squatting 10000-10002 — and that case is
    /// pathological, is not what a developer hits, and is exactly what <see cref="TooSlow"/> now names in
    /// so many words. So the number is chosen against the load, not against the failure.</para>
    /// <para><b>Why this number.</b> Ten times the ceiling that was breached, and past the worst passing
    /// row RE-483 measured on this box class under the same competition — 273 seconds for a full HTTP
    /// round trip through a booting Kestrel, where this is one GET against a process that is already up.
    /// It is paid once per assembly run, not once per row: <see cref="AzuriteSuite"/> is a collection
    /// fixture.</para>
    /// <para><b>And there is no retry around it, which is the third thing this bound had to settle.</b>
    /// One crossed probe fails every row in the collection at once — thirty of them — so "ask again" is
    /// the obvious lever, and it is the wrong one twice over. It already asks again: neither
    /// <see cref="BlobOptions"/> nor <see cref="QueueOptions"/> touches <c>RetryOptions</c>, so each of
    /// the two GETs gets <c>Azure.Core</c>'s own default policy — several tries, each under the SDK's own
    /// per-try <c>NetworkTimeout</c> — and all of them run inside this one token, which is the shorter of
    /// the two bounds and therefore the one that decides. A retry at THIS level could only open a fresh
    /// token after this one expired, which is twice this number wearing a retry's name: the mirror image
    /// of the mistake <see cref="StartAttempts"/> records, and one the budget cannot take, because
    /// <see cref="StartCeiling"/> plus this is already 15 of the <c>playground</c> job's 20 minutes.</para>
    /// <para><b>Which is not a general preference for deadlines over retries</b> — the sibling bound is a
    /// count, and the difference is what an attempt is. <see cref="StartAttempts"/> retries because one
    /// attempt carries a ten-second clock two layers down that this file cannot set and a fresh attempt
    /// really is a fresh race. The probe has no clock but this one, and two of its attempts differ in
    /// nothing: same connection string, same two GETs, same loaded box. So the lever here is the number,
    /// and it is this one. <see cref="AzuriteFixtureReportTests"/> holds both halves of that.</para>
    /// </remarks>
    internal static readonly TimeSpan ProbeDeadline = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How many fresh containers <see cref="InitializeAsync"/> will build before it reports the daemon
    /// as unreachable.
    /// </summary>
    /// <remarks>
    /// <para><b>This is a retry count, not a timeout, and the measurement is why.</b> The obvious
    /// reading of the same red — that Testcontainers' start deadline needed lifting — is wrong, and
    /// checking it costs one reflection call: the wait strategy every <c>AzuriteBuilder</c> installs
    /// carries <c>Timeout = 01:00:00</c> and <c>Interval = 00:00:01</c>. An hour was never reached. The
    /// <c>TimeoutException: The operation has timed out.</c> under the fixture's message comes from a
    /// clock two layers down that this file cannot set and no builder exposes:
    /// <c>Docker.DotNet.NPipe.NPipeTransportOptions.ConnectTimeout</c>, <b>ten seconds</b>, which is what
    /// <c>NamedPipeClientStream.ConnectAsync</c> is given to reach <c>//./pipe/docker_engine</c> — and
    /// which throws with exactly that message and no other detail. (The per-request clock beside it,
    /// <c>ClientOptions.Timeout</c>, is 100 seconds.) That is why the triage RE-540 records found Docker
    /// up with six containers running: the daemon was there, the connect to it was starved.</para>
    /// <para><b>So the lever is another attempt, not a longer one.</b> A ten-second connect that lost a
    /// scheduling race is the definition of a transient, and the same ten seconds is also what a box with
    /// no daemon at all spends — <c>ConnectAsync</c> waits for the pipe to appear and then reports the
    /// same timeout — so the two cannot be told apart from one attempt's exception. Six of them can: six
    /// consecutive lost races is not a race any more, and six pipes that were never there cost about a
    /// minute to say so, which is what <see cref="NoDaemon"/> then says.</para>
    /// <para><b>Why a COUNT and not the wall-clock budget this was first.</b> Measured, and it is the
    /// whole reason this reads as it does. A two-minute budget under three concurrent solution-wide runs
    /// was spent entirely by the FIRST attempt — <c>StartAsync</c> makes many daemon calls and each can
    /// lose its own ten seconds — so the report came back
    /// <c>no Docker daemon answered in 1 attempt(s) over 120s</c> and a second attempt was never made at
    /// all. A budget one attempt can exhaust is a single-attempt deadline wearing a retry's name.
    /// <see cref="StartCeiling"/> survives as a backstop, and <see cref="AfterFailedAttempt"/> reads this
    /// count before it — so a run that reaches six is always reported as six, and a run the backstop cut
    /// short is always reported as cut short. What the ordering does NOT claim is that the backstop can
    /// never fire first: on the box this item is about it can, and <see cref="StartCeiling"/>'s own
    /// remarks do the arithmetic.</para>
    /// <para><b>Nothing bounds an attempt, only the number of them.</b> No cancellation token is passed
    /// to <c>AzuriteContainer.StartAsync</c>, deliberately: a first-ever start pulls the image, and
    /// killing a cold pull would be a failure this fixture invented rather than one it survived. An
    /// attempt runs to its own conclusion under Docker's clocks; only the decision to make another one is
    /// this file's.</para>
    /// </remarks>
    internal const int StartAttempts = 6;

    /// <summary>
    /// The longest <see cref="InitializeAsync"/> will go on retrying, whatever
    /// <see cref="StartAttempts"/> has left.
    /// </summary>
    /// <remarks>
    /// <para><b>A backstop, and it really can fire first.</b> Ten minutes, because the case it exists for
    /// is not a busy box but a daemon that accepts and then never answers: every call there costs the
    /// 100-second <c>ClientOptions.Timeout</c> instead of the ten-second connect, and six attempts of
    /// those would be a fixture that looks hung. It is read only after <see cref="StartAttempts"/>, and
    /// <see cref="AfterFailedAttempt"/> is where that ordering lives — but the ordering decides which
    /// bound is REPORTED, not whether this one can cut the count short. It can, and the measurement that
    /// says so is this change's own: an attempt cost more than 120 seconds under three concurrent
    /// solution-wide runs, and six of those overrun ten minutes somewhere around the fifth. The reports
    /// say so in those words when it happens, because <c>3 of 6</c> with nothing after it reads exactly
    /// like the wall-clock defect <see cref="StartAttempts"/> replaced.</para>
    /// <para><b>Which is also why it is not larger.</b> <c>apps-ci.yml</c>'s <c>playground</c> job is
    /// <c>timeout-minutes: 20</c>, and that budget also carries the restore, the build, the format gate,
    /// the stub-CLI publish and the whole of <c>apps/apps.sln</c>. This ceiling plus
    /// <see cref="ProbeDeadline"/> is 15 of those 20, and a job killed by its own timeout uploads no
    /// results at all — strictly less legible than the red it would be replacing. That job is also the
    /// one place CI meets this loop, because <c>apps-ci.yml</c> sets <see cref="ConnectionVariable"/>
    /// nowhere: its Azurite service container serves the OTHER lanes, and this fixture starts its own.
    /// Reachable there only in the accept-and-hang case — a missing daemon on <c>ubuntu-latest</c> is an
    /// instant unix-socket refusal and six of those cost seconds — and
    /// <see cref="AzuriteFixtureReportTests"/> holds the two numbers against that job's own, so raising
    /// either one has to meet the budget here rather than discover it in a killed CI run.</para>
    /// </remarks>
    internal static readonly TimeSpan StartCeiling = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long <see cref="InitializeAsync"/> pauses between container-start attempts.
    /// </summary>
    /// <remarks>
    /// One second, which is <c>Testcontainers</c>' own wait-strategy interval. It exists so that a
    /// failure which returns instantly cannot turn <see cref="StartAttempts"/> into a spin, and so that a
    /// box which is momentarily busy gets a moment. When the attempt itself cost ten seconds on the pipe,
    /// this adds nothing that matters.
    /// </remarks>
    private static readonly TimeSpan StartBackoff = TimeSpan.FromSeconds(1);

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
    /// <remarks>
    /// <see cref="ContainerEngine.Observe"/> first, and before either path: it latches whether the
    /// engine was answering when this suite reached it, which is the only thing that lets a report
    /// below tell an engine that WENT AWAY from one that was never started. Asked once per assembly
    /// — this is a collection fixture — and it is one connect, never an API call.
    /// </remarks>
    public async Task InitializeAsync()
    {
        ContainerEngine.Observe();

        string? configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            ConnectionString = configured.Trim();
            await ProbeAsync().ConfigureAwait(false);
            return;
        }

        AzuriteContainer started = await StartContainerAsync().ConfigureAwait(false);
        ConnectionString = started.GetConnectionString();

        await ProbeAsync().ConfigureAwait(false);
    }

    /// <summary>Starts a container, building up to <see cref="StartAttempts"/> fresh ones.</summary>
    /// <remarks>
    /// <para>The two shapes are kept apart on purpose. A failure <see cref="IsWorthAnotherAttempt"/>
    /// recognises is one where a second ask could go differently — the daemon was not REACHED, or the
    /// container was reached and then was not there any more. Anything else is a daemon that answered
    /// and refused, and that is a fact about the run: it is reported on the first attempt, because
    /// retrying it would only spend the budget to say the same thing two minutes later.</para>
    /// <para><b>A fresh container per attempt, not a fresh start of the same one.</b> Once
    /// <c>StartAsync</c> has created a container, Testcontainers holds its id and every later call goes
    /// to that id — so when the container is what went missing, re-starting the same object asks after
    /// the same corpse and gets the same answer for the whole budget. The failed one is disposed first so
    /// a half-created container is not left behind.</para>
    /// <para><b>And <c>Build()</c> is INSIDE the try, which is not an aesthetic choice.</b> It was
    /// outside it, on the belief — written into these remarks — that building costs nothing and touches
    /// no daemon. Measured on a box whose Docker Desktop stopped mid-run, that is false:
    /// <c>AzuriteBuilder.Build</c> calls <c>ContainerBuilder.Validate</c>, which reaches
    /// <c>DockerEndpointAuthenticationProvider.IsAvailable</c> and PINGS the daemon, and the innermost
    /// exception under the <see cref="DockerUnavailableException"/> it throws is the same
    /// <c>TimeoutException</c> from <c>NamedPipeClientStream.ConnectInternal</c> this whole file is
    /// about. Outside the try it escaped unwrapped: thirty rows came back with Testcontainers' own
    /// "Docker is either not running or misconfigured", no retry, no
    /// <see cref="ConnectionVariable"/> hint, and none of the five reports — which is precisely the
    /// failure this fixture was rewritten to stop making, on the commonest path there is.</para>
    /// </remarks>
    /// <returns>The started container, which is also this fixture's <c>_container</c>.</returns>
    private async Task<AzuriteContainer> StartContainerAsync()
    {
        using var ceiling = new CancellationTokenSource(StartCeiling);
        Exception last;
        int attempts = 0;

        while (true)
        {
            attempts++;
            AzuriteContainer? container = null;

            try
            {
                // Build() PINGS the daemon — measured, see the remarks — so it is an attempt like any
                // other and belongs under this catch. Outside it, a stopped daemon left the loop with
                // Testcontainers' own message and none of this fixture's.
                container = new AzuriteBuilder(AzuriteImage).Build();

                // Published before it can fail, so DisposeAsync can still clean up whatever a failed
                // attempt managed to create.
                _container = container;

                // No token: the budget bounds how many attempts are made, never an attempt. See
                // StartAttempts' remarks — a cold first run pulls the image inside this call.
                await container.StartAsync().ConfigureAwait(false);
                return container;
            }
            catch (Exception failure) when (IsWorthAnotherAttempt(failure))
            {
                last = failure;
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                throw Refused(failure, attempts);
            }

            _container = null;
            if (container is not null)
            {
                await DisposeQuietlyAsync(container, ceiling.Token).ConfigureAwait(false);
            }

            // The one place either bound is read. See AfterFailedAttempt for why it is a method.
            StartStep step = AfterFailedAttempt(attempts, ceiling.IsCancellationRequested);
            if (step is not StartStep.Retry)
            {
                throw Spent(last, attempts, step);
            }

            // Not cancellable, and it does not need to be: one second cannot meaningfully overrun a
            // ten-minute backstop, and a second place that reads the ceiling is a second place the
            // ordering above could be got wrong.
            await Task.Delay(StartBackoff).ConfigureAwait(false);
        }
    }

    /// <summary>What <see cref="StartContainerAsync"/> does once an attempt has failed and been cleaned
    /// up: try again, or stop and say which bound stopped it.</summary>
    /// <remarks>
    /// <para><b>A method, and not two <c>if</c>s in the loop, because the ORDER is the rule.</b> Reading
    /// <see cref="StartCeiling"/> before <see cref="StartAttempts"/> is exactly the defect the count
    /// replaced — a budget the first attempt could spend, reporting <c>answered in 1 attempt(s)</c> — and
    /// inside a private loop that ordering was invisible: a later edit could swap the two lines with
    /// every guard in this assembly still green. Pure and <c>internal</c>, so
    /// <see cref="AzuriteFixtureReportTests"/> drives it directly, and
    /// <c>(<see cref="StartAttempts"/>, ceilingReached: true)</c> is the row that pins the tie.</para>
    /// <para><b>Why the count wins that tie.</b> A run that reached six attempts made all six, whatever
    /// else expired while it did; reporting it as the backstop's doing would hide the fact the reader
    /// needs — six consecutive failures — behind a clock that merely also ran out. The other way round is
    /// news in its own right, and <see cref="Truncated"/> is where it is said.</para>
    /// </remarks>
    /// <param name="attempts">Attempts made so far, including the one that just failed.</param>
    /// <param name="ceilingReached">Whether <see cref="StartCeiling"/> has expired.</param>
    /// <returns>Whether to build another container, and if not, which bound ended the run.</returns>
    internal static StartStep AfterFailedAttempt(int attempts, bool ceilingReached)
    {
        // The count FIRST, always.
        if (attempts >= StartAttempts)
        {
            return StartStep.CountSpent;
        }

        return ceilingReached ? StartStep.CeilingReached : StartStep.Retry;
    }

    /// <summary>The report for a start that has ended, chosen by what the last attempt said.</summary>
    /// <param name="failure">The last attempt's failure.</param>
    /// <param name="attempts">How many were made.</param>
    /// <param name="step">Which bound ended it, so the report can say whether all of them were made.</param>
    /// <returns>The report.</returns>
    private static InvalidOperationException Spent(Exception failure, int attempts, StartStep step) =>
        failure is DockerContainerNotFoundException
            ? Vanished(failure, attempts, step)
            : NoDaemon(failure, attempts, step);

    /// <summary>Disposes a container that never started, without letting the teardown become the news.</summary>
    /// <remarks>
    /// <para><b>Bounded by the same backstop the loop is, and that is not a formality.</b>
    /// Testcontainers' <c>DisposeAsync</c> stops and removes the container over the very transport that
    /// has just failed to reach it, and on a daemon that accepts and does not answer each of those calls
    /// costs the 100-second <c>ClientOptions.Timeout</c>. Awaited unbounded inside the retry loop, six
    /// teardowns could outlast the six attempts they exist to clean up after — the budget spent on the
    /// cleanup rather than on the work.</para>
    /// <para>An abandoned teardown keeps running, and is left to: the daemon that is not answering is
    /// the only thing that could remove the container anyway. Its fault is observed either way, so one
    /// cannot resurface later as an unobserved task exception in whatever row the host has reached by
    /// then.</para>
    /// </remarks>
    /// <param name="container">The failed attempt's container.</param>
    /// <param name="ceiling">The backstop, so a hung teardown cannot spend the retry budget.</param>
    private static async Task DisposeQuietlyAsync(AzuriteContainer container, CancellationToken ceiling)
    {
        Task teardown = container.DisposeAsync().AsTask();
        _ = teardown.ContinueWith(static done => _ = done.Exception, TaskScheduler.Default);

        try
        {
            await teardown.WaitAsync(ceiling).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // Best effort, and the common case here is a container that is ALREADY gone — which is
            // one of the two reasons this attempt failed. Reporting that would replace the diagnosis
            // with a note about cleaning up after it.
        }
    }

    /// <summary>Whether a container-start failure is one a fresh attempt might survive.</summary>
    /// <remarks>
    /// <para>Two families, both measured on this box rather than reasoned about.
    /// <see cref="TimeoutException"/> is the transport: <c>NamedPipeClientStream.ConnectAsync</c> throws
    /// it, with the message <c>The operation has timed out.</c> and nothing else, when the ten seconds
    /// <c>NPipeTransportOptions.ConnectTimeout</c> allows it run out.
    /// <see cref="OperationCanceledException"/> is what the same starvation looks like on the socket
    /// transports the other operating systems use, and <see cref="IOException"/> is a connection that was
    /// established and then dropped. <see cref="DockerUnavailableException"/> joins them because it is
    /// the same fact one layer up: it is what <c>AzuriteBuilder.Build</c>'s own daemon ping raises, and
    /// the innermost exception under it — measured, on a box whose Docker Desktop stopped mid-run — is
    /// that identical <c>TimeoutException</c> from <c>NamedPipeClientStream</c>. Its own wording ("Docker
    /// is either not running or misconfigured") is the guess this fixture exists to replace with a
    /// count.</para>
    /// <para><see cref="DockerContainerNotFoundException"/> is the second family and it is the daemon
    /// answering — which is why it is named one exception at a time rather than as
    /// <c>DockerApiException</c>. It says the container this fixture had just created was gone by the
    /// time the wait strategy read its logs, and a container that is not there is the one daemon answer
    /// a FRESH container is a real second chance at. Every other <c>DockerApiException</c> — no such
    /// image, a port it cannot bind — would say the same thing again.</para>
    /// </remarks>
    /// <param name="failure">The failure from one start attempt.</param>
    /// <returns>Whether another attempt is worth making.</returns>
    internal static bool IsWorthAnotherAttempt(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure is TimeoutException
            or OperationCanceledException
            or IOException
            or DockerUnavailableException
            or DockerContainerNotFoundException;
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
    public BlobServiceClient Blobs() => new(ConnectionString, Watched(BlobOptions()));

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
        new(ConnectionString, Watched(QueueOptions(base64)));

    /// <summary>The blob options the rows' client and <see cref="ProbeAsync"/>'s are both built from.</summary>
    /// <remarks>
    /// <para>One factory rather than two literals, so the version pin above cannot drift between the
    /// client a row holds and the one the fixture probes with. The ONLY difference between them is
    /// <see cref="Watched{TOptions}"/>, which is a difference of one line and is the point.</para>
    /// <para><c>internal</c> for the same reason <see cref="AfterFailedAttempt"/> is: what it leaves
    /// ALONE is load-bearing. <see cref="ProbeDeadline"/>'s remarks argue that the probe needs no retry
    /// of its own because <c>RetryOptions</c> here is <c>Azure.Core</c>'s untouched default, and an
    /// argument resting on an absent line needs a guard that can see the line is still absent —
    /// <see cref="AzuriteFixtureReportTests"/> reads these two rather than reconstructing them, because
    /// a reconstruction would stay green through exactly the edit that breaks the claim.</para>
    /// </remarks>
    /// <returns>The options.</returns>
    internal static BlobClientOptions BlobOptions() => new(StorageClients.BlobServiceVersion);

    /// <summary>The queue options the rows' client and <see cref="ProbeAsync"/>'s are both built from.</summary>
    /// <remarks><c>internal</c> for the reason <see cref="BlobOptions"/> gives.</remarks>
    /// <param name="base64">Whether to base64-encode the body, as in <see cref="Queues"/>.</param>
    /// <returns>The options.</returns>
    internal static QueueClientOptions QueueOptions(bool base64) =>
        new(StorageClients.QueueServiceVersion)
        {
            MessageEncoding = base64 ? QueueMessageEncoding.Base64 : QueueMessageEncoding.None,
        };

    /// <summary>
    /// Adds the policy that makes a row which lost its transport say whether the engine is still
    /// there, and hands the options back.
    /// </summary>
    /// <remarks>
    /// <para><b>Every client this fixture hands to a ROW, because this is the failure shape no
    /// report above can reach.</b> The five of them are about provisioning; the one that costs most
    /// is not.
    /// Measured: the fixture provisioned perfectly, minutes of rows passed, the engine then died and
    /// took the emulator's published port with it, and rows in THREE lanes at once failed with
    /// <c>No connection could be made because the target machine actively refused it</c> and nothing
    /// but the Azure SDK on the stack. A row that fails that way is holding a client from here, so
    /// its pipeline is the last place a sentence can still be attached to it.</para>
    /// <para>It changes nothing that passes, and no exception type: see
    /// <see cref="ContainerEnginePolicy"/>.</para>
    /// <para>ROUND 1 [Medium]: and NOT <see cref="ProbeAsync"/>'s clients, which is why the options
    /// factories above exist to be shared rather than this being applied inside them. A probe has
    /// <see cref="NoEmulator"/> waiting for it, <see cref="NoEmulator"/> quotes the failure AND
    /// appends <see cref="Engine"/> — so a watched probe put the whole engine paragraph into one
    /// message twice, three lines apart, and paid a second engine probe to produce the copy. The
    /// policy is for the callers with no fixture on the stack, which is the rows and only the rows;
    /// the Cleanup lane's <c>Azurite.Probe()</c> drew the same line first.</para>
    /// </remarks>
    /// <typeparam name="TOptions">The client options type.</typeparam>
    /// <param name="options">The options to add it to.</param>
    /// <returns><paramref name="options"/>.</returns>
    private static TOptions Watched<TOptions>(TOptions options)
        where TOptions : ClientOptions
    {
        ContainerEnginePolicy.AddTo(options);
        return options;
    }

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
    /// <remarks>
    /// Unwatched clients, deliberately — see <see cref="Watched{TOptions}"/>. Both reports this
    /// method raises already append <see cref="Engine"/>, and <see cref="NoEmulator"/> quotes the
    /// failure into its own first line as well, so a probe carrying
    /// <see cref="ContainerEnginePolicy"/> printed the engine paragraph twice in one message.
    /// </remarks>
    private async Task ProbeAsync()
    {
        using var timeout = new CancellationTokenSource(ProbeDeadline);

        try
        {
            // Blobs AND queues, in one probe: Azurite serves them on different ports, so an emulator
            // started with only one answering would give the round-trip row a raw
            // RequestFailedException instead of the message below.
            await new BlobServiceClient(ConnectionString, BlobOptions())
                .GetPropertiesAsync(timeout.Token)
                .ConfigureAwait(false);
            await new QueueServiceClient(ConnectionString, QueueOptions(base64: true))
                .GetPropertiesAsync(timeout.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException failure)
        {
            // Separated from the branch below, and that separation is the point. The two say opposite
            // things about what to go and look at, and one message for both sent every reader of the
            // triage RE-540 records to check a Docker daemon that was running the whole time.
            throw TooSlow(failure);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // Everything that is not the deadline, and deliberately everything: it named
            // RequestFailedException and AggregateException, which left the other way to fail this
            // method — a malformed AZURITE_CONNECTION, where the blob client throws FormatException
            // before any request is made — escaping as a raw exception with no remedy and no mention of
            // the variable that caused it. That is the same hole StartContainerAsync had at Build(), and
            // it is the one this fixture exists to not have. The cost is that a fixture bug of this suite's
            // own reads as "no Azurite answered" too; Quote() puts its type on the first line, which is
            // what tells the two apart.
            throw NoEmulator(failure);
        }
    }

    /// <summary>
    /// What every report leads with, so the fact that ended the run is the first thing read rather than
    /// the last.
    /// </summary>
    /// <remarks>
    /// The inner exception is on the exception too, and xUnit does print it — nine lines under a remedy
    /// for whichever failure the reader did not have. Naming it here is what makes the first line of the
    /// report the diagnosis.
    /// </remarks>
    /// <param name="failure">The failure to quote.</param>
    /// <returns>Its type and message, on one line.</returns>
    private static string Quote(Exception failure) =>
        failure.GetType().Name + ": " + failure.Message;

    /// <summary>The container engine's own state, on the reports where it is the news.</summary>
    /// <remarks>
    /// <para>Appended to all five rather than to one, because an engine that goes away is not a
    /// shape any of them can recognise from an exception. The SAME outage arrives here as a daemon
    /// that could not be reached, as a container that vanished mid-readiness, and as an emulator
    /// port that refuses — three reports below, sending a reader three different places about a box
    /// where only one thing happened. Measured over twelve solution-wide legs and recorded in this
    /// project's test-results notes (<c>docs/internal/test-results</c> — RE-550).</para>
    /// <para>Empty whenever the engine is answering, which is every ordinary failure: an emulator
    /// nobody started, ports already held, an image that will not pull. Those reports are unchanged
    /// and their own remedies still lead.</para>
    /// </remarks>
    /// <returns>The sentence, or an empty string when the engine is not what failed.</returns>
    private static string Engine() => ContainerEngine.Note() ?? string.Empty;

    /// <summary>Why these rows fail instead of skipping. True of every report below.</summary>
    private const string NeverSkipped =
        "  These tests are NOT skipped when storage is missing: AzureJobQueue and AzureJobBlobStore have"
        + " no other coverage, so a suite that went green without asking the service would be reporting"
        + " on nothing.";

    /// <summary>How to give the suite an emulator. Only on the reports where there is not one.</summary>
    private static readonly string Remedy =
        "  To give this suite one: either run a Docker daemon, which is what this fixture starts its own"
        + " Azurite through, or point " + ConnectionVariable
        + " at an emulator that is already running:\n"
        + "    azurite --silent --location ./.azurite\n"
        + "  or, with Docker:\n"
        + "    docker run --rm -p 10000-10002:10000-10002 " + AzuriteImage + "\n"
        + "  and then set " + ConnectionVariable + "=UseDevelopmentStorage=true.\n"
        + "  To take a Linux verdict on everything else, exclude these rows:"
        + " dotnet test --filter 'Storage!=" + AzuriteRows.Trait + "'.";

    /// <summary>How many attempts were made, against how many were promised.</summary>
    /// <param name="attempts">The number made.</param>
    /// <returns>The phrase both spent-reports open with.</returns>
    private static string Count(int attempts) =>
        attempts.ToString(CultureInfo.InvariantCulture) + " of "
        + StartAttempts.ToString(CultureInfo.InvariantCulture) + " attempt(s)";

    /// <summary>What the reader needs when the backstop, and not the count, ended the run.</summary>
    /// <remarks>
    /// It exists because <c>3 of 6</c> with nothing after it reads exactly like the defect
    /// <see cref="StartAttempts"/> replaced — a wall-clock budget one attempt could spend, reporting
    /// <c>1 attempt(s)</c>. Those two are told apart here rather than left to the reader to tell apart,
    /// which is the rule the other four reports were split under.
    /// </remarks>
    /// <param name="step">Which bound ended the run.</param>
    /// <returns>The paragraph, or nothing at all when the count was spent.</returns>
    private static string Truncated(StartStep step) =>
        step is StartStep.CeilingReached
            ? "  Fewer than the " + StartAttempts.ToString(CultureInfo.InvariantCulture)
              + " promised, and deliberately: " + nameof(StartCeiling) + ", the "
              + StartCeiling.TotalMinutes.ToString(CultureInfo.InvariantCulture)
              + "-minute backstop, was reached with attempts still owed. The count is read before it ("
              + nameof(AfterFailedAttempt) + "), so this is NOT a budget one attempt exhausted: it is"
              + " attempts that each cost minutes, which is the finding rather than the noise — nothing"
              + " here is answering fast enough for another try to help.\n"
            : string.Empty;

    /// <summary>Nothing usable answered on the connection: the emulator is not there.</summary>
    /// <param name="failure">What the probe got back.</param>
    /// <returns>The report.</returns>
    internal static InvalidOperationException NoEmulator(Exception failure) =>
        new(
            "no Azurite answered on this connection — " + Quote(failure) + "\n"
            + Engine()
            + "  The storage-backed rows need one, and they need blobs AND queues.\n"
            + NeverSkipped + "\n"
            + Remedy,
            failure);

    /// <summary>
    /// An emulator was named or started and the probe did not finish inside <see cref="ProbeDeadline"/>.
    /// </summary>
    /// <remarks>
    /// Carries no remedy for a missing emulator, deliberately: there is one, and telling the reader to
    /// start another is how the thirty-second version of this cost a triage.
    /// </remarks>
    /// <param name="failure">The cancellation the deadline raised.</param>
    /// <returns>The report.</returns>
    internal static InvalidOperationException TooSlow(Exception failure) =>
        new(
            "an Azurite was reachable and did not answer within "
            + ProbeDeadline.TotalSeconds.ToString(CultureInfo.InvariantCulture)
            + "s — " + Quote(failure) + "\n"
            + Engine()
            + "  This is a DEADLINE, not a missing emulator and not a missing Docker daemon: a"
            + " connection with nothing behind it is refused in seconds and reports that instead. Two"
            + " things reach this line. Either the box is loaded past what "
            + nameof(AzuriteFixture) + "." + nameof(ProbeDeadline) + " allows for — check for other test"
            + " runs before anything"
            + " else — or something is accepting connections on this emulator's ports without serving"
            + " them, which a stale port forwarder or a WSL listener on 10000-10002 will do.\n"
            + NeverSkipped,
            failure);

    /// <summary>The daemon could not be reached in <see cref="StartAttempts"/> attempts.</summary>
    /// <param name="failure">The last attempt's failure.</param>
    /// <param name="attempts">How many were made.</param>
    /// <param name="step">Which bound ended the run — see <see cref="Truncated"/>.</param>
    /// <returns>The report.</returns>
    internal static InvalidOperationException NoDaemon(Exception failure, int attempts, StartStep step) =>
        new(
            "no Docker daemon answered in " + Count(attempts)
            + ", each building a fresh container — " + Quote(failure) + "\n"
            + Engine()
            + Truncated(step)
            + "  This fixture starts an Azurite itself with Testcontainers, which needs one. There may"
            + " be none — inside tools/linux-gate's container, for instance, which mounts no docker"
            + " socket. But CHECK before assuming it: on Windows the client gives a named-pipe connect"
            + " ten seconds, and a box busy enough loses that race with a daemon running and containers"
            + " up. That is what these attempts were for, and they are all gone.\n"
            + NeverSkipped + "\n"
            + Remedy,
            failure);

    /// <summary>
    /// Every attempt's container was gone before it answered. Nothing here removed them.
    /// </summary>
    /// <remarks>
    /// Split from <see cref="NoDaemon"/> because it sends the reader somewhere else entirely: a daemon
    /// was reachable every time and did everything it was asked. Carries no start-an-emulator remedy for
    /// the same reason <see cref="TooSlow"/> does not — there is a daemon.
    /// </remarks>
    /// <param name="failure">The last attempt's failure.</param>
    /// <param name="attempts">How many fresh containers were built and lost.</param>
    /// <param name="step">
    /// Which bound ended the run. Only <see cref="StartStep.CountSpent"/> earns the word <c>all</c>:
    /// three of six containers vanishing is the same news, and is not all of them.
    /// </param>
    /// <returns>The report.</returns>
    internal static InvalidOperationException Vanished(Exception failure, int attempts, StartStep step) =>
        new(
            "the container this fixture created was gone before it answered, on "
            + (step is StartStep.CountSpent ? "all " : string.Empty) + Count(attempts)
            + " — " + Quote(failure) + "\n"
            + Engine()
            + Truncated(step)
            + "  A Docker daemon was reachable and did what it was asked: each attempt built a FRESH"
            + " container and each one was removed by something that is not this fixture. Expect this"
            + " where several test hosts share one daemon — each host's Testcontainers session reaps"
            + " what it owns when it exits — so the two cheap answers are to run fewer at once, or to"
            + " give this suite an emulator no run has to create, by setting " + ConnectionVariable
            + ".\n"
            + NeverSkipped,
            failure);

    /// <summary>The daemon answered, and refused. Its answer is the news, so no attempt is repeated.</summary>
    /// <param name="failure">What the daemon said.</param>
    /// <param name="attempts">How many were made — one, unless a transient preceded it.</param>
    /// <returns>The report.</returns>
    internal static InvalidOperationException Refused(Exception failure, int attempts) =>
        new(
            "a Docker daemon answered and the container did not start, on attempt " + attempts
            + " — " + Quote(failure) + "\n"
            + Engine()
            + "  Not retried: the daemon replied, so the reply is the fact. " + AzuriteImage
            + " is the image, and the usual answers are a registry it cannot pull from, a port it"
            + " cannot bind, or no disk.\n"
            + NeverSkipped,
            failure);
}

/// <summary>
/// What <see cref="AzuriteFixture"/> does after a container start has failed — and, when it stops,
/// which of its two bounds is the one to report.
/// </summary>
/// <remarks>
/// Three members rather than a <c>bool</c>, because the difference between the last two is the whole
/// point of naming them: the same "3 of 6" means a run that made every attempt it promised in one case
/// and a run the backstop cut short in the other, and the fixture's own history is that one message
/// covering two causes costs more than the failure does.
/// </remarks>
internal enum StartStep
{
    /// <summary>Attempts remain and the backstop has not expired: build another fresh container.</summary>
    Retry,

    /// <summary>
    /// All <see cref="AzuriteFixture.StartAttempts"/> were made, and every one of them failed.
    /// </summary>
    CountSpent,

    /// <summary>
    /// <see cref="AzuriteFixture.StartCeiling"/> expired with attempts still owed, which means each of
    /// them cost minutes.
    /// </summary>
    CeilingReached,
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
