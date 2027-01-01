"""FS-01 section 6.9: what a table's style does to its cells, on Excel's page and in its object model.

    python fs01-table-paint.py author <dir>          # the workbooks, one for each subject
    python fs01-table-paint.py ask <dir> [name ...]  # Excel's PDF of each, and <name>.cells.json: what every cell shows
    python fs01-table-paint.py read <dir> <name> [sheet ...]    # both, in the names of the parts
    python fs01-table-paint.py fixture <dir> <STY>   # what was asked in <dir>, as the workbooks <STY>/table-style-...

Every part of a style states colours nobody else has, so a colour on the page names the part and the property that
gave it. `ask` takes no turn at the computer's Excel by itself. Standard library to author, PyMuPDF to read.
Dev-time tooling: no gate depends on it.
"""

import json
import os
import subprocess
import sys
import zipfile
from xml.sax.saxutils import escape

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
OPC = "http://schemas.openxmlformats.org/package/2006/"
KIND = "application/vnd.openxmlformats-officedocument.spreadsheetml."
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
SIDES = ("left", "right", "top", "bottom", "vertical", "horizontal")
STRIPES = ("firstRowStripe", "secondRowStripe", "firstColumnStripe", "secondColumnStripe")
PARTS = ("wholeTable", "headerRow", "totalRow", "firstColumn", "lastColumn") + STRIPES + (
    "firstHeaderCell", "lastHeaderCell", "firstTotalCell", "lastTotalCell")
SLOTS = dict(dk1="000000", lt1="FFFFFF", dk2="44546A", lt2="E7E6E6", accent1="4472C4", accent2="ED7D31", accent3="A5A5A5",
             accent4="FFC000", accent5="5B9BD5", accent6="70AD47", hlink="0563C1", folHlink="954F72")
THEME = HEAD + (
    '<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Probe"><a:themeElements><a:clrScheme name="Probe">%s'
    '</a:clrScheme><a:fontScheme name="Probe">%s</a:fontScheme><a:fmtScheme name="Probe"><a:fillStyleLst>%s</a:fillStyleLst><a:lnStyleLst>'
    '%s</a:lnStyleLst><a:effectStyleLst>%s</a:effectStyleLst><a:bgFillStyleLst>%s</a:bgFillStyleLst></a:fmtScheme></a:themeElements>'
    '</a:theme>') % (
        "".join('<a:%s><a:srgbClr val="%s"/></a:%s>' % (k, v, k) for k, v in SLOTS.items()),
        "".join('<a:%s><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:%s>' % (k, k) for k in ("majorFont", "minorFont")),
        '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>' * 3,
        '<a:ln w="6350"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>' * 3,
        "<a:effectStyle><a:effectLst/></a:effectStyle>" * 3, '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>' * 3)

FIXTURES = ("parts", "own", "lines", "built-in", "normal", "filled", "first-font", "no-theme")

books = []


def column(n):  # 28 is AB
    s = ""
    while n:
        n, r = divmod(n - 1, 26)
        s = chr(65 + r) + s
    return s


def at(r, c):
    return column(c) + str(r)


class Book:
    """One workbook: its sheets, and the records of its styles."""

    def __init__(self, name, font='<sz val="11"/><color theme="1"/><name val="Calibri"/><family val="2"/>', theme=True):
        self.name, self.sheets, self.names, self.styles, self.dxfs, self.theme = name, [], {}, [], [], theme
        self.plain = font
        self.fonts, self.borders = [font], ["<left/><right/><top/><bottom/><diagonal/>"]
        self.fills = ['<patternFill patternType="none"/>', '<patternFill patternType="gray125"/>']
        self.parents = ['<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>']
        self.formats, self.tables = ['<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>'], 0
        books.append(self)

    def colour(self, name):
        """The colour of a name, never a grey, a black or a white."""
        if name not in self.names:
            n = len(self.names)
            self.names[name] = (255 - n % 16 * 8, n // 16 % 32 * 8, n // 512 * 8 + 4)
        return "FF%02X%02X%02X" % self.names[name]

    @staticmethod
    def index(records, xml):
        if xml not in records:
            records.append(xml)
        return records.index(xml)

    @staticmethod
    def new(records, xml):
        """A record of its own, also where the same is there already."""
        records.append(xml)
        return len(records) - 1

    def font(self, xml):
        return self.index(self.fonts, xml)

    def fill(self, xml):
        return self.index(self.fills, xml)

    def border(self, name, **sides):
        return self.index(self.borders, "".join(
            self.line(tag, sides[tag], name) if tag in sides else "<%s/>" % tag for tag in SIDES[:4]) + "<diagonal/>")

    def line(self, tag, style, name):
        if style is None:
            return "<%s/>" % tag
        style, _, colour = style.partition(" ")
        return '<%s style="%s"><color rgb="%s"/></%s>' % (tag, style, colour or self.colour("%s %s" % (name, tag)), tag)

    def format(self, font=0, fill=0, border=0, parent=0, more="", inner=""):
        return self.index(self.formats, '<xf numFmtId="0" fontId="%d" fillId="%d" borderId="%d" xfId="%d"%s%s' % (
            font, fill, border, parent, " " + more if more else "", ">%s</xf>" % inner if inner else "/>"))

    def dxf(self, xml):
        self.dxfs.append("<dxf>%s</dxf>" % xml)
        return len(self.dxfs) - 1

    def style(self, name, **parts):
        """A table style: for each part a dict of `text`, `fill`, `font` (more of the font), `size` and the sides."""
        elements = []
        for part in PARTS:
            if part not in parts:
                continue
            says = dict(parts[part])
            who = "%s %s" % (name, part)
            xml = ""
            if says.get("text") or says.get("font"):
                text = says.get("text")
                xml += "<font>%s%s</font>" % (says.get("font", ""), "" if not text else '<color rgb="%s"/>' % (
                    self.colour(who + " text") if text is True else text))
            if says.get("fill"):
                fill = says["fill"]
                xml += "<fill>%s</fill>" % (fill if isinstance(fill, str) else
                    '<patternFill patternType="solid"><fgColor rgb="%s"/><bgColor rgb="%s"/></patternFill>' % (
                        (self.colour(who + " fill"),) * 2))
            lines = "".join(self.line(tag, says[tag], who) for tag in SIDES if tag in says)
            if lines:
                xml += "<border>%s</border>" % lines
            elements.append('<tableStyleElement type="%s"%s dxfId="%d"/>' % (
                part, ' size="%d"' % says["size"] if "size" in says else "", self.dxf(xml)))
        self.styles.append('<tableStyle name="%s" pivot="0" count="%d">%s</tableStyle>' % (
            escape(name), len(elements), "".join(elements)))
        return name

    def write(self, directory, file=None):
        os.makedirs(directory, exist_ok=True)
        parts = {}
        sheets, tables = "", 0
        for n, s in enumerate(self.sheets, 1):
            parts["xl/worksheets/sheet%d.xml" % n] = s.xml()
            if s.tables:
                rels = ""
                for k, table in enumerate(s.tables, 1):
                    tables += 1
                    parts["xl/tables/table%d.xml" % tables] = table % {"id": tables}
                    rels += '<Relationship Id="rId%d" Type="%s/table" Target="../tables/table%d.xml"/>' % (k, OFFICE, tables)
                parts["xl/worksheets/_rels/sheet%d.xml.rels" % n] = '%s<Relationships xmlns="%srelationships">%s</Relationships>' % (
                    HEAD, OPC, rels)
            sheets += '<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (escape(s.name), n, n)
        count = len(self.sheets)
        if self.theme:
            parts["xl/theme/theme1.xml"] = THEME
        parts["xl/styles.xml"] = (
            '%s<styleSheet xmlns="%s"><fonts count="%d">%s</fonts><fills count="%d">%s</fills><borders count="%d">%s</borders>'
            '<cellStyleXfs count="%d">%s</cellStyleXfs><cellXfs count="%d">%s</cellXfs><cellStyles count="%d">%s</cellStyles>'
            '<dxfs count="%d">%s</dxfs><tableStyles count="%d" defaultTableStyle="TableStyleMedium2" '
            'defaultPivotStyle="PivotStyleLight16">%s</tableStyles></styleSheet>') % (
            HEAD, MAIN, len(self.fonts), "".join("<font>%s</font>" % f for f in self.fonts),
            len(self.fills), "".join("<fill>%s</fill>" % f for f in self.fills),
            len(self.borders), "".join("<border>%s</border>" % b for b in self.borders),
            len(self.parents), "".join(self.parents), len(self.formats), "".join(self.formats), len(self.parents),
            '<cellStyle name="Normal" xfId="0" builtinId="0"/>' + "".join(
                '<cellStyle name="Own %d" xfId="%d"/>' % (n, n) for n in range(1, len(self.parents))),
            len(self.dxfs), "".join(self.dxfs), len(self.styles), "".join(self.styles))
        parts["[Content_Types].xml"] = (
            '%s<Types xmlns="%scontent-types"><Default Extension="rels" ContentType='
            '"application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>'
            '<Override PartName="/xl/workbook.xml" ContentType="%ssheet.main+xml"/>'
            '%s<Override PartName="/xl/styles.xml" ContentType="%sstyles+xml"/>%s%s</Types>') % (
            HEAD, OPC, KIND, '<Override PartName="/xl/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.'
                             'theme+xml"/>' if self.theme else "", KIND,
            "".join('<Override PartName="/xl/worksheets/sheet%d.xml" ContentType="%sworksheet+xml"/>' % (n + 1, KIND)
                    for n in range(count)),
            "".join('<Override PartName="/xl/tables/table%d.xml" ContentType="%stable+xml"/>' % (n + 1, KIND)
                    for n in range(tables)))
        parts["_rels/.rels"] = ('%s<Relationships xmlns="%srelationships"><Relationship Id="rId1" Type="%s/officeDocument" '
                                'Target="xl/workbook.xml"/></Relationships>') % (HEAD, OPC, OFFICE)
        names = "".join('<definedName name="_xlnm.%s" localSheetId="%d">%s</definedName>' % (name, n, escape(reference))
                        for n, s in enumerate(self.sheets) for name, reference in s.defined)
        parts["xl/workbook.xml"] = '%s<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets>%s</workbook>' % (
            HEAD, MAIN, OFFICE, sheets, "<definedNames>%s</definedNames>" % names if names else "")
        parts["xl/_rels/workbook.xml.rels"] = '%s<Relationships xmlns="%srelationships">%s%s</Relationships>' % (
            HEAD, OPC, "".join('<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>' % (
                n + 1, OFFICE, n + 1) for n in range(count)),
            '<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/>%s' % (
                count + 1, OFFICE, '<Relationship Id="rId%d" Type="%s/theme" Target="theme/theme1.xml"/>' % (count + 2, OFFICE)
                if self.theme else ""))
        # Stored: what a zip library packs smaller today it packs otherwise tomorrow, and a fixture's bytes have to stay.
        with zipfile.ZipFile(os.path.join(directory, file or self.name + ".xlsx"), "w", zipfile.ZIP_STORED) as target:
            for name, text in parts.items():
                target.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), text)
        if file is None:
            with open(os.path.join(directory, self.name + ".colours.txt"), "w", encoding="utf-8") as target:
                target.writelines("%02X%02X%02X\t%s\n" % (rgb + (name,)) for name, rgb in self.names.items())


class Sheet:
    def __init__(self, book, name, widths=None, heights=None, grid=False, scale=100, cols=""):
        self.book, self.name, self.widths, self.heights, self.grid, self.scale = book, name, widths or {}, heights or {}, grid, scale
        self.cells, self.tables, self.hidden_rows, self.hidden_columns, self.merges = {}, [], (), (), []
        self.rules, self.row_breaks, self.column_breaks, self.defined, self.wide = [], (), (), [], True
        self.row_format, self.cols = {}, cols
        book.sheets.append(self)

    def put(self, r, c, value=None, style=None):
        self.cells[r, c] = (value, style)

    def table(self, name, r, c, height, width, style, flags="frc", header=1, total=0, fill=True, words=None, more="",
              columns="", filter_="", info=True):
        """A table whose upper left cell is (r, c). `flags`: f first column, l last, r and c the stripes."""
        reference = "%s:%s" % (at(r, c), at(r + height - 1, c + width - 1))
        heads = [(words or {}).get(k, "%s%d" % (name[:3], k + 1)) for k in range(width)]
        for i in range(height):
            for j in range(width):
                if header and i == 0:
                    self.cells.setdefault((r, c + j), (heads[j], None))
                elif total and i == height - 1:
                    self.cells.setdefault((r + i, c + j), ("Sum %d" % j, None))
                elif fill:
                    self.cells.setdefault((r + i, c + j), (i * 10 + j, None))
        said = "" if not info else '<tableStyleInfo%s showFirstColumn="%d" showLastColumn="%d" showRowStripes="%d" showColumnStripes="%d"/>' % (
            ' name="%s"' % escape(style) if style else "", "f" in flags, "l" in flags, "r" in flags, "c" in flags)
        self.tables.append(
            '%s<table xmlns="%s" id="%%(id)d" name="%s" displayName="%s" ref="%s"%s%s%s>%s<tableColumns count="%d">%s</tableColumns>%s</table>' % (
                HEAD, MAIN, name, name, reference, "" if header else ' headerRowCount="0"',
                ' totalsRowCount="1"' if total else ' totalsRowShown="0"', " " + more if more else "",
                '<autoFilter ref="%s:%s"%s' % (at(r, c), at(r + height - 1 - total, c + width - 1),
                                               ">%s</autoFilter>" % filter_ if filter_ else "/>") if header else "",
                width, "".join('<tableColumn id="%d" name="%s"%s%s/>' % (
                    k + 1, escape(h), ' totalsRowLabel="Sum %d"' % k if total else "", " " + columns if columns else "")
                               for k, h in enumerate(heads)), said))
        return reference

    def rule(self, reference, dxf):
        """A conditional format that every cell meets: none of them holds -1."""
        self.rules.append((reference, dxf))

    def xml(self):
        rows = {}
        for (r, c), stated in self.cells.items():
            rows.setdefault(r, {})[c] = stated
        for r in set(self.heights) | set(self.hidden_rows) | set(self.row_format):
            rows.setdefault(r, {})
        x = [HEAD, '<worksheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews>' % (MAIN, OFFICE),
             '<sheetFormatPr defaultRowHeight="15"/>']
        columns = set(self.widths) | set(self.hidden_columns)
        if self.cols or columns:
            x.append("<cols>%s</cols>" % (self.cols or "".join('<col min="%d" max="%d" width="%s" customWidth="1"%s/>' % (
                c, c, self.widths.get(c, 9.140625), ' hidden="1"' if c in self.hidden_columns else "") for c in sorted(columns))))
        x.append("<sheetData>")
        for r in sorted(rows):
            x.append('<row r="%d"%s%s%s>' % (r, ' ht="%s" customHeight="1"' % self.heights[r] if r in self.heights else "",
                                             ' hidden="1"' if r in self.hidden_rows else "",
                                             ' s="%d" customFormat="1"' % self.row_format[r] if r in self.row_format else ""))
            for c in sorted(rows[r]):
                value, style = rows[r][c]
                x.append('<c r="%s"%s%s' % (at(r, c), "" if style is None else ' s="%d"' % style,
                         "/>" if value is None else "><v>%s</v></c>" % value if isinstance(value, (int, float)) else
                         ' t="inlineStr"><is>%s</is></c>' % (value if value.startswith("<") else "<t>%s</t>" % escape(value))))
            x.append("</row>")
        x.append("</sheetData>")
        if self.merges:
            x.append('<mergeCells count="%d">%s</mergeCells>' % (
                len(self.merges), "".join('<mergeCell ref="%s"/>' % m for m in self.merges)))
        for n, (reference, dxf) in enumerate(self.rules, 1):
            x.append('<conditionalFormatting sqref="%s"><cfRule type="cellIs" operator="notEqual" dxfId="%d" priority="%d">'
                     '<formula>-1</formula></cfRule></conditionalFormatting>' % (reference, dxf, n))
        if self.grid:
            x.append('<printOptions gridLines="1"/>')
        x.append('<pageMargins left="0.5" right="0.5" top="0.8" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="1" '
                 'scale="%d" orientation="%s"/><headerFooter><oddHeader>&amp;L&amp;A</oddHeader></headerFooter>' % (
                     self.scale, "landscape" if self.wide else "portrait"))
        for tag, breaks, last in (("rowBreaks", self.row_breaks, 16383), ("colBreaks", self.column_breaks, 1048575)):
            if breaks:
                x.append('<%s count="%d" manualBreakCount="%d">%s</%s>' % (tag, len(breaks), len(breaks), "".join(
                    '<brk id="%d" max="%d" man="1"/>' % (b, last) for b in breaks), tag))
        if self.tables:
            x.append('<tableParts count="%d">%s</tableParts>' % (len(self.tables), "".join(
                '<tablePart r:id="rId%d"/>' % (n + 1) for n in range(len(self.tables)))))
        return "".join(x) + "</worksheet>"


FLAGS = ("flrc", "rc", "fl", "", "c", "r", "f", "l")


def parts_book():
    """Which part wins where several cover a cell: fills and texts, then what each says of bold and italic alone."""
    b = Book("parts")
    b.style("All", **{p: dict(fill=True, text=True) for p in PARTS})
    s = Sheet(b, "All", scale=60)
    for n, flags in enumerate(FLAGS):
        s.table("All_%d" % n, 2 + n % 4 * 9, 1 + n // 4 * 8, 8, 6, "All", flags, total=1)
    # The body's parts one against the other, and the heading's without the switches of their columns.
    b.style("Body", wholeTable=dict(fill=True), firstColumn=dict(text=True), lastColumn=dict(font="<b/>"),
            firstRowStripe=dict(text=True), firstColumnStripe=dict(fill=True, text=True), secondRowStripe=dict(font="<i/>"),
            headerRow=dict(font='<b val="0"/>'), totalRow=dict(font="<u/>"), firstTotalCell=dict(font="<strike/>"))
    s = Sheet(b, "Body", scale=60)
    for n, flags in enumerate(FLAGS):
        s.table("Bod_%d" % n, 2 + n % 4 * 9, 1 + n // 4 * 8, 8, 6, "Body", flags, total=1)
    # Small tables: every part on one cell.
    s = Sheet(b, "Small", scale=60)
    s.table("One", 2, 1, 2, 1, "All", "flrc")
    s.table("Two", 2, 3, 3, 1, "All", "flrc", total=1)
    s.table("Bare", 2, 5, 1, 2, "All", "flrc", header=0)
    s.table("Tot", 2, 8, 2, 2, "All", "flrc", header=0, total=1)
    s.table("Wide", 6, 1, 3, 3, "All", "flrc", header=0)


    stripes(b)
    names(b)


def stripes(b):
    """How stripes are counted: their sizes, rows and columns that are hidden, a table without a heading."""
    b.style("Sizes", wholeTable=dict(fill=True), firstRowStripe=dict(fill=True, size=2), secondRowStripe=dict(fill=True, size=3))
    b.style("Columns", firstColumnStripe=dict(fill=True, size=2), secondColumnStripe=dict(fill=True, size=1),
            firstColumn=dict(text=True), lastColumn=dict(text=True))
    b.style("Ones", firstRowStripe=dict(fill=True), secondRowStripe=dict(fill=True),
            firstColumnStripe=dict(text=True), secondColumnStripe=dict(text=True))
    b.style("OnlySecond", secondRowStripe=dict(fill=True, size=2), secondColumnStripe=dict(text=True, size=2))
    s = Sheet(b, "Sizes", scale=60)
    s.table("Siz", 2, 1, 14, 3, "Sizes", "r", total=1)
    s.table("Col", 2, 5, 6, 8, "Columns", "c")
    s.table("Cof", 9, 5, 6, 8, "Columns", "flc")
    s.table("NoH", 2, 14, 7, 3, "Sizes", "r", header=0)
    s.table("Snd", 10, 14, 9, 7, "OnlySecond", "rc")
    s = Sheet(b, "HiddenRows", scale=60)
    s.hidden_rows = (4, 5, 8)
    s.table("Hid", 2, 1, 12, 3, "Ones", "rc")
    s.table("Hiz", 2, 5, 12, 3, "Sizes", "rc")
    s = Sheet(b, "Filtered", scale=60)
    s.hidden_rows = (4, 5, 8)
    s.table("Fil", 2, 1, 12, 3, "Ones", "rc", filter_='<filterColumn colId="0"><filters>%s</filters></filterColumn>' % "".join(
        '<filter val="%d"/>' % (10 * i) for i in range(1, 12) if i + 2 not in s.hidden_rows))
    s = Sheet(b, "HiddenColumns", scale=60)
    s.hidden_columns = (2, 4, 5)
    s.table("Hic", 2, 1, 5, 9, "Ones", "rc")
    s = Sheet(b, "HiddenHead", scale=60)
    s.hidden_rows, s.hidden_columns = (2,), (1,)
    s.table("Hih", 2, 1, 5, 4, "Ones", "frc")
    s = Sheet(b, "Pages", scale=60)
    s.defined = [("Print_Titles", "Pages!$A:$A,Pages!$2:$2")]
    s.row_breaks, s.column_breaks = (7,), (3,)
    s.table("Pag", 2, 1, 14, 6, "Sizes", "r")


def own_book():
    """What a cell's own format takes from the style, property by property."""
    b = Book("own")
    loud = dict(text=True, fill=True, font="<b/><i/><u/><strike/>")
    b.style("Loud", wholeTable=dict(loud))
    b.style("Quiet", wholeTable=dict(fill=True, font='<b val="0"/><i val="0"/><u val="none"/><strike val="0"/>'))
    face = '<name val="Calibri"/><family val="2"/>'
    size, theme = '<sz val="11"/>', '<color theme="1"/>'
    fonts = {"plain": 0, "no colour": size + face, "auto": size + '<color auto="1"/>' + face,
             "indexed": size + '<color indexed="64"/>' + face, "black": size + '<color rgb="FF000000"/>' + face,
             "green": size + '<color rgb="FF00B050"/>' + face, "theme 0": size + '<color theme="0"/>' + face,
             "theme 1 tint": size + '<color theme="1" tint="0.35"/>' + face,
             "bold": "<b/>" + size + theme + face, "bold green": "<b/>" + size + '<color rgb="FF00B050"/>' + face,
             "italic": "<i/>" + size + theme + face, "underline": "<u/>" + size + theme + face,
             "strike": "<strike/>" + size + theme + face, "size": '<sz val="14"/>' + theme + face,
             "face": size + theme + '<name val="Arial"/><family val="2"/>'}
    fonts = {k: v if v == 0 else b.font(v) for k, v in fonts.items()}
    b.parents.append('<xf numFmtId="0" fontId="%d" fillId="%d" borderId="0" applyFont="1" applyFill="1"/>' % (
        fonts["bold green"], b.fill('<patternFill patternType="solid"><fgColor rgb="FF00B0F0"/></patternFill>')))
    b.parents.append('<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>')
    fills = {"none": 0, "white": '<fgColor rgb="FFFFFFFF"/>', "theme 0": '<fgColor theme="0"/>',
             "blue": '<fgColor rgb="FF00B0F0"/>', "indexed 65": '<fgColor indexed="65"/>'}
    fills = {k: v if isinstance(v, int) else b.fill('<patternFill patternType="solid">%s</patternFill>' % v) for k, v in fills.items()}
    cases = [("%s" % k, dict(font=v)) for k, v in fonts.items()]
    cases += [("%s on" % k, dict(font=fonts[k], more='applyFont="1"')) for k in ("plain", "no colour", "black", "bold")]
    cases += [("%s off" % k, dict(font=fonts[k], more='applyFont="0"')) for k in ("green", "bold")]
    cases += [("fill %s" % k, dict(fill=v)) for k, v in fills.items()]
    cases += [("fill none on", dict(more='applyFill="1"')), ("fill blue off", dict(fill=fills["blue"], more='applyFill="0"'))]
    cases += [("child", dict(parent=1)), ("child on", dict(parent=1, more='applyFont="1" applyFill="1"')),
              ("child green", dict(parent=1, font=fonts["bold green"], fill=fills["blue"])),
              ("child off", dict(parent=1, font=fonts["bold green"], fill=fills["blue"], more='applyFont="0" applyFill="0"')),
              ("quiet child", dict(parent=2)), ("quiet child bold", dict(parent=2, font=fonts["bold"]))]
    for style in ("Loud", "Quiet"):
        s = Sheet(b, style, widths={1: 24}, scale=60)
        s.wide = False
        for r, (name, says) in enumerate(cases, 3):
            s.put(r, 1, name)
            s.put(r, 2, "Text %d" % r, b.format(**says))
            s.put(r, 3, None, b.format(**says))
        s.table(style, 2, 2, len(cases) + 1, 2, style, "")

    # Text of several runs: what a run leaves out is the cell's, and what is the cell's is the table's.
    s = Sheet(b, "Runs", widths={1: 24, 2: 40}, scale=60)
    face = face.replace("name", "rFont")
    own = '<r><rPr>%s<color rgb="FF00B050"/>%s</rPr><t>green </t></r>' % (size, face)
    runs = ["<r><t>bare </t></r>" + own, "<r><rPr>%s%s</rPr><t>theme </t></r>" % (theme, size) + own,
            "<r><rPr><b/>%s%s%s</rPr><t>bold </t></r>" % (size, theme, face) + own, own + "<r><t>bare</t></r>",
            own + "<r><rPr>%s%s</rPr><t>no colour</t></r>" % (size, face),
            '<r><rPr>%s<color rgb="FF000000"/>%s</rPr><t>black </t></r>' % (size, face) + own,
            own + "<r><rPr><i/>%s%s</rPr><t>italic alone</t></r>" % (size, face)]
    for r, text in enumerate(runs, 3):
        s.put(r, 2, text)
    s.table("Runs", 2, 2, 8, 2, "Loud", "")

    # The number format's colour, a rule over the style, a row's and a column's own format.
    s = Sheet(b, "Over", scale=60)
    s.put(3, 2, -5, b.index(b.formats, '<xf numFmtId="40" fontId="0" fillId="0" borderId="0" xfId="0"/>'))
    s.row_format[4] = b.format(fill=fills["blue"], font=fonts["green"])
    s.table("Over", 2, 1, 7, 3, "Loud", "", fill=False)
    for r in (3, 4, 5, 6):
        s.put(r, 1, r, 0)
    s.rule("A5:B5", b.dxf('<font><b val="0"/><color rgb="FF0000FF"/></font>'))
    s.rule("A6:B6", b.dxf('<fill><patternFill><bgColor rgb="FF92D050"/></patternFill></fill>'))
    s.rule("B7:B7", b.dxf('<fill><patternFill patternType="none"/></fill>'))
    looks(b)
    odd(b)

    # A number format that states a colour: which cells then keep their own from the style.
    records = {"first font": dict(), "once more": dict(font=b.new(b.fonts, b.fonts[0])), "its parent's": dict(parent=2), "bold": dict(font=fonts["bold"]),
               "size": dict(font=fonts["size"]), "green": dict(font=fonts["green"]), "fill": dict(fill=fills["blue"])}
    coloured(b, records)


def coloured(b, records):
    """Each of the records with a format that states no colour and with two that do, for a number and for a text."""
    s = Sheet(b, "Coloured", widths={1: 24}, scale=60)
    for r, (name, says) in enumerate(records.items(), 3):
        s.put(r, 1, name, 0)
        for c, (code, value) in enumerate(((3, 250), (38, 250), (38, -250), (38, "word")), 2):
            s.put(r, c, value, b.index(b.formats, b.formats[b.format(**says)].replace('numFmtId="0"', 'numFmtId="%d"' % code)))
    s.table("Coloured", 2, 2, len(records) + 1, 4, "Loud", "", fill=False)


def normal_book():
    """The first font, the Normal style and the parent of a cell's format name three fonts: which one is `no format`?"""
    face = '<name val="Calibri"/><family val="2"/>'
    b = Book("normal", '<sz val="11"/><color theme="1"/>' + face)
    red = b.font('<sz val="11"/><color rgb="FFC00000"/>' + face)
    green = b.font('<i/><sz val="11"/><color rgb="FF00B050"/>' + face)
    b.parents[0] = '<xf numFmtId="0" fontId="%d" fillId="0" borderId="0"/>' % red
    b.parents.append('<xf numFmtId="0" fontId="%d" fillId="0" borderId="0"/>' % green)
    b.parents.append('<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>')
    b.formats[0] = '<xf numFmtId="0" fontId="%d" fillId="0" borderId="0" xfId="0"/>' % red
    b.style("Loud", wholeTable=dict(text=True, font="<u/>"), headerRow=dict(text=True, font="<b/><i/><u/>"))
    s = Sheet(b, "Normal", widths={1: 24}, scale=60)
    n = 3
    for parent in (0, 1):
        for name, font in (("first", 0), ("normal", red), ("other", green)):
            s.put(n, 1, "%s of %d" % (name, parent), b.formats.index(b.formats[0]))
            s.put(n, 2, "Text", b.format(font=font, parent=parent))
            n += 1
    s.table("Normal", 2, 2, n - 2, 1, "Loud", "")

    # The records of the Normal style once more, each under a number of its own.
    b.style("Whole", wholeTable=dict(text=True, fill=True, top="thick", bottom="thick", left="thick", right="thick", horizontal="thick"))
    font, fill, line = b.new(b.fonts, b.fonts[red]), b.new(b.fills, b.fills[0]), b.new(b.borders, b.borders[0])
    s = Sheet(b, "Again", widths={1: 24}, scale=60)
    cases = [("format 0", 0), ("format", b.new(b.formats, b.formats[0]))] + [(name, b.format(*records)) for name, records in (
        ("font", (font, 0, 0)), ("fill", (red, fill, 0)), ("lines", (red, 0, line)), ("all", (font, fill, line)), ("first font", (0, 0, line)),
        ("first font of its own", (0, 0, 0, 2)))]
    for n, (name, style) in enumerate(cases, 3):
        s.put(n, 1, name)
        s.put(n, 2, "Text", style)
    s.table("Again", 2, 2, len(cases) + 1, 1, "Whole", "", fill=False)
    coloured(b, {"first font": dict(), "Normal's": dict(font=red), "first of its own": dict(parent=2)})


def filled_book():
    """A Normal style that itself has a fill and lines: which cells of a table count as without a format of their own?"""
    b = Book("filled")
    solid = '<patternFill patternType="solid"><fgColor %s/><bgColor indexed="64"/></patternFill>'
    line = '<left/><right style="thin"><color %s/></right><top/><bottom style="thin"><color %s/></bottom><diagonal/>'
    # The Normal style's in colours of the theme, the same colours as numbers, and the very same records once more.
    fourth, second = 'rgb="FF%s"' % SLOTS["accent4"], 'rgb="FF%s"' % SLOTS["accent2"]
    normal, number, again, other = (b.new(b.fills, solid % c) for c in ('theme="7"', fourth, 'theme="7"', 'rgb="FF00B0F0"'))
    lined, numbers, twice, own = (b.new(b.borders, line % (c, c)) for c in ('theme="5"', second, 'theme="5"', 'rgb="FF7030A0"'))
    b.parents[0] = '<xf numFmtId="0" fontId="0" fillId="%d" borderId="%d"/>' % (normal, lined)
    b.formats[0] = '<xf numFmtId="0" fontId="0" fillId="%d" borderId="%d" xfId="0"/>' % (normal, lined)
    b.parents.append('<xf numFmtId="0" fontId="0" fillId="%d" borderId="%d"/>' % (other, own))
    b.style("Loud", wholeTable=dict(fill=True, horizontal="thick", vertical="thick"), headerRow=dict(fill=True))
    b.style("Heading", headerRow=dict(fill=True))
    cases = [("%s of %d" % (name, parent), b.format(fill=fill, border=line, parent=parent)) for parent in (0, 1)
             for name, fill, line in (("normal", normal, lined), ("none", 0, 0), ("other", other, own), ("fill as rgb", number, lined),
                                      ("lines as rgb", normal, numbers), ("again", again, twice))]
    s = Sheet(b, "Filled", widths={1: 24}, scale=60)
    for n, (name, style) in enumerate(cases, 3):
        s.put(n, 1, name)
        for column in (2, 5):
            s.put(n, column, "Text", style)
    s.table("Loud", 2, 2, len(cases) + 2, 2, "Loud", "", fill=False)
    s.table("Heading", 2, 5, len(cases) + 2, 2, "Heading", "", fill=False)


def first_font_book():
    """The first font of the file states no colour: which cells and runs without one of their own does the style colour?"""
    size, face = '<sz val="11"/>', '<name val="Calibri"/><family val="2"/>'
    b = Book("first-font", size + face)
    b.style("White", wholeTable=dict(text=True), headerRow=dict(text="FFFFFFFF", fill=True))
    colours = {"none": "", "auto": '<color auto="1"/>', "at 8": '<color indexed="8"/>', "at 64": '<color indexed="64"/>',
               "black": '<color rgb="FF000000"/>', "theme": '<color theme="1"/>', "red": '<color rgb="FFC00000"/>'}
    s = Sheet(b, "First", widths={n: 18 for n in range(1, 9)}, scale=60)
    green = '<r><rPr>%s<color rgb="FF00B050"/>%s</rPr><t>green</t></r>' % (size, face.replace("name", "rFont"))
    cells, runs = {0: "first"}, {0: "bare"}
    for k, (name, colour) in enumerate(colours.items(), 1):
        style = b.format(font=b.new(b.fonts, size + colour + face))
        cells[k], runs[k] = name, "run " + name
        for r in (2, 3):
            s.put(r, 1 + k, name, style)
        for r in (6, 7):
            s.put(r, 1 + k, green + "<r><rPr>%s%s%s</rPr><t>run %s</t></r>" % (size, colour, face.replace("name", "rFont"), name))
    s.put(3, 1, "first")
    for r in (6, 7):
        s.put(r, 1, green + "<r><t>bare</t></r>")
    s.table("Cells", 2, 1, 2, 8, "White", "", words=cells)
    s.table("Runs", 6, 1, 2, 8, "White", "", words={k: "green" + v for k, v in runs.items()})


def lines_book():
    """The lines of the parts, where they meet each other and where they meet a cell's own."""
    b = Book("lines")
    six = {tag: "thin" for tag in SIDES}
    b.style("Whole", wholeTable=dict(six))
    b.style("Outer", wholeTable={tag: "thin" for tag in SIDES[:4]})
    b.style("Inner", wholeTable=dict(vertical="thin", horizontal="thin"))
    for part in PARTS[1:]:
        b.style("One " + part, **{part: dict(six)})
    b.style("Every", **{p: dict(six) for p in PARTS})
    b.style("Two", firstRowStripe=dict(six, size=2), secondRowStripe=dict(size=2, top="medium"), firstColumnStripe=dict(size=2, **six))
    s = Sheet(b, "Lines", scale=60)
    names = ["Whole", "Outer", "Inner"] + ["One " + p for p in PARTS[1:]] + ["Every", "Two"]
    for n, style in enumerate(names):
        s.table("T_%d" % n, 2 + n // 4 * 8, 2 + n % 4 * 6, 7, 5, style, "flrc", total=1)
    # Which of two parts wins on one edge: the stronger line, or the later part?
    weak, strong = "thin", "thick"
    b.style("HeadWeak", wholeTable=dict(horizontal=strong, vertical=strong), headerRow=dict(bottom=weak, vertical=weak))
    b.style("HeadStrong", wholeTable=dict(horizontal=weak, vertical=weak), headerRow=dict(bottom=strong, vertical=strong))
    b.style("HeadNone", wholeTable=dict(horizontal=strong, vertical=strong, top=strong, left=strong),
            headerRow=dict(bottom=None, vertical=None, top=None))
    b.style("TotalWeak", wholeTable=dict(horizontal=strong, bottom=strong), totalRow=dict(top=weak, bottom=weak))
    b.style("TotalNone", wholeTable=dict(horizontal=strong, bottom=strong), totalRow=dict(top=None, bottom=None))
    b.style("StripeWeak", wholeTable=dict(horizontal=strong, vertical=strong), firstRowStripe=dict(bottom=weak, vertical=weak))
    b.style("StripeTop", wholeTable=dict(horizontal=strong, vertical=strong), firstRowStripe=dict(top=weak))
    b.style("StripeNone", wholeTable=dict(horizontal=strong, vertical=strong), firstRowStripe=dict(top=None, vertical=None))
    b.style("SecondTop", firstRowStripe=dict(bottom=strong), secondRowStripe=dict(top=weak))
    b.style("SecondWins", firstRowStripe=dict(bottom=weak), secondRowStripe=dict(top=strong))
    b.style("ColumnWeak", wholeTable=dict(vertical=strong), firstColumn=dict(right=weak), lastColumn=dict(left=weak))
    b.style("ColumnNone", wholeTable=dict(vertical=strong, left=strong, right=strong),
            firstColumn=dict(right=None, left=None), lastColumn=dict(left=None))
    b.style("Crossed", firstRowStripe=dict(vertical="medium", top="medium"), firstColumnStripe=dict(left="thick", horizontal="thick"))
    b.style("OuterStripe", wholeTable=dict(left=strong, right=strong, top=strong, bottom=strong),
            firstRowStripe=dict(left=weak, right=weak, top=weak, bottom=weak))
    s = Sheet(b, "Meet", scale=60)
    names = [x.split('"')[1] for x in b.styles]
    for n, style in enumerate(names[names.index("HeadWeak"):]):
        s.table("M_%d" % n, 2 + n // 4 * 8, 2 + n % 4 * 6, 7, 5, style, "flrc", total=1)


    beside(b)
    hidden(b)
    groups(b)
    border_lines(b)
    frames(b)


def beside(b):
    """The table's lines beside a cell's own, inside the table and outside of it, and under a rule."""
    b.style("Strong", wholeTable={tag: "thick" for tag in SIDES})
    b.style("Weak", wholeTable={tag: "hair" if tag in ("vertical", "horizontal") else "thin" for tag in SIDES})
    for style in ("Strong", "Weak"):
        s = Sheet(b, style, scale=70)
        # Own lines of cells inside, one side at a time; the neighbour states none.
        for n, tag in enumerate(SIDES[:4]):
            s.put(4 + 2 * n, 3 + 2 * n, 1, b.format(border=b.border("%s in %s" % (style, tag), **{tag: "medium"})))
        s.put(12, 6, 1, b.format(border=b.border(style + " in all", left="thin", right="thin", top="thin", bottom="thin")))
        # Own lines of cells outside that touch the table.
        s.put(2, 4, 1, b.format(border=b.border(style + " above", bottom="medium")))
        s.put(15, 4, 1, b.format(border=b.border(style + " below", top="medium")))
        s.put(6, 1, 1, b.format(border=b.border(style + " before", right="medium")))
        s.put(6, 11, 1, b.format(border=b.border(style + " after", left="medium")))
        # A fill of its own takes no line away; a rule's line and a rule without one.
        s.put(6, 9, 1, b.format(fill=b.fill('<patternFill patternType="solid"><fgColor rgb="FF92D050"/></patternFill>')))
        s.rule("H12:H12", b.dxf("<border>%s</border>" % "".join(b.line(t, "thin", style + " rule") for t in SIDES[:4])))
        s.rule("C12:C12", b.dxf("<border><left/><right/><top/><bottom/></border>"))
        s.table(style, 3, 2, 12, 9, style, "")
    # Two tables that touch, a text that runs over a line, gridlines beside the fill, and a page break inside.
    b.style("Soft", wholeTable=dict(fill=True, vertical="thin", horizontal="thin"), headerRow=dict(fill=True))
    s = Sheet(b, "Touch", scale=70, grid=True)
    s.table("Left", 2, 2, 5, 3, "Strong", "", words={0: "L"})
    s.table("Right", 2, 5, 5, 3, "Weak", "", words={0: "R"})
    s.put(10, 2, "A text that runs on over the cells beside it, as far as it can")
    s.table("Long", 9, 2, 4, 5, "Soft", "", fill=False)
    s = Sheet(b, "Breaks", scale=70)
    s.row_breaks, s.column_breaks = (6,), (4,)
    s.defined = [("Print_Titles", "Breaks!$2:$2")]
    s.table("Breaks", 2, 2, 10, 6, "Strong", "")
    # Four tables that end or begin where the page does: beside a break, a hidden line, a print area, a repeated title.
    for name in ("", "Hidden", "Area", "Titles"):
        s = Sheet(b, "Beside" + name, scale=70)
        s.row_breaks, s.column_breaks = (14,), (6,)
        on = 1 if name == "Hidden" else 0
        if on:
            s.hidden_rows, s.hidden_columns = (15,), (7,)
        if name == "Area":
            s.defined = [("Print_Area", "BesideArea!$A$1:$F$14")]
        if name == "Titles":
            s.defined = [("Print_Titles", "BesideTitles!$A:$A,BesideTitles!$1:$1")]
            s.table("Title", 2, 2, 3, 2, "Strong", "")
        for side, row, column in (("Right", 2, 7 + on), ("Left", 6, 5), ("Above", 12, 2), ("Under", 15 + on, 4)):
            s.table("Beside" + name + side, row, column, 3, 2, "Strong", "")
        own = b.format(border=b.border("Beside", left="thick", top="thick"))  # a cell with such lines of its own
        s.put(15 + on, 1, "Own", own)
        s.put(12, 7 + on, "Own", own)
        s.put(20, 9, "End")  # Excel prints no page at the end that has nothing on it


def hidden(b):
    """The lines of the parts where rows and columns beside them are hidden, and where two tables touch."""
    b.style("Edges", wholeTable=dict(left="thick", right="thick", top="thick", bottom="thick", vertical="thin", horizontal="thin"),
            headerRow=dict(bottom="medium"), totalRow=dict(top="medium"), firstColumn=dict(right="medium"), lastColumn=dict(left="medium"))
    for style in ("Every", "Edges"):
        for name, rows, columns in (("Heads", (3,), (2,)), ("Ends", (9,), (6,)), ("Firsts", (4, 6), (3,)), ("Lasts", (8,), (5,)), ("Foot", (9,), ())):
            s = Sheet(b, style + name, scale=60)
            s.hidden_rows, s.hidden_columns = rows, columns
            s.table(style + name, 3, 2, 7, 5, style, "flrc", total=1)
    for side in ("left", "right", "top", "bottom"):
        b.style("Weak " + side, wholeTable={side: "thin"})
        b.style("Strong " + side, wholeTable={side: "thick"})
        b.style("Red " + side, wholeTable={side: "thin FFFF0000"})
        b.style("Blue " + side, wholeTable={side: "thin FF0000FF"})
    b.style("Bare", headerRow=dict(font="<b/>"))
    s = Sheet(b, "Touching", scale=60)
    pairs = (("Weak", "Strong"), ("Strong", "Weak"), ("Red", "Blue"), ("Blue", "Red"))
    for n, (first, second) in enumerate(pairs):
        s.table("A_%d" % n, 2, 2 + n * 5, 3, 2, first + " right", "")
        s.table("B_%d" % n, 2, 4 + n * 5, 3, 2, second + " left", "")
        s.table("C_%d" % n, 7, 2 + n * 5, 3, 2, first + " bottom", "")
        s.table("D_%d" % n, 10, 2 + n * 5, 3, 2, second + " top", "")
    # The later table stands before the earlier one.
    for n, (first, second) in enumerate(pairs):
        s.table("E_%d" % n, 14, 4 + n * 5, 3, 2, second + " left", "")
        s.table("F_%d" % n, 14, 2 + n * 5, 3, 2, first + " right", "")


def names(b):
    """How a table finds its style: capitals, a style of the workbook's own under a built-in name, and one kept for pivots."""
    b.style("Mine", wholeTable=dict(fill=True))
    b.style("TableStyleMedium9", wholeTable=dict(fill=True))
    mine = b.styles[-2]
    b.styles.append(mine.replace('"Mine"', '"PivotOnly"').replace('pivot="0"', 'table="0"'))
    b.styles.append(mine.replace('"Mine"', '"MINE"').replace('dxfId="%d"' % (len(b.dxfs) - 2), 'dxfId="%d"' % (len(b.dxfs) - 1)))
    s = Sheet(b, "Names", scale=60)
    for n, name in enumerate(("Mine", "mine", "tablestylemedium2", "TableStyleMedium9", "PivotOnly", "PivotStyleMedium2", "MINE")):
        s.table("N_%d" % n, 2 + n // 5 * 8, 1 + n % 5 * 4, 5, 3, name, "r")


def groups(b):
    """Stripes with lines of their own beside hidden rows and columns: at the table's rim, and inside a stripe of several."""
    six = {tag: "thin" for tag in SIDES}
    for way, hide in (("Row", "columns"), ("Column", "rows")):
        first, second = "first%sStripe" % way, "second%sStripe" % way
        b.style(way + " lines", **{first: dict(six), second: dict(six)})
        b.style(way + " groups", **{first: dict(six, size=2), second: dict(six, size=3)})
        across = way == "Column"
        s = Sheet(b, "Rim" + way, scale=60)
        s.table("Rim%sOne" % way, 2, 2, 9, 8, way + " lines", "rc")
        s.table("Rim%sTwo" % way, *((2, 11, 9, 10) if across else (12, 2, 12, 8)), way + " groups", "rc")
        setattr(s, "hidden_" + hide, (3, 10) if across else (2, 9))
        # Of a stripe of two the first is hidden, the second, both; and the last of the table inside a stripe of three.
        for name, hidden_lines in (("First", (4, 9)), ("Second", (5, 11)), ("Both", (4, 5, 12)), ("End", (14, 15))):
            s = Sheet(b, way + name, scale=60)
            s.table(way + name, 2, 2, *((6, 14) if across else (14, 6)), way + " groups", "rc")
            setattr(s, "hidden_" + ("columns" if across else "rows"), hidden_lines)


def usual_border(b):
    """The lines Excel itself writes for `tableBorderDxfId`."""
    return b.dxf('<border outline="0"><left/><right/><top style="thin"><color indexed="64"/></top><bottom style="thin">'
                 '<color indexed="64"/></bottom></border>')


def border_lines(b):
    """`tableBorderDxfId`: the one format a table names for itself that Excel paints, and the parts of the style it beats."""
    lines = b.dxf("<border>%s</border>" % "".join(b.line(tag, "thin", "Table") for tag in SIDES))
    outside = b.dxf("<border>%s</border>" % "".join(b.line(tag, "medium", "Table") for tag in SIDES[:4]))
    s = Sheet(b, "BorderLines", scale=60)
    for n, (style, dxf) in enumerate((("Every", lines), ("Strong", outside), (None, outside), ("Strong", usual_border(b)))):
        s.table("Border_%d" % n, 2 + n // 3 * 9, 2 + n % 3 * 6, 7, 5, style, "flrc", total=1, more='tableBorderDxfId="%d"' % dxf)


def frames(b):
    """`tableBorderDxfId` beside the lines of cells, of their neighbours, of rules and of other tables on the same edge."""
    def frame(style, who, tags=SIDES[:4]):
        return 'tableBorderDxfId="%d"' % b.dxf("<border>%s</border>" % "".join(b.line(tag, style, who) for tag in tags))

    def lined(style, who, tags=SIDES[:4]):
        return b.format(border=b.border(who, **{tag: style for tag in tags}))

    def block(s, r, c, height, width, style):
        for k in range(height * width):
            place = r + k // width, c + k % width
            s.put(*place, "Head %d" % k if k < width else k, style)

    s = Sheet(b, "Frames", scale=60)
    # The cells of the table have lines, thinner and stronger ones; their neighbours have; both have.
    for n, (own, inside, outside) in enumerate((("thin", "medium", None), ("medium", "thin", None), ("thin", None, "thick"),
                                                ("medium", None, "thin"), ("thin", "medium", "thick"), ("thin", "thin", "thin"))):
        r, c = 3 + n // 3 * 8, 3 + n % 3 * 7
        if outside:
            block(s, r - 1, c - 1, 7, 6, lined(outside, "Beside %d" % n))
        block(s, r, c, 5, 4, lined(inside, "Cell %d" % n) if inside else 0)
        s.table("Frame_%d" % n, r, c, 5, 4, None, "", fill=False, words={k: "Head %d" % k for k in range(4)},
                more=frame(own, "Frame %d" % n))
    # The border that Excel itself writes, above and below alone, and one that has lines inside too.
    for n, more in enumerate(('tableBorderDxfId="%d"' % usual_border(b), frame("thin", "Within", SIDES))):
        block(s, 19, 3 + n * 7, 5, 4, lined("medium", "Cell of %d" % n))
        s.table("Within_%d" % n, 19, 3 + n * 7, 5, 4, "Weak", "", fill=False, words={k: "Head %d" % k for k in range(4)}, more=more)
    # Under a rule with lines, and under one that states its sides without.
    for n, (style, line) in enumerate((("Weak", "medium"), ("Strong", None))):
        place = s.table("Ruled_%d" % n, 27, 3 + n * 7, 5, 4, style, "", more=frame("thin", "Ruled %d" % n))
        s.rule(place, b.dxf("<border>%s</border>" % "".join(b.line(tag, line and "thin", "Rule %d" % n) for tag in SIDES[:4])))

    s = Sheet(b, "FramesTouch", scale=60)
    # Two tables side by side and one above the other: two borders of their own, and one beside the lines of a style.
    for n, (first, second) in enumerate((("thin", "medium"), ("medium", "thin"), ("thin", "thin"), ("thin", None), (None, "thin"))):
        for k, own in enumerate((first, second)):
            more = frame(own, "Touch %d %d" % (n, k)) if own else ""
            style = None if own else "Strong"
            s.table("Across_%d_%d" % (n, k), 2 + n * 5, 2 + k * 2, 4, 2, style, "", more=more)
            s.table("Down_%d_%d" % (n, k), 2 + k * 3, 7 + n * 3, 3, 2, style, "", more=more)

    # A rim that is hidden, over cells without lines and with them.
    for name, rows, columns in (("FramesFirst", (3, 11), (3, 10)), ("FramesLast", (7, 15), (6, 13)), ("FramesCorner", (7, 15), (3, 10))):
        s = Sheet(b, name, scale=60)
        s.hidden_rows, s.hidden_columns = rows, columns
        for n, (tags, inside) in enumerate(((SIDES[:4], None), (SIDES[:4], "thin"), (SIDES, None), (SIDES, "medium"))):
            r, c = 3 + n // 2 * 8, 3 + n % 2 * 7
            block(s, r, c, 5, 4, lined(inside, "%s cell %d" % (name, n)) if inside else 0)
            s.table("%s_%d" % (name, n), r, c, 5, 4, None, "", fill=False, words={k: "Head %d" % k for k in range(4)},
                    more=frame("medium" if n % 2 else "thin", "%s %d" % (name, n), tags))

    # A page that ends inside such a table, before it and behind it, beside cells with lines.
    s = Sheet(b, "FramesBreak", scale=60)
    s.row_breaks = (5, 12, 19)
    beside = lined("thick", "At the break")
    s.table("Break_0", 2, 2, 7, 3, None, "", more=frame("medium", "Break 0", SIDES))
    for c in (2, 3):
        s.put(12, c, "Above", beside)
        s.put(20, c, "Below", beside)
    s.table("Break_1", 13, 2, 7, 3, None, "", more=frame("thin", "Break 1"))
    # The same at the end of a print area, and where a page ends beside such a table.
    s = Sheet(b, "FramesArea", scale=60)
    s.defined = [("Print_Area", "FramesArea!$B$2:$G$12")]
    s.column_breaks = (4,)
    beside = lined("thick", "At the end")
    for r in range(3, 7):
        for c in (4, 7):
            s.put(r, c, "Before", beside)
    for c in (2, 3):
        s.put(12, c, "Above", beside)
    s.table("Area_0", 3, 5, 4, 2, None, "", more=frame("medium", "Area 0"))
    s.table("Area_1", 3, 8, 4, 2, None, "", more=frame("medium", "Area 1"))
    s.table("Area_2", 13, 2, 4, 2, None, "", more=frame("medium", "Area 2"))
    # A page that begins behind such a table, without titles and with titles that have lines and stand right before it.
    for name in ("FramesBehind", "FramesTitles"):
        s = Sheet(b, name, scale=60)
        s.row_breaks, s.column_breaks = (6,), (4,)
        behind = lined("thick", name)
        if name == "FramesTitles":
            s.defined = [("Print_Titles", "%s!$A:$B,%s!$1:$2" % (name, name))]
            for r, c in ((2, 3), (2, 4), (2, 5), (2, 6), (3, 2), (4, 2), (5, 2), (6, 2), (7, 2), (8, 2)):
                s.put(r, c, "Title", behind)
        for r, c in ((7, 3), (7, 4), (3, 5), (4, 5), (5, 5), (6, 5)):
            s.put(r, c, "Behind", behind)
        s.put(7, 5, "Corner")
        s.table(name, 3, 3, 4, 2, None, "", more=frame("medium", name + " own"))


def looks(b):
    """The same for the fill and the text."""
    b.style("All", **{p: dict(fill=True, text=True) for p in PARTS})
    both = b.dxf('<font><i/><color rgb="%s"/></font><fill><patternFill patternType="solid"><bgColor rgb="%s"/></patternFill></fill>' % (
        b.colour("Table text"), b.colour("Table fill")))
    s = Sheet(b, "Looks", scale=60)
    for n, style in enumerate(("All", None, "TableStyleMedium2")):
        s.table("L_%d" % n, 2, 1 + n * 7, 7, 6, style, "flrc", total=1, more='tableBorderDxfId="%d"' % both)
    s.table("L_3", 11, 1, 7, 5, "TableStyleMedium2", "flrc", total=1, more='tableBorderDxfId="%d"' % usual_border(b))


def odd(b):
    """The other places a table can name a format in, and shapes a style can take that Excel does not write."""
    b.style("Soft", wholeTable=dict(fill=True), headerRow=dict(font="<b/>"))
    who = ("headerRowDxfId", "dataDxfId", "totalsRowDxfId", "headerRowBorderDxfId", "tableBorderDxfId", "totalsRowBorderDxfId")
    ids = {}
    for name in who:
        fill = '<fill><patternFill patternType="solid"><bgColor rgb="%s"/></patternFill></fill>' % b.colour(name + " fill")
        ids[name] = b.dxf("<font><i/></font>%s<border>%s</border>" % (fill, "".join(b.line(t, "medium", name) for t in SIDES)))
    s = Sheet(b, "Places", scale=70)
    # Every one of the six but the table's border, which Excel paints.
    s.table("Place_Table", 2, 1, 6, 4, "Soft", "", total=1, more=" ".join(
        '%s="%d"' % (n, ids[n]) for n in who if n != "tableBorderDxfId"))
    s.table("Place_None", 10, 1, 6, 4, None, "frlc", total=1)
    s.table("Place_Nobody", 10, 6, 6, 4, "Nobody has it", "frlc")
    s.table("Place_NoInfo", 18, 1, 5, 4, None, info=False)

    # What a fill states: the two colours apart, one alone, a hatch, a gradient, `none`, and colours of a theme.
    solid = '<patternFill patternType="solid">%s</patternFill>'
    fills = {"FgBg": solid % '<fgColor rgb="FFFF0000"/><bgColor rgb="FF00B050"/>', "Fg": solid % '<fgColor rgb="FFFF0000"/>',
             "Bg": solid % '<bgColor rgb="FF00B050"/>', "BareBg": '<patternFill><bgColor rgb="FF00B050"/></patternFill>',
             "BareFg": '<patternFill><fgColor rgb="FFFF0000"/></patternFill>', "None": '<patternFill patternType="none"/>',
             "Empty": solid % ""}
    s = show_fills(b, "Fills", fills)
    # A fill that was taken away, and the next part's that names no pattern, or no colour.
    b.style("AfterNone", wholeTable=dict(fill=True), firstRowStripe=dict(fill=fills["None"]),
            firstColumn=dict(fill=fills["BareBg"]), lastColumn=dict(fill=fills["Empty"]))
    s.table("AfterNone_1", 28, 1, 5, 3, "AfterNone", "flr")

    # A style's font that names a face, a size and a place above the line.
    b.style("Face", wholeTable=dict(fill=True, font='<b/><sz val="16"/><name val="Arial"/><vertAlign val="superscript"/>'))
    s = Sheet(b, "Face", heights={r: 21 for r in range(2, 6)}, scale=70)
    s.table("Face", 2, 1, 4, 3, "Face", "")
    s.table("Beyond", 2, 9, 3, 2, "Soft", "", fill=False)
    s = Sheet(b, "Empty", scale=70)
    s.table("Last", 2, 2, 6, 3, "Soft", "", fill=False)
    # What a cell's own face and size leave of such a style.
    s = Sheet(b, "Own", heights={r: 21 for r in range(2, 6)}, scale=70)
    face = '<sz val="%s"/><color theme="1"/><name val="%s"/><family val="2"/>'
    for n, font in enumerate((0, b.font(face % (9, "Calibri")), b.font(face % (11, "Courier New")))):
        s.put(3 + n, 1, 7, b.format(font=font))
    s.table("Own_Face", 2, 1, 4, 2, "Face", "")
    # How far a sheet is printed whose last cells are a table's empty ones.
    b.style("Lines", wholeTable=dict(horizontal="thin"))
    for name, style in (("EmptyFill", "Soft"), ("EmptyLines", "Lines"), ("EmptyNoStyle", None), ("EmptyBold", "Bold")):
        s = Sheet(b, name, scale=100)
        s.table(name + "_", 2, 2, 100, 3, style, "", fill=False)
    # The same where the print area is whole columns.
    s = Sheet(b, "OpenArea", scale=100)
    s.defined = [("Print_Area", "OpenArea!$B:$D")]
    s.table("Open_", 2, 2, 100, 3, "Soft", "", fill=False)
    # A bold heading of a style makes its row higher where it takes a second line.
    s = Sheet(b, "Heights", widths={1: 14.5}, scale=100)
    wrap = b.format(inner='<alignment wrapText="1"/>', more='applyAlignment="1"')
    b.style("Bold", headerRow=dict(font="<b/>"))
    for n, long in enumerate((0, 1, 2, 6, 8)):
        text = "In thousands o" + "i" * long
        s.put(2 + 3 * n, 1, text, wrap)
        s.table("Height_%d" % n, 2 + 3 * n, 1, 2, 2, "Bold", "", words={0: text})


def show_fills(b, sheet, fills):
    s = Sheet(b, sheet, scale=60)
    for n, (name, fill) in enumerate(fills.items()):
        b.style("Fill" + name, wholeTable=dict(fill=fill))
        s.table("F" + name, 2 + n // 5 * 6, 1 + n % 5 * 3, 4, 2, "Fill" + name, "")
        b.style("Over" + name, wholeTable=dict(fill=True), firstRowStripe=dict(fill=fill))
        s.table("O" + name, 16 + n // 5 * 6, 1 + n % 5 * 3, 4, 2, "Over" + name, "r")
    return s


def reported_book():
    """What a style can say and this engine does otherwise, and says so in its report: patterns, number formats, places."""
    b = Book("reported")
    s = Sheet(b, "Rest", heights={r: 21 for r in range(2, 6)}, scale=70)
    for n, more in enumerate(('<numFmt numFmtId="170" formatCode="0.000"/>', '<alignment horizontal="center" vertical="bottom"/>',
                              '<alignment horizontal="center"/>')):
        b.styles.append('<tableStyle name="Rest%d" pivot="0" count="1"><tableStyleElement type="wholeTable" dxfId="%d"/></tableStyle>' % (
            n, b.dxf(more)))
        s.table("Rest_%d" % n, 2, 1 + 4 * n, 4, 3, "Rest%d" % n, "")
    show_fills(b, "Hatches", {
        "Hatch": '<patternFill patternType="darkGrid"><fgColor rgb="FFFF0000"/><bgColor rgb="FF00B050"/></patternFill>',
        "HatchBare": '<patternFill patternType="lightUp"/>',
        "Gradient": '<gradientFill degree="90"><stop position="0"><color rgb="FFFF0000"/></stop><stop position="1">'
                    '<color rgb="FF00B050"/></stop></gradientFill>'})


def built_in_book():
    """Excel's own sixty styles over cells as Excel writes them, with the usual switches and with every one."""
    b = Book("built-in")
    every = ["Light%d" % n for n in range(1, 22)] + ["Medium%d" % n for n in range(1, 29)] + ["Dark%d" % n for n in range(1, 12)]
    for sheet, flags in (("Usual", "r"), ("Every", "flrc")):
        s = Sheet(b, sheet, scale=60)
        for n, style in enumerate(every):
            s.table("%s%s" % (sheet, style), 2 + n // 6 * 7, 2 + n % 6 * 5, 6, 4, "TableStyle" + style, flags, total=1,
                    words={0: style.replace("ight", "").replace("edium", "").replace("ark", "")})
    b = Book("no-theme", theme=False)
    s = Sheet(b, "NoTheme", scale=60)
    for n in range(28):
        s.table("Medium%d" % (n + 1), 2 + n // 6 * 7, 2 + n % 6 * 5, 6, 4, "TableStyleMedium%d" % (n + 1), "flrc", total=1)


def author(directory):
    for book in books:
        book.write(directory)


ASK = r"""
$ErrorActionPreference = 'Stop'
. $env:PROBE_LIB
$sides = @{ left = 7; top = 8; bottom = 9; right = 10 }
foreach ($name in $env:PROBE_NAMES -split ';') {
    $excel = Start-Excel
    try {
        Set-Limit $excel 3
        $file = Join-Path $env:PROBE_DIR "$name.xlsx"
        try { $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', $file, 0, $true, $null, 'x', 'x', $true, $null, $null,
                $null, $false, $null, $false, $null, 0) }
        catch { "$name : $_"; continue }
        $book.ExportAsFixedFormat(0, (Join-Path $env:PROBE_DIR "$name.pdf"), 0, $true, $false)
        $sheets = [ordered]@{}
        foreach ($sheet in $book.Worksheets) {
            $cells = [ordered]@{}
            if ($env:PROBE_CELLS -ne '0') {
            foreach ($table in $sheet.ListObjects) {
                foreach ($cell in $table.Range.Cells) {
                    $shows = $cell.DisplayFormat
                    $font = $shows.Font
                    $inside = $shows.Interior
                    $said = [ordered]@{
                        text = $font.Color; bold = $font.Bold; italic = $font.Italic; underline = $font.Underline
                        strike = $font.Strikethrough; size = $font.Size; face = $font.Name
                        fill = $(if ($inside.Pattern -eq -4142) { $null } else { $inside.Color }); pattern = $inside.Pattern
                    }
                    if ($env:PROBE_LINES -eq '1') {
                        foreach ($side in $sides.Keys) {
                            $line = $shows.Borders.Item($sides[$side])
                            if ($line.LineStyle -ne -4142) { $said[$side] = "$($line.LineStyle)/$($line.Weight)/$($line.Color)" }
                        }
                    }
                    $cells[[string] $cell.Address($false, $false)] = $said
                }
            }
            }
            $sheets[[string] $sheet.Name] = $cells
        }
        [IO.File]::WriteAllText((Join-Path $env:PROBE_DIR "$name.cells.json"), (ConvertTo-Json -InputObject $sheets -Depth 6 -Compress))
        "$name : asked, $([int] ([DateTime]::Now - $excel.Born).TotalSeconds) s"
        $book.Close($false)
    }
    finally { $cell = $table = $sheet = $shows = $font = $inside = $line = $book = $null; Stop-Excel $excel }
}
"""


def ask(directory, names):
    names = names or [b.name for b in books]
    here = os.path.dirname(os.path.abspath(__file__))
    done = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", ASK], stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                          env=dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_NAMES=";".join(names),
                                   PROBE_LIB=os.path.join(here, "..", "real-workbooks", "lib", "excel.ps1")),
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    print(done.stdout.decode("utf-8", "replace"))
    return done.returncode


def texts(page):
    """The texts of a page where they begin: [x, y of the base line, text, colour, bold, italic, size], in points."""
    for block in page.get_text("dict")["blocks"]:
        for line in block.get("lines", ()):
            for span in line["spans"]:
                if span["text"].strip():
                    font = span["font"].lower()
                    yield [round(span["origin"][0], 1), round(span["origin"][1], 1), span["text"].strip(), "%06X" % span["color"],
                           int("bold" in font), int("italic" in font or "oblique" in font), round(span["size"], 1)]


def fixture(directory, target):
    """The workbooks and Excel's pages of them."""
    for name in FIXTURES:
        own = os.path.join(target, "table-style-" + name)
        os.makedirs(own, exist_ok=True)
        next(b for b in books if b.name == name).write(own, "input.xlsx")
        answers(os.path.join(directory, name + ".pdf"), own)


def answers(pdf, own):
    """Excel's pages as excel.json: [x, y, width, height, colour] in pixels of 0.12 pt, as painted, and the texts."""
    import pymupdf
    pages = []
    for page in pymupdf.open(pdf):
        boxes = []
        for box, colour in painted(page):
            x, y, w, h = (round(v / 0.12) for v in (box.x0, box.y0, box.width, box.height))
            # The export strokes the rectangle of a line once more along its middle. A stroke alone strikes a text out.
            if min(w, h) > 1 or not any(c == colour and a - 1 <= x and x + w <= a + d + 1 and b - 1 <= y and y + h <= b + e + 1
                                        for a, b, d, e, c in boxes):
                boxes.append([x, y, w, h, colour])
        pages.append({"sheet": page.get_text("words")[0][4], "painted": boxes, "texts": list(texts(page))})
    with open(os.path.join(own, "excel.json"), "w", encoding="utf-8", newline="\n") as out:
        out.write('{"build":"16.0.20625","unitPt":0.12,"pages":[\n%s\n]}\n' % ",\n".join(
            json.dumps(page, separators=(",", ":")) for page in pages))


def colours_of(directory, name):
    with open(os.path.join(directory, name + ".colours.txt"), encoding="utf-8") as source:
        return dict(line.rstrip("\n").split("\t") for line in source)


def painted(page):
    """Every rectangle and every level or upright line of a page in the order it is painted: box in points, colour."""
    for d in page.get_drawings():
        for item in d["items"]:
            if item[0] == "re" and "f" in d["type"]:
                yield item[1], "%02X%02X%02X" % tuple(round(v * 255) for v in d["fill"])
            elif item[0] == "l" and "s" in d["type"]:
                a, b, w = item[1], item[2], (d["width"] or 0) / 2
                yield type(page.rect)(min(a.x, b.x) - w, min(a.y, b.y) - w, max(a.x, b.x) + w, max(a.y, b.y) + w), \
                    "%02X%02X%02X" % tuple(round(v * 255) for v in d["color"])


def read(directory, name, wanted):
    import pymupdf
    known = colours_of(directory, name)
    with open(os.path.join(directory, name + ".cells.json"), encoding="utf-8") as source:
        cells = json.load(source)

    def named(colour):
        if colour is None:
            return "-"
        colour = int(colour)
        rgb = "%02X%02X%02X" % (colour & 255, colour >> 8 & 255, colour >> 16 & 255)
        return known.get(rgb, rgb)

    for sheet, said in cells.items():
        if wanted and sheet not in wanted:
            continue
        print("==", sheet)
        for place, cell in said.items():
            marks = [k for k in ("bold", "italic", "strike") if cell[k] is True] + (["underline"] if cell["underline"] not in (-4142, None) else [])
            print("%-5s %-34s %-34s %s %s" % (place, named(cell["fill"]) + ("" if cell["pattern"] in (1, -4142) else " (%s)" % cell["pattern"]),
                                             named(cell["text"]), " ".join(marks), "" if (cell["size"], cell["face"]) == (11, "Calibri") else (cell["size"], cell["face"])))
    document = pymupdf.open(os.path.join(directory, name + ".pdf"))
    for page in document:
        sheet = page.get_text("words")[0][4]
        if wanted and sheet in wanted:
            print("== %s, page %d" % (sheet, page.number + 1))
            for box, rgb in painted(page):
                print("%7.2f %7.2f %7.2f %7.2f  %s" % (*box, known.get(rgb, rgb)))


parts_book()
own_book()
normal_book()
filled_book()
first_font_book()
lines_book()
reported_book()
built_in_book()

if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[1] == "author":
        sys.exit(author(sys.argv[2]))
    if len(sys.argv) > 2 and sys.argv[1] == "ask":
        sys.exit(ask(sys.argv[2], sys.argv[3:]))
    if len(sys.argv) > 3 and sys.argv[1] == "fixture":
        sys.exit(fixture(sys.argv[2], sys.argv[3]))
    if len(sys.argv) > 3 and sys.argv[1] == "read":
        sys.exit(read(sys.argv[2], sys.argv[3], sys.argv[4:]))
    sys.exit(__doc__)
