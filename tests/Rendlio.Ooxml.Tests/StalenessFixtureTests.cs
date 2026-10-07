using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/REC/stale-fullcalc</c> and <c>spec/fixtures/REC/stale-calcchain</c> —
/// FS-11 §2.3's two conditions, each isolated so the single W6002 can be attributed to one of
/// them, plus the two controls that make "inconsistent" mean something.
/// </summary>
public sealed class StalenessFixtureTests
{
    [Fact]
    public void FullCalcOnLoad_alone_raises_one_informational_W6002()
    {
        // §2.3 condition 1. The fixture has no calc chain at all and no missing cached value, so
        // the flag is the only thing that can produce the warning.
        WorksheetRunResult run = FullCalc();

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        ReportWarning warning = run.Warning(RecalcWarnings.ValuesMayBeStale);
        warning.Severity.ShouldBe(WarningSeverity.Info);

        // "a single informational W6002 … once per workbook" — the finding is the workbook's, so
        // it names neither a sheet nor a cell.
        warning.Location.ShouldBeNull();

        run.Staleness.ShouldNotBeNull().FullCalcOnLoad.ShouldBeTrue();
        run.Staleness.Value.CalcChainChecked.ShouldBeFalse();
    }

    [Fact]
    public void FullCalcOnLoad_records_exactly_one_rendered_occurrence()
    {
        // §2.3: W6002 "does not change rendering, statuses, or the exit code". `rendered` is the
        // only status that keeps that true through FS-09 §4's ladder, and FS-09 §3's own meaning
        // — "faithful per the FS rule for this feature" — fits, the feature being the detection.
        FeatureEntry entry = FullCalc().Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered);

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/workbook.xml");
    }

    [Fact]
    public void The_full_calc_fixture_reports_no_missing_cache_and_exits_one()
    {
        // The W6002 path must not drag anything else with it: every formula cell carries its
        // cached value, so FS-11 §2.2 has nothing to say, and an info-only warning leaves the
        // status at rendered-with-warnings.
        WorksheetRunResult run = FullCalc();

        run.Has(RecalcWarnings.MissingCachedResult).ShouldBeFalse();
        run.Formulas.ShouldBe(new FormulaReport(1, 0, RecalcMode.Off, null));
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_calc_chain_that_omits_a_formula_cell_raises_one_W6002()
    {
        // §2.3 condition 2, "any member of B absent from A": the sheet has A1, A2 and A3 and the
        // chain names only the first two. `calcPr` carries no @fullCalcOnLoad, so condition 1
        // cannot be supplying this.
        WorksheetRunResult run = Chain("input.xlsx");

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Warning(RecalcWarnings.ValuesMayBeStale).Severity.ShouldBe(WarningSeverity.Info);

        StalenessCheck check = run.Staleness.ShouldNotBeNull();
        check.FullCalcOnLoad.ShouldBeFalse();
        check.CalcChainChecked.ShouldBeTrue();
        check.CalcChainInconsistent.ShouldBeTrue();
    }

    [Fact]
    public void The_inconsistent_chain_records_exactly_one_occurrence_naming_the_chain()
    {
        FeatureEntry entry = Chain("input.xlsx").Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered);

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(ValueFixtures.CalcChainPart);
    }

    [Fact]
    public void A_calc_chain_that_names_every_formula_cell_raises_nothing()
    {
        // The control without which "chain present" and "chain disagrees" are the same test.
        WorksheetRunResult run = Chain(ValueFixtures.ConsistentChainFile);

        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBeFalse();
        run.HasFeature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).ShouldBeFalse();

        StalenessCheck check = run.Staleness.ShouldNotBeNull();
        check.CalcChainChecked.ShouldBeTrue();
        check.CalcChainInconsistent.ShouldBeFalse();
        check.Stale.ShouldBeFalse();
    }

    [Fact]
    public void An_absent_calc_chain_skips_the_check_rather_than_failing_it()
    {
        // §2.3: "if calcChain.xml is absent the check is skipped (absence alone is not an
        // inconsistency — Excel omits the part for workbooks with no formulas and rebuilds it
        // freely)". The workbook has three formula cells and no chain, so a reader that treated
        // absence as B∖A ≠ ∅ would warn here.
        WorksheetRunResult run = Chain(ValueFixtures.AbsentChainFile);

        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBeFalse();
        run.HasFeature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).ShouldBeFalse();

        StalenessCheck check = run.Staleness.ShouldNotBeNull();
        check.CalcChainChecked.ShouldBeFalse();
        check.CalcChainInconsistent.ShouldBeFalse();
    }

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData(ValueFixtures.ConsistentChainFile)]
    [InlineData(ValueFixtures.AbsentChainFile)]
    public void Reading_the_chain_never_warns_about_its_presence(string file)
    {
        // FS-01 §2.2 gives `calcChain` the warning "none" and the status "ignored silently"; §2.3
        // reads its content for one check and must not change that. In particular the part is a
        // recognised relationship type, so W1009 has nothing to say about it either.
        WorksheetRunResult run = Chain(file);

        run.Has(ParseWarnings.UnknownPart).ShouldBeFalse();
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeFalse();
        run.Has(RecalcWarnings.MissingCachedResult).ShouldBeFalse();
        run.Formulas.ShouldBe(new FormulaReport(3, 0, RecalcMode.Off, null));
    }

    [Fact]
    public void The_chain_is_matched_against_the_sheet_id_the_workbook_declares()
    {
        // §2.3 keys both sets on (sheetId, ref). The model has to carry the id for that to be
        // possible at all — FS-01 §4.1's sketch declares no member for it, which is FS-01
        // OPEN-30 — and the fixture's chain writes the same value in its @i.
        Chain("input.xlsx").Workbook.ShouldNotBeNull()
            .Sheets.ShouldHaveSingleItem().SheetId.ShouldBe(ValueFixtures.StaleSheetId);
    }

    private static WorksheetRunResult FullCalc() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.StaleFullCalc));

    private static WorksheetRunResult Chain(string file) =>
        WorksheetRun.BuildFile(Path.Combine(RepoPaths.Fixture(ValueFixtures.StaleCalcChain), file));
}
