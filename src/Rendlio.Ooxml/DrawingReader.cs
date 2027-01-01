using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>xl/drawings/drawingN.xml</c> part into the anchored frames FS-03 §4.2(e) and §14
/// are stated over.
/// </summary>
/// <remarks>
/// <para><b>What it takes and what it leaves.</b> An anchor's placement — the three anchor
/// elements, <c>xdr:from</c>/<c>xdr:to</c>, <c>xdr:pos</c>, <c>xdr:ext</c> — plus the identity the
/// fronts that draw a frame attach by: which content element the anchor holds, the
/// <c>xdr:cNvPr</c> name and hidden flag, the two relationships that reach a chart part and a
/// picture's bytes, and <c>xdr:clientData/@fPrintsWithSheet</c>. For an <c>xdr:sp</c>, an
/// <c>xdr:cxnSp</c> and an <c>xdr:grpSp</c> it additionally reads the DrawingML FS-19 §1 lists —
/// <c>xdr:spPr</c>, <c>xdr:style</c>, <c>xdr:txBody</c>, <c>xdr:grpSpPr</c> and a connector's
/// <c>a:stCxn</c>/<c>a:endCxn</c> — through <see cref="DrawingMlReader"/>, which owns the
/// <c>a:</c> half of the walk. A graphic frame's and a content part's subtrees are still consumed
/// whole: FS-19's scope table gives each of those to another module. A diagram is the exception: its
/// finished drawing is a part of shapes in markup of the same kind, which <see cref="DiagramParts"/>
/// finds and <see cref="ParseDiagram"/> reads (FS-19 §9.4). A picture's is consumed whole
/// too except for what FS-03 §14.1 states over its own content element — the turn and mirrors of
/// its <c>xdr:spPr/a:xfrm</c>, its <c>xdr:blipFill/a:srcRect</c>, whether that fill tiles, and the
/// names of every other construct it carries (<see cref="PictureConstructs"/>) — which since
/// RE-1248 reach <see cref="DrawingFrame"/> for layer 7's picture arm. Since RE-1254 the same
/// walk takes the <c>asvg:svgBlip</c> an Office-written SVG picture carries in its blip's
/// extension list — FS-01 §2.1.1's file shape — onto <see cref="DrawingFrame.SvgSource"/> and
/// <see cref="DrawingFrame.SvgPartName"/>. A picture inside a group brings the same facts, and its
/// <c>a:off</c> beside them, as a <see cref="PictureContent"/> on its <see cref="GroupMember"/>
/// (RE-1857).</para>
/// <para><b><c>@editAs</c> is read by nobody.</b> §14: "<c>@editAs</c> has no print semantics and
/// is ignored." It is not parsed, so there is no member for a consumer to be tempted by, and FS-19
/// §1 restates that this module does not widen it.</para>
/// <para><b>Groups are one frame.</b> <c>xdr:grpSp</c> nests the same content elements this pass
/// dispatches on, and a picture inside a group is not separately anchored — the group's anchor is
/// the only one the markup states. So the content element is taken at the anchor's own child depth
/// and a group's members become <see cref="GroupMember"/>s <em>inside</em> its one frame, as deep
/// as the markup nests them (FS-19 §9.1).</para>
/// <para><b>The FIRST <c>a:blip</c> of a picture settles where its bytes come from</b>, which
/// is the rule the first <c>xdr:cNvPr</c> and the first <c>xdr:cNvSpPr</c> already take. It
/// used to be the first one that <em>resolved</em>: a dangling <c>@r:embed</c> left the frame
/// looking for another blip, so a picture whose own <c>xdr:blipFill</c> promised a part the
/// package does not hold was indistinguishable from one that promised nothing. That
/// distinction is FS-01 §2.1's to report (<b>W4106</b>), so it is the frame's own blip —
/// schema-first inside <c>xdr:pic</c> — that decides, and a second <c>a:blip</c> deeper in the
/// subtree (a picture fill on <c>xdr:spPr</c>) no longer overwrites it.</para>
/// <para><b>Document order is the output order</b>, which is the order the file paints in
/// (FS-19 §9.2) and the order FS-03 §12's layer 7 draws in. A frame whose anchor states nothing this
/// pass can resolve is still emitted: what it contributes to §4.2(e) is the layout module's
/// question, and dropping it here would make "the file anchors a frame" unanswerable.</para>
/// <para><b>Namespace-dispatched.</b> <c>xdr:</c> elements steer this walk; every <c>a:</c>
/// element inside a shape is <see cref="DrawingMlReader"/>'s, and the two this file still reads
/// itself — <c>a:graphicData</c> and <c>a:blip</c> — are the two that belong to a frame kind FS-19
/// does not model. The DrawingML a <em>chart</em> carries decides nothing here either: that is
/// FS-05's part to open, and <c>Rendlio.Charts.ChartParts</c> already opens it.</para>
/// </remarks>
public static class DrawingReader
{
    private const string RootElement = "wsDr";
    private const string TwoCellAnchorElement = "twoCellAnchor";
    private const string OneCellAnchorElement = "oneCellAnchor";
    private const string AbsoluteAnchorElement = "absoluteAnchor";
    private const string FromElement = "from";
    private const string ToElement = "to";
    private const string PosElement = "pos";
    private const string ExtElement = "ext";
    private const string OffsetElement = "off";
    private const string ColElement = "col";
    private const string ColOffsetElement = "colOff";
    private const string RowElement = "row";
    private const string RowOffsetElement = "rowOff";
    private const string NonVisualPropertiesElement = "cNvPr";
    private const string HyperlinkClickElement = "hlinkClick";
    private const string ShapeNonVisualPropertiesElement = "cNvSpPr";
    private const string ConnectorNonVisualPropertiesElement = "cNvCxnSpPr";
    private const string NonVisualShapePropertiesElement = "nvSpPr";
    private const string NonVisualConnectorPropertiesElement = "nvCxnSpPr";
    private const string NonVisualGroupPropertiesElement = "nvGrpSpPr";
    private const string TransformElement = "xfrm";
    private const string LineElement = "ln";
    private const string ShapePropertiesElement = "spPr";
    private const string GroupShapePropertiesElement = "grpSpPr";
    private const string StyleElement = "style";
    private const string TextBodyElement = "txBody";
    private const string TextTransformElement = "txXfrm";
    private const string DiagramRootElement = "drawing";
    private const string ShapeTreeElement = "spTree";
    private const string ClientDataElement = "clientData";
    private const string PrintsWithSheetAttribute = "fPrintsWithSheet";
    private const string StartConnectionElement = "stCxn";
    private const string EndConnectionElement = "endCxn";
    private const string PictureElement = "pic";
    private const string ShapeElement = "sp";
    private const string ConnectorElement = "cxnSp";
    private const string GroupShapeElement = "grpSp";
    private const string GraphicFrameElement = "graphicFrame";
    private const string ContentPartElement = "contentPart";
    private const string GraphicDataElement = "graphicData";
    private const string BlipElement = "blip";
    private const string PictureFillElement = "blipFill";
    private const string SourceRectangleElement = "srcRect";
    private const string TileElement = "tile";
    private const string ExtensionListElement = "extLst";
    private const string ExtensionElement = "ext";
    private const string NameAttribute = "name";
    private const string HiddenAttribute = "hidden";
    private const string TextBoxAttribute = "txBox";
    private const string UriAttribute = "uri";
    private const string XAttribute = "x";
    private const string YAttribute = "y";
    private const string CxAttribute = "cx";
    private const string CyAttribute = "cy";
    private const string EmbedAttribute = "embed";
    private const string LinkAttribute = "link";

    /// <summary>
    /// Reads the frames a sheet's drawing part anchors, resolving each frame's relationships
    /// against that part's own <c>.rels</c>.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 and W2010 land here.</param>
    /// <param name="sheetName">
    /// The name of the sheet this drawing hangs off, for the one message this reader raises that
    /// names a sheet rather than a part: FS-12 §5's <c>RENDLIO_MAX_IMAGES_PER_SHEET</c> breach
    /// (<b>W8105</b>), whose template reads "Sheet '{sheet}' has more than {max} images". A part
    /// name cannot stand in for it — one sheet reaches one drawing part, but the operator who has
    /// to raise the cap reads the sheet.
    /// </param>
    /// <param name="drawing">
    /// The drawing relationship as the graph recorded it — a sheet's <c>drawing/@r:id</c> resolved
    /// — or <see langword="null"/> when the sheet anchors none.
    /// </param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when the caller has none. It
    /// supplies three things FS-19 resolves at read time: the <c>a:schemeClr</c> slots (§4), the
    /// <c>a:fmtScheme</c> a style reference resolves into (§4, §5), and the <c>+mn-lt</c>/
    /// <c>+mj-lt</c> faces (§7.3). A workbook without one still parses — every reference resolves
    /// to nothing, and nothing throws.
    /// </param>
    /// <returns>
    /// The frames in document order, or an empty list when the sheet anchors no drawing, when the
    /// relationship is dangling or external, or when the part was malformed and skipped (W1005 —
    /// a drawing is <see cref="PartRequirement.Optional"/> in FS-01 §2.1's table).
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="drawing"/> is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part declares an encoding FS-01 §1.4 does not honour: W1004, <c>invalid-input</c>,
    /// exit 3. §1.4 states that arm unconditionally, so it is fatal for an optional part too.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// A limit was breached while reading (exit 4) — including FS-12 §11 item 1's per-sheet image
    /// cap, <b>W8105</b>.
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static IReadOnlyList<DrawingFrame> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string sheetName,
        GraphPart? drawing,
        ResolvedTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);

        return Frames(ReadAnchored(package, graph, governor, report, sheetName, drawing, theme, listed: null));
    }

    /// <summary>
    /// <see cref="Read"/>, with what each frame has to do with the sheet's legacy drawing: asked with the
    /// legacy shapes of what the sheet lists (<see cref="SheetObjects.Listed"/>).
    /// </summary>
    internal static IReadOnlyList<AnchoredFrame> ReadAnchored(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        string sheetName,
        GraphPart? drawing,
        ResolvedTheme? theme,
        IReadOnlySet<string>? listed)
    {
        if (drawing?.Part is not { } part)
        {
            return [];
        }

        // The frame's own relationships are the DRAWING part's, not the worksheet's: an r:id is
        // only meaningful beside the part that declared it, and a sheet and its drawing are free
        // to spell the same id for different targets.
        string source = part.Name;

        // The part this reader was handed, exactly as the other eight part readers in this
        // assembly locate their entries (MediaParts, StyleTableReader, ThemeReader, …): a W2010
        // raised below is about markup in THIS part, and XmlAttributes' own contract reserves a
        // null location for something genuinely workbook-level.
        var where = ReportLocation.ForObject(null, source);

        return PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.Optional,
            reader => ParseDrawing(
                reader,
                report,
                where,
                sheetName,
                governor,
                id => graph.Related(source, id)?.Part?.Name,
                theme,
                listed,
                id => DiagramParts.Read(package, graph, governor, report, sheetName, source, id, theme)))
            ?? [];
    }

    /// <summary>
    /// One forward pass over a drawing part.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned before the part's content, already hardened (FS-12 §4) and already
    /// resolving <c>mc:AlternateContent</c> (FS-01 §2.3).
    /// </param>
    /// <param name="report">The run accumulator, for the W2010 a malformed coordinate raises.</param>
    /// <param name="where">
    /// Where those W2010s point — the drawing part itself. Required rather than defaulted: every
    /// warning this reader can raise is about markup in one part, so a caller that could not name
    /// it would be publishing an entry FS-09 §6 sorts ahead of every located one.
    /// </param>
    /// <param name="governor">
    /// The run's governor. A checkpoint is taken on the anchor cadence, and a second on the
    /// <em>shape</em> cadence inside a group's subtree (FS-19 §12), so neither a part whose anchors
    /// are all one element nor a part that is one deeply nested group can run to the deadline
    /// without observing cancellation — the same reason <c>MergedCellsReader</c> gives for its own.
    /// </param>
    /// <param name="sheetName">The sheet this part hangs off — see <see cref="Read"/>.</param>
    /// <param name="resolve">
    /// Resolves an <c>r:id</c> declared by <em>this part</em> to the OPC part name it addresses,
    /// returning <see langword="null"/> for a dangling or external one.
    /// </param>
    /// <param name="theme">The workbook's theme, or null; see <see cref="Read"/>.</param>
    /// <param name="diagram">
    /// Reads the diagram whose data part an <c>r:id</c> of <em>this part</em> names, returning
    /// <see langword="null"/> where the file brings no finished drawing of it; or
    /// <see langword="null"/>, and then no diagram is read.
    /// </param>
    /// <returns>The frames, in document order; none when the part's root is not <c>xdr:wsDr</c>.</returns>
    /// <exception cref="ArgumentNullException">
    /// Any argument other than <paramref name="theme"/> and <paramref name="diagram"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="sheetName"/> is empty.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    /// <exception cref="ResourceLimitException">
    /// A limit was breached while reading (exit 4): the run's deadline or memory cap at a
    /// checkpoint, or FS-12 §11 item 1's per-sheet image cap (<b>W8105</b>).
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static IReadOnlyList<DrawingFrame> Parse(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        string sheetName,
        ResourceGovernor governor,
        Func<string, string?> resolve,
        ResolvedTheme? theme = null,
        Func<string, DiagramContent?>? diagram = null) =>
        Frames(ParseDrawing(reader, report, where, sheetName, governor, resolve, theme, listed: null, diagram) ?? []);

    private static List<DrawingFrame> Frames(IReadOnlyList<AnchoredFrame> anchored) =>
        [.. anchored.Select(static one => one.Frame)];

    /// <summary>
    /// <see cref="Parse"/> with the stand-ins, and with <see langword="null"/> for a part that is no drawing
    /// at all.
    /// </summary>
    private static List<AnchoredFrame>? ParseDrawing(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        string sheetName,
        ResourceGovernor governor,
        Func<string, string?> resolve,
        ResolvedTheme? theme,
        IReadOnlySet<string>? listed,
        Func<string, DiagramContent?>? diagram)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(resolve);

        // FS-12 §6 names no cadence for a drawing part, so the entry cadence is stated here for
        // the reason MergedCellsReader states it: an anchor is an entry of exactly that kind. The
        // SHAPE counter beside it is FS-19 §12's addition, on the same cadence and for the same
        // reason one level down — a cadence inside an existing budget, not a budget.
        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        var tally = new Tally(governor, sheetName);
        var drawingMl = new DrawingMlReader(report, where, theme, resolve);

        List<AnchoredFrame> frames = [];
        int rootDepth = -1;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (rootDepth < 0)
            {
                // The document element, stepped INTO rather than over — its children are the
                // anchors. A part whose root is another one anchors nothing.
                if (!IsDrawing(reader) || !string.Equals(reader.LocalName, RootElement, StringComparison.Ordinal))
                {
                    return null;
                }

                rootDepth = reader.Depth;
                continue;
            }

            // Only a DIRECT child of xdr:wsDr is an anchor. Stepping over an unknown element and
            // then reading its children would let a file place an anchor one level inside a wrapper
            // and have it read as the part's own — the rule FS-01 OPEN-23 (f) settles for the
            // worksheet pass, and §2.3's "ignoring unknown elements" is not satisfied by anything
            // weaker. So everything that is not one of the three anchors is consumed whole, which
            // also means an anchor's own subtree is never re-entered by this loop.
            DrawingAnchorKind kind;
            if (reader.Depth == rootDepth + 1 && IsDrawing(reader))
            {
                switch (reader.LocalName)
                {
                    case TwoCellAnchorElement:
                        kind = DrawingAnchorKind.TwoCell;
                        break;

                    case OneCellAnchorElement:
                        kind = DrawingAnchorKind.OneCell;
                        break;

                    case AbsoluteAnchorElement:
                        kind = DrawingAnchorKind.Absolute;
                        break;

                    default:
                        XmlSubtree.Skip(reader);
                        continue;
                }
            }
            else
            {
                XmlSubtree.Skip(reader);
                continue;
            }

            checkpoints.Advance();
            var legacy = new LegacyLink(listed);
            DrawingFrame frame = ReadAnchor(reader, kind, report, where, resolve, drawingMl, theme, tally, diagram, legacy);
            frames.Add(new AnchoredFrame(frame, legacy.StandsFor, legacy.Twin, legacy.Members));
        }

        return frames;
    }

    /// <summary>
    /// One forward pass over a diagram's finished drawing (<c>xl/diagrams/drawingN.xml</c>): the shapes its
    /// <c>dsp:spTree</c> holds, which are markup of the kind an <c>xdr:grpSp</c> holds (FS-19 §9.4).
    /// </summary>
    /// <param name="reader">A reader positioned before the part's content, as <see cref="Parse"/> takes one.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="where">The diagram's part.</param>
    /// <param name="sheetName">The sheet the diagram stands on.</param>
    /// <param name="governor">The run's governor; a checkpoint is taken per shape.</param>
    /// <param name="resolve">Resolves an <c>r:id</c> declared by this part.</param>
    /// <param name="theme">The workbook's theme, or null.</param>
    /// <returns>The shapes in document order; empty for a part with another root or without a tree.</returns>
    internal static IReadOnlyList<GroupMember> ParseDiagram(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        string sheetName,
        ResourceGovernor governor,
        Func<string, string?> resolve,
        ResolvedTheme? theme)
    {
        var tally = new Tally(governor, sheetName);
        var drawingMl = new DrawingMlReader(report, where, theme, resolve);
        IReadOnlyList<GroupMember>? members = null;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!IsDrawing(reader) || !string.Equals(reader.LocalName, DiagramRootElement, StringComparison.Ordinal))
            {
                XmlSubtree.Skip(reader);
                continue;
            }

            XmlSubtree.Children(reader, () =>
            {
                if (members is not null
                    || !IsDrawing(reader)
                    || !string.Equals(reader.LocalName, ShapeTreeElement, StringComparison.Ordinal))
                {
                    return false;
                }

                // A tree and a group are one type in the schema.
                GroupMember tree = ReadGroup(reader, report, where, resolve, drawingMl, theme, tally, diagram: null, new LegacyLink(listed: null));
                members = tree.Content is GroupContent group ? group.Members : [];
                return true;
            });
        }

        return members ?? [];
    }

    /// <summary>
    /// Reads one anchor element whole, leaving the reader on its end tag.
    /// </summary>
    /// <remarks>
    /// The children are matched at the anchor's own child depth. <c>xdr:from</c>, <c>xdr:to</c>,
    /// <c>xdr:pos</c> and <c>xdr:ext</c> are read there; the first child that is a content element
    /// decides the frame's kind, and that child's subtree is then walked for the frame's own
    /// <c>xdr:cNvPr</c>, <c>a:graphicData</c> and <c>a:blip</c>. Reading those at depth is what
    /// makes a group one frame rather than several: <c>xdr:grpSp</c> is the content element, and
    /// the first <c>xdr:cNvPr</c> inside it is the group's own.
    /// </remarks>
    private static DrawingFrame ReadAnchor(
        XmlReader reader,
        DrawingAnchorKind kind,
        ReportBuilder report,
        ReportLocation where,
        Func<string, string?> resolve,
        DrawingMlReader drawingMl,
        ResolvedTheme? theme,
        Tally tally,
        Func<string, DiagramContent?>? diagram,
        LegacyLink legacy)
    {
        DrawingAnchorCell? from = null;
        DrawingAnchorCell? to = null;
        EmuVector? position = null;
        EmuVector? extent = null;
        DrawingFrameKind frame = DrawingFrameKind.Unknown;
        GraphicFrameContent graphic = GraphicFrameContent.None;
        string? name = null;
        bool hidden = false;
        bool linked = false;
        string? chartPart = null;
        string? imagePart = null;
        PictureSource source = PictureSource.None;
        DrawingContent? content = null;
        bool printsWithSheet = true;
        PictureTransform? transform = null;
        PictureCrop? crop = null;
        bool tiled = false;
        PictureConstructs? constructs = null;
        PictureSource svgSource = PictureSource.None;
        string? svgPart = null;
        string? slicerName = null;

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
                {
                    continue;
                }

                if (IsDrawing(reader))
                {
                    switch (reader.LocalName)
                    {
                        case FromElement:
                            from = ReadDrawingAnchorCell(reader, FromElement, report, where);
                            continue;

                        case ToElement:
                            to = ReadDrawingAnchorCell(reader, ToElement, report, where);
                            continue;

                        case PosElement:
                            position = new EmuVector(
                                Coordinate(reader, XAttribute, "pos/@x", report, where),
                                Coordinate(reader, YAttribute, "pos/@y", report, where));
                            break;

                        case ExtElement:
                            extent = new EmuVector(
                                Coordinate(reader, CxAttribute, "ext/@cx", report, where),
                                Coordinate(reader, CyAttribute, "ext/@cy", report, where));
                            break;

                        case ClientDataElement:
                            // FS-19 §10.2's first row. The schema's default is true, so an absent
                            // attribute and an absent element both leave the frame printing.
                            printsWithSheet = XmlAttributes.ReadBoolean(
                                reader.GetAttribute(PrintsWithSheetAttribute),
                                "clientData/@fPrintsWithSheet",
                                report,
                                where,
                                fallback: true);
                            break;

                        case PictureElement:
                        case ShapeElement:
                        case ConnectorElement:
                        case GroupShapeElement:
                        case GraphicFrameElement:
                        case ContentPartElement:
                            // The first content element wins. §20.5.2's anchor types admit exactly
                            // one, so a second is markup the schema does not allow and the frame is
                            // already described by the one that arrived.
                            if (frame == DrawingFrameKind.Unknown)
                            {
                                frame = Content(reader.LocalName);

                                FrameContent read = ReadFrameContent(
                                    reader,
                                    frame,
                                    report,
                                    where,
                                    resolve,
                                    drawingMl,
                                    theme,
                                    tally,
                                    legacy,
                                    anchored: true,
                                    diagram);

                                // FS-03 §14's table splits `xdr:sp` on `cNvSpPr/@txBox` and on
                                // nothing else, and FS-19 §1 restates it. The split is settled
                                // inside the walk, where the attribute is read, and arrives here on
                                // the member's own kind.
                                GroupMember member = read.Member;
                                frame = member.Kind;
                                graphic = member.Graphic;
                                name = member.Name;
                                hidden = member.Hidden;
                                linked = member.Linked;
                                chartPart = member.ChartPartName;
                                imagePart = member.ImagePartName;
                                source = member.Source;
                                content = member.Content;
                                transform = read.Transform;
                                crop = read.Crop;
                                tiled = read.Tiled;
                                constructs = read.Constructs;
                                svgSource = read.SvgSource;
                                svgPart = read.SvgPartName;
                                slicerName = read.SlicerName;
                                continue;
                            }

                            break;

                        default:
                            break;
                    }
                }

                XmlSubtree.Skip(reader);
            }
        }

        return new DrawingFrame(
            frame,
            graphic,
            new DrawingAnchor(kind, from, to, position, extent),
            name,
            hidden,
            chartPart,
            imagePart,
            source,
            content,
            printsWithSheet,
            transform,
            crop,
            tiled,
            constructs,
            svgSource,
            svgPart)
        {
            Linked = linked,
            SlicerName = slicerName,
        };
    }

    /// <summary>
    /// Reads one content element whole — a frame's or a group member's, which are the same markup
    /// at different depths — leaving the reader on its end tag.
    /// </summary>
    /// <remarks>
    /// The three kinds FS-19 models get a walk of their own; a picture, a graphic frame and a
    /// content part take <see cref="ReadOpaqueContent"/>, which reads the identity and the two
    /// relationships and consumes the rest. A top-level frame lifts the result onto its own
    /// members, which is why <see cref="GroupMember"/> is what the walk produces at both depths: the
    /// record holds exactly the facts that do not depend on having an anchor. An anchored picture's
    /// facts of FS-03 §14.1 stand beside it, and a grouped one's are its content — see
    /// <see cref="FrameContent"/>.
    /// </remarks>
    private static FrameContent ReadFrameContent(
        XmlReader reader,
        DrawingFrameKind frame,
        ReportBuilder report,
        ReportLocation where,
        Func<string, string?> resolve,
        DrawingMlReader drawingMl,
        ResolvedTheme? theme,
        Tally tally,
        LegacyLink legacy,
        bool anchored,
        Func<string, DiagramContent?>? diagram)
    {
        // FS-19 §12: one checkpoint per SHAPE, taken as the shape is entered, so a part that is one
        // deeply nested group still observes cancellation on the way down.
        tally.Element(frame);

        if (frame == DrawingFrameKind.Shape
            && reader is AlternateContentReader { Declined: { } graphic }
            && NoticeOnly(graphic.Uri))
        {
            // Excel prints the graphic and never the notice, so the frame is the graphic's (FS-03 §14).
            XmlSubtree.Skip(reader);
            return new FrameContent(new GroupMember(
                DrawingFrameKind.GraphicFrame, Graphic(graphic.Uri), graphic.Name, graphic.Hidden, null, null, null, PictureSource.None))
            {
                SlicerName = graphic.Shows,
            };
        }

        return frame switch
        {
            DrawingFrameKind.Shape => new FrameContent(ReadShape(reader, report, where, drawingMl, theme, legacy)),
            DrawingFrameKind.Connector => new FrameContent(ReadConnector(reader, report, where, drawingMl, theme)),
            DrawingFrameKind.GroupShape =>
                new FrameContent(ReadGroup(reader, report, where, resolve, drawingMl, theme, tally, diagram, legacy)),
            _ => ReadOpaqueContent(reader, frame, report, where, resolve, drawingMl, legacy, anchored, diagram),
        };
    }

    /// <summary>Reads one <c>xdr:sp</c> (FS-19 §2–§7), leaving the reader on its end tag.</summary>
    private static GroupMember ReadShape(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        DrawingMlReader drawingMl,
        ResolvedTheme? theme,
        LegacyLink legacy)
    {
        string? name = null;
        bool hidden = false;
        bool linked = false;
        bool textBox = false;
        ShapeGeometry? geometry = null;
        ShapeTransform? transform = null;
        ShapeFill? fill = null;
        ShapeLine? line = null;
        ShapeEffects effects = ShapeEffects.None;
        StyleMatrixReferences? style = null;
        TextBody? text = null;
        string? textLink = reader.GetAttribute("textlink");
        ShapeTransform? textTransform = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawing(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case NonVisualShapePropertiesElement:
                    (name, hidden, linked, textBox, _, _) = ReadNonVisual(reader, report, where, drawingMl, legacy);
                    return true;

                case ShapePropertiesElement:
                    (geometry, transform, fill, line, effects) =
                        ReadShapeProperties(reader, drawingMl);
                    return true;

                case StyleElement:
                    style ??= drawingMl.ReadStyleReferences(reader);
                    return true;

                case TextBodyElement:
                    text ??= drawingMl.ReadTextBody(reader);
                    return true;

                case TextTransformElement:
                    textTransform ??= drawingMl.ReadTransform(reader);
                    return true;

                default:
                    return false;
            }
        });

        (fill, line, effects) = ApplyStyleMatrix(fill, line, effects, style, theme);

        return new GroupMember(
            textBox ? DrawingFrameKind.TextBox : DrawingFrameKind.Shape,
            GraphicFrameContent.None,
            name,
            hidden,
            new ShapeContent(geometry, transform, fill, line, effects, style, drawingMl.WithFace(text, style?.Font))
            {
                TextLink = string.IsNullOrWhiteSpace(textLink) ? null : textLink,
                TextTransform = textTransform,
            },
            null,
            null,
            PictureSource.None)
        {
            Linked = linked,
        };
    }

    /// <summary>Reads one <c>xdr:cxnSp</c> (FS-19 §8), leaving the reader on its end tag.</summary>
    private static GroupMember ReadConnector(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        DrawingMlReader drawingMl,
        ResolvedTheme? theme)
    {
        string? name = null;
        bool hidden = false;
        bool linked = false;
        ShapeConnection? start = null;
        ShapeConnection? end = null;
        ShapeGeometry? geometry = null;
        ShapeTransform? transform = null;
        ShapeFill? fill = null;
        ShapeLine? line = null;
        ShapeEffects effects = ShapeEffects.None;
        StyleMatrixReferences? style = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawing(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case NonVisualConnectorPropertiesElement:
                    (name, hidden, linked, _, start, end) = ReadNonVisual(reader, report, where, drawingMl);
                    return true;

                case ShapePropertiesElement:
                    (geometry, transform, fill, line, effects) =
                        ReadShapeProperties(reader, drawingMl);
                    return true;

                case StyleElement:
                    style ??= drawingMl.ReadStyleReferences(reader);
                    return true;

                default:
                    return false;
            }
        });

        (fill, line, effects) = ApplyStyleMatrix(fill, line, effects, style, theme);

        return new GroupMember(
            DrawingFrameKind.Connector,
            GraphicFrameContent.None,
            name,
            hidden,
            new ConnectorContent(geometry, transform, fill, line, effects, style, start, end),
            null,
            null,
            PictureSource.None)
        {
            Linked = linked,
        };
    }

    /// <summary>Reads one <c>xdr:grpSp</c> (FS-19 §9), leaving the reader on its end tag.</summary>
    /// <remarks>
    /// The recursion is here and nowhere else: a member is read by
    /// <see cref="ReadFrameContent"/>, which reaches this method again for a nested group. The
    /// per-shape checkpoint is taken on the way in, so the depth a file can reach is FS-12 §4's
    /// element-depth cap rather than this loop's patience.
    /// </remarks>
    private static GroupMember ReadGroup(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation where,
        Func<string, string?> resolve,
        DrawingMlReader drawingMl,
        ResolvedTheme? theme,
        Tally tally,
        Func<string, DiagramContent?>? diagram,
        LegacyLink group)
    {
        string? name = null;
        bool hidden = false;
        bool linked = false;
        ShapeTransform? transform = null;
        ShapeFill? fill = null;
        ShapeEffects effects = ShapeEffects.None;
        List<GroupMember> members = [];

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawing(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case NonVisualGroupPropertiesElement:
                    (name, hidden, linked, _, _, _) = ReadNonVisual(reader, report, where, drawingMl);
                    return true;

                case GroupShapePropertiesElement:
                    (_, transform, fill, _, effects) = ReadShapeProperties(reader, drawingMl);
                    return true;

                case PictureElement:
                case ShapeElement:
                case ConnectorElement:
                case GroupShapeElement:
                case GraphicFrameElement:
                case ContentPartElement:
                    var legacy = new LegacyLink(group.Listed, group.Members);
                    GroupMember member = ReadFrameContent(
                        reader,
                        Content(reader.LocalName),
                        report,
                        where,
                        resolve,
                        drawingMl,
                        theme,
                        tally,
                        legacy,
                        anchored: false,
                        diagram).Member;

                    if ((legacy.StandsFor ?? legacy.Twin) is not null)
                    {
                        group.Members.Add(member, legacy);
                    }

                    members.Add(member);
                    return true;

                default:
                    return false;
            }
        });

        return new GroupMember(
            DrawingFrameKind.GroupShape,
            GraphicFrameContent.None,
            name,
            hidden,
            new GroupContent(transform, fill, effects, members),
            null,
            null,
            PictureSource.None)
        {
            Linked = linked,
        };
    }

    /// <summary>
    /// The identity a frame of any kind carries, read off its non-visual properties block —
    /// <c>xdr:nvSpPr</c>, <c>xdr:nvCxnSpPr</c>, <c>xdr:nvGrpSpPr</c> and the two picture-shaped
    /// ones — leaving the reader on that block's end tag.
    /// </summary>
    /// <remarks>
    /// Read at the block's own depth rather than by name anywhere in the subtree, which is what
    /// keeps a group's first member from overwriting the group's name: the member's own
    /// <c>xdr:cNvPr</c> is inside the member's own <c>xdr:nvSpPr</c>, two levels further down, and
    /// this walk never reaches it.
    /// </remarks>
    private static (
        string? Name,
        bool Hidden,
        bool Linked,
        bool TextBox,
        ShapeConnection? Start,
        ShapeConnection? End)
        ReadNonVisual(
            XmlReader reader,
            ReportBuilder report,
            ReportLocation where,
            DrawingMlReader drawingMl,
            LegacyLink? legacy = null)
    {
        string? name = null;
        bool hidden = false;
        bool linked = false;
        bool textBox = false;
        ShapeConnection? start = null;
        ShapeConnection? end = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawing(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case NonVisualPropertiesElement:
                    name ??= reader.GetAttribute(NameAttribute);
                    legacy?.ReadId(reader);
                    hidden = XmlAttributes.ReadBoolean(
                        reader.GetAttribute(HiddenAttribute),
                        "cNvPr/@hidden",
                        report,
                        where);
                    XmlSubtree.Children(reader, () =>
                    {
                        linked |= IsLink(reader);
                        return legacy?.ReadStandIn(reader) ?? false;
                    });
                    return true;

                case ShapeNonVisualPropertiesElement:
                    textBox = XmlAttributes.ReadBoolean(
                        reader.GetAttribute(TextBoxAttribute),
                        "cNvSpPr/@txBox",
                        report,
                        where);
                    return false;

                case ConnectorNonVisualPropertiesElement:
                    (start, end) = ReadConnections(reader, drawingMl);
                    return true;

                default:
                    return false;
            }
        });

        return (name, hidden, linked, textBox, start, end);
    }

    /// <summary>
    /// Whether the element makes its frame a link (FS-03 §15.3): an <c>a:hlinkClick</c> that names a
    /// relationship. One with an empty <c>@r:id</c> names no target.
    /// </summary>
    private static bool IsLink(XmlReader reader) =>
        IsDrawingMl(reader)
        && string.Equals(reader.LocalName, HyperlinkClickElement, StringComparison.Ordinal)
        && reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships) is { Length: > 0 };

    /// <summary>Reads an <c>xdr:cNvCxnSpPr</c>'s two attachment elements (FS-19 §8).</summary>
    private static (ShapeConnection? Start, ShapeConnection? End) ReadConnections(
        XmlReader reader,
        DrawingMlReader drawingMl)
    {
        ShapeConnection? start = null;
        ShapeConnection? end = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case StartConnectionElement:
                    start ??= drawingMl.ReadConnection(reader, StartConnectionElement);
                    return false;

                case EndConnectionElement:
                    end ??= drawingMl.ReadConnection(reader, EndConnectionElement);
                    return false;

                default:
                    return false;
            }
        });

        return (start, end);
    }

    /// <summary>
    /// Reads one <c>xdr:spPr</c> or <c>xdr:grpSpPr</c>, leaving the reader on its end tag
    /// (FS-19 §2–§6).
    /// </summary>
    /// <remarks>
    /// One walk for both, because <c>CT_ShapeProperties</c> and <c>CT_GroupShapeProperties</c>
    /// differ only in which children they admit — a group states no geometry and no <c>a:ln</c>, so
    /// those two arrive null from a group's block without the walk needing to know which it is in.
    /// </remarks>
    private static (
        ShapeGeometry? Geometry,
        ShapeTransform? Transform,
        ShapeFill? Fill,
        ShapeLine? Line,
        ShapeEffects Effects)
        ReadShapeProperties(XmlReader reader, DrawingMlReader drawingMl)
    {
        ShapeGeometry? geometry = null;
        ShapeTransform? transform = null;
        ShapeFill? fill = null;
        ShapeLine? line = null;
        ShapeEffects effects = ShapeEffects.None;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            string element = reader.LocalName;

            if (DrawingMlReader.IsFill(element))
            {
                fill ??= drawingMl.ReadFill(reader);
                return true;
            }

            if (DrawingMlReader.IsGeometry(element))
            {
                geometry ??= drawingMl.ReadGeometry(reader);
                return true;
            }

            if (string.Equals(element, TransformElement, StringComparison.Ordinal))
            {
                transform ??= drawingMl.ReadTransform(reader);
                return true;
            }

            if (string.Equals(element, LineElement, StringComparison.Ordinal))
            {
                line ??= drawingMl.ReadLine(reader);
                return true;
            }

            bool consumed;
            (effects, consumed) = DrawingMlReader.Effects(reader, effects);
            return consumed;
        });

        return (geometry, transform, fill, line, effects);
    }

    /// <summary>
    /// FS-19 §4's and §5's last rows: a frame that states no fill, or no <c>a:ln</c>, takes the one
    /// its <c>xdr:style</c> reference resolves to, with <c>phClr</c> substituted.
    /// </summary>
    /// <remarks>
    /// <para><b>A fill is taken whole and a line piece by piece.</b> A shape that states a fill of its
    /// own keeps nothing of the style's, while an <c>a:ln</c> inherits every attribute and element it
    /// leaves out, its colour among them (<see cref="DrawingMlReader.InheritLine"/>).</para>
    /// <para><b>Effects are the union</b>, because §6 counts an <c>a:effectLst</c> on the shape and
    /// an <c>effectRef</c> resolving to a non-empty entry as the same one deviation: a frame with
    /// both loses its effects once.</para>
    /// </remarks>
    private static (ShapeFill? Fill, ShapeLine? Line, ShapeEffects Effects) ApplyStyleMatrix(
        ShapeFill? fill,
        ShapeLine? line,
        ShapeEffects effects,
        StyleMatrixReferences? style,
        ResolvedTheme? theme)
    {
        if (style is null)
        {
            return (fill, line, effects);
        }

        FormatScheme? scheme = theme?.FormatScheme;
        ShapeEffects referenced = DrawingMlReader.ResolveEffects(style.Effect, scheme);

        return (
            fill ?? DrawingMlReader.ResolveFill(style.Fill, scheme),
            DrawingMlReader.InheritLine(line, DrawingMlReader.ResolveLine(style.Line, scheme)),
            new ShapeEffects(
                effects.HasEffectList || referenced.HasEffectList,
                effects.HasScene3D || referenced.HasScene3D,
                effects.HasShape3D || referenced.HasShape3D));
    }

    /// <summary>
    /// Walks a content element FS-19 does not model — a picture, a graphic frame, a content part —
    /// for the identity and the two relationships a frame carries, leaving the reader on its end
    /// tag.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A flat walk over the whole subtree, which is what it was before RE-1162 phase 2 and is still
    /// right for these three: none of them nests another content element, so there is no deeper
    /// <c>xdr:cNvPr</c> to be confused by, and what the walk is looking for — an
    /// <c>a:graphicData</c>, an <c>a:blip</c> — sits at a depth the schema does not fix.
    /// </para>
    /// <para>
    /// <b>An anchored picture's FS-03 §14.1 facts are read at the depth the schema does fix</b>, by
    /// <see cref="PictureFacts"/>: <c>CT_Picture</c> puts <c>xdr:blipFill</c> and <c>xdr:spPr</c>
    /// directly under the <c>xdr:pic</c>, and their own children directly under those, so each is
    /// taken only at its own position and an element of the same name anywhere deeper (an
    /// <c>a:xfrm</c> inside an extension, say) is not mistaken for the picture's.
    /// A grouped picture's are the same facts at the same depths, and one more: its <c>a:off</c>,
    /// because the group's child space is where its box is written (FS-19 §9.1).
    /// </para>
    /// </remarks>
    private static FrameContent ReadOpaqueContent(
        XmlReader reader,
        DrawingFrameKind frame,
        ReportBuilder report,
        ReportLocation where,
        Func<string, string?> resolve,
        DrawingMlReader drawingMl,
        LegacyLink legacy,
        bool anchored,
        Func<string, DiagramContent?>? diagram)
    {
        DiagramContent? drawn = null;
        GraphicFrameContent graphic = frame == DrawingFrameKind.GraphicFrame
            ? GraphicFrameContent.Other
            : GraphicFrameContent.None;
        string? name = null;
        bool hidden = false;
        string? chart = null;
        string? image = null;
        PictureSource source = PictureSource.None;
        bool linked = false;
        int? properties = null;
        ShapeTransform? box = null;
        string? slicer = null;

        PictureFacts? facts = frame == DrawingFrameKind.Picture
            ? new PictureFacts(reader.Depth, drawingMl, places: !anchored)
            : null;
        SvgBlip? svg = frame == DrawingFrameKind.Picture
            ? new SvgBlip(resolve)
            : null;

        if (reader.IsEmptyElement)
        {
            return Read();
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            facts?.Visit(reader);
            legacy.VisitPicture(reader);

            // Before the DrawingML filter below: asvg:svgBlip is in Office's own SVG namespace, not
            // in DrawingML's, and the filter would drop it on the floor.
            svg?.Visit(reader);

            if (properties is null
                && IsDrawing(reader)
                && string.Equals(reader.LocalName, NonVisualPropertiesElement, StringComparison.Ordinal))
            {
                // The FIRST one, which is this frame's own.
                properties = reader.Depth;
                name = reader.GetAttribute(NameAttribute);
                hidden = XmlAttributes.ReadBoolean(
                    reader.GetAttribute(HiddenAttribute),
                    "cNvPr/@hidden",
                    report,
                    where);
                continue;
            }

            if (graphic != GraphicFrameContent.None
                && box is null
                && IsDrawing(reader)
                && string.Equals(reader.LocalName, TransformElement, StringComparison.Ordinal))
            {
                // xdr:xfrm: a graphic frame states its box in the drawing's own namespace.
                box = drawingMl.ReadTransform(reader);
                continue;
            }

            if (!IsDrawingMl(reader))
            {
                slicer ??= graphic is GraphicFrameContent.Slicer or GraphicFrameContent.Timeline
                    ? DeclinedGraphic.NameOfSlicer(reader)
                    : null;
                continue;
            }

            linked |= reader.Depth == properties + 1 && IsLink(reader);

            if (graphic != GraphicFrameContent.None
                && string.Equals(reader.LocalName, GraphicDataElement, StringComparison.Ordinal))
            {
                graphic = Graphic(reader.GetAttribute(UriAttribute));
                switch (graphic)
                {
                    case GraphicFrameContent.Chart:
                        chart = Relationship(reader, "id") is { } part ? resolve(part) : null;
                        break;

                    case GraphicFrameContent.SmartArt when diagram is not null:
                        // dgm:relIds/@r:dm names the diagram's data, which names its finished drawing.
                        drawn = Relationship(reader, "dm") is { } data ? diagram(data) : null;
                        break;

                    default:
                        break;
                }

                continue;
            }

            if (source == PictureSource.None
                && frame == DrawingFrameKind.Picture
                && string.Equals(reader.LocalName, BlipElement, StringComparison.Ordinal))
            {
                // a:blip's two relationship attributes, read in the order FS-01 §2.1 reaches them:
                // @r:embed addresses a part inside the package, @r:link a file outside it. FS-01
                // §2.1 reaches xl/media/* through the drawing's own relationships, so a link
                // resolves to nothing here and the part name stays null rather than being invented
                // — but WHY it is null is now carried, because §2.1 owes each of the three nulls a
                // different sentence. The schema admits both attributes on one a:blip and no FS
                // section says which wins; @r:embed first is this engine's reading, and FS-01
                // OPEN-43 records it.
                string? embed = reader.GetAttribute(
                    EmbedAttribute,
                    OoxmlNamespaces.OfficeDocumentRelationships);

                if (embed is not null)
                {
                    image = resolve(embed);
                    source = image is null ? PictureSource.Dangling : PictureSource.Embedded;
                }
                else if (reader.GetAttribute(LinkAttribute, OoxmlNamespaces.OfficeDocumentRelationships)
                    is not null)
                {
                    source = PictureSource.Linked;
                }

                // The same blip is the one whose extension list FS-01 §2.1.1's SVG alternative
                // sits in, so it is entered here and nowhere else.
                svg?.Enter(reader);
            }
        }

        return Read();

        // An anchored picture's facts travel beside its member and onto the frame; a grouped one's
        // member has no frame, so they are its content.
        FrameContent Read()
        {
            PictureContent? grouped = anchored || facts is null
                ? null
                : new PictureContent(
                    facts.Transform,
                    facts.Crop,
                    facts.Tiled,
                    facts.Constructs,
                    svg?.Source ?? PictureSource.None,
                    svg?.PartName);

            return new FrameContent(
                new GroupMember(frame, graphic, name, hidden, grouped ?? (DrawingContent?)drawn, chart, image, source)
                {
                    Transform = box,
                    Linked = linked,
                },
                facts?.Transform,
                facts?.Crop,
                facts?.Tiled ?? false,
                facts?.Constructs,
                svg?.Source ?? PictureSource.None,
                svg?.PartName)
            {
                SlicerName = slicer,
            };
        }
    }

    /// <summary>
    /// What one content element's walk produced: the member every frame kind carries, and the facts
    /// FS-03 §14.1 states for a picture's own content element.
    /// </summary>
    /// <param name="Member">The identity, the relationships and FS-19's content record.</param>
    /// <param name="Transform">A picture's <c>a:xfrm</c> turn and mirrors, or null.</param>
    /// <param name="Crop">A picture's <c>a:srcRect</c>, or null.</param>
    /// <param name="Tiled">Whether a picture's fill states <c>a:tile</c>.</param>
    /// <param name="Constructs">Every other construct a picture carries, or null.</param>
    /// <param name="SvgSource">How a picture's <c>asvg:svgBlip</c> reaches its part.</param>
    /// <param name="SvgPartName">The SVG part a picture's <c>asvg:svgBlip</c> resolves to, or null.</param>
    /// <remarks>
    /// The facts are lifted onto <see cref="DrawingFrame"/> for an anchored picture. A grouped one has
    /// no frame of its own and carries them in its member's <see cref="PictureContent"/>.
    /// </remarks>
    private sealed record FrameContent(
        GroupMember Member,
        PictureTransform? Transform = null,
        PictureCrop? Crop = null,
        bool Tiled = false,
        PictureConstructs? Constructs = null,
        PictureSource SvgSource = PictureSource.None,
        string? SvgPartName = null)
    {
        /// <summary><see cref="DrawingFrame.SlicerName"/>.</summary>
        public string? SlicerName { get; init; }
    }

    /// <summary>
    /// FS-01 §2.1.1's file shape, read off one anchored picture's own <c>a:blip</c> as the flat walk
    /// passes it: <c>a:blip/a:extLst/a:ext[@uri='{96DAC541-7B7A-43D3-8B79-37D633B846F1}']/asvg:svgBlip</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>On that path and on no other.</b> The blip is the one <see cref="ReadOpaqueContent"/>
    /// already took the picture's bytes from — the frame's own, schema-first — and each step below it
    /// is matched at its own depth, so an <c>asvg:svgBlip</c> in an extension list of some other
    /// element, or in an <c>a:ext</c> that names a different <c>@uri</c>, is not this picture's SVG.
    /// The <c>@uri</c> is what an extension list keys its entries by, and FS-01 §2.1.1 names it; a
    /// consumer that does not recognise an extension's URI ignores the extension, so a mismatched one
    /// leaves the picture what its blip alone makes it.
    /// </para>
    /// <para>
    /// <b>The two relationship attributes read the way <c>a:blip</c>'s are</b>, and land on the same
    /// <see cref="PictureSource"/> vocabulary: <c>@r:embed</c> first, resolved through the drawing
    /// part's relationships to a part the package holds (<see cref="PictureSource.Embedded"/>) or to
    /// nothing (<see cref="PictureSource.Dangling"/>); <c>@r:link</c> only when there is no
    /// <c>@r:embed</c> (<see cref="PictureSource.Linked"/>). The first <c>asvg:svgBlip</c> wins, as
    /// the first <c>a:blip</c> does.
    /// </para>
    /// </remarks>
    private sealed class SvgBlip(Func<string, string?> resolve)
    {
        /// <summary>The <c>a:ext/@uri</c> Office files its SVG alternative under (FS-01 §2.1.1).</summary>
        private const string ExtensionUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";

        private const string SvgBlipElement = "svgBlip";

        /// <summary>The blip's depth while the walk is inside it; -1 before it and after it.</summary>
        private int _blipDepth = -1;

        private bool _entered;
        private bool _inExtensionList;
        private bool _inSvgExtension;

        internal PictureSource Source { get; private set; }

        internal string? PartName { get; private set; }

        /// <summary>The walk reached the picture's own <c>a:blip</c>; only the first one is entered.</summary>
        internal void Enter(XmlReader reader)
        {
            if (_entered)
            {
                return;
            }

            _entered = true;
            if (!reader.IsEmptyElement)
            {
                _blipDepth = reader.Depth;
            }
        }

        /// <summary>One element of the picture's subtree, in document order.</summary>
        internal void Visit(XmlReader reader)
        {
            if (_blipDepth < 0)
            {
                return;
            }

            int level = reader.Depth - _blipDepth;
            if (level <= 0)
            {
                // An element at the blip's own depth or above it: the blip has closed.
                _blipDepth = -1;
                return;
            }

            switch (level)
            {
                case 1:
                    _inExtensionList = IsDrawingMl(reader)
                        && string.Equals(reader.LocalName, ExtensionListElement, StringComparison.Ordinal);
                    _inSvgExtension = false;
                    break;

                case 2:
                    _inSvgExtension = _inExtensionList
                        && IsDrawingMl(reader)
                        && string.Equals(reader.LocalName, ExtensionElement, StringComparison.Ordinal)
                        && string.Equals(reader.GetAttribute(UriAttribute), ExtensionUri, StringComparison.Ordinal);
                    break;

                case 3 when _inSvgExtension
                    && Source == PictureSource.None
                    && string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMlSvg, StringComparison.Ordinal)
                    && string.Equals(reader.LocalName, SvgBlipElement, StringComparison.Ordinal):
                    Read(reader);
                    break;

                default:
                    break;
            }
        }

        private void Read(XmlReader reader)
        {
            string? embed = reader.GetAttribute(EmbedAttribute, OoxmlNamespaces.OfficeDocumentRelationships);
            if (embed is not null)
            {
                PartName = resolve(embed);
                Source = PartName is null ? PictureSource.Dangling : PictureSource.Embedded;
                return;
            }

            if (reader.GetAttribute(LinkAttribute, OoxmlNamespaces.OfficeDocumentRelationships) is not null)
            {
                Source = PictureSource.Linked;
            }
        }
    }

    /// <summary>
    /// What a drawing part's content elements are counted for as they are read: FS-19 §12's checkpoint
    /// cadence over all of them, and FS-12 §11 item 1's cap over the pictures.
    /// </summary>
    /// <param name="governor">The run's governor.</param>
    /// <param name="sheetName">The sheet, which W8105 names.</param>
    /// <remarks>
    /// <para>
    /// <b>Every <c>xdr:pic</c> counts, at whatever depth of whatever group.</b> The cap bounds decodes,
    /// and a grouped picture is opened and decoded as an anchored one is (RE-1857), so the count and
    /// the decode set name one population (FS-12 ~~OPEN-18~~). A sheet of shapes costs none.
    /// </para>
    /// <para>
    /// <b>A hidden picture counts:</b> <c>@hidden</c> is a property the producer wrote, and a file that
    /// hid a thousand bombs would otherwise walk through. <b>Charged as each element arrives</b>, so a
    /// part declaring a million pictures is refused after a thousand and one.
    /// </para>
    /// </remarks>
    private sealed class Tally(ResourceGovernor governor, string sheetName)
    {
        private readonly CheckpointCounter _elements = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        private int _pictures;

        /// <summary>Counts one content element, before its subtree is read.</summary>
        /// <param name="kind">What it is.</param>
        /// <exception cref="ResourceLimitException">
        /// The sheet states more pictures than <c>RENDLIO_MAX_IMAGES_PER_SHEET</c>, or a checkpoint found
        /// the run over its time or its memory.
        /// </exception>
        internal void Element(DrawingFrameKind kind)
        {
            _elements.Advance();

            if (kind == DrawingFrameKind.Picture && ++_pictures > governor.Limits.MaxImagesPerSheet)
            {
                throw new ResourceLimitException(
                    LimitKind.ImagesPerSheet,
                    sheetName,
                    governor.Limits.MaxImagesPerSheet);
            }
        }
    }

    /// <summary>
    /// FS-03 §14.1's facts about one picture's own content element, collected as the flat
    /// walk passes them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>By position, because the schema fixes it.</b> <c>CT_Picture</c> puts <c>xdr:blipFill</c>
    /// and <c>xdr:spPr</c> one level under the <c>xdr:pic</c>; <c>a:blip</c>, <c>a:srcRect</c>,
    /// <c>a:stretch</c>, <c>a:tile</c> and <c>spPr</c>'s own children one level under those; and a
    /// blip's effects, a stretch's <c>a:fillRect</c>, an outline's fill, an effect list's effects and
    /// the transform's <c>a:ext</c> one level further. Each is recognised only on its own path — the
    /// open ancestors this type keeps, one per level — so the same name anywhere else in the subtree
    /// is not the picture's. The first <c>a:xfrm</c>, the first <c>a:ext</c> inside it and the first
    /// <c>a:srcRect</c> win, as the first <c>xdr:cNvPr</c> does.
    /// </para>
    /// <para>
    /// <b>What a construct is, and what is not one</b>, is <see cref="PictureConstructs"/>' list:
    /// everything §14.1's arm would have to paint beyond the blip in its rectangle. An empty
    /// <c>a:fillRect</c>, an <c>a:ln</c> whose only fill is <c>a:noFill</c> (or that states none, and
    /// so draws nothing on a picture whose <c>xdr:style</c> references no line), an empty
    /// <c>a:effectLst</c>, <c>spPr</c>'s <c>a:extLst</c> (Office's hidden fill and line) and the blip's
    /// other extensions are not.
    /// </para>
    /// </remarks>
    private sealed class PictureFacts(int depth, DrawingMlReader drawingMl, bool places)
    {
        /// <summary>Office 2010's drawing namespace: <c>a14:imgProps</c>, artistic effects.</summary>
        private const string Office2010Drawing = "http://schemas.microsoft.com/office/drawing/2010/main";

        private const string ColourChange = "a:clrChange";

        /// <summary>100 % in thousandths of a percent.</summary>
        private const int Whole = 100_000;

        /// <summary>The open ancestors, one per level below the <c>xdr:pic</c>: null where off-path.</summary>
        private readonly string?[] _path = new string?[6];

        private readonly List<string> _constructs = [];

        private PictureRecolour _recolour = new();

        /// <summary>The open <c>a:clrChange</c>, or null: its two colours, and whether both are plain ones.</summary>
        private (Rgba? From, Rgba? To, bool Plain)? _key;

        /// <summary>Whether the open <c>a:xfrm</c> is the first, the one whose <c>a:ext</c> is the picture's.</summary>
        private bool _firstTransform;

        internal PictureTransform? Transform { get; private set; }

        internal PictureCrop? Crop { get; private set; }

        internal bool Tiled { get; private set; }

        internal PictureConstructs? Constructs
        {
            get
            {
                // The whole alpha and a luminance of nothing change no sample, and an edit that changes
                // nothing would cost a photograph its own form.
                PictureRecolour recolour = _recolour with
                {
                    Alpha = _recolour.Alpha is Whole ? null : _recolour.Alpha,
                    Luminance = _recolour.Luminance == new PictureLuminance(0, 0) ? null : _recolour.Luminance,
                };
                List<string> names = [.. _constructs];
                switch (_key)
                {
                    case { From: { } from, To: { } to, Plain: true }:
                        recolour = recolour with { Key = new PictureColourKey(from, to) };
                        break;

                    case not null when !names.Contains(ColourChange, StringComparer.Ordinal):
                        names.Add(ColourChange);
                        break;

                    default:
                        break;
                }

                bool recoloured = recolour != new PictureRecolour();
                return names.Count == 0 && !recoloured
                    ? null
                    : new PictureConstructs(names, recoloured ? recolour : null);
            }
        }

        /// <summary>One element of the picture's subtree, in document order.</summary>
        internal void Visit(XmlReader reader)
        {
            int level = reader.Depth - depth;
            if (level < 1 || level > _path.Length)
            {
                return;
            }

            // A new element at this level closes every deeper one the walk had open.
            Array.Clear(_path, level - 1, _path.Length - (level - 1));

            switch (level)
            {
                case 1:
                    _path[0] = IsDrawing(reader) ? reader.LocalName : null;
                    break;

                case 2 when _path[0] is { } branch && IsDrawingMl(reader):
                    _path[1] = reader.LocalName;
                    Child(reader, branch, reader.LocalName);
                    break;

                case 3 when _path[0] is { } root && _path[1] is { } twig && IsDrawingMl(reader):
                    _path[2] = reader.LocalName;
                    Grandchild(reader, root, twig, reader.LocalName);
                    break;

                case 4 when _path[2] is ExtensionListElement or "clrChange" && IsDrawingMl(reader):
                    _path[3] = reader.LocalName;
                    break;

                case 5 when Keys && IsDrawingMl(reader):
                    _path[4] = reader.LocalName;
                    KeyColour(reader, _path[3]);
                    break;

                case 6 when Keys && _path[4] is not null:
                    KeyTransform(reader, _path[3]);
                    break;

                // xdr:blipFill / a:blip / a:extLst / a:ext / a14:imgProps — Office's artistic effects,
                // which change the pixels a renderer would draw. The blip's other extensions do not.
                case 5 when _path[0] is PictureFillElement
                    && _path[1] is BlipElement
                    && _path[3] is ExtensionElement
                    && string.Equals(reader.NamespaceURI, Office2010Drawing, StringComparison.Ordinal)
                    && string.Equals(reader.LocalName, "imgProps", StringComparison.Ordinal):
                    Add("a14:imgProps");
                    break;

                default:
                    break;
            }
        }

        /// <summary>Whether the walk stands inside the blip's <c>a:clrChange</c>.</summary>
        private bool Keys => _path[0] is PictureFillElement && _path[1] is BlipElement && _path[2] is "clrChange";

        /// <summary>
        /// A colour of <c>a:clrChange</c>. A plain <c>a:srgbClr</c> is what Excel writes for a colour picked
        /// off a picture; any other spelling leaves the element a construct with no rule.
        /// </summary>
        private void KeyColour(XmlReader reader, string? side)
        {
            if (_key is not { } key)
            {
                return;
            }

            Rgba? colour = string.Equals(reader.LocalName, "srgbClr", StringComparison.Ordinal)
                && reader.GetAttribute("val") is { } value
                && Rgba.TryParseRgb(value, out Rgba parsed)
                    ? parsed
                    : null;

            _key = side switch
            {
                "clrFrom" when key.From is null => key with { From = colour, Plain = key.Plain && colour is not null },
                "clrTo" when key.To is null => key with { To = colour, Plain = key.Plain && colour is not null },
                _ => key with { Plain = false },
            };
        }

        /// <summary>A transform of one of the two: <c>a:alpha</c> on the new colour, and no other.</summary>
        private void KeyTransform(XmlReader reader, string? side)
        {
            if (_key is not { } key)
            {
                return;
            }

            bool alpha = IsDrawingMl(reader)
                && string.Equals(reader.LocalName, "alpha", StringComparison.Ordinal)
                && string.Equals(side, "clrTo", StringComparison.Ordinal);

            _key = alpha && key.To is { } to && Share(reader, "val", "clrTo/srgbClr/alpha/@val") is { } share
                ? key with { To = new Rgba((to.Value & 0xFFFF_FF00u) | (uint)(((share * 255) + 50_000) / 100_000)) }
                : key with { Plain = false };
        }

        /// <summary>A percentage from nothing to the whole, or null for any other value.</summary>
        private int? Share(XmlReader reader, string attribute, string path) =>
            drawingMl.ReadPercentage(reader, attribute, path) is { } value and >= 0 and <= Whole ? value : null;

        /// <summary>
        /// An effect of the blip: one with a rule and a value inside it is carried as that, and any other,
        /// or a second of the same, as a name.
        /// </summary>
        private void Effect(XmlReader reader, string name)
        {
            PictureRecolour? read = name switch
            {
                "grayscl" when !_recolour.Greyscale => _recolour with { Greyscale = true },
                "biLevel" when _recolour.Threshold is null && Share(reader, "thresh", "biLevel/@thresh") is { } threshold =>
                    _recolour with { Threshold = threshold },
                "lum" when _recolour.Luminance is null && Luminance(reader) is { } luminance =>
                    _recolour with { Luminance = luminance },
                "alphaModFix" when _recolour.Alpha is null => reader.GetAttribute("amt") is null
                    ? _recolour with { Alpha = Whole }
                    : Share(reader, "amt", "alphaModFix/@amt") is { } amount ? _recolour with { Alpha = amount } : null,
                _ => null,
            };

            if (read is not null)
            {
                _recolour = read;
            }
            else if (string.Equals(name, "clrChange", StringComparison.Ordinal) && _key is null)
            {
                // @useA="0" leaves the picture's own alpha out of the match, which has no rule here yet.
                _key = (null, null, reader.GetAttribute("useA") is not ("0" or "false"));
            }
            else
            {
                Add("a:" + name);
            }
        }

        private PictureLuminance? Luminance(XmlReader reader)
        {
            int bright = drawingMl.ReadPercentage(reader, "bright", "lum/@bright") ?? 0;
            int contrast = drawingMl.ReadPercentage(reader, "contrast", "lum/@contrast") ?? 0;

            // At a contrast of 100 % the rule's slope has no value.
            return bright is >= -Whole and <= Whole && contrast is >= -Whole and < Whole
                ? new PictureLuminance(bright, contrast)
                : null;
        }

        /// <summary>A child of <c>xdr:blipFill</c> or <c>xdr:spPr</c>.</summary>
        private void Child(XmlReader reader, string branch, string name)
        {
            if (string.Equals(branch, PictureFillElement, StringComparison.Ordinal))
            {
                switch (name)
                {
                    case SourceRectangleElement:
                        Crop ??= drawingMl.ReadSourceRectangle(reader);
                        break;

                    case TileElement:
                        Tiled = true;
                        break;

                    default:
                        break;
                }

                return;
            }

            // CT_Picture admits an xdr:style, whose references at a non-zero @idx bring a line, a fill
            // or an effect in from the theme, and Excel paints all three (FS-03 §14.1).
            if (string.Equals(branch, StyleElement, StringComparison.Ordinal))
            {
                if (name is "lnRef" or "fillRef" or "effectRef"
                    && reader.GetAttribute("idx") is { } index
                    && !string.Equals(index, "0", StringComparison.Ordinal))
                {
                    Add("xdr:style");
                }

                return;
            }

            if (!string.Equals(branch, ShapePropertiesElement, StringComparison.Ordinal))
            {
                return;
            }

            switch (name)
            {
                case TransformElement:
                    _firstTransform = Transform is null;
                    Transform ??= drawingMl.ReadPictureTransform(reader);
                    break;

                case "prstGeom" when !string.Equals(reader.GetAttribute("prst"), "rect", StringComparison.Ordinal):
                    Add(string.Concat("a:prstGeom (", reader.GetAttribute("prst") ?? string.Empty, ")"));
                    break;

                case "custGeom":
                case "solidFill":
                case "gradFill":
                case "pattFill":
                case PictureFillElement:
                case "grpFill":
                case "effectDag":
                case "scene3d":
                case "sp3d":
                    Add("a:" + name);
                    break;

                default:
                    // a:prstGeom rect, a:noFill, an a:ln or an a:effectLst still to be read for what
                    // they hold, a:extLst (hidden fill and line), and anything this list does not
                    // name: nothing yet.
                    break;
            }
        }

        /// <summary>
        /// A grandchild: a blip's effect, a stretch's fill rectangle, an outline's fill, an effect, the
        /// transform's extent.
        /// </summary>
        private void Grandchild(XmlReader reader, string branch, string twig, string name)
        {
            switch (branch, twig)
            {
                // The extent the picture was authored at: the box FS-09 §5's diagnose grades a
                // two-cell picture in, and nothing a conversion places by.
                case (ShapePropertiesElement, TransformElement)
                    when _firstTransform
                    && Transform is { Extent: null } transform
                    && string.Equals(name, ExtElement, StringComparison.Ordinal):
                    Transform = transform with { Extent = drawingMl.ReadPictureExtent(reader) };
                    break;

                case (ShapePropertiesElement, TransformElement)
                    when places
                    && _firstTransform
                    && Transform is { Offset: null } placed
                    && string.Equals(name, OffsetElement, StringComparison.Ordinal):
                    Transform = placed with { Offset = drawingMl.ReadPictureOffset(reader) };
                    break;

                case (PictureFillElement, BlipElement) when !string.Equals(name, ExtensionListElement, StringComparison.Ordinal):
                    Effect(reader, name);
                    break;

                case (PictureFillElement, "stretch")
                    when string.Equals(name, "fillRect", StringComparison.Ordinal) && drawingMl.StatesInsets(reader, "fillRect"):
                    Add("a:fillRect");
                    break;

                case (ShapePropertiesElement, LineElement) when name is "solidFill" or "gradFill" or "pattFill":
                    Add("a:ln");
                    break;

                case (ShapePropertiesElement, "effectLst"):
                    Add("a:effectLst");
                    break;

                default:
                    break;
            }
        }

        /// <summary>Records a construct once, in the order the walk first met it.</summary>
        private void Add(string construct)
        {
            if (!_constructs.Contains(construct, StringComparer.Ordinal))
            {
                _constructs.Add(construct);
            }
        }
    }

    /// <summary>
    /// The relationship by which an <c>a:graphicData</c> names its part: the first descendant's that carries
    /// the attribute, <c>c:chart/@r:id</c> for a chart and <c>dgm:relIds/@r:dm</c> for a diagram.
    /// </summary>
    /// <remarks>
    /// Read by attribute rather than by element name so that <c>Rendlio.Ooxml</c> does not have to
    /// spell the ChartML element vocabulary it does not otherwise know. The <c>@uri</c> has already
    /// said the frame is a chart; what remains is which part, and exactly one element under a chart
    /// frame's <c>a:graphicData</c> states an <c>r:id</c>.
    /// </remarks>
    private static string? Relationship(XmlReader reader, string attribute)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return null;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.GetAttribute(attribute, OoxmlNamespaces.OfficeDocumentRelationships)
                is { } relationship)
            {
                XmlSubtree.Skip(reader);
                return relationship;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads an <c>xdr:from</c> or <c>xdr:to</c>, leaving the reader on its end tag.
    /// </summary>
    /// <remarks>
    /// <para><c>xdr:col</c> and <c>xdr:row</c> are <b>0-based</b> in the markup (ECMA-376
    /// <c>ST_ColID</c> / <c>ST_RowID</c>) and are turned into the 1-based numerals the rest of the
    /// model uses. A negative or unreadable one has no column to name, so the corner falls to
    /// column 1 / row 1 with the W2010 the reader already raised — the same "default used" answer
    /// <see cref="XmlAttributes"/> gives everywhere else, and not a dropped anchor: the frame is
    /// still on the sheet.</para>
    /// <para>An absent <c>xdr:col</c> is <em>also</em> 1, and silently: the schema makes both
    /// children required, so an anchor without them is out of contract in a way FS-01 §1.4 already
    /// covers, and W2010's template is about a value that was written rather than one that was
    /// not.</para>
    /// <para>A stated index past the addressable grid is carried as written and clamped where it
    /// is used (FS-03 §14 resolves it against §2's and §3's offsets, which end at <c>XFD</c> /
    /// 1 048 576). The single exception is arithmetic rather than a rule: the 1-based numeral for a
    /// 0-based <see cref="int.MaxValue"/> is not representable, so <see cref="OneBasedIndex"/>
    /// saturates there rather than wrapping to a negative one, which is a value
    /// <see cref="DrawingAnchorCell"/>'s own contract excludes.</para>
    /// </remarks>
    internal static DrawingAnchorCell ReadDrawingAnchorCell(
        XmlReader reader,
        string parent,
        ReportBuilder report,
        ReportLocation where)
    {
        int column = 1;
        int row = 1;
        long columnOffset = 0;
        long rowOffset = 0;

        if (reader.IsEmptyElement)
        {
            return new DrawingAnchorCell(1, 0, 1, 0);
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1 || !IsDrawing(reader))
            {
                continue;
            }

            string element = reader.LocalName;
            string path = string.Concat(parent, "/", element);
            string text = XmlText.Read(reader).Trim();

            switch (element)
            {
                case ColElement:
                    column = OneBasedIndex(text, path, report, where);
                    break;

                case RowElement:
                    row = OneBasedIndex(text, path, report, where);
                    break;

                case ColOffsetElement:
                    columnOffset = Emu(text, path, report, where);
                    break;

                case RowOffsetElement:
                    rowOffset = Emu(text, path, report, where);
                    break;

                default:
                    break;
            }
        }

        return new DrawingAnchorCell(column, columnOffset, row, rowOffset);
    }

    /// <summary>
    /// A 0-based <c>ST_ColID</c>/<c>ST_RowID</c> as the 1-based numeral the model carries.
    /// </summary>
    /// <param name="text">The element's text, trimmed.</param>
    /// <param name="path">The element's path, for the occurrence.</param>
    /// <param name="report">The report the reader is filling.</param>
    /// <param name="where">Where in the package this is.</param>
    /// <returns>
    /// The index plus one: 1 when the element is absent or unreadable, and
    /// <see cref="int.MaxValue"/> rather than a wrapped negative for the one stated value whose
    /// successor an <see cref="int"/> cannot hold. Either way the corner names a column past the
    /// addressable grid, which FS-03 §14's clamp answers; what the saturation keeps is
    /// <see cref="DrawingAnchorCell"/>'s own contract, whose two indices are 1-based.
    /// </returns>
    private static int OneBasedIndex(string text, string path, ReportBuilder report, ReportLocation where)
    {
        int index = text.Length == 0 ? 0 : XmlAttributes.ReadIndex(text, path, report, where) ?? 0;
        return index == int.MaxValue ? int.MaxValue : index + 1;
    }

    /// <summary>A signed <c>ST_Coordinate</c> in EMU, or 0 when it is absent or unreadable.</summary>
    private static long Emu(string text, string path, ReportBuilder report, ReportLocation where)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        // NumberStyles.AllowLeadingSign and nothing else: ST_Coordinate's lexical space is a signed
        // 64-bit integer, read in the invariant culture because FS-01 §7 forbids locale reads. A
        // value past long.MaxValue names no distance and is refused with the rest.
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long emu))
        {
            return emu;
        }

        report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [text, path], where);
        return 0;
    }

    /// <summary>A <c>ST_Coordinate</c> attribute in EMU, or 0 when it is absent or unreadable.</summary>
    private static long Coordinate(
        XmlReader reader,
        string attribute,
        string path,
        ReportBuilder report,
        ReportLocation where) =>
        Emu(reader.GetAttribute(attribute) ?? string.Empty, path, report, where);

    private static DrawingFrameKind Content(string element) => element switch
    {
        PictureElement => DrawingFrameKind.Picture,
        ShapeElement => DrawingFrameKind.Shape,
        ConnectorElement => DrawingFrameKind.Connector,
        GroupShapeElement => DrawingFrameKind.GroupShape,
        GraphicFrameElement => DrawingFrameKind.GraphicFrame,
        ContentPartElement => DrawingFrameKind.ContentPart,
        _ => DrawingFrameKind.Unknown,
    };

    /// <summary>
    /// Whether the <c>mc:Fallback</c> beside a graphic of this kind is the text box in which Excel says that the
    /// program does not know the graphic: a slicer, a timeline or a newer kind of chart, each of which the report
    /// names (FS-03 §14, FS-05 §12). Beside any other graphic the fallback is the content the file gives instead.
    /// </summary>
    private static bool NoticeOnly(string uri) =>
        Graphic(uri) is GraphicFrameContent.Slicer or GraphicFrameContent.Timeline or GraphicFrameContent.NewerChart;

    /// <summary>What a frame holds, by its <c>@uri</c>, which a strict drawing writes by its strict name.</summary>
    private static GraphicFrameContent Graphic(string? uri) => OoxmlNamespaces.Common(uri ?? string.Empty) switch
    {
        OoxmlNamespaces.Chart => GraphicFrameContent.Chart,
        OoxmlNamespaces.DiagramDrawing => GraphicFrameContent.SmartArt,
        DeclinedGraphic.SlicerUri => GraphicFrameContent.Slicer,
        DeclinedGraphic.TimelineUri => GraphicFrameContent.Timeline,
        "http://schemas.microsoft.com/office/drawing/2014/chartex" => GraphicFrameContent.NewerChart,
        _ => GraphicFrameContent.Other,
    };

    /// <summary>
    /// Whether the element is a drawing's own. The shapes of a diagram's finished drawing are written with the
    /// names of <c>xdr:</c> in a namespace of their own.
    /// </summary>
    private static bool IsDrawing(XmlReader reader) => reader.NamespaceURI
        is OoxmlNamespaces.SpreadsheetDrawing or OoxmlNamespaces.DiagramShapes;

    private static bool IsDrawingMl(XmlReader reader) => string.Equals(
        reader.NamespaceURI,
        OoxmlNamespaces.DrawingMl,
        StringComparison.Ordinal);
}
