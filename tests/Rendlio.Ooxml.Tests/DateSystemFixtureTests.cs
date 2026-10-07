using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/date-1900-serial60</c> and <c>spec/fixtures/PARSE/date-1904</c> —
/// FS-01 §4.4's two systems read end to end: stored serials through the workbook's declared
/// system, and <c>t="d"</c> values through the same section's inverse.
/// </summary>
/// <remarks>
/// The assertions are <b>date parts</b>, not rendered text. §4.4 delivers <c>(y, m, d, frac)</c>
/// and FS-02 §10 owns hour/minute/second derivation and every display rounding, so the fixture
/// table's "IR text via FS-02" wording is the eventual corpus-level assertion and this is the
/// model-level one the front owes.
/// </remarks>
public sealed class DateSystemFixtureTests
{
    [Theory]

    // §4.4's four 1900 branches, in the cells the fixture puts them in.
    [InlineData("A1", 1900, 1, 0)]
    [InlineData("B1", 1900, 2, 28)]
    [InlineData("C1", 1900, 2, 29)]
    [InlineData("D1", 1900, 3, 1)]
    [InlineData("E1", 2026, 3, 5)]
    public void The_1900_fixture_serials_name_the_dates_section_4_4_gives_them(
        string reference,
        int year,
        int month,
        int day)
    {
        Parts(Run1900(), reference, DateSystem.Date1900).ShouldBe(new DateParts(year, month, day, 0));
    }

    [Theory]
    [InlineData("A1", 1904, 1, 1)]
    [InlineData("B1", 1904, 2, 29)]
    [InlineData("C1", 1904, 3, 1)]
    [InlineData("D1", 1904, 3, 2)]
    [InlineData("E1", 2026, 3, 5)]
    public void The_1904_fixture_serials_name_the_dates_section_4_4_gives_them(
        string reference,
        int year,
        int month,
        int day)
    {
        Parts(Run1904(), reference, DateSystem.Date1904).ShouldBe(new DateParts(year, month, day, 0));
    }

    [Fact]
    public void The_date_system_comes_off_workbookPr()
    {
        // The one attribute that decides what every serial in the file means (§4.4). Absent means
        // 1900 — the fixtures differ in exactly this and in nothing else.
        Run1900().Workbook.ShouldNotBeNull().DateSystem.ShouldBe(DateSystem.Date1900);
        Run1904().Workbook.ShouldNotBeNull().DateSystem.ShouldBe(DateSystem.Date1904);
    }

    [Fact]
    public void Serial_zero_is_day_zero_under_1900_and_a_real_date_under_1904()
    {
        // The clearest single difference between the systems, and the one a reader that ignored
        // @date1904 would get wrong in a way no other cell shows: the same stored 0 is a day
        // number no calendar has under one system and 1 January 1904 under the other.
        Parts(Run1900(), "A1", DateSystem.Date1900).Day.ShouldBe(0);
        Parts(Run1904(), "A1", DateSystem.Date1904).ShouldBe(new DateParts(1904, 1, 1, 0));
    }

    [Fact]
    public void The_two_fixtures_probe_cells_name_the_same_day_1462_serials_apart()
    {
        // The 1 462-day offset, asserted between the two committed workbooks rather than as a
        // constant on one side: E1 of each is the same calendar day.
        double under1900 = Serial(Run1900(), "E1");
        double under1904 = Serial(Run1904(), "E1");

        (under1900 - under1904).ShouldBe(DateSerial.EpochOffsetDays);
        DateSerial.SerialToDateParts(under1900, DateSystem.Date1900)
            .ShouldBe(DateSerial.SerialToDateParts(under1904, DateSystem.Date1904));
    }

    [Theory]

    // §4.4's inverse under the 1900 system. B2 is the proof that serial 60 is never produced:
    // 1900-02-28 maps to 59, and the next real day maps to 61.
    [InlineData("A2", 61)]
    [InlineData("B2", 59)]
    public void A_t_d_cell_converts_through_the_1900_inverse(string reference, double serial)
    {
        Serial(Run1900(), reference).ShouldBe(serial);
    }

    [Theory]

    // Under 1904 the inverse produces serial 0 for the epoch itself — a value the 1900 inverse
    // can never produce, because its day zero has no calendar date.
    [InlineData("A2", 0)]
    [InlineData("B2", 1)]
    public void A_t_d_cell_converts_through_the_1904_inverse(string reference, double serial)
    {
        Serial(Run1904(), reference).ShouldBe(serial);
    }

    [Fact]
    public void Neither_fixture_reports_a_deviation()
    {
        // Every value in both workbooks is inside its system's range, so §4.3's W1022 branch must
        // stay silent — otherwise a fixture that proves the mapping would also be proving the
        // failure path by accident.
        foreach (WorksheetRunResult run in new[] { Run1900(), Run1904() })
        {
            run.Has(ParseWarnings.IsoDateOutOfRange).ShouldBeFalse();
            run.HasFeature(Features.F_PARSE_DateSystems, FeatureStatus.Approximated).ShouldBeFalse();

            // Two t="d" cells each, each recorded where it was converted.
            run.Feature(Features.F_PARSE_DateSystems, FeatureStatus.Rendered).Count.ShouldBe(2);
        }
    }

    private static WorksheetRunResult Run1900() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.Date1900Serial60));

    private static WorksheetRunResult Run1904() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.Date1904));

    private static DateParts Parts(WorksheetRunResult run, string reference, DateSystem system) =>
        DateSerial.SerialToDateParts(Serial(run, reference), system).ShouldNotBeNull();

    private static double Serial(WorksheetRunResult run, string reference) =>
        run.Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Single(cell => string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal))
            .Value.ShouldBeOfType<CellValue.Number>().Value;
}
