using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Api.Turnstile;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>How one §13 row wants the two services composed.</summary>
/// <remarks>
/// Everything here is a REVISION setting or the one seam the deployed process does not have (see
/// <see cref="StubHooks"/>). Nothing on this record replaces a rung of either ladder.
/// </remarks>
internal sealed record ServiceStackOptions
{
    /// <summary>The FS-16 §3.1 kill switch, <c>PLAY_ENABLED</c>.</summary>
    internal bool Enabled { get; init; } = true;

    /// <summary>Whether the FS-16 §4 consumer runs against this run's queue.</summary>
    /// <remarks>
    /// Off by default: the rows that end at an HTTP refusal never reach a queue, and starting a
    /// consumer for them would only add a second of shutdown to each.
    /// </remarks>
    internal bool WithWorker { get; init; }

    /// <summary>How the mocked Cloudflare siteverify endpoint answers.</summary>
    internal Func<StubSiteVerifyHandler> SiteVerify { get; init; } = StubSiteVerifyHandler.Passing;

    /// <summary>The Turnstile secret, or null for a revision that has none.</summary>
    internal string? TurnstileSecret { get; init; } = ConversionHarness.TestSecret;

    /// <summary>The instant the API's clock is stopped at.</summary>
    internal string Clock { get; init; } = ConversionHarness.DefaultClock;

    /// <summary>The FS-16 §8.2 hourly allowance, or null for the deployed default.</summary>
    internal int? RatePerHour { get; init; }

    /// <summary>
    /// The stub CLI hooks the child receives — the one thing the deployed worker cannot do.
    /// </summary>
    /// <remarks>
    /// See <see cref="StubCliBinary.WithHooks"/>. Supplying any hook replaces <see cref="ICliRunner"/>
    /// with a <see cref="CliRunner"/> constructed on the same hard kill and an explicit environment
    /// block; every other layer stays the shipped one.
    /// </remarks>
    internal IReadOnlyList<(string Name, string Value)> StubHooks { get; init; } = [];

    /// <summary>
    /// The CLI's own <c>--timeout</c>, when a row needs the FS-16 §5 step 4 <c>W8109</c>
    /// discriminator to fire in under two seconds instead of over sixty.
    /// </summary>
    /// <remarks>
    /// <see cref="WorkerSettings.CliTimeout"/> has no configuration key by design — the invocation
    /// line is frozen — and is a settings property "only so the suite can build the
    /// C1-with-<c>--timeout 1</c> shape that CONFORMANCE.md row T9 already defines". This is that
    /// suite.
    /// </remarks>
    internal TimeSpan? CliTimeout { get; init; }

    /// <summary>The queue both services use, when a row needs one of its own.</summary>
    /// <remarks>
    /// <c>play-poison-message</c> is the caller: it drives the <c>dequeueCount</c> ladder by hand and
    /// must not race a sibling row's message.
    /// </remarks>
    internal string? ConversionsQueue { get; init; }
}

/// <summary>
/// The compositions rows share: a key, and the options that key means.
/// </summary>
/// <remarks>
/// <para>Named here rather than spelled at each call site so that two rows meaning "the ordinary
/// playground" cannot get two stacks by disagreeing about a string, and — the half that actually bit
/// — cannot get ONE stack composed the way whichever row ran first asked for.</para>
/// <para><b>Every shared composition raises the FS-16 §8.2 hourly allowance, and only the shared
/// ones.</b> The deployed default is ten POSTs an hour from one address, this suite's rows all
/// arrive from one address, and the clock is stopped — so on a shared counter table the eleventh
/// assertion in the collection is answered <c>429</c> and every row after it fails for a reason that
/// has nothing to do with it. Measured, as seven rows at once. <c>play-rate-limit-11th</c> keeps a
/// stack of its own precisely so the DEFAULT is what it asserts against; nothing here touches it.
/// </para>
/// </remarks>
internal static class SharedStacks
{
    /// <summary>
    /// The hourly allowance a shared composition runs under — far above what one collection spends.
    /// </summary>
    internal const int GenerousRateLimit = 1_000;

    /// <summary>The deployed service with no consumer behind it.</summary>
    internal const string Api = "api";

    /// <summary>The deployed service with the FS-16 §4 consumer behind it.</summary>
    internal const string Worker = "api+worker";

    /// <summary>The consumer, with every child forced down the FS-10 §4 exit-4 path.</summary>
    internal const string ExitsFour = "api+worker+exit4";

    /// <summary>The consumer, with every child slower than a one-second <c>--timeout</c>.</summary>
    internal const string OverrunsTimeout = "api+worker+slow";

    /// <summary>The service with a siteverify that refuses every token.</summary>
    internal const string TurnstileFails = "api+turnstile-failing";

    /// <summary>The service with the FS-16 §3.1 kill switch off.</summary>
    internal const string Disabled = "api+disabled";

    /// <summary>What <see cref="Api"/> means.</summary>
    internal static ServiceStackOptions ApiOptions => new() { RatePerHour = GenerousRateLimit };

    /// <summary>What <see cref="Worker"/> means.</summary>
    internal static ServiceStackOptions WorkerOptions =>
        new() { WithWorker = true, RatePerHour = GenerousRateLimit };

    /// <summary>What <see cref="ExitsFour"/> means.</summary>
    /// <remarks>
    /// The stub hook stands in for the FS-01 zip-bomb fixture until swap day — see the row's README.
    /// </remarks>
    internal static ServiceStackOptions ExitsFourOptions => new()
    {
        WithWorker = true,
        RatePerHour = GenerousRateLimit,
        StubHooks = [(StubCliBinary.ExitHook, "4")],
    };

    /// <summary>What <see cref="OverrunsTimeout"/> means.</summary>
    /// <remarks>
    /// A one-second <c>--timeout</c> and a child that takes longer: CONFORMANCE.md row T9's shape,
    /// which is how the FS-16 §5 step 4 <c>W8109</c> discriminator fires in about two seconds.
    /// </remarks>
    internal static ServiceStackOptions OverrunsTimeoutOptions => new()
    {
        WithWorker = true,
        RatePerHour = GenerousRateLimit,
        CliTimeout = TimeSpan.FromSeconds(1),
        StubHooks = [(StubCliBinary.SleepHook, "1800")],
    };

    /// <summary>What <see cref="TurnstileFails"/> means.</summary>
    internal static ServiceStackOptions TurnstileFailsOptions => new()
    {
        RatePerHour = GenerousRateLimit,
        SiteVerify = StubSiteVerifyHandler.Failing,
    };

    /// <summary>What <see cref="Disabled"/> means.</summary>
    internal static ServiceStackOptions DisabledOptions =>
        new() { Enabled = false, RatePerHour = GenerousRateLimit };
}

/// <summary>
/// The playground as a §13 row meets it: the real API on a loopback port, the real FS-16 §4 consumer
/// beside it, both over one real Azurite, and the real CLI as a child process.
/// </summary>
/// <remarks>
/// <para><b>What is real.</b> The HTTP pipeline, the two POST ladders, the multipart reader, the
/// Turnstile verifier, the CORS policy, the error envelope, the §3.2 status route and its resolution,
/// the §8.2 rate limiter and its table, the §6 containers, the §4 queue and its visibility semantics,
/// the queue consumer, the FS-16 §5 contract, the child-process invocation vector, the exit-code
/// mapping, the status documents and the artefact uploads. Both hosts are composed by their own
/// production entry point — <see cref="PlaygroundApiHost.Build"/> and <see cref="WorkerHost.Build"/> —
/// so what a row asserts is the deployed composition rather than a copy of it.</para>
/// <para><b>What is not, and why each one cannot be.</b> Three things, and no fourth:</para>
/// <list type="number">
/// <item><b>Cloudflare siteverify</b> is an <see cref="HttpMessageHandler"/>, because FS-16 §13 says
/// "mocked siteverify" and because a suite that called Cloudflare would need a network and a
/// secret.</item>
/// <item><b>The SAS minter.</b> Azurite implements <c>getUserDelegationKey</c> only in OAuth mode —
/// HTTPS, a certificate, a bearer token carrying <c>oid</c>/<c>tid</c> — and the local loop runs it in
/// none of those, so a real signature is the staging leg's (B2-18/B2-20). What this suite CAN state
/// about <c>play-happy-basic</c>'s "SAS expiry ≈ 1h" is what the endpoint ASKS FOR, which is
/// <see cref="RecordingSasMinter"/>'s grant list, and it states it as an equality.</item>
/// <item><b>The FS-16 §7 <c>emails</c> port.</b> The worker has no Azure adapter for
/// <see cref="IEmailQueue"/> yet — <see cref="WorkerHost"/> registers the explaining stub in every
/// configuration — so this suite supplies one over the same real Azurite queue and records what went
/// through it. <c>play-email-flow</c>'s README carries the boundary.</item>
/// </list>
/// <para><b>The clock is stopped and the API's is not the worker's.</b> The API takes a
/// <see cref="TestClock"/> so a SAS expiry and an §8.2 window are assertions rather than readings; the
/// worker keeps <see cref="TimeProvider.System"/>, because its <c>startedUtc</c>/<c>finishedUtc</c>
/// have to move for a poll loop to terminate. Nothing compares one to the other.</para>
/// </remarks>
internal sealed class ServiceStack : IAsyncDisposable
{
    /// <summary>How long a row waits for a job to reach a terminal state before failing.</summary>
    /// <remarks>
    /// Generous rather than tight: the consumer polls an empty queue once a second
    /// (<c>ConversionWorker.DefaultIdleDelay</c>) and the child is a real process, so a cold first run
    /// on a loaded CI box is seconds. A row that genuinely hangs still fails inside a minute, which is
    /// what matters — the alternative is a suite that flakes under load and gets ignored.
    /// </remarks>
    internal static readonly TimeSpan TerminalTimeout = TimeSpan.FromSeconds(60);

    private readonly ServiceEmulator _emulator;
    private readonly string _workRoot;
    private IHost? _worker;
    private PlaygroundServer? _api;

    private ServiceStack(
        ServiceEmulator emulator,
        StubSiteVerifyHandler siteVerify,
        TestClock clock,
        string conversionsQueue,
        string emailsQueue,
        string rateLimitsTable)
    {
        _emulator = emulator;
        SiteVerify = siteVerify;
        Clock = clock;
        ConversionsQueue = conversionsQueue;
        EmailsQueue = emailsQueue;
        RateLimitsTable = rateLimitsTable;
        Sas = new RecordingSasMinter();
        Metrics = new RecordingPlaygroundMetrics();
        Emails = new RecordingEmailQueue(emailsQueue);

        // Under the test host's own temp root rather than /tmp, so a row that leaves a directory
        // behind leaves it somewhere a developer will find and a CI runner will discard.
        _workRoot = Path.Combine(
            Path.GetTempPath(),
            "rendlio-it-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
    }

    /// <summary>Cloudflare's endpoint, stubbed at the transport.</summary>
    internal StubSiteVerifyHandler SiteVerify { get; }

    /// <summary>
    /// The FS-16 §4 queue this stack's API produces onto and this stack's worker consumes.
    /// </summary>
    /// <remarks>
    /// One per stack rather than one per run. Two rows sharing a queue would each see the other's
    /// leftover message in a depth assertion, and a row that runs a consumer would drain a message a
    /// later row expected to find — so the isolation is at the object whose lifetime matches the
    /// assertion.
    /// </remarks>
    internal string ConversionsQueue { get; }

    /// <summary>The FS-16 §7 <c>emails</c> queue this stack's worker produces onto.</summary>
    internal string EmailsQueue { get; }

    /// <summary>The FS-16 §8.2 counter table this stack's rate limiter writes.</summary>
    internal string RateLimitsTable { get; }

    /// <summary>The API's clock.</summary>
    internal TestClock Clock { get; }

    /// <summary>Every artefact grant the §3.2 route asked for.</summary>
    internal RecordingSasMinter Sas { get; }

    /// <summary>The artefact grants the §3.2 route asked for on ONE job's behalf.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>Its grants, in the order they were asked for.</returns>
    /// <remarks>
    /// A shared stack's recorder accumulates across a row's assertions, and every FS-16 §6 blob name
    /// begins with the job id — so this is the filter that keeps "exactly what was granted for this
    /// job" exact. A row that read <c>Sas.Grants</c> whole on a shared stack would be asserting about
    /// its neighbours.
    /// </remarks>
    internal IReadOnlyList<ArtefactGrant> GrantsFor(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        return
        [
            .. Sas.Grants.Where(grant =>
                grant.BlobName.StartsWith(jobId + "/", StringComparison.Ordinal)),
        ];
    }

    /// <summary>Every FS-16 §9 measurement the worker recorded.</summary>
    internal RecordingPlaygroundMetrics Metrics { get; }

    /// <summary>The §7 <c>emails</c> port, over this run's real queue.</summary>
    internal RecordingEmailQueue Emails { get; }

    /// <summary>Where the worker's per-job directories were created — FS-16 §5's tmpfs, locally.</summary>
    internal string WorkRoot => _workRoot;

    /// <summary>The running API.</summary>
    internal PlaygroundServer Api =>
        _api ?? throw new InvalidOperationException("the stack has not started");

    /// <summary>A client whose base address is the running API.</summary>
    internal HttpClient Client => Api.Client;

    /// <summary>Composes and starts the stack.</summary>
    /// <param name="emulator">The storage every row shares.</param>
    /// <param name="options">What this row needs, or null for the defaults.</param>
    /// <returns>The running stack. The caller owns it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="emulator"/> is null.</exception>
    internal static async Task<ServiceStack> StartAsync(
        ServiceEmulator emulator,
        ServiceStackOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(emulator);

        ServiceStackOptions settings = options ?? new ServiceStackOptions();

        string conversions = settings.ConversionsQueue
            ?? await emulator.CreateQueueAsync("conversions").ConfigureAwait(false);
        string emails = await emulator.CreateQueueAsync("emails").ConfigureAwait(false);
        string table = await emulator.CreateTableAsync().ConfigureAwait(false);

        var stack = new ServiceStack(
            emulator,
            settings.SiteVerify(),
            new TestClock(settings.Clock),
            conversions,
            emails,
            table);

        try
        {
            await stack.StartApiAsync(settings).ConfigureAwait(false);

            if (settings.WithWorker)
            {
                await stack.StartWorkerAsync(settings).ConfigureAwait(false);
            }

            return stack;
        }
        catch
        {
            await stack.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Posts an FS-16 §3.1 multipart body to one of the two POST ladders.</summary>
    /// <param name="body">The body.</param>
    /// <param name="address">The caller's address, as the resolver reads it behind Cloudflare.</param>
    /// <param name="path">Which ladder.</param>
    /// <returns>The response. The caller owns it.</returns>
    internal async Task<HttpResponseMessage> PostAsync(
        MultipartBody body,
        string address = ConversionHarness.Address,
        string path = PlaygroundEndpoints.ConversionsPath)
    {
        using var content = new ByteArrayContent(body.Bytes);
        content.Headers.TryAddWithoutValidation("Content-Type", body.ContentType);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };

        request.Headers.Add(PlaygroundSettings.DefaultClientIpHeader, address);

        return await Client.SendAsync(request).ConfigureAwait(false);
    }

    /// <summary>Posts a workbook and returns the job identifier the 202 named.</summary>
    /// <param name="workbook">The file bytes.</param>
    /// <param name="fileName">The filename the part declares.</param>
    /// <param name="options">The <c>options</c> field, or null to omit it.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="path">Which ladder.</param>
    /// <returns>The job identifier, registered for teardown.</returns>
    internal async Task<string> SubmitAsync(
        byte[] workbook,
        string fileName = "book.xlsx",
        string? options = null,
        string address = ConversionHarness.Address,
        string path = PlaygroundEndpoints.ConversionsPath)
    {
        using HttpResponseMessage response = await PostAsync(
            ConversionHarness.Body(workbook, fileName, options: options),
            address,
            path).ConfigureAwait(false);

        response.StatusCode.ShouldBe(
            System.Net.HttpStatusCode.Accepted,
            await response.Content.ReadAsStringAsync().ConfigureAwait(false));

        using JsonDocument accepted = await PlaygroundServer.BodyAsync(response).ConfigureAwait(false);
        string jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        _emulator.TrackJob(jobId);
        return jobId;
    }

    /// <summary>Reads the FS-16 §3.2 status body once.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The status code and the parsed body. The caller owns the document.</returns>
    internal async Task<(System.Net.HttpStatusCode Status, JsonDocument? Body)> StatusAsync(string jobId)
    {
        using HttpResponseMessage response = await Client
            .GetAsync(new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative))
            .ConfigureAwait(false);

        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return (response.StatusCode, json.Length == 0 ? null : JsonDocument.Parse(json));
    }

    /// <summary>
    /// Polls <c>GET /v1/conversions/{jobId}</c> until it answers <c>done</c> or <c>failed</c>.
    /// </summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The terminal body. The caller owns it.</returns>
    /// <remarks>
    /// Polled through the ROUTE and not by reading <c>status.json</c> directly: a row that watched the
    /// blob would be green on a service whose §3.2 resolution never worked, and the resolution is half
    /// of what every worker row is about.
    /// </remarks>
    internal async Task<JsonDocument> AwaitTerminalAsync(string jobId)
    {
        var elapsed = Stopwatch.StartNew();
        string? last = null;

        while (elapsed.Elapsed < TerminalTimeout)
        {
            (System.Net.HttpStatusCode status, JsonDocument? body) = await StatusAsync(jobId)
                .ConfigureAwait(false);

            if (body is not null)
            {
                last = status + " " + body.RootElement.ToString();

                if (status == System.Net.HttpStatusCode.OK
                    && body.RootElement.TryGetProperty("status", out JsonElement state)
                    && state.GetString() is JobStatusWire.Done or JobStatusWire.Failed)
                {
                    return body;
                }

                body.Dispose();
            }
            else
            {
                last = status.ToString();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
        }

        throw new TimeoutException(
            $"job {jobId} did not reach a terminal state within {TerminalTimeout.TotalSeconds:0} s; "
            + $"the last answer was {last ?? "(none)"}");
    }

    /// <summary>
    /// Polls until the job is terminal AND its message has been retired — FS-16 §5 step 9.
    /// </summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The terminal body. The caller owns it.</returns>
    /// <remarks>
    /// <para><b>Why "terminal" is not the end of the job.</b> §5 writes the status document at step 6
    /// and enqueues the §7 e-mail at step 8, in that order and deliberately: "an e-mail sent ahead of
    /// a status write that then failed would be sent again by the redelivery". So a row that polled
    /// the status route to <c>done</c> and then counted e-mails could count zero on a worker that was
    /// about to send one — measured, as an intermittent failure of exactly that row. The message
    /// deletion is step 9, after step 8, so an empty queue is the worker saying it has finished
    /// everything the submitter will ever see.</para>
    /// <para>Only the rows that assert on a step-8 output need this; the rest stop at
    /// <see cref="AwaitTerminalAsync"/>, which is what a caller of the API can actually observe.</para>
    /// </remarks>
    internal async Task<JsonDocument> AwaitRetiredAsync(string jobId)
    {
        JsonDocument terminal = await AwaitTerminalAsync(jobId).ConfigureAwait(false);

        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TerminalTimeout)
        {
            if (await Queue.DepthAsync(ConversionsQueue).ConfigureAwait(false) == 0)
            {
                return terminal;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100)).ConfigureAwait(false);
        }

        terminal.Dispose();
        throw new TimeoutException(
            $"job {jobId} reached a terminal state but its message was still on "
            + $"{ConversionsQueue} {TerminalTimeout.TotalSeconds:0} s later, so FS-16 §5 step 9 "
            + "never ran and steps 7 and 8 cannot be asserted");
    }

    /// <summary>
    /// Polls until FS-16 §5 step 9's tmpfs sweep has run, then asserts the work root is empty.
    /// </summary>
    /// <param name="workRoot">The consumer's <c>PLAY_WORK_ROOT</c>.</param>
    /// <param name="jobId">The job whose per-job directory must be gone.</param>
    /// <returns>A task that completes when both are true, or fails saying which was not.</returns>
    /// <remarks>
    /// <para>Step 9 has two halves and the QUEUE DELETE is the first: the sweep runs in the
    /// <c>finally</c> after it. So a queue at depth 0 — which is all
    /// <see cref="AwaitRetiredAsync"/> can wait for — is observable while the directory is still
    /// there, and reading it once made this a race.</para>
    /// <para>The failure message names the other way it can end, because the worker tolerates it
    /// deliberately: <c>DeleteWorkDirectory</c> logs and swallows <see cref="IOException"/> and
    /// <see cref="UnauthorizedAccessException"/>, so a recursive delete that loses a race with a
    /// file scanner leaves the directory for good. That is a real red on the claim "tmpfs cleaned",
    /// and it should read as one rather than as a timeout nobody can place.</para>
    /// </remarks>
    internal static async Task AwaitSweptAsync(string workRoot, string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        string perJob = Path.Combine(workRoot, jobId);
        var elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < TerminalTimeout
            && (Directory.Exists(perJob) || Directory.GetFileSystemEntries(workRoot).Length != 0))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100)).ConfigureAwait(false);
        }

        Directory.Exists(perJob).ShouldBeFalse(
            $"FS-16 §5 step 9 did not remove {perJob} within {TerminalTimeout.TotalSeconds:0} s of "
            + "the message being deleted. The worker sweeps in a finally on every path, and it "
            + "SWALLOWS an IOException while doing so — so a directory still here is either that "
            + "swallow or a sweep that never ran.");

        Directory.GetFileSystemEntries(workRoot).ShouldBeEmpty(
            "and nothing else is left in the work root either");
    }

    /// <summary>Stops both hosts and releases the stubbed transport and the work root.</summary>
    /// <returns>A task that completes once both ports are released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_worker is { } worker)
        {
            // StopAsync rather than Dispose alone: the consumer's ExecuteAsync has to observe the
            // stopping token and leave its lease alone, which is the shutdown path FS-16 §4 relies on.
            await worker.StopAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            worker.Dispose();
        }

        if (_api is not null)
        {
            await _api.DisposeAsync().ConfigureAwait(false);
        }

        SiteVerify.Dispose();

        try
        {
            if (Directory.Exists(_workRoot))
            {
                Directory.Delete(_workRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // The worker removes its own per-job directories; this is the parent, and a row that
            // asserted on it has already read what it needed.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }

    private async Task StartApiAsync(ServiceStackOptions settings)
    {
        var configuration = new List<(string Key, string? Value)>
        {
            (PlaygroundSettings.EnabledKey, settings.Enabled ? "true" : "false"),
            (PlaygroundSettings.StorageEmulatorKey, ServiceEmulator.ConnectionString),
            (PlaygroundSettings.JobsQueueKey, ConversionsQueue),
            (PlaygroundSettings.RateLimitsTableKey, RateLimitsTable),
            (TurnstileVerifier.SecretKeySetting, settings.TurnstileSecret),
        };

        if (settings.RatePerHour is { } perHour)
        {
            configuration.Add((
                PlaygroundSettings.RatePerHourKey,
                perHour.ToString(CultureInfo.InvariantCulture)));
        }

        _api = await PlaygroundServer.StartAsync(
            configureRoutes: null,
            services =>
            {
                services.AddSingleton<TimeProvider>(Clock);

                // The one port Azurite cannot serve. Registered here — before the host's own
                // AddBlobStorage? no: PlaygroundApiHost applies this hook AFTER it, which is what
                // makes an AddSingleton here displace the emulator minter that cannot sign.
                services.AddSingleton<IArtefactSasMinter>(Sas);

                // The transport under the shipped verifier, so the form encoding, the endpoint and
                // the reading of `success` are all still the service's own.
                services.AddHttpClient(TurnstileVerifier.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => SiteVerify);
            },
            [.. configuration]).ConfigureAwait(false);
    }

    private async Task StartWorkerAsync(ServiceStackOptions settings)
    {
        Directory.CreateDirectory(_workRoot);

        var configuration = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [WorkerSettings.StorageAccountKey] = string.Empty,
            [WorkerSettings.StorageEmulatorKey] = ServiceEmulator.ConnectionString,
            [WorkerSettings.ConversionsQueueKey] = ConversionsQueue,
            [WorkerSettings.EmailsQueueKey] = EmailsQueue,
            [WorkerSettings.ConvertCliKey] = StubCliBinary.Path,
            [WorkerSettings.DiagnoseCliKey] = StubCliBinary.Path,
            [WorkerSettings.WorkRootKey] = _workRoot,
        };

        _worker = WorkerHost.Build(
            [],
            builder => builder.AddInMemoryCollection(configuration),
            builder =>
            {
                builder.Services.AddSingleton<IPlaygroundMetrics>(Metrics);
                builder.Services.AddSingleton<IEmailQueue>(Emails);

                if (settings.CliTimeout is { } timeout)
                {
                    // WorkerSettings has no configuration key for --timeout by design, and JobRunner
                    // resolves its settings from the container — so the row that needs the W8109
                    // discriminator re-registers them rather than exporting a variable that does not
                    // exist. Everything else on the replacement is read back out of the settings the
                    // host itself composed, so this cannot silently become a second configuration.
                    var composed = WorkerSettings.Read(
                        new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());

                    // Named, every one. ROUND 1 [Low]: fourteen positional arguments of which
                    // four are `string?` and two are `bool` would re-map silently if that
                    // constructor were ever reordered, and the compiler would say nothing.
                    builder.Services.AddSingleton(new WorkerSettings(
                        convertCli: composed.ConvertCli,
                        diagnoseCli: composed.DiagnoseCli,
                        conversionsQueue: composed.ConversionsQueue,
                        workRoot: composed.WorkRoot,
                        poisonDequeues: composed.PoisonDequeues,
                        hardKill: composed.HardKill,
                        cliTimeout: timeout,
                        emailsQueue: composed.EmailsQueue,
                        thumbnailPages: composed.ThumbnailPages,
                        thumbnailDpi: composed.ThumbnailDpi,
                        corpusInboxEnabled: composed.CorpusInboxEnabled,
                        corpusCopyFailed: composed.CorpusCopyFailed,
                        storageAccount: composed.StorageAccount,
                        storageEmulator: composed.StorageEmulator));
                }

                if (settings.StubHooks.Count != 0)
                {
                    builder.Services.AddSingleton<ICliRunner>(provider => new CliRunner(
                        provider.GetRequiredService<WorkerSettings>().HardKill,
                        StubCliBinary.WithHooks([.. settings.StubHooks])));
                }
            });

        await _worker.StartAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// The FS-16 §7 <c>emails</c> port, over a real queue, remembering what went through it.
/// </summary>
/// <remarks>
/// <para><b>A real queue and not a list, because the row says "enqueued".</b>
/// <c>apps/playground-email</c> drains this queue in production and reads the body as JSON text with
/// the SDK's base64 message encoding, so writing it the same way is what makes <c>play-email-flow</c>
/// a hand-off rather than a method call. The list beside it is what the row asserts ON — how many,
/// and what shape — because reading a queue back would consume the message the assertion is about.
/// </para>
/// <para><b>Why the suite supplies this at all.</b> <see cref="WorkerHost"/> registers
/// <c>UnconfiguredStorage</c> for <see cref="IEmailQueue"/> in every configuration: the worker's
/// Azure adapter for the §7 queue is still ahead of the lane. So the row's boundary is that the
/// WORKER's half — one message, once, for a <c>done</c> job that asked — is asserted here, and the
/// send half is <c>apps/playground-email</c>'s own suite.</para>
/// </remarks>
internal sealed class RecordingEmailQueue : IEmailQueue
{
    private readonly List<string> _bodies = [];
    private readonly Lock _gate = new();
    private readonly string _queue;

    /// <summary>Creates the port over one queue.</summary>
    /// <param name="queue">The queue name this run's emulator created.</param>
    internal RecordingEmailQueue(string queue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        _queue = queue;
    }

    /// <summary>Every body enqueued, in order.</summary>
    internal IReadOnlyList<string> Bodies
    {
        get
        {
            lock (_gate)
            {
                return [.. _bodies];
            }
        }
    }

    /// <summary>The bodies enqueued for ONE job.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>Its messages, in order.</returns>
    /// <remarks>
    /// The same reason <c>ServiceStack.GrantsFor</c> exists: a shared stack's recorder accumulates,
    /// and "exactly one e-mail" is a claim about a job rather than about a process.
    /// </remarks>
    internal IReadOnlyList<string> BodiesFor(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        return
        [
            .. Bodies.Where(body =>
                body.Contains("\"jobId\":\"" + jobId + "\"", StringComparison.Ordinal)),
        ];
    }

    /// <inheritdoc />
    public async Task SendAsync(string body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        QueueClient client = ServiceEmulator.Queues().GetQueueClient(_queue);
        await client.SendMessageAsync(body, cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            _bodies.Add(body);
        }
    }
}

/// <summary>The FS-16 §9 recorder, remembering rather than exporting.</summary>
/// <remarks>
/// A <see cref="System.Diagnostics.Metrics.Meter"/> is published process-wide and this suite's rows
/// run in one process beside every other test class, so a listener would have to disentangle whose
/// measurement it saw. Substituting the PORT is unambiguous, and the recorder's own contract — which
/// names and which labels — is <c>apps/playground-telemetry</c>'s suite, not this one's.
/// </remarks>
internal sealed class RecordingPlaygroundMetrics : IPlaygroundMetrics
{
    private readonly List<string> _conversions = [];
    private readonly List<int> _exits = [];
    private readonly Lock _gate = new();

    /// <summary>Every <c>ConversionCompleted</c> status, in order.</summary>
    internal IReadOnlyList<string> Conversions
    {
        get
        {
            lock (_gate)
            {
                return [.. _conversions];
            }
        }
    }

    /// <summary>Every engine exit code recorded, in order.</summary>
    internal IReadOnlyList<int> EngineExits
    {
        get
        {
            lock (_gate)
            {
                return [.. _exits];
            }
        }
    }

    /// <inheritdoc />
    public void UploadAccepted()
    {
    }

    /// <inheritdoc />
    public void UploadRejected(string? reason)
    {
    }

    /// <inheritdoc />
    public void ConversionCompleted(string status)
    {
        lock (_gate)
        {
            _conversions.Add(status);
        }
    }

    /// <inheritdoc />
    public void ConversionDuration(TimeSpan elapsed)
    {
    }

    /// <inheritdoc />
    public void EngineExited(int exitCode)
    {
        lock (_gate)
        {
            _exits.Add(exitCode);
        }
    }

    /// <inheritdoc />
    public void ReportFeature(string? featureId, string? status)
    {
    }

    /// <inheritdoc />
    public void ReportWarning(string? code)
    {
    }

    /// <inheritdoc />
    public void EmailSent(string? templateName)
    {
    }

    /// <inheritdoc />
    public void CleanupDeletedBlobs(long count)
    {
    }

    /// <inheritdoc />
    public void ObserveQueueDepth(long? depth)
    {
    }
}
