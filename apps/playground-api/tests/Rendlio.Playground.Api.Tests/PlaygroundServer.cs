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
/// handling. Port 0 means the OS picks a free port, so parallel test classes never collide.</para>
/// <para><c>PLAY_*</c> values are supplied as in-memory configuration rather than as process
/// environment variables. Environment variables are process-global, so two tests with different
/// kill-switch settings would race; configuration added by
/// <see cref="PlaygroundApiHost.Build"/> is per-instance
/// and, being added last, also overrides anything the ambient environment happens to define.</para>
/// </remarks>
internal sealed class PlaygroundServer : IAsyncDisposable
{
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
    /// present-and-empty, which is how the "unset" cases are expressed.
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
        var configuration = settings
            .Where(setting => setting.Value is not null)
            .ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);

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

        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single(), UriKind.Absolute) };
        return new PlaygroundServer(app, client);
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
