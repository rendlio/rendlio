using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2's <c>--default-paper</c> from the command line to the pages of the PDF and the report's options,
/// over <c>LAY/default-paper</c>.
/// </summary>
public sealed partial class DefaultPaperCommandTests : IDisposable
{
    private readonly string _scratch = Path.Combine(
        Path.GetTempPath(),
        "rendlio-cli-default-paper-" + Guid.NewGuid().ToString("N"));

    public DefaultPaperCommandTests()
    {
        Directory.CreateDirectory(_scratch);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Fact]
    public void Without_the_option_the_pages_are_Letter_and_the_report_says_so()
    {
        (string[] pages, string? option) = Convert();

        // NoPageSetup, NoCode (landscape), CodeZero, LetterSmall, A4Small, Legal.
        pages.ShouldBe(["612x792", "792x612", "612x792", "612x792", "595x842", "612x1008"]);
        option.ShouldBe("letter");
    }

    [Fact]
    public void With_a4_only_the_sheets_that_name_no_paper_change()
    {
        (string[] pages, string? option) = Convert(CliGrammar.DefaultPaperOption, "a4");

        pages.ShouldBe(["595x842", "842x595", "595x842", "612x792", "595x842", "612x1008"]);
        option.ShouldBe("a4");
    }

    private (string[] Pages, string? Option) Convert(params string[] options)
    {
        string output = Path.Combine(_scratch, "out.pdf");
        string report = Path.Combine(_scratch, "report.json");
        var run = CliRun.Of(
        [
            "sheets", "convert", CliTestPaths.FixtureInput("LAY/default-paper"),
            "-o", output, "--report", report, .. options,
        ]);
        run.ExitCode.ShouldBeLessThanOrEqualTo(1, run.Diagnostics);
        run.Diagnostics.ShouldNotContain("W3001");

        string[] pages =
        [
            .. MediaBox().Matches(Encoding.Latin1.GetString(File.ReadAllBytes(output)))
                .Select(static box => Whole(box.Groups[1].Value) + "x" + Whole(box.Groups[2].Value)),
        ];
        using var document = JsonDocument.Parse(File.ReadAllBytes(report));
        return (pages, document.RootElement.GetProperty("options").GetProperty("defaultPaper").GetString());
    }

    private static string Whole(string points) =>
        Math.Round(double.Parse(points, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]")]
    private static partial Regex MediaBox();
}
