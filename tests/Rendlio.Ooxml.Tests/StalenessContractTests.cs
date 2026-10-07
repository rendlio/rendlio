using System.Globalization;
using Rendlio.Model;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two halves of FS-11 §2.3 that no committed fixture can carry: a calc chain whose bytes are
/// not XML, and the governor the chain walk runs under.
/// </summary>
/// <remarks>
/// A fixture directory under <c>spec/fixtures/REC/</c> is an oracle for a file a producer could
/// write, and it carries an Excel verdict for exactly that reason. Neither case here is such a
/// file — one is markup no writer emits, the other is a run state rather than a workbook — so both
/// are synthesized, through <see cref="ValueFixtures.ChainPackage"/> so that the sheet, the three
/// formula cells and the <c>@sheetId</c> the check keys on stay the committed variants'.
/// </remarks>
public sealed class StalenessContractTests
{
    /// <summary>
    /// A chain part that stops being XML partway through: one well-formed entry naming a real
    /// formula cell, then a start tag the document never closes. The entry has to be a real one —
    /// an entry outside set B is an inconsistency the walk answers immediately, and it would return
    /// before ever reading the malformed markup.
    /// </summary>
    private static readonly string MalformedChain = Entry("A1") + "<notClosed>";

    /// <summary>The three entries that name every formula cell of the fixture's sheet.</summary>
    private static readonly string ConsistentChain = Entry("A1") + Entry("A2") + Entry("A3");

    [Fact]
    public void A_malformed_calc_chain_skips_the_check_rather_than_calling_it_clean()
    {
        // §2.3 has no rule for a chain that cannot be read. The nearest one it does give — "if
        // calcChain.xml is absent the check is skipped (absence alone is not an inconsistency)" —
        // is also the conservative direction: an unreadable housekeeping part is not evidence that
        // the cached values are stale. What must not happen is the third answer, "checked and
        // clean", which is a claim about a part nothing ever parsed.
        WorksheetRunResult run = Run(MalformedChain);

        // The optional-part path fired, so the check really did have nothing to read.
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeTrue();

        StalenessCheck check = run.Staleness.ShouldNotBeNull();
        check.CalcChainChecked.ShouldBeFalse();
        check.CalcChainInconsistent.ShouldBeFalse();
        check.Stale.ShouldBeFalse();

        // Skipped, not stale: no W6002 and no occurrence. This is the assertion that separates a
        // skipped check from a clean one — `Stale` alone cannot, which is why the result carries
        // the flag at all.
        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBeFalse();
        run.HasFeature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_calc_chain_still_reports_the_formulas_it_found()
    {
        // FS-01 §2.2 gives `calcChain` no fidelity impact, and a malformed one must not acquire
        // any: the sheet's three formula cells all carry their cached values, so §2.2 has nothing
        // to say and §2.6's block is the same one the readable variants produce. W1005 is a
        // warning about a part, not about a value.
        WorksheetRunResult run = Run(MalformedChain);

        run.Formulas.ShouldBe(new FormulaReport(3, 0, RecalcMode.Off, null));
        run.Has(RecalcWarnings.MissingCachedResult).ShouldBeFalse();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_chain_walk_stops_when_the_host_cancels()
    {
        // FS-12 §6: the chain is a part whose length a hostile file controls, so the walk
        // checkpoints against the governor rather than only against its XML guards, and §9 makes a
        // host cancellation an OperationCanceledException — which is what Detect documents.
        //
        // The governor is cancelled before the call and is NOT the one the package was opened
        // with, which keeps the throw attributable to the walk's own checkpoint: the chain is three
        // entries, far short of ResourceGovernor.XmlNodeCheckpointInterval, so the guarded reader's
        // per-node checkpoint cannot be the one that fires.
        using var cancellation = new CancellationTokenSource();
        using var cancelled = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => Detect(ConsistentChain, cancelled));
    }

    [Fact]
    public void An_uncancelled_governor_reaches_a_verdict_on_the_same_workbook()
    {
        // The control for the test above: the identical call returns when nothing cancelled it, so
        // what that one pins is the checkpoint and not some other reason Detect cannot run. The
        // chain names all three formula cells, so the verdict is "checked and consistent" — which
        // also proves the entries really are in set B and the walk ran to the end.
        using ResourceGovernor live = GuardedRun.Governor();

        StalenessCheck check = Detect(ConsistentChain, live);

        check.CalcChainChecked.ShouldBeTrue();
        check.CalcChainInconsistent.ShouldBeFalse();
        check.Stale.ShouldBeFalse();
    }

    /// <summary>
    /// Runs §2.3 alone, against a governor of the caller's choosing.
    /// </summary>
    /// <remarks>
    /// The model comes from a full <see cref="WorksheetRun"/> because set B is the <em>parsed</em>
    /// formula cells: <see cref="WorkbookReader"/> alone returns sheets with no rows, and against
    /// an empty B the first chain entry is already an inconsistency — the walk would answer and
    /// return before reaching the checkpoint these tests are about. The package is then reopened,
    /// so the governor under test is only ever the one the chain walk uses.
    /// </remarks>
    /// <param name="chain">The chain part's children.</param>
    /// <param name="governor">The governor to run §2.3 against.</param>
    /// <returns>What the check found.</returns>
    private static StalenessCheck Detect(string chain, ResourceGovernor governor)
    {
        byte[] container = ValueFixtures.ChainPackage(chain);
        WorkbookModel workbook = WorksheetRun.Build(container).Workbook.ShouldNotBeNull();

        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor opening = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, opening);

        var report = new ReportBuilder(GuardedRun.Messages);
        return Staleness.Detect(package, OpcPartGraph.Build(package, opening, report), governor, report, workbook);
    }

    /// <summary>
    /// One chain entry naming a cell on the fixture's own sheet. <c>@i</c> comes from the constant
    /// rather than a literal, because §2.3 keys on <c>(sheetId, ref)</c> and the fixture's sheet
    /// declares <c>sheetId="7"</c> — writing the id by hand is how an entry silently becomes the
    /// foreign-sheet case and answers "inconsistent" before reaching what the test is about.
    /// </summary>
    private static string Entry(string reference) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c r="{reference}" i="{ValueFixtures.StaleSheetId}"/>""");

    private static WorksheetRunResult Run(string chain) =>
        WorksheetRun.Build(ValueFixtures.ChainPackage(chain));
}
