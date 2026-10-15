namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// The limiter a revision with no storage account gets: it allows everything, and says so at boot.
/// </summary>
/// <remarks>
/// <para><b>Why this exists rather than a failed boot.</b> The alternative to a named
/// allow-everything limiter is refusing to start when <see cref="PlaygroundSettings.StorageAccountKey"/>
/// and <see cref="PlaygroundSettings.StorageEmulatorKey"/> are both unset — and that would make one
/// missing environment variable take down <c>GET /v1/samples</c> too, which is the gallery the site
/// island falls back TO when the playground is unavailable (FS-16 §3.3, PLAY-40). FS-16 §8.1 ranks
/// these layers for us: Cloudflare's rule is authoritative and this one is defence in depth, so the
/// inner layer's configuration must not be able to close the outer product.</para>
/// <para><b>It is not silent.</b> The warning is written once, at startup, naming the settings that
/// would turn the limiter on. Once per request would drown the log at exactly the moment somebody
/// is reading it, and once per process is enough for a deployment check that reads the first lines
/// of a revision's log.</para>
/// <para><b>It is the local loop's normal state.</b> Nothing in the developer loop touches Azure
/// (the lane README), so <c>dotnet run</c> with no configuration gets this limiter — a service that
/// could not be run without a storage account would be a service nobody runs.</para>
/// </remarks>
internal sealed partial class UnconfiguredRateLimiter : IRateLimiter
{
    /// <summary>Creates the limiter and writes the one warning.</summary>
    /// <param name="logger">Where the warning goes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is null.</exception>
    internal UnconfiguredRateLimiter(ILogger<UnconfiguredRateLimiter> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        NoStorageConfigured(
            logger,
            PlaygroundSettings.StorageAccountKey,
            PlaygroundSettings.StorageEmulatorKey);
    }

    /// <inheritdoc />
    public Task<RateLimitDecision> TryAcquireAsync(string clientIp, CancellationToken cancellationToken)
    {
        // Guarded exactly as the real limiter guards it: a caller that would have passed a blank
        // address to the deployed shape must not find that out only in production.
        ArgumentException.ThrowIfNullOrWhiteSpace(clientIp);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(RateLimitDecision.Allowed());
    }

    [LoggerMessage(
        EventId = 13,
        Level = LogLevel.Warning,
        Message = "Neither {AccountSetting} nor {EmulatorSetting} is set, so the app-layer rate limit (FS-16 §8.2) is not running; only the edge rate-limiting rule is counting requests.")]
    private static partial void NoStorageConfigured(ILogger logger, string accountSetting, string emulatorSetting);
}
