using System.Diagnostics;
using Rendlio.Engine;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2, "A run never writes over its input": every way of naming the input workbook as an
/// output is exit 3, and the workbook's bytes are the ones it had.
/// </summary>
public sealed class InputIsNeverOverwrittenTests : IDisposable
{
    private const int InvalidUsage = 3;

    private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-own-input-").FullName;
    private readonly string _input;
    private readonly byte[] _before;

    public InputIsNeverOverwrittenTests()
    {
        _input = Path.Combine(_directory, "Book.xlsx");
        File.Copy(CliTestPaths.FixtureInput("PDF/workbook-to-pdf"), _input);
        _before = File.ReadAllBytes(_input);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>The spellings of the input that need no file-system support to try.</summary>
    public static TheoryData<string> Spellings => ["as typed", "relative", "other case", "dot segments"];

    [Theory]
    [MemberData(nameof(Spellings))]
    public void The_output_may_not_be_the_input(string spelling)
    {
        CliRun run = Convert("-o", Spell(spelling));

        Refused(run, "'-o ");
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public void The_report_may_not_be_the_input(string spelling)
    {
        CliRun run = Convert("-o", In("out.pdf"), "--report", Spell(spelling));

        Refused(run, "'--report ");
    }

    [Fact]
    public void The_IR_may_not_be_the_input() =>
        Refused(Convert("-o", In("out.pdf"), "--emit-ir", _input), "'--emit-ir ");

    [Fact]
    public void A_diagnose_report_may_not_be_the_input() =>
        Refused(CliRun.Of("sheets", "diagnose", _input, "--report", _input), "'--report ");

    [Fact]
    public void An_input_carrying_the_temp_name_of_the_output_is_not_deleted_as_a_leftover()
    {
        // FS-12 §10 item 1 deletes `<output>.rendlio-partial` before it writes.
        string input = In("out.pdf" + PartialOutputScope.PartialSuffix);
        File.Move(_input, input);

        var run = CliRun.Of("sheets", "convert", input, "-o", In("out.pdf"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        File.ReadAllBytes(input).ShouldBe(_before);
        File.Move(input, _input);
    }

    [Fact]
    public void A_link_to_the_input_is_the_input()
    {
        string link = In("link.xlsx");
        string directoryLink = In("here");
        try
        {
            File.CreateSymbolicLink(link, _input);
            Directory.CreateSymbolicLink(directoryLink, _directory);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            // Windows gives this right to administrators and to developer mode. The junction test
            // below covers the same code there without it.
            return;
        }

        Refused(Convert("-o", link), "'-o ");
        Refused(CliRun.Of("sheets", "convert", link, "-o", _input), "'-o ");
        Refused(Convert("-o", Path.Combine(directoryLink, "Book.xlsx")), "'-o ");
    }

    [Theory]
    [InlineData("--report")]
    [InlineData("--emit-ir")]
    public void Two_outputs_may_not_be_one_file(string option)
    {
        CliRun run = Convert("-o", In("out.pdf"), option, In("OUT.pdf"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("name the same file");
        Names().ShouldBe(["Book.xlsx"]);
    }

    [Fact]
    public void A_page_set_may_not_write_a_page_over_the_input()
    {
        // The input is a workbook whatever it is called, and a page's name comes from the pattern.
        string input = In("p1.png");
        File.Move(_input, input);

        var run = CliRun.Of(
            "sheets", "convert", input, "-o", _directory, "--format", "png", "--png-pattern", "p{page}.png");

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("'p1.png', and that is the input workbook itself");
        File.ReadAllBytes(input).ShouldBe(_before);
        Names().ShouldBe(["p1.png"]);
    }

    [Fact]
    public void A_page_set_may_not_write_a_page_over_the_report()
    {
        CliRun run = Convert("-o", _directory, "--format", "png", "--report", In("Book-1.png"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("that is the file '--report' names");
    }

    [Fact]
    public void A_junction_to_the_input_directory_is_the_input_directory()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string junction = In("junction");
        using (Process link = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", junction, _directory])
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!)
        {
            link.StandardOutput.ReadToEnd();
            link.WaitForExit();
            link.ExitCode.ShouldBe(0);
        }

        try
        {
            Refused(Convert("-o", Path.Combine(junction, "Book.xlsx")), "'-o ");
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    private void Refused(CliRun run, string names)
    {
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        string sentence = run.Diagnostics.Split('\n')[0];
        sentence.ShouldContain(names);
        sentence.ShouldContain("is the input workbook itself; name another path");
        File.ReadAllBytes(_input).ShouldBe(_before, "the workbook is the user's.");
        Names().ShouldNotContain("out.pdf");
    }

    private CliRun Convert(params string[] rest) =>
        CliRun.Of(["sheets", "convert", _input, .. rest]);

    private string Spell(string spelling) => spelling switch
    {
        "relative" => Path.GetRelativePath(Environment.CurrentDirectory, _input),
        "other case" => In("bOOK.XLSX"),
        "dot segments" => Path.Combine(_directory, "sub", "..", ".", "Book.xlsx"),
        _ => _input,
    };

    private string In(string name) => Path.Combine(_directory, name);

    private string[] Names() =>
        [.. Directory.EnumerateFileSystemEntries(_directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
}
