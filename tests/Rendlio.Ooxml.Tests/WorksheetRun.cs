using Rendlio.Model;
using Rendlio.Recalc;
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
/// <param name="Staleness">
/// What FS-11 §2.3's check found, or <see langword="null"/> when a fault stopped the read before
/// it ran.
/// </param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the read completed.</param>
internal sealed record WorksheetRunResult(
    CompatibilityReport Report,
    WorkbookModel? Workbook,
    IReadOnlyList<WorksheetContent> Contents,
    UsedRangeBudget Budget,
    StalenessCheck? Staleness,
    ContainerGuardException? Fault)
{
    /// <summary>FS-11 §2.6's <c>formulas</c> block, as the off-mode pass filled it.</summary>
    internal FormulaReport Formulas => Report.Formulas;

    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? FaultCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The single sheet of a one-sheet fixture, failing the test when there is not one.</summary>
    internal WorksheetContent Only => Contents.ToList().ShouldHaveSingleItem();

    /// <summary>
    /// <c>sheetPr/pageSetUpPr/@fitToPage</c> of a one-sheet fixture (FS-01 §3, §4.10), or
    /// <see langword="null"/> when the sheet stated no <c>pageSetUpPr</c> — which includes a sheet
    /// that stated no print markup at all and so carries no <see cref="PrintSettings"/>.
    /// </summary>
    internal bool? FitToPage => Only.Sheet.Print?.FitToPage;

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
/// Reading a cell's text back out of the model. <see cref="RichText"/> is a record over an
/// <see cref="IReadOnlyList{T}"/>, so two equal texts are not <c>Equals</c> — record equality
/// compares the list by reference. Every assertion about a <see cref="CellValue.Text"/> therefore
/// goes through the runs, which is also what the shared-string tests do.
/// </summary>
internal static class CellText
{
    /// <summary>The decoded text of each run of a cell's value, in order.</summary>
    /// <param name="cell">A cell whose value FS-01 §4.3 made <see cref="CellValue.Text"/>.</param>
    /// <returns>One string per run.</returns>
    internal static IReadOnlyList<string> Of(Cell cell) =>
        [.. cell.Value.ShouldBeOfType<CellValue.Text>().Value.Runs.Select(static run => run.Text)];
}

/// <summary>
/// The stages an engine runs back to back through the point this front reaches: walk the
/// container, build the §2 part graph, report the §2.2 detect-only parts and §2.1's media parts,
/// read <c>xl/workbook.xml</c>, then stream each worksheet — accumulating into one report and one
/// used-range budget. One more, FS-01 §4.9's unrendered-sheet reporting, runs only for a caller
/// that supplies the print selection it needs.
/// </summary>
/// <remarks>
/// <para>A <see cref="ReportMode.Diagnose"/> envelope, like <see cref="WorkbookRun"/>'s and for
/// the same reason: FS-09 §3 keeps <see cref="FeatureStatus.Rendered"/> entries out of a
/// convert-mode report, and a faithfully-read sheet records exactly that.</para>
/// <para>Sheets are matched to parts by position among the worksheet relationships, because
/// §4.1's <see cref="Sheet"/> has no member for the <c>r:id</c> that binds them and
/// <see cref="WorkbookReader"/> resolves it internally. It is the test helper's shortcut and not a
/// contract — the engine threads the relationship through instead, binding each part by its own
/// sheet's <c>r:id</c> (<see cref="WorkbookIntakeReader"/>) — and it is sound only while a workbook
/// states its worksheets in the order its workbook part states their relationships, which is a
/// property of the bytes in this tree rather than of the format. <c>CF/defined-name-today</c> is the
/// committed fixture that does not have it and nothing in this assembly reads that one — nor any of
/// RE-1163's six Excel-authored chart probes under <c>CHT/</c>, which do not have it either;
/// <c>Rendlio.Layout.Tests</c>' <c>FixtureWorksheetOrderTests</c> holds that exception set entire,
/// so a workbook that joins it reds there rather than mis-pairing silently here.</para>
/// <para><b>Why §4.9's stage is opt-in.</b> <see cref="UnrenderedSheets.Report"/> reports against a
/// <em>resolved</em> print selection, and nothing in this front resolves one: FS-10's
/// <c>--sheets</c> default is FS-03 §4.3's answer. So the selection is a parameter, and a run that
/// does not supply one does not call the stage at all. That is the pipeline seam showing through
/// the harness, not a claim that the stage is optional — the engine calls it once, unconditionally,
/// with the selection FS-03 hands it.</para>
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
    /// <param name="printSelection">
    /// The resolved print selection FS-01 §4.9 reports against, as a set of
    /// <see cref="Sheet.Index"/> values. <see langword="null"/> — the default — leaves the §4.9
    /// stage out of the run entirely; an empty set is the meaningful "nothing was selected"
    /// answer and does run it.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static WorksheetRunResult Build(
        byte[] container,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null,
        ResourceGovernor? governor = null,
        IReadOnlySet<int>? printSelection = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Run(g => GuardedPackage.Open(stream, g), container, limits, valueReader, governor, printSelection);
    }

    /// <summary>Reads a workbook and all its worksheets from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="valueReader">
    /// The §4.3–§4.5 seam, or <see langword="null"/> for the one this milestone ships.
    /// </param>
    /// <param name="printSelection">
    /// The resolved print selection FS-01 §4.9 reports against — see <see cref="Build"/>.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static WorksheetRunResult BuildFile(
        string path,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null,
        IReadOnlySet<int>? printSelection = null) =>
        Run(
            g => GuardedPackage.Open(path, g),
            File.ReadAllBytes(path),
            limits,
            valueReader,
            supplied: null,
            printSelection);

    private static WorksheetRunResult Run(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits,
        ICellValueReader? valueReader,
        ResourceGovernor? supplied,
        IReadOnlySet<int>? printSelection)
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
            StalenessCheck? staleness = null;
            FormulaReport formulas = FormulaReport.None;
            ContainerGuardException? fault = null;

            try
            {
                using GuardedPackage package = open(governor);
                var graph = OpcPartGraph.Build(package, governor, builder);

                // FS-01 §2.2, immediately after the graph and before anything reads a part: the
                // detect-only parts are facts about the package, and the pipeline will report
                // them here for the same reason — a later stage might not run. §2.1's media
                // detection sits beside it, in the order WorkbookInspection runs them.
                DetectOnlyParts.Report(graph, builder);
                MediaParts.Report(graph, builder);

                WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, builder);
                workbook = read.Workbook;

                // Read once for the workbook, not once per sheet: FS-04 §1 needs the sheet's CF
                // colours resolved through FS-01 §6.7's ladder, whose @theme rung is this, and a
                // per-sheet read would duplicate the part's own W1005/W2002 entries. The palette
                // stays IndexedPalette.Default until the styles front lands `indexedColors`.
                ResolvedTheme theme = ThemeReader.Read(package, graph, governor, builder, read.DefaultThemeVersion);

                // One reader for the workbook and one table for every sheet: §5's W2009 is once
                // per workbook, and §5's "references are shared" is what keeps a million cells of
                // one label to one RichText. The §4.3 value reader consumes both.
                var strings = new RichTextReader(builder, theme, IndexedPalette.Default);
                IReadOnlyList<RichText> table =
                    SharedStringReader.Read(package, graph, governor, builder, strings);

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
                        theme,
                        palette: null,
                        table,
                        strings,
                        workbook.DateSystem));
                }

                workbook = workbook with
                {
                    Sheets = [.. workbook.Sheets.Select(sheet =>
                    contents.FirstOrDefault(content => content.Sheet.Index == sheet.Index)?.Sheet ?? sheet)],
                };

                // FS-01 §4.9's chartsheet / dialog-sheet / macro-sheet reporting, last of the
                // §4 stages: the sheet list is final here, and the selection this reports against
                // is resolved later than any of them (see the type's remarks). Only for a caller
                // that supplied one — the three kinds are in the model either way, and the two
                // fixtures that carry them assert their exit code without a print stage.
                if (printSelection is not null)
                {
                    UnrenderedSheets.Report(workbook.Sheets, printSelection, builder);
                }

                // Stage 3 in off mode (FS-11 §2), over the finished model: the missing-cache
                // occurrences and their per-sheet W6001, the report's `formulas` block, and §2.3's
                // staleness check. Run here rather than inside the parse because both are facts
                // about the whole workbook, and the order — values then staleness — is the order
                // FS-11 §2 states them in.
                formulas = CachedValues.ReportOffMode(workbook, builder);
                staleness = Staleness.Detect(package, graph, governor, builder, workbook);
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
                Formulas = formulas,
            };

            return new WorksheetRunResult(
                builder.Build(envelope),
                workbook,
                contents,
                budget,
                staleness,
                fault);
        }
    }
}
