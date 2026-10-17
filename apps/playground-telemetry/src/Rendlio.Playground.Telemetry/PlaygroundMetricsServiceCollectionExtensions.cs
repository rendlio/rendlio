using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rendlio.Playground.Telemetry;

/// <summary>
/// Registers the FS-16 §9 recorder, so the three services compose it the same way.
/// </summary>
public static class PlaygroundMetricsServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="PlaygroundMeter"/> as the singleton <see cref="IPlaygroundMetrics"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para><b><c>TryAdd</c>, so a test's own recorder wins from either side of this call.</b> That
    /// matters because the two hosts are not the same: the API applies its service hook BEFORE this
    /// runs (<c>PlaygroundApiHost</c>) and the worker AFTER it (<c>WorkerHost</c>, whose queue-depth
    /// poll has to be registered before the hook can displace the queue it reads). Registered first,
    /// a substitute survives because <c>TryAdd</c> declines; registered second, it wins because
    /// <c>GetRequiredService</c> resolves the LAST registration of a service type. The one thing
    /// neither order gives is a single registration — <c>GetServices</c> returns both — which no
    /// caller of this port does.</para>
    /// <para><b>The concrete type is registered as well as the interface, and resolves to the same
    /// instance.</b> The meter owns instrument state — the cardinality guards, the last queue depth,
    /// which refusals have been logged — so two instances would publish two of every series under
    /// one meter name. Anything wanting to dispose it, or to hand it a queue depth without taking a
    /// dependency on the whole port, asks for <see cref="PlaygroundMeter"/>.</para>
    /// <para><c>AddMetrics</c> is called here rather than assumed: it is what supplies
    /// <see cref="System.Diagnostics.Metrics.IMeterFactory"/>, it is <c>TryAdd</c>-based and
    /// therefore free when the host already added it, and a host that had not would otherwise fail
    /// at the first resolve with a framework type in the message and nothing pointing here.</para>
    /// </remarks>
    public static IServiceCollection AddPlaygroundMetrics(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddMetrics();
        services.TryAddSingleton<PlaygroundMeter>();
        services.TryAddSingleton<IPlaygroundMetrics>(
            static provider => provider.GetRequiredService<PlaygroundMeter>());

        return services;
    }
}
