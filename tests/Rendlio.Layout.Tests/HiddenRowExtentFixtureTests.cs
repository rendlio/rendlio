using System.Globalization;
using System.IO.Compression;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hidden-row-extent</c> — FS-03 §4.2's zero-extent rule over one committed
/// workbook: four cells, each alone in a row stating <c>@hidden</c>, so the trimming produces a
/// rectangle with no row of any extent and the sheet prints nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Measured, not reasoned.</b> The rule this fixture states was taken at the FS-13 §2 rig on
/// 2026-12-09 (RE-1455) — desktop Excel's own export of this shape has <c>/Count 0</c>, an empty
/// <c>/Kids</c> and no <c>/MediaBox</c>, and the same holds for `PUB-0076`'s real bytes, which is
/// what the first fidelity score published a `C-RENDER-FAIL` against. The record is
/// <c>docs/internal/oracle-probes/FS-03-hidden-row-pagination.md</c>.
/// </para>
/// <para>
/// <b>No golden.</b> A sheet that emits zero pages has no display list to serialise, so FS-03's
/// Fixtures table marks this row <i>(assertions)</i> and these are them.
/// </para>
/// </remarks>
public sealed class HiddenRowExtentFixtureTests
{
    [Fact]
    public void The_committed_workbook_is_where_the_registry_says_it_is()
    {
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.HiddenRowExtent, "input.xlsx")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.HiddenRowExtent, "README.md")).ShouldBeTrue();
    }

    [Fact]
    public void The_committed_bytes_really_do_hide_every_row_that_carries_a_cell()
    {
        // The fixture's whole subject is one attribute, and the generator learned to write it for
        // this workbook. Without this the package could quietly lose `@hidden` — the model the
        // assertions below run over would still carry it, the byte-compare in
        // LayoutFixtureRegeneration would still pass against a generator that had stopped emitting
        // it, and this directory would be a fixture for nothing.
        using ZipArchive package = ZipFile.OpenRead(
            RepoPaths.FixtureFile(LayoutFixtures.HiddenRowExtent, "input.xlsx"));
        using StreamReader reader = new(
            package.GetEntry("xl/worksheets/sheet1.xml").ShouldNotBeNull().Open());

        string sheet = reader.ReadToEnd();
        foreach (int row in Enumerable.Range(1, 4))
        {
            // Invariant, as LayoutFixtures' own writer is: the package's bytes are a fact about the
            // file and not about the culture of the box reading it.
            sheet.ShouldContain(string.Create(CultureInfo.InvariantCulture, $"""<row r="{row}" hidden="1">"""));
        }
    }

    [Fact]
    public void The_sheet_prints_nothing_and_the_report_says_so_the_way_an_empty_sheet_does()
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Sheet, builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        // The same shape a sheet with no significant cell at all produces, and that IS the claim:
        // §4.2 reaches its own W3021 by a second road rather than by a new code. FS-00 §15 rule 2
        // forbids inventing one, and §16's table has no other row for it.
        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent)
            .ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe($"Sheet '{LayoutFixtures.HiddenRowSheetName}' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet(LayoutFixtures.HiddenRowSheetName));

        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)
            .ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet(LayoutFixtures.HiddenRowSheetName)]);
    }

    [Fact]
    public void Un_hiding_one_row_makes_the_same_sheet_print_and_the_rectangle_keeps_the_other_three()
    {
        // The A/B, and the only thing that makes the assertion above a claim about the RULE rather
        // than about this workbook: the committed sheet with one attribute removed and nothing else
        // touched. It is the `rows-one-visible` control of the probe batch, which Excel printed.
        //
        // The rectangle is still A1:A4 and not A3:A3 — a cell in a hidden row is still
        // significant, which the rig's `hidden-above-visible` arm settled by falsifying the
        // alternative (its content dropped three row-heights instead of sitting at the top of the
        // body). That arm fixes no left edge of its own, so A1:A4 here is §4.2's five clauses
        // applied unchanged; what this pair pins is that the guard counts the rectangle's rows
        // rather than re-deciding which cells made it.
        Row[] rows = [.. Sheet.Rows.Select(static row =>
            row.Index1 == 3 ? row with { Hidden = false } : row)];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Sheet with { Rows = rows }, builder);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldHaveSingleItem()
            .ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(4, 1)));

        LayoutReport.Seal(builder).Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldBeEmpty();
    }

    private static Sheet Sheet => LayoutFixtures.Worksheet(LayoutFixtures.HiddenRowExtent);

    private static SheetPrintRegions Run(Sheet sheet, ReportBuilder report) => PrintRegions.For(
        sheet,
        LayoutFixtures.DefinedNames(LayoutFixtures.HiddenRowExtent),
        LayoutFixtures.Styles(LayoutFixtures.HiddenRowExtent),
        NoConditionalFormatFacets.Instance,
        NoDrawingFacets.Instance,
        report);
}
