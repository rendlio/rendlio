using System.Text.Json.Nodes;

namespace Rendlio.Cli.Tests;

/// <summary>
/// One stray cell far down a sheet, from the command line, over <c>LAY/stray-cell</c>: the document comes out where
/// a print area leaves the cell aside, and where it does not, what the refusal tells the reader to do works.
/// </summary>
/// <remarks>
/// <c>StrayCellFixtureTests</c> holds the number of pages to Excel's. Here is what a person sees: the exit code, the
/// line that names the range, and that no file is left behind.
/// </remarks>
public sealed class StrayCellCliTests
{
    private const string Prefix = "rendlio-stray-cell-";

    /// <summary>FS-10 §4's row for a limit.</summary>
    private const int ResourceLimit = 4;

    [Fact]
    public void A_letter_in_the_last_cell_of_a_sheet_does_not_cost_the_document()
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert("input.xlsx", output);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        output.ShouldBeADocument();

        // Eight sheets of one page, but for the one whose area has two ranges.
        JsonNode report = Read(output.ReportPath);
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(9);
        Codes(report).ShouldNotContain("W8108");
        Codes(report).ShouldNotContain("W8113");
    }

    [Fact]
    public void Where_the_sheet_prints_as_far_as_the_letter_the_refusal_names_the_range_and_leaves_no_file()
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert("input-last-row.xlsx", output);

        run.ExitCode.ShouldBe(ResourceLimit);
        output.ShouldBeEmpty("a document that is refused leaves none behind.");
        run.Diagnostics.ShouldContain(
            "Pagination reached 20972 pages; limit is 10000 (RENDLIO_MAX_PAGES) at LastRow!A1:E1048576 [W8113]");
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Range);
        run.Diagnostics.ShouldNotContain(ConvertCommand.Remedy.Limit);

        // A program reads the same place in the report: the far corner of the range is the letter.
        JsonNode at = Read(output.ReportPath)["warnings"]!.AsArray()
            .Single(static warning => warning!["code"]!.GetValue<string>() == "W8113")!["location"]!;
        at["sheet"]!.GetValue<string>().ShouldBe("LastRow");
        at["ref"]!.GetValue<string>().ShouldBe("A1:E1048576");
    }

    // The remedy that the refusal names, on the two workbooks that it refuses. A range over every row is whole
    // columns and ends with their content; that of column A is the letter in the last row, so there it is B to E.
    [Theory]
    [InlineData("input-last-row.xlsx", "LastRow!A1:E32")]
    [InlineData("input-last-row.xlsx", "LastRow!B1:E1048576")]
    [InlineData("input-one-row-short.xlsx", "OneRowShort!A1:E32")]
    [InlineData("input-one-row-short.xlsx", "OneRowShort!A1:E1048576")]
    public void A_smaller_range_prints_the_page_that_was_refused(string workbook, string range)
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(workbook, output, CliGrammar.RangeOption, range);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        output.ShouldBeADocument();
        Read(output.ReportPath)["pages"]!["count"]!.GetValue<int>().ShouldBe(1);
    }

    private static CliRun Convert(string workbook, DocumentOutput output, params string[] options) =>
        CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            SheetExportFixtureRegeneration.FixtureFile("LAY/stray-cell", workbook),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            output.ReportPath,
            .. options,
        ]);

    private static string[] Codes(JsonNode report) =>
        [.. report["warnings"]!.AsArray().Select(static warning => warning!["code"]!.GetValue<string>())];

    private static JsonNode Read(string path) =>
        JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidOperationException($"{path} is not JSON.");
}
