using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind the three <c>spec/fixtures/LAY/*-flagged</c> packages: one workbook per
/// construct FS-03 §14 gives an id to, authored so that <c>DrawingFrames</c> has something to
/// report and the report has something to be checked against.
/// </summary>
/// <remarks>
/// <para><b>Why these are separate from <c>LAY/drawing-extent</c>.</b> That fixture's whole subject
/// is a rectangle — §4.2(e) answered by §14's anchor maths — and its grid is stated so that every
/// number in it is arithmetic. These three assert something else entirely: that every anchored
/// frame reaches <c>features[]</c>, and that one nothing paints reaches it with a status that is
/// not <c>rendered</c> (FS-00 §7, <c>docs/RUBRIC.md</c> §8). Since RE-1162 phase 4a that second
/// half is carried by the kinds layer 7 does not draw — a form control, a diagram, and the text
/// box's body in <see cref="ShapesFlagged"/> — while the frames the layer does draw reach
/// <c>features[]</c> at the grade FS-19 §2–§6 earns them, which is the first half stated over
/// again. Nothing here states a column width, because no assertion in these directories is about
/// one.</para>
/// <para><b>Every anchor is a <c>twoCellAnchor</c> and every frame is named.</b> The report location
/// FS-09 §2 gets from a frame is <c>(sheet, xdr:from in A1, xdr:cNvPr/@name)</c>, so a fixture whose
/// frames were unnamed or absolutely anchored would pin two thirds of nothing. The names are the
/// ones Excel's selection pane would show.</para>
/// <para><b>No media parts, no styles, no theme.</b> The parts that are not the subject are the
/// ones to leave out — <see cref="ImageFixtures"/>' rule, and the reason four of the tree's five
/// hand-written themes turned out to be packages desktop Excel refuses
/// (<c>spec/fixtures/README.md</c> §3).</para>
/// </remarks>
internal static class DrawingFlaggingFixtures
{
    /// <summary>FS-03 §14 — the four DrawingML constructs the six ids name, plus a hidden one.</summary>
    internal const string ShapesFlagged = "LAY/shapes-flagged";

    /// <summary>FS-03 §14 — a native form control, reached through its <c>ctrlProp</c> part.</summary>
    internal const string FormControlFlagged = "LAY/form-control-flagged";

    /// <summary>FS-03 §14 — a SmartArt diagram, reached through its <c>graphicFrame</c>'s <c>@uri</c>.</summary>
    internal const string SmartArtFlagged = "LAY/smartart-flagged";

    /// <summary>The one sheet of <see cref="ShapesFlagged"/>.</summary>
    internal const string ShapesSheet = "Shapes";

    /// <summary>The one sheet of <see cref="FormControlFlagged"/>.</summary>
    internal const string FormControlSheet = "Controls";

    /// <summary>The one sheet of <see cref="SmartArtFlagged"/>.</summary>
    internal const string SmartArtSheet = "Diagram";

    /// <summary>The worksheet part of all three fixtures.</summary>
    internal const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The drawing part of all three fixtures.</summary>
    internal const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The <c>ctrlProp</c> part of <see cref="FormControlFlagged"/>.</summary>
    internal const string ControlPropertiesPart = "xl/ctrlProps/ctrlProp1.xml";

    /// <summary>The <c>xdr:cNvPr/@name</c> of the form control's shape, and of its control element.</summary>
    internal const string FormControlName = "Button 1";

    private const string SpreadsheetDrawing =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    /// <summary>
    /// The one <c>dgm:pt/@modelId</c> of the diagram's data part. A constant rather than a literal
    /// in the markup below because a raw string literal cannot carry <c>{</c> without changing its
    /// interpolation delimiter, and a fixed GUID is what FS-00 §3 R4 wants anyway: nothing here may
    /// generate one, or the committed bytes would move on every regeneration.
    /// </summary>
    private const string DiagramPointId = "{00000000-0000-0000-0000-000000000001}";

    private const string DrawingContentType = ImageFixtures.DrawingContentType;

    private const string ControlPropertiesContentType =
        "application/vnd.ms-excel.controlproperties+xml";

    private const string DiagramDataContentType =
        "application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml";

    private const string DiagramLayoutContentType =
        "application/vnd.openxmlformats-officedocument.drawingml.diagramLayout+xml";

    private const string DiagramColorsContentType =
        "application/vnd.openxmlformats-officedocument.drawingml.diagramColors+xml";

    private const string DiagramStyleContentType =
        "application/vnd.openxmlformats-officedocument.drawingml.diagramStyle+xml";

    /// <summary>
    /// The <c>xdr:spPr</c> every frame here carries: a preset geometry and nothing else. Stated
    /// rather than omitted because <c>CT_Shape</c> requires it, and a package whose shapes omit a
    /// required child is one desktop Excel repairs — which would take the fixture's whole subject
    /// with it.
    /// </summary>
    private static string ShapeProperties(string geometry) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/></a:xfrm><a:prstGeom prst="{geometry}"><a:avLst/></a:prstGeom></xdr:spPr>""");

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [FormControlFlagged, ShapesFlagged, SmartArtFlagged];

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        ShapesFlagged => ShapesPackage(),
        FormControlFlagged => FormControlPackage(),
        SmartArtFlagged => SmartArtPackage(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown flagging fixture."),
    };

    /// <summary>
    /// Six frames, one per row of FS-03 §14's table that this package can state, in document order:
    /// a rectangle and a rounded rectangle (both <c>F-LAY-shape</c>), a text box with real text in
    /// it (<c>F-LAY-textbox</c>, which is <c>cNvSpPr/@txBox</c> and nothing else), a connector, a
    /// group of two members, and a hidden rectangle.
    /// </summary>
    /// <remarks>
    /// The hidden one is last and is the only frame that must NOT reach <c>unsupported</c>: FS-03
    /// OPEN-50 gives it no cell coverage, so it is <c>skipped</c>, and a fixture without it could
    /// not tell the two statuses apart. The group is two members deep so that "a group is one
    /// frame" is a claim about a group that really has members — a single-member group would pass
    /// a reader that counted members instead.
    /// </remarks>
    private static byte[] ShapesPackage() => Package(
        ShapesSheet,
        Drawing(
            Anchor(1, 1, 3, 4, Shape(2, "Rectangle 1", "rect")),
            Anchor(5, 1, 7, 4, Shape(3, "Rounded Rectangle 2", "roundRect")),
            Anchor(9, 1, 12, 4, TextBox(4, "TextBox 3")),
            Anchor(1, 6, 4, 8, Connector(5, "Straight Arrow Connector 4")),
            Anchor(6, 6, 10, 10, Group(6, "Group 5")),
            Anchor(1, 12, 3, 14, Shape(9, "Rectangle 8", "rect", hidden: true))),
        extraParts: [],
        extraDefaults: [],
        extraOverrides: [],
        extraSheetRels: [],
        extraDrawingRels: []);

    /// <summary>
    /// One form control, written the way a producer writes one: an <c>xdr:sp</c> in the drawing,
    /// a <c>controls/control</c> in the worksheet, and a <c>ctrlProp</c> part behind that.
    /// </summary>
    /// <remarks>
    /// <para><b>Both halves are here on purpose, and they are two occurrences rather than one.</b>
    /// FS-03 §14 gives <c>F-LAY-form-control</c> to "a form control's shape … wherever the producer
    /// wrote it" and states no rule for telling that shape from an autoshape, so
    /// <c>DrawingFrames</c> counts the control off its <c>ctrlProp</c> part — the thing the package
    /// states outright — and the shape is still counted as a shape. This fixture is what makes that
    /// double reading visible instead of arguable: it reports one <c>F-LAY-shape</c> and one
    /// <c>F-LAY-form-control</c> for one button. <b>FS-03 OPEN-53</b> is the row that owns it.</para>
    /// <para>The <c>control</c> element is written bare rather than inside the
    /// <c>mc:AlternateContent</c> Excel wraps it in: FS-01 §2.3 resolves that wrapper, so both
    /// spellings reach the same reader, and the bare one is the half a fixture can state without
    /// also asserting how the compatibility rules resolved.</para>
    /// </remarks>
    private static byte[] FormControlPackage() => Package(
        FormControlSheet,
        Drawing(Anchor(1, 1, 4, 3, Shape(1025, FormControlName, "rect"))),
        extraParts: [ZipEntrySpec.Text(ControlPropertiesPart, ControlProperties())],
        extraDefaults: [],
        extraOverrides: [(ControlPropertiesPart, ControlPropertiesContentType)],
        extraSheetRels: [Rel.Office("rId2", "ctrlProp", "../ctrlProps/ctrlProp1.xml")],
        extraDrawingRels: [],
        worksheetTail: string.Create(
            CultureInfo.InvariantCulture,
            $"""<controls><control shapeId="1025" r:id="rId2" name="{FormControlName}"/></controls>"""));

    /// <summary>
    /// One <c>xdr:graphicFrame</c> whose <c>a:graphicData/@uri</c> is the diagram one, and the four
    /// diagram parts behind it.
    /// </summary>
    /// <remarks>
    /// The four parts are minimal and are never opened — FS-01 §2.4 records them and forbids
    /// following them, so what they contain decides nothing in this engine. They are here because
    /// a <c>dgm:relIds</c> naming four relationships the package does not hold is a package desktop
    /// Excel repairs, and the fixture's Excel verdict is part of what it claims.
    /// </remarks>
    private static byte[] SmartArtPackage() => Package(
        SmartArtSheet,
        Drawing(Anchor(1, 1, 8, 12, GraphicFrame(2, "Diagram 1"))),
        extraParts:
        [
            ZipEntrySpec.Text("xl/diagrams/data1.xml", DiagramData()),
            ZipEntrySpec.Text("xl/diagrams/layout1.xml", Diagram("layoutDef")),
            ZipEntrySpec.Text("xl/diagrams/colors1.xml", Diagram("colorsDef")),
            ZipEntrySpec.Text("xl/diagrams/quickStyle1.xml", Diagram("styleDef")),
        ],
        extraDefaults: [],
        extraOverrides:
        [
            ("xl/diagrams/data1.xml", DiagramDataContentType),
            ("xl/diagrams/layout1.xml", DiagramLayoutContentType),
            ("xl/diagrams/colors1.xml", DiagramColorsContentType),
            ("xl/diagrams/quickStyle1.xml", DiagramStyleContentType),
        ],
        extraSheetRels: [],
        extraDrawingRels:
        [
            Rel.Office("rId1", "diagramData", "../diagrams/data1.xml"),
            Rel.Office("rId2", "diagramLayout", "../diagrams/layout1.xml"),
            Rel.Office("rId3", "diagramQuickStyle", "../diagrams/quickStyle1.xml"),
            Rel.Office("rId4", "diagramColors", "../diagrams/colors1.xml"),
        ]);

    /// <summary>
    /// One workbook, one worksheet, one drawing, and whatever else the fixture needs behind them.
    /// </summary>
    private static byte[] Package(
        string sheetName,
        string drawing,
        IReadOnlyList<ZipEntrySpec> extraParts,
        IReadOnlyList<(string Extension, string Type)> extraDefaults,
        IReadOnlyList<(string PartName, string Type)> extraOverrides,
        IReadOnlyList<Rel> extraSheetRels,
        IReadOnlyList<Rel> extraDrawingRels,
        string worksheetTail = "")
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(extraDefaults, extraOverrides)),
            ZipEntrySpec.Text(
                "_rels/.rels",
                TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(sheetName)),
            ZipEntrySpec.Text(
                "xl/_rels/workbook.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ZipEntrySpec.Text(WorksheetPart, Worksheet(worksheetTail)),
            ZipEntrySpec.Text(
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(
                    [Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"), .. extraSheetRels])),
            ZipEntrySpec.Text(DrawingPart, drawing),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", TestPackage.Rels([.. extraDrawingRels])),
        };

        entries.AddRange(extraParts);
        return ZipBuilder.BuildStored(entries);
    }

    private static string ContentTypes(
        IReadOnlyList<(string Extension, string Type)> extraDefaults,
        IReadOnlyList<(string PartName, string Type)> extraOverrides)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        foreach ((string extension, string type) in extraDefaults)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Default Extension="{extension}" ContentType="{type}"/>""");
        }

        foreach ((string part, string type) in ((string, string)[])
            [("/xl/workbook.xml", TestPackage.WorkbookType),
             ("/" + WorksheetPart, TestPackage.WorksheetType),
             ("/" + DrawingPart, DrawingContentType)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        foreach ((string part, string type) in extraOverrides)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    /// <summary>
    /// The smallest worksheet that can carry a drawing, plus whatever element the fixture needs
    /// after it. <c>drawing</c> comes before <c>controls</c> in <c>CT_Worksheet</c>'s sequence, so
    /// the tail goes last; the one <c>sheetView</c> is there because an empty <c>sheetViews</c> is
    /// a construct desktop Excel refuses (RE-141).
    /// </summary>
    private static string Worksheet(string tail) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><dimension ref="A1"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData/><drawing r:id="rId1"/>{tail}</worksheet>""");

    private static string Drawing(params string[] anchors)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{SpreadsheetDrawing}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");
        foreach (string anchor in anchors)
        {
            xml.Append(anchor);
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    /// <summary>
    /// One <c>twoCellAnchor</c>. The columns and rows are 0-based here, as the markup states them;
    /// the model adds one, so a frame anchored at <c>col=1, row=1</c> is located at <c>B2</c>.
    /// </summary>
    private static string Anchor(int fromCol, int fromRow, int toCol, int toRow, string content) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:twoCellAnchor><xdr:from><xdr:col>{fromCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{fromRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{toCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{toRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>{content}<xdr:clientData/></xdr:twoCellAnchor>""");

    private static string Shape(int id, string name, string geometry, bool hidden = false) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:sp macro="" textlink=""><xdr:nvSpPr>{NonVisual(id, name, hidden)}<xdr:cNvSpPr/></xdr:nvSpPr>{ShapeProperties(geometry)}<xdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang="en-US"/></a:p></xdr:txBody></xdr:sp>""");

    /// <summary>
    /// An <c>xdr:sp</c> that <em>is</em> a text box: <c>cNvSpPr/@txBox="1"</c>, and a text body
    /// carrying a real run rather than the empty paragraph a plain shape writes.
    /// </summary>
    private static string TextBox(int id, string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:sp macro="" textlink=""><xdr:nvSpPr>{NonVisual(id, name, hidden: false)}<xdr:cNvSpPr txBox="1"/></xdr:nvSpPr>{ShapeProperties("rect")}<xdr:txBody><a:bodyPr wrap="square" rtlCol="0"/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US"/><a:t>Text no page carries</a:t></a:r></a:p></xdr:txBody></xdr:sp>""");

    private static string Connector(int id, string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:cxnSp macro=""><xdr:nvCxnSpPr>{NonVisual(id, name, hidden: false)}<xdr:cNvCxnSpPr/></xdr:nvCxnSpPr>{ShapeProperties("straightConnector1")}</xdr:cxnSp>""");

    /// <summary>
    /// A group of two rectangles. Its own <c>cNvPr</c> comes first, which is what makes the group
    /// one frame with one name rather than its first member's.
    /// </summary>
    private static string Group(int id, string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:grpSp><xdr:nvGrpSpPr>{NonVisual(id, name, hidden: false)}<xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="1828800" cy="914400"/><a:chOff x="0" y="0"/><a:chExt cx="1828800" cy="914400"/></a:xfrm></xdr:grpSpPr>{Shape(id + 1, "Rectangle 6", "rect")}{Shape(id + 2, "Rectangle 7", "ellipse")}</xdr:grpSp>""");

    private static string GraphicFrame(int id, string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr>{NonVisual(id, name, hidden: false)}<xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="{DiagramNamespace}"><dgm:relIds xmlns:dgm="{DiagramNamespace}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}" r:dm="rId1" r:lo="rId2" r:qs="rId3" r:cs="rId4"/></a:graphicData></a:graphic></xdr:graphicFrame>""");

    private static string NonVisual(int id, string name, bool hidden) => hidden
        ? string.Create(CultureInfo.InvariantCulture, $"""<xdr:cNvPr id="{id}" name="{name}" hidden="1"/>""")
        : string.Create(CultureInfo.InvariantCulture, $"""<xdr:cNvPr id="{id}" name="{name}"/>""");

    /// <summary>
    /// The control's properties part. <c>objectType="Button"</c> and nothing else that matters —
    /// FS-01 §2.4 never opens it, so every attribute here is for Excel's benefit alone.
    /// </summary>
    private static string ControlProperties() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><formControlPr xmlns="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main" objectType="Button" lockText="1"/>""");

    /// <summary>
    /// The diagram's data part: one document point, which is the least a <c>dgm:dataModel</c> can
    /// hold and still be one.
    /// </summary>
    private static string DiagramData() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><dgm:dataModel xmlns:dgm="{DiagramNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}"><dgm:ptLst><dgm:pt modelId="{DiagramPointId}" type="doc"><dgm:prSet loTypeId="urn:microsoft.com/office/officeart/2005/8/layout/default"/><dgm:spPr/></dgm:pt></dgm:ptLst><dgm:cxnLst/><dgm:bg/><dgm:whole/></dgm:dataModel>""");

    private static string Diagram(string root) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><dgm:{root} xmlns:dgm="{DiagramNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" uniqueId="urn:rendlio-tests:diagram/{root}"/>""");
}
