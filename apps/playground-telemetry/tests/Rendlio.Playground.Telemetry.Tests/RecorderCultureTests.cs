using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// The whole FS-16 §9 surface, driven under a host culture that renders numbers and instants
/// differently from the one the suite runs in.
/// </summary>
/// <remarks>
/// <para><b>Why this file exists here and not in the converter worker.</b> Until RE-249 the worker's
/// own <c>HostCultureTests</c> carried a metrics row: its recorder wrote a job duration into a log
/// line, and a duration rendered <c>1234,5</c> on one node and <c>1234.5</c> on another is a metric
/// no query can sum. RE-249 moved the metrics onto <c>System.Diagnostics.Metrics</c>, where a
/// duration travels as a <see langword="double"/> and every label value is a constant — so the row
/// had to move with the instruments, which are here.</para>
/// <para><b>What it can and cannot claim.</b> Nothing in
/// <c>Rendlio.Playground.Telemetry</c> formats a value today — there is no <c>ToString</c> in the
/// project at all — so this is a GUARD rather than a repro: it is red the moment a number becomes a
/// label value, or a refusal message starts interpolating one. Both are ordinary edits, and both
/// would produce a series or an operator line that differs per node's locale, which is the worst
/// shape a bug can take because it is correct in the environment it was tested in.</para>
/// <para><b>The fixture is a mutated clone of the invariant culture</b>, for the reason the worker's
/// suite gives: the repo sets <c>InvariantGlobalization</c> (root <c>Directory.Build.props</c>), so
/// <c>new CultureInfo("de-DE")</c> throws in an executable and a test assembly is one. The clone
/// needs no ICU data and is sharper than a real culture — a decimal separator and a time separator
/// resolved through <see cref="NumberFormatInfo"/> and <see cref="DateTimeFormatInfo"/>, so a call
/// site that lost its explicit <see cref="CultureInfo.InvariantCulture"/> produces visibly different
/// text. Every row asserts the fixture really bites before it asserts anything else.</para>
/// </remarks>
public sealed class RecorderCultureTests
{
    /// <summary>A duration with a fractional part — the one number §9 records as a measurement.</summary>
    private static readonly TimeSpan Fractional = TimeSpan.FromSeconds(1.5);

    [Fact]
    public void Given_a_host_culture_with_other_separators_When_the_section_9_surface_is_recorded_Then_nothing_it_publishes_moves()
    {
        // Asserted as one run against another rather than against literals: the sharp question is not
        // what the names, values and labels are — three other files pin those against §9 — but
        // whether the HOST'S CULTURE can move any of them.
        Recorded invariantRun = RecordEverything();

        Recorded hostileRun;
        using (new TemporaryCulture())
        {
            AssertTheFixtureBites();
            hostileRun = RecordEverything();
        }

        hostileRun.Measurements.ShouldBe(invariantRun.Measurements);

        // The refusal lines are the half a future edit is most likely to break: they are rendered
        // text an operator greps, and the two templates already carry three interpolated arguments.
        // A fourth that was a count, a ceiling or an exit code would render with the node's own
        // separators the moment someone wrote it by hand instead of through [LoggerMessage].
        hostileRun.Refusals.ShouldBe(invariantRun.Refusals);

        // Not vacuous: the run really did drive every instrument and really did produce refusals.
        invariantRun.Measurements
            .Select(measurement => measurement.Split('=', 2)[0])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(PlaygroundMetricNames.All.Order(StringComparer.Ordinal));
        invariantRun.Refusals.Count.ShouldBe(5);
    }

    [Fact]
    public void Given_a_host_culture_with_other_separators_When_the_exporter_settings_are_read_Then_the_same_url_comes_out()
    {
        // The parse half. PLAY_OTEL_ENDPOINT arrives as text and is turned into the URL an exporter
        // POSTs to; a revision that derived a different URL because of its node's locale would boot
        // clean and leave the §9 dashboards empty, which is the failure PlaygroundTelemetrySettings
        // exists to make impossible.
        (string invariantUrl, string invariantFailure) = ReadSettings();

        string hostileUrl;
        string hostileFailure;
        using (new TemporaryCulture())
        {
            AssertTheFixtureBites();
            (hostileUrl, hostileFailure) = ReadSettings();
        }

        hostileUrl.ShouldBe(invariantUrl);
        hostileFailure.ShouldBe(invariantFailure);

        // Not vacuous, and pinned to the derivation the settings tests hold from the other side: a
        // base address plus the signal path, with the trailing slash dropped.
        invariantUrl.ShouldBe("https://collector.internal:4318/v1/metrics");
        invariantFailure.ShouldContain(PlaygroundTelemetrySettings.EndpointKey);
    }

    /// <summary>
    /// Demonstrates that the installed culture really does render differently, so a row that went
    /// green because the mechanism stopped working fails loudly instead.
    /// </summary>
    private static void AssertTheFixtureBites()
    {
        Fractional.TotalSeconds.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
        new DateTimeOffset(2026, 8, 19, 9, 15, 0, TimeSpan.Zero)
            .ToString("HH:mm:ss", CultureInfo.CurrentCulture).ShouldBe("09!15!00");
    }

    /// <summary>
    /// Drives every one of the ten §9 instruments, and every refusal path that renders a line.
    /// </summary>
    /// <returns>What a listener saw, and what the recorder wrote.</returns>
    private static Recorded RecordEverything()
    {
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        fixture.Meter.UploadAccepted();
        fixture.Meter.UploadRejected(UploadRejectionReasons.Size);
        fixture.Meter.ConversionCompleted(ConversionStatuses.Done);
        fixture.Meter.ConversionDuration(Fractional);
        fixture.Meter.EngineExited(5);
        fixture.Meter.ReportFeature("F-CF-databar", FeatureStatuses.Approximated);
        fixture.Meter.ReportWarning("W3022");
        fixture.Meter.EmailSent("conversion-done");
        fixture.Meter.CleanupDeletedBlobs(1024);
        fixture.Meter.ObserveQueueDepth(7);
        fixture.Collect();

        // The five drops, one per refusal message the recorder can write.
        fixture.Meter.ConversionDuration(-Fractional);
        fixture.Meter.EngineExited(137);
        fixture.Meter.ReportFeature("Sheet1!A1", FeatureStatuses.Rendered);
        fixture.Meter.ReportWarning("W-not-a-code");
        fixture.Meter.EmailSent("Not A Template");

        return new Recorded([.. fixture.All.Select(Describe)], logger.Lines);
    }

    /// <summary>Reads the settings twice — once for the URL, once for the boot failure.</summary>
    /// <returns>The derived exporter URL, and the message a malformed endpoint fails the boot with.</returns>
    private static (string Url, string Failure) ReadSettings()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [PlaygroundTelemetrySettings.EndpointKey] = "https://collector.internal:4318/",
                [PlaygroundTelemetrySettings.ProtocolKey] = PlaygroundTelemetrySettings.ProtocolHttpProtobuf,
            })
            .Build();

        IConfigurationRoot malformed = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [PlaygroundTelemetrySettings.EndpointKey] = "collector.internal:4318",
            })
            .Build();

        return (
            PlaygroundTelemetrySettings.Read(configuration).ExporterEndpoint!.ToString(),
            Should.Throw<InvalidOperationException>(() => PlaygroundTelemetrySettings.Read(malformed)).Message);
    }

    /// <summary>
    /// One measurement as a string, rendered invariantly on BOTH sides of the comparison.
    /// </summary>
    /// <param name="measurement">What the listener saw.</param>
    /// <returns><c>name=value[label=value,…]</c>, with the labels in a fixed order.</returns>
    /// <remarks>
    /// Invariant here on purpose: the projection must not be what moves, so anything that differs
    /// between the two runs came out of the recorder. Tag values arrive as whatever the recorder put
    /// on the instrument, so a number passed where a constant belongs shows up as a different string.
    /// </remarks>
    private static string Describe(RecordedMeasurement measurement)
    {
        string labels = string.Join(
            ",",
            measurement.Tags
                .OrderBy(tag => tag.Key, StringComparer.Ordinal)
                .Select(tag => string.Concat(tag.Key, "=", tag.Value)));

        return string.Concat(
            measurement.Instrument,
            "=",
            measurement.Value.ToString("R", CultureInfo.InvariantCulture),
            "[",
            labels,
            "]");
    }

    /// <summary>One run of the whole surface.</summary>
    /// <param name="Measurements">Every measurement a listener saw, as <see cref="Describe"/> renders it.</param>
    /// <param name="Refusals">Every line the recorder wrote, in order.</param>
    private sealed record Recorded(IReadOnlyList<string> Measurements, IReadOnlyList<string> Refusals);
}

/// <summary>
/// Installs a culture whose separators differ from the invariant one, and restores what was there.
/// </summary>
/// <remarks>
/// <para>A mutated clone rather than a named culture — see <see cref="RecorderCultureTests"/> for why
/// a named one is not constructible in this assembly.</para>
/// <para><b><see cref="CultureInfo.CurrentCulture"/> only, and deliberately NOT
/// <see cref="CultureInfo.DefaultThreadCurrentCulture"/></b>, which is where this differs from the
/// converter worker's otherwise identical fixture. That one is process-wide, and the worker's suite
/// can afford it because it disables test parallelization assembly-wide; this assembly does not, so a
/// process-wide default installed here would land in whatever class happened to be running beside it
/// and make an unrelated row fail once in a while. It is also unnecessary: every
/// <see cref="IPlaygroundMetrics"/> member is synchronous by contract — "called on the request path
/// and on the dequeue path" — so a recorded measurement never leaves the thread that recorded it, and
/// <see cref="CultureInfo.CurrentCulture"/> covers exactly that thread.</para>
/// </remarks>
internal sealed class TemporaryCulture : IDisposable
{
    private readonly CultureInfo _previous;

    /// <summary>Installs the culture on the calling thread.</summary>
    internal TemporaryCulture()
    {
        _previous = CultureInfo.CurrentCulture;

        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.DateTimeFormat.TimeSeparator = "!";
        hostile.DateTimeFormat.DateSeparator = "!";
        hostile.NumberFormat.NumberDecimalSeparator = ",";

        CultureInfo.CurrentCulture = hostile;
    }

    /// <inheritdoc />
    public void Dispose() => CultureInfo.CurrentCulture = _previous;
}
