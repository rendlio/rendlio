using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Sheets.Tests;

/// <summary>
/// The same workbook with the same options gives the same files and the same report as the command line (FS-14 §1).
/// The command line runs on .NET 10, so on .NET 8 this also holds the two frameworks together.
/// </summary>
public sealed class CommandLineParityTests
{
    private static readonly DateOnly Day = new(2026, 12, 29);
    private static readonly string ProfileFile = Path.Combine(Programs.Root, "spec", "regional-profiles", "fr-CH.json");

    // Each option of FS-14 §4 once, on both sides, for one workbook with four sheets.
    private static readonly (string Name, SheetsConversionOptions Options, string[] Arguments)[] Cases =
    [
        ("none", new(), []),
        ("pdfa", new() { Format = SheetsOutputFormat.PdfA2b }, ["--format", "pdfa"]),
        ("pages", new() { Pages = "4,1-2" }, ["--pages", "4,1-2"]),
        ("sheets", new() { Sheets = ["Hidden", "First"] }, ["--sheets", "Hidden,First"]),
        ("active", new() { ActiveSheetOnly = true }, ["--active-sheet"]),
        ("ranges", new() { PrintAreas = ["First!A1:B5", "First!C1:C9"] }, ["--range", "First!A1:B5", "--range", "First!C1:C9"]),
        ("split", new() { SplitSheets = true }, ["--split-sheets"]),
        ("paper", new() { DefaultPaper = SheetsPaperSize.A4 }, ["--default-paper", "a4"]),
        ("png", new() { Format = SheetsOutputFormat.Png, Dpi = 96, PngFileNamePattern = "{page}of{pages}.png" }, ["--format", "png", "--dpi", "96", "--png-pattern", "{page}of{pages}.png"]),
        ("title", new() { Title = "İstanbul & <co>" }, ["--title", "İstanbul & <co>"]),
        ("culture", new() { Culture = "de-CH" }, ["--culture", "de-CH"]),
        ("profile", new() { RegionalProfile = "de-CH" }, ["--regional-profile", "de-CH"]),
        ("profile file", new() { RegionalProfilePath = ProfileFile }, ["--regional-profile", ProfileFile]),
        ("fonts", new() { FontDirectories = [Path.Combine(Programs.Root, "src", "Rendlio.Text", "Assets", "Fonts")] }, ["--fonts-dir", Path.Combine(Programs.Root, "src", "Rendlio.Text", "Assets", "Fonts")]),
        ("system", new() { UseSystemFonts = true }, ["--use-system-fonts"]),
        ("recalculate", new() { Recalculate = SheetsRecalculation.Off }, ["--recalculate", "off"]),
        ("limits", new() { Timeout = TimeSpan.FromMinutes(2), MaxMemoryMegabytes = 8000 }, ["--timeout", "120", "--max-memory", "8000"]),
    ];

    // What every run here has, and what the library has no option for: FS-14 §4 says of each why.
    private static readonly string[] EveryRun = ["--output", "--report", "--deterministic", "--reference-date"];
    private static readonly string[] NotInTheLibrary = ["--emit-ir", "--quiet", "--verbose", "--log-json"];

    [Fact]
    public void Every_option_the_command_line_has_is_here_or_is_left_out_on_purpose()
    {
        using var spec = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(Programs.Root, "spec", "fixtures", "PARSE", "cli-spec-snapshot", "cli-spec.json")));
        string[] commandLine =
        [
            .. spec.RootElement.GetProperty("commands").EnumerateArray()
                .Single(static command => command.GetProperty("name").GetString() == "convert")
                .GetProperty("options").EnumerateArray()
                .Select(static option => option.GetProperty("long").GetString()!)
                .Order(StringComparer.Ordinal),
        ];

        Cases.SelectMany(static one => one.Arguments)
            .Where(static argument => argument.StartsWith("--", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Concat(EveryRun)
            .Concat(NotInTheLibrary)
            .Order(StringComparer.Ordinal)
            .ShouldBe(commandLine);
    }

    [Fact]
    public void Every_option_means_what_it_means_on_the_command_line()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();

        Differences(folder, Cases.Select(one => (one.Name, workbook, one.Options, one.Arguments))).ShouldBeEmpty();
    }

    /// <summary>
    /// A workbook that a program saved without results, in every mode, under the Turkish settings of these tests. Where the
    /// formula library is not built both sides say so, and with <c>strict-v1</c> neither writes a document.
    /// </summary>
    [Fact]
    public void Formulas_are_calculated_as_on_the_command_line()
    {
        string workbook = Path.Combine(Programs.Root, "spec", "fixtures", "REC", "calculated-page", "input.xlsx");
        using var folder = new Folder();

        Differences(
            folder,
            [
                ("auto", workbook, new(), []),
                ("off", workbook, new() { Recalculate = SheetsRecalculation.Off }, ["--recalculate", "off"]),
                ("strict", workbook, new() { Recalculate = SheetsRecalculation.Strict }, ["--recalculate", "strict-v1"]),
                ("german", workbook, new() { Recalculate = SheetsRecalculation.Auto, Culture = "de-CH" }, ["--recalculate", "auto", "--culture", "de-CH"]),
            ]).ShouldBeEmpty();
    }

    [Fact]
    public void Every_twelfth_workbook_of_the_fixtures_converts_to_the_same_bytes()
    {
        string[] workbooks =
        [
            .. Directory.EnumerateFiles(Path.Combine(Programs.Root, "spec", "fixtures"), "*.xls?", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal)
                .Where(static (_, index) => index % 12 == 0),
        ];
        workbooks.Length.ShouldBeGreaterThan(20);

        using var folder = new Folder();
        Differences(folder, workbooks.Select((workbook, index) => ($"{index}", workbook, new SheetsConversionOptions(), Array.Empty<string>())))
            .ShouldBeEmpty();
    }

    private static string[] Differences(
        Folder folder,
        IEnumerable<(string Name, string Workbook, SheetsConversionOptions Options, string[] Arguments)> runs)
    {
        ConcurrentBag<string> found = [];
        Parallel.ForEach(runs, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 8) }, run =>
        {
            string ours = folder.Inner(run.Name + "-library");
            string theirs = folder.Inner(run.Name + "-command");
            string reportPath = folder.At(run.Name + ".json");
            bool set = run.Options.SplitSheets || run.Options.Format == SheetsOutputFormat.Png;

            (int code, string report) = Convert(
                run.Workbook,
                set ? ours : Path.Combine(ours, "out.pdf"),
                run.Options with { Deterministic = true, ReferenceDate = Day });
            int exitCode = Programs.Convert(
                [run.Workbook, "--output", set ? theirs : Path.Combine(theirs, "out.pdf"), "--deterministic", "--reference-date", "2026-12-29", "--report", reportPath, .. run.Arguments]);

            if (code != exitCode)
            {
                found.Add($"{run.Name} {run.Workbook}: status {code}, exit code {exitCode}");
            }

            if (WithoutTimes(report) != WithoutTimes(File.ReadAllText(reportPath)))
            {
                found.Add($"{run.Name} {run.Workbook}: the report");
            }

            string[] names = Names(ours);
            if (!names.SequenceEqual(Names(theirs)) || (code <= 2 && names.Length == 0))
            {
                found.Add($"{run.Name} {run.Workbook}: files {string.Join(' ', names)} and {string.Join(' ', Names(theirs))}");
                return;
            }

            foreach (string name in names)
            {
                if (!File.ReadAllBytes(Path.Combine(ours, name)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(theirs, name))))
                {
                    found.Add($"{run.Name} {run.Workbook}: {name}");
                }
            }
        });

        return [.. found];
    }

    private static (int Code, string Report) Convert(string workbook, string output, SheetsConversionOptions options)
    {
        try
        {
            SheetsConversionResult result = SheetsConverter.Convert(workbook, output, options);
            return ((int)result.Status, result.Report.ToJson());
        }
        catch (SheetsConversionException exception)
        {
            return ((int)exception.Report.Status, exception.Report.ToJson());
        }
    }

    private static string[] Names(string folder) =>
        [.. Directory.EnumerateFiles(folder).Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

    // The times are the one part of a report that is not a function of the workbook and the options (FS-09 §2).
    private static string WithoutTimes(string report) =>
        Regex.Replace(report, "\"(parse|layout|render|total)Ms\": [^,\n]+", "\"$1Ms\"");
}
