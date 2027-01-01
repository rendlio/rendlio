using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// One workbook as FS-01 §3.1's composed read leaves it: the model with its sheets streamed, and
/// the two tables the read produced beside it.
/// </summary>
/// <param name="Workbook">
/// The FS-01 §4.1 model, with every worksheet and chartsheet part read into it — the sheets carry
/// their rows, their <see cref="Sheet.Print"/> and their drawings, not just the names
/// <c>xl/workbook.xml</c> declares.
/// </param>
/// <param name="Styles">
/// The workbook's style table (FS-01 §6), or §6.1's defaults for a package with
/// no style part. Beside the model rather than on it because the implemented
/// <see cref="WorkbookModel"/> does not carry it — <c>Rendlio.Engine.LoadedWorkbook.Styles</c>
/// says why, and this member is temporary for the same reason and until the same front lands.
/// </param>
/// <param name="Theme">
/// The resolved theme (FS-01 §6.7.2, §6.7.3): the package's, or one of Excel's own. This is the value
/// <paramref name="Styles"/> was read against, so a consumer resolving a <c>@theme</c> slot itself
/// resolves it the way the styles did.
/// </param>
/// <param name="WorkbookPart">
/// The workbook part's name, for a caller that has to name a location (FS-09 §2). Never empty: a
/// location may not be, and a graph that reports no workbook part is unreachable on a completed
/// build (<see cref="OpcPartGraph.Workbook"/>).
/// </param>
/// <param name="Chartsheets">
/// The part name of every chart sheet by <see cref="Sheet.Index"/>: which chart stands on which one is
/// a fact of the package (FS-05 §12), and which one is printed a fact of the run.
/// </param>
public sealed record WorkbookIntake(
    WorkbookModel Workbook,
    StyleTable Styles,
    ResolvedTheme Theme,
    string WorkbookPart,
    IReadOnlyDictionary<int, string> Chartsheets)
{
    /// <summary>
    /// The part names of the worksheets whose notes are printed (FS-01 §4.16):
    /// <see cref="DetectOnlyParts.ReportNotes"/> says of every other one that its notes are not.
    /// </summary>
    public IReadOnlyCollection<string> SheetsWithPrintedNotes { get; init; } = [];
}

/// <summary>
/// FS-01 §3.1's composed read — the part order that turns an open container into a workbook model
/// — in its two published forms: one that records into the caller's accumulator, and one that
/// obliges the caller to name no <see cref="ReportBuilder"/> at all.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the sequence is one call and not one each caller writes.</b> §3.1 makes the order the
/// requirement: the theme is read before the styles because a style's <c>@theme</c> colour resolves
/// against it (§6.7.2); one <see cref="RichTextReader"/> serves the whole workbook because W2009 is
/// once per workbook, so the shared-string pass and the inline-string cells must share it; and
/// FS-12 §6 item 1's MODEL checkpoint sits between the workbook-level parts and the per-sheet pass.
/// A second copy of that order would be free to drift from this one in exactly the ways that change
/// what a page measures.
/// </para>
/// <para>
/// <b>What it is not.</b> It is not FS-00 §3 stages 1–2 whole: the passes whose entire output is a
/// report entry belong to the caller, because none of them puts anything on the model — §2.2's
/// detect-only families, §2.1's <c>xl/media/*</c> row, FS-05 §12's chart detection, §4.9's
/// unrendered-sheet pass and FS-11 §2's two. <c>Rendlio.Engine.WorkbookLoading.Load</c> is the
/// composition that runs those around this one, and it stays the call every pipeline makes.
/// </para>
/// <para>
/// <b>The caller owns the package.</b> Neither form opens the container or disposes it; the caller
/// that opened it under the run's governor closes it. Both forms have read everything they need by
/// the time they return, so a caller with nothing else to read out of the container may close it
/// immediately.
/// </para>
/// </remarks>
public static class WorkbookIntakeReader
{
    /// <summary>
    /// The location an entry takes when the graph reports no workbook part — unreachable on a
    /// completed build (<see cref="OpcPartGraph.Workbook"/>), and a location may not be empty.
    /// </summary>
    private const string WorkbookPartFallback = "xl/workbook.xml";

    /// <summary>
    /// Runs FS-01 §3.1's read, recording into the caller's accumulator.
    /// </summary>
    /// <param name="package">
    /// The container, already opened under <paramref name="governor"/> and already past the FS-12
    /// §3 walk. Not disposed here — see this type's remarks.
    /// </param>
    /// <param name="graph">
    /// The part graph, from <see cref="OpcPartGraph.Build"/>. Taken rather than built so that a
    /// caller which has already walked it — to report §2.2's detect-only families over it, say —
    /// does not walk it twice.
    /// </param>
    /// <param name="governor">
    /// The run's FS-12 governor. Its limits are charged by every reader below and its MODEL
    /// checkpoint (FS-12 §6 item 1) is taken between the workbook-level parts and the sheets.
    /// </param>
    /// <param name="report">
    /// The FS-09 §6 accumulator. Every reader below records into it at the moment of decision
    /// (FS-00 §3 R2); nothing is scanned for afterwards.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/>
    /// when the command line passed none. Handed on to the style read, which is where FS-02 §5's
    /// carrier table books id → code resolution and therefore where a profile either composes a
    /// machine-composed id or leaves §16's pin standing.
    /// </param>
    /// <returns>
    /// The model and the tables beside it. A print area that is a formula has no areas yet: it can depend on results that
    /// the run calculates, so <see cref="WorkbookReader.WithPrintAreas"/> works it out once the cells have theirs.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="regional"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="graph"/> has no workbook part.</exception>
    /// <exception cref="InvalidContainerException">
    /// A required part is missing or malformed (FS-01 §1.4): <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// An FS-12 §5 parse-stage cap was breached: <c>resource-limit</c>, exit 4.
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static WorkbookIntake Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);
        string workbookPart = graph.Workbook?.Part?.Name ?? WorkbookPartFallback;

        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, report, read.DefaultThemeVersion);
        StyleTable styles = StyleTableReader.Read(package, graph, governor, report, theme, regional);

        // One rich-text reader for the whole workbook: W2009 is once per workbook, and the
        // shared-string pass and the inline-string cells have to share it or it fires twice.
        var strings = new RichTextReader(report, theme, styles.Palette, styles.ResolveFont(0));
        IReadOnlyList<RichText> shared = SharedStringReader.Read(package, graph, governor, report, strings);
        var richValues = RichValues.Read(package, graph, governor, report);

        governor.Checkpoint(PipelineStage.Model);

        var budget = UsedRangeBudget.For(governor.Limits);
        List<Sheet> sheets = new(read.Workbook.Sheets.Count);
        foreach (Sheet sheet in read.Workbook.Sheets)
        {
            // The part comes from the sheet's own r:id rather than from a position among the
            // worksheet relationships, which is the same binding a conversion will use. A worksheet
            // and a chartsheet each go through the reader for their kind; a dialog or macro sheet is
            // never read, FS-01 §4.9 rendering neither.
            if (!read.SheetParts.TryGetValue(sheet.Index, out OpcPart? part))
            {
                sheets.Add(sheet);
                continue;
            }

            sheets.Add(sheet.Kind switch
            {
                SheetKind.Worksheet => WorksheetReader.ReadContent(
                    package,
                    graph,
                    governor,
                    report,
                    budget,
                    sheet,
                    part,
                    valueReader: null,
                    theme,
                    styles.Palette,
                    shared,
                    strings,
                    read.Workbook.DateSystem,
                    richValues).Sheet,
                SheetKind.Chartsheet => ChartsheetReader.Read(package, graph, governor, report, sheet, part, theme),
                _ => sheet,
            });
        }

        var chartsheets = sheets
            .Where(static sheet => sheet.Kind == SheetKind.Chartsheet)
            .ToDictionary(static sheet => sheet.Index, sheet => read.SheetParts[sheet.Index].Name);

        return new WorkbookIntake(
            SlicerReader.Read(
                package,
                graph,
                governor,
                report,
                read.Workbook with { Sheets = sheets },
                read.SheetParts),
            styles,
            theme,
            workbookPart,
            chartsheets)
        {
            SheetsWithPrintedNotes =
            [
                .. sheets
                    .Where(static sheet => sheet.Print?.PageSetup is { Notes: not NotePrinting.None })
                    .Select(sheet => read.SheetParts[sheet.Index].Name),
            ],
        };
    }

    /// <summary>
    /// Runs the same read for a caller that has no compat report to write to (FS-01 §3.1): the
    /// accumulator is composed here, over <see cref="IntakeMessages.Messages"/>, and discarded.
    /// </summary>
    /// <param name="package">
    /// The container, already opened under <paramref name="governor"/>. Not disposed here.
    /// </param>
    /// <param name="governor">The run's FS-12 governor, charged exactly as above.</param>
    /// <returns>
    /// The model and the tables beside it — the same values the reporting form returns, and the print areas that are
    /// formulas worked out from the results the file holds.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A required part is missing or malformed (FS-01 §1.4). The workbook part's absence arrives
    /// this way rather than as the <see cref="ArgumentException"/> the reporting form can raise:
    /// the graph is built here, and <see cref="OpcPartGraph.Build"/> refuses a package without one
    /// (W1003) before this can ask for it.
    /// </exception>
    /// <exception cref="ResourceLimitException">An FS-12 §5 parse-stage cap was breached.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    /// <remarks>
    /// <para>
    /// <b>It obliges the caller to name no <see cref="ReportBuilder"/>.</b> That is the whole point
    /// and it is a property of the signature rather than of the body: no parameter is one, no
    /// member of <see cref="WorkbookIntake"/> is one, and nothing a caller must construct to make
    /// the call takes one. FS-13 §3 step 4's probe host is the caller this exists for — it may bind
    /// no <c>Rendlio.Report</c> type at all
    /// (<c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c>) — and FS-03 §13.1's
    /// <c>LayoutProbe.Pages</c> is shaped around the same constraint one stage later.
    /// </para>
    /// <para>
    /// <b>Nothing on the conversion path may take it.</b> FS-00 §3 R2 puts every deviation in the
    /// report at the moment of decision, so discarding the accumulator is a silent deviation
    /// wherever there is a report to write to. What makes it honest here is that there is not:
    /// FS-13 §3 step 1 renders the same workbook through the CLI with report emission on, over the
    /// same options, so every entry this read drops is published by the run it is measuring.
    /// </para>
    /// </remarks>
    public static WorkbookIntake ReadWithoutReport(GuardedPackage package, ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(governor);

        var report = new ReportBuilder(IntakeMessages.Messages);

        WorkbookIntake intake = Read(package, OpcPartGraph.Build(package, governor, report), governor, report);
        return intake with { Workbook = WorkbookReader.WithPrintAreas(intake.Workbook, new NamedCells(intake.Workbook), report) };
    }
}

/// <summary>
/// Every warning table FS-01 §3.1's read can raise a code from, composed once — the table a caller
/// that builds its own <see cref="ReportBuilder"/> for this read has to use.
/// </summary>
/// <remarks>
/// <para>
/// <b>A short table does not drop a warning, it throws.</b> <c>WarningMessageTable.Format</c> raises
/// an <see cref="ArgumentException"/> for a code it has no template for and
/// <c>ReportBuilder.Warn</c> formats eagerly, so the first decision that reaches a missing row ends
/// the read in an exception naming no rule, on whatever workbook happens to trip it. That is why
/// this is one expression in one place rather than a list each caller remembers —
/// <c>Rendlio.Layout.LayoutStageMessages</c> exists for the same reason one stage later, and its
/// own history is the argument: it was written naming the fronts by hand and shipped one short.
/// </para>
/// <para>
/// <b>The three fronts, and why each is reachable from a read that only builds a model.</b>
/// </para>
/// <list type="bullet">
/// <item><description><see cref="ParseWarnings"/> — FS-01's own W1xxx and W2xxx, which is most of
/// what the readers below raise.</description></item>
/// <item><description><see cref="SecurityWarnings"/> — FS-12's W8xxx. Every part read is charged
/// against the governor's registry, and the guards word their refusals from this table.</description></item>
/// <item><description><see cref="NumberFormatMessages"/> — FS-02's W21xx. <b>Reachable from exactly
/// one site</b>, and not a defensive inclusion: FS-02 §5's carrier table puts W2103's
/// reserved-built-in-id half at "id → code resolution, which is upstream of Compile", and
/// <see cref="StyleTableReader"/> is where FS-01 §6.3 performs that resolution — so a workbook
/// declaring a built-in id §16 approximates or machine-composes raises FS-02's code from this
/// module.</description></item>
/// </list>
/// <para>
/// <c>Rendlio.Engine.EngineWarnings</c> is the conversion-wide superset and starts from the same
/// <see cref="ParseWarnings"/> row, so a host that threads its own accumulator into
/// <see cref="WorkbookIntakeReader.Read"/> was never short. This exists for the caller that has no
/// such accumulator: <see cref="WorkbookIntakeReader.ReadWithoutReport"/>.
/// </para>
/// </remarks>
internal static class IntakeMessages
{
    /// <summary>The composed code → template table for one FS-01 §3.1 read.</summary>
    internal static WarningMessageTable Messages { get; } = ParseWarnings.Messages
        .Combine(SecurityWarnings.Messages)
        .Combine(NumberFormatMessages.Messages);
}
