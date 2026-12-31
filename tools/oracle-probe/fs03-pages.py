"""FS-03 sections 4, 5.3, 6 and 7: how many pages Excel prints of a sheet, and what stands on them.

    python -I fs03-pages.py author <dir> [<group> ...]   # writes <dir>/<group>.xlsx, one sheet per case
    pwsh -File fs03-printed-grid.ps1 -Directory <dir> -MaxRows 1   # Excel's PDF and the pages of each sheet
    python fs03-pages.py read <dir> [<group> ...]        # per case: its pages, and what each of them holds
    python fs03-pages.py answers <dir>                   # Excel's answers for LAY/printed-pages
    python fs03-pages.py headings <dir>                  # and for LAY/print-headings, whose workbook is input-headings

Letter paper, all margins one inch, Calibri 11: a default column is 434 printer pixels wide and a default row 121
high, so a page holds 8 columns and 44 rows. The groups:

    blank, blank-...      pages that hold nothing: which are left out, and what counts on a page
    wide                  a column or a row that is larger than the page
    fit-...               sheets fitted to three and more pages (needs no reading by eye: the scale is printed)
    fit-titles...         repeated rows and columns that are larger than the page, or reach the end of the print area, or lie outside it
    titles-every-...      every column or every row repeated: Excel's document has no page at all, so each is a workbook of its own
    area, area-more       a print area that is a formula
    area-iferror          the same with IFERROR in it
    edge, edge-flat       drawings that end exactly on the edge of a column or a row, and drawings without a height or a width
    heads...              row numbers and column letters
    rest                  pairs of the above
    low                   rows lower than their text, and empty cells in a large font, turned and merged
    filled, filled-...    rows and columns filled as a whole, beside cells that have a format and nothing else
    input...              the workbooks of spec/fixtures/LAY/printed-pages and LAY/print-headings, chosen from the groups above

The packages are written byte by byte with the helpers of fs03-printed-grid.py. `read` needs PyMuPDF.
Dev-time tooling: no gate depends on it.
"""

import importlib.util
import json
import os
import sys
import zipfile
from xml.sax.saxutils import escape

_at = os.path.join(os.path.dirname(os.path.abspath(__file__)), "fs03-printed-grid.py")
_spec = importlib.util.spec_from_file_location("grid", _at)
grid = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(grid)

HEAD, MAIN, REL, PKG = grid.HEAD, grid.MAIN, grid.REL, grid.PKG
DRAWING = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"
A = "http://schemas.openxmlformats.org/drawingml/2006/main"
X14 = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"
XM = "http://schemas.microsoft.com/office/excel/2006/main"
RED, WHITE, BORDER, DIAGONAL, BOLD, FORMAT, NOTHING, WHITE_TEXT, WRAP, RIGHT, CENTRE, WRAP_RIGHT, HEAVY = range(1, 14)
BIG, BIG_UP, BIG_DOWN, BIG_SLANT, BIG_STACKED, BIG_WRAP, BIG_TOP, BIG_MIDDLE, WRAP_TOP, WRAP_MIDDLE, WRAP_UP = range(14, 25)

STYLES = HEAD + """<styleSheet xmlns="%s">
<numFmts count="2"><numFmt numFmtId="200" formatCode="0.00000"/><numFmt numFmtId="201" formatCode=";;;"/></numFmts>
<fonts count="4">{font}<font><b/><sz val="11"/><name val="Calibri"/></font><font><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><sz val="22"/><name val="Calibri"/></font></fonts>
<fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>
<fill><patternFill patternType="solid"><fgColor rgb="FFFFC0C0"/></patternFill></fill>
<fill><patternFill patternType="solid"><fgColor rgb="FFFFFFFF"/></patternFill></fill></fills>
<borders count="4"><border><left/><right/><top/><bottom/><diagonal/></border>
<border><left style="thin"/><right style="thin"/><top style="thin"/><bottom style="thin"/><diagonal/></border>
<border diagonalUp="1"><left/><right/><top/><bottom/><diagonal style="thin"/></border>
<border><left style="thick"/><right style="thick"/><top style="thick"/><bottom style="thick"/><diagonal/></border></borders>
<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
<cellXfs count="25"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
<xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/>
<xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1"/>
<xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1"/>
<xf numFmtId="0" fontId="0" fillId="0" borderId="2" xfId="0" applyBorder="1"/>
<xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
<xf numFmtId="200" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
<xf numFmtId="201" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
<xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment wrapText="1"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="right"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="center"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="right" wrapText="1"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="3" xfId="0" applyBorder="1"/>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"/>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="90"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="180"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="45"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="255"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment wrapText="1"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="top"/></xf>
<xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="90" wrapText="1"/></xf></cellXfs>
<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
<dxfs count="2"><dxf><fill><patternFill><bgColor rgb="FFFFC7CE"/></patternFill></fill></dxf>
<dxf><fill><patternFill><bgColor rgb="FFDDEBF7"/></patternFill></fill></dxf></dxfs>
<tableStyles count="1"><tableStyle name="Bands" pivot="0" count="1"><tableStyleElement type="wholeTable" dxfId="1"/></tableStyle></tableStyles>
</styleSheet>""" % MAIN


def words(count):
    return " ".join("%03d" % at for at in range(1, count + 1))


def anchored(kind, row, column, to=None, size=None, offsets=(0, 0, 0, 0), look="", client="", hidden=False):
    """One rectangle: `row` and `column` from 1, `to` the cell its end stands in, `offsets` in EMU (from x, y, to x, y)."""
    fx, fy, tx, ty = offsets
    at = "<xdr:%s><xdr:col>%d</xdr:col><xdr:colOff>%d</xdr:colOff><xdr:row>%d</xdr:row><xdr:rowOff>%d</xdr:rowOff></xdr:%s>"
    fill = {"": '<a:solidFill><a:srgbClr val="0050C0"/></a:solidFill><a:ln><a:noFill/></a:ln>',
            "none": "<a:noFill/><a:ln><a:noFill/></a:ln>",
            "line": '<a:noFill/><a:ln w="19050"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln>',
            "style": "", "style-none": "<a:ln><a:noFill/></a:ln>", "style-zero": "", "width": '<a:ln w="19050"/>'}[look]
    index = {"style": 1, "style-none": 1, "style-zero": 0, "width": 1}.get(look)
    style = "" if index is None else (
        '<xdr:style><a:lnRef idx="%d"><a:schemeClr val="accent1"/></a:lnRef><a:fillRef idx="0"><a:schemeClr val="accent1"/></a:fillRef>'
        '<a:effectRef idx="0"><a:schemeClr val="accent1"/></a:effectRef><a:fontRef idx="minor"/></xdr:style>' % index)
    shape = ('<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="2" name="R"%s/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr>'
             '<a:xfrm><a:off x="0" y="0"/><a:ext cx="100000" cy="100000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>'
             '%s</xdr:spPr>%s</xdr:sp>' % (' hidden="1"' if hidden else "", fill, style))
    if kind == "two":
        body = at % ("from", column - 1, fx, row - 1, fy, "from") + at % ("to", to[1] - 1, tx, to[0] - 1, ty, "to")
    elif kind == "one":
        body = at % ("from", column - 1, fx, row - 1, fy, "from") + '<xdr:ext cx="%d" cy="%d"/>' % size
    else:
        body = '<xdr:pos x="%d" y="%d"/><xdr:ext cx="%d" cy="%d"/>' % (offsets[0], offsets[1], *size)
    name = {"two": "twoCellAnchor", "one": "oneCellAnchor", "abs": "absoluteAnchor"}[kind]
    return "<xdr:%s>%s%s<xdr:clientData%s/></xdr:%s>" % (name, body, shape, client, name)


class Case:
    """One sheet. `cells` maps a reference to a text, a number, (value, style) or raw markup beginning with `<c`."""

    def __init__(self, cells=None, cols="", rows=None, merges=(), options="", setup="", fit=None, view="", pr="", after="",
                 breaks="", header="", drawing="", area=None, titles=None, table=None, plain=False, ext="", names=(), local=(), inside="", margins=1, fmt="", attributes="", filter=""):
        self.__dict__.update(locals())
        del self.__dict__["self"]
        self.cells = cells or {}
        self.rows = rows or {}

    def xml(self):
        by_row = {row: [] for row in self.rows}
        for ref, value in self.cells.items():
            letters = ref.rstrip("0123456789")
            row, column = int(ref[len(letters):]), 0
            for letter in letters:
                column = column * 26 + ord(letter) - 64
            by_row.setdefault(row, []).append((column, ref, value))
        lines = []
        for row in sorted(by_row):
            inside = []
            for _, ref, value in sorted(by_row[row], key=lambda c: c[0]):
                value, style = value if isinstance(value, tuple) else (value, 0)
                if value is None:
                    inside.append('<c r="%s" s="%d"/>' % (ref, style))
                elif isinstance(value, (int, float)):
                    inside.append('<c r="%s" s="%d"><v>%s</v></c>' % (ref, style, value))
                elif value.startswith("<"):
                    inside.append(value.replace("<c ", '<c r="%s" ' % ref, 1))
                else:
                    inside.append('<c r="%s" s="%d" t="inlineStr"><is><t xml:space="preserve">%s</t></is></c>' % (ref, style, escape(value)))
            lines.append('<row r="%d"%s>%s</row>' % (row, self.rows.get(row, ""), "".join(inside)))
        fit = '<pageSetUpPr fitToPage="1"/>' if self.fit else ""
        pages = ' fitToWidth="%d" fitToHeight="%d"' % self.fit if self.fit else ""
        return "".join([
            HEAD, '<worksheet xmlns="%s" xmlns:r="%s">' % (MAIN, REL), "<sheetPr%s>%s%s</sheetPr>" % (self.attributes, self.pr, fit),
            '<sheetViews><sheetView%s workbookViewId="0">%s</sheetView></sheetViews>' % (self.view, self.inside), self.fmt,
            "<cols>%s</cols>" % self.cols if self.cols else "", "<sheetData>", "".join(lines), "</sheetData>",
            "<mergeCells>%s</mergeCells>" % "".join('<mergeCell ref="%s"/>' % m for m in self.merges) if self.merges else "",
            self.after, "<printOptions%s/>" % self.options if self.options else "",
            '<pageMargins left="{0}" right="{0}" top="{0}" bottom="{0}" header="0.3" footer="0.3"/>'.format(self.margins),
            '<pageSetup paperSize="1"%s%s/>' % (self.setup, pages), self.header, self.breaks,
            '<drawing r:id="rId1"/>' if self.drawing else "",
            '<tableParts count="1"><tablePart r:id="rId2"/></tableParts>' if self.table else "", self.ext, "</worksheet>"])


# Three pages of rows in the first strip, one cell in the second: page 5 and page 6 hold nothing.
BASE = {"A1": "one", "A120": "three", "I1": "four"}


def with_cell(ref, value, **more):
    return Case({**BASE, ref: value}, **more)


SPARK = ('<extLst><ext xmlns:x14="%s" uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}"><x14:sparklineGroups xmlns:xm="%s">'
         '<x14:sparklineGroup><x14:colorSeries rgb="FF376092"/><x14:sparklines><x14:sparkline><xm:f>%%s!A1:A3</xm:f>'
         '<xm:sqref>I60</xm:sqref></x14:sparkline></x14:sparklines></x14:sparklineGroup></x14:sparklineGroups></ext></extLst>' % (X14, XM))
RULE = ('<conditionalFormatting sqref="I60"><cfRule type="expression" dxfId="0" priority="1"><formula>TRUE</formula>'
        "</cfRule></conditionalFormatting>")
GRID, NUMBERS = ' gridLines="1"', ' headings="1"'


def blank():
    return {
        "none": Case(BASE),
        "value": with_cell("I60", "v"), "space": with_cell("I60", " "),
        "empty-text": with_cell("I60", '<c t="str"><v></v></c>'),
        "formula-empty": with_cell("I60", '<c t="str"><f>IF(A1="","","")</f><v></v></c>'),
        "formula-none": with_cell("I60", "<c ><f>1+1</f></c>"),
        "format-none": with_cell("I60", (5, NOTHING)), "white-text": with_cell("I60", ("white", WHITE_TEXT)),
        "zero-hidden": with_cell("I60", 0, view=' showZeros="0"'),
        "fill": with_cell("I60", (None, RED)), "fill-white": with_cell("I60", (None, WHITE)),
        "border": with_cell("I60", (None, BORDER)), "diagonal": with_cell("I60", (None, DIAGONAL)),
        "bold": with_cell("I60", (None, BOLD)), "number-format": with_cell("I60", (None, FORMAT)),
        "column-fill": Case(BASE, cols='<col min="9" max="9" width="9.140625" style="1"/>'),
        "row-fill": Case(BASE, rows={60: ' s="1" customFormat="1"'}),
        "row-high": Case(BASE, rows={60: ' ht="60" customHeight="1"'}),
        "merge-empty": Case(BASE, merges=["I60:J61"]), "merge-over": Case(BASE, merges=["I1:I60"]),
        "text-beside": with_cell("H60", "0123456789" * 2), "text-far": with_cell("A60", "0123456789" * 9),
        "rule": Case(BASE, after=RULE),
        "link": Case(BASE, after='<hyperlinks><hyperlink ref="I60" location="A1"/></hyperlinks>'),
        "check": Case(BASE, after='<dataValidations count="1"><dataValidation type="whole" sqref="I60"><formula1>1</formula1></dataValidation></dataValidations>'),
        "sparkline": Case(BASE, ext=SPARK),
        "shape": Case(BASE, drawing=anchored("two", 60, 9, (62, 10))),
        "shape-empty": Case(BASE, drawing=anchored("two", 60, 9, (62, 10), look="none")),
        "shape-hidden": Case(BASE, drawing=anchored("two", 60, 9, (62, 10), hidden=True)),
        "shape-not-printed": Case(BASE, drawing=anchored("two", 60, 9, (62, 10), client=' fPrintsWithSheet="0"')),
        "shape-over": Case(BASE, drawing=anchored("two", 40, 9, (62, 10))),
        "table": Case({**BASE, "I40": "h", "J40": "i"}, table="I40:J60"),
        "row-hidden": with_cell("I60", "v", rows={60: ' hidden="1"'}),
    }


def blank_more():
    """Frames that end on the edge of a page, and the rest of a table that holds nothing."""
    inside = (0, 0, 100000, 100000)
    alone = {"A1": "one"}
    frames = {"right": (30, 9), "down": (45, 4), "corner": (45, 9), "right-down": (89, 9)}
    return {
        **{"shape-" + name: Case(alone, drawing=anchored("two", 2, 2, to)) for name, to in frames.items()},
        **{"shape-%s-in" % name: Case(alone, drawing=anchored("two", 2, 2, to, offsets=inside)) for name, to in frames.items()},
        "shape-down-across": Case(alone, drawing=anchored("two", 2, 2, (45, 9)), setup=' pageOrder="overThenDown"'),
        "table-end": Case({"A1": "one", "A40": "h", "B40": "i"}, table="A40:B60"),
        "table-plain-end": Case({"A1": "one", "A40": "h", "B40": "i"}, table="A40:B60", plain=True),
        "table-plain": Case({**BASE, "I40": "h", "J40": "i"}, table="I40:J60", plain=True),
        "outside-text": Case({"A1": "one", "H50": "0123456789" * 2, "A120": "three"}),
        "area-frames": Case(alone, area="$A:$P", drawing=anchored("two", 2, 2, (45, 9))),
        "flat-line": Case(alone, options=GRID, drawing=anchored("two", 2, 2, (2, 4)).replace("<a:ln><a:noFill/></a:ln>", '<a:ln w="19050"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln>')),
        "titles-empty": Case({"A1": "one", "A50": "x", "I1": "i"}, titles="$2:$2"),
        "titles-fill": Case({"A1": "one", "A50": "x", "I1": "i", "I2": (None, RED)}, titles="$2:$2"),
        "titles-other-fill": Case({"A1": "one", "A50": "x", "I1": "i", "A2": (None, RED)}, titles="$2:$2"),
        # Filled rows below the last value, in its block of 16 rows, and the page ends between them.
        "rows-fill-over": Case({"A1": "one", "A41": "x"}, rows={r: ' s="1" customFormat="1"' for r in range(42, 49)}),
        "rows-border-over": Case({"A1": "one", "A41": "x"}, rows={r: ' s="3" customFormat="1"' for r in range(46, 49)}),
    }


def blank_sheet():
    across = ' pageOrder="overThenDown"'
    far = {"A1": "one", "A120": "three", "I1": "four", "P1": "p", "A170": "a"}
    return {
        "gridlines": Case(BASE, options=GRID), "headings": Case(BASE, options=NUMBERS),
        "header": Case(BASE, header="<headerFooter><oddHeader>&amp;Chead</oddHeader><oddFooter>&amp;C&amp;P of &amp;N</oddFooter></headerFooter>"),
        "titles-rows": Case(BASE, titles="$1:$1"), "titles-columns": Case(BASE, titles="$A:$A"),
        "across": Case(BASE, setup=across), "across-last": with_cell("I120", "v", setup=across),
        "last": with_cell("I120", "v"),
        "area": Case(BASE, area="$A$1:$P$180"), "area-empty": Case(BASE, area="$R$1:$AG$90"),
        "area-empty-grid": Case(BASE, area="$R$1:$AG$90", options=GRID),
        "area-first": Case(BASE, area="$A$1:$H$90,'{0}'!$I$1:$P$90"),
        "area-last": Case(BASE, area="$I$1:$P$90,'{0}'!$A$200:$H$290"),
        "area-middle": Case(BASE, area="$I$1:$P$40,'{0}'!$A$200:$H$290,'{0}'!$A$1:$H$40"),
        "fit": Case(far, fit=(2, 4)), "centred": Case(BASE, options=' horizontalCentered="1" verticalCentered="1"'),
        "breaks": Case({"A1": "one", "B1": "b", "B40": (None, BOLD)}, area="$A$1:$C$40",
                       breaks='<rowBreaks count="2" manualBreakCount="2"><brk id="10" max="16383" man="1"/><brk id="20" max="16383" man="1"/></rowBreaks>'),
        "merge-only": Case({}, merges=["C100:D101"]), "empty-text-only": Case({"C100": '<c t="str"><v></v></c>'}),
        "white-only": Case({"C100": (None, WHITE)}), "shape-only-empty": Case({}, drawing=anchored("two", 100, 3, (102, 4), look="none")),
        "hidden-area": Case({"A1": "x"}, rows={1: ' hidden="1"', 2: ' hidden="1"'}, area="$A$1:$B$2"),
        # The same with a target on one axis, on both, and one that the sheet meets anyway.
        **{"fit-%dx%d" % pages: Case(far, fit=pages) for pages in ((2, 0), (0, 4), (1, 0), (3, 9), (2, 3))},
        "fit-0x0": Case(far, fit=(0, 0)), "far": Case(far), "fit-3x9-across": Case(far, fit=(3, 9), setup=across),
        "scale": Case(far, setup=' scale="70"'),
        "titles-bare": Case(BASE, titles="$B:$B"), "titles-merge": Case(BASE, titles="$A:$A", merges=["A150:A151"]),
        "area-columns": Case(BASE, area="$A:$P"), "area-rows": Case(BASE, area="$1:$180"),
        "area-formula": Case(BASE, area="OFFSET('{0}'!$A$1,0,0,180,16)"),
        "breaks-auto": Case({**BASE, "A10": (None, BOLD)}, breaks='<rowBreaks count="1" manualBreakCount="1"><brk id="100" max="16383" man="1"/></rowBreaks>'),
        "breaks-behind": Case({"A1": "one", "I1": "i"}, breaks='<rowBreaks count="1" manualBreakCount="1"><brk id="20" max="16383" man="1"/></rowBreaks>',
                              merges=["A30:B31"]),
    }


def area_sheet():
    """The whole sheet as a print area, written in three ways: the room of the row numbers, and the blank page at the end."""
    few = {"%s%d" % (c, r): "x" for c in "AC" for r in range(1, 21)}
    ways = {"none": {}, "columns": {"area": "$A:$XFD"}, "rows": {"area": "$1:$1048576"}, "cells": {"area": "$A$1:$XFD$1048576"}}
    return {**{"band-" + name: Case(few, options=GRID + NUMBERS, **area) for name, area in ways.items()},
            **{"blank-" + name: Case({"A1": "one", "A80": "two", "L1": "three"}, options=GRID, **area) for name, area in ways.items()}}


def wide():
    """Column B is 150 characters wide, 7,068 printer pixels on a page of 4,260."""
    def column(chars, at=2):
        return '<col min="%d" max="%d" width="%s" customWidth="1"/>' % (at, at, chars)

    text = words(120)
    cells = {"A1": "a", "B1": text, "B2": (text, WRAP), "B3": ("right", RIGHT), "B4": ("centre", CENTRE), "B5": 12345, "B6": (None, RED),
             "B7": (text, WRAP_RIGHT), "C1": "c", "C2": 7}
    drawing = anchored("one", 9, 2, size=(1000000, 300000), offsets=(5000000, 0, 0, 0)) + anchored(
        "one", 9, 3, size=(300000, 300000)) + anchored("two", 11, 2, (13, 3))
    cases = {
        "B": Case(cells, column(150), options=GRID), "B-no-lines": Case(cells, column(150)),
        "A": Case({"A1": text, "A2": (text, WRAP), "A3": ("right", RIGHT), "B1": "b"}, column(150, 1), options=GRID),
        "last": Case({k: v for k, v in cells.items() if k[0] != "C"}, column(150), options=GRID),
        "two": Case({**cells, "C3": ("right", RIGHT)}, column(150) + column(120, 3), options=GRID),
        "scale60": Case(cells, column(200), options=GRID, setup=' scale="60"'),
        "scale60-fits": Case(cells, column(150), options=GRID, setup=' scale="60"'),
        "scale200": Case(cells, column(60), options=GRID, setup=' scale="200"'),
        "fit1": Case(cells, column(150), options=GRID, fit=(1, 0)), "fit2": Case(cells, column(150), options=GRID, fit=(2, 0)),
        **{"fit%dx%d" % pages: Case(cells, column(150), options=GRID, fit=pages) for pages in ((3, 0), (0, 1), (0, 9), (0, 0), (9, 9))},
        "fit3x0-two": Case({**cells, "C3": ("right", RIGHT)}, column(150) + column(120, 3), options=GRID, fit=(3, 0)),
        "titles": Case(cells, column(150), options=GRID, titles="$A:$A"),
        "titles-near": Case(cells, column(85), options=GRID, titles="$A:$A"),
        "heads": Case(cells, column(150), options=GRID + NUMBERS), "heads-near": Case(cells, column(88), options=GRID + NUMBERS),
        "centred": Case(cells, column(150), options=GRID + ' horizontalCentered="1"'),
        "area": Case(cells, column(150), options=GRID, area="$B$1:$B$7"),
        "centred-titles": Case(cells, column(150), options=GRID + ' horizontalCentered="1"', titles="$A:$A"),
        "centred-near": Case(cells, column(82.7), options=GRID + ' horizontalCentered="1"'),
        "centred-high": Case({"A1": "a", "A2": "b", "A3": "c"}, rows={2: ' ht="400" customHeight="1"'}, options=GRID + ' verticalCentered="1"', setup=' scale="200"'),
        "centred-rows": Case({"A1": "a", "A100": "b"}, rows={2: ' ht="22.5" customHeight="1"'}, options=GRID + ' verticalCentered="1"'),
        "drawings": Case(cells, column(150), options=GRID, drawing=drawing),
        "merged": Case({"A1": "a", "B1": (text, WRAP), "B2": "b2", "C2": "c2"}, column(150), options=GRID, merges=["B1:C1"]),
        "over": Case({"A1": "a" + words(200), "A2": (words(200), RIGHT), "C2": (words(200), RIGHT)}, column(150), options=GRID),
        "margins": Case(cells, column(150), options=GRID, margins=0.25),
        "high": Case({"A1": "a", "A2": (words(20), WRAP), "B2": (words(300), WRAP), "A3": "c"}, column(20),
                     rows={2: ' ht="400" customHeight="1"'}, options=GRID, setup=' scale="200"'),
        "high-fits": Case({"A1": "a", "A2": "b", "A3": "c"}, rows={2: ' ht="300" customHeight="1"'}, options=GRID, setup=' scale="200"'),
    }
    for pixels in range(1174, 1181):  # 4,244 to 4,266 printer pixels
        cases["px%d" % pixels] = Case({"A1": "a", "B1": "b", "B2": ("right", RIGHT), "C1": "c"}, column(round((pixels - 7) / 13, 4)), options=GRID)
    return cases


def fit_pages(pages):
    def fitted(count, **more):
        return Case({grid.column_letters(c) + "1": c for c in range(1, count + 1)}, options=GRID, **more)

    cases = {"n%d" % count: fitted(count, fit=(pages, 0)) for count in range(pages * 8 + 1, pages * 8 + 40)}
    return cases


def fit_rows(pages):
    return {"r%d" % count: Case({"A%d" % r: r for r in range(1, count + 1)}, options=GRID, fit=(0, pages))
            for count in range(pages * 44 + 1, pages * 44 + 160, 7)}


def fit_mixed():
    """Columns of unequal width, three and four pages wide."""
    cases = {}
    for name, widths in {"wide-first": [30] + [9.140625] * 26, "wide-last": [9.140625] * 26 + [30], "wide-middle": [9.140625] * 13 + [30] + [9.140625] * 13,
                         "narrow": [4] * 60, "broad": [25] * 11, "broad12": [25] * 12, "broad13": [25] * 13, "steps": [5 + i for i in range(20)],
                         "steps-down": [25 - i for i in range(20)], "pairs": [6, 20] * 11, "pairs13": [6, 20] * 13, "huge": [60] * 5, "huge4": [60] * 4}.items():
        for pages in (1, 2, 3, 4, 5):
            cases["%s-%d" % (name, pages)] = Case(
                {grid.column_letters(c) + "1": c for c in range(1, len(widths) + 1)}, options=GRID, fit=(pages, 0),
                cols="".join('<col min="%d" max="%d" width="%s" customWidth="1"/>' % (c, c, w) for c, w in enumerate(widths, 1)))
    return cases


def fit_more():
    """Targets on both axes, titles, several areas, breaks set by hand, hidden columns and sheets one page wide."""
    def table(columns, rows, **more):
        return Case({**{grid.column_letters(c) + "1": c for c in range(1, columns + 1)}, **{"A%d" % r: r for r in range(1, rows + 1)}}, options=GRID, **more)

    cases = {"both-%dx%d-%d-%d" % (w, h, c, r): table(c, r, fit=(w, h)) for w, h, c, r in (
        (3, 3, 30, 60), (3, 3, 20, 200), (3, 3, 30, 200), (3, 3, 27, 190), (2, 3, 27, 190), (3, 1, 27, 60), (1, 3, 12, 190), (4, 4, 36, 300), (2, 2, 20, 150))}
    cases.update({"titles-%d-%d" % (p, c): table(c, 3, fit=(p, 0), titles="$A:$B") for p in (1, 2, 3, 4) for c in (19, 24, 27, 30, 33, 36)})
    cases.update({"title-rows-%d-%d" % (p, r): table(2, r, fit=(0, p), titles="$1:$5") for p in (1, 2, 3, 4) for r in (140, 160, 180, 200)})
    cases.update({"areas-%d-%d" % (p, c): table(c, 100, fit=(p, 0), area="$A$1:$%s$5,'{0}'!$A$20:$%s$25" % (grid.column_letters(c), grid.column_letters(c - 4)))
                  for p in (2, 3, 4) for c in (12, 14, 18, 24)})
    cases.update({"hidden-%d" % c: table(c, 3, fit=(3, 0), cols='<col min="5" max="8" width="9" hidden="1"/>') for c in (27, 31, 35)})
    cases.update({"wide-%d-%d" % (p, c): table(c, 3, fit=(p, 0), cols='<col min="3" max="3" width="150" customWidth="1"/>') for p in (1, 2, 3, 4) for c in (3, 10, 20)})
    cases.update({"fits-%d" % c: table(c, 3, fit=(3, 0)) for c in (8, 16, 24)})
    return cases


def titled(columns, rows, widths=(), heights=(), **more):
    """A sheet with columns of their own width and rows of their own height; a width of 0 hides the column."""
    cells = {**{grid.column_letters(c) + "1": c for c in range(1, columns + 1)}, **{"A%d" % r: r for r in range(1, rows + 1)}, **more.pop("cells", {})}
    cols = "".join('<col min="%d" max="%d" width="%s" %s="1"/>' % (c, c, w or 9, "customWidth" if w else "hidden") for c, w in dict(widths).items())
    return Case(cells, options=GRID, cols=cols, rows={r: ' ht="%s" customHeight="1"' % h for r, h in dict(heights).items()}, **more)


def fit_titles():
    """Repeated columns and rows that are larger than the page, that reach the end of the area, or that lie outside it."""
    wide, high = {1: 45, 2: 45}, {1: 350, 2: 350}
    return {
        "wide": titled(12, 3, wide, titles="$A:$B", fit=(1, 0)),
        "high": titled(2, 30, heights=high, titles="$1:$2", fit=(0, 1)),
        "wide-and-high": titled(12, 30, wide, high, titles="$A:$B,'{0}'!$1:$2", fit=(1, 1)),
        "landscape": titled(14, 120, {1: 12, 2: 60, 3: 60}, titles="$A:$C,'{0}'!$1:$1", fit=(1, 0), margins=0.7, setup=' orientation="landscape"'),
        "nearly": titled(9, 3, {1: 76}, titles="$A:$A", fit=(3, 0)),
        "twelve": titled(12, 3, titles="$A:$B", fit=(1, 0)),
        "eight-of-eight": titled(8, 60, titles="$A:$H,'{0}'!$1:$2", fit=(1, 0)),
        "twelve-of-twelve": titled(12, 3, titles="$A:$L", fit=(1, 0)),
        "rows-of-rows": titled(2, 100, titles="$1:$100", fit=(0, 2)),
        "rows-behind": titled(4, 90, titles="$80:$82", area="$A$1:$C$60", fit=(1, 1)),
        "rows-behind-high": titled(4, 90, heights={81: 100}, titles="$80:$84", area="$A$1:$C$60", fit=(1, 1), cells={"D82": (words(24), WRAP)}),
        "rows-far-behind": titled(2, 60, titles="$1001:$1020", area="$A$1:$B$60", fit=(0, 1)),
        "columns-behind": titled(12, 30, {9: 40}, titles="$H:$J", area="$A$1:$F$30", fit=(1, 0)),
        "columns-partly": titled(12, 30, titles="$E:$J", area="$A$1:$F$30", fit=(1, 0)),
        "area-behind": titled(18, 3, titles="$A:$B", area="$D$1:$R$3", fit=(1, 0)),
        "two-areas": titled(18, 40, titles="$H:$I", area="$A$1:$F$30,'{0}'!$K$1:$R$30", fit=(1, 0)),
        "hidden": titled(20, 3, {1: 0, 3: 150}, titles="$A:$A", fit=(3, 0)),
        "hidden-two": titled(12, 3, {1: 0, 2: 45, 3: 45}, titles="$A:$C", fit=(1, 0)),
        "far-too-many": titled(2, 60, titles="$1:$1000", fit=(0, 1)),
    }


def fit_titles_near():
    """One repeated column, a little less wide than the page and a little wider, on two pages and three."""
    return {"t%s-%d" % (width, pages): titled(9, 3, {1: width}, titles="$A:$A", fit=(pages, 0)) for width in (78, 80, 82, 82.5, 82.7, 83, 84) for pages in (2, 3)}


def fit_titles_inside():
    """Titles in the middle of the area, behind it, before it or across its edge, on two pages and more, between columns and rows of many sizes."""
    behind = [(14, {3: 60, 13: 50}, 18, 20, 3), (17, {3: 30, 6: 60, 9: 40, 13: 20}, 21, 21, 3), (12, {1: 20, 2: 30, 4: 60, 7: 40}, 16, 18, 3), (8, {5: 50}, 10, 10, 2), (10, {4: 60, 6: 30, 7: 20}, 14, 14, 3), (9, {6: 40}, 11, 12, 2)]
    middle = [(11, {1: 20, 5: 30, 11: 60}, 9, 10, 3), (7, {1: 60, 3: 40, 4: 20, 7: 30}, 4, 6, 3), (11, {2: 30, 7: 30, 8: 40}, 9, 10, 2), (9, {5: 30, 8: 40}, 8, 8, 3), (14, {1: 20, 4: 60, 5: 50, 10: 30}, 7, 9, 4), (17, {13: 30, 15: 50}, 15, 15, 3)]
    rows_behind = [(81, {24: 400, 58: 200, 63: 400, 81: 400}, 85, 85, 3), (129, {100: 300}, 131, 133, 3), (119, {119: 200}, 123, 123, 3), (90, {47: 200, 75: 400}, 92, 94, 3)]
    rows_middle = [(66, {4: 400, 56: 300, 59: 400}, 58, 60, 4), (107, {8: 400, 35: 400, 66: 100}, 21, 22, 3), (89, {11: 400, 49: 400}, 57, 57, 3), (92, {55: 100, 62: 300, 77: 200}, 81, 82, 3)]
    before = [(5, 18, {8: 50, 12: 30}, 1, 2, 2), (5, 18, {8: 50, 12: 30}, 1, 2, 3), (3, 18, {7: 60, 9: 40}, 1, 4, 2), (3, 18, {7: 60, 9: 40}, 1, 4, 3)]
    letter = grid.column_letters

    def across(first, n, widths, a, b, pages):
        return titled(max(n, b), 3, widths, titles="$%s:$%s" % (letter(a), letter(b)), area="$%s$1:$%s$3" % (letter(first), letter(n)), fit=(pages, 0))

    def down(n, heights, a, b, pages):
        return titled(2, max(n, b), heights=heights, titles="$%d:$%d" % (a, b), area="$A$1:$B$%d" % n, fit=(0, pages))

    return {**{"behind-%d" % n: across(1, *case) for n, case in enumerate(behind, 1)}, **{"middle-%d" % n: across(1, *case) for n, case in enumerate(middle, 1)},
            **{"before-%d" % n: across(*case) for n, case in enumerate(before, 1)},
            **{"rows-behind-%d" % n: down(*case) for n, case in enumerate(rows_behind, 1)}, **{"rows-middle-%d" % n: down(*case) for n, case in enumerate(rows_middle, 1)}}


def area_iferror():
    """What `IFERROR` gives, as a print area and as a number."""
    cells = {"%s%d" % ("ABCD"[c], r): r * 10 + c for r in range(1, 21) for c in range(4)}
    cells.update({"F%d" % r: r for r in range(1, 5)})  # F5:F9 stays empty
    cells.update({"G%d" % r: r for r in range(1, 5)})
    cells.update({"G5": '<c t="e"><v>#N/A</v></c>', "G6": 6, "H1": '<c t="e"><v>#N/A</v></c>'})
    height = "OFFSET('{0}'!$A$1,0,0,%s,2)"
    texts = {
        "area": "IFERROR('{0}'!$A$1:$B$5,'{0}'!$A$1:$B$6)", "twice": "IFERROR(IFERROR('{0}'!$A$1:$B$5,1),2)", "error-then-area": "IFERROR(1/0,'{0}'!$A$1:$B$5)",
        "error-cell": "IFERROR('{0}'!$H$1,'{0}'!$A$1:$B$5)", "cell": "IFERROR('{0}'!$B$2,'{0}'!$A$1)", "if": "IF(TRUE,IFERROR('{0}'!$A$1:$B$5,1),'{0}'!$A$1:$B$7)",
        "choose": "CHOOSE(1,IFERROR('{0}'!$A$1:$B$5,1))", "index": "INDEX(IFERROR('{0}'!$A$1:$B$5,1),0,0)", "named": "Kept",
        "counta": height % "COUNTA(IFERROR('{0}'!$A$1:$A$6,'{0}'!$A$1))", "counta-empty": height % "COUNTA(IFERROR('{0}'!$F$1:$F$9,1))",
        "count-empty": height % "COUNT(IFERROR('{0}'!$F$1:$F$9,1))", "counta-error": height % "COUNTA(IFERROR('{0}'!$G$1:$G$6,\"\"))",
        "count-error": height % "COUNT(IFERROR('{0}'!$G$1:$G$6,\"\"))", "sum-error": height % "SUM(IFERROR('{0}'!$G$1:$G$6,1))",
        "min-empty": height % "MIN(IFERROR('{0}'!$F$1:$F$9,1))+5", "max": height % "MAX(IFERROR('{0}'!$F$1:$F$4,1))", "rows": height % "ROWS(IFERROR('{0}'!$A$1:$B$7,1))",
        "columns": height % "COLUMNS(IFERROR('{0}'!$A$1:$D$7,1))", "match": height % "MATCH(3,IFERROR('{0}'!$F$1:$F$9,1),0)",
        "match-error": height % "MATCH(6,IFERROR('{0}'!$G$1:$G$6,1),0)", "number": height % "IFERROR(MATCH(\"x\",'{0}'!$E:$E,0),5)",
        "empty-text": height % "IF(IFERROR('{0}'!$K$1,1)=\"\",4,9)", "empty-nought": height % "IF(IFERROR('{0}'!$K$1,1)=0,4,9)",
        "index-number": height % "INDEX(IFERROR('{0}'!$F$1:$F$4,1),3)+1", "cell-number": height % "IFERROR('{0}'!$F$4,1)", "one-line": height % "IFERROR('{0}'!$F$1:$F$4,1)",
    }
    names = [("Kept", "IFERROR('named'!$A$1:$B$5,1)")]
    return {name: Case(cells, options=GRID, area=text, names=names if name == "named" else []) for name, text in texts.items()}


def fit_heads():
    """What the band of row numbers takes of the page while the scale is looked for."""
    def table(columns, rows, **more):
        return Case({**{grid.column_letters(c) + "1": c for c in range(1, columns + 1)}, **{"A%d" % r: r for r in range(1, rows + 1)}}, options=GRID + NUMBERS, **more)

    return {**{"w%d-%d" % (p, c): table(c, 3, fit=(p, 0)) for p in (1, 2, 3) for c in range(p * 8 + 1, p * 8 + 14, 2)},
            **{"h%d-%d" % (p, r): table(2, r, fit=(0, p)) for p in (1, 2, 3) for r in range(p * 44 + 1, p * 44 + 60, 9)}}


def rest():
    """What two of the rules above make of each other."""
    def table(columns, rows, **more):
        return Case({**{grid.column_letters(c) + "1": c for c in range(1, columns + 1)}, **{"A%d" % r: r for r in range(1, rows + 1)}}, options=GRID + NUMBERS, **more)

    def wide_last(**more):
        return Case({"A1": "a", "B1": words(300), "B2": ("right", RIGHT)}, '<col min="2" max="2" width="%s" customWidth="1"/>' % more.pop("chars"), options=GRID, **more)

    below = {"A1": "one", "A40": "h", "B40": "i"}
    return {
        "table-columns": Case(below, table="A40:B60", area="$A:$B"), "table-rows": Case({"A1": "one", "D1": "h", "E1": "i"}, table="D1:E9", area="$1:$3"),
        "titles-error": Case(BASE, titles="#REF!"),
        "wide-last-100": wide_last(chars=150), "wide-last-60": wide_last(chars=250, setup=' scale="60"'), "wide-last-150": wide_last(chars=150, setup=' scale="150"'),
        "wide-last-fit1": wide_last(chars=150, fit=(1, 0)), "wide-last-fit2": wide_last(chars=150, fit=(2, 0)), "wide-last-fit3": wide_last(chars=150, fit=(3, 0)),
        **{"heads-titles-%d-%d" % (p, c): table(c, 3, fit=(p, 0), titles="$A:$B") for p in (1, 2, 3) for c in (19, 22, 25, 28)},
        **{"heads-title-rows-%d-%d" % (p, r): table(2, r, fit=(0, p), titles="$1:$5") for p in (1, 2, 3) for r in (140, 155, 170)},
        **{"heads-both-%d-%d" % (c, r): table(c, r, fit=(2, 2)) for c, r in ((18, 60), (12, 120), (20, 110))},
        **{"heads-wide-%d" % c: table(c, 3, fit=(3, 0), cols='<col min="3" max="3" width="150" customWidth="1"/>') for c in (10, 20)},
    }


def low():
    """Rows lower than their text, and empty cells in a large font: turned ones, merged ones."""
    looks = [("plain", BIG), ("up", BIG_UP), ("down", BIG_DOWN), ("slant", BIG_SLANT), ("stacked", BIG_STACKED), ("wrap", BIG_WRAP), ("top", BIG_TOP), ("middle", BIG_MIDDLE)]
    heights = (6, 10, 14, 20, 25, 30, 37, 45, 52, 60, 75, 100)
    wide = '<col min="1" max="8" width="10" customWidth="1"/>'
    text = words(12)
    cases = {"lines": Case({"%s%d" % (c, r): (text, style) for r in range(1, len(heights) + 1) for c, style in
                            (("A", WRAP), ("B", WRAP_TOP), ("C", WRAP_MIDDLE), ("D", WRAP_RIGHT))}, wide, options=GRID,
                           rows={r: ' ht="%s" customHeight="1"' % h for r, h in enumerate(heights, 1)}),
             "big": Case({"%s%d" % (c, r): ("Hxg", style) for r in range(1, len(heights) + 1) for c, style in
                          (("A", BIG), ("B", BIG_TOP), ("C", BIG_MIDDLE), ("D", BIG_UP), ("E", BIG_WRAP), ("F", BIG_SLANT))}, wide, options=GRID,
                         rows={r: ' ht="%s" customHeight="1"' % h for r, h in enumerate(heights, 1)}),
             "merged": Case({"%s%d" % (c, 3 * r - 2): (text, style) for r in range(1, 8) for c, style in
                             (("A", WRAP), ("B", WRAP_TOP), ("C", WRAP_MIDDLE))}, wide, options=GRID,
                            rows={r: ' ht="%s" customHeight="1"' % (3 + r) for r in range(1, 23)}, merges=["%s%d:%s%d" % (c, 3 * r - 2, c, 3 * r - 1) for r in range(1, 8) for c in "ABC"])}
    # One look to a row: nothing but the empty cell, and the same in a merged range.
    def rows(cell, merges=()):
        return Case({"H1": "end", "H%d" % (3 * len(looks) + 2): "end", **{ref: v for at, (_, style) in enumerate(looks) for ref, v in cell(3 * at + 2, style).items()}},
                    options=GRID, merges=[m % ((3 * at + 2,) * m.count("%d")) for m in merges for at in range(len(looks))])
    cases["empty"] = rows(lambda r, s: {"A%d" % r: (None, s)})
    cases["empty-across"] = rows(lambda r, s: {"A%d" % r: (None, s), "B%d" % r: (None, s)}, ["A%d:B%d"])
    cases["empty-behind"] = rows(lambda r, s: {"A%d" % r: (None, 0), "B%d" % r: (None, s)}, ["A%d:B%d"])
    cases["value"] = rows(lambda r, s: {"A%d" % r: ("Hxg", s)})
    cases["value-across"] = rows(lambda r, s: {"A%d" % r: ("Hxg", s), "B%d" % r: (None, s)}, ["A%d:B%d"])
    for name, value in (("empty-down", None), ("value-down", "Hxg")):
        cases[name] = Case({"H1": "end", "H%d" % (4 * len(looks) + 2): "end", **{"A%d" % (4 * at + 2 + d): (value if d == 0 else None, style) for at, (_, style) in enumerate(looks) for d in range(3)}},
                           options=GRID, merges=["A%d:A%d" % (4 * at + 2, 4 * at + 4) for at in range(len(looks))])
    few = (15, 30, 45, 60, 15.75, 30.75, 45.75, 14.25, 29.25)
    for scale in (98, 97, 95, 93, 90, 88, 85, 80, 77, 75, 70, 66, 63, 60, 55, 50, 40, 120, 150):
        cases["lines-%d" % scale] = Case({"%s%d" % (c, r): (text, style) for r in range(1, len(few) + 1) for c, style in (("A", WRAP), ("B", WRAP_TOP), ("C", WRAP_MIDDLE))},
                                         wide, options=GRID, setup=' scale="%d"' % scale, rows={r: ' ht="%s" customHeight="1"' % h for r, h in enumerate(few, 1)})
    cases["empty-block"] = Case({"H1": "end", "H%d" % (3 * len(looks) + 2): "end", **{"%s%d" % (c, 3 * at + 2 + d): (None, style) for at, (_, style) in enumerate(looks) for d in range(2) for c in "AB"}},
                                options=GRID, merges=["A%d:B%d" % (3 * at + 2, 3 * at + 3) for at in range(len(looks))])
    # The same said by a row and by a column, and a text whose lines are not equally high.
    cases["row"] = Case({"H1": "end", "H%d" % (2 * len(looks) + 2): "end"}, options=GRID,
                        rows={2 * at + 2: ' s="%d" customFormat="1"' % style for at, (_, style) in enumerate(looks)})
    for name, style in looks[:4]:
        cases["column-" + name] = Case({"H1": "end", "B2": (None, 0), "H3": "end"}, '<col min="2" max="2" width="9.140625" style="%d"/>' % style, options=GRID)
    rich = '<c s="%%d" t="inlineStr"><is>%s</is></c>' % "".join(
        '<r><rPr><sz val="%d"/><rFont val="Calibri"/></rPr><t xml:space="preserve">%s</t></r>' % part for part in ((22, "one&#10;"), (11, "two&#10;"), (16, "three&#10;"), (11, "four")))
    cases["rich"] = Case({"%s%d" % (c, r): rich % style for r in range(1, len(heights) + 1) for c, style in (("A", WRAP), ("B", WRAP_TOP), ("C", WRAP_MIDDLE))}, wide,
                         options=GRID, rows={r: ' ht="%s" customHeight="1"' % h for r, h in enumerate(heights, 1)})
    return cases


def area():
    """Eight columns and 60 rows of numbers; the area of each sheet is a formula. {0} is the sheet's own name."""
    cells = {"%s%d" % ("ABCDEFGH"[c], r): r * 10 + c for r in range(1, 61) for c in range(8)}
    cells.update({"J1": 12, "J2": 3, "J3": "A1:C9"})
    formulas = {
        "offset": "OFFSET('{0}'!$A$1,0,0,12,3)", "offset-cells": "OFFSET('{0}'!$A$1,0,0,'{0}'!$J$1,'{0}'!$J$2)",
        "offset-moved": "OFFSET('{0}'!$A$1:$B$4,2,1)", "offset-negative": "OFFSET('{0}'!$D$20,0,0,-5,-2)",
        "offset-counta": "OFFSET('{0}'!$A$1,0,0,COUNTA('{0}'!$A:$A),3)", "offset-match": "OFFSET('{0}'!$A$1,0,0,MATCH(150,'{0}'!$A:$A,1),2)",
        "index": "'{0}'!$A$1:INDEX('{0}'!$C:$C,17)", "index-counta": "'{0}'!$A$1:INDEX('{0}'!$A:$H,COUNTA('{0}'!$A:$A),4)",
        "indirect": "INDIRECT(\"'{0}'!A1:B7\")", "indirect-cell": "INDIRECT('{0}'!$J$3)",
        "if": "IF('{0}'!$J$2=3,'{0}'!$A$1:$B$5,'{0}'!$A$1:$D$9)", "choose": "CHOOSE(2,'{0}'!$A$1:$B$5,'{0}'!$B$2:$D$9)",
        "name": "Part{1}", "name-plain": "Plain{1}", "union": "OFFSET('{0}'!$A$1,0,0,4,2),'{0}'!$D$1:$E$6",
        "union-parens": "('{0}'!$A$1:$B$4,'{0}'!$D$1:$E$6)", "text": "\"A1:B2\"", "number": "5", "error": "#REF!",
        "offset-error": "OFFSET('{0}'!$A$1,-1,0,5,5)", "intersection": "'{0}'!$A$1:$D$9 '{0}'!$B$2:$F$5",
        "offset-column": "OFFSET('{0}'!$A:$B,0,1)", "one-cell": "OFFSET('{0}'!$C$3,0,0)",
    }
    cases = {}
    for number, (name, formula) in enumerate(formulas.items(), 1):
        names = {"name": [("Part%d" % number, "OFFSET('{0}'!$A$1,0,0,8,4)")], "name-plain": [("Plain%d" % number, "'{0}'!$B$2:$D$6")]}.get(name, [])
        cases[name] = Case(cells, options=GRID, area=formula.replace("{1}", str(number)), names=names)
    return cases


def area_more():
    """The functions and the operators such formulas are written with: how high the area is says what each gives.

    A reference without its sheet is not among them: Excel refuses to open a file with one in a name.
    """
    cells = {"%s%d" % ("ABC"[c], r): r * 10 + c for r in range(1, 41) for c in range(3)}
    # E falls, with texts behind it and two equal ones; F is not sorted; G holds texts; H one of each kind.
    cells.update({"E%d" % r: v for r, v in enumerate((90, 70, 70, 50, 30, 10, 0), 1)})
    cells.update({"E8": "", "E9": "", "E10": "end"})
    cells.update({"F%d" % r: v for r, v in enumerate((5, 9, 2, 7, 1, 3), 1)})
    cells.update({"G1": "Name", "G2": "apple", "G3": "Pear", "G5": "fig", "G6": "plum"})
    cells.update({"H1": 7, "H2": "7", "H3": '<c t="b"><v>1</v></c>', "H4": '<c t="e"><v>#N/A</v></c>', "H5": '<c t="str"><f>""</f><v></v></c>', "H6": 2.9})
    cells.update({"I%d" % r: -v for r, v in enumerate((90, 70, 70, 50, 50, 10, 0), 1)})
    first = "OFFSET('{0}'!$A$1,0,0,%s,2)"
    heights = {
        "count": "COUNT('{0}'!$H$1:$H$6)", "counta": "COUNTA('{0}'!$H$1:$H$7)", "counta-two": "COUNTA('{0}'!$G:$G,'{0}'!$F$1:$F$3,1)",
        "max": "MAX('{0}'!$F:$F)", "min": "MIN('{0}'!$F$1:$F$4)", "sum": "SUM('{0}'!$F$1:$F$3)", "max-error": "MAX('{0}'!$H:$H)", "max-none": "MAX('{0}'!$G:$G)+4",
        "row": "ROW('{0}'!$C$7)", "row-line": "ROW('{0}'!$7:$7)", "rows": "ROWS('{0}'!$B$3:$C$9)", "column": "COLUMN('{0}'!$F$1)", "columns": "COLUMNS('{0}'!$B$3:$F$9)",
        "row-many": "ROW('{0}'!$C$7:$C$9)",
        "and": "IF(AND('{0}'!$F$1=5,'{0}'!$F$2>8),4,9)", "or": "IF(OR('{0}'!$F$1=4,FALSE),4,9)", "not": "IF(NOT('{0}'!$H$3),4,9)", "if-short": "IF('{0}'!$F$1=4,3)",
        "if-text": "IF(\"x\",4,9)", "true": "IF(TRUE,4,9)", "if-empty": "IF('{0}'!$K$1,4,9)", "truth-height": "4+'{0}'!$H$3", "text-height": "'{0}'!$H$2",
        "int": "INT(-4.5)+12", "cut": "'{0}'!$H$6+4", "cut-minus": "-5.9", "iferror": "IFERROR(1/0,6)", "iferror-not": "IFERROR(4,6)",
        "plus": "2+3*2", "minus": "9-2-3", "divide": "12/2/3", "power": "-2^2+3", "power-twice": "2^2^2/2", "percent": "800%", "double-minus": "--7", "joined": "1&2",
        "less": "IF(3<4,4,9)", "less-same": "IF(4<=4,4,9)", "more-same": "IF(3>=4,4,9)", "other": "IF(3<>4,4,9)", "text-same": "IF('{0}'!$G$2=\"APPLE\",4,9)",
        "text-number": "IF(\"1\">2,4,9)", "number-text": "IF('{0}'!$H$2=7,4,9)", "empty-nought": "IF('{0}'!$K$1=0,4,9)", "empty-text": "IF('{0}'!$K$1=\"\",4,9)",
        "truth-number": "IF('{0}'!$H$3>99,4,9)", "error-in": "IF('{0}'!$H$4=1,4,9)",
        "match-exact": "MATCH(7,'{0}'!$F:$F,0)", "match-text": "MATCH(\"PEAR\",'{0}'!$G$1:$G$9,0)", "match-none": "MATCH(4,'{0}'!$F:$F,0)",
        "match-end": "MATCH(9.99E+307,'{0}'!$F:$F)", "match-end-text": "MATCH(\"zzz\",'{0}'!$G:$G)", "match-end-row": "MATCH(1E+99,'{0}'!$1:$1)",
        "match-first": "MATCH(5,'{0}'!$A:$A)", "match-down": "MATCH(0.01,'{0}'!$E:$E,-1)", "match-down-same": "MATCH(70,'{0}'!$E$1:$E$7,-1)",
        "match-down-all": "MATCH(-3,'{0}'!$E$1:$E$7,-1)", "match-down-none": "MATCH(95,'{0}'!$E$1:$E$7,-1)", "match-up": "MATCH(155,'{0}'!$A:$A)",
        "match-unsorted": "MATCH(6,'{0}'!$F$1:$F$6,1)", "match-square": "MATCH(20,'{0}'!$A:$B,0)", "match-hole": "MATCH(\"plum\",'{0}'!$G$1:$G$9,0)",
    }
    heights.update({
        "match-down-between": "MATCH(60,'{0}'!$E$1:$E$7,-1)", "match-down-unsorted": "MATCH(4,'{0}'!$F$1:$F$6,-1)", "match-up-same": "MATCH(-50,'{0}'!$I$1:$I$7,1)",
        "match-up-between": "MATCH(-60,'{0}'!$I$1:$I$7,1)", "match-first-same": "MATCH(70,'{0}'!$E$1:$E$7,0)", "text-decimal": "\"4.5\"+1", "text-blank": "\" 4 \"+1",
        "text-zeros": "\"007\"", "text-count": "COUNT(\"7\",2)+4", "column-many": "COLUMN('{0}'!$F$1:$H$1)", "local-only": "Deep", "indirect-local": "INDIRECT(\"Both\")",
        "row-lines": "ROW('{0}'!$4:$9)", "row-own": "ROW()+3", "sum-texts": "SUM('{0}'!$H$1:$H$3)", "max-hidden": "MAX('{0}'!$K$1:$K$5)+5"})
    formulas = {name: first % text for name, text in heights.items()}
    formulas.update({
        "index-row": "'{0}'!$A$1:INDEX('{0}'!$A$9:$F$9,2)", "index-one": "'{0}'!$A$1:INDEX('{0}'!$A$1:$C$20,9)", "index-nought": "INDEX('{0}'!$A$1:$C$20,0,2)",
        "index-line": "INDEX('{0}'!$A$1:$C$20,9,0)", "index-far": "'{0}'!$A$1:INDEX('{0}'!$A$1:$C$20,21,1)", "index-cut": "'{0}'!$A$1:INDEX('{0}'!$A:$C,9.8,2.8)",
        "offset-part": "OFFSET('{0}'!$A$1:$B$6,2,1,,1)", "offset-height": "OFFSET('{0}'!$A$1:$B$6,0,0,4)", "offset-nought": "OFFSET('{0}'!$A$1,0,0,0,2)",
        "offset-far": "OFFSET('{0}'!$XFD$1,0,0,4,2)", "offset-twice": "OFFSET(OFFSET('{0}'!$A$1,1,0,9,3),0,0,5,2)", "offset-row": "OFFSET('{0}'!$2:$3,1,0)",
        "offset-union": "OFFSET(('{0}'!$A$1,'{0}'!$B$1),0,0,4,2)", "offset-empty-shift": "OFFSET('{0}'!$A$1,,,4,2)",
        "choose-cut": "CHOOSE(2.9,'{0}'!$A$1:$B$5,'{0}'!$A$1:$C$9)", "choose-far": "CHOOSE(3,'{0}'!$A$1:$B$5,'{0}'!$A$1:$C$9)",
        "indirect-joined": "INDIRECT(\"$A$1:$B$\"&'{0}'!$F$2)", "indirect-name": "INDIRECT(\"Global\")", "indirect-low": "INDIRECT(\"'{0}'!a1:b6\")",
        "relative": "OFFSET('{0}'!A1,0,0,4,2)", "relative-plain": "'{0}'!A1:B4", "other-sheet": "OFFSET('count'!$A$1,0,0,4,2)",
        "other-sheet-plain": "'count'!$A$1:$B$4", "mixed-sheets": "'{0}'!$A$1:$B$4,'count'!$A$1:$B$7", "mixed-turned": "'count'!$A$1:$B$4,'{0}'!$A$1:$B$7",
        "mixed-offset": "OFFSET('{0}'!$A$1,0,0,4,2),'count'!$A$1:$B$7", "no-such-sheet": "'gone'!$A$1:$B$4",
        "relative-chosen": "OFFSET('{0}'!A1,0,0,4,2)", "relative-plain-chosen": "'{0}'!A1:B4", "relative-column": "OFFSET('{0}'!$A1,0,0,4,2)",
        "local-name": "OFFSET('{0}'!$A$1,0,0,High,2)", "sheet-name": "OFFSET('{0}'!$A$1,0,0,'{0}'!High,2)", "global-name": "OFFSET('{0}'!$A$1,0,0,gLOBAL_high,2)",
        "names-in-names": "Outer", "no-name": "OFFSET('{0}'!$A$1,0,0,Nowhere,2)", "lower": "offset('{0}'!$A$1,0,0,counta('{0}'!$G:$G),2)",
        "blanks": " OFFSET( '{0}'!$A$1 , 0,0, 4 ,2 ) ", "if-area": "IF('{0}'!$F$1=5,'{0}'!$A$1:$B$4,#REF!)", "nested-union": "('{0}'!$A$1:$B$4,('{0}'!$A$6:$B$7,'{0}'!$A$9:$B$9))",
        "span-three": "'{0}'!$A$3:'{0}'!$B$4:'{0}'!$A$7", "apart": "'{0}'!$A$1:$B$4 '{0}'!$C$1:$C$5", "whole": "OFFSET('{0}'!$A$1,0,0,1048576,2)", "whole-lines": "OFFSET('{0}'!$A$1,0,0,4,16384)",
    })
    names = {"count": [("Global", "'indirect-name'!$A$1:$B$6"), ("Global_High", "MATCH(155,'count'!$A:$A)-10"), ("High", "3"),
                       ("Outer", "OFFSET('names-in-names'!$A$1,0,0,Inner+1,2)"), ("Inner", "IF(Global_High>1,Global_High,9)")]}
    local = {"local-name": [("High", "6")], "sheet-name": [("High", "7")], "local-only": [("Deep", "6")], "indirect-local": [("Both", "6")]}
    names["indirect-local"] = [("Both", "4")]
    chosen = '<selection activeCell="C5" sqref="C5"/>'
    return {name: Case(cells, options=GRID, area=text, names=names.get(name, []), local=local.get(name, []),
                       inside=chosen if name.endswith("chosen") else "")
            for name, text in formulas.items()}


def edge():
    """A1 holds a letter; the range is what the gridlines enclose. A default column is 120 display pixels, a row 35."""
    def drawn(*args, **more):
        return Case({"A1": "a"}, options=GRID, drawing=anchored(*args, **more))

    column, row = 120 * 914400 // 168, 35 * 914400 // 168
    return {
        "two-on-edge": drawn("two", 2, 2, (6, 4)), "two-one-emu": drawn("two", 2, 2, (6, 4), offsets=(0, 0, 1, 1)),
        "two-pixel": drawn("two", 2, 2, (6, 4), offsets=(0, 0, 9525, 9525)),
        "two-before": drawn("two", 2, 2, (5, 3), offsets=(0, 0, column - 9525, row - 9525)),
        "two-full": drawn("two", 2, 2, (5, 3), offsets=(0, 0, column, row)), "two-beyond": drawn("two", 2, 2, (5, 3), offsets=(0, 0, column * 3, row * 3)),
        "two-column-only": drawn("two", 2, 2, (5, 4), offsets=(0, 0, 0, 100000)), "two-row-only": drawn("two", 2, 2, (6, 3), offsets=(0, 0, 100000, 0)),
        "two-flat": drawn("two", 2, 2, (2, 4)), "two-first": drawn("two", 1, 1, (2, 2)),
        "one-on-edge": drawn("one", 2, 2, size=(2 * column, 4 * row)), "one-before": drawn("one", 2, 2, size=(2 * column - 6000, 4 * row - 6000)),
        "one-beyond": drawn("one", 2, 2, size=(2 * column + 6000, 4 * row + 6000)),
        "one-less": drawn("one", 2, 2, size=(2 * column - 20000, 4 * row - 20000)),
        "abs-on-edge": drawn("abs", 1, 1, size=(2 * column, 4 * row), offsets=(column, row, 0, 0)),
        "abs-beyond": drawn("abs", 1, 1, size=(2 * column + 12000, 4 * row + 12000), offsets=(column, row, 0, 0)),
        **{"one-x%d" % n: drawn("one", 2, 2, size=(int(12700 * n / 10), 4 * row)) for n in range(1026, 1048, 3)},
        **{"one-y%d" % n: drawn("one", 2, 2, size=(2 * column, int(12700 * n / 10))) for n in range(575, 590, 2)},
        **{"two-line-%s" % name: Case({"A1": "a"}, options=GRID, drawing=anchored("two", 2, 2, to).replace("<xdr:sp macro=\"\" textlink=\"\"><xdr:nvSpPr>",
            "<xdr:cxnSp macro=\"\"><xdr:nvCxnSpPr>").replace("<xdr:cNvSpPr/></xdr:nvSpPr>", "<xdr:cNvCxnSpPr/></xdr:nvCxnSpPr>").replace("</xdr:sp>", "</xdr:cxnSp>").replace(
            'prst="rect"', 'prst="line"').replace("<a:ln><a:noFill/></a:ln>", '<a:ln w="19050"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln>'))
           for name, to in {"across": (2, 5), "down": (6, 2), "slanted": (6, 4)}.items()},
        "two-hidden-column": Case({"A1": "a"}, options=GRID, drawing=anchored("two", 2, 2, (6, 4)), cols='<col min="4" max="4" width="9" hidden="1"/>'),
        "two-far": drawn("two", 2, 2, (45, 9)), "two-far-inside": drawn("two", 2, 2, (44, 8), offsets=(0, 0, 100000, 100000)),
        "from-end": drawn("two", 2, 2, (2, 2), offsets=(column, row, column, row)),
    }


def edge_flat():
    """Drawings without a height (`across`, from B3 to E3) or a width (`down`, from B3 to B6): on the edge of the cell, and in it."""
    column, row = 120 * 914400 // 168, 35 * 914400 // 168

    def drawn(kind, across, look, into):
        at = (0, into) if across else (into, 0)
        size = (3 * column, 0) if across else (0, 3 * row)
        drawing = anchored(kind, 3, 2, (3, 5) if across else (6, 2), size, (*at, *at), "" if look == "fill" else look)
        return Case({"A1": "a"}, options=GRID, drawing=drawing)

    return {
        **{"%s-%s-%s-%s" % (kind, side, look, place): drawn(kind, side == "across", look, into)
           for kind in ("two", "one") for side in ("across", "down") for look in ("fill", "none", "line")
           for place, into in (("edge", 0), ("unit", 1), ("in", 100000))},
        **{"line-from-%s" % look: drawn("two", True, look, 0) for look in ("style", "style-none", "style-zero", "width")},
        "point-edge": Case({"A1": "a"}, options=GRID, drawing=anchored("two", 4, 4, (4, 4))),
        "point-in": Case({"A1": "a"}, options=GRID, drawing=anchored("two", 4, 4, (4, 4), offsets=(100000,) * 4)),
    }


def heads(font=("Calibri", 11)):
    cells = {"%s%d" % ("ABCD"[c], r): r * (c + 1) for r in range(1, 6) for c in range(4)}
    cells.update({"A2": (7, RED), "B3": (8, HEAVY)})
    tall = {"%s%d" % (c, r): r for r in range(1, 121) for c in ("A", "L")}
    return {
        "plain": Case(cells, options=NUMBERS), "lines": Case(cells, options=NUMBERS + GRID),
        "scale60": Case(cells, options=NUMBERS, setup=' scale="60"'), "scale150": Case(cells, options=NUMBERS + GRID, setup=' scale="150"'),
        "long": Case(tall, options=NUMBERS), "long-across": Case(tall, options=NUMBERS, setup=' pageOrder="overThenDown"'),
        "titles": Case(tall, options=NUMBERS, titles="$A:$A,'{0}'!$1:$2"), "titles-lines": Case(tall, options=NUMBERS + GRID, titles="$A:$A,'{0}'!$1:$2"),
        "area": Case(tall, options=NUMBERS, area="$B$995:$D$1003"), "area-two": Case(tall, options=NUMBERS, area="$B$95:$D$98,'{0}'!$A$1000:$B$1003"),
        "hidden": Case(cells, options=NUMBERS, rows={2: ' hidden="1"'}, cols='<col min="3" max="3" width="9" hidden="1"/>'),
        "centred": Case(cells, options=NUMBERS + ' horizontalCentered="1" verticalCentered="1"'),
        "right-to-left": Case(cells, options=NUMBERS + GRID, view=' rightToLeft="1"'), "right-to-left-plain": Case(tall, options=NUMBERS, view=' rightToLeft="1"'),
        "fit": Case(tall, options=NUMBERS, fit=(1, 0)), "fit11": Case(tall, options=NUMBERS, fit=(1, 1)),
        "narrow": Case({"Z1": "z", "AA2": "aa", "A3": 3}, options=NUMBERS, cols='<col min="1" max="27" width="1.5" customWidth="1"/>'),
        "low": Case(cells, options=NUMBERS, rows={2: ' ht="5" customHeight="1"', 3: ' ht="60" customHeight="1"'}),
        "empty-text": Case({"C3": '<c t="str"><v></v></c>'}, options=NUMBERS), "nothing": Case({}, options=NUMBERS),
        "last-digit": Case({"A999": 1, "A1": 1}, options=NUMBERS, rows={r: ' hidden="1"' for r in range(3, 998)}),
        "last-digit-more": Case({"A1000": 1, "A1": 1}, options=NUMBERS, rows={r: ' hidden="1"' for r in range(3, 999)}),
        "shape": Case(cells, options=NUMBERS, drawing=anchored("two", 2, 2, (4, 3))),
        "draft": Case(cells, options=NUMBERS + GRID, setup=' draft="1"'),
    }


def filled():
    """A row with a fill of its own, and a cell that has a format and nothing else further to the right."""
    top = {"%s%d" % (c, r): (r, 1) if r == 1 else r for r in (1, 2) for c in "ABCD"}
    fill = {1: ' s="1" customFormat="1"'}

    def of(empty=None, rows=fill, **more):
        return Case({**top, **(empty or {})}, options=GRID, rows=rows, **more)

    right = {"H7": (None, 10)}
    return {
        "format": of(right), "format-no-row": of(right, rows={}), "spans": of(rows={1: ' spans="1:8" s="1" customFormat="1"'}),
        "plain": of({"H7": (None, 0)}), "font": of({"H7": (None, 5)}), "number": of({"H7": (None, 6)}), "two": of({"F5": (None, 10), "H7": (None, 10)}),
        "in-row": of({"H1": (None, 10)}), "in-row-only": of({"H1": (None, 10)}, rows={}), "below": of({"H30": (None, 10)}),
        "fill-3": of(right, rows={3: fill[1]}), "fill-12": of(right, rows={12: fill[1]}), "fill-40": of(right, rows={40: fill[1]}),
        "fill-40-in": of({"H40": (None, 10)}, rows={40: fill[1]}), "border": of(right, rows={1: ' s="3" customFormat="1"'}),
        "white": of(right, rows={1: ' s="2" customFormat="1"'}), "no-custom": of(right, rows={1: ' s="1"'}), "format-row": of(right, rows={1: ' s="10" customFormat="1"'}),
        "hidden-row": of(right, rows={**fill, 7: ' hidden="1"'}), "hidden-column": of(right, cols='<col min="8" max="8" width="9" hidden="1"/>'),
        "hidden-fill": of(right, rows={3: fill[1] + ' hidden="1"'}), "column": of(cols='<col min="5" max="16384" width="9" style="10"/>'),
        "far": of({"Z7": (None, 10)}), "far-no-row": of({"Z7": (None, 10)}, rows={}), "far-below": of({"Z60": (None, 10)}),
        "column-fill": of(right, rows={}, cols='<col min="7" max="7" width="9" style="1"/>'), "column-fill-only": of(rows={}, cols='<col min="7" max="7" width="9" style="1"/>'),
        "merged-row44": of(rows={44: fill[1]}, merges=["A38:B40"]), "merged-row44-c39": of({"C39": (None, 10)}, rows={44: fill[1]}, merges=["A38:B40"]),
        "drawn-row44": of(rows={44: fill[1]}, drawing=anchored("two", 38, 1, (40, 3))), "drawn-row44-c39": of({"C39": (None, 10)}, rows={44: fill[1]}, drawing=anchored("two", 38, 1, (40, 3))),
        "bare": of({"H7": "<c />"}), "bare-in-row": of({"F1": "<c />", "H1": "<c />"}), "format-far-row": of({"C90": (None, 10)}, rows={}, cols='<col min="2" max="2" width="9" style="1"/>'),
    }


def filled_columns():
    """The same with a column that has a fill of its own: B between the values, G and Z behind them."""
    def of(column, cells, rows=None, to=0, values=2, style=1, more=""):
        top = {"%s%d" % (c, r): r for r in range(1, values + 1) for c in "ABCD"}
        cols = '<col min="%d" max="%d" width="9" style="%d"/>' % (column, to or column, style)
        return Case({**top, **{ref: (None, look) for ref, look in cells.items()}}, options=GRID, rows=rows, cols=cols + more)

    tall = {12: ' ht="20" customHeight="1"'}
    return {
        "b-a10": of(2, {"A10": 10}), "b-c7": of(2, {"C7": 10}), "b-b7": of(2, {"B7": 10}), "b-b7-c9": of(2, {"B7": 10, "C9": 10}), "b-a20": of(2, {"A20": 10}),
        "b-row12": of(2, {}, tall), "b-row12-a9": of(2, {"A9": 10}, tall), "g-h20": of(7, {"H20": 10}), "g-h7-row12": of(7, {"H7": 10}, tall),
        "all": of(1, {}, to=16384), "all-h7": of(1, {"H7": 10}, to=16384), "all-white-h7": of(1, {"H7": 10}, to=16384, style=2), "all-a9": of(1, {"A9": 10}, to=16384),
        "all-a9-b9": of(1, {"A9": 10, "B9": 10}, to=16384), "g-row7": of(7, {"H7": 10}, {7: ' s="10" customFormat="1"'}), "g-g7": of(7, {"G7": 10, "H7": 10}),
        "g-hidden7": of(7, {"H7": 10}, {7: ' hidden="1"'}), "g-border": of(7, {"H7": 10}, style=3), "b-20-a30": of(2, {"A30": 10}, values=20), "g-20-h30": of(7, {"H30": 10}, values=20),
        "z-aa7": of(26, {"AA7": 10}), "z-aa40": of(26, {"AA40": 10}), "row40-z40": of(7, {"Z40": 10}, {40: ' s="1" customFormat="1"'}, style=0),
        "row12-m12": of(7, {"M12": 10}, {12: ' s="1" customFormat="1"'}, style=0), "row40-z40-a50": of(7, {"Z40": 10, "A50": 1}, {40: ' s="1" customFormat="1"'}, style=0),
        "row-bare": of(2, {}, {12: ""}), "row-spans": of(2, {}, {12: ' spans="1:4"'}), "row-fitted": of(2, {}, {12: ' ht="20"'}),
        "row-level": of(2, {}, {12: ' outlineLevel="1"'}), "row-format": of(2, {}, {12: ' s="10" customFormat="1"'}), "row-style": of(2, {}, {12: ' s="10"'}),
        "none": of(7, {"H7": 10}, values=0), "none-row": of(7, {"H7": 10}, {1: ' s="1" customFormat="1"'}, style=0, values=0), "none-all": of(1, {"A9": 10}, to=16384, values=0),
        "none-both": of(7, {"H7": 10}, {3: ' s="1" customFormat="1"'}, values=0), "none-row20": of(7, {"H20": 10}, {20: ' s="1" customFormat="1"'}, style=0, values=0),
        **{"no-width-" + name: Case({"A1": 1, "D1": 4}, options=GRID, cols='<col min="2" max="2"%s/>' % text)
           for name, text in (("bare", ""), ("custom", ' customWidth="1"'), ("best", ' bestFit="1"'), ("level", ' outlineLevel="1"'), ("style", ' style="1"'))},
        "g-a1-h7": of(7, {"H7": 10, "A60": 1}), "b-a70-a75": of(2, {"A70": 1, "A75": 10}),
    }


def heads_filter():
    """Row numbers of a sheet with a filter: which of them are blue. The header stands in row 2, the filter ends in row 6."""
    cells = {"%s%d" % (c, r): r for r in range(2, 9) for c in "ABC"}
    on = '<filterColumn colId="0"><customFilters><customFilter operator="greaterThan" val="3"/></customFilters></filterColumn>'
    mode, gone = ' filterMode="1"', {3: ' hidden="1"'}

    def of(inside=on, rows=gone, attributes=mode, ref="A2:C6", **more):
        after = '<autoFilter ref="%s">%s</autoFilter>' % (ref, inside) if ref else ""
        return Case(cells, options=NUMBERS, rows=rows, after=after, attributes=attributes, **more)

    def table(ref, inside=on, **more):
        head = {"A2": "h", "B2": "i"}
        return Case({**cells, **head}, options=NUMBERS, rows=gone, table=ref, filter='<autoFilter ref="%s">%s</autoFilter>' % (ref, inside), **more)

    return {
        "table": table("A2:B6"), "table-buttons": table("A2:B6", ""), "table-mode": table("A2:B6", attributes=mode),
        "on": of(), "buttons": of("", None, ""), "no-mode": of(attributes=""), "mode-only": of("", gone), "mode-no-filter": of(ref=None),
        "none-hidden": of(rows=None), "none-hidden-no-mode": of(rows=None, attributes=""), "sorted": of('<sortState ref="A3:C6"><sortCondition ref="A3:A6"/></sortState>', None, ""),
        "button-hidden": of('<filterColumn colId="0" hiddenButton="1"/>', None, ""), "two": of(on + on.replace('"0"', '"1"', 1)), "one-row": of(ref="A2:C2"),
        "date": of('<filterColumn colId="0"><filters blank="1"><filter val="4"/></filters></filterColumn>'),
        "in-title": of(titles="$2:$3"), "right-to-left": of(view=' rightToLeft="1"'),
    }


def chosen(names, *groups, **more):
    """Cases of the groups by name, all with gridlines: where they end is what is read."""
    cases = {name: case for group in groups for name, case in group().items()}
    for name in names.split():
        if "gridLines" not in cases[name].options:
            cases[name].options += GRID
    return {**{name: cases[name] for name in names.split()}, **more}


def headings():
    """Sheets that print their row numbers and column letters, with gridlines and without."""
    cases = {**heads(), **fit_heads(), **rest()}
    names = ("plain lines scale60 scale150 long titles titles-lines area area-two hidden centred right-to-left right-to-left-plain fit fit11 narrow low "
             "last-digit last-digit-more shape draft nothing w2-21 w3-33 h2-107 heads-titles-2-22 heads-title-rows-2-155 heads-both-12-120 heads-wide-20")
    return {name: cases[name] for name in names.split()}


def formulas():
    """Print areas that are formulas, over ten rows."""
    cells = {"%s%d" % ("ABCD"[c], r): r * 10 + c for r in range(1, 11) for c in range(4)}
    texts = {"counted": "OFFSET('{0}'!$A$1,0,0,COUNTA('{0}'!$A:$A)-3,2)", "indexed": "'{0}'!$A$1:INDEX('{0}'!$C:$C,MATCH(60,'{0}'!$A:$A))",
             "chosen": "IF('{0}'!$A$1=10,'{0}'!$A$1:$B$5,'{0}'!$A$1:$D$9)", "named": "OFFSET(Start,0,0,High,Wide)", "two": "OFFSET('{0}'!$A$1,0,0,4,2),'{0}'!$C$2:$D$9",
             "other-sheet": "'counted'!$A$1:$B$2", "no-area": "OFFSET('{0}'!$A$1,-1,0)",
             "copied": "IFERROR('{0}'!$A$1:$B$5,'{0}'!$A$1:$B$6)", "copied-cell": "IFERROR('{0}'!$B$2,'{0}'!$A$1)", "copied-chosen": "IF(TRUE,IFERROR(OFFSET('{0}'!$A$1,0,0,5,2),1),1)",
             "copied-number": "OFFSET('{0}'!$A$1,0,0,IFERROR(MATCH(\"x\",'{0}'!$A:$A,0),5),2)", "copied-counted": "OFFSET('{0}'!$A$1,0,0,COUNTA(IFERROR('{0}'!$A$1:$A$6,'{0}'!$A$1)),2)"}
    names = [("Start", "'named'!$B$2"), ("High", "MAX('named'!$A:$A)/20"), ("Wide", "3")]
    return {name: Case(cells, options=GRID, area=text, names=names if name == "named" else []) for name, text in texts.items()}


INPUTS = {
    "input": lambda: chosen("none value space format-none fill fill-white border bold row-high merge-empty text-beside link sparkline shape shape-empty shape-hidden "
                            "shape-not-printed table shape-corner shape-corner-in shape-down-across table-plain titles-rows across across-last area area-columns "
                            "fit fit-2x0 fit-0x4 scale titles-error", blank, blank_more, blank_sheet, rest),
    "input-wide": lambda: chosen("B A last two scale60 scale60-fits scale200 fit1 fit2 fit3x0 fit0x9 fit0x0 fit9x9 fit3x0-two titles titles-near area margins high high-fits", wide),
    "input-fitted": lambda: chosen("both-3x3-30-200 both-3x3-27-190 both-2x3-27-190 titles-3-27 titles-4-33 title-rows-3-160 areas-3-18 hidden-31 wide-2-10 wide-4-20 "
                                   "steps-3 steps-down-3 narrow-3 huge-3 pairs13-4 n25 n33", fit_more, fit_mixed, lambda: fit_pages(3)),
    "input-titles": fit_titles,
    "input-edge": lambda: chosen("two-on-edge two-before two-full two-column-only two-flat one-on-edge one-less abs-on-edge two-line-across two-line-slanted two-hidden-column "
                                 "two-far two-far-inside", edge),
    "input-low": lambda: chosen("lines merged empty empty-across empty-down value-down row rich lines-88 lines-60 lines-150", low),
    "input-formula": formulas,
    "input-headings": headings,
}


FONTS = {"heads": ("Calibri", 11), "heads-arial": ("Arial", 10), "heads-aptos": ("Aptos Narrow", 11), "heads-large": ("Times New Roman", 16),
         "heads-bold": ("Calibri", 11, "b"), "heads-tahoma": ("Tahoma", 8)}
GROUPS = {"blank": blank, "blank-more": blank_more, "blank-sheet": blank_sheet, "wide": wide, "area": area, "area-more": area_more, "area-sheet": area_sheet, "edge": edge, "edge-flat": edge_flat, "fit-mixed": fit_mixed,
          "fit-more": fit_more, "fit-heads": fit_heads, "fit-titles": fit_titles, "fit-titles-near": fit_titles_near, "fit-titles-inside": fit_titles_inside,
          "titles-every-column": lambda: {"every-column": titled(12, 3, titles="$A:$XFD", fit=(1, 0))}, "titles-every-row": lambda: {"every-row": titled(12, 60, titles="$1:$1048576")},
          "area-iferror": area_iferror, "rest": rest, "low": low, "heads-filter": heads_filter, "filled": filled, "filled-columns": filled_columns,
          **{"fit-%d" % p: (lambda p=p: fit_pages(p)) for p in (2, 3, 4, 5, 7)}, **{"fit-rows-%d" % p: (lambda p=p: fit_rows(p)) for p in (1, 2, 3, 4)},
          **{name: heads for name in FONTS}, **INPUTS}


def author(directory, groups):
    os.makedirs(directory, exist_ok=True)
    for group in groups or [g for g in GROUPS if g not in INPUTS]:
        cases = GROUPS[group]()
        parts, types, book, names = {}, [], [], []
        for number, (name, case) in enumerate(cases.items(), 1):
            sheet = "'%s'!" % name
            types.append("worksheets/sheet%d.xml:spreadsheetml.worksheet" % number)
            book.append('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (name, number, number))
            for label, text in (("Print_Area", case.area), ("Print_Titles", case.titles)):
                if text:
                    text = sheet + text if text.startswith("$") else text  # a formula and an error stand as they are
                    names.append('<definedName name="_xlnm.%s" localSheetId="%d">%s</definedName>' % (label, number - 1, escape(text.replace("{0}", name))))
            names.extend('<definedName name="%s">%s</definedName>' % (n, escape(t.replace("{0}", name))) for n, t in case.names)
            names.extend('<definedName name="%s" localSheetId="%d">%s</definedName>' % (n, number - 1, escape(t.replace("{0}", name))) for n, t in case.local)
            parts["xl/worksheets/sheet%d.xml" % number] = case.xml().replace("%s!A1:A3", sheet + "A1:A3")
            links = []
            if case.drawing:
                links.append('<Relationship Id="rId1" Type="%s/drawing" Target="../drawings/drawing%d.xml"/>' % (REL, number))
                parts["xl/drawings/drawing%d.xml" % number] = HEAD + '<xdr:wsDr xmlns:xdr="%s" xmlns:a="%s">%s</xdr:wsDr>' % (DRAWING, A, case.drawing)
                types.append("drawings/drawing%d.xml:drawing" % number)
            if case.table:
                links.append('<Relationship Id="rId2" Type="%s/table" Target="../tables/table%d.xml"/>' % (REL, number))
                parts["xl/tables/table%d.xml" % number] = HEAD + (
                    '<table xmlns="%s" id="%d" name="Table_%d" displayName="Table_%d" ref="%s" totalsRowShown="0">%s<tableColumns count="2"><tableColumn id="1" name="h"/>'
                    '<tableColumn id="2" name="i"/></tableColumns>%s</table>') % (MAIN, number, number, number, case.table, case.filter, "" if case.plain else '<tableStyleInfo name="Bands" showRowStripes="1"/>')
                types.append("tables/table%d.xml:spreadsheetml.table" % number)
            if links:
                parts["xl/worksheets/_rels/sheet%d.xml.rels" % number] = HEAD + '<Relationships xmlns="%s/relationships">%s</Relationships>' % (PKG, "".join(links))
        names.sort(key=lambda n: ("_xlnm" not in n, n))
        parts["xl/workbook.xml"] = HEAD + '<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets>%s</workbook>' % (
            MAIN, REL, "".join(book), "<definedNames>%s</definedNames>" % "".join(names) if names else "")
        parts["xl/styles.xml"] = STYLES.replace("{font}", grid.font_xml(FONTS.get(group, ("Calibri", 11))))
        count = len(cases)
        parts["xl/_rels/workbook.xml.rels"] = HEAD + '<Relationships xmlns="%s/relationships">%s<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/></Relationships>' % (
            PKG, "".join('<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>' % (n, REL, n) for n in range(1, count + 1)), count + 1, REL)
        parts["_rels/.rels"] = HEAD + '<Relationships xmlns="%s/relationships"><Relationship Id="rId1" Type="%s/officeDocument" Target="xl/workbook.xml"/></Relationships>' % (PKG, REL)
        types += ["workbook.xml:spreadsheetml.sheet.main", "styles.xml:spreadsheetml.styles"]
        parts["[Content_Types].xml"] = HEAD + (
            '<Types xmlns="%s/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>%s</Types>') % (PKG, "".join(
                '<Override PartName="/xl/%s" ContentType="application/vnd.openxmlformats-officedocument.%s+xml"/>' % tuple(t.split(":")) for t in types))
        with zipfile.ZipFile(os.path.join(directory, group + ".xlsx"), "w") as package:
            for part, text in parts.items():
                package.writestr(zipfile.ZipInfo(part, (2000, 1, 1, 0, 0, 0)), text.encode("utf-8"))


def read(directory, groups):
    import pymupdf
    for group in groups or GROUPS:
        side = os.path.join(directory, group + ".json")
        if not os.path.exists(side):
            print("==", group, "not exported")
            continue
        with open(side, encoding="utf-8-sig") as file:
            sheets = json.load(file)["sheets"]
        print("==", group)
        with pymupdf.open(os.path.join(directory, group + ".pdf")) as document:
            told, at = sum(s["pages"] for s in sheets), 0
            if told != document.page_count:
                print("   Excel says %d pages, the document has %d" % (told, document.page_count))
            for sheet in sheets:
                pages = []
                for page in range(at, min(at + sheet["pages"], document.page_count)):
                    page = document[page]
                    across, down, _ = grid.printed_edges(page)
                    text = page.get_text("words")
                    size = {round(s["size"], 2) for b in page.get_text("dict")["blocks"] for l in b.get("lines", ()) for s in l["spans"]}
                    pages.append("[%s%s%s]" % (" ".join(w[4] for w in text)[:40], " size %s" % min(size) if size else "",
                                               " %dx%d to %s, %s" % (len(across) - 1, len(down) - 1, across[-1], down[-1]) if len(across) > 1 < len(down) else ""))
                at += sheet["pages"]
                print("  %-18s %2d  %s" % (sheet["name"], sheet["pages"], " ".join(pages)[:400]))


def answers(directory, _):
    """What Excel printed of LAY/printed-pages: the last gridline across and down on every page, in printer pixels from the paper's corner."""
    grid.FIXTURE = [(name, None) for name in INPUTS if name != "input-headings"]
    told = grid.fixture_answers(directory)
    lines = []
    for name, book in told["workbooks"].items():
        pages = [[p["columns"][-1], p["rows"][-1]] for p in book["pages"]]
        sheets = []
        for sheet, count in book["sheets"].items():
            sheets.append('"%s":%s' % (sheet, json.dumps(pages[:count], separators=(",", ":"))))
            del pages[:count]
        lines.append('"%s":{%s}' % (name, ("," + chr(10)).join(sheets)))
    print('{"build":"%s","unitPt":0.12,"workbooks":{%s}}' % (told["build"], ("," + chr(10)).join(lines)))


def runs(numbers):
    """1 2 3 9 as 1-3 9."""
    out = []
    for n in numbers:
        if out and out[-1][1] == n - 1:
            out[-1][1] = n
        else:
            out.append([n, n])
    return " ".join("%d" % a if a == b else "%d-%d" % (a, b) for a, b in out)


def heading_answers(directory, _):
    """What Excel printed of LAY/print-headings: the heavy lines of every page, its letters and numbers, and where the first of each stands."""
    import pymupdf
    with open(os.path.join(directory, "input-headings.json"), encoding="utf-8-sig") as file:
        told = json.load(file)
    pixel, sheets, at = 600 / 72, [], 0
    with pymupdf.open(os.path.join(directory, "input-headings.pdf")) as document:
        for sheet in told["sheets"]:
            pages = []
            for page in range(at, at + sheet["pages"]):
                page = document[page]
                # Excel draws every heavy line as a box of eight pixels, and a long one in pieces.
                boxes = [i[1] for d in page.get_drawings() if "f" in d["type"] for i in d["items"] if i[0] == "re"]
                boxes = [[round(v * pixel) for v in (b.x0, b.y0, b.x1, b.y1)] for b in boxes]
                x = sorted({(b[0] + b[2]) // 2 for b in boxes if 7 <= b[2] - b[0] <= 9 < b[3] - b[1]})
                y = sorted({(b[1] + b[3]) // 2 for b in boxes if 7 <= b[3] - b[1] <= 9 < b[2] - b[0]})
                chars = [(round(c["origin"][0] * pixel), round(c["origin"][1] * pixel), c["c"]) for b in page.get_text("rawdict")["blocks"]
                         for l in b.get("lines", ()) for s in l["spans"] for c in s["chars"] if c["c"].strip()]
                right = sheet["name"].startswith("right-to-left")
                letters, numbers = {}, {}
                for cx, cy, char in sorted(chars) if x else ():
                    column, row = sum(e <= cx for e in x), sum(e <= cy for e in y)
                    if row == 1:
                        letters.setdefault(column, [(cx, cy), ""])[1] += char
                    elif column == (len(x) - 1 if right else 1):
                        numbers.setdefault(row, [(cx, cy), ""])[1] += char
                of = lambda text: sum((ord(c) - 64) * 26 ** i for i, c in enumerate(reversed(text)))
                pages.append({"x": x, "y": y, "columns": runs(sorted(of(t) for _, t in letters.values())), "rows": runs([int(numbers[k][1]) for k in sorted(numbers)]),
                              "letter": letters[min(letters)][0] if letters else [], "number": numbers[min(numbers)][0] if numbers else []})
            at += sheet["pages"]
            sheets.append('"%s":[%s]' % (sheet["name"], ("," + chr(10)).join(json.dumps(p, separators=(",", ":")) for p in pages)))
    print('{"build":"%s","unitPt":0.12,"sheets":{%s}}' % (told["build"], ("," + chr(10)).join(sheets)))


if __name__ == "__main__":
    verbs = {"author": author, "read": read, "answers": answers, "headings": heading_answers}
    if len(sys.argv) < 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](sys.argv[2], sys.argv[3:]))
