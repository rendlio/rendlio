"""FS-03 sections 8.9 and 9: what desktop Excel draws for a cell's borders, alone and round merged cells.

    python fs03-borders.py author <dir>    # the workbook, borders.xlsx
    python fs03-borders.py export <dir>    # Excel's own PDF of every workbook there, through a hidden Excel of its own
    python fs03-borders.py read <dir> [sheet ...]    # every line of the pages, in the order they are painted

Nearly every line has a colour of its own, so a line on the page names the cell and the side that stated it:
`read` prints the name beside the numbers. Alternating greys in row 1 and column A show where the cells are.
Coordinates are points from the top left of the page. Letter paper, all margins one inch.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import os
import re
import subprocess
import sys
import zipfile

NS = 'xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
STYLES = ["hair", "thin", "medium", "thick", "double", "dotted", "dashed", "dashDot", "dashDotDot",
          "mediumDashed", "mediumDashDot", "mediumDashDotDot", "slantDashDot"]
SIDES = ("left", "right", "top", "bottom")

sheets, borders, dxfs, names = [], [""], [], {}


def column(n):
    s = ""
    while n:
        n, r = divmod(n - 1, 26)
        s = chr(65 + r) + s
    return s


def at(r, c):
    return column(c) + str(r)


def colour(name):
    """A colour nobody else has, and never a grey or a black."""
    if name not in names:
        n = len(names)
        names[name] = (255 - n % 16 * 8, n // 16 % 32 * 8, n // 512 * 8 + 4)
    return "FF%02X%02X%02X" % names[name]


def side(tag, style, name):
    return '<%s/>' % tag if style is None else '<%s style="%s"><color rgb="%s"/></%s>' % (tag, style, colour(name), tag)


def border(name, left=None, right=None, top=None, bottom=None, diagonal=None, up=False, down=False):
    """A border record; every stated side has the colour of `<name> <side>`."""
    stated = dict(left=left, right=right, top=top, bottom=bottom, diagonal=diagonal)
    xml = "<border%s%s>%s</border>" % (' diagonalUp="1"' if up else "", ' diagonalDown="1"' if down else "", "".join(
        side(tag, style, "%s %s" % (name, tag)) for tag, style in stated.items()))
    if xml not in borders:
        borders.append(xml)
    return borders.index(xml)


class Sheet:
    def __init__(self, name, scale=100, widths=None, heights=None, grid=False, landscape=True):
        self.name, self.scale, self.widths, self.heights = name, scale, widths or {}, heights or {}
        self.grid, self.landscape, self.cells, self.merges, self.rules = grid, landscape, {}, [], []
        self.hidden_rows, self.hidden_columns, self.row_breaks, self.column_breaks, self.area = (), (), (), (), None
        self.row_style, self.column_style, self.values, self.titles = {}, {}, {}, None
        sheets.append(self)

    def put(self, r, c, record=0, fill=0, across=False, value=None):
        self.cells[r, c] = (record, fill, across)
        if value is not None:
            self.values[r, c] = value

    def ruler(self, rows, columns):
        for r in range(1, rows + 1):
            self.put(r, 1, 0, 1 + r % 2)
        for c in range(1, columns + 1):
            self.put(1, c, 0, 1 + c % 2)

    def merged(self, name, r, c, state, height=3, width=3):
        """A merge; `state(i, j)` gives the sides of one member, None for a cell that is not in the file."""
        self.merges.append(at(r, c) + ":" + at(r + height - 1, c + width - 1))
        for i in range(height):
            for j in range(width):
                stated = state(i, j)
                if stated is not None:
                    self.put(r + i, c + j, border("%s %d%d" % (name, i, j), **stated))

    def rule(self, reference, style, name, condition='operator="notEqual"><formula>"-"'):
        """Four edges by a rule. Without a condition of its own every cell matches it, an empty one too."""
        dxfs.append("<dxf><border>%s</border></dxf>" % "".join(side(t, style, "%s %s" % (name, t)) for t in SIDES))
        self.rules.append((reference, len(dxfs) - 1, condition))

    def xml(self):
        rows = {}
        for (r, c), stated in self.cells.items():
            rows.setdefault(r, {})[c] = stated
        for r in set(self.heights) | set(self.hidden_rows) | set(self.row_style):
            rows.setdefault(r, {})
        x = [HEAD, "<worksheet %s>" % NS, '<sheetFormatPr defaultRowHeight="15"/>']
        columns = set(self.widths) | set(self.hidden_columns) | set(self.column_style)
        if columns:
            x.append("<cols>%s</cols>" % "".join('<col min="%d" max="%d" width="%s" customWidth="1"%s%s/>' % (
                c, c, self.widths.get(c, 9.140625), ' hidden="1"' if c in self.hidden_columns else "",
                ' style="%d"' % format_of(self.column_style[c], 0) if c in self.column_style else "")
                for c in sorted(columns)))
        x.append("<sheetData>")
        for r in sorted(rows):
            x.append('<row r="%d"%s%s%s>' % (
                r, ' ht="%s" customHeight="1"' % self.heights[r] if r in self.heights else "",
                ' hidden="1"' if r in self.hidden_rows else "",
                ' s="%d" customFormat="1"' % format_of(self.row_style[r], 0) if r in self.row_style else ""))
            for c in sorted(rows[r]):
                value = self.values.get((r, c))
                x.append('<c r="%s" s="%d"%s' % (at(r, c), format_of(*rows[r][c]), "/>" if value is None else
                         "><v>%d</v></c>" % value if isinstance(value, int) else
                         ' t="inlineStr"><is><t>%s</t></is></c>' % value))
            x.append("</row>")
        x.append("</sheetData>")
        if self.merges:
            x.append('<mergeCells count="%d">%s</mergeCells>' % (
                len(self.merges), "".join('<mergeCell ref="%s"/>' % m for m in self.merges)))
        for n, (reference, dxf, condition) in enumerate(self.rules):
            x.append('<conditionalFormatting sqref="%s"><cfRule type="cellIs" dxfId="%d" priority="%d" %s</formula></cfRule>'
                     '</conditionalFormatting>' % (reference, dxf, n + 1, condition))
        if self.grid:
            x.append('<printOptions gridLines="1"/>')
        x.append('<pageMargins left="1" right="1" top="1" bottom="1" header="0.3" footer="0.3"/>'
                 '<pageSetup paperSize="1" scale="%d" orientation="%s"/><headerFooter><oddHeader>&amp;L&amp;A</oddHeader>'
                 '</headerFooter>' % (self.scale, "landscape" if self.landscape else "portrait"))
        for tag, breaks, last in (("rowBreaks", self.row_breaks, 16383), ("colBreaks", self.column_breaks, 1048575)):
            if breaks:
                x.append('<%s count="%d" manualBreakCount="%d">%s</%s>' % (tag, len(breaks), len(breaks), "".join(
                    '<brk id="%d" max="%d" man="1"/>' % (b, last) for b in breaks), tag))
        return "".join(x) + "</worksheet>"


formats = [(0, 0, False)]


def format_of(record, fill, across=False):
    """The cell format of a border record, a grey, and "centre across selection"."""
    if (record, fill, across) not in formats:
        formats.append((record, fill, across))
    return formats.index((record, fill, across))


def four(style):
    return dict(left=style, right=style, top=style, bottom=style)


def raw(sheet, r, c, upper, lower):
    """Two cells that state the edge between them in the caller's colours: the attribute of `color`, or no element."""
    for row, tag, inner in ((r, "bottom", upper), (r + 1, "top", lower)):
        xml = "<border>%s</border>" % "".join(
            '<%s style="thin">%s</%s>' % (t, inner and "<color %s/>" % inner, t) if t == tag else "<%s/>" % t
            for t in SIDES + ("diagonal",))
        if xml not in borders:
            borders.append(xml)
        sheet.put(row, c, borders.index(xml))


TIES = ["FF0000 0000FF", "FF0000 00FF00", "00FF00 0000FF", "FF0000 808080", "0000FF 404040", "0000FF 202020", "00FF00 FF00FF",
        "00A000 FF0000", "005500 FF0000", "808080 00FF00", "101010 E0E0E0", "FF0000 004000", "0000FF 400000", "FFFF00 FF80FF",
        "auto FF0000", "none FF0000", "auto 101010", "indexed FFFFFF", "auto 0000FF"]


def ties():
    """Equal styles in two colours: each pair one way round in column B and the other way round in column D."""
    s = Sheet("Ties", landscape=False)
    s.ruler(3 * len(TIES) + 2, 4)
    words = {"auto": 'auto="1"', "none": "", "indexed": 'indexed="64"'}
    for k, pair in enumerate(TIES):
        a, b = (words.get(c, 'rgb="FF%s"' % c) for c in pair.split())
        raw(s, 3 * k + 2, 2, a, b)
        raw(s, 3 * k + 2, 4, b, a)


def neighbours():
    """What meets on one edge: corners of unequal lines, hidden rows, repeated titles, and text that runs on."""
    s = Sheet("Corners")
    s.ruler(24, 12)
    for i in range(2):
        for j in range(2):
            s.put(3 + i, 3 + j, border("Total %d%d" % (i, j), left="thin", right="thin", top="thin",
                                       bottom="double" if i else "thin"))
            s.put(3 + i, 7 + j, border("Head %d%d" % (i, j), left="thin", right="thin", top="thin",
                                       bottom="thin" if i else "medium"))
            s.put(7 + i, 3 + j, border("Frame %d%d" % (i, j), left="thin" if j else "medium", right="medium" if j else "thin",
                                       top="thin" if i else "medium", bottom="medium" if i else "thin"))
            s.put(7 + i, 7 + j, border("DoubleFrame %d%d" % (i, j), left="thin" if j else "double",
                                       right="double" if j else "thin", top="thin" if i else "double",
                                       bottom="double" if i else "thin"))
    s.put(12, 3, border("Angle", right="thin", bottom="thin"))
    s.put(12, 5, border("AngleDouble", left="double", bottom="double"))
    s.put(12, 7, border("DoubleThin", left="double", bottom="thin"))
    s.put(12, 9, border("ThickThin", left="thick", bottom="thin"))
    s.put(12, 11, border("Tee", bottom="double"))
    s.put(12, 12, border("Tee right", bottom="double"))
    s.put(13, 11, border("Tee below", right="double"))

    s = Sheet("Seams")
    s.ruler(12, 9)
    s.hidden_rows, s.row_breaks = (4, 5, 8), (8,)
    for c, above, below in ((2, "medium", "thin"), (3, "thin", None), (4, None, None), (5, None, "thin"), (6, "thin", "medium")):
        s.put(3, c, border("Seams above %d" % c, bottom=above))
        s.put(4, c, border("Seams hidden %d" % c, **four("thick")))
        s.put(5, c, border("Seams hidden too %d" % c, **four("thick")))
        s.put(6, c, border("Seams below %d" % c, top=below))
        s.put(7, c, border("Seams last %d" % c, bottom=above))
        s.put(8, c, border("Seams last hidden %d" % c, **four("thick")))
        s.put(9, c, border("Seams first %d" % c, top=below))

    s = Sheet("Titles")
    s.ruler(12, 9)
    s.titles = "Titles!$A:$B,Titles!$1:$2"
    s.row_breaks, s.column_breaks = (5,), (4,)
    for c in range(3, 9):
        s.put(2, c, border("Title row", left="thin", bottom="thin"), 3)
        s.put(5, c, border("Titles last of page 1", bottom="medium"))
        if c % 2:
            s.put(6, c, border("Titles first of page 2", top="medium"))
    for r in range(3, 10):
        s.put(r, 2, border("Title column", top="thin", right="thin"), 3)

    s = Sheet("Text")
    s.ruler(9, 9)
    words = "A text that runs on over three cells beside it"
    upright = dict(left="thin", right="thin")
    for r, name, across in ((2, "Over", False), (4, "Across", True)):
        for c in range(3, 7):
            s.put(r, c, border("%s %d" % (name, c), **upright), 0, across, words if c == 3 else None)
    s.put(6, 3, 0, 0, False, words)
    s.put(6, 5, border("OverOne", **upright))

    s = Sheet("RuleByValue", widths={c: 5 for c in range(1, 25)})
    s.ruler(8, 24)
    for n, (case, reference) in enumerate((("Whole", "C3:E5"), ("First", "G3"), ("NotFirst", "L3:M5"))):
        s.merged("RuleByValue " + case, 3, 3 + 4 * n, lambda i, j: {})
        s.values[3, 3 + 4 * n] = 5
        s.rule(reference, "thin", "RuleByValue %s rule" % case, 'operator="equal"><formula>5')
    for c in (19, 20):
        s.put(3, c, border("RuleTie own", **four("double")))
    s.rule("S3", "thin", "RuleTie left rule")
    s.rule("T3", "hair", "RuleTie right rule")


def styles(name, scale):
    """Each style once along three columns of unequal width and once down four rows."""
    s = Sheet(name, scale, dict([(1, 3), (2, 9), (3, 5.3), (4, 11.7), (5, 3)] + [(c, 2.5) for c in range(6, 33)]))
    s.ruler(28, 32)
    for k, style in enumerate(STYLES):
        for c in (2, 3, 4):
            s.put(2 * k + 2, c, border("%s h %s" % (name, style), bottom=style))
        for r in (3, 4, 5, 6):
            s.put(r, 2 * k + 6, border("%s v %s" % (name, style), left=style))


def merges():
    """Merged cells, three by three. Every member's side has its own colour."""
    thin, none = four("thin"), {}
    s = Sheet("Merge", widths={c: 5 for c in range(1, 25)})
    s.ruler(24, 24)
    s.merged("All", 3, 3, lambda i, j: thin)
    s.merged("First", 3, 7, lambda i, j: thin if (i, j) == (0, 0) else none)
    s.merged("FirstAlone", 3, 11, lambda i, j: thin if (i, j) == (0, 0) else None)
    s.merged("Last", 3, 15, lambda i, j: thin if (i, j) == (2, 2) else none)
    s.merged("Middle", 3, 19, lambda i, j: thin if (i, j) == (1, 1) else none)
    s.merged("AsExcel", 8, 3, lambda i, j: dict(
        left=None if j else "medium", right="medium" if j == 2 else None,
        top=None if i else "medium", bottom="medium" if i == 2 else None))
    s.merged("Styles", 8, 7, lambda i, j: four(STYLES[1 + i * 3 + j]))
    s.merged("Inside", 8, 11, lambda i, j: dict(
        right="thick" if j < 2 else None, bottom="thick" if i < 2 else None))
    s.merged("TopRow", 8, 15, lambda i, j: thin if i == 0 else none)
    s.merged("RightColumn", 8, 19, lambda i, j: thin if j == 2 else none)
    # The neighbours state the same edges: at the same weight, and heavier on the far third.
    s.merged("Ring", 14, 4, lambda i, j: thin)
    s.merged("RingOnly", 14, 11, lambda i, j: none)
    for i in range(3):
        style = "thin" if i < 2 else "medium"
        for name, first, heavy in (("Ring", 4, style), ("RingOnly", 11, "thin")):
            s.put(13, first + i, border("%s above %d" % (name, i), bottom=heavy))
            s.put(17, first + i, border("%s below %d" % (name, i), top=heavy))
            s.put(14 + i, first - 1, border("%s left %d" % (name, i), right=heavy))
            s.put(14 + i, first + 3, border("%s right %d" % (name, i), left=heavy))
    # Members that are not in the file take the row's or the column's format.
    s.merged("RowFormat", 20, 17, lambda i, j: none if (i, j) == (0, 0) else None)
    s.row_style = {r: border("RowFormat row %d" % r, **thin) for r in (20, 21, 22)}
    for r in (20, 21, 22):
        for c in list(range(1, 17)) + [20, 21, 22, 23, 24]:
            if (r, c) not in s.cells:
                s.put(r, c)
    s = Sheet("MergeColumn")
    s.ruler(10, 8)
    s.merged("ColumnFormat", 3, 3, lambda i, j: none if (i, j) == (0, 0) else None)
    s.column_style = {c: border("ColumnFormat column %d" % c, **thin) for c in (3, 4, 5)}

    s = Sheet("Diagonal", heights={7: 60, 11: 30, 12: 30, 13: 30, 15: 30, 16: 30, 17: 30})
    s.ruler(18, 14)
    for k, style in enumerate(STYLES):
        s.put(3 + 2 * (k // 7), 2 + k % 7, border("Diagonal " + style, diagonal=style, down=True))
    s.put(7, 2, border("Diagonal tall double", diagonal="double", down=True))
    s.put(7, 4, border("Diagonal tall both", diagonal="thin", up=True, down=True))
    s.put(7, 6, border("Diagonal tall medium", diagonal="medium", up=True))
    s.merges.append("H7:M7")
    s.put(7, 8, border("Diagonal wide double", diagonal="double", up=True))
    diagonal = dict(diagonal="thin", down=True)
    s.merged("DiagonalAll", 11, 2, lambda i, j: diagonal)
    s.merged("DiagonalFirst", 11, 6, lambda i, j: diagonal if (i, j) == (0, 0) else none)
    s.merged("DiagonalLast", 11, 10, lambda i, j: diagonal if (i, j) == (2, 2) else none)
    s.merged("DiagonalMiddle", 15, 2, lambda i, j: diagonal if (i, j) == (1, 1) else none)
    s.merged("DiagonalAlone", 15, 6, lambda i, j: dict(diagonal="medium", down=True, up=True) if i + j == 0 else None)

    s = Sheet("Hidden")
    s.ruler(14, 20)
    s.hidden_rows, s.hidden_columns = (4, 10), (7, 15)
    s.merged("HiddenFirstRow", 4, 3, lambda i, j: thin)
    s.merged("HiddenFirstColumn", 5, 7, lambda i, j: thin)
    s.merged("HiddenLastRow", 8, 3, lambda i, j: thin)
    s.merged("HiddenLastColumn", 5, 13, lambda i, j: thin)
    s.put(9, 18, border("Seam above", bottom="thin"))
    s.put(10, 18, border("Seam hidden", top="thin", bottom="thin"))
    s.put(11, 18, border("Seam below", top="thin"))
    s.put(10, 19, border("Seam alone", top="thin", bottom="thin"))

    s = Sheet("Break")
    s.ruler(12, 9)
    s.row_breaks, s.column_breaks = (4,), (4,)
    s.merged("Across", 3, 3, lambda i, j: thin, 4, 4)
    s.put(8, 4, border("Edge left", right="thin"))
    s.put(9, 5, border("Edge right", left="thin"))
    s.put(4, 8, border("Edge upper", bottom="thin"))
    s.put(5, 9, border("Edge lower", top="thin"))

    s = Sheet("Area")
    s.ruler(9, 6)
    s.area = "$A$1:$D$6"
    s.merged("CutMerge", 4, 3, lambda i, j: thin, 4, 4)
    s.put(2, 5, border("Outside right", left="thin"))
    s.put(3, 4, border("Inside right", right="thin"))
    s.put(7, 2, border("Outside below", top="thin"))

    for name, stated in (("RuleOnMerge", none), ("RuleAndSides", four("medium"))):
        s = Sheet(name, widths={c: 5 for c in range(1, 25)})
        s.ruler(8, 24)
        for n, (case, reference) in enumerate((("Whole", "C3:E5"), ("First", "G3"), ("Last", "M5"), ("NotFirst", "P3:Q5"),
                                               ("Others", "S4:U5"))):
            s.merged("%s %s" % (name, case), 3, 3 + 4 * n, lambda i, j: stated)
            s.rule(reference, "thin", "%s %s rule" % (name, case))

    s = Sheet("Grid", grid=True)
    s.ruler(12, 14)
    s.merged("Plain", 3, 3, lambda i, j: none)
    s.merged("FirstFilled", 3, 7, lambda i, j: none)
    s.cells[3, 7] = (0, 3)
    s.merged("AllFilled", 3, 11, lambda i, j: none)
    for i in range(3):
        for j in range(3):
            s.cells[3 + i, 11 + j] = (0, 3)


def author(directory):
    for scale in (100, 200, 150, 90, 75, 60, 50, 30, 10):
        styles("S%d" % scale, scale)

    # Where a dash begins: the same style from three columns on, and across a change of colour.
    s = Sheet("Phase", widths={c: 3.3 + c * 0.7 for c in range(1, 9)})
    s.ruler(26, 8)
    for k, style in enumerate(STYLES[5:]):
        for n, first in enumerate((2, 3, 4)):
            for c in range(first, 8):
                s.put(3 * k + 2 + n, c, border("Phase %s %d%s" % (style, first, " b" if c > 5 else ""), bottom=style))

    # Corners: every style as a box, a block with every side, and a box round four cells.
    s = Sheet("Boxes")
    s.ruler(20, 12)
    for k, style in enumerate(STYLES):
        s.put(2 + 2 * (k // 5), 2 + 2 * (k % 5), border("Box " + style, **four(style)))
    for r in range(9, 12):
        for c in range(2, 5):
            s.put(r, c, border("Block", **four("thin")))
            s.put(r, c + 4, border("Block double", **four("double")))
    for c, style in ((2, "medium"), (6, "mediumDashed")):
        for i in range(2):
            for j in range(2):
                s.put(14 + i, c + j, border("Outline " + style, left=None if j else style, right=style if j else None,
                                            top=None if i else style, bottom=style if i else None))

    # Two cells state the edge between them: every pair of styles, side by side and one over the other.
    s = Sheet("PairsH", landscape=False, widths={c: 4 for c in range(1, 16)})
    for a, upper in enumerate(STYLES):
        for b, lower in enumerate(STYLES):
            s.put(3 * a + 2, b + 2, border("PairsH %s over %s: the upper" % (upper, lower), bottom=upper))
            s.put(3 * a + 3, b + 2, border("PairsH %s over %s: the lower" % (upper, lower), top=lower))
    s = Sheet("PairsV", widths={c: 1.6 for c in range(1, 42)})
    for a, left in enumerate(STYLES):
        for b, right in enumerate(STYLES):
            s.put(2 * a + 2, 3 * b + 2, border("PairsV %s beside %s: the left" % (left, right), right=left))
            s.put(2 * a + 2, 3 * b + 3, border("PairsV %s beside %s: the right" % (left, right), left=right))

    merges()
    ties()
    neighbours()
    package(directory)


def package(directory):
    os.makedirs(directory, exist_ok=True)
    office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
    opc = "http://schemas.openxmlformats.org/package/2006/"
    main = "application/vnd.openxmlformats-officedocument.spreadsheetml."
    parts = {"xl/worksheets/sheet%d.xml" % (n + 1): s.xml() for n, s in enumerate(sheets)}
    grey = '<fill><patternFill patternType="solid"><fgColor rgb="FF%s"/></patternFill></fill>'
    parts["xl/styles.xml"] = (
        '%s<styleSheet %s><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>'
        '<fills count="5"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>'
        '%s</fills><borders count="%d"><border><left/><right/><top/><bottom/><diagonal/></border>%s</borders>'
        '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="%d">%s'
        '</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>'
        '<dxfs count="%d">%s</dxfs></styleSheet>') % (
        HEAD, NS, "".join(grey % g for g in ("D9D9D9", "BFBFBF", "EEEEEE")), len(borders), "".join(borders[1:]),
        len(formats), "".join('<xf numFmtId="0" fontId="0" fillId="%d" borderId="%d" xfId="0" applyFill="1" applyBorder="1"%s' % (
            fill + 1 if fill else 0, record, ' applyAlignment="1"><alignment horizontal="centerContinuous"/></xf>'
            if across else "/>") for record, fill, across in formats), len(dxfs), "".join(dxfs))
    parts["[Content_Types].xml"] = (
        '%s<Types xmlns="%scontent-types"><Default Extension="rels" ContentType='
        '"application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>'
        '<Override PartName="/xl/workbook.xml" ContentType="%ssheet.main+xml"/>'
        '<Override PartName="/xl/styles.xml" ContentType="%sstyles+xml"/>%s</Types>') % (
        HEAD, opc, main, main, "".join('<Override PartName="/xl/worksheets/sheet%d.xml" ContentType="%sworksheet+xml"/>'
                                       % (n + 1, main) for n in range(len(sheets))))
    parts["_rels/.rels"] = (
        '%s<Relationships xmlns="%srelationships"><Relationship Id="rId1" Type="%s/officeDocument" Target="xl/workbook.xml"/>'
        '</Relationships>') % (HEAD, opc, office)
    parts["xl/workbook.xml"] = '%s<workbook %s xmlns:r="%s"><sheets>%s</sheets><definedNames>%s</definedNames></workbook>' % (
        HEAD, NS, office,
        "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (s.name, n + 1, n + 1) for n, s in enumerate(sheets)),
        "".join('<definedName name="_xlnm.%s" localSheetId="%d">%s</definedName>' % (name, n, reference)
                for n, s in enumerate(sheets)
                for name, reference in (("Print_Area", s.area and s.name + "!" + s.area), ("Print_Titles", s.titles)) if reference))
    parts["xl/_rels/workbook.xml.rels"] = (
        '%s<Relationships xmlns="%srelationships">%s<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/>'
        '</Relationships>') % (HEAD, opc, "".join(
            '<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>' % (n + 1, office, n + 1)
            for n in range(len(sheets))), len(sheets) + 1, office)
    with zipfile.ZipFile(os.path.join(directory, "borders.xlsx"), "w", zipfile.ZIP_DEFLATED) as target:
        for name, text in parts.items():
            target.writestr(name, text)
    with open(os.path.join(directory, "borders.colours.txt"), "w", encoding="utf-8") as target:
        target.writelines("%02X%02X%02X\t%s\n" % (rgb + (name,)) for name, rgb in names.items())


EXPORT = r"""
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Fs03 -Name Win -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Fs03.Win]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
$map = $null
try {
    $excel.Visible = $false; $excel.DisplayAlerts = $false; $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $map = $excel.MapPaperSize; $excel.MapPaperSize = $false
    "Excel $($excel.Version).$($excel.Build), pid $own"
    foreach ($file in Get-ChildItem -LiteralPath $env:PROBE_DIR -Filter '*.xlsx') {
        $pdf = [IO.Path]::ChangeExtension($file.FullName, '.pdf')
        try {
            $book = $excel.Workbooks.Open($file.FullName, 0, $true)
            $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false)
            "$($file.Name): printed"
            $book.Close($false)
        } catch { "$($file.Name): $_" }
    }
}
finally {
    if ($null -ne $map) { $excel.MapPaperSize = $map }
    $excel.Quit()
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    $p = Get-Process -Id $own -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq 'EXCEL' -and -not $p.WaitForExit(5000)) { Stop-Process -Id $own -Force }
}
"""


def export(directory):
    # Excel is ended by its own number: one that somebody else has open is never touched.
    return subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT],
                          env=dict(os.environ, PROBE_DIR=os.path.abspath(directory)),
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).returncode


def dotted(page):
    """The rectangles filled with a tile, which is how a dotted border at 100 % is written, and the tile's colour."""
    document, tiles = page.parent, {}
    for name, number in re.findall(r"/(P\d+) (\d+) 0 R", document.xref_get_key(page.xref, "Resources/Pattern")[1]):
        tile = document.xref_object(int(number))
        size = re.search(r"/BBox \[ 0 0 (\S+) (\S+) \]", tile).groups()
        pixels = document.xref_stream(int(re.search(r"/Image\d+ (\d+) 0 R", tile).group(1)))
        inks = [pixels[k:k + 3] for k in range(0, len(pixels), 3)]
        ink = next(i for i in inks if i != b"\xff\xff\xff")
        tiles[name] = ink.hex().upper(), "%s x %s, %d of %d pixels" % (*size, inks.count(ink), len(inks))
    text = b"".join(document.xref_stream(x) for x in page.get_contents()).decode("latin-1")
    for name, body in re.findall(r"/Pattern cs /(P\d+) scn(.*?)\nQ", text, re.S):
        for x, y, w, h in re.findall(r"(\S+) (\S+) (\S+) (\S+) re", body):
            yield (float(x), page.rect.height - float(y) - float(h), float(w), float(h), *tiles[name])


def read(directory, wanted):
    import pymupdf
    with open(os.path.join(directory, "borders.colours.txt"), encoding="utf-8") as source:
        known = dict(line.rstrip("\n").split("\t") for line in source)
    for page in pymupdf.open(os.path.join(directory, "borders.pdf")):
        words = page.get_text("words")
        sheet = words[0][4] if words else "?"
        if wanted and sheet not in wanted:
            continue
        print("== %s, page %d" % (sheet, page.number + 1))
        for d in page.get_drawings():
            ink = d["fill"] if "f" in d["type"] else d["color"]
            rgb = "%02X%02X%02X" % tuple(round(v * 255) for v in ink)
            who = known.get(rgb, rgb)
            if d["type"] == "f" and any(item[0] != "re" for item in d["items"]):
                corners = [(round(p.x, 2), round(p.y, 2)) for item in d["items"] for p in item[1:2]]
                print("shape %s %s" % (corners, who))
                continue
            for item in d["items"]:
                if item[0] == "re":
                    r = item[1]
                    print("fill  %7.2f %7.2f  %7.2f x %6.2f  %s" % (r.x0, r.y0, r.width, r.height, who))
                elif item[0] == "l":
                    print("line  %7.2f %7.2f to %7.2f %7.2f, %.2f wide  %s" % (*item[1], *item[2], d["width"], who))
        for x, y, w, h, rgb, tile in dotted(page):
            print("tile  %7.2f %7.2f  %7.2f x %6.2f  %s (%s)" % (x, y, w, h, known.get(rgb, rgb), tile))


if __name__ == "__main__":
    if len(sys.argv) < 3 or sys.argv[1] not in ("author", "export", "read"):
        sys.exit(__doc__)
    if sys.argv[1] == "read":
        sys.exit(read(sys.argv[2], sys.argv[3:]))
    sys.exit({"author": author, "export": export}[sys.argv[1]](sys.argv[2]))
