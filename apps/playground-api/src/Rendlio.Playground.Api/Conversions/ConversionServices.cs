using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rendlio.Playground.Api.Turnstile;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// Registers what FS-16 §3.1's rungs 5 and 10 to 12 need: the Turnstile verifier and — only when a
/// storage account is configured — the upload container and the §4 queue.
/// </summary>
/// <remarks>
/// <para><b>Everything is <c>TryAdd</c>, and this runs after the host's service hook</b>, so a
/// registration a test made wins. That is what lets the FS-16 §13 fixture rows drive the shipped
/// ladder over an in-memory blob store and an in-memory queue, and it is the same seam the rate
/// limiter's fixture already uses.</para>
/// <para><b>The two ports are registered together or not at all.</b> A revision with a blob
/// container but no queue could write a caller's workbook and then fail to enqueue it — a 500 after
/// the upload, and an orphan blob for B2-12 to sweep. There is no configuration that produces one
/// without the other, and this is where that stays true.</para>
/// <para><b>A missing Turnstile secret is not a boot failure.</b> It is a startup warning and a
/// verifier that refuses every upload. Refusing to boot would take <c>GET /v1/samples</c> down with
/// it — and that gallery is exactly what the site island falls back TO — which is the same argument
/// <see cref="PlaygroundSettings"/> makes for an absent storage connection. The direction of failure
/// is opposite because the control is: an unverifiable challenge must refuse, an uncountable rate
/// limit must allow.</para>
/// <para><b><c>Azure.Identity</c> is referenced for its namespace only</b> — the same note the rate
/// limiter's registration carries. <see cref="DefaultAzureCredential"/> ships inside
/// <c>Azure.Core</c>, which arrives with the storage packages; the <c>Azure.Identity</c> PACKAGE is
/// deliberately not referenced by this project, because it would define the type twice and make
/// every use of it <c>CS0433</c> (measured).</para>
/// </remarks>
internal static class ConversionServices
{
    /// <summary>Adds the conversion ladder's dependencies.</summary>
    /// <remarks>
    /// The FS-16 §9 counters are NOT here: they moved to
    /// <see cref="Metrics.PlaygroundApiTelemetry"/> with B2-14, because the recorder and the
    /// exporter that publishes it are one decision and the worker and the jobs make the same one.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="configuration">
    /// Where the Turnstile secret is read from. Read here rather than through
    /// <see cref="PlaygroundSettings"/> on purpose: that type documents that none of its members is
    /// a secret, and a Key Vault reference resolved into an environment variable is exactly what it
    /// says must never live there.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Add(
        IServiceCollection services,
        PlaygroundSettings settings,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(configuration);

        // A named client so the primary handler — the seam the FS-16 §13 turnstile row substitutes
        // — can be replaced for this one client and nothing else. Registered unconditionally: the
        // verifier below is registered unconditionally too, because a revision with no secret still
        // has to answer, and what it answers is a refusal.
        services.AddHttpClient(TurnstileVerifier.HttpClientName, client => client.Timeout = TurnstileVerifier.Timeout);

        string secret = configuration[TurnstileVerifier.SecretKeySetting]?.Trim() ?? string.Empty;

        services.TryAddSingleton<ITurnstileVerifier>(provider => new TurnstileVerifier(
            provider.GetRequiredService<IHttpClientFactory>(),
            secret,
            provider.GetRequiredService<ILogger<TurnstileVerifier>>()));

        if (!settings.HasStorage)
        {
            return;
        }

        // Also TryAdd'd by the rate limiter's registration, and the same instance serves both — the
        // credential is per-application, not per-service-client.
        services.TryAddSingleton<TokenCredential>(static _ => new DefaultAzureCredential());

        services.TryAddSingleton<IUploadStore>(provider => new BlobUploadStore(
            StorageClients.Blobs(settings, provider.GetRequiredService<TokenCredential>())));

        services.TryAddSingleton<IConvertJobQueue>(provider => new StorageConvertJobQueue(
            StorageClients.Queues(settings, provider.GetRequiredService<TokenCredential>()),
            settings.JobsQueue));
    }
}
