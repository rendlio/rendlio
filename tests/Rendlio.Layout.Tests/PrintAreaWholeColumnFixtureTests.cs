using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/print-area-whole-column</c> — FS-03 §4.1's whole-axis rule (<b>OPEN-48</b>)
/// over one committed workbook: a <c>_xlnm.Print_Area</c> written as whole columns, and one written
/// as whole rows, each met with FS-01 §3's used range on the axis its reference left unstated and
/// neither trimmed on the axis it states.
/// </summary>
/// <remarks>
/// <para>
/// The model is <see cref="LayoutFixtures"/>'s declaration, which the committed <c>input.xlsx</c> is
/// written from. Both arms live in one workbook and are asserted here together, because the failure
/// the fixture exists to catch is an implementation that clips one axis and not the other — which a
/// column-range fixture alone would pass.
/// </para>
/// <para>
/// <b>The pagination claim is here and not left to the golden.</b> §6 is what turns these rectangles
/// into pages, and the golden holds that; what this file adds is the number the rule exists for —
/// the un-intersected area is past <c>RENDLIO_MAX_PAGES</c>, so the difference between the two
/// readings is a document and no document rather than a page count.
/// </para>
/// </remarks>
public sealed class PrintAreaWholeColumnFixtureTests
{
    private const string Fixture = LayoutFixtures.PrintAreaWholeColumn;

    [Fact]
    public void The_committed_workbook_is_where_the_registry_says_it_is()
    {
        File.Exists(RepoPaths.FixtureFile(Fixture, "input.xlsx")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(Fixture, "README.md")).ShouldBeTrue();
        File.Exists(RepoPaths.FixtureFile(Fixture, "expected.ir.json")).ShouldBeTrue();
    }

    [Fact]
    public void The_column_range_keeps_its_eight_columns_and_takes_the_used_ranges_rows()
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(0, builder);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.WholeColumnExpected);

        // The two halves of the rule, stated against the used range this clip is taken over rather
        // than against a literal. Rows: BOTH corners moved — the area began at row 1 and the used
        // range at row 4, so an implementation that met only the bottom answers A1:H43 and this
        // line is the one that sees it. Columns: untouched, and demonstrably wider than the content
        // on both sides, which is §4.1's "not trimmed" applied to the axis the name states.
        CellRange used = LayoutFixtures.WholeAxisUsedRanges[0];
        SheetExtent.Of(LayoutFixtures.Worksheets(Fixture)[0]).ShouldBe(used);

        regions.Areas[0].From.Row1.ShouldBe(used.From.Row1);
        regions.Areas[0].To.Row1.ShouldBe(used.To.Row1);
        regions.Areas[0].From.Col1.ShouldBeLessThan(used.From.Col1);
        regions.Areas[0].To.Col1.ShouldBeGreaterThan(used.To.Col1);

        Records(builder, LayoutFixtures.WholeColumnSheetName, "A4:H43");
    }

    [Fact]
    public void The_row_range_keeps_its_seven_rows_and_takes_the_used_ranges_columns()
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(1, builder);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldHaveSingleItem().ShouldBe(LayoutFixtures.WholeRowExpected);

        // The same two halves transposed. A fixture with only the sheet above would pass under an
        // implementation that clipped rows and forgot columns; this one would not.
        CellRange used = LayoutFixtures.WholeAxisUsedRanges[1];
        SheetExtent.Of(LayoutFixtures.Worksheets(Fixture)[1]).ShouldBe(used);

        regions.Areas[0].From.Col1.ShouldBe(used.From.Col1);
        regions.Areas[0].To.Col1.ShouldBe(used.To.Col1);
        regions.Areas[0].From.Row1.ShouldBeLessThan(used.From.Row1);
        regions.Areas[0].To.Row1.ShouldBeGreaterThan(used.To.Row1);

        Records(builder, LayoutFixtures.WholeRowSheetName, "C3:F9");
    }

    [Fact]
    public void Shrinking_an_area_records_no_deviation_and_no_warning()
    {
        // §4.1's own disposition: the rows a `$A:$H` reference never named were the format's, so
        // removing them is the rendering the name asked for rather than a departure from it. The
        // `approximated` arm belongs to the empty intersection alone (PrintRegionsTests owns it), and
        // a status recorded here would flag a faithful page on every whole-column workbook there is.
        foreach (int index in (int[])[0, 1])
        {
            ReportBuilder builder = LayoutReport.Builder();
            Run(index, builder);

            CompatibilityReport report = LayoutReport.Seal(builder);
            report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated).ShouldBeNull();
            report.Features.Count.ShouldBe(1);
            report.Warnings.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Neither_rectangle_could_have_come_from_a_used_range_trim()
    {
        // The control arm, and the rule in one comparison. §4.2 over the same two sheets with their
        // names taken away answers the used ranges themselves — and each differs from §4.1's answer
        // on exactly the axis the reference STATED, while agreeing on the axis §4.1 clipped. That is
        // what the clip is: the clipped axis agrees because it was taken from here, and the stated
        // axis does not because §4.1 does not trim it. An implementation that fell back to §4.2 for
        // a whole-axis area produces the left-hand rectangle on both sheets.
        (CellRange Expected, bool ClipsRows)[] arms =
        [
            (LayoutFixtures.WholeColumnExpected, true),
            (LayoutFixtures.WholeRowExpected, false),
        ];

        for (int index = 0; index < arms.Length; index++)
        {
            SheetPrintRegions trimmed = PrintRegions.For(
                LayoutFixtures.Worksheets(Fixture)[index],
                [],
                LayoutFixtures.Styles(),
                NoConditionalFormatFacets.Instance,
                NoDrawingFacets.Instance,
                LayoutReport.Builder());

            trimmed.Source.ShouldBe(PrintRegionSource.UsedRange);
            CellRange used = trimmed.Areas.ShouldHaveSingleItem();
            used.ShouldBe(LayoutFixtures.WholeAxisUsedRanges[index]);

            (CellRange expected, bool clipsRows) = arms[index];
            used.ShouldNotBe(expected);

            if (clipsRows)
            {
                used.From.Row1.ShouldBe(expected.From.Row1);
                used.To.Row1.ShouldBe(expected.To.Row1);
                used.From.Col1.ShouldBeGreaterThan(expected.From.Col1);
                used.To.Col1.ShouldBeLessThan(expected.To.Col1);
            }
            else
            {
                used.From.Col1.ShouldBe(expected.From.Col1);
                used.To.Col1.ShouldBe(expected.To.Col1);
                used.From.Row1.ShouldBeGreaterThan(expected.From.Row1);
                used.To.Row1.ShouldBeLessThan(expected.To.Row1);
            }
        }
    }

    [Fact]
    public void The_un_intersected_column_range_is_past_the_page_cap_which_is_why_the_golden_exists()
    {
        // What §4.1 would paginate without the clip: FS-01 §4.6's expansion, verbatim. Counted from
        // the declaration rather than run, because running it is the refusal this measures — one
        // strip of eight default-width columns and a band per screenful of 1 048 576 default-height
        // rows, which is tens of thousands of pages against RENDLIO_MAX_PAGES' 10 000. So the two
        // readings of this fixture are not "two page counts": they are a two-page document and
        // W8113 with no document at all.
        NameArea declared = LayoutFixtures.DefinedNames(Fixture)[0].Areas.ShouldHaveSingleItem();

        declared.Kind.ShouldBe(NameAreaKind.ColumnRange);
        declared.Range.To.Row1.ShouldBe(CellRef.MaxRow);

        long rows = declared.Range.To.Row1 - declared.Range.From.Row1 + 1L;
        long bandsAtDefaultHeight = rows / 45;
        bandsAtDefaultHeight.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxPages);

        // And the clipped one is a single page's worth of rows, which is the fixture.
        (LayoutFixtures.WholeColumnExpected.To.Row1 - LayoutFixtures.WholeColumnExpected.From.Row1 + 1)
            .ShouldBe(40);
    }

    [Fact]
    public void The_declared_texts_and_the_declared_rectangles_say_the_same_thing()
    {
        // The fixture states each print area twice — as the text the workbook writes and as the
        // NameArea FS-01 §4.6 parses out of it — because this project cannot run that parser. The
        // KIND is part of the comparison here and is not in the sibling fixture's: it is what
        // §4.1's new rule switches on, so a declaration that said Rectangle would silently turn
        // both assertions above into assertions about an untrimmed area.
        IReadOnlyList<DefinedName> names = LayoutFixtures.DefinedNames(Fixture);
        names.Count.ShouldBe(2);

        names[0].Name.ShouldBe(DefinedName.PrintArea);
        names[0].LocalSheetId.ShouldBe(0);
        names[0].Text.ShouldBe(LayoutFixtures.WholeColumnAreaText);
        names[0].Text.ShouldBe(LayoutFixtures.WholeColumnSheetName + "!$A:$H");
        NameArea columns = names[0].Areas.ShouldHaveSingleItem();
        columns.Sheet.ShouldBe(LayoutFixtures.WholeColumnSheetName);
        columns.Kind.ShouldBe(NameAreaKind.ColumnRange);
        columns.Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 8)));

        names[1].Name.ShouldBe(DefinedName.PrintArea);
        names[1].LocalSheetId.ShouldBe(1);
        names[1].Text.ShouldBe(LayoutFixtures.WholeRowAreaText);
        names[1].Text.ShouldBe(LayoutFixtures.WholeRowSheetName + "!$3:$9");
        NameArea rows = names[1].Areas.ShouldHaveSingleItem();
        rows.Sheet.ShouldBe(LayoutFixtures.WholeRowSheetName);
        rows.Kind.ShouldBe(NameAreaKind.RowRange);
        rows.Range.ShouldBe(new CellRange(new CellRef(3, 1), new CellRef(9, CellRef.MaxColumn)));

        // One name per sheet, each scoped by @localSheetId: §4.1 selects on that attribute, so this
        // is what keeps the row-range sheet from being answered by the column-range sheet's name.
        names.Select(static name => name.LocalSheetId).ShouldBe([0, 1]);
    }

    /// <summary>The one <c>rendered</c> occurrence a sheet of this fixture owes, and nothing else.</summary>
    private static void Records(ReportBuilder builder, string sheet, string range)
    {
        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();

        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell(sheet, range)]);
        entry.Detail.ShouldBeNull();
    }

    private static SheetPrintRegions Run(int sheetIndex, ReportBuilder report) => PrintRegions.For(
        LayoutFixtures.Worksheets(Fixture)[sheetIndex],
        LayoutFixtures.DefinedNames(Fixture),
        LayoutFixtures.Styles(),
        NoConditionalFormatFacets.Instance,
        NoDrawingFacets.Instance,
        report);
}
