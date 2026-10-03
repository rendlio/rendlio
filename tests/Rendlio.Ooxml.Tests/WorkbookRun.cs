using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one workbook read produced: the model, the fault if any, and the report.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Workbook">The model, or <see langword="null"/> when a fault stopped the read.</param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
internal sealed record WorkbookRunResult(
    CompatibilityReport Report,
    WorkbookModel? Workbook,
    ContainerGuardException? Fault)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The one warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) =>
        Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    internal int Count(string code) =>
        Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    internal bool Has(string code) => Count(code) > 0;

    /// <summary>The feature entry for one id and status, failing the test when it is absent.</summary>
    internal FeatureEntry Feature(string id, FeatureStatus status) =>
        Features.Where(entry =>
                string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();
}

/// <summary>
/// Walks the container, builds the FS-01 §2 part graph, and reads <c>xl/workbook.xml</c> into the
/// model — the three stages an engine runs back to back, accumulating into one report.
/// </summary>
/// <remarks>
/// A <see cref="ReportMode.Diagnose"/> envelope, unlike <see cref="GraphRun"/>'s. FS-09 §3 keeps
/// <see cref="FeatureStatus.Rendered"/> entries out of a convert-mode report, and the faithful
/// paths this reader records are exactly those — a convert envelope would make every assertion
/// about them vacuous.
/// </remarks>
internal static class WorkbookRun
{
    /// <summary>Reads a workbook from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static WorkbookRunResult Build(byte[] container, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(governor => GuardedPackage.Open(stream, governor), container, limits);
    }

    /// <summary>Reads a workbook from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static WorkbookRunResult BuildFile(string path, ResourceLimits? limits = null) =>
        Run(governor => GuardedPackage.Open(path, governor), File.ReadAllBytes(path), limits);

    private static WorkbookRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        WorkbookModel? workbook = null;
        ContainerGuardException? fault = null;

        using ResourceGovernor governor = GuardedRun.Governor(limits);
        try
        {
            using GuardedPackage package = open(governor);
            var graph = OpcPartGraph.Build(package, governor, builder);
            workbook = WorkbookReader.Read(package, graph, governor, builder);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        TerminalCondition terminal = fault?.Fault.Terminal ?? TerminalCondition.None;
        ReportEnvelope envelope = GuardedRun.Envelope(container, terminal) with
        {
            Mode = ReportMode.Diagnose,
        };

        return new WorkbookRunResult(builder.Build(envelope), workbook, fault);
    }
}
