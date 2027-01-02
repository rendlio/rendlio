"""FS-19: what Excel makes of a shape's colours, lines, text and place, read out of Excel's own PDF.

    python fs19-shapes.py author <dir>     # the probe workbooks, one per question, into <dir>/in
    python fs19-shapes.py export <dir>     # Excel's PDF of every workbook in <dir>/in, into <dir>/out
    python fs19-shapes.py spec <dir>       # the three workbooks of spec/fixtures made here, into <dir>/<area>/<name>
    python fs19-shapes.py fixtures <dir>   # the five shape workbooks of spec/fixtures/LAY into <dir>/in, to export them
    python fs19-shapes.py score <dir>      # how alike every frame of the five is in <dir>/out and in ours, <dir>/ours

One Excel serves everybody on a computer: take a turn for `export`. It starts an Excel of its own, never shows it
and ends that one process. Needs PyMuPDF and numpy to score. Dev-time tooling: no gate depends on it.

The theme's twelve colours all differ from each other, and its three line styles differ in width, colour, dash, cap
and join, so every reading says where it came from.
"""

import os
import re
import subprocess
import sys
import zipfile

EMU = 12700
A = "http://schemas.openxmlformats.org/drawingml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/relationships"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

THEME = dict(dk1="203040", lt1="F0E8D8", dk2="702010", lt2="B0D0C0", accent1="4472C4", accent2="ED7D31", accent3="A05AC8",
             accent4="C8A028", accent5="28A0A0", accent6="5A8C28", hlink="0563C1", folHlink="954F72")

NO_LINE = "<a:ln><a:noFill/></a:ln>"
NO_FILL = "<a:noFill/>"


def rgb(value):
    return '<a:solidFill><a:srgbClr val="%s"/></a:solidFill>' % value


def scheme(name, *transforms):
    return '<a:solidFill><a:schemeClr val="%s">%s</a:schemeClr></a:solidFill>' % (name, "".join(transforms))


def step(element, value=None):
    return "<a:%s/>" % element if value is None else '<a:%s val="%d"/>' % (element, value)


def style(line=0, fill=0, effect=0, font="minor", text='<a:schemeClr val="dk1"/>', colour='<a:schemeClr val="accent2"/>'):
    return ('<xdr:style><a:lnRef idx="%d">%s</a:lnRef><a:fillRef idx="%d">%s</a:fillRef><a:effectRef idx="%d">%s'
            '</a:effectRef><a:fontRef idx="%s">%s</a:fontRef></xdr:style>') % (line, colour, fill, colour, effect, colour, font, text)


def body(paragraphs, properties="", levels=""):
    return ('<xdr:txBody><a:bodyPr vertOverflow="overflow" horzOverflow="overflow" %s/><a:lstStyle>%s</a:lstStyle>%s</xdr:txBody>'
            % (properties, levels, paragraphs))


def para(text, run="", properties=""):
    return "<a:p>%s<a:r><a:rPr lang=\"en-US\"%s</a:rPr><a:t>%s</a:t></a:r></a:p>" % (properties, run or ">", text)


class Page:
    """One sheet: its drawing, and what else it needs."""

    def __init__(self, name, cells="", options="", after=""):
        self.name, self.cells, self.options, self.after = name, cells, options, after
        self.frames, self.relations, self.names, self.number = [], [], [], 1
        self.links = []  # relationships of the sheet besides its drawing
        self.scale = 100  # what the sheet is printed at

    def _next(self, name):
        self.number += 1
        self.names.append(name)
        return self.number

    def shape(self, name, box, geometry="rect", fill="", line=NO_LINE, look="", text="", xfrm="", hidden="", kind="sp", guides=""):
        """The markup of an xdr:sp or an xdr:cxnSp whose own transform states the box."""
        x, y, w, h = (round(v * EMU) for v in box)
        number = self._next(name)
        properties = ('<xdr:spPr><a:xfrm%s><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></a:xfrm>%s%s%s</xdr:spPr>%s'
                      % (xfrm, x, y, w, h,
                         geometry if geometry.startswith("<") else '<a:prstGeom prst="%s"><a:avLst>%s</a:avLst></a:prstGeom>' % (geometry, guides),
                         fill, line, look))
        if kind == "cxnSp":
            return ('<xdr:cxnSp macro=""><xdr:nvCxnSpPr><xdr:cNvPr id="%d" name="%s"%s/><xdr:cNvCxnSpPr/></xdr:nvCxnSpPr>%s</xdr:cxnSp>'
                    % (number, name, hidden, properties))
        return ('<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="%d" name="%s"%s/><xdr:cNvSpPr%s/></xdr:nvSpPr>%s%s</xdr:sp>'
                % (number, name, hidden, ' txBox="1"' if text else "", properties, text))

    def chart(self, name, box, part, xfrm="", hidden=""):
        x, y, w, h = (round(v * EMU) for v in box)
        number = self._next(name)
        relation = "rId%d" % (len(self.relations) + 1)
        self.relations.append((relation, REL + "/chart", "../charts/%s" % part))
        return ('<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="%d" name="%s"%s/><xdr:cNvGraphicFramePr/>'
                '</xdr:nvGraphicFramePr><xdr:xfrm%s><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></xdr:xfrm><a:graphic>'
                '<a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart '
                'xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" r:id="%s"/></a:graphicData></a:graphic>'
                '</xdr:graphicFrame>' % (number, name, hidden, xfrm, x, y, w, h, relation))

    def group(self, name, box, child, members, xfrm="", look=""):
        x, y, w, h = (round(v * EMU) for v in box)
        cx, cy, cw, ch = (round(v * EMU) for v in child)
        number = self._next(name)
        return ('<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="%d" name="%s"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm%s>'
                '<a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/><a:chOff x="%d" y="%d"/><a:chExt cx="%d" cy="%d"/></a:xfrm>'
                '%s</xdr:grpSpPr>%s</xdr:grpSp>' % (number, name, xfrm, x, y, w, h, cx, cy, cw, ch, look, "".join(members)))

    def absolute(self, box, content):
        x, y, w, h = (round(v * EMU) for v in box)
        self.frames.append('<xdr:absoluteAnchor><xdr:pos x="%d" y="%d"/><xdr:ext cx="%d" cy="%d"/>%s<xdr:clientData/></xdr:absoluteAnchor>'
                           % (x, y, w, h, content))

    def cells_anchor(self, start, end, content):
        """`start` and `end` are (column, points into it, row, points into it), counted from nought."""
        corner = "<xdr:col>%d</xdr:col><xdr:colOff>%d</xdr:colOff><xdr:row>%d</xdr:row><xdr:rowOff>%d</xdr:rowOff>"
        self.frames.append('<xdr:twoCellAnchor><xdr:from>%s</xdr:from><xdr:to>%s</xdr:to>%s<xdr:clientData/></xdr:twoCellAnchor>'
                           % (corner % (start[0], round(start[1] * EMU), start[2], round(start[3] * EMU)),
                              corner % (end[0], round(end[1] * EMU), end[2], round(end[3] * EMU)), content))

    def put(self, name, box, **more):
        """A frame of its own at an absolute place."""
        self.absolute(box, self.shape(name, box, **more))


THEME_PART = HEAD + (
    '<a:theme xmlns:a="%s" name="Probe"><a:themeElements><a:clrScheme name="Probe">%s</a:clrScheme><a:fontScheme name="Probe">'
    '<a:majorFont><a:latin typeface="Georgia"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont><a:minorFont><a:latin '
    'typeface="Verdana"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme><a:fmtScheme name="Probe"><a:fillStyleLst>'
    '%s%s<a:gradFill rotWithShape="1"><a:gsLst><a:gs pos="0"><a:schemeClr val="phClr"/></a:gs><a:gs pos="100000"><a:srgbClr '
    'val="FFFFFF"/></a:gs></a:gsLst><a:lin ang="0" scaled="0"/></a:gradFill></a:fillStyleLst><a:lnStyleLst>'
    '<a:ln w="12700" cap="flat" cmpd="sng" algn="ctr">%s<a:prstDash val="solid"/></a:ln>'
    '<a:ln w="25400" cap="rnd" cmpd="sng" algn="ctr">%s<a:prstDash val="sysDash"/><a:bevel/></a:ln>'
    '<a:ln w="63500" cap="sq" cmpd="dbl" algn="ctr">%s<a:prstDash val="solid"/><a:miter lim="800000"/><a:tailEnd type="oval"/></a:ln>'
    '</a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle>'
    '<a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst>%s%s%s</a:bgFillStyleLst></a:fmtScheme>'
    '</a:themeElements></a:theme>') % (
        A, "".join('<a:%s><a:srgbClr val="%s"/></a:%s>' % (k, v, k) for k, v in THEME.items()),
        scheme("phClr"), scheme("phClr", step("tint", 50000)),
        scheme("phClr"), scheme("phClr", step("shade", 95000), step("satMod", 105000)), scheme("phClr"),
        scheme("phClr"), scheme("phClr"), scheme("phClr"))

STYLES_PART = HEAD + (
    '<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="1"><font><sz val="11"/><name '
    'val="%s"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill '
    'patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
    '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" '
    'fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/>'
    '</cellStyles></styleSheet>')


def write(path, pages, normal="Arial", parts=(), names="", links=(), theme=THEME_PART, method=zipfile.ZIP_DEFLATED):
    """A workbook of these pages: the least that Excel opens without a word."""
    main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
    kinds = {"xl/workbook.xml": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
             "xl/styles.xml": "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml",
             "xl/theme/theme1.xml": "application/vnd.openxmlformats-officedocument.theme+xml"}
    out = {"xl/styles.xml": STYLES_PART % normal, "xl/theme/theme1.xml": theme}
    link = '<Relationship Id="%s" Type="%s" Target="%s"/>'
    relations = lambda items: HEAD + '<Relationships xmlns="%s">%s</Relationships>' % (PACKAGE, "".join(link % i for i in items))
    for at, page in enumerate(pages, 1):
        out["xl/worksheets/sheet%d.xml" % at] = HEAD + (
            '<worksheet xmlns="%s" xmlns:r="%s"><sheetFormatPr defaultRowHeight="15"/><sheetData>%s</sheetData>%s'
            '<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="1" %s'
            'orientation="portrait"/>%s</worksheet>'
            % (main, REL, page.cells, page.options, "" if page.scale == 100 else 'scale="%d" ' % page.scale,
               page.after if "<drawing " in page.after else page.after + '<drawing r:id="rId1"/>'))
        out["xl/worksheets/_rels/sheet%d.xml.rels" % at] = relations([("rId1", REL + "/drawing", "../drawings/drawing%d.xml" % at)] + page.links)
        out["xl/drawings/drawing%d.xml" % at] = HEAD + (
            '<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="%s" xmlns:r="%s">%s</xdr:wsDr>'
            % (A, REL, "".join(page.frames)))
        if page.relations:
            out["xl/drawings/_rels/drawing%d.xml.rels" % at] = relations(page.relations)
        kinds["xl/worksheets/sheet%d.xml" % at] = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"
        kinds["xl/drawings/drawing%d.xml" % at] = "application/vnd.openxmlformats-officedocument.drawing+xml"
    for name, kind, data in parts:
        out[name] = data
        if kind:
            kinds[name] = kind
    count = len(pages)
    out["xl/workbook.xml"] = HEAD + '<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets>%s</workbook>' % (
        main, REL, "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (p.name, i, i) for i, p in enumerate(pages, 1)), names)
    out["xl/_rels/workbook.xml.rels"] = relations(
        [("rId%d" % i, REL + "/worksheet", "worksheets/sheet%d.xml" % i) for i in range(1, count + 1)]
        + [("rId%d" % (count + 1), REL + "/styles", "styles.xml"), ("rId%d" % (count + 2), REL + "/theme", "theme/theme1.xml")] + list(links))
    out["_rels/.rels"] = relations([("rId1", REL + "/officeDocument", "xl/workbook.xml")])
    out["[Content_Types].xml"] = HEAD + (
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" '
        'ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>'
        '<Default Extension="png" ContentType="image/png"/>%s</Types>'
        % "".join('<Override PartName="/%s" ContentType="%s"/>' % item for item in sorted(kinds.items())))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with zipfile.ZipFile(path, "w", method) as book:
        for name in ["[Content_Types].xml"] + sorted(k for k in out if k != "[Content_Types].xml"):
            info = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            info.compress_type = method
            book.writestr(info, out[name])


ONE = '<row r="1"><c r="A1"><v>1</v></c></row>'

# --------------------------------------------------------------------------------------------------------------- colours

# ST_PresetColorVal, ECMA-376 Part 1 section 20.1.10.48.
PRESETS = """aliceBlue antiqueWhite aqua aquamarine azure beige bisque black blanchedAlmond blue blueViolet brown burlyWood cadetBlue
chartreuse chocolate coral cornflowerBlue cornsilk crimson cyan darkBlue darkCyan darkGoldenrod darkGray darkGrey darkGreen
darkKhaki darkMagenta darkOliveGreen darkOrange darkOrchid darkRed darkSalmon darkSeaGreen darkSlateBlue darkSlateGray
darkSlateGrey darkTurquoise darkViolet dkBlue dkCyan dkGoldenrod dkGray dkGrey dkGreen dkKhaki dkMagenta dkOliveGreen dkOrange
dkOrchid dkRed dkSalmon dkSeaGreen dkSlateBlue dkSlateGray dkSlateGrey dkTurquoise dkViolet deepPink deepSkyBlue dimGray dimGrey
dodgerBlue firebrick floralWhite forestGreen fuchsia gainsboro ghostWhite gold goldenrod gray grey green greenYellow honeydew
hotPink indianRed indigo ivory khaki lavender lavenderBlush lawnGreen lemonChiffon lightBlue lightCoral lightCyan
lightGoldenrodYellow lightGray lightGrey lightGreen lightPink lightSalmon lightSeaGreen lightSkyBlue lightSlateGray
lightSlateGrey lightSteelBlue lightYellow ltBlue ltCoral ltCyan ltGoldenrodYellow ltGray ltGrey ltGreen ltPink ltSalmon
ltSeaGreen ltSkyBlue ltSlateGray ltSlateGrey ltSteelBlue ltYellow lime limeGreen linen magenta maroon medAquamarine medBlue
medOrchid medPurple medSeaGreen medSlateBlue medSpringGreen medTurquoise medVioletRed mediumAquamarine mediumBlue mediumOrchid
mediumPurple mediumSeaGreen mediumSlateBlue mediumSpringGreen mediumTurquoise mediumVioletRed midnightBlue mintCream mistyRose
moccasin navajoWhite navy oldLace olive oliveDrab orange orangeRed orchid paleGoldenrod paleGreen paleTurquoise paleVioletRed
papayaWhip peachPuff peru pink plum powderBlue purple red rosyBrown royalBlue saddleBrown salmon sandyBrown seaGreen seaShell
sienna silver skyBlue slateBlue slateGray slateGrey snow springGreen steelBlue tan teal thistle tomato turquoise violet wheat
white whiteSmoke yellow yellowGreen""".split()

BASES = ("4472C4", "ED7D31", "5A8C28", "808080", "FFC000", "112233")

CHAINS = [
    [("satMod", 50000)], [("satMod", 105000)], [("satMod", 120000)], [("satMod", 200000)], [("satMod", 350000)],
    [("satOff", 20000)], [("satOff", -20000)], [("sat", 30000)],
    [("hueMod", 50000)], [("hueOff", 3600000)], [("hue", 7200000)], [("lum", 30000)], [("lumOff", 20000)], [("lumMod", 60000)],
    [("lumMod", 110000)], [("red", 20000)], [("green", 20000)], [("blue", 20000)], [("redMod", 50000)], [("greenMod", 50000)],
    [("blueMod", 50000)], [("redOff", 10000)], [("greenOff", 10000)], [("blueOff", 10000)],
    [("gray", None)], [("comp", None)], [("inv", None)], [("gamma", None)], [("invGamma", None)],
    [("tint", 20000)], [("tint", 40000)], [("tint", 60000)], [("tint", 80000)], [("shade", 20000)], [("shade", 40000)],
    [("shade", 60000)], [("shade", 80000)], [("shade", 95000)],
    [("tint", 40000), ("shade", 60000)], [("shade", 60000), ("tint", 40000)],
    [("lumMod", 60000), ("lumOff", 40000)], [("lumOff", 40000), ("lumMod", 60000)],
    [("lumMod", 20000), ("lumOff", 80000)], [("lumMod", 75000), ("lumOff", 25000)],
    [("lumMod", 50000), ("tint", 40000)], [("tint", 40000), ("lumMod", 50000)],
    [("lumMod", 50000), ("tint", 40000), ("lumOff", 20000)],
    [("satMod", 200000), ("lumMod", 50000)], [("lumMod", 50000), ("satMod", 200000)],
    # What the themes of Office 2007 to 2010, and of 2013 and later, state for their second and third styles.
    [("shade", 95000), ("satMod", 105000)], [("tint", 50000), ("satMod", 300000)], [("tint", 37000), ("satMod", 300000)],
    [("tint", 15000), ("satMod", 350000)], [("shade", 51000), ("satMod", 130000)], [("shade", 80000), ("satMod", 130000)],
    [("shade", 93000), ("satMod", 130000)], [("shade", 94000), ("satMod", 135000)],
    [("lumMod", 110000), ("satMod", 105000), ("tint", 67000)], [("lumMod", 105000), ("satMod", 103000), ("tint", 73000)],
    [("lumMod", 105000), ("satMod", 109000), ("tint", 81000)], [("satMod", 103000), ("lumMod", 102000), ("tint", 94000)],
    [("satMod", 110000), ("lumMod", 100000), ("shade", 100000)], [("lumMod", 99000), ("satMod", 120000), ("shade", 78000)],
]

ALPHAS = [[("alpha", 50000)], [("alpha", 33000)], [("alpha", 80000), ("alphaMod", 50000)], [("alpha", 80000), ("alphaOff", -20000)],
          [("alphaMod", 50000)], [("alphaOff", -20000)]]


def colour_cases():
    """(name, the colour element), in the order they are painted."""
    for name in list(THEME)[:4] + ["bg1", "tx1", "bg2", "tx2"] + list(THEME)[4:]:
        yield name, '<a:schemeClr val="%s"/>' % name
    for r, g, b in ((0, 0, 0), (100000, 100000, 100000), (50000, 50000, 50000), (20000, 50000, 80000), (1000, 3000, 10000)):
        yield "scrgb %d %d %d" % (r, g, b), '<a:scrgbClr r="%d" g="%d" b="%d"/>' % (r, g, b)
    for h, s, l in ((0, 100000, 50000), (7200000, 50000, 50000), (13000000, 30000, 70000), (20000000, 80000, 20000), (3000000, 0, 40000)):
        yield "hsl %d %d %d" % (h, s, l), '<a:hslClr hue="%d" sat="%d" lum="%d"/>' % (h, s, l)
    for name in PRESETS:
        yield "prst " + name, '<a:prstClr val="%s"/>' % name


def chain_text(chain):
    return " ".join(n if v is None else "%s=%d" % (n, v) for n, v in chain)


def chain_cases():
    for base in BASES:
        for chain in CHAINS:
            yield "%s %s" % (base, chain_text(chain)), '<a:srgbClr val="%s">%s</a:srgbClr>' % (base, "".join(step(*s) for s in chain))


def colours():
    pages = []
    for title, cases in (("Names", list(colour_cases())), ("Chains", list(chain_cases()))):
        page = Page(title, ONE)
        for at, (name, element) in enumerate(cases):
            page.put(name, (4 + 21.0 * (at % 24), 20 + 14 * (at // 24), 18, 11), fill="<a:solidFill>%s</a:solidFill>" % element)
        pages.append(page)
    page = Page("Alphas", ONE)
    for at, chain in enumerate(ALPHAS):
        page.put(chain_text(chain), (4 + 40 * at, 20, 30, 30),
                 fill='<a:solidFill><a:srgbClr val="4472C4">%s</a:srgbClr></a:solidFill>' % "".join(step(*s) for s in chain))
    # The four names where a shape spends a colour: a line, a run, a pattern, a gradient's stop, a style reference.
    for at, name in enumerate(("tx1", "bg1", "tx2", "bg2")):
        y = 80 + 60 * at
        page.put("line " + name, (4, y, 30, 30), fill=NO_FILL, line='<a:ln w="38100">%s</a:ln>' % scheme(name))
        page.put("run " + name, (50, y, 60, 30), fill=NO_FILL, text=body(para("Hxg", ' sz="1400">' + scheme(name))))
        page.put("fontRef " + name, (120, y, 60, 30), fill=NO_FILL, look=style(text='<a:schemeClr val="%s"/>' % name),
                 text=body(para("Hxg", ' sz="1400">')))
        page.put("fillRef " + name, (190, y, 30, 30), look=style(fill=1, colour='<a:schemeClr val="%s"/>' % name))
        page.put("mixed " + name, (230, y, 30, 30), fill=scheme(name, step("lumMod", 75000), step("lumOff", 25000)))
    # A placeholder that no reference ever fills.
    page.put("phClr", (270, 80, 30, 30), fill=scheme("phClr"))
    page.put("phClr under fillRef", (310, 80, 30, 30), fill=scheme("phClr"), look=style(fill=1))
    pages.append(page)
    return pages, {}


# ----------------------------------------------------------------------------------------------------------------- lines

LINES = [("absent", ""), ("empty", "<a:ln/>"), ("w", '<a:ln w="38100"/>'), ("w=0", '<a:ln w="0"/>'), ("noFill", '<a:ln w="38100"><a:noFill/></a:ln>'),
         ("w, solid", '<a:ln w="38100">%s</a:ln>' % rgb("C00000")), ("solid", "<a:ln>%s</a:ln>" % rgb("C00000")),
         ("dash", '<a:ln><a:prstDash val="sysDot"/></a:ln>'), ("solid, dash", '<a:ln>%s<a:prstDash val="lgDash"/></a:ln>' % rgb("C00000")),
         ("solid, dash solid", '<a:ln>%s<a:prstDash val="solid"/></a:ln>' % rgb("C00000")), ("cap", '<a:ln cap="flat"/>'),
         ("cmpd", '<a:ln cmpd="sng"/>'), ("join", "<a:ln><a:round/></a:ln>"), ("head", '<a:ln><a:headEnd type="triangle"/></a:ln>'),
         ("solid, tail none", '<a:ln>%s<a:tailEnd type="none"/></a:ln>' % rgb("C00000")), ("miter, ends", '<a:ln w="9525"><a:miter lim="800000"/><a:headEnd/><a:tailEnd/></a:ln>')]
REFERENCES = (None, 0, 1, 2, 3)


def lines():
    pages = []
    for kind, geometry in (("sp", "rect"), ("cxnSp", "straightConnector1")):
        page = Page("Lines " + kind, ONE)
        for row, (name, line) in enumerate(LINES):
            for column, reference in enumerate(REFERENCES):
                box = (10 + 100 * column, 20 + 40 * row, 70, 20)
                page.absolute(box, page.shape("%s | lnRef %s" % (name, reference), box, geometry=geometry, line=line, kind=kind,
                                              fill=NO_FILL, look="" if reference is None else style(line=reference)))
        pages.append(page)
    return pages, {}


# ------------------------------------------------------------------------------------------------------------ flat frames

def line(width=2, colour="C00000", more=""):
    return '<a:ln w="%d">%s%s</a:ln>' % (round(width * EMU), rgb(colour), more)


def flat():
    pages = []
    heads = '<a:headEnd type="triangle"/><a:tailEnd type="oval"/>'
    text = body(para("Hxg", ' sz="1100">' + rgb("0000C0")))
    clipped = text.replace('vertOverflow="overflow"', 'vertOverflow="clip"')
    page = Page("Flat", ONE)
    cases = [("cxn flat", (60, 0), dict(geometry="line", line=line(), kind="cxnSp")),
             ("cxn upright", (0, 30), dict(geometry="line", line=line(), kind="cxnSp")),
             ("sp flat", (60, 0), dict(geometry="line", line=line())),
             ("cxn heads", (60, 0), dict(geometry="straightConnector1", line=line(more=heads), kind="cxnSp")),
             ("cxn dashed", (60, 0), dict(geometry="line", line=line(more='<a:prstDash val="dash"/>'), kind="cxnSp")),
             ("bent", (60, 0), dict(geometry="bentConnector3", line=line(), kind="cxnSp")),
             ("rect outline", (60, 0), dict(line=line(), fill=NO_FILL)),
             ("rect outline, fill", (60, 0), dict(line=line(), fill=rgb("00A000"))),
             ("rect fill", (60, 0), dict(fill=rgb("00A000"))),
             ("rect upright, outline", (0, 30), dict(line=line(), fill=rgb("00A000"))),
             ("ellipse outline", (60, 0), dict(geometry="ellipse", line=line(), fill=NO_FILL)),
             ("star outline", (60, 0), dict(geometry="star5", line=line(), fill=NO_FILL)),
             ("point outline", (0, 0), dict(line=line(6), fill=NO_FILL)),
             ("point line, round", (0, 0), dict(geometry="line", line='<a:ln w="76200" cap="rnd">%s</a:ln>' % rgb("C00000"), kind="cxnSp")),
             ("text", (60, 0), dict(fill=NO_FILL, text=text)), ("text clipped", (60, 0), dict(fill=NO_FILL, text=clipped)),
             ("text upright", (0, 30), dict(fill=NO_FILL, text=text)),
             ("turned 90", (60, 0), dict(geometry="line", line=line(), kind="cxnSp", xfrm=' rot="5400000"')),
             ("turned 30", (60, 0), dict(geometry="line", line=line(), kind="cxnSp", xfrm=' rot="1800000"'))]
    for at, (name, (w, h), more) in enumerate(cases):
        page.put(name, (20 + 120 * (at % 4), 40 + 60 * (at // 4), w, h), **more)
    # The same line, anchored by two cells and by one, and in a group.
    page.cells_anchor((1, 10, 24, 5), (3, 10, 24, 5), page.shape("two cells", (58, 365, 96, 0), geometry="line", line=line(), kind="cxnSp"))
    page.cells_anchor((5, 10, 22, 5), (5, 10, 26, 5), page.shape("two cells upright", (250, 335, 0, 60), geometry="line", line=line(), kind="cxnSp"))
    box = (20, 420, 200, 40)
    page.absolute(box, page.group("group", box, box, [
        page.shape("member", (20, 440, 200, 0), geometry="line", line=line(), kind="cxnSp"),
        page.shape("member box", (20, 420, 30, 40), fill=rgb("00A000"))]))
    box = (300, 420, 200, 0)
    page.absolute(box, page.group("flat group", box, box, [page.shape("only member", box, geometry="line", line=line(), kind="cxnSp")]))
    pages.append(page)

    # Whether a line without height, or a part of a shape that only its outline reaches, counts for what is printed.
    for name, box, more in (
            ("Reach down", (20, 400, 60, 0), dict(geometry="line", line=line(), kind="cxnSp")),
            ("Reach right", (300, 20, 0, 40), dict(geometry="line", line=line(), kind="cxnSp")),
            ("Reach box", (300, 400, 60, 30), dict(line=line(), fill=NO_FILL)),
            ("Reach far", (900, 40, 60, 0), dict(geometry="line", line=line(), kind="cxnSp")),
            ("Reach nothing", (300, 400, 60, 0), dict(fill=rgb("00A000")))):
        page = Page(name, ONE)
        page.put(name, box, **more)
        pages.append(page)

    # At a break between two pages, set by hand after row 10 (150 pt), and at the edges of the sheet.
    rows = "".join('<row r="%d"><c r="A%d"><v>%d</v></c><c r="H%d"><v>1</v></c></row>' % (r, r, r, r) for r in range(1, 21))
    page = Page("Break", rows, after='<rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks>')
    corner = lambda column, row, into=0.0: (column, 0, row, into)
    flat_line = dict(geometry="line", kind="cxnSp")
    page.cells_anchor(corner(1, 10), corner(2, 10), page.shape("on the break", (48, 150, 48, 0), line=line(8), **flat_line))
    page.cells_anchor(corner(3, 9, 12), corner(4, 9, 12), page.shape("3 above", (144, 147, 48, 0), line=line(8, "0000C0"), **flat_line))
    page.cells_anchor(corner(5, 8), corner(6, 10), page.shape("ends on it", (240, 120, 48, 30), line=line(8, "00A000"), fill=NO_FILL))
    page.cells_anchor(corner(0, 0), corner(1, 0), page.shape("top edge", (0, 0, 48, 0), line=line(8, "808000"), **flat_line))
    page.cells_anchor(corner(0, 2), corner(0, 5), page.shape("left edge", (0, 30, 0, 45), line=line(8, "008080"), **flat_line))
    pages.append(page)

    # At the edges of a print area, A1 to D10.
    page = Page("Area", rows)
    page.cells_anchor(corner(1, 10), corner(2, 10), page.shape("bottom edge", (48, 150, 48, 0), line=line(8), **flat_line))
    page.cells_anchor(corner(4, 2), corner(4, 5), page.shape("right edge", (192, 30, 0, 45), line=line(8, "0000C0"), **flat_line))
    page.cells_anchor(corner(2, 12), corner(3, 12), page.shape("outside", (96, 180, 48, 0), line=line(8, "00A000"), **flat_line))
    page.cells_anchor(corner(1, 6), corner(2, 6), page.shape("inside", (48, 90, 48, 0), line=line(8, "808000"), **flat_line))
    pages.append(page)

    # Collapsed by the grid: a box over nothing but hidden rows.
    hidden = "".join('<row r="%d"%s><c r="A%d"><v>%d</v></c></row>' % (r, ' hidden="1"' if r in (4, 5) else "", r, r) for r in range(1, 12))
    page = Page("Hidden", hidden)
    page.cells_anchor(corner(1, 3), corner(2, 5), page.shape("over hidden rows", (48, 45, 48, 30), line=line(), fill=rgb("00A000")))
    page.cells_anchor(corner(3, 3), corner(4, 5), page.shape("line over hidden rows", (144, 45, 48, 30), line=line(), geometry="line", kind="cxnSp"))
    pages.append(page)
    names = '<definedNames><definedName name="_xlnm.Print_Area" localSheetId="%d">Area!$A$1:$D$10</definedName></definedNames>' % (
        [p.name for p in pages].index("Area"))
    return pages, dict(names=names)


# ------------------------------------------------------------------------------------------------------ charts in a group

def chart_part(colour):
    """Three bars, 1, 2 and 3 high: which way they grow says whether the chart is turned or mirrored."""
    c = "http://schemas.openxmlformats.org/drawingml/2006/chart"
    points = "".join('<c:pt idx="%d"><c:v>%d</c:v></c:pt>' % (i, i + 1) for i in range(3))
    axis = ('<c:%s><c:axId val="%d"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="%d"/><c:axPos val="%s"/>'
            '<c:crossAx val="%d"/></c:%s>')
    return HEAD + (
        '<c:chartSpace xmlns:c="%s" xmlns:a="%s"><c:roundedCorners val="0"/><c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/>'
        '<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>'
        '<c:spPr>%s</c:spPr><c:invertIfNegative val="0"/><c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val="3"/>%s'
        '</c:numLit></c:val></c:ser><c:gapWidth val="50"/><c:axId val="1"/><c:axId val="2"/></c:barChart>%s%s<c:spPr>%s</c:spPr></c:plotArea>'
        '<c:plotVisOnly val="1"/></c:chart><c:spPr>%s<a:ln w="12700">%s</a:ln></c:spPr></c:chartSpace>') % (
            c, A, rgb(colour), points, axis % ("catAx", 1, 0, "b", 2, "catAx"), axis % ("valAx", 2, 0, "l", 1, "valAx"),
            rgb("FFF0C0"), rgb("E0F0FF"), rgb("0000C0"))


CHART_KIND = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml"


def charts():
    arrangements = [
        ("plain", dict()), ("stretched", dict(stretch=(1.5, 1.0))), ("shrunk", dict(stretch=(0.5, 0.5))), ("flipH", dict(xfrm=' flipH="1"')),
        ("flipV", dict(xfrm=' flipV="1"')), ("turned 90", dict(xfrm=' rot="5400000"')), ("turned 180", dict(xfrm=' rot="10800000"')),
        ("turned 30", dict(xfrm=' rot="1800000"')), ("nested", dict(nested=True)), ("own turn", dict(own=' rot="5400000"')),
        ("own mirror", dict(own=' flipH="1"')), ("hidden", dict(hidden=' hidden="1"')), ("in front", dict(front=True))]
    pages, parts = [], []
    for at, (name, more) in enumerate(arrangements, 1):
        page = Page(name, ONE)
        parts.append(("xl/charts/chart%d.xml" % at, CHART_KIND, chart_part("C00000")))
        sx, sy = more.get("stretch", (1, 1))
        child, box = (60, 60, 260, 120), (60, 60, 260 * sx, 120 * sy)
        chart = page.chart(name + " chart", (60, 60, 200, 120), "chart%d.xml" % at, more.get("own", ""), more.get("hidden", ""))
        beside = page.shape(name + " box", (280, 60, 40, 120), fill=rgb("00A000"))
        behind = page.shape(name + " behind", (200, 80, 100, 20), fill=rgb("808000"))
        members = [chart, behind, beside] if more.get("front") else [behind, chart, beside]
        if more.get("nested"):
            members = [page.group(name + " inner", child, child, members, ' flipH="1"')]
        page.absolute(box, page.group(name, box, child, members, more.get("xfrm", "")))
        pages.append(page)
    return pages, dict(parts=parts)


# ------------------------------------------------------------------------------------------------------------------ text

def level(number, properties="", run="", more=""):
    return "<a:lvl%dpPr%s>%s<a:defRPr%s</a:defRPr></a:lvl%dpPr>" % (number, properties, more, run or ">", number)


def text_pages():
    pages = []
    red, green = rgb("C00000"), rgb("00A000")
    long = "one two three four five six seven eight nine ten eleven twelve"

    page = Page("List style", ONE)
    cases = [
        ("no list style", "", para("Hxg")), ("size", level(1, run=' sz="2400">'), para("Hxg")),
        ("size, run's own", level(1, run=' sz="2400">'), para("Hxg", ' sz="900">')),
        ("bold italic", level(1, run=' b="1" i="1">'), para("Hxg")), ("bold, run's own", level(1, run=' b="1">'), para("Hxg", ' b="0">')),
        ("colour", level(1, run=">" + red), para("Hxg")), ("colour, run's own", level(1, run=">" + red), para("Hxg", ">" + green)),
        ("face", level(1, run='><a:latin typeface="Courier New"/>'), para("Hxg")),
        ("face, theme", level(1, run='><a:latin typeface="+mj-lt"/>'), para("Hxg")),
        ("underline", level(1, run=' u="sng" strike="sngStrike">'), para("Hxg")), ("centre", level(1, ' algn="ctr"'), para("Hxg")),
        ("right, own left", level(1, ' algn="r"'), para("Hxg", properties='<a:pPr algn="l"/>')), ("margin", level(1, ' marL="254000"'), para("Hxg")),
        ("margin, own", level(1, ' marL="254000"'), para("Hxg", properties='<a:pPr marL="127000"/>')),
        ("bullet", level(1, more='<a:buChar char="&#8226;"/>'), para("Hxg")),
        ("bullet, own none", level(1, more='<a:buChar char="&#8226;"/>'), para("Hxg", properties="<a:pPr><a:buNone/></a:pPr>")),
        ("level 2", level(1, run=' sz="2400">') + level(2, ' marL="254000"', ' sz="1600">' + red), para("Hxg", properties='<a:pPr lvl="1"/>')),
        ("level 2, unstated", level(1, run=' sz="2400">'), para("Hxg", properties='<a:pPr lvl="1"/>')),
        ("level 3, no list style", "", para("Hxg", properties='<a:pPr lvl="2"/>')),
        ("defPPr", '<a:defPPr marL="254000"><a:defRPr sz="2400"/></a:defPPr>', para("Hxg")),
        ("pPr/defRPr", "", para("Hxg", properties='<a:pPr><a:defRPr sz="2400"/></a:pPr>')),
        ("endParaRPr", "", '<a:p><a:r><a:t>Hxg</a:t></a:r><a:endParaRPr sz="2400"/></a:p>'),
    ]
    for at, (name, levels, paragraphs) in enumerate(cases):
        page.put(name, (10 + 130 * (at % 4), 20 + 60 * (at // 4), 120, 50), fill=NO_FILL,
                 line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), look=style(), text=body(paragraphs, 'wrap="square"', levels))
    pages.append(page)

    page = Page("Faces", ONE)
    cases = [("minor", style(font="minor"), ""), ("major", style(font="major"), ""), ("none", style(font="none"), ""), ("no style", "", ""),
             ("+mn-lt", style(font="major"), '<a:latin typeface="+mn-lt"/>'), ("+mj-lt", style(font="minor"), '<a:latin typeface="+mj-lt"/>'),
             ("+mn-ea", style(font="minor"), '<a:latin typeface="+mn-ea"/>'), ("ea only", style(font="minor"), '<a:ea typeface="Courier New"/>')]
    for at, (name, look, face) in enumerate(cases):
        page.put(name, (10 + 130 * (at % 4), 20 + 60 * (at // 4), 120, 50), fill=NO_FILL, look=look, text=body(para("Hxg", ' sz="1400">' + face)))
    pages.append(page)

    page = Page("Numbers", ONE)
    number = lambda scheme="arabicPeriod", lvl=0, start=None, marl=20: ('<a:pPr marL="%d" indent="%d" lvl="%d"><a:buFont typeface="+mj-lt"/><a:buAutoNum type="%s"%s/></a:pPr>'
                                                          % ((marl + 20 * lvl) * EMU, -20 * EMU, lvl, scheme, "" if start is None else ' startAt="%d"' % start))
    char = '<a:pPr marL="254000" indent="-254000"><a:buChar char="&#8226;"/></a:pPr>'
    plain = '<a:pPr marL="0" indent="0"><a:buNone/></a:pPr>'
    lists = [
        ("standard's own", [number(), number(lvl=1), number()]), ("levels", [number(), number(), number(lvl=1), number(lvl=1), number(), number(lvl=1), number(lvl=2), number(lvl=1), number()]),
        ("schemes", [number(), number(), number("alphaLcParenR"), number("alphaLcParenR"), number()]), ("char between", [number(), number(), char, number()]),
        ("plain between", [number(), number(), plain, number()]), ("empty between", [number(), number(), None, number()]),
        ("start 3", [number(start=3), number(start=3), number(start=3)]), ("start changes", [number(), number(start=5), number(start=5), number()]),
        ("level 2 between", [number(), number(), number("arabicPeriod", 1, 3), number("arabicPeriod", 1, 3), number()]),
        ("char at level 2 between", [number(), number(), char.replace("<a:pPr", '<a:pPr lvl="1"'), number()]),
        ("plain at level 2 between", [number(), number(), plain.replace("<a:pPr", '<a:pPr lvl="1"'), number()])]
    for at, (name, items) in enumerate(lists):
        paragraphs = "".join('<a:p><a:endParaRPr sz="900"/></a:p>' if i is None else para("text %d" % n, ' sz="900">', i) for n, i in enumerate(items, 1))
        page.put(name, (10 + 130 * (at % 4), 20 + 150 * (at // 4), 120, 130), fill=NO_FILL, look=style(), text=body(paragraphs))
    pages.append(page)

    page = Page("Spacing", ONE)
    size = lambda points, extra="": ' sz="%d"%s><a:latin typeface="Arial"/>' % (points * 100, extra)
    space = lambda element, inner: "<a:%s>%s</a:%s>" % (element, inner, element)
    percent = lambda v: '<a:spcPct val="%d"/>' % (v * 1000)
    points_ = lambda v: '<a:spcPts val="%d"/>' % (v * 100)
    three = lambda props, run: "".join(para("H%d" % n, run, props) for n in (1, 2, 3))
    cases = []
    for each in (9, 11, 18, 24):
        for spacing in (80, 90, 100, 115, 150, 200):
            cases.append(("%d pt, %d %%" % (each, spacing), three("<a:pPr>%s</a:pPr>" % space("lnSpc", percent(spacing)), size(each)), ""))
    for name, element, inner in (("before 50 %", "spcBef", percent(50)), ("after 50 %", "spcAft", percent(50)), ("before 6 pt", "spcBef", points_(6)), ("after 6 pt", "spcAft", points_(6))):
        cases.append((name, three("<a:pPr>%s</a:pPr>" % space(element, inner), size(11)), ""))
        cases.append((name + ", first and last", three("<a:pPr>%s</a:pPr>" % space(element, inner), size(11)), 'spcFirstLastPara="1"'))
    cases.append(("before 50 %, line 200 %", three("<a:pPr>%s%s</a:pPr>" % (space("lnSpc", percent(200)), space("spcBef", percent(50))), size(11)), ""))
    cases.append(("before 50 %, after 24 pt text", para("H1", size(24)) + para("H2", size(11), "<a:pPr>%s</a:pPr>" % space("spcBef", percent(50))), ""))
    mixed = "<a:p>%s" + "<a:r><a:rPr%s</a:rPr><a:t>H1</a:t></a:r>" % size(9) + "<a:br><a:rPr%s</a:rPr></a:br>" % size(9) + "<a:r><a:rPr%s</a:rPr><a:t>H2 </a:t></a:r><a:r><a:rPr%s</a:rPr><a:t>x</a:t></a:r>" % (size(9), size(24)) + "<a:br><a:rPr%s</a:rPr></a:br>" % size(9) + "<a:r><a:rPr%s</a:rPr><a:t>H3</a:t></a:r></a:p>" % size(9)
    for spacing in (80, 100, 150):
        cases.append(("mixed %d %%" % spacing, mixed % ("<a:pPr>%s</a:pPr>" % space("lnSpc", percent(spacing))), ""))
    cases.append(("empty 24 between", para("H1", size(11)) + '<a:p><a:endParaRPr sz="2400"><a:latin typeface="Arial"/></a:endParaRPr></a:p>' + para("H2", size(11)), ""))
    cases.append(("break 24", "<a:p><a:r><a:rPr%s</a:rPr><a:t>H1</a:t></a:r><a:br><a:rPr%s</a:rPr></a:br><a:r><a:rPr%s</a:rPr><a:t>H2</a:t></a:r></a:p>" % (size(11), size(24), size(11)), ""))
    cases.append(("two breaks, 24", "<a:p><a:r><a:rPr%s</a:rPr><a:t>H1</a:t></a:r><a:br><a:rPr%s</a:rPr></a:br><a:br><a:rPr%s</a:rPr></a:br><a:r><a:rPr%s</a:rPr><a:t>H2</a:t></a:r></a:p>" % (size(11), size(11), size(24), size(11)), ""))
    for face in ("Calibri", "Segoe UI", "Times New Roman", "Verdana"):
        for each in (11, 24):
            run = ' sz="%d"><a:latin typeface="%s"/>' % (each * 100, face)
            cases.append(("%s %d" % (face, each), three("", run), ""))
            cases.append(("%s %d, 150 %%" % (face, each), three("<a:pPr>%s</a:pPr>" % space("lnSpc", percent(150)), run), ""))
    for at, (name, paragraphs, properties) in enumerate(cases):
        page.put(name, (5 + 64 * (at % 8), 10 + 125 * (at // 8), 60, 120), fill=NO_FILL, look=style(),
                 line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), text=body(paragraphs, 'lIns="0" tIns="0" rIns="0" bIns="0" ' + properties))
    pages.append(page)

    page = Page("Turns", ONE)
    bodies = [("vert", "", 'vert="vert"'), ("vert270", "", 'vert="vert270"'), ("body 90", "", 'rot="5400000"'), ("body 30", "", 'rot="1800000"'),
              ("shape 90", ' rot="5400000"', ""), ("shape 270", ' rot="16200000"', ""), ("shape 180", ' rot="10800000"', ""), ("shape 30", ' rot="1800000"', ""),
              ("upright, 90", ' rot="5400000"', 'upright="1"'), ("upright, 30", ' rot="1800000"', 'upright="1"'), ("upright, vert", "", 'upright="1" vert="vert"'),
              ("upright, 90, vert", ' rot="5400000"', 'upright="1" vert="vert"'), ("flipV", ' flipV="1"', ""), ("flipV, 90", ' flipV="1" rot="5400000"', ""),
              ("flipH, flipV", ' flipH="1" flipV="1"', ""), ("flipH, 30", ' flipH="1" rot="1800000"', ""), ("flipV, 30", ' flipV="1" rot="1800000"', "")]
    for at, (name, xfrm, properties) in enumerate(bodies):
        w, h = (100, 60)
        x, y = 20 + 130 * (at % 4), 20 + 130 * (at // 4)
        # The anchor of a frame turned by a quarter states the box as it stands on the page.
        inner = (x, y, w, h)
        kept = (x + 20, y - 20, 60, 100) if name in ("shape 90", "shape 270", "upright, 90", "upright, 90, vert", "flipV, 90") else inner
        page.absolute(kept, page.shape(name, inner, fill=NO_FILL, line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), look=style(), xfrm=xfrm,
                                       text=body(para(long, ' sz="800"><a:latin typeface="Arial"/>'), properties)))
    pages.append(page)
    return pages, {}


# --------------------------------------------------------------------------------------------------------- picture fills

def png(width, height, pixel):
    import struct
    import zlib
    chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    rows = b"".join(b"\0" + b"".join(bytes(pixel(x, y)) for x in range(width)) for y in range(height))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"pHYs", struct.pack(">IIB", 3780, 3780, 1)) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


QUARTERS = ((200, 30, 30), (30, 160, 30), (30, 60, 220), (230, 200, 40))


def pictures():
    page = Page("Pictures", ONE)
    page.relations.append(("rId1", REL + "/image", "../media/image1.png"))
    blip = lambda inner="", attributes="", effects="": '<a:blipFill%s><a:blip r:embed="rId1">%s</a:blip>%s</a:blipFill>' % (attributes, effects, inner)
    stretch = "<a:stretch><a:fillRect/></a:stretch>"
    tile = '<a:tile tx="%d" ty="%d" sx="%d" sy="%d" flip="%s" algn="%s"/>'
    cases = [("stretch", dict(fill=blip(stretch))), ("neither", dict(fill=blip())), ("crop", dict(fill=blip('<a:srcRect l="25000" t="0" r="25000" b="50000"/>' + stretch))),
             ("fillRect in", dict(fill=blip('<a:stretch><a:fillRect l="25000" t="10000" r="0" b="0"/></a:stretch>'))),
             ("fillRect out", dict(fill=blip('<a:stretch><a:fillRect l="-25000" t="0" r="-25000" b="0"/></a:stretch>'))),
             ("ellipse", dict(geometry="ellipse", fill=blip(stretch))), ("round", dict(geometry="roundRect", fill=blip(stretch))),
             ("turned 30", dict(fill=blip(stretch, ' rotWithShape="1"'), xfrm=' rot="1800000"')), ("turned 30, level", dict(fill=blip(stretch, ' rotWithShape="0"'), xfrm=' rot="1800000"')),
             ("flipH", dict(fill=blip(stretch), xfrm=' flipH="1"')), ("alpha", dict(fill=blip(stretch, "", '<a:alphaModFix amt="50000"/>'))),
             ("tile", dict(fill=blip(tile % (0, 0, 100000, 100000, "none", "tl")))), ("tile half", dict(fill=blip(tile % (0, 0, 50000, 50000, "none", "tl")))),
             ("tile moved", dict(fill=blip(tile % (63500, 127000, 50000, 50000, "none", "tl")))), ("tile flip x", dict(fill=blip(tile % (0, 0, 50000, 50000, "x", "tl")))),
             ("tile flip xy", dict(fill=blip(tile % (0, 0, 50000, 50000, "xy", "tl")))), ("tile centre", dict(fill=blip(tile % (0, 0, 50000, 50000, "none", "ctr")))),
             ("tile ellipse", dict(geometry="ellipse", fill=blip(tile % (0, 0, 50000, 50000, "none", "tl"))))]
    for at, (name, more) in enumerate(cases):
        page.put(name, (20 + 125 * (at % 4), 40 + 90 * (at // 4), 90, 60), line=line(1, "000000"), **more)
    image = png(48, 32, lambda x, y: QUARTERS[(x >= 24) + 2 * (y >= 16)])
    return [page], dict(parts=[("xl/media/image1.png", None, image)])


# -------------------------------------------------------------------------------------------------------------- gradients

def gradients():
    page = Page("Gradients", ONE)
    stops = lambda *pairs: "<a:gsLst>%s</a:gsLst>" % "".join('<a:gs pos="%d"><a:srgbClr val="%s"/></a:gs>' % pair for pair in pairs)
    two = stops((0, "FF0000"), (100000, "0000FF"))
    linear = lambda angle=0, scaled="0": '<a:lin ang="%d" scaled="%s"/>' % (angle * 60000, scaled)
    grad = lambda inner, attributes="": "<a:gradFill%s>%s</a:gradFill>" % (attributes, inner)
    cases = [("across", dict(fill=grad(two + linear()))), ("down", dict(fill=grad(two + linear(90)))), ("45", dict(fill=grad(two + linear(45)))),
             ("45 scaled", dict(fill=grad(two + linear(45, "1")))), ("rot 45, absent", dict(fill=grad(two + linear()), xfrm=' rot="1800000"')),
             ("rot 45, 1", dict(fill=grad(two + linear(), ' rotWithShape="1"'), xfrm=' rot="1800000"')), ("rot 45, 0", dict(fill=grad(two + linear(), ' rotWithShape="0"'), xfrm=' rot="1800000"')),
             ("flipH, 1", dict(fill=grad(two + linear(), ' rotWithShape="1"'), xfrm=' flipH="1"')), ("flipH, 0", dict(fill=grad(two + linear(), ' rotWithShape="0"'), xfrm=' flipH="1"')),
             ("no shade", dict(fill=grad(two))), ("tile right half", dict(fill=grad(two + linear() + '<a:tileRect l="50000"/>'))),
             ("tile right half, flip x", dict(fill=grad(two + linear() + '<a:tileRect l="50000"/>', ' flip="x"'))),
             ("rect, centre", dict(fill=grad(two + '<a:path path="rect"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path>'))),
             ("rect, corner", dict(fill=grad(two + '<a:path path="rect"><a:fillToRect l="100000" t="100000"/></a:path>'))),
             ("rect, no fillToRect", dict(fill=grad(two + '<a:path path="rect"/>'))),
             ("circle, centre", dict(fill=grad(two + '<a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path>'))),
             ("circle, corner", dict(fill=grad(two + '<a:path path="circle"><a:fillToRect l="100000" t="100000"/></a:path>'))),
             ("shape, star", dict(geometry="star5", fill=grad(two + '<a:path path="shape"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path>'))),
             ("callout, down", dict(geometry="wedgeRectCallout", fill=grad(two + linear(90)))),
             ("three stops", dict(fill=grad(stops((0, "FF0000"), (30000, "00FF00"), (100000, "0000FF")) + linear()))),
             ("line", dict(fill=NO_FILL, line='<a:ln w="76200">%s</a:ln>' % grad(two + linear())))]
    for at, (name, more) in enumerate(cases):
        page.put(name, (20 + 125 * (at % 4), 40 + 100 * (at // 4), 90, 60), **more)
    return [page], {}


def refused():
    """A gradient's stop without @pos. The schema asks for one, and Excel does not open the workbook."""
    page = Page("Refused", ONE)
    page.put("stop without pos", (20, 40, 90, 60), fill='<a:gradFill><a:gsLst><a:gs><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000">'
             '<a:srgbClr val="0000FF"/></a:gs></a:gsLst><a:lin ang="0" scaled="0"/></a:gradFill>')
    return [page], {}


# ------------------------------------------------------------------------------------- what the first readings left to ask

COMPOUNDS = ("sng", "dbl", "thickThin", "thinThick", "tri")


def more_pages():
    pages = []
    presets = "dot dash lgDash dashDot lgDashDot lgDashDotDot sysDash sysDot sysDashDot sysDashDotDot".split()
    page = Page("Dashes", ONE)
    for column, cap in enumerate(("flat", "rnd", "sq")):
        for row, preset in enumerate(presets + ["custom"]):
            dash = ('<a:custDash><a:ds d="200000" sp="100000"/></a:custDash>' if preset == "custom" else '<a:prstDash val="%s"/>' % preset)
            box = (10 + 170 * column, 20 + 20 * row, 150, 0)
            page.absolute(box, page.shape("%s %s" % (preset, cap), box, geometry="line", kind="cxnSp",
                                          line='<a:ln w="38100" cap="%s">%s%s</a:ln>' % (cap, rgb("C00000"), dash)))
    for at, compound in enumerate(COMPOUNDS):
        page.put("compound " + compound, (10 + 100 * at, 250, 80, 40), fill=NO_FILL, line='<a:ln w="76200" cmpd="%s">%s</a:ln>' % (compound, rgb("C00000")))
        page.put("inset " + compound, (10 + 100 * at, 310, 80, 40), fill=NO_FILL,
                 line='<a:ln w="76200" cmpd="%s" algn="in">%s</a:ln>' % (compound, rgb("C00000")))
        box = (10 + 100 * at, 370, 80, 0)
        page.absolute(box, page.shape("compound line " + compound, box, geometry="line", kind="cxnSp",
                                      line='<a:ln w="76200" cmpd="%s">%s</a:ln>' % (compound, rgb("C00000"))))
    pages.append(page)

    page = Page("Fixed spacing", ONE)
    arial = lambda points: ' sz="%d"><a:latin typeface="Arial"/>' % (points * 100)
    high = '<a:pPr><a:lnSpc><a:spcPct val="150000"/></a:lnSpc></a:pPr>'
    cases = []
    for each in (11, 24):
        for points in (8, 12, 18, 30, 50):
            spacing = '<a:pPr><a:lnSpc><a:spcPts val="%d"/></a:lnSpc></a:pPr>' % (points * 100)
            cases.append(("%d pt on %d" % (each, points), "".join(para("H%d" % n, arial(each), spacing) for n in (1, 2, 3)), ""))
    number = '<a:pPr marL="254000" indent="-254000"><a:buFont typeface="+mj-lt"/><a:buAutoNum type="arabicPeriod"/></a:pPr>'
    small = ' sz="900">'
    cases.append(("empty with a number between",
                  para("text 1", small, number) + '<a:p>%s<a:endParaRPr sz="900"/></a:p>' % number + para("text 2", small, number), ""))
    cases.append(("tab", para("a\tb", small), ""))
    cases.append(("reduced", "".join(para("H%d" % n, arial(18)) for n in (1, 2, 3)), "reduced"))
    for anchor in ("ctr", "b"):
        cases.append(("%s, 150 %%" % anchor, "".join(para("H%d" % n, arial(11), high) for n in (1, 2)), 'anchor="%s"' % anchor))
        cases.append((anchor, "".join(para("H%d" % n, arial(11)) for n in (1, 2)), 'anchor="%s"' % anchor))
    for at, (name, paragraphs, properties) in enumerate(cases):
        insets = 'lIns="0" tIns="0" rIns="0" bIns="0" '
        text = body(paragraphs, insets + ("" if properties == "reduced" else properties))
        if properties == "reduced":
            text = re.sub(r"(<a:bodyPr[^>]*)/>", r'\1><a:normAutofit fontScale="77500" lnSpcReduction="20000"/></a:bodyPr>', text, count=1)
        page.put(name, (5 + 64 * (at % 7), 10 + 165 * (at // 7), 60, 155), fill=NO_FILL, look=style(),
                 line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), text=text)
    pages.append(page)

    # Which page gets the part of a shape that lies outside its frame, at a break after row 10.
    rows = "".join('<row r="%d"><c r="A%d"><v>%d</v></c></row>' % (r, r, r) for r in range(1, 21))
    corner = lambda column, row, into=0.0: (column, 0, row, into)
    page = Page("Ink over a break", rows, after='<rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks>')
    page.cells_anchor(corner(1, 6), corner(2, 10), page.shape("turned", (48, 90, 48, 60), fill=rgb("00A000"), xfrm=' rot="1800000"'))
    page.cells_anchor(corner(3, 8), corner(4, 9), page.shape(
        "text runs over", (144, 120, 48, 15), fill=NO_FILL, text=body("".join(para("line %d" % n, small) for n in range(1, 6)))))
    page.cells_anchor(corner(5, 6), corner(7, 9), page.group("group", (240, 90, 96, 45), (0, 0, 96, 45), [
        page.shape("inside", (0, 0, 30, 45), fill=rgb("00A000")), page.shape("below", (50, 20, 30, 80), fill=rgb("C00000"))]))
    pages.append(page)

    # Which page has the text of a shape that a break cuts: read from the texts of the PDF, the ones behind the clip included. The
    # same shapes in a group and by themselves over a break of the rows, and by themselves over one of the columns, at 279.6 pt.
    words = lambda name, count=1, more="", properties="": body("".join(
        para(name + (str(n) if count > 1 else ""), ' sz="900"><a:latin typeface="Arial"/>', more) for n in range(count)), 'wrap="none" ' + properties)
    pale, edge = dict(fill=rgb("DDEBF7")), line(1)
    over_rows = [("above", (30, 40, 70, 40), pale, 1), ("over", (110, 100, 70, 100), pale, 1), ("under", (190, 180, 70, 40), pale, 1),
                 ("bare over", (270, 100, 70, 100), dict(fill=NO_FILL), 1), ("bare above", (350, 40, 70, 40), dict(fill=NO_FILL), 1),
                 ("bare under", (350, 180, 70, 40), dict(fill=NO_FILL), 1), ("runs", (30, 120, 70, 20), pale, 6),
                 ("lined", (190, 110, 70, 40), dict(pale, line=edge), 1)]
    cut = '<rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks>'
    page = Page("Texts in a group", rows, after=cut)
    whole = (20, 30, 460, 200)
    page.absolute(whole, page.group("group", whole, whole, [page.shape(name, box, text=words("G " + name, count), **look) for name, box, look, count in over_rows]))
    pages.append(page)
    page = Page("Texts over a break", rows, after=cut)
    for name, box, look, count in over_rows:
        page.absolute(box, page.shape(name, box, text=words("F " + name, count), **look))
    pages.append(page)
    page = Page("Texts over columns", rows, after='<colBreaks count="1" manualBreakCount="1"><brk id="5" max="1048575" man="1"/></colBreaks>')
    left, right = "", '<a:pPr algn="r"/>'
    for at, (name, start, wide, look, side) in enumerate((
            ("over", 219.6, 120, pale, left), ("bare over", 219.6, 120, dict(fill=NO_FILL), left), ("over, right", 219.6, 120, pale, right),
            ("bare over, right", 219.6, 120, dict(fill=NO_FILL), right), ("ends there", 219.6, 60, pale, left),
            ("line ends there", 219.6, 60, dict(pale, line=edge), left), ("begins there", 279.6, 100, pale, left),
            ("line begins there", 279.6, 100, dict(pale, line=edge), left))):
        box = (start, 10 + 24 * at, wide, 20)
        page.absolute(box, page.shape(name, box, text=words("C " + name, 1, side, 'tIns="0" bIns="0"'), **look))
    pages.append(page)

    # How near beside a page, or above it, a text has to be to stand on it too, behind the clip: first by shares of its size, then
    # with frames by themselves beyond the break, whose text may leave them or is cut at them. A name says which case it is.
    beyond = '<colBreaks count="1" manualBreakCount="1"><brk id="5" max="1048575" man="1"/></colBreaks>'
    none = ' lIns="0" rIns="0" tIns="0" bIns="0"'
    side_by_side = Page("Texts near a page", rows, after=beyond)
    on_top = Page("Texts above a page", rows, after=cut)
    shares = (0.45, 0.5, 0.55, 0.6, 0.65, 0.7)
    for face in ("Arial", "Calibri", "Courier New"):
        for size in (9, 14, 28, 60):
            for at, share in enumerate(shares):
                font = ' sz="%d"><a:latin typeface="%s"/>' % (size * 100, face)
                name = "%s%dx%d" % (face[:2], size, 100 * share)
                for way, box, properties, anchor in (
                        ("L", (279.6 + share * size, 20 + 10 * at, 200, 80), left, "t"), ("R", (79.6 - share * size, 20 + 10 * at, 200, 80), right, "t"),
                        ("T", (30 + 20 * at, 36.8 - share * size, 200, 100), left, "b")):
                    (on_top if way == "T" else side_by_side).absolute(box, page.shape(way + name, box, fill=NO_FILL, text=body(
                        para(way + name, font, properties), 'wrap="none" anchor="%s"%s' % (anchor, none))))
    frames = Page("Frames near a page", rows, after=beyond)
    thrown = '<a:effectLst><a:outerShdw blurRad="101600" dist="0" dir="0" algn="ctr"><a:srgbClr val="0000FF"/></a:outerShdw></a:effectLst>'
    for at, gap in enumerate((0, 0.5, 1.5, 2, 5, 10, 17, 18)):
        for how, (overflow, look) in enumerate((("overflow", ""), ("overflow", thrown), ("clip", ""), ("clip", thrown))):
            for way, start in (("L", 279.6 + gap), ("R", 179.6 - gap)):
                box, name = (start, 4 + 9 * at, 100, 40), "%s%dx%d" % (way, how, 10 * gap)
                text = body(para(name, ' sz="2800"><a:latin typeface="Arial"/>', left if way == "L" else right), 'wrap="none"' + none)
                frames.absolute(box, page.shape(name, box, look=look, **pale, text=text.replace('horzOverflow="overflow"', 'horzOverflow="%s"' % overflow)))
    pages += [side_by_side, on_top, frames]

    # Frames on the edge of a cell: how far the printed range goes is read off a grid that is printed too.
    grid = '<printOptions gridLines="1"/>'
    flat_line = dict(geometry="line", kind="cxnSp", line=line())
    plain = dict(fill=rgb("00A000"))
    for name, start, end, look in (
            ("Edge row", corner(1, 20), corner(3, 20), flat_line), ("In row", corner(1, 20, 5), corner(3, 20, 5), flat_line),
            ("Edge column", corner(6, 2), corner(6, 4), flat_line), ("Box to edge", corner(1, 18), corner(3, 20), flat_line),
            ("Plain to edge", corner(1, 18), corner(3, 20), plain), ("Plain past edge", corner(1, 18), corner(3, 20, 1), plain),
            ("Point", corner(5, 25), corner(5, 25), plain), ("Turned to edge", corner(1, 18), corner(3, 20), dict(plain, xfrm=' rot="1800000"'))):
        page = Page(name, ONE, options=grid)
        page.cells_anchor(start, end, page.shape(name, (0, 0, 10, 10), **look))
        pages.append(page)

    page = Page("Groups", ONE)
    box = (20, 40, 200, 0)
    page.absolute(box, page.group("flat group, high child space", box, (20, 40, 200, 50), [page.shape("one", (20, 40, 200, 50), **flat_line)]))
    box = (20, 80, 200, 40)
    page.absolute(box, page.group("flat child space", box, (20, 80, 200, 0), [page.shape("two", (20, 80, 200, 0), **flat_line)]))
    pages.append(page)
    return pages, {}


def more_gradients():
    page = Page("Gradients", ONE)
    grad = lambda pairs, angle=0: '<a:gradFill rotWithShape="1"><a:gsLst>%s</a:gsLst><a:lin ang="%d" scaled="0"/></a:gradFill>' % (
        "".join('<a:gs pos="%d">%s</a:gs>' % pair for pair in pairs), angle * 60000)
    c = lambda value, *steps: '<a:srgbClr val="%s">%s</a:srgbClr>' % (value, "".join(steps))
    red, green, blue, white = c("FF0000"), c("00FF00"), c("0000FF"), c("FFFFFF")
    cases = [("two, 20 to 80", grad([(20000, red), (80000, blue)])), ("two, 0 to 50", grad([(0, red), (50000, blue)])),
             ("two, 50 to 100", grad([(50000, red), (100000, blue)])), ("two, backwards", grad([(100000, red), (0, blue)])),
             ("two, transparent", grad([(0, red), (100000, c("0000FF", step("alpha", 0)))])), ("three, transparent", grad([(0, red), (50000, green), (100000, c("0000FF", step("alpha", 0)))])),
             ("four", grad([(0, red), (30000, green), (60000, blue), (100000, white)])), ("two, turned", grad([(0, red), (100000, blue)], 180)),
             ("three, first and last", grad([(0, red), (100000, blue), (100000, green)]))]
    for at, (name, fill) in enumerate(cases):
        page.put(name, (20 + 125 * (at % 4), 40 + 100 * (at // 4), 90, 60), fill=fill)
    return [page], {}


def wrapping():
    """Where a line of a text box ends, what its spaces weigh, and the sizes an automatic fit gives."""
    page = Page("Wrapping", ONE)
    arial = lambda points: ' sz="%d"><a:latin typeface="Arial"/>' % round(points * 100)
    cases = [
        ("spaces at the end", para("aaaa bbbb cccc dddd eeee ffff gggg hhhh", arial(9)), ""),
        ("many spaces", para("aaaa bbbb cccc          dddd eeee ffff", arial(9)), ""),
        ("centred", para("aaaa bbbb cccc dddd eeee ffff gggg", arial(9), '<a:pPr algn="ctr"/>'), ""),
        ("right", para("aaaa bbbb cccc dddd eeee ffff gggg", arial(9), '<a:pPr algn="r"/>'), ""),
        ("centred, space at its end", para("aaaa    ", arial(9), '<a:pPr algn="ctr"/>'), ""),
        ("right, space at its end", para("aaaa    ", arial(9), '<a:pPr algn="r"/>'), ""),
        ("long word", para("ab ConfidentialityAgreementNumberTwelve cd", arial(9)), ""),
        ("long word, latinLnBrk 0", para("ab ConfidentialityAgreementNumberTwelve cd", arial(9), '<a:pPr latinLnBrk="0"/>'), ""),
        ("hyphen and slash", para("one-two-three-four/five/six/seven", arial(9)), ""),
        ("justified", para("aaaa bbbb cccc dddd eeee ffff gggg", arial(9), '<a:pPr algn="just"/>'), ""),
        ("two tabs", para("a\tb\tc", arial(9), '<a:pPr defTabSz="254000"/>'), ""),
        ("nothing fits", para("W W", arial(48)), "")]
    for at, (name, paragraphs, properties) in enumerate(cases):
        page.put(name, (10 + 100 * (at % 5), 20 + 110 * (at // 5), 90, 100), fill=NO_FILL, look=style(),
                 line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), text=body(paragraphs, 'lIns="0" tIns="0" rIns="0" bIns="0" ' + properties))
    pages = [page]

    page = Page("Automatic fit", ONE)
    at = 0
    for size in (9, 10, 11, 12, 18, 24):
        for share in (25000, 40000, 55000, 62500, 70000, 77500, 85000, 92500):
            text = body(para("H%d" % (share // 100), arial(size)), 'lIns="0" tIns="0" rIns="0" bIns="0" wrap="none"')
            text = re.sub(r"(<a:bodyPr[^>]*)/>", r'\1><a:normAutofit fontScale="%d" lnSpcReduction="0"/></a:bodyPr>' % share, text, count=1)
            page.put("%d pt at %d" % (size, share), (10 + 60 * (at % 8), 20 + 40 * (at // 8), 55, 35), fill=NO_FILL, look=style(), text=text)
            at += 1
    pages.append(page)
    return pages, {}


def kerning():
    """Which runs have their pairs kerned and their letters joined."""
    page = Page("Kerning", ONE)
    at = 0
    for face in ("Calibri", "Arial", "Times New Roman"):
        for size in (10, 12, 24):
            for state in ("", ' kern="0"', ' kern="1"', ' kern="1100"', ' kern="1200"'):
                page.put("%s %d%s" % (face, size, state.replace('"', "")), (10 + 175 * (at % 3), 10 + 42 * (at // 3), 170, 40), fill=NO_FILL, look=style(),
                         text=body(para("To Ta ra AV fi ti tt", ' sz="%d"%s><a:latin typeface="%s"/>' % (size * 100, state, face)), 'lIns="0" tIns="0" rIns="0" bIns="0" wrap="none"'))
                at += 1
    for size, share in ((12, 75000), (18, 62500), (24, 62500)):
        text = body(para("To Ta ra AV fi ti tt", ' sz="%d" kern="1200"><a:latin typeface="Arial"/>' % (size * 100)), 'lIns="0" tIns="0" rIns="0" bIns="0" wrap="none"')
        page.put("%d pt at %d" % (size, share), (10 + 175 * (at % 3), 10 + 42 * (at // 3), 170, 40), fill=NO_FILL, look=style(),
                 text=re.sub(r"(<a:bodyPr[^>]*)/>", r'\1><a:normAutofit fontScale="%d" lnSpcReduction="0"/></a:bodyPr>' % share, text, count=1))
        at += 1
    return [page], {}


def overflow():
    """What a text that is too large leaves of itself, what the spaces at a line's end weigh, and where a line stands in deep faces."""
    zero = 'lIns="0" tIns="0" rIns="0" bIns="0" '
    grey = '<a:ln w="3175">%s</a:ln>' % rgb("808080")
    arial = lambda points, more="": ' sz="%d"%s><a:latin typeface="Arial"/>' % (points * 100, more)
    asks = lambda text, vertical, horizontal="clip": text.replace('vertOverflow="overflow" horzOverflow="overflow"',
                                                                  'vertOverflow="%s" horzOverflow="%s"' % (vertical, horizontal))
    spaced = lambda value: "<a:pPr><a:lnSpc>%s</a:lnSpc></a:pPr>" % (
        '<a:spcPct val="%d"/>' % (value * 1000) if value > 0 else '<a:spcPts val="%d"/>' % (-value * 100))
    pages = []

    # Every line says which box it is of, so that the PDF's text alone tells how many were left.
    page = Page("Clip lines", ONE)
    lines = lambda n, properties="", sizes=(9, 9, 9, 9): "".join(para("n%dl%d" % (n, i), arial(s), properties) for i, s in enumerate(sizes, 1))
    cases = [("", h) for h in (4, 8, 9, 10, 10.3, 10.4, 15, 18.6, 19, 20, 20.6, 20.8, 25, 31, 31.1, 41.3, 41.5)]
    cases += [(spaced(150), h) for h in (10, 11.8, 13.4, 13.7, 15.4, 15.6, 27.3, 28.9, 29.2, 30.9, 31.2)]
    cases += [(spaced(80), h) for h in (6, 8.2, 8.4, 16.4, 16.7, 18.5)] + [(spaced(-18), h) for h in (15.2, 15.6, 17.9, 18.1, 33.3, 33.6, 35.9, 36.1)]
    cases += [('<a:pPr><a:spcAft><a:spcPts val="600"/></a:spcAft></a:pPr>', h) for h in (20.8, 26.6, 26.8, 32.8)]
    cases += [('<a:pPr><a:spcBef><a:spcPts val="600"/></a:spcBef></a:pPr>', h) for h in (20.8, 26.6, 26.8)]
    for at, (properties, height) in enumerate(cases):
        page.put("clip %d, %s pt" % (at, height), (10 + 58 * (at % 9), 10 + 62 * (at // 9), 50, height), fill=NO_FILL, look=style(), line=grey,
                 text=asks(body(lines(at, properties), zero), "clip"))
    more = [("large in the middle", lambda n: lines(n, "", (9, 24, 9, 9)), "", 25), ("large first", lambda n: lines(n, "", (24, 9, 9, 9)), "", 15),
            ("wrapped", lambda n: para("n%dl1 n%dl2 n%dl3 n%dl4" % ((n,) * 4), arial(9)), "", 21, 30),
            ("insets", lambda n: lines(n), 'lIns="0" tIns="127000" rIns="0" bIns="127000"', 40), ("insets, a line more", lambda n: lines(n), 'lIns="0" tIns="127000" rIns="0" bIns="127000"', 41),
            ("empty lines", lambda n: para("n%dl1" % n, arial(9)) + '<a:p><a:endParaRPr sz="900"/></a:p>' * 2 + para("n%dl4" % n, arial(9)), "", 25),
            ("first and last", lambda n: lines(n, '<a:pPr><a:spcBef><a:spcPts val="600"/></a:spcBef></a:pPr>'), 'spcFirstLastPara="1"', 26)]
    more += [("%s, %s pt" % (anchor, h), lambda n: lines(n), 'anchor="%s"' % anchor, h) for anchor in ("ctr", "b") for h in (6, 25, 30)]
    for at, (name, paragraphs, properties, height, *width) in enumerate(more):
        number = 100 + at
        page.put(name, (10 + 58 * (at % 9), 400 + 62 * (at // 9), width[0] if width else 50, height), fill=NO_FILL, look=style(), line=grey,
                 text=asks(body(paragraphs(number), zero + properties if "Ins=" not in properties else properties), "clip"))
    pages.append(page)

    # Where the letters are cut: a frame's box, the rectangle its geometry gives a text, and the insets are three different things here.
    page = Page("Clip edges", ONE)
    four = lines(0)
    long = lambda align="": para("a text that is much too long for the box it stands in", arial(9), '<a:pPr algn="%s"/>' % align if align else "")
    sides = 'lIns="127000" rIns="127000" tIns="0" bIns="0" wrap="none"'
    turned = lambda degrees: ' rot="%d"' % (degrees * 60000)
    cases = [("left", long(), sides, "clip", "clip", {}), ("centred", long("ctr"), sides, "clip", "clip", {}), ("right", long("r"), sides, "clip", "clip", {}),
             ("anchorCtr", long(), sides + ' anchorCtr="1"', "clip", "clip", {}), ("down only", long(), sides, "clip", "overflow", {}),
             ("across only", long(), sides, "overflow", "clip", {}), ("across only, lines", four, zero, "overflow", "clip", {}),
             ("ellipse", four, zero, "clip", "clip", dict(geometry="ellipse")), ("ellipse, long", long(), zero + 'wrap="none"', "clip", "clip", dict(geometry="ellipse")),
             ("ellipse, large", para("Hxg", arial(48)), zero + 'wrap="none"', "clip", "clip", dict(geometry="ellipse")),
             ("shape 90", four, zero, "clip", "clip", dict(xfrm=turned(90))), ("shape 180", four, zero, "clip", "clip", dict(xfrm=turned(180))),
             ("shape 30", four, zero, "clip", "clip", dict(xfrm=turned(30))), ("vert", four, zero + 'vert="vert"', "clip", "clip", {}),
             ("vert270", four, zero + 'vert="vert270"', "clip", "clip", {}), ("body 90", four, zero + 'rot="5400000"', "clip", "clip", {}),
             ("upright in 90", four, zero + 'upright="1"', "clip", "clip", dict(xfrm=turned(90))), ("upright", four, zero + 'upright="1"', "clip", "clip", {}),
             ("shape 30, long", long(), zero + 'wrap="none"', "clip", "clip", dict(xfrm=turned(30))), ("vert, long", long(), zero + 'wrap="none" vert="vert"', "clip", "clip", {}),
             ("ellipsis", four, zero, "ellipsis", "clip", {}), ("ellipsis, long", long(), zero + 'wrap="none"', "ellipsis", "clip", {}),
             ("ellipsis, one line", para("a text that is too long", arial(9)), zero, "ellipsis", "clip", {}), ("stacked", para("abcdefgh", arial(9)), zero + 'vert="wordArtVert"', "clip", "clip", {}),
             ("one large", para("Hxg", arial(48)), zero, "clip", "clip", {}), ("one large, ctr", para("Hxg", arial(48)), zero + 'anchor="ctr"', "clip", "clip", {}),
             ("one large, b", para("Hxg", arial(48)), zero + 'anchor="b"', "clip", "clip", {}), ("one large, insets", para("Hxg", arial(48)), 'lIns="63500" tIns="63500" rIns="63500" bIns="63500"', "clip", "clip", {}),
             ("underlined", para("a text underlined", arial(9, ' u="sng"')) * 3, zero, "clip", "clip", {}),
             ("bullets", "".join(para("item", arial(9), '<a:pPr marL="127000" indent="-127000"><a:buChar char="&#8226;"/></a:pPr>') for _ in range(4)), zero, "clip", "clip", {})]
    for at, (name, paragraphs, properties, vertical, horizontal, extra) in enumerate(cases):
        box = (30 + 88 * (at % 6), 40 + 80 * (at // 6), 60, 25)
        kept = (box[0] + 17.5, box[1] - 17.5, 25, 60) if name in ("shape 90", "upright in 90") else box
        page.absolute(kept, page.shape(name, box, fill=NO_FILL, look=style(), line=grey, text=asks(body(paragraphs, properties), vertical, horizontal), **extra))
    for at, (name, fit) in enumerate((("spAutoFit", "<a:spAutoFit/>"), ("normAutofit", "<a:normAutofit/>"))):
        text = re.sub(r"(<a:bodyPr[^>]*)/>", r"\1>%s</a:bodyPr>" % fit, asks(body(four, zero), "clip"), count=1)
        page.put(name, (30 + 88 * at, 440, 60, 25), fill=NO_FILL, look=style(), line=grey, text=text)
    # Boxes that their insets leave nothing of.
    x = 30
    for number, (w, h, properties) in enumerate(((10, 60, ""), (10, 60, 'lIns="101600" rIns="25400"'), (13, 60, ""), (15, 60, ""), (60, 5, ""), (60, 5, 'anchor="ctr"'), (60, 5, 'anchor="b"'),
                                                 (60, 5, 'tIns="88900" bIns="12700"'), (60, 5, 'tIns="88900" bIns="12700" anchor="b"'))):
        for at, align in enumerate(("l", "ctr", "r") if w < 20 else ("l",)):
            page.put("narrow %d %s" % (number, align) if w < 20 else "low %d" % number, (x, 510, w, h), fill=NO_FILL, look=style(), line=grey,
                     text=body(para("%s%d" % ("nmpq"[at], number), arial(9), '<a:pPr algn="%s"/>' % align), properties))
            x += w + 14 if w < 20 else 0
        if w >= 20:
            page.put("low %d, clipped" % number, (30 + 75 * (number - 4), 640, w, h), fill=NO_FILL, look=style(), line=grey, text=asks(body(para("k%d" % number, arial(9)), properties), "clip"))
            page.frames[-2] = page.frames[-2].replace('<a:off x="%d" y="%d"/>' % (x * EMU, 510 * EMU), '<a:off x="%d" y="%d"/>' % ((30 + 75 * (number - 4)) * EMU, 600 * EMU)).replace(
                '<xdr:pos x="%d" y="%d"/>' % (x * EMU, 510 * EMU), '<xdr:pos x="%d" y="%d"/>' % ((30 + 75 * (number - 4)) * EMU, 600 * EMU))
    pages.append(page)

    page = Page("Clip turns", ONE)
    eight = "".join(para("n0l%d" % i, arial(9)) for i in range(1, 9))
    none = zero + 'wrap="none" '
    cases = [("body 90, long", long(), none + 'rot="5400000"', "clip", "clip", {}), ("body 30, long", long(), none + 'rot="1800000"', "clip", "clip", {}),
             ("body 90, lines", eight, zero + 'rot="5400000"', "clip", "clip", {}), ("shape 90, long", long(), none, "clip", "clip", dict(xfrm=turned(90))),
             ("shape 270, long", long(), none, "clip", "clip", dict(xfrm=turned(270))), ("shape 180, long", long(), none, "clip", "clip", dict(xfrm=turned(180))),
             ("flipV, long", long(), none, "clip", "clip", dict(xfrm=' flipV="1"')), ("upright in 90, long", long(), none + 'upright="1"', "clip", "clip", dict(xfrm=turned(90))),
             ("vert, long, down only", long(), none + 'vert="vert"', "clip", "overflow", {}), ("vert, long, across only", long(), none + 'vert="vert"', "overflow", "clip", {}),
             ("vert, lines", eight, zero + 'vert="vert"', "clip", "clip", {}), ("vert, lines, down only", eight, zero + 'vert="vert"', "clip", "overflow", {}),
             ("vert, lines, across only", eight, zero + 'vert="vert"', "overflow", "clip", {}), ("one large, down only", para("Hxg", arial(48)), none, "clip", "overflow", {}),
             ("one large, across only", para("Hxg", arial(48)), none, "overflow", "clip", {}), ("shape 90, down only", long(), none, "clip", "overflow", dict(xfrm=turned(90))),
             ("shape 90, across only", long(), none, "overflow", "clip", dict(xfrm=turned(90))), ("vert, one large", para("Hxg", arial(48)), none + 'vert="vert"', "clip", "clip", {})]
    for at, (name, paragraphs, properties, vertical, horizontal, extra) in enumerate(cases):
        box = (30 + 120 * (at % 4), 40 + 110 * (at // 4), 60, 25)
        kept = (box[0] + 17.5, box[1] - 17.5, 25, 60) if extra.get("xfrm") in (turned(90), turned(270)) else box
        page.absolute(kept, page.shape(name, box, fill=NO_FILL, look=style(), line=grey, text=asks(body(paragraphs, properties), vertical, horizontal), **extra))
    # How exactly two lines have to fit, and how a stack goes on where its box ends.
    for at in range(8):
        page.put("fits %d" % at, (10 + 58 * at, 600, 50, 20.62 + 0.015 * at), fill=NO_FILL, look=style(), line=grey, text=asks(body(lines(200 + at), zero), "clip"))
    stack = lambda text, more="": body(para(text, arial(9)), zero + 'vert="wordArtVert"' + more)
    for at, (height, text) in enumerate(((20, stack("abcdefgh")), (31.5, stack("abcdefgh")), (45, stack("abcdefgh")), (25, stack("abcdefgh", ' anchorCtr="1"')),
                                         (25, stack("abcdefgh", ' anchor="b"')), (25, stack("WiWiWiWi")), (25, body(para("abc", arial(9)) + para("def", arial(9)), zero + 'vert="wordArtVert"')))):
        page.put("stack %d" % at, (10 + 74 * at, 640, 66, height), fill=NO_FILL, look=style(), line=grey, text=text)
    pages.append(page)

    page = Page("End spaces", ONE)
    at = 0
    under = arial(9, ' u="sng" strike="sngStrike"')
    for wrap in ("none", "square"):
        for name, properties, centred in (("l", "", ""), ("ctr", '<a:pPr algn="ctr"/>', ""), ("r", '<a:pPr algn="r"/>', ""), ("anchorCtr", "", ' anchorCtr="1"'),
                                          ("r, anchorCtr", '<a:pPr algn="r"/>', ' anchorCtr="1"')):
            for what, paragraphs in (("one", para("end          ", under, properties)), ("two", para("end          ", under, properties) + para("without", under, properties)),
                                     ("run", "<a:p>%s<a:r><a:rPr%s</a:rPr><a:t>end</a:t></a:r><a:r><a:rPr%s</a:rPr><a:t>          </a:t></a:r></a:p>" % (properties, arial(9), under)),
                                     ("only", para("          ", under, properties) + para("x", arial(9), properties)), ("before", para("     end", under, properties))):
                page.put("%s %s %s" % (wrap, name, what), (10 + 106 * (at % 5), 10 + 34 * (at // 5), 100, 30), fill=NO_FILL, look=style(), line=grey,
                         text=body(paragraphs, zero + 'wrap="%s"%s' % (wrap, centred)))
                at += 1
    for name, properties in (("wrapped", ""), ("wrapped, ctr", '<a:pPr algn="ctr"/>'), ("wrapped, r", '<a:pPr algn="r"/>')):
        page.put(name, (10 + 106 * (at % 5), 10 + 34 * (at // 5), 100, 30), fill=NO_FILL, look=style(), line=grey,
                 text=body(para("aaaa bbbb cccc dddd          eeee ffff          ", under, properties), zero))
        at += 1
    pages.append(page)

    # The first letter names the face, the second the spacing; the second line of each box ends with a 2.
    page = Page("Deep faces", ONE)
    faces = (("Courier New", 24), ("Segoe Print", 24), ("Segoe Script", 24), ("Arial", 24), ("Calibri", 24), ("Times New Roman", 24), ("Georgia", 24), ("Courier New", 11))
    spacings = (None, 100, 60, 70, 80, 85, 90, 95, 99, 101, 102, 104, 106, 107, 108, 109, 110, 112, 115, 120, 150, 200, -8, -12, -18, -24, -27, -30, -40, -60)
    for i, (face, points) in enumerate(faces):
        for j, value in enumerate(spacings):
            name = chr(65 + i) + chr(97 + j if j < 26 else 48 + j - 26)
            run = ' sz="%d"><a:latin typeface="%s"/>' % (points * 100, face)
            properties = spaced(value) if value else ""
            page.put("%s %d, %s" % (face, points, value), (5 + 35 * (j % 15), 5 + 42 * (2 * i + j // 15), 30, 40), fill=NO_FILL, look=style(),
                     text=body(para(name, run, properties) + para(name + "2", run, properties), zero + 'wrap="none"'))
    pages.append(page)

    page = Page("Lists", ONE)
    number = lambda start="": '<a:pPr marL="254000" indent="-254000"><a:buAutoNum type="arabicPeriod"%s/></a:pPr>' % start
    one, three, dash, sign = ' startAt="1"', ' startAt="3"', '<a:buChar char="-"/>', '<a:buChar char="&#167;"/>'
    wing, red = '<a:buFont typeface="Wingdings"/>', "<a:buClr>%s</a:buClr>" % '<a:srgbClr val="C00000"/>'
    cases = [("start 1", "", [number(), number(one), number(), number(three), number(three), number(one)]), ("start 1 first", "", [number(one), number(), number(one)])]
    listed = lambda inner: '<a:pPr marL="254000" indent="-254000">%s</a:pPr>' % inner
    cases += [("font by level", wing + sign, ["", listed(dash)]), ("font by level, no sign", wing, [listed(dash)]), ("sign by level", sign, ["", listed(wing)]),
              ("number under a font", wing, [number()]), ("own font of the text", wing + sign, [listed("<a:buFontTx/>" + dash)]),
              ("own theme font", wing + sign, [listed('<a:buFont typeface="+mj-lt"/>' + dash)]),
              ("colour and size by level", red + '<a:buSzPct val="200000"/>' + dash, ["", listed(dash)]),
              ("own colour and size of the text", red + '<a:buSzPct val="200000"/>' + dash, [listed("<a:buClrTx/><a:buSzTx/>" + dash)]),
              ("number, theme font by level", '<a:buFont typeface="+mj-lt"/>', [number()]), ("font, own number", "", [listed(wing + '<a:buAutoNum type="arabicPeriod"/>')]),
              ("Courier, own number", "", [listed('<a:buFont typeface="Courier New"/><a:buAutoNum type="arabicPeriod"/>')]),
              ("Courier by level, number", '<a:buFont typeface="Courier New"/>', [number()])]
    for at, (name, by_level, items) in enumerate(cases):
        page.put(name, (10 + 130 * (at % 4), 10 + 90 * (at // 4), 120, 80), fill=NO_FILL, look=style(), line=grey,
                 text=body("".join(para("item %d" % n, arial(9), i) for n, i in enumerate(items, 1)), zero,
                           level(1, ' marL="254000" indent="-254000"', more=by_level) if by_level else ""))
    pages.append(page)
    return pages, {}


def flat_presets():
    """Every preset of spec/drawing/preset-geometries.json without a height, and without a width; then the text of some."""
    import json
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "drawing", "preset-geometries.json"), encoding="utf-8") as table:
        names = sorted(json.load(table)["presets"])
    pages = [Page("No height", ONE), Page("No width", ONE)]
    for at, name in enumerate(names):
        x, y = 20 + 64 * (at % 8), 20 + 42 * (at // 8)
        pages[0].put(name, (x, y, 40, 0), geometry=name, fill=rgb("00A000"), line=line(1))
        pages[1].put(name, (x, y, 0, 26), geometry=name, fill=rgb("00A000"), line=line(1))

    # Where the text of such a frame stands, and a geometry of the file's own whose guides divide by the side that is gone.
    own = ('<a:custGeom><a:avLst/><a:gdLst><a:gd name="a" fmla="*/ w 10000 h"/><a:gd name="b" fmla="pin 0 a 20000"/><a:gd name="c" fmla="*/ w b 20000"/></a:gdLst>'
           '<a:ahLst/><a:cxnLst/><a:rect l="l" t="t" r="r" b="b"/><a:pathLst><a:path><a:moveTo><a:pt x="l" y="t"/></a:moveTo><a:lnTo><a:pt x="c" y="b"/></a:lnTo></a:path>'
           '</a:pathLst></a:custGeom>')
    page = Page("Text", ONE)
    some = ("rect", "ellipse", "rightArrow", "hexagon", "chevron", "homePlate", "leftBrace", "triangle", "octagon", "mathMultiply", "wedgeRectCallout", "roundRect", own)
    for at, name in enumerate(some):
        x, y = 20 + 128 * (at % 4), 20 + 60 * (at // 4)
        text = lambda more: body(para("Hxg", ' sz="900"><a:latin typeface="Arial"/>'), 'lIns="0" tIns="0" rIns="0" bIns="0" ' + more)
        page.put("no height %d" % at, (x, y, 100, 0), geometry=name, line=line(1), look=style(), text=text(""))
        page.put("no width %d" % at, (x, y + 300, 0, 40), geometry=name, line=line(1), look=style(), text=text('wrap="none"'))
    # A level and an upright freeform in the words of Office: every guide of a connection site divides by the path's own side.
    free = ('<a:custGeom><a:avLst/><a:gdLst><a:gd name="x0" fmla="*/ 0 w %d"/><a:gd name="y0" fmla="*/ 0 h %d"/><a:gd name="x1" fmla="*/ %d w %d"/>'
            '<a:gd name="y1" fmla="*/ %d h %d"/></a:gdLst><a:ahLst/><a:cxnLst><a:cxn ang="0"><a:pos x="x0" y="y0"/></a:cxn><a:cxn ang="0"><a:pos x="x1" y="y1"/></a:cxn>'
            '</a:cxnLst><a:rect l="l" t="t" r="r" b="b"/><a:pathLst><a:path w="%d" h="%d"><a:moveTo><a:pt x="0" y="0"/></a:moveTo><a:lnTo><a:pt x="%d" y="%d"/></a:lnTo>'
            '</a:path></a:pathLst></a:custGeom>')
    wide, high = 1270000, 508000
    page.put("level freeform", (148, 208, 100, 0), geometry=free % (wide, 0, wide, wide, 0, 0, wide, 0, wide, 0), line=line(1), look=style(), text=text(""))
    page.put("upright freeform", (276, 208, 0, 40), geometry=free % (0, high, 0, 0, high, high, 0, high, 0, high), line=line(1), look=style())
    for at, more in enumerate(('vert="vert"', 'vert="vert270"', 'upright="1"')):
        page.put("no width, %s" % more[:-1].replace('="', " "), (148 + 60 * at, 260, 0, 40), line=line(1), look=style(), text=text(more))
        page.put("no height, %s" % more[:-1].replace('="', " "), (340 + 60 * at, 260, 40, 0), line=line(1), look=style(), text=text(more))
    page.put("half a level freeform", (404, 208, 100, 0), geometry=free % (wide, 0, wide, wide, 0, 0, wide, 0, wide // 2, 0), line=line(1), look=style())
    pages.append(page)
    return pages, {}


def left_out():
    """Where the lines stand that a clip leaves beside a spacing, and a text whose rectangle has no width or is turned inside out."""
    zero = 'lIns="0" tIns="0" rIns="0" bIns="0" '
    grey = '<a:ln w="3175">%s</a:ln>' % rgb("808080")
    arial = ' sz="900"><a:latin typeface="Arial"/>'
    clipped = lambda text, vertical="clip": text.replace('vertOverflow="overflow" horzOverflow="overflow"', 'vertOverflow="%s" horzOverflow="clip"' % vertical)
    points, share = lambda value: '<a:spcPts val="%d"/>' % (value * 100), lambda value: '<a:spcPct val="%d"/>' % (value * 1000)
    before, after, pitch = (lambda value, tag=tag: "<a:%s>%s</a:%s>" % (tag, value, tag) for tag in ("spcBef", "spcAft", "lnSpc"))
    of = lambda *spacings: "<a:pPr>%s</a:pPr>" % "".join(spacings)
    pages = []

    # Four lines in a box for fewer. Every line says which box it is of.
    page = Page("Clip spacing", ONE)
    four = lambda n, properties: "".join(para("n%dl%d" % (n, i), arial, properties) for i in range(1, 5))
    wrapped = lambda n, properties: para("n%dl1 n%dl2 n%dl3" % (n, n, n), arial, properties) + para("n%dl4 n%dl5" % (n, n), arial, properties)
    ends = 'spcFirstLastPara="1" '
    cases = [(of(after(points(12))), h, "", four) for h in (40, 30, 24, 9)] + [(of(after(share(100))), 40, "", four)]
    cases += [(of(before(points(12))), h, "", four) for h in (40, 30, 9)] + [(of(before(share(100))), 40, "", four)]
    cases += [(of(pitch(share(150))), h, "", four) for h in (40, 30, 14, 9, 4)] + [(of(pitch(share(200))), 45, "", four), (of(pitch(share(80))), 30, "", four), (of(pitch(share(80))), 6, "", four)]
    cases += [(of(pitch(points(18))), 40, "", four), (of(pitch(points(30))), 45, "", four), (of(pitch(points(8))), 22, "", four)]
    cases += [(of(pitch(share(150)), after(points(12))), 45, "", four), (of(before(points(6)), after(points(6))), 40, "", four), (of(before(points(6)), after(points(6))), 30, "", four)]
    cases += [(of(after(points(12))), h, "", wrapped) for h in (25, 45)] + [(of(before(points(12))), 45, "", wrapped)]
    cases += [(of(before(points(12))), h, ends, four) for h in (45, 9)] + [(of(after(points(12))), h, ends, four) for h in (45, 40)]
    cases += [("", h, "", four) for h in (4, 7, 9)] + [(of(after(points(12))), 40, 'vert="vert" ', four), (of(pitch(share(150))), 40, 'vert="vert270" ', four)]
    for at, (properties, height, more, paragraphs) in enumerate(cases):
        for side, anchor in enumerate(("ctr", "b")):
            number = 2 * at + side
            width = 24 if paragraphs is wrapped else 50
            page.put("%s %d, %s pt" % (anchor, number, height), (10 + 58 * (number % 9), 10 + 62 * (number // 9), *((height, width) if "vert" in more else (width, height))),
                     fill=NO_FILL, look=style(), line=grey, text=clipped(body(paragraphs(number, properties), zero + more + 'anchor="%s"' % anchor)))
    page.put("ellipsis", (10 + 58 * 6, 10 + 62 * 7, 50, 40), fill=NO_FILL, look=style(), line=grey, text=clipped(body(four(98, of(after(points(12)))), zero + 'anchor="b"'), "ellipsis"))
    page.put("insets", (10 + 58 * 7, 10 + 62 * 7, 50, 14), fill=NO_FILL, look=style(), line=grey, text=clipped(body(four(99, ""), 'anchor="b"')))
    pages.append(page)

    # The two that count otherwise: a body that keeps the spacing at its two ends, and an ellipsis.
    page = Page("Clip ends", ONE)
    aft, bef, wide = of(after(points(12))), of(before(points(12))), of(pitch(share(150)))
    cases = [(ends, aft, h) for h in (40, 34, 32, 22.5, 22, 9)] + [(ends, of(before(points(12)), after(points(12))), h) for h in (60, 58, 34, 20)]
    cases += [(ends, of(pitch(share(150)), after(points(12))), h) for h in (60, 56, 54, 44)] + [(ends, of(after(share(100))), 41)] + [(ends, wide, h) for h in (40, 30)]
    cases += [("ellipsis", properties, h) for properties, h in ((aft, 40), (aft, 34), (bef, 40), (bef, 24), (wide, 30), ("", 30), ("", 9), (of(pitch(points(30))), 45))]
    cases += [("two", properties, 60) for properties in (aft, bef, wide, "")]
    for at, (which, properties, height) in enumerate(cases):
        for side, anchor in enumerate(("t", "ctr", "b")):
            number = 100 + 3 * at + side
            paragraphs = "</a:p>".join(four(number, properties).split("</a:p>")[:2 if which == "two" else 4]) + "</a:p>"
            page.put("%s %d, %s pt" % (anchor, number, height), (10 + 58 * ((number - 100) % 9), 10 + 62 * ((number - 100) // 9), 50, height), fill=NO_FILL, look=style(), line=grey,
                     text=clipped(body(paragraphs, zero + ("" if which == "ellipsis" else ends) + 'anchor="%s"' % anchor), "ellipsis" if which == "ellipsis" else "clip"))
    pages.append(page)

    # A text rectangle of the file's own: a point, without a width, turned inside out, in width alone, in height alone, without a height.
    page = Page("No text width", ONE)
    own = ('<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l="%s" t="%s" r="%s" b="%s"/><a:pathLst><a:path w="100" h="100"><a:moveTo><a:pt x="0" y="0"/></a:moveTo>'
           '<a:lnTo><a:pt x="100" y="0"/></a:lnTo><a:lnTo><a:pt x="100" y="100"/></a:lnTo><a:lnTo><a:pt x="0" y="100"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>')
    rects = (("0", "0", "0", "0"), ("hc", "t", "hc", "b"), ("r", "b", "l", "t"), ("r", "t", "l", "b"), ("l", "b", "r", "t"), ("l", "vc", "r", "vc"))
    align = lambda value: '<a:pPr algn="%s"/>' % value
    asked = [(zero, "", "", ""), (zero, align("ctr"), "", ""), (zero, align("r"), "", "clip"), ("", "", "", ""), (zero + 'anchor="ctr"', "", "", "clip"), (zero + 'anchor="b"', "", "", ""),
             (zero + 'wrap="none"', align("ctr"), "", "clip"), (zero + 'vert="vert"', "", "", ""), (zero + 'vert="vert270" anchor="b"', "", "", "clip"), ('upright="1"', "", ' rot="5400000"', ""),
             ("", "", ' rot="5400000"', ""), ('vert="vert" anchor="ctr"', align("r"), "", "")]
    for i, rect in enumerate(rects):
        for j, (properties, aligned, xfrm, vertical) in enumerate(asked):
            name = "%s%s" % (chr(97 + i), chr(97 + j))
            text = body(para("%s1 %s2" % (name, name), arial, aligned) + para("%s3" % name, arial, aligned), properties)
            page.put("rectangle %s" % name, (30 + 88 * (j % 6), 20 + 56 * (2 * i + j // 6), 40, 30), geometry=own % rect, xfrm=xfrm, fill=NO_FILL, look=style(), line=grey,
                     text=clipped(text) if vertical else text)
    pages.append(page)

    # The one preset whose text rectangle the standard's table states with two sides exchanged, and shapes whose handles leave the text no room.
    page = Page("Pie", ONE)
    handles = lambda **values: "".join('<a:gd name="%s" fmla="val %d"/>' % pair for pair in values.items())
    for i, (properties, aligned) in enumerate((('anchor="ctr"', align("ctr")), (zero, ""), (zero + 'anchor="b"', align("r")))):
        x = 20
        for j, (w, h, guides) in enumerate(((72, 72, ""), (110, 60, ""), (50, 72, ""), (160, 40, ""), (72, 72, handles(adj1=5400000, adj2=10800000)))):
            words = " ".join("p%d%d%s" % (i, j, c) for c in "abcd")
            page.put("pie %d%d" % (i, j), (x, 20 + 82 * i, w, h), geometry="pie", guides=guides, fill=NO_FILL, look=style(), line=grey, text=clipped(body(para(words, arial, aligned), properties)))
            x += w + 10
    ended = (("plus", handles(adj=50000)), ("frame", handles(adj1=50000)), ("rightArrow", handles(adj1=100000, adj2=100000)), ("leftRightArrow", handles(adj1=100000, adj2=50000)),
             ("star8", handles(adj=0)), ("roundRect", handles(adj=50000)))
    for i, (properties, aligned) in enumerate((('anchor="ctr"', align("ctr")), ('anchor="t"', ""))):
        for j, (name, guides) in enumerate(ended):
            page.put("%s %d" % (name, i), (20 + 74 * j, 290 + 74 * i, 60, 60), geometry=name, guides=guides, fill=NO_FILL, look=style(), line=grey,
                     text=clipped(body(para("e%d%da e%d%db" % (i, j, i, j), arial, aligned), properties)))
    pages.append(page)

    # Insets of two lengths, in the rectangles above, in a frame without a height and in frames smaller than their insets.
    page = Page("Uneven insets", ONE)
    first, second = 'lIns="254000" tIns="152400" rIns="0" bIns="0" ', 'lIns="0" tIns="0" rIns="254000" bIns="152400" '
    places = [(own % rect, 40, 30) for rect in rects] + [("rect", 40, 0), ("rect", 40, 5), ("rect", 10, 30)]
    for i, (geometry, width, height) in enumerate(places):
        for j, (properties, aligned) in enumerate(((first, ""), (first + 'anchor="ctr"', align("ctr")), (first + 'anchor="b"', align("r")), (second, ""), (second + 'anchor="ctr"', align("ctr")), (second + 'anchor="b"', align("r")))):
            page.put("uneven %d%d" % (i, j), (30 + 88 * j, 20 + 70 * i, width, height), geometry=geometry, fill=NO_FILL, look=style(), line=grey, text=body(para("u%d%d" % (i, j), arial, aligned), properties))
    pages.append(page)
    return pages, {}


def faces():
    """How high a line is in every face of spec/fonts/excel-line-metrics.txt, and in one that Windows does not know."""
    zero = 'lIns="0" tIns="0" rIns="0" bIns="0" '
    grey = '<a:ln w="3175">%s</a:ln>' % rgb("808080")
    table = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fonts", "excel-line-metrics.txt")
    with open(table, encoding="utf-8") as rows:
        fields = [row.split(";") for row in rows if row.count(";") > 7 and not row.startswith(("#", "text", "advances"))]
    families = list(dict.fromkeys(f[0] for f in fields))
    run = lambda points, face, more="", attributes="": ' sz="%d"%s><a:latin typeface="%s"%s/>' % (points * 100, more, face, attributes)
    pages = []

    def two_lines(page, at, face, points, more="", attributes="", across=9, wide=60, high=84):
        text = body(para("Hxg", run(points, face, more, attributes)) * 2, zero + 'wrap="none"')
        page.put(("%s;%s;%s;%s" % (face, more, attributes, points)).replace('"', "'"), (wide * (at % across), high * (at // across), wide - 4, high - 4), fill=NO_FILL, look=style(), text=text)

    for part in range(0, len(families), 72):
        page = Page("Every face %d" % (1 + part // 72), ONE)
        for at, face in enumerate(families[part:part + 72]):
            two_lines(page, at, face, 24)
        pages.append(page)

    # Every row of the table once more, in its own weight and slope and at a size that is no whole number of pixels.
    slopes = {"r": "", "b": ' b="1"', "i": ' i="1"', "bi": ' b="1" i="1"'}
    page = Page("Every style", ONE)
    for at, (face, first) in enumerate((f[0], f[1].split()[0]) for f in fields):
        two_lines(page, at, face, 11, slopes[first], across=12, wide=45, high=38)
    pages.append(page)

    page = Page("Unknown", ONE)
    names = ("Helvetica", "Times", "Courier", "Geneva", "Frutiger 45 Light", "Nosuch", "Nosuch Sans", "Nosuch Serif", "Nosuch Mono", "Lato", "Roboto", "Century Schoolbook", "Cambria Math", "Tw Cen MT")
    hints = ("", ' pitchFamily="34" charset="0"', ' pitchFamily="18" charset="0"', ' pitchFamily="49" charset="0"', ' panose="020B0604020202020204" pitchFamily="34" charset="0"',
             ' panose="02020603050405020304" pitchFamily="18" charset="0"', ' panose="02070309020205020404" pitchFamily="49" charset="0"', ' pitchFamily="66" charset="0"', ' pitchFamily="2" charset="2"')
    for at, (face, attributes) in enumerate([(n, "") for n in names] + [("Nosuch", h) for h in hints[1:]] + [("Geneva", h) for h in hints[1:4]]):
        two_lines(page, at, face, 24, attributes=attributes)
    pages.append(page)

    # Faces that the table does not have: Office's and Windows' own, East Asian ones among them, and names of other systems.
    page = Page("Other faces", ONE)
    others = ("Century Schoolbook", "Cambria Math", "Tw Cen MT", "Franklin Gothic Book", "Segoe UI Semilight", "Segoe UI Black", "Segoe UI Symbol", "Segoe UI Emoji", "Segoe UI Variable",
              "Segoe Print", "Bahnschrift", "Cascadia Code", "Cascadia Mono", "Sitka Text", "Ebrima", "Nirmala UI", "Leelawadee UI", "Sylfaen", "Perpetua", "Bell MT",
              "Bodoni MT", "Goudy Old Style", "Lucida Bright", "Arial Rounded MT Bold", "Candara Light", "Corbel Light", "Monotype Corsiva", "Papyrus", "MS Reference Sans Serif", "Lato", "Roboto",
              "Open Sans", "Avenir Next LT Pro", "Univers", "Segoe Pro Semibold", "Yu Gothic UI", "Yu Gothic Light", "Yu Mincho", "MS Mincho", "MS PMincho", "MingLiU", "NSimSun", "SimSun-ExtB", "KaiTi", "FangSong",
              "DengXian", "Microsoft JhengHei", "Microsoft YaHei UI", "Malgun Gothic Semilight", "Arial Unicode MS", "BIZ UDGothic", "Helv", "Tms Rmn", "Monaco", "Palatino", "New York",
              "Swiss 721", "MS Sans Serif", "MS Serif", "System", "Noto Sans", "Helvetica Neue", "Menlo", "Calisto MT", "&#65325;&#65331; &#65328;&#12468;&#12471;&#12483;&#12463;", "&#23435;&#20307;")
    for at, face in enumerate(others):
        two_lines(page, at, face, 24)
    pages.append(page)

    # Two faces in one line, the space around paragraphs in per cent, and an empty line.
    page = Page("Mixed", ONE)
    piece = lambda points, face, text: '<a:r><a:rPr lang="en-US"%s</a:rPr><a:t>%s</a:t></a:r>' % (run(points, face), text)
    pairs = (("Arial", "Segoe UI"), ("Segoe UI", "Arial"), ("Georgia", "Segoe UI"), ("Arial", "Courier New"), ("Courier New", "Arial"), ("Calibri", "Georgia"))
    for at, (one, other) in enumerate(pairs):
        for row, (a, b) in enumerate(((24, 24), (24, 23), (23, 24))):
            text = body(("<a:p>%s%s</a:p>" % (piece(a, one, "H"), piece(b, other, "x"))) * 2, zero + 'wrap="none"')
            page.put("%s %d and %s %d" % (one, a, other, b), (60 * at, 84 * row, 56, 80), fill=NO_FILL, look=style(), text=text)
    spaced = lambda value: "<a:pPr><a:lnSpc>%s</a:lnSpc></a:pPr>" % ('<a:spcPct val="%d"/>' % (value * 1000) if value > 0 else '<a:spcPts val="%d"/>' % (-value * 100))
    percent = lambda side, value: '<a:pPr><a:%s><a:spcPct val="%d"/></a:%s></a:pPr>' % (side, value * 1000, side)
    for at, face in enumerate(("Segoe UI", "Georgia", "Calibri", "Arial", "Aptos Narrow", "Verdana")):
        for row, properties in enumerate((percent("spcBef", 100), percent("spcAft", 50), "", None)):
            text = para("Hx", run(24, face), properties) * 2 if properties is not None else (
                para("Hx", run(24, face)) + '<a:p><a:endParaRPr lang="en-US"%s</a:endParaRPr></a:p>' % run(24, face) + para("Hx", run(24, face)))
            page.put("%s %d" % (face, row), (60 * at, 260 + 100 * row, 56, 96), fill=NO_FILL, look=style(), text=body(text, zero + 'wrap="none"'))
    # Two faces in one line under a spacing, and what stands in a line without being its text: blanks, the paragraph's end, a break, a bullet.
    cases = [(first + second, properties) for first, second in ((piece(24, "Arial", "H"), piece(24, "Courier New", "x")), (piece(24, "Arial", "H"), piece(23, "Segoe UI", "x")))
             for properties in (spaced(80), spaced(150), spaced(200), spaced(-30), percent("spcBef", 100))]
    asian = lambda text: '<a:r><a:rPr lang="ja-JP" sz="2400"><a:latin typeface="Calibri"/><a:ea typeface="MS PGothic"/></a:rPr><a:t>%s</a:t></a:r>' % text
    raised = lambda face: '<a:r><a:rPr lang="en-US"%s</a:rPr><a:t>x</a:t></a:r>' % run(24, face, ' baseline="30000"')
    listed = lambda face, sign: '<a:pPr marL="254000" indent="-254000"><a:buFont typeface="%s"/><a:buChar char="%s"/></a:pPr>' % (face, sign)
    plain = piece(24, "Arial", "H")
    cases += [(plain + piece(24, "Segoe UI", "   "), ""), (plain + '<a:endParaRPr lang="en-US"%s</a:endParaRPr>' % run(24, "Segoe UI"), ""), (plain + '<a:br><a:rPr lang="en-US"%s</a:rPr></a:br>' % run(24, "Segoe UI") + plain, ""),
              (plain, listed("Segoe UI Symbol", "&#8226;")), (plain, listed("Wingdings", "&#167;")), (asian("&#26085;&#26412;"), ""), (asian("H&#26412;"), ""), (asian("Hx"), ""), (plain + raised("Segoe UI"), ""), (plain + raised("Arial"), "")]
    for at, (runs, properties) in enumerate(cases):
        page.put("case %d" % at, (365 + 60 * (at % 3), 98 * (at // 3), 56, 94), fill=NO_FILL, look=style(), text=body(("<a:p>%s%s</a:p>" % (properties, runs)) * 2, zero + 'wrap="none"'))
    pages.append(page)

    # What ends a line of 12 pt Arial, a paragraph's end or a break, in another face and at another size. The two lines below are plain.
    page = Page("Ends", ONE)
    mark = lambda kind, points, face="", more="": '<a:%s lang="en-US"%s%s</a:%s>' % (
        kind, ' sz="%d"' % (points * 100) if points else "", more + ('><a:latin typeface="%s"/>' % face if face else ">"), kind)
    end = lambda *look, **more: mark("endParaRPr", *look, **more)
    broken = lambda *look: "<a:br>%s</a:br>" % mark("rPr", *look) + small
    small, tiny = piece(12, "Arial", "H"), piece(9, "Arial", "x")
    cases = [("", small + end(*look)) for look in ((24, "Arial"), (24, "Segoe UI"), (12, "Segoe UI"), (6, "Segoe UI"), (0, "Segoe UI"), (0,), (12,), (6,), (24,), (12, "Courier New"), (24, "Courier New"), (12, "Meiryo"))]
    cases += [("", small + broken(*look)) for look in ((24, "Arial"), (24, "Segoe UI"), (12, "Segoe UI"), (6, "Segoe UI"), (0,), (12,))] + [("", small + "<a:br/>" + small)]
    cases += [("", tiny + small + end(24, "Segoe UI")), ("", small + tiny + end(24, "Segoe UI")), ("", tiny + end(12, "Segoe UI")), ("", tiny + end(0,)),
              (spaced(150), small + end(24, "Segoe UI")), (spaced(80), small + end(12, "Segoe UI")), ("", small + end(12, "Segoe UI", more=' b="1"')),
              ("", piece(12, "Arial", "HH HH HH") + end(12, "Segoe UI")), ("", piece(12, "Arial", "HH HH HH") + end(24, "Segoe UI")), ("", piece(12, "Segoe UI", "H") + end(12, "Arial")), ("", small + tiny + end(9, "Segoe UI"))]
    # And what else may say which font that is, or how large: the level's font, the paragraph's, a scale of the text, a raised run, a field.
    given = '<a:defRPr><a:latin typeface="Segoe UI"/></a:defRPr>'
    cases += [("level", small + end(12,)), ("level", small), ("<a:pPr>%s</a:pPr>" % given, small + end(12,)), ("scale", small + end(24, "Segoe UI")),
              ("", '<a:r><a:rPr lang="en-US"%s</a:rPr><a:t>H</a:t></a:r>' % run(12, "Arial", ' baseline="30000"') + end(12, "Segoe UI")),
              ("", '<a:fld id="{B5A2C0D4-0000-4000-8000-000000000001}" type="TxLink"><a:rPr lang="en-US"%s</a:rPr><a:t>H</a:t></a:fld>' % run(12, "Arial") + end(12, "Segoe UI"))]
    for at, (properties, runs) in enumerate(cases):
        text = body("<a:p>%s%s</a:p><a:p>%s</a:p><a:p>%s</a:p>" % (properties if "<" in properties else "", runs, small, small),
                    zero + ("" if "HH HH" in runs else 'wrap="none"'), "<a:lvl1pPr>%s</a:lvl1pPr>" % given if properties == "level" else "")
        if properties == "scale":
            text = text.replace("/><a:lstStyle>", '><a:normAutofit fontScale="50000"/></a:bodyPr><a:lstStyle>', 1)
        page.put("end %d" % at, (58 * (at % 9), 10 + 118 * (at // 9), 30 if "HH HH" in runs else 50, 114), fill=NO_FILL, look=style(), line=grey, text=text)
    pages.append(page)

    # Four lines in a box for fewer, in faces another one stands in for. Every line says which box it is of.
    page = Page("Clip faces", ONE)
    lasting = lambda text: text.replace('vertOverflow="overflow" horzOverflow="overflow"', 'vertOverflow="clip" horzOverflow="clip"')
    shares = (1.02, 1.98, 2.02, 2.1, 2.98, 3.02, 3.2, 3.98, 4.02)
    for row, (face, height) in enumerate((("Georgia", 2327), ("Segoe UI", 2724), ("Aptos Narrow", 2631), ("Verdana", 2489), ("Garamond", 2304), ("Tahoma", 2472), ("Trebuchet MS", 2378), ("Century Gothic", 2511), ("Nosuch", 2355))):
        for at, share in enumerate(shares):
            text = "".join(para("n%d%dl%d" % (row, at, i), run(9, face)) for i in range(1, 5))
            page.put("%s, %s lines" % (face, share), (58 * at, 78 * row, 50, share * height * 9 / 2048), fill=NO_FILL, look=style(), line=grey,
                     text=lasting(body(text, zero + ('anchor="b"' if at % 2 else ""))))
    pages.append(page)

    # A line that holds no letter, in a paragraph before one of 12 pt Arial: how high it is, under a level of 24 pt Arial and without one.
    page = Page("Last lines", ONE)
    bare = lambda points=0, text="", face="": "<a:r>%s<a:t>%s</a:t></a:r>" % (mark("rPr", points, face), text)
    field = lambda points, cached="<a:t></a:t>": '<a:fld id="{B5A2C0D4-0000-4000-8000-000000000001}" type="TxLink">%s%s</a:fld>' % (mark("rPr", points), cached)
    feed = lambda *look: bare(look[0], "&#10;", *look[1:])
    high = '<a:defRPr sz="2400"><a:latin typeface="Arial"/></a:defRPr>'
    stop = lambda *look: "<a:br>%s</a:br>" % mark("rPr", *look)
    cases = ["", bare(), bare(9), field(9), bare(0, "H&#10;"), bare(9, "H&#10;"), bare(9, "H&#10;") + end(24,), bare(9, "H&#10;") + end(24, "Meiryo"), bare(9, "H") + feed(18),
             bare(9, "H") + stop(9), bare(9, "H") + stop(24) + end(9,), bare(9, "H") + stop(18) + bare(24), bare(9, "H") + stop(18) + end(0,), bare(9, "H&#10;") + bare(24),
             bare(9, "H&#10;") + stop(24) + bare(9, "H"), bare(9, "H") + feed(18) + feed(24) + bare(9, "H"), bare(9, "H&#10;&#10;") + bare(12, "H"), bare(9, "H") + stop(18) + stop(24) + bare(9, "H")]
    cases = [("", case) for case in cases] + [("level", case) for case in cases] + [("<a:pPr>%s</a:pPr>" % high, bare())]
    cases += [("level", case) for case in (field(0), field(9, ""), bare(9, "H") + field(18), field(18) + bare(9, "H"), field(9) + end(18,), field(9) + bare(18), bare(9, "H") + stop(18) + field(9),
                                           bare(9, "H&#10;") + field(18), bare(9, "H&#10;", "Meiryo"), bare(9, "H&#10;", "Meiryo") + end(24, "Arial"), bare(9, "H&#10;", "Meiryo") + stop(24, "Arial") + bare(9, "H"),
                                           bare(9, "H") + feed(9, "Meiryo") + bare(9, "H"), bare(9, "H") + bare(18, "&#10;H"), feed(9) + bare(18, "H"), stop(9), stop(9) + stop(18))]
    for at, (properties, runs) in enumerate(cases):
        text = body("<a:p>%s%s</a:p><a:p>%s</a:p>" % (properties if "<" in properties else "", runs, small), zero + 'wrap="none"',
                    "<a:lvl1pPr>%s</a:lvl1pPr>" % high if properties == "level" else "")
        page.put("last %d" % at, (58 * (at % 9), 10 + 88 * (at // 9), 50, 84), fill=NO_FILL, look=style(), line=grey, text=text)
    # And ends in the very font of a text whose bold or italic is not as high as its regular style.
    for at, (face, more) in enumerate((("Ebrima", ' b="1"'), ("Calisto MT", ' i="1"'), ("Goudy Old Style", ' i="1"'))):
        text = body(para("Hx", run(20, face, more)).replace("</a:p>", "%s</a:p>" % end(20, face, more=more)) * 2, zero + 'wrap="none"')
        page.put("same %d" % at, (58 * (6 + at), 538, 50, 84), fill=NO_FILL, look=style(), line=grey, text=text)
    pages.append(page)
    return pages, {}


def more_charts():
    pages, parts = [], []
    for at, turn in enumerate((45, 60, 120, 270), 1):
        page = Page("turned %d" % turn, ONE)
        parts.append(("xl/charts/chart%d.xml" % at, CHART_KIND, chart_part("C00000")))
        box = (160, 200, 260, 120)
        page.absolute(box, page.group("group", box, box, [
            page.chart("chart", (160, 200, 200, 120), "chart%d.xml" % at),
            page.shape("box", (380, 200, 40, 120), fill=rgb("00A000"))], ' rot="%d"' % (turn * 60000)))
        pages.append(page)
    return pages, dict(parts=parts)


def edges():
    """How far a picture, a chart, a group and a text that overflows extend the printed sheet, read off its own grid."""
    grid = '<printOptions gridLines="1"/>'
    corner = lambda column, row: (column, 0, row, 0)
    red = png(8, 8, lambda x, y: (200, 0, 0))
    pages, parts = [], [("xl/charts/chart1.xml", CHART_KIND, chart_part("C00000")), ("xl/media/image1.png", None, red)]
    page = Page("Picture to edge", ONE, options=grid)
    page.relations.append(("rId1", REL + "/image", "../media/image1.png"))
    page.cells_anchor(corner(1, 8), corner(3, 10), (
        '<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="Picture"/><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/>'
        '</a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="12700" cy="12700"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>'
        '</xdr:spPr></xdr:pic>'))
    pages.append(page)
    page = Page("Chart to edge", ONE, options=grid)
    page.cells_anchor(corner(1, 8), corner(3, 10), page.chart("Chart", (0, 0, 10, 10), "chart1.xml"))
    pages.append(page)
    box = (0, 0, 100, 100)
    for name, member in (("Group to edge", box), ("Group with less in it", (0, 0, 70, 70)), ("Group with more in it", (0, 0, 130, 130))):
        page = Page(name, ONE, options=grid)
        page.cells_anchor(corner(1, 8), corner(3, 10), page.group("Group", box, box, [page.shape("Member", member, fill=rgb("00A000"))]))
        pages.append(page)

    # Rows 2 pt high below the first ten, so that the last printed one says where Excel's end is.
    fine = ONE + "".join('<row r="%d" ht="2" customHeight="1"/>' % r for r in range(11, 141))
    for points in (11, 24, 48):
        for height, margin in ((4, 0), (200, 0)):
            page = Page("%d pt in %d" % (points, height), fine, options=grid)
            text = body(para("Hxg", ' sz="%d"><a:latin typeface="Arial"/>' % (points * 100)), 'lIns="0" tIns="0" rIns="0" bIns="0" wrap="none"' + (' anchor="b"' if height > 100 else ""))
            page.absolute((60, 170, 60, height) if height < 100 else (60, 170, 60, 60), page.shape("Text", (60, 170, 60, height if height < 100 else 60), fill=NO_FILL, look=style(), text=text))
            pages.append(page)
    return pages, dict(parts=parts)


# ---------------------------------------------------------------------------------------------- the workbooks of spec/fixtures

def rules():
    """LAY/shape-rules: one shape for each rule that was read out of Excel's PDF."""
    pages = []
    square = lambda at, top: (10 + 48 * (at % 10), top + 44 * (at // 10), 36, 30)

    page = Page("Colours", ONE)
    cases = [(name, '<a:schemeClr val="%s"/>' % name) for name in ("tx1", "bg1", "tx2", "bg2")]
    cases += [("accent1 " + chain_text(chain), '<a:schemeClr val="accent1">%s</a:schemeClr>' % "".join(step(*s) for s in chain)) for chain in (
        [("lumMod", 60000), ("lumOff", 40000)], [("lumOff", 40000), ("lumMod", 60000)], [("satMod", 200000), ("lumMod", 50000)],
        [("shade", 51000), ("satMod", 130000)], [("tint", 40000), ("shade", 60000)], [("inv", None)], [("alpha", 80000), ("alphaMod", 50000)])]
    cases += [("prst dkSeaGreen", '<a:prstClr val="dkSeaGreen"/>'), ("scrgb", '<a:scrgbClr r="20000" g="50000" b="80000"/>'),
              ("hsl", '<a:hslClr hue="13000000" sat="30000" lum="70000"/>')]
    for at, (name, element) in enumerate(cases):
        page.put(name, square(at, 20), fill="<a:solidFill>%s</a:solidFill>" % element)
    page.put("line tx2", square(0, 120), fill=NO_FILL, line='<a:ln w="38100">%s</a:ln>' % scheme("tx2"))
    page.put("run bg2", square(1, 120), fill=scheme("tx1"), text=body(para("Hxg", ' sz="1400">' + scheme("bg2")), 'lIns="0" rIns="0"'))
    page.put("fontRef tx2", square(2, 120), fill=NO_FILL, look=style(text='<a:schemeClr val="tx2"/>'), text=body(para("Hxg", ' sz="1400">'), 'lIns="0" rIns="0"'))
    page.put("fillRef accent6", square(3, 120), look=style(fill=1, colour='<a:schemeClr val="accent6"/>'))
    page.put("phClr without a reference", square(4, 120), fill=scheme("phClr"))
    pages.append(page)

    page = Page("Lines", ONE)
    for row, (name, stated) in enumerate((("nothing", ""), ("a width", '<a:ln w="38100"/>'), ("a colour", "<a:ln>%s</a:ln>" % rgb("C00000")),
                                          ("an end", '<a:ln><a:headEnd type="triangle"/></a:ln>'))):
        for column in (1, 2):
            box = (10 + 70 * column - 70, 20 + 34 * row, 56, 20)
            page.absolute(box, page.shape("%s over lnRef %d" % (name, column), box, geometry="line", line=stated, kind="cxnSp", look=style(line=column)))
    for at, (name, more) in enumerate((("no width", ' w="0"'), ("flat dashes", ' w="38100" cap="flat"'), ("round dashes", ' w="38100" cap="rnd"'),
                                       ("square dashes", ' w="38100" cap="sq"'))):
        page.put(name, (170, 20 + 20 * at, 120, 0), geometry="line", kind="cxnSp",
                 line="<a:ln%s>%s%s</a:ln>" % (more, rgb("0000C0"), "" if at == 0 else '<a:prstDash val="dash"/>'))
    page.put("no join stated", (170, 110, 60, 34), fill=NO_FILL, line='<a:ln w="101600">%s</a:ln>' % rgb("5A8C28"))
    page.cells_anchor((1, 0, 11, 6), (4, 0, 11, 6), page.shape("level line", (48, 171, 144, 0), geometry="line", line=line(), kind="cxnSp"))
    page.cells_anchor((5, 6, 11, 6), (5, 6, 14, 6), page.shape("upright line", (246, 171, 0, 45), geometry="line", line=line(), kind="cxnSp"))
    page.put("rectangle without a height", (48, 186, 120, 0), fill=rgb("00A000"), line=line(3))
    page.put("point", (200, 186, 0, 0), fill=NO_FILL, line=line(6))
    box = (48, 200, 144, 0)
    page.absolute(box, page.group("group without a height", box, box, [
        page.shape("left rule", (48, 200, 60, 0), geometry="line", line=line(4, "0000C0"), kind="cxnSp"),
        page.shape("right rule", (120, 200, 72, 0), geometry="line", line=line(1, "0000C0"), kind="cxnSp")]))
    for at, name in enumerate(("rightArrow", "arc", "bracePair", "mathMultiply")):
        page.put(name + " without a height", (48 + 64 * at, 232, 48, 0), geometry=name, line=line(2))
        page.put(name + " without a width", (320 + 24 * at, 20, 0, 48), geometry=name, line=line(2))
    page.put("level freeform", (320, 110, 96, 0), line=line(2), geometry=(
        '<a:custGeom><a:avLst/><a:gdLst><a:gd name="x0" fmla="*/ 0 w 1219200"/><a:gd name="y0" fmla="*/ 0 h 0"/></a:gdLst><a:ahLst/><a:cxnLst><a:cxn ang="0">'
        '<a:pos x="x0" y="y0"/></a:cxn></a:cxnLst><a:rect l="l" t="t" r="r" b="b"/><a:pathLst><a:path w="1219200" h="0"><a:moveTo><a:pt x="0" y="0"/></a:moveTo>'
        '<a:lnTo><a:pt x="1219200" y="0"/></a:lnTo></a:path></a:pathLst></a:custGeom>'))
    pages.append(page)

    page = Page("Text", ONE)
    plain = 'lIns="0" tIns="0" rIns="0" bIns="0" '
    number = lambda scheme_, more="": '<a:pPr%s><a:buAutoNum type="%s"/></a:pPr>' % (more, scheme_)
    dash = '<a:pPr marL="180000" indent="-180000"><a:buChar char="&#8211;"/></a:pPr>'
    words = "one two three four five six seven eight nine ten"
    turned = ' rot="5400000"'
    cases = [
        ("levels", level(1, run=' sz="900" b="1">') + level(2, ' marL="180000" indent="-90000"', ' sz="800">' + rgb("C00000"), '<a:buChar char="&#8226;"/>'),
         para("First") + para("under it", properties='<a:pPr lvl="1"/>') + para("Second") + para("own size", ' sz="1200">', '<a:pPr lvl="1"/>'), "", {}),
        ("numbers", "", para("one", properties=number("arabicPeriod")) + para("deeper", properties=number("alphaLcParenR", ' lvl="1"'))
         + para("deeper", properties=number("alphaLcParenR", ' lvl="1"')) + para("two", properties=number("arabicPeriod")) + para("a dash", properties=dash)
         + para("one again", properties=number("arabicPeriod")), "", {}),
        ("80 percent", "", para(words, ' sz="1000">', '<a:pPr><a:lnSpc><a:spcPct val="80000"/></a:lnSpc></a:pPr>'), "", {}),
        ("150 percent", "", para(words, ' sz="1000">', '<a:pPr><a:lnSpc><a:spcPct val="150000"/></a:lnSpc></a:pPr>'), "", {}),
        ("18 points", "", para(words, ' sz="1000">', '<a:pPr><a:lnSpc><a:spcPts val="1800"/></a:lnSpc></a:pPr>'), "", {}),
        ("not kerned", "", para("To Ta AV fi tt", ' sz="1400">'), "", {}), ("kerned", "", para("To Ta AV fi tt", ' sz="1400" kern="1200">'), "", {}),
        ("a scale", "", para(words, ' sz="1100">'), "fit", {}), ("centred", "", para("centred   ", properties='<a:pPr algn="ctr"/>'), "", {}),
        ("a long word", "", para("a ConfidentialityAgreementNumberTwelve b", ' sz="1000">'), "", {}),
        ("the theme's headings", "", para("Headings", ' sz="1200">'), "", dict(look=style(font="major"))),
        ("upright, lying across", "", para(words, ' sz="900">'), 'upright="1"', dict(xfrm=turned)),
        ("body turned by 30", "", para(words, ' sz="900">'), 'rot="1800000"', {})]
    for at, (name, levels, paragraphs, properties, more) in enumerate(cases):
        text = body(paragraphs, plain + (properties if properties != "fit" else ""), levels)
        if properties == "fit":
            text = re.sub(r"(<a:bodyPr[^>]*)/>", r"\1><a:normAutofit fontScale='62500' lnSpcReduction='0'/></a:bodyPr>", text, count=1)
        page.put(name, (10 + 98 * (at % 5), 20 + 100 * (at // 5), 88, 84), fill=NO_FILL, line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), text=text,
                 **dict(dict(look=style()), **more))
    page.cells = ONE + '<row r="30"><c r="A30"><v>30</v></c></row><row r="41"><c r="A41"><v>41</v></c></row>'
    page.put("without a height", (10, 330, 88, 0), fill=NO_FILL, look=style(), text=body(para("On the line", ' sz="1100">')))
    four = "".join(para("line %d" % n, ' sz="1000">') for n in (1, 2, 3, 4))
    clip = lambda text: text.replace('vertOverflow="overflow" horzOverflow="overflow"', 'vertOverflow="clip" horzOverflow="clip"')
    spaced = lambda value: '<a:pPr><a:lnSpc><a:spcPct val="%d"/></a:lnSpc></a:pPr>' % (value * 1000)
    words = '<a:pPr algn="%s"/>'
    inside = lambda face, text: '<a:r><a:rPr sz="1200"><a:latin typeface="%s"/></a:rPr><a:t>%s</a:t></a:r>' % (face, text)
    more = [("two of four lines", 30, clip(body(four, plain))), ("two of four, in the middle", 30, clip(body(four, plain + 'anchor="ctr"'))),
            ("two of four, at the bottom", 30, clip(body(four, plain + 'anchor="b"'))), ("cut across", 30, clip(body(para("too long for its box", ' sz="1200">'), 'lIns="127000" tIns="0" wrap="none"'))),
            ("upright, lower than its insets", 5, clip(body(para("low", ' sz="1000">'), 'tIns="50800" bIns="50800" upright="1"'))),
            ("deep letters", 60, body(para("Hxg", ' sz="2400"><a:latin typeface="Courier New"/>', spaced(120)), plain)),
            ("deep letters, tight", 60, body(para("Hxg", ' sz="2400"><a:latin typeface="Courier New"/>', spaced(80)), plain)),
            ("spaces that count", 30, body(para("right     ", ' sz="1000" u="sng">', words % "r"), plain + 'wrap="none"')),
            ("spaces that hang", 30, body(para("right     ", ' sz="1000" u="sng">', words % "r"), plain)),
            ("a start of 1", 60, body(para("one", properties='<a:pPr marL="228600" indent="-228600"><a:buAutoNum type="arabicPeriod"/></a:pPr>')
                                      + para("two", properties='<a:pPr marL="228600" indent="-228600"><a:buAutoNum type="arabicPeriod" startAt="1"/></a:pPr>'), plain)),
            ("a bullet in its level's font", 30, body(para("item", properties='<a:pPr><a:buChar char="-"/></a:pPr>'), plain,
                                                      level(1, ' marL="228600" indent="-228600"', more='<a:buFont typeface="Wingdings"/>'))),
            ("a run of one space", 30, body("<a:p><a:r><a:rPr sz=\"1000\" b=\"1\"/><a:t>two</a:t></a:r><a:r><a:rPr sz=\"1000\"/><a:t> </a:t></a:r><a:r><a:rPr sz=\"1000\"/>"
                                            "<a:t>words</a:t></a:r></a:p>", plain)),
            ("three of four, as high as the file's font", 35, clip(body("".join(para("line %d" % n, ' sz="1000"><a:latin typeface="Georgia"/>') for n in (1, 2, 3, 4)), plain))),
            ("other fonts in a line and at its end", 72, body(
                "<a:p>%s%s</a:p><a:p>%s%s</a:p>%s" % (inside("Arial", "One"), inside("Segoe UI", " and two"), inside("Arial", "An end"),
                                                      '<a:endParaRPr sz="1800"><a:latin typeface="Segoe UI"/></a:endParaRPr>', para("Plain", ' sz="1200"><a:latin typeface="Arial"/>') * 2), plain)),
            ("fonts of other rules", 72, body("".join(para(text, ' sz="1200"><a:latin typeface="%s"/>' % face) for face, text in (
                ("Aptos Narrow", "Aptos"), ("MS PGothic", "Gothic"), ("No such font", "Nobody's"), ("Arial", "Plain"))), plain))]
    for at, (name, height, text) in enumerate(more):
        page.put(name, (10 + 98 * (at % 5), 380 + 80 * (at // 5), 88, height), fill=NO_FILL, line='<a:ln w="3175">%s</a:ln>' % rgb("808080"), look=style(), text=text)
    pages.append(page)

    page = Page("Gradients", ONE)
    stops = lambda *items: "<a:gsLst>%s</a:gsLst>" % "".join('<a:gs pos="%d"><a:srgbClr val="%s">%s</a:srgbClr></a:gs>' % (p, c, x) for p, c, x in items)
    two = stops((0, "FF0000", ""), (100000, "0000FF", ""))
    for at, (name, inside) in enumerate((
            ("two stops", two + '<a:lin ang="0" scaled="0"/>'), ("three stops", stops((0, "FF0000", ""), (50000, "800080", ""), (100000, "0000FF", "")) + '<a:lin ang="0" scaled="0"/>'),
            ("45 degrees", two + '<a:lin ang="2700000" scaled="0"/>'), ("45 degrees, scaled", two + '<a:lin ang="2700000" scaled="1"/>'),
            ("path without a focus", two + '<a:path path="rect"/>'))):
        page.put(name, (10 + 98 * at, 20, 88, 44), fill='<a:gradFill rotWithShape="1">%s</a:gradFill>' % inside)
    pages.append(page)
    return pages, dict(normal="Calibri", theme=THEME_PART.replace("Verdana", "Calibri").replace("Georgia", "Cambria"))


def grouped_charts():
    """LAY/grouped-chart: a chart in a group that is stretched, turned or mirrored, and one with a turn of its own."""
    page = Page("Groups", ONE)
    parts = []
    for at, (name, grown, group, own) in enumerate((
            ("Stretched", (1.5, 1.0), "", ""), ("Quarter turn", (1, 1), ' rot="5400000"', ""), ("Mirrored", (1, 1), ' flipH="1"', ""),
            ("Own turn", (1, 1), "", ' rot="5400000"')), 1):
        x, y = 20 + 240 * ((at - 1) % 2), 30 + 170 * ((at - 1) // 2)
        child = (x, y, 150, 100)
        parts.append(("xl/charts/chart%d.xml" % at, CHART_KIND, chart_part("C00000")))
        members = [page.chart(name + " chart", (x, y, 110, 100), "chart%d.xml" % at, own), page.shape(name + " box", (x + 120, y, 30, 100), fill=rgb("00A000"))]
        box = (x, y, 150 * grown[0], 100 * grown[1])
        # A frame lying across is kept by the box a quarter turn makes of it.
        kept = (x + 25, y - 25, 100, 150) if "5400000" in group else box
        page.absolute(kept, page.group(name, box, child, members, group))
    return [page], dict(parts=parts, normal="Calibri", theme=THEME_PART.replace("Verdana", "Calibri").replace("Georgia", "Cambria"))


def slicer():
    """LAY/slicer-flagged: a table's slicer, with the text box that Excel writes beside it for programs that know none."""
    x14, x15 = ("http://schemas.microsoft.com/office/spreadsheetml/%s/main" % year for year in ("2009/9", "2010/11"))
    main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
    office = "http://schemas.microsoft.com/office/2007/relationships/"
    text = lambda reference, value: '<c r="%s" t="inlineStr"><is><t>%s</t></is></c>' % (reference, value)
    rows = [("Region", "Sales"), ("North", 10), ("South", 20), ("East", 30), ("West", 40)]
    cells = "".join('<row r="%d">%s%s</row>' % (r, text("A%d" % r, a), text("B%d" % r, b) if r == 1 else '<c r="B%d"><v>%d</v></c>' % (r, b))
                    for r, (a, b) in enumerate(rows, 1))
    page = Page("Sales", cells, after=(
        '<drawing r:id="rId1"/><tableParts count="1"><tablePart r:id="rId2"/></tableParts><extLst><ext uri="{3A4CF648-6AED-40f4-86FF-DC5316D8AED3}" '
        'xmlns:x15="%s"><x14:slicerList xmlns:x14="%s"><x14:slicer r:id="rId3"/></x14:slicerList></ext></extLst>' % (x15, x14)))
    page.links = [("rId2", REL + "/table", "../tables/table1.xml"), ("rId3", office + "slicer", "../slicers/slicer1.xml")]
    x, y, w, h = (round(v * EMU) for v in (192, 15, 144, 150))
    page.cells_anchor((4, 0, 1, 0), (7, 0, 11, 0), (
        '<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice '
        'xmlns:sle15="http://schemas.microsoft.com/office/drawing/2012/slicer" Requires="sle15"><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr>'
        '<xdr:cNvPr id="2" name="Region"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>'
        '<a:graphic><a:graphicData uri="http://schemas.microsoft.com/office/drawing/2010/slicer"><sle:slicer '
        'xmlns:sle="http://schemas.microsoft.com/office/drawing/2010/slicer" name="Region"/></a:graphicData></a:graphic></xdr:graphicFrame></mc:Choice>'
        '<mc:Fallback><xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="0" name=""/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="%d" y="%d"/>'
        '<a:ext cx="%d" cy="%d"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>'
        '</xdr:spPr>%s</xdr:sp></mc:Fallback></mc:AlternateContent>')
        % (x, y, w, h, body(para("This shape stands for a slicer, which this program does not know.", ' sz="1100">'))))
    parts = [
        ("xl/tables/table1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml", HEAD + (
            '<table xmlns="%s" id="1" name="Table1" displayName="Table1" ref="A1:B5" totalsRowShown="0"><autoFilter ref="A1:B5"/><tableColumns count="2">'
            '<tableColumn id="1" name="Region"/><tableColumn id="2" name="Sales"/></tableColumns><tableStyleInfo name="TableStyleMedium2" showFirstColumn="0" '
            'showLastColumn="0" showRowStripes="1" showColumnStripes="0"/></table>' % main)),
        ("xl/slicers/slicer1.xml", "application/vnd.ms-excel.slicer+xml", HEAD + (
            '<slicers xmlns="%s"><slicer name="Region" cache="Slicer_Region" caption="Region" rowHeight="254906"/></slicers>' % x14)),
        ("xl/slicerCaches/slicerCache1.xml", "application/vnd.ms-excel.slicerCache+xml", HEAD + (
            '<slicerCacheDefinition xmlns="%s" xmlns:x="%s" name="Slicer_Region" sourceName="Region"><extLst><x:ext uri="{2F2917AC-EB37-4324-AD4E-5DD8C200BD13}" '
            'xmlns:x15="%s"><x15:tableSlicerCache tableId="1" column="1"/></x:ext></extLst></slicerCacheDefinition>' % (x14, main, x15)))]
    names = ('<definedNames><definedName name="Slicer_Region">#N/A</definedName></definedNames><extLst><ext uri="{46BE6895-7355-4a93-B00E-2C351335B9C9}" '
             'xmlns:x15="%s"><x15:slicerCaches xmlns:x14="%s"><x14:slicerCache r:id="rId4"/></x15:slicerCaches></ext></extLst>' % (x15, x14))
    return [page], dict(normal="Calibri", parts=parts, names=names, links=[("rId4", office + "slicerCache", "slicerCaches/slicerCache1.xml")])


SPEC = {"LAY/shape-rules": rules, "LAY/grouped-chart": grouped_charts, "LAY/slicer-flagged": slicer}


def spec(directory):
    """Stored, not deflated: the bytes are then the same whatever packs them."""
    for name, make in SPEC.items():
        pages, more = make()
        write(os.path.join(directory, name, "input.xlsx"), pages, method=zipfile.ZIP_STORED, **more)


BOOKS = dict(colours=colours, lines=lines, flat=flat, charts=charts, text=text_pages, pictures=pictures, gradients=gradients,
             refused=refused, more=more_pages, moregradients=more_gradients, wrapping=wrapping, kerning=kerning, edges=edges, morecharts=more_charts,
             overflow=overflow, flatpresets=flat_presets, leftout=left_out, faces=faces)


def author(directory):
    for name, make in BOOKS.items():
        pages, more = make()
        write(os.path.join(directory, "in", name + ".xlsx"), pages, **more)


EXPORT = r"""
$ErrorActionPreference = 'Stop'
. (Join-Path $env:PROBE_TOOLS 'excel.ps1')
$excel = $null
try {
    foreach ($file in Get-ChildItem (Join-Path $env:PROBE_DIR 'in') -Filter *.xlsx | Sort-Object Name) {
        if ($env:PROBE_ONLY -and $file.BaseName -notin $env:PROBE_ONLY.Split(',')) { continue }
        if ($null -ne $excel -and (Test-Old $excel)) { Stop-Excel $excel; $excel = $null }
        if ($null -eq $excel) {
            $excel = Start-Excel
            $excel.App.MapPaperSize = $false
            "Excel $($excel.App.Version).$($excel.App.Build)"
        }
        Set-Limit $excel 3
        try {
            $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', $file.FullName, 0, $true, $null, $null, $null,
                $true, $null, $null, $null, $false, $null, $false, $null, 0)
            $pdf = Join-Path $env:PROBE_DIR 'out' ($file.BaseName + '.pdf')
            [void] [RealWorkbooks.Com]::Call($book, 'ExportAsFixedFormat', 0, $pdf, 0, $false, $false, $null, $null, $false, $null)
            "$($file.Name): " + (@(foreach ($sheet in $book.Worksheets) { "$($sheet.Name) $($sheet.PageSetup.Pages.Count)" }) -join ', ')
            $book.Close($false)
        }
        catch { "$($file.Name): $($_.Exception.Message)" }
        Set-Limit $excel 0
    }
}
finally { if ($null -ne $excel) { Stop-Excel $excel } }
"""


def export(directory, only=""):
    os.makedirs(os.path.join(directory, "out"), exist_ok=True)
    tools = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "real-workbooks", "lib")
    environment = dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_TOOLS=tools, PROBE_ONLY=only)
    return subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT], env=environment,
                          stdout=sys.stdout, stderr=sys.stderr, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).returncode


# ----------------------------------------------------------------------------------------------------------- the five fixtures

FIVE = ("shapes-basic", "textbox-rich", "connectors", "group-shapes", "shape-rotation")
COLUMN, ROW = 60.36, 19.92  # what Excel prints for the one width and the one height that all five state
LEFT, TOP, ACROSS = 50.4, 54.0, 8  # their margins, and the columns on a page, on Letter and on A4


def fixtures(directory):
    import shutil
    os.makedirs(os.path.join(directory, "in"), exist_ok=True)
    for name in FIVE:
        shutil.copyfile(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fixtures", "LAY", name, "input.xlsx"),
                        os.path.join(directory, "in", name + ".xlsx"))


def boxes(path):
    """(name, x, y, width, height) of every frame on the sheet, in points: the box its ink stands in."""
    import math
    import xml.etree.ElementTree as ET
    x_ = "{http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing}"
    with zipfile.ZipFile(path) as book:
        root = ET.fromstring(book.read("xl/drawings/drawing1.xml"))
    for anchor in (e for e in root.iter() if e.tag.endswith("Anchor")):
        names = [e for e in anchor.iter(x_ + "cNvPr")]
        corner = lambda e: (int(e[0].text) * COLUMN + int(e[1].text) / EMU, int(e[2].text) * ROW + int(e[3].text) / EMU)
        start, end, size = anchor.find(x_ + "from"), anchor.find(x_ + "to"), anchor.find(x_ + "ext")
        if start is not None:
            x, y = corner(start)
        else:
            place = anchor.find(x_ + "pos")
            x, y = int(place.get("x")) / EMU, int(place.get("y")) / EMU
        w, h = ([b - a for a, b in zip((x, y), corner(end))] if end is not None else (int(size.get("cx")) / EMU, int(size.get("cy")) / EMU))
        turn = next((int(e.get("rot", 0)) / 60000 for e in anchor.iter("{%s}xfrm" % A)), 0)
        if turn % 90:
            c, d = abs(math.cos(math.radians(turn))), abs(math.sin(math.radians(turn)))
            if 45 <= turn % 180 < 135:
                w, h, x, y = h, w, x + (w - h) / 2, y + (h - w) / 2
            x, y, w, h = x + w / 2 - (w * c + h * d) / 2, y + h / 2 - (w * d + h * c) / 2, w * c + h * d, w * d + h * c
        yield names[0].get("name"), x, y, w, h


def alike(one, other):
    """The structural similarity of two grey pictures: windows of 11 x 11, a Gaussian of 1.5, whole windows only."""
    import numpy as np
    weights = np.exp(-(np.arange(11) - 5.0) ** 2 / 4.5)
    weights /= weights.sum()

    def smooth(picture):
        for _ in range(2):
            picture = np.apply_along_axis(lambda row: np.convolve(row, weights, "valid"), 1, picture).T
        return picture

    a, b = smooth(one), smooth(other)
    aa, bb, ab = smooth(one * one) - a * a, smooth(other * other) - b * b, smooth(one * other) - a * b
    c1, c2 = (0.01 * 255) ** 2, (0.03 * 255) ** 2
    return float((((2 * a * b + c1) * (2 * ab + c2)) / ((a * a + b * b + c1) * (aa + bb + c2))).mean())


def score(directory):
    import numpy as np
    import pymupdf
    dots, margin = 150, 4.0

    def pages(path):
        with pymupdf.open(path) as document:
            sizes.append(document[0].rect.height)
            for page in document:
                p = page.get_pixmap(dpi=dots, colorspace=pymupdf.csGRAY)
                yield np.frombuffer(p.samples, np.uint8).reshape(p.height, p.stride)[:, :p.width].astype(float)

    good = all_ = 0
    for name in FIVE:
        sizes = []
        theirs, ours = (list(pages(os.path.join(directory, side, name + ".pdf"))) for side in ("out", "ours"))
        assert abs(sizes[0] - sizes[1]) < 1, "Print ours on the paper Excel took: rendlio sheets convert --default-paper."
        down = int((sizes[0] - 2 * TOP) / ROW)
        print("%s: %d pages, ours %d" % (name, len(theirs), len(ours)))
        across = 1 + int(max(x + w for _, x, y, w, h in boxes(os.path.join(directory, "in", name + ".xlsx"))) > ACROSS * COLUMN)
        for frame, x, y, w, h in boxes(os.path.join(directory, "in", name + ".xlsx")):
            for sheet_x in range(across):
                for sheet_y in range(-(-len(theirs) // across)):
                    # A page over, then down: the order of pages of all five.
                    number = sheet_y + sheet_x * -(-len(theirs) // across)
                    left, top = x - sheet_x * ACROSS * COLUMN - margin, y - sheet_y * down * ROW - margin
                    right, bottom = min(left + w + 2 * margin, ACROSS * COLUMN), min(top + h + 2 * margin, down * ROW)
                    left, top = max(left, 0), max(top, 0)
                    if right - left < 6 or bottom - top < 6 or number >= min(len(theirs), len(ours)):
                        continue
                    cut = [slice(round((o + a) * dots / 72), round((o + b) * dots / 72)) for o, a, b in ((TOP, top, bottom), (LEFT, left, right))]
                    a, b = theirs[number][tuple(cut)], ours[number][tuple(cut)]
                    if a.min() == a.max() == b.min() == b.max():
                        continue
                    value = alike(a, b)
                    good, all_ = good + (value >= 0.97), all_ + 1
                    print("  %-24s page %d  %.4f%s" % (frame, number + 1, value, "" if value >= 0.97 else "  <"))
    print("%d of %d reach 0.97" % (good, all_))


if __name__ == "__main__":
    verbs = dict(author=author, export=export, spec=spec, fixtures=fixtures, score=score)
    if len(sys.argv) < 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](*sys.argv[2:]))
