using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5's print-settings classification and format-code pass read back out of the reports real
/// runs wrote: <c>sheets diagnose --report</c> beside <c>sheets convert --report</c>, over the five
/// committed workbooks whose refusals only those two passes reach (RE-1458).
/// </summary>
/// <remarks>
/// <para><b>Why here rather than beside the passes.</b> <c>Rendlio.Layout.Tests</c> asks
/// <c>PrintSettingsInspection</c> and <c>NumberFormatInspection</c> directly, and
/// <c>Rendlio.Engine.Tests</c>' <c>DiagnoseConvertRungTests</c> drives both verbs through
/// <c>ConversionEngine</c> over every committed workbook — but what that sweep compares is the exit-2
/// <em>rung</em>, a yes or a no, so two verbs that had each lost the same id would still agree there.
/// RE-1458's acceptance sentence is stronger: <c>sheets diagnose</c> on each of these workbooks exits
/// 2 <em>with the same <c>unsupported</c> ids</em> as <c>sheets convert</c>. This class is that
/// sentence as the two commands a user runs, with the ids and the counts each fixture's README
/// states.</para>
/// <para><b>And the two properties the passes have to keep now that a diagnose runs them.</b>
/// FS-00 §3 R4's determinism, over passes whose cadence is a set kept for one run — a set that
/// outlived its run would make the second report of the same bytes say less than the first. And
/// FS-09 §5's privacy rule, which the format-code pass keeps by construction rather than by
/// filtering: FS-02 has two diagnostic channels, and the occurrence one quotes the cell's value —
/// W2105's "Value {0} matched no conditional section", W2111's "Date/time value {0} is outside the
/// renderable serial range". The pass compiles a code and formats no value, so neither can reach a
/// diagnose, and
/// <see cref="A_value_a_conversion_quotes_never_reaches_the_diagnose_while_the_codes_own_token_does"/>
/// holds that against a probe whose conversion quotes both.</para>
/// </remarks>
public sealed class CliPrintSettingsFormatCodeTests : IDisposable
{
    /// <summary>The package the privacy probe is one edit of: one worksheet, three text cells in <c>A1:A3</c>.</summary>
    private const string ProbeBase = "PDF/workbook-to-pdf";

    /// <summary>
    /// The probe's two values, each spelled as FS-02's message table spells a value it quotes, and
    /// each long enough, and punctuated, that a report cannot carry it for a legitimate reason.
    /// </summary>
    private const string UnmatchedValue = "918273.645";

    private const string OutOfRangeSerial = "7654321.5";

    /// <summary>The CJK era modifier the probe's control code carries, as W2102 quotes it.</summary>
    private const string EraToken = "[DBNum1]";

    private static readonly int UnsupportedContent = ReportStatus.UnsupportedContent.ToExitCode();

    /// <summary>
    /// FS-06's two text readings, which FS-09 §5 rules outside a diagnose (OPEN-6): a conversion may
    /// add them beside the refusals compared here, and a diagnose never does.
    /// </summary>
    private static readonly string[] TextReadings = [Features.F_TXT_Cjk, Features.F_TXT_Rtl];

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
    /// The five committed workbooks that answered exit 0 from <c>diagnose</c> and exit 2 from
    /// <c>convert</c> before RE-1458, with the <c>unsupported</c> ids and counts each README's
    /// <c>## Both verbs</c> section states — the same from either verb.
    /// </summary>
    public static TheoryData<string, string[]> Refusals => new()
    {
        { "LAY/gridlines-print", [Row(Features.F_LAY_Headings, 1)] },
        { "LAY/hf-field-codes", [Row(Features.F_LAY_HfPath, 1), Row(Features.F_LAY_HfPicture, 1)] },
        { "PARSE/print-settings", [Row(Features.F_LAY_CommentsPrint, 1), Row(Features.F_LAY_Headings, 1)] },
        {
            "NUM/cjk-era-detect",
            [Row(Features.F_NUM_CjkEra, 22), Row(Features.F_NUM_LangModifier, 2), Row(Features.F_NUM_ThaiCalendar, 4)]
        },
        {
            "NUM/invalid-formats",
            [Row(Features.F_NUM_CjkEra, 2), Row(Features.F_NUM_LangModifier, 1), Row(Features.F_NUM_ThaiCalendar, 1)]
        },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Both_verbs_reach_exit_2_and_report_the_same_refusals(string fixture, string[] refusals)
    {
        JsonElement diagnosed = Run("diagnose", fixture, out int diagnoseExit);
        JsonElement converted = Run("convert", fixture, out int convertExit);

        diagnoseExit.ShouldBe(
            UnsupportedContent,
            $"{fixture}: FS-09 §4's exit 2 is 'this file contains content Rendlio Sheets would not "
            + "fully render', and before RE-1458 a diagnose of these bytes answered 0.");
        convertExit.ShouldBe(UnsupportedContent, $"{fixture}: the conversion's own rung moved.");

        // The refusals themselves, from each verb, at the counts the README states. Sorted, so a
        // failure prints the two lists side by side whatever order the report wrote them in.
        Unsupported(diagnosed).ShouldBe(
            refusals,
            Case.Sensitive,
            $"{fixture}: the diagnose names exactly the refusals its README states, and no text "
            + "reading — FS-09 §5 rules F-TXT-cjk and F-TXT-rtl outside a diagnose.");
        Unsupported(converted, except: TextReadings).ShouldBe(
            refusals,
            Case.Sensitive,
            $"{fixture}: the conversion names the same refusals at the same counts, beside whatever "
            + "text readings this host's fonts decide.");

        // And in the same sentences: every FS-02 or FS-03 code the diagnose raised, the conversion
        // raised as often. Not the converse — §4.2's W3021 and every §6 entry are statements about
        // pages, which only a conversion makes.
        Dictionary<string, int> fromConvert = Codes(converted);
        foreach ((string code, int count) in Codes(diagnosed))
        {
            fromConvert.GetValueOrDefault(code).ShouldBe(
                count,
                $"{fixture}: the diagnose raised {code} {count} time(s); a pass that runs the "
                + "conversion's own call raises it exactly as often as the conversion does.");
        }
    }

    [Theory]
    [InlineData("NUM/cjk-era-detect")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("PARSE/print-settings")]
    public void Two_diagnose_runs_produce_the_same_report_apart_from_its_timings(string fixture)
    {
        // FS-00 §3 R4, over the two passes RE-1458 added. The format-code pass publishes a code once
        // per run and the header/footer pass once per slot, and both cadences are sets: one kept
        // past its run — a static, a cache keyed on the workbook — would leave the second report of
        // the same bytes without the rows the first one carried. Same exception as
        // CliShapeGradingTests' row: the timings block, and nothing else.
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
            .ShouldNotBeEmpty($"{fixture}: a diagnose of this workbook refuses what RE-1458's passes read.");
    }

    [Fact]
    public void A_value_a_conversion_quotes_never_reaches_the_diagnose_while_the_codes_own_token_does()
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

        // Not vacuous, asserted first: the conversion of these bytes DOES quote both values, through
        // FS-02's occurrence channel — so the probe reaches the two templates that carry a value,
        // and a diagnose that formatted these cells would have the same two sentences to publish.
        Warnings(converted, NumberFormatWarnings.NoConditionalSectionMatched)
            .ShouldHaveSingleItem("the value matches neither of the code's two conditional sections")
            .GetProperty("message").GetString().ShouldNotBeNull().ShouldContain(UnmatchedValue);
        Warnings(converted, NumberFormatWarnings.DateSerialOutOfRange)
            .ShouldHaveSingleItem("the serial is past the 1900 date system's last renderable day")
            .GetProperty("message").GetString().ShouldNotBeNull().ShouldContain(OutOfRangeSerial);

        // The control FS-09 §5 asks of a leak test: a markup token the report still quotes. The era
        // code's modifier is a producer's characters in styles.xml, compiled by the pass and quoted
        // by the code that exists to say it was not understood — in both surfaces, so a fix that
        // dropped every workbook-derived string could not pass the sweep below as compliance.
        diagnose.ExitCode.ShouldBe(UnsupportedContent, "the era code is the probe's one refusal.");
        Warnings(diagnosed, NumberFormatWarnings.UnsupportedModifier)
            .ShouldHaveSingleItem()
            .GetProperty("message").GetString().ShouldNotBeNull().ShouldContain(EraToken);
        diagnose.Diagnostics.ShouldContain(EraToken, Case.Sensitive);

        // FS-02's occurrence channel does not reach a diagnose at all — not merely its values.
        foreach (string code in (string[])[
            NumberFormatWarnings.NoConditionalSectionMatched,
            NumberFormatWarnings.NegativeDateUnder1900,
            NumberFormatWarnings.DateSerialOutOfRange])
        {
            Warnings(diagnosed, code).ShouldBeEmpty(
                $"{code} is a reading of a value under a code, and a diagnose formats no value.");
        }

        // And the sweep: every string the document carries, decoded, and the block printed on the
        // way past it.
        string published = string.Join('\n', Strings(diagnosed));
        foreach (string value in (string[])[UnmatchedValue, OutOfRangeSerial])
        {
            published.ShouldNotContain(value, Case.Sensitive, "a cell's value reached the diagnose report.");
            diagnose.Diagnostics.ShouldNotContain(value, Case.Sensitive, "a cell's value reached the summary.");
        }
    }

    /// <summary>One <c>unsupported</c> row as this class spells it: the id and its count.</summary>
    private static string Row(string featureId, int count) => $"{featureId} x{count}";

    /// <summary>A report's <c>unsupported</c> rows, spelled by <see cref="Row"/>, in ordinal order.</summary>
    private static string[] Unsupported(JsonElement report, string[]? except = null) =>
    [
        .. report.GetProperty("features").EnumerateArray()
            .Where(static entry => entry.GetProperty("status").GetString() == FeatureStatus.Unsupported.ToToken())
            .Where(entry => except?.Contains(entry.GetProperty("id").GetString(), StringComparer.Ordinal) != true)
            .Select(static entry => Row(
                entry.GetProperty("id").GetString() ?? string.Empty,
                entry.GetProperty("count").GetInt32()))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// How often a report raised each of FS-02's and FS-03's codes — <c>W21xx</c> and <c>W30xx</c>,
    /// the two modules RE-1458's passes run.
    /// </summary>
    private static Dictionary<string, int> Codes(JsonElement report) =>
        report.GetProperty("warnings").EnumerateArray()
            .Select(static warning => warning.GetProperty("code").GetString() ?? string.Empty)
            .Where(static code => code.StartsWith("W21", StringComparison.Ordinal)
                || code.StartsWith("W30", StringComparison.Ordinal))
            .GroupBy(static code => code, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);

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
    /// <c>B1</c> carries <c>1</c> under <c>[DBNum1]0</c> — FS-02's <c>CjkEraModifier</c>, decided at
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
                + "<numFmt numFmtId=\"164\" formatCode=\"[DBNum1]0\"/>"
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
