using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §9's two upload counters, read the way the OTLP exporter reads them.
/// </summary>
/// <remarks>
/// <para>§9 fixes the metric names and the label values exactly:
/// <c>rendlio_play_upload_rejected_total{reason=size|rate|turnstile|extension|magic|encrypted|options|disabled}</c>
/// and <c>rendlio_play_uploads_total{outcome=accepted|rejected}</c>. A dashboard, an alert rule and
/// the ops runbook are written against those strings, so they are asserted as strings.</para>
/// <para>Through a real <see cref="MeterListener"/> rather than a fake
/// <see cref="IPlaygroundMetrics"/>: a fake in front of the port would let both the names and the
/// labels be wrong while every assertion passed.</para>
/// <para>The rest of the §9 table — the conversion, report, email and cleanup metrics, and the
/// whole ten-name snapshot — is pinned in <c>Rendlio.Playground.Telemetry.Tests</c>, next to the
/// recorder. What stays here is this service's own two, asserted end to end through the running
/// ladder rather than through a direct call.</para>
/// </remarks>
public sealed class UploadMetricsTests
{
    [Fact]
    public void The_names_are_the_ones_FS_16_section_9_spells()
    {
        PlaygroundMetricNames.UploadsTotal.ShouldBe("rendlio_play_uploads_total");
        PlaygroundMetricNames.UploadRejectedTotal.ShouldBe("rendlio_play_upload_rejected_total");
        PlaygroundMetricLabels.Outcome.ShouldBe("outcome");
        PlaygroundMetricLabels.Reason.ShouldBe("reason");
    }

    [Fact]
    public void The_reason_labels_are_the_eight_FS_16_section_9_lists_and_no_others()
    {
        UploadRejectionReasons.All.ShouldBe(
            ["disabled", "size", "rate", "turnstile", "extension", "magic", "encrypted", "options"],
            ignoreOrder: true);

        UploadOutcomes.All.ShouldBe(["accepted", "rejected"], ignoreOrder: true);
    }

    [Fact]
    public void A_reason_outside_the_eight_is_refused_rather_than_published()
    {
        // The guard is what stops something derived from the request becoming a metric dimension —
        // a label is as public as a log line and is retained longer.
        using var factory = new DummyMeterFactory();
        using var meter = new PlaygroundMeter(factory, NullLogger<PlaygroundMeter>.Instance);

        Should.Throw<ArgumentException>(() => meter.UploadRejected("missing_field"));
        Should.Throw<ArgumentException>(() => meter.UploadRejected("book.xlsx"));
        Should.Throw<ArgumentException>(() => meter.UploadRejected("Size"));
    }

    [Fact]
    public async Task An_accepted_conversion_counts_once_with_outcome_accepted()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        RecordedMeasurement counted = metrics.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        counted.Value.ShouldBe(1);
        counted.Tag(PlaygroundMetricLabels.Outcome).ShouldBe("accepted");

        metrics.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_kill_switch_rejection_carries_reason_disabled()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Disabled);
    }

    [Fact]
    public async Task The_size_rejection_carries_reason_size()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook((int)UploadForm.MaxRequestBytes + 1)));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Size);
    }

    [Fact]
    public async Task The_turnstile_rejection_carries_reason_turnstile()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Turnstile);
    }

    [Fact]
    public async Task The_extension_rejection_carries_reason_extension()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), "book.pdf"));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Extension);
    }

    [Fact]
    public async Task The_magic_byte_rejection_carries_reason_magic_and_the_cfb_one_carries_encrypted()
    {
        // The two share a rung and must not share a label: "somebody uploaded a PDF" and "somebody
        // has a password on their workbook" are different operational facts, and §9 gives each its
        // own value.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using (HttpResponseMessage notAWorkbook = await harness.PostAsync(
            ConversionHarness.Body("%PDF-1.7"u8.ToArray())))
        {
            notAWorkbook.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        }

        using (HttpResponseMessage encrypted = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook())))
        {
            ((int)encrypted.StatusCode).ShouldBe(422);
        }

        metrics.On(PlaygroundMetricNames.UploadRejectedTotal)
            .Select(measurement => measurement.Tag(PlaygroundMetricLabels.Reason))
            .ShouldBe([UploadRejectionReasons.Magic, UploadRejectionReasons.Encrypted]);
    }

    [Fact]
    public async Task The_options_rejection_carries_reason_options()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync("""{"unknown":true}""");
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Options);
    }

    [Fact]
    public async Task The_rate_rejection_carries_reason_rate()
    {
        var store = new InMemoryRateLimitCounterStore();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<IRateLimitCounterStore>(store));

        for (int i = 0; i < 10; i++)
        {
            using HttpResponseMessage allowed = await harness.PostValidAsync();
            allowed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        // Started after the allowed requests so the assertion below reads one measurement rather
        // than eleven.
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage refused = await harness.PostValidAsync();
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Rate);
    }

    [Fact]
    public async Task A_missing_field_counts_as_a_rejection_with_no_reason_at_all()
    {
        // FS-16 §9 gives no `reason` for step 4. Inventing a ninth value would be inventing part of
        // the metric contract B2-14 and the ops dashboards read, so the rejection counts in
        // rendlio_play_uploads_total and only the per-reason breakdown is silent about it. Recorded
        // as an FS-16 §9 [OPEN] in the lane README.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), token: null));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        RecordedMeasurement counted = metrics.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        counted.Tag(PlaygroundMetricLabels.Outcome).ShouldBe("rejected");

        metrics.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldBeEmpty();
    }

    [Fact]
    public async Task No_label_value_is_ever_derived_from_the_request()
    {
        // The property, rather than one case of it: whatever the ladder does, every tag value it
        // publishes is one of the constants FS-16 §9 names.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using (HttpResponseMessage rejected = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), "payroll-2026.pdf")))
        {
            rejected.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        }

        using (HttpResponseMessage accepted = await harness.PostValidAsync(
            """{"email":"someone@example.test"}"""))
        {
            accepted.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        metrics.All.ShouldNotBeEmpty();

        foreach (RecordedMeasurement measurement in metrics.All)
        {
            foreach (KeyValuePair<string, string> tag in measurement.Tags)
            {
                tag.Key.ShouldBeOneOf(PlaygroundMetricLabels.Outcome, PlaygroundMetricLabels.Reason);
                tag.Value.ShouldBeOneOf([.. UploadOutcomes.All, .. UploadRejectionReasons.All]);
            }
        }
    }

    [Fact]
    public async Task An_accepted_diagnosis_counts_in_the_same_series_a_conversion_does()
    {
        // §3.4 adds nothing to §9: the same two counters, the same label values, and no `mode`
        // dimension — so one accepted job on either route is one `outcome=accepted`. Splitting the
        // series, or adding a ninth label, would be inventing part of the contract the OTLP exporter
        // and the ops dashboards read (an FS-16 §9 [OPEN] in the lane README).
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        RecordedMeasurement counted = metrics.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        counted.Value.ShouldBe(1);
        counted.Tag(PlaygroundMetricLabels.Outcome).ShouldBe("accepted");

        metrics.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_diagnose_rejection_carries_the_same_reason_a_conversion_rejection_would()
    {
        // The §3.4 refusal that has no §3.1 twin — `options.pdfa` on the diagnose route — still
        // counts under §9's `options`, because it IS step 8. A label of its own would be a ninth
        // value nobody chose.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();
        using RecordedMeasurements metrics = Watch(harness);

        using HttpResponseMessage response = await harness.PostValidAsync(
            """{"pdfa":true}""", path: PlaygroundEndpoints.DiagnosePath);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        ShouldHaveCounted(metrics, UploadRejectionReasons.Options);
    }

    [Fact]
    public async Task A_revision_with_no_storage_publishes_nothing_either()
    {
        // The 501 is not a §3.1 rung and not a rejection of the caller's upload — this service did
        // not look at it. Counting it would put a rejection on the dashboard for a deploy mistake,
        // and none of §9's eight reasons is the right label for one.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "true"));

        using var metrics = new RecordedMeasurements(server.Services.GetRequiredService<IMeterFactory>());

        using HttpResponseMessage response = await server.Client.PostAsync(
            new Uri("/v1/conversions", UriKind.Relative), content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        metrics.All.ShouldBeEmpty();
    }

    private static RecordedMeasurements Watch(ConversionHarness harness) =>
        new(harness.Server.Services.GetRequiredService<IMeterFactory>());

    private static void ShouldHaveCounted(RecordedMeasurements metrics, string reason)
    {
        RecordedMeasurement total = metrics.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        total.Value.ShouldBe(1);
        total.Tag(PlaygroundMetricLabels.Outcome).ShouldBe("rejected");

        RecordedMeasurement rejected =
            metrics.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldHaveSingleItem();
        rejected.Value.ShouldBe(1);
        rejected.Tag(PlaygroundMetricLabels.Reason).ShouldBe(reason);
    }
}
