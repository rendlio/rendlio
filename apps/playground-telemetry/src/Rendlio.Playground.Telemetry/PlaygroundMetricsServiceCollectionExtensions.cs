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
    /// <para><b><c>TryAdd</c>, so a test's own recorder wins.</b> Both hosts apply their service hook
    /// before this runs, which is the seam the fixture suites already use for the storage ports.</para>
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
