using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Metrics;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Samples;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api;

/// <summary>
/// Composes the FS-16 §3 minimal API. <c>Program.cs</c> runs what this builds, and so does the test
/// suite — the deployed composition and the tested composition are the same code, not two copies.
/// </summary>
internal static class PlaygroundApiHost
{
    /// <summary>
    /// Where the app listens when the platform said nothing. 8080 is the Bicep seed's
    /// <c>targetPort</c>, so a mismatch here is an ingress that answers nothing.
    /// </summary>
    internal const string DefaultUrls = "http://0.0.0.0:8080";

    /// <summary>The CORS policy the whole surface runs under.</summary>
    internal const string CorsPolicyName = "playground-site";

    /// <summary>
    /// The response headers cross-origin script is allowed to read, beyond the seven the CORS
    /// safelist grants unconditionally. One entry today: <c>Retry-After</c>, without which the
    /// FS-16 §3.1 step 3 refusal arrives at the island unactionable.
    /// </summary>
    /// <remarks>
    /// A field rather than an inline argument so the list is a thing with a name that a reviewer of
    /// the next header can find. Kept as short as the surface allows — see the policy's comment.
    /// </remarks>
    private static readonly string[] ExposedResponseHeaders = ["Retry-After"];

    /// <summary>Builds the application.</summary>
    /// <param name="args">Process arguments, passed through to the host builder.</param>
    /// <param name="configure">
    /// Optional extra configuration, applied last so it wins. The test suite uses it to pin a
    /// loopback port and the <c>PLAY_*</c> values under test; nothing in the deployed path passes it.
    /// </param>
    /// <param name="configureRoutes">
    /// Optional extra routes, mapped after the real ones. Exists for one reason: the exception
    /// handler above can only be tested by something that throws, and the deployed surface has no
    /// such route — deliberately. Nothing in the deployed path passes it, so the pipeline under test
    /// is still the pipeline that ships.
    /// </param>
    /// <param name="configureServices">
    /// Optional extra registrations, and whatever is registered here wins — from both directions:
    /// they are applied after the clock and after the FS-16 §3.2 storage adapters, both of which are
    /// plain <c>Add</c>s a later one overrides, and before
    /// <see cref="RateLimiting.RateLimitingServices"/>, every one of whose registrations is a
    /// <c>TryAdd</c>. The FS-16 §3.2 status route reads its blob store and its SAS minter out of the
    /// container, so this is where a test supplies them — displacing the Azure adapters registered
    /// from <c>PLAY_STORAGE_*</c> just above the call. It is also how the FS-16 §13 row
    /// <c>play-rate-limit-11th</c> substitutes the rate limiter's storage (the transport) and still
    /// drives the deployed limiter, the deployed settings and the deployed endpoint. Nothing in the
    /// deployed path passes it.
    /// </param>
    /// <returns>The built application, not yet started.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A <c>PLAY_*</c> setting or the gallery document is malformed.</exception>
    internal static WebApplication Build(
        string[] args,
        Action<IConfigurationBuilder>? configure = null,
        Action<IEndpointRouteBuilder>? configureRoutes = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,

            // The app reads no file from the content root — there is no appsettings.json, and there
            // is not meant to be one: every setting is a PLAY_* environment variable, which is what
            // an ACA revision and a Key Vault reference actually supply. Pinning the content root to
            // the assembly's own directory keeps that true whatever the container's working
            // directory happens to be.
            ContentRootPath = AppContext.BaseDirectory,
        });

        configure?.Invoke(builder.Configuration);

        var settings = PlaygroundSettings.Read(builder.Configuration);

        // Read beside the rest, so a malformed PLAY_OTEL_* value fails the revision rather than
        // silently sending the FS-16 §9 metrics nowhere.
        var telemetry = PlaygroundTelemetrySettings.Read(builder.Configuration);

        // Only when nothing else asked: an explicit ASPNETCORE_URLS on the revision, or the test
        // suite's loopback port, both arrive as this configuration key and both must win.
        if (string.IsNullOrEmpty(builder.Configuration[WebHostDefaults.ServerUrlsKey]))
        {
            builder.WebHost.UseUrls(DefaultUrls);
        }

        // FS-16 §6 covers Storage CORS and is silent on the API's own, yet the island on
        // rendlio.com calls api.rendlio.com cross-origin (an FS-16 [OPEN]; see
        // PlaygroundSettings.CorsOrigins). GET and POST are the whole surface. No credentials: this
        // API takes no cookie and no browser-managed auth, so allowing them would widen the policy
        // for nothing. Any REQUEST header, because the request headers are not the security boundary
        // here and pinning them would break B2-08's preflight for no gain.
        //
        // Exposure is the other direction and does not follow from AllowAnyHeader: script may read
        // only the seven CORS-safelisted response headers (Cache-Control, Content-Language,
        // Content-Length, Content-Type, Expires, Last-Modified, Pragma) unless
        // Access-Control-Expose-Headers names the rest. Retry-After is not among the seven, so the
        // FS-16 §3.1 step 3 refusal would reach the island with its actionable half unreadable —
        // correct on the wire and null to `response.headers.get('Retry-After')`. THE RULE, for
        // whatever B2-08 and B2-10 add next: a response header this API sets that the island has to
        // read has to be named here too. Named one at a time and never with the "*" wildcard —
        // a wildcard would expose every future header without anyone deciding to, which is the
        // mistake this line exists to fix, running the other way.
        builder.Services.AddCors(options => options.AddPolicy(
            CorsPolicyName,
            policy => policy
                .WithOrigins([.. settings.CorsOrigins])
                .WithMethods("GET", "POST")
                .AllowAnyHeader()
                .WithExposedHeaders(ExposedResponseHeaders)));

        // The clock the FS-16 §3.2 SAS expiry is measured from. Registered rather than read
        // statically so the fixture suite can assert "now + 1h" as an equality instead of a
        // tolerance — the one hour is a contract with the caller (FAMILY-CONTRACTS: "result links
        // die at 1h TTL by design"), and a test that allowed a few seconds of slop would pass just
        // as happily on 59 minutes.
        builder.Services.AddSingleton(TimeProvider.System);

        // The FS-16 §3.2 storage adapters, when PLAY_STORAGE_ACCOUNT names the account the §6
        // containers live in, or PLAY_STORAGE_EMULATOR points at the developer loop's Azurite. With
        // neither set nothing is registered and the status route goes on answering 501 for every
        // identifier alike — what B2-09 shipped, and the same "neither set" configuration that
        // gives the rate limiter below its UnconfiguredRateLimiter.
        //
        // After the clock, which the SAS minter resolves, and BEFORE configureServices so a later
        // AddSingleton of the same port wins: the fixture suite's fakes must be able to displace the
        // real adapters, which is what keeps the composition under test and the deployed composition
        // one piece of code.
        JobStorageRegistration.AddBlobStorage(builder.Services, settings);

        // Between the registration above and the TryAdd ones below, so a test or a later work item
        // replaces rather than merely adds to either: an AddSingleton here displaces the status
        // route's real IJobStore and IArtefactSasMinter, while the rate-limit and conversion ports
        // below decline to overwrite whatever it left. A no-op on the deployed path.
        configureServices?.Invoke(builder.Services);

        // FS-16 §8.2's app-layer rate limit, and the retention sweep over its table. Registered
        // even when no storage account is configured: what is registered then is an
        // UnconfiguredRateLimiter, which warns once and allows, rather than nothing at all — a
        // ladder whose step 3 could be absent would be a ladder with an optional step.
        RateLimitingServices.Add(builder.Services, settings);

        // FS-16 §3.1's rungs 5 and 10 to 12. Also all TryAdd, and also registered whatever the
        // storage settings say: what is absent without a storage account is the upload port and the
        // queue port, and the conversion ladder answers 501 rather than pretending — see
        // Endpoints.UploadLadder.
        ConversionServices.Add(builder.Services, settings, builder.Configuration);

        // The FS-16 §9 recorder, and the OTLP pipeline that publishes it when an endpoint is
        // configured. Registered whatever the setting says, for the reason above it: the ladder
        // counts every rung it decides, and a revision with no collector must still count.
        PlaygroundApiTelemetry.Add(builder.Services, telemetry);

        SampleGalleryResponse gallery = SampleGallery.Load(settings.SamplesBaseUrl);

        WebApplication app = builder.Build();

        app.UseCors(CorsPolicyName);

        // FS-16 §3 promises JSON errors, and it takes BOTH of these to keep that promise. The
        // exception handler catches; the status-code pages do not — they only inspect the response
        // after the pipeline returns, so an exception unwinds straight past them to Kestrel and
        // answers 500 with an empty body. Outermost of the two, so a throw inside the status-code
        // handler is enveloped as well.
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = ApiErrors.WriteUnexpectedAsync,

            // The handler owns the status code it writes, so the middleware must not treat a 404
            // reaching it as "not handled" and rethrow.
            AllowStatusCode404Response = true,
        });

        // A 404 for an unmatched path or a 405 for the wrong verb would otherwise come back with no
        // body at all, which is also not the envelope.
        app.UseStatusCodePages(ApiErrors.WriteEnvelopeAsync);

        HealthEndpoint.Map(app);
        PlaygroundEndpoints.Map(
            app,
            app.Configuration,
            gallery,
            app.Logger,
            app.Services.GetRequiredService<IRateLimiter>(),
            settings.ClientIpHeader);
        JobStatusEndpoint.Map(app, app.Logger);

        configureRoutes?.Invoke(app);

        return app;
    }
}
