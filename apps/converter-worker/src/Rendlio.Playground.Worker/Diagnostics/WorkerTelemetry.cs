using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Worker.Diagnostics;

/// <summary>
/// Wires this service's half of FS-16 §9: the shared recorder, the queue-depth poll, and the OTLP
/// pipeline that publishes both.
/// </summary>
/// <remarks>
/// <para><b>Why the pipeline is here and the metrics are not.</b> The ten §9 names, their labels and
/// the instruments live in <c>Rendlio.Playground.Telemetry</c>, which every playground service
/// shares and which references no NuGet package — that is what lets it sit outside the two lane
/// directories <c>spec/dependency-policy.json</c> names for the OpenTelemetry rows (see that
/// project's file). The exporter IS those packages, so it is wired in each host, out of the meter
/// name and the settings the shared project publishes. The API's copy is
/// <c>Rendlio.Playground.Api.Metrics.PlaygroundApiTelemetry</c>, and the two agree on the meter name
/// because neither spells it.</para>
/// <para><b>One <c>AddMeter</c> and nothing else.</b> §9 lists ten metrics; runtime and HTTP-client
/// instrumentation are not among them, so no instrumentation package is referenced. Publishing
/// metrics the FS does not name would be the same gold-plating as adding a label it does not
/// name.</para>
/// <para><b>No endpoint configured means no exporter, and the instruments still record.</b> That is
/// the local loop's normal state and the reason a developer can attach <c>dotnet-counters</c> to
/// this worker and see every §9 metric without an OTLP collector anywhere.</para>
/// </remarks>
internal static class WorkerTelemetry
{
    /// <summary>
    /// The <c>service.name</c> resource attribute this service reports.
    /// </summary>
    /// <remarks>
    /// The ACA app's own name, so a metric arriving at Azure Monitor is attributable to a revision
    /// without a dashboard having to know which of the two playground services emitted it. Fixed
    /// here rather than configurable: a service that could be renamed per revision would break every
    /// series that grouped on it.
    /// </remarks>
    internal const string ServiceName = "converter-worker";

    /// <summary>
    /// Adds the FS-16 §9 recorder, the queue-depth poll and — when one is configured — the OTLP
    /// exporter.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="telemetry">The validated <c>PLAY_OTEL_*</c> settings.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Add(IServiceCollection services, PlaygroundTelemetrySettings telemetry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(telemetry);

        services.AddPlaygroundMetrics();

        // The §9 queue-depth gauge, which is this service's alone: the API can enqueue but never
        // asks how deep the queue is, and a gauge reported from two services would be two series
        // under one name. See QueueDepthMonitor for why it is a poll rather than a callback.
        services.AddHostedService<QueueDepthMonitor>();

        if (!telemetry.HasEndpoint)
        {
            return;
        }

        services.TryAddSingleton(telemetry);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                serviceName: ServiceName,
                serviceVersion: PlaygroundMetricNames.MeterVersion))
            .WithMetrics(metrics => metrics
                .AddMeter(PlaygroundMetricNames.MeterName)
                .AddOtlpExporter((exporter, _) =>
                {
                    // ExporterEndpoint and not Endpoint: setting this property in code turns the
                    // SDK's own signal-path append off, so over http/protobuf the exporter has to be
                    // given the /v1/metrics URL itself or it posts to the collector's root and every
                    // export is refused. See PlaygroundTelemetrySettings.ExporterEndpoint.
                    exporter.Endpoint = telemetry.ExporterEndpoint!;
                    exporter.Protocol = telemetry.Protocol == PlaygroundTelemetrySettings.ProtocolHttpProtobuf
                        ? OtlpExportProtocol.HttpProtobuf
                        : OtlpExportProtocol.Grpc;
                }));
    }
}
