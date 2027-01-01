"""FS-01 section 6.5: the gradients of cells, and FS-05 section 7: every kind of fill in a chart, out of Excel's own PDF.

    python fs01-gradients.py author <dir>         # the probe workbooks and the test workbook, into <dir>/in
    python fs01-gradients.py export <dir>         # Excel's PDF of every workbook in <dir>/in, into <dir>/out
    python fs01-gradients.py read <dir>           # the colours of the test workbook's places off Excel's pages, as colours.tsv

A gradient of a cell comes out of Excel as strips of one colour when it runs along an edge and as a picture when it does
not, so both were read off a page drawn at 600 dpi and held against the rules in FS-01 section 6.5. A workbook that Excel
does not open says so in the export, which is a finding as well.

The test workbook is `spec/fixtures/STY/gradient-fills`. A place of it is a square of 0.96 pt, a tile of a cell's pattern.

One Excel serves everybody on a computer: take a turn for `export`. Needs PyMuPDF to read. Dev-time tooling: no gate
depends on it.
"""

import importlib.util
import os
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("shapes", os.path.join(HERE, "fs19-shapes.py"))
shapes = importlib.util.module_from_spec(spec)
spec.loader.exec_module(shapes)
HEAD, A, REL, png = shapes.HEAD, shapes.A, shapes.REL, shapes.png

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
RED, GREEN, BLUE, GOLD = "FFC00000", "FF00A040", "FF0020C0", "FFF0C000"
TWO = ((0, RED), (1, BLUE))
THREE = ((0, RED), (0.3, GOLD), (1, BLUE))


# ------------------------------------------------------------------------------------------------------------------ cells

def gradient(stops=TWO, **attributes):
    return "<gradientFill%s>%s</gradientFill>" % (
        "".join(' %s="%s"' % item for item in attributes.items()),
        "".join('<stop position="%s"><color rgb="%s"/></stop>' % stop for stop in stops))


def pattern(kind="darkUp", front=RED, back=GOLD):
    return '<patternFill patternType="%s"><fgColor rgb="%s"/><bgColor rgb="%s"/></patternFill>' % (kind, front, back)


def path(l, r, t, b, stops=THREE, **more):
    return gradient(stops, type="path", left=l, right=r, top=t, bottom=b, **more)


ANGLES = [("%g" % a, gradient(degree=a)) for a in (0, 30, 45, 60, 90, 120, 135, 150, 180, 200, 225, 270, 300, 315, 360, 405, -45)]
STOPS = [
    ("three", gradient(THREE)), ("three, 45", gradient(THREE, degree=45)), ("20 to 80", gradient(((0.2, RED), (0.8, BLUE)))),
    ("0 to 50", gradient(((0, RED), (0.5, BLUE)))), ("50 to 100", gradient(((0.5, RED), (1, BLUE)))),
    ("backwards", gradient(((1, RED), (0, BLUE)))), ("backwards of three", gradient(((1, RED), (0.3, GOLD), (0, BLUE)))),
    ("hard edge", gradient(((0, RED), (0.5, GOLD), (0.5, GREEN), (1, BLUE)))),
    ("two at 0", gradient(((0, RED), (0, GREEN), (1, BLUE)))), ("two at 1", gradient(((0, RED), (1, GREEN), (1, BLUE)))),
    ("one at 0", gradient(((0, RED),))), ("one at 50", gradient(((0.5, RED),)))]
PATHS = [
    ("absent", gradient(THREE, type="path")), ("centre", path(.5, .5, .5, .5)), ("corner", path(1, 1, 1, 1)), ("right top", path(1, 1, 0, 0)),
    ("a box", path(.2, .7, .3, .6)), ("crossed", path(.7, .2, .6, .3)), ("a line", path(.2, .8, .5, .5)), ("with degree", path(.5, .5, .5, .5, degree=45)),
    ("two stops", path(.5, .5, .5, .5, TWO)), ("20 to 80", path(.5, .5, .5, .5, ((.2, RED), (.8, BLUE))))]
HATCHED = [(kind, pattern(kind)) for kind in ("darkUp", "gray125", "darkTrellis", "lightGrid")]
ODD = {
    "odd-no-stop": gradient(()), "odd-stop-past-1": gradient(((0, RED), (1.5, BLUE))), "odd-inset-past-1": path(1.5, 1.5, .5, .5),
    "odd-inset-below-0": path(-.5, -.5, .5, .5), "odd-kind": gradient(type="wave"),
    "odd-no-position": '<gradientFill><stop><color rgb="%s"/></stop><stop position="1"><color rgb="%s"/></stop></gradientFill>' % (RED, BLUE)}


class Styles:
    def __init__(self):
        self.fills, self.rules = [], []

    def fill(self, markup):
        self.fills.append(markup)
        return len(self.fills)  # the cell format: format 0 has no fill

    def rule(self, markup):
        self.rules.append(markup)
        return len(self.rules) - 1

    def part(self):
        xf = '<xf numFmtId="0" fontId="0" fillId="%d" borderId="0"%s/>'
        fills = ['<patternFill patternType="none"/>', '<patternFill patternType="gray125"/>'] + self.fills
        return HEAD + (
            '<styleSheet xmlns="%s"><fonts count="1"><font><sz val="11"/><name val="Arial"/><family val="2"/></font></fonts>'
            '<fills>%s</fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1">%s'
            '</cellStyleXfs><cellXfs>%s</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>'
            '<dxfs count="%d">%s</dxfs></styleSheet>') % (
                MAIN, "".join("<fill>%s</fill>" % f for f in fills), xf % (0, ""),
                xf % (0, ' xfId="0"') + "".join(xf % (at + 2, ' xfId="0" applyFill="1"') for at in range(len(self.fills))),
                len(self.rules), "".join("<dxf><fill>%s</fill></dxf>" % r for r in self.rules))


def column(at):
    return chr(ord("A") + at)


class Sheet:
    """Rows of 30 pt and columns of about 60, so that a cell is twice as wide as high."""

    def __init__(self, name, scale=100, height=30):
        self.name, self.scale, self.height = name, scale, height
        self.rows, self.merges, self.rules, self.after, self.look = {}, [], "", "", {}
        self.columns = '<cols><col min="1" max="20" width="10.7109375" customWidth="1"/></cols>'

    def put(self, row, at, style, value=None):
        self.rows.setdefault(row, {})[at] = '<c r="%s%d" s="%d"%s' % (
            column(at), row, style, "/>" if value is None else "><v>%s</v></c>" % value)

    def markup(self):
        rows = "".join('<row r="%d" ht="%g" customHeight="1"%s>%s</row>' % (
            r, self.height, self.look.get(r, ""), "".join(v for _, v in sorted(self.rows.get(r, {}).items())))
            for r in sorted(set(self.rows) | set(self.look)))
        merges = "" if not self.merges else '<mergeCells count="%d">%s</mergeCells>' % (
            len(self.merges), "".join('<mergeCell ref="%s"/>' % m for m in self.merges))
        return HEAD + (
            '<worksheet xmlns="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/>'
            '%s<sheetData>%s</sheetData>%s%s<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
            '<pageSetup paperSize="1" scale="%d" orientation="portrait"/>%s</worksheet>') % (
                MAIN, self.columns, rows, merges, self.rules, self.scale, self.after)


def write_cells(name, sheets, styles):
    def link(at, kind, target):
        return '<Relationship Id="rId%d" Type="%s/%s" Target="%s"/>' % (at, REL, kind, target)

    def kind(part, what):
        return ('<Override PartName="/xl/%s" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.%s+xml"/>'
                % (part, what))

    package = '<Relationships xmlns="' + shapes.PACKAGE + '">%s</Relationships>'
    numbers = range(1, len(sheets) + 1)
    kinds = kind("workbook.xml", "sheet.main") + kind("styles.xml", "styles")
    kinds += "".join(kind("worksheets/sheet%d.xml" % i, "worksheet") for i in numbers)
    links = "".join(link(i, "worksheet", "worksheets/sheet%d.xml" % i) for i in numbers) + link(len(sheets) + 1, "styles", "styles.xml")
    names = "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (s.name, i, i) for i, s in enumerate(sheets, 1))
    parts = {
        "[Content_Types].xml": HEAD + (
            '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType='
            '"application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>%s</Types>') % kinds,
        "_rels/.rels": HEAD + package % link(1, "officeDocument", "xl/workbook.xml"),
        "xl/workbook.xml": HEAD + '<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets></workbook>' % (MAIN, REL, names),
        "xl/_rels/workbook.xml.rels": HEAD + package % links,
        "xl/styles.xml": styles.part()}
    parts.update(("xl/worksheets/sheet%d.xml" % i, s.markup()) for i, s in enumerate(sheets, 1))
    os.makedirs(os.path.dirname(name), exist_ok=True)
    with zipfile.ZipFile(name, "w", zipfile.ZIP_DEFLATED) as book:
        for part, data in parts.items():
            book.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), data)


def spread(name, styles, cases, scale=100):
    """A case every second cell, four beside each other."""
    sheet = Sheet(name, scale)
    for at, (_, markup) in enumerate(cases):
        sheet.put(1 + 2 * (at // 4), 2 * (at % 4), styles.fill(markup))
    return sheet


def merged(styles):
    """Ranges over nine cells, over a hidden column and over a page's end, and a style given to a whole row."""
    sheet = Sheet("Merged")
    width = 'width="10.7109375" customWidth="1"/>'
    sheet.columns = '<cols><col min="1" max="5" %s<col min="6" max="6" hidden="1" %s<col min="7" max="8" %s</cols>' % (width, width, width)
    one, two = styles.fill(gradient(THREE, degree=45)), styles.fill(path(.5, .5, .5, .5))
    ranges = ((1, 3, 0, 2, one), (1, 3, 4, 6, one), (5, 7, 0, 2, two), (5, 7, 4, 6, two), (20, 30, 0, 2, one), (20, 30, 4, 6, two))
    for first, last, left, right, style in ranges:
        for row in range(first, last + 1):
            for at in range(left, right + 1):
                sheet.put(row, at, style)
        sheet.merges.append("%s%d:%s%d" % (column(left), first, column(right), last))
    down = styles.fill(gradient(THREE, degree=90))
    sheet.look = {9: ' s="%d" customFormat="1"' % down, 11: ' s="%d" customFormat="1"' % one}
    sheet.put(9, 7, one)
    sheet.put(11, 7, two)
    return sheet


def ruled(styles):
    """What conditional formatting gives, over a cell that is empty, of one colour, hatched and shaded itself."""
    sheet = Sheet("Rules")
    plain = '<patternFill patternType="solid"><%s rgb="%s"/></patternFill>'
    rules = [gradient(THREE, degree=45), path(.5, .5, .5, .5), pattern(), plain % ("bgColor", GREEN),
             '<patternFill><bgColor rgb="%s"/></patternFill>' % GREEN]
    own = [0, styles.fill(plain % ("fgColor", GOLD)), styles.fill(pattern("darkGrid")), styles.fill(gradient(TWO))]
    for r, rule in enumerate(rules):
        for c, style in enumerate(own):
            sheet.put(1 + 2 * r, 2 * c, style, 1)
        sheet.rules += ('<conditionalFormatting sqref="A%d:G%d"><cfRule type="expression" dxfId="%d" priority="%d"><formula>TRUE</formula>'
                        '</cfRule></conditionalFormatting>') % (1 + 2 * r, 1 + 2 * r, styles.rule(rule), r + 1)
    for left, rule in ((0, rules[0]), (4, rules[1])):  # a rule over nine cells that are one
        ref = "%s13:%s15" % (column(left), column(left + 2))
        for row in (13, 14, 15):
            for at in range(left, left + 3):
                sheet.put(row, at, 0)
        sheet.merges.append(ref)
        sheet.rules += ('<conditionalFormatting sqref="%s"><cfRule type="expression" dxfId="%d" priority="%d"><formula>TRUE</formula>'
                        '</cfRule></conditionalFormatting>') % (ref, styles.rule(rule), 10 + left)
    return sheet


# ------------------------------------------------------------------------------------------------------ the test workbook

ACROSS, DOWN, TOP = 65.53, 28.92, 36.4  # what Excel prints for the one width and the one height that every sheet states
CENTRE, CORNERS = ((.5, .5),), ((.1, .2), (.9, .2), (.5, .5), (.1, .8), (.9, .8))
CASES = [
    ("0", gradient(THREE), ((.05, .5), (.3, .5), (.65, .5), (.95, .5))), ("45", gradient(THREE, degree=45), CORNERS),
    ("60", gradient(degree=60), CORNERS), ("90", gradient(THREE, degree=90), ((.5, .1), (.5, .32), (.5, .6), (.5, .9))), ("200", gradient(degree=200), CORNERS),
    ("-45", gradient(THREE, degree=-45), CORNERS), ("20 to 80", gradient(((.2, RED), (.8, BLUE))), ((.05, .5), (.2, .5), (.5, .5), (.9, .5))),
    ("hard edge", gradient(((0, RED), (.5, GOLD), (.5, GREEN), (1, BLUE))), ((.25, .5), (.46, .5), (.54, .5), (.75, .5))),
    ("one stop", gradient(((0, RED),)), ((.1, .5), (.5, .5), (.9, .5))), ("no stop", gradient(()), CENTRE),
    ("absent insets", gradient(THREE, type="path"), CORNERS), ("centre", path(.5, .5, .5, .5), CORNERS),
    ("corner", path(1, 1, 1, 1), CORNERS), ("a box", path(.2, .7, .3, .6), CORNERS), ("crossed", path(.7, .2, .6, .3), CORNERS),
    ("right top", path(1, 1, 0, 0), CORNERS)]


def test_sheets(styles):
    """The sheets, and (page, what, x, y, width, height, places) of everything on them."""
    boxes = []

    def box(page, what, at, row, columns, rows, places, scale=1.0, top=TOP):
        boxes.append((page, what, TOP + scale * ACROSS * at, top + scale * DOWN * (row - 1), scale * ACROSS * columns, scale * DOWN * rows, places))

    one = spread("Gradients", styles, [case[:2] for case in CASES])
    for at, (what, _, places) in enumerate(CASES):
        box(1, what, 2 * (at % 4), 1 + 2 * (at // 4), 1, 1, places)
    for at, (kind, markup) in enumerate(HATCHED):
        one.put(9, 2 * at, styles.fill(markup))
        box(1, kind, 2 * at, 9, 1, 1, CENTRE)

    # Merged ranges, the second over a hidden column; a style that a row gives; a rule over a cell and over a range.
    two = Sheet("Areas")
    width = 'width="10.7109375" customWidth="1"/>'
    two.columns = '<cols><col min="1" max="5" %s<col min="6" max="6" hidden="1" %s<col min="7" max="8" %s</cols>' % (width, width, width)
    slant, rings, plain = styles.fill(CASES[1][1]), styles.fill(CASES[11][1]), '<patternFill patternType="solid"><%s rgb="%s"/></patternFill>'
    for ref, first, last, left, right, style in (("A1:C3", 1, 3, 0, 2, slant), ("E1:G3", 1, 3, 4, 6, rings), ("A20:C30", 20, 30, 0, 2, slant)):
        for row in range(first, last + 1):
            for at in range(left, right + 1):
                two.put(row, at, style)
        two.merges.append(ref)
    box(2, "merged", 0, 1, 3, 3, CORNERS)
    box(2, "merged over a hidden column", 4, 1, 2, 3, CORNERS)
    box(2, "over a page's end, first page", 0, 20, 3, 11, ((.1, .1), (.5, .2), (.9, .3)))
    box(3, "over a page's end, second page", 0, 20, 3, 11, ((.1, .6), (.5, .7), (.9, .9)), top=TOP - 24 * DOWN)
    two.after = '<rowBreaks count="1" manualBreakCount="1"><brk id="24" max="16383" man="1"/></rowBreaks>'
    two.look = {5: ' s="%d" customFormat="1"' % slant}
    two.put(5, 7, 0)
    box(2, "a row's style, first cell", 0, 5, 1, 1, CORNERS)
    box(2, "a row's style, second cell", 1, 5, 1, 1, CORNERS)
    two.put(7, 0, styles.fill(plain % ("fgColor", GOLD)), 1)
    two.put(7, 2, styles.fill(pattern()), 1)
    for row in (9, 10, 11):
        for at in range(3):
            two.put(row, at, 0, 1 if (row, at) == (9, 0) else None)
    two.merges.append("A9:C11")
    rules = ""  # of cells with a number, which stands at the lower right
    for priority, (ref, rule) in enumerate((("A7", CASES[1][1]), ("C7", plain % ("bgColor", GREEN)), ("A9:C11", CASES[11][1])), 1):
        rules += ('<conditionalFormatting sqref="%s"><cfRule type="cellIs" dxfId="%d" priority="%d" operator="greaterThan"><formula>0</formula>'
                  '</cfRule></conditionalFormatting>') % (ref, styles.rule(rule), priority)
    two.rules = rules
    box(2, "a rule's gradient over a colour", 0, 7, 1, 1, CORNERS[:4])
    box(2, "a rule's colour over a pattern", 2, 7, 1, 1, CENTRE)
    box(2, "a rule's gradient over a range", 0, 9, 3, 3, CORNERS[:4])

    three = spread("Half", styles, [CASES[1][:2], CASES[11][:2], HATCHED[0], HATCHED[3]], 50)
    for at, (what, places) in enumerate((("45", CORNERS), ("centre", CORNERS), (HATCHED[0][0], CENTRE), (HATCHED[3][0], CENTRE))):
        box(4, what + " at 50 %", 2 * at, 1, 1, 1, places, 0.5)
    for sheet, last in ((one, 9), (two, 30), (three, 1)):
        for row in range(1, last + 1):
            sheet.look.setdefault(row, "")  # the rows between are as high as the others
    return [one, two, three], boxes


def colour(page, x, y, dotted):
    """The colour of 0.96 by 0.96 points about a place, on whole dots of 600 to the inch: the mean of dots, else the middle one."""
    import pymupdf as fitz
    left, top = round(round(x / 0.12 - 4) * 0.12, 4), round(round(y / 0.12 - 4) * 0.12, 4)
    dots = page.get_pixmap(matrix=fitz.Matrix(600 / 72, 600 / 72), clip=fitz.Rect(left, top, left + 0.96, top + 0.96), alpha=False)
    channels = [sorted(dots.samples[i::3]) for i in range(3)]
    return "".join("%02X" % round(sum(c) / len(c) if dotted else c[len(c) // 2]) for c in channels)


def read(directory):
    import pymupdf as fitz
    fitz.TOOLS.set_aa_level(0)  # or the paper shows between two of Excel's strips
    _, boxes = test_sheets(Styles())
    with fitz.open(os.path.join(directory, "out", "gradient-fills.pdf")) as book, \
            open(os.path.join(directory, "colours.tsv"), "w", encoding="utf-8", newline="\n") as out:
        out.write("page\tx\ty\tcolour\twhat\n")
        for page, what, x, y, w, h, places in boxes:
            for u, v in places:
                at = (x + u * w, y + v * h)
                out.write("%d\t%.2f\t%.2f\t%s\t%s, %g across, %g down\n" % (page, *at, colour(book[page - 1], *at, what.split()[0] in dict(HATCHED)), what, u, v))


# ----------------------------------------------------------------------------------------------------------------- charts

C = "http://schemas.openxmlformats.org/drawingml/2006/chart"


def rgb(value):
    """A colour, and its alpha where it has less than all of it."""
    alpha = round(int(value[:2], 16) / 2.55)
    return '<a:srgbClr val="%s"/>' % value[2:] if alpha == 100 else (
        '<a:srgbClr val="%s"><a:alpha val="%d"/></a:srgbClr>' % (value[2:], alpha * 1000))


def lin(angle, scaled=0):
    return '<a:lin ang="%d" scaled="%d"/>' % (angle * 60000, scaled)


def grad(stops, shade=lin(90), flip=""):
    return '<a:gradFill%s rotWithShape="1"><a:gsLst>%s</a:gsLst>%s</a:gradFill>' % (
        flip, "".join('<a:gs pos="%d">%s</a:gs>' % (round(100000 * at), rgb(colour)) for at, colour in stops), shade)


def focus(kind="rect", l=50000, t=50000, r=50000, b=50000, tile=""):
    return '<a:path path="%s"><a:fillToRect l="%d" t="%d" r="%d" b="%d"/></a:path>%s' % (kind, l, t, r, b, tile)


def hatch(preset, front=RED, back=GOLD):
    return '<a:pattFill prst="%s"><a:fgClr>%s</a:fgClr><a:bgClr>%s</a:bgClr></a:pattFill>' % (preset, rgb(front), rgb(back))


STRETCH = "<a:stretch><a:fillRect/></a:stretch>"


def blip(inner=STRETCH, effects=""):
    return '<a:blipFill><a:blip xmlns:r="%s" r:embed="rId1">%s</a:blip>%s</a:blipFill>' % (REL, effects, inner)


FAR = '<a:tileRect l="-100000" t="-100000"/>'
FILLS = [
    ("two down", grad(TWO)), ("three, 45", grad(THREE, lin(45))), ("three, 45 scaled", grad(THREE, lin(45, 1))), ("rect", grad(THREE, focus())),
    ("circle", grad(THREE, focus("circle"))), ("corner", grad(THREE, focus("rect", 0, 0, 100000, 100000, FAR))), ("hatch", hatch("wdUpDiag")),
    ("picture", blip()), ("circle corner", grad(THREE, focus("circle", 0, 0, 100000, 100000, FAR))), ("shape", grad(THREE, focus("shape"))),
    ("corner, no tile", grad(THREE, focus("rect", 0, 0, 100000, 100000))), ("rect off centre", grad(THREE, focus("rect", 20000, 70000, 80000, 30000)))]

HATCHES = ("pct5 pct10 pct20 pct25 pct30 pct40 pct50 pct60 pct70 pct75 pct80 pct90 horz vert ltHorz ltVert dkHorz dkVert "
           "narHorz narVert dashHorz dashVert cross dnDiag upDiag ltDnDiag ltUpDiag dkDnDiag dkUpDiag wdDnDiag wdUpDiag "
           "dashDnDiag dashUpDiag diagCross smCheck lgCheck smGrid lgGrid dotGrid smConfetti lgConfetti horzBrick "
           "diagBrick solidDmnd openDmnd dotDmnd plaid sphere weave divot shingle wave trellis zigZag").split()

NO_LINE = "<a:ln><a:noFill/></a:ln>"
NO_FILL = "<a:noFill/>"
TILE = '<a:tile tx="%d" ty="%d" sx="%d" sy="%d" flip="%s" algn="%s"/>'


def values(numbers):
    return '<c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val="%d"/>%s</c:numLit></c:val>' % (
        len(numbers), "".join('<c:pt idx="%d"><c:v>%s</c:v></c:pt>' % (i, v) for i, v in enumerate(numbers)))


KINDS = {
    "col": ("barChart", '<c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>', '<c:gapWidth val="50"/>'),
    "bar": ("barChart", '<c:barDir val="bar"/><c:grouping val="clustered"/><c:varyColors val="0"/>', '<c:gapWidth val="50"/>'),
    "area": ("areaChart", '<c:grouping val="standard"/><c:varyColors val="0"/>', ""),
    "pie": ("pieChart", '<c:varyColors val="1"/>', '<c:firstSliceAng val="0"/>'),
    "line": ("lineChart", '<c:grouping val="standard"/><c:varyColors val="0"/>', '<c:marker val="1"/>')}


def chart(family, series, area=NO_FILL, plot=NO_FILL, legend="", title=""):
    """One chart. `series` holds (fill, values, points, extra), and `points` a fill and more for each point of its own."""
    element, options, tail = KINDS[family]
    bars = family in ("col", "bar")
    invert = '<c:invertIfNegative val="0"/>' if bars else ""
    out = []
    for at, (fill, numbers, points, extra) in enumerate(series):
        look = "" if fill is None else "<c:spPr>%s%s</c:spPr>" % (fill, NO_LINE)
        own = "".join('<c:dPt><c:idx val="%d"/>%s<c:bubble3D val="0"/><c:spPr>%s%s</c:spPr>%s</c:dPt>' % (i, invert, f, NO_LINE, more)
                      for i, (f, more) in enumerate(points))
        if family == "line":
            look = ('<c:spPr><a:ln w="19050"><a:solidFill>%s</a:solidFill></a:ln></c:spPr><c:marker><c:symbol val="square"/><c:size val="30"/>'
                    '<c:spPr>%s%s</c:spPr></c:marker>') % (rgb(GREEN), fill, NO_LINE)
        out.append('<c:ser><c:idx val="%d"/><c:order val="%d"/><c:tx><c:v>Series %d</c:v></c:tx>%s%s%s%s%s</c:ser>' % (
            at, at, at + 1, look, invert, extra, own, values(numbers)))
    axis = ('<c:%s><c:axId val="%d"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="%s"/>'
            '<c:crossAx val="%d"/></c:%s>')
    axes = "" if family == "pie" else axis % ("catAx", 1, "b", 2, "catAx") + axis % ("valAx", 2, "l", 1, "valAx")
    ids = "" if family == "pie" else '<c:axId val="1"/><c:axId val="2"/>'
    named = '<c:autoTitleDeleted val="1"/>' if not title else (
        '<c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>Title</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/><c:spPr>%s</c:spPr>'
        '</c:title><c:autoTitleDeleted val="0"/>') % title
    keys = "" if not legend else '<c:legend><c:legendPos val="r"/><c:overlay val="0"/><c:spPr>%s</c:spPr></c:legend>' % legend
    return HEAD + (
        '<c:chartSpace xmlns:c="%s" xmlns:a="%s"><c:roundedCorners val="0"/><c:chart>%s<c:plotArea><c:layout/><c:%s>%s%s%s%s</c:%s>%s'
        '<c:spPr>%s</c:spPr></c:plotArea>%s<c:plotVisOnly val="1"/></c:chart><c:spPr>%s</c:spPr></c:chartSpace>') % (
            C, A, named, element, options, "".join(out), tail, ids, element, axes, plot, keys, area)


def options(kind, more=""):
    return '<c:pictureOptions><c:pictureFormat val="%s"/>%s</c:pictureOptions>' % (kind, more)


UP = (1, 2, 3, 4)
PICTURES = [
    ("stretch", blip(), options("stretch")), ("none said", blip(), ""), ("stack", blip(), options("stack")),
    ("stackScale 1", blip(), options("stackScale", '<c:pictureStackUnit val="1"/>')),
    ("stackScale 0.4", blip(), options("stackScale", '<c:pictureStackUnit val="0.4"/>')),
    ("crop", blip('<a:srcRect l="50000" t="0" r="0" b="50000"/>' + STRETCH), options("stretch")),
    ("set in", blip('<a:stretch><a:fillRect l="25000" t="10000" r="0" b="0"/></a:stretch>'), options("stretch")),
    ("alpha", blip(effects='<a:alphaModFix amt="40000"/>'), options("stretch")),
    ("tile", blip(TILE % (0, 0, 100000, 100000, "none", "tl")), ""), ("tile half", blip(TILE % (0, 0, 50000, 50000, "none", "tl")), "")]


CLEAR, HALF = "00" + RED[2:], "80" + BLUE[2:]
RIGHT = '<a:tileRect r="-100000"/>'
MORE = [
    ("two to clear", grad(((0, RED), (1, CLEAR)))), ("red to clear blue", grad(((0, RED), (1, "00" + BLUE[2:])))),
    ("three, one half clear", grad(((0, RED), (0.5, HALF), (1, GOLD)))), ("hatch, front half", hatch("wdUpDiag", "80" + RED[2:])),
    ("hatch, back clear", hatch("wdUpDiag", RED, "00" + GOLD[2:])), ("20 to 80", grad(((0.2, RED), (0.8, BLUE)))),
    ("hard edge", grad(((0, RED), (0.5, GOLD), (0.5, GREEN), (1, BLUE)))),
    ("tile to the right", grad(THREE, lin(0) + RIGHT)), ("half a tile", grad(THREE, lin(0) + '<a:tileRect r="50000"/>')),
    ("half a tile, turned", grad(THREE, lin(0) + '<a:tileRect r="50000"/>', ' flip="x"')), ("centre in a tile", grad(THREE, focus(tile=RIGHT)))]
TILES = [
    ("centre", TILE % (0, 0, 60000, 60000, "none", "ctr")), ("bottom right", TILE % (0, 0, 60000, 60000, "none", "br")),
    ("turned x", TILE % (0, 0, 60000, 60000, "x", "tl")), ("turned both", TILE % (0, 0, 60000, 60000, "xy", "tl")),
    ("moved", TILE % (127000, 63500, 60000, 60000, "none", "tl"))]


def ring(kind, points):
    """A doughnut or bubbles, whose points have a fill each."""
    own = "".join('<c:dPt><c:idx val="%d"/><c:bubble3D val="0"/><c:spPr>%s%s</c:spPr></c:dPt>' % (i, f, NO_LINE) for i, f in enumerate(points))
    series = '<c:ser><c:idx val="0"/><c:order val="0"/>%s%s</c:ser>'
    if kind == "doughnut":
        plot = '<c:doughnutChart><c:varyColors val="1"/>%s<c:firstSliceAng val="0"/><c:holeSize val="50"/></c:doughnutChart>' % (
            series % (own, values([2] * len(points))))
    else:
        number = lambda name, held: values(held).replace("c:val>", "c:%s>" % name)
        axis = ('<c:valAx><c:axId val="%d"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="%s"/>'
                '<c:crossAx val="%d"/></c:valAx>')
        plot = '<c:bubbleChart><c:varyColors val="0"/>%s<c:axId val="1"/><c:axId val="2"/></c:bubbleChart>%s%s' % (
            series % (own, number("xVal", range(len(points))) + number("yVal", [2] * len(points)) + number("bubbleSize", [3] * len(points))),
            axis % (1, "b", 2), axis % (2, "l", 1))
    return HEAD + ('<c:chartSpace xmlns:c="%s" xmlns:a="%s"><c:roundedCorners val="1"/><c:chart><c:autoTitleDeleted val="1"/><c:plotArea>'
                   '<c:layout/>%s</c:plotArea><c:plotVisOnly val="1"/></c:chart><c:spPr>%s</c:spPr></c:chartSpace>') % (
                       C, A, plot, grad(TWO, lin(45)))


def chart_pages():
    """(page, scale, margin, the row that begins its second page or 0, charts): a chart is (box, markup)."""
    points = [(fill, "") for _, fill in FILLS]
    rising = [1 + 0.5 * i for i in range(len(FILLS))]
    empty = [(NO_FILL, UP, [], "")]
    wall = lambda: chart("col", [(hatch("horzBrick"), rising, [], "")], area=hatch("pct25"))
    fills = [((0, 230 * at, 520, 220), chart(family, [(None, rising, points, "")])) for at, family in enumerate(("col", "bar"))]
    fills += [((130 * (at % 4), 470 + 80 * (at // 4), 120, 70), chart("col", empty, area=fill)) for at, (_, fill) in enumerate(FILLS)]
    half = [((0, 0, 520, 220), chart("col", [(None, rising, points, "")])), ((0, 230, 520, 220), wall())]
    moved = [((0, 0, 400, 220), wall()), ((33, 230, 400, 220), wall())]
    hatches = [((0, 230 * at, 520, 220), chart("col", [(None, [10] * 18, [(hatch(name), "") for name in HATCHES[18 * at:18 * at + 18]], "")]))
               for at in range(3)]
    pictures = [((0, 230 * at, 520, 220), chart("col", [(blip(), (1.3, 2.3, 3.3, 4.3, 5.3), [(f, o) for _, f, o in PICTURES[5 * at:5 * at + 5]], "")]))
                for at in range(2)]
    pictures += [((0, 470, 250, 120), chart("bar", [(blip(), (1.3, 2.3), [], options("stack"))])),
                 ((260, 470, 250, 120), chart("col", empty, area=blip(), plot=blip(effects='<a:alphaModFix amt="40000"/>'))),
                 ((0, 600, 250, 110), chart("col", empty, area=blip(TILE % (0, 0, 50000, 50000, "none", "tl"))))]
    rounds = [((0, 0, 250, 220), chart("pie", [(None, UP, points[:4], "")])), ((260, 0, 250, 220), chart("pie", [(None, (3, 2, 2, 2), points[4:8], "")]))]
    rounds += [((130 * (at % 4), 230 + 80 * (at // 4), 120, 75), chart("area", [(fill, (1, 4, 2, 3), [], "")])) for at, (_, fill) in enumerate(FILLS[:8])]
    rounds += [((0, 400, 520, 150), chart("line", [(fill, (1 + at, 3 + at, 2 + at), [], "") for at, (_, fill) in enumerate(FILLS[:8])],
                                          legend=FILLS[0][1], title=FILLS[1][1])),
               ((0, 560, 520, 150), chart("col", [(fill, (1 + at, -2 - at), [], "") for at, (_, fill) in enumerate(FILLS[:8])],
                                          legend=hatch("pct25"), title=FILLS[3][1]))]
    grey = '<a:solidFill>%s</a:solidFill>' % rgb("FFE0E0E0")
    more = [((0, 0, 520, 200), chart("col", [(None, [4] * len(MORE), [(fill, "") for _, fill in MORE], "")], plot=grey)),
            ((0, 210, 260, 150), chart("col", [(None, [4] * len(TILES), [(blip(tile), "") for _, tile in TILES], "")])),
            ((265, 210, 260, 150), chart("col", [(blip(), (-3.3, -2.3), [], options(kind)) for kind in ("stretch", "stack")])),
            ((0, 370, 520, 150), chart("col", [(fill, (4, -4), [], "") for _, fill in FILLS[:8]])
             .replace('invertIfNegative val="0"', 'invertIfNegative val="1"')),
            ((0, 530, 250, 180), ring("doughnut", [fill for _, fill in FILLS[:8]])),
            ((260, 530, 250, 180), ring("bubble", [fill for _, fill in FILLS[1:8]]))]
    low = lambda *tops: [((40, top, 300, 120), wall()) for top in tops]
    return [("Fills", 100, 0.5, 0, fills), ("Half", 50, 0.5, 0, half), ("Moved", 100, 0.83, 0, moved), ("Hatches", 100, 0.5, 0, hatches),
            ("Pictures", 100, 0.5, 0, pictures), ("Rounds", 100, 0.5, 0, rounds), ("More", 100, 0.5, 0, more),
            ("Second page", 100, 0.5, 12, low(20, 190)), ("Second page at 69", 69, 0.5, 12, low(20, 190)),
            ("Second page moved", 83, 0.71, 13, low(31, 200)), ("At 69", 69, 0.62, 0, low(20, 190))]


def author_charts(name):
    pages, parts, number = [], [], 0
    image = HEAD + '<Relationships xmlns="%s"><Relationship Id="rId1" Type="%s/image" Target="../media/image1.png"/></Relationships>' % (shapes.PACKAGE, REL)
    for title, _, _, second, frames in chart_pages():
        after = '<rowBreaks count="1" manualBreakCount="1"><brk id="%d" max="16383" man="1"/></rowBreaks>' % (second - 1)
        page = shapes.Page(title, shapes.ONE, after=after if second else "")
        for box, markup in frames:
            number += 1
            parts += [("xl/charts/chart%d.xml" % number, shapes.CHART_KIND, markup), ("xl/charts/_rels/chart%d.xml.rels" % number, None, image)]
            page.absolute(box, page.chart("Chart %d" % number, box, "chart%d.xml" % number))
        pages.append(page)
    parts.append(("xl/media/image1.png", None, png(48, 32, lambda x, y: shapes.QUARTERS[(x >= 24) + 2 * (y >= 16)])))
    shapes.write(name, pages, parts=parts)

    # The page's scale and margins are the one thing that writer has fixed.
    with zipfile.ZipFile(name) as book:
        held = {info.filename: book.read(info) for info in book.infolist()}
    for at, (_, scale, margin, _, _) in enumerate(chart_pages(), 1):
        part = "xl/worksheets/sheet%d.xml" % at
        text = held[part].replace(b'paperSize="1"', b'paperSize="1" scale="%d"' % scale)
        held[part] = text.replace(b'left="0.5"', b'left="%g"' % margin).replace(b'top="0.5"', b'top="%g"' % margin)
    with zipfile.ZipFile(name, "w", zipfile.ZIP_DEFLATED) as book:
        for part, data in held.items():
            book.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), data)


def author(directory):
    styles = Styles()
    sheets = [spread("Angles", styles, ANGLES), spread("Stops", styles, STOPS), spread("Paths", styles, PATHS),
              spread("Half", styles, ANGLES[:8] + PATHS[:4] + HATCHED, 50), merged(styles), ruled(styles)]
    write_cells(os.path.join(directory, "in", "cells.xlsx"), sheets, styles)
    for name, markup in ODD.items():
        styles = Styles()
        write_cells(os.path.join(directory, "in", name + ".xlsx"), [spread("Odd", styles, [(name, markup)])], styles)
    author_charts(os.path.join(directory, "in", "charts.xlsx"))
    styles = Styles()
    write_cells(os.path.join(directory, "in", "gradient-fills.xlsx"), test_sheets(styles)[0], styles)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("author", "export", "read"):
        sys.exit(__doc__)
    if sys.argv[1] == "author":
        author(sys.argv[2])
    elif sys.argv[1] == "read":
        read(sys.argv[2])
    elif sys.argv[1] == "export":
        sys.exit(shapes.export(sys.argv[2]))
