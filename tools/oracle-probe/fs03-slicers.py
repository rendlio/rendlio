"""The two test workbooks of FS-03 section 14.2: slicers of a table, and a slicer and timelines of a pivot table.

    python tools/oracle-probe/fs03-slicers.py spec/fixtures

writes LAY/slicers/input.xlsx and LAY/timelines/input.xlsx below that folder, stored and not deflated, so that the bytes
are the same whatever packs them. The parts have the form in which Excel 16.0.20625 wrote them.
"""
import os
import sys
import zipfile

HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/relationships"
KIND = "application/vnd.openxmlformats-officedocument.spreadsheetml."
OFFICE = "http://schemas.microsoft.com/office/"
X14 = OFFICE + "spreadsheetml/2009/9/main"
X15 = OFFICE + "spreadsheetml/2010/11/main"

THEME = HEAD + (
    '<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Probe"><a:themeElements><a:clrScheme name="Office">'
    '<a:dk1><a:srgbClr val="000000"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1><a:dk2><a:srgbClr val="0E2841"/></a:dk2>'
    '<a:lt2><a:srgbClr val="E8E8E8"/></a:lt2><a:accent1><a:srgbClr val="156082"/></a:accent1><a:accent2><a:srgbClr val="E97132"/></a:accent2>'
    '<a:accent3><a:srgbClr val="196B24"/></a:accent3><a:accent4><a:srgbClr val="0F9ED5"/></a:accent4><a:accent5><a:srgbClr val="A02B93"/></a:accent5>'
    '<a:accent6><a:srgbClr val="4EA72E"/></a:accent6><a:hlink><a:srgbClr val="467886"/></a:hlink><a:folHlink><a:srgbClr val="96607D"/></a:folHlink>'
    '</a:clrScheme><a:fontScheme name="Probe"><a:majorFont><a:latin typeface="Arial"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>'
    '<a:minorFont><a:latin typeface="Arial"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme><a:fmtScheme name="Probe">'
    + "".join('<a:%s>%s</a:%s>' % (name, one * 3, name) for name, one in (
        ("fillStyleLst", '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>'),
        ("lnStyleLst", '<a:ln w="6350"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>'),
        ("effectStyleLst", '<a:effectStyle><a:effectLst/></a:effectStyle>'),
        ("bgFillStyleLst", '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>')))
    + '</a:fmtScheme></a:themeElements></a:theme>')


def styles(formats="", own=""):
    """The styles part: Arial 10, a day and a money format, and, if asked for, a slicer style of the workbook's own."""
    tables, slicers = own or ("", '<x14:slicerStyles defaultSlicerStyle="SlicerStyleLight1"/>')
    return HEAD + (
        '<styleSheet xmlns="%s"><numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy\\-mm\\-dd"/></numFmts>'
        '<fonts count="1"><font><sz val="10"/><color theme="1"/><name val="Arial"/><family val="2"/></font></fonts>'
        '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
        '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
        '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
        '<cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>'
        '<xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>'
        '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>%s'
        '<tableStyles count="%d" defaultTableStyle="TableStyleMedium2" defaultPivotStyle="PivotStyleLight16">%s</tableStyles>'
        '<extLst>%s</extLst></styleSheet>') % (
            MAIN, formats or '<dxfs count="0"/>', 1 if tables else 0, tables, slicers if own else ext("EB79DEF2-80B8-43e5-95BD-54CBDDF9020C", "x14", slicers))


def ext(uri, prefix, content):
    return '<ext uri="{%s}" xmlns:%s="%s">%s</ext>' % (uri, prefix, X14 if prefix == "x14" else X15, content)


def cell(reference, value, style=0):
    look = ' s="%d"' % style if style else ""
    if value is None:
        return ""
    if isinstance(value, str):
        return '<c r="%s"%s t="inlineStr"><is><t>%s</t></is></c>' % (reference, look, value)
    return '<c r="%s"%s><v>%s</v></c>' % (reference, look, value)


def rows(data, first=1, hidden=(), dates=()):
    out = []
    for at, values in enumerate(data, first):
        cells = "".join(cell("%s%d" % (chr(65 + n), at), v, 1 if n in dates and at > first else 0) for n, v in enumerate(values))
        # With a height of its own: Excel measures the rows of a filtered table anew where the file states none.
        out.append('<row r="%d" ht="15" customHeight="1"%s>%s</row>' % (at, ' hidden="1"' if at in hidden else "", cells))
    return "".join(out)


class Sheet:
    def __init__(self, name, data="", after=""):
        self.name, self.data, self.after, self.frames, self.links = name, data, after, [], []

    def frame(self, name, box, timeline=False):
        """A slicer or a timeline over whole cells: left and top column and row, right and bottom ones."""
        prefix, year, kind = ("tsle", "2012", "timeslicer") if timeline else ("sle", "2010", "slicer")
        uri = OFFICE + "drawing/%s/%s" % (year, kind)
        choice = ("tsle", uri) if timeline else ("sle15", OFFICE + "drawing/2012/slicer")
        point = lambda tag, column, row: (
            '<xdr:%s><xdr:col>%d</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>%d</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:%s>' % (tag, column, row, tag))
        number = len(self.frames) + 2
        self.frames.append(
            '<xdr:twoCellAnchor editAs="oneCell">' + point("from", box[0], box[1]) + point("to", box[2], box[3])
            + '<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice xmlns:%s="%s" Requires="%s">'
              % (choice[0], choice[1], choice[0])
            + '<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="%d" name="%s"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>' % (number, name)
            + '<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="%s"><%s:%s xmlns:%s="%s" name="%s"/>'
              % (uri, prefix, kind, prefix, uri, name)
            + '</a:graphicData></a:graphic></xdr:graphicFrame></mc:Choice><mc:Fallback><xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="0" name=""/>'
              '<xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="914400" cy="914400"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/>'
              '</a:prstGeom></xdr:spPr><xdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US" sz="1100"/><a:t>This program does not know '
              'what stands here.</a:t></a:r></a:p></xdr:txBody></xdr:sp></mc:Fallback></mc:AlternateContent><xdr:clientData/></xdr:twoCellAnchor>')


def relations(items):
    return HEAD + '<Relationships xmlns="%s">%s</Relationships>' % (
        PACKAGE, "".join('<Relationship Id="%s" Type="%s" Target="%s"/>' % item for item in items))


def write(path, sheets, style, parts=(), names=(), pivots="", extensions="", links=()):
    """The workbook. A part is its name, its content type and its text, or its name and its text for one of relationships."""
    out = {"xl/styles.xml": style, "xl/theme/theme1.xml": THEME}
    kinds = {"xl/workbook.xml": KIND + "sheet.main+xml", "xl/styles.xml": KIND + "styles+xml",
             "xl/theme/theme1.xml": "application/vnd.openxmlformats-officedocument.theme+xml"}
    for at, sheet in enumerate(sheets, 1):
        drawing = '<drawing r:id="rId1"/>' if sheet.frames else ""
        out["xl/worksheets/sheet%d.xml" % at] = HEAD + (
            '<worksheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews>'
            '<sheetFormatPr defaultRowHeight="15" customHeight="1"/><cols><col min="1" max="12" width="9.140625" customWidth="1"/></cols>'
            '<sheetData>%s</sheetData><pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
            '<pageSetup paperSize="9" orientation="portrait"/>%s%s</worksheet>' % (MAIN, REL, sheet.data, drawing, sheet.after))
        kinds["xl/worksheets/sheet%d.xml" % at] = KIND + "worksheet+xml"
        held = list(sheet.links)
        if sheet.frames:
            held.insert(0, ("rId1", REL + "/drawing", "../drawings/drawing%d.xml" % at))
            out["xl/drawings/drawing%d.xml" % at] = HEAD + (
                '<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" '
                'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">%s</xdr:wsDr>' % "".join(sheet.frames))
            kinds["xl/drawings/drawing%d.xml" % at] = "application/vnd.openxmlformats-officedocument.drawing+xml"
        if held:
            out["xl/worksheets/_rels/sheet%d.xml.rels" % at] = relations(held)
    for part in parts:
        out[part[0]] = part[-1]
        if len(part) == 3:
            kinds[part[0]] = part[1]
    count = len(sheets)
    out["xl/workbook.xml"] = HEAD + (
        '<workbook xmlns="%s" xmlns:r="%s"><bookViews><workbookView xWindow="0" yWindow="0" windowWidth="20000" windowHeight="12000"/></bookViews>'
        '<sheets>%s</sheets><definedNames>%s</definedNames>%s<extLst>%s</extLst></workbook>' % (
            MAIN, REL, "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (s.name, i, i) for i, s in enumerate(sheets, 1)),
            "".join('<definedName name="%s">#N/A</definedName>' % name for name in sorted(names)), pivots, extensions))
    out["xl/_rels/workbook.xml.rels"] = relations(
        [("rId%d" % i, REL + "/worksheet", "worksheets/sheet%d.xml" % i) for i in range(1, count + 1)]
        + [("rId%d" % (count + 1), REL + "/styles", "styles.xml"), ("rId%d" % (count + 2), REL + "/theme", "theme/theme1.xml")] + list(links))
    out["_rels/.rels"] = relations([("rId1", REL + "/officeDocument", "xl/workbook.xml")])
    out["[Content_Types].xml"] = HEAD + (
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" '
        'ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>%s</Types>'
        % "".join('<Override PartName="/%s" ContentType="%s"/>' % item for item in sorted(kinds.items())))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with zipfile.ZipFile(path, "w", zipfile.ZIP_STORED) as book:
        for name in ["[Content_Types].xml"] + sorted(k for k in out if k != "[Content_Types].xml"):
            book.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), out[name])


def slicers():
    """Five slicers of one filtered table: selection, no data, order, columns, a scroll bar, a style of the workbook's own."""
    data = [("Place", "Kind", "Size", "Day"),
            ("North", "Root", 3, "Mon"), ("South", "Fruit", 10, "Tue"), ("East", "Leaf", 2.5, "Sun"), ("West", "Leaf", 3, "Wed"),
            ("North", "Root", 7, "Fri"), ("South", "Fruit", 10, "Thu"), ("co-op", "Fruit", 12, "Sat"), ("coop", "Leaf", None, "Mon"),
            ("East", "Bark", 1000, "Tue"), ("West", None, 4, "Sun")]
    chosen = ("North", "South", "co-op")
    hidden = [at for at, row in enumerate(data[1:], 2) if row[0] not in chosen]
    source = Sheet("Table", rows(data, hidden=hidden), after='<tableParts count="1"><tablePart r:id="rId1"/></tableParts>')
    source.links = [("rId1", REL + "/table", "../tables/table1.xml")]
    names = data[0]
    parts = [("xl/tables/table1.xml", KIND + "table+xml", HEAD + (
        '<table xmlns="%s" id="1" name="Goods" displayName="Goods" ref="A1:D11" totalsRowShown="0"><autoFilter ref="A1:D11">'
        '<filterColumn colId="0"><filters>%s</filters></filterColumn></autoFilter><tableColumns count="4">%s</tableColumns></table>' % (
            MAIN, "".join('<filter val="%s"/>' % c for c in chosen),
            "".join('<tableColumn id="%d" name="%s"/>' % (i, n) for i, n in enumerate(names, 1)))))]
    # A cache for each column, and one for the first in the other direction.
    caches = [(name, name, i, "") for i, name in enumerate(names, 1)] + [("Place1", "Place", 1, ' sortOrder="descending"')]
    for at, (name, field, column, more) in enumerate(caches, 1):
        parts.append(("xl/slicerCaches/slicerCache%d.xml" % at, "application/vnd.ms-excel.slicerCache+xml", HEAD + (
            '<slicerCacheDefinition xmlns="%s" xmlns:x="%s" name="Slicer_%s" sourceName="%s"><extLst>'
            '<x:ext uri="{2F2917AC-EB37-4324-AD4E-5DD8C200BD13}" xmlns:x15="%s"><x15:tableSlicerCache tableId="1" column="%d"%s/></x:ext>'
            '</extLst></slicerCacheDefinition>' % (X14, MAIN, name, field, X15, column, more))))
    page = Sheet("Slicers", rows([("Five slicers",)]), after='<extLst>%s</extLst>' % ext(
        "3A4CF648-6AED-40f4-86FF-DC5316D8AED3", "x15", '<x14:slicerList xmlns:x14="%s"><x14:slicer r:id="rId2"/></x14:slicerList>' % X14))
    page.links = [("rId2", OFFICE + "2007/relationships/slicer", "../slicers/slicer1.xml")]
    listed = [
        ("Place", 'cache="Slicer_Place" caption="Place" rowHeight="254906"', (0, 2, 3, 14)),
        ("Kind", 'cache="Slicer_Kind" caption="Kind of goods" style="SlicerStyleDark2" rowHeight="254906"', (4, 2, 7, 11)),
        ("Size", 'cache="Slicer_Size" caption="Size" columnCount="3" style="SlicerStyleOther2" rowHeight="228600"', (0, 15, 5, 24)),
        ("Day", 'cache="Slicer_Day" startItem="2" caption="Day" columnCount="2" showCaption="0" style="SlicerStyleLight6" rowHeight="254906"', (6, 15, 10, 19)),
        ("Board", 'cache="Slicer_Place1" caption="A caption that is too long for it" style="Board" rowHeight="190500"', (0, 25, 3, 37))]
    for name, _, box in listed:
        page.frame(name, box)
    parts.append(("xl/slicers/slicer1.xml", "application/vnd.ms-excel.slicer+xml", HEAD + '<slicers xmlns="%s">%s</slicers>' % (
        X14, "".join('<slicer name="%s" %s/>' % (name, stated) for name, stated, _ in listed))))
    side = lambda name, line, colour: '<%s style="%s"><color rgb="FF%s"/></%s>' % (name, line, colour, name)
    solid = lambda colour: '<fill><patternFill patternType="solid"><fgColor rgb="FF%s"/><bgColor rgb="FF%s"/></patternFill></fill>' % (colour, colour)
    formats = '<dxfs count="2"><dxf>%s<border>%s</border></dxf><dxf><font><b/><i/><color rgb="FFFFFFFF"/><sz val="12"/><name val="Arial"/></font>%s</dxf></dxfs>' % (
        solid("FFF2CC"), "".join(side(n, "medium", "7F6000") for n in ("left", "right", "top", "bottom")), solid("7F6000"))
    tables = ('<tableStyle name="Board" pivot="0" table="0" count="6"><tableStyleElement type="wholeTable" dxfId="0"/>'
              '<tableStyleElement type="headerRow" dxfId="1"/></tableStyle>')
    looks = ext("46F421CA-312F-682f-3DD2-61675219B42D", "x14", '<x14:dxfs count="4">%s</x14:dxfs>' % "".join(
        '<dxf><font><color rgb="FF%s"/></font>%s<border>%s</border></dxf>' % (ink, solid(fill), "".join(side(n, "thin", "BF9000") for n in ("left", "right", "top", "bottom")))
        for ink, fill in (("000000", "FFD966"), ("404040", "FFFFFF"), ("808080", "FFE699"), ("A6A6A6", "F2F2F2"))))
    elements = "".join('<x14:slicerStyleElement type="%s" dxfId="%d"/>' % (kind, at) for at, kind in enumerate(
        ("selectedItemWithData", "unselectedItemWithData", "selectedItemWithNoData", "unselectedItemWithNoData")))
    looks += ext("EB79DEF2-80B8-43e5-95BD-54CBDDF9020C", "x14", (
        '<x14:slicerStyles defaultSlicerStyle="SlicerStyleLight1"><x14:slicerStyle name="Board"><x14:slicerStyleElements>%s'
        '</x14:slicerStyleElements></x14:slicerStyle></x14:slicerStyles>' % elements))
    count = len(caches)
    return dict(
        sheets=[source, page], style=styles(formats, (tables, looks)), parts=parts, names=["Slicer_" + c[0] for c in caches],
        extensions=ext("46BE6895-7355-4a93-B00E-2C351335B9C9", "x15", '<x15:slicerCaches xmlns:x14="%s">%s</x15:slicerCaches>' % (
            X14, "".join('<x14:slicerCache r:id="rId%d"/>' % (4 + at) for at in range(1, count + 1)))),
        links=[("rId%d" % (4 + at), OFFICE + "2007/relationships/slicerCache", "slicerCaches/slicerCache%d.xml" % at) for at in range(1, count + 1)])


def timelines():
    """A pivot table with a slicer, whose field has its name in other letters there, and three timelines of its days."""
    days = [("2025-11-15", 45976), ("2026-01-08", 46030), ("2026-02-13", 46066), ("2026-05-05", 46147), ("2026-09-17", 46282), ("2027-01-12", 46399)]
    regions = ["North", "South", "East", None]
    records = [(0, 0, 1), (1, 1, 2), (2, 2, 3), (3, 0, 4), (4, 3, 5), (5, 1, 6)]
    source = Sheet("Data", rows([("Day", "Region", "Amount")] + [(days[d][1], regions[r], a) for d, r, a in records], dates=(0,)))
    pivot = Sheet("Pivot", rows([("Region", "Sum of Amount"), ("East", 3), ("Up north", 4), ("Grand Total", 7)], first=3))
    pivot.links = [("rId1", REL + "/pivotTable", "../pivotTables/pivotTable1.xml")]
    page = Sheet("Board", rows([("A slicer and three timelines",)]), after='<extLst>%s%s</extLst>' % (
        ext("A8765BA9-456A-4dab-B4F3-ACF838C121DE", "x14", '<x14:slicerList><x14:slicer r:id="rId2"/></x14:slicerList>'),
        ext("7E03D99C-DC04-49d9-9315-930204A7B6E9", "x15", '<x15:timelineRefs><x15:timelineRef r:id="rId3"/></x15:timelineRefs>')))
    page.links = [("rId2", OFFICE + "2007/relationships/slicer", "../slicers/slicer1.xml"),
                  ("rId3", OFFICE + "2011/relationships/timeline", "../timelines/timeline1.xml")]
    page.frame("Region", (0, 2, 3, 12))
    listed = [("Months", 'caption="Months" level="2" selectionLevel="2" scrollPosition="2025-11-20T00:00:00"', (4, 2, 10, 12)),
              ("Days", 'caption="Days" showHeader="0" showHorizontalScrollbar="0" level="3" selectionLevel="1" scrollPosition="2026-06-24T00:00:00" '
                       'style="TimeSlicerStyleDark2"', (0, 13, 7, 21)),
              ("Years", 'caption="A caption that is too long" level="0" selectionLevel="3" style="TimeSlicerStyleLight6"', (8, 13, 10, 23))]
    for name, _, box in listed:
        page.frame(name, box, timeline=True)
    first, last = "2026-01-01", "2026-06-30"
    items = lambda values: "".join('<item%s/>' % v for v in values) + '<item t="default"/>'
    parts = [
        ("xl/pivotCache/pivotCacheDefinition1.xml", KIND + "pivotCacheDefinition+xml", HEAD + (
            '<pivotCacheDefinition xmlns="%s" xmlns:r="%s" r:id="rId1" refreshedBy="Rendlio" refreshedDate="46387" createdVersion="8" refreshedVersion="8" '
            'minRefreshableVersion="3" recordCount="6"><cacheSource type="worksheet"><worksheetSource ref="A1:C7" sheet="Data"/></cacheSource>'
            '<cacheFields count="3"><cacheField name="Day" numFmtId="164"><sharedItems containsSemiMixedTypes="0" containsNonDate="0" containsDate="1" '
            'containsString="0" minDate="2025-11-15T00:00:00" maxDate="2027-01-13T00:00:00" count="6">%s</sharedItems></cacheField>'
            '<cacheField name="Region" numFmtId="0"><sharedItems containsBlank="1" count="4">%s</sharedItems></cacheField>'
            '<cacheField name="Amount" numFmtId="0"><sharedItems containsSemiMixedTypes="0" containsString="0" containsNumber="1" containsInteger="1" '
            'minValue="1" maxValue="6"/></cacheField></cacheFields><extLst>%s</extLst></pivotCacheDefinition>' % (
                MAIN, REL, "".join('<d v="%sT00:00:00"/>' % text for text, _ in days),
                "".join('<s v="%s"/>' % r if r else "<m/>" for r in regions),
                ext("725AE2AE-9491-48be-B2B4-4EB974FC3084", "x14", '<x14:pivotCacheDefinition pivotCacheId="7"/>')))),
        ("xl/pivotCache/_rels/pivotCacheDefinition1.xml.rels", relations([("rId1", REL + "/pivotCacheRecords", "pivotCacheRecords1.xml")])),
        ("xl/pivotCache/pivotCacheRecords1.xml", KIND + "pivotCacheRecords+xml", HEAD + (
            '<pivotCacheRecords xmlns="%s" xmlns:r="%s" count="6">%s</pivotCacheRecords>' % (
                MAIN, REL, "".join('<r><x v="%d"/><x v="%d"/><n v="%d"/></r>' % record for record in records)))),
        ("xl/pivotTables/pivotTable1.xml", KIND + "pivotTable+xml", HEAD + (
            '<pivotTableDefinition xmlns="%s" name="Sales" cacheId="1" applyNumberFormats="0" applyBorderFormats="0" applyFontFormats="0" '
            'applyPatternFormats="0" applyAlignmentFormats="0" applyWidthHeightFormats="1" dataCaption="Values" updatedVersion="8" minRefreshableVersion="5" '
            'useAutoFormatting="1" itemPrintTitles="1" createdVersion="8" indent="0" multipleFieldFilters="0" rowHeaderCaption="Region">'
            '<location ref="A3:B6" firstHeaderRow="1" firstDataRow="1" firstDataCol="1"/><pivotFields count="3">'
            '<pivotField numFmtId="164" showAll="0"><items count="7">%s</items></pivotField>'
            '<pivotField axis="axisRow" showAll="0"><items count="5">%s</items></pivotField><pivotField dataField="1" showAll="0"/></pivotFields>'
            '<rowFields count="1"><field x="1"/></rowFields><rowItems count="3"><i><x/></i><i><x v="2"/></i><i t="grand"><x/></i></rowItems>'
            '<colItems count="1"><i/></colItems><dataFields count="1"><dataField name="Sum of Amount" fld="2" baseField="0" baseItem="0"/></dataFields>'
            '<filters count="1"><filter fld="0" type="dateBetween" evalOrder="-1" id="1" name="Day"><autoFilter ref="A1"><filterColumn colId="0">'
            '<customFilters and="1"><customFilter operator="greaterThanOrEqual" val="46023"/><customFilter operator="lessThanOrEqual" val="46203"/>'
            '</customFilters></filterColumn></autoFilter><extLst>%s</extLst></filter></filters></pivotTableDefinition>' % (
                MAIN, items(' x="%d"' % at for at in range(6)), items([' x="2"', ' h="1" x="1"', ' n="Up north" x="0"', ' x="3"']),
                ext("0605FD5F-26C8-4aeb-8148-2DB25E43C511", "x15", '<x15:pivotFilter useWholeDay="1"/>')))),
        ("xl/pivotTables/_rels/pivotTable1.xml.rels", relations([("rId1", REL + "/pivotCacheDefinition", "../pivotCache/pivotCacheDefinition1.xml")])),
        ("xl/slicerCaches/slicerCache1.xml", "application/vnd.ms-excel.slicerCache+xml", HEAD + (
            '<slicerCacheDefinition xmlns="%s" name="Slicer_Region" sourceName="REGION"><pivotTables><pivotTable tabId="2" name="Sales"/></pivotTables><data>'
            '<tabular pivotCacheId="7"><items count="4"><i x="2" s="1"/><i x="1"/><i x="0" s="1"/><i x="3" s="1" nd="1"/></items></tabular></data>'
            '</slicerCacheDefinition>' % X14)),
        ("xl/slicers/slicer1.xml", "application/vnd.ms-excel.slicer+xml", HEAD + (
            '<slicers xmlns="%s"><slicer name="Region" cache="Slicer_Region" caption="Region" style="SlicerStyleLight3" rowHeight="254906"/></slicers>' % X14)),
        ("xl/timelineCaches/timelineCache1.xml", "application/vnd.ms-excel.timelineCache+xml", HEAD + (
            '<timelineCacheDefinition xmlns="%s" name="Timeline_Day" sourceName="Day"><pivotTables><pivotTable tabId="2" name="Sales"/></pivotTables>'
            '<state minimalRefreshVersion="6" lastRefreshVersion="6" pivotCacheId="7" filterType="dateBetween"><selection startDate="%sT00:00:00" '
            'endDate="%sT00:00:00"/><bounds startDate="2025-01-01T00:00:00" endDate="2028-01-01T00:00:00"/></state></timelineCacheDefinition>'
            % (X15, first, last))),
        ("xl/timelines/timeline1.xml", "application/vnd.ms-excel.timeline+xml", HEAD + '<timelines xmlns="%s">%s</timelines>' % (
            X15, "".join('<timeline name="%s" cache="Timeline_Day" %s/>' % (name, stated) for name, stated, _ in listed)))]
    return dict(
        sheets=[source, pivot, page], style=styles(), parts=parts, names=["Slicer_Region", "Timeline_Day"],
        pivots='<pivotCaches><pivotCache cacheId="1" r:id="rId6"/></pivotCaches>',
        extensions=ext("BBE1A952-AA13-448e-AADC-164F8A28A991", "x14", '<x14:slicerCaches><x14:slicerCache r:id="rId7"/></x14:slicerCaches>')
        + ext("D0CA8CA8-9F24-4464-BF8E-62219DCF47F9", "x15", '<x15:timelineCacheRefs><x15:timelineCacheRef r:id="rId8"/></x15:timelineCacheRefs>'),
        links=[("rId6", REL + "/pivotCacheDefinition", "pivotCache/pivotCacheDefinition1.xml"),
               ("rId7", OFFICE + "2007/relationships/slicerCache", "slicerCaches/slicerCache1.xml"),
               ("rId8", OFFICE + "2011/relationships/timelineCache", "timelineCaches/timelineCache1.xml")])


if __name__ == "__main__":
    for fixture, make in (("LAY/slicers", slicers), ("LAY/timelines", timelines)):
        write(os.path.join(sys.argv[1], fixture, "input.xlsx"), **make())
