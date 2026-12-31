using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The <c>a:clrScheme</c> element names of FS-01 §6.7.2, both ways. Shared by every test that has
/// to talk about a slot the way the markup does — one table, so a rename cannot make two tests
/// disagree about which element is which slot.
/// </summary>
internal static class ThemeSlotNames
{
    /// <summary>The element name for a slot, as §6.7.2 spells it.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The element's local name.</returns>
    internal static string NameOf(ThemeColorSlot slot) => slot switch
    {
        ThemeColorSlot.Dark1 => "dk1",
        ThemeColorSlot.Light1 => "lt1",
        ThemeColorSlot.Dark2 => "dk2",
        ThemeColorSlot.Light2 => "lt2",
        ThemeColorSlot.Accent1 => "accent1",
        ThemeColorSlot.Accent2 => "accent2",
        ThemeColorSlot.Accent3 => "accent3",
        ThemeColorSlot.Accent4 => "accent4",
        ThemeColorSlot.Accent5 => "accent5",
        ThemeColorSlot.Accent6 => "accent6",
        ThemeColorSlot.Hyperlink => "hlink",
        ThemeColorSlot.FollowedHyperlink => "folHlink",
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Not a colour-scheme slot."),
    };

    /// <summary>The slot an element name addresses.</summary>
    /// <param name="elementName">The element's local name.</param>
    /// <returns>The slot.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="elementName"/> is not a slot.</exception>
    internal static ThemeColorSlot Of(string elementName) =>
        Enum.GetValues<ThemeColorSlot>()
            .Cast<ThemeColorSlot?>()
            .FirstOrDefault(slot => string.Equals(NameOf(slot!.Value), elementName, StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"'{elementName}' is not a clrScheme slot.");
}

/// <summary>What one theme read produced: the theme, the fault if any, and the report.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Theme">
/// The theme, or <see langword="null"/> when the package holds none the workbook points at, the
/// part was malformed and skipped, or a fault stopped the read.
/// </param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
internal sealed record ThemeRunResult(
    CompatibilityReport Report,
    ResolvedTheme? Theme,
    ContainerGuardException? Fault)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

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
}

/// <summary>
/// Walks the container, builds the FS-01 §2 part graph, and reads the theme part — the three stages
/// an engine runs back to back before styles.xml, accumulating into one report.
/// </summary>
/// <remarks>
/// A <see cref="ReportMode.Diagnose"/> envelope, like <see cref="WorkbookRun"/>'s and for the same
/// reason: FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a convert-mode report,
/// and a faithfully parsed theme records exactly that.
/// </remarks>
internal static class ThemeRun
{
    /// <summary>Reads the theme from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static ThemeRunResult Build(byte[] container, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(governor => GuardedPackage.Open(stream, governor), container, limits);
    }

    /// <summary>Reads the theme from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    internal static ThemeRunResult BuildFile(string path, ResourceLimits? limits = null) =>
        Run(governor => GuardedPackage.Open(path, governor), File.ReadAllBytes(path), limits);

    private static ThemeRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        ResolvedTheme? theme = null;
        ContainerGuardException? fault = null;

        using ResourceGovernor governor = GuardedRun.Governor(limits);
        try
        {
            using GuardedPackage package = open(governor);
            var graph = OpcPartGraph.Build(package, governor, builder);
            int? version = WorkbookReader.ReadWithParts(package, graph, governor, builder).DefaultThemeVersion;
            theme = ThemeReader.Read(package, graph, governor, builder, version);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        TerminalCondition terminal = fault?.Fault.Terminal ?? TerminalCondition.None;
        ReportEnvelope envelope = GuardedRun.Envelope(container, terminal) with { Mode = ReportMode.Diagnose };

        return new ThemeRunResult(builder.Build(envelope), theme, fault);
    }
}
