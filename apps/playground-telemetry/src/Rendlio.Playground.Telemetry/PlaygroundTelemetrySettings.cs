using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Telemetry;

/// <summary>
/// Where the FS-16 §9 metrics are exported to, read from configuration at startup and validated
/// there.
/// </summary>
/// <remarks>
/// <para><b>OTLP, and not the Application Insights exporter.</b> §9 names the destination —
/// "OpenTelemetry → Azure Monitor <em>managed Prometheus</em>" — and managed Prometheus ingests from
/// the platform's OpenTelemetry agent, which speaks OTLP. <c>Azure.Monitor.OpenTelemetry.Exporter</c>
/// writes to Application Insights instead: a different store, queried a different way, and not the
/// one the §9 dashboards are built on. ADR-010 pinned both sinks precisely so this choice could be
/// made inside a Lane B PR, and records that the pin not chosen should be dropped once the choice
/// has stood a milestone — so the follow-up is filed, not forgotten.</para>
/// <para><b>Both names are in the <c>PLAY_*</c> family</b> rather than the OpenTelemetry SDK's own
/// <c>OTEL_*</c> environment variables. Those are read by the SDK before any of this code runs, which
/// would make the exported endpoint depend on which of two spellings a revision happened to set;
/// naming them here means one place decides and one place is documented (apps/README.md, "The
/// <c>PLAY_*</c> environment namespace"). Neither is a secret and neither may become one: an OTLP
/// endpoint is an address, and an exporter that needed a key would take it from the platform's
/// managed identity, never from a service flag.</para>
/// <para><b>No endpoint means no exporter, and that is the local loop's normal state.</b> The
/// instruments are still created and still recorded — a <see cref="System.Diagnostics.Metrics.Meter"/>
/// with no listener costs almost nothing — so a developer can attach <c>dotnet-counters</c> and see
/// every §9 metric without an endpoint anywhere.</para>
/// </remarks>
/// <param name="Endpoint">
/// The OTLP collector's base address as the operator wrote it, or <see langword="null"/> when none
/// is configured. What a host gives the exporter is <see cref="ExporterEndpoint"/>, which is this
/// plus the signal path over <c>http/protobuf</c>.
/// </param>
/// <param name="Protocol">
/// <see cref="ProtocolGrpc"/> or <see cref="ProtocolHttpProtobuf"/> — which OTLP transport to use.
/// </param>
public sealed record PlaygroundTelemetrySettings(Uri? Endpoint, string Protocol)
{
    /// <summary>The OTLP endpoint the §9 metrics are exported to.</summary>
    public const string EndpointKey = "PLAY_OTEL_ENDPOINT";

    /// <summary>Which OTLP transport to use — <c>grpc</c> or <c>http/protobuf</c>.</summary>
    public const string ProtocolKey = "PLAY_OTEL_PROTOCOL";

    /// <summary>OTLP over gRPC, the default. Port 4317 by convention.</summary>
    public const string ProtocolGrpc = "grpc";

    /// <summary>OTLP over HTTP with a protobuf body. Port 4318 by convention.</summary>
    public const string ProtocolHttpProtobuf = "http/protobuf";

    /// <summary>
    /// The path an OTLP/HTTP exporter posts metrics to, appended to the endpoint by
    /// <see cref="ExporterEndpoint"/>.
    /// </summary>
    public const string MetricsSignalPath = "/v1/metrics";

    /// <summary>
    /// Both spellings, exactly as the OpenTelemetry specification writes them, so a value copied
    /// from a collector's own documentation is accepted verbatim.
    /// </summary>
    public static readonly IReadOnlyList<string> Protocols = [ProtocolGrpc, ProtocolHttpProtobuf];

    /// <summary>Whether an exporter should be wired at all.</summary>
    public bool HasEndpoint => Endpoint is not null;

    /// <summary>
    /// The URL a host hands the OTLP exporter: <see cref="Endpoint"/> itself over gRPC, and
    /// <see cref="Endpoint"/> with <see cref="MetricsSignalPath"/> on the end over
    /// <c>http/protobuf</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a host may not pass <see cref="Endpoint"/> straight through.</b> Assigning
    /// <c>OtlpExporterOptions.Endpoint</c> in code turns the SDK's own signal-path append OFF — its
    /// documentation is explicit that an endpoint supplied that way "MUST be provided, including the
    /// signal-specific path v1/{signal}" — so a host that gave the exporter the operator's bare
    /// collector address would POST every export to the collector's root and be refused there. The
    /// revision would boot clean, record every instrument, and leave the §9 dashboards empty; gRPC,
    /// which carries the signal in the method name rather than the path, is unaffected, which is why
    /// the default transport hides it.</para>
    /// <para><b>So <see cref="EndpointKey"/> is a BASE address in both spellings</b> — the same
    /// semantics the SDK's own <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> has, so a value copied from a
    /// collector's documentation works under either protocol and switching
    /// <see cref="ProtocolKey"/> alone moves a revision between transports. A value that already
    /// ends in the signal path is not given a second one, and either way a trailing slash is
    /// dropped — one collector, one URL, however the setting was typed.</para>
    /// </remarks>
    public Uri? ExporterEndpoint
    {
        get
        {
            if (Endpoint is null || !string.Equals(Protocol, ProtocolHttpProtobuf, StringComparison.Ordinal))
            {
                return Endpoint;
            }

            // ROUND 2 [Low]: the trimmed path is what BOTH branches return. It used to only pick the
            // branch and then be discarded, so an operator who wrote the full URL with a trailing
            // slash — the same copy-paste the /V1/Metrics row anticipates for case — got
            // `.../v1/metrics/` back, one character off the URL the base-address spelling produces.
            string path = Endpoint.AbsolutePath.TrimEnd('/');
            return new UriBuilder(Endpoint)
            {
                Path = path.EndsWith(MetricsSignalPath, StringComparison.OrdinalIgnoreCase)
                    ? path
                    : string.Concat(path, MetricsSignalPath),
            }.Uri;
        }
    }

    /// <summary>Reads and validates the settings.</summary>
    /// <param name="configuration">The host's configuration.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The endpoint is not an absolute URI, or the protocol is neither of the two spellings.
    /// </exception>
    /// <remarks>
    /// A malformed value fails the boot rather than the first export, which is this lane's standing
    /// rule for anything fixed for the lifetime of a revision: a revision whose telemetry silently
    /// went nowhere is one nobody notices until an incident.
    /// </remarks>
    public static PlaygroundTelemetrySettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        string? raw = configuration[EndpointKey]?.Trim();
        Uri? endpoint = null;

        if (!string.IsNullOrEmpty(raw))
        {
            // UriKind.Absolute, not TryCreate with RelativeOrAbsolute: on Unix "/collector" parses
            // as an absolute file URI and on Windows it does not, and a setting whose validity
            // depends on the host OS is the platform-sensitivity class this repo has been bitten by.
            if (!Uri.TryCreate(raw, UriKind.Absolute, out endpoint)
                || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException(
                    $"{EndpointKey} must be an absolute http or https URI; '{raw}' is not");
            }
        }

        string protocol = configuration[ProtocolKey]?.Trim() ?? string.Empty;
        if (protocol.Length == 0)
        {
            protocol = ProtocolGrpc;
        }
        else if (!Protocols.Contains(protocol, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"{ProtocolKey} must be '{ProtocolGrpc}' or '{ProtocolHttpProtobuf}'; '{protocol}' is neither");
        }

        return new PlaygroundTelemetrySettings(endpoint, protocol);
    }
}
