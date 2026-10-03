using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §8 item 4: the process-level backstop. Items 2 and 3 assume the pipeline can be reached
/// — a checkpoint notices the deadline, or the governor's own token unwinds the code between two
/// checkpoints. Neither reaches a thread parked inside a native call, which is what this covers:
/// ten seconds after the deadline, the temp outputs are deleted, the compat report says
/// <c>resource-limit</c>, and the process ends with exit 4.
/// </summary>
public sealed class ConversionWatchdogTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);

    [Fact]
    public void The_grace_period_is_the_ten_seconds_FS_12_item_4_names()
    {
        ConversionWatchdog.Grace.ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void The_backstop_waits_out_the_grace_period_before_it_fires()
    {
        // The deadline itself is items 2 and 3's business. Firing at the deadline instead of a
        // grace period later would kill runs that were about to unwind on their own.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        int fired = 0;

        using var watchdog = ConversionWatchdog.Arm(governor, () => fired++);

        time.Advance(Deadline);
        fired.ShouldBe(0, "at the deadline");

        time.Advance(ConversionWatchdog.Grace - TimeSpan.FromTicks(1));
        fired.ShouldBe(0, "one tick short of the grace period");

        time.Advance(TimeSpan.FromTicks(1));
        fired.ShouldBe(1);
    }

    [Fact]
    public void The_backstop_fires_once_and_only_once()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        int fired = 0;

        using var watchdog = ConversionWatchdog.Arm(governor, () => fired++);

        time.Advance(TimeSpan.FromHours(1));
        time.Advance(TimeSpan.FromHours(1));

        fired.ShouldBe(1);
    }

    [Fact]
    public void A_pipeline_that_unwinds_inside_the_grace_period_disarms_the_backstop()
    {
        // The ordinary case for a run that trips its deadline: a checkpoint throws, the protocol
        // unwinds, and the process exits 4 by itself. The backstop must not then fire into a
        // conversion that is already over.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        int fired = 0;

        var watchdog = ConversionWatchdog.Arm(governor, () => fired++);
        time.Advance(Deadline + TimeSpan.FromSeconds(1));
        watchdog.Dispose();

        time.Advance(TimeSpan.FromHours(1));

        fired.ShouldBe(0);
    }

    [Fact]
    public void Disarming_twice_is_allowed()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        var watchdog = ConversionWatchdog.Arm(governor, static () => { });

        watchdog.Dispose();

        Should.NotThrow(watchdog.Dispose);
    }

    [Fact]
    public void A_deadline_already_behind_the_run_arms_the_backstop_for_now()
    {
        // A governor created before the conversion body was reached has already spent part of its
        // deadline, and can have spent all of it. The delay is what remains, floored at zero —
        // never a negative TimeSpan, which no timer accepts.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        int fired = 0;

        time.Advance(Deadline + ConversionWatchdog.Grace + TimeSpan.FromMinutes(5));
        using var watchdog = ConversionWatchdog.Arm(governor, () => fired++);

        // The hand-driven clock only runs timers when it is advanced, so one tick is what stands
        // in for "immediately" here.
        time.Advance(TimeSpan.FromTicks(1));

        fired.ShouldBe(1);
    }

    [Fact]
    public void The_largest_accepted_deadline_can_still_be_backstopped()
    {
        // ResourceLimits.MaxTimeoutSeconds is derived from the largest delay a timer accepts, so
        // that deadline plus the grace period is past it. On the real clock — the one with the
        // limit — arming has to clamp rather than throw at conversion start.
        using ResourceGovernor governor = new(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(ResourceLimits.MaxTimeoutSeconds) },
            TimeProvider.System,
            CancellationToken.None);

        using ConversionWatchdog watchdog =
            Should.NotThrow(() => ConversionWatchdog.Arm(governor, static () => { }));

        watchdog.ShouldNotBeNull();
    }

    [Fact]
    public void Arming_needs_a_governor_and_something_to_do()
    {
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);

        Should.Throw<ArgumentNullException>(() => ConversionWatchdog.Arm(null!, static () => { }));
        Should.Throw<ArgumentNullException>(() => ConversionWatchdog.Arm(governor, null!));
    }

    [Fact]
    public void A_stuck_conversion_loses_its_temp_files_gets_its_report_and_ends_with_exit_four()
    {
        // The whole of §8 item 4, through the handler that composes it.
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<CompatibilityReport> reports = [];
        List<int> exits = [];

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(pageCount: 3),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                directory.FileNames().ShouldBe(["invoice.pdf.rendlio-partial"]);

                StuckPastTheGracePeriod(time);

                // The native call finally returns, into a token the deadline cancelled long ago.
                throw new OperationCanceledException();
            },
            reports.Add,
            governor,
            exits.Add);

        exits.ShouldBe([4]);
        directory.FileNames().ShouldBeEmpty();

        // The backstop's own report — reports[1] is the pipeline unwinding afterwards, which only
        // happens because a test has to survive its own termination. Both say the same thing.
        CompatibilityReport backstop = reports[0];
        backstop.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        backstop.Result.ExitCode.ShouldBe(4);
        backstop.PageCount.ShouldBe(0);

        ReportWarning warning = backstop.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("Conversion exceeded the 2-second timeout");
    }

    [Fact]
    public void The_backstop_reports_the_timeout_and_not_the_cancellation_it_arrives_as()
    {
        // FS-12 §8 item 3 cancels the governor's token at the deadline, so the backstop always
        // fires into a cancelled run. Reporting that as W8111 would contradict §8 item 2 — and
        // would tell an operator their run was aborted by a host that never touched it.
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<CompatibilityReport> reports = [];

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriod(time);
                governor.Token.IsCancellationRequested.ShouldBeTrue();
                throw new OperationCanceledException();
            },
            reports.Add,
            governor,
            static _ => { });

        reports[0].Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
    }

    [Fact]
    public void An_unwritable_report_destination_does_not_keep_the_process_alive()
    {
        // §8 item 4 qualifies the report with "if the report stream is still writable" and does
        // not qualify the exit at all. A destination that refuses the explanation must not also
        // refuse the termination.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<int> exits = [];

        Should.Throw<IOException>(() => OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriod(time);
                throw new OperationCanceledException();
            },
            static _ => throw new IOException("the report stream is gone"),
            governor,
            exits.Add));

        exits.ShouldBe([4]);
    }

    [Fact]
    public void A_conversion_that_finishes_in_time_never_reaches_the_backstop()
    {
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<int> exits = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                time.Advance(Deadline - TimeSpan.FromTicks(1));
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { },
            governor,
            exits.Add);

        outcome.ExitCode.ShouldBe(0);
        exits.ShouldBeEmpty();
        directory.FileNames().ShouldBe(["invoice.pdf"]);

        // Disarmed with the scope, so a clock that keeps running after the conversion cannot
        // reach into a process that has moved on to its next conversion.
        time.Advance(TimeSpan.FromHours(1));
        exits.ShouldBeEmpty();
    }

    [Fact]
    public void A_run_with_no_governor_has_no_deadline_to_backstop()
    {
        using var directory = new OutputDirectory();
        List<int> exits = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { },
            governor: null,
            exits.Add);

        outcome.ExitCode.ShouldBe(0);
        exits.ShouldBeEmpty();
    }

    private static ResourceGovernor Governor(FakeTimeProvider time) =>
        OutputFixtures.Governor(time, ResourceLimits.Defaults with { Timeout = Deadline });

    /// <summary>
    /// Stands in for the stuck native call of FS-12 §8 item 4: the deadline and its grace period
    /// both pass while the pipeline thread is not running.
    /// </summary>
    /// <remarks>
    /// The clock is advanced from another thread on purpose. <see cref="FakeTimeProvider"/> runs a
    /// due timer on whoever advances it, and the claim under test is that the backstop does
    /// <em>not</em> need the pipeline thread — that thread is the stuck one. Advancing inline would
    /// run the backstop re-entrantly on the very thread §8 item 4 exists because it cannot reach.
    /// </remarks>
    private static void StuckPastTheGracePeriod(FakeTimeProvider time)
    {
        Exception? onTheTimerThread = null;
        var backstop = new Thread(() =>
        {
            try
            {
                time.Advance(Deadline + ConversionWatchdog.Grace);
            }
            catch (Exception exception)
            {
                onTheTimerThread = exception;
            }
        });

        backstop.Start();
        backstop.Join();

        // A backstop that threw would take a thread-pool thread down with it in production, where
        // there is nobody to catch it. Surfacing it here is the only place that can be noticed.
        onTheTimerThread.ShouldBeNull();
    }
}
