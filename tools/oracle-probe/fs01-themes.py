"""FS-01 sections 6.1, 6.4 and 6.7.3, FS-03 sections 2.1 and 11.4: which theme Excel gives a workbook, what it takes for a first font that
leaves something out, and what a header takes from that font.

    python fs01-themes.py author <dir>     # the workbooks, one per question
    python fs01-themes.py export <dir>     # Excel's own PDF of each, through a hidden Excel of its own (that of fs03-headers.py)
    python fs01-themes.py read <dir> [workbook ...]    # what stands on each page
    python fs01-themes.py fixtures <dir>   # the workbooks of spec/fixtures/STY/workbook-themes
    python fs01-themes.py answers <dir>    # after `export <dir>`: writes Excel's answer to them, `excel.json`

`read` prints for each text its baseline in pixels of the 600-dpi printer, its font, size and colour, and the colour it stands on.

Every workbook is one sheet: three rows and a row of a stated height in the first font, which give the height of a row; one row for each font of
FONTS; twelve rows with a text in one theme colour on a fill of the next; and a header of plain text, `&"-,Regular"` and `&"+,Regular"`. The
theme part, where there is one, has faces and colours that no theme of Excel's has.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import json
import os
import shutil
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
STORE = os.path.join(HERE, "..", "..", "spec", "fixtures", "STY", "workbook-themes")
BUILD = "16.0.20625"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
OPC = "http://schemas.openxmlformats.org/package/2006/"
SHEETML = "application/vnd.openxmlformats-officedocument.spreadsheetml."
SLOTS = "dk1 lt1 dk2 lt2 accent1 accent2 accent3 accent4 accent5 accent6 hlink folHlink".split()
COLOURS = "101010 FEFEFE 202080 E0E0C0 C00001 00C002 0000C3 C0C004 00C0C5 C000C6 700070 007070".split()
PIXEL = 0.12
FACES = {"ArialMT": "Arial", "TimesNewRomanPSMT": "Times New Roman", "Calibri-Light": "Calibri Light"}  # a PDF's names of them

# 123820 and 124226 are Excel 2007's own, 153223 and 166925 the theme of 2013, 202300 the one of 2023. The others are their neighbours,
# numbers that real workbooks state, and what is no version at all.
VERSIONS = (0, 1, 100000, 122211, 123820, 123821, 124225, 124226, 124227, 124519, 125725, 130000, 140000, 144315, 144525, 145621, 150000,
            152511, 153222, 153223, 153224, 160000, 162913, 164011, 164012, 166924, 166925, 166926, 170000, 171027, 180000, 181029,
            190000, 191029, 200000, 202300, 202301, 300000, 4294967295)


def font(name="Calibri", size="11", scheme=None, marks="", colour="", underline="", raised=""):
    return "<font>%s%s%s%s%s%s%s</font>" % (
        marks, colour, '<sz val="%s"/>' % size if size else "", underline, raised, '<name val="%s"/>' % name if name else "",
        '<scheme val="%s"/>' % scheme if scheme else "")


FONTS = {"minor": font(scheme="minor"), "major": font(scheme="major"), "named": font("Arial"), "empty": "<font/>", "size only": font(None, "14"),
         "name only": font("Times New Roman", None), "minor without a name": font(None, "11", "minor")}
RED = '<color rgb="FFC00000"/>'
FIRSTS = {
    "minor": font(scheme="minor"), "major": font(scheme="major"), "plain": font(), "arial": font("Arial", "10"), "empty": "<font/>",
    "size-only": font(None, "14"), "name-only": font("Times New Roman", None), "no-name-minor": font(None, "11", "minor"),
    "no-name-major": font(None, "11", "major"), "no-size-minor": font("Times New Roman", None, "minor"),
    "bold": font(scheme="minor", marks="<b/>"), "italic": font(scheme="minor", marks="<i/>"), "strike": font(scheme="minor", marks="<strike/>"),
    "under": font(scheme="minor", underline="<u/>"), "double": font(scheme="minor", underline='<u val="double"/>'),
    "red": font(scheme="minor", colour=RED), "accent": font(scheme="minor", colour='<color theme="4"/>'),
    "raised": font(scheme="minor", raised='<vertAlign val="superscript"/>')}
HEADER = '&LPlain&C&"-,Regular"Minus&R&"+,Regular"Plus'
MARKS = '&LPlain&C&BToggled &UUnder&RAfter &K00FF00Green &K12'


def theme(minor="Georgia", major="Verdana"):
    fill = '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>'
    colours = "".join('<a:%s><a:srgbClr val="%s"/></a:%s>' % (slot, rgb, slot) for slot, rgb in zip(SLOTS, COLOURS))
    faces = "".join('<a:%sFont><a:latin typeface="%s"/><a:ea typeface=""/><a:cs typeface=""/></a:%sFont>' % (kind, face, kind)
                    for kind, face in (("major", major), ("minor", minor)))
    return (HEAD + '<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Probe"><a:themeElements>'
            '<a:clrScheme name="Probe">' + colours + '</a:clrScheme><a:fontScheme name="Probe">' + faces + '</a:fontScheme>'
            '<a:fmtScheme name="Probe"><a:fillStyleLst>' + fill * 3 + '</a:fillStyleLst><a:lnStyleLst>' + ('<a:ln w="9525">%s</a:ln>' % fill) * 3
            + '</a:lnStyleLst><a:effectStyleLst>' + '<a:effectStyle><a:effectLst/></a:effectStyle>' * 3 + '</a:effectStyleLst><a:bgFillStyleLst>'
            + fill * 3 + '</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>')


def styles(first, named):
    fonts = [first, *FONTS.values()] + ['<font><sz val="11"/><color theme="%d"/><name val="Arial"/></font>' % t for t in range(12)]
    fills = ['<fill><patternFill patternType="%s"/></fill>' % kind for kind in ("none", "gray125")]
    fills += ['<fill><patternFill patternType="solid"><fgColor theme="%d"/></patternFill></fill>' % ((t + 1) % 12) for t in range(12)]
    plain = len(FONTS) + 1
    xfs = ['<xf numFmtId="0" fontId="%d" fillId="%d" borderId="0" xfId="0" applyFont="1" applyFill="1"/>' % (i, 0 if i < plain else i - plain + 2)
           for i in range(len(fonts))]
    return (HEAD + '<styleSheet xmlns="%s"><fonts count="%d">%s</fonts><fills count="%d">%s</fills>' % (MAIN, len(fonts), "".join(fonts), len(fills), "".join(fills))
            + '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="%d">%s</cellXfs>' % (len(xfs), "".join(xfs))
            + ('<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>' if named else "") + '</styleSheet>')


def sheet(styled, view, header):
    rows, texts = [], ["Row 1", "Row 2", "Row 3", "Row 4", "Row 5"]
    texts += ["Font " + name for name in FONTS] + ["Theme %d" % t for t in range(12)] if styled else []
    for n, text in enumerate(texts):
        rows.append('<row r="%d"%s><c r="A%d"%s t="inlineStr"><is><t>%s</t></is></c></row>' % (
            n + 1, ' ht="30" customHeight="1"' if n == 3 else "", n + 1, ' s="%d"' % (n - 4) if n > 4 else "", text))
    return (HEAD + '<worksheet xmlns="%s">' % MAIN + ('<sheetViews><sheetView workbookViewId="0"/></sheetViews>' if view else "")
            + '<sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="1" width="40" customWidth="1"/></cols><sheetData>' + "".join(rows)
            + '</sheetData><pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/><pageSetup orientation="portrait"/>'
            '<headerFooter><oddHeader>' + header.replace("&", "&amp;") + '</oddHeader></headerFooter></worksheet>')


def write(path, first=FIRSTS["minor"], named=False, view=True, part=None, version=None, styled=True, header=HEADER):
    types = [("workbook", "sheet.main"), ("worksheets/sheet1", "worksheet")] + ([("styles", "styles")] if styled else [])
    links = [("worksheet", "worksheets/sheet1.xml")] + ([("styles", "styles.xml")] if styled else []) + ([("theme", "theme/theme1.xml")] if part else [])

    def rels(rows):
        return HEAD + '<Relationships xmlns="%srelationships">' % OPC + "".join(
            '<Relationship Id="rId%d" Type="%s/%s" Target="%s"/>' % (n + 1, OFFICE, kind, target) for n, (kind, target) in enumerate(rows)) + '</Relationships>'
    parts = {
        "[Content_Types].xml": HEAD + '<Types xmlns="%scontent-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>' % OPC
        + '<Default Extension="xml" ContentType="application/xml"/>'
        + "".join('<Override PartName="/xl/%s.xml" ContentType="%s%s+xml"/>' % (name, SHEETML, kind) for name, kind in types)
        + ('<Override PartName="/xl/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>' if part else "") + '</Types>',
        "_rels/.rels": rels([("officeDocument", "xl/workbook.xml")]),
        "xl/workbook.xml": HEAD + '<workbook xmlns="%s" xmlns:r="%s">%s<sheets><sheet name="Probe" sheetId="1" r:id="rId1"/></sheets></workbook>' % (
            MAIN, OFFICE, "" if version is None else '<workbookPr defaultThemeVersion="%s"/>' % version),
        "xl/_rels/workbook.xml.rels": rels(links),
        "xl/worksheets/sheet1.xml": sheet(styled, view, header)}
    if styled:
        parts["xl/styles.xml"] = styles(first, named)
    if part:
        parts["xl/theme/theme1.xml"] = part
    with zipfile.ZipFile(path + ".xlsx", "w", zipfile.ZIP_DEFLATED) as target:
        for name, text in parts.items():
            target.writestr(zipfile.ZipInfo(name, (2026, 12, 31, 0, 0, 0)), text)


def author(directory):
    def at(*words):
        return os.path.join(directory, "-".join(words))
    for part in (None, theme()):
        tag = "part" if part else "none"
        for first in ("plain", "minor", "major"):
            for named in (False, True):
                for view in (False, True):
                    write(at("decides", first, "named" if named else "unnamed", "view" if view else "noview", tag), FIRSTS[first], named, view, part)
        for version in VERSIONS:
            write(at("version", str(version), tag), part=part, version=version)
        for name, first in FIRSTS.items():
            write(at("first", name, tag), first, part=part, header=MARKS)
        write(at("nostyles", tag), part=part, styled=False)
    write(at("theme", "without-faces"), part=theme("", ""))


# name: what is asked of it. README.md of the fixture says the same in a table.
FIXTURES = {
    "input": {},
    "no-styles": {"styled": False},
    "version-2007": {"version": 124226, "part": theme()},
    "version-2013": {"version": 166925},
    "part": {"version": 153222, "part": theme()},
    "first-font": {"first": font(None, None, None, "<b/><strike/>", RED, '<u val="double"/>'), "header": MARKS},
}


def fixtures(directory):
    os.makedirs(STORE, exist_ok=True)
    for name, case in FIXTURES.items():
        write(os.path.join(directory, name), **case)
        shutil.copyfile(os.path.join(directory, name + ".xlsx"), os.path.join(STORE, name + ".xlsx"))


def export(directory):
    at = os.path.join(HERE, "fs03-headers.py")
    spec = importlib.util.spec_from_file_location("fs03_headers", at)
    headers = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(headers)
    return headers.export(directory)


def texts(path):
    """Per text of the first page: [text, baseline in printer pixels, font, size, colour, colour of the fill under it or None]."""
    import pymupdf
    page = pymupdf.open(path)[0]
    fills = [(d["rect"], "%02X%02X%02X" % tuple(round(255 * v) for v in d["fill"])) for d in page.get_drawings() if d.get("fill") and d["rect"].height > 5]
    for block in page.get_text("dict")["blocks"]:
        for line in block.get("lines", ()):
            for s in line["spans"]:
                if s["text"].strip():
                    x, y = s["origin"]
                    under = [colour for box, colour in fills if box.x0 <= x + 1 <= box.x1 and box.y0 <= y - 2 <= box.y1]
                    face = FACES.get(s["font"], s["font"].split(",")[0])
                    yield [s["text"].strip(), round(y / PIXEL), face, round(s["size"], 1), "%06X" % s["color"], under[-1] if under else None]


def answers(directory):
    with open(os.path.join(STORE, "excel.json"), "w", encoding="utf-8", newline="\n") as target:
        target.write('{"build":"%s","workbooks":{\n%s\n}}\n' % (BUILD, ",\n".join(
            '"%s":[\n%s\n]' % (name, ",\n".join(json.dumps(row, separators=(",", ":")) for row in texts(os.path.join(directory, name + ".pdf")))) for name in FIXTURES)))


def read(directory, wanted):
    for file in sorted(f for f in os.listdir(directory) if f.endswith(".pdf")):
        if not wanted or file[:-4] in wanted:
            print("== " + file[:-4])
            for text, y, face, size, colour, under in texts(os.path.join(directory, file)):
                print("%5d  %-26s %-24s %4.1f  %s on %s" % (y, text, face, size, colour, under))


if __name__ == "__main__":
    if len(sys.argv) < 3 or sys.argv[1] not in ("author", "export", "read", "fixtures", "answers"):
        sys.exit(__doc__)
    os.makedirs(sys.argv[2], exist_ok=True)
    if sys.argv[1] == "read":
        sys.exit(read(sys.argv[2], sys.argv[3:]))
    sys.exit({"author": author, "export": export, "fixtures": fixtures, "answers": answers}[sys.argv[1]](sys.argv[2]))
