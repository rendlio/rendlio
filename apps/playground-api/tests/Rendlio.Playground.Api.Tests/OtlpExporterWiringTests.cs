using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using Rendlio.Playground.Api.Metrics;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The branch every deployed revision takes: <c>PLAY_OTEL_ENDPOINT</c> set, and the OTLP pipeline
/// composed on top of the FS-16 §9 recorder.
/// </summary>
/// <remarks>
/// <para><b>Why this suite exists at all.</b> Every other row in this assembly leaves
/// <c>PLAY_OTEL_ENDPOINT</c> unset, which is the local loop's state and not production's, so
/// <c>PlaygroundApiTelemetry.Add</c> returned before its twelve interesting lines in every one of
/// them. A composition failure there — a mis-ordered registration, a value combination
/// <c>AddOtlpExporter</c> refuses — would surface at boot on a revision rather than here.</para>
/// <para><b>And it is the only place the exported URL is observable.</b> The exporter's own
/// <c>AppendSignalPathToEndpoint</c> is internal to the SDK, so the URL an operator's
/// <c>PLAY_OTEL_ENDPOINT</c> actually turns into can only be read where the exporter asks for a
/// transport: <c>OtlpExporterOptions.HttpClientFactory</c>. Substituting it needs no collector and
/// opens no socket — the handler answers every export in-process.</para>
/// <para>The converter worker holds the same two rows against its own host
/// (<c>OtlpExporterWiringTests</c> there), because the twelve lines are per host and a fix applied
/// to one of them is exactly the kind that does not reach the other.</para>
/// </remarks>
public sealed class OtlpExporterWiringTests
{
    [Theory]
    // gRPC puts the signal in the method name, so the collector's own address is what the exporter
    // is given and the SDK appends the service path itself.
    [InlineData(
        "grpc",
        "http://collector.internal:4317",
        "http://collector.internal:4317/opentelemetry.proto.collector.metrics.v1.MetricsService/Export")]
    // http/protobuf puts it in the path, and the SDK appends NOTHING to an endpoint assigned in
    // code. Without PlaygroundTelemetrySettings.ExporterEndpoint this row posts to
    // http://collector.internal:4318/ — a revision that boots clean, records every instrument, and
    // has every export refused at the collector's root.
    [InlineData(
        "http/protobuf",
        "http://collector.internal:4318",
        "http://collector.internal:4318/v1/metrics")]
    public void Given_an_otlp_endpoint_When_a_metric_is_exported_Then_the_signal_url_is_the_protocol_s(
        string protocol,
        string endpoint,
        string expected)
    {
        var exported = new ExportedRequests();

        using WebApplication app = BuildWithExporter(endpoint, protocol, exported);

        MeterProvider provider = app.Services.GetRequiredService<MeterProvider>();
        app.Services.GetRequiredService<IPlaygroundMetrics>().UploadAccepted();
        provider.ForceFlush(FlushTimeoutMilliseconds);

        exported.Urls.ShouldNotBeEmpty("nothing was exported, so this row asserts nothing");
        exported.Urls.ShouldAllBe(url => url.ToString() == expected);
    }

    [Fact]
    public void Given_an_otlp_endpoint_When_the_app_is_built_Then_the_meter_provider_publishes_the_shared_meter()
    {
        // The resource attributes go out with every series, so a metric arriving at Azure Monitor is
        // attributable to a service without a dashboard having to guess which of the two emitted it.
        var exported = new ExportedRequests();

        using WebApplication app = BuildWithExporter("http://collector.internal:4317", "grpc", exported);
        MeterProvider provider = app.Services.GetRequiredService<MeterProvider>();

        provider.ShouldNotBeNull();
        app.Services.GetRequiredService<PlaygroundTelemetrySettings>().Protocol
            .ShouldBe(PlaygroundTelemetrySettings.ProtocolGrpc);

        // ROUND 2 [Low]: and this row now checks the attributes its own comment is about. The
        // service name was the one part of the published identity nothing held — the ten metric
        // names, the meter name and the meter version are literals in MetricNameSnapshotTests for
        // the reason its remark gives, that a rename breaks every series grouped on it, and
        // `service.name` carries the identical remark and was pinned by nothing at all.
        //
        // Asserted on the wire rather than as a constant echo, because the two ways of losing it are
        // different: a rename changes the literal, and deleting ConfigureResource leaves the literal
        // untouched and publishes an SDK-generated `unknown_service:*` instead. The protobuf encodes
        // attribute values as raw UTF-8, so the bytes are the observation; the literal below is the
        // snapshot half.
        PlaygroundApiTelemetry.ServiceName.ShouldBe("playground-api");

        app.Services.GetRequiredService<IPlaygroundMetrics>().UploadAccepted();
        provider.ForceFlush(FlushTimeoutMilliseconds);

        exported.Bodies.ShouldNotBeEmpty("nothing was exported, so this row asserts nothing");
        exported.Bodies.ShouldContain(
            body => Encoding.UTF8.GetString(body).Contains(
                PlaygroundApiTelemetry.ServiceName,
                StringComparison.Ordinal),
            "no exported payload carried the service.name resource attribute");
    }

    [Fact]
    public void Given_no_otlp_endpoint_When_the_app_is_built_Then_there_is_no_meter_provider()
    {
        // The complement, and the reason the rows above are worth having: with no endpoint the whole
        // OpenTelemetry pipeline is absent — the instruments still record for dotnet-counters, and
        // nothing tries to publish them.
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
                PlaygroundServer.ConfigurationWithoutAmbientStorage()));

        app.Services.GetService<MeterProvider>().ShouldBeNull();
        app.Services.GetRequiredService<IPlaygroundMetrics>().ShouldNotBeNull();
    }

    private const int FlushTimeoutMilliseconds = 10_000;

    private static WebApplication BuildWithExporter(string endpoint, string protocol, ExportedRequests exported) =>
        PlaygroundApiHost.Build(
            [],
            // Through the suite's ambient-storage mask, like every other row that builds this host
            // directly: a developer with PLAY_STORAGE_EMULATOR exported — the value this lane's own
            // README tells them to set — would otherwise boot real Azure adapters here, and one who
            // also exported PLAY_STORAGE_ACCOUNT would get "both are set" and no host at all. This
            // suite is asking about the OTLP branch, and it must ask it on any machine.
            configuration => configuration.AddInMemoryCollection(
                PlaygroundServer.ConfigurationWithoutAmbientStorage(
                    (PlaygroundTelemetrySettings.EndpointKey, endpoint),
                    (PlaygroundTelemetrySettings.ProtocolKey, protocol))),
            configureServices: services => services.Configure<OtlpExporterOptions>(
                options => options.HttpClientFactory = () => new HttpClient(new CapturingHandler(exported))));

    /// <summary>Every URL the exporter posted to, and every payload it sent, in order.</summary>
    private sealed class ExportedRequests
    {
        private readonly List<Uri> _urls = [];
        private readonly List<byte[]> _bodies = [];

        internal IReadOnlyList<Uri> Urls
        {
            get
            {
                // The exporter posts from its own thread and ForceFlush returns from the caller's.
                lock (_urls)
                {
                    return [.. _urls];
                }
            }
        }

        /// <summary>The serialized OTLP requests — resource attributes included.</summary>
        internal IReadOnlyList<byte[]> Bodies
        {
            get
            {
                lock (_urls)
                {
                    return [.. _bodies];
                }
            }
        }

        internal void Add(Uri url, byte[] body)
        {
            lock (_urls)
            {
                _urls.Add(url);
                _bodies.Add(body);
            }
        }
    }

    /// <summary>Answers every export in-process, and records where it was addressed.</summary>
    /// <remarks>
    /// <para><b>Both halves, and the synchronous one is not optional.</b> The OTLP/HTTP client calls
    /// <see cref="HttpClient.Send(HttpRequestMessage)"/> and the gRPC one calls <c>SendAsync</c>; a
    /// handler that overrode only the async half would throw <see cref="NotSupportedException"/>
    /// inside the exporter, be swallowed as "failed to reach collector", and leave the
    /// <c>http/protobuf</c> row asserting nothing.</para>
    /// <para><c>200 OK</c> with an empty body: this suite asks where the request went and what it
    /// carried, not what came back.</para>
    /// </remarks>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly ExportedRequests _exported;

        internal CapturingHandler(ExportedRequests exported)
        {
            _exported = exported;
        }

        protected override HttpResponseMessage Send(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            // Read synchronously, on the exporter's own thread: the OTLP payload is a buffer the
            // exporter has already serialized, so this completes without ever yielding, and the
            // alternative — recording the content and reading it after ForceFlush — would read a
            // stream the exporter has since disposed.
            byte[] body = request.Content is { } content
                ? content.ReadAsByteArrayAsync(cancellationToken).GetAwaiter().GetResult()
                : [];

            _exported.Add(request.RequestUri!, body);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}
