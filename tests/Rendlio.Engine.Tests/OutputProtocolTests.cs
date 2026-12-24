using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §10 items 3 and 4: the single top-level handler that deletes every temp file on any
/// failure and still produces the compat report — <c>result.status = "resource-limit"</c>,
/// <c>result.exitCode = 4</c>, and the W8xxx naming the limit.
/// </summary>
public sealed class OutputProtocolTests
{
    [Fact]
    public void A_successful_run_promotes_its_outputs_and_reports_success()
    {
        using var directory = new OutputDirectory();
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                return OutputFixtures.Envelope(pageCount: 7);
            },
            report => emitted = report);

        outcome.Status.ShouldBe(ReportStatus.Success);
        outcome.ExitCode.ShouldBe(0);
        outcome.Failure.ShouldBeNull();
        outcome.Outputs.ShouldBe([directory.PathTo("invoice.pdf")]);
        outcome.Report.PageCount.ShouldBe(7);
        emitted.ShouldBeSameAs(outcome.Report);
        directory.FileNames().ShouldBe(["invoice.pdf"]);
    }

    [Fact]
    public void The_body_may_not_commit_the_scope_itself()
    {
        // Promoting the set is the protocol's job — that is what makes multi-document output
        // all-or-nothing. A body that commits early is a bug, and it surfaces as exit 5.
        using var directory = new OutputDirectory();

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                scope.CommitAll();
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { });

        outcome.Status.ShouldBe(ReportStatus.Error);
        outcome.ExitCode.ShouldBe(5);
        outcome.Failure.ShouldBeOfType<InvalidOperationException>();
    }

    [Fact]
    public void A_resource_limit_deletes_the_outputs_and_still_writes_the_report()
    {
        using var directory = new OutputDirectory();
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
                throw new ResourceLimitException(LimitKind.Memory, 1_048_576L);
            },
            report => emitted = report);

        // §10.4, verbatim.
        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);
        outcome.Report.Result.ExitCode.ShouldBe(4);
        outcome.Outputs.ShouldBeEmpty();
        outcome.Report.PageCount.ShouldBe(0);

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("Memory use exceeded the 1048576-byte cap");

        emitted.ShouldNotBeNull();
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_defined_error_is_carried_out_rather_than_downgraded()
    {
        // FS-00 §10: a resource limit is never swallowed. It becomes the report's verdict and
        // it stays available to the host for the stderr summary of FS-10 §6.
        var limit = new ResourceLimitException(LimitKind.UsedRangeCells, 60_000_000L, 50_000_000L);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => throw limit,
            static _ => { });

        outcome.Failure.ShouldBeSameAs(limit);
        outcome.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        outcome.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void Structural_hostility_reports_invalid_input_and_exit_three()
    {
        // FS-12 §5's other half: not a tunable quantity, so exit 3 — and the protocol must not
        // flatten the two refusals into one code.
        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => throw InvalidContainerException.Security(SecurityWarnings.DuplicatePartName, "xl/styles.xml"),
            static _ => { });

        outcome.Status.ShouldBe(ReportStatus.InvalidInput);
        outcome.ExitCode.ShouldBe(3);
        outcome.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.DuplicatePartName);
    }

    [Fact]
    public void Cancellation_reports_W8111_as_information_and_still_exits_four()
    {
        // FS-12 §9: informational W8111, status resource-limit, temp files deleted.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = OutputFixtures.Governor();

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw new OperationCanceledException();
            },
            static _ => { },
            governor);

        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.Cancelled);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Conversion cancelled by host request");
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Cancellation_with_no_governor_is_reported_as_cancellation()
    {
        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => throw new OperationCanceledException(),
            static _ => { });

        outcome.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.Cancelled);
        outcome.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void Cancellation_past_the_deadline_is_reported_as_the_timeout_that_caused_it()
    {
        // FS-12 §8 item 3 cancels the governor's token at the deadline, so code between
        // checkpoints unwinds as a cancellation whose real cause is the timeout. Reporting that
        // as W8111 would contradict §8 item 2. A zero timeout puts the deadline in the past
        // without waiting for one.
        using ResourceGovernor governor =
            OutputFixtures.Governor(ResourceLimits.Defaults with { Timeout = TimeSpan.Zero });

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => throw new OperationCanceledException(),
            static _ => { },
            governor);

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        outcome.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void The_outcome_publishes_the_code_the_failure_was_classified_as()
    {
        // The one thing about a failed run a host cannot re-derive. FS-12 §5's two refusals arrive
        // as an exception carrying its own fault, but §8's deadline and §9's cancellation arrive
        // as the same OperationCanceledException and are told apart here and nowhere else — so a
        // host reading the exception type gets a limit's remedy for a Ctrl-C, or W8111's for a
        // deadline.
        Cause(static _ => OutputFixtures.Envelope()).ShouldBeNull(
            "a successful run failed at nothing, so there is no code to name.");

        Cause(static _ => throw new InvalidOperationException("a bug in a stage")).ShouldBeNull(
            "FS-12 §10.3's internal error is the row that carries no W-code of its own, and a "
            + "code invented for it would be one FS-09 §6 does not define.");

        Cause(static _ => throw new ResourceLimitException(LimitKind.Memory, 1L))
            .ShouldBe(SecurityWarnings.MemoryCapExceeded);

        Cause(static _ => throw InvalidContainerException.Security(
            SecurityWarnings.DuplicatePartName,
            "xl/styles.xml")).ShouldBe(SecurityWarnings.DuplicatePartName);

        Cause(static _ => throw new OperationCanceledException()).ShouldBe(
            SecurityWarnings.Cancelled,
            "with no governor there is no deadline it could have been, so §9's host request is "
            + "the only cause left.");

        using ResourceGovernor expired =
            OutputFixtures.Governor(ResourceLimits.Defaults with { Timeout = TimeSpan.Zero });

        Cause(static _ => throw new OperationCanceledException(), expired).ShouldBe(
            SecurityWarnings.TimeoutExceeded,
            "the same exception past the deadline is §8's timeout, and the outcome has to publish "
            + "the code the report was given rather than the one the type suggests.");
    }

    /// <summary>The code one run's failure was classified as, or null when it had none.</summary>
    private static string? Cause(
        Func<PartialOutputScope, ReportEnvelope> body,
        ResourceGovernor? governor = null) =>
        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            body,
            static _ => { },
            governor).FailureCode;

    [Fact]
    public void The_timeout_fault_is_the_governors_own_and_not_a_second_spelling()
    {
        // W8109's seconds argument now has exactly one spelling —
        // ResourceLimitException.Timeout, which is also what ResourceGovernor.Checkpoint throws.
        // A zero timeout could not prove the protocol uses it: every plausible format string
        // renders zero as "0", so an assertion at zero holds for "0.###", "0.##", "F0" and a
        // bare ToString() alike. 62.5 ms separates them, and the deadline is put behind us by
        // waiting for it rather than by faking a clock.
        var timeout = TimeSpan.FromMilliseconds(62.5);
        using ResourceGovernor governor =
            OutputFixtures.Governor(ResourceLimits.Defaults with { Timeout = timeout });

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                while (governor.Elapsed < timeout)
                {
                    Thread.Sleep(1);
                }

                throw new OperationCanceledException();
            },
            static _ => { },
            governor);

        GuardFault governors = ResourceLimitException.Timeout(timeout).Fault;
        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(governors.Code);
        warning.Severity.ShouldBe(governors.Severity);
        warning.Message.ShouldBe(SecurityWarnings.Messages.Format(governors.Code, governors.MessageArgs));
        warning.Message.ShouldBe("Conversion exceeded the 0.063-second timeout");
        outcome.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void A_builder_that_cannot_spell_the_code_still_gets_its_report()
    {
        // §10.4 is unconditional. Before this, ReportBuilder.Warn's ArgumentException escaped
        // Run before the report was built: the caller got an exception and an empty destination,
        // which is precisely the outcome §10.4 exists to prevent. Now the report is written
        // first and the host's table defect is raised after it.
        using var directory = new OutputDirectory();
        string reportPath = directory.PathTo("report.json");
        var blind = new ReportBuilder(WarningMessageTable.Empty);

        ArgumentException gap = Should.Throw<ArgumentException>(() => _ = OutputProtocol.Run(
            blind,
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw new ResourceLimitException(LimitKind.Memory, 1_048_576L);
            },
            report => OutputProtocol.WriteReportFile(reportPath, report)));

        gap.Message.ShouldContain(SecurityWarnings.MemoryCapExceeded);

        // The verdict and the exit code come from the envelope's terminal condition, not from the
        // warning, so the report on disk is still the one §10.4 asks for — minus the entry, whose
        // absence is loud rather than silent. The documents are still deleted (§10.3).
        directory.FileNames().ShouldBe(["report.json"]);
        string json = directory.Read("report.json");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldNotContain(SecurityWarnings.MemoryCapExceeded);
    }

    [Fact]
    public void A_template_that_disagrees_with_the_faults_arguments_still_gets_its_report()
    {
        // The other half of the same hole: the code is known but the two modules' templates
        // disagree about its arity, so Warn throws FormatException instead of ArgumentException.
        // Same rule — report first, defect second.
        using var directory = new OutputDirectory();
        string reportPath = directory.PathTo("report.json");
        var arityless = WarningMessageTable.Create(
            [new WarningMessageDefinition(SecurityWarnings.MemoryCapExceeded, "no placeholders here")]);

        Should.Throw<FormatException>(() => _ = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => throw new InvalidContainerException(SecurityWarnings.MemoryCapExceeded, arityless),
            report => OutputProtocol.WriteReportFile(reportPath, report)));

        directory.FileNames().ShouldBe(["report.json"]);
        directory.Read("report.json").ShouldContain("\"status\": \"invalid-input\"");
    }

    [Fact]
    public void An_internal_error_deletes_the_outputs_reports_exit_five_and_keeps_the_exception()
    {
        // FS-00 §10: a bug is exit 5 and is never silently swallowed. §10.3 names internal
        // error alongside limit and cancellation, so the cleanup applies just the same.
        using var directory = new OutputDirectory();
        var bug = new InvalidCastException("the emitter handed back the wrong op");

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw bug;
            },
            static _ => { });

        outcome.Status.ShouldBe(ReportStatus.Error);
        outcome.ExitCode.ShouldBe(5);
        outcome.Failure.ShouldBeSameAs(bug);
        outcome.Report.Warnings.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void The_loser_of_two_runs_writing_one_output_is_refused_and_told_why(int pages)
    {
        // The second run deletes the first one's temp files as leftovers (§10.1) and writes its own;
        // the first then renames those, and the second finds nothing to rename. That was exit 5,
        // "this is a bug". One of the two finishes, and the document is whole either way.
        using var directory = new OutputDirectory();
        ConversionOutcome? second = null;

        ConversionOutcome first = Run("first", between: () => second = Run("second", between: null));

        // The runs are nested, so the inner one, which began last, ends first and wins.
        second.ShouldNotBeNull().ExitCode.ShouldBe(0);
        first.ExitCode.ShouldBe(3);
        first.Outputs.ShouldBeEmpty();
        first.Report.Result.ExitCode.ShouldBe(3);
        OutputNotWritableException refusal = first.Failure.ShouldBeOfType<OutputNotWritableException>();
        refusal.Path.ShouldBe(directory.PathTo("page-1.png"));
        refusal.Message.ShouldContain("Another run is writing the same output");
        refusal.Remedy.ShouldEndWith("This run put no document in place.");

        directory.FileNames().Count.ShouldBe(pages);
        directory.Read("page-1.png").ShouldBe("second 1");

        ConversionOutcome Run(string name, Action? between) =>
            OutputProtocol.Run(
                OutputFixtures.Builder(),
                OutputFixtures.Envelope(),
                scope =>
                {
                    for (int page = 1; page <= pages; page++)
                    {
                        scope.Write(directory.PathTo($"page-{page}.png"), OutputFixtures.Document($"{name} {page}"));
                    }

                    between?.Invoke();
                    return OutputFixtures.Envelope(pageCount: pages);
                },
                static _ => { });
    }

    [Fact]
    public void A_file_missing_while_a_document_is_written_is_still_a_bug()
    {
        using var directory = new OutputDirectory();

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(
                    directory.PathTo("invoice.pdf"),
                    _ => File.ReadAllBytes(directory.PathTo("a-file-of-the-engine")));
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { });

        outcome.ExitCode.ShouldBe(5);
        outcome.Failure.ShouldBeOfType<FileNotFoundException>();
    }

    [Fact]
    public void A_failing_promotion_is_a_failed_run_with_no_outputs()
    {
        using var directory = new OutputDirectory();

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                File.Delete(directory.PathTo("invoice.pdf.rendlio-partial"));
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { });

        outcome.ExitCode.ShouldBe(3);
        outcome.Outputs.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_report_is_emitted_exactly_once_whatever_the_outcome()
    {
        int emits = 0;

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            static _ => OutputFixtures.Envelope(),
            _ => emits++);
        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            static _ => throw new ResourceLimitException(LimitKind.Timeout, "300"),
            _ => emits++);

        emits.ShouldBe(2);
    }

    [Fact]
    public void A_failure_emitting_the_report_propagates_rather_than_becoming_the_runs_verdict()
    {
        // Run's remarks name this as one of the only two things that leave by exception instead
        // of on the outcome: by the time emitReport is called the documents are promoted, so
        // there is no second report to fall back on and no verdict left to return. Pinned
        // because the alternative — folding the emit failure into ConversionOutcome.Failure —
        // would hand FS-10 a run it could read as complete whose report nobody ever received.
        using var directory = new OutputDirectory();
        IOException unwritable = new("the report destination went away");

        IOException thrown = Should.Throw<IOException>(() => OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                return OutputFixtures.Envelope(pageCount: 1);
            },
            _ => throw unwritable));

        thrown.ShouldBeSameAs(unwritable);

        // §10.2 had already happened and §10.3 still held: the output is whole, and the scope
        // was disposed before emitReport ran, so no temp file survives the exception either.
        directory.FileNames().ShouldBe(["invoice.pdf"]);
        directory.Read("invoice.pdf").ShouldBe("%PDF-1.7");
    }

    [Fact]
    public void A_failure_emitting_the_report_of_a_failed_run_still_leaves_nothing_behind()
    {
        // The same propagation on the failure path, and the part of it §10.3 cares about: the
        // temp files are deleted by the scope's disposal *before* emitReport is reached, so an
        // emit that throws cannot strand a truncated document. The ResourceLimitException does
        // not come back — it cannot, because the report that would have carried its verdict is
        // the thing that failed — so a host sees the emit failure over an empty destination.
        using var directory = new OutputDirectory();

        Should.Throw<UnauthorizedAccessException>(() => OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw new ResourceLimitException(LimitKind.Memory, 1_048_576L);
            },
            static _ => throw new UnauthorizedAccessException("the report directory is read-only")));

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Every_required_argument_is_checked()
    {
        ReportBuilder builder = OutputFixtures.Builder();
        ReportEnvelope envelope = OutputFixtures.Envelope();

        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.Run(null!, envelope, _ => envelope, static _ => { }));
        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.Run(builder, null!, _ => envelope, static _ => { }));
        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.Run(builder, envelope, null!, static _ => { }));
        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.Run(builder, envelope, _ => envelope, null!));

        // The internal overload's own argument: FS-12 §8 item 4's termination. A backstop armed
        // with no way to end the process is a backstop that cannot do the one thing it exists for,
        // and only a test ever supplies this — so nothing else would catch a null reaching it.
        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.Run(builder, envelope, _ => envelope, static _ => { }, null, null!));
    }

    [Fact]
    public void The_report_file_is_written_temp_then_renamed()
    {
        // §10.4: "itself written temp-then-rename", so no reader ever sees half a report.
        using var directory = new OutputDirectory();
        CompatibilityReport report = OutputFixtures.Builder().Build(OutputFixtures.Envelope(pageCount: 3));

        OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report);

        directory.FileNames().ShouldBe(["report.json"]);
        directory.Read("report.json").ShouldBe(CompatibilityReportSerializer.ToJson(report));

        // The canonical form of FS-09 §2 is UTF-8 without a BOM, and File.ReadAllText would
        // strip one silently — so the first bytes are checked as bytes.
        byte[] written = File.ReadAllBytes(directory.PathTo("report.json"));
        written.Take(3).ShouldBe<byte>([(byte)'{', (byte)'\n', (byte)' ']);
        written.ShouldBe(OutputFixtures.Utf8.GetBytes(CompatibilityReportSerializer.ToJson(report)));
    }

    [Fact]
    public void The_report_file_replaces_a_leftover_from_a_crashed_prior_run()
    {
        using var directory = new OutputDirectory();
        directory.Plant("report.json.rendlio-partial", "{\"half\":");
        CompatibilityReport report = OutputFixtures.Builder().Build(OutputFixtures.Envelope());

        OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report);

        directory.FileNames().ShouldBe(["report.json"]);
        directory.Read("report.json").ShouldBe(CompatibilityReportSerializer.ToJson(report));
    }

    [Fact]
    public void A_failing_report_file_write_leaves_no_partial_report_behind()
    {
        using var directory = new OutputDirectory();
        CompatibilityReport report = OutputFixtures.Builder().Build(OutputFixtures.Envelope());

        Should.Throw<Exception>(() => OutputProtocol.WriteReportFile(
            Path.Combine(directory.FullPath, "no-such-directory", "report.json"),
            report));

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_report_that_cannot_replace_its_destination_leaves_no_partial_report_behind()
    {
        // The other half of WriteReportFile's failure surface: the temp write succeeds and the
        // *promotion* fails. A directory standing where the report belongs provokes that on
        // every platform, and it is the case the method's UnauthorizedAccessException row
        // documents. The exception's exact type is only loosely checked, because which of the
        // two documented types a refused rename raises is the platform's choice; what is
        // asserted firmly is §10.3 — the temp report is gone and nothing was written into the
        // destination.
        using var directory = new OutputDirectory();
        Directory.CreateDirectory(directory.PathTo("report.json"));
        CompatibilityReport report = OutputFixtures.Builder().Build(OutputFixtures.Envelope());

        Exception thrown = Should.Throw<Exception>(
            () => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report));

        (thrown is IOException or UnauthorizedAccessException).ShouldBeTrue(
            $"WriteReportFile documents IOException and UnauthorizedAccessException; got {thrown.GetType().Name}.");

        // FileNames() lists files only, so an empty result is the claim that no
        // '.rendlio-partial' leftover survived the failure — the directory itself is still there.
        directory.FileNames().ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(directory.PathTo("report.json")).ShouldBeEmpty();
    }

    [Fact]
    public void A_resource_limit_report_written_to_file_names_the_limit()
    {
        // The whole of §10.4 in one pass: the run fails, the documents vanish, and the report
        // on disk says resource-limit / 4 / W8110.
        using var directory = new OutputDirectory();
        string reportPath = directory.PathTo("report.json");

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw new ResourceLimitException(LimitKind.Memory, 1_048_576L);
            },
            report => OutputProtocol.WriteReportFile(reportPath, report));

        directory.FileNames().ShouldBe(["report.json"]);
        string json = directory.Read("report.json");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldContain("\"code\": \"W8110\"");
        json.ShouldContain("Memory use exceeded the 1048576-byte cap");
        outcome.ExitCode.ShouldBe(4);
    }
}
