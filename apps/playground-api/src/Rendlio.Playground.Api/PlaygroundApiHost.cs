using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Samples;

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

    /// <summary>Builds the application.</summary>
    /// <param name="args">Process arguments, passed through to the host builder.</param>
    /// <param name="configure">
    /// Optional extra configuration, applied last so it wins. The test suite uses it to pin a
    /// loopback port and the <c>PLAY_*</c> values under test; nothing in the deployed path passes it.
    /// </param>
    /// <returns>The built application, not yet started.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A <c>PLAY_*</c> setting or the gallery document is malformed.</exception>
    internal static WebApplication Build(string[] args, Action<IConfigurationBuilder>? configure = null)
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
        // for nothing. Any header, because the request headers are not the security boundary here
        // and pinning them would break B2-08's preflight for no gain.
        builder.Services.AddCors(options => options.AddPolicy(
            CorsPolicyName,
            policy => policy
                .WithOrigins([.. settings.CorsOrigins])
                .WithMethods("GET", "POST")
                .AllowAnyHeader()));

        SampleGalleryResponse gallery = SampleGallery.Load(settings.SamplesBaseUrl);

        WebApplication app = builder.Build();

        app.UseCors(CorsPolicyName);

        // FS-16 §3 promises JSON errors. A 404 for an unmatched path or a 405 for the wrong verb
        // would otherwise come back with no body at all, which is not the envelope.
        app.UseStatusCodePages(ApiErrors.WriteEnvelopeAsync);

        HealthEndpoint.Map(app);
        PlaygroundEndpoints.Map(app, app.Configuration, gallery);

        return app;
    }
}
