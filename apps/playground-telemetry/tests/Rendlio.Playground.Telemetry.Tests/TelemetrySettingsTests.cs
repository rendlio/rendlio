using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// The two <c>PLAY_OTEL_*</c> settings, and the registration every host shares.
/// </summary>
public sealed class TelemetrySettingsTests
{
    [Fact]
    public void The_setting_names_are_in_the_PLAY_family()
    {
        // RENDLIO_* is the engine's family (FS-00 §2, FS-10 §7) and this lane's switches are
        // ops-internal, so a name outside PLAY_* would collide with a namespace this lane does not
        // own. Not OTEL_* either: the OpenTelemetry SDK reads those before any of this code runs,
        // which would make the exported endpoint depend on which of two spellings a revision set.
        PlaygroundTelemetrySettings.EndpointKey.ShouldBe("PLAY_OTEL_ENDPOINT");
        PlaygroundTelemetrySettings.ProtocolKey.ShouldBe("PLAY_OTEL_PROTOCOL");

        PlaygroundTelemetrySettings.Protocols.ShouldBe(["grpc", "http/protobuf"]);
    }

    [Fact]
    public void Given_no_configuration_When_the_settings_are_read_Then_there_is_no_exporter()
    {
        // The local loop's normal state, and it must not be a failure: the instruments are still
        // created and still recorded, so `dotnet-counters` shows every §9 metric with no collector
        // anywhere.
        PlaygroundTelemetrySettings settings = Read();

        settings.HasEndpoint.ShouldBeFalse();
        settings.Endpoint.ShouldBeNull();
        settings.Protocol.ShouldBe(PlaygroundTelemetrySettings.ProtocolGrpc);
    }

    [Theory]
    [InlineData("http://localhost:4317", "grpc")]
    [InlineData("https://collector.internal:4318", "http/protobuf")]
    public void Given_an_endpoint_When_it_is_read_Then_it_is_taken_as_written(string endpoint, string protocol)
    {
        PlaygroundTelemetrySettings settings = Read(
            (PlaygroundTelemetrySettings.EndpointKey, endpoint),
            (PlaygroundTelemetrySettings.ProtocolKey, protocol));

        settings.HasEndpoint.ShouldBeTrue();
        settings.Endpoint!.ToString().ShouldBe(new Uri(endpoint).ToString());
        settings.Protocol.ShouldBe(protocol);
    }

    [Fact]
    public void Given_an_endpoint_with_surrounding_space_When_it_is_read_Then_it_is_trimmed()
    {
        // A platform that writes an environment variable from a YAML block is one newline away from
        // handing this a value with whitespace on it.
        Read((PlaygroundTelemetrySettings.EndpointKey, "  http://localhost:4317  "))
            .Endpoint.ShouldBe(new Uri("http://localhost:4317"));
    }

    [Theory]
    [InlineData("/collector")]
    [InlineData("collector.internal:4317")]
    [InlineData("ftp://collector.internal")]
    [InlineData("not a uri at all")]
    public void Given_an_endpoint_that_is_not_an_absolute_http_uri_When_it_is_read_Then_the_boot_fails(string value)
    {
        // "/collector" is the row that matters and it is a platform-sensitivity one: with
        // UriKind.RelativeOrAbsolute it parses as an absolute FILE uri on Unix and fails on Windows,
        // so a setting's validity would depend on the host OS — the class of bug that rode three
        // pushes to main in this repository before anyone saw it.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((PlaygroundTelemetrySettings.EndpointKey, value)));

        failure.Message.ShouldContain(PlaygroundTelemetrySettings.EndpointKey);
    }

    [Theory]
    [InlineData("GRPC")]
    [InlineData("http")]
    [InlineData("otlp")]
    public void Given_a_protocol_outside_the_two_When_it_is_read_Then_the_boot_fails(string value)
    {
        // Not coerced and not defaulted: a revision that meant http/protobuf and typed `http` would
        // otherwise export over gRPC to a port that is not listening, and the failure would be an
        // empty dashboard rather than a message.
        Should.Throw<InvalidOperationException>(
            () => Read((PlaygroundTelemetrySettings.ProtocolKey, value)))
            .Message.ShouldContain(PlaygroundTelemetrySettings.ProtocolKey);
    }

    [Fact]
    public void Given_a_service_collection_When_the_metrics_are_added_Then_one_meter_serves_both_registrations()
    {
        // The recorder owns instrument state — the cardinality guards, the last queue depth, which
        // refusals have been logged — so two instances would publish two of every series under one
        // meter name.
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddPlaygroundMetrics();

        using ServiceProvider provider = services.BuildServiceProvider();
        IPlaygroundMetrics port = provider.GetRequiredService<IPlaygroundMetrics>();

        port.ShouldBeOfType<PlaygroundMeter>();
        port.ShouldBeSameAs(provider.GetRequiredService<PlaygroundMeter>());
        port.ShouldBeSameAs(provider.GetRequiredService<IPlaygroundMetrics>());
    }

    [Fact]
    public void Given_a_recorder_already_registered_When_the_metrics_are_added_Then_the_first_one_wins()
    {
        // TryAdd, so a test's own recorder survives the host's registration — the seam both lane
        // fixture suites already use for their storage ports.
        var services = new ServiceCollection();
        services.AddLogging();
        var substitute = new CountingMetrics();
        services.AddSingleton<IPlaygroundMetrics>(substitute);

        services.AddPlaygroundMetrics();

        using ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<IPlaygroundMetrics>().ShouldBeSameAs(substitute);
    }

    [Fact]
    public void The_registration_refuses_a_null_collection() =>
        Should.Throw<ArgumentNullException>(() => PlaygroundMetricsServiceCollectionExtensions
            .AddPlaygroundMetrics(null!));

    private static PlaygroundTelemetrySettings Read(params (string Key, string Value)[] settings) =>
        PlaygroundTelemetrySettings.Read(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting =>
                new KeyValuePair<string, string?>(setting.Key, setting.Value)))
            .Build());

    /// <summary>A stand-in recorder, to show that a prior registration is not replaced.</summary>
    private sealed class CountingMetrics : IPlaygroundMetrics
    {
        public void UploadAccepted()
        {
        }

        public void UploadRejected(string? reason)
        {
        }

        public void ConversionCompleted(string status)
        {
        }

        public void ConversionDuration(TimeSpan elapsed)
        {
        }

        public void EngineExited(int exitCode)
        {
        }

        public void ReportFeature(string? featureId, string? status)
        {
        }

        public void ReportWarning(string? code)
        {
        }

        public void EmailSent(string? templateName)
        {
        }

        public void CleanupDeletedBlobs(long count)
        {
        }

        public void ObserveQueueDepth(long? depth)
        {
        }
    }
}
