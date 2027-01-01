using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5's print-settings classification and format-code pass read back out of the reports real
/// runs wrote: <c>sheets diagnose --report</c> beside <c>sheets convert --report</c>, over the
/// committed workbooks whose refusals only those two passes reach (RE-1458).
/// </summary>
public sealed class CliPrintSettingsFormatCodeTests : IDisposable
{
    /// <summary>The package the privacy probe is one edit of: one worksheet, three text cells in <c>A1:A3</c>.</summary>
    private const string ProbeBase = "PDF/workbook-to-pdf";

    /// <summary>
    /// The probe's two values, each long enough, and punctuated, that a report cannot carry it for a
    /// legitimate reason.
    /// </summary>
    private const string UnmatchedValue = "918273.645";

    private const string OutOfRangeSerial = "7654321.5";

    /// <summary>The unrecognised modifier the probe's control code carries, as W2102 quotes it.</summary>
    private const string DroppedToken = "[ENG]";

    private static readonly int UnsupportedContent = ReportStatus.UnsupportedContent.ToExitCode();

    private readonly string _scratch;

    public CliPrintSettingsFormatCodeTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-print-formats-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    /// <summary>
    /// Three committed workbooks that answered exit 0 from <c>diagnose</c> and exit 2 from
    /// <c>convert</c> before RE-1458, with the <c>unsupported</c> ids and counts each README's
    /// <c>## Both verbs</c> section states — the same from either verb.
    /// </summary>
    public static TheoryData<string, string[]> Refusals => new()
    {
        { "LAY/hf-field-codes", [Row(Features.F_LAY_HfPath, 1)] },
        {
            "NUM/cjk-era-detect",
            [Row(Features.F_NUM_LangModifier, 2)]
        },
        {
            "NUM/invalid-formats",
            [Row(Features.F_NUM_LangModifier, 1)]
        },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Both_verbs_reach_exit_2_and_report_the_same_refusals(string fixture, string[] refusals)
    {
        JsonElement diagnosed = Run("diagnose", fixture, out int diagnoseExit);
        JsonElement converted = Run("convert", fixture, out int convertExit);

        diagnoseExit.ShouldBe(UnsupportedContent, fixture);
        convertExit.ShouldBe(UnsupportedContent, fixture);

        // And the refusals themselves, not only that there are some: two commands that had each lost the same
        // id would still agree with each other. Beside them stand the two readings of the text that depend on
        // the fonts of this computer.
        string[] readings = [Features.F_TXT_Cjk, Features.F_TXT_Rtl];
        Unsupported(diagnosed, readings).ShouldBe(refusals, Case.Sensitive, fixture);
        Unsupported(converted, readings).ShouldBe(refusals, Case.Sensitive, fixture);
    }

    [Theory]
    [InlineData("NUM/cjk-era-detect")]
    [InlineData("LAY/hf-field-codes")]
    public void Two_diagnose_runs_produce_the_same_report_apart_from_its_timings(string fixture)
    {
        // FS-00 §3 R4: a format code is published once per run and a header once per slot, and a set kept past its
        // run would leave the second report of the same bytes without the rows the first one carried.
        JsonNode first = Diagnosed(fixture, "first.json");
        JsonNode second = Diagnosed(fixture, "second.json");

        first["timings"].ShouldNotBeNull("the block the comparison below excludes has to be there.");
        first["timings"] = new JsonObject();
        second["timings"] = new JsonObject();

        second.ToJsonString().ShouldBe(
            first.ToJsonString(),
            $"{fixture}: two diagnose runs disagreed about something that is not a timing.");

        // Not vacuous: the passes refused something in the first run, so the comparison covered it.
        (first["features"]?.AsArray() ?? [])
            .Where(static entry => entry?["status"]?.GetValue<string>() == FeatureStatus.Unsupported.ToToken())
            .ShouldNotBeEmpty($"{fixture}: a diagnose of this workbook refuses nothing.");
    }

    [Fact]
    public void Neither_command_quotes_a_value_whose_format_has_no_answer_for_it_and_both_quote_the_format()
    {
        string input = PrivacyProbe();

        string diagnoseReport = Path.Combine(_scratch, "diagnose.json");
        string convertReport = Path.Combine(_scratch, "convert.json");
        var diagnose = CliRun.Of("sheets", "diagnose", input, "--report", diagnoseReport);
        var convert = CliRun.Of(
            "sheets",
            "convert",
            input,
            "-o",
            Path.Combine(_scratch, "probe.pdf"),
            "--report",
            convertReport);

        JsonElement diagnosed = ReportAt(diagnoseReport, "diagnose", diagnose);
        JsonElement converted = ReportAt(convertReport, "convert", convert);

        foreach ((JsonElement report, CliRun run) in ((JsonElement, CliRun)[])[(diagnosed, diagnose), (converted, convert)])
        {
            // Not vacuous, asserted first: both values were met, and a sentence stands for each.
            run.ExitCode.ShouldBe(UnsupportedContent, "the dropped modifier is the probe's one refusal.");
            Warnings(report, NumberFormatWarnings.DateSerialOutOfRange).ShouldHaveSingleItem();
            Warnings(report, NumberFormatWarnings.NoConditionalSectionMatched).ShouldHaveSingleItem()
                .GetProperty("message").GetString().ShouldNotBeNull().ShouldContain("[<5]\"low\";[<10]\"mid\"");

            // The control: what a producer wrote into styles.xml is quoted, so a fix that dropped every string
            // of the workbook could not pass the sweep below.
            Warnings(report, NumberFormatWarnings.UnsupportedModifier)
                .ShouldHaveSingleItem()
                .GetProperty("message").GetString().ShouldNotBeNull().ShouldContain(DroppedToken);
            run.Diagnostics.ShouldContain(DroppedToken, Case.Sensitive);

            string published = string.Join('\n', Strings(report));
            foreach (string value in (string[])[UnmatchedValue, OutOfRangeSerial])
            {
                published.ShouldNotContain(value, Case.Sensitive, "a cell's value reached the report.");
                run.Diagnostics.ShouldNotContain(value, Case.Sensitive, "a cell's value reached the summary.");
            }
        }
    }

    /// <summary>One <c>unsupported</c> row as this class spells it: the id and its count.</summary>
    private static string Row(string featureId, int count) => $"{featureId} x{count}";

    /// <summary>A report's <c>unsupported</c> rows, spelled by <see cref="Row"/>, in ordinal order.</summary>
    private static string[] Unsupported(JsonElement report, string[] except) =>
    [
        .. report.GetProperty("features").EnumerateArray()
            .Where(static entry => entry.GetProperty("status").GetString() == FeatureStatus.Unsupported.ToToken())
            .Where(entry => !except.Contains(entry.GetProperty("id").GetString(), StringComparer.Ordinal))
            .Select(static entry => Row(
                entry.GetProperty("id").GetString() ?? string.Empty,
                entry.GetProperty("count").GetInt32()))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Runs one verb over a fixture with <c>--report</c> and reads the report back.</summary>
    /// <param name="verb"><c>diagnose</c> or <c>convert</c>.</param>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="exitCode">The run's exit code.</param>
    /// <returns>The report the run wrote.</returns>
    private JsonElement Run(string verb, string fixture, out int exitCode)
    {
        string stem = Path.Combine(_scratch, $"{verb}-{fixture.Replace('/', '-')}");
        string reportPath = stem + ".json";

        CliRun run = verb == "convert"
            ? CliRun.Of("sheets", "convert", CliTestPaths.FixtureInput(fixture), "-o", stem + ".pdf", "--report", reportPath)
            : CliRun.Of("sheets", verb, CliTestPaths.FixtureInput(fixture), "--report", reportPath);

        exitCode = run.ExitCode;
        return ReportAt(reportPath, $"{verb} {fixture}", run);
    }

    /// <summary>A diagnose report over a fixture, as a mutable tree.</summary>
    private JsonNode Diagnosed(string fixture, string name)
    {
        string path = Path.Combine(_scratch, name);
        var run = CliRun.Of("sheets", "diagnose", CliTestPaths.FixtureInput(fixture), "--report", path);
        File.Exists(path).ShouldBeTrue($"{fixture}: no report at {path}. {run.Diagnostics}");

        return JsonNode.Parse(File.ReadAllText(path))
            ?? throw new InvalidOperationException($"{name} is JSON null.");
    }

    /// <summary>A report a run wrote, read back.</summary>
    private static JsonElement ReportAt(string path, string name, CliRun run)
    {
        File.Exists(path).ShouldBeTrue($"{name}: no report at {path}. {run.Diagnostics}");

        // Cloned so the document can be disposed and the element still read, as
        // CliDiagnoseFixtureTests does for the same reason.
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static IReadOnlyList<JsonElement> Warnings(JsonElement report, string code) =>
    [
        .. report.GetProperty("warnings").EnumerateArray().Where(warning =>
            string.Equals(warning.GetProperty("code").GetString(), code, StringComparison.Ordinal)),
    ];

    /// <summary>Every string value in a document, at any depth, decoded.</summary>
    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString() ?? string.Empty],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(static property => Strings(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        _ => [],
    };

    /// <summary>
    /// <see cref="ProbeBase"/>'s package with three valued cells added in <c>B1:B3</c>, each under a
    /// code of its own, written into this class's scratch directory.
    /// </summary>
    /// <returns>The path of the assembled workbook.</returns>
    /// <remarks>
    /// <para>
    /// <c>B1</c> carries <c>1</c> under <c>[ENG]0</c> — FS-02's <c>UnrecognisedBracketedModifier</c>, decided at
    /// compile, the control. <c>B2</c> carries <see cref="UnmatchedValue"/> under
    /// <c>[&lt;5]"low";[&lt;10]"mid"</c>, which no section of matches it (W2105), and <c>B3</c>
    /// carries <see cref="OutOfRangeSerial"/> under <c>yyyy-mm-dd</c>, past the last day the 1900
    /// date system renders (W2111). Every other byte is the committed fixture's.
    /// </para>
    /// <para>
    /// Not a fixture — nothing but this class reads it, and it is assembled into a scratch directory
    /// and deleted with it — so it needs no <c>spec/fixtures</c> directory, no README and no
    /// <c>spec/excel-verdicts.json</c> row, on the footing <c>Rendlio.Engine.Tests</c>'
    /// <c>DiagnoseConvertRungTests</c> probes stand on: transcribed rather than shared, because
    /// that is another assembly. Every entry is stamped with one fixed time, so the package — and
    /// the <c>input.sha256</c> the report carries — is the same bytes on every run.
    /// </para>
    /// </remarks>
    private string PrivacyProbe()
    {
        string path = Path.Combine(_scratch, "probe.xlsx");

        using (ZipArchive source = ZipFile.OpenRead(CliTestPaths.FixtureInput(ProbeBase)))
        using (FileStream file = File.Create(path))
        using (var target = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                string content;
                using (var reader = new StreamReader(entry.Open()))
                {
                    content = reader.ReadToEnd();
                }

                content = entry.FullName switch
                {
                    "xl/styles.xml" => ProbeStyles(content),
                    "xl/worksheets/sheet1.xml" => ProbeSheet(content),
                    _ => content,
                };

                ZipArchiveEntry written = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                written.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream stream = written.Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return path;

        static string ProbeStyles(string content)
        {
            content = Replace(
                content,
                "<fonts count=\"1\">",
                "<numFmts count=\"3\">"
                + "<numFmt numFmtId=\"164\" formatCode=\"[ENG]0\"/>"
                + "<numFmt numFmtId=\"165\" formatCode=\"[&lt;5]&quot;low&quot;;[&lt;10]&quot;mid&quot;\"/>"
                + "<numFmt numFmtId=\"166\" formatCode=\"yyyy-mm-dd\"/>"
                + "</numFmts><fonts count=\"1\">");

            return Replace(
                content,
                "<cellXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/></cellXfs>",
                "<cellXfs count=\"4\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"
                + "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
                + "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
                + "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
                + "</cellXfs>");
        }

        static string ProbeSheet(string content)
        {
            content = Replace(content, "<dimension ref=\"A1:A3\"/>", "<dimension ref=\"A1:B3\"/>");
            content = Replace(
                content,
                "</is></c></row><row r=\"2\">",
                "</is></c><c r=\"B1\" s=\"1\"><v>1</v></c></row><row r=\"2\">");
            content = Replace(
                content,
                "</is></c></row><row r=\"3\">",
                $"</is></c><c r=\"B2\" s=\"2\"><v>{UnmatchedValue}</v></c></row><row r=\"3\">");

            return Replace(
                content,
                "</is></c></row></sheetData>",
                $"</is></c><c r=\"B3\" s=\"3\"><v>{OutOfRangeSerial}</v></c></row></sheetData>");
        }
    }

    /// <summary>A replacement that fails the test rather than silently doing nothing.</summary>
    private static string Replace(string content, string find, string replacement)
    {
        content.ShouldContain(
            find,
            Case.Sensitive,
            $"{ProbeBase}'s package no longer carries '{find}', so the probe would not be one edit of it.");
        return content.Replace(find, replacement, StringComparison.Ordinal);
    }
}
