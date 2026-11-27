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
        // §2.3: W6002 changes no rendering and no feature status. `rendered` is the only status
        // that claims no deviation — `approximated` would assert one this file does not have and
        // `unsupported` would take FS-09 §4's ladder to exit 2 — and FS-09 §3's own meaning,
        // "faithful per the FS rule for this feature", fits, the feature being the detection. The
        // *exit code* is a separate question and W6002 does move it: see Fs11ExitContractTests
        // and FS-11 OPEN-8.
        FeatureEntry entry = FullCalc().Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered);

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/workbook.xml");
    }

    [Fact]
    public void The_full_calc_fixture_reports_no_missing_cache_and_exits_zero()
    {
        // The W6002 path must not drag anything else with it: every formula cell carries its
        // cached value, so FS-11 §2.2 has nothing to say, and the exit code is 0 on the strength
        // of W6002 being `info` — FS-09 §4's ladder has a floor at `warn` (FS-11 OPEN-8, re-read
        // by RE-1148). Asserted here because "nothing else came along" is what makes the 0
        // attributable to the floor rather than to a warning that never fired;
        // Fs11ExitContractTests owns the contract itself.
        WorksheetRunResult run = FullCalc();

        run.Has(RecalcWarnings.MissingCachedResult).ShouldBeFalse();
        run.Has(RecalcWarnings.ValuesMayBeStale).ShouldBeTrue();
        run.Formulas.ShouldBe(new FormulaReport(1, 0, RecalcMode.Off, null));
        run.ExitCode.ShouldBe(0);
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

    [Fact]
    public void A_chain_naming_a_sheet_the_workbook_does_not_declare_is_inconsistent()
    {
        // §2.3's second clause: "any member of A that names a nonexistent sheet". Every formula
        // cell IS named here and every reference matches — only the sheet id is foreign — so this
        // is the variant that makes the `sheetId` half of the `(sheetId, ref)` key load-bearing.
        // Delete that half and A equals B cell for cell, the chain reads as consistent, and this
        // assertion is the one that goes red.
        WorksheetRunResult run = Chain(ValueFixtures.ForeignSheetChainFile);

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).Count.ShouldBe(1);

        StalenessCheck check = run.Staleness.ShouldNotBeNull();
        check.FullCalcOnLoad.ShouldBeFalse();
        check.CalcChainInconsistent.ShouldBeTrue();
    }

    [Fact]
    public void A_chain_naming_a_cell_that_carries_no_formula_is_inconsistent()
    {
        // §2.3's third clause: "or a cell that is not a formula cell". B∖A is **empty** here — the
        // chain names all three formula cells — so the verdict can only come from the extra entry,
        // which is the half of the rule the count-based check cannot see.
        WorksheetRunResult run = Chain(ValueFixtures.ExtraCellChainFile);

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Staleness.ShouldNotBeNull().CalcChainInconsistent.ShouldBeTrue();

        // The cell the chain invented is not in the model, so nothing else picked it up.
        run.Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Select(static cell => cell.Ref.ToA1())
            .ShouldNotContain(ValueFixtures.ExtraChainCell);
    }

    [Fact]
    public void A_chain_entry_that_names_no_cell_is_inconsistent()
    {
        // An entry with no `@r` names no cell, so it cannot name a formula cell — §2.3's third
        // clause reached by absence rather than by a wrong reference. The rest of the chain is
        // correct, so this entry alone is the verdict.
        WorksheetRunResult run = Chain(ValueFixtures.NoReferenceChainFile);

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Staleness.ShouldNotBeNull().CalcChainInconsistent.ShouldBeTrue();
    }

    [Fact]
    public void A_malformed_chain_sheet_id_is_reported_and_names_no_sheet()
    {
        // FS-01 OPEN-19's reading, applied to `calcChain/c/@i`: a value outside the lexical space
        // of an integer is W2010 and takes the attribute's default — which here is "names no
        // sheet". It must NOT inherit the previous entry's id, because that would quietly move the
        // entry onto whatever sheet the chain named last and a disagreement would disappear.
        WorksheetRunResult run = Chain(ValueFixtures.BadSheetIdChainFile);

        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);
        ReportWarning warning = run.Warning(ParseWarnings.UnknownEnumValue);
        warning.Message.ShouldContain(ValueFixtures.MalformedSheetId);
        warning.Message.ShouldContain("calcChain/c/@i");
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe(ValueFixtures.CalcChainPart);

        // A1 therefore matches nothing, and the chain is inconsistent on §2.3's second clause.
        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Staleness.ShouldNotBeNull().CalcChainInconsistent.ShouldBeTrue();
    }

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData(ValueFixtures.ConsistentChainFile)]
    [InlineData(ValueFixtures.AbsentChainFile)]
    [InlineData(ValueFixtures.ForeignSheetChainFile)]
    [InlineData(ValueFixtures.ExtraCellChainFile)]
    [InlineData(ValueFixtures.NoReferenceChainFile)]
    [InlineData(ValueFixtures.BadSheetIdChainFile)]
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
        // §2.3 keys both sets on (sheetId, ref), and FS-01 OPEN-31 names this test as what pins
        // the reading — so it asserts the *match*, not just that the model carries the member.
        //
        // Two workbooks, byte-identical but for the chain's @i: one writes the id the sheet
        // declares and is consistent, the other writes an id no sheet declares and is not. Nothing
        // else differs — same three formula cells, same three references — so the verdict can
        // only be coming from the sheet-id half of the key.
        WorksheetRunResult matching = Chain(ValueFixtures.ConsistentChainFile);
        WorksheetRunResult foreign = Chain(ValueFixtures.ForeignSheetChainFile);

        matching.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem()
            .SheetId.ShouldBe(ValueFixtures.StaleSheetId);
        ValueFixtures.ForeignSheetId.ShouldNotBe(ValueFixtures.StaleSheetId);

        matching.Staleness.ShouldNotBeNull().CalcChainInconsistent.ShouldBeFalse();
        foreign.Staleness.ShouldNotBeNull().CalcChainInconsistent.ShouldBeTrue();
    }

    private static WorksheetRunResult FullCalc() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.StaleFullCalc));

    private static WorksheetRunResult Chain(string file) =>
        WorksheetRun.BuildFile(Path.Combine(RepoPaths.Fixture(ValueFixtures.StaleCalcChain), file));
}
