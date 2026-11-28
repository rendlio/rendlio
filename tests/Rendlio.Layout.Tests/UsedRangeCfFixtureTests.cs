using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/used-range-cf</c> — FS-03 §4.2(d) over one committed workbook: the clause
/// the sibling fixture cannot state, shown as the difference between the two implementations of the
/// seam it is read through.
/// </summary>
/// <remarks>
/// <para>
/// <b>The A/B is the test.</b> §4.2(d) is not a rectangle anybody can read off the file — it is
/// whatever FS-04's evaluation says — so the assertion that means something is the pair: the same
/// sheet, the same styles, the same report, and the only difference is whether the facets seam is
/// <see cref="NoConditionalFormatFacets"/> or <see cref="CfPaintedBounds"/>. One answers
/// <c>B2:C3</c> and the other <c>B2:E6</c>, and nothing but (d) is between them.
/// </para>
/// <para>
/// <b>Parsed, not declared.</b> Unlike its two siblings this fixture is driven through the real
/// FS-01 front (<see cref="CfRun"/>), because the subject is a <c>conditionalFormatting</c> block
/// and a <c>dxfs</c> table: a hand-built <see cref="Sheet"/> would assert §4.2(d) against rules
/// FS-01 never read and a dxf FS-01 §6.2 never resolved.
/// <c>LayoutFixtureRegeneration</c> still holds the committed bytes to
/// <see cref="LayoutFixtures"/>'s declaration, so the two spellings cannot come apart.
/// </para>
/// </remarks>
public sealed class UsedRangeCfFixtureTests
{
    [Fact]
    public void The_committed_workbook_is_where_the_registry_says_it_is()
    {
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.UsedRangeCf, "input.xlsx")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.UsedRangeCf, "README.md")).ShouldBeTrue();
    }

    [Fact]
    public void Conditional_formatting_alone_moves_the_trimmed_rectangle()
    {
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        SheetPrintRegions control = Trim(run, NoConditionalFormatFacets.Instance);
        SheetPrintRegions wired = Trim(run, new CfPaintedBounds(run.Evaluator));

        // The control arm: (a), (b) and (c) reach the data block and stop. Both cells past it are
        // bare `c` elements — no cached value, no cell-level `@s`, no merge — so §4.2 without (d)
        // can say nothing about them.
        control.Source.ShouldBe(PrintRegionSource.UsedRange);
        control.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.UsedRangeCfWithoutFacets);

        // The wired arm: E6 joins, and G8 does not.
        wired.Source.ShouldBe(PrintRegionSource.UsedRange);
        wired.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.UsedRangeCfExpected);

        // Stated as the difference rather than as two constants, so a fixture edit that moved both
        // arms together could not leave this reading as a pass.
        wired.Areas[0].ShouldNotBe(control.Areas[0]);
    }

    [Fact]
    public void The_painted_bounds_are_the_one_cell_the_fill_dxf_reaches()
    {
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        new CfPaintedBounds(run.Evaluator)
            .PaintedBounds(run.Sheet)
            .ShouldBe(new CellRange(TestSheets.Ref("E6"), TestSheets.Ref("E6")));
    }

    [Fact]
    public void Both_rules_match_and_only_one_of_them_claims_a_facet_4_2_d_names()
    {
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        // Matching is not the question §4.2(d) asks — this is what keeps the negative honest. Both
        // cells are blank and both are inside a `containsBlanks` rule, so both match; the fixture's
        // whole variable is which facets the rule's `@dxfId` claims.
        run.At("E6").Matched.ShouldHaveSingleItem().Priority.ShouldBe(1);
        run.At("G8").Matched.ShouldHaveSingleItem().Priority.ShouldBe(2);

        run.ClaimedBy("E6").ShouldBe([(CfFacet.Fill, 1)]);
        run.ClaimedBy("G8").ShouldBe([(CfFacet.FontBold, 2)]);

        run.At("E6").AppliesVisibleFormatting.ShouldBeTrue();
        run.At("G8").AppliesVisibleFormatting.ShouldBeFalse();
    }

    [Fact]
    public void The_two_cells_conditional_formatting_reaches_are_significant_under_no_other_clause()
    {
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        // Each on its own, the way the sibling fixture's census does it: a cell that had quietly
        // gained a value or a style would make the A/B above pass for the wrong reason.
        foreach (string reference in (string[])["E6", "G8"])
        {
            CellRef at = TestSheets.Ref(reference);
            Row row = run.Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1);
            Cell cell = row.Cells.Single(candidate => candidate.Ref == at);

            cell.Value.ShouldBeOfType<CellValue.Blank>(reference);
            cell.XfIndex.ShouldBeNull(reference);

            PrintRegions.For(
                    TestSheets.Of([row with { Cells = [cell] }]),
                    [],
                    run.Styles,
                    NoConditionalFormatFacets.Instance,
                    NoDrawingFacets.Instance,
                    LayoutReport.Builder())
                .Areas.ShouldBeEmpty(reference);
        }

        run.Sheet.Merges.ShouldBeEmpty();
    }

    [Fact]
    public void The_wired_run_records_the_used_range_at_the_rectangle_it_actually_produced()
    {
        // FS-09 §3: the location has to be the answer, not the answer §4.2 would have given with
        // the seam left at its fixed point — the entry is what a report reader sees instead of the
        // rectangle.
        ReportBuilder builder = LayoutReport.Builder();
        CfRunResult run = CfRun.Of(LayoutFixtures.UsedRangeCf);

        Trim(run, new CfPaintedBounds(run.Evaluator), builder);

        FeatureEntry entry = LayoutReport.Seal(builder)
            .Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe(
            [ReportLocation.ForCell(LayoutFixtures.CfUsedSheetName, "B2:E6")]);
    }

    [Fact]
    public void Two_runs_over_the_same_bytes_produce_the_same_rectangle()
    {
        // FS-03 §1 / FS-00 §3 R4 for the pass this child adds: two independent parses, two
        // independent evaluators, and a walk whose order is fixed by the rule list and the
        // rectangle rather than by a hash seed.
        CfRunResult first = CfRun.Of(LayoutFixtures.UsedRangeCf);
        CfRunResult second = CfRun.Of(LayoutFixtures.UsedRangeCf);

        Trim(first, new CfPaintedBounds(first.Evaluator)).Areas
            .ShouldBe(Trim(second, new CfPaintedBounds(second.Evaluator)).Areas);
    }

    private static SheetPrintRegions Trim(
        CfRunResult run,
        IConditionalFormatFacets facets,
        ReportBuilder? report = null) =>
        PrintRegions.For(run.Sheet, [], run.Styles, facets, NoDrawingFacets.Instance, report ?? LayoutReport.Builder());
}
