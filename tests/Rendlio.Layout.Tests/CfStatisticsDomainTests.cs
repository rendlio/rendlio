using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two facts FS-04 §4's domain rests on that only a parsed workbook can settle: the used range
/// it intersects with is computed from the sheet's actual cells, and a hidden row or column is
/// inside it.
/// </summary>
/// <remarks>
/// <para><b>Why this workbook.</b> <c>PARSE/worksheet-stream</c> is the only committed fixture that
/// states both shapes at once, and it states them deliberately: its <c>dimension</c> claims
/// <c>A1:XFD9</c> — 147 456 cells — while its cells span four columns of nine rows, and it carries a
/// <c>&lt;row hidden="1"&gt;</c> holding two numbers and a <c>&lt;col hidden="1"&gt;</c> holding a
/// third. FS-01's own traceability row for it reads "used range 36 from the cells, not 147 456 from
/// <c>dimension</c>", which is the number §4's domain has to come to as well.</para>
/// <para>It is reused rather than extended, and no CF fixture is edited to carry these shapes: the
/// four CF workbooks each have a measured Excel verdict pinned to their bytes in
/// <c>spec/excel-verdicts.json</c>, so changing one would leave a verdict standing for a file nobody
/// opened. The workbook here needs no CF rules — §4's domain is a function of a range union and a
/// sheet, and <see cref="CfRangeStatistics.Compute"/> takes exactly those two.</para>
/// </remarks>
public sealed class CfStatisticsDomainTests
{
    /// <summary>FS-01 §3's whole document-order list in one part, with the two shapes §4 needs.</summary>
    private const string Fixture = "PARSE/worksheet-stream";

    /// <summary>The cells the fixture's sheet actually holds: nine numbers over four columns.</summary>
    private const int Values = 9;

    /// <summary>Rows 1–9 by columns A–D — FS-01 §3's used range for this sheet.</summary>
    private const long UsedRangeCells = 36;

    [Fact]
    public void The_fixture_still_states_the_two_shapes_these_assertions_rest_on()
    {
        // Read first, and off the bytes rather than through the parse: "the domain came to 36" says
        // nothing about `dimension` being ignored unless the file is known to state a different one,
        // and "the hidden row's values counted" says nothing unless a row is known to be hidden.
        string part = LayoutFixtureRun.Part(Fixture, "xl/worksheets/sheet1.xml");

        part.ShouldContain("""<dimension ref="A1:XFD9"/>""", Case.Sensitive);
        part.ShouldContain("""<col min="4" max="4" hidden="1"/>""", Case.Sensitive);
        part.ShouldContain("""<row hidden="1">""", Case.Sensitive);

        Sheet sheet = Sheet();
        sheet.Rows.Single(static row => row.Index1 == 2).Hidden.ShouldBeTrue();
        sheet.Columns.Single(static span => span.Min == 4).Hidden.ShouldBeTrue();
    }

    [Fact]
    public void The_domain_is_the_used_range_the_cells_span_and_not_the_one_dimension_claims()
    {
        // §4 intersects the rule's ranges with the sheet's used range, and FS-01 §3 makes that
        // "computed from actual cells" with `dimension` ignored. A whole-sheet @sqref therefore has
        // a domain of 36 — the four columns by nine rows the cells reach — rather than 147 456 from
        // the element, and rather than the 17 179 869 184 cells the range itself names.
        var statistics = CfRangeStatistics.Compute(
            Sheet(),
            [CfSheet.Range("A1", "XFD1048576")]);

        statistics.DomainCells.ShouldBe(UsedRangeCells);
        statistics.DomainCells.ShouldNotBe(147_456);
        statistics.Count.ShouldBe(Values);
    }

    [Fact]
    public void A_hidden_rows_cached_values_are_in_the_statistics()
    {
        // FS-04 §3: "hidden cells are excluded from rendering but their cached values ARE included
        // in all range statistics (§4)". Row 2 is the hidden one and holds 21 and 22, so a walk
        // that skipped hidden rows would answer 0 values here — and would silently move the mean of
        // the whole sheet, which is what §5.6 compares against.
        var row = CfRangeStatistics.Compute(Sheet(), [CfSheet.Range("A2", "D2")]);

        row.Count.ShouldBe(2);
        row.Min.ShouldBe(21);
        row.Max.ShouldBe(22);
        row.Mean.ShouldBe(21.5);
        row.DomainCells.ShouldBe(4);
    }

    [Fact]
    public void A_hidden_columns_cached_value_is_in_the_statistics()
    {
        // The same rule on the other axis, which is a different member of the model:
        // ColumnSpan.Hidden rather than Row.Hidden. D9 = 49 is the sheet's largest value and its
        // only cell in the hidden span, so an exclusion here moves max(V) for the whole sheet.
        var column = CfRangeStatistics.Compute(Sheet(), [CfSheet.Range("D1", "D1048576")]);

        column.Count.ShouldBe(1);
        column.Min.ShouldBe(49);
        column.Max.ShouldBe(49);
        column.DomainCells.ShouldBe(9);
    }

    [Fact]
    public void The_whole_sheets_values_are_every_number_including_both_hidden_ones()
    {
        // The two exclusions above, caught together at the level §4 actually computes: nine values
        // whose sum is 273. Dropping the hidden row would give seven and 230; dropping the hidden
        // column would give eight and 224. Each of the three answers is distinguishable from the
        // other two in both members.
        var statistics = CfRangeStatistics.Compute(
            Sheet(),
            [CfSheet.Range("A1", "XFD1048576")]);

        statistics.Count.ShouldBe(Values);
        statistics.Min.ShouldBe(11);
        statistics.Max.ShouldBe(49);
        statistics.Mean.ShouldNotBeNull().ShouldBe(273d / 9d, 1e-12);
    }

    [Fact]
    public void A_range_that_reaches_past_the_used_range_is_clipped_on_every_side()
    {
        // The clip is applied to all four edges rather than to the far corner: A1:H20 overhangs the
        // used range to the right and below, and F5:H20 lies wholly outside it. FS-01 §3's used
        // range here starts at A1, so the leading edges cannot be told apart on this workbook —
        // CfStatisticsTests covers a sheet whose first cell is not A1.
        var overhanging = CfRangeStatistics.Compute(Sheet(), [CfSheet.Range("A1", "H20")]);
        var outside = CfRangeStatistics.Compute(Sheet(), [CfSheet.Range("F5", "H20")]);

        overhanging.DomainCells.ShouldBe(UsedRangeCells);
        outside.DomainCells.ShouldBe(0);
        outside.Count.ShouldBe(0);
    }

    private static Sheet Sheet() => LayoutFixtureRun.Read(Fixture).Workbook.Sheets.ShouldHaveSingleItem();
}
