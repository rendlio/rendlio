"""FS-03 section 8: where desktop Excel puts the text of a cell, how high its lines are, and what it leaves out.

    python fs03-cell-text.py author <dir>    # the workbooks, one for each group
    python fs03-cell-text.py export <dir>    # Excel's own PDF of every workbook there, through a hidden Excel of its own
    python fs03-cell-text.py read <dir> <group> [<file.pdf>]    # what stands in each cell, in printer pixels

Every cell that is asked about has one of two light greys, so its edges stand in the PDF. `read` prints for each of
them the text of every line, the pixels (600 to the inch, at the size of the page) from the left edge to the first
character, from the last one to the right edge, and from the upper edge to the baseline.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import os
import subprocess
import sys
import zipfile
from xml.sax.saxutils import escape

NS = 'xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
FAMILIES = ["Calibri", "Arial", "Times New Roman", "Cambria", "Georgia", "Verdana", "Courier New", "Segoe UI", "Tahoma"]
SIZES = [8, 9, 10, 11, 12, 14, 18, 24, 36]


def column(n):
    s = ""
    while n:
        n, r = divmod(n - 1, 26)
        s = chr(65 + r) + s
    return s


def font(name="Calibri", size=11, tag="name", **more):
    """A font record, or with tag="rFont" the properties of a run; None leaves an element out."""
    x = []
    for key in ("b", "i", "strike"):
        if key in more:
            x.append("<%s%s/>" % (key, "" if more[key] is True else ' val="%s"' % more[key]))
    if more.get("u"):
        x.append("<u/>" if more["u"] is True else '<u val="%s"/>' % more["u"])
    if "vert" in more:
        x.append('<vertAlign val="%s"/>' % more["vert"])
    if size is not None:
        x.append('<sz val="%s"/>' % size)
    if "rgb" in more:
        x.append('<color rgb="FF%s"/>' % more["rgb"])
    if name is not None:
        x.append('<%s val="%s"/>' % (tag, name))
    return "".join(x)


def run(text, name="Calibri", size=11, **more):
    """A run with properties; `run(text, None, None)` states an empty rPr and plain(text) none at all."""
    return '<r><rPr>%s</rPr><t xml:space="preserve">%s</t></r>' % (font(name, size, "rFont", **more), escape(text))


def plain(text):
    return '<r><t xml:space="preserve">%s</t></r>' % escape(text)


class Book:
    """One workbook. `cell` takes a number, a text, or runs."""

    def __init__(self, name, normal=("Calibri", 11)):
        self.name, self.sheets = name, []
        self.fonts, self.borders, self.codes, self.formats = [font(*normal)], [""], [], ["0 0 0 0 "]

    def index(self, kept, one):
        if one not in kept:
            kept.append(one)
        return kept.index(one)

    def format(self, face, fill, align, code, border):
        number = 0 if code is None else 49 if code == "@" else 164 + self.index(self.codes, code)
        return self.index(self.formats, "%d %d %d %d %s" % (
            number, self.index(self.fonts, face), fill, self.index(self.borders, border), align))

    def sheet(self, name, *arguments, **more):
        s = Sheet(self, name, *arguments, **more)
        self.sheets.append(s)
        return s

    def save(self, directory):
        office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
        opc = "http://schemas.openxmlformats.org/package/2006/"
        main = "application/vnd.openxmlformats-officedocument.spreadsheetml."
        grey = '<fill><patternFill patternType="solid"><fgColor rgb="FF%s"/></patternFill></fill>'
        formats = []
        for one in self.formats:
            number, face, fill, border, align = one.split(" ", 4)
            formats.append('<xf numFmtId="%s" fontId="%s" fillId="%s" borderId="%s" xfId="0" applyNumberFormat="1" applyFont="1" '
                           'applyFill="1" applyBorder="1" applyAlignment="1">%s</xf>' % (
                               number, face, fill, border, "<alignment %s/>" % align if align else ""))
        parts = {"xl/worksheets/sheet%d.xml" % (n + 1): s.xml() for n, s in enumerate(self.sheets)}
        parts["xl/styles.xml"] = (
            "%s<styleSheet %s><numFmts count=\"%d\">%s</numFmts><fonts count=\"%d\">%s</fonts>"
            '<fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>%s%s</fills>'
            '<borders count="%d">%s</borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
            '<cellXfs count="%d">%s</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>') % (
            HEAD, NS, len(self.codes), "".join('<numFmt numFmtId="%d" formatCode="%s"/>' % (164 + n, escape(c, {'"': "&quot;"}))
                                               for n, c in enumerate(self.codes)),
            len(self.fonts), "".join("<font>%s</font>" % f for f in self.fonts), grey % "E4E4E4", grey % "D4D4D4",
            len(self.borders), "".join("<border>%s</border>" % (b or "<left/><right/><top/><bottom/><diagonal/>") for b in self.borders),
            len(formats), "".join(formats))
        parts["[Content_Types].xml"] = (
            '%s<Types xmlns="%scontent-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="%ssheet.main+xml"/>'
            '<Override PartName="/xl/styles.xml" ContentType="%sstyles+xml"/>%s</Types>') % (HEAD, opc, main, main, "".join(
                '<Override PartName="/xl/worksheets/sheet%d.xml" ContentType="%sworksheet+xml"/>' % (n + 1, main) for n in range(len(self.sheets))))
        parts["_rels/.rels"] = ('%s<Relationships xmlns="%srelationships"><Relationship Id="rId1" Type="%s/officeDocument" '
                                'Target="xl/workbook.xml"/></Relationships>') % (HEAD, opc, office)
        parts["xl/workbook.xml"] = '%s<workbook %s xmlns:r="%s"><sheets>%s</sheets></workbook>' % (HEAD, NS, office, "".join(
            '<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (s.name, n + 1, n + 1) for n, s in enumerate(self.sheets)))
        parts["xl/_rels/workbook.xml.rels"] = (
            '%s<Relationships xmlns="%srelationships">%s<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/></Relationships>') % (
            HEAD, opc, "".join('<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>' % (n + 1, office, n + 1)
                               for n in range(len(self.sheets))), len(self.sheets) + 1, office)
        os.makedirs(directory, exist_ok=True)
        with zipfile.ZipFile(os.path.join(directory, self.name + ".xlsx"), "w", zipfile.ZIP_DEFLATED) as target:
            for name, text in parts.items():
                target.writestr(name, text)


class Sheet:
    def __init__(self, book, name, widths=None, scale=100, landscape=False, greys=True):
        self.book, self.name, self.widths, self.scale = book, name, widths or {}, scale
        self.landscape, self.greys, self.rows, self.heights, self.merges, self.descents = landscape, greys, {}, {}, [], {}

    def cell(self, r, c, value=None, face=None, align="", code=None, border="", grey=None):
        fill = (2 + (r + c) % 2) if (self.greys if grey is None else grey) else 0
        style = self.book.format(face or self.book.fonts[0], fill, align, code, border)
        inner = ""
        if isinstance(value, bool):
            inner = ' t="b"><v>%d</v>' % value
        elif isinstance(value, (int, float)):
            inner = "><v>%r</v>" % value
        elif value is not None and value.startswith("#") and value.endswith(("!", "?", "A")):
            inner = ' t="e"><v>%s</v>' % value
        elif value is not None:
            inner = ' t="inlineStr"><is>%s</is>' % (value if value.startswith("<r>") else '<t xml:space="preserve">%s</t>' % escape(value, {"\r": "_x000D_"}))
        self.rows.setdefault(r, {})[c] = '<c r="%s%d" s="%d"%s' % (column(c), r, style, inner + "</c>" if inner else "/>")

    def xml(self):
        more = ' xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" mc:Ignorable="x14ac" xmlns:x14ac="%s"' % (
            "http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac") if self.descents else ""
        x = [HEAD, '<worksheet %s><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/>' % (NS + more)]
        if self.widths:
            x.append("<cols>%s</cols>" % "".join('<col min="%d" max="%d" width="%s" customWidth="1"/>' % (c, c, w)
                                                 for c, w in sorted(self.widths.items())))
        x.append("<sheetData>")
        for r in sorted(self.rows):
            stated = ' ht="%s" customHeight="1"' % self.heights[r] if r in self.heights else ""
            stated += ' x14ac:dyDescent="%s"' % self.descents[r] if r in self.descents else ""
            x.append('<row r="%d"%s>%s</row>' % (r, stated,
                                                  "".join(self.rows[r][c] for c in sorted(self.rows[r]))))
        x.append("</sheetData>")
        if self.merges:
            x.append('<mergeCells count="%d">%s</mergeCells>' % (len(self.merges), "".join('<mergeCell ref="%s"/>' % m for m in self.merges)))
        x.append('<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.2" footer="0.2"/>'
                 '<pageSetup paperSize="1" scale="%d" orientation="%s"/><headerFooter><oddHeader>&amp;L&amp;A</oddHeader></headerFooter>'
                 % (self.scale, "landscape" if self.landscape else "portrait"))
        return "".join(x) + "</worksheet>"


def inset():
    """One word at each edge, nine families in nine sizes, at two scales."""
    book = Book("inset")
    for scale in (100, 60):
        s = book.sheet("S%d" % scale, {c: 14 for c in range(1, 11)}, scale, True)
        r = 0
        for family in FAMILIES:
            for size in SIZES:
                r += 1
                s.heights[r] = 60
                f = font(family, size)
                s.cell(r, 1, "Hn", f, 'horizontal="left" vertical="top"')
                s.cell(r, 2, "Hn", f, 'horizontal="center" vertical="center"')
                s.cell(r, 3, "Hn", f, 'horizontal="right" vertical="bottom"')
                s.cell(r, 4, 12, f)
                s.cell(r, 5, 12, f, 'horizontal="center"')
                s.cell(r, 6, "Hn", f, 'horizontal="left" indent="1"')
                s.cell(r, 7, 12, f, 'horizontal="right" indent="1"')
                s.cell(r, 8, "Hn\nHn", f, 'vertical="top" wrapText="1"')
                s.cell(r, 9, "Hn\nHn", f, 'horizontal="center" vertical="center" wrapText="1"')
                s.cell(r, 10, "Hn\nHn", f, 'horizontal="right" vertical="bottom" wrapText="1"')
    book.save(sys.argv[2])


def bottom():
    """How far above the lower edge a text stands: by its own font, by the workbook's, and by the other cells of its row."""
    for normal in (("Calibri", 11), ("Arial", 10), ("Times New Roman", 12), ("Verdana", 9), ("Calibri", 14)):
        book = Book("bottom-%s-%d" % (normal[0].replace(" ", ""), normal[1]), normal)
        s = book.sheet("Lines", {c: 9 for c in range(1, 10)})
        r = 0
        for family in ("Calibri", "Arial", "Times New Roman"):
            for size in (8, 10, 11, 12, 16, 24):
                r += 1
                s.heights[r] = 130
                f = font(family, size)
                s.cell(r, 1, "Hn", f)
                for n in range(1, 5):
                    s.cell(r, 1 + n, "\n".join(["Hn"] * n), f, 'wrapText="1"')
                for n in range(1, 4):
                    s.cell(r, 5 + n, "\n".join(["Hn"] * n), f, 'vertical="center" wrapText="1"')
                s.cell(r, 9, "Hn\nHn", f, 'vertical="top" wrapText="1"')
        book.save(sys.argv[2])
    book = Book("shared")
    small, big = font(size=8), font(size=24)
    s = book.sheet("Shared", {1: 9, 2: 9, 3: 9, 4: 9, 5: 14, 6: 9})
    for r, one in enumerate([
        ("big", "", None), ("big", 'vertical="top"', None), ("big", 'vertical="center"', None), (None, "", None), ("b\nb", 'wrapText="1"', None),
        (12, "", None), ("run", "", None), ("big", 'textRotation="90"', None), ("big", "", "merge"), ("big", "", "merge down"), ("nothing", "", None),
        ("big", 'horizontal="center"', None), ("big", 'shrinkToFit="1"', None), ("raised", "", None), ("sunk", "", None), ("blanks", "", None),
        ("underlined", "", None), ("accounting", "", None), ("both", "", None), ("symbol", "", None),
    ], 1):
        value, align, more = one
        s.heights[r] = 60
        s.cell(r, 1, "Hn", small)
        s.cell(r, 2, "Hn", small, 'vertical="center"')
        s.cell(r, 3, "Hn", small, 'vertical="top"')
        s.cell(r, 4, "Hn\nHn", small, 'wrapText="1"')
        if value == "nothing":
            continue
        kept = {"run": (run("Hn", size=24) + run("Hn"), font()), "raised": ("Hn", font(size=24, vert="superscript")), "sunk": ("Hn", font(size=24, vert="subscript")),
                "blanks": ("  ", big), "underlined": ("Hn", font(size=11, u=True)), "accounting": ("Hn", font(size=11, u="doubleAccounting")),
                "both": ("Hn", font(size=16)), "symbol": ("\u25bc", font())}
        value, face = kept.get(value, (value, big))
        s.cell(r, 5, value, face, align)
        if value == "Hn" and face == font(size=16):
            s.cell(r, 6, "Hn", font("Arial", 20))
        if more == "merge":
            s.merges.append("E%d:F%d" % (r, r))
        if more == "merge down":
            s.merges.append("E%d:E%d" % (r, r + 1))
    book.save(sys.argv[2])


def mixed():
    """Lines of several sizes in one cell, in rows of a stated height and in rows that find their own."""
    big, small = dict(size=24), dict(size=8)
    cases = [
        (font(), run("Hbig", **big) + run("\nHn\nHn")),
        (font(), run("Hn\n") + run("Hbig", **big) + run("\nHn")),
        (font(), run("Hn\nHn\n") + run("Hbig", **big)),
        (font(), run("Hn ") + run("Hbig", **big) + run(" Hn\nHn")),
        (font(), plain("Hn\n") + run("Hs", **small) + run("\nHn", **small)),
        (font(size=24), run("Hn\nHn")),
        (font(size=24), plain("Hbig") + run("\nHn\nHn")),
        (font(size=24), run("Hn") + run("\n", **small) + run("\n") + run("Hn")),
        (font(), run("Hn\n") + run("\n", **big) + run("Hn")),
        (font(), run("Hn") + run("\n", **big) + run("Hn")),
        (font(), run("Hn\n") + run("Hn", "Verdana", 11) + run("\nHn", "Georgia", 11)),
        (font(), run("Hn", "Courier New", 24) + run("Hn", "Times New Roman", 24) + run("\nHn")),
        (font(), run("Hn") + run("sup", vert="superscript") + run("\nHn") + run("sub", vert="subscript") + run("\nHn")),
        (font(), run("Hbig", **big) + run("sup", size=24, vert="superscript") + run("\nHn")),
        (font(), run("Hn") + run(" ", **big) + run("Hn\nHn")),
        (font(), run("Hbig ", **big) + run("one two three four five six seven eight nine ten")),
        (font(), run("one two three four five six ") + run("Hbig", **big) + run(" seven eight nine ten")),
    ]
    book = Book("mixed")
    for name, high in (("Stated", 190), ("Fitted", None)):
        s = book.sheet(name, {c: 22 for c in range(1, 6)})
        for r, (face, value) in enumerate(cases, 1):
            if high:
                s.heights[r] = high
            for c, vertical in enumerate(("top", "center", "bottom"), 1):
                if high or c == 1:
                    s.cell(r, c, value, face, 'vertical="%s" wrapText="1"' % vertical)
    s = book.sheet("OneLine", {c: 40 for c in range(1, 4)})
    for r, (face, value) in enumerate(cases, 1):
        for c, vertical in enumerate(("top", "center", "bottom"), 1):
            s.cell(r, c, value, face, 'vertical="%s"' % vertical)
        s.heights[r] = 60
    book.save(sys.argv[2])


def runs():
    """What a run takes from its cell: every property stated by the cell, and runs that state some or none."""
    loud = font("Georgia", 14, b=True, i=True, u=True, strike=True, rgb="C00000")
    raised = font("Georgia", 14, vert="superscript", rgb="C00000")
    book = Book("runs")
    s = book.sheet("Runs", {1: 60, 2: 30})
    for r, value in enumerate([
        plain("Hn none") + run(" plain"), run("Hn empty", None, None), run("Hn size", None, 14), run("Hn name", "Georgia", None),
        run("Hn both", "Georgia", 14), run("Hn colour", None, None, rgb="0000C0"), run("Hn bold", None, None, b=True),
        run("Hn not bold", "Georgia", 14, b="0"), run("Hn italic", None, None, i=True), run("Hn line", None, None, u=True),
        run("Hn struck", None, None, strike=True), run("Hn raised", None, None, vert="superscript"),
        run("Hn first", None, None) + plain(" Hn then none") + run(" Hn last", "Georgia", 14),
    ], 1):
        s.cell(r, 1, value, loud)
        s.cell(r, 2, value, raised)
        s.heights[r] = 24
    book.save(sys.argv[2])


def text_format():
    """Numbers under the text format in narrow columns, and texts that a format adds to."""
    book = Book("text-format")
    values = [0, 5, 12, 1234.567, -1234.567, 1 / 3, -1 / 3, 123456789012, 0.00001234, 1e20, 1e21, 99999.5, 1234567.891, True, "#N/A", "#DIV/0!"]
    s = book.sheet("Numbers", {c: w for c, w in enumerate([12, 1, 1.5, 2, 2.5, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14], 1)}, 60, True)
    for r, value in enumerate(values, 1):
        s.cell(r, 1, repr(value))
        for c in range(2, 18):
            s.cell(r, c, value, code="@")
    for r, (value, align, code, face) in enumerate([
        (1234.567, 'horizontal="right"', "@", None), (1234.567, 'horizontal="center"', "@", None), (1234.567, 'wrapText="1"', "@", None),
        (1234.567, 'shrinkToFit="1"', "@", None), (1234.567, 'horizontal="left" indent="1"', "@", None),
        (1234.567, "", '"No. "@', None), (1234567, "", '"No. "@', None), (1234.567, "", '@" kg"', None), (1234.567, "", "0;-0;0;@", None),
        (1234.567, "", "@", font(b=True)), (1234.567, "", "@", font(size=8)),
    ], len(values) + 2):
        s.cell(r, 1, "%s %s %s" % (value, align.replace('"', ""), code))
        for c in range(2, 18):
            s.cell(r, c, value, face, align, code)
    s = book.sheet("Long", {1: 30, 2: 40}, 60, True)
    r = 0
    for code in ("@", None, "0", '"No. "@', '@" kg"', "_-* #,##0.00_-;\\-* #,##0.00_-;_-* \"-\"??_-;_-@_-", '#,##0;-#,##0;0;"x"@', "0;-0;0;@", "@@", "@_-"):
        for length in (100, 250, 251, 252, 254, 255, 256, 260, 400, 1030):
            for align in ("", 'wrapText="1"'):
                r += 1
                text = ("word " * 300)[:length]
                s.cell(r, 1, "%s %d %s" % (code, length, align.replace('"', "")))
                s.cell(r, 2, text, None, align, code)
                s.heights[r] = 15
    book.save(sys.argv[2])


def signs():
    """Signs that show nothing or break a line, and accounting underlines."""
    book = Book("signs")
    s = book.sheet("Signs", {1: 14, 2: 8, 3: 30, 4: 30})
    for r, text in enumerate([
        "one\ttwo", "\tone", "one\t", "Donau­dampf­schiff", "one­two three­four", "a​b", "one​two​three​four",
        "one two three", "one‑two three four", "one–two–three–four", "one—two—three", "one/two/three/four", "one-two-three-four",
        "a.b.c.d.e.f.g.h.i.j", "one,two,three,four", "(one)(two)(three)", "one  two   three", "one\rtwo", "one two", "one two three",
        "price: 12,345.67-89", "x=1;y=2;z=3;w=4", "50%50%50%50%50%", "one&two&three", "2026-12-30-2026-12-31", "mail@example.org-more",
    ], 1):
        for c in (1, 2):
            s.cell(r, c, text, None, 'vertical="top" wrapText="1"')
        s.cell(r, 3, text)
        s.cell(r, 4, text, None, 'horizontal="right"')
        s.heights[r] = 62
    s = book.sheet("Accounting", {c: 16 for c in range(1, 8)})
    codes = [None, "0.00", "0.00_)", "_(0.00_)", "_-* #,##0.00_-", "0.00_);(0.00)", '"CHF" 0.00', "@", "_-@_-", '0.00" kg"', "* 0.00", "0* "]
    for r, code in enumerate(codes, 1):
        for c, (kind, value, align) in enumerate([
            ("singleAccounting", 12.5, ""), ("doubleAccounting", -12.5, ""), ("singleAccounting", "word", ""), ("singleAccounting", 12.5, 'horizontal="center"'),
            ("singleAccounting", 12.5, 'horizontal="left" indent="2"'), ("singleAccounting", "word", 'horizontal="right" indent="2"'), ("single", 12.5, ""),
        ], 1):
            s.cell(r, c, value, font(u=kind), align, code)
        s.heights[r] = 40
    s.cell(14, 1, run("one ", u="singleAccounting") + run("two"))
    s.cell(14, 3, run("one ", u="doubleAccounting") + run("two"), font(u="singleAccounting"))
    s.cell(14, 5, plain("one ") + run("two"), font(u="singleAccounting"))
    book.save(sys.argv[2])


def over():
    """Texts that run over cells with borders."""
    line = '<%s style="%s"><color rgb="FF%s"/></%s>'

    def box(left="0000FF", right="FF0000", style="thin"):
        return "".join(line % (t, style, c, t) if c else "<%s/>" % t
                       for t, c in (("left", left), ("right", right), ("top", "00A000"), ("bottom", "00A000"))) + "<diagonal/>"

    words = "A text that runs on over three cells beside it"
    book = Book("over")
    s = book.sheet("Over", {c: 12 for c in range(1, 9)}, greys=False)
    r = 1
    for align, at in (("", 2), ('horizontal="right"', 7), ('horizontal="center"', 4), ('horizontal="left" indent="1"', 2), ('horizontal="centerContinuous"', 2)):
        for style in ("thin", "double", "thick"):
            for left, right in (("0000FF", "FF0000"), ("0000FF", ""), ("", "FF0000")):
                for c in range(2, 8):
                    s.cell(r, c, words if c == at else None, None, align if c == at or "Continuous" in align else "", None, box(left, right, style))
                r += 2
    for value, c in (("Exactly to the edg", 2), ("one", 3)):
        s.cell(r, c, value, None, "", None, box())
    r += 2
    s.cell(r, 2, words, None, "", None, box())
    s.cell(r, 3, None, None, "", None, box())
    s.cell(r, 4, 12, None, "", None, box())
    book.save(sys.argv[2])


def rows():
    """The baseline of a row: whether a stated descent moves it, cells merged down, and runs under another workbook font."""
    book = Book("rows")
    s = book.sheet("Descent", {1: 9, 2: 9, 3: 14})
    for r, (descent, size, vertical, wrap) in enumerate([
        (None, 11, "", ""), ("0.25", 11, "", ""), ("0.55", 11, "", ""), ("0.1", 11, "", ""), ("0", 11, "", ""), ("3", 11, "", ""), ("0.25", 24, "", ""),
        ("0.55", 24, "", ""), ("0.55", 11, "", "wrap"), ("0.55", 11, "center", ""), ("0.55", 11, "top", ""), (None, 24, "", ""),
    ], 1):
        align = ('vertical="%s" ' % vertical if vertical else "") + ('wrapText="1"' if wrap else "")
        s.heights[r] = 50
        if descent is not None:
            s.descents[r] = descent
        s.cell(r, 1, "Hn", font(size=8), align)
        s.cell(r, 2, "Hn", font(size=size), align)
        s.cell(r, 3, 12, font("Arial", 10), align)
    s = book.sheet("Merged", {c: 9 for c in range(1, 7)})
    r = 1
    for size in (8, 11, 24):
        for value, align in (("Hn", ""), ("Hn", 'vertical="center"'), ("Hn", 'vertical="top"'), ("Hn\nHn", 'wrapText="1"'), ("Hn\nHn", 'vertical="center" wrapText="1"')):
            for c, big in ((1, 11), (3, 24)):
                s.cell(r, c, value, font(size=size), align, grey=False)
                s.cell(r + 1, c, None, font(size=size), align, grey=False)
                s.cell(r, c + 1, "Hn", font(size=big))
                s.cell(r + 1, c + 1, "Hn", font(size=big))
                s.merges.append("%s%d:%s%d" % (column(c), r, column(c), r + 1))
            s.cell(r, 5, value, font(size=size), align, grey=False)
            s.cell(r, 6, None, font(size=size), align, grey=False)
            s.merges.append("E%d:F%d" % (r, r))
            s.heights[r], s.heights[r + 1] = 30, 40
            r += 2
    s = book.sheet("Scaled", {c: 9 for c in range(1, 10)}, 60)
    r = 0
    for family in ("Calibri", "Arial", "Times New Roman"):
        for size in (8, 10, 11, 12, 16, 24):
            r += 1
            s.heights[r] = 90
            f = font(family, size)
            s.cell(r, 1, "Hn", f)
            s.cell(r, 2, "Hn", f, 'wrapText="1"')
            s.cell(r, 3, "Hn\nHn", f, 'wrapText="1"')
            s.cell(r, 4, "Hn\nHn", f, 'vertical="center" wrapText="1"')
            s.cell(r, 5, "Hn\nHn", f, 'vertical="top" wrapText="1"')
    book.save(sys.argv[2])
    book = Book("runs-other", ("Times New Roman", 12))
    face = font("Georgia", 14, b=True, rgb="C00000")
    s = book.sheet("Runs", {1: 60})
    for r, value in enumerate([run("Hn size", None, 14), run("Hn name", "Georgia", None), run("Hn bold", None, None, b=True), run("Hn colour", None, None, rgb="0000C0")], 1):
        s.cell(r, 1, value, face)
        s.heights[r] = 24
    book.save(sys.argv[2])


def money():
    """What an accounting underline covers under the formats of a ledger."""
    book = Book("money")
    s = book.sheet("Money", {c: 16 for c in range(1, 7)})
    codes = ['"$"#,##0.00_);\\("$"#,##0.00\\)', '"$"#,##0.00', '_("$"* #,##0.00_);_("$"* \\(#,##0.00\\);_("$"* "-"??_);_(@_)',
             '_(* #,##0.00_);_(* \\(#,##0.00\\);_(* "-"??_);_(@_)', "#,##0_);\\(#,##0\\)", "0.00%", "0%_)", '"Total "0_)', '"Total "0.0', '0.0" EUR"',
             "#,##0.00\\ [$\u20ac-407]", "[$\u20ac-2]\\ #,##0.00_)", "_-[$\u20ac-2]\\ * #,##0.00_-", "d-mmm-yy", "0.00_);[Red]\\(0.00\\)",
             "0.00;-0.00;;", '0"%"', '"<"0.0">"', "_(@_)", "@", None]
    for r, code in enumerate(codes, 1):
        for c, (value, align) in enumerate([(1234.5, ""), (-1234.5, ""), (0, ""), ("word", ""), (1234.5, 'horizontal="left"'), (1234.5, 'horizontal="center"')], 1):
            s.cell(r, c, value, font(u="singleAccounting"), align, code)
        s.heights[r] = 24
    for c, value in enumerate([True, "#N/A", 123456789012, 1234.567], 1):
        s.cell(len(codes) + 1, c, value, font(u="singleAccounting"))
    s.heights[len(codes) + 1] = 24
    s.cell(len(codes) + 2, 1, "A word that runs over the next", font(u="singleAccounting"))
    s.cell(len(codes) + 2, 4, "two lines of words in it", font(u="doubleAccounting"), 'wrapText="1"')
    s.heights[len(codes) + 2] = 34
    book.save(sys.argv[2])


def width():
    """How wide a line may be before it is divided: two words one pixel wider from row to row, in a column 659 pixels wide."""
    advances = {}
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fonts", "excel-line-metrics.txt"), encoding="utf-8") as table:
        for line in table:
            if line.startswith("advances;"):
                _, family, styles, units = line.rstrip().split(";")
                if "r" in styles.split():
                    advances[family] = [int(u) for u in units.split()]
    book = Book("width")
    faces = [("Calibri", 11), ("Arial", 10), ("Calibri", 8), ("Times New Roman", 12), ("Verdana", 9), ("Calibri", 16), ("Calibri", 24)]
    s = book.sheet("Width", {c: 14 for c in range(1, 2 + len(faces))}, landscape=True)
    for r in range(1, 45):
        target = 659 - 6 - r
        s.heights[r] = 62
        s.cell(r, 1, target)
        for c, (family, size) in enumerate(faces, 2):
            em = int(size * 600 / 72 + 0.5)
            px = {chr(32 + n): int(u * em / 2048 + 0.5) for n, u in enumerate(advances[family])}
            rest = target - px["H"] - px["n"] - px[" "]
            best = {0: ""}
            for room in range(1, rest + 1):
                for character in "nocrtis":
                    if room - px[character] in best:
                        best[room] = best[room - px[character]] + character
                        break
            if rest in best:
                s.cell(r, c, "Hn " + best[rest], font(family, size), 'vertical="top" wrapText="1"')
    book.save(sys.argv[2])


def breaks():
    """Behind which signs a line may end: a word that fits a line, behind one that leaves room for its first half."""
    book = Book("breaks")
    s = book.sheet("Breaks", {1: 14, 2: 14, 3: 14, 4: 14, 5: 14})
    signs = ("-", "\u00ad", "\u2010", "\u2011", "\u2012", "\u2013", "\u2014", "\u2015", "\u2212", "/", "\\", "|", ",", ".", ";", ":", "!", "?", "(", ")", "[", "]",
             "{", "}", "%", "&", "+", "=", "*", "#", "@", "_", "~", "\u2026", "\u2022", "\u00b7", "\u00a0", "\u2002", "\u2003", "\u2009", "\u200b", "\u3000", "\t",
             "\u20ac", "$", "\u00a9", "\u00b0", "\u201c", "\u201d", "\u2018", "\u2019", "\u00ab", "\u00bb", "\u00d7", "'", '"', "<", ">", "\u2192", "\u25bc", "\u2713",
             "--", "-/", "/-", "-(", ")-", ".-", "-.", "- ", " -", " /", "/ ", "\u2013 ", " \u2013", "\r")
    for r, sign in enumerate(signs, 1):
        s.cell(r, 1, " ".join("%04X" % ord(c) for c in sign))
        s.cell(r, 2, "xxxxx mmm%smmm" % sign, None, 'vertical="top" wrapText="1"')
        s.cell(r, 3, "xxxxx mm9%s9mm" % sign, None, 'vertical="top" wrapText="1"')
        s.cell(r, 4, "xxxxx mmm%s9mm" % sign, None, 'vertical="top" wrapText="1"')
        s.cell(r, 5, "xxxxx mm9%smmm" % sign, None, 'vertical="top" wrapText="1"')
        s.heights[r] = 48
    book.save(sys.argv[2])


def narrow():
    """The narrowest columns: what is left of a number, and what of a text."""
    book = Book("narrow")
    widths = {1: 10}
    widths.update({c: w for c, w in enumerate([0.3, 0.5, 0.7, 0.9, 1, 1.1, 1.3, 1.5, 1.7, 1.9, 2.1, 2.4, 3], 2)})
    for scale in (100, 60):
        s = book.sheet("N%d" % scale, widths, scale)
        r = 0
        for face in (None, font("Arial", 10), font(size=16)):
            for code in (None, "0", "@"):
                for value in (5, 12, -5, 1234.5, True, "word"):
                    r += 1
                    s.heights[r] = 22
                    s.cell(r, 1, "%s %s" % (code, value))
                    for c in range(2, 15):
                        s.cell(r, c, value, face, "", code)
    book.save(sys.argv[2])


def returns():
    """A carriage return, alone and in a pair, in rows of a stated height and in rows that find their own; and what else prints as #."""
    book = Book("returns")
    texts = ["one\rtwo", "one\r\ntwo", "one\n\rtwo", "one\r\rtwo", "one\n\ntwo", "one\r", "one\r\n", "one\n", "\rone", "\r\none",
             "one two\r\nthree four five six", "one\r\n\r\ntwo", "one\ntwo", "onetwo"]
    for name, high in (("Stated", 62), ("Fitted", None)):
        s = book.sheet(name, {1: 24, 2: 14, 3: 30, 4: 30})
        for r, text in enumerate(texts, 1):
            s.cell(r, 1, text.replace("\r", "<CR>").replace("\n", "<LF>"))
            s.cell(r, 2, text, None, 'vertical="top" wrapText="1"')
            s.cell(r, 3, text, None, 'vertical="top"')
            s.cell(r, 4, text, None, 'vertical="top" horizontal="right"')
            if high:
                s.heights[r] = high
    s = book.sheet("Hashes", {1: 30, 2: 1, 3: 1.5, 4: 2, 5: 3, 6: 4, 7: 6, 8: 9})
    long = ("word " * 60)[:254]
    for r, (value, code, align) in enumerate([
        ("#N/A", None, ""), ("#DIV/0!", None, ""), (True, None, ""), (4, "[>5]0;[<3]0", ""), (4, "[>5]0;[<3]0", 'horizontal="left"'),
        (4, "[>5]0;[<3]0", 'horizontal="right" indent="1"'), (long, '"No. "@', 'shrinkToFit="1"'), (long, '"No. "@', 'horizontal="right"'),
        (long, '"No. "@', 'textRotation="90"'), (long, "_-@_-", ""), (long, "_-@_-", 'wrapText="1"'), (1234567.5, "_-0_-", ""),
        (1234567.5, "_-0_-", 'wrapText="1"'), (1234567.5, "_-0_-", 'horizontal="left"'),
    ], 1):
        s.cell(r, 1, "%s %s %s" % (str(value)[:8], code, align.replace('"', "")))
        for c in range(2, 9):
            s.cell(r, c, value, None, align, code)
        s.heights[r] = 30
    book.save(sys.argv[2])


def crowded():
    """More lines than the row has room for, by vertical alignment; and one line that is higher than its row."""
    book = Book("crowded")
    s = book.sheet("Crowded", {c: 9 for c in range(1, 13)})
    r = 0
    for high in (8, 12, 15, 20, 28, 40):
        for size in (11, 24):
            r += 1
            s.heights[r] = high
            c = 0
            for vertical in ("", "center", "top"):
                for lines in (1, 2, 3, 5):
                    c += 1
                    text = "\n".join("Hn%d" % n for n in range(1, lines + 1))
                    s.cell(r, c, text, font(size=size) if size != 11 else None, ('vertical="%s" ' % vertical if vertical else "") + ('wrapText="1"' if lines > 1 else ""))
    book.save(sys.argv[2])


def accounts():
    """How much room an accounting underline asks for below the baseline of its row, and in a row that finds its own height."""
    book = Book("accounts")
    for name, high in (("Stated", 60), ("Fitted", None)):
        s = book.sheet(name, {1: 24, 2: 14, 3: 14, 4: 14, 5: 14})
        r = 0
        for family, size in (("Calibri", 8), ("Calibri", 11), ("Calibri", 16), ("Calibri", 24), ("Arial", 10), ("Arial", 14), ("Times New Roman", 12), ("Verdana", 9), ("Cambria", 11)):
            for kind in ("none", "single", "double", "singleAccounting", "doubleAccounting"):
                r += 1
                s.cell(r, 1, "%s %s %s" % (family, size, kind))
                s.cell(r, 2, 12.5, font(family, size, u=None if kind == "none" else kind))
                s.cell(r, 3, "Hn", font(family, size, u=None if kind == "none" else kind), 'vertical="top"')
                s.cell(r, 4, "Hn\nHn" if high else "Hn", font(family, size, u=None if kind == "none" else kind), 'wrapText="1"')
                if high:
                    s.heights[r] = high
    book.save(sys.argv[2])


def indents():
    """An indent on a page printed smaller: beside a word, a number, lines that wrap, runs, a fill and a text that is shrunk."""
    book = Book("indents")
    for scale in (100, 80, 60):
        s = book.sheet("I%d" % scale, {c: 12 for c in range(1, 13)}, scale, True)
        r = 0
        for face in (font(), font("Arial", 14), font("Calibri", 8)):
            for indent in (0, 1, 2, 4):
                r += 1
                s.heights[r] = 60
                left, right = 'horizontal="left" indent="%d" vertical="top" ' % indent, 'horizontal="right" indent="%d" vertical="top" ' % indent
                s.cell(r, 1, "Hn", face, left)
                s.cell(r, 2, "Hn", face, right)
                s.cell(r, 3, 12, face, right)
                s.cell(r, 4, "one two three four five", face, left + 'wrapText="1"')
                s.cell(r, 5, "one two three four five", face, right + 'wrapText="1"')
                s.cell(r, 6, run("Hn") + run("Hn", b=True), face, left)
                s.cell(r, 7, 12, face, right + 'wrapText="1"')
                s.cell(r, 8, "one two three four five", face, left + 'shrinkToFit="1"')
                s.cell(r, 9, 12.5, face, right, '_-* #,##0.00_-')
                s.cell(r, 10, 12.5, face, left, '_-* #,##0.00_-')
                s.cell(r, 11, 12345678, face, left, "0")
                s.cell(r, 12, "Hn", face, 'horizontal="distributed" indent="%d" vertical="top" ' % indent)
    book.save(sys.argv[2])


def controls():
    """Tabs and line feeds in a cell that does not wrap and in one that does; an accounting underline under hashes and across columns."""
    book = Book("controls")
    s = book.sheet("Controls", {c: 18 for c in range(1, 8)})
    r = 0
    for face in (font(), font("Arial", 14), font("Times New Roman", 12)):
        for text in ("onetwo", "one\ttwo", "\tone", "one\t", "one\t\t\ttwo", "one\ntwo", "one\n\n\ntwo", "\none", "one\n"):
            r += 1
            s.heights[r] = 60
            for c, align in enumerate(('horizontal="left"', 'horizontal="center"', 'horizontal="right"'), 1):
                s.cell(r, c, text, face, align)
                if "\n" not in text:
                    s.cell(r, c + 3, text, face, align + ' wrapText="1"')
            s.cell(r, 7, run(text) + run("x", b=True), face, 'horizontal="right"')
    s = book.sheet("Lines", {1: 20, 2: 4, 3: 9, 4: 9, 5: 9, 6: 4})
    line = font(u="singleAccounting")
    for r, (value, align, code) in enumerate([(12345678, "", "0"), (12345678, 'horizontal="left"', "0"), (12.5, 'horizontal="right" indent="1"', "0.0"),
                                              ("word", 'horizontal="centerContinuous"', None), ("word", 'horizontal="right" indent="1"', None),
                                              ("word", 'horizontal="center" indent="1"', None), (True, "", None), ("a long word", "", None)], 1):
        s.cell(r, 1, "%s %s" % (value, align.replace('"', "")))
        s.cell(r, 2, value, line, align, code)
        s.cell(r, 3, None if "Cont" in align else value, line, align, code)
        s.cell(r, 4, None, line, align, code)
        s.cell(r, 6, value, line, align, code)
        s.heights[r] = 30
    book.save(sys.argv[2])


def scaled():
    """Lines, runs and one line on pages of five sizes; an indent in the middle; hashes in the place of formats with skips."""
    book = Book("scaled")
    for scale in (100, 90, 70, 60, 50, 40):
        s = book.sheet("S%d" % scale, {c: 10 for c in range(1, 13)}, scale, True)
        for r, face in enumerate((font(), font("Arial", 10), font("Verdana", 9), font("Times New Roman", 14)), 1):
            s.heights[r] = 60
            words, both = "one two three four five", run("Hn", None, None) + run("Hn", None, None, b=True)
            s.cell(r, 1, "Hn", face, 'horizontal="left" vertical="top" wrapText="1"')
            s.cell(r, 2, "Hn", face, 'horizontal="right" vertical="top" wrapText="1"')
            s.cell(r, 3, "Hn", face, 'horizontal="center" vertical="center" wrapText="1"')
            s.cell(r, 4, words, face, 'horizontal="left" vertical="bottom" wrapText="1"')
            s.cell(r, 5, both, face, 'horizontal="left" vertical="top"')
            s.cell(r, 6, both, face, 'horizontal="center" vertical="center"')
            s.cell(r, 7, both, face, 'horizontal="right"')
            s.cell(r, 8, "Hn", face, 'horizontal="left" vertical="top"')
            s.cell(r, 9, "Hn", face, 'horizontal="center" vertical="center"')
            s.cell(r, 10, "Hn", face, 'horizontal="right"')
            s.cell(r, 11, "Hn", face, 'horizontal="center" indent="1"')
            s.cell(r, 12, 12, face, 'wrapText="1"')
    s = book.sheet("Skips", {1: 26, 2: 6, 3: 9, 4: 14, 5: 24})
    codes = ['0 "km"', '_(* #,##0.00_)', '"x "#,##0.00', '?0.0?', '_-"x"* #,##0.00_-', '0_-_-0_-', '_-_-0.00', '#,##0.00_);(#,##0.00)', '[$x] #,##0']
    r = 0
    for code in codes:
        for align in ('horizontal="right"', 'horizontal="right" indent="1"'):
            r += 1
            s.cell(r, 1, code)
            for c in range(2, 6):
                s.cell(r, c, 1234567.25, None, align, code)
    book.save(sys.argv[2])


def small():
    """What is cut on a page printed much smaller: rows about as high as the line, columns about as wide as the word."""
    book = Book("small")
    for scale in (100, 60, 40, 25, 15, 10):
        s = book.sheet("L%d" % scale, dict([(c, 9) for c in range(1, 8)] + [(c, 4 + (c - 8) // 2 * 0.4 if c % 2 == 0 else 2) for c in range(8, 28)]), scale)
        r = 0
        for face, line in ((font(), 15), (font("Verdana", 9), 11.5), (font("Arial", 14), 18)):
            for step in range(-8, 9):
                r += 1
                s.heights[r] = line + step * (0.5 if abs(step) < 5 else 1)
                s.cell(r, 1, "Hn%d" % r, face, 'vertical="bottom"')
                s.cell(r, 2, "Hn", face, 'vertical="top"')
                s.cell(r, 3, "Hn", face, 'vertical="center"')
                s.cell(r, 4, "Hn", face, 'vertical="bottom" wrapText="1"')
                s.cell(r, 5, "Hn", face, 'vertical="top" wrapText="1"')
                s.cell(r, 6, 12, face, 'vertical="bottom"')
                for c in range(8, 28, 2):
                    s.cell(r, c, "HHn.n" if r % 2 else "Hnnn", face, ('horizontal="left"', 'horizontal="right"', 'horizontal="center"')[r % 3])
                    s.cell(r, c + 1, "I", face)
    book.save(sys.argv[2])


def fill():
    """Where a long word is cut and a sentence divided, in columns one display pixel apart, by the scale of the page."""
    letters = "Individualsofthe01/01/2011NATIONALITYapplicantREGISTEREDmmWiljt"
    book = Book("fill")
    for scale in (100, 90, 80, 66, 60, 50, 40, 25):
        s = book.sheet("F%d" % scale, dict([(1, 3)] + [(c, (40 + 3 * c) / 13) for c in range(2, 26)]), scale, True)
        r = 0
        for face in (font(), font("Arial", 10), font("Verdana", 9), font("Times New Roman", 12), font(b=True), font(size=8)):
            for start in (0, 11, 26, 37):
                r += 1
                s.heights[r] = 60
                for c in range(2, 26):
                    s.cell(r, c, letters[start:] + letters[:start], face, 'vertical="top" wrapText="1"')
            r += 1
            s.heights[r] = 60
            for c in range(2, 26):
                s.cell(r, c, "it is one of the two to be in an old hat", face, 'vertical="top" wrapText="1"%s' % (' horizontal="left" indent="1"' if c % 2 else ""))
    book.save(sys.argv[2])


def hashes():
    """A number too long for a cell that wraps: how many # stand in it, and on which line, beside an indent and in a low row."""
    book = Book("hashes")
    widths = {c: w for c, w in enumerate([5, 6, 7, 8, 9, 10, 11, 12.3, 13.7, 15, 17, 19, 21, 23], 1)}
    for scale in (100, 74):
        s = book.sheet("H%d" % scale, widths, scale, True)
        r = 0
        for face in (None, font("Arial", 10)):
            for high in (15, 20, 60):
                for align in ("", 'horizontal="left" indent="1"', 'horizontal="right" indent="1"', 'horizontal="right" indent="2"',
                              'horizontal="right" indent="3"', 'horizontal="center"'):
                    for vertical in ("bottom", "top"):
                        if vertical == "top" and high != 60:
                            continue
                        r += 1
                        s.heights[r] = high
                        for c in range(1, 15):
                            s.cell(r, c, 46276, face, align + ' vertical="%s" wrapText="1"' % vertical, r'mmmm\ d\,\ yyyy\ mmmm\ yyyy')
    book.save(sys.argv[2])


def repeat():
    """How often a text stands in a cell whose alignment repeats it, and where."""
    book = Book("repeat")
    widths = {c: w for c, w in enumerate([2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12.3, 13.7, 15, 18.5], 1)}
    for scale in (100, 74, 50):
        s = book.sheet("P%d" % scale, widths, scale, True)
        r = 0
        for face in (None, font("Arial", 10), font(size=16), font("Verdana", 9)):
            for text in ("-", "=", "x", "ab", "m", "one ", "0123", "i"):
                r += 1
                s.heights[r] = 24
                for c in range(1, 15):
                    s.cell(r, c, text, face, 'horizontal="fill"')
    book.save(sys.argv[2])


GROUPS = {"repeat": repeat, "hashes": hashes, "fill": fill, "small": small, "scaled": scaled, "indents": indents, "controls": controls, "crowded": crowded, "accounts": accounts, "returns": returns, "narrow": narrow, "breaks": breaks, "width": width, "rows": rows, "money": money, "inset": inset, "bottom": bottom, "mixed": mixed, "runs": runs, "text-format": text_format, "signs": signs, "over": over}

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
        if (Test-Path -LiteralPath $pdf) { continue }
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


def cells(page):
    """The grey rectangles of a page and the characters that begin in each, by row."""
    boxes = []
    for drawing in page.get_drawings():
        fill = drawing.get("fill")
        if fill and all(abs(a - fill[0]) < 0.01 for a in fill) and 0.8 < fill[0] < 0.92:
            boxes += [item[1] for item in drawing["items"] if item[0] == "re"]
    boxes = sorted({(round(b.y0, 2), round(b.x0, 2), round(b.y1, 2), round(b.x1, 2)) for b in boxes})
    characters = [(c["origin"][0], c["origin"][1], c["c"], span["font"], span["size"], span["color"], span["flags"])
                  for block in page.get_text("rawdict")["blocks"] if block["type"] == 0
                  for line in block["lines"] for span in line["spans"] for c in span["chars"]]
    rows = {}
    for c in characters:
        rows.setdefault(int(c[1] // 20), []).append(c)
    for box in boxes:
        y0, x0, y1, x1 = box
        near = [c for row in range(int((y0 - 1) // 20), int((y1 + 6) // 20) + 1) for c in rows.get(row, ())]
        yield box, [c for c in near if x0 - 0.5 <= c[0] < x1 and y0 - 1 <= c[1] <= y1 + 6]


def read(directory, group, path=None):
    import pymupdf
    faces = {}

    def advance(name, size, character):
        key = name.split("+")[-1]
        if key not in faces:
            files = {"Calibri": "calibri", "ArialMT": "arial", "TimesNewRomanPSMT": "times", "Cambria": "cambria.ttc", "Georgia": "georgia",
                     "Verdana": "verdana", "CourierNewPSMT": "cour", "SegoeUI": "segoeui", "Tahoma": "tahoma"}
            file = files.get(key)
            full = os.path.join(os.environ.get("WINDIR", ""), "Fonts", file if file and "." in file else "%s.ttf" % file)
            faces[key] = pymupdf.Font(fontfile=full) if file and os.path.isfile(full) else None
        return faces[key].glyph_advance(ord(character)) * size if faces[key] else 0.0

    document = pymupdf.open(path or os.path.join(directory, group + ".pdf"))
    for page in document:
        title = page.get_text("words")[0][4]
        scale = 0.6 if title.endswith("60") or title in ("Numbers", "Long", "Scaled") else 1.0
        px = 0.12
        for (y0, x0, y1, x1), inside in cells(page):
            lines = {}
            for c in inside:
                lines.setdefault(round(c[1], 1), []).append(c)
            said = []
            for baseline in sorted(lines):
                row = sorted(lines[baseline])
                last = row[-1]
                end = last[0] + advance(last[3], last[4], last[2])
                said.append("%r %s %.1f L%.1f R%.1f y%.1f b%.1f" % (
                    "".join(c[2] for c in row)[:40], last[3].split("+")[-1], last[4], (row[0][0] - x0) / px, (x1 - end) / px,
                    (baseline - y0) / px, (y1 - baseline) / px))
            print(page.number + 1, title, "%.1f %.1f %.1fx%.1f" % (x0, y0, (x1 - x0) / px, (y1 - y0) / px), " | ".join(said))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    if sys.argv[1] == "author":
        for group in sys.argv[3:] or GROUPS:
            GROUPS[group]()
    elif sys.argv[1] == "export":
        sys.exit(export(sys.argv[2]))
    else:
        read(*sys.argv[2:])
