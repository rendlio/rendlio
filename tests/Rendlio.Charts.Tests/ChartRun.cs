using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>What one FS-05 §12 stage run produced over a container.</summary>
/// <param name="Report">The compat report, sealed exactly as the engine seals it.</param>
/// <param name="Graph">The FS-01 §2 part graph the stage was handed.</param>
internal sealed record ChartRunResult(CompatibilityReport Report, OpcPartGraph Graph)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>Every warning carrying a code, in report order.</summary>
    internal IReadOnlyList<ReportWarning> All(string code) =>
        [.. Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    /// <summary>The single warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) => All(code).ToList().ShouldHaveSingleItem();

    /// <summary>The single feature entry for an id, failing the test when there is not exactly one.</summary>
    internal FeatureEntry Feature(string id) =>
        Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single {id} entry");

    internal IReadOnlyList<string> ChartFeatureIds =>
        [.. Features.Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .Select(static entry => entry.Id)
            .Order(StringComparer.Ordinal)];
}

/// <summary>What one FS-05 §1–§2 model read produced over a container.</summary>
/// <param name="Charts">The models, keyed by OPC part name.</param>
/// <param name="Report">The compat report the same read wrote, sealed as the engine seals it.</param>
internal sealed record ChartModelRun(IReadOnlyDictionary<string, ChartSpace> Charts, CompatibilityReport Report)
{
    /// <summary>Every warning carrying a code, in report order.</summary>
    internal IReadOnlyList<ReportWarning> All(string code) =>
        [.. Report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    /// <summary>The model of one part, failing the test when the read produced none.</summary>
    internal ChartSpace Chart(string partName)
    {
        Charts.ContainsKey(partName).ShouldBeTrue($"no model for {partName}");
        return Charts[partName];
    }
}

/// <summary>
/// Drives FS-05 §12's stage the way <c>Rendlio.Engine.WorkbookLoading</c> drives it: open the container
/// under a governor, build the part graph, hand both to <see cref="ChartParts.DetectParts"/>, and report
/// every part as one that nothing drew.
/// </summary>
/// <remarks>
/// The message table is FS-01's composed with FS-05's, which is the subset of
/// <c>EngineWarnings.Messages</c> this stage can reach — the part graph raises W1003/W1009 and the
/// stage raises W4020/W4021. That the <see cref="WarningMessageTable.Combine"/> does not throw is
/// itself the "registered exactly once" property under test (FS-00 §8).
/// </remarks>
internal static class ChartRun
{
    internal static WarningMessageTable Messages { get; } =
        ParseWarnings.Messages.Combine(ChartWarnings.Messages);

    private static readonly HashSet<int> NoSheets = [];

    /// <summary>Runs the stage over a committed fixture workbook.</summary>
    /// <param name="fixture">The fixture id, forward-slashed.</param>
    /// <param name="fileName">The workbook's file name inside it.</param>
    /// <returns>The outcome.</returns>
    internal static ChartRunResult Fixture(string fixture, string fileName) =>
        File(RepoPaths.FixtureFile(fixture, fileName));

    /// <summary>Runs the stage over a container on disk.</summary>
    /// <param name="path">Path to the container.</param>
    /// <returns>The outcome.</returns>
    internal static ChartRunResult File(string path)
    {
        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(path, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);

        // Both halves of FS-01 §2.1's chart-sourced-image boundary, in the order
        // WorkbookLoading runs them. MediaParts is here rather than left out because the
        // boundary is an ABSENCE — no F-IMG-* entry for a picture fill reached from a chart — and a
        // run that never called the stage that could have produced one would assert nothing.
        MediaParts.Report(graph, builder);
        ChartParts.DetectParts(package, graph, governor, builder).Report(builder, [], NoSheets);

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        return new ChartRunResult(builder.Build(Envelope(bytes)), graph);
    }

    /// <summary>
    /// Runs the stage over a package assembled in memory, for the arms a committed fixture cannot
    /// state.
    /// </summary>
    /// <param name="parts">Part name and content, in the order they enter the container.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// The counterpart of <c>Rendlio.Ooxml.Tests.TestPackage.Of</c>, and here for the same reason:
    /// some claims are about the <em>shape of the part graph</em> rather than about markup, and a
    /// fixture cannot carry them without changing bytes desktop Excel has already been asked about.
    /// A package built here is deliberately <b>not</b> a fixture — nothing reads it but the test
    /// that builds it, so it needs no <c>spec/excel-verdicts.json</c> row and no probe.
    /// </remarks>
    internal static ChartRunResult Parts(params (string Name, string Content)[] parts)
    {
        byte[] container = Zip(parts);

        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);

        MediaParts.Report(graph, builder);
        ChartParts.DetectParts(package, graph, governor, builder).Report(builder, [], NoSheets);

        return new ChartRunResult(builder.Build(Envelope(container)), graph);
    }

    /// <summary>
    /// Runs the chart stage over a package assembled in memory whose charts stand on sheets, of which only
    /// some were asked for.
    /// </summary>
    /// <param name="charts">For each sheet the part names of the charts on it.</param>
    /// <param name="asked">The indexes of the sheets that were asked for.</param>
    /// <param name="parts">Part name and content, in the order they enter the container.</param>
    /// <returns>The report.</returns>
    internal static CompatibilityReport On(
        IReadOnlyList<IReadOnlyList<string>> charts,
        IReadOnlySet<int> asked,
        params (string Name, string Content)[] parts)
    {
        byte[] container = Zip(parts);
        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, builder);

        ChartParts.DetectParts(package, graph, governor, builder)
            .Report(builder, [.. charts.Select(static (on, index) => SheetWith(index, on))], asked);
        return builder.Build(Envelope(container));
    }

    private static Sheet SheetWith(int index, IReadOnlyList<string> charts) => new(
        index,
        SheetId: index + 1,
        Name: $"Sheet{index + 1}",
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        SheetFormat.Unspecified,
        Columns: [],
        Rows: [],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings:
        [
            .. charts.Select(static chart => new DrawingFrame(
                DrawingFrameKind.GraphicFrame,
                GraphicFrameContent.Chart,
                new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, new EmuVector(0, 0), new EmuVector(1, 1)),
                Name: null,
                Hidden: false,
                chart,
                ImagePartName: null,
                PictureSource.None,
                Content: null,
                PrintsWithSheet: true)),
        ]);

    /// <summary>A relationship type in the <c>officeDocument</c> family.</summary>
    /// <param name="kind">The last segment, such as <c>drawing</c> or <c>chart</c>.</param>
    /// <returns>The full type URI.</returns>
    internal static string Office(string kind) =>
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + kind;

    /// <summary>A <c>.rels</c> part carrying <c>officeDocument</c>-family relationships.</summary>
    /// <param name="relationships">Id, the type's last segment, and the target, in file order.</param>
    /// <returns>The part's XML.</returns>
    internal static string Rels(params (string Id, string Kind, string Target)[] relationships) =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""
        + string.Concat(relationships.Select(static rel =>
            $"""<Relationship Id="{rel.Id}" Type="{Office(rel.Kind)}" Target="{rel.Target}"/>"""))
        + "</Relationships>";

    /// <summary>Stored (never deflated) so the container is the parts and nothing else.</summary>
    private static byte[] Zip((string Name, string Content)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string content) in parts)
            {
                using Stream entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write(System.Text.Encoding.UTF8.GetBytes(content));
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Reads one chart part's markup through the hardened reader, for the unit-level rows of §12's
    /// table.
    /// </summary>
    /// <param name="body">The part's XML, prologue excluded.</param>
    /// <returns>What the pass found.</returns>
    /// <remarks>
    /// The reader is the guarded one rather than a bare <see cref="XmlReader"/>, so the rows are
    /// measured through the same FS-12 §4 settings the stage will really see — DTD prohibited, no
    /// resolver, depth and length capped. It is built from bytes because that is what
    /// <see cref="GuardedXml.CreateReader"/> takes, and because a string overload would let a test
    /// pass markup with an encoding declaration the engine would have refused.
    /// </remarks>
    internal static ChartDetection Detect(string body)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, "xl/charts/chart1.xml");

        return ChartParts.Detect(reader, governor);
    }

    /// <summary>The part name a markup-level model read is given, and the one its model carries.</summary>
    internal const string ModelPart = "xl/charts/chart1.xml";

    /// <summary>
    /// Runs both chart stages over a committed fixture workbook, the way
    /// <c>Rendlio.Engine.WorkbookLoading.Load</c> runs them: open the container under a governor,
    /// build the part graph, report FS-05 §12 over it, then hand the same graph plus the theme to
    /// <see cref="ChartReader.Read"/>.
    /// </summary>
    /// <param name="fixture">The fixture id, forward-slashed.</param>
    /// <param name="fileName">The workbook's file name inside it.</param>
    /// <param name="theme">
    /// The resolved theme an <c>a:schemeClr</c> resolves against, or null — which is what the CHT
    /// fixtures have, since none of them carries a theme part.
    /// </param>
    /// <returns>The models, and the report the two stages wrote between them.</returns>
    /// <remarks>
    /// §12 is run here even though these rows are about the model, and that is what makes the
    /// report half of them a claim: a §1–§2 read that recorded an entry of its own would show up
    /// as a SECOND sentence beside §12's, which is the failure
    /// <c>ChartReaderTests.A_malformed_part_yields_no_model_and_still_only_the_codes_section_12_publishes</c>
    /// exists to catch. In the engine the two are on opposite sides of FS-01 §3.1's read (FS-05
    /// Open 14); here there is no intake between them, so they are adjacent — the ordering itself
    /// is <c>Rendlio.Engine.Tests.WorkbookLoadingTests</c>' to hold, since only a loader has an
    /// intake that can throw.
    /// </remarks>
    internal static ChartModelRun Models(string fixture, string fileName, ResolvedTheme? theme = null)
    {
        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        string path = RepoPaths.FixtureFile(fixture, fileName);
        using var package = GuardedPackage.Open(path, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);

        ChartParts.DetectParts(package, graph, governor, builder).Report(builder, [], NoSheets);

        IReadOnlyDictionary<string, ChartSpace> charts =
            ChartReader.Read(package, graph, governor, builder, theme);

        return new ChartModelRun(charts, builder.Build(Envelope(System.IO.File.ReadAllBytes(path))));
    }

    /// <summary>
    /// Reads one chart part's markup into a model, for the rows a committed fixture cannot state —
    /// a theme to resolve against, above all, since no CHT fixture carries a theme part.
    /// </summary>
    /// <param name="body">The part's XML, prologue excluded.</param>
    /// <param name="theme">The resolved theme, or null.</param>
    /// <returns>The model, or null when the part states no chart.</returns>
    /// <remarks>
    /// The reader is the guarded one for the reason <see cref="Detect"/> gives: the rows are
    /// measured through the same FS-12 §4 settings the stage will really see.
    /// </remarks>
    internal static ChartSpace? Model(string body, ResolvedTheme? theme = null)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, ModelPart);

        return ChartReader.Parse(reader, ModelPart, theme, governor);
    }

    /// <summary>The model of the one chart part of a whole package, whose workbook part starts with some markup.</summary>
    /// <param name="workbook">What stands first in the workbook part.</param>
    /// <param name="chart">The chart part.</param>
    /// <returns>The model.</returns>
    internal static ChartSpace PackageModel(string workbook, string chart)
    {
        var builder = new ReportBuilder(Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var stream = new MemoryStream(OneChart(workbook, chart), writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, builder);

        return ChartReader.Read(package, graph, governor, builder, theme: null).Values.ToList().ShouldHaveSingleItem();
    }

    /// <summary>What §12's pass reports of the one chart part of such a package.</summary>
    /// <param name="workbook">What stands first in the workbook part.</param>
    /// <param name="chart">The chart part.</param>
    /// <returns>The report.</returns>
    internal static CompatibilityReport PackageReport(string workbook, string chart)
    {
        byte[] container = OneChart(workbook, chart);
        var builder = new ReportBuilder(Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        ChartParts.DetectParts(package, OpcPartGraph.Build(package, governor, builder), governor, builder).Report(builder, [], NoSheets);

        return builder.Build(Envelope(container));
    }

    private static byte[] OneChart(string workbook, string chart) =>
        Zip(
        [
            ("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/><Override PartName="/xl/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/></Types>"""),
            ("_rels/.rels", Rels(("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", $"""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">{workbook}<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/></worksheet>"""),
            ("xl/worksheets/_rels/sheet1.xml.rels", Rels(("rId1", "drawing", "../drawings/drawing1.xml"))),
            ("xl/drawings/drawing1.xml", """<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"/>"""),
            ("xl/drawings/_rels/drawing1.xml.rels", Rels(("rId1", "chart", "../charts/chart1.xml"))),
            (ModelPart, chart),
        ]);

    private static ReportEnvelope Envelope(byte[] container) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(
            Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(),
            container.Length,
            "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Convert,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}
