using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The parts of the §10 primitive's published contract that its behavioural tests do not reach:
/// the argument checks, the state guards on the third mutator, idempotent disposal, the empty
/// run, and the one place FS-12 leaves undecided (OPEN-8). These are the promises the XML docs
/// make to FS-10's convert path, so they are asserted rather than assumed.
/// </summary>
public sealed class OutputContractTests
{
    [Fact]
    public void A_committed_scope_refuses_a_buffered_document_too()
    {
        // Write and CommitAll are covered elsewhere; WriteBuffered is the third mutator behind
        // the same guard, and §10.5's stdout document is the one an over-eager host is most
        // likely to hand over late.
        using var directory = new OutputDirectory();
        using var destination = new MemoryStream();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
        scope.CommitAll();

        Should.Throw<InvalidOperationException>(
            () => scope.WriteBuffered(destination, OutputFixtures.Document("%PDF")));
        destination.Length.ShouldBe(0);
    }

    [Fact]
    public void A_disposed_scope_refuses_a_buffered_document_too()
    {
        using var destination = new MemoryStream();
        using var scope = new PartialOutputScope();
        scope.Dispose();

        Should.Throw<ObjectDisposedException>(
            () => scope.WriteBuffered(destination, OutputFixtures.Document("%PDF")));
        destination.Length.ShouldBe(0);
    }

    [Fact]
    public void Disposing_an_uncommitted_scope_twice_is_safe()
    {
        // §10.3's cleanup runs from a top-level finally, and a host that also wraps the scope in
        // a using would dispose it twice. The second pass must not throw over the exception the
        // run is already unwinding.
        using var directory = new OutputDirectory();
        var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));

        scope.Dispose();
        Should.NotThrow(scope.Dispose);

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Every_writer_checks_its_arguments()
    {
        using var directory = new OutputDirectory();
        using var destination = new MemoryStream();
        using var scope = new PartialOutputScope();

        Should.Throw<ArgumentNullException>(() => PartialOutputScope.PartialPathFor(null!));
        Should.Throw<ArgumentNullException>(() => scope.Write(directory.PathTo("invoice.pdf"), null!));
        Should.Throw<ArgumentNullException>(() => scope.WriteBuffered(null!, OutputFixtures.Document("%PDF")));
        Should.Throw<ArgumentNullException>(() => scope.WriteBuffered(destination, null!));

        // Nothing was half-registered by a refused call: the scope is still empty, so disposal
        // has nothing to clean up and the directory stayed untouched.
        scope.FinalPaths.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_report_writer_checks_its_arguments()
    {
        using var directory = new OutputDirectory();
        CompatibilityReport report = OutputFixtures.Builder().Build(OutputFixtures.Envelope());

        Should.Throw<ArgumentNullException>(
            () => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), null!));

        // The report path is an output path like any other, so §10.1's reserved suffix binds it
        // too — otherwise a --report target could be some document's leftover.
        Should.Throw<ArgumentException>(() => OutputProtocol.WriteReportFile(
            directory.PathTo("report.json" + PartialOutputScope.PartialSuffix),
            report));

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_run_that_writes_no_document_still_commits_and_still_reports()
    {
        // FS-10's report-only modes produce no document at all. An empty scope must commit
        // rather than refuse, and §10.4's report is due either way.
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            static _ => OutputFixtures.Envelope(),
            report => emitted = report);

        outcome.Status.ShouldBe(ReportStatus.Success);
        outcome.ExitCode.ShouldBe(0);
        outcome.Outputs.ShouldBeEmpty();
        outcome.Failure.ShouldBeNull();
        emitted.ShouldNotBeNull();
    }

    [Fact]
    public void A_failed_promotion_does_not_restore_the_output_it_had_already_overwritten()
    {
        // FS-12 OPEN-8, pinned so that deciding it is a deliberate change to this assertion
        // rather than a silent drift. The rollback deletes what it promoted, which leaves the
        // destination without the *previous* run's output: the overwrite already destroyed it
        // and no second temp copy was kept. "Deleted, and the report says why" is the current
        // contract; restoring the previous output is the alternative OPEN-8 weighs.
        using var directory = new OutputDirectory();
        directory.Plant("invoice-1.png", "the previous run's page 1");

        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));
            File.Delete(directory.PathTo("invoice-2.png" + PartialOutputScope.PartialSuffix));

            Should.Throw<FileNotFoundException>(scope.CommitAll);
        }

        directory.FileNames().ShouldBeEmpty();
    }
}
