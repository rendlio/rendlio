using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §9: the token flows from the entry point into the governor, a checkpoint observes it,
/// and the run ends as informational W8111 with <c>result.status = "resource-limit"</c> and
/// exit 4 — temp files deleted like any other abort (§10).
/// </summary>
public sealed class HostCancellationTests
{
    [Fact]
    public void A_fresh_cancellation_has_not_been_asked_to_stop()
    {
        using var cancellation = new HostCancellation();

        cancellation.IsCancellationRequested.ShouldBeFalse();
        cancellation.Token.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public void Asking_it_to_stop_trips_the_token_and_stays_tripped()
    {
        using var cancellation = new HostCancellation();

        cancellation.Cancel();
        cancellation.Cancel();

        cancellation.IsCancellationRequested.ShouldBeTrue();
        cancellation.Token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void The_token_is_still_readable_after_the_run_has_been_cleaned_up()
    {
        // A stage still winding down, or a governor being disposed, reads the token after the
        // entry point has let go of it. A token read from a disposed source throws, so the token
        // is captured up front rather than fetched on demand.
        var cancellation = new HostCancellation();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        cancellation.Dispose();

        token.IsCancellationRequested.ShouldBeTrue();
        Should.Throw<OperationCanceledException>(token.ThrowIfCancellationRequested);
    }

    [Fact]
    public void An_interrupt_that_arrives_after_the_run_is_over_is_not_an_unhandled_exception()
    {
        // The window is small and cannot be closed: the handler may already be running when the
        // entry point disposes. Throwing out of a console handler would be an unhandled exception
        // on a runtime thread, which is a worse ending than an interrupt with nothing to stop.
        var cancellation = new HostCancellation();
        cancellation.Dispose();

        Should.NotThrow(cancellation.Cancel);
        Should.NotThrow(cancellation.Dispose);
    }

    [Fact]
    public void An_installed_signal_source_trips_the_token()
    {
        var source = new FakeSignalSource();
        using var cancellation = HostCancellation.ForInterrupt(source.Install);

        source.Request.ShouldNotBeNull();
        cancellation.IsCancellationRequested.ShouldBeFalse();

        // What the console bridge does when the interrupt key is pressed.
        source.Request();

        cancellation.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void Disposing_uninstalls_the_signal_source()
    {
        // A handler left installed on Console outlives the conversion and would trip the token of
        // a run that has nothing to do with the key that was pressed.
        var source = new FakeSignalSource();
        var cancellation = HostCancellation.ForInterrupt(source.Install);

        source.Uninstalled.ShouldBeFalse();
        cancellation.Dispose();

        source.Uninstalled.ShouldBeTrue();
    }

    [Fact]
    public void Disposing_twice_uninstalls_the_signal_source_once()
    {
        // ForInterrupt takes an arbitrary installer and owns the IDisposable it hands back, so the
        // uninstaller belongs to the host rather than to this type and nothing here can assume it
        // tolerates a second call. An_interrupt_that_arrives_after_the_run_is_over asks only that
        // the second Dispose not throw; this asks what it did, which is the part a guard removed
        // as redundant would silently change.
        var source = new FakeSignalSource();
        var cancellation = HostCancellation.ForInterrupt(source.Install);

        cancellation.Dispose();
        cancellation.Dispose();

        source.Uninstalls.ShouldBe(1);
    }

    [Fact]
    public void An_installer_is_required_when_one_is_asked_for()
    {
        Should.Throw<ArgumentNullException>(() => HostCancellation.ForInterrupt(null!));
    }

    [Fact]
    public void The_console_entry_point_produces_a_usable_cancellation()
    {
        // The interrupt itself cannot be raised from inside the process, so what is left to assert
        // here is that the wiring produces the same object the other tests exercise — the handler's
        // own two lines are covered through ForInterrupt.
        using var cancellation = HostCancellation.ForConsoleInterrupt();

        cancellation.IsCancellationRequested.ShouldBeFalse();
        cancellation.Cancel();
        cancellation.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void A_governor_reads_it_as_the_host_token_and_a_checkpoint_stops_the_run()
    {
        // The whole of §9's first sentence: entry point → governor → every stage's checkpoint.
        using var cancellation = new HostCancellation();
        using ResourceGovernor governor = OutputFixtures.Governor(token: cancellation.Token);

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => governor.Checkpoint(PipelineStage.Layout));
        governor.Token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void A_cancelled_run_is_W8111_at_exit_four_with_its_temp_files_deleted()
    {
        // §9's second sentence, end to end from the entry point: the abort protocol of §10 runs,
        // the report is informational W8111, the verdict is resource-limit, and nothing is left
        // on disk — not the document, not the .rendlio-partial.
        using var directory = new OutputDirectory();
        using var cancellation = new HostCancellation();
        using ResourceGovernor governor = OutputFixtures.Governor(token: cancellation.Token);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                directory.FileNames().ShouldBe(["invoice.pdf.rendlio-partial"]);

                // The entry point's Ctrl-C, observed at the layout stage's next checkpoint.
                cancellation.Cancel();
                governor.Checkpoint(PipelineStage.Layout);

                throw new InvalidOperationException("the checkpoint above should have ended the run");
            },
            static _ => { },
            governor);

        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);
        outcome.Failure.ShouldBeOfType<OperationCanceledException>();
        outcome.Outputs.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.Cancelled);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Conversion cancelled by host request");
    }

    /// <summary>
    /// A signal source standing in for the console's interrupt: it keeps the action that requests
    /// cancellation, so a test can raise the signal, and counts how many times its removal handle
    /// was disposed.
    /// </summary>
    private sealed class FakeSignalSource
    {
        internal Action? Request { get; private set; }

        internal bool Uninstalled => Uninstalls > 0;

        internal int Uninstalls { get; private set; }

        internal IDisposable Install(Action request)
        {
            Request = request;
            return new Removal(() => Uninstalls++);
        }

        private sealed class Removal(Action onDispose) : IDisposable
        {
            public void Dispose() => onDispose();
        }
    }
}
