using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/print-area-multi</c> — FS-03 §4.1 over one committed workbook: a
/// <c>_xlnm.Print_Area</c> that is a union of two rectangles, kept in the order the name lists them
/// and at the extent the name states.
/// </summary>
/// <remarks>
/// The model is <see cref="LayoutFixtures"/>'s declaration, which the committed <c>input.xlsx</c>
/// is written from; the fixture's <c>README.md</c> records why and names the child that backfills
/// <c>expected.ir.json</c>. Pagination itself — how many pages each rectangle becomes — is §6's,
/// and this fixture stops at the rectangles.
/// </remarks>
public sealed class PrintAreaMultiFixtureTests
{
    [Fact]
    public void The_committed_workbook_is_where_the_registry_says_it_is()
    {
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.PrintAreaMulti, "input.xlsx")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.PrintAreaMulti, "README.md")).ShouldBeTrue();
    }

    [Fact]
    public void Both_rectangles_survive_in_the_order_the_name_lists_them()
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(builder);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldBe(LayoutFixtures.PrintAreaMultiExpected);

        // In the order LISTED, which for this fixture is deliberately not the order a coordinate
        // sort would give: the right-hand block is written first.
        regions.Areas[0].From.Col1.ShouldBeGreaterThan(regions.Areas[1].From.Col1);
        LayoutFixtures.PrintAreaText.ShouldStartWith("Areas!$H$1");

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2, "one occurrence per rectangle of the union");
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell(LayoutFixtures.PrintAreaSheetName, "A1:F40"),
            ReportLocation.ForCell(LayoutFixtures.PrintAreaSheetName, "H1:M40"),
        ]);

        // An explicit area is not a used range, and nothing about it is a deviation.
        report.Features.Count.ShouldBe(1);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Neither_rectangle_is_trimmed_to_the_content_it_contains()
    {
        // "Explicit print areas are not trimmed — an explicit area that is mostly empty still
        // produces its full page grid (pages may be blank)." Shown by taking the name away: the
        // same sheet without it prints A1:H2, so an implementation that trimmed inside the area
        // could not have produced the rectangles above by accident.
        SheetPrintRegions trimmed = PrintRegions.For(
            LayoutFixtures.Worksheet(LayoutFixtures.PrintAreaMulti),
            [],
            LayoutFixtures.Styles(),
            NoConditionalFormatFacets.Instance,
            NoDrawingFacets.Instance,
            LayoutReport.Builder());

        trimmed.Source.ShouldBe(PrintRegionSource.UsedRange);
        trimmed.Areas.ShouldHaveSingleItem()
            .ShouldBe(new CellRange(TestSheets.Ref("A1"), TestSheets.Ref("H2")));

        // Every declared rectangle is strictly larger than that on at least one side, and neither
        // of them is it.
        foreach (CellRange area in LayoutFixtures.PrintAreaMultiExpected)
        {
            area.To.Row1.ShouldBeGreaterThan(trimmed.Areas[0].To.Row1);
        }
    }

    [Fact]
    public void The_declared_text_and_the_declared_rectangles_say_the_same_thing()
    {
        // The fixture states its print area twice — once as the text the workbook writes and once
        // as the NameAreas FS-01 §4.6 parses out of it — because this project cannot run that
        // parser. The two are compared here so a hand-written pair cannot drift, in the one
        // direction a test can check without one: every rectangle appears in the text.
        DefinedName name = LayoutFixtures.DefinedNames(LayoutFixtures.PrintAreaMulti).ShouldHaveSingleItem();

        name.Name.ShouldBe(DefinedName.PrintArea);
        name.LocalSheetId.ShouldBe(0);
        name.Text.ShouldBe(LayoutFixtures.PrintAreaText);
        name.Areas.Select(static area => area.Range).ShouldBe(LayoutFixtures.PrintAreaMultiExpected);

        name.Text.Split(',').Length.ShouldBe(name.Areas.Count);
        for (int index = 0; index < name.Areas.Count; index++)
        {
            CellRange range = name.Areas[index].Range;
            string spelled = "$" + Letters(range.From.Col1) + "$" + range.From.Row1
                + ":$" + Letters(range.To.Col1) + "$" + range.To.Row1;

            name.Text.Split(',')[index].ShouldBe(LayoutFixtures.PrintAreaSheetName + "!" + spelled);
            name.Areas[index].Sheet.ShouldBe(LayoutFixtures.PrintAreaSheetName);
            name.Areas[index].Kind.ShouldBe(NameAreaKind.Rectangle);
        }
    }

    /// <summary>The column letters of a 1-based column index, without its row.</summary>
    private static string Letters(int column1)
    {
        string a1 = new CellRef(1, column1).ToA1();
        return a1[..^1];
    }

    private static SheetPrintRegions Run(ReportBuilder report) => PrintRegions.For(
        LayoutFixtures.Worksheet(LayoutFixtures.PrintAreaMulti),
        LayoutFixtures.DefinedNames(LayoutFixtures.PrintAreaMulti),
        LayoutFixtures.Styles(),
        NoConditionalFormatFacets.Instance,
        NoDrawingFacets.Instance,
        report);
}
