using System.IO.Compression;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-00 §3 stages 1–2 as the shared loader runs them, held to the one thing no pipeline test can
/// see on its own: that the tables it hands back beside the model are the tables the rest of the
/// tree already reads.
/// </summary>
/// <remarks>
/// <para>
/// The sequence itself is asserted by its consumers — <see cref="WorkbookInspectionTests"/> drives
/// it through <see cref="ConversionEngine.Convert"/> and <c>PARSE/cli-diagnose</c>'s committed
/// report is its byte-level oracle. What is left over, and what is here, is the half of the loader
/// a diagnose discards: the style table and the theme, which <see cref="WorkbookInspection"/> never
/// reads and which the layout stage takes as its own inputs.
/// </para>
/// <para>
/// <b>The comparison is against the other reader, not against a transcription.</b> The golden-IR
/// path builds its style table in <c>tests/Rendlio.Layout.Tests/LayoutFixtureRun.cs</c>, from the
/// same two <c>Rendlio.Ooxml</c> calls in the same order; that project references no engine
/// assembly, so those two calls are made again below rather than borrowed. A hand-written table of
/// expected numbers would pass whichever reader changed.
/// </para>
/// </remarks>
public sealed class WorkbookLoadingTests
{
    /// <summary>
    /// Three fonts, a workbook number format and twenty-nine <c>cellXfs</c> — enough shape that
    /// "the same table" is a claim, and nothing like <see cref="StyleTable.Synthetic"/>'s one slot.
    /// </summary>
    private const string StyledFixture = "LAY/indent-units";

    /// <summary>FS-05 §12's package: eight well-formed ChartML parts, and no theme.</summary>
    private const string ChartFixture = "CHT/detect-families";

    /// <summary>The accent1 the assembled package's theme declares, and the fill it resolves to.</summary>
    private const uint Accent1 = 0x44_72C4u;

    /// <summary>
    /// FS-01 §6.4's theme fixture: three of its font records take their typeface from the theme's
    /// <c>fontScheme</c>, and its <c>a:ea</c> / <c>a:cs</c> faces are decoys. See its README.
    /// </summary>
    private const string ThemedFixture = "STY/fonts-theme-scheme";

    [Fact]
    public void The_loader_hands_back_the_style_table_the_layout_path_reads()
    {
        StyleTable loaded = Load(StyledFixture).Styles;
        StyleTable layout = LayoutPathStyles(StyledFixture);

        loaded.FontCount.ShouldBe(layout.FontCount);
        loaded.FontCount.ShouldBe(3, "the fixture's styles.xml declares three, and Synthetic has one.");
        loaded.Fonts.ShouldBe(layout.Fonts);
        loaded.NormalStyle.ShouldBe(layout.NormalStyle);
        loaded.NormalStyle.ShouldBe(new NamedCellStyle("Normal", 0, StyleTable.NormalBuiltInId));
        loaded.CellFormats.Count.ShouldBe(layout.CellFormats.Count);
    }

    [Fact]
    public void The_theme_reaches_the_style_read_and_leaves_with_the_model()
    {
        LoadedWorkbook loaded = Load(ThemedFixture);

        loaded.Theme.ShouldNotBeNull("the fixture carries xl/theme/theme1.xml.");

        // FS-01 §6.4: `scheme` replaces the typeface with the theme's major/minor *latin* face. It
        // can only do that if the theme was read first and handed to the style reader — which is
        // the one ordering in the loader's sequence that a font name can falsify. Records 1 and 2
        // each state a competing `name` of their own, so a loader that read the styles with no
        // theme comes back holding "RendlioStatedFace"; one that took the wrong slot comes back
        // holding the "RendlioScriptDecoy" the theme's ea/cs faces are.
        loaded.Styles.Fonts[1].Name.ShouldBe("RendlioMajorLatin");
        loaded.Styles.Fonts[2].Name.ShouldBe("RendlioMinorLatin");
        loaded.Styles.Fonts.ShouldNotContain(font => font.Name == "RendlioScriptDecoy");
    }

    [Fact]
    public void The_model_is_the_whole_workbook_and_the_formula_facts_come_with_it()
    {
        LoadedWorkbook loaded = Load(StyledFixture);

        // `ReadWithParts` names the sheets; their rows exist only because the loader went on to
        // stream each worksheet part, so a sequence that stopped at the workbook part comes back
        // with sheets and no content.
        loaded.Workbook.Sheets.ShouldNotBeEmpty();
        loaded.Workbook.Sheets[0].Rows.ShouldNotBeEmpty();

        loaded.WorkbookPart.ShouldBe("xl/workbook.xml");
        loaded.Formulas.RecalcMode.ShouldBe(RecalcMode.Off, "FS-11 §2.1: M1 reads cached values.");
    }

    [Fact]
    public void The_chart_models_leave_with_the_workbook()
    {
        // FS-05 §1-§2: one ChartSpace per well-formed ChartML part the package reaches by a chart
        // relationship, keyed by OPC part name — the key DrawingFrame.ChartPartName carries.
        LoadedWorkbook loaded = Load(ChartFixture);

        loaded.Charts.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 8).Select(static n => $"xl/charts/chart{n}.xml"));

        // Not merely present: read. The pie's cached values are what §2 extracts, and a loader
        // that had handed back eight empty models would satisfy the key assertion alone.
        loaded.Charts["xl/charts/chart1.xml"].PlotArea.Plots.ShouldHaveSingleItem()
            .Series.ShouldHaveSingleItem()
            .Values.ShouldNotBeNull()
            .Points.Select(static point => point.Number)
            .ShouldBe([1200.0, 980.0, 1540.0]);
    }

    [Fact]
    public void A_workbook_with_no_chart_carries_no_models()
    {
        Load(StyledFixture).Charts.ShouldBeEmpty();
    }

    [Fact]
    public void The_chart_read_runs_after_the_theme_so_a_scheme_colour_resolves()
    {
        // THE ORDER CLAIM, and the only thing that can hold it. FS-01 §3.1's read is where the
        // theme is produced, and FS-05's chart read is where an a:schemeClr is resolved against it
        // (FS-01 §6.7.2) — so a loader that ran the chart stage first would come back with the
        // fill present and its colour unset, silently, because an absent slot and an absent theme
        // look alike to the colour ladder. No committed fixture can state this: CHT/detect-families
        // deliberately holds no theme part and no themed fixture holds a chart, so the package is
        // assembled here from the committed one. It is not a fixture — nothing but this test reads
        // it — so it needs no spec/excel-verdicts.json row.
        using var scratch = new ScratchDirectory();
        string path = ThemedChartPackage(scratch.Path);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(path, governor);

        LoadedWorkbook loaded =
            WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));

        // Non-vacuity first: the theme really reached the model, so a null colour below would be
        // the ORDER and not a theme the reader failed to parse.
        loaded.Theme.ShouldNotBeNull().Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(Accent1));

        ChartSpace chart = loaded.Charts["xl/charts/chart2.xml"];
        FillStyle fill = chart.PlotArea.Plots.ShouldHaveSingleItem()
            .Series.ShouldHaveSingleItem()
            .Fill.ShouldNotBeNull();

        fill.Kind.ShouldBe(FillKind.Solid);
        fill.Solid.ShouldBe(Rgba.FromRgb(Accent1));
    }

    [Fact]
    public void The_chart_rows_survive_a_workbook_whose_sheets_do_not_parse()
    {
        // THE OTHER HALF OF THE ORDER CLAIM, and the property FS-05 Open 14 states as the reason
        // §12 runs where it does. The two chart stages sit on OPPOSITE sides of FS-01 §3.1's read:
        // detection BEFORE it, because a chart is a fact about the package that a failed sheet
        // cannot unmake; the §1–§2 model read AFTER it, because a c:schemeClr resolves against the
        // theme that read produces. A loader that moved the detection along with the model read
        // throws W1004 out of the intake before either runs, and publishes a report with no chart
        // sentence in it at all. Nothing else in the tree can see that: no committed fixture pairs
        // a chart with a part that fails to parse, so the suite stays green while the report
        // silently drops every chart row.
        using var scratch = new ScratchDirectory();
        string path = ChartPackageWithUnparsableSheet(scratch.Path);

        var broken = new ReportBuilder(EngineWarnings.Messages);
        InvalidContainerException failure;

        using (var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None))
        using (var package = GuardedPackage.Open(path, governor))
        {
            // The workbook references the sheet, so FS-01 §1.4 makes it fatal for the whole load.
            // The report is published anyway — FS-12 §10.4 makes it unconditional and
            // OutputProtocol catches this exception to seal it — so what the builder holds at the
            // moment of the throw is exactly what the run emits.
            failure = Should.Throw<InvalidContainerException>(
                () => WorkbookLoading.Load(package, governor, broken));
        }

        // Non-vacuity, and it is read off the exception rather than the builder because that is
        // where a fatal part failure lives: PartReader throws W1004 instead of recording it, and
        // the boundary that catches this is what puts the sentence in the report.
        failure.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart);
        failure.Fault.MessageArgs.ShouldContain("xl/worksheets/sheet1.xml");

        CompatibilityReport failed = broken.Build(OutputFixtures.Envelope());

        // Eight parts, eight §12 sentences — the count that goes to zero the moment the detection
        // moves behind the intake.
        failed.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.ChartNotRendered, StringComparison.Ordinal))
            .ShouldBe(8);

        // And the same F-CHT rows an intact load of the same package produces — compared against
        // that load rather than transcribed, so the claim is "the failure costs the report
        // nothing" rather than a number that has to be maintained beside the fixture's.
        IReadOnlyList<string> intact = ChartIds(IntactReport(ChartFixture));

        intact.ShouldNotBeEmpty("the fixture is what makes this test discriminating.");
        ChartIds(failed).ShouldBe(intact);

        // Under §12's own sentence, because this arm named no deferred detail. The rows and their
        // detail are two separate claims: the loop above is what the failure must not COST the
        // report, and this is what it must SAY — the half a count cannot see.
        foreach (FeatureEntry entry in ChartEntries(failed))
        {
            entry.Detail.ShouldBe(ChartParts.NotRenderedDetail, entry.Id);
        }
    }

    [Fact]
    public void A_failed_load_publishes_the_detail_the_deferring_caller_named()
    {
        // FS-05 OPEN-32(l), on the one path the tests either side of it leave uncovered. The clause
        // is unqualified — "every unconsumed part keeps §12's sentence at `unsupported`, and a
        // `diagnose` run's occurrences carry a `detail` naming the verb and pointing at
        // `convert --report`" — and a diagnose whose intake throws is a diagnose run. Its own
        // settling call sits AFTER Load returns, so on this path it never runs: what the loader
        // publishes from its failure arm is the whole of what the user reads, and a loader that
        // published §12's generic sentence there tells that user that `column-clustered` and
        // `bar-clustered` belong to a family that has not landed — which `convert` draws.
        //
        // The arm above is the same package under the same throw with no detail named, so the pair
        // separates "the catch reports" from "the catch reports the caller's words"; a catch that
        // went back to one hardcoded sentence keeps that one green and reds this one.
        using var scratch = new ScratchDirectory();
        string path = ChartPackageWithUnparsableSheet(scratch.Path);

        var deferred = new ReportBuilder(EngineWarnings.Messages);

        using (var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None))
        using (var package = GuardedPackage.Open(path, governor))
        {
            Should.Throw<InvalidContainerException>(() => WorkbookLoading.Load(
                package,
                governor,
                deferred,
                regional: null,
                deferredChartDetail: ChartParts.NotRenderedByThisVerbDetail));
        }

        IReadOnlyList<FeatureEntry> charts = ChartEntries(deferred.Build(OutputFixtures.Envelope()));

        // Non-vacuity: Open 14's property first, since a report that carried no chart row at all
        // would satisfy every assertion below by having nothing to fail.
        charts.ShouldNotBeEmpty("the failure path still owes every construct its row.");

        foreach (FeatureEntry entry in charts)
        {
            entry.Detail.ShouldBe(ChartParts.NotRenderedByThisVerbDetail, entry.Id);
        }
    }

    [Fact]
    public void The_package_survives_the_load_because_the_caller_owns_it()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(StyledFixture), governor);

        WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));

        // The loader is handed a container it does not own, so that a pipeline with more to read
        // out of it keeps the handle it already has rather than walking the same bytes twice. Only
        // a caller can observe that, and only after the call returns, so it is pinned here instead
        // of left to the prose. Both probes throw ObjectDisposedException on a disposed package
        // (GuardedPackage.TryGetPart, .OpenPart) — that is what makes them discriminating: a loader
        // that grew a `using` of its own reds this test rather than the pipeline that adopts it.
        package.TryGetPart("xl/workbook.xml", out OpcPart? part).ShouldBeTrue();

        using MemoryStream bytes = package.OpenPart(part.ShouldNotBeNull());
        bytes.Length.ShouldBeGreaterThan(0, "the part is still readable, not merely still named.");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(StyledFixture), governor);
        var report = new ReportBuilder(EngineWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(null!, governor, report));
        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(package, null!, report));
        Should.Throw<ArgumentNullException>(() => WorkbookLoading.Load(package, governor, null!));
    }

    private static string Input(string fixture) =>
        Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>Every <c>F-CHT-*</c> entry a report carries, ordered so two reports compare.</summary>
    /// <param name="report">The sealed report.</param>
    /// <returns>The entries, by id.</returns>
    private static IReadOnlyList<FeatureEntry> ChartEntries(CompatibilityReport report) =>
        [.. report.Features
            .Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .OrderBy(static entry => entry.Id, StringComparer.Ordinal)];

    /// <summary>Every <c>F-CHT-*</c> id a report carries, ordered so two reports compare.</summary>
    /// <param name="report">The sealed report.</param>
    /// <returns>The ids.</returns>
    private static IReadOnlyList<string> ChartIds(CompatibilityReport report) =>
        [.. ChartEntries(report).Select(static entry => entry.Id)];

    /// <summary>The report a load that does not fail writes, for the comparison above.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The sealed report.</returns>
    private static CompatibilityReport IntactReport(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        var report = new ReportBuilder(EngineWarnings.Messages);
        WorkbookLoading.Load(package, governor, report);

        return report.Build(OutputFixtures.Envelope());
    }

    /// <summary>
    /// <c>CHT/detect-families</c>'s package with its one worksheet replaced by markup that is not
    /// well-formed, written into <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">A scratch directory to write into.</param>
    /// <returns>The path of the assembled workbook.</returns>
    /// <remarks>
    /// One edit, and every other byte is the committed fixture's: the eight chart parts, the
    /// drawing that anchors them and the relationships that reach them are untouched, so a chart
    /// row the run does not carry was lost by the ORDER and not by the package. Like
    /// <see cref="ThemedChartPackage"/> it is not a fixture — nothing but this test reads it — so
    /// it needs no <c>spec/excel-verdicts.json</c> row.
    /// </remarks>
    private static string ChartPackageWithUnparsableSheet(string directory)
    {
        const string SheetPart = "xl/worksheets/sheet1.xml";

        string path = Path.Combine(directory, "broken-sheet.xlsx");
        bool replaced = false;

        using (ZipArchive source = ZipFile.OpenRead(Input(ChartFixture)))
        using (FileStream file = File.Create(path))
        using (var target = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                bool sheet = string.Equals(entry.FullName, SheetPart, StringComparison.Ordinal);
                replaced |= sheet;

                Write(target, entry.FullName, sheet ? UnparsableSheetXml : Read(entry));
            }
        }

        replaced.ShouldBeTrue($"the package no longer carries {SheetPart}");

        return path;
    }

    /// <summary>
    /// A worksheet whose elements are never closed. Well-formedness rather than schema, because
    /// that is what <c>PartReader</c> fails a required part on (W1004) — a schema-invalid but
    /// well-formed sheet parses to a model and warns instead.
    /// </summary>
    private const string UnparsableSheetXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"""
        + """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
        + """<sheetData><row r="1"><c r="A1"><v>1</v></c>""";

    /// <summary>
    /// <c>CHT/detect-families</c>'s package with a theme added and one series given a themed fill,
    /// written into <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">A scratch directory to write into.</param>
    /// <returns>The path of the assembled workbook.</returns>
    /// <remarks>
    /// Three edits, and each one is needed for the claim: a <c>theme</c> relationship on the
    /// WORKBOOK part, because <c>ThemeReader</c> resolves the scheme from the relationship whose
    /// source is the workbook and not from the role alone; the theme part itself, whose
    /// <c>a:clrScheme</c> declares accent1; and a <c>c:spPr</c> on chart2's series naming that
    /// slot. The <c>c:spPr</c> goes between <c>c:tx</c> and <c>c:cat</c> because that is where
    /// <c>CT_BarSer</c>'s sequence puts it — the fixture's README records that desktop Excel
    /// refuses the whole workbook over a single out-of-order series child, and a package this test
    /// could not open in Excel would be a worse probe than one it can.
    /// </remarks>
    private static string ThemedChartPackage(string directory)
    {
        const string ThemePart = "xl/theme/theme1.xml";
        const string ChartPart = "xl/charts/chart2.xml";
        const string WorkbookRels = "xl/_rels/workbook.xml.rels";

        string path = Path.Combine(directory, "themed-chart.xlsx");

        using (ZipArchive source = ZipFile.OpenRead(Input(ChartFixture)))
        using (FileStream file = File.Create(path))
        using (var target = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                string content = Read(entry);

                if (string.Equals(entry.FullName, WorkbookRels, StringComparison.Ordinal))
                {
                    content = Replace(
                        content,
                        "</Relationships>",
                        $"""<Relationship Id="rIdTheme" Type="{ThemeRelationship}" Target="theme/theme1.xml"/></Relationships>""");
                }
                else if (string.Equals(entry.FullName, ChartPart, StringComparison.Ordinal))
                {
                    content = Replace(
                        content,
                        "</c:tx><c:cat>",
                        $"""</c:tx><c:spPr><a:solidFill><a:schemeClr val="accent1"/></a:solidFill></c:spPr><c:cat>""");
                }

                Write(target, entry.FullName, content);
            }

            Write(target, ThemePart, ThemeXml);
        }

        return path;
    }

    /// <summary>A theme part whose <c>a:clrScheme</c> declares all twelve FS-01 §6.7.2 slots.</summary>
    private const string ThemeXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>"""
        + """<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Probe">"""
        + "<a:themeElements><a:clrScheme name=\"Probe\">"
        + """<a:dk1><a:srgbClr val="000000"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>"""
        + """<a:dk2><a:srgbClr val="44546A"/></a:dk2><a:lt2><a:srgbClr val="E7E6E6"/></a:lt2>"""
        + """<a:accent1><a:srgbClr val="4472C4"/></a:accent1><a:accent2><a:srgbClr val="ED7D31"/></a:accent2>"""
        + """<a:accent3><a:srgbClr val="A5A5A5"/></a:accent3><a:accent4><a:srgbClr val="FFC000"/></a:accent4>"""
        + """<a:accent5><a:srgbClr val="5B9BD5"/></a:accent5><a:accent6><a:srgbClr val="70AD47"/></a:accent6>"""
        + """<a:hlink><a:srgbClr val="0563C1"/></a:hlink><a:folHlink><a:srgbClr val="954F72"/></a:folHlink>"""
        + "</a:clrScheme><a:fontScheme name=\"Probe\">"
        + """<a:majorFont><a:latin typeface="Calibri Light"/></a:majorFont>"""
        + """<a:minorFont><a:latin typeface="Calibri"/></a:minorFont>"""
        + "</a:fontScheme></a:themeElements></a:theme>";

    /// <summary>FS-01 §2.1's <c>theme</c> relationship type.</summary>
    private const string ThemeRelationship =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme";

    /// <summary>A replacement that fails the test rather than silently doing nothing.</summary>
    private static string Replace(string content, string find, string replacement)
    {
        content.ShouldContain(find, Case.Sensitive, $"the package no longer carries '{find}'");
        return content.Replace(find, replacement, StringComparison.Ordinal);
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    private static void Write(ZipArchive archive, string name, string content)
    {
        using Stream entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
        entry.Write(System.Text.Encoding.UTF8.GetBytes(content));
    }

    /// <summary>A temporary directory the assembled package lives in for one test.</summary>
    private sealed class ScratchDirectory : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("rendlio-chart-theme-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private static LoadedWorkbook Load(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        return WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));
    }

    /// <summary>
    /// The calls <c>LayoutFixtureRun.Parse</c> makes to build the table the LAY goldens are
    /// resolved against, in its order: theme first, then styles against it.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The style table that path produces.</returns>
    private static StyleTable LayoutPathStyles(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        var report = new ReportBuilder(EngineWarnings.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);
        int? version = WorkbookReader.ReadWithParts(package, graph, governor, report).DefaultThemeVersion;
        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, report, version);

        return StyleTableReader.Read(package, graph, governor, report, theme);
    }
}
