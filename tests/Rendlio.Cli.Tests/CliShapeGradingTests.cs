using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Layout;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5's drawing-frame grade read back out of the reports real runs wrote: <c>sheets diagnose
/// --report</c>, beside <c>sheets convert --report</c> where the claim is that the two agree, over
/// the committed packages whose drawing parts state an <c>xdr:sp</c>, <c>xdr:cxnSp</c> or
/// <c>xdr:grpSp</c> (RE-1434).
/// </summary>
/// <remarks>
/// <para><b>Why here rather than beside the pass.</b> <c>Rendlio.Layout.Tests</c>'
/// <c>DrawingLayerClassifyTests</c> asks <c>DrawingLayer.Classify</c> directly and
/// <c>Rendlio.Engine.Tests</c>' <c>WorkbookInspectionTests</c> drives the pipeline through
/// <c>ConversionEngine</c>; neither is the binary a user runs, and RE-1434's defect was a property of
/// that binary — <c>LAY/unknown-preset</c>, whose only unsupported construct is an autoshape of no known preset,
/// diagnosed at exit 0 and converted at exit 2. This class is that sentence's two commands end to
/// end: CLI → <c>ConversionEngine</c> → <c>WorkbookInspection</c> → <c>DrawingLayer.Classify</c>,
/// and the report file each one wrote. <c>CliImageFlaggingTests</c> and
/// <c>CliChartFlaggingTests</c> are the same assertion for the other two drawing fronts, and the
/// shape this file follows.</para>
/// <para><b>And the two properties the grade has to keep now that a diagnose reaches a drawing
/// part.</b> FS-09 §5 says which strings it publishes — fixed details, the frame's
/// <c>xdr:cNvPr/@name</c>, the markup its W42xx templates quote — and that "a text box's body is
/// on the model and the grade never reads it". A text box's body is text a user typed, so that
/// sentence is a privacy claim of the same kind as the cell rule beside it, and
/// <see cref="No_text_box_body_reaches_the_diagnose_report_or_its_summary"/> holds it. FS-00 §3 R4's
/// determinism is the other: <c>CliDiagnoseFixtureTests</c> asserts it over a package with no
/// drawing part, which this pass never reaches.</para>
/// </remarks>
public sealed class CliShapeGradingTests : IDisposable
{
    /// <summary>FS-19's fixture for §2.1's second arm: a shape whose name is no preset beside one that is drawn.</summary>
    private const string UnknownPreset = "LAY/unknown-preset";

    /// <summary>That frame, as FS-09 §2 locates it: sheet, no anchor corner, <c>cNvPr/@name</c>.</summary>
    private const string UnknownLocation = "Unknown!!No such preset";

    private static readonly int UnsupportedContent = ReportStatus.UnsupportedContent.ToExitCode();

    /// <summary>FS-19's three ids for the frame kinds layer 7 draws.</summary>
    private static readonly string[] Drawn =
    [
        Features.F_LAY_Shape,
        Features.F_LAY_Connector,
        Features.F_LAY_GroupShape,
    ];

    private readonly string _scratch;

    public CliShapeGradingTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-shapes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    /// <summary>
    /// The text-box bodies the privacy sweep looks for, per package, with the frame each body belongs
    /// to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each string occurs in the fixture's drawing part as an <c>a:t</c> run and nowhere in the
    /// engine's own sources, so the report can carry it for no legitimate reason;
    /// <see cref="Every_body_this_class_sweeps_for_is_still_in_its_fixtures_drawing_part"/> holds the
    /// first half to the committed bytes. Short or common runs — <c>Top</c>, <c>Centre</c>,
    /// <c>Upright</c> — are left out because a frame name or an engine sentence carries the same
    /// characters, and a sweep that can fail for an honest reason is one nobody trusts.
    /// </para>
    /// <para>
    /// Four packages, because the grade reaches a body by three routes: a top-level text box
    /// (<c>LAY/textbox-rich</c>, <c>LAY/shapes-flagged</c>), a rotated one
    /// (<c>LAY/shape-rotation</c>), and a group member's (<c>LAY/group-shapes</c>' <c>Scaled Text</c>,
    /// inside <c>Scaled Group</c> — so the frame the grade locates is the group).
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, string[]> Bodies => new()
    {
        {
            "LAY/textbox-rich",
            "Mixed Runs",
            [
                "A paragraph long enough that a square wrap has to divide it into several lines",
                "First line, which is long enough to overrun its box",
                "Second line",
                "Charred",
                "Numbered",
                "Struck",
            ]
        },
        { "LAY/shapes-flagged", "TextBox 3", ["Text no page carries"] },
        { "LAY/shape-rotation", "Text Rot270", ["Two seventy"] },
        { "LAY/group-shapes", "Scaled Group", ["In group"] },
    };

    [Fact]
    public void A_shape_of_no_known_preset_takes_both_verbs_to_exit_2_and_both_reports_name_it()
    {
        // RE-1434's repro, as the two commands a user runs. Before it the diagnose exited 0 here:
        // the shape is this package's only unsupported construct, layer 7 had taken its kind over
        // from the pre-render pass, and nothing in a diagnose ran layer 7's decision.
        JsonElement diagnosed = Run("diagnose", UnknownPreset, out int diagnoseExit);
        JsonElement converted = Run("convert", UnknownPreset, out int convertExit);

        diagnoseExit.ShouldBe(
            UnsupportedContent,
            "FS-09 §4's exit 2 is 'this file contains content Rendlio Sheets would not fully "
            + "render' — a property of the file, not of the command that asked about it.");
        convertExit.ShouldBe(diagnoseExit);

        foreach (JsonElement report in new[] { diagnosed, converted })
        {
            report.GetProperty("result").GetProperty("status").GetString()
                .ShouldBe(ReportStatus.UnsupportedContent.ToToken());
        }

        // FS-19 §2.1's honest flag: one occurrence, at that shape, in the same sentence from both.
        JsonElement fromDiagnose = FeatureEntries(diagnosed, Features.F_LAY_ShapeGeometryOther)
            .ShouldHaveSingleItem("the diagnose names the preset nobody knows");
        JsonElement fromConvert = FeatureEntries(converted, Features.F_LAY_ShapeGeometryOther)
            .ShouldHaveSingleItem("the conversion names it too");

        foreach (JsonElement entry in new[] { fromDiagnose, fromConvert })
        {
            entry.GetProperty("status").GetString().ShouldBe(FeatureStatus.Unsupported.ToToken());
            entry.GetProperty("count").GetInt32().ShouldBe(1);
            entry.GetProperty("locations").EnumerateArray().Select(Spell).ShouldBe([UnknownLocation]);
        }

        fromDiagnose.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("noSuchShape");
        fromDiagnose.GetProperty("detail").GetString()
            .ShouldBe(fromConvert.GetProperty("detail").GetString());

        // And W4201, which names the preset a second time, from both verbs and at the same frame.
        JsonElement diagnoseWarning = Warnings(diagnosed, ShapeWarnings.PresetNotImplemented)
            .ShouldHaveSingleItem();
        JsonElement convertWarning = Warnings(converted, ShapeWarnings.PresetNotImplemented)
            .ShouldHaveSingleItem();

        diagnoseWarning.GetProperty("message").GetString().ShouldNotBeNull().ShouldContain("noSuchShape");
        diagnoseWarning.GetProperty("message").GetString()
            .ShouldBe(convertWarning.GetProperty("message").GetString());
        Spell(diagnoseWarning.GetProperty("location")).ShouldBe(UnknownLocation);
        Spell(convertWarning.GetProperty("location")).ShouldBe(UnknownLocation);
    }

    [Fact]
    public void Two_diagnose_runs_of_a_drawing_package_produce_the_same_report_apart_from_its_timings()
    {
        // FS-00 §3 R4, over the pass a package with no drawing part never reaches — the one
        // CliDiagnoseFixtureTests' own row runs over has none. Same exception, scoped the same way:
        // the timings block, and nothing else.
        JsonNode first = Diagnosed(UnknownPreset, "first.json");
        JsonNode second = Diagnosed(UnknownPreset, "second.json");

        first["timings"].ShouldNotBeNull("the block the comparison below excludes has to be there.");
        first["timings"] = new JsonObject();
        second["timings"] = new JsonObject();

        second.ToJsonString().ShouldBe(
            first.ToJsonString(),
            "two diagnose runs of one drawing package disagreed about something that is not a timing.");

        // Not vacuous: the frame grade ran in both, so the comparison above covered its rows.
        Rows(first)
            .Where(static entry => entry.Status == FeatureStatus.Rendered.ToToken()
                && entry.Id is string id
                && Drawn.Contains(id, StringComparer.Ordinal))
            .ShouldNotBeEmpty("a diagnose grades every frame layer 7 draws (FS-09 §5)");
    }

    [Theory]
    [MemberData(nameof(Bodies))]
    public void No_text_box_body_reaches_the_diagnose_report_or_its_summary(
        string fixture,
        string frame,
        string[] bodies)
    {
        string reportPath = Path.Combine(_scratch, fixture.Replace('/', '-') + ".json");
        var run = CliRun.Of("sheets", "diagnose", CliTestPaths.FixtureInput(fixture), "--report", reportPath);

        File.Exists(reportPath).ShouldBeTrue($"{fixture}: no report at {reportPath}. {run.Diagnostics}");
        using var document = JsonDocument.Parse(File.ReadAllText(reportPath));

        // Not vacuous, asserted before the sweep: the grade ran over the frame whose body is swept
        // for — a `rendered` row of one of layer 7's kinds locates it, which nothing but the grade
        // writes in a diagnose — and that row is also the control FS-09 §5 asks of a leak test, a
        // workbook-derived token the report still quotes. A build that stopped grading frames, or
        // that stopped quoting names, fails here rather than passing the sweep below by silence.
        document.RootElement.GetProperty("features").EnumerateArray()
            .Where(static entry => entry.GetProperty("status").GetString() == FeatureStatus.Rendered.ToToken()
                && entry.GetProperty("id").GetString() is string id
                && Drawn.Contains(id, StringComparer.Ordinal))
            .SelectMany(static entry => entry.GetProperty("locations").EnumerateArray())
            .Select(static location => location.TryGetProperty("objectId", out JsonElement id) ? id.GetString() : null)
            .ShouldContain(frame, $"{fixture}: the grade's rendered row locates '{frame}'.");

        // The document a user receives, every string in it decoded — so a body the serializer
        // escaped on the way out cannot slip past a search of the raw text — and the block printed
        // on the way past it.
        string published = string.Join('\n', Strings(document.RootElement));
        foreach (string body in bodies)
        {
            published.ShouldNotContain(body, Case.Sensitive, $"{fixture}: a text box's body reached the report.");
            run.Diagnostics.ShouldNotContain(body, Case.Sensitive, $"{fixture}: a text box's body reached the summary.");
        }
    }

    [Theory]
    [MemberData(nameof(Bodies))]
    public void Every_body_this_class_sweeps_for_is_still_in_its_fixtures_drawing_part(
        string fixture,
        string frame,
        string[] bodies)
    {
        // The guard on the guard, for DiagnoseCellContentPrivacyTests' reason: every string above
        // is a transcription of a committed package, and a transcription rots in the one direction
        // that matters — regenerate the fixture with a body reworded and the sweep still passes,
        // having stopped searching for anything.
        string part = DrawingPart(fixture);

        part.ShouldContain($"name=\"{frame}\"", Case.Sensitive, $"{fixture} no longer names a frame '{frame}'.");
        foreach (string body in bodies)
        {
            part.ShouldContain(
                body,
                Case.Sensitive,
                $"'{body}' is swept for as one of {fixture}'s text-box bodies; it is no longer in its "
                + "drawing part, so the sweep that names it is now searching for nothing.");
        }
    }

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
        File.Exists(reportPath).ShouldBeTrue($"{verb} {fixture}: no report at {reportPath}. {run.Diagnostics}");

        // Cloned so the document can be disposed and the element still read, as
        // CliDiagnoseFixtureTests does for the same reason.
        using var document = JsonDocument.Parse(File.ReadAllText(reportPath));
        return document.RootElement.Clone();
    }

    /// <summary>A diagnose report over a fixture, as a mutable tree.</summary>
    private JsonNode Diagnosed(string fixture, string name)
    {
        string path = Path.Combine(_scratch, name);
        CliRun.Of("sheets", "diagnose", CliTestPaths.FixtureInput(fixture), "--report", path);
        File.Exists(path).ShouldBeTrue(path);

        return JsonNode.Parse(File.ReadAllText(path))
            ?? throw new InvalidOperationException($"{name} is JSON null.");
    }

    /// <summary>Every <c>features[]</c> entry of a mutable report, as its id and status.</summary>
    private static IEnumerable<(string? Id, string? Status)> Rows(JsonNode report) =>
        report["features"]?.AsArray()
            .Select(static entry => (entry?["id"]?.GetValue<string>(), entry?["status"]?.GetValue<string>()))
        ?? [];

    /// <summary>Every <c>features[]</c> entry carrying one id.</summary>
    private static List<JsonElement> FeatureEntries(JsonElement report, string featureId) =>
    [
        .. report.GetProperty("features").EnumerateArray().Where(feature =>
            string.Equals(feature.GetProperty("id").GetString(), featureId, StringComparison.Ordinal)),
    ];

    private static IReadOnlyList<JsonElement> Warnings(JsonElement report, string code) =>
    [
        .. report.GetProperty("warnings").EnumerateArray().Where(warning =>
            string.Equals(warning.GetProperty("code").GetString(), code, StringComparison.Ordinal)),
    ];

    /// <summary>A location as <c>sheet!ref!objectId</c>, an absent component spelled empty.</summary>
    private static string Spell(JsonElement location) =>
        $"{Component(location, "sheet")}!{Component(location, "ref")}!{Component(location, "objectId")}";

    private static string? Component(JsonElement location, string name) =>
        location.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

    /// <summary>Every string value in a document, at any depth, decoded.</summary>
    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString() ?? string.Empty],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(static property => Strings(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        _ => [],
    };

    /// <summary>A fixture's drawing part, read from the committed package.</summary>
    /// <remarks>
    /// Every package this class names carries exactly one, which the read asserts rather than
    /// assumes: a second drawing part would be a second place a body could sit.
    /// </remarks>
    private static string DrawingPart(string fixture)
    {
        using ZipArchive package = ZipFile.OpenRead(CliTestPaths.FixtureInput(fixture));

        ZipArchiveEntry entry = package.Entries
            .Where(static candidate => candidate.FullName.StartsWith("xl/drawings/drawing", StringComparison.Ordinal)
                && candidate.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"{fixture} carries one drawing part.");

        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
