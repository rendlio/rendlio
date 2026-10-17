using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api.Metrics;

/// <summary>
/// Wires this service's half of FS-16 §9: the shared recorder, and the OTLP pipeline that publishes
/// it.
/// </summary>
/// <remarks>
/// <para><b>Why the pipeline is here and the metrics are not.</b> The ten §9 names, their labels and
/// the instruments live in <c>Rendlio.Playground.Telemetry</c>, which every playground service
/// shares and which references no NuGet package — that is what lets it sit outside the two lane
/// directories <c>spec/dependency-policy.json</c> names for the OpenTelemetry rows (see that
/// project's file). The exporter IS those packages, so it is wired in each host, out of the meter
/// name and the settings the shared project publishes. Twelve lines, twice, and the converter
/// worker's copy is <c>Rendlio.Playground.Worker.Diagnostics.WorkerTelemetry</c>.</para>
/// <para><b>One <c>AddMeter</c> and nothing else.</b> §9 lists ten metrics; ASP.NET Core's own
/// <c>http.server.*</c> and <c>kestrel.*</c> instruments are not among them, so
/// <c>OpenTelemetry.Instrumentation.AspNetCore</c> is deliberately not referenced. Publishing
/// metrics the FS does not name would be the same gold-plating as adding a label it does not
/// name — and it would be the expensive kind, because request metrics carry a route dimension.</para>
/// <para><b>No endpoint configured means no exporter, and the instruments still record.</b> That is
/// the local loop's normal state and the reason a developer can attach <c>dotnet-counters</c> to
/// this service and see every §9 metric without an OTLP collector anywhere.</para>
/// </remarks>
internal static class PlaygroundApiTelemetry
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
    internal const string ServiceName = "playground-api";

    /// <summary>Adds the FS-16 §9 recorder and, when one is configured, the OTLP exporter.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="telemetry">The validated <c>PLAY_OTEL_*</c> settings.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Add(IServiceCollection services, PlaygroundTelemetrySettings telemetry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(telemetry);

        services.AddPlaygroundMetrics();

        if (!telemetry.HasEndpoint)
        {
            return;
        }

        // TryAdd on the settings so a test can substitute them, and so this method stays safe to
        // call twice — the host calls it once, but the fixture suite builds many servers per run.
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
