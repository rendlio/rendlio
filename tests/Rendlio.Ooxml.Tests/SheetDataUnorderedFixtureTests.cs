using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/sheetdata-unordered</c> — the five assertions its <c>README.md</c>
/// states, now that FS-01 §3's streamed pass exists to make them executable.
/// </summary>
/// <remarks>
/// <para>This is the fixture behind <b>OPEN-9</b>, which the FS resolved to "tolerate <em>and</em>
/// warn": Excel 16.0.20228.20190 refuses to open either unordered workbook, so Rendlio rendering
/// them is a deliberate deviation and W1030 is what stops it being a silent one. The third input
/// is the control that keeps W1030 off the very common implicit-<c>@r</c> shape.</para>
/// <para><see cref="Fs01ProbeFixturePackageTests"/> already pins the packages themselves — that
/// the three still differ only in <c>sheetData</c>, and that each still carries the shape its row
/// of the probe table names. These tests are the other half: what the reader does with them.</para>
/// </remarks>
public sealed class SheetDataUnorderedFixtureTests
{
    private const string Fixture = "PARSE/sheetdata-unordered";
    private const string UnorderedRows = "input.xlsx";
    private const string UnorderedCells = "input-cells-unordered.xlsx";
    private const string ImplicitReferences = "input-implicit-r.xlsx";

    /// <summary>The sheet name all three inputs declare — what W1030's message quotes.</summary>
    private const string Sheet = "S";

    /// <summary>The grid every one of the three resolves to, whichever way its markup got there.</summary>
    private static readonly string[] ExpectedGrid = ["A1=11", "B1=12", "C1=13", "A2=20", "A3=30"];

    [Fact]
    public void Unordered_rows_are_normalised_by_a_stable_sort()
    {
        // README assertion 1. Rows emitted 3, 1, 2.
        WorksheetRunResult run = Run(UnorderedRows);

        Grid(run).ShouldBe(ExpectedGrid);
        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 2, 3]);
        run.Count(ParseWarnings.OutOfOrderRowsOrCells).ShouldBe(1);
        run.Warning(ParseWarnings.OutOfOrderRowsOrCells).Message.ShouldContain(Sheet);
    }

    [Fact]
    public void Unordered_cells_within_a_row_are_normalised_by_a_stable_sort()
    {
        // README assertion 2. Row 1's cells emitted C1, A1, B1 — one W1030 for the sheet, not one
        // for the row and another for the sheet.
        WorksheetRunResult run = Run(UnorderedCells);

        Grid(run).ShouldBe(ExpectedGrid);
        run.Count(ParseWarnings.OutOfOrderRowsOrCells).ShouldBe(1);
    }

    [Fact]
    public void Omitting_every_reference_resolves_the_same_grid_with_no_warning()
    {
        // README assertion 3, and the one that matters most in the wild: §3 makes omitting @r
        // "ordinary, in-contract input" that is "never" warned about. A reader made nervous by the
        // two inputs above would fire W1030 here and warn on files Excel opens happily.
        WorksheetRunResult run = Run(ImplicitReferences);

        Grid(run).ShouldBe(ExpectedGrid);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeTrue();
    }

    [Theory]
    [InlineData(UnorderedRows)]
    [InlineData(UnorderedCells)]
    public void An_unordered_workbook_renders_with_warnings_rather_than_being_refused(string input)
    {
        // README assertion 4: exit 1 (rendered with warnings), not 3 (invalid input). "Rendlio
        // renders what it can" — FS-00 §10 — where Excel refuses the file outright.
        WorksheetRunResult run = Run(input);

        run.Fault.ShouldBeNull();
        run.ExitCode.ShouldBe(1);
        run.Status.ShouldBe(ReportStatus.Warnings);
    }

    [Theory]
    [InlineData(UnorderedRows)]
    [InlineData(UnorderedCells)]
    [InlineData(ImplicitReferences)]
    public void The_same_bytes_produce_the_same_grid_and_the_same_report_twice(string input)
    {
        // README assertion 5: the sort is stable, so two runs agree. FS-01 §7 makes that a
        // contract rather than an observation.
        WorksheetRunResult first = Run(input);
        WorksheetRunResult second = Run(input);

        Grid(second).ShouldBe(Grid(first));
        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
    }

    private static WorksheetRunResult Run(string input) =>
        WorksheetRun.BuildFile(Path.Combine(RepoPaths.Fixture(Fixture), input));

    private static string[] Grid(WorksheetRunResult run) =>
    [
        .. run.Only.Sheet.Rows.SelectMany(static row => row.Cells).Select(static cell => string.Format(
            CultureInfo.InvariantCulture,
            "{0}{1}={2}",
            (char)('A' + cell.Ref.Col1 - 1),
            cell.Ref.Row1,
            cell.Value is CellValue.Number number
                ? number.Value.ToString("R", CultureInfo.InvariantCulture)
                : cell.Value.GetType().Name)),
    ];
}
