using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Diagnostics;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The branch every deployed revision takes: <c>PLAY_OTEL_ENDPOINT</c> set, and the OTLP pipeline
/// composed on top of the FS-16 §9 recorder.
/// </summary>
/// <remarks>
/// <para><b>Why this suite exists at all.</b> Every other row in this assembly leaves
/// <c>PLAY_OTEL_ENDPOINT</c> unset, which is the local loop's state and not production's, so
/// <see cref="WorkerTelemetry.Add"/> returned before its twelve interesting lines in every one of
/// them. A composition failure there — a mis-ordered registration, a value combination
/// <c>AddOtlpExporter</c> refuses — would surface at boot on a revision rather than here.</para>
/// <para><b>And it is the only place the exported URL is observable.</b> The exporter's own
/// <c>AppendSignalPathToEndpoint</c> is internal to the SDK, so the URL an operator's
/// <c>PLAY_OTEL_ENDPOINT</c> actually turns into can only be read where the exporter asks for a
/// transport: <c>OtlpExporterOptions.HttpClientFactory</c>. Substituting it needs no collector and
/// opens no socket — the handler answers every export in-process.</para>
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

        using IHost host = BuildWithExporter(endpoint, protocol, exported);

        MeterProvider provider = host.Services.GetRequiredService<MeterProvider>();
        host.Services.GetRequiredService<IPlaygroundMetrics>().ConversionCompleted("done");
        provider.ForceFlush(FlushTimeoutMilliseconds);

        exported.Urls.ShouldNotBeEmpty("nothing was exported, so this row asserts nothing");
        exported.Urls.ShouldAllBe(url => url.ToString() == expected);
    }

    [Fact]
    public void Given_an_otlp_endpoint_When_the_host_is_built_Then_the_publisher_joins_the_two_hosted_services()
    {
        // WorkerHostTests pins the no-endpoint set at exactly two. This is the other shape: the
        // OpenTelemetry hosted service is what starts the MeterProvider and therefore the exporter,
        // so a revision missing it would record every §9 metric and publish none of them.
        using IHost host = BuildWithExporter("http://collector.internal:4318", "grpc", new ExportedRequests());

        host.Services.GetServices<IHostedService>().Select(service => service.GetType().Name)
            .ShouldContain("TelemetryHostedService");

        host.Services.GetServices<IHostedService>().Count().ShouldBe(3);
    }

    [Fact]
    public void Given_no_otlp_endpoint_When_the_host_is_built_Then_there_is_no_meter_provider()
    {
        // The complement, and the reason the row above is worth having: with no endpoint the whole
        // OpenTelemetry pipeline is absent — the instruments still record for dotnet-counters, and
        // nothing tries to publish them.
        using IHost host = WorkerHost.Build([]);

        host.Services.GetService<MeterProvider>().ShouldBeNull();
    }

    private const int FlushTimeoutMilliseconds = 10_000;

    private static IHost BuildWithExporter(string endpoint, string protocol, ExportedRequests exported) =>
        WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
            [
                new KeyValuePair<string, string?>(PlaygroundTelemetrySettings.EndpointKey, endpoint),
                new KeyValuePair<string, string?>(PlaygroundTelemetrySettings.ProtocolKey, protocol),
            ]),
            builder => builder.Services.Configure<OtlpExporterOptions>(
                options => options.HttpClientFactory = () => new HttpClient(new CapturingHandler(exported))));

    /// <summary>Every URL the exporter posted to, in order.</summary>
    private sealed class ExportedRequests
    {
        private readonly List<Uri> _urls = [];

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

        internal void Add(Uri url)
        {
            lock (_urls)
            {
                _urls.Add(url);
            }
        }
    }

    /// <summary>Answers every export in-process, and records where it was addressed.</summary>
    /// <remarks>
    /// <para><b>Both halves, and the synchronous one is not optional.</b> The OTLP/HTTP client calls
    /// <see cref="HttpClient.Send(HttpRequestMessage)"/> and the gRPC one calls
    /// <c>SendAsync</c>; a handler that overrode only the async half would throw
    /// <see cref="NotSupportedException"/> inside the exporter, be swallowed as "failed to reach
    /// collector", and leave the <c>http/protobuf</c> row asserting nothing.</para>
    /// <para><c>200 OK</c> with an empty body: this suite asks where the request went, not what came
    /// back.</para>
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
            _exported.Add(request.RequestUri!);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}
