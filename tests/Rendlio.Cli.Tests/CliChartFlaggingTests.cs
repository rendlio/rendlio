using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Rendlio.Charts;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-05 <b>§12</b>'s detection read back out of a report a real run wrote: <c>sheets diagnose
/// --report</c> over the committed <c>CHT/detect-families</c> package — and, for the one sentence
/// that differs by verb, <c>sheets convert --report</c> beside it.
/// </summary>
/// <remarks>
/// <para><b>Why here rather than beside the stage.</b> <c>Rendlio.Charts.Tests</c> drives
/// <c>ChartParts.Report</c> through <c>ChartRun</c>, which is that assembly's own replica of the
/// pipeline — it opens the container, builds the graph and calls the stage itself. A replica cannot
/// see whether the shipping pipeline calls the stage at all, so cutting the one link that reaches
/// it — the <c>ChartParts.Report(package, graph, governor, report)</c> line in
/// <c>Rendlio.Engine.WorkbookLoading</c> — leaves every one of those tests green with the stage
/// present, correct, and reachable by nothing a user runs. This class is the assertion that it is
/// <em>wired</em>: CLI → <c>ConversionEngine</c> → <c>WorkbookInspection</c> →
/// <c>WorkbookLoading</c> → <c>ChartParts</c>, end to end. FS-05 §1–§2's model read is a second
/// call in that same loader and is deliberately not on this chain: it reports nothing, so no
/// report-level assertion anywhere could notice its absence — what holds it is
/// <c>Rendlio.Engine.Tests.WorkbookLoadingTests</c>, which reads the models off the loader's own
/// return value. <c>CliImageFlaggingTests</c> is the same assertion for the images half of RE-668,
/// and is the shape this file follows.</para>
/// <para><b>And it is the measurement the gap was reported with.</b> RE-668 established the hole by
/// running <c>rendlio sheets diagnose --report</c> over the corpus and reading the <c>features[]</c>
/// each chart-tagged file produced — 214 file-tag pairs, every one <c>absent</c>. RE-801 closed the
/// images half; the same verb over the fixture that stands in for those corpus arms is what makes
/// the charts half durable rather than a number in a notes file. The corpus mirror itself is not
/// checked out here (<c>corpus/</c> is absent from the worktree), so this one package is the in-tree
/// population.</para>
/// <para>The part names and the W4021 sentences below are transcribed rather than imported —
/// <c>Rendlio.Charts.Tests</c> is another assembly — so a fixture that gains or loses a chart part
/// reds this class on purpose, which is the device the fixture's README describes.</para>
/// </remarks>
public sealed class CliChartFlaggingTests : IDisposable
{
    private const string Fixture = "CHT/detect-families";

    private static readonly int UnsupportedContent = ReportStatus.UnsupportedContent.ToExitCode();

    /// <summary>
    /// The statuses <c>docs/RUBRIC.md</c> §8 admits for a tag beyond the release under test:
    /// "never <c>rendered</c>, never absent".
    /// </summary>
    private static readonly string[] BeyondThisRelease =
    [
        FeatureStatus.Approximated.ToToken(),
        FeatureStatus.Unsupported.ToToken(),
        FeatureStatus.Skipped.ToToken(),
    ];

    private readonly string _scratch;

    public CliChartFlaggingTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-charts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    /// <summary>
    /// The package's eight chart parts and the W4021 sentence each one earns, in graph order.
    /// </summary>
    /// <remarks>
    /// The message is spelled out per part rather than counted, because per-family attribution is
    /// the whole of what RE-668 asks for: a stage that reported the union of every part's plots
    /// against every part would satisfy a count assertion and fail here. <c>chart7</c> is the combo
    /// — two chart-type children, named in document order.
    /// </remarks>
    public static TheoryData<string, string> Parts => new()
    {
        { "xl/charts/chart1.xml", "Chart 'xl/charts/chart1.xml' (pieChart) not rendered." },
        { "xl/charts/chart2.xml", "Chart 'xl/charts/chart2.xml' (barChart) not rendered." },
        { "xl/charts/chart3.xml", "Chart 'xl/charts/chart3.xml' (barChart) not rendered." },
        { "xl/charts/chart4.xml", "Chart 'xl/charts/chart4.xml' (lineChart) not rendered." },
        { "xl/charts/chart5.xml", "Chart 'xl/charts/chart5.xml' (lineChart) not rendered." },
        { "xl/charts/chart6.xml", "Chart 'xl/charts/chart6.xml' (scatterChart) not rendered." },
        { "xl/charts/chart7.xml", "Chart 'xl/charts/chart7.xml' (areaChart, lineChart) not rendered." },
        { "xl/charts/chart8.xml", "Chart 'xl/charts/chart8.xml' (doughnutChart) not rendered." },
    };

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Theory]
    [MemberData(nameof(Parts))]
    public void Every_chart_part_earns_its_own_sentence_in_the_report_the_command_wrote(
        string part,
        string message)
    {
        JsonElement report = Diagnose(out int exitCode);

        exitCode.ShouldBe(
            UnsupportedContent,
            "FS-01 §7 band 2: a chart that would change printed output and is not drawn is "
            + "`unsupported`, and the ladder's exit code follows the status.");
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.UnsupportedContent.ToToken());

        // One sentence per part, located on the part — FS-09 §2's `objectId`, because a chart part
        // belongs to no cell; which sheet anchors it is knowable only from the drawing's own
        // anchors, and this stage is handed a part graph rather than a model. `DrawingReader`
        // resolves that (`DrawingFrame.ChartPartName`) a stage later, after the worksheet the
        // drawing hangs off has been read, so the decision here is unchanged — see `ChartParts`.
        JsonElement warning = Warnings(report, ChartWarnings.ChartNotRendered)
            .Where(candidate => string.Equals(
                candidate.GetProperty("location").GetProperty("objectId").GetString(),
                part,
                StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single W4021 for {part}");

        warning.GetProperty("message").GetString().ShouldBe(message);
        warning.GetProperty("severity").GetString().ShouldBe(WarningSeverity.Warn.ToToken());
    }

    [Fact]
    public void The_whole_chart_registry_reaches_the_shipped_path_and_nothing_else_speaks_for_it()
    {
        JsonElement report = Diagnose(out _);

        // Read out of the generated registry rather than transcribed, so a row added to
        // spec/features.yaml arrives here as a failure instead of going quietly unreported by the
        // one verb that can reach this stage today.
        IReadOnlyList<string> registered =
            [.. Features.All.Where(static id => id.StartsWith("F-CHT-", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)];

        registered.Count.ShouldBe(22);
        report.GetProperty("features").EnumerateArray()
            .Select(static feature => feature.GetProperty("id").GetString())
            .Where(static id => id?.StartsWith("F-CHT-", StringComparison.Ordinal) == true)
            .Order(StringComparer.Ordinal)
            .ShouldBe(registered);

        // Non-vacuity, and the per-part claim over the whole package: eight sentences, and W4021 is
        // the only code this package produces. A stray W1xxx would mean the parse found something
        // else to complain about and the entries above were measuring the wrong run.
        Warnings(report, ChartWarnings.ChartNotRendered).Count.ShouldBe(8);
        report.GetProperty("warnings").EnumerateArray()
            .Select(static warning => warning.GetProperty("code").GetString())
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([ChartWarnings.ChartNotRendered]);
    }

    [Fact]
    public void The_rubric_gate_the_gap_was_filed_against_is_satisfied_for_every_chart_tag()
    {
        // `docs/RUBRIC.md` §8, stated as it is written rather than as this stage happens to
        // implement it: for every tag beyond the release under test the report carries a
        // `features[]` entry with a status in {approximated, unsupported, skipped} and a count of at
        // least one — "never `rendered`, never absent". §8 makes that a release blocker at every
        // gate regardless of visual scores, which is why RE-668 was filed as a defect rather than
        // held behind the M1-stretch milestone that will draw these charts.
        //
        // Deliberately not a restatement of the test above: that one pins the arm this release
        // chose, this one pins the property that must hold whichever arm a later release moves to.
        // The first family landing flips `unsupported` to `rendered` for its own row and reds this
        // on purpose — at which point that tag is no longer beyond the release and §8 stops applying
        // to it.
        JsonElement report = Diagnose(out _);

        foreach (string id in Features.All.Where(static id =>
            id.StartsWith("F-CHT-", StringComparison.Ordinal)))
        {
            JsonElement entry = FeatureEntries(report, id)
                .ShouldHaveSingleItem($"RUBRIC §8: {id} is absent from {Fixture}'s report.");

            entry.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1, id);
            entry.GetProperty("status").GetString().ShouldBeOneOf(BeyondThisRelease);
            entry.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
            entry.GetProperty("locations").EnumerateArray().ShouldNotBeEmpty(id);
        }

        // The other codes FS-05 publishes are each a claim about a rendering ("plot omitted",
        // "series not rendered", "explosion ignored"), and at M1 nothing is rendered whatever the
        // workbook carries — so W4021 is the whole sentence. Asserted on the shipped path as well as
        // on the stage's own, because a family renderer wired in ahead of its fixture would show up
        // here first.
        IReadOnlyList<string> published = PublishedCodes();

        published.Count.ShouldBe(22, "FS-05's table is twenty-two rows; the census matched " + published.Count);
        foreach (string code in published)
        {
            if (!string.Equals(code, ChartWarnings.ChartNotRendered, StringComparison.Ordinal))
            {
                Warnings(report, code).ShouldBeEmpty(code);
            }
        }
    }

    [Fact]
    public void Every_chart_row_a_diagnose_report_carries_names_the_verb_that_wrote_it()
    {
        // FS-05 OPEN-32(l)'s second policy question, read off the shipped report rather than off the
        // constant. `diagnose` stops after MODEL (FS-09 §5) and offers no chart to a renderer, so it
        // defers §12's sentence and settles it itself — with a detail that names the verb and points
        // at `convert --report`, instead of the generic one, which says the part's family has not
        // landed. For `chart1` to `chart4`, `chart6` and `chart7`'s area half that generic sentence is
        // now false: `convert` draws all six.
        //
        // The deferral costs a parameter on the loader and buys nothing unless the payload survives
        // the trip, and nothing else in the tree reads it: `ChartDetectionLedger.Report` took
        // `detail`, null-checked it, and dropped it on the floor by calling an overload that
        // hardcoded the generic text. Every gate stayed green — the null-check is a use, so no
        // unused-parameter warning — while `diagnose` told a user that a chart `convert` renders
        // correctly belonged to a family that had not landed.
        JsonElement report = Diagnose(out _);

        foreach (string id in Features.All.Where(static id =>
            id.StartsWith("F-CHT-", StringComparison.Ordinal)))
        {
            FeatureEntries(report, id)
                .ShouldHaveSingleItem(id)
                .GetProperty("detail")
                .GetString()
                .ShouldBe(ChartParts.NotRenderedByThisVerbDetail, id);
        }

        // Non-vacuity, and the reason the sentence matters: the three families `convert` renders are
        // among the rows above. A fixture that stopped carrying them would leave the loop true of
        // nothing but constructs no verb draws, which is the case the generic sentence fits.
        IReadOnlyList<string> charted =
        [
            .. report.GetProperty("features").EnumerateArray()
                .Select(static feature => feature.GetProperty("id").GetString())
                .Where(static id => id?.StartsWith("F-CHT-", StringComparison.Ordinal) == true)
                .Select(static id => id!),
        ];

        charted.ShouldContain(Features.F_CHT_ColumnClustered);
        charted.ShouldContain(Features.F_CHT_BarClustered);
        charted.ShouldContain(Features.F_CHT_Line);
        charted.ShouldContain(Features.F_CHT_Area);
        charted.ShouldContain(Features.F_CHT_Pie);
        charted.ShouldContain(Features.F_CHT_Scatter);

        // And the text that was shipped in its place reaches no row of a `diagnose` report at all.
        report.GetProperty("features").EnumerateArray()
            .Select(static feature =>
                feature.TryGetProperty("detail", out JsonElement detail) ? detail.GetString() : null)
            .ShouldNotContain(ChartParts.NotRenderedDetail);
    }

    [Fact]
    public void A_diagnose_whose_workbook_does_not_parse_names_the_verb_in_every_chart_row_too()
    {
        // The same OPEN-32(l) clause on the run that does NOT reach the statement above. FS-01 §1.4
        // makes a malformed required part fatal, so the loader's failure arm is what publishes §12's
        // rows (FS-05 Open 14, and FS-12 §10.4 writes the report for the failed run anyway) — and
        // for one release that arm published the generic sentence whatever the verb, so `diagnose`
        // over a corrupt workbook told the user that `column-clustered` and `bar-clustered` belong
        // to a family that has not landed. The clause is unqualified and so is this: a diagnose run
        // that fails is a diagnose run.
        //
        // End to end rather than at the seam, and deliberately: the loader's own suite can hold the
        // failure arm's payload, but only a run of the binary can say that the verb hands it the
        // sentence THIS verb owes. The two halves of that are what the defect fell between.
        JsonElement report = Diagnose(PackageWithUnparsableSheet(), "broken-sheet", out int exitCode);

        exitCode.ShouldBe(
            ReportStatus.InvalidInput.ToExitCode(),
            "FS-01 §1.4: the workbook references the sheet, so the malformed part is fatal.");
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.InvalidInput.ToToken());

        IReadOnlyList<string> charted =
        [
            .. report.GetProperty("features").EnumerateArray()
                .Select(static feature => feature.GetProperty("id").GetString())
                .Where(static id => id?.StartsWith("F-CHT-", StringComparison.Ordinal) == true)
                .Select(static id => id!),
        ];

        // Non-vacuity twice over: the rows survived the failure at all (Open 14's property, which is
        // why the detection reads ahead of the intake), and the three families `convert` draws are
        // among them — they are what makes the generic sentence a false statement rather than a
        // clumsy one.
        charted.ShouldNotBeEmpty("a failed diagnose still owes §12 its rows.");
        charted.ShouldContain(Features.F_CHT_ColumnClustered);
        charted.ShouldContain(Features.F_CHT_BarClustered);
        charted.ShouldContain(Features.F_CHT_Line);
        charted.ShouldContain(Features.F_CHT_Area);
        charted.ShouldContain(Features.F_CHT_Pie);
        charted.ShouldContain(Features.F_CHT_Scatter);

        foreach (string id in charted)
        {
            FeatureEntries(report, id)
                .ShouldHaveSingleItem(id)
                .GetProperty("detail")
                .GetString()
                .ShouldBe(ChartParts.NotRenderedByThisVerbDetail, id);
        }
    }

    [Fact]
    public void A_convert_whose_workbook_does_not_parse_keeps_section_12s_own_sentence_in_every_chart_row()
    {
        // The other verb on the same failure arm, and the half the test above cannot see. `convert`
        // defers §12's sentence as well — its painter consumes what it draws, so the settling call
        // waits for LAYOUT — and since RE-1453 it names that sentence at the deferral, because a load
        // that throws publishes the ledger itself and the call after LAYOUT is never reached. For this
        // verb the text is §12's own: OPEN-32(l) keeps it for every part no painter consumed, and a
        // run that failed before LAYOUT consumed none.
        //
        // What this pins is the argument, not the arm. The loader's failure arm is shared and the
        // test above holds it to the deferring caller's words; nothing there can tell which words
        // THIS verb hands over. One copied from diagnose would have a failed convert tell its user
        // that the report comes from the diagnose verb, and send them to `convert --report` — the
        // command they just ran.
        JsonElement report = Convert(PackageWithUnparsableSheet(), "broken-sheet-convert", out int exitCode);

        exitCode.ShouldBe(
            ReportStatus.InvalidInput.ToExitCode(),
            "FS-01 §1.4: the workbook references the sheet, so the malformed part is fatal.");
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.InvalidInput.ToToken());

        IReadOnlyList<string> charted =
        [
            .. report.GetProperty("features").EnumerateArray()
                .Select(static feature => feature.GetProperty("id").GetString())
                .Where(static id => id?.StartsWith("F-CHT-", StringComparison.Ordinal) == true)
                .Select(static id => id!),
        ];

        // Non-vacuity, and the reason it is these three: a convert that succeeds DRAWS them, so its
        // report carries no row for any of them (FS-09 §3 keeps `rendered` out of a convert report).
        // Present here, they are the ledger's — the run failed before a painter could consume a
        // part — and they are the rows a verb's sentence would be most wrong about.
        charted.ShouldNotBeEmpty("a failed convert still owes §12 its rows.");
        charted.ShouldContain(Features.F_CHT_ColumnClustered);
        charted.ShouldContain(Features.F_CHT_BarClustered);
        charted.ShouldContain(Features.F_CHT_Line);
        charted.ShouldContain(Features.F_CHT_Area);
        charted.ShouldContain(Features.F_CHT_Pie);
        charted.ShouldContain(Features.F_CHT_Scatter);

        foreach (string id in charted)
        {
            FeatureEntries(report, id)
                .ShouldHaveSingleItem(id)
                .GetProperty("detail")
                .GetString()
                .ShouldBe(ChartParts.NotRenderedDetail, id);
        }
    }

    /// <summary>
    /// Every W40xx code <see cref="ChartWarnings"/> publishes, read off the type.
    /// </summary>
    /// <remarks>
    /// Reflected rather than transcribed, and rather than read from <c>ChartWarnings.Rows</c> —
    /// that list is <c>internal</c> and its <c>InternalsVisibleTo</c> grant is to
    /// <c>Rendlio.Charts.Tests</c> alone. The public constants are the same set seen from outside
    /// the module, which is the vantage point this class tests from; the count above is what keeps
    /// the census from going quietly empty.
    /// </remarks>
    /// <returns>The codes, in declaration order.</returns>
    private static IReadOnlyList<string> PublishedCodes() =>
    [
        .. typeof(ChartWarnings)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!),
    ];

    private static IReadOnlyList<JsonElement> Warnings(JsonElement report, string code) =>
    [
        .. report.GetProperty("warnings").EnumerateArray().Where(warning =>
            string.Equals(warning.GetProperty("code").GetString(), code, StringComparison.Ordinal)),
    ];

    /// <summary>Every <c>features[]</c> entry carrying one id.</summary>
    private static List<JsonElement> FeatureEntries(JsonElement report, string featureId) =>
    [
        .. report.GetProperty("features").EnumerateArray().Where(feature =>
            string.Equals(feature.GetProperty("id").GetString(), featureId, StringComparison.Ordinal)),
    ];

    /// <summary>Runs <c>sheets diagnose --report</c> over the fixture and reads the report back.</summary>
    private JsonElement Diagnose(out int exitCode) =>
        Diagnose(CliTestPaths.FixtureInput(Fixture), Fixture.Replace('/', '-'), out exitCode);

    /// <summary>Runs <c>sheets diagnose --report</c> over one workbook and reads the report back.</summary>
    /// <param name="input">The workbook to diagnose.</param>
    /// <param name="name">The report file's name, without its extension.</param>
    /// <param name="exitCode">The exit code the run returned.</param>
    /// <returns>The report document's root.</returns>
    private JsonElement Diagnose(string input, string name, out int exitCode)
    {
        string path = Path.Combine(_scratch, name + ".json");
        var run = CliRun.Of("sheets", "diagnose", input, "--report", path);

        exitCode = run.ExitCode;
        return ReportAt(path, name, run);
    }

    /// <summary>
    /// Runs <c>sheets convert --report</c> over one workbook, writing the document beside the
    /// report, and reads the report back.
    /// </summary>
    /// <param name="input">The workbook to convert.</param>
    /// <param name="name">The report file's name, without its extension; the PDF takes the same.</param>
    /// <param name="exitCode">The exit code the run returned.</param>
    /// <returns>The report document's root.</returns>
    private JsonElement Convert(string input, string name, out int exitCode)
    {
        string path = Path.Combine(_scratch, name + ".json");
        var run = CliRun.Of(
            "sheets",
            "convert",
            input,
            "-o",
            Path.Combine(_scratch, name + ".pdf"),
            "--report",
            path);

        exitCode = run.ExitCode;
        return ReportAt(path, name, run);
    }

    /// <summary>The report one run wrote, read back.</summary>
    /// <param name="path">Where the run was told to write it.</param>
    /// <param name="name">The report file's name, for the failure message.</param>
    /// <param name="run">The run, whose diagnostics explain a missing report.</param>
    /// <returns>The report document's root.</returns>
    private static JsonElement ReportAt(string path, string name, CliRun run)
    {
        File.Exists(path).ShouldBeTrue($"{name}: no report at {path}. {run.Diagnostics}");

        // Cloned so the document can be disposed and the element still read, as
        // CliDiagnoseFixtureTests does for the same reason.
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    /// <summary>
    /// The fixture's package with its one worksheet replaced by markup that is not well-formed,
    /// written into this class's scratch directory.
    /// </summary>
    /// <returns>The path of the assembled workbook.</returns>
    /// <remarks>
    /// One edit, and every other byte is the committed fixture's: the eight chart parts, the
    /// drawing that anchors them and the relationships that reach them are untouched, so a chart
    /// row this run does not carry was lost by the failure and not by the package. Not a fixture —
    /// nothing but this class reads it — so it needs no <c>spec/excel-verdicts.json</c> row, and it
    /// is the same construction <c>Rendlio.Engine.Tests.WorkbookLoadingTests</c> makes for the
    /// loader's own failure arm: transcribed rather than shared, because that is another assembly.
    /// </remarks>
    private string PackageWithUnparsableSheet()
    {
        const string SheetPart = "xl/worksheets/sheet1.xml";

        // Well-formedness rather than schema, because that is what `PartReader` fails a required
        // part on (W1004) — a schema-invalid but well-formed sheet parses to a model and warns.
        const string Unparsable =
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"""
            + """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
            + """<sheetData><row r="1"><c r="A1"><v>1</v></c>""";

        string path = Path.Combine(_scratch, "broken-sheet.xlsx");
        bool replaced = false;

        using (ZipArchive source = ZipFile.OpenRead(CliTestPaths.FixtureInput(Fixture)))
        using (FileStream file = File.Create(path))
        using (var target = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                bool sheet = string.Equals(entry.FullName, SheetPart, StringComparison.Ordinal);
                replaced |= sheet;

                using Stream reading = entry.Open();
                using Stream writing = target.CreateEntry(entry.FullName).Open();

                if (sheet)
                {
                    writing.Write(Encoding.UTF8.GetBytes(Unparsable));
                }
                else
                {
                    reading.CopyTo(writing);
                }
            }
        }

        replaced.ShouldBeTrue($"the package no longer carries {SheetPart}");

        return path;
    }
}
