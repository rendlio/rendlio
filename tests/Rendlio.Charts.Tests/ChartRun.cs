using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml;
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

/// <summary>
/// Drives FS-05 §12's stage the way <c>Rendlio.Engine.WorkbookInspection</c> drives it: open the
/// container under a governor, build the part graph, hand both to
/// <see cref="ChartParts.Report(GuardedPackage, OpcPartGraph, ResourceGovernor, ReportBuilder)"/>,
/// seal the report.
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
        // WorkbookInspection runs them. MediaParts is here rather than left out because the
        // boundary is an ABSENCE — no F-IMG-* entry for a picture fill reached from a chart — and a
        // run that never called the stage that could have produced one would assert nothing.
        MediaParts.Report(graph, builder);
        ChartParts.Report(package, graph, governor, builder);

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
        ChartParts.Report(package, graph, governor, builder);

        return new ChartRunResult(builder.Build(Envelope(container)), graph);
    }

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

        return ChartParts.Detect(reader);
    }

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
