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

    /// <summary>
    /// The spellings of the input that need no file-system support to try. The first four are every
    /// platform's; the others are Windows's, and a run anywhere else skips them.
    /// </summary>
    /// <remarks>
    /// How paths are compared is <c>OutputPathIdentityTests</c>' subject, with every spelling. These
    /// hold that each option of the command line asks.
    /// </remarks>
    public static TheoryData<string> Spellings =>
    [
        "as typed", "relative", "other case", "dot segments",
        @"\\?\", @"\\.\", @"\??\", "trailing dot", "::$DATA",
    ];

    [Theory]
    [MemberData(nameof(Spellings))]
    public void The_output_may_not_be_the_input(string spelling)
    {
        if (Spell(spelling) is not { } spelled)
        {
            return;
        }

        Refused(Convert("-o", spelled), "'-o ");
        Refused(CliRun.Of("sheets", "convert", spelled, "-o", _input), "'-o ");
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public void The_report_may_not_be_the_input(string spelling)
    {
        if (Spell(spelling) is { } spelled)
        {
            Refused(Convert("-o", In("out.pdf"), "--report", spelled), "'--report ");
        }
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public void The_IR_may_not_be_the_input(string spelling)
    {
        if (Spell(spelling) is { } spelled)
        {
            Refused(Convert("-o", In("out.pdf"), "--emit-ir", spelled), "'--emit-ir ");
        }
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public void A_diagnose_report_may_not_be_the_input(string spelling)
    {
        if (Spell(spelling) is { } spelled)
        {
            Refused(CliRun.Of("sheets", "diagnose", _input, "--report", spelled), "'--report ");
        }
    }

    [Fact]
    public void A_name_that_differs_in_case_is_another_file_where_the_volume_says_so()
    {
        string otherCase = In("bOOK.XLSX");
        if (File.Exists(otherCase))
        {
            // This volume folds case, and "other case" above is the test.
            return;
        }

        CliRun run = Convert("-o", otherCase);

        run.ExitCode.ShouldBeLessThan(InvalidUsage, run.Diagnostics);
        File.ReadAllBytes(_input).ShouldBe(_before);
        Names().ShouldBe(["Book.xlsx", "bOOK.XLSX"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"\\?\")]
    public void An_input_carrying_the_temp_name_of_the_output_is_not_deleted_as_a_leftover(string prefix)
    {
        if (prefix.Length > 0 && !OperatingSystem.IsWindows())
        {
            return;
        }

        // FS-12 §10 item 1 deletes `<output>.rendlio-partial` before it writes.
        string input = In("out.pdf" + PartialOutputScope.PartialSuffix);
        File.Move(_input, input);

        var run = CliRun.Of("sheets", "convert", input, "-o", prefix + In("out.pdf"));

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
    [InlineData("--report", "")]
    [InlineData("--emit-ir", "")]
    [InlineData("--report", @"\\?\")]
    [InlineData("--emit-ir", @"\\?\")]
    public void Two_outputs_may_not_be_one_file(string option, string prefix)
    {
        if (prefix.Length > 0 && !OperatingSystem.IsWindows())
        {
            return;
        }

        CliRun run = Convert("-o", In("out.pdf"), option, prefix + In("OUT.pdf"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("name the same file");
        Names().ShouldBe(["Book.xlsx"]);
    }

    [Fact]
    public void A_second_hard_link_to_the_input_is_the_input()
    {
        string link = In("second.xlsx");
        HardLink(_input, link);

        Refused(Convert("-o", link), "'-o ");
        Refused(CliRun.Of("sheets", "diagnose", _input, "--report", link), "'--report ");
        File.ReadAllBytes(link).ShouldBe(_before);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"\\?\")]
    public void A_page_set_may_not_write_a_page_over_the_input(string prefix)
    {
        if (prefix.Length > 0 && !OperatingSystem.IsWindows())
        {
            return;
        }

        // The input is a workbook whatever it is called, and a page's name comes from the pattern.
        string input = In("p1.png");
        File.Move(_input, input);

        var run = CliRun.Of(
            "sheets", "convert", input, "-o", prefix + _directory, "--format", "png", "--png-pattern", "p{page}.png");

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("'p1.png', and that is the input workbook itself");
        File.ReadAllBytes(input).ShouldBe(_before);
        Names().ShouldBe(["p1.png"]);
    }

    [Theory]
    [InlineData("", "--format", "png")]
    [InlineData("", "--split-sheets")]
    [InlineData(@"\\?\", "--format", "png")]
    [InlineData(@"\\?\", "--split-sheets")]
    public void A_set_may_not_write_one_of_its_files_over_the_report(string prefix, params string[] set)
    {
        if (prefix.Length > 0 && !OperatingSystem.IsWindows())
        {
            return;
        }

        Convert(["-o", _directory, .. set]).ExitCode.ShouldBeLessThan(InvalidUsage);
        string written = Names().Last(static name => name.StartsWith("Book-", StringComparison.Ordinal));
        File.WriteAllText(In(written), "an older file");

        CliRun run = Convert(["-o", _directory, .. set, "--report", prefix + In(written)]);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain($"'{written}', and that is the file '--report' names");
        run.Diagnostics.ShouldContain("Name another output directory, or another --png-pattern for PNG pages.");
    }

    [Theory]
    [InlineData("", "Book-1.png")]
    [InlineData("", "bOOK-1.PNG")]
    [InlineData(@"\\?\", "Book-1.png")]
    public void The_IR_may_not_be_a_page_of_the_same_run(string prefix, string name)
    {
        if (prefix.Length > 0 && !OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(In("Book-1.png"), "an older page");

        CliRun run = Convert("-o", _directory, "--format", "png", "--emit-ir", prefix + In(name));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain($"this run would write '{name}', and that is another file of this same run");
        run.Diagnostics.ShouldContain("another --emit-ir path");
        run.Diagnostics.ShouldNotContain("bug", Case.Insensitive);
        File.ReadAllText(In("Book-1.png")).ShouldBe("an older page");
        Names().ShouldBe(["Book-1.png", "Book.xlsx"]);
    }

    [Fact]
    public void A_junction_to_the_input_directory_is_the_input_directory()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string junction = In("junction");
        Run("cmd.exe", "/c", "mklink", "/J", junction, _directory);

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

    /// <summary>The input's path in another spelling, or null for one that means nothing here.</summary>
    private string? Spell(string spelling) => spelling switch
    {
        "as typed" => _input,
        "relative" => Path.GetRelativePath(Environment.CurrentDirectory, _input),
        "other case" => File.Exists(In("bOOK.XLSX")) ? In("bOOK.XLSX") : null,
        "dot segments" => Path.Combine(_directory, "sub", "..", ".", "Book.xlsx"),
        _ when !OperatingSystem.IsWindows() => null,
        "trailing dot" => _input + ".",
        "::$DATA" => _input + spelling,
        _ => spelling + _input,
    };

    private static void HardLink(string existing, string second)
    {
        if (OperatingSystem.IsWindows())
        {
            Run("cmd.exe", "/c", "mklink", "/H", second, existing);
        }
        else
        {
            Run("ln", existing, second);
        }
    }

    private static void Run(string program, params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0);
    }

    private string In(string name) => Path.Combine(_directory, name);

    private string[] Names() =>
        [.. Directory.EnumerateFileSystemEntries(_directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
}
