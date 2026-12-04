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
/// elements, <c>xdr:from</c>/<c>xdr:to</c>, <c>xdr:pos</c>, <c>xdr:ext</c> — plus just enough
/// identity for the fronts that will draw a frame to attach to it: which content element the
/// anchor holds, the <c>xdr:cNvPr</c> name and hidden flag, and the two relationships that reach
/// a chart part and a picture's bytes. Everything else in the part is consumed whole: no
/// <c>a:xfrm</c>, no fill, no line, no text body, no <c>xdr:clientData</c>. FS-03 §14 states the
/// anchor maths and nothing beyond it, and FS-00 §15 rule 2 bans reading model shape ahead of the
/// section that states it.</para>
/// <para><b><c>@editAs</c> is read by nobody.</b> §14: "<c>@editAs</c> has no print semantics and
/// is ignored." It is not parsed, so there is no member for a consumer to be tempted by.</para>
/// <para><b>Groups are one frame.</b> <c>xdr:grpSp</c> nests the same content elements this pass
/// dispatches on, and a picture inside a group is not separately anchored — the group's anchor is
/// the only one the markup states. So the content element is taken at the anchor's own child
/// depth and its subtree is then consumed whole; the <c>xdr:cNvPr</c> and the <c>a:blip</c> a
/// frame carries are read from <em>within</em> that subtree, where the frame's own non-visual
/// properties come first in every one of these schemas.</para>
/// <para><b>The FIRST <c>a:blip</c> of a picture settles where its bytes come from</b>, which
/// is the rule the first <c>xdr:cNvPr</c> and the first <c>xdr:cNvSpPr</c> already take. It
/// used to be the first one that <em>resolved</em>: a dangling <c>@r:embed</c> left the frame
/// looking for another blip, so a picture whose own <c>xdr:blipFill</c> promised a part the
/// package does not hold was indistinguishable from one that promised nothing. That
/// distinction is FS-01 §2.1's to report (<b>W4106</b>), so it is the frame's own blip —
/// schema-first inside <c>xdr:pic</c> — that decides, and a second <c>a:blip</c> deeper in the
/// subtree (a picture fill on <c>xdr:spPr</c>) no longer overwrites it.</para>
/// <para><b>Document order is the output order</b>, which is the order the file paints in and the
/// order FS-03 §12's layer 7 will. A frame whose anchor states nothing this pass can resolve is
/// still emitted: what it contributes to §4.2(e) is the layout module's question, and dropping it
/// here would make "the file anchors a frame" unanswerable.</para>
/// <para><b>Namespace-dispatched.</b> Only <c>xdr:</c> elements steer the walk, and only two
/// <c>a:</c> elements are read inside a frame (<c>a:graphicData</c> and <c>a:blip</c>). The
/// DrawingML a chart or a shape carries decides nothing here — that is FS-05's part to open, and
/// <c>Rendlio.Charts.ChartParts</c> already opens it.</para>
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
    private const string ColElement = "col";
    private const string ColOffsetElement = "colOff";
    private const string RowElement = "row";
    private const string RowOffsetElement = "rowOff";
    private const string NonVisualPropertiesElement = "cNvPr";
    private const string ShapeNonVisualPropertiesElement = "cNvSpPr";
    private const string PictureElement = "pic";
    private const string ShapeElement = "sp";
    private const string ConnectorElement = "cxnSp";
    private const string GroupShapeElement = "grpSp";
    private const string GraphicFrameElement = "graphicFrame";
    private const string ContentPartElement = "contentPart";
    private const string GraphicDataElement = "graphicData";
    private const string BlipElement = "blip";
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
        GraphPart? drawing)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);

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
            reader => Parse(
                reader,
                report,
                where,
                sheetName,
                governor,
                id => graph.Related(source, id)?.Part?.Name))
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
    /// The run's governor. A checkpoint is taken on the anchor cadence, so a part whose anchors
    /// are all one element cannot run to the deadline without observing cancellation — the same
    /// reason <c>MergedCellsReader</c> gives for its own.
    /// </param>
    /// <param name="sheetName">The sheet this part hangs off — see <see cref="Read"/>.</param>
    /// <param name="resolve">
    /// Resolves an <c>r:id</c> declared by <em>this part</em> to the OPC part name it addresses,
    /// returning <see langword="null"/> for a dangling or external one.
    /// </param>
    /// <returns>The frames, in document order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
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
        Func<string, string?> resolve)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(resolve);

        // FS-12 §6 names no cadence for a drawing part, so the entry cadence is stated here for
        // the reason MergedCellsReader states it: an anchor is an entry of exactly that kind.
        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        List<DrawingFrame> frames = [];
        int rootDepth = -1;
        int pictures = 0;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (rootDepth < 0)
            {
                // The document element, stepped INTO rather than over — its children are the
                // anchors. Anything else at this point is markup outside the part's own root, and
                // is consumed whole: a part whose root is not xdr:wsDr anchors nothing.
                if (IsDrawing(reader) && string.Equals(reader.LocalName, RootElement, StringComparison.Ordinal))
                {
                    rootDepth = reader.Depth;
                }
                else
                {
                    XmlSubtree.Skip(reader);
                }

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
            DrawingFrame anchored = ReadAnchor(reader, kind, report, where, resolve);

            // FS-12 §11 item 1, "during drawing parse" — and §11 item 1 names this site. The tally
            // is of anchored PICTURES rather than of anchors: §11's cap is on images, a sheet of
            // shapes costs no decode, and a picture inside an xdr:grpSp is a member of a group
            // frame this reader does not descend into (see this type's remarks) and so is not one
            // of them. A HIDDEN picture counts: T11's cost is the decode, @hidden is a display
            // property the producer wrote, and a file that hid a thousand bombs would otherwise
            // walk through the cap. That the images module then declines to OPEN a hidden frame's
            // part (FS-03 OPEN-50) is a different question from how many this file declares.
            //
            // Charged as each frame arrives rather than over the finished list, so a part
            // declaring a million pictures is refused after a thousand and one instead of after a
            // million frames exist — the reason MergedCellsReader counts declarations rather than
            // accepted ranges.
            if (anchored.Kind == DrawingFrameKind.Picture
                && ++pictures > governor.Limits.MaxImagesPerSheet)
            {
                throw new ResourceLimitException(
                    LimitKind.ImagesPerSheet,
                    sheetName,
                    governor.Limits.MaxImagesPerSheet);
            }

            frames.Add(anchored);
        }

        return frames;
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
        Func<string, string?> resolve)
    {
        DrawingAnchorCell? from = null;
        DrawingAnchorCell? to = null;
        EmuVector? position = null;
        EmuVector? extent = null;
        DrawingFrameKind frame = DrawingFrameKind.Unknown;
        GraphicFrameContent graphic = GraphicFrameContent.None;
        string? name = null;
        bool hidden = false;
        string? chartPart = null;
        string? imagePart = null;
        PictureSource source = PictureSource.None;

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

                                bool textBox;
                                (graphic, name, hidden, chartPart, imagePart, source, textBox) =
                                    ReadContent(reader, frame, report, where, resolve);

                                // FS-03 §14's table splits `xdr:sp` on `cNvSpPr/@txBox` and on
                                // nothing else, so the kind is settled here rather than inside the
                                // walk: the attribute is read while the subtree is open, and which
                                // of the two ids the frame earns is this one line.
                                if (frame == DrawingFrameKind.Shape && textBox)
                                {
                                    frame = DrawingFrameKind.TextBox;
                                }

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
            source);
    }

    /// <summary>
    /// Walks a content element's subtree for the six facts a frame carries, leaving the reader on
    /// its end tag.
    /// </summary>
    private static (
        GraphicFrameContent Graphic,
        string? Name,
        bool Hidden,
        string? Chart,
        string? Image,
        PictureSource Source,
        bool TextBox)
        ReadContent(
            XmlReader reader,
            DrawingFrameKind frame,
            ReportBuilder report,
            ReportLocation where,
            Func<string, string?> resolve)
    {
        GraphicFrameContent graphic = frame == DrawingFrameKind.GraphicFrame
            ? GraphicFrameContent.Other
            : GraphicFrameContent.None;
        string? name = null;
        bool hidden = false;
        string? chart = null;
        string? image = null;
        PictureSource source = PictureSource.None;
        bool textBox = false;
        bool named = false;
        bool shaped = false;

        if (reader.IsEmptyElement)
        {
            return (graphic, name, hidden, chart, image, source, textBox);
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

            if (!named
                && IsDrawing(reader)
                && string.Equals(reader.LocalName, NonVisualPropertiesElement, StringComparison.Ordinal))
            {
                // The FIRST one, which is this frame's own: a group's members carry theirs deeper
                // and would otherwise overwrite the group's name with a member's.
                named = true;
                name = reader.GetAttribute(NameAttribute);
                hidden = XmlAttributes.ReadBoolean(
                    reader.GetAttribute(HiddenAttribute),
                    "cNvPr/@hidden",
                    report,
                    where);
                continue;
            }

            if (!shaped
                && frame == DrawingFrameKind.Shape
                && IsDrawing(reader)
                && string.Equals(reader.LocalName, ShapeNonVisualPropertiesElement, StringComparison.Ordinal))
            {
                // The FIRST one, for the reason the name above is taken from the first cNvPr, and
                // read only for an `xdr:sp`: a group's members carry their own cNvSpPr deeper, and
                // a group is one frame whose kind the group element already settled.
                shaped = true;
                textBox = XmlAttributes.ReadBoolean(
                    reader.GetAttribute(TextBoxAttribute),
                    "cNvSpPr/@txBox",
                    report,
                    where);
                continue;
            }

            if (!IsDrawingMl(reader))
            {
                continue;
            }

            if (graphic != GraphicFrameContent.None
                && string.Equals(reader.LocalName, GraphicDataElement, StringComparison.Ordinal))
            {
                graphic = Graphic(reader.GetAttribute(UriAttribute));
                chart = graphic == GraphicFrameContent.Chart
                    ? ChartRelationship(reader, resolve)
                    : chart;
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
                // OPEN-42 records it.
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
            }
        }

        return (graphic, name, hidden, chart, image, source, textBox);
    }

    /// <summary>
    /// The part name of the chart a <c>a:graphicData</c> holds: the first descendant carrying an
    /// <c>r:id</c>, which for a chart frame is <c>c:chart</c>.
    /// </summary>
    /// <remarks>
    /// Read by attribute rather than by element name so that <c>Rendlio.Ooxml</c> does not have to
    /// spell the ChartML element vocabulary it does not otherwise know. The <c>@uri</c> has already
    /// said the frame is a chart; what remains is which part, and exactly one element under a chart
    /// frame's <c>a:graphicData</c> states an <c>r:id</c>.
    /// </remarks>
    private static string? ChartRelationship(XmlReader reader, Func<string, string?> resolve)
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

            if (reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships)
                is { } relationship)
            {
                string? part = resolve(relationship);
                XmlSubtree.Skip(reader);
                return part;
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
    private static DrawingAnchorCell ReadDrawingAnchorCell(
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

    private static GraphicFrameContent Graphic(string? uri) => uri switch
    {
        OoxmlNamespaces.Chart => GraphicFrameContent.Chart,
        OoxmlNamespaces.DiagramDrawing => GraphicFrameContent.SmartArt,
        _ => GraphicFrameContent.Other,
    };

    private static bool IsDrawing(XmlReader reader) => string.Equals(
        reader.NamespaceURI,
        OoxmlNamespaces.SpreadsheetDrawing,
        StringComparison.Ordinal);

    private static bool IsDrawingMl(XmlReader reader) => string.Equals(
        reader.NamespaceURI,
        OoxmlNamespaces.DrawingMl,
        StringComparison.Ordinal);
}
