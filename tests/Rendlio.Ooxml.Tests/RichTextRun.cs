using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one shared-string read produced: the table, the fault if any, and the report.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Strings">The string table, empty when the workbook points at no such part.</param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
internal sealed record RichTextRunResult(
    CompatibilityReport Report,
    IReadOnlyList<RichText> Strings,
    ContainerGuardException? Fault)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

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

    /// <summary>Whether any feature entry carries an id and status.</summary>
    internal bool HasFeature(string id, FeatureStatus status) =>
        Report.Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);

    /// <summary>The decoded text of one table entry's runs, in order.</summary>
    internal IReadOnlyList<string> Runs(int index) => [.. Strings[index].Runs.Select(run => run.Text)];
}

/// <summary>
/// Walks the container, builds the FS-01 §2 part graph, reads the theme, and streams the
/// shared-string table — the four stages an engine runs back to back before any worksheet,
/// accumulating into one report.
/// </summary>
/// <remarks>
/// A <see cref="ReportMode.Diagnose"/> envelope, like <see cref="WorkbookRun"/>'s and for the same
/// reason: FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a convert-mode
/// report, and a faithfully read string table records exactly that.
/// </remarks>
internal static class RichTextRun
{
    /// <summary>Reads the string table from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static RichTextRunResult Build(byte[] container, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(governor => GuardedPackage.Open(stream, governor), container, limits);
    }

    /// <summary>Reads the string table from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static RichTextRunResult BuildFile(string path, ResourceLimits? limits = null) =>
        Run(governor => GuardedPackage.Open(path, governor), File.ReadAllBytes(path), limits);

    /// <summary>
    /// Reads one <c>si</c> or <c>is</c> element out of a part of the container — the inline path
    /// FS-01 §4.3's value reader will take, driven directly because that reader does not exist yet.
    /// </summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="partName">The part holding the element.</param>
    /// <param name="localName">The element's local name: <c>si</c> or <c>is</c>.</param>
    /// <param name="theme">The theme to resolve run colours and scheme faces against.</param>
    /// <param name="report">The accumulator to record into.</param>
    /// <returns>The first such element in the part, read by the shared reader.</returns>
    internal static RichText ReadElement(
        byte[] container,
        string partName,
        string localName,
        ResolvedTheme? theme,
        ReportBuilder report)
    {
        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);

        OpcPart part = package.Parts.Single(entry =>
            string.Equals(entry.Name, partName, StringComparison.Ordinal));

        var strings = new RichTextReader(report, theme, IndexedPalette.Default);
        return PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.Required,
            reader => ReadFirst(reader, localName, strings, ReportLocation.ForCell(null, "B2"), partName))
            ?? throw new InvalidOperationException($"'{partName}' yielded nothing.");
    }

    private static RichText ReadFirst(
        XmlReader reader,
        string localName,
        RichTextReader strings,
        ReportLocation location,
        string partName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
            {
                return strings.Read(reader, () => location);
            }
        }

        throw new InvalidOperationException($"'{partName}' holds no '{localName}' element.");
    }

    private static RichTextRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        IReadOnlyList<RichText> strings = [];
        ContainerGuardException? fault = null;

        using ResourceGovernor governor = GuardedRun.Governor(limits);
        try
        {
            using GuardedPackage package = open(governor);
            var graph = OpcPartGraph.Build(package, governor, builder);
            ResolvedTheme theme = ThemeReader.Read(package, graph, governor, builder, defaultThemeVersion: null);
            var reader = new RichTextReader(builder, theme, IndexedPalette.Default);
            strings = SharedStringReader.Read(package, graph, governor, builder, reader);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        TerminalCondition terminal = fault?.Fault.Terminal ?? TerminalCondition.None;
        ReportEnvelope envelope = GuardedRun.Envelope(container, terminal) with { Mode = ReportMode.Diagnose };

        return new RichTextRunResult(builder.Build(envelope), strings, fault);
    }
}
