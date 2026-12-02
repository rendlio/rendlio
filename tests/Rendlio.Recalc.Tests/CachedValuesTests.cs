using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §2.1–§2.2 and §2.6 over hand-built models: the counts, the per-sheet W6001, the per-cell
/// occurrences, and the <c>formulas</c> block. Model-level rather than fixture-level on purpose —
/// the shapes asserted here (several sheets, a sheet with nothing missing beside one that has
/// three) are cheap to state as a model and expensive to state as bytes.
/// </summary>
public sealed class CachedValuesTests
{
    [Fact]
    public void A_workbook_with_no_formulas_reports_nothing()
    {
        ReportBuilder report = Builder();

        CachedValues.ReportOffMode(Workbook(Sheet("S", Literal(1, 1, 5))), report)
            .ShouldBe(new FormulaReport(0, 0, RecalcMode.Off, null));

        Build(report).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Every_formula_cell_counts_whether_or_not_it_cached_a_value()
    {
        // §2.1 step 1: "Increment formulas.cellsTotal for each formula cell encountered" — before
        // §2.2 asks whether the value is there.
        ReportBuilder report = Builder();

        CachedValues.ReportOffMode(
                Workbook(Sheet("S", Cached(1, 1), Cached(1, 2), Missing(2, 1))),
                report)
            .ShouldBe(new FormulaReport(3, 1, RecalcMode.Off, null));
    }

    [Fact]
    public void A_literal_cell_is_never_counted()
    {
        // A cell with a value and no formula is not a formula cell — including a member of an
        // array range, which FS-01 §4.5 rule 2 leaves without an `f`.
        ReportBuilder report = Builder();

        CachedValues.ReportOffMode(Workbook(Sheet("S", Literal(1, 1, 7), Literal(1, 2, 8))), report)
            .CellsTotal.ShouldBe(0);
    }

    [Fact]
    public void One_W6001_carries_the_sheets_own_count()
    {
        // §2.2 step 4: "one warning W6001 per sheet that has at least one such cell (the
        // per-sheet count goes into the message template)". Three cells, one warning, the count
        // in the message.
        ReportBuilder report = Builder();
        CachedValues.ReportOffMode(
            Workbook(Sheet("Sheet1", Missing(1, 1), Missing(2, 1), Missing(3, 1))),
            report);

        ReportWarning warning = Build(report).Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(RecalcWarnings.MissingCachedResult);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            "Sheet 'Sheet1': 3 formula cell(s) have no cached result and were rendered empty");
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Sheet1");
    }

    [Fact]
    public void Each_affected_sheet_gets_its_own_warning_and_the_clean_ones_get_none()
    {
        // "Per sheet that has at least one such cell": three sheets, two affected, two warnings —
        // in workbook order, because that is the order §3's determinism rule fixes.
        ReportBuilder report = Builder();
        FormulaReport formulas = CachedValues.ReportOffMode(
            Workbook(
                Sheet("First", Missing(1, 1)),
                Sheet("Clean", Cached(1, 1)),
                Sheet("Third", Missing(1, 1), Missing(1, 2))),
            report);

        formulas.ShouldBe(new FormulaReport(4, 3, RecalcMode.Off, null));

        IReadOnlyList<ReportWarning> warnings = Build(report).Warnings;
        warnings.Count.ShouldBe(2);
        warnings.Select(static warning => warning.Location?.Sheet).ShouldBe(["First", "Third"]);
        warnings[0].Message.ShouldContain("1 formula cell(s)");
        warnings[1].Message.ShouldContain("2 formula cell(s)");
    }

    [Fact]
    public void Each_missing_cell_is_one_skipped_occurrence_at_its_own_reference()
    {
        // §2.2 step 3: "Record one occurrence of feature F-REC-missing-cache with status skipped
        // and location {sheet, ref}". The locations are the A1 references, not indices.
        ReportBuilder report = Builder();
        CachedValues.ReportOffMode(
            Workbook(Sheet("S", Missing(1, 1), Missing(2, 28), Missing(3, 16_384))),
            report);

        FeatureEntry entry = Build(report).Features
            .Single(static feature => string.Equals(feature.Id, "F-REC-missing-cache", StringComparison.Ordinal));

        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Count.ShouldBe(3);
        entry.LocationsTruncated.ShouldBeFalse();
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1", "AB2", "XFD3"]);
        entry.Locations.Select(static location => location.Sheet).ShouldAllBe(static sheet => sheet == "S");
    }

    [Fact]
    public void Occurrences_past_the_cap_keep_counting_and_set_the_truncation_flag()
    {
        // FS-09 §2's cap, reached through §2.2's own occurrences: "first 20 locations retained
        // per the compat-report contract". The count must not stop with the locations.
        ReportBuilder report = Builder();
        Cell[] cells = [.. Enumerable.Range(1, 25).Select(row => Missing(row, 1))];

        CachedValues.ReportOffMode(Workbook(Sheet("S", cells)), report).CachedMissing.ShouldBe(25);

        FeatureEntry entry = Build(report).Features
            .Single(static feature => string.Equals(feature.Id, "F-REC-missing-cache", StringComparison.Ordinal));

        entry.Count.ShouldBe(25);
        entry.Locations.Count.ShouldBe(ReportBuilder.MaxLocations);
        entry.LocationsTruncated.ShouldBeTrue();
    }

    [Fact]
    public void A_missing_cached_value_is_never_unsupported()
    {
        // §2.2: "This condition alone never raises the exit code above 1: it is an input-data
        // deficiency, not an engine capability gap, so it is not classified unsupported."
        ReportBuilder report = Builder();
        CachedValues.ReportOffMode(Workbook(Sheet("S", Missing(1, 1))), report);

        CompatibilityReport built = Build(report);
        built.Features.ShouldAllBe(static feature => feature.Status != FeatureStatus.Unsupported);
        built.Result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_occurrence_carries_one_detail_for_the_whole_aggregate()
    {
        // FS-09 §6 keeps the first non-null detail per (feature, status), so the wording has to be
        // one string rather than one per cell — otherwise which one the report shows depends on
        // read order.
        ReportBuilder report = Builder();
        CachedValues.ReportOffMode(Workbook(Sheet("S", Missing(1, 1), Missing(2, 1))), report);

        Build(report).Features
            .Single(static feature => string.Equals(feature.Id, "F-REC-missing-cache", StringComparison.Ordinal))
            .Detail.ShouldBe(CachedValues.MissingCacheDetail);
    }

    [Fact]
    public void Off_mode_never_reports_a_closure_size()
    {
        // §2.6: "closureSize is omitted in off mode." It is strict-v1's number and nothing here
        // can produce one.
        CachedValues.ReportOffMode(Workbook(Sheet("S", Cached(1, 1))), Builder())
            .ClosureSize.ShouldBeNull();
    }

    [Fact]
    public void The_arguments_are_validated_at_the_boundary()
    {
        Should.Throw<ArgumentNullException>(() => CachedValues.ReportOffMode(null!, Builder()));
        Should.Throw<ArgumentNullException>(() => CachedValues.ReportOffMode(Workbook(), null!));
    }

    private static ReportBuilder Builder() =>
        new(ParseWarnings.Messages.Combine(RecalcWarnings.Messages));

    private static CompatibilityReport Build(ReportBuilder builder) => builder.Build(new ReportEnvelope(
        // Qualified: FS-11 §4 names the external engine's identity record `EngineInfo` too, and
        // Rendlio.Recalc.EngineInfo wins the name lookup from inside Rendlio.Recalc.Tests. The two
        // are different things — Rendlio Sheets' own identity in the report envelope, and the
        // third-party engine's — so the report's is spelled out here.
        new Rendlio.Report.EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        [],
        ReportMode.Diagnose,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero));

    private static WorkbookModel Workbook(params Sheet[] sheets) =>
        new(DateSystem.Date1900, sheets, [], null, WorkbookDetections.None);

    private static Sheet Sheet(string name, params Cell[] cells) => new(
        Index: 0,
        SheetId: 1,
        name,
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        SheetFormat.Unspecified,
        Columns: [],

        // Grouped into rows the way the parse leaves them: sparse, ascending, one entry per row
        // index. §2.2's retained locations follow this order.
        Rows: [.. cells.GroupBy(static cell => cell.Ref.Row1)
            .OrderBy(static group => group.Key)
            .Select(static group => new Row(
                group.Key,
                HeightPt: null,
                Hidden: false,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                [.. group.OrderBy(static cell => cell.Ref.Col1)]))],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);

    private static Cell Cached(int row, int column) => new(
        new CellRef(row, column),
        new CellValue.Number(1),
        XfIndex: 0,
        new CellFormula(FormulaKind.Normal, HasCachedValue: true, Text: null));

    private static Cell Missing(int row, int column) => new(
        new CellRef(row, column),
        CellValue.Blank.Instance,
        XfIndex: 0,
        new CellFormula(FormulaKind.Normal, HasCachedValue: false, Text: null));

    private static Cell Literal(int row, int column, double value) =>
        new(new CellRef(row, column), new CellValue.Number(value), XfIndex: 0, Formula: null);
}
