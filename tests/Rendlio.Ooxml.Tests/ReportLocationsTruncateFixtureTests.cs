using Rendlio.Model;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/report-locations-truncate</c>, run <b>end to end</b> — the expectation
/// its README recorded for "once parsing lands".
/// </summary>
/// <remarks>
/// <para>The fixture's 25 occurrences used to be fed into a <see cref="ReportBuilder"/> by hand
/// (<c>Rendlio.Report.Tests.LocationsTruncateFixtureTests</c>, which still asserts the serialized
/// cap against the published schema). That proved the accumulator truncates; it could not prove
/// that a workbook of 25 cells produces 25 occurrences, because nothing read the workbook. Now
/// the bytes go through the parse and FS-11 §2.2, and the cap is asserted on what the pipeline
/// actually emitted.</para>
/// <para>The construct is FS-11's on purpose: 25 formula cells with no cached <c>v</c>, whose
/// treatment is specified — rendered empty, status <c>skipped</c> — rather than inferred.</para>
/// </remarks>
public sealed class ReportLocationsTruncateFixtureTests
{
    private const string SheetName = "Truncate";

    [Fact]
    public void Twenty_five_cells_become_twenty_five_occurrences_and_twenty_locations()
    {
        // FS-09 §2 and §6: `count` keeps counting past the cap, `locations` stops at 20, and
        // `locationsTruncated` says so. All three from one read of the committed bytes.
        FeatureEntry entry = Run().Feature(Features.F_REC_MissingCache, FeatureStatus.Skipped);

        entry.Count.ShouldBe(25);
        entry.Locations.Count.ShouldBe(ReportBuilder.MaxLocations);
        entry.LocationsTruncated.ShouldBeTrue();
    }

    [Fact]
    public void The_retained_locations_are_the_first_twenty_cells_ordinal_ordered()
    {
        // FS-09 §6 retains in recording order and emits in sorted order, so A1..A20 come back
        // ordinal-sorted: A1, A10..A19, A2, A20. Spelled out rather than described, because the
        // ordering rule is the thing FS-09 OPEN-3 is still open about and a change to it should
        // read as a diff here.
        FeatureEntry entry = Run().Feature(Features.F_REC_MissingCache, FeatureStatus.Skipped);

        entry.Locations.Select(static location => location.Ref).ShouldBe(
        [
            "A1", "A10", "A11", "A12", "A13", "A14", "A15", "A16", "A17", "A18", "A19",
            "A2", "A20", "A3", "A4", "A5", "A6", "A7", "A8", "A9",
        ]);

        entry.Locations.Select(static location => location.Sheet)
            .ShouldAllBe(static sheet => sheet == SheetName);
    }

    [Fact]
    public void Every_cell_is_blank_and_the_report_counts_them_all()
    {
        // The model side of the same fact: §4.5 rule 3 makes each of the 25 cells Blank with no
        // cached value, and FS-11 §2.6's block counts every one of them.
        WorksheetRunResult run = Run();

        IReadOnlyList<Cell> cells = [.. run.Only.Sheet.Rows.SelectMany(static row => row.Cells)];
        cells.Count.ShouldBe(25);
        cells.ShouldAllBe(static cell => cell.Value == CellValue.Blank.Instance);
        cells.ShouldAllBe(static cell => cell.Formula!.HasCachedValue == false);

        run.Formulas.ShouldBe(new FormulaReport(25, 25, RecalcMode.Off, null));
    }

    [Fact]
    public void The_whole_sheet_earns_exactly_one_W6001_carrying_the_count()
    {
        // FS-11 §2.2 step 4 at scale: twenty-five affected cells on one sheet are one warning,
        // not twenty-five, and the count the operator needs is in the message rather than in the
        // length of the warnings array.
        WorksheetRunResult run = Run();

        run.Count(RecalcWarnings.MissingCachedResult).ShouldBe(1);
        run.Warning(RecalcWarnings.MissingCachedResult).Message.ShouldBe(
            "Sheet 'Truncate': 25 formula cell(s) have no cached result and were rendered empty");
    }

    [Fact]
    public void The_workbook_also_asks_for_a_full_recalculation_and_says_so_once()
    {
        // The fixture's calcPr carries @fullCalcOnLoad="1", so FS-11 §2.3 condition 1 holds too.
        // Asserted rather than ignored: two independent FS-11 findings on one workbook must still
        // be one W6001 and one W6002.
        WorksheetRunResult run = Run();

        run.Count(RecalcWarnings.ValuesMayBeStale).ShouldBe(1);
        run.Feature(Features.F_REC_StaleDetect, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Staleness.ShouldNotBeNull().FullCalcOnLoad.ShouldBeTrue();
    }

    [Fact]
    public void Twenty_five_missing_cached_values_still_exit_one()
    {
        // FS-11 §2.2: the condition "alone never raises the exit code above 1", however many
        // cells it affects. W6002 is informational and cannot raise it either.
        Run().ExitCode.ShouldBe(1);
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput("PARSE/report-locations-truncate"));
}
