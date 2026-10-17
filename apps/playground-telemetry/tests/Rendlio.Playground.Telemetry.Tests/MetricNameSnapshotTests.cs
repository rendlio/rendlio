namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// The FS-16 §9 table, as a snapshot: ten names, seven label names, every enumerated label value,
/// and nine histogram boundaries — all spelled as literals.
/// </summary>
/// <remarks>
/// <para><b>Literals, deliberately, and this is the one file in the suite where that is right.</b>
/// Every other row here reads the constants; this row is what those constants are checked against.
/// A test that said <c>PlaygroundMetricNames.UploadsTotal.ShouldBe(PlaygroundMetricNames.UploadsTotal)</c>
/// would pass through any rename, and a rename is precisely the failure this exists to catch: an ops
/// dashboard, an alert rule and the URS §9.5 fidelity board are written against these strings, and
/// none of them is in this repository to fail with it.</para>
/// <para>So a rename fails CI here, and the diff that fixes it is the diff where somebody says out
/// loud that the dashboards move too.</para>
/// </remarks>
public sealed class MetricNameSnapshotTests
{
    [Fact]
    public void The_ten_metric_names_are_the_ones_FS_16_section_9_spells()
    {
        PlaygroundMetricNames.All.ShouldBe(
        [
            "rendlio_play_uploads_total",
            "rendlio_play_upload_rejected_total",
            "rendlio_play_conversions_total",
            "rendlio_play_conversion_duration_seconds",
            "rendlio_play_queue_depth",
            "rendlio_play_engine_exit_code_total",
            "rendlio_play_report_feature_status_total",
            "rendlio_play_report_warning_total",
            "rendlio_play_emails_sent_total",
            "rendlio_play_cleanup_deleted_blobs_total",
        ]);
    }

    [Fact]
    public void The_roster_holds_every_name_the_constants_declare_and_no_more()
    {
        // The other direction, so a metric added as a constant but left off PlaygroundMetricNames.All
        // is caught: the roster is what the snapshot above, the exporter's subscription and the
        // label-set rows all iterate, and a name missing from it is a metric nothing checks.
        string[] declared =
        [
            .. typeof(PlaygroundMetricNames).GetFields()
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()!)
                .Where(value => value.StartsWith("rendlio_play_", StringComparison.Ordinal)),
        ];

        declared.Order(StringComparer.Ordinal)
            .ShouldBe([.. PlaygroundMetricNames.All.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void The_label_names_are_the_ones_FS_16_section_9_spells()
    {
        PlaygroundMetricLabels.Outcome.ShouldBe("outcome");
        PlaygroundMetricLabels.Reason.ShouldBe("reason");
        PlaygroundMetricLabels.Status.ShouldBe("status");
        PlaygroundMetricLabels.Code.ShouldBe("code");
        PlaygroundMetricLabels.FeatureId.ShouldBe("feature_id");
        PlaygroundMetricLabels.WarningCode.ShouldBe("code");
        PlaygroundMetricLabels.Template.ShouldBe("template");
    }

    [Fact]
    public void The_upload_label_values_are_the_two_and_the_eight_section_9_lists()
    {
        UploadOutcomes.All.ShouldBe(["accepted", "rejected"]);

        UploadRejectionReasons.All.ShouldBe(
            ["disabled", "size", "rate", "turnstile", "extension", "magic", "encrypted", "options"],
            ignoreOrder: true);
    }

    [Fact]
    public void The_conversion_status_values_are_the_six_section_9_lists()
    {
        ConversionStatuses.All.ShouldBe(
            ["done", "invalid_input", "resource_limit", "timeout", "internal_error", "poison"]);
    }

    [Fact]
    public void The_feature_status_values_are_the_four_section_9_and_the_report_schema_share()
    {
        FeatureStatuses.All.ShouldBe(["rendered", "approximated", "unsupported", "skipped"]);
    }

    [Fact]
    public void The_exit_code_values_are_the_six_of_the_FS_10_section_4_table()
    {
        EngineExitCodes.All.ShouldBe(["0", "1", "2", "3", "4", "5"]);

        EngineExitCodes.IsDefined(-1).ShouldBeFalse();
        EngineExitCodes.IsDefined(0).ShouldBeTrue();
        EngineExitCodes.IsDefined(5).ShouldBeTrue();
        EngineExitCodes.IsDefined(6).ShouldBeFalse();

        // 137 is what a container reports for a SIGKILL, which is the shape the hard-kill path would
        // produce if it were counted. FS-10 §9 froze the table at six, so there is no label for it.
        EngineExitCodes.IsDefined(137).ShouldBeFalse();
    }

    [Fact]
    public void The_histogram_boundaries_are_the_nine_section_9_lists()
    {
        // "buckets 1,2,5,10,20,30,45,60,90", and 90 is the FS-16 §5 step 3 hard kill — so the top
        // bucket's overflow is by construction the jobs that did not finish at all.
        PlaygroundMetricNames.ConversionDurationSecondsBuckets.ShouldBe([1, 2, 5, 10, 20, 30, 45, 60, 90]);
    }

    [Fact]
    public void The_meter_name_and_version_are_fixed()
    {
        // One meter for the API, the worker and the jobs: a host subscribes with a single AddMeter,
        // and a metric moving between the three services is not a dashboard change.
        PlaygroundMetricNames.MeterName.ShouldBe("Rendlio.Playground");
        PlaygroundMetricNames.MeterVersion.ShouldBe("1.0.0");
    }

    [Fact]
    public void The_meter_creates_every_roster_name_and_nothing_else()
    {
        // The snapshot above pins the CONSTANTS; this pins the INSTRUMENTS. A name that exists as a
        // constant but that nothing creates is a metric a dashboard queries and never sees, and an
        // instrument created under a name outside the roster is a series nobody decided to publish.
        using var fixture = new MeterFixture();

        // Every member, so every instrument has been created and has reported at least once. The
        // gauge needs a value and a collection; the rest report on the call.
        fixture.Meter.UploadAccepted();
        fixture.Meter.UploadRejected(UploadRejectionReasons.Size);
        fixture.Meter.ConversionCompleted(ConversionStatuses.Done);
        fixture.Meter.ConversionDuration(TimeSpan.FromSeconds(3));
        fixture.Meter.EngineExited(1);
        fixture.Meter.ReportFeature("F-PARSE-workbook", FeatureStatuses.Rendered);
        fixture.Meter.ReportWarning("W9001");
        fixture.Meter.EmailSent("conversion-ready");
        fixture.Meter.CleanupDeletedBlobs(4);
        fixture.Meter.ObserveQueueDepth(7);
        fixture.Collect();

        fixture.All.Select(measurement => measurement.Instrument)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe([.. PlaygroundMetricNames.All.Order(StringComparer.Ordinal)]);
    }
}
