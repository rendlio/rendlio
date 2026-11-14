using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The accumulator these tests hand to the layout module, and the two ways they read it back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Diagnose mode, always.</b> FS-09 §3 records <c>rendered</c> entries only in diagnose mode —
/// convert-mode reports list deviations alone — and half of what FS-03 §4 publishes is
/// <c>rendered</c>. Sealing in convert mode would drop exactly the entries that say the rule was
/// applied, and every assertion about them would read as an absence rather than a filter.
/// </para>
/// <para>
/// The envelope's values are fixed and meaningless on purpose: they are the fields FS-09 §2 asks a
/// caller to know at the end of a run, none of which the layout stage decides, and a value that
/// moved between two seals would make the double-run diff in <c>PrintRegionsTests</c> a test of
/// this file.
/// </para>
/// </remarks>
internal static class LayoutReport
{
    /// <summary>A fresh accumulator over the module's own message table.</summary>
    /// <returns>The builder.</returns>
    internal static ReportBuilder Builder() => new(LayoutWarnings.Messages);

    /// <summary>
    /// A fresh FS-12 §5 page budget at the published cap — one workbook's worth, for a test that
    /// paginates one sheet on its own.
    /// </summary>
    /// <returns>The budget.</returns>
    internal static PageBudget Budget() => PageBudget.For(ResourceLimits.Defaults);

    /// <summary>
    /// A fresh FS-12 §5 grid budget at the published cap — one workbook's worth, for a test that
    /// paginates one sheet on its own.
    /// </summary>
    /// <returns>The budget.</returns>
    internal static GridBudget Grids() => GridBudget.For(ResourceLimits.Defaults);

    /// <summary>Seals an accumulator so its entries can be read.</summary>
    /// <param name="report">The accumulator.</param>
    /// <returns>The report.</returns>
    internal static CompatibilityReport Seal(ReportBuilder report) => report.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "2026-01-01"),
        new InputInfo(new string('0', 64), SizeBytes: 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Diagnose,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero));

    /// <summary>The one entry for a feature id and status, or <see langword="null"/> when there is none.</summary>
    /// <param name="report">The sealed report.</param>
    /// <param name="featureId">A generated <c>Features</c> constant.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    internal static FeatureEntry? Feature(
        this CompatibilityReport report,
        string featureId,
        FeatureStatus status) =>
        report.Features.SingleOrDefault(entry =>
            string.Equals(entry.Id, featureId, StringComparison.Ordinal) && entry.Status == status);

    /// <summary>Every warning carrying one code, in the report's own order.</summary>
    /// <param name="report">The sealed report.</param>
    /// <param name="code">The warning code.</param>
    /// <returns>The warnings.</returns>
    internal static IReadOnlyList<ReportWarning> Warnings(this CompatibilityReport report, string code) =>
        [.. report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];
}
