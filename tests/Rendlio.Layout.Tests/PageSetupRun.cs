using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What one FS-03 §5 resolution produced: the page setup, and the report entries the resolution
/// itself raised.
/// </summary>
/// <param name="Setup">The resolved page setup.</param>
/// <param name="Report">
/// A <see cref="ReportMode.Diagnose"/> report over a builder that saw nothing but this resolution.
/// Diagnose, because FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a
/// convert-mode report and §5's faithful paths are exactly those.
/// </param>
internal sealed record PageSetupRunResult(ResolvedPageSetup Setup, CompatibilityReport Report)
{
    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    internal int ExitCode => Report.Result.ExitCode;

    /// <summary>The one warning carrying a code, failing the test when there is not exactly one.</summary>
    /// <param name="code">The warning code.</param>
    /// <returns>The warning.</returns>
    internal ReportWarning Warning(string code) =>
        Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>How many warnings carry a code.</summary>
    /// <param name="code">The warning code.</param>
    /// <returns>The count.</returns>
    internal int Count(string code) =>
        Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>The feature entry for one id and status, failing the test when it is absent.</summary>
    /// <param name="id">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry.</returns>
    internal FeatureEntry Feature(string id, FeatureStatus status) =>
        Features.Where(entry =>
                string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Whether any entry names a feature id, at any status.</summary>
    /// <param name="id">The feature id.</param>
    /// <returns>Whether the report names it.</returns>
    internal bool Mentions(string id) =>
        Features.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));
}

/// <summary>
/// Builds the smallest <see cref="Sheet"/> that <see cref="PageSetupResolver"/> can be asked about,
/// and runs one resolution through a report builder of its own.
/// </summary>
/// <remarks>
/// A fresh <see cref="ReportBuilder"/> per run is the point: these tests assert on <em>silence</em>
/// as often as on entries — §5.5's four silently-ignored attributes, §10's whole list — and a
/// builder shared with a parse would carry FS-01's own faithful entries into every count.
/// </remarks>
internal static class PageSetupRun
{
    /// <summary>The sheet name every built sheet carries, and therefore every report location.</summary>
    internal const string SheetName = "Print";

    /// <summary>Resolves a sheet built from one print carrier.</summary>
    /// <param name="print">The carrier, or <see langword="null"/> for a sheet that states nothing.</param>
    /// <param name="defaultPaper">FS-10 §2's <c>--default-paper</c>.</param>
    /// <returns>The outcome.</returns>
    internal static PageSetupRunResult Resolve(
        PrintSettings? print,
        DefaultPaper defaultPaper = DefaultPaper.Letter) => Resolve(Sheet(print), defaultPaper);

    /// <summary>Resolves a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="defaultPaper">FS-10 §2's <c>--default-paper</c>.</param>
    /// <returns>The outcome.</returns>
    internal static PageSetupRunResult Resolve(Sheet sheet, DefaultPaper defaultPaper = DefaultPaper.Letter)
    {
        var builder = new ReportBuilder(LayoutWarnings.Messages);
        ResolvedPageSetup setup = PageSetupResolver.Resolve(sheet, builder, defaultPaper);

        return new PageSetupRunResult(setup, builder.Build(Envelope()));
    }

    /// <summary>A carrier holding only a <c>pageSetup</c>.</summary>
    /// <param name="setup">The <c>pageSetup</c> element's attributes.</param>
    /// <param name="fitToPage"><c>sheetPr/pageSetUpPr/@fitToPage</c>.</param>
    /// <returns>The carrier.</returns>
    internal static PrintSettings Print(PageSetup? setup = null, bool? fitToPage = null) =>
        new(fitToPage, setup, null, null, null, [], []);

    /// <summary>A <c>pageSetup</c> with every attribute absent, to be narrowed with <c>with</c>.</summary>
    internal static PageSetup EmptyPageSetup { get; } = new(
        PaperSize: null,
        PaperWidth: null,
        PaperHeight: null,
        Orientation: null,
        Scale: null,
        FitToWidth: null,
        FitToHeight: null,
        FirstPageNumber: null,
        UseFirstPageNumber: null,
        PageOrder: null,
        Errors: null,
        BlackAndWhite: null,
        Draft: null,
        CellComments: null);

    /// <summary>A <c>printOptions</c> with every attribute absent.</summary>
    internal static PrintOptions EmptyPrintOptions { get; } = new(null, null, null, null);

    /// <summary>A <c>pageMargins</c> with every attribute absent — the shape OPEN-18 is about.</summary>
    internal static PageMargins EmptyPageMargins { get; } = new(null, null, null, null, null, null);

    /// <summary>A <c>headerFooter</c> with every attribute and section absent.</summary>
    internal static HeaderFooter EmptyHeaderFooter { get; } =
        new(null, null, null, null, null, null, null, null, null, null);

    /// <summary>A worksheet carrying one print carrier and nothing else.</summary>
    /// <param name="print">The carrier, or <see langword="null"/>.</param>
    /// <returns>The sheet.</returns>
    internal static Sheet Sheet(PrintSettings? print) => new(
        Index: 0,
        SheetId: 1,
        Name: SheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows: [],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: print,
        Detections: SheetDetections.None,
        Drawings: []);

    /// <summary>The envelope a §5-only run ends with.</summary>
    /// <returns>The envelope.</returns>
    internal static ReportEnvelope Envelope() => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero);
}
