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
        var log = new BackstopLog();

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
            log.Emit,
            governor,
            log.Terminate);

        // Report, then exit, then the pipeline's own report as it finally unwinds — the third
        // entry exists only because a test has to survive a termination that in production never
        // returns. The order is the assertion, not decoration: see BackstopLog for why the two
        // reports cannot be told apart by reading them.
        log.Order.ShouldBe(["report", "exit 4", "report"]);
        directory.FileNames().ShouldBeEmpty();

        CompatibilityReport backstop = log.Reports[0];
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
        var log = new BackstopLog();

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriod(time);
                governor.Token.IsCancellationRequested.ShouldBeTrue();
                throw new OperationCanceledException();
            },
            log.Emit,
            governor,
            log.Terminate);

        log.Order.ShouldBe(["report", "exit 4", "report"]);
        log.Reports[0].Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
    }

    [Fact]
    public void A_builder_that_cannot_spell_W8109_still_gets_its_backstop_report()
    {
        // §8 item 4 excuses exactly one thing about the report: "if the report stream is still
        // writable". A host that composed its ReportBuilder without the FS-12 table is not that,
        // and §10.4 is unconditional — the resource-limit verdict and the exit code come from the
        // terminal condition, not from the warning, so a table that cannot spell W8109 has to cost
        // the entry and nothing else. The cooperative path's counterpart is
        // OutputProtocolTests.A_builder_that_cannot_spell_the_code_still_gets_its_report.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        var log = new BackstopLog();

        // Thrown by the *cooperative* path afterwards, which re-raises the table defect once its
        // own report is written. The backstop cannot: there is nobody above a timer thread.
        Should.Throw<ArgumentException>(() => OutputProtocol.Run(
            new ReportBuilder(WarningMessageTable.Empty),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriod(time);
                throw new OperationCanceledException();
            },
            log.Emit,
            governor,
            log.Terminate));

        // A report *before* the exit is the whole of it. Isolating the W8109 entry together with
        // the report leaves this order as ["exit 4", "report"]: the process gone with nothing
        // written, and the one surviving report belonging to the pipeline rather than to the
        // backstop — which is a report §8 item 4 cannot rely on, because a genuinely stuck thread
        // never produces it.
        log.Order.ShouldBe(["report", "exit 4", "report"]);

        CompatibilityReport backstop = log.Reports[0];
        backstop.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        backstop.Result.ExitCode.ShouldBe(4);
        backstop.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_template_that_disagrees_with_the_timeouts_argument_still_gets_its_backstop_report()
    {
        // The other half of the same hole: the code is known but the table's template disagrees
        // about its arity, so Warn throws FormatException instead of ArgumentException. Same rule
        // — report anyway, lose only the entry.
        //
        // The template asks for a second argument W8109's fault does not carry (it carries the
        // seconds and nothing else). Fewer placeholders than arguments would not do: string.Format
        // ignores the surplus, which is a template disagreement that never surfaces.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        var arityless = WarningMessageTable.Create(
            [new WarningMessageDefinition(SecurityWarnings.TimeoutExceeded, "over the {0}s deadline at {1}")]);
        var log = new BackstopLog();

        Should.Throw<FormatException>(() => OutputProtocol.Run(
            new ReportBuilder(arityless),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriod(time);
                throw new OperationCanceledException();
            },
            log.Emit,
            governor,
            log.Terminate));

        log.Order.ShouldBe(["report", "exit 4", "report"]);
        log.Reports[0].Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        log.Reports[0].Result.ExitCode.ShouldBe(4);
        log.Reports[0].Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_unwritable_report_destination_does_not_keep_the_process_alive()
    {
        // §8 item 4 qualifies the report with "if the report stream is still writable" and does
        // not qualify the exit at all. A destination that refuses the explanation must not also
        // refuse the termination.
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        var log = new BackstopLog();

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
            log.Terminate));

        // No report reached anyone, and the process still ended: the one thing §8 item 4 excuses,
        // next to the one thing it does not.
        log.Order.ShouldBe(["exit 4"]);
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
    public void A_conversion_that_fails_disarms_the_backstop_on_its_way_out()
    {
        // The other way out of the block the backstop is armed in, and the dangerous one. Items
        // 2 and 3 are the *expected* end of an over-deadline run: a checkpoint notices, the
        // pipeline unwinds, and the report names W8109 at exit 4 — item 4 exists only for the run
        // that cannot do that. A backstop still armed after a failure has already been reported
        // would call Environment.Exit on a process that had moved on: exit 4 over the exit 5 an
        // internal error owes FS-00 §10, and for a library host (FS-12 §9's M4 caller) a killed
        // process where a handled exception was returned. The success path above cannot catch it
        // — a disarm on the happy path only is still green there.
        AFailedRunLeavesNothingArmed(static () => ResourceLimitException.Timeout(Deadline), 4);
        AFailedRunLeavesNothingArmed(static () => new InvalidOperationException("a bug"), 5);
    }

    [Fact]
    public void A_backstop_whose_callback_is_already_in_flight_when_it_is_disarmed_does_not_run()
    {
        // The race the type's remarks and FS-12 §8's implementation note both put at the centre of
        // the design: the pipeline can finish unwinding in the same instant the grace expires, and
        // the interlocked exchange in Fire is what settles it. FakeTimeProvider cannot reach this
        // — its FakeTimer.Dispose marks the timer fired, so a disposed timer's callback is never
        // invoked and every assertion that advances a hand-driven clock past a disarm passes
        // whether the exchange is there or not. A real ITimer gives no such guarantee: Dispose
        // does not wait for a callback that has already begun, which is exactly the instant the
        // exchange exists for. This clock is that timer — one that hands the callback back and
        // does nothing when disposed.
        var time = new IndifferentTimerProvider();
        using ResourceGovernor governor = OutputFixtures.Governor(
            time,
            ResourceLimits.Defaults with { Timeout = Deadline });
        int fired = 0;

        // The control: this clock really does reach Fire, so the assertion below is about the
        // exchange and not about a callback that was never invoked.
        using (ConversionWatchdog.Arm(governor, () => fired++))
        {
            time.ExpireLast();
            fired.ShouldBe(1);
        }

        var disarmed = ConversionWatchdog.Arm(governor, () => fired++);
        disarmed.Dispose();

        time.ExpireLast();

        fired.ShouldBe(1, "a callback already in flight when the pipeline unwound must not run");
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

    [Fact]
    public void The_backstop_deletes_the_temp_outputs_before_it_writes_the_report()
    {
        // FS-12 §8 item 4 lists its steps in order — "deletes temp outputs (§10), writes the
        // compat report ..., and terminates the process with exit code 4" — and the order is the
        // requirement, not the sentence's convenience. The report is the step that can block: a
        // destination on a slow share, a stream with a filter behind it. Writing it first leaves a
        // truncated document on disk for the whole of that write, and if the operator kills the
        // process during it — which is what a hung conversion invites — the partial output
        // survives, the one outcome §10 forbids outright.
        //
        // A_stuck_conversion_loses_its_temp_files_gets_its_report_and_ends_with_exit_four checks
        // the directory once the whole run is over, so it holds just as happily when the deletion
        // came last. This observes the directory from *inside* the report callback, which is the
        // only moment the two steps can be told apart.
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<IReadOnlyList<string>> filesWhenReported = [];
        List<int> exits = [];

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(pageCount: 3),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                directory.FileNames().ShouldBe(["invoice.pdf.rendlio-partial"]);

                StuckPastTheGracePeriod(time);
                throw new OperationCanceledException();
            },
            _ => filesWhenReported.Add(directory.FileNames()),
            governor,
            exits.Add);

        // The first report is the backstop's; the second is the pipeline's as it finally unwinds,
        // past a termination that in production does not return. The backstop's is the one that
        // has to have found the directory already clean.
        filesWhenReported[0].ShouldBeEmpty("the temp outputs are deleted before the report is written");
        exits.ShouldBe([4]);
    }

    [Fact]
    public void A_temp_output_that_cannot_be_deleted_costs_the_backstop_neither_its_report_nor_its_exit()
    {
        // The other half of the pair An_unwritable_report_destination_does_not_keep_the_process_
        // alive covers. §8 item 4's implementation note says the report and the temp-file deletion
        // "are each isolated from the exit ... so a second failure must not be able to leave the
        // hung process alive" — and until now only the report half of that had a test. A deletion
        // that threw on the timer thread would have nobody above it to catch it: the process would
        // neither report nor exit, which is exactly the hang §8 item 4 exists to end.
        //
        // The refusal is a directory standing where the temp file was, because that is the one
        // refusal that is permanent and identical on every platform (see
        // OutputDirectory.PlantDirectory). Holding the file open is neither: POSIX unlink deletes
        // an open file, so a Windows sharing violation would simply not arise on the Linux leg.
        //
        // This test pays TransientLockRetry.DefaultTotalDelay of real Thread.Sleep — the schedule
        // §10 wraps every delete in, which a permanent refusal exhausts before failing. That is
        // the wait Backstop's comment calls out as landing on top of the grace period. No timing
        // claim is made about it here; the claim is only that the steps behind it still happen.
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        var log = new BackstopLog();

        string partial = PartialOutputScope.PartialPathFor(directory.PathTo("invoice.pdf"));

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(pageCount: 3),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));

                // The scope still owns this path and is about to be asked to delete it. It is now
                // a path no delete can succeed against.
                File.Delete(partial);
                Directory.CreateDirectory(partial);

                StuckPastTheGracePeriod(time);
                throw new OperationCanceledException();
            },
            log.Emit,
            governor,
            log.Terminate);

        // Both steps behind the refused deletion still happened, and in order.
        log.Order.ShouldBe(["report", "exit 4", "report"]);

        CompatibilityReport backstop = log.Reports[0];
        backstop.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        backstop.Result.ExitCode.ShouldBe(4);
        backstop.PageCount.ShouldBe(0);

        ReportWarning warning = backstop.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        warning.Message.ShouldBe("Conversion exceeded the 2-second timeout");

        outcome.ExitCode.ShouldBe(4);

        // What the refusal does cost, recorded rather than glossed: the path stays occupied. §10.3
        // promises no leftover, and against a permanent refusal the protocol cannot keep that
        // promise — §10.1's pre-write delete is what recovers on the next run. Whether the report
        // should name the condition is FS-12 OPEN-10 (b).
        Directory.Exists(partial).ShouldBeTrue();
    }

    [Fact]
    public void A_cancelled_run_keeps_its_W8111_and_is_not_re_reported_as_the_backstops_timeout()
    {
        // The disarm failure no exit code can catch. A cancelled run and the backstop both end at
        // exit 4, so a backstop left armed after a host cancellation is invisible to every
        // assertion about the code — while the *warning* flips from informational W8111 to error
        // W8109, telling an operator that the run they stopped themselves ran out of time instead.
        // FS-12 §8 item 2 and §9 are the two halves that must not be confused, and on this path
        // they differ in nothing else.
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<CompatibilityReport> reports = [];
        List<int> exits = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));

                // Cancelled well inside the deadline, so CancellationFault names the host and not
                // the clock: this really is a §9 cancellation and not a §8 timeout arriving as one.
                throw new OperationCanceledException();
            },
            reports.Add,
            governor,
            exits.Add);

        outcome.ExitCode.ShouldBe(4);
        exits.ShouldBeEmpty("the cancellation was reported cooperatively, so nothing terminated");
        directory.FileNames().ShouldBeEmpty();

        ReportWarning cancelled = reports.ShouldHaveSingleItem().Warnings.ShouldHaveSingleItem();
        cancelled.Code.ShouldBe(SecurityWarnings.Cancelled);
        cancelled.Severity.ShouldBe(WarningSeverity.Info);

        // Past the deadline and its grace period, on a clock the finished run no longer owns.
        time.Advance(Deadline + ConversionWatchdog.Grace + TimeSpan.FromHours(1));

        exits.ShouldBeEmpty("a cancelled run must not also be terminated by the backstop");
        ReportWarning still = reports.ShouldHaveSingleItem().Warnings.ShouldHaveSingleItem();
        still.Code.ShouldBe(SecurityWarnings.Cancelled, "and must not be re-reported as a timeout");
        still.Severity.ShouldBe(WarningSeverity.Info);
    }

    /// <summary>
    /// A clock whose timers ignore <see cref="IDisposable.Dispose"/>, standing in for the one
    /// property a real <see cref="ITimer"/> has and <c>FakeTimeProvider</c> does not: disposing a
    /// timer does not recall a callback that has already started. Time itself never moves here —
    /// the test invokes the callback directly, because "the callback is already running" is the
    /// state under test and no amount of advancing a clock produces it.
    /// </summary>
    private sealed class IndifferentTimerProvider : TimeProvider
    {
        private readonly List<(TimerCallback Callback, object? State)> _timers = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => 0;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _timers.Add((callback, state));
            return new IndifferentTimer();
        }

        /// <summary>
        /// Runs the most recently created timer's callback. The most recent one is the watchdog's:
        /// the governor creates its own §8 item 3 timer when it is constructed, which is before
        /// <see cref="ConversionWatchdog.Arm(ResourceGovernor, Action)"/> creates this one.
        /// </summary>
        internal void ExpireLast()
        {
            (TimerCallback callback, object? state) = _timers[^1];
            callback(state);
        }

        private sealed class IndifferentTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
                // A real timer's Dispose does not wait for a callback in flight either.
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// One ordered record of everything a composed backstop let the outside world see: each report
    /// emitted, and the process termination, in the sequence they happened.
    /// </summary>
    /// <remarks>
    /// <para>The order is load-bearing rather than cosmetic. A test that only inspected the reports
    /// could not tell the backstop's from the pipeline's, because they are the same report: both
    /// come from the same builder and the same envelope with the same terminal condition, so both
    /// read <c>resource-limit</c> / exit 4 / W8109. Asserting on <c>reports[0]</c> alone therefore
    /// passes just as happily when the backstop emitted nothing at all and the only report is the
    /// one the pipeline produced on its way out — which is precisely the failure being guarded
    /// against, and is worthless in production where a genuinely stuck thread never gets that
    /// far.</para>
    /// <para>Interleaving the termination fixes that: FS-12 §8 item 4 lists its steps in order, and
    /// a report that arrives after the exit is a report nobody receives.</para>
    /// </remarks>
    private sealed class BackstopLog
    {
        private readonly List<CompatibilityReport> _reports = [];
        private readonly List<string> _order = [];

        /// <summary>Reports emitted during the run, in emission order.</summary>
        internal List<CompatibilityReport> Reports => _reports;

        /// <summary>What became visible, in order: <c>"report"</c> and <c>"exit &lt;code&gt;"</c>.</summary>
        internal List<string> Order => _order;

        internal void Emit(CompatibilityReport report)
        {
            _reports.Add(report);
            _order.Add("report");
        }

        internal void Terminate(int exitCode) =>
            _order.Add(FormattableString.Invariant($"exit {exitCode}"));
    }

    /// <summary>
    /// Runs a conversion that fails the way <paramref name="failure"/> says, then lets the clock
    /// run far past the deadline and its grace period to see whether anything is still armed.
    /// </summary>
    /// <param name="failure">The exception the conversion body throws.</param>
    /// <param name="exitCode">The exit code that failure owes, which a stray backstop would replace.</param>
    private static void AFailedRunLeavesNothingArmed(Func<Exception> failure, int exitCode)
    {
        using var directory = new OutputDirectory();
        var time = new FakeTimeProvider();
        using ResourceGovernor governor = Governor(time);
        List<int> exits = [];
        List<CompatibilityReport> reports = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                // A temp file exists when the failure lands, so the scope the backstop would
                // reach into is the one it is armed for and not an empty one.
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                throw failure();
            },
            reports.Add,
            governor,
            exits.Add);

        outcome.ExitCode.ShouldBe(exitCode);
        exits.ShouldBeEmpty("the failure was reported cooperatively, so nothing terminated");
        directory.FileNames().ShouldBeEmpty();
        reports.Count.ShouldBe(1);

        // Well past the deadline plus the grace period, on a clock the conversion no longer owns.
        time.Advance(Deadline + ConversionWatchdog.Grace + TimeSpan.FromHours(1));

        exits.ShouldBeEmpty("a run that already reported its failure must not also be terminated");
        reports.Count.ShouldBe(1, "and must not have a second report written over the first");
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
