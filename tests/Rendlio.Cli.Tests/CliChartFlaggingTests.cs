using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Rendlio.Charts;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-05 §12 as a user reads it: what the reports of <c>convert</c> and <c>diagnose</c> say of a chart that is
/// drawn, of one that is not, and of every chart of a run that ended before it made a page.
/// </summary>
public sealed class CliChartFlaggingTests : IDisposable
{
    /// <summary>Eight chart parts on one sheet, one for each family and combination; see its README.</summary>
    private const string Fixture = "CHT/detect-families";

    /// <summary>Four doughnuts, which are drawn, and three pies of a pie, which are not.</summary>
    private const string Mixed = "CHT/doughnut-ofpie";

    private readonly string _scratch = Directory.CreateTempSubdirectory("rendlio-cli-charts-").FullName;

    /// <summary>The commands that say the same.</summary>
    public static TheoryData<string> Commands => ["convert", "diagnose"];

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Theory]
    [MemberData(nameof(Commands))]
    public void Only_a_chart_that_is_not_drawn_is_called_not_rendered(string command)
    {
        JsonElement report = Run(command, CliTestPaths.FixtureInput(Mixed), out int exitCode);

        exitCode.ShouldBe(ReportStatus.UnsupportedContent.ToExitCode());

        string[] missing =
        [
            .. report.GetProperty("warnings").EnumerateArray()
                .Where(static warning => warning.GetProperty("code").GetString() == ChartWarnings.ChartNotRendered)
                .Select(static warning => warning.GetProperty("message").GetString()!),
        ];
        missing.Order(StringComparer.Ordinal).ShouldBe(
        [
            "Chart 'xl/charts/chart5.xml' (ofPieChart) not rendered.",
            "Chart 'xl/charts/chart6.xml' (ofPieChart) not rendered.",
            "Chart 'xl/charts/chart7.xml' (ofPieChart) not rendered.",
        ]);

        string[] parts =
        [
            .. Charts(report)
                .Where(static entry => entry.GetProperty("status").GetString() == FeatureStatus.Unsupported.ToToken()
                    && entry.GetProperty("detail").GetString() == ChartParts.NotRenderedDetail)
                .SelectMany(static entry => entry.GetProperty("locations").EnumerateArray())
                .Select(static location => location.GetProperty("objectId").GetString()!)
                .Distinct(StringComparer.Ordinal),
        ];
        parts.Order(StringComparer.Ordinal).ShouldBe(["xl/charts/chart5.xml", "xl/charts/chart6.xml", "xl/charts/chart7.xml"]);
    }

    /// <summary>
    /// Every chart row of the registry but eight: those are kinds that have a workbook of their own, which Excel saved,
    /// and no chart in this package.
    /// </summary>
    private static IEnumerable<string> InThePackage => Features.All
        .Where(static id => id.StartsWith("F-CHT-", StringComparison.Ordinal))
        .Except(
            [
                Features.F_CHT_Radar, Features.F_CHT_Stock, Features.F_CHT_Ofpie, Features.F_CHT_Bubble,
                Features.F_CHT_Surface, Features.F_CHT_3d, Features.F_CHT_Chartex, Features.F_CHT_Other,
            ],
            StringComparer.Ordinal);

    /// <summary>A sheet that cannot be read, or a sheet that the workbook has not got: no page was made, and every chart is named.</summary>
    [Theory]
    [InlineData("convert", true)]
    [InlineData("diagnose", true)]
    [InlineData("convert", false)]
    public void A_run_that_ends_before_its_pages_names_its_charts_and_calls_none_missing(string command, bool broken)
    {
        JsonElement report = Run(
            command,
            broken ? PackageWithUnparsableSheet() : CliTestPaths.FixtureInput(Fixture),
            out int exitCode,
            broken ? [] : ["--sheets", "No such sheet"]);

        exitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());

        // Every construct of the package, whose eight parts are read before the sheets.
        IReadOnlyList<JsonElement> charts = Charts(report);
        charts.Select(static entry => entry.GetProperty("id").GetString()).Order(StringComparer.Ordinal)
            .ShouldBe(InThePackage.Order(StringComparer.Ordinal));
        charts.ShouldAllBe(static entry =>
            entry.GetProperty("status").GetString() == FeatureStatus.Skipped.ToToken()
            && entry.GetProperty("detail").GetString() == ChartParts.RunEndedDetail);
        report.GetProperty("warnings").EnumerateArray()
            .ShouldNotContain(static warning => warning.GetProperty("code").GetString() == ChartWarnings.ChartNotRendered);
    }

    private static IReadOnlyList<JsonElement> Charts(JsonElement report) =>
    [
        .. report.GetProperty("features").EnumerateArray().Where(static feature =>
            feature.GetProperty("id").GetString()!.StartsWith("F-CHT-", StringComparison.Ordinal)),
    ];

    /// <summary>Runs one command over one workbook and reads its report back.</summary>
    private JsonElement Run(string command, string input, out int exitCode, params string[] options)
    {
        string path = Path.Combine(_scratch, command + ".json");
        string[] output = command == "convert" ? ["-o", Path.Combine(_scratch, "out.pdf")] : [];
        var run = CliRun.Of(["sheets", command, input, .. output, .. options, "--report", path]);

        exitCode = run.ExitCode;
        File.Exists(path).ShouldBeTrue(run.Diagnostics);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    /// <summary>
    /// The fixture's package with its one worksheet replaced by markup that is not well-formed,
    /// written into this class's scratch directory.
    /// </summary>
    /// <returns>The path of the assembled workbook.</returns>
    /// <remarks>
    /// One edit, and every other byte is the committed fixture's: the eight chart parts, the
    /// drawing that anchors them and the relationships that reach them are untouched, so a chart
    /// row this run does not carry was lost by the failure and not by the package. Not a fixture —
    /// nothing but this class reads it — so it needs no <c>spec/excel-verdicts.json</c> row, and it
    /// is the same construction <c>Rendlio.Engine.Tests.WorkbookLoadingTests</c> makes for the
    /// loader's own failure arm: transcribed rather than shared, because that is another assembly.
    /// </remarks>
    private string PackageWithUnparsableSheet()
    {
        const string SheetPart = "xl/worksheets/sheet1.xml";

        // Well-formedness rather than schema, because that is what `PartReader` fails a required
        // part on (W1004) — a schema-invalid but well-formed sheet parses to a model and warns.
        const string Unparsable =
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"""
            + """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
            + """<sheetData><row r="1"><c r="A1"><v>1</v></c>""";

        string path = Path.Combine(_scratch, "broken-sheet.xlsx");
        bool replaced = false;

        using (ZipArchive source = ZipFile.OpenRead(CliTestPaths.FixtureInput(Fixture)))
        using (FileStream file = File.Create(path))
        using (var target = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                bool sheet = string.Equals(entry.FullName, SheetPart, StringComparison.Ordinal);
                replaced |= sheet;

                using Stream reading = entry.Open();
                using Stream writing = target.CreateEntry(entry.FullName).Open();

                if (sheet)
                {
                    writing.Write(Encoding.UTF8.GetBytes(Unparsable));
                }
                else
                {
                    reading.CopyTo(writing);
                }
            }
        }

        replaced.ShouldBeTrue($"the package no longer carries {SheetPart}");

        return path;
    }
}
