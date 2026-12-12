using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The real service, booted on a loopback port and driven over HTTP.
/// </summary>
/// <remarks>
/// <para>The FS-16 §13 rows this suite exists for — <c>play-samples-gallery</c> and
/// <c>play-killswitch-body</c> — are statements about HTTP responses: a status code, a content type,
/// a JSON body, a CORS header. Calling the handler delegates directly would assert none of those,
/// because the routing table, the CORS middleware, the status-code-pages middleware and the JSON
/// options are all part of the answer. So the suite starts Kestrel on <c>127.0.0.1:0</c> and asks
/// the questions with an <see cref="HttpClient"/>.</para>
/// <para>Loopback only, and no package to do it: <c>WebApplicationFactory</c> lives in
/// <c>Microsoft.AspNetCore.Mvc.Testing</c>, which this lane may not reference (apps/README.md,
/// "Dependencies"). Kestrel and <see cref="HttpClient"/> are both in the shared framework, so this
/// costs nothing and — unlike a <c>TestServer</c> — exercises real sockets and real header
/// handling. Port 0 means the OS picks a free port, so parallel test classes never collide. Real
/// sockets bring real clocks with them, one at each end: <see cref="RequestTimeout"/> is the
/// client's and <see cref="ServerIdleTimeout"/> is the server's, and each carries the argument for
/// its own number.</para>
/// <para><c>PLAY_*</c> values are supplied as in-memory configuration rather than as process
/// environment variables. Environment variables are process-global, so two tests with different
/// kill-switch settings would race; configuration added by
/// <see cref="PlaygroundApiHost.Build"/> is per-instance
/// and, being added last, also overrides anything the ambient environment happens to define —
/// <b>for the keys a test names</b>. A key no test mentions is absent from the collection, and the
/// environment provider underneath it answers instead. See
/// <see cref="ConfigurationWithoutAmbientStorage"/> for the two keys where that is not survivable
/// and what this fixture does about it.</para>
/// <para><b>How many of these run at once is also a decision</b>, and it lives in the
/// <c>xunit.runner.json</c> beside this file: <c>maxParallelThreads</c> is <c>0.25x</c>, a quarter
/// of the box. Almost every test here boots one of these servers, and xUnit's default is one
/// collection per core — so on a 24-core box this suite alone starts 24 hosts at once, and this
/// project's boxes routinely run several of these suites at once, one per worktree. Measured
/// (RE-483): at one collection per core, five concurrent runs of this assembly leave a class's
/// first request unanswered for <b>minutes</b> — 34 of them past five whole minutes, on the client's
/// own clock — and every one of the five runs came back red; at a quarter of the box the same five
/// runs are 3,980 executions with no failure. On one run against a box already carrying 31 other
/// <c>dotnet</c> processes, this assembly took <b>21 seconds</b> capped and <b>2 m 26 s</b>
/// uncapped. A quarter is the number because four such runs then still fit on one box. What it
/// costs where it buys nothing is <b>one second</b>: in the Linux container CI uses — 24 cores and
/// nothing else in it — this assembly is 3 seconds capped where it was 2 uncapped.</para>
/// </remarks>
internal sealed class PlaygroundServer : IAsyncDisposable
{
    /// <summary>
    /// How long <see cref="Client"/> waits for a response before it reports the request as hung.
    /// </summary>
    /// <remarks>
    /// <para><b>Ten minutes is a decision; the 100 seconds it replaces was a default.</b>
    /// <see cref="HttpClient"/> ships with a 100-second timeout, sized for a client calling a remote
    /// server across a network it does not control. This client calls a server in its own process
    /// over loopback, where a response that is coming at all comes in single-digit milliseconds — so
    /// no work the service could legitimately be doing consumes that budget, and the only thing that
    /// ever consumed it was the scheduler. A deadline whose sole reachable cause is "the box was
    /// busy" reports the wrong thing: it fails a test that was going to pass.</para>
    /// <para><b>Measured, not guessed (RE-483).</b> Six runs of one unchanged tree on a 24-core
    /// Windows box produced 29 failures across four of them, in a different set of tests every time.
    /// Every one was <c>TaskCanceledException: … the configured HttpClient.Timeout of 100 seconds
    /// elapsing</c>; not one was an assertion; and there was exactly one per test class — the first
    /// request each class makes. The same assembly on the same tree with no other test host on the
    /// box: 5 seconds, zero failures. In the Linux container CI uses: 2–4 seconds, which is why CI
    /// has never seen this. The mechanism is cold start, not a slow response: xUnit runs one
    /// collection per core, every class here boots its own Kestrel and DI container, and on a shared
    /// box the first request of a class queues behind minutes of its siblings' start-up. It
    /// arrives — it just arrives late.</para>
    /// <para><b>Why ten minutes and not the five this started at.</b> Five was the first answer and
    /// the measurement moved it. With the cap in the class remarks in place and three solution-wide
    /// runs competing on a box already carrying 32 other <c>dotnet</c> processes, the slowest row in
    /// this assembly took <b>273 seconds</b> — green, and nine per cent short of a five-minute
    /// deadline. A deadline a tenth above the worst load this suite has been measured under is not a
    /// deadline, it is a coin flip. Ten minutes is a little over twice that row and six times the
    /// default it replaces. What it costs is how long a genuine hang takes to report, and the cap
    /// bounds that too: one hung test holds one of six threads.</para>
    /// <para><b>Why not <see cref="Timeout.InfiniteTimeSpan"/>.</b> Nothing else in this assembly
    /// bounds a test: <c>xunit.runner.json</c> caps how many collections run at once and sets no
    /// per-test timeout, and there is no <c>[Fact(Timeout = …)]</c> — so an infinite deadline would
    /// trade a flaky red for a run that never ends. Ten minutes is still inside the order of
    /// magnitude past the default where a finite deadline stops being one, which
    /// <see cref="PlaygroundServerGuardTests"/> says out loud.</para>
    /// <para><b>This deadline alone was not the fix, and the measurement said so.</b> With the
    /// client's clock moved and nothing else touched, the suite went on reddening under load in the
    /// same shape — one test per class, never an assertion — with a different message: the request
    /// died on <c>IOException: An existing connection was forcibly closed by the remote host</c>
    /// instead, having received no response byte. A loopback request has a clock at each end, and
    /// only this one had moved. <see cref="ServerIdleTimeout"/> is the other end; the
    /// <c>xunit.runner.json</c> beside this file is what shortened the queue both of them were
    /// waiting out. All three were measured together, and the measurement is in the project's
    /// internal test notes.</para>
    /// </remarks>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long the server waits on a connection that is telling it nothing before it closes that
    /// connection.
    /// </summary>
    /// <remarks>
    /// <para><b>The invariant, and it is the whole point of the number.</b> Exactly one clock in
    /// this fixture may end a request, and it is the client's, because that is the only one whose
    /// expiry means something a reader can act on: "the request this test made never came back".
    /// Every clock on the server side must therefore outlast <see cref="RequestTimeout"/> — so this
    /// is written as a multiple of it rather than as its own literal, and raising one can no longer
    /// silently invert the pair. Three times ten minutes is thirty; a server clock can only ever
    /// fire late on a busy box, never early, so the margin only has to be a margin. Nothing waits
    /// thirty minutes for it either way — the fixture disposes the host at the end of the test that
    /// booted it, which closes the listener and every connection on it.</para>
    /// <para><b>What it replaces.</b> Kestrel arms a timer the moment a connection is accepted and
    /// again every time it starts waiting for a request, and the two that can fire before this
    /// service has answered anything are <c>KeepAliveTimeout</c> (130 seconds) and
    /// <c>RequestHeadersTimeout</c> (30 seconds). Both are inside the client's deadline. Those
    /// defaults are sized for a public server protecting itself from a peer that is slow, gone or
    /// hostile; this server's only peer is the test that booted it, on loopback, in the same
    /// process, and that peer cannot be any of those things. What it can be is descheduled, and
    /// then the connection carries a request the box has merely queued — which both defaults read
    /// as a peer that has stopped talking.</para>
    /// <para><b>Measured, not guessed (RE-483).</b> Five concurrent runs of this assembly on a
    /// 24-core Windows box: 13 failures across four of the five, every one of them a transport
    /// error and not one an assertion. Lift these four and re-run the same five, and the transport
    /// errors are gone — replaced by 34 failures on
    /// <c>HttpClient.Timeout of 300 seconds elapsing</c>, the client's deadline as it then stood.
    /// That is the same queued request, reported
    /// by the only clock left; it is the proof that these four were what closed those connections,
    /// and it is also why the <c>xunit.runner.json</c> cap had to land with them. With all three in
    /// place the same five runs are 3,980 executions and no failure at all.</para>
    /// <para><b>The two data rates are turned off, not slowed.</b> The other two wall-clock members
    /// of <c>KestrelServerLimits</c> — <c>MinRequestBodyDataRate</c> and
    /// <c>MinResponseDataRate</c>, 240 bytes/second after a 5-second grace — police how fast the
    /// PEER moves bytes, and the peer here is a starved test thread reading its own response. A
    /// rate is the wrong shape of decision for that, and there is no rate low enough to be about
    /// the service rather than about the scheduler, so both are <see langword="null"/>. Kestrel
    /// aborts the connection when they trip, which is the same unreadable red by another route.
    /// </para>
    /// <para><b>Those four are the whole set</b> — <c>KestrelServerLimits</c> exposes no other
    /// wall-clock policy, and <c>PlaygroundServerGuardTests</c> fails with the name of a fifth if a
    /// later runtime adds one. The HTTP/2 and HTTP/3 keep-alive pings hang off <c>Limits.Http2</c>
    /// and <c>Limits.Http3</c> and are unreachable here: this client speaks 1.1 over plaintext
    /// loopback.</para>
    /// </remarks>
    internal static readonly TimeSpan ServerIdleTimeout = RequestTimeout * 3;

    private readonly WebApplication _app;

    private PlaygroundServer(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    /// <summary>A client whose base address is the running server.</summary>
    internal HttpClient Client { get; }

    /// <summary>
    /// The running application's configuration root, so a test can change a setting on a server
    /// that is already serving.
    /// </summary>
    /// <remarks>
    /// FS-16 §8.3 bounds a kill-switch flip at 30 seconds and this service caches nothing, so the
    /// requirement is about ONE running instance answering differently — not about two servers
    /// booted with two values. Assigning through this indexer is what a reloading configuration
    /// provider does to the same root at run time.
    /// </remarks>
    internal IConfiguration Configuration => _app.Configuration;

    /// <summary>
    /// The running application's services, so a test can reach a singleton the host built rather
    /// than one it registered itself.
    /// </summary>
    /// <remarks>
    /// One consumer today: the FS-16 §9 counters. A <see cref="System.Diagnostics.Metrics.Meter"/>
    /// is published process-wide, and test classes here run in parallel, so a listener has to know
    /// WHICH server's meter it is watching — the <c>IMeterFactory</c> this exposes is that identity
    /// (every meter it creates carries it as its scope).
    /// </remarks>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Boots the service with the given configuration.</summary>
    /// <param name="settings">
    /// Configuration entries, highest precedence. A null value leaves the key absent rather than
    /// present-and-empty, which is how the "unset" cases are expressed — except for the two
    /// <c>PLAY_STORAGE_*</c> keys, which are present-and-empty whatever a test says. See
    /// <see cref="ConfigurationWithoutAmbientStorage"/> for why the difference exists.
    /// </param>
    /// <returns>The running server.</returns>
    internal static Task<PlaygroundServer> StartAsync(params (string Key, string? Value)[] settings) =>
        StartAsync(null, null, settings);

    /// <summary>
    /// Boots the service with the FS-16 §3.2 storage ports registered, so the status route has
    /// something to read.
    /// </summary>
    /// <param name="store">The two §6 containers.</param>
    /// <param name="minter">The SAS minter whose grants the policy assertions read.</param>
    /// <param name="time">The clock the one-hour expiry is measured from.</param>
    /// <param name="logs">
    /// Optional capture of what the service writes to its log. Supplied only by the tests that
    /// assert on a log line; the rest leave the host's own providers alone.
    /// </param>
    /// <param name="settings">Configuration entries, highest precedence.</param>
    /// <returns>The running server.</returns>
    /// <remarks>
    /// Registered through <see cref="PlaygroundApiHost.Build"/>'s service seam, which is the same
    /// seam the Azure adapters will use — so the composition under test differs from the deployed
    /// one in the adapters alone, not in how the route reaches them.
    /// </remarks>
    internal static Task<PlaygroundServer> StartWithJobsAsync(
        IJobStore store,
        IArtefactSasMinter minter,
        TimeProvider time,
        ILoggerProvider? logs = null,
        params (string Key, string? Value)[] settings) =>
        StartAsync(
            configureRoutes: null,
            services =>
            {
                services.AddSingleton(store);
                services.AddSingleton(minter);
                services.AddSingleton(time);

                if (logs is not null)
                {
                    // An extra provider on the host's own factory rather than a logger handed to the
                    // route: what is under test is that the SERVICE logs, so the log has to be
                    // collected the way a real sink would collect it.
                    services.AddSingleton(logs);
                }
            },
            settings);

    /// <summary>Boots the service with extra routes and the given configuration.</summary>
    /// <param name="configureRoutes">
    /// Extra routes, mapped after the real ones. Used only to reach the exception handler, which
    /// nothing on the deployed surface can trigger.
    /// </param>
    /// <param name="settings">Configuration entries, highest precedence.</param>
    /// <returns>The running server.</returns>
    internal static Task<PlaygroundServer> StartAsync(
        Action<IEndpointRouteBuilder>? configureRoutes,
        params (string Key, string? Value)[] settings) =>
        StartAsync(configureRoutes, configureServices: null, settings);

    /// <summary>Boots the service with extra routes, extra services and the given configuration.</summary>
    /// <param name="configureRoutes">
    /// Extra routes, mapped after the real ones. Used only to reach the exception handler, which
    /// nothing on the deployed surface can trigger.
    /// </param>
    /// <param name="configureServices">
    /// Extra registrations, which win over the host's own — they are applied after its clock, a
    /// plain <c>Add</c> a later one overrides, and before the rate limiter's, which are all
    /// <c>TryAdd</c>. Used to supply the FS-16 §3.2 status route's storage ports, and to substitute
    /// the rate limiter's STORAGE and nothing else, so the FS-16 §13 row
    /// <c>play-rate-limit-11th</c> is answered by the deployed limiter over a table that lives in
    /// memory rather than by a stand-in for the limiter.
    /// </param>
    /// <param name="settings">Configuration entries, highest precedence.</param>
    /// <returns>The running server.</returns>
    internal static async Task<PlaygroundServer> StartAsync(
        Action<IEndpointRouteBuilder>? configureRoutes,
        Action<IServiceCollection>? configureServices,
        params (string Key, string? Value)[] settings)
    {
        Dictionary<string, string?> configuration = ConfigurationWithoutAmbientStorage(settings);

        // Port 0: the OS assigns. Read back from app.Urls once the server has bound.
        configuration[WebHostDefaults.ServerUrlsKey] = "http://127.0.0.1:0";

        WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(configuration),
            configureRoutes,
            services =>
            {
                // First, so that a caller's own registrations still land exactly where the seam's
                // contract puts them — after the host's, before the TryAdd ones. Nothing in this
                // suite configures Kestrel, and a test that did would win, which is the right way
                // round for a seam documented as "whatever is registered here wins".
                LetTheClientOwnTheDeadline(services);
                configureServices?.Invoke(services);
            });

        try
        {
            await app.StartAsync().ConfigureAwait(false);
        }
        catch
        {
            await app.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single(), UriKind.Absolute),
            Timeout = RequestTimeout,
        };

        return new PlaygroundServer(app, client);
    }

    /// <summary>
    /// Lifts every wall-clock limit this server would otherwise police its client with, so that
    /// <see cref="RequestTimeout"/> is the only deadline in the fixture that can end a request.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <remarks>
    /// Through the options seam and not the <c>Kestrel:Limits:*</c> configuration keys the fixture's
    /// in-memory collection could just as easily carry: a mistyped key there is ignored in silence,
    /// and this file's whole subject is a fixture setting that was silently absent. The property
    /// names below are the compiler's problem instead. <see cref="ServerIdleTimeout"/> has the
    /// numbers and the argument for them.
    /// </remarks>
    private static void LetTheClientOwnTheDeadline(IServiceCollection services) =>
        services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.KeepAliveTimeout = ServerIdleTimeout;
            options.Limits.RequestHeadersTimeout = ServerIdleTimeout;
            options.Limits.MinRequestBodyDataRate = null;
            options.Limits.MinResponseDataRate = null;
        });

    /// <summary>
    /// The entries a test named, over a mask that hides whatever <c>PLAY_STORAGE_*</c> the machine
    /// running the suite happens to export.
    /// </summary>
    /// <param name="settings">
    /// Configuration entries, highest precedence. A null value leaves the key absent rather than
    /// present-and-empty — except for the two storage keys, which stay masked.
    /// </param>
    /// <returns>A fresh dictionary the caller owns.</returns>
    /// <remarks>
    /// <para><b>Why those two keys are written even when no test names them.</b> Every other
    /// <c>PLAY_*</c> setting shapes a response document or a policy; these two decide whether the
    /// FS-16 §3.2 ports EXIST, because <see cref="JobStorageRegistration.AddBlobStorage"/>
    /// composes an adapter from them. Before there were adapters the ambient environment could not
    /// change the shape of the container, so leaving an unnamed key absent cost nothing; now it
    /// decides what the suite is testing.</para>
    /// <para><b>Measured, not feared.</b> With <c>PLAY_STORAGE_EMULATOR</c> exported — the value
    /// this lane's README tells a developer to set — the four tests that assert "no adapter, so
    /// 501" fail on real assertions, and
    /// <c>JobStatusResilienceTests.The_501_is_not_something_a_shared_cache_may_keep</c> comes back
    /// <c>404</c>: the reads reach a real emulator whose containers do not exist, so a job that was
    /// never looked for is reported gone — the fabricated 404 that class exists to forbid. With an
    /// account name exported instead, the real store resolves a cloud host and
    /// <c>DefaultAzureCredential</c> goes hunting for a token, which is the one thing this lane is
    /// built not to do (<c>apps-ci.yml</c>: no secret, no <c>azure/login</c>).</para>
    /// <para><b>An empty entry is how "unset" is spelled to the reader.</b>
    /// <c>PlaygroundSettings.ReadStorage</c> tests both values with
    /// <see cref="string.IsNullOrWhiteSpace"/>, so a masked key composes exactly what a clean
    /// machine composes: no adapter, and a 501. The mask is a floor and not a ceiling — it goes in
    /// BEFORE the named entries, so a test that does mean to configure storage still gets what it
    /// asked for.</para>
    /// <para><b>It masks BOTH keys even when a test names one of them</b>, because the exposure runs
    /// in both directions: a test that configures the emulator and says nothing about the account
    /// gets "both are set" — a boot failure — on a machine that exports
    /// <c>PLAY_STORAGE_ACCOUNT</c>. Naming one shape is not saying the other is absent, and this is
    /// where it becomes so.</para>
    /// <para><b>Public to the whole suite, and on this type on purpose.</b> Callers that never start
    /// a server use it too — <c>JobStorageRegistrationTests</c>, <c>RateLimitSettingsTests</c> and
    /// <c>RateLimitPurgeTests</c> all build the host and ask the container. It lives here anyway
    /// because this type's remarks are where this suite states how it supplies <c>PLAY_*</c>
    /// configuration at all, and one place deciding beats four copies of the same three lines.</para>
    /// </remarks>
    internal static Dictionary<string, string?> ConfigurationWithoutAmbientStorage(
        params (string Key, string? Value)[] settings)
    {
        Dictionary<string, string?> configuration = new(StringComparer.Ordinal)
        {
            [PlaygroundSettings.StorageAccountKey] = string.Empty,
            [PlaygroundSettings.StorageEmulatorKey] = string.Empty,
        };

        foreach ((string key, string? value) in settings)
        {
            if (value is not null)
            {
                configuration[key] = value;
            }
        }

        return configuration;
    }

    /// <summary>Stops the server and disposes the client.</summary>
    /// <returns>A task that completes once the port is released.</returns>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Reads a response body as a JSON document, for assertions on the wire shape.</summary>
    /// <param name="response">The response to read.</param>
    /// <returns>The parsed body. The caller owns it.</returns>
    internal static async Task<JsonDocument> BodyAsync(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        json.ShouldNotBeNullOrEmpty(
            "FS-16 §3 promises a JSON body; an empty one is not the envelope");
        return JsonDocument.Parse(json);
    }
}
