using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Engine;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-diagnose/</c>, driven through the command: the ten assertions that
/// fixture's README states, which together are FS-10 §3's <c>diagnose</c> and FS-09 §5's diagnose
/// report.
/// </summary>
/// <remarks>
/// Every run happens in a scratch directory holding a copy of the fixture and nothing else, so
/// "writes no document anywhere" is checkable by listing it afterwards rather than by knowing where
/// a document would have gone.
/// </remarks>
public sealed class CliDiagnoseFixtureTests : IDisposable
{
    private const string Fixture = "PARSE/cli-diagnose";
    private const string Source = "PARSE/workbook-sheets";

    /// <summary>Nothing in this workbook has printable content, so it ends as a conversion of it does.</summary>
    private static readonly int NothingToPrint = ReportStatus.InvalidInput.ToExitCode();

    private readonly string _scratch;
    private readonly string _input;

    public CliDiagnoseFixtureTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-diagnose-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);

        _input = Path.Combine(_scratch, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput(Fixture), _input);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Fact]
    public void The_fixture_is_the_workbook_sheets_bytes()
    {
        // README §Provenance. The copy is deliberate — a fixture is a directory with an input and a
        // README (FEATURE-REGISTRY-TOOLING.md §6.5) — and this is what keeps the two from drifting:
        // regenerate one and this fails, which is the signal to re-copy and re-hash the ledger row.
        File.ReadAllBytes(CliTestPaths.FixtureInput(Fixture))
            .ShouldBe(
                File.ReadAllBytes(CliTestPaths.FixtureInput(Source)),
                $"{Fixture} is byte-for-byte {Source}; spec/excel-verdicts.json records the same "
                + "sha256 twice and inherits the verdict with it.");
    }

    [Fact]
    public void The_run_exits_as_a_conversion_does_and_says_the_same_sentence()
    {
        var run = CliRun.Of("sheets", "diagnose", _input);
        var conversion = CliRun.Of("sheets", "convert", _input, "-o", Path.Combine(_scratch, "out.pdf"));

        run.ExitCode.ShouldBe(NothingToPrint);
        conversion.ExitCode.ShouldBe(run.ExitCode);

        string refusal = run.Diagnostics.Split('\n')[0];
        refusal.ShouldContain("no sheet has printable content");
        conversion.Diagnostics.Split('\n')[0].ShouldBe(refusal);

        JsonElement report = Report("report.json");
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.InvalidInput.ToToken());
        report.GetProperty("result").GetProperty("exitCode").GetInt32().ShouldBe(run.ExitCode);
    }

    [Fact]
    public void The_report_is_the_diagnose_shape()
    {
        JsonElement report = Report("report.json");

        report.GetProperty("mode").GetString().ShouldBe(ReportMode.Diagnose.ToToken());
        report.GetProperty("pages").GetProperty("count").GetInt32().ShouldBe(
            0,
            "FS-09 §5: a diagnose run writes no page.");
    }

    [Fact]
    public void Rendered_entries_are_present_because_this_is_diagnose_mode()
    {
        // FS-09 §3 records `rendered` entries in diagnose mode only, so their presence is the
        // observable difference between the two report modes.
        IReadOnlyList<string> rendered = Ids(Report("report.json"), FeatureStatus.Rendered);

        rendered.ShouldContain(Features.F_PARSE_Worksheet);
        rendered.ShouldContain(Features.F_PARSE_Workbook);

        // The run ended before it had looked at everything, and does not claim that it has.
        rendered.ShouldNotContain(Features.F_PARSE_Diagnose);
    }

    [Fact]
    public void The_unsupported_entries_are_the_sheets_this_milestone_does_not_render()
    {
        JsonElement report = Report("report.json");
        IReadOnlyList<string> unsupported = Ids(report, FeatureStatus.Unsupported);

        unsupported.ShouldBe(
            [Features.F_LAY_Chartsheet, Features.F_PARSE_Workbook],
            ignoreOrder: true,
            "the dialog sheet and the macro sheet are never rendered (FS-01 §4.9), and the chart sheet "
            + "holds no chart, so it prints no page (FS-03 §4.3, OPEN-64).");
    }

    [Fact]
    public void Every_sheet_is_reported_and_none_of_them_prints()
    {
        JsonElement report = Report("report.json");
        JsonElement[] sheets = [.. report.GetProperty("sheets").EnumerateArray()];

        sheets.Select(static sheet => sheet.GetProperty("name").GetString())
            .ShouldBe(["Alpha", "Beta", "Gamma", "Chart", "Dialog", "Macro4"]);

        // Every sheet part in this workbook is a stub.
        sheets.ShouldAllBe(sheet => !sheet.GetProperty("printed").GetBoolean());
    }

    [Fact]
    public void Every_sheet_row_says_whether_the_workbook_hides_it()
    {
        // FS-09 §2's `hidden` is a fact about the file, "`@state` of `hidden` or `veryHidden`".
        // RE-1489: a diagnose used to write `false` on every row. The expected column is
        // PARSE/workbook-sheets' README
        // `@state` column, which covers every value the attribute can take: absent on `Alpha`,
        // `hidden` on `Beta`, `veryHidden` on `Gamma`, and an explicit `visible` on the three sheets
        // that are not worksheets. Read out of the file the binary wrote, because this is the field
        // as a `--report` reader receives it.
        Report("report.json").GetProperty("sheets").EnumerateArray()
            .Select(static sheet => (
                sheet.GetProperty("name").GetString(),
                sheet.GetProperty("hidden").GetBoolean()))
            .ShouldBe(
                [
                    ("Alpha", false),
                    ("Beta", true),
                    ("Gamma", true),
                    ("Chart", false),
                    ("Dialog", false),
                    ("Macro4", false),
                ],
                "FS-09 §2's `hidden` describes the workbook and not the command that read it, so a "
                + "diagnose states it on every row as a conversion of the same bytes does.");
    }

    [Fact]
    public void Nothing_is_written_when_no_report_is_asked_for()
    {
        // FS-10 §3: "writes no file unless --report" — and never a document, whatever is asked for.
        CliRun.Of("sheets", "diagnose", _input).ExitCode.ShouldBe(NothingToPrint);

        Scratch().ShouldBe(
            ["input.xlsx"],
            "a diagnose run put something in the directory it was pointed at.");
    }

    [Fact]
    public void The_report_flag_writes_exactly_one_file()
    {
        Report("only.json");

        Scratch().ShouldBe(["input.xlsx", "only.json"]);
    }

    [Fact]
    public void The_stream_token_puts_the_report_on_stderr_and_creates_no_file()
    {
        var run = CliRun.Of("sheets", "diagnose", _input, "--report", CliGrammar.StreamToken);

        run.ExitCode.ShouldBe(NothingToPrint);
        Scratch().ShouldBe(["input.xlsx"]);

        // The same document, on the stream FS-10 §2's row sends it to. The report is written first
        // and the FS-10 §6 summary after it, so the JSON is everything up to the first line that is
        // exactly "}" — the serializer indents, so nothing nested closes at column 0.
        string[] lines = run.Diagnostics.Split('\n');
        int close = Array.IndexOf(lines, "}");
        close.ShouldBeGreaterThan(0, $"no report on stderr: {run.Diagnostics}");

        using var onStderr = JsonDocument.Parse(string.Join('\n', lines[..(close + 1)]));
        onStderr.RootElement.GetProperty("mode").GetString().ShouldBe(ReportMode.Diagnose.ToToken());
    }

    [Fact]
    public void An_output_flag_writes_nothing_at_all()
    {
        var run = CliRun.Of("sheets", "diagnose", _input, "-o", Path.Combine(_scratch, "out.pdf"));

        run.ExitCode.ShouldBe(NothingToPrint);

        // The folded reason, because this binary writes through AsciiWriter — see
        // DiagnoseCommandTests, which pins the constant against the stub CLI's own string and
        // states why the two binaries' bytes differ here.
        run.Diagnostics.ShouldContain(AsciiWriter.Fold(DiagnoseCommand.OutputRefusal));
        Scratch().ShouldBe(["input.xlsx"]);
    }

    [Fact]
    public void No_cell_contents_reach_the_report_or_the_summary()
    {
        // ENG-12 / FS-09 §5. This workbook has no cells at all, so the check is exact rather than
        // a sample: every string in the report is an identifier, a sheet name, a part name or the
        // FS's own prose. The sentinel leak test over a workbook that DOES have cells is the
        // PARSE/report-diagnose-privacy fixture's, not this one's.
        var run = CliRun.Of("sheets", "diagnose", _input, "--report", Path.Combine(_scratch, "r.json"));

        string report = File.ReadAllText(Path.Combine(_scratch, "r.json"));
        foreach (string cellish in new[] { "<v>", "sheetData", "inlineStr" })
        {
            report.ShouldNotContain(cellish, Case.Sensitive);
            run.Diagnostics.ShouldNotContain(cellish, Case.Sensitive);
        }
    }

    [Fact]
    public void The_options_echo_carries_the_hosts_reference_date_and_the_default_culture()
    {
        // FS-10 §7.1: every key present, effective values, and `referenceDate` never null in the
        // report of a completed run. The date is the host's, which is why RendlioCli.Run takes it.
        JsonElement options = Report("report.json").GetProperty("options");

        options.GetProperty("referenceDate").GetString().ShouldBe("2026-08-19");
        options.GetProperty("culture").GetString().ShouldBe("en-US");
        options.GetProperty("sandbox").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void The_culture_flag_reaches_the_options_echo()
    {
        var run = CliRun.Of(
            "sheets",
            "diagnose",
            _input,
            "--culture",
            "de-DE",
            "--report",
            Path.Combine(_scratch, "culture.json"));

        run.ExitCode.ShouldBe(NothingToPrint);
        Read("culture.json").GetProperty("options").GetProperty("culture").GetString().ShouldBe("de-DE");
    }

    [Fact]
    public void Two_runs_of_one_workbook_produce_the_same_report_apart_from_its_timings()
    {
        // FS-00 §3 R4 makes determinism a product feature, and `Timings`' own remark names itself
        // as "the one part of the report that varies between runs of the same input". Both halves
        // are asserted here: everything else is identical, and the exception is scoped to the
        // block that documents it rather than to whatever happens to differ.
        CliRun.Of("sheets", "diagnose", _input, "--report", Path.Combine(_scratch, "first.json"));
        CliRun.Of("sheets", "diagnose", _input, "--report", Path.Combine(_scratch, "second.json"));

        JsonNode first = Parse("first.json");
        JsonNode second = Parse("second.json");

        first["timings"].ShouldNotBeNull("the block the comparison below excludes has to be there.");
        first["timings"] = new JsonObject();
        second["timings"] = new JsonObject();

        second.ToJsonString().ShouldBe(
            first.ToJsonString(),
            "two diagnose runs of one workbook disagreed about something that is not a timing.");
    }

    [Fact]
    public void The_run_ends_with_the_FS10_section_6_summary_on_stderr()
    {
        // HumanSummaryTests pins what each line of the summary says, from a report built in
        // process. This is the other half: that a real run prints it at all, last, and names the
        // report file it just wrote. Without it the two could drift apart silently.
        string reportPath = Path.Combine(_scratch, "summary.json");
        var run = CliRun.Of("sheets", "diagnose", _input, "--report", reportPath);

        string[] lines = run.Diagnostics.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        lines[^1].ShouldBe(
            $"  exit {NothingToPrint} | full report: {reportPath} | docs: {HumanSummary.DocsLink}");

        // The headline, up to the one component that legitimately varies. The engine version is
        // read back off the report rather than retyped, so this asserts the two agree.
        string version = Read("summary.json").GetProperty("engine").GetProperty("version").GetString()!;

        string headline = lines.Single(static line => line.StartsWith(EngineInfo.Name, StringComparison.Ordinal));
        headline.ShouldStartWith(
            $"{EngineInfo.Name} {version} diagnose input.xlsx (6 sheets, ",
            Case.Sensitive,
            "the headline names the build, the input's file NAME (never its path) and the sheets.");
        headline.ShouldEndWith(" ms)");
    }

    /// <summary>Runs the command with <c>--report</c> and returns the report it wrote.</summary>
    private JsonElement Report(string name)
    {
        CliRun.Of("sheets", "diagnose", _input, "--report", Path.Combine(_scratch, name));
        return Read(name);
    }

    /// <summary>A report the run wrote, as a mutable tree.</summary>
    private JsonNode Parse(string name)
    {
        string path = Path.Combine(_scratch, name);
        File.Exists(path).ShouldBeTrue(path);

        return JsonNode.Parse(File.ReadAllText(path))
            ?? throw new InvalidOperationException($"{name} is JSON null.");
    }

    private JsonElement Read(string name)
    {
        string path = Path.Combine(_scratch, name);
        File.Exists(path).ShouldBeTrue(path);

        // Cloned, so the document can be disposed and the element still read — the alternative is
        // a using in every caller for a file this small.
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static IReadOnlyList<string> Ids(JsonElement report, FeatureStatus status) =>
    [
        .. report.GetProperty("features")
            .EnumerateArray()
            .Where(entry => string.Equals(
                entry.GetProperty("status").GetString(),
                status.ToToken(),
                StringComparison.Ordinal))
            .Select(static entry => entry.GetProperty("id").GetString())
            .OfType<string>(),
    ];

    private string[] Scratch() =>
        [.. Directory.EnumerateFileSystemEntries(_scratch).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
}
