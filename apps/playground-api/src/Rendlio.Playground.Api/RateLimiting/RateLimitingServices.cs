using Azure.Core;
using Azure.Data.Tables;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// Registers the FS-16 §8.2 rate limiter, and — only when a storage account is configured — the
/// table behind it and the retention sweep over it.
/// </summary>
/// <remarks>
/// <para><b>Everything is <c>TryAdd</c>.</b> The host invokes the test suite's service hook before
/// this runs, so a registration made there wins: that is what lets the fixture for
/// <c>play-rate-limit-11th</c> substitute the store — the transport — and drive the real limiter,
/// the real settings and the real endpoint. A registration that overwrote would make the fixture
/// test a different limiter from the deployed one.</para>
/// <para><b>The credential is never touched on the emulator branch.</b> It is registered as a
/// factory and resolved only by the account-name branch, so the developer loop needs no Azure
/// identity to be resolvable — and there is no branch in which a secret storage key exists. The
/// emulator branch carries Azurite's published development credential and, because
/// <see cref="PlaygroundSettings"/> compares a connection string's parsed <c>AccountName</c> to the
/// emulator's rather than searching for it, can carry nothing else.</para>
/// <para><b><c>Azure.Identity</c> is not referenced, and must not be.</b>
/// <see cref="DefaultAzureCredential"/> ships inside <c>Azure.Core</c> 1.62.0, which arrives with
/// <c>Azure.Data.Tables</c>; referencing the <c>Azure.Identity</c> package as well would define the
/// type twice and make every use of it <c>CS0433</c>. Recorded on the pin in
/// <c>Directory.Packages.props</c> and in ADR-009.</para>
/// </remarks>
internal static class RateLimitingServices
{
    /// <summary>The public cloud's Table Storage endpoint suffix.</summary>
    /// <remarks>
    /// A constant rather than a setting: FS-16 §1 names no sovereign or air-gapped deployment, so
    /// inventing a knob for one would be inventing infrastructure. Adding one is an FS-16
    /// amendment.
    /// </remarks>
    private const string PublicCloudTableSuffix = "table.core.windows.net";

    /// <summary>Adds the limiter, and its storage when there is any.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="settings">The validated startup settings.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Add(IServiceCollection services, PlaygroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        // TryAdd rather than Add: a test that pinned a clock has already registered one, and
        // TimeProvider is the kind of dependency several components share.
        services.TryAddSingleton(TimeProvider.System);

        if (settings.HasRateLimitStorage)
        {
            services.TryAddSingleton<TokenCredential>(static _ => new DefaultAzureCredential());
            services.TryAddSingleton<IRateLimitCounterStore>(provider => new TableRateLimitCounterStore(
                Service(provider, settings),
                settings.RateLimitsTable));
        }

        // Resolved through IRateLimitCounterStore rather than through settings.HasRateLimitStorage,
        // so a suite that registered only a store still gets the real limiter over it.
        services.TryAddSingleton<IRateLimiter>(provider =>
            provider.GetService<IRateLimitCounterStore>() is { } store
                ? new FixedWindowRateLimiter(
                    store,
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<FixedWindowRateLimiter>>(),
                    settings.RatePerHour,
                    settings.RatePerDay)
                : new UnconfiguredRateLimiter(provider.GetRequiredService<ILogger<UnconfiguredRateLimiter>>()));

        // The sweep is registered only alongside a real table. A hosted service over the test
        // suite's in-memory store would be a timer running in every test that boots the host, for
        // a sweep the test drives directly anyway.
        if (settings.HasRateLimitStorage)
        {
            services.AddHostedService<RateLimitPurgeService>();
        }
    }

    /// <summary>The service client for whichever connection shape is configured.</summary>
    private static TableServiceClient Service(IServiceProvider provider, PlaygroundSettings settings)
    {
        if (settings.StorageAccount is { } account)
        {
            return new TableServiceClient(
                new Uri(string.Concat("https://", account, ".", PublicCloudTableSuffix), UriKind.Absolute),
                provider.GetRequiredService<TokenCredential>());
        }

        if (settings.StorageEmulator is { } connectionString)
        {
            return new TableServiceClient(connectionString);
        }

        // Unreachable: the caller only asks for a client when HasRateLimitStorage, and
        // PlaygroundSettings.Read fails the boot unless exactly one of the two shapes is set. Stated
        // rather than suppressed with `!`, so a future third shape cannot arrive as a null reference.
        throw new InvalidOperationException(
            "no storage connection is configured, which PlaygroundSettings.Read should have refused at boot");
    }
}
