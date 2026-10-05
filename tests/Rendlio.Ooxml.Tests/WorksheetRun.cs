using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one workbook-plus-worksheets read produced.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Workbook">The model, or <see langword="null"/> when a fault stopped the read.</param>
/// <param name="Contents">
/// One entry per worksheet read, in workbook sheet order — the internal per-sheet result, so the
/// assertions can reach the <c>drawing</c>/<c>legacyDrawing</c> relationships and
/// <c>pageSetUpPr/@fitToPage</c> that FS-01 §3 records and §4.1 has no member for (OPEN-22).
/// </param>
/// <param name="Budget">The used-range budget the run spent.</param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
internal sealed record WorksheetRunResult(
    CompatibilityReport Report,
    WorkbookModel? Workbook,
    IReadOnlyList<WorksheetContent> Contents,
    UsedRangeBudget Budget,
    ContainerGuardException? Fault)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The single sheet of a one-sheet fixture, failing the test when there is not one.</summary>
    internal WorksheetContent Only => Contents.ToList().ShouldHaveSingleItem();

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

    internal bool HasFeature(string id, FeatureStatus status) =>
        Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);
}

/// <summary>
/// The five stages an engine runs back to back through the point this front reaches: walk the
/// container, build the §2 part graph, report the §2.2 detect-only parts, read
/// <c>xl/workbook.xml</c>, then stream each worksheet — accumulating into one report and one
/// used-range budget.
/// </summary>
/// <remarks>
/// <para>A <see cref="ReportMode.Diagnose"/> envelope, like <see cref="WorkbookRun"/>'s and for
/// the same reason: FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a
/// convert-mode report, and a faithfully-read sheet records exactly that.</para>
/// <para>Sheets are matched to parts by position among the worksheet relationships, because
/// §4.1's <see cref="Sheet"/> has no member for the <c>r:id</c> that binds them and
/// <see cref="WorkbookReader"/> resolves it internally. That is sound for these fixtures — a
/// workbook's <c>sheets</c> order and its worksheet relationships agree — and it is the test
/// helper's shortcut, not a contract: the engine will thread the relationship through instead.</para>
/// </remarks>
internal static class WorksheetRun
{
    /// <summary>Reads a workbook and all its worksheets from container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="valueReader">
    /// The §4.3–§4.5 seam, or <see langword="null"/> for the one this milestone ships.
    /// </param>
    /// <param name="governor">
    /// A governor to run against, for the tests whose subject is the FS-12 §6 cadence. The caller
    /// owns and disposes it; omit it and the run makes — and disposes — its own.
    /// </param>
    /// <param name="elements">
    /// The element-dispatch seam, or <see langword="null"/> for the no-op this milestone installs.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static WorksheetRunResult Build(
        byte[] container,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null,
        ResourceGovernor? governor = null,
        IWorksheetElementHandler? elements = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(g => GuardedPackage.Open(stream, g), container, limits, valueReader, governor, elements);
    }

    /// <summary>Reads a workbook and all its worksheets from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="valueReader">
    /// The §4.3–§4.5 seam, or <see langword="null"/> for the one this milestone ships.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static WorksheetRunResult BuildFile(
        string path,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null) =>
        Run(
            g => GuardedPackage.Open(path, g),
            File.ReadAllBytes(path),
            limits,
            valueReader,
            supplied: null,
            elements: null);

    private static WorksheetRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits,
        ICellValueReader? valueReader,
        ResourceGovernor? supplied,
        IWorksheetElementHandler? elements)
    {
        // A supplied governor belongs to the caller — which is usually still asserting against it
        // after the run — so only the one created here is disposed, and it is disposed by a
        // `using` rather than by a `finally` the analyzer cannot see through (CA2000).
        if (supplied is not null)
        {
            return Execute(supplied);
        }

        using ResourceGovernor created = GuardedRun.Governor(limits);
        return Execute(created);

        WorksheetRunResult Execute(ResourceGovernor governor)
        {
            var builder = new ReportBuilder(GuardedRun.Messages);
            var budget = UsedRangeBudget.For(limits ?? ResourceLimits.Defaults);
            var contents = new List<WorksheetContent>();
            WorkbookModel? workbook = null;
            ContainerGuardException? fault = null;

            try
            {
                using GuardedPackage package = open(governor);
                var graph = OpcPartGraph.Build(package, governor, builder);

                // FS-01 §2.2, immediately after the graph and before anything reads a part: the
                // detect-only parts are facts about the package, and the pipeline will report
                // them here for the same reason — a later stage might not run.
                DetectOnlyParts.Report(graph, builder);

                workbook = WorkbookReader.Read(package, graph, governor, builder);

                // Read once for the workbook, not once per sheet: FS-04 §1 needs the sheet's CF
                // colours resolved through FS-01 §6.7's ladder, whose @theme rung is this, and a
                // per-sheet read would duplicate the part's own W1005/W2002 entries. The palette
                // stays IndexedPalette.Default until the styles front lands `indexedColors`.
                ResolvedTheme? theme = ThemeReader.Read(package, graph, governor, builder);

                // §3: "worksheets are parsed in workbook sheet order". Model assembly and warning
                // emission follow that order whether or not the parse itself is parallel, and the
                // used-range accounting has to as well (UsedRangeBudget).
                List<OpcPart> parts = [.. graph.OfRole(PartRole.Worksheet)
                .Where(static part => part.Part is not null)
                .Select(static part => part.Part!)];

                int at = 0;
                foreach (Sheet sheet in workbook.Sheets)
                {
                    if (sheet.Kind != SheetKind.Worksheet || at >= parts.Count)
                    {
                        continue;
                    }

                    contents.Add(WorksheetReader.ReadContent(
                        package,
                        graph,
                        governor,
                        builder,
                        budget,
                        sheet,
                        parts[at++],
                        valueReader,
                        elements,
                        theme));
                }

                workbook = workbook with
                {
                    Sheets = [.. workbook.Sheets.Select(sheet =>
                    contents.FirstOrDefault(content => content.Sheet.Index == sheet.Index)?.Sheet ?? sheet)],
                };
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

            return new WorksheetRunResult(builder.Build(envelope), workbook, contents, budget, fault);
        }
    }
}
