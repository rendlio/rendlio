using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one part-graph build produced: the graph, the fault if any, and the report.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Graph">The graph, or <see langword="null"/> when a fault stopped the build.</param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the build completed.</param>
internal sealed record GraphRunResult(
    CompatibilityReport Report,
    OpcPartGraph? Graph,
    ContainerGuardException? Fault)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The single warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) =>
        Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    internal int Count(string code) =>
        Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    internal bool Has(string code) => Count(code) > 0;
}

/// <summary>
/// Builds the FS-01 §2 part graph over a container and turns the outcome into a compat report —
/// the same shape <see cref="GuardedRun"/> gives the FS-12 guards, one pipeline stage further on.
/// </summary>
internal static class GraphRun
{
    /// <summary>Builds the graph from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static GraphRunResult Build(byte[] container, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(governor => GuardedPackage.Open(stream, governor), container, limits);
    }

    /// <summary>Builds the graph from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static GraphRunResult BuildFile(string path, ResourceLimits? limits = null) =>
        Run(governor => GuardedPackage.Open(path, governor), File.ReadAllBytes(path), limits);

    private static GraphRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits)
    {
        // The composed table an engine hands the builder: FS-12's codes plus FS-01's. That this
        // Combine does not throw is itself the "registered exactly once" property under test.
        var builder = new ReportBuilder(GuardedRun.Messages);
        OpcPartGraph? graph = null;
        ContainerGuardException? fault = null;

        using ResourceGovernor governor = GuardedRun.Governor(limits);
        try
        {
            using GuardedPackage package = open(governor);
            graph = OpcPartGraph.Build(package, governor, builder);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        CompatibilityReport report = builder.Build(Envelope(container, fault));
        return new GraphRunResult(report, graph, fault);
    }

    /// <summary>
    /// Seals an accumulator a test filled directly, for the unit-level cases that exercise one
    /// reader rather than a whole container.
    /// </summary>
    /// <param name="builder">The accumulator.</param>
    /// <returns>The report.</returns>
    internal static CompatibilityReport Seal(ReportBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Build(Envelope([], fault: null));
    }

    private static ReportEnvelope Envelope(byte[] container, ContainerGuardException? fault) => new(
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
        fault?.Fault.Terminal ?? TerminalCondition.None);
}
