using System.Buffers.Binary;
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
    private const string Fixture = "LAY/default-paper";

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

    [Fact]
    public void A_png_page_has_the_size_of_the_default_paper()
    {
        CliRun.Of(
            "sheets", "convert", CliTestPaths.FixtureInput(Fixture), "-o", _scratch,
            "--format", "png", "--dpi", "96", CliGrammar.DefaultPaperOption, "a4")
            .ExitCode.ShouldBeLessThanOrEqualTo(1);

        // 96 pixels to the inch: A4 is 793.7 x 1122.5, Letter 816 x 1056 and Legal 816 x 1344.
        Enumerable.Range(1, 6).Select(page => PngSize(Path.Combine(_scratch, $"input-{page}.png")))
            .ShouldBe([(794, 1123), (1123, 794), (794, 1123), (816, 1056), (794, 1123), (816, 1344)]);
    }

    [Fact]
    public void A_split_set_and_a_range_print_on_the_default_paper_too()
    {
        CliRun.Of(
            "sheets", "convert", CliTestPaths.FixtureInput(Fixture), "-o", _scratch,
            CliGrammar.SplitSheetsOption, "--sheets", "NoCode,CodeZero,Legal", "--range", "CodeZero!A1:B2",
            CliGrammar.DefaultPaperOption, "a5")
            .ExitCode.ShouldBeLessThanOrEqualTo(1);

        MediaBoxes("input-01-NoCode.pdf").ShouldBe(["595x420"]);
        MediaBoxes("input-02-CodeZero.pdf").ShouldBe(["420x595"]);
        MediaBoxes("input-05-Legal.pdf").ShouldBe(["612x1008"]);
    }

    [Fact]
    public void A_deterministic_run_repeats_its_bytes_and_asking_for_Letter_changes_none()
    {
        byte[] unasked = Deterministic();

        Deterministic(CliGrammar.DefaultPaperOption, "letter").ShouldBe(unasked);

        byte[] onA4 = Deterministic(CliGrammar.DefaultPaperOption, "a4");
        Deterministic(CliGrammar.DefaultPaperOption, "a4").ShouldBe(onA4);
        PdfTrailer.DocumentIds(onA4).ShouldNotBe(PdfTrailer.DocumentIds(unasked));
    }

    private byte[] Deterministic(params string[] options)
    {
        string output = Path.Combine(_scratch, "deterministic.pdf");
        CliRun.Of(
            [
                "sheets", "convert", CliTestPaths.FixtureInput(Fixture),
                "-o", output, CliGrammar.DeterministicOption, .. options,
            ])
            .ExitCode.ShouldBeLessThanOrEqualTo(1);
        return File.ReadAllBytes(output);
    }

    private (string[] Pages, string? Option) Convert(params string[] options)
    {
        string output = Path.Combine(_scratch, "out.pdf");
        string report = Path.Combine(_scratch, "report.json");
        var run = CliRun.Of(
        [
            "sheets", "convert", CliTestPaths.FixtureInput(Fixture),
            "-o", output, "--report", report, .. options,
        ]);
        run.ExitCode.ShouldBeLessThanOrEqualTo(1, run.Diagnostics);
        run.Diagnostics.ShouldNotContain("W3001");

        using var document = JsonDocument.Parse(File.ReadAllBytes(report));
        return (MediaBoxes("out.pdf"), document.RootElement.GetProperty("options").GetProperty("defaultPaper").GetString());
    }

    private string[] MediaBoxes(string file) =>
    [
        .. MediaBox().Matches(Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(_scratch, file))))
            .Select(static box => Whole(box.Groups[1].Value) + "x" + Whole(box.Groups[2].Value)),
    ];

    /// <summary>The width and height a PNG's IHDR states.</summary>
    private static (int Width, int Height) PngSize(string path)
    {
        ReadOnlySpan<byte> bytes = File.ReadAllBytes(path);
        return (BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..]));
    }

    private static string Whole(string points) =>
        Math.Round(double.Parse(points, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]")]
    private static partial Regex MediaBox();
}
