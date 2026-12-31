using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>xl/chartsheets/sheetN.xml</c> in a single forward streamed pass (FS-01 §3.1): the
/// chartsheet's three print elements and the drawing its <c>drawing</c> relationship reaches.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a chartsheet part carries, and which of it is read.</b> <c>CT_Chartsheet</c>'s children are
/// <c>sheetPr</c>, <c>sheetViews</c>, <c>sheetProtection</c>, <c>customSheetViews</c>,
/// <c>pageMargins</c>, <c>pageSetup</c>, <c>headerFooter</c>, <c>drawing</c>, <c>legacyDrawing</c>,
/// <c>legacyDrawingHF</c>, <c>drawingHF</c>, <c>picture</c>, <c>webPublishItems</c> and <c>extLst</c>.
/// Six reach the model, each through the reader a worksheet's own element goes through, so a
/// chartsheet's page setup and a worksheet's are one carrier read one way:
/// </para>
/// <list type="bullet">
/// <item><description><c>pageMargins</c>, <c>pageSetup</c> and <c>headerFooter</c> →
/// <see cref="Sheet.Print"/>, through <see cref="PrintSettingsReader"/> in its chartsheet mode — which
/// reads <c>CT_CsPageSetup</c>'s attributes and no others (that type's remarks). FS-03 §5 owns what
/// they mean.</description></item>
/// <item><description><c>drawing/@r:id</c> → <see cref="Sheet.Drawings"/>, through
/// <see cref="DrawingReader"/>, which is kind-agnostic: the frames a chartsheet's drawing anchors are
/// the frames a worksheet's would be, and FS-03 §4.3 is what decides which of them prints.</description></item>
/// <item><description><c>legacyDrawingHF/@r:id</c> → <see cref="Sheet.HeaderPictures"/>, through
/// <see cref="HeaderPictureReader"/>: the pictures of the page's header and footer.</description></item>
/// <item><description><c>picture</c> → <see cref="SheetDetections.Background"/>, and
/// <c>sheetProtection</c> → W1027 (info), both through <see cref="DetectOnlyContent"/> exactly as for
/// a worksheet: FS-03 §10 and FS-01 §4.9 state them per sheet, and a chartsheet is a sheet.</description></item>
/// </list>
/// <para>
/// Everything else is consumed unread, for the reason each has on a worksheet: <c>sheetPr</c> (a
/// chartsheet's carries <c>@codeName</c>, <c>@published</c> and <c>tabColor</c>, none of them print
/// semantics, and no <c>pageSetUpPr</c> — so <see cref="PrintSettings.FitToPage"/> is always null
/// here), <c>sheetViews</c> and <c>customSheetViews</c> (FS-03 §10's screen-only views),
/// <c>legacyDrawing</c> and <c>drawingHF</c>, <c>webPublishItems</c> and <c>extLst</c>.
/// </para>
/// <para>
/// <b>No used range and no row cadence</b>, because there are no cells: the pass is one element deep,
/// and the governor's checkpoint at the end of it is the cadence a part this small needs — the one
/// <c>WorksheetReader</c> takes for a sheet under its row cadence.
/// </para>
/// </remarks>
public static class ChartsheetReader
{
    private const string SheetProtectionElement = "sheetProtection";
    private const string DrawingElement = "drawing";
    private const string PictureElement = "picture";
    private const string HeaderPicturesElement = "legacyDrawingHF";

    /// <summary>
    /// Reads a chartsheet part into the sheet it belongs to.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheet">
    /// The sheet as <see cref="WorkbookReader"/> left it — name, kind, visibility and workbook index
    /// from <c>workbook.xml</c>, with everything the part carries still empty.
    /// </param>
    /// <param name="part">
    /// The chartsheet part, supplied by the caller for the reason <see cref="WorksheetReader.Read"/>
    /// takes its part: the relationship binding a sheet to its part lives in <c>workbook.xml</c>.
    /// </param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/>: the drawing's frames resolve their scheme
    /// colours against it (<see cref="DrawingReader.Read"/>).
    /// </param>
    /// <returns>The same sheet with its print markup, its drawing's frames and its detections.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="theme"/> is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part is not well-formed XML: W1004, <c>invalid-input</c>, exit 3 — a chartsheet is
    /// <see cref="PartRequirement.RequiredWhenReferenced"/>, as a worksheet is.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static Sheet Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        Sheet sheet,
        OpcPart part,
        ResolvedTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(part);

        var pass = new ChartsheetPass(report, sheet.Name, governor);

        _ = PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.RequiredWhenReferenced,
                pass.Run)

            // Unreachable: PartReader returns null only for an OPTIONAL part it skipped, and a
            // chartsheet is required once workbook.xml references it — a malformed one is W1004 and
            // ends the run first.
            ?? throw new InvalidOperationException("The chartsheet part yielded no content.");

        // The drawing is opened AFTER the chartsheet part is closed, for WorksheetReader's reason:
        // two parts of one container open at once is a second decompression stream FS-12 §1.2's
        // budget is not written for. The r:id is the chartsheet part's own, so it is resolved
        // against that part's relationships.
        GraphPart? drawing = pass.DrawingRelationshipId is { } id ? graph.Related(part.Name, id) : null;

        return sheet with
        {
            Print = pass.Print,
            Detections = pass.CompleteDetections(),
            Drawings = DrawingReader.Read(package, graph, governor, report, sheet.Name, drawing, theme),
            HeaderPictures = HeaderPictureReader.Read(
                package, graph, governor, report, part.Name, pass.HeaderPicturesRelationshipId),
        };
    }

    /// <summary>One streamed pass over one chartsheet part.</summary>
    private sealed class ChartsheetPass(ReportBuilder report, string sheetName, ResourceGovernor governor)
    {
        private readonly PrintSettingsReader _print = new(report, sheetName, chartsheet: true);
        private readonly DetectOnlyContent _detections = new(report, sheetName);

        /// <summary>The <c>drawing/@r:id</c>, or <see langword="null"/> when the part states none.</summary>
        internal string? DrawingRelationshipId { get; private set; }

        /// <summary><c>legacyDrawingHF/@r:id</c>: the pictures of the header and footer (§4.12).</summary>
        internal string? HeaderPicturesRelationshipId { get; private set; }

        /// <summary>The print markup the part stated, or <see langword="null"/> when it stated none.</summary>
        internal PrintSettings? Print => _print.Settings(fitToPage: null);

        /// <summary>
        /// What the part states that is detected and not rendered, assembled once the pass is done. A
        /// chartsheet carries no cells and no comment or embedded-object part of its own, so of
        /// <see cref="SheetDetections"/> only the background can be set.
        /// </summary>
        /// <returns>The detections.</returns>
        internal SheetDetections CompleteDetections() =>
            _detections.Complete(comments: false, embeddedObjects: false);

        /// <summary>The parse callback handed to <see cref="PartReader"/>.</summary>
        /// <param name="reader">A hardened, MC-filtered reader over the part.</param>
        /// <returns>This pass, so <see cref="PartReader"/>'s reference-type constraint is met.</returns>
        internal ChartsheetPass Run(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                // The root: its children are what the pass reads. A part whose root is anything else
                // carries none of them, and every element of it is consumed below.
                if (reader.Depth == 0)
                {
                    if (!Ours(reader) || !string.Equals(reader.LocalName, "chartsheet", StringComparison.Ordinal))
                    {
                        XmlSubtree.Skip(reader);
                    }

                    continue;
                }

                // Only the root's own children are read, and every one of them is consumed whole, so
                // nothing deeper ever reaches this loop: a `drawing` nested inside an extension is not
                // the chartsheet's drawing (FS-01 OPEN-23 (f)'s rule for the worksheet pass). §2.3's
                // filter has already spliced a selected mc:Choice's content in at this depth.
                if (Ours(reader))
                {
                    Dispatch(reader);
                }
                else
                {
                    XmlSubtree.Skip(reader);
                }
            }

            governor.Checkpoint(PipelineStage.Parse);
            return this;
        }

        private void Dispatch(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                // FS-01 §4.9: "Workbook/sheet protection: W1027 (info), no rendering effect".
                case SheetProtectionElement:
                    _detections.ReadSheetProtection(reader);
                    break;

                case DrawingElement:
                    DrawingRelationshipId = reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);
                    XmlSubtree.Skip(reader);
                    break;

                case HeaderPicturesElement:
                    HeaderPicturesRelationshipId = reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);
                    XmlSubtree.Skip(reader);
                    break;

                // FS-03 §10's one exception, which is stated per sheet: the flag only, the target never
                // resolved (DetectOnlyContent.ReadBackground).
                case PictureElement:
                    _detections.ReadBackground(reader);
                    break;

                default:
                    // pageMargins, pageSetup and headerFooter are the print reader's; it leaves the
                    // reader on the element's end tag when it claims one. Everything else this type's
                    // remarks name — and anything the schema does not place here — is consumed whole.
                    if (!_print.Read(reader))
                    {
                        XmlSubtree.Skip(reader);
                    }

                    break;
            }
        }

        private static bool Ours(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
    }
}
