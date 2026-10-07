using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one style read produced: the table, the fault if any, and the report.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Styles">
/// The style table, or <see langword="null"/> when a fault stopped the read. A workbook with no
/// style part yields <see cref="StyleTable.Synthetic"/> rather than null (FS-01 §6.1).
/// </param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
/// <param name="Theme">
/// The theme the run resolved, or <see langword="null"/> when the package declares none — which is
/// every package but the ones whose subject is a themed fill colour (FS-01 §6.5, §6.7.2).
/// </param>
internal sealed record StyleRunResult(
    CompatibilityReport Report,
    StyleTable? Styles,
    ContainerGuardException? Fault,
    ResolvedTheme? Theme = null)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    /// <summary>The table, failing the test when the read faulted.</summary>
    internal StyleTable Table => Styles.ShouldNotBeNull();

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
        Report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    internal bool HasFeature(string id, FeatureStatus status) =>
        Report.Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);
}

/// <summary>
/// Walks the container, builds the FS-01 §2 part graph, reads the theme, and reads
/// <c>xl/styles.xml</c> — the stages an engine runs back to back before the model is assembled,
/// accumulating into one report.
/// </summary>
/// <remarks>
/// A <see cref="ReportMode.Diagnose"/> envelope, like <see cref="ThemeRun"/>'s and for the same
/// reason: FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a convert-mode
/// report, and a style part read as written records exactly that.
/// </remarks>
internal static class StyleRun
{
    /// <summary>Reads the style table from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="governor">
    /// A governor to run against, for the tests whose subject is the FS-12 §6 cadence. The caller
    /// owns and disposes it; omit it and the run makes — and disposes — its own.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static StyleRunResult Build(
        byte[] container,
        ResourceLimits? limits = null,
        ResourceGovernor? governor = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(g => GuardedPackage.Open(stream, g), container, limits, governor);
    }

    /// <summary>Reads the style table from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static StyleRunResult BuildFile(string path, ResourceLimits? limits = null) =>
        Run(g => GuardedPackage.Open(path, g), File.ReadAllBytes(path), limits, supplied: null);

    private static StyleRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits,
        ResourceGovernor? supplied)
    {
        // A supplied governor belongs to the caller — which is usually still asserting against it
        // after the run — so only the one created here is disposed, and by a `using` rather than a
        // `finally` the analyzer cannot see through (CA2000). WorksheetRun does the same.
        if (supplied is not null)
        {
            return Execute(supplied);
        }

        using ResourceGovernor created = GuardedRun.Governor(limits);
        return Execute(created);

        StyleRunResult Execute(ResourceGovernor governor)
        {
            var builder = new ReportBuilder(GuardedRun.Messages);
            StyleTable? styles = null;
            ResolvedTheme? theme = null;
            ContainerGuardException? fault = null;

            try
            {
                using GuardedPackage package = open(governor);
                var graph = OpcPartGraph.Build(package, governor, builder);

                // The theme first, unconditionally, the order the engine runs them in: §6.4's
                // `scheme` element and the §6.7.2 `@theme` colours a font, border side or fill may
                // name all resolve against it while the style part is read, so a run that skipped
                // it would read every scheme font and themed colour as a workbook with no theme.
                // A package with no theme part yields null, which is the argument every other
                // style test passes without saying so.
                theme = ThemeReader.Read(package, graph, governor, builder);
                styles = StyleTableReader.Read(package, graph, governor, builder, theme);
            }
            catch (ContainerGuardException exception)
            {
                fault = exception;
                fault.Fault.Report(builder);
            }

            TerminalCondition terminal = fault?.Fault.Terminal ?? TerminalCondition.None;
            ReportEnvelope envelope = GuardedRun.Envelope(container, terminal) with { Mode = ReportMode.Diagnose };

            return new StyleRunResult(builder.Build(envelope), styles, fault, theme);
        }
    }
}
