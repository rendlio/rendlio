namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §6's checkpoint cadence: item 1's stage entry and exit
/// (<see cref="ResourceGovernor.RunStage{T}(PipelineStage, Func{T})"/>), and items 2 and 3's
/// periodic counters (<see cref="CheckpointCounter"/>). What a checkpoint enforces belongs to
/// <see cref="ResourceGovernorTests"/>; this asks only <em>when</em> one is taken, because a
/// cadence that is one order of magnitude off is a deadline that arrives one order of magnitude
/// late, and nothing else in the suite would notice.
/// </summary>
public sealed class CheckpointCadenceTests
{
    /// <summary>
    /// A cap the probe's zero sample cannot come near, so the memory check is reached — a
    /// checkpoint only samples when a cap is set — and then returns after a single sample.
    /// Deliberately not <see cref="long.MaxValue"/>: FS-12 §7 item 2's threshold is
    /// <c>0.9 × cap</c>, and 90% of <see cref="long.MaxValue"/> does not survive the round trip
    /// back through <see cref="long"/>, which would force a collection and a second sample.
    /// </summary>
    private const long NonTrippingMemoryCap = 8L * 1024 * 1024 * 1024;

    [Fact]
    public void A_stage_runs_between_exactly_two_checkpoints()
    {
        // FS-12 §6 item 1. Counted through the memory probe, which a checkpoint samples exactly
        // once when a cap is set and the sample is under the collect threshold.
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        governor.RunStage(PipelineStage.Model, () => probe.Checkpoints.ShouldBe(1));

        probe.Checkpoints.ShouldBe(2);
    }

    [Fact]
    public void A_stage_that_produces_a_value_returns_it_and_is_still_bracketed()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        int pages = governor.RunStage(PipelineStage.Render, () => 7);

        pages.ShouldBe(7);
        probe.Checkpoints.ShouldBe(2);
    }

    [Fact]
    public void A_stage_is_not_entered_at_all_once_the_host_has_cancelled()
    {
        // The entry checkpoint is what makes a cancellation observed during the previous stage
        // stop the next one, rather than being noticed 1,000 rows into it.
        var probe = new CheckpointProbe();
        using var cancellation = new CancellationTokenSource();
        using ResourceGovernor governor = probe.Governor(token: cancellation.Token);
        bool entered = false;

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => governor.RunStage(
            PipelineStage.Layout,
            () => { entered = true; }));
        entered.ShouldBeFalse();
    }

    [Fact]
    public void A_deadline_passed_during_a_stage_is_caught_on_the_way_out()
    {
        // The exit checkpoint's reason to exist: a stage that ran past the deadline without
        // taking a checkpoint of its own must not be allowed to hand its output to the next one.
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor(ResourceLimits.Defaults with
        {
            Timeout = TimeSpan.FromSeconds(2),
        });

        ResourceLimitException exception = Should.Throw<ResourceLimitException>(
            () => governor.RunStage(PipelineStage.Layout, () => probe.Time.Advance(TimeSpan.FromSeconds(3))));

        exception.Kind.ShouldBe(LimitKind.Timeout);
    }

    [Fact]
    public void A_stage_that_throws_takes_no_exit_checkpoint()
    {
        // The run is already ending, and its report has to name the exception the stage threw.
        // An exit checkpoint on the way out would replace it with a second one about the limit
        // that the failure had already made irrelevant — the same hazard FS-12 §10 spells out
        // for a temp file's implicit flush.
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor(ResourceLimits.Defaults with
        {
            Timeout = TimeSpan.FromSeconds(2),
        });

        Should.Throw<InvalidOperationException>(() => governor.RunStage(PipelineStage.Model, () =>
        {
            probe.Time.Advance(TimeSpan.FromSeconds(3));
            throw new InvalidOperationException("stage bug");
        }));

        // Stated directly rather than only through the exception that escaped: the entry
        // checkpoint happened, the exit one did not, and that stays true of a refactor that
        // changed which of two exceptions wins.
        probe.Checkpoints.ShouldBe(1);
    }

    [Fact]
    public void A_stage_needs_a_body()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        Should.Throw<ArgumentNullException>(() => governor.RunStage(PipelineStage.Model, (Action)null!));
        Should.Throw<ArgumentNullException>(() => governor.RunStage(PipelineStage.Model, (Func<int>)null!));
        probe.Checkpoints.ShouldBe(0);
    }

    [Fact]
    public void The_row_cadence_is_the_one_FS_12_item_2_names()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        var counter = CheckpointCounter.PerRow(governor, PipelineStage.Layout);

        counter.Interval.ShouldBe(1_000);
        counter.Interval.ShouldBe(ResourceGovernor.RowCheckpointInterval);
        counter.Stage.ShouldBe(PipelineStage.Layout);
    }

    [Fact]
    public void The_entry_cadence_is_the_one_FS_12_item_3_names()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        var counter = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        counter.Interval.ShouldBe(10_000);
        counter.Interval.ShouldBe(ResourceGovernor.EntryCheckpointInterval);
        counter.Stage.ShouldBe(PipelineStage.Parse);
    }

    [Fact]
    public void A_counter_checkpoints_on_the_interval_and_not_before_it()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();
        var counter = CheckpointCounter.Every(governor, PipelineStage.Parse, 4);

        for (int unit = 1; unit < 4; unit++)
        {
            counter.Advance();
            probe.Checkpoints.ShouldBe(0, $"unit {unit}");
        }

        counter.Advance();

        probe.Checkpoints.ShouldBe(1);
        counter.Pending.ShouldBe(0);
    }

    [Fact]
    public void A_counter_keeps_its_cadence_over_many_intervals()
    {
        // The reset is the part an inlined counter gets wrong: comparing against a running total
        // instead of resetting turns "every 1,000 rows" into "once, at row 1,000".
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();
        var counter = CheckpointCounter.Every(governor, PipelineStage.Layout, 3);

        for (int unit = 0; unit < 30; unit++)
        {
            counter.Advance();
        }

        probe.Checkpoints.ShouldBe(10);
    }

    [Fact]
    public void A_counter_of_one_checkpoints_every_unit()
    {
        // The per-page and per-decode cadence of §6 item 4, expressed as a counter rather than
        // as a bare Checkpoint call.
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();
        var counter = CheckpointCounter.Every(governor, PipelineStage.Render, 1);

        counter.Advance();
        counter.Advance();

        probe.Checkpoints.ShouldBe(2);
    }

    [Fact]
    public void Units_counted_towards_the_next_checkpoint_are_visible()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();
        var counter = CheckpointCounter.PerRow(governor, PipelineStage.Layout);

        counter.Pending.ShouldBe(0);
        counter.Advance();
        counter.Pending.ShouldBe(1);
    }

    [Fact]
    public void A_limit_reached_between_checkpoints_surfaces_at_the_next_one()
    {
        // The soft-cap trade FS-12 §7 states outright: enforcement is at checkpoint granularity,
        // so the run continues until the cadence brings it back. Pinning it here keeps the
        // granularity a decision rather than a surprise.
        var probe = new CheckpointProbe();
        using var cancellation = new CancellationTokenSource();
        using ResourceGovernor governor = probe.Governor(token: cancellation.Token);
        var counter = CheckpointCounter.Every(governor, PipelineStage.Parse, 3);

        cancellation.Cancel();
        Should.NotThrow(counter.Advance);
        Should.NotThrow(counter.Advance);

        Should.Throw<OperationCanceledException>(counter.Advance);
    }

    [Fact]
    public void A_counter_needs_a_governor_and_a_positive_interval()
    {
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        Should.Throw<ArgumentNullException>(() => CheckpointCounter.PerRow(null!, PipelineStage.Parse));
        Should.Throw<ArgumentNullException>(() => CheckpointCounter.PerEntry(null!, PipelineStage.Parse));
        Should.Throw<ArgumentNullException>(() => CheckpointCounter.Every(null!, PipelineStage.Parse, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => CheckpointCounter.Every(governor, PipelineStage.Parse, 0));
        Should.Throw<ArgumentOutOfRangeException>(() => CheckpointCounter.Every(governor, PipelineStage.Parse, -1));
    }

    [Fact]
    public void A_disposed_governor_refuses_both_cadence_primitives()
    {
        // Both members document ObjectDisposedException, and both get it from the same checkpoint
        // rather than from a guard of their own — which is the reason to pin it: a RunStage that
        // caught the disposal, or a counter that swallowed it, would run a stage body past the end
        // of the run it belongs to and no other assertion in this file would notice.
        var probe = new CheckpointProbe();
        ResourceGovernor governor = probe.Governor();
        var counter = CheckpointCounter.Every(governor, PipelineStage.Layout, 1);
        governor.Dispose();
        int entered = 0;
        Action action = () => entered++;
        Func<int> function = () => ++entered;

        Should.Throw<ObjectDisposedException>(() => governor.RunStage(PipelineStage.Model, action));
        Should.Throw<ObjectDisposedException>(() => governor.RunStage(PipelineStage.Model, function));
        Should.Throw<ObjectDisposedException>(counter.Advance);

        // The entry checkpoint is the first thing RunStage does, so a disposed governor never
        // reaches the body — of either overload.
        entered.ShouldBe(0);
        probe.Checkpoints.ShouldBe(0);
    }

    /// <summary>
    /// A governor whose checkpoints can be counted. The memory probe is the only observable a
    /// checkpoint has — it samples exactly once per call while the sample stays under the collect
    /// threshold — so the cap is set to something no sample can reach and the probe becomes a
    /// tally of checkpoints rather than a memory test.
    /// </summary>
    private sealed class CheckpointProbe
    {
        internal FakeTimeProvider Time { get; } = new();

        internal int Checkpoints { get; private set; }

        internal ResourceGovernor Governor(ResourceLimits? limits = null, CancellationToken token = default) =>
            new(
                (limits ?? ResourceLimits.Defaults) with { MaxMemoryBytes = NonTrippingMemoryCap },
                Time,
                () =>
                {
                    Checkpoints++;
                    return 0L;
                },
                static () => { },
                token);
    }
}
