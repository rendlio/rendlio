namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// Each FS-16 §9 metric's label set, exactly: the names §9 lists, and nothing beside them.
/// </summary>
/// <remarks>
/// <b>"Nothing beside them" is the half worth a suite of its own.</b> A missing label makes a
/// dashboard empty and somebody notices within the hour; an EXTRA label silently re-scopes every
/// series under that metric and nobody notices until a rate stops adding up. The lane's own
/// <c>mode</c> dimension on <c>rendlio_play_conversions_total</c> was exactly that kind of addition
/// — useful, defensible, and not in the table — and B2-14 removed it. These rows are what stop the
/// next one.
/// </remarks>
public sealed class MetricLabelSetTests
{
    [Fact]
    public void An_accepted_upload_carries_outcome_and_nothing_else()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.UploadAccepted();

        RecordedMeasurement measurement = fixture.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        measurement.Value.ShouldBe(1);
        measurement.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Outcome]);
        measurement.Tag(PlaygroundMetricLabels.Outcome).ShouldBe(UploadOutcomes.Accepted);

        fixture.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("size")]
    [InlineData("rate")]
    [InlineData("turnstile")]
    [InlineData("extension")]
    [InlineData("magic")]
    [InlineData("encrypted")]
    [InlineData("options")]
    public void A_rejected_upload_counts_twice_with_one_label_each(string reason)
    {
        // Twice and not once: §9 has both a total and a breakdown, and a rejection that appeared only
        // in the breakdown would make the accept RATE wrong — which is the number an operator reads
        // first.
        using var fixture = new MeterFixture();

        fixture.Meter.UploadRejected(reason);

        RecordedMeasurement total = fixture.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
        total.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Outcome]);
        total.Tag(PlaygroundMetricLabels.Outcome).ShouldBe(UploadOutcomes.Rejected);

        RecordedMeasurement rejected =
            fixture.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldHaveSingleItem();
        rejected.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Reason]);
        rejected.Tag(PlaygroundMetricLabels.Reason).ShouldBe(reason);
    }

    [Fact]
    public void A_rejection_section_9_gives_no_reason_for_still_counts_in_the_total()
    {
        // FS-16 §3.1 step 4's `missing_field` has no `reason` value in §9's eight, and inventing a
        // ninth would be inventing part of the contract the dashboards read. The documented fallback
        // is this: the total still counts it, and only the breakdown is silent.
        using var fixture = new MeterFixture();

        fixture.Meter.UploadRejected(reason: null);

        fixture.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem()
            .Tag(PlaygroundMetricLabels.Outcome).ShouldBe(UploadOutcomes.Rejected);
        fixture.On(PlaygroundMetricNames.UploadRejectedTotal).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("missing_field")]
    [InlineData("Size")]
    [InlineData("book.xlsx")]
    public void A_reason_outside_the_eight_is_refused_rather_than_published(string reason)
    {
        // Throwing and not dropping: the only way to reach this method with a value outside the eight
        // is a bug at the call site, because every one of them passes a constant of this assembly.
        // `Size` is in the list because a case variant is a different Prometheus series, and
        // `book.xlsx` because a filename is what a label leak looks like.
        using var fixture = new MeterFixture();

        Should.Throw<ArgumentException>(() => fixture.Meter.UploadRejected(reason));
        fixture.All.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("done")]
    [InlineData("invalid_input")]
    [InlineData("resource_limit")]
    [InlineData("timeout")]
    [InlineData("internal_error")]
    [InlineData("poison")]
    public void A_conversion_carries_status_and_nothing_else(string status)
    {
        using var fixture = new MeterFixture();

        fixture.Meter.ConversionCompleted(status);

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.ConversionsTotal).ShouldHaveSingleItem();
        measurement.Value.ShouldBe(1);
        measurement.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Status]);
        measurement.Tag(PlaygroundMetricLabels.Status).ShouldBe(status);
    }

    [Fact]
    public void A_conversion_status_outside_the_six_is_refused()
    {
        using var fixture = new MeterFixture();

        Should.Throw<ArgumentException>(() => fixture.Meter.ConversionCompleted("failed"));
        Should.Throw<ArgumentNullException>(() => fixture.Meter.ConversionCompleted(null!));
        fixture.All.ShouldBeEmpty();
    }

    [Fact]
    public void A_duration_is_recorded_in_seconds_with_no_labels_at_all()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.ConversionDuration(TimeSpan.FromMilliseconds(2500));

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.ConversionDurationSeconds).ShouldHaveSingleItem();
        measurement.Value.ShouldBe(2.5);
        measurement.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void A_duration_measured_against_a_clock_that_moved_backwards_is_dropped()
    {
        // Dropped and not thrown: this is called on the dequeue path between a job finishing and its
        // message being deleted, and a telemetry concern must not be what sends a completed job round
        // the FS-16 §4 redelivery ladder.
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        fixture.Meter.ConversionDuration(TimeSpan.FromSeconds(-1));

        fixture.All.ShouldBeEmpty();

        // And it reads as a sentence. This metric has no label — that is the point of the row above —
        // so the refusal gets its own message rather than the label one with a placeholder pushed
        // through it: "its (none) label was measured against a clock that moved backwards" is not
        // something an operator can act on.
        string line = logger.Lines.ShouldHaveSingleItem();
        line.ShouldContain(PlaygroundMetricNames.ConversionDurationSeconds);
        line.ShouldContain("the measurement came from a clock that moved backwards");
        line.ShouldNotContain("label", Case.Insensitive);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void An_exit_code_carries_code_and_nothing_else(int exitCode)
    {
        using var fixture = new MeterFixture();

        fixture.Meter.EngineExited(exitCode);

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.EngineExitCodeTotal).ShouldHaveSingleItem();
        measurement.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Code]);
        measurement.Tag(PlaygroundMetricLabels.Code)
            .ShouldBe(exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(137)]
    public void An_exit_code_outside_the_FS_10_table_is_dropped_and_reported(int exitCode)
    {
        // Dropped and not thrown, because this number comes from the operating system rather than
        // from a constant: a child killed by a signal reports 128+n, and a runtime that failed to
        // start reports its own code. The job is still counted, as internal_error.
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        fixture.Meter.EngineExited(exitCode);

        fixture.All.ShouldBeEmpty();
        logger.Lines.ShouldHaveSingleItem().ShouldContain(PlaygroundMetricNames.EngineExitCodeTotal);
    }

    [Fact]
    public void A_report_feature_carries_the_two_labels_section_9_pairs()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.ReportFeature("F-CF-databar", FeatureStatuses.Approximated);

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.ReportFeatureStatusTotal).ShouldHaveSingleItem();

        // One increment per aggregate, whatever the aggregate's own `count` field said. The
        // dashboard question is "in how many conversions was this feature approximated", and a
        // per-cell count would let one pathological workbook dominate the board.
        measurement.Value.ShouldBe(1);
        measurement.Tags.Keys.Order(StringComparer.Ordinal)
            .ShouldBe([PlaygroundMetricLabels.FeatureId, PlaygroundMetricLabels.Status]);
        measurement.Tag(PlaygroundMetricLabels.FeatureId).ShouldBe("F-CF-databar");
        measurement.Tag(PlaygroundMetricLabels.Status).ShouldBe(FeatureStatuses.Approximated);
    }

    [Fact]
    public void A_report_warning_carries_its_code_and_nothing_else()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.ReportWarning("W9001");

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.ReportWarningTotal).ShouldHaveSingleItem();
        measurement.Tags.Keys.ShouldBe([PlaygroundMetricLabels.WarningCode]);
        measurement.Tag(PlaygroundMetricLabels.WarningCode).ShouldBe("W9001");
    }

    [Fact]
    public void An_email_carries_its_template_and_nothing_else()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.EmailSent("conversion-ready");

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.EmailsSentTotal).ShouldHaveSingleItem();
        measurement.Tags.Keys.ShouldBe([PlaygroundMetricLabels.Template]);
        measurement.Tag(PlaygroundMetricLabels.Template).ShouldBe("conversion-ready");
    }

    [Fact]
    public void A_cleanup_sweep_records_its_count_with_no_labels()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.CleanupDeletedBlobs(12);

        RecordedMeasurement measurement =
            fixture.On(PlaygroundMetricNames.CleanupDeletedBlobsTotal).ShouldHaveSingleItem();
        measurement.Value.ShouldBe(12);
        measurement.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void A_cleanup_sweep_that_deleted_nothing_still_records()
    {
        // Zero and "did not run" are different facts, and a retention sweep silently not running is
        // exactly the failure FS-16's expiry promise depends on nobody making.
        using var fixture = new MeterFixture();

        fixture.Meter.CleanupDeletedBlobs(0);

        fixture.On(PlaygroundMetricNames.CleanupDeletedBlobsTotal).ShouldHaveSingleItem()
            .Value.ShouldBe(0);

        Should.Throw<ArgumentOutOfRangeException>(() => fixture.Meter.CleanupDeletedBlobs(-1));
    }

    [Fact]
    public void The_queue_depth_gauge_reports_the_last_reading_and_carries_no_labels()
    {
        using var fixture = new MeterFixture();

        fixture.Meter.ObserveQueueDepth(3);
        fixture.Collect();
        fixture.Meter.ObserveQueueDepth(11);
        fixture.Collect();

        IReadOnlyList<RecordedMeasurement> depths = fixture.On(PlaygroundMetricNames.QueueDepth);
        depths.Select(measurement => measurement.Value).ShouldBe([3, 11]);
        depths.ShouldAllBe(measurement => measurement.Tags.Count == 0);
    }

    [Fact]
    public void A_withdrawn_queue_depth_reports_nothing_rather_than_zero()
    {
        // Zero says the queue is empty, which is what an autoscaling decision is made on. A storage
        // fault that answered zero would make an outage look like an idle service at the moment the
        // backlog is growing, so the gauge goes silent instead.
        using var fixture = new MeterFixture();

        fixture.Collect();
        fixture.On(PlaygroundMetricNames.QueueDepth).ShouldBeEmpty();

        fixture.Meter.ObserveQueueDepth(5);
        fixture.Collect();
        fixture.On(PlaygroundMetricNames.QueueDepth).ShouldHaveSingleItem();

        fixture.Meter.ObserveQueueDepth(null);
        fixture.Collect();
        fixture.On(PlaygroundMetricNames.QueueDepth).ShouldHaveSingleItem();

        Should.Throw<ArgumentOutOfRangeException>(() => fixture.Meter.ObserveQueueDepth(-1));
    }
}
