"""FS-03 section 5.5 and FS-05 section 7.2: what Excel prints of a sheet that asks for black and white, for draft, or for both.

    python fs03-black-and-white.py author <dir>    # input.xlsx: the same sheet asked in four ways, and a chart sheet asked for both
    pwsh fs03-printed-grid.ps1 -Directory <dir>    # Excel's own PDF of it, input.pdf
    python fs03-black-and-white.py answers <dir>   # excel.json: the colours on Excel's pages
    python fs03-black-and-white.py look <dir>      # look.png: the places on Excel's pages, to see that each lies where it should

A place is a rectangle in points from the top left of the page. Its colour is the mean over it at 288 dots per inch, so that a
pattern of black dots counts as the grey it comes to; a place in the bars of a chart holds whole tiles of six points.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import json
import os
import struct
import sys
import zipfile
import zlib
from xml.sax.saxutils import escape

HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
BUILD = "16.0.20625"
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/"
DRAWINGML = "http://schemas.openxmlformats.org/drawingml/2006/main"
CHART = "http://schemas.openxmlformats.org/drawingml/2006/chart"
SHEET_DRAWING = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"
MICROSOFT = "http://schemas.microsoft.com/office/"

# The four sheets and the attributes of their pageSetup.
SHEETS = {"colour": "", "black-and-white": 'blackAndWhite="1"', "draft": 'draft="1"', "both": 'blackAndWhite="1" draft="1"'}
CHART_SHEET = "chart-sheet"

# name: x, y, width, height on the page of each of the four sheets. Of a line it is the darkest dot that counts.
PLACES = {
    "solid fill": (150, 86, 30, 9), "pattern fill": (90, 173, 36, 9), "gradient fill": (194, 173, 36, 9), "rule's fill": (452, 144, 24, 9),
    "colour scale": (90, 144, 24, 9), "data bar": (243, 145, 18, 7), "icon": (348, 146, 6, 6), "sparkline": (313.5, 176, 2.5, 6),
    "shape": (110, 222, 24, 12), "gradient shape": (182, 206, 48, 30), "pattern shape": (279, 208, 48, 28), "grouped shape": (182, 279, 36, 28),
    "picture, left": (84, 279, 24, 28), "picture, right": (120, 279, 24, 28), "grouped picture": (240, 279, 20, 28),
}
LINES = {
    "thin border": (90, 111, 30, 3), "thick border": (194, 110, 30, 5), "double border": (300, 110, 30, 5), "border in the background's colour": (406, 110, 30, 5),
    "border against one in the background's colour": (458, 110, 30, 5), "gridline": (90, 198.5, 30, 2.5),
    "gridline under a fill": (134.5, 86, 3, 9), "line of the headings": (38, 96, 6, 4), "line of a shape": (90, 202.5, 30, 2), "arrow": (370, 219, 30, 5),
}


def bars(chart, left, width, count, y):
    """A place inside each bar, as wide and as high as whole tiles of Excel's patterns, which are 6 points."""
    return {"%s, bar %d" % (chart, at + 1): (round(left + width * (at + 0.5) - 12, 1), y, 24, 36) for at in range(count)}


PLACES |= bars("columns", 94.6, 63.87, 6, 366) | bars("chart with a style", 93.1, 128.3, 3, 480) | bars("inverted bars", 97.8, 76.04, 5, 690)
LINES |= {"edge of a column": (185, 354, 6, 4.5), "edge in a chart with a style": (283, 466.5, 6, 4), "line that states nothing": (280, 577, 12, 7), "line in green": (280, 605.5, 12, 7),
          "edge of an inverted bar": (132, 733.2, 6, 4.5)}
CHART_PLACES = bars("columns", 62, 113.83, 6, 300)
CHART_LINES = {"edge of a column": (229, 137.5, 6, 4.5), "axis": (229, 509, 6, 4)}

FONTS = [("000000", ""), ("FFFFFF", "<b/>"), ("FF0000", ""), ("0563C1", "<u/>"), ("00B050", "")]


def solid(colour):
    return '<fill><patternFill patternType="solid"><fgColor rgb="FF%s"/></patternFill></fill>' % colour


def borders(*sides):
    return "<border>%s</border>" % "".join(
        '<%s style="%s"><color %s/></%s>' % (side, style, 'indexed="65"' if colour == BACKGROUND else 'rgb="FF%s"' % colour, side) if style else "<%s/>" % side
        for side, (style, colour) in zip(("left", "right", "top", "bottom"), sides))


FILLS = ['<fill><patternFill patternType="none"/></fill>', '<fill><patternFill patternType="gray125"/></fill>', solid("1F3864"),
         '<fill><patternFill patternType="darkGrid"><fgColor rgb="FFFF0000"/><bgColor rgb="FFFFFF00"/></patternFill></fill>',
         '<fill><gradientFill degree="90"><stop position="0"><color rgb="FFFF0000"/></stop><stop position="1"><color rgb="FF0000FF"/></stop></gradientFill></fill>']
NONE = ("", "")
# The system's background, which is not any other white: Excel writes it between the cells of its older pivot tables.
BACKGROUND = "background"
BORDERS = ["<border/>"] + [borders(NONE, NONE, side, NONE) for side in (("thin", "FF0000"), ("thick", "0070C0"), ("double", "00B050"), ("thin", BACKGROUND))]
BORDERS.append(borders(NONE, NONE, NONE, ("thick", BACKGROUND)))

# font, fill, border, number format
STYLES = {"plain": (0, 0, 0, 0), "white": (1, 2, 0, 0), "red": (2, 0, 0, 0), "link": (3, 0, 0, 0), "green": (4, 0, 0, 0), "negative": (0, 0, 0, 164),
          "pattern": (0, 3, 0, 0), "gradient": (0, 4, 0, 0), "thin": (0, 0, 1, 0), "thick": (0, 0, 2, 0), "double": (0, 0, 3, 0), "background": (0, 0, 4, 0), "background below": (0, 0, 5, 0)}


def styles():
    xfs = "".join('<xf numFmtId="%d" fontId="%d" fillId="%d" borderId="%d" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1"/>' % (n, f, l, b)
                  for f, l, b, n in STYLES.values())
    return HEAD + (
        '<styleSheet xmlns="%s"><numFmts count="1"><numFmt numFmtId="164" formatCode="0;[Red]-0"/></numFmts><fonts count="%d">%s</fonts><fills count="%d">%s</fills>'
        '<borders count="%d">%s</borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="%d">%s</cellXfs>'
        '<dxfs count="1"><dxf><font><color rgb="FFFFFFFF"/></font><fill><patternFill><bgColor rgb="FFC00000"/></patternFill></fill></dxf></dxfs></styleSheet>') % (
        MAIN, len(FONTS), "".join('<font>%s<sz val="11"/><color rgb="FF%s"/><name val="Calibri"/><family val="2"/></font>' % (more, colour) for colour, more in FONTS),
        len(FILLS), "".join(FILLS), len(BORDERS), "".join(BORDERS), len(STYLES), xfs)


def cell(ref, style, text=None, value=None):
    at = '<c r="%s" s="%d"' % (ref, list(STYLES).index(style))
    if text is not None:
        return at + ' t="inlineStr"><is><t>%s</t></is></c>' % escape(text)
    return at + ("/>" if value is None else "><v>%s</v></c>" % value)


ROWS = {
    2: [cell("B2", "white", "white"), cell("C2", "white"), cell("D2", "red", "red"), cell("F2", "link", "link"), cell("H2", "negative", value=-12), cell("I2", "green", "green")],
    3: [cell("I3", "background below")],
    4: [cell("B4", "thin"), cell("D4", "thick"), cell("F4", "double"), cell("H4", "background"), cell("I4", "thin")],
    6: [cell("B6", "plain", value=1), cell("C6", "plain", value=2), cell("E6", "plain", value=8), cell("F6", "plain", value=9), cell("G6", "plain", value=7), cell("I6", "plain", value=5)],
    8: [cell("B8", "pattern"), cell("D8", "gradient")],
}
RULES = (
    '<conditionalFormatting sqref="B6:C6"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="FFF8696B"/><color rgb="FF63BE7B"/></colorScale></cfRule></conditionalFormatting>'
    '<conditionalFormatting sqref="E6:F6"><cfRule type="dataBar" priority="2"><dataBar><cfvo type="num" val="0"/><cfvo type="num" val="10"/><color rgb="FF638EC6"/></dataBar></cfRule></conditionalFormatting>'
    '<conditionalFormatting sqref="G6"><cfRule type="iconSet" priority="3"><iconSet iconSet="3TrafficLights1"><cfvo type="percent" val="0"/><cfvo type="num" val="3"/><cfvo type="num" val="6"/></iconSet></cfRule></conditionalFormatting>'
    '<conditionalFormatting sqref="I6"><cfRule type="cellIs" dxfId="0" priority="4" operator="equal"><formula>5</formula></cfRule></conditionalFormatting>')
SPARKLINE = (
    '<extLst><ext xmlns:x14="%sspreadsheetml/2009/9/main" uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}"><x14:sparklineGroups xmlns:xm="%sexcel/2006/main"><x14:sparklineGroup type="column">'
    "<x14:colorSeries rgb=\"FFC00000\"/><x14:sparklines><x14:sparkline><xm:f>'%%s'!B6:I6</xm:f><xm:sqref>F8</xm:sqref></x14:sparkline></x14:sparklines></x14:sparklineGroup></x14:sparklineGroups></ext></extLst>"
) % (MICROSOFT, MICROSOFT)
# The middle section changes its look after its first text; the other two do not.
HEADER = "&L&K0000FFblue&C&K0000FFblue &Bbold&R&K00B050&Bgreen"


def rgb(colour, alpha=""):
    return '<a:solidFill><a:srgbClr val="%s">%s</a:srgbClr></a:solidFill>' % (colour, alpha)


def line(fill, points=0.0):
    return "<a:ln%s>%s</a:ln>" % (' w="%d"' % (points * 12700) if points else "", fill)


NO_FILL = "<a:noFill/>"


def png():
    rows = b"".join(b"\0" + b"".join(bytes((220, 40, 40) if x < 30 else (40, 160, 60)) for x in range(60)) for _ in range(40))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 60, 40, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


class Drawing:
    """The anchors of one sheet; places are in points of the sheet, whose A1 begins at 0, 0."""

    def __init__(self):
        self.number, self.anchors = 1, ""

    def frame(self, x, y, w, h, content):
        x, y, w, h = (round(v * 12700) for v in (x, y, w, h))
        self.anchors += '<xdr:absoluteAnchor><xdr:pos x="%d" y="%d"/><xdr:ext cx="%d" cy="%d"/>%s<xdr:clientData/></xdr:absoluteAnchor>' % (x, y, w, h, content)

    def shape(self, x, y, w, h, look, text="", geometry="rect"):
        self.number += 1
        body = '<xdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US" sz="1100">%s</a:rPr><a:t>%s</a:t></a:r></a:p></xdr:txBody>' % (rgb("FFFF00"), text) if text else ""
        return ('<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="%d" name="Shape %d"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr>%s<a:prstGeom prst="%s"><a:avLst/></a:prstGeom>%s</xdr:spPr>%s</xdr:sp>'
                % (self.number, self.number, box(x, y, w, h), geometry, look, body))

    def picture(self, x, y, w, h):
        self.number += 1
        return ('<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="%d" name="Picture %d"/><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>'
                '<xdr:spPr>%s<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic>') % (self.number, self.number, box(x, y, w, h))

    def group(self, x, y, w, h, members):
        self.number += 1
        plain = box(x, y, w, h)
        return ('<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="%d" name="Group %d"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr>%s</xdr:grpSpPr>%s</xdr:grpSp>'
                % (self.number, self.number, plain.replace("</a:xfrm>", plain[len("<a:xfrm>"):].replace("a:off", "a:chOff").replace("a:ext ", "a:chExt ")), members))

    def chart(self, relationship):
        self.number += 1
        return ('<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="%d" name="Chart %d"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>'
                '<a:graphic><a:graphicData uri="%s"><c:chart xmlns:c="%s" r:id="rId%d"/></a:graphicData></a:graphic></xdr:graphicFrame>') % (self.number, self.number, CHART, CHART, relationship)

    def xml(self):
        return HEAD + '<xdr:wsDr xmlns:xdr="%s" xmlns:a="%s" xmlns:r="%s">%s</xdr:wsDr>' % (SHEET_DRAWING, DRAWINGML, OFFICE, self.anchors)


def box(x, y, w, h):
    return '<a:xfrm><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></a:xfrm>' % tuple(round(v * 12700) for v in (x, y, w, h))


def properties(look):
    return "<c:spPr>%s</c:spPr>" % look if look else ""


# Excel reads the values of a chart again from their cells: they stand in a row each on a hidden sheet.
VALUES = [(8,), (4, 4, 4), (8, 8, 8), (-8,)]


def series(index, values, look="", more=""):
    row = VALUES.index(values) + 1
    cache = "".join('<c:pt idx="%d"><c:v>%s</c:v></c:pt>' % (i, v) for i, v in enumerate(values))
    return ('<c:ser><c:idx val="%d"/><c:order val="%d"/>%s%s<c:val><c:numRef><c:f>data!$A$%d:$%s$%d</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="%d"/>%s</c:numCache></c:numRef></c:val></c:ser>'
            % (index, index, properties(look), more, row, "ABC"[len(values) - 1], row, len(values), cache))


SCHEME = '<a:solidFill><a:schemeClr val="%s"/></a:solidFill>'
LOOK = NO_FILL + line(NO_FILL) + "<a:effectLst/>"
# Excel knows the look of its style again only where the text of an axis states all of these.
TEXT = ('<c:txPr><a:bodyPr rot="-60000000" spcFirstLastPara="1" vertOverflow="ellipsis" vert="horz" wrap="square" anchor="ctr" anchorCtr="1"/><a:lstStyle/><a:p><a:pPr>'
        '<a:defRPr sz="900" kern="1200">%s<a:latin typeface="+mn-lt"/><a:ea typeface="+mn-ea"/><a:cs typeface="+mn-cs"/></a:defRPr></a:pPr><a:endParaRPr lang="en-US"/></a:p></c:txPr>') % rgb("7030A0")


def chart(plots, styled=False, ends=(0, 10)):
    """`plots`: (element, series). `styled`: every element states its look, as an Excel since 2013 writes it. `ends`: the value axis."""
    look, text = (properties(LOOK), TEXT) if styled else ("", "")
    body = ""
    for element, members in plots:
        body += ('<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>%s<c:gapWidth val="0"/>%s</c:barChart>' if element == "bar"
                 else '<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>%s<c:marker val="1"/>%s</c:lineChart>') % ("".join(members), '<c:axId val="1"/><c:axId val="2"/>')
    axis = '<c:%s><c:axId val="%d"/><c:scaling><c:orientation val="minMax"/>%s</c:scaling><c:delete val="0"/><c:axPos val="%s"/><c:numFmt formatCode="General" sourceLinked="0"/><c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="low"/>%s%s<c:crossAx val="%d"/></c:%s>'
    body += axis % ("catAx", 1, "", "b", look, text, 2, "catAx") + axis % ("valAx", 2, '<c:max val="%d"/><c:min val="%d"/>' % ends[::-1], "l", look, text, 1, "valAx") + look
    return HEAD + (
        '<c:chartSpace xmlns:c="%s" xmlns:a="%s" xmlns:r="%s"><c:roundedCorners val="0"/><c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/>%s</c:plotArea><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart>%s</c:chartSpace>') % (
        CHART, DRAWINGML, OFFICE, body, look + text)


CHARTS = [
    # Five series that state nothing and one that is red.
    chart([("bar", [series(k, (8,)) for k in range(5)] + [series(5, (8,), rgb("FF0000"))])]),
    # As Excel writes a chart: the colours of its style are stated and count as if they were not; the green is somebody's own.
    chart([("bar", [series(0, (8,), SCHEME % "accent1" + line(NO_FILL) + "<a:effectLst/>"), series(1, (8,), SCHEME % "accent2" + line(NO_FILL) + "<a:effectLst/>"),
                    series(2, (8,), rgb("00B050") + line(NO_FILL) + "<a:effectLst/>")])], styled=True),
    # Lines: one that states nothing and one that is green.
    chart([("line", [series(0, (8, 8, 8), more='<c:marker><c:symbol val="none"/></c:marker>'), series(1, (4, 4, 4), line(rgb("00B050"), 3), '<c:marker><c:symbol val="none"/></c:marker>')])]),
    # Bars below zero that are inverted: four that state nothing and one that is red.
    chart([("bar", [series(k, (-8,), more='<c:invertIfNegative val="1"/>') for k in range(4)] + [series(4, (-8,), rgb("FF0000"), '<c:invertIfNegative val="1"/>')])], ends=(-10, 0)),
]


def author(directory):
    os.makedirs(directory, exist_ok=True)
    repository = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
    with zipfile.ZipFile(os.path.join(repository, "spec", "fixtures", "REAL", "sales-report", "input.xlsx")) as real:
        parts = {name: real.read("xl/charts/%s1.xml" % name) for name in ("style", "colors")}
        theme = real.read("xl/theme/theme1.xml")

    drawing = Drawing()
    drawing.frame(24, 135, 60, 36, drawing.shape(24, 135, 60, 36, rgb("FF0000") + line(rgb("0000FF"), 3), "text"))
    stops = '<a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst><a:lin ang="5400000" scaled="0"/></a:gradFill>'
    drawing.frame(120, 135, 60, 36, drawing.shape(120, 135, 60, 36, stops + line(NO_FILL)))
    pattern = '<a:pattFill prst="wdUpDiag"><a:fgClr><a:srgbClr val="C00000"/></a:fgClr><a:bgClr><a:srgbClr val="FFFF99"/></a:bgClr></a:pattFill>'
    drawing.frame(216, 135, 60, 36, drawing.shape(216, 135, 60, 36, pattern + line(NO_FILL)))
    drawing.frame(306, 153, 60, 0, drawing.shape(306, 153, 60, 0, line(rgb("C00000"), 2) , geometry="line"))
    drawing.frame(24, 207, 72, 36, drawing.picture(24, 207, 72, 36))
    drawing.frame(120, 207, 120, 36, drawing.group(120, 207, 120, 36, drawing.shape(120, 207, 48, 36, rgb("0070C0") + line(NO_FILL)) + drawing.picture(180, 207, 60, 36)))
    for index in range(len(CHARTS)):
        drawing.frame(12, 262 + index * 112, 420, 108, drawing.chart(index + 2))

    relationship = '<Relationship Id="rId%d" Type="%s" Target="%s"/>'
    relationships = HEAD + '<Relationships xmlns="' + PACKAGE + 'relationships">%s</Relationships>'
    spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.%s+xml"
    types = {"/xl/workbook.xml": spreadsheet % "sheet.main", "/xl/styles.xml": spreadsheet % "styles", "/xl/theme/theme1.xml": "application/vnd.openxmlformats-officedocument.theme+xml",
             "/docProps/core.xml": "application/vnd.openxmlformats-package.core-properties+xml", "/xl/chartsheets/sheet1.xml": spreadsheet % "chartsheet"}
    files = {}
    for number, (name, attributes) in enumerate(SHEETS.items(), 1):
        files["xl/worksheets/sheet%d.xml" % number] = HEAD + (
            '<worksheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="1" width="4.7109375" customWidth="1"/></cols><sheetData>%s</sheetData>%s'
            '<printOptions headings="1" gridLines="1"/><pageMargins left="0.5" right="0.5" top="0.75" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="portrait" %s/><headerFooter><oddHeader>%s</oddHeader></headerFooter><drawing r:id="rId1"/>%s</worksheet>') % (
            MAIN, OFFICE, "".join('<row r="%d">%s</row>' % (row, "".join(cells)) for row, cells in ROWS.items()), RULES, attributes, escape(HEADER), SPARKLINE % name)
        files["xl/worksheets/_rels/sheet%d.xml.rels" % number] = relationships % (relationship % (1, OFFICE + "/drawing", "../drawings/drawing%d.xml" % number))
        files["xl/drawings/drawing%d.xml" % number] = drawing.xml()
        links = relationship % (1, OFFICE + "/image", "../media/image1.png")
        for index in range(len(CHARTS)):
            part = (number - 1) * len(CHARTS) + index + 1
            links += relationship % (index + 2, OFFICE + "/chart", "../charts/chart%d.xml" % part)
        files["xl/drawings/_rels/drawing%d.xml.rels" % number] = relationships % links
        types["/xl/worksheets/sheet%d.xml" % number] = spreadsheet % "worksheet"
        types["/xl/drawings/drawing%d.xml" % number] = "application/vnd.openxmlformats-officedocument.drawing+xml"

    files["xl/chartsheets/sheet1.xml"] = HEAD + (
        '<chartsheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews><pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
        '<pageSetup paperSize="9" orientation="landscape" %s/><drawing r:id="rId1"/></chartsheet>') % (MAIN, OFFICE, SHEETS["both"])
    files["xl/chartsheets/_rels/sheet1.xml.rels"] = relationships % (relationship % (1, OFFICE + "/drawing", "../drawings/drawing5.xml"))
    alone = Drawing()
    alone.frame(0, 0, 720, 500, alone.chart(1))
    last = len(SHEETS) * len(CHARTS) + 1
    files["xl/drawings/drawing5.xml"] = alone.xml()
    files["xl/drawings/_rels/drawing5.xml.rels"] = relationships % (relationship % (1, OFFICE + "/chart", "../charts/chart%d.xml" % last))
    types["/xl/drawings/drawing5.xml"] = "application/vnd.openxmlformats-officedocument.drawing+xml"
    for part in range(1, last + 1):
        kind = 0 if part == last else (part - 1) % len(CHARTS)
        files["xl/charts/chart%d.xml" % part] = CHARTS[kind]
        types["/xl/charts/chart%d.xml" % part] = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml"
        if kind == 1:
            links = ""
            for at, (name, what) in enumerate((("style", "chartStyle"), ("colors", "chartColorStyle")), 1):
                files["xl/charts/%s%d.xml" % (name, part)] = parts[name]
                types["/xl/charts/%s%d.xml" % (name, part)] = "application/vnd.ms-office.%s+xml" % what.lower()
                links += relationship % (at, MICROSOFT + "2011/relationships/" + what, "%s%d.xml" % (name, part))
            files["xl/charts/_rels/chart%d.xml.rels" % part] = relationships % links

    files["xl/worksheets/sheet5.xml"] = HEAD + '<worksheet xmlns="%s"><sheetData>%s</sheetData></worksheet>' % (
        MAIN, "".join('<row r="%d">%s</row>' % (row, "".join('<c r="%s%d"><v>%d</v></c>' % (column, row, value) for column, value in zip("ABC", values))) for row, values in enumerate(VALUES, 1)))
    types["/xl/worksheets/sheet5.xml"] = spreadsheet % "worksheet"
    names = list(SHEETS) + [CHART_SHEET]
    files["xl/workbook.xml"] = HEAD + '<workbook xmlns="%s" xmlns:r="%s"><bookViews><workbookView/></bookViews><sheets>%s<sheet name="data" sheetId="6" state="hidden" r:id="rId8"/></sheets><calcPr calcMode="manual"/></workbook>' % (
        MAIN, OFFICE, "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (name, at, at) for at, name in enumerate(names, 1)))
    files["xl/_rels/workbook.xml.rels"] = relationships % (
        "".join(relationship % (at, OFFICE + "/worksheet", "worksheets/sheet%d.xml" % at) for at in range(1, len(SHEETS) + 1))
        + relationship % (8, OFFICE + "/worksheet", "worksheets/sheet5.xml") + relationship % (5, OFFICE + "/chartsheet", "chartsheets/sheet1.xml") + relationship % (6, OFFICE + "/styles", "styles.xml") + relationship % (7, OFFICE + "/theme", "theme/theme1.xml"))
    files["xl/styles.xml"], files["xl/theme/theme1.xml"], files["xl/media/image1.png"] = styles(), theme, png()
    files["docProps/core.xml"] = HEAD + '<cp:coreProperties xmlns:cp="%smetadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:creator>Rendlio</dc:creator></cp:coreProperties>' % PACKAGE
    files["_rels/.rels"] = relationships % (relationship % (1, OFFICE + "/officeDocument", "xl/workbook.xml") + relationship % (2, PACKAGE + "relationships/metadata/core-properties", "docProps/core.xml"))
    files["[Content_Types].xml"] = HEAD + '<Types xmlns="%scontent-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/>%s</Types>' % (
        PACKAGE, "".join('<Override PartName="%s" ContentType="%s"/>' % item for item in types.items()))

    with zipfile.ZipFile(os.path.join(directory, "input.xlsx"), "w", zipfile.ZIP_STORED) as package:
        for name in sorted(files, key=lambda part: (part != "[Content_Types].xml", part)):
            data = files[name]
            package.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), data if isinstance(data, bytes) else data.encode("utf-8"))


def pages(directory):
    import pymupdf

    with pymupdf.open(os.path.join(directory, "input.pdf")) as document:
        if len(document) != len(SHEETS) + 1:
            sys.exit("%d pages, and one was to be expected of each sheet" % len(document))
        for name, page in zip(list(SHEETS) + [CHART_SHEET], document):
            yield (name, page, *((CHART_PLACES, CHART_LINES) if name == CHART_SHEET else (PLACES, LINES)))


def dots(page, place):
    import pymupdf

    x, y, w, h = place
    data = page.get_pixmap(dpi=288, clip=pymupdf.Rect(x, y, x + w, y + h), alpha=False).samples
    return list(zip(data[0::3], data[1::3], data[2::3]))


def mean(seen):
    return "%02X%02X%02X" % tuple(round(sum(channel) / len(seen)) for channel in zip(*seen))


def darkest(seen):
    return "%02X%02X%02X" % min(seen, key=lambda dot: (2126 * dot[0] + 7152 * dot[1] + 722 * dot[2], dot))


def answers(directory):
    sheets = {}
    for name, page, places, lines in pages(directory):
        spans = [span for block in page.get_text("dict")["blocks"] if block["type"] == 0 for line in block["lines"] for span in line["spans"]]
        sheets[name] = {
            "texts": sorted([span["text"].strip(), "%06X" % span["color"]] for span in spans if span["text"].strip()),
            "places": {place: [*rectangle, mean(dots(page, rectangle))] for place, rectangle in places.items()},
            "lines": {place: [*rectangle, darkest(dots(page, rectangle))] for place, rectangle in lines.items()},
        }
    with open(os.path.join(directory, "excel.json"), "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps({"build": BUILD, "sheets": sheets}, separators=(",", ":")).replace('],"', '],\n"') + "\n")


def look(directory):
    for name, page, places, lines in pages(directory):
        for x, y, w, h in [*places.values(), *lines.values()]:
            page.draw_rect((x, y, x + w, y + h), color=(1, 0, 1), width=0.4)
        page.get_pixmap(dpi=110).save(os.path.join(directory, "look-%s.png" % name))


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("author", "answers", "look"):
        sys.exit(__doc__)
    {"author": author, "answers": answers, "look": look}[sys.argv[1]](sys.argv[2])
