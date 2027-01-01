"""FS-03 section 16: the notes that Excel prints at the end of a sheet and as displayed.

    python -I fs03-notes.py author <dir>                 # writes <dir>/notes-at-end.xlsx and notes-as-displayed.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir> -PdfOnly   # Excel's PDF of each
    python -P fs03-notes.py read <dir>                   # and <dir>/<name>.excel.json, which is what stands on its pages

The two workbooks are spec/fixtures/LAY/notes-at-end/input.xlsx and LAY/notes-as-displayed/input.xlsx, and the answers
the excel.json beside each. A sheet is one case, and its name says which: it stands in the header of every page.

The packages are written part by part, without a compression. `read` needs PyMuPDF.
Dev-time tooling: no gate depends on it.
"""
import json
import os
import re
import sys
import zipfile
from xml.sax.saxutils import escape, quoteattr

HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/relationships"
CONTENT = "application/vnd.openxmlformats-officedocument."
NS = 'xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="%s"' % OFFICE

# The fonts of a note as Excel writes them, and its first run, which names the author.
TAHOMA = '<sz val="9"/><color indexed="81"/><rFont val="Tahoma"/><family val="2"/>'
AUTHOR = "<b/>" + TAHOMA
CALIBRI = '<sz val="11"/><name val="Calibri"/><family val="2"/>'
NEW = '<sz val="11"/><color theme="1"/><name val="Aptos Narrow"/><family val="2"/><scheme val="minor"/>'


def place(cell):
    letters, row = re.match(r"([A-Z]+)(\d+)$", cell).groups()
    column = 0
    for letter in letters:
        column = column * 26 + ord(letter) - 64
    return int(row), column


class Note:
    """text: a string, or runs [(properties, string)]; anchor: eight numbers; the rest is VML as it stands in the part."""

    def __init__(self, at, text, shown=False, anchor=None, fill="#ffffe1", stroke=None, attrs="", inner="", client="", z=None,
                 shadow='<v:shadow on="t" color="black" obscured="t"/>', vfill='<v:fill color2="#ffffe1"/>', mode=' o:insetmode="auto"', inset=""):
        self.__dict__.update(locals())


class Sheet:
    def __init__(self, name, cells, notes, mode="atEnd", setup="", setpr="", view="", cols="", rows=None,
                 margins=(.7, .7, .75, .75, .3, .3), area=None, titles=None, merges=(), breaks=()):
        self.__dict__.update(locals())


def text(x):
    return '<t xml:space="preserve">%s</t>' % escape(x)


def runs(x):
    if isinstance(x, str):
        x = [(TAHOMA, x)] if x else []
    return "".join("<r><rPr>%s</rPr>%s</r>" % (p, text(s)) for p, s in x) or text("")


def boxes(notes, number):
    out = ['<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel">'
           '<o:shapelayout v:ext="edit"><o:idmap v:ext="edit" data="%d"/></o:shapelayout><v:shapetype id="_x0000_t202" coordsize="21600,21600" o:spt="202" '
           'path="m,l,21600r21600,l21600,xe"><v:stroke joinstyle="miter"/><v:path gradientshapeok="t" o:connecttype="rect"/></v:shapetype>' % number]
    for i, n in enumerate(notes):
        r, c = place(n.at)
        anchor = n.anchor or (c, 15, max(r - 2, 0), 10, c + 2, 15, max(r - 2, 0) + 4, 4)
        out.append(
            '<v:shape id="_x0000_s%d" type="#_x0000_t202" style="position:absolute;margin-left:59.25pt;margin-top:1.5pt;width:108pt;height:59.25pt;'
            'z-index:%d;visibility:%s"%s%s %s%s>%s%s<v:path o:connecttype="none"/>%s<v:textbox style="mso-direction-alt:auto"%s>'
            '<div style="text-align:left"></div></v:textbox><x:ClientData ObjectType="Note"><x:MoveWithCells/><x:SizeWithCells/><x:Anchor>%s</x:Anchor>'
            '<x:AutoFill>False</x:AutoFill>%s<x:Row>%d</x:Row><x:Column>%d</x:Column>%s</x:ClientData></v:shape>' % (
                number * 1024 + 1 + i, n.z if n.z is not None else i + 1, "visible" if n.shown else "hidden",
                " fillcolor=%s" % quoteattr(n.fill), " strokecolor=%s" % quoteattr(n.stroke) if n.stroke else "",
                n.attrs, n.mode, n.vfill, n.shadow, n.inner, n.inset, ", ".join(map(str, anchor)), n.client, r - 1, c - 1, "<x:Visible/>" if n.shown else ""))
    return "".join(out) + "</xml>"


def book(path, sheets, normal):
    package = zipfile.ZipFile(path, "w", zipfile.ZIP_STORED)
    types = []

    def write(name, content, kind=None):
        package.writestr(zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0)), content.encode("utf-8"))
        if kind:
            types.append(("/" + name, kind))

    names, listed, links = [], [], []
    for i, s in enumerate(sheets, 1):
        listed.append('<sheet name=%s sheetId="%d" r:id="rId%d"/>' % (quoteattr(s.name), i, i))
        links.append('<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>' % (i, OFFICE, i))
        for name, ranges in (("Print_Area", s.area), ("Print_Titles", s.titles)):
            if ranges:
                names.append('<definedName name="_xlnm.%s" localSheetId="%d">%s</definedName>' % (
                    name, i - 1, ",".join("'%s'!%s" % (s.name, one) for one in ranges.split(","))))
        rows = {}
        for cell, value in s.cells.items():
            r, c = place(cell)
            rows.setdefault(r, {})[c] = (cell, value)
        for r in s.rows or {}:
            rows.setdefault(r, {})
        data = ""
        for r in sorted(rows):
            data += '<row r="%d" %s>' % (r, (s.rows or {}).get(r, ""))
            for _, (cell, value) in sorted(rows[r].items()):
                data += '<c r="%s"><v>%s</v></c>' % (cell, value) if isinstance(value, int) else '<c r="%s" t="inlineStr"><is>%s</is></c>' % (cell, text(value))
            data += "</row>"
        # After a row, and after a column.
        breaks = "".join('<%sBreaks count="1" manualBreakCount="1"><brk id="%d" max="%d" man="1"/></%sBreaks>' % (k, after, end, k)
                         for k, after, end in zip(("row", "col"), s.breaks, (16383, 1048575)) if after)
        merged = '<mergeCells count="%d">%s</mergeCells>' % (len(s.merges), "".join('<mergeCell ref="%s"/>' % m for m in s.merges)) if s.merges else ""
        write("xl/worksheets/sheet%d.xml" % i,
              HEAD + '<worksheet %s>%s<sheetViews><sheetView workbookViewId="0"%s/></sheetViews><sheetFormatPr defaultRowHeight="15"/>%s<sheetData>%s</sheetData>%s'
              '<pageMargins left="%s" right="%s" top="%s" bottom="%s" header="%s" footer="%s"/><pageSetup paperSize="9"%s cellComments="%s"/>'
              '<headerFooter%s><oddHeader>&amp;L&amp;A &amp;P/&amp;N</oddHeader></headerFooter>%s%s</worksheet>' % (
                  NS, s.setpr, s.view, "<cols>%s</cols>" % s.cols if s.cols else "", data, merged, *s.margins, s.setup, s.mode,
                  # Between such wide margins the header has no room.
                  ' alignWithMargins="0"' if s.margins[0] > 3 else "", breaks, '<legacyDrawing r:id="rId1"/>' if s.notes else ""),
              CONTENT + "spreadsheetml.worksheet+xml")
        if not s.notes:
            continue
        write("xl/comments%d.xml" % i,
              HEAD + "<comments %s><authors><author>Rendlio</author></authors><commentList>%s</commentList></comments>" % (
                  NS, "".join('<comment ref="%s" authorId="0" shapeId="0"><text>%s</text></comment>' % (n.at, runs(n.text)) for n in s.notes)),
              CONTENT + "spreadsheetml.comments+xml")
        write("xl/drawings/vmlDrawing%d.vml" % i, boxes(s.notes, i))
        write("xl/worksheets/_rels/sheet%d.xml.rels" % i,
              HEAD + '<Relationships xmlns="%s"><Relationship Id="rId1" Type="%s/vmlDrawing" Target="../drawings/vmlDrawing%d.vml"/>'
              '<Relationship Id="rId2" Type="%s/comments" Target="../comments%d.xml"/></Relationships>' % (PACKAGE, OFFICE, i, OFFICE, i))
    links.append('<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/>' % (len(sheets) + 1, OFFICE))
    write("xl/styles.xml",
          HEAD + '<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="1"><font>%s</font></fonts>'
          '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
          '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
          '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
          '<cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>'
          '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>' % normal,
          CONTENT + "spreadsheetml.styles+xml")
    write("xl/workbook.xml",
          HEAD + "<workbook %s><bookViews><workbookView/></bookViews><sheets>%s</sheets><definedNames>%s</definedNames></workbook>" % (NS, "".join(listed), "".join(names)),
          CONTENT + "spreadsheetml.sheet.main+xml")
    write("xl/_rels/workbook.xml.rels", HEAD + '<Relationships xmlns="%s">%s</Relationships>' % (PACKAGE, "".join(links)))
    write("_rels/.rels", HEAD + '<Relationships xmlns="%s"><Relationship Id="rId1" Type="%s/officeDocument" Target="xl/workbook.xml"/></Relationships>' % (PACKAGE, OFFICE))
    write("[Content_Types].xml",
          HEAD + '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" '
          'ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>'
          '<Default Extension="vml" ContentType="%svmlDrawing"/>%s</Types>' % (CONTENT, "".join('<Override PartName="%s" ContentType="%s"/>' % one for one in types)))
    package.close()


FOX = "The quick brown fox jumps over the lazy dog near the river bank on a warm day. "
CELLS = {"A1": "North", "B1": 1, "C1": 2, "A2": "South", "B2": 3, "C2": 4, "A3": "East", "B3": 5, "C3": 6, "A4": "West", "B4": 7, "C4": 8}
HIDDEN = 'hidden="1"'


def lines(count, word="line"):
    return "\n".join("%s %d" % (word, k) for k in range(1, count + 1))


def at_end():
    red = '<sz val="16"/><color rgb="FFFF0000"/><rFont val="Times New Roman"/>'
    return [
        Sheet("list", CELLS, [
            Note("C3", [(AUTHOR, "Rendlio:"), (TAHOMA, "\nbold and "), (red, "large red")]),
            Note("A1", FOX * 3), Note("C1", "shown, and first by its row", shown=True), Note("H60", "far from the cells"), Note("B2", ""),
            Note("A3", "   blanks before it\n   and before its second line"), Note("B3", "ends with a line feed\n"), Note("A4", "after it")]),
        Sheet("pages", CELLS, [Note("A1", lines(27)), Note("A2", "the line between two notes begins no page"), Note("A3", lines(30, "more"))],
              margins=(.7, .7, 3.5, 3.5, .3, .3), setup=' scale="80"'),
        Sheet("area", dict(CELLS, E1="far", F1=9), [Note("B2", "in the first area"), Note("D2", "between the areas"), Note("F3", "in the second area")],
              area="$A$1:$B$3,$E$1:$F$3"),
        Sheet("hidden", CELLS, [Note("A2", "its row is hidden"), Note("C3", "its column is hidden"), Note("B3", "seen")], rows={2: HIDDEN},
              cols='<col min="3" max="3" width="9" hidden="1" customWidth="1"/>'),
        Sheet("notes only", {}, [Note("B2", "a sheet without cells")]),
        Sheet("fitted", dict(CELLS, N1="one page wide"), [Note("A1", "as large as the cells are")],
              setpr='<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>', setup=' fitToWidth="1" fitToHeight="1"'),
        Sheet("columns", CELLS, [Note("B400", "far below, and in the columns"), Note("F3", "beside them")], area="$A:$C"),
        Sheet("empty area", {"G1": "x"}, [Note("A2", "in columns without a cell")], area="$A:$C"),
        Sheet("right to left", {}, [Note("B2", "written from the right margin"), Note("C3", FOX * 2)], view=' rightToLeft="1"'),
        Sheet("narrow", {"A1": "x"}, [Note("A1", "word by word and the longerwords in pieces")], margins=(3.6, 3.6, .75, .75, .3, .3)),
        Sheet("no room", {"A1": "x"}, [Note("A1", "no word of it"), Note("B2", "")], margins=(4, 4, .75, .75, .3, .3)),
        Sheet("none", CELLS, [Note("A1", "not printed")], mode="none"),
        Sheet("empty page", {"A1": "a", "K1": "b", "A60": "c"}, [Note("A1", "behind the page without a cell")]),
        Sheet("no note", {"A1": "a", "K1": "b", "A60": "c"}, []),
    ]


def as_displayed():
    def box(column, row, height=3):
        return column, 0, row, 0, column + 2, 0, row + height, 0

    def shown(cell, words, **look):
        return Note(cell, words, shown=True, **look)

    def sheet(name, cells, notes, **more):
        return Sheet(name, cells, notes, mode="asDisplayed", **more)

    def divided(name, scale, *pixels):
        """Two columns so wide that another way of dividing the texts would end a line at another word. No edge is within a cell."""
        words = FOX[:-2] + ", and nobody asks why it does so, for the answer is known to all who have seen a page of samples before."
        return sheet(name, {"A1": "x"}, [
            shown(cell, words, anchor=(column, 0, row, 0, column + 1, 0, row + 12, 0), **margins)
            for column, cells in ((1, ("B1", "B16")), (3, ("D1", "D16")))
            for cell, row, margins in zip(cells, (2, 17), ({}, dict(mode="", inset=' inset="9pt,4pt,6pt,4pt"')))],
            setup=' scale="%d"' % scale,
            cols="".join('<col min="%d" max="%d" width="%.7f" customWidth="1"/>' % (k + 1, k + 1, w / 7) for k, w in enumerate((14, pixels[0], 14, pixels[1]))))

    far = dict(CELLS, L40="end")
    return [
        sheet("sides", far, [
            shown("F10", "right and below", anchor=box(8, 12)), shown("F11", "left and below", anchor=box(1, 14)),
            shown("F12", "left and above", anchor=box(1, 3)), shown("F13", "right and above", anchor=box(8, 3)), Note("F20", "hidden", anchor=box(8, 20))]),
        sheet("look", far, [
            shown("A1", "no fill", attrs='filled="f"', anchor=box(2, 1)), shown("A6", "no line", attrs='stroked="f"', anchor=box(2, 6)),
            shown("A11", "thick, black for its yellow", attrs='strokeweight="3pt"', stroke="#0000ff", anchor=box(2, 11)),
            shown("A16", "blue for its white", fill="#ffffff", stroke="#0000ff", anchor=box(2, 16)),
            shown("A21", "dashes", inner='<v:stroke dashstyle="dash"/>', anchor=box(2, 21)),
            shown("A26", "no shadow", shadow='<v:shadow color="black" obscured="t"/>', anchor=box(2, 26)),
            shown("A31", "half seen", vfill='<v:fill opacity=".5"/>', fill="#ff0000", anchor=box(2, 31)),
            shown("A36", "not printed", client="<x:PrintObject>False</x:PrintObject>", anchor=box(2, 36))]),
        sheet("look too", far, [
            shown("A1", "as Excel writes it", fill="infoBackground [80]", stroke="none [81]", vfill='<v:fill color2="infoBackground [80]"/>',
                  shadow='<v:shadow on="t" color="none [81]" obscured="t"/>', anchor=box(2, 1)),
            shown("A6", "a line without a width", attrs='strokeweight="0"', anchor=box(2, 6)),
            shown("A11", "red shadow", fill="#ffffff", shadow='<v:shadow on="t" color="red" offset="4pt,1pt"/>', anchor=box(2, 11)),
            shown("A16", "half a shadow", shadow='<v:shadow on="t" color="black" opacity=".5"/>', anchor=box(2, 16)),
            shown("A21", "dots", fill="#ccffcc", stroke="green", attrs='strokeweight="2.25pt"', inner='<v:stroke dashstyle="1 1"/>', anchor=box(2, 21))]),
        sheet("corners", far, [
            shown("B6", "over the corner of its cell", attrs='filled="f"', anchor=(1, 0, 4, 0, 4, 0, 8, 0)),
            shown("C12", "one pixel under the edge", anchor=(1, 0, 8, 0, 3, 0, 11, 1)), shown("B16", "beside merged cells", anchor=box(6, 15)),
            shown("B21", "two pixels beside the edge", anchor=(2, 2, 22, 0, 4, 0, 25, 0))], merges=["B16:D17"]),
        sheet("text", dict(CELLS, L50="end"), [
            shown("A1", [(AUTHOR, "Rendlio:"), (TAHOMA, "\nplain "),
                         ('<i/><u/><sz val="14"/><color rgb="FFFF0000"/><rFont val="Times New Roman"/>', "large red")], anchor=box(2, 1, 4)),
            shown("A7", FOX * 3, anchor=box(2, 7)),
            shown("A13", "in the middle of its box, " + FOX, client="<x:TextHAlign>Center</x:TextHAlign><x:TextVAlign>Center</x:TextVAlign>", anchor=box(2, 13, 8)),
            shown("A23", "right and at the bottom", client="<x:TextHAlign>Right</x:TextHAlign><x:TextVAlign>Bottom</x:TextVAlign>", anchor=box(2, 23, 4)),
            shown("A43", "too much for its box, from the bottom " + FOX * 2, client="<x:TextVAlign>Bottom</x:TextVAlign>", anchor=box(2, 43)),
            shown("A29", "top\nand\nbottom", client="<x:TextVAlign>Justify</x:TextVAlign>", anchor=box(2, 29, 6)), shown("A37", "", anchor=box(2, 37))]),
        sheet("range", CELLS, [shown("B2", "beside the page", anchor=box(9, 3)), Note("C3", "hidden, and widens nothing", anchor=box(9, 90))]),
        sheet("area", CELLS, [
            shown("B2", "partly in the area", anchor=(2, 20, 1, 5, 5, 0, 5, 0)), shown("C4", "the cell in it, the box not", anchor=box(5, 8)),
            shown("H20", "the box in it", anchor=(0, 5, 0, 5, 1, 20, 2, 5))], area="$A$1:$C$4"),
        sheet("scaled", CELLS, [shown("B2", FOX, anchor=(3, 0, 2, 0, 6, 0, 9, 0))], setup=' scale="170"'),
        sheet("titles", {"A%d" % k: "row %d" % k for k in range(1, 70)}, [shown("A2", "in the repeated rows", anchor=box(2, 0))], titles="$1:$3"),
        sheet("order", CELLS, [
            shown("B2", "above", anchor=(2, 0, 4, 0, 4, 0, 8, 0), fill="#ffffff", z=9),
            shown("B3", "below, and cut by the one above it", anchor=(3, 0, 5, 0, 5, 0, 10, 0), z=2)]),
        sheet("hidden", far, [shown("A6", "its row is hidden", anchor=box(2, 8)), shown("A20", "over a hidden row", anchor=box(2, 21, 4))],
              rows={6: HIDDEN, 23: HIDDEN}),
        sheet("notes only", {}, [shown("B2", "a sheet without cells")]),
        sheet("draft", CELLS, [shown("B2", "not in a draft")], setup=' draft="1"'),
        sheet("margins", far, [
            shown("A1", "margins of its own, " + FOX, mode=' o:insetmode="custom"', inset=' inset="20pt,10pt,30pt,10pt"', anchor=box(2, 1, 6)),
            shown("A8", "not a word on margins, " + FOX, mode="", anchor=box(2, 8, 6)),
            shown("A15", "these are not asked for, " + FOX, inset=' inset="20pt,10pt,30pt,10pt"', anchor=box(2, 15, 6)),
            shown("A22", "in other units, with blanks", mode=' o:insetmode="custom"', inset=' inset=".1in 2mm .5cm 12px"', anchor=box(2, 22, 6),
                  client="<x:TextHAlign>Right</x:TextHAlign><x:TextVAlign>Bottom</x:TextVAlign>"),
            shown("A29", "no line, and only one of the four", attrs='stroked="f"', mode="", inset=' inset=",15pt"', anchor=box(2, 29, 6)),
            shown("A36", "in the middle", attrs='strokeweight="4.5pt"', mode="", inset=' inset="40pt,,,20pt"', anchor=box(2, 36, 6),
                  client="<x:TextHAlign>Center</x:TextHAlign><x:TextVAlign>Center</x:TextVAlign>"),
            shown("A43", "they leave no room", mode="", inset=' inset="50pt,0,50pt,0"', anchor=box(2, 43))]),
        divided("at 130", 130, 224, 154),
        divided("at 50", 50, 181, 171),
        sheet("shadows", far, [
            shown("A1", "no colour", fill="#ffffff", shadow='<v:shadow on="t" obscured="t"/>', anchor=box(2, 1)),
            shown("A6", "no colour, on the old yellow", shadow='<v:shadow on="t" obscured="t"/>', anchor=box(2, 6)),
            shown("A11", "seen through the box", fill="#ccffcc", vfill='<v:fill opacity=".5"/>', shadow='<v:shadow on="t" color="red" offset="6pt,6pt"/>',
                  anchor=box(2, 11)),
            shown("A16", "that of its line", attrs='filled="f"', shadow='<v:shadow on="t" color="red" offset="6pt,6pt"/>', anchor=box(2, 16)),
            shown("A21", "neither fill nor line", attrs='filled="f" stroked="f"', shadow='<v:shadow on="t" color="red" offset="6pt,6pt"/>', anchor=box(2, 21))]),
        sheet("letters", dict(CELLS, L50="end"), [
            shown("A1", "small letters", client="<x:TextHAlign>center</x:TextHAlign><x:TextVAlign>bottom</x:TextVAlign>", anchor=box(2, 1, 4)),
            shown("A6", "capitals", client="<x:TextHAlign>RIGHT</x:TextHAlign><x:TextVAlign>CENTER</x:TextVAlign>", anchor=box(2, 6, 4)),
            shown("A11", "blanks beside it", client="<x:TextHAlign> Right </x:TextHAlign><x:TextVAlign> Bottom </x:TextVAlign>", anchor=box(2, 11, 4)),
            shown("A16", "justified", client="<x:TextVAlign>Justify</x:TextVAlign>", anchor=box(2, 16, 4)),
            shown("A21", "distributed", client="<x:TextVAlign>Distributed</x:TextVAlign>", anchor=box(2, 21, 4))]),
        sheet("page's edge", {"A1": "a", "F1": "b", "A30": "c", "F30": "d"}, [
            shown("B5", "ends with the rows of its page", anchor=box(0, 12, 4)), shown("B4", "begins with them", anchor=box(0, 16, 4)),
            shown("B3", "ends with the columns", anchor=box(1, 2, 4)), shown("B2", "begins with them", anchor=box(3, 7, 4)),
            shown("F20", "on two pages", anchor=box(5, 15, 4), client="<x:TextVAlign>Bottom</x:TextVAlign>")], setup=' scale="80"', breaks=(16, 3)),
        sheet("hidden edge", {"A1": "a", "C20": "b"}, [
            shown("A3", "from a hidden column on", anchor=(3, 0, 4, 0, 7, 0, 8, 0)), shown("A14", "behind the area", anchor=box(5, 12, 4)),
            shown("B5", "from a hidden row on", anchor=box(0, 9, 4))], area="$A$1:$E$20", rows={10: 'hidden="1"'},
              cols='<col min="4" max="5" width="9" hidden="1" customWidth="1"/>', breaks=(10, 4)),
    ]


BOOKS = {"notes-at-end": (at_end, NEW), "notes-as-displayed": (as_displayed, CALIBRI)}

PIXELS = 600 / 72


def pixels(values):
    return [round(v * PIXELS, 1) for v in values]


def colour(rgb, share=None):
    return "#" + "".join("%02x" % round(c * 255) for c in (*rgb, 1.0 if share is None else share))


def words(page):
    """Every word as [word, x, y] where its first letter begins, on its baseline; behind them "bold" and the colour, if any."""
    out = []
    # The letters that a box cuts off whole too.
    for block in page.get_text("rawdict", clip=pymupdf.INFINITE_RECT(), flags=pymupdf.TEXTFLAGS_RAWDICT & ~pymupdf.TEXT_CLIP)["blocks"]:
        for line in block.get("lines", []):
            for span in line["spans"]:
                word = None
                for c in span["chars"]:
                    if c["c"].isspace():
                        word = None
                    elif word is None:
                        word = [c["c"], *pixels(c["origin"])]
                        word += ["bold"] if "Bold" in span["font"] else []
                        word += ["#%06x" % span["color"]] if span["color"] else []
                        out.append(word)
                    else:
                        word[0] += c["c"]
    return out


def shapes(page):
    """What is painted beside letters, in the order it is painted: the parts of a note's box."""
    drawn = [(n, ["arrow", *pixels((b[0] + .12, b[1] + .12, b[2] - .12, b[3] - .12))]) for n, (kind, b) in enumerate(page.get_bboxlog()) if "image" in kind]
    for g in page.get_drawings():
        parts, rect = "".join(i[0] for i in g["items"]), pixels(g["rect"])
        if g["rect"].contains(page.rect):
            continue
        if parts == "l":
            drawn.append((g["seqno"], ["line", *pixels((*g["items"][0][1], *g["items"][0][2])), colour(g["color"])]))
            continue
        # Lower than ten pixels is the line under a text.
        if g["fill"] is not None and rect[3] - rect[1] > 10:
            # The shadow of a box without a fill, or with one that lets see through it, is an angle of six lines.
            drawn.append((g["seqno"], ["angle" if parts == "l" * 6 else "fill", *rect, colour(g["fill"], g["fill_opacity"])]))
        if g["color"] is not None:
            dash = [float(d) for d in re.findall(r"[\d.]+", g["dashes"].split("]")[0])]
            drawn.append((g["seqno"] + .5, ["outline", *rect, colour(g["color"]), round(g["width"], 2)] + ([dash] if dash else [])))
    return [one for _, one in sorted(drawn, key=lambda one: one[0])]


def read(folder):
    for name, (sheets, _) in BOOKS.items():
        with pymupdf.open(os.path.join(folder, name + ".pdf")) as pdf, open(os.path.join(folder, name + ".excel.json"), "w", encoding="utf-8", newline="\n") as out:
            pages = [(words(page), shapes(page)) for page in pdf]
            one = lambda items: "[" + ", ".join(json.dumps(i, ensure_ascii=False) for i in items) + "]"
            of = {sheet.name: [] for sheet in sheets()}
            for w, s in pages:
                # The header is the only text above the upper margin.
                header = " ".join(i[0] for i in w if i[2] < 420)
                of[re.match(r"(.*) \d+/%d$" % len(pages), header)[1]].append((w, s))
            out.write('{\n"build": "16.0.20625",\n"sheets": {\n')
            out.write(",\n".join("%s: [\n%s]" % (json.dumps(sheet), ",\n".join(
                '{ "words": %s,\n  "shapes": %s }' % (one(w), one(s)) for w, s in found)) for sheet, found in of.items()))
            out.write("\n}\n}\n")
            print(name, {sheet: len(found) for sheet, found in of.items()})


if __name__ == "__main__":
    task, folder = sys.argv[1:]
    if task == "author":
        os.makedirs(folder, exist_ok=True)
        for name, (sheets, normal) in BOOKS.items():
            book(os.path.join(folder, name + ".xlsx"), sheets(), normal)
    elif task == "read":
        import pymupdf
        read(folder)
    else:
        sys.exit(__doc__)
