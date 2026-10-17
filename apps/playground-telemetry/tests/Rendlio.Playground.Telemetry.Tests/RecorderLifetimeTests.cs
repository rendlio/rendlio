namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// What the recorder does at the two edges a container puts it at: after it has been disposed, and
/// while several threads are inside it at once.
/// </summary>
/// <remarks>
/// <para><b>Both are contracts this type states and neither is reachable from the label rows.</b>
/// <c>AddPlaygroundMetrics</c> registers <see cref="PlaygroundMeter"/> as a SINGLETON, so the
/// container owns its lifetime and disposes it on shutdown, and its own remarks say the concrete type
/// is registered so that "anything wanting to dispose it" can. That makes "disposed, then called"
/// and "called twice at once" states a deployed process really reaches — the first on the way down,
/// the second on every request of an API that serves more than one at a time.</para>
/// <para><b>Why the disposed state matters more than it looks.</b> A recorder is the last place
/// anyone looks. If a counter thrown at a disposed meter faulted, the exception would surface on the
/// request or dequeue path — for the API, inside the FS-16 §3.1 ladder, and for the worker, between a
/// job finishing and its message being deleted, which is the one window where a throw sends a
/// completed job round the redelivery ladder. So the assertion is not that disposal works, it is that
/// a late call is silently nothing.</para>
/// </remarks>
public sealed class RecorderLifetimeTests
{
    [Fact]
    public void Given_a_recorder_the_container_disposed_When_it_is_disposed_again_Then_nothing_happens()
    {
        // The order a container actually produces: the provider disposes PlaygroundMeter, and the
        // MeterFixture that owns the factory then disposes the same Meter a second time on its way
        // out. That already happens in every row of this suite; here it is the assertion.
        using var fixture = new MeterFixture();

        fixture.Meter.UploadAccepted();

        Should.NotThrow(fixture.Meter.Dispose);
        Should.NotThrow(fixture.Meter.Dispose);

        // And the measurement taken before it went away is still what the listener saw.
        fixture.On(PlaygroundMetricNames.UploadsTotal).ShouldHaveSingleItem();
    }

    [Fact]
    public void Given_a_recorder_the_container_disposed_When_a_late_call_arrives_Then_it_publishes_nothing_and_throws_nothing()
    {
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        fixture.Meter.UploadAccepted();
        fixture.Meter.Dispose();

        // Every member, with arguments each one accepts — a late call is a VALID call that lost a
        // race with shutdown, not a malformed one. What must not happen is a throw out of any of
        // them.
        Should.NotThrow(() =>
        {
            fixture.Meter.UploadAccepted();
            fixture.Meter.UploadRejected(UploadRejectionReasons.Rate);
            fixture.Meter.ConversionCompleted(ConversionStatuses.Done);
            fixture.Meter.ConversionDuration(TimeSpan.FromSeconds(3));
            fixture.Meter.EngineExited(0);
            fixture.Meter.ReportFeature("F-CF-databar", FeatureStatuses.Rendered);
            fixture.Meter.ReportWarning("W9001");
            fixture.Meter.EmailSent("conversion-done");
            fixture.Meter.CleanupDeletedBlobs(4);
            fixture.Meter.ObserveQueueDepth(9);
        });

        fixture.Collect();

        // Nothing was published: the one measurement below is the one taken before the dispose. A
        // disposed Meter unpublishes its instruments, so a listener — which is what an exporter is —
        // stops hearing them, and the gauge is not observed either.
        fixture.All.ShouldHaveSingleItem().Instrument.ShouldBe(PlaygroundMetricNames.UploadsTotal);

        // And nothing was REFUSED either. The distinction matters: a late call that fell into the
        // refusal path would put a warning per shutdown into the operator's log, saying a label was
        // wrong when nothing was wrong with it.
        logger.Lines.ShouldBeEmpty();
    }

    [Fact]
    public void Given_many_threads_inside_the_recorder_at_once_When_they_record_and_are_refused_Then_no_count_is_lost_and_the_refusal_is_reported_once()
    {
        // The state an API replica is in for most of its life: one singleton recorder, one request
        // per thread. Two different pieces of shared state are exercised at once — the instruments,
        // where a lost increment would silently understate a §9 counter, and the refusal dedupe,
        // whose HashSet is the one this type guards by hand.
        const int PerThread = 50;

        // Rounds, each on a FRESH recorder, for the reason the cardinality race next door gives: the
        // dedupe set is racy exactly once per key, on the first call that offers it, so one round
        // asks the question once however many calls it makes afterwards.
        const int Rounds = 20;

        for (int round = 0; round < Rounds; round++)
        {
            var logger = new RecordingLogger();
            using var fixture = new MeterFixture(logger);

            Racing.OnManyThreads(_ =>
            {
                // The refusal comes FIRST, and every thread starts together, so the calls that race
                // the dedupe set are the ones this row is about.
                for (int i = 0; i < PerThread; i++)
                {
                    fixture.Meter.ReportWarning("not-a-W-code");
                    fixture.Meter.UploadAccepted();
                }
            });

            fixture.On(PlaygroundMetricNames.UploadsTotal).Count.ShouldBe(Racing.Threads * PerThread);

            // Once, out of four hundred refusals on eight threads. Without the lock the dedupe set
            // would either admit the same key twice or tear; either way an operator gets a line per
            // malformed report entry, which is the log-flooding primitive the dedupe exists to
            // prevent.
            logger.Lines.ShouldHaveSingleItem()
                .ShouldContain(PlaygroundMetricNames.ReportWarningTotal);

            // And the value that was refused is nowhere in it — the one thing that might be content.
            logger.Lines[0].ShouldNotContain("not-a-W-code");
            fixture.On(PlaygroundMetricNames.ReportWarningTotal).ShouldBeEmpty();
        }
    }
}
