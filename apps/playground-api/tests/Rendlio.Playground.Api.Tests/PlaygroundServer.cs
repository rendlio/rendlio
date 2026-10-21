using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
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
/// sockets bring a real clock with them; <see cref="RequestTimeout"/> is the one this fixture sets
/// and the argument for the number.</para>
/// <para><c>PLAY_*</c> values are supplied as in-memory configuration rather than as process
/// environment variables. Environment variables are process-global, so two tests with different
/// kill-switch settings would race; configuration added by
/// <see cref="PlaygroundApiHost.Build"/> is per-instance
/// and, being added last, also overrides anything the ambient environment happens to define —
/// <b>for the keys a test names</b>. A key no test mentions is absent from the collection, and the
/// environment provider underneath it answers instead. See
/// <see cref="ConfigurationWithoutAmbientStorage"/> for the two keys where that is not survivable
/// and what this fixture does about it.</para>
/// </remarks>
internal sealed class PlaygroundServer : IAsyncDisposable
{
    /// <summary>
    /// How long <see cref="Client"/> waits for a response before it reports the request as hung.
    /// </summary>
    /// <remarks>
    /// <para><b>Five minutes is a decision; the 100 seconds it replaces was a default.</b>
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
    /// <para><b>Why not <see cref="Timeout.InfiniteTimeSpan"/>.</b> Nothing else in this assembly
    /// bounds a test: there is no <c>xunit.runner.json</c> and no <c>[Fact(Timeout = …)]</c>, so an
    /// infinite deadline would trade a flaky red for a run that never ends. Five minutes is three
    /// times the ceiling that was breached and roughly sixty times the whole assembly's duration on
    /// a quiet box, so reaching it means a test stopped rather than that it was queued.</para>
    /// <para><b>Why the deadline and not the parallelism.</b> Capping <c>MaxParallelThreads</c> was
    /// the alternative. It would slow every run on an idle box, and it cannot touch the term that
    /// dominated the measurement — the competing test hosts were other processes, which this
    /// assembly does not schedule. A longer deadline costs nothing when the box is quiet and is the
    /// whole fix when it is not.</para>
    /// </remarks>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(5);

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
            configureServices);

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
