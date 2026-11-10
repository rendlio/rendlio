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
