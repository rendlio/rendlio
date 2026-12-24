using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The commonest workbook there is: one with a date in Excel's own short format and nothing else to
/// report. The program ends with exit code 0, and the report still names the date format it chose
/// (FS-02 §16.3).
/// </summary>
public sealed class PlainDateExitZeroTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-plain-date-").FullName;
    private readonly string _input;

    /// <summary>
    /// Takes <c>PARSE/plain-excel-exit-0</c>, whose date carries a format of the user's own, and gives
    /// that cell what Excel writes for a date somebody simply typed: built-in id 14, and a column
    /// widened to hold it.
    /// </summary>
    public PlainDateExitZeroTests()
    {
        _input = Path.Combine(_directory, "dated.xlsx");
        File.Copy(CliTestPaths.FixtureInput("PARSE/plain-excel-exit-0"), _input);

        using ZipArchive package = ZipFile.Open(_input, ZipArchiveMode.Update);
        Replace(package, "xl/styles.xml", "<xf numFmtId=\"164\"", "<xf numFmtId=\"14\"");
        Replace(
            package,
            "xl/worksheets/sheet1.xml",
            "<sheetData>",
            "<cols><col min=\"1\" max=\"1\" width=\"10.7109375\" bestFit=\"1\" customWidth=\"1\"/></cols><sheetData>");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void A_workbook_with_a_plain_date_and_nothing_else_to_report_exits_0(string command)
    {
        string report = Path.Combine(_directory, "report.json");
        string output = Path.Combine(_directory, "dated.pdf");
        string[] destination = command == CliGrammar.Convert ? ["-o", output] : [];

        BinaryRun run = CliBinary.Spawn(["sheets", command, _input, "--report", report, .. destination]);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        File.Exists(output).ShouldBe(command == CliGrammar.Convert);

        using var document = JsonDocument.Parse(File.ReadAllText(report, Encoding.UTF8));
        (string? Code, string? Severity)[] warnings =
        [
            .. document.RootElement.GetProperty("warnings").EnumerateArray().Select(static warning => (
                warning.GetProperty("code").GetString(), warning.GetProperty("severity").GetString())),
        ];

        warnings.ShouldContain(
            (NumberFormatWarnings.BuiltInMachineComposed, WarningSeverity.Info.ToToken()),
            "the format was chosen for the reader, and the report says so whatever the exit code is.");
    }

    private static void Replace(ZipArchive package, string part, string old, string replacement)
    {
        ZipArchiveEntry entry = package.GetEntry(part).ShouldNotBeNull();
        string xml;
        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
        {
            xml = reader.ReadToEnd();
        }

        xml.ShouldContain(old, Case.Sensitive, $"the fixture's {part} is no longer the one this edits.");
        entry.Delete();
        using var writer = new StreamWriter(
            package.CreateEntry(part).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(xml.Replace(old, replacement, StringComparison.Ordinal));
    }
}
