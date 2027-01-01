using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §2.2 — the parts that are <b>detected and reported only</b>: never executed, never
/// followed. This is the reader the part graph's own doc-comment defers W1010–W1013 and W1021 to.
/// </summary>
/// <remarks>
/// <para>The graph decides what a part <em>is</em> (<see cref="PartRole"/>, from the relationship
/// type) and refuses to open anything whose read mode is <see cref="PartReadMode.Detected"/>.
/// This type decides what that <em>costs the user</em>: one warning family and one feature
/// occurrence per §2.2 table row, so a consumer reading only <c>features[]</c> sees every
/// construct the conversion left behind.</para>
/// <para><b>Warning cardinality follows the message template.</b> A code whose FS-01 template
/// carries no placeholder — W1010, W1011, W1013 — says the same sentence however many parts
/// provoked it, so it is emitted once and the feature entry's <c>count</c> and <c>locations</c>
/// carry the multiplicity. A code with a hole — W1012's <c>{kind}</c>, W1021's <c>{name}</c> — is
/// emitted once per distinct value of that hole, because each fires a different sentence.</para>
/// <para><b>Locations name the OPC part.</b> FS-09 §2's location model is
/// <c>(sheet, ref, objectId)</c> and a detect-only part belongs to no cell; the sheet it hangs
/// off is not knowable here either, because the sheet-to-part binding lives in
/// <c>workbook.xml</c> and §4.1's <see cref="Rendlio.Model.Sheet"/> has no member for it. So
/// <c>objectId</c> carries the part name, the reading FS-01 <b>OPEN-12</b> records for a strict workbook and
/// the only field that can hold a non-cell identifier.</para>
/// <para><b>What is deliberately silent.</b> <c>xl/calcChain.xml</c> — §2.2's own last row gives
/// it no warning and no status ("ignored silently (no fidelity impact)"). It is one of exactly
/// two silences FS-01 sanctions; the other is <c>autoFilter</c> (§4.9), which is content rather
/// than a part and is passed over by <see cref="WorksheetReader"/>.</para>
/// </remarks>
public static class DetectOnlyParts
{
    /// <summary>
    /// W1012's <c>{kind}</c> for a <c>connections</c> part. <b>No longer emitted since
    /// 2026-11-27</b> — §2.2 makes the detection an occurrence only. Kept because W1012 stays
    /// allocated and its template still takes this argument; nothing composes it.
    /// </summary>
    public const string ConnectionsKind = "Data connections";

    /// <summary>
    /// W1012's <c>{kind}</c> for a <c>pivotCacheDefinition</c> part. <b>No longer emitted since
    /// 2026-11-27</b> — see <see cref="ConnectionsKind"/>.
    /// </summary>
    public const string PivotCacheKind = "Pivot cache";

    /// <summary>
    /// W1012's <c>{kind}</c> for a <c>customXml</c> part. <b>No longer emitted since
    /// 2026-11-27</b> — see <see cref="ConnectionsKind"/>.
    /// </summary>
    public const string CustomXmlKind = "Custom XML";

    private const string MacrosDetail =
        "A VBA project is present (FS-01 §2.2). Rendlio Sheets never executes macros and never opens "
        + "the project's bytes, so anything a macro would have produced at open time is absent "
        + "from the rendered output.";

    private const string ExternalLinksDetail =
        "External-workbook links are present (FS-01 §2.2). The linked workbooks are never "
        + "opened; the cached values the file already carries are what render.";

    private const string ExternalRefreshDetail =
        "Refreshing an external link is out of scope (FS-01 §2.2, §7). The link targets are "
        + "never dereferenced, so a value that changed in a linked workbook since this file was "
        + "last saved renders at its cached value.";

    private const string IgnoredDetail =
        "A connections, pivot-cache or custom-XML part is present and ignored (FS-01 §2.2). "
        + "Rendlio Sheets refreshes none of them; pivot cells render from the cached values the sheet "
        + "already carries.";

    private const string CommentsDetail =
        "Comment, threaded-comment or legacy VML note parts are present and not printed "
        + "(FS-01 §2.2). Notes are printed where the sheet's page setup asks for them "
        + "(pageSetup/@cellComments), as in Excel.";

    private const string EmbeddedObjectsDetail =
        "An embedded package, OLE object or ActiveX control is present and not rendered "
        + "(FS-01 §2.2). Its bytes are never decompressed and never opened (FS-01 §1.2 rule 3), "
        + "so the area it occupies is left as the sheet beneath it renders.";

    /// <summary>
    /// Reports every §2.2 part the graph found.
    /// </summary>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Idempotent per part, not per call: a part reached by two relationships — a table shared by
    /// two sheets, a VML drawing referenced twice — is one detection and is reported once.
    /// Calling this twice for one graph would double every entry, so the pipeline calls it once,
    /// immediately after the graph is built.
    /// </remarks>
    public static void Report(OpcPartGraph graph, ReportBuilder report)
    {
        ReportApartFromNotes(graph, report);
        ReportNotes(graph, report, []);
    }

    /// <summary>
    /// The same but for the parts with notes, whose turn comes when the sheets are read: <see cref="ReportNotes"/>.
    /// </summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static void ReportApartFromNotes(OpcPartGraph graph, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(report);

        // Two guards, two questions. `seen` is "have I already reported this part", keyed by role
        // and target because one part can be reached by several relationships. `said` is "have I
        // already produced this exact sentence", which is what keeps a placeholder-free template
        // from repeating itself.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var said = new HashSet<string>(StringComparer.Ordinal);

        // The workbook embedded in a chart that came from another program is the data the chart was made
        // of. It stands nowhere on the sheet, so nothing of it is missing from a page.
        // One that a worksheet names is FS-03 §14.3's to report: whether anything of it is missing from a
        // page is known where it is drawn.
        HashSet<string> elsewhere = new(
            graph.OfRole(PartRole.Chart).Concat(graph.OfRole(PartRole.Worksheet)).Select(static part => part.Target),
            OpcPartName.Comparer);

        foreach (GraphPart part in graph.Parts)
        {
            if (part.Role == PartRole.EmbeddedObject && elsewhere.Contains(part.Source))
            {
                continue;
            }

            if (seen.Add(Key(part)))
            {
                Detect(part, report, said);
            }
        }
    }

    /// <summary>
    /// Reports the parts with notes that nothing prints (W1013). Apart from the others because a sheet's own print
    /// settings decide it: called when the sheets are read, or when reading them has failed.
    /// </summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="printed">The worksheets whose notes are printed (<see cref="WorkbookIntake.SheetsWithPrintedNotes"/>).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static void ReportNotes(OpcPartGraph graph, ReportBuilder report, IReadOnlyCollection<string> printed)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(printed);

        HashSet<string> apart = new(printed, OpcPartName.Comparer);

        // A legacy drawing holds the shapes of notes, of objects and of form controls, and the pictures of a
        // header. Only beside a part with notes does it say that there are any.
        HashSet<string> noted = new(
            graph.OfRole(PartRole.Comments).Select(static part => part.Source),
            OpcPartName.Comparer);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (GraphPart part in graph.Parts)
        {
            if (part.Role is not (PartRole.Comments or PartRole.VmlDrawing)
                || !noted.Contains(part.Source)
                || apart.Contains(part.Source)
                || !seen.Add(Key(part)))
            {
                continue;
            }

            if (seen.Count == 1)
            {
                report.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Info, []);
            }

            // One id for one construct: `skipped` here, where Excel prints them neither, and FS-03's own
            // entries for the notes of a sheet that prints them. FS-01 OPEN-25.
            report.Add(Features.F_LAY_CommentsPrint, FeatureStatus.Skipped, Where(part), CommentsDetail);
        }
    }

    /// <summary>A relationship may state no target, and then its own name is what the report can give.</summary>
    private static ReportLocation Where(GraphPart part) => ReportLocation.ForObject(
        null, part.Target.Length > 0 ? part.Target : $"{part.Source}#{part.RelationshipId}");

    private static void Detect(GraphPart part, ReportBuilder report, HashSet<string> said)
    {
        ReportLocation where = Where(part);

        switch (part.Role)
        {
            case PartRole.VbaProject:
                Once(report, said, ParseWarnings.VbaProjectPresent, WarningSeverity.Warn);
                report.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, where, MacrosDetail);
                break;

            case PartRole.ExternalLink:
                report.Add(
                    Features.F_PARSE_ExternalLinksDetect,
                    FeatureStatus.Skipped,
                    where,
                    ExternalLinksDetail);

                if (Once(report, said, ParseWarnings.ExternalLinksPresent, WarningSeverity.Warn))
                {
                    // FS-01 §7's status policy names "external-link refresh" among the
                    // no-visual-impact detections, so the OUT feature is reported here rather
                    // than left for an audit to discover. One occurrence per workbook, not per
                    // part: refreshing is a workbook-wide capability Rendlio does not have, and a
                    // file with four link parts does not lack it four times over. FS-11 §2.4's
                    // F-REC-external-ref is a different claim — what a *formula* referencing
                    // another workbook evaluates to — and stays with the recalculation module.
                    report.Add(
                        Features.F_PARSE_ExternalLinksRefresh,
                        FeatureStatus.Skipped,
                        where,
                        ExternalRefreshDetail);
                }

                break;

            case PartRole.Connections:
            case PartRole.PivotCacheDefinition:
            case PartRole.CustomXml:
                Ignored(report, where);
                break;

            case PartRole.EmbeddedObject:
                // {name} is the part: this runs before any sheet is read (OPEN-26). An OLE object may
                // be linked rather than embedded, in which case the target is the external URI the
                // relationship names — recorded verbatim and never dereferenced.
                report.Warn(
                    ParseWarnings.EmbeddedObjectNotRendered,
                    WarningSeverity.Warn,
                    [part.Target],
                    where);
                report.Add(
                    Features.F_PARSE_EmbeddedObjects,
                    FeatureStatus.Unsupported,
                    where,
                    EmbeddedObjectsDetail);
                break;

            case PartRole.CalcChain:
                // §2.2's own last row: no warning, no status, "ignored silently (no fidelity
                // impact)". Named rather than left to the default arm, so the silence is on the
                // record as a decision the FS made rather than one this switch forgot.
                break;

            case PartRole.Housekeeping:
            case PartRole.DeferredToModule:
            case PartRole.PivotTable:
            case PartRole.Table:
                // §2.4's roles, named here for the same reason calcChain is: their silence is a
                // decision and not an omission. Housekeeping carries nothing a page renders from,
                // so there is no deviation to report; a deferred part does change what prints, and
                // the module that will render it owns the sentence — saying anything here would
                // put FS-01's name on a gap that is the drawing or pivot layer's to close. None of
                // them is PartRole.Unknown, so none reaches W1009. A pivot table is read (§4.11), and
                // like the deferred parts its entry comes with the module that paints its style.
                break;

            default:
                // Everything §2.1 reads into the model, and PartRole.Unknown, whose W1009 the
                // graph already raised.
                break;
        }
    }

    // §2.2: the occurrence is the whole of the record. W1012 said "{kind} present; ignored." of
    // a connections, pivot-cache or custom-XML part — none of which is on any path to a printed
    // page — so the sentence charged an exit 1 for a part whose absence from the output costs
    // the reader nothing. FS-09 §4's severity floor does not reach it: the fix is not a quieter
    // warning but no warning, because there is nothing for a consumer to check. What the
    // consumer can still read is the `F-PARSE-pivot-refresh` `skipped` occurrence, which names
    // the part and survives unchanged — including for FS-13's HonestFlaggingPolicy, whose input
    // is `features[]` rather than `warnings[]`.
    private static void Ignored(ReportBuilder report, ReportLocation where) =>
        report.Add(Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped, where, IgnoredDetail);

    /// <summary>Emits a warning the first time its sentence is produced.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="said">The sentences already produced.</param>
    /// <param name="code">The FS-01 warning code.</param>
    /// <param name="severity">Its severity, as FS-01's table states it.</param>
    /// <param name="kind">
    /// The template's one argument when it takes one, which is also what makes two emissions of
    /// the same code different sentences; <see langword="null"/> for a template with no holes.
    /// </param>
    /// <returns>Whether this call was the one that emitted it.</returns>
    private static bool Once(
        ReportBuilder report,
        HashSet<string> said,
        string code,
        WarningSeverity severity,
        string? kind = null)
    {
        if (!said.Add(kind is null ? code : code + "|" + kind))
        {
            return false;
        }

        // No location because there is none to give: these are facts about the package, not
        // about a sheet or a cell. It buys no position in the report — FS-09 §6 leads with
        // severity, and its null-location-first rule only breaks a tie *within* one
        // (severity, code). FS-01 §7 used to promise workbook-level warnings came first; OPEN-36
        // withdrew that, and Fs01OrderingContractTests pins the W1013 that disproves it.
        report.Warn(code, severity, kind is null ? [] : [kind]);
        return true;
    }

    private static string Key(GraphPart part) => string.Format(
        CultureInfo.InvariantCulture,
        "{0}|{1}",
        (int)part.Role,
        part.Target);
}
