using System.Text;
using System.Text.Json;

namespace Rendlio.Cli.Tests;

/// <summary>
/// What a person sees who mistypes something: each case once, on the built program.
/// </summary>
public sealed class EverydayMistakesTests : IDisposable
{
    private const int InvalidUsage = 3;

    private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-mistakes-").FullName;
    private readonly string _workbook;

    public EverydayMistakesTests()
    {
        _workbook = In("Book.xlsx");
        File.Copy(CliTestPaths.FixtureInput("PDF/workbook-to-pdf"), _workbook);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void A_folder_given_as_input_is_called_a_folder(string command)
    {
        string folder = In("folder");
        Directory.CreateDirectory(folder);

        BinaryRun run = Run(command, folder);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldBe(
            $"rendlio: cannot read '{folder}': it is a folder, not a file\n  {InputFile.FolderRemedy}\n");
    }

    [Theory]
    [InlineData("png", "p{pgae}.png", "{pgae}")]
    [InlineData("pdf", "{Page}.png", "{Page}")]
    [InlineData("png", "p{page.png", "{page.png")]
    public void A_wrong_word_in_the_file_name_pattern_is_refused_and_named(
        string format, string pattern, string word)
    {
        // The input is not there, and the pattern is what is refused: before the workbook is opened.
        BinaryRun run = CliBinary.Spawn(
        [
            "sheets", "convert", In("missing.xlsx"), "-o", _directory,
            "--format", format, "--png-pattern", pattern,
        ]);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.Split('\n')[0].ShouldBe(
            $"rendlio: '--png-pattern {pattern}' is not accepted: '{word}' is not one of its tokens; "
            + "write {stem}, {page} or {pages}, and leave no other '{' in the pattern");
    }

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void A_reference_date_is_taken_by_both_commands(string command)
    {
        string report = In("report.json");

        BinaryRun run = Run(command, _workbook, "--report", report, "--reference-date", "2026-09-11");

        run.ExitCode.ShouldBeLessThan(InvalidUsage, run.Diagnostics);
        using var document = JsonDocument.Parse(File.ReadAllText(report, Encoding.UTF8));
        document.RootElement.GetProperty("options").GetProperty("referenceDate").GetString()
            .ShouldBe("2026-09-11");

        BinaryRun wrong = Run(command, _workbook, "--reference-date", "11.09.2026");

        wrong.ExitCode.ShouldBe(InvalidUsage);
        wrong.Diagnostics.ShouldStartWith(
            "rendlio: '--reference-date 11.09.2026' is not accepted: an ISO date is written yyyy-mm-dd");
        wrong.Diagnostics.ShouldContain($"\n{command} options:\n");
    }

    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void A_reference_date_reaches_the_rules_that_depend_on_a_date(string command)
    {
        // The report repeats the option whether or not anything reads it. The rules name the date
        // they were evaluated against, and that is the one the user gave.
        string report = In("report.json");

        BinaryRun run = Run(
            command,
            CliTestPaths.FixtureInput("CF/time-period"),
            "--report",
            report,
            "--reference-date",
            "2024-01-17");

        run.ExitCode.ShouldBeLessThan(InvalidUsage, run.Diagnostics);
        using var document = JsonDocument.Parse(File.ReadAllText(report, Encoding.UTF8));
        string?[] dated =
        [
            .. document.RootElement.GetProperty("warnings").EnumerateArray()
                .Where(static warning => warning.GetProperty("code").GetString() == "W2503")
                .Select(static warning => warning.GetProperty("message").GetString()),
        ];

        dated.ShouldNotBeEmpty();
        dated.ShouldAllBe(message => message!.Contains("reference date 2024-01-17;", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-o")]
    [InlineData("--report")]
    [InlineData("--emit-ir")]
    public void A_workbook_piped_in_is_not_overwritten_by_its_own_output(string option)
    {
        byte[] before = File.ReadAllBytes(_workbook);
        string[] output = option == "-o" ? ["-o", _workbook] : ["-o", In("out.pdf"), option, _workbook];

        BinaryRun run = CliBinary.Spawn(["sheets", "convert", "-", .. output], standardInput: before);

        run.PipedBytes.ShouldBe(before.Length);
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldStartWith(
            $"rendlio: '{option} {_workbook}' holds the workbook that was piped in; name another path. "
            + "Nothing was written\n");
        File.ReadAllBytes(_workbook).ShouldBe(before, "the workbook is the user's.");
        Directory.GetFiles(_directory).ShouldBe([_workbook]);
    }

    [Fact]
    public void A_piped_workbook_larger_than_the_limit_is_still_known_by_its_beginning()
    {
        // The pipe is cut one byte past the limit, and the report of that refusal is written.
        byte[] before = File.ReadAllBytes(_workbook);

        BinaryRun run = CliBinary.Spawn(
            ["sheets", "convert", "-", "-o", In("out.pdf"), "--report", _workbook],
            new Dictionary<string, string?> { ["RENDLIO_MAX_FILE_SIZE"] = "1000" },
            standardInput: before);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        File.ReadAllBytes(_workbook).ShouldBe(before, "the workbook is the user's.");
    }

    [Fact]
    public void An_output_that_may_be_the_piped_workbook_and_cannot_be_read_is_refused()
    {
        // Held here so that the program cannot read it. A file this account may replace and not read
        // is the case that costs the workbook, and no test can make one on every system.
        byte[] before = File.ReadAllBytes(_workbook);
        BinaryRun run;
        using (new FileStream(_workbook, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            run = CliBinary.Spawn(["sheets", "convert", "-", "-o", _workbook], standardInput: before);
        }

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldStartWith(
            $"rendlio: '-o {_workbook}' may be the workbook that was piped in: its length fits, and it "
            + "cannot be read; name another path. Nothing was written\n");
        File.ReadAllBytes(_workbook).ShouldBe(before, "the workbook is the user's.");
    }

    [Fact]
    public void A_report_in_a_folder_that_is_not_there_is_refused_in_the_same_two_lines_by_both_commands()
    {
        string folder = In("missing");
        string report = Path.Combine(folder, "report.json");

        foreach (string command in (string[])["convert", "diagnose"])
        {
            BinaryRun run = Run(command, _workbook, "--report", report);

            run.ExitCode.ShouldBe(InvalidUsage, command);
            run.Diagnostics.ShouldBe(
                $"rendlio: no directory '{folder}' for '--report {report}'; create it, or name a report "
                + $"path inside an existing directory\n  {ConvertCommand.Remedy.Destination}\n",
                command);
        }
    }

    [Theory]
    [InlineData("old.pdf")]
    [InlineData("empty.pdf")]
    public void A_piped_workbook_still_replaces_an_older_document(string name)
    {
        byte[] workbook = File.ReadAllBytes(_workbook);

        // As long as the workbook and not the workbook; and empty, as a script leaves a name it took.
        byte[] older = name == "empty.pdf" ? [] : [.. workbook.Select(static value => (byte)~value)];
        File.WriteAllBytes(In(name), older);

        BinaryRun run = CliBinary.Spawn(["sheets", "convert", "-", "-o", In(name)], standardInput: workbook);

        run.ExitCode.ShouldBeLessThan(InvalidUsage, run.Diagnostics);
        File.ReadAllBytes(In(name)).AsSpan(0, 5).SequenceEqual("%PDF-"u8).ShouldBeTrue();
    }

    [Theory]
    [InlineData("RENDLIO_TIMEOUT", "abc", "convert", "diagnose")]
    [InlineData("RENDLIO_CULTURE", "xx", "convert", "diagnose", "fonts")]
    [InlineData("RENDLIO_RECALCULATE", "on", "convert", "diagnose", "fonts")]
    public void A_variable_set_wrong_is_refused_in_the_same_two_lines_by_every_command(
        string variable, string value, params string[] commands)
    {
        string[] printed =
        [
            .. commands.Select(command =>
            {
                BinaryRun run = Run(
                    command, _workbook, environment: new Dictionary<string, string?> { [variable] = value });
                run.ExitCode.ShouldBe(InvalidUsage, command);
                return run.Diagnostics;
            }),
        ];

        // FS-10 §4: what is wrong, then one line on what to do. Nothing the user typed is misspelled,
        // so the list of commands is not the remedy.
        printed.Distinct().ShouldHaveSingleItem().Split('\n').Length.ShouldBe(3, printed[0]);
        printed[0].ShouldStartWith($"rendlio: {variable} is set to '{value}'");
    }

    private BinaryRun Run(string command, string input, params string[] rest) =>
        Run(command, input, environment: null, rest);

    private BinaryRun Run(
        string command, string input, Dictionary<string, string?>? environment, params string[] rest) =>
        CliBinary.Spawn(
            command switch
            {
                "convert" => ["sheets", command, input, "-o", In("out.pdf"), .. rest],
                "fonts" => ["sheets", command, "list"],
                _ => ["sheets", command, input, .. rest],
            },
            environment);

    private string In(string name) => Path.Combine(_directory, name);
}
