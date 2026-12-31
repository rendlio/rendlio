using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §2.2 — the parts that are <b>detected and reported only</b>: never executed, never
/// followed. This is the reader the part graph's own doc-comment defers W1010–W1013, W1021 and
/// W1026 to.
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
/// carry the multiplicity. A code with a hole — W1012's <c>{kind}</c>, W1021's and W1026's
/// <c>{name}</c> — is emitted once per distinct value of that hole, because each fires a
/// different sentence.</para>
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
        + "(FS-01 §2.2). Whether comments print at all is FS-03's rule, driven by "
        + "pageSetup/@cellComments; at this milestone nothing is drawn for them.";

    private const string LegacyDrawingDetail =
        "A legacy VML drawing is present on a sheet without comments (FS-01 §4.9): older form controls, or "
        + "note shapes whose notes are gone. It is not read, and nothing is drawn for it.";

    private const string TablesDetail =
        "A table (listObject) part is present and its style banding is not applied (FS-01 §2.2, "
        + "OPEN-8). Cell values, and any direct formatting the cells carry, render normally; the "
        + "banded fills, borders and fonts the table style would add do not.";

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
        HashSet<string> charts = new(
            graph.OfRole(PartRole.Chart).Select(static part => part.Target),
            OpcPartName.Comparer);

        // A VML part beside a comments part holds the shapes of its notes. One without holds something
        // else, and what is known once the sheet is read (ReportLegacyDrawing, HeaderPictureReader).
        HashSet<string> commented = new(
            graph.OfRole(PartRole.Comments).Select(static part => part.Source),
            OpcPartName.Comparer);

        foreach (GraphPart part in graph.Parts)
        {
            if ((part.Role == PartRole.EmbeddedObject && charts.Contains(part.Source))
                || (part.Role == PartRole.VmlDrawing && !commented.Contains(part.Source)))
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
    /// Reports the VML part a sheet's <c>legacyDrawing</c> names, where the sheet has no comments whose shapes it
    /// could hold (§4.9).
    /// </summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="legacyDrawing">What the sheet's <c>legacyDrawing</c> leads to, or <see langword="null"/>.</param>
    /// <param name="report">The run accumulator.</param>
    internal static void ReportLegacyDrawing(OpcPartGraph graph, GraphPart? legacyDrawing, ReportBuilder report)
    {
        if (legacyDrawing is { Role: PartRole.VmlDrawing }
            && !graph.OfRole(PartRole.Comments).Any(part => OpcPartName.Comparer.Equals(part.Source, legacyDrawing.Source)))
        {
            report.Add(
                Features.F_LAY_CommentsPrint,
                FeatureStatus.Skipped,
                Where(legacyDrawing),
                LegacyDrawingDetail);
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

            case PartRole.Comments:
            case PartRole.VmlDrawing:
                Once(report, said, ParseWarnings.CommentsPresent, WarningSeverity.Info);

                // §2.2 gives this row a compat status but FS-01 registers no comments feature of
                // its own; §4.9 names exactly one — FS-03's F-LAY-comments-print, "printed cell
                // comments". Recording the detection under it keeps one construct on one id
                // rather than minting a second for the same thing, and the status separates the
                // two readings: `skipped` here (nothing is printed, and Excel's own default does
                // not print them either), `unsupported` in FS-03 when pageSetup/@cellComments
                // asks for printing this milestone cannot do. FS-01 OPEN-25.
                report.Add(Features.F_LAY_CommentsPrint, FeatureStatus.Skipped, where, CommentsDetail);
                break;

            case PartRole.Table:
                // {name} is the part, not the table's own displayName: this runs before any sheet is
                // read, and TableReader opens the part with its sheet (§4.11). FS-01 OPEN-26.
                report.Warn(
                    ParseWarnings.TableFormattingNotApplied,
                    WarningSeverity.Warn,
                    [part.Target],
                    where);
                report.Add(Features.F_PARSE_Tables, FeatureStatus.Unsupported, where, TablesDetail);
                break;

            case PartRole.EmbeddedObject:
                // Same reading as W1026's {name}, and the same reason (OPEN-26). An OLE object may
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
            case PartRole.FormControl:
            case PartRole.PivotTable:
                // §2.4's roles, named here for the same reason calcChain is: their silence is a
                // decision and not an omission. Housekeeping carries nothing a page renders from,
                // so there is no deviation to report; a deferred part does change what prints, and
                // the module that will render it owns the sentence — saying anything here would
                // put FS-01's name on a gap that is the drawing or pivot layer's to close. None of
                // them is PartRole.Unknown, so none reaches W1009. A pivot table is read (§4.11), and
                // like the deferred parts its entry comes with the module that paints its style.
                //
                // FormControl is the case where that hand-off has completed rather than been
                // promised: FS-03 §14 reports a ctrlProp part under F-LAY-form-control, and
                // DrawingFrames is where that happens — beside the sheet name, which this stage
                // does not have. So the silence here is still right, and now for a second reason.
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
