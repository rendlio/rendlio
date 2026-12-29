using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/used-range-trim</c> — FS-03 §4.2 over one committed workbook: the
/// significance predicate (a)–(c), the normative row/column carve-out, and the range they end.
/// </summary>
/// <remarks>
/// The module is driven over the model <see cref="LayoutFixtures"/> declares, which is also what
/// the committed <c>input.xlsx</c> is written from — FS-01 §6's style resolution and FS-03 §12's
/// assembly are both unmerged, so nothing can yet walk the workbook end to end. The fixture's
/// <c>README.md</c> says so and names the child that backfills <c>expected.ir.json</c>;
/// <c>LayoutFixtureRegeneration</c> holds the bytes to the declaration meanwhile.
/// </remarks>
public sealed class UsedRangeTrimFixtureTests
{
    /// <summary>
    /// Which of the fixture's cells §4.2 counts, by the reference each is written at. Every
    /// <see langword="false"/> is one of the section's exclusions and every <see langword="true"/>
    /// one of its clauses; the sweep below asserts each on its own, so a cell that changed sides
    /// fails naming itself rather than moving an edge of the rectangle and blaming its neighbour.
    /// </summary>
    private static readonly CensusRow[] Census =
    [
        new("A2", false, "(b) — font-only styling does not count"),
        new("B2", false, "carve-out — a row default style never makes its cells significant"),
        new("A3", false, "(b) — number-format-only styling does not count"),
        new("B3", false, "(b) — a cell-level @s resolving to no fill and no border"),
        new("K3", false, "carve-out — a col/@style never makes its cells significant"),
        new("D4", true, "(a) — an inline string"),
        new("E4", true, "(a) — a cached numeric value"),
        new("C5", true, "(b) — fill patternType ≠ none"),
        new("G6", true, "(b) — one of the four borders ≠ none"),
        new("E7", true, "(a) — non-empty rich text; whitespace-only counts"),
        new("H8", false, "(a) — text with no characters at all"),
        new("J8", false, "(b) — a diagonal is not one of the four borders"),
        new("D9", true, "(a) — the merge anchor's own inline string"),
    ];

    [Fact]
    public void The_committed_workbook_is_where_the_registry_says_it_is()
    {
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.UsedRangeTrim, "input.xlsx")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(LayoutFixtures.UsedRangeTrim, "README.md")).ShouldBeTrue();
    }

    [Fact]
    public void The_used_range_runs_from_A1_to_the_last_significant_cell_and_the_report_says_so()
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(builder);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.UsedRangeTrimExpected);

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell(LayoutFixtures.UsedRangeSheetName, "A1:G10")]);

        // The sheet declares no print area, so nothing about §4.1 is recorded, and it prints, so
        // W3021 is not.
        report.Features.Count.ShouldBe(1);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_range_begins_before_the_first_cell_and_ends_before_the_last_one()
    {
        // The claim is only worth making if the fixture has something on each side: rows before its
        // first cell that are in, and a column past its last significant one that is out.
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim);
        CellRange used = LayoutFixtures.UsedRangeTrimExpected;

        int top = sheet.Rows.Min(static row => row.Index1);
        int bottom = sheet.Rows.Max(static row => row.Index1);
        int right = sheet.Rows.Max(static row => row.Cells.Max(static cell => cell.Ref.Col1));

        used.From.ShouldBe(new CellRef(1, 1));
        top.ShouldBeGreaterThan(used.From.Row1, "an empty row above the first cell");
        right.ShouldBeGreaterThan(used.To.Col1, "columns right of the used range");

        // The bottom is the one edge the merge pushes PAST the last addressed row, which is (c)
        // doing its work.
        bottom.ShouldBeLessThan(used.To.Row1, "the merge runs a row past the last cell");
    }

    [Fact]
    public void Each_cell_falls_on_the_side_of_the_predicate_the_section_puts_it()
    {
        // Each cell alone, in its own row, with the sheet's `cols` spans still in place — so the
        // row-default and column-default probes are asked the same question the whole sheet asks
        // them. The merge is deliberately dropped: (c) has its own paired test, and leaving it
        // would make the anchor significant for two reasons at once.
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim);
        Dictionary<string, CensusRow> expected = Census.ToDictionary(
            static row => row.Ref,
            static row => row,
            StringComparer.Ordinal);

        List<string> swept = [];
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                string reference = cell.Ref.ToA1();
                expected.ContainsKey(reference).ShouldBeTrue(
                    $"{reference} is in the fixture and not in the census; add it rather than "
                    + "leaving a cell nobody claims.");

                (_, bool significant, string why) = expected[reference];
                SheetPrintRegions alone = PrintRegions.For(
                    TestSheets.Of([row with { Cells = [cell] }], columns: sheet.Columns),
                    [],
                    LayoutFixtures.Styles(),
                    NoConditionalFormatFacets.Instance,
                    NoDrawingFacets.Instance,
                    LayoutReport.Builder());

                alone.Areas.ShouldBe(
                    significant ? [new CellRange(new CellRef(1, 1), cell.Ref)] : [],
                    $"{reference}: {why}");
                swept.Add(reference);
            }
        }

        // Set equality the other way: a census row for a cell the fixture no longer carries is an
        // expectation nothing tests.
        swept.Order(StringComparer.Ordinal)
            .ShouldBe(Census.Select(static row => row.Ref).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_merge_is_what_carries_the_bottom_edge()
    {
        // (c) on the committed fixture, shown by taking it away: the same sheet without its
        // `mergeCells` stops one row short.
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim);

        SheetPrintRegions without = PrintRegions.For(
            sheet with { Merges = [] },
            [],
            LayoutFixtures.Styles(),
            NoConditionalFormatFacets.Instance,
            NoDrawingFacets.Instance,
            LayoutReport.Builder());

        without.Areas.ShouldHaveSingleItem()
            .ShouldBe(TestSheets.Range("A1", "G9"));
    }

    private static SheetPrintRegions Run(ReportBuilder report) => PrintRegions.For(
        LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim),
        LayoutFixtures.DefinedNames(LayoutFixtures.UsedRangeTrim),
        LayoutFixtures.Styles(),
        NoConditionalFormatFacets.Instance,
        NoDrawingFacets.Instance,
        report);

    /// <summary>One row of the census: a cell of the fixture, and which side of §4.2 it is on.</summary>
    /// <param name="Ref">Where the cell is, as the fixture writes it.</param>
    /// <param name="Significant">Whether §4.2 counts it.</param>
    /// <param name="Why">The clause or exclusion that decides it, for the failure message.</param>
    private sealed record CensusRow(string Ref, bool Significant, string Why);
}
