"""FS-03 sections 2, 3 and 7: the grid Excel PRINTS. Author the probe workbooks, read the exports.

The other half is `fs03-printed-grid.ps1`, which opens each workbook in Excel and exports it. The
packages are written here byte by byte rather than by Excel, because the question is what Excel does
with a width a FILE states, and an Excel-authored file only ever states widths Excel would write.

    python -I fs03-printed-grid.py author <dir> [<group> ...]   # writes <dir>/<name>.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir>           # writes <name>.pdf and <name>.json
    python fs03-printed-grid.py read <dir> [<name-prefix>]   # prints the printed pitches
    python fs03-printed-grid.py fixture <dir>                # prints Excel's answers for LAY/printed-grid
    python fs03-printed-grid.py template-fonts <dir>         # prints Excel's answers for LAY/template-fonts
    python fs03-printed-grid.py number-room <dir>            # prints Excel's answers for LAY/number-room
    python fs03-printed-grid.py check <dir>                  # Excel's columns, rows and lines against Windows' pixels
    python fs03-printed-grid.py hash <dir>                   # which columns show a number, which print ####
    python fs03-printed-grid.py scales <dir>                 # the scale Excel fitted each sheet of fit-*.xlsx to
    python fs03-printed-grid.py table <dir>                  # writes spec/fonts/excel-line-metrics.txt
    python fs03-printed-grid.py printer                      # the same table over the lines it has; a family that is new in
                                                             # LINE_FAMILIES gets its own by Windows' pixels
    python fs03-printed-grid.py advances <dir>               # each letter Excel printed in advances.pdf against that rule

Every sheet prints its gridlines, so a column edge is a painted line. Excel paints each of them on the
600-dpi grid of the PDF printer, and `read` prints the distances in that unit: 1 device pixel is
0.12 pt. `read` compares each column with `round(width * MDW600)`, where MDW600 is GDI's own maximum
digit advance of the Normal font at 600 dpi.

Requires PyMuPDF for `read`. Dev-time tooling: no gate depends on it.
"""

import ctypes
import json
import os
import re
import struct
import sys
import unicodedata
import zipfile
from xml.sax.saxutils import escape

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG = "http://schemas.openxmlformats.org/package/2006"
LF = chr(10)
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

# Widths a real file states (the Excel-written x.7109375 family), whole and awkward ones, and very
# narrow ones, in the order of the columns.
WIDTHS = [
    10.7109375, 8.7109375, 9.140625, 8.43, 1.0, 2.0, 0.5, 0.1, 0.25, 3.0, 3.7109375, 5.28515625,
    12.0, 12.5703125, 13.0, 13.28515625, 15.7109375, 17.140625, 20.0, 20.7109375, 25.5, 7.85546875,
    6.42578125, 4.9, 4.95, 11.11, 11.12, 11.13, 11.14, 11.15, 30.0, 33.33, 40.7109375, 2.7109375,
    1.7109375, 14.3, 16.6, 18.9, 22.2, 9.0,
]


def attributes(pairs):
    return "".join(' %s="%s"' % (k, escape(str(v), {'"': "&quot;"})) for k, v in pairs.items())


def column_letters(index):
    text = ""
    while index:
        index, rest = divmod(index - 1, 26)
        text = chr(65 + rest) + text
    return text


def font_xml(font):
    if isinstance(font, str):
        return font
    name, size, *rest = font
    slope = rest[0] if rest else ""
    return "<font>%s%s<sz val=\"%s\"/><name val=\"%s\"/></font>" % (
        "<b/>" if "b" in slope else "", "<i/>" if "i" in slope else "", size, escape(name))


class Markup(str):
    """The inside of an `is` element: rich text runs."""


class Sheet:
    """One worksheet: `cols` as (min, max, attributes), `rows` as {row: (attributes, {column: cell})}."""

    def __init__(self, name, cols=(), rows=None, fmt=None, setup=None, margins=0.7, options=None,
                 fit=False, breaks="", merges=(), view=True):
        self.name, self.cols, self.rows = name, cols, rows or {}
        self.fmt, self.setup, self.margins = fmt, setup or {}, margins
        self.options = {"gridLines": 1} if options is None else options
        self.fit, self.breaks, self.merges, self.view = fit, breaks, merges, view

    def xml(self):
        out = [HEAD, '<worksheet xmlns="%s" xmlns:r="%s" xmlns:mc="%s" xmlns:x14ac="%s" mc:Ignorable="x14ac">' % (
            MAIN, REL, MC, X14AC)]
        if self.fit:
            out.append('<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>')
        if self.view:
            out.append('<sheetViews><sheetView workbookViewId="0"/></sheetViews>')
        if self.fmt:
            out.append("<sheetFormatPr%s/>" % attributes(self.fmt))
        if self.cols:
            out.append("<cols>")
            for low, high, extra in self.cols:
                out.append('<col min="%d" max="%d"%s/>' % (low, high, attributes(extra)))
            out.append("</cols>")
        out.append("<sheetData>")
        for index in sorted(self.rows):
            extra, cells = self.rows[index]
            out.append('<row r="%d"%s>' % (index, attributes(extra)))
            for column in sorted(cells):
                value, style = cells[column]
                ref = "%s%d" % (column_letters(column), index)
                if value is None:
                    out.append('<c r="%s" s="%d"/>' % (ref, style))
                elif isinstance(value, Markup):
                    out.append('<c r="%s" s="%d" t="inlineStr"><is>%s</is></c>' % (ref, style, value))
                elif isinstance(value, (int, float)):
                    out.append('<c r="%s" s="%d"><v>%s</v></c>' % (ref, style, value))
                else:
                    out.append('<c r="%s" s="%d" t="inlineStr"><is><t xml:space="preserve">%s</t></is></c>'
                               % (ref, style, escape(value).replace("\n", "&#10;")))
            out.append("</row>")
        out.append("</sheetData>")
        if self.merges:
            out.append("<mergeCells>%s</mergeCells>" % "".join('<mergeCell ref="%s"/>' % m for m in self.merges))
        if self.options:
            out.append("<printOptions%s/>" % attributes(self.options))
        m = self.margins
        out.append('<pageMargins left="%s" right="%s" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>' % (m, m))
        setup = {"paperSize": 9, "orientation": "portrait"}
        setup.update(self.setup)
        out.append("<pageSetup%s/>" % attributes(setup))
        out.append(self.breaks)
        out.append("</worksheet>")
        return "".join(out)


def styles_xml(fonts, style_xfs=(0,), cell_xfs=((0, ""),), normal_xf=0, cell_styles=True, borders=(), formats=()):
    """`style_xfs` are font ids, `cell_xfs` are (font id, alignment markup[, border id[, fill id[, format]]]).

    `formats` are number formats; a cell names one by its place in the list, counted from 1.
    """
    out = [HEAD, '<styleSheet xmlns="%s">' % MAIN]
    if formats:
        out.append('<numFmts count="%d">%s</numFmts>' % (len(formats), "".join(
            '<numFmt numFmtId="%d" formatCode="%s"/>' % (200 + i, escape(f, {'"': "&quot;"})) for i, f in enumerate(formats))))
    out.append('<fonts count="%d">%s</fonts>' % (len(fonts), "".join(font_xml(f) for f in fonts)))
    solid = '<fill><patternFill patternType="solid"><fgColor rgb="FF%s"/></patternFill></fill>'
    out.append('<fills count="4"><fill><patternFill patternType="none"/></fill>'
               '<fill><patternFill patternType="gray125"/></fill>%s%s</fills>' % (solid % "FF0000", solid % "0000FF"))
    borders = ("<left/><right/><top/><bottom/><diagonal/>",) + tuple(borders)
    out.append('<borders count="%d">%s</borders>' % (len(borders), "".join("<border>%s</border>" % b for b in borders)))
    out.append('<cellStyleXfs count="%d">%s</cellStyleXfs>' % (len(style_xfs), "".join(
        '<xf numFmtId="0" fontId="%d" fillId="0" borderId="0"/>' % f for f in style_xfs)))
    out.append('<cellXfs count="%d">' % len(cell_xfs))
    for font, alignment, *more in cell_xfs:
        border, fill, number = (more + [0, 0, 0])[:3]
        out.append('<xf numFmtId="%d" fontId="%d" fillId="%d" borderId="%d" xfId="%d" applyFont="1"%s%s%s%s' % (
            199 + number if number else 0, font, fill, border, normal_xf, ' applyNumberFormat="1"' if number else "",
            ' applyBorder="1"' if border else "", ' applyFill="1"' if fill else "",
            ' applyAlignment="1">%s</xf>' % alignment if alignment else "/>"))
    out.append("</cellXfs>")
    if cell_styles:
        out.append('<cellStyles count="1"><cellStyle name="Normal" xfId="%d" builtinId="0"/></cellStyles>' % normal_xf)
    out.append("</styleSheet>")
    return "".join(out)


# What Excel itself writes; a file without it was written by some other program.
FILE_VERSION = '<fileVersion appName="xl" lastEdited="7" lowestEdited="7" rupBuild="%s"/>'
X14AC = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac"
MC = "http://schemas.openxmlformats.org/markup-compatibility/2006"


def write_book(directory, name, sheets, styles, head=""):
    types = ['<Override PartName="/xl/worksheets/sheet%d.xml" ContentType="application/vnd.openxmlformats-'
             'officedocument.spreadsheetml.worksheet+xml"/>' % (i + 1) for i in range(len(sheets))]
    parts = {
        "[Content_Types].xml": HEAD + '<Types xmlns="%s/content-types">' % PKG
        + '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        + '<Default Extension="xml" ContentType="application/xml"/>'
        + '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.'
          'spreadsheetml.sheet.main+xml"/>'
        + '<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.'
          'spreadsheetml.styles+xml"/>' + "".join(types) + "</Types>",
        "_rels/.rels": HEAD + '<Relationships xmlns="%s/relationships"><Relationship Id="rId1" Type="%s/'
                              'officeDocument" Target="xl/workbook.xml"/></Relationships>' % (PKG, REL),
        "xl/workbook.xml": HEAD + '<workbook xmlns="%s" xmlns:r="%s">%s<sheets>%s</sheets></workbook>' % (
            MAIN, REL, head, "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (escape(s.name), i + 1, i + 1)
                               for i, s in enumerate(sheets))),
        "xl/_rels/workbook.xml.rels": HEAD + '<Relationships xmlns="%s/relationships">%s'
            '<Relationship Id="rId%d" Type="%s/styles" Target="styles.xml"/></Relationships>' % (
                PKG, "".join('<Relationship Id="rId%d" Type="%s/worksheet" Target="worksheets/sheet%d.xml"/>'
                             % (i + 1, REL, i + 1) for i in range(len(sheets))), len(sheets) + 1, REL),
        "xl/styles.xml": styles,
    }
    for i, sheet in enumerate(sheets):
        parts["xl/worksheets/sheet%d.xml" % (i + 1)] = sheet.xml()
    path = os.path.join(directory, name + ".xlsx")
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as package:
        for part, text in parts.items():
            package.writestr(zipfile.ZipInfo(part, (2000, 1, 1, 0, 0, 0)), text.encode("utf-8"))
    return path


def stated(widths):
    return [(i + 1, i + 1, {"width": w, "customWidth": 1}) for i, w in enumerate(widths)]


def one_row(count, style=0):
    return {1: ({}, {c: (c, style) for c in range(1, count + 1)})}


def width_sheets():
    """The stated widths, the default column three ways, and base counts, on A4 with nothing scaled."""
    return [
        Sheet("W", stated(WIDTHS), one_row(len(WIDTHS)), {"defaultRowHeight": 15}),
        Sheet("D", (), one_row(12), {"defaultRowHeight": 15}),
        Sheet("D9", (), one_row(12), {"defaultRowHeight": 15, "defaultColWidth": 9.140625}),
        Sheet("D12", (), one_row(12), {"defaultRowHeight": 15, "defaultColWidth": 12.5}),
        Sheet("B10", (), one_row(12), {"defaultRowHeight": 15, "baseColWidth": 10}),
        Sheet("B3", (), one_row(12), {"defaultRowHeight": 15, "baseColWidth": 3}),
        Sheet("B20", (), one_row(12), {"defaultRowHeight": 15, "baseColWidth": 20}),
        Sheet("N", (), one_row(12)),
    ]


OTHER_FAMILIES = [
    "Tahoma", "Georgia", "Courier New", "Trebuchet MS", "Garamond", "Arial Narrow", "Consolas", "Microsoft Sans Serif",
    "MS Sans Serif", "Book Antiqua", "SimSun", "MS PGothic", "Malgun Gothic", "PMingLiU", "Yu Gothic", "Meiryo", "Gulim",
    "Microsoft YaHei", "Dotum", "MS Gothic", "SimHei", "Lucida Sans Unicode", "Palatino Linotype", "Franklin Gothic Medium",
    "\u5b8b\u4f53", "\uff2d\uff33 \uff30\u30b4\u30b7\u30c3\u30af", "\ub9d1\uc740 \uace0\ub515",
    "\u65b0\u7d30\u660e\u9ad4", "\u6e38\u30b4\u30b7\u30c3\u30af", "\ub3cb\uc6c0", "\uad74\ub9bc",
    "\u5fae\u8f6f\u96c5\u9ed1", "Arial Cyr", "Geneva", "Frutiger 45 Light", "No Such Face"]
FAMILIES = ["Calibri", "Arial", "Times New Roman", "Cambria", "Segoe UI", "Verdana", "Aptos", "Aptos Narrow",
            "Century Gothic"]


def book_name(font):
    name, size, *rest = font
    return "w-%s-%s%s" % (name.replace(" ", "").lower(), size, "-" + rest[0] if rest and rest[0] else "")


def author(directory, groups):
    os.makedirs(directory, exist_ok=True)

    def want(group):
        return not groups or group in groups

    if want("widths"):
        for font in [("Calibri", 11), ("Arial", 10), ("Arial", 11), ("Aptos", 11), ("Times New Roman", 12)]:
            write_book(directory, book_name(font), width_sheets(), styles_xml([font]))
    if want("sweep"):
        for family in FAMILIES:
            for size in (8, 9, 10, 11, 12, 13, 14, 16, 18, 20):
                for slope in ("", "b", "i"):
                    if slope and size not in (10, 11, 12, 14):
                        continue
                    font = (family, size, slope)
                    write_book(directory, book_name(font), width_sheets()[:2], styles_xml([font]))
        # Families fewer files use, and the names a Chinese, Japanese, Korean or Taiwanese Excel writes.
        for i, family in enumerate(OTHER_FAMILIES):
            for size in (8, 9, 10, 11, 12, 14):
                write_book(directory, "x-%02d-%d" % (i, size), width_sheets()[:2], styles_xml([(family, size)]))
    if want("faces"):
        # The fonts that `sweep` leaves out: each of a template in every slope, and of the others the slopes that were never asked.
        for family in LINE_FAMILIES:
            asked = family in FAMILIES or family in OTHER_FAMILIES
            whole = family in TEMPLATE_FAMILIES or family == "Gill Sans MT"
            for slope in ("", "b", "i", "bi"):
                sizes = (8, 9, 10, 11, 12, 14, 16) if whole and not slope else (11, 12) if whole else (11,)
                for size in () if family in FAMILIES and slope != "bi" or asked and not slope else sizes:
                    write_book(directory, book_name((family, size, slope)), width_sheets()[:1], styles_xml([(family, size, slope)]))
    if want("scale"):
        sheets = []
        for s in (100, 99, 97, 95, 92, 90, 87, 85, 83, 80, 77, 75, 72, 70, 67, 65, 62, 60, 57, 55, 52, 50, 47, 45,
                  42, 40, 35, 30, 25, 20, 15, 10, 105, 110, 120, 125, 130, 150, 175, 200, 300, 400):
            rows = one_row(len(WIDTHS))
            for r in range(2, 12):
                rows[r] = ({"ht": 10 + r * 1.3, "customHeight": 1}, {1: (r, 0)})
            sheets.append(Sheet("S%d" % s, stated(WIDTHS), rows, {"defaultRowHeight": 15}, {"scale": s}))
        for font in [("Calibri", 11), ("Arial", 10)]:
            write_book(directory, "scale-" + book_name(font)[2:], sheets, styles_xml([font]))
    if want("normal"):
        # Which font is "Normal"? Every candidate is a different one.
        fonts = [("Verdana", 14), ("Times New Roman", 8), ("Calibri", 11), ("Arial", 10)]
        variants = {
            "normal-xf0": dict(style_xfs=(1,), cell_xfs=((2, ""),), normal_xf=0),
            "normal-xf1": dict(style_xfs=(1, 3), cell_xfs=((2, ""),), normal_xf=1),
            "normal-nostyles": dict(style_xfs=(1,), cell_xfs=((2, ""),), normal_xf=0, cell_styles=False),
            "normal-control": dict(style_xfs=(0,), cell_xfs=((0, ""),), normal_xf=0),
        }
        for name, how in variants.items():
            write_book(directory, name, width_sheets()[:2] + width_sheets()[-1:], styles_xml(fonts, **how))
    if want("rows"):
        write_rows(directory)
    if want("viewless"):
        write_viewless(directory)
    if want("fit-scale"):
        write_fit_scale(directory)
    if want("dense"):
        for font in [("Calibri", 11), ("Arial", 10)]:
            dense = {k: ({"ht": round(k * 0.05, 2), "customHeight": 1}, {1: (k, 0)}) for k in range(1, 500)}
            write_book(directory, "dense-" + book_name(font)[2:],
                       [Sheet("Dense", (), dense, {"defaultRowHeight": 15})], styles_xml([font]))
    if want("pages"):
        write_pages(directory)
    if want("more"):
        write_more(directory)
    if want("heads"):
        write_heads(directory)
    if want("wrap"):
        write_wrap(directory)
    if want("hash"):
        write_hash(directory)
        write_hash_scaled(directory)
        write_hash_shapes(directory)
        write_hash_short(directory)
        write_hash_general(directory)
        write_hash_small(directory)
        write_hash_slanted(directory)
    if want("number-room"):
        write_number_room(directory)
    if want("fixture"):
        write_fixture(directory)
    if want("template-fonts"):
        write_template_fonts(directory)
    if want("budget"):
        write_budget(directory)
    if want("fit"):
        write_fit(directory)
    if want("turned-numbers"):
        write_turned_numbers(directory)
    if want("lines"):
        write_lines(directory)
    if want("version"):
        write_versions(directory)
    if want("advances"):
        write_advances(directory)


WRAP = '<alignment wrapText="1"/>'


# Without Tw Cen MT Condensed: its columns are right at once, but the face that is drawn for it is a third wider, and would
# be cut in them.
TEMPLATE_FAMILIES = ["Franklin Gothic Book", "Franklin Gothic Demi", "Tw Cen MT", "Century Schoolbook",
                     "Posterama", "Avenir Next LT Pro", "Univers", "Seaford", "Neue Haas Grotesk Text Pro", "Arial Nova",
                     "Arial Nova Light"]
LINE_FAMILIES = FAMILIES + [
    "Calibri Light", "Tahoma", "Georgia", "Courier New", "Trebuchet MS", "Garamond", "Arial Narrow", "Consolas",
    "Microsoft Sans Serif", "Book Antiqua", "Bookman Old Style", "Lucida Sans Unicode", "Palatino Linotype",
    "Candara", "Corbel", "Constantia", "Franklin Gothic Medium", "Comic Sans MS", "Segoe UI Light",
    "SimSun", "MS PGothic", "Malgun Gothic", "PMingLiU", "Microsoft YaHei", "Yu Gothic", "Meiryo", "Gulim",
    "Arial Black", "Impact", "Aptos Display", "No Such Face", "Dotum", "SimHei", "MS Gothic", "MS UI Gothic", "Batang",
    "MS Sans Serif", "Lucida Sans Typewriter", "Lucida Sans", "Lucida Console", "Webdings", "Wingdings", "Symbol",
    "Gill Sans MT", "Century", "Rockwell", "Segoe UI Semibold",
    # What Microsoft's own templates and the themes of Office are written in besides. From Posterama on Office fetches them
    # when a workbook asks for them, each face by itself.
    *TEMPLATE_FAMILIES]
LINE_SIZES = [6, 7, 8, 8.5, 9, 9.5, 10, 10.5, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 24, 26, 28, 32, 36, 48, 72]


def write_lines(directory):
    """The height of one line and the part of it below the baseline, for every font a row may hold.

    The Normal font is 2 pt, so that it never decides. In `D` every row also holds a block of 2 pt lines that
    stands far above the baseline: the row is then as high as that block plus the descent of the font asked.
    """
    for part in range(0, len(LINE_FAMILIES), 10):
        asked = [(f, s, slope) for f in LINE_FAMILIES[part:part + 10] for s in LINE_SIZES
                 for slope in (("", "b", "i", "bi") if f in (*FAMILIES, *TEMPLATE_FAMILIES) else ("", "b"))]
        fonts = [("Calibri", 2)] + asked
        xfs = [(0, ""), (0, WRAP)] + [(i + 1, "") for i in range(len(asked))]
        tall = LF.join(["x"] * 60)
        write_book(directory, "lines-%d" % (part // 10), [
            Sheet("L", (), {i + 1: ({}, {1: ("Ag", i + 2)}) for i in range(len(asked))}, None),
            Sheet("D", (), {i + 1: ({}, {1: ("Ag", i + 2), 2: (tall, 1)}) for i in range(len(asked))}, None),
        ], styles_xml(fonts, cell_xfs=xfs))
        with open(os.path.join(directory, "lines-%d.fonts" % (part // 10)), "w", encoding="utf-8") as f:
            json.dump(asked, f)


def write_pages(directory):
    """How much goes on a page: hundreds of columns and rows a few device pixels wide, each filled red or blue."""
    sheets = []
    for name, options, setup, more in [
            ("Plain", {}, {}, {}), ("Grid", {"gridLines": 1}, {}, {}), ("Head", {"headings": 1}, {}, {}),
            ("GridHead", {"gridLines": 1, "headings": 1}, {}, {}),
            ("Plain50", {}, {"scale": 50}, {}), ("Grid50", {"gridLines": 1}, {"scale": 50}, {}),
            ("Plain73", {}, {"scale": 73}, {}), ("Grid73", {"gridLines": 1}, {"scale": 73}, {}),
            ("Plain200", {}, {"scale": 200}, {}),
            ("Centre", {"horizontalCentered": 1, "verticalCentered": 1}, {}, {"few": 1}),
            ("CentreGrid", {"horizontalCentered": 1, "verticalCentered": 1, "gridLines": 1}, {}, {"few": 1}),
            ("CentreHead", {"horizontalCentered": 1, "verticalCentered": 1, "headings": 1}, {}, {"few": 1})]:
        wide, high = (300, 300) if more else (2600, 3200)
        rows = {r: ({"ht": 0.5, "customHeight": 1}, {1: (None, 1 + r % 2)}) for r in range(1, high + 1)}
        rows[1] = (rows[1][0], {c: (None, 1 + c % 2) for c in range(1, wide + 1)})
        page = {"paperSize": 1}
        page.update(setup)
        sheets.append(Sheet(name, [(1, wide, {"width": 0.1, "customWidth": 1})], rows, {"defaultRowHeight": 15}, page,
                            options=options))
    write_book(directory, "pages", sheets, styles_xml([("Calibri", 11)], cell_xfs=((0, ""), (0, "", 0, 2), (0, "", 0, 3))))


WRAP_FONTS = [("Calibri", 11), ("Arial", 10), ("Times New Roman", 12), ("Aptos Narrow", 11), ("Calibri", 9), ("Verdana", 10)]
WRAP_WIDTHS = [6, 8.43, 9.7109375, 12, 15.5703125, 18, 21.2, 27, 35.7109375, 50]


def sentences():
    """Forty sentences of 3 to 60 common words, the same on every run."""
    import random
    chance = random.Random(1890)
    words = ("the a of to and in is it for on with as at by this that from be are was not or an will can all has have "
             "report total amount invoice customer delivery quantity price description number quarter annual budget "
             "project manager department responsible information available approximately international").split()
    return [" ".join(chance.choice(words) for _ in range(3 + i + i // 2)) for i in range(40)]


FIXTURE = [("input", ("Calibri", 11)), ("input-arial-10", ("Arial", 10)), ("input-arial-11", ("Arial", 11)),
           ("input-aptos-11", ("Aptos", 11)), ("input-times-new-roman-12", ("Times New Roman", 12))]


def write_fixture(directory):
    """The five workbooks of spec/fixtures/LAY/printed-grid, one per grid font."""
    widths = [10.7109375, 8.7109375, 3.7109375, 12.5703125, 15.7109375, 20.0, 1.0, 0.5, 11.12, 7.85546875, 33.33, 2.0]
    heights = [15, 14.4, 20, 12.75, 30.05, 7.5, 1, 18, 33.3, 60, 45.45, 12, 100]
    for name, font in FIXTURE:
        fonts = [font, ("Calibri", 18), ("Calibri", 8), ("Verdana", 10), ("Times New Roman", 11)]
        xfs = [(0, ""), (0, WRAP), (1, ""), (2, WRAP), (2, '<alignment vertical="top" wrapText="1"/>'), (3, ""), (4, WRAP),
               (1, '<alignment vertical="center"/>')]
        three = LF.join(["Ag"] * 3)
        fitted = {
            1: ({}, {1: ("plain", 0)}), 2: ({"ht": 60}, {1: ("a stored height that is not kept", 0)}),
            3: ({"ht": 8}, {1: ("nor is a low one", 0)}), 4: ({}, {1: (three, 1)}), 5: ({}, {1: (three, 0)}),
            6: ({}, {1: ("Ag", 2)}), 7: ({}, {1: ("plain", 0), 2: (None, 2)}), 8: ({}, {1: (three, 3)}),
            9: ({}, {1: (three, 4)}), 10: ({}, {1: ("Ag", 5)}), 11: ({}, {1: (three, 6)}),
            12: ({"s": 2, "customFormat": 1}, {}), 13: ({}, {1: ("one long text that has to wrap in this column", 1)}),
            14: ({}, {2: ("a.long.word@without.spaces/that/does/not/fit", 1)}), 15: ({"thickBot": 1}, {1: ("thick", 0)}),
            16: ({"thickTop": 1, "thickBot": 1}, {1: ("thick", 0)}), 17: ({}, {1: ("Ag", 7)}),
            18: ({}, {3: (three, 1)}), 20: ({}, {1: ("after a row nobody states", 0)}),
        }
        sheets = [
            Sheet("Columns", stated(widths), one_row(len(widths)), None, {"paperSize": 1}),
            Sheet("Default", (), one_row(10), {"defaultRowHeight": 20}, {"paperSize": 1}),
            Sheet("DefaultStated", (), one_row(10), {"defaultRowHeight": 20, "customHeight": 1, "defaultColWidth": 12.5},
                  {"paperSize": 1}),
            Sheet("Base", (), one_row(10), {"defaultRowHeight": 15, "baseColWidth": 12}, {"paperSize": 1}),
            Sheet("Rows", (), {i + 1: ({"ht": h, "customHeight": 1}, {1: (i, 0)}) for i, h in enumerate(heights)},
                  {"defaultRowHeight": 15}, {"paperSize": 1}),
            Sheet("Viewless", (), {i + 1: ({"ht": h, "customHeight": 1} if i % 3 else {}, {1: (i, 0)}) for i, h in enumerate(heights)},
                  {"defaultRowHeight": 18, "customHeight": 1}, {"paperSize": 1}, view=False),
            Sheet("Fitted", [(1, 1, {"width": 20, "customWidth": 1}), (2, 2, {"width": 9, "customWidth": 1}),
                             (3, 3, {"width": 9, "customWidth": 1, "hidden": 1})], fitted, {"defaultRowHeight": 15},
                  {"paperSize": 1}),
            Sheet("Wrapped", stated([10.7109375, 15.5703125, 27]),
                  {r + 1: ({}, {1 + r % 3: (t, 1)}) for r, t in enumerate(sentences())}, {"defaultRowHeight": 15},
                  {"paperSize": 1}),
        ]
        write_book(directory, name, sheets, styles_xml(fonts, cell_xfs=xfs))


TEMPLATE_FONTS = [("input" if family == "Gill Sans MT" else "input-" + family.replace(" ", "-").lower(), (family, size)) for family, size in [
    ("Gill Sans MT", 11), ("Franklin Gothic Book", 11), ("Franklin Gothic Demi", 11), ("Tw Cen MT", 11), ("Posterama", 9),
    ("Avenir Next LT Pro", 11), ("Univers", 11), ("Century Schoolbook", 11), ("Seaford", 11),
    ("Neue Haas Grotesk Text Pro", 11), ("Arial Nova", 11), ("Arial Nova Light", 11)]]
TEMPLATE_WORDS = "Advertisement Advertisement"


def write_template_fonts(directory):
    """The workbooks of spec/fixtures/LAY/template-fonts, one per font of Microsoft's templates: all in that one font."""
    widths = [10.7109375, 3.7109375, 12.5703125, 20.0, 0.5, 11.12, 7.85546875, 1.0, 9.0]
    heights = [15, 14.4, 30.05, 7.5, 45.45, 12, 100]
    sizes = [(size, slope) for slope in ("", "b", "i", "bi") for size in (8, 11, 16)] + [(s, "") for s in (7.5, 9, 10, 12, 14, 20, 24)]
    for name, (family, size) in TEMPLATE_FONTS:
        fonts = [(family, size)] + [(family, s, slope) for s, slope in sizes]
        xfs = [(0, ""), (0, WRAP)] + [(i + 1, a) for i in range(len(sizes)) for a in ("", WRAP)]
        words = {i + 1: ({}, {1: (TEMPLATE_WORDS, 2 + 2 * i)}) for i in range(len(sizes))}
        words |= {len(sizes) + 1 + i // 2: ({}, {1: (LF.join([TEMPLATE_WORDS] * 3), 3 + 2 * i)}) for i in range(0, 12, 2)}
        write_book(directory, name, [
            Sheet("Columns", stated(widths), one_row(len(widths) + 1), None, {"paperSize": 1}),
            Sheet("Rows", (), {i + 1: ({"ht": h, "customHeight": 1}, {1: (i, 0)}) for i, h in enumerate(heights)}, None, {"paperSize": 1}),
            Sheet("Words", [(1, 1, {"width": 60, "customWidth": 1})], words, None, {"paperSize": 1}),
            Sheet("Wrapped", stated([10.7109375, 15.5703125, 27]),
                  {r + 1: ({}, {1 + r % 3: (text, 1 if r % 4 else 11)}) for r, text in enumerate(sentences()[:28])},
                  None, {"paperSize": 1}),
        ], styles_xml(fonts, cell_xfs=xfs))


def template_font_answers(directory):
    """The same of LAY/template-fonts, and of each line of its third sheet how far its second word begins from its first."""
    import pymupdf
    answer = fixture_answers(directory, TEMPLATE_FONTS)
    for name, _ in TEMPLATE_FONTS:
        book = answer["workbooks"][name + ".xlsx"]
        first = book["sheets"]["Columns"] + book["sheets"]["Rows"]
        with pymupdf.open(os.path.join(directory, name + ".pdf")) as document:
            lines = [[c for span in line["spans"] for c in span["chars"]]
                     for page in document.pages(first, first + book["sheets"]["Words"])
                     for block in page.get_text("rawdict")["blocks"] for line in block.get("lines", [])]
        starts = [[c["origin"][0] for c in line if c["c"] == TEMPLATE_WORDS[0]] for line in lines]
        book["words"] = [round((at[1] - at[0]) / UNIT[0]) for at in starts if at]
    return answer


def fixture_answers(directory, books=FIXTURE):
    """What Excel printed of the fixture: every gridline of every page, in printer pixels from the paper's corner."""
    import pymupdf
    answer = {"build": None, "unitPt": 0.12, "workbooks": {}}
    for name, _ in books:
        side = load(directory, name + ".json")
        answer["build"] = side["build"]
        pages = []
        with pymupdf.open(os.path.join(directory, name + ".pdf")) as document:
            for page in document:
                columns, rows, heavy = printed_edges(page)
                pages.append({"columns": columns, "rows": rows, "outline": [round(v) for v in heavy[0][:2]]})
        answer["workbooks"][name + ".xlsx"] = {
            "sheets": {s["name"]: s["pages"] for s in side["sheets"]}, "pages": pages}
    return answer


def write_budget(directory):
    """The last column (row) that still goes on a page: blocks a few printer pixels wider each time."""
    def columns(px):  # display pixels to a stored width, Calibri 11
        return (px * 256 // 13 + 1) / 256

    def printed(px):
        return int(px * 47 / 13 + 0.5)

    for paper, (wide, high) in {1: (4260, 5700), 9: (4120, 6115)}.items():
        for name, options in (("plain", {}), ("grid", {"gridLines": 1}), ("head", {"headings": 1})):
            sheets = []
            for count in (2, 9, 40):
                each = int((wide - 60) / count * 13 / 47)
                for last in range(1, 1200):
                    total = (count - 1) * printed(each) + printed(last)
                    if wide - 26 <= total + 0 * high <= wide + 4 or (name == "head" and wide - 220 <= total <= wide - 160):
                        cols = [(1, count - 1, {"width": columns(each), "customWidth": 1}),
                                (count, count, {"width": columns(last), "customWidth": 1})]
                        sheets.append(Sheet("C%d-%d" % (count, total), cols, {1: ({}, {1: (1, 0), count: (1, 0)})}, None,
                                            {"paperSize": paper}, options=options))
            if sheets:
                write_book(directory, "budget-%s-%d" % (name, paper), sheets, styles_xml([("Calibri", 11)]))


def write_wrap(directory):
    """How many lines a sentence takes when Excel fits the row: one text to a row, one width to a sheet."""
    texts = sentences()
    for i, font in enumerate(WRAP_FONTS):
        write_book(directory, "wrap-%d" % i, [
            Sheet("W%d" % n, stated([width]), {r + 1: ({}, {1: (t, 1)}) for r, t in enumerate(texts)}, {"defaultRowHeight": 15})
            for n, width in enumerate(WRAP_WIDTHS)], styles_xml([font], cell_xfs=[(0, ""), (0, WRAP)]))
    aligned = ['horizontal="left"', 'horizontal="center"', 'horizontal="right"', 'horizontal="left" indent="1"',
               'horizontal="left" indent="3"', 'horizontal="right" indent="2"', 'horizontal="justify"', 'vertical="top"']
    write_book(directory, "wrap-aligned", [
        Sheet("A%d-%d" % (a, n), stated([width]), {r + 1: ({}, {1: (t, a + 1)}) for r, t in enumerate(texts)},
              {"defaultRowHeight": 15})
        for a in range(len(aligned)) for n, width in enumerate([10.7109375, 15.5703125, 27])],
        styles_xml([("Calibri", 11)], cell_xfs=[(0, "")] + [(0, '<alignment wrapText="1" %s/>' % a) for a in aligned]))


HASH_TAILS = ["", "i", "l", ".", "-", ",", "8", "m", "W", "%", "$", "(", ")", "/", ":", " ", "ii", "il.", "E+", "mi"]
HASH_FORMATS = ['0"%s"' % tail if tail else "0" for tail in HASH_TAILS] + [
    "#,##0.00", "#,##0.00_);(#,##0.00)", '_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)', '"$"#,##0', "yyyy-mm-dd",
    "0.00E+00", "0.0%", "_W0"]
HASH_VALUES = [1234567] * len(HASH_TAILS) + [12345.67, 1234.56, 1234.56, 123456, 44927, 12345, 1.2345, 123456]
HASH_SHEETS = [("General", 0, "", {}), ("Left", 0, 'horizontal="left"', {}), ("Centre", 0, 'horizontal="center"', {}),
               ("Indent", 0, 'horizontal="right" indent="1"', {}), ("Wrap", 0, 'wrapText="1"', {}),
               ("Big", 1, "", {}), ("Scaled", 0, "", {"scale": 60})]


def write_hash(directory):
    """Which numbers print as ####: a number of about eight digits to a row, a column one display pixel wider each time."""
    for i, (family, size) in enumerate(WRAP_FONTS):
        fonts = [(family, size), ("Calibri", 14, "b")]
        for name, font, alignment, setup in HASH_SHEETS:
            digit = gdi_metrics(fonts[font][0], pixels(fonts[font][1], DISPLAY), (fonts[font] + ("",))[2])[0]
            grid = gdi_metrics(family, pixels(size, DISPLAY))[0]
            first = 7 * digit
            widths = [(px * 256 // grid + 1) / 256 for px in range(first, first + 3 * digit)]
            xfs = [(0, "")] + [(font, "<alignment %s/>" % alignment if alignment else "", 0, 0, n + 1)
                               for n in range(len(HASH_FORMATS))]
            write_book(directory, "hash-%d-%s" % (i, name.lower()), [
                Sheet(name, stated(widths), {r + 1: ({}, {c + 1: (v, r + 1) for c in range(len(widths))})
                                             for r, v in enumerate(HASH_VALUES)}, {"defaultRowHeight": 15}, setup)],
                styles_xml(fonts, cell_xfs=xfs, formats=HASH_FORMATS))


HASH_SCALED = [("Calibri", 11), ("Times New Roman", 12), ("Arial", 10), ("Verdana", 10), ("Century Gothic", 10),
               ("Microsoft Sans Serif", 10, "b"), ("Georgia", 9)]


def write_hash_scaled(directory):
    """The numbers of `hash` on pages of four scales, at which a font's own widths differ from rounding."""
    xfs = [(0, "")] + [(1, "", 0, 0, n + 1) for n in range(len(HASH_FORMATS))]
    for i, font in enumerate(HASH_SCALED):
        digit = gdi_metrics(font[0], pixels(font[1], DISPLAY), (font + ("",))[2])[0]
        grid = gdi_metrics("Calibri", pixels(11, DISPLAY))[0]
        widths = [(px * 256 // grid + 1) / 256 for px in range(7 * digit, 10 * digit)]
        write_book(directory, "hash-scaled-%d" % i, [
            Sheet("S%d" % scale, stated(widths), {r + 1: ({}, {c + 1: (v, r + 1) for c in range(len(widths))})
                                                  for r, v in enumerate(HASH_VALUES)}, {"defaultRowHeight": 15}, {"scale": scale})
            for scale in (79, 66, 45, 25)], styles_xml([("Calibri", 11), font], cell_xfs=xfs, formats=HASH_FORMATS))


HASH_SHAPES = ['horizontal="fill"', 'horizontal="centerContinuous"', 'textRotation="90"', 'textRotation="45"',
               'textRotation="255"', 'shrinkToFit="1"', 'horizontal="justify"', 'horizontal="distributed" indent="1"']


def write_hash_shapes(directory):
    """Numbers in columns of a few pixels, and numbers that are turned, filled, shrunk, merged or centred over columns."""
    formats = ["0", "0.0", "yyyy-mm-dd"]
    xfs = [(0, "")] + [(0, "", 0, 0, n + 1) for n in range(len(formats))] + [(0, "<alignment %s/>" % a, 0, 0, 1) for a in HASH_SHAPES]
    narrow = [2, 5, 8, 11, 14, 17, 20, 23, 26, 29, 32, 35, 38, 45]
    values = [(5, 0), (35, 0), (123456, 0), (5, 1), (35, 1), (5, 2), (44927, 3), (-5, 1), (0.5, 0), (123.456, 0)]
    wide = [40, 60, 80, 100, 120]
    write_book(directory, "hash-shapes", [
        Sheet("Narrow", [
            (i + 1, i + 1, {"width": ((narrow[i // 2] if i % 2 else 60) * 256 // 13 + 1) / 256, "customWidth": 1})
            for i in range(2 * len(narrow))],
            {r + 1: ({"ht": 20, "customHeight": 1}, {2 * c + 2: (v, s) for c in range(len(narrow))})
             for r, (v, s) in enumerate(values)}, {"defaultRowHeight": 15}),
        Sheet("Shapes", [(i + 1, i + 1, {"width": (w * 256 // 13 + 1) / 256, "customWidth": 1}) for i, w in enumerate(wide)],
              {r + 1: ({"ht": 60, "customHeight": 1}, {c + 1: (1234567, 1 + len(formats) + r) for c in range(len(wide))})
               for r in range(len(HASH_SHAPES))}, {"defaultRowHeight": 15}),
        Sheet("Merged", [(1, 9, {"width": (50 * 256 // 13 + 1) / 256, "customWidth": 1})],
              {1: ({}, {1: (1234567, 1), 4: (123456, 1)}), 2: ({}, {1: (12345678901234, 1)})}, {"defaultRowHeight": 15},
              merges=("A1:B1", "D1:E1", "A2:C2")),
    ], styles_xml([("Calibri", 11)], cell_xfs=xfs, formats=formats))


HASH_SHORT = [("Calibri", 11), ("Arial", 10), ("Verdana", 10), ("Calibri", 20)]


def write_hash_short(directory):
    """The same for numbers of one to eight digits, which need less room: a sheet for each count."""
    formats = ["0", '0"i"']
    for i, font in enumerate(HASH_SHORT):
        digit = gdi_metrics(font[0], pixels(font[1], DISPLAY))[0]
        sheets = []
        for count in range(1, 9):
            number = int("12345678"[:count])
            widths = [((count * digit - 3 + n) * 256 // digit + 1) / 256 for n in range(digit + 8)]
            rows = [(number, 0), (number, 1), (-number, 0), (-number, 1), (number, 2), (number + 0.25, 0)]
            sheets.append(Sheet("N%d" % count, [(2 * n + 1, 2 * n + 1, {"width": 9, "customWidth": 1}) for n in range(len(widths))]
                                + [(2 * n + 2, 2 * n + 2, {"width": w, "customWidth": 1}) for n, w in enumerate(widths)],
                                {r + 1: ({}, {2 * n + 2: (v, s) for n in range(len(widths))}) for r, (v, s) in enumerate(rows)},
                                {"defaultRowHeight": 15}))
            sheets[-1].cols.sort()
        write_book(directory, "hash-short-%d" % i, sheets, styles_xml([font], cell_xfs=[(0, "")] + [
            (0, "", 0, 0, n + 1) for n in range(len(formats))], formats=formats))


GENERAL_VALUES = [1 / 3, 2 / 3, 1234.56789, 12.3456789, -0.0123456, 1.5e-7, 123456789.123456, 1e20, 0.00012345, 99.999,
                  0.05, 100000, 1.05, -1234.5, 1234567890123, 5e-324]


def write_hash_general(directory):
    """What a General number becomes in a column that is too narrow for all of its digits: columns one pixel apart."""
    for i, font in enumerate(WRAP_FONTS[:3] + WRAP_FONTS[-1:]):
        digit = gdi_metrics(font[0], pixels(font[1], DISPLAY))[0]
        widths = [(px * 256 // digit + 1) / 256 for px in range(15, 170)]
        write_book(directory, "hash-values-%d" % i, [
            Sheet("V", stated(widths), {r + 1: ({}, {c + 1: (v, 0) for c in range(len(widths))})
                                        for r, v in enumerate(GENERAL_VALUES)}, {"defaultRowHeight": 15})], styles_xml([font]))


SMALL_VALUES = [float("%se-%d" % (digits, exponent)) for exponent in range(4, 12)
                for digits in ("1", "1.5", "1.23", "1.234", "1.2345", "1.23456", "1.234567", "9.99")]


def write_hash_small(directory):
    """Small numbers in a column for each count of characters, 1 to 13; and three ways to say General in tiny columns."""
    widths = [((n * 13 + 11) * 256 // 13 + 1) / 256 for n in range(1, 14)]
    narrow = [((px if n % 2 else 60) * 256 // 13 + 1) / 256 for px in (5, 8, 11, 14, 17, 20, 24) for n in range(2)]
    formats = ["General", "0", "General;General", "@"]
    xfs = [(0, ""), (0, '<alignment horizontal="right"/>'), (0, "", 0, 0, 1), (0, "", 0, 0, 2), (0, "", 0, 0, 3), (1, ""), (0, "", 0, 0, 4)]
    write_book(directory, "hash-small", [
        Sheet("Small", stated(widths), {r + 1: ({}, {c + 1: (v, 0) for c in range(len(widths))})
                                        for r, v in enumerate(SMALL_VALUES)}, {"defaultRowHeight": 15}),
        Sheet("Tiny", stated(narrow), {r + 1: ({}, {2 * c + 2: (v, r % len(xfs)) for c in range(len(narrow) // 2)})
                                       for r, v in enumerate([12] * len(xfs) + [5] * len(xfs))}, {"defaultRowHeight": 15}),
    ], styles_xml([("Calibri", 11), ("Calibri", 11, "b")], cell_xfs=xfs, formats=formats))


ROOM_CODES = ["0", '0"i"', '0"W"', "#,##0.00", "#,##0.00_);(#,##0.00)", '_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)',
              '"$"#,##0', "yyyy-mm-dd", "0.00E+00", "0.0%"]
ROOM_VALUES = [1234567, 123456, 123456, 1234.56, -1234.56, 1234.56, 123456, 44927, 12345, 1234.5]
ROOM_ALIGNMENTS = ['horizontal="left"', 'horizontal="center"', 'horizontal="right" indent="1"', 'horizontal="left" indent="2"',
                   'horizontal="fill"', 'wrapText="1"', 'shrinkToFit="1"', 'horizontal="centerContinuous"']
ROOM_FONTS = [("Calibri", 11), ("Calibri", 14, "b"), ("Arial", 10), ("Times New Roman", 12), ("Calibri", 8), ("Verdana", 10, "i")]


def write_number_room(directory):
    """The workbook of spec/fixtures/LAY/number-room: numbers that just fit their column and numbers that just do not."""
    codes, aligned, fonts = 1, 1 + len(ROOM_CODES), 1 + len(ROOM_CODES) + len(ROOM_ALIGNMENTS)
    xfs = [(0, "")] + [(0, "", 0, 0, n + 1) for n in range(len(ROOM_CODES))] + [
        (0, "<alignment %s/>" % a, 0, 0, 1) for a in ROOM_ALIGNMENTS] + [(f, "", 0, 0, 1) for f in range(len(ROOM_FONTS))]

    def sheet(name, px, rows, **more):
        cols = stated([(w * 256 // 13 + 1) / 256 for w in px])
        return Sheet(name, cols, rows, {"defaultRowHeight": 15}, more.pop("setup", None), **more)

    def cells(values, first, count):
        return {r + 1: ({}, {c + 1: (v, first + r) for c in range(count)}) for r, v in enumerate(values)}

    narrow = [w for px in (11, 14, 17, 20, 23, 26, 32, 38, 45) for w in (60, px)]
    write_book(directory, "input", [
        sheet("Codes", range(91, 131, 4), cells(ROOM_VALUES, codes, 10)),
        sheet("Scaled", range(91, 131, 4), cells(ROOM_VALUES, codes, 10), setup={"scale": 60}),
        sheet("Alignments", range(91, 145, 6), cells([1234567] * len(ROOM_ALIGNMENTS), aligned, 9)),
        sheet("Fonts", range(60, 170, 11), cells([1234567] * len(ROOM_FONTS), fonts, 10)),
        sheet("Narrow", narrow, {r + 1: ({}, {2 * c + 2: (v, s) for c in range(len(narrow) // 2)})
                                 for r, (v, s) in enumerate([(5, 0), (35, 0), (12345, 0), (5, 1), (35, 1), (44927, 8)])}),
        sheet("Merged", [50] * 9, {1: ({}, {1: (1234567, 1), 4: (123456, 1)}), 2: ({}, {1: (12345678901234, 1)})},
              merges=("A1:B1", "D1:E1", "A2:C2")),
    ], styles_xml(ROOM_FONTS, cell_xfs=xfs, formats=ROOM_CODES))


def number_room_answers(directory):
    """What Excel printed in each cell of that workbook: per sheet its rows, per row the text of each cell."""
    import pymupdf
    side = load(directory, "input.json")
    answer = {"build": side["build"], "sheets": {}}
    with pymupdf.open(os.path.join(directory, "input.pdf")) as document:
        for sheet, page in zip(side["sheets"], document, strict=True):
            columns, rows, _ = printed_edges(page)
            cells = [[""] * (len(columns) - 1) for _ in rows[1:]]
            for block in page.get_text("rawdict")["blocks"]:
                for line in block.get("lines", ()):
                    for char in (c for span in line["spans"] for c in span["chars"] if c["c"] != " "):
                        x = (char["origin"][0] + char["bbox"][2]) / 2 / UNIT[0] - 4
                        column, row = sum(e <= x for e in columns), sum(e <= char["origin"][1] / UNIT[1] for e in rows)
                        cells[row - 1][column - 1] += char["c"]
            answer["sheets"][sheet["name"]] = cells
    return answer


HASH_SLANTED = [(f, s, slope) for slope in ("", "i", "bi", "b") for f, s in
                (("Calibri", 11), ("Arial", 10), ("Times New Roman", 12), ("Verdana", 10), ("Calibri", 16), ("Aptos Narrow", 11),
                 ("Cambria", 11), ("Arial", 20), ("Segoe UI", 10))]


def write_hash_slanted(directory):
    """The room italic and bold numbers need: a font to a row, seven digits, columns one display pixel apart."""
    write_book(directory, "hash-slanted", [
        Sheet("P%d" % first, stated([(px * 256 // 13 + 1) / 256 for px in range(first, first + 60)]),
              {r + 1: ({}, {c + 1: (1234567, r + 1) for c in range(60)}) for r in range(len(HASH_SLANTED))},
              {"defaultRowHeight": 15}) for first in (78, 138, 198)],
        styles_xml([("Calibri", 11)] + HASH_SLANTED, cell_xfs=[(0, "")] + [(r + 1, "", 0, 0, 1) for r in range(len(HASH_SLANTED))],
                   formats=["0"]))


def read_hash(directory):
    """Per workbook and row of `hash`: the first column, in display pixels, that shows the number, and all that do not."""
    import pymupdf
    for i, (family, size) in enumerate(WRAP_FONTS):
        for name, font, _, _ in HASH_SHEETS:
            path = os.path.join(directory, "hash-%d-%s.pdf" % (i, name.lower()))
            if not os.path.exists(path):
                continue
            cell = ((family, size), ("Calibri", 14, "b"))[font]
            digit = gdi_metrics(cell[0], pixels(cell[1], DISPLAY), (cell + ("",))[2])[0]
            shown, column = {}, 0
            with pymupdf.open(path) as document:
                for page in document:
                    columns, rows, _ = printed_edges(page)
                    ux, uy = UNIT
                    for word in page.get_text("rawdict")["blocks"]:
                        for line in word.get("lines", ()):
                            for span in line["spans"]:
                                for char in span["chars"]:
                                    x, y = char["origin"][0] / ux, char["origin"][1] / uy
                                    c = sum(1 for e in columns if e <= x + 2)
                                    r = sum(1 for e in rows if e <= y)
                                    shown.setdefault((r, column + c), []).append(char["c"])
                    column += len(columns) - 1
            print(json.dumps({"font": [family, size], "sheet": name, "first": 7 * digit, "columns": column, "rows": {
                r: "".join("#" if "#" in shown.get((r, c), "") else "1" if (r, c) in shown else "." for c in range(1, column + 1))
                for r in range(1, len(HASH_FORMATS) + 1)}}))


def write_more(directory):
    """Fonts that state no size or no name, raised text, thick rows, heights without `sheetFormatPr`, long words."""
    fonts = [("Calibri", 11), "<font><name val=\"Arial\"/></font>", "<font><sz val=\"14\"/></font>", "<font/>",
             ("Calibri", 18), ("Calibri", 1), ("Calibri", 2), ("Calibri", 3), ("Calibri", 4), ("Calibri", 5),
             ("Arial", 1), ("Arial", 2), ("Arial", 3), ("Arial", 4), ("Arial", 5),
             '<font><vertAlign val="superscript"/><sz val="18"/><name val="Calibri"/></font>',
             '<font><vertAlign val="subscript"/><sz val="18"/><name val="Calibri"/></font>',
             ("Calibri", 8), ("Arial", 10), ("Arial", 14), ("Times New Roman", 12), ("Calibri", 14), ("Calibri", 24)]
    n = len(fonts)
    xfs = [(0, ""), (0, WRAP), (4, '<alignment textRotation="90" wrapText="1"/>'), (4, '<alignment textRotation="90"/>'),
           (4, '<alignment vertical="center"/>')] + [(f, "") for f in range(n)]
    own = 5
    heights = [18.1322, 15, 20, 30.05, 45, 12.75, 10]
    custom = {i + 1: ({"ht": h, "customHeight": 1}, {1: (i, 0)}) for i, h in enumerate(heights)}
    sheets = [
        Sheet("CustomNoFormat", (), custom),
        Sheet("CustomFormat", (), custom, {"defaultRowHeight": 15}),
        # Row by row the font is all there is: the row's own style replaces the default one.
        Sheet("Fonts", (), {f + 1: ({"s": own + f, "customFormat": 1}, {1: ("Ag", own + f)}) for f in range(n)}),
        Sheet("FontsDefault", (), {f + 1: ({}, {1: ("Ag", own + f)}) for f in range(n)},
              {"defaultRowHeight": 15.75, "customHeight": 1}),
    ]
    run = '<r><rPr>{2}<sz val="{0}"/><rFont val="{3}"/></rPr><t xml:space="preserve">{1}</t></r>'
    raised = {}
    for name, size, base in [("Calibri", 8, 17), ("Calibri", 11, 0), ("Calibri", 14, 21), ("Calibri", 18, 4), ("Calibri", 24, 22),
                             ("Arial", 10, 18), ("Arial", 14, 19), ("Times New Roman", 12, 20)]:
        for how in ("superscript", "subscript"):
            for text in (("Ag", "x"), ("", "x")):
                r = len(raised) + 1
                raised[r] = ({"s": own + base, "customFormat": 1}, {1: (Markup(
                    (run.format(size, text[0], "", name) if text[0] else "")
                    + run.format(size, text[1], '<vertAlign val="%s"/>' % how, name)), own + base)})
    sheets.append(Sheet("Raised", (), raised))
    thick = {}
    for i, extra in enumerate([{}, {"thickTop": 1}, {"thickBot": 1}, {"thickTop": 1, "thickBot": 1}]):
        thick[3 * i + 1] = (extra, {1: ("Ag", 0)})
        thick[3 * i + 2] = (extra, {1: ("Ag" + LF + "Ag", 1)})
        thick[3 * i + 3] = (dict(extra, ht=20, customHeight=1), {1: ("Ag", 0)})
    thick[14] = ({"s": 0, "customFormat": 1}, {1: ("plain", 0), 2: ("turned and wrapped", 2)})
    thick[15] = ({"s": 0, "customFormat": 1}, {1: ("plain", 0), 2: ("turned", 3)})
    thick[16] = ({"s": 0, "customFormat": 1}, {1: ("plain", 0), 2: ("Ag", 4)})
    sheets.append(Sheet("Thick", (), thick, {"defaultRowHeight": 15}))
    texts = ["ab abcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyz ab", "abc def ghi jkl mno pqr stu", "abc   def   ghi   jkl",
             "abdusalamde@example.invalid", "https://example.invalid/catalog/office/briefcases/", "one-two-three-four-five",
             "one/two/three/four/five", "0123456789012345678901234567", "a,b,c,d,e,f,g,h,i,j,k,l,m", "abcdefghij klmnopqrst",
             "word (bracket) word", "price 1,234.56 sum", "end of line          x", "WWWWWWWWWWWWWWWWWWWW", "iiiiiiiiiiiiiiiiiiiiiiiiiiiiii"]
    words = {i + 1: ({}, {c: (t, 1) for c in range(1, 6)}) for i, t in enumerate(texts)}
    sheets.append(Sheet("Words", stated([5, 8.7109375, 10.7109375, 14.3, 20]), words, {"defaultRowHeight": 15}))
    write_book(directory, "more", sheets, styles_xml(fonts, cell_xfs=xfs))


def write_heads(directory):
    """Row numbers and column letters, and the outline round the block where cells have fills and borders."""
    line = '<{0} style="{1}"><color auto="1"/></{0}>'
    borders = ["".join(line.format(side, kind) for side in ("left", "right", "top", "bottom")) + "<diagonal/>"
               for kind in ("thin", "thick")]
    xfs = [(0, ""), (0, "", 0, 2), (0, "", 1), (0, "", 2)]
    cells = {r: ({}, {c: (r * c, {(1, 1): 1, (5, 4): 1, (1, 4): 2, (5, 1): 3, (3, 3): 1, (3, 2): 2}.get((r, c), 0))
                      for c in range(1, 5)}) for r in range(1, 6)}
    tall = {r: ({}, {1: (r, 0), 30: (r, 0)}) for r in list(range(1, 121)) + [1200, 12000]}
    names = ("Calibri", 11), ("Arial", 10), ("Times New Roman", 12), ("Calibri", 8), ("Verdana", 14)
    for i, font in enumerate(names):
        sheets = [
            Sheet("Grid", (), cells, None, {"paperSize": 1}),
            Sheet("Head", (), cells, None, {"paperSize": 1}, options={"headings": 1}),
            Sheet("GridHead", (), cells, None, {"paperSize": 1}, options={"headings": 1, "gridLines": 1}),
            Sheet("Head60", (), cells, None, {"paperSize": 1, "scale": 60}, options={"headings": 1}),
            Sheet("Long", (), {r: v for r, v in tall.items() if r < 1000}, None, {"paperSize": 1}, options={"headings": 1}),
            Sheet("Late", (), {1200: tall[1200]}, None, {"paperSize": 1}, options={"headings": 1}),
            Sheet("Later", (), {12000: tall[12000]}, None, {"paperSize": 1}, options={"headings": 1}),
        ]
        write_book(directory, "heads-%d" % i, sheets, styles_xml([font], cell_xfs=xfs, borders=borders))
    for base in (200, 255, 256, 300, 5000):  # Excel refuses to open a file past its own limit
        write_book(directory, "base-%d" % base, [
            Sheet("B", (), one_row(3), {"defaultRowHeight": 15, "baseColWidth": base}, {"paperSize": 1})],
                   styles_xml([("Calibri", 11)]))
    turned = {}
    for r, (size, degrees, text) in enumerate([(s, d, t) for s in (1, 2, 3) for d in (30, 45, 60, 90, 120, 180, 255)
                                               for t in ("Ag", "a longer text")]):
        turned[r + 1] = ({}, {1: (text, 1 + (size - 1) * 7 + (30, 45, 60, 90, 120, 180, 255).index(degrees))})
    fonts = [("Calibri", 11), ("Calibri", 18), ("Calibri", 8), ("Arial", 10)]
    xfs = [(0, "")] + [(f, '<alignment textRotation="%d"/>' % d) for f in (1, 2, 3) for d in (30, 45, 60, 90, 120, 180, 255)]
    write_book(directory, "turned", [Sheet("T", (), turned)], styles_xml(fonts, cell_xfs=xfs))


BIG, SMALL = 1, 2


def write_fit(directory):
    """What takes part in the height of a row that states none: one case per row, named in column A."""
    line = '<{0} style="{1}"><color auto="1"/></{0}>'
    borders = ["<left/><right/>%s%s<diagonal/>" % (line.format("top", t) if t else "<top/>",
                                                   line.format("bottom", b) if b else "<bottom/>")
               for t, b in [(0, "thin"), (0, "medium"), (0, "thick"), ("medium", 0), ("thick", 0), ("thick", "thick"),
                            (0, "double"), ("double", 0)]]
    xfs, cases = [(0, ""), (BIG, ""), (SMALL, "")], []

    def style(font, alignment="", border=None):
        xf = (font, alignment) if border is None else (font, alignment, border)
        if xf not in xfs:
            xfs.append(xf)
        return xfs.index(xf)

    lines = LF.join(["Ag"] * 3)
    run = '<r><rPr><sz val="{0}"/><rFont val="Calibri"/></rPr><t xml:space="preserve">{1}</t></r>'
    cases += [
        ("plain", {}, {}), ("big", {}, {2: ("Ag", BIG)}), ("big number", {}, {2: (5, BIG)}),
        ("big blank", {}, {2: (None, BIG)}), ("big empty string", {}, {2: ("", BIG)}),
        ("big row style", {"s": BIG, "customFormat": 1}, {}),
        ("big shrink", {}, {2: ("Ag", style(BIG, '<alignment shrinkToFit="1"/>'))}),
        ("big hidden column", {}, {3: ("Ag", BIG)}), ("big narrow column", {}, {4: ("Ag", BIG)}),
        ("big merged", {}, {5: ("Ag", BIG), 6: (None, BIG)}),
        ("big blank merged", {}, {5: (None, BIG), 6: (None, BIG)}),
        ("wrap merged", {}, {5: (lines, style(0, WRAP)), 6: (None, 0)}),
        ("small wrap bottom", {}, {2: (lines, style(SMALL, WRAP))}),
        ("small wrap top", {}, {2: (lines, style(SMALL, '<alignment vertical="top" wrapText="1"/>'))}),
        ("small wrap centre", {}, {2: (lines, style(SMALL, '<alignment vertical="center" wrapText="1"/>'))}),
        ("small wrap justify", {}, {2: (lines, style(SMALL, '<alignment vertical="justify"/>'))}),
        ("small wrap distributed", {}, {2: (lines, style(SMALL, '<alignment vertical="distributed"/>'))}),
        ("horizontal justify", {}, {2: (lines, style(0, '<alignment horizontal="justify"/>'))}),
        ("horizontal distributed", {}, {2: (lines, style(0, '<alignment horizontal="distributed"/>'))}),
        ("horizontal fill", {}, {2: (lines, style(0, '<alignment horizontal="fill"/>'))}),
        ("feed, no wrap", {}, {2: (lines, 0)}), ("feed at end, wrap", {}, {2: ("Ag" + LF, style(0, WRAP))}),
        ("feeds only, wrap", {}, {2: (LF * 2, style(0, WRAP))}),
        ("run 18", {}, {2: (Markup(run.format(11, "Ag") + run.format(18, "Ag")), 0)}),
        ("run 18 second line", {}, {2: (Markup(run.format(11, "Ag&#10;") + run.format(18, "Ag")), style(0, WRAP))}),
        ("run 8 in 18", {}, {2: (Markup(run.format(8, "Ag")), BIG)}),
        ("wrapped number", {}, {7: (123456789012, style(0, WRAP))}),
        ("forty big lines", {}, {2: (LF.join(["Ag"] * 40), style(BIG, WRAP))}),
        ("wrap and big", {}, {2: (lines, style(0, WRAP)), 8: ("Ag", BIG)}),
        ("big top beside plain", {}, {2: ("Ag", style(BIG, '<alignment vertical="top"/>'))}),
    ]
    for degrees in (15, 30, 45, 60, 90, 135, 180, 255):
        for text in ("Ag", "a longer text"):
            cases.append(("turned %d %s" % (degrees, text), {},
                          {2: (text, style(0, '<alignment textRotation="%d"/>' % degrees))}))
    for degrees in (45, 90):
        cases.append(("turned %d wrap" % degrees, {},
                      {2: ("a longer text to wrap", style(0, '<alignment textRotation="%d" wrapText="1"/>' % degrees))}))
    for b in range(1, len(borders) + 1):
        cases.append(("border %d" % b, {}, {2: ("Ag", style(0, "", b))}))
        cases.append(("border %d blank" % b, {}, {2: (None, style(0, "", b))}))
    cases.append(("thickBot said", {"thickBot": 1}, {2: ("Ag", style(0, "", 3))}))
    rows, merges = {}, []
    for i, (name, extra, cells) in enumerate(cases):
        # Every other row is empty, so that a border belongs to one row only.
        rows[2 * i + 1] = (extra, {1: (name, 0), **cells})
        if "merged" in name:
            merges.append("E%d:F%d" % (2 * i + 1, 2 * i + 1))
    cols = [(1, 1, {"width": 30, "customWidth": 1}), (2, 2, {"width": 30, "customWidth": 1}),
            (3, 3, {"width": 9, "customWidth": 1, "hidden": 1}), (4, 4, {"width": 0.05, "customWidth": 1}),
            (5, 6, {"width": 5, "customWidth": 1}), (7, 7, {"width": 5, "customWidth": 1})]
    sheets = [Sheet("Fit", cols, rows, {"defaultRowHeight": 15}, merges=merges),
              Sheet("ColumnStyle", [(2, 2, {"width": 9, "customWidth": 1, "style": BIG})],
                    {1: ({}, {1: ("a", 0)}), 3: ({}, {1: ("c", 0), 2: (None, 0)})}, {"defaultRowHeight": 15})]
    fonts = [("Calibri", 11), ("Calibri", 18), ("Calibri", 8)]
    write_book(directory, "fit", sheets, styles_xml(fonts, cell_xfs=xfs, borders=borders))
    with open(os.path.join(directory, "fit.cases"), "w", encoding="utf-8") as f:
        json.dump([c[0] for c in cases], f)


def write_turned_numbers(directory):
    """Numbers and dates that are turned: the height they ask for, and what a row that is too low shows."""
    kinds = [("text", "1234567"), ("number", 1234567), ("date", 45000), ("decimals", 1234.5678)]
    degrees = (30, 45, 60, 90, 120, 135, 180, 255)
    xfs = [(0, "")]
    for date in (0, 1):
        xfs += [(0, '<alignment textRotation="%d"/>' % d, 0, 0, date) for d in degrees]
    auto, names = {}, []
    for d in range(len(degrees)):
        for kind, value in kinds:
            row = 2 * len(names) + 1
            names.append("%d %s" % (degrees[d], kind))
            style = d + 1 + (len(degrees) if kind == "date" else 0)
            auto[row] = ({}, {1: (names[-1], 0), 2: (value, style)})
    heights = [12 + 1.5 * i for i in range(40)]
    low = {i + 1: ({"ht": h, "customHeight": 1}, {d + 1: (1234567, d + 1) for d in range(len(degrees))}) for i, h in enumerate(heights)}
    write_book(directory, "turned-numbers", [
        Sheet("Auto", [(1, 1, {"width": 20, "customWidth": 1}), (2, 2, {"width": 20, "customWidth": 1})], auto, {"defaultRowHeight": 15}),
        Sheet("AutoNarrow", [(1, 1, {"width": 20, "customWidth": 1}), (2, 2, {"width": 4, "customWidth": 1})], auto, {"defaultRowHeight": 15}),
        Sheet("Low", [(1, 8, {"width": 14, "customWidth": 1})], low, {"defaultRowHeight": 15}),
    ], styles_xml([("Calibri", 11)], cell_xfs=xfs, formats=["yyyy-mm-dd"]))


def write_versions(directory):
    """When does Excel keep a height that is stored without `customHeight`, and when does it fit the row anew?"""
    for tag, head, descent in [("none", "", False), ("old", FILE_VERSION % 9303, False),
                               ("new", FILE_VERSION % 28526, False), ("newac", FILE_VERSION % 28526, True),
                               ("noneac", "", True)]:
        more = {"x14ac:dyDescent": "0.3"} if descent else {}
        sheets = []
        for name, fmt in [("F15", {"defaultRowHeight": 15}), ("F20", {"defaultRowHeight": 20}),
                          ("F12", {"defaultRowHeight": 12}), ("F20c", {"defaultRowHeight": 20, "customHeight": 1}),
                          ("Fnone", None), ("F14.6", {"defaultRowHeight": 14.6}), ("F14.5", {"defaultRowHeight": 14.5}),
                          ("F14.55", {"defaultRowHeight": 14.55}), ("F14.4", {"defaultRowHeight": 14.4}),
                          ("F14.7", {"defaultRowHeight": 14.7}), ("F14.6c", {"defaultRowHeight": 14.6, "customHeight": 1}),
                          ("F14.6z", {"defaultRowHeight": 14.6, "zeroHeight": 1})]:
            rows = {}
            for i, h in enumerate([15, 14.4, 20, 12.75, 30, 45, 10, 60]):
                rows[i + 1] = (dict({"ht": h}, **more), {1: (i, 0)})
            for i in range(9, 13):
                rows[i] = (dict(more), {1: (i, 0)})
            rows[13] = (dict({"ht": 45}, **more), {1: ("Ag\nAg\nAg", 1)})
            rows[14] = (dict({"ht": 15}, **more), {1: ("Ag\nAg\nAg", 1)})
            rows[15] = (dict(more), {1: ("Ag\nAg\nAg", 1)})
            rows[20] = (dict({"ht": 25}, **more), {})  # an empty row that states a height, after four that do not exist
            rows[24] = ({}, {1: (24, 0)})
            sheets.append(Sheet(name, (), rows, dict(fmt, **more) if fmt else None))
        write_book(directory, "version-" + tag, sheets,
                   styles_xml([("Calibri", 11)], cell_xfs=((0, ""), (0, WRAP))), head)


def write_rows(directory):
    """Stated heights, heights nobody states, and text that may or may not make a row grow."""
    heights = [15, 14.4, 14.6, 20, 12.75, 13.5, 16.2, 10.1, 30.05, 7.5, 1, 2.3, 0.4, 18, 18.75, 17.25, 21, 33.3,
               60, 45.45, 15.75, 12, 11.25, 12.6, 13.2, 13.8, 14.25, 0.2, 100, 5]
    for font in [("Calibri", 11), ("Arial", 10), ("Aptos Narrow", 11), ("Times New Roman", 12)]:
        fonts = [font, ("Calibri", 11), ("Arial", 11), ("Times New Roman", 11), ("Cambria", 11), ("Calibri", 18),
                 ("Arial", 18), ("Calibri", 8), ("Arial", 9), ("Verdana", 10), ("Segoe UI", 10), ("Calibri", 24)]
        xfs = [(0, "")] + [(f, WRAP) for f in range(len(fonts))] + [(f, "") for f in range(len(fonts))]
        plain = 1 + len(fonts)
        sheets = [
            Sheet("Custom", (), {i + 1: ({"ht": h, "customHeight": 1}, {1: (i, 0)}) for i, h in enumerate(heights)},
                  {"defaultRowHeight": 15}),
            Sheet("Stored", (), {i + 1: ({"ht": h}, {1: (i, 0)}) for i, h in enumerate(heights)},
                  {"defaultRowHeight": 15}),
            Sheet("Def20", (), {i + 1: ({}, {1: (i, 0)}) for i in range(20)}, {"defaultRowHeight": 20}),
            Sheet("Def20c", (), {i + 1: ({}, {1: (i, 0)}) for i in range(20)},
                  {"defaultRowHeight": 20, "customHeight": 1}),
            Sheet("Def15", (), {i + 1: ({}, {1: (i, 0)}) for i in range(20)}, {"defaultRowHeight": 15}),
            Sheet("DefNone", (), {i + 1: ({}, {1: (i, 0)}) for i in range(20)}),
        ]
        grow = {}
        for f in range(len(fonts)):
            for lines in (1, 2, 3):
                text = "\n".join(["Ag"] * lines)
                grow[len(grow) + 1] = ({}, {1: (text, 1 + f)})
            grow[len(grow) + 1] = ({}, {1: ("Ag\nAg", plain + f)})
            grow[len(grow) + 1] = ({}, {1: ("Ag", plain + f)})
        sheets.append(Sheet("Grow", [(1, 1, {"width": 20, "customWidth": 1})], grow, {"defaultRowHeight": 15}))
        sheets.append(Sheet("GrowNoFmt", [(1, 1, {"width": 20, "customWidth": 1})], grow))
        # A stored height below what the text needs; a fixed one below two lines (does the second print?);
        # wrapped text in columns too narrow to see.
        special = {
            1: ({"ht": 15}, {1: ("Ag\nAg", 2)}),
            2: ({"ht": 18, "customHeight": 1}, {1: ("Upper\nLower", 2)}),
            3: ({"ht": 18, "customHeight": 1}, {2: ("next row", 0)}),
            4: ({}, {3: ("Ag\nAg\nAg", 2), 1: ("four", 0)}),
            5: ({}, {4: ("Ag\nAg\nAg", 2), 1: ("five", 0)}),
            6: ({}, {5: ("Ag\nAg\nAg", 2), 1: ("six", 0)}),
            7: ({}, {1: ("one long text that has to wrap in this column twice", 2)}),
            8: ({}, {1: ("plain", 0)}),
        }
        sheets.append(Sheet("Special", [
            (1, 1, {"width": 20, "customWidth": 1}), (2, 2, {"width": 20, "customWidth": 1}),
            (3, 3, {"width": 0.001, "customWidth": 1}), (4, 4, {"width": 0.05, "customWidth": 1}),
            (5, 5, {"width": 9, "customWidth": 1, "hidden": 1})], special, {"defaultRowHeight": 15}))
        write_book(directory, "rows-" + book_name(font)[2:], sheets, styles_xml(fonts, cell_xfs=xfs))


def write_fit_scale(directory):
    """Sheets fitted to one page wide or high, and to two and three pages wide (section 5.3)."""
    def fitted(name, cols, rows, wide, high):
        pages = {"paperSize": 1}
        pages.update({} if wide == 1 else {"fitToWidth": wide})
        pages.update({} if high == 1 else {"fitToHeight": high})
        return Sheet(name, cols, rows, {"defaultRowHeight": 15}, pages, margins=1, fit=True)

    calibri = styles_xml([("Calibri", 11)])
    write_book(directory, "fit-width", [fitted("n%d" % n, (), one_row(n), 1, 0) for n in range(9, 41)] + [
        # One column in steps of three display pixels beside eight default ones.
        fitted("v%d" % k, [(9, 9, {"width": round(6 + k * 3 / 13, 4), "customWidth": 1})], one_row(9), 1, 0)
        for k in range(60)], calibri)
    write_book(directory, "fit-width-arial", [fitted("n%d" % n, (), one_row(n), 1, 0) for n in range(9, 30)],
               styles_xml([("Arial", 10)]))
    lines = {r: ({}, {1: (r, 0)}) for r in range(1, 200)}
    write_book(directory, "fit-height", [
        fitted("r%d" % n, (), {r: lines[r] for r in range(1, n + 1)}, 0, 1)
        for n in list(range(44, 80)) + list(range(80, 200, 7))] + [
        fitted("h%d" % k, (), {**{r: lines[r] for r in range(1, 41)},
                               41: ({"ht": 60 + k * 2.5, "customHeight": 1}, {1: (1, 0)})}, 0, 1)
        for k in range(40)], calibri)
    write_book(directory, "fit-pages", [
        fitted("p%dn%d" % (p, n), (), one_row(n), p, 0)
        for p in (2, 3) for n in list(range(9, 40, 2)) + list(range(40, 60, 4))], calibri)

    def breaks(axis, last, *after):
        return '<%s count="%d" manualBreakCount="%d">%s</%s>' % (axis, len(after), len(after), "".join(
            '<brk id="%d" max="%d" man="1"/>' % (at, last) for at in after), axis)

    # Breaks set by hand in sheets of 12 columns and 60 rows, by the two targets.
    down, across = breaks("rowBreaks", 16383, 20, 40), breaks("colBreaks", 1048575, 3)
    block = {r: ({}, {c: (r * 100 + c, 0) for c in range(1, 13)}) for r in range(1, 61)}
    sheets = []
    for wide, high, set_by_hand in [(1, 0, down), (1, 1, down), (0, 1, across), (1, 0, down + across), (1, 2, down),
                                    (1, 3, down), (0, 0, down + across), (2, 0, down + across), (2, 1, across)]:
        sheet = fitted("w%dh%d%s" % (wide, high, "c" if across in set_by_hand else ""), (), block, wide, high)
        sheet.breaks = set_by_hand
        sheets.append(sheet)
    write_book(directory, "fit-breaks", sheets, calibri)


def write_viewless(directory):
    """Stated heights on a sheet without a `sheetViews` element, beside a sheet that has one."""
    heights = [15, 14.4, 14.6, 20, 12.75, 13.5, 16.2, 10.1, 30.05, 7.5, 1, 2.3, 0.4, 18, 18.75, 17.25, 21, 33.3,
               60, 45.45, 15.75, 12, 11.25, 12.6, 13.2, 13.8, 14.25, 0.2, 100, 5, 18.1322]
    for font in [("Calibri", 11), ("Arial", 10), ("Aptos Narrow", 11), ("Times New Roman", 12)]:
        rows = {i + 1: ({"ht": h, "customHeight": 1}, {1: (i, 0)}) for i, h in enumerate(heights)}
        plain = {i + 1: ({}, {1: (i, 0)}) for i in range(5)}
        default = {"defaultRowHeight": 20, "customHeight": 1}
        write_book(directory, "viewless-" + book_name(font)[2:], [
            Sheet("Viewless", (), rows, {"defaultRowHeight": 15}, view=False),
            Sheet("Default", (), plain, default, view=False),
            Sheet("Columns", stated(WIDTHS[:12]), one_row(12), {"defaultRowHeight": 15}, view=False),
            Sheet("View", (), rows, {"defaultRowHeight": 15}),
        ], styles_xml([font]))


# ---------------------------------------------------------------------------------------------------
# read
# ---------------------------------------------------------------------------------------------------

BUNDLED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Rendlio.Text", "Assets", "Fonts")


class TextMetric(ctypes.Structure):
    _fields_ = [(n, ctypes.c_long) for n in (
        "height", "ascent", "descent", "internal", "external", "average", "widest", "weight", "overhang", "ax", "ay")] + [
        ("rest", ctypes.c_byte * 24)]


def gdi():
    """gdi32 with the pointers declared, and Office's downloaded fonts loaded for this process only."""
    if not hasattr(gdi, "library"):
        library = ctypes.windll.gdi32
        for name in ("CreateFontW", "SelectObject", "CreateCompatibleDC"):
            getattr(library, name).restype = ctypes.c_void_p
        library.SelectObject.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
        library.CreateCompatibleDC.argtypes = [ctypes.c_void_p]
        library.GetCharWidth32W.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_uint, ctypes.c_void_p]
        library.GetTextMetricsW.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
        library.GetTextFaceW.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_wchar_p]
        library.DeleteObject.argtypes = [ctypes.c_void_p]
        library.GetOutlineTextMetricsW.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_void_p]
        library.GetGlyphIndicesW.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int, ctypes.c_void_p, ctypes.c_uint]
        cloud = os.path.join(os.environ["LOCALAPPDATA"], "Microsoft", "FontCache", "4", "CloudFonts")
        office = os.path.join(os.environ["ProgramFiles"], "Microsoft Office", "root", "vfs", "Fonts", "private")
        for folder in (cloud, office, BUNDLED):
            for path, _, files in os.walk(folder):
                for file in files:
                    library.AddFontResourceExW(ctypes.c_wchar_p(os.path.join(path, file)), 0x10, None)
        gdi.library, gdi.dc = library, library.CreateCompatibleDC(None)
    return gdi.library, gdi.dc


def gdi_metrics(family, pixels, slope=""):
    """(widest digit, ascent, descent, external leading, face) at an em of `pixels`."""
    library, dc = gdi()
    font = library.CreateFontW(-pixels, 0, 0, 0, 700 if "b" in slope else 400, 1 if "i" in slope else 0, 0, 0, 1, 0, 0,
                               0, 0, ctypes.c_wchar_p(family))
    old = library.SelectObject(dc, font)
    widths, metric = (ctypes.c_int * 10)(), TextMetric()
    face = ctypes.create_unicode_buffer(64)
    library.GetCharWidth32W(dc, 0x30, 0x39, widths)
    library.GetTextMetricsW(dc, ctypes.byref(metric))
    library.GetTextFaceW(dc, 64, face)
    library.SelectObject(dc, old)
    library.DeleteObject(font)
    return max(widths), metric.ascent, metric.descent, metric.external, face.value


def character_widths(family, px, slope=""):
    """The advances of U+0020..U+007E in pixels, at an em of `px`."""
    library, dc = gdi()
    font = library.CreateFontW(-px, 0, 0, 0, 700 if "b" in slope else 400, 1 if "i" in slope else 0, 0, 0, 1, 0, 0,
                               0, 0, ctypes.c_wchar_p(family))
    old = library.SelectObject(dc, font)
    widths = (ctypes.c_int * 95)()
    library.GetCharWidth32W(dc, 0x20, 0x7E, widths)
    library.SelectObject(dc, old)
    library.DeleteObject(font)
    return list(widths)


def underline(family, slope=""):
    """(how far below the baseline, how thick) the font's underline is, in 1/2048 em; None for a font without outlines."""
    library, dc = gdi()
    font = library.CreateFontW(-2048, 0, 0, 0, 700 if "b" in slope else 400, 1 if "i" in slope else 0, 0, 0, 1, 0, 0,
                               0, 0, ctypes.c_wchar_p(family))
    old = library.SelectObject(dc, font)
    size = library.GetOutlineTextMetricsW(dc, 0, None)
    metric = ctypes.create_string_buffer(size) if size else None
    got = size and library.GetOutlineTextMetricsW(dc, size, metric)
    library.SelectObject(dc, old)
    library.DeleteObject(font)
    thickness, place = struct.unpack_from("<ii", metric, 192) if got else (0, 0)  # the last two before its four pointers
    return (abs(place), thickness) if got else None


def sign_widths(family, slope, characters):
    """The design advance of each character in 1/2048 em; 0 for one the font does not have."""
    library, dc = gdi()
    font = library.CreateFontW(-2048, 0, 0, 0, 700 if "b" in slope else 400, 1 if "i" in slope else 0, 0, 0, 1, 0, 0,
                               0, 0, ctypes.c_wchar_p(family))
    old = library.SelectObject(dc, font)
    glyph, width, out = ctypes.c_ushort(), ctypes.c_int(), []
    for code in characters:
        library.GetGlyphIndicesW(dc, chr(code), 1, ctypes.byref(glyph), 1)
        library.GetCharWidth32W(dc, code, code, ctypes.byref(width))
        out.append(0 if glyph.value == 0xFFFF else width.value)
    library.SelectObject(dc, old)
    library.DeleteObject(font)
    return out


# The fonts of ordinary files whose own width tables say something else than rounding does, and the sizes text
# is written in. A size is listed when more than three characters differ, or one of a to z.
TEXT_FAMILIES = ["Arial", "Arial Narrow", "Bookman Old Style", "Century", "Century Gothic", "Comic Sans MS",
                 "Franklin Gothic Medium", "Georgia", "Liberation Sans", "Liberation Serif", "Lucida Sans Unicode",
                 "Microsoft Sans Serif", "Palatino Linotype", "Times New Roman", "Trebuchet MS", "Verdana",
                 "Aptos", "Aptos Narrow", "Calibri", "Cambria", "Candara", "Constantia", "Corbel", "Garamond",
                 "Segoe UI", "Tahoma", "Gill Sans MT", *TEMPLATE_FAMILIES]
TEXT_SIZES = [8, 9, 10, 11, 12, 13, 14, 16, 18]


def text_differences(family, slope, size):
    """How far each character's advance is from its design value rounded to a pixel: `M` is not at all, `N` one more."""
    em = pixels(size, DISPLAY)
    design = character_widths(family, 2048, slope)
    differences = [w - rounded(d * em / 2048) for w, d in zip(character_widths(family, em, slope), design)]
    return "".join(chr(ord("M") + d) for d in differences)


PRINTER_EMS = range(8, 255)  # up to 30 pt at 600 dpi; beyond, rounding is right but for a pixel or two in one letter of forty
PRINTER_FAMILIES = [*TEXT_FAMILIES, "Calibri Light"]


def printer_advances(families):
    """Where the printer's advances are not the design value rounded to a pixel, one line a face.

    Windows thickens a family without a bold face by a pixel at every size, 2048 among them, and Excel counts it: that
    is `wider`. Then, for each em in pixels that has any, pairs of a character and how far it still is from rounding,
    the letters as in text_differences.
    """
    out = ["# printer;family;style;wider px;each em in px, a blank, and pairs of a character and how far its advance on"
           " the printer is from rounding and wider; a tab between two ems"]
    for family in families:
        for slope in ("", "b", "i", "bi"):
            design = character_widths(family, 2048, slope)
            if gdi_metrics(family, 2048, slope)[4].lower() != family.lower():
                continue
            widths = {em: character_widths(family, em, slope) for em in PRINTER_EMS}
            wider = int(sum(w - rounded(d * em / 2048) for em, row in widths.items() for w, d in zip(row, design))
                        > len(widths) * len(design) / 2)
            off = {em: [w - wider - rounded((d - wider) * em / 2048) for w, d in zip(row, design)]
                   for em, row in widths.items() if family in PRINTER_FAMILIES}
            text = chr(9).join("%d %s" % (em, "".join(chr(0x20 + at) + chr(ord("M") + d) for at, d in enumerate(row) if d))
                               for em, row in off.items() if any(row))
            if text or wider:
                out.append("printer;%s;%s;%d;%s" % (family, slope or "r", wider, text))
    return out


def heights(families):
    """Where the ascent, the descent and the leading of a font are not the design value rounded to a pixel.

    That is so in a font with a VDMX table, which states them for every em by itself. Of them windows_line and
    windows_printed make the line on the display and the row on the printer, at every size and at the scale of the page.
    """
    out = ["# heights;family;styles;how far the ascent is from the design value rounded to a pixel, a number for each em of"
           " %d to %d px;the same of the descent;and of the leading; nothing where every number is 0" % (PRINTER_EMS[0], PRINTER_EMS[-1])]
    for family in families:
        rows = {}
        for slope in ("", "b", "i", "bi"):
            design = gdi_metrics(family, 2048, slope)
            if design[4].lower() != family.lower():
                continue
            off = zip(*([v - rounded(d * em / 2048) for v, d in zip(gdi_metrics(family, em, slope)[1:4], design[1:4])] for em in PRINTER_EMS))
            text = ";".join(" ".join(map(str, row)) if any(row) else "" for row in off)
            if text != ";;":
                rows.setdefault(text, []).append(slope or "r")
        out += ["heights;%s;%s;%s" % (family, " ".join(slopes), text) for text, slopes in rows.items()]
    return out


def mark_law(em, ascent, descent, leading, small_ascent, small_descent, place, thickness):
    """What a raised text, a lowered one, one accounting underline and two add to a line, in pixels."""
    over = max(0, ascent - em + leading // 2)
    line, at = max(1, rounded(em * thickness / 2048)), rounded(em * place / 2048)
    below, share = line + (at + line + 1) // 2, 3 * max(1, descent // 4)
    one = below if below > 3 * line else share if descent - at < line else 3 * line
    two = share if descent - at < line else below if below > 3 * line else share if descent - at < 3 * line else 3 * line
    return max(0, em // 2 + small_ascent - ascent), 2 * max(0, em // 5 + small_descent - descent - over), one, two


def marks(families):
    """The underline of each face, and what the four marks add at LINE_SIZES where the design numbers say otherwise.

    Read off Excel's rows with a raised, a lowered and an underlined text: 20 fonts in four styles at 26 sizes, and 14 fonts
    at every em up to 117 pixels. With Windows' own ascents and descents mark_law has them all.
    """
    out = ["# marks;family;styles;place of the underline;its thickness (1/2048 em);where the design numbers say otherwise, by size"
           " and in px, what a raised text adds;a lowered one;one accounting underline;two"]
    for family in families:
        rows = {}
        for slope in ("", "b", "i", "bi"):
            _, ascent, descent, leading, face = gdi_metrics(family, 2048, slope)
            line = underline(family, slope)
            if face.lower() != family.lower() or line is None:
                continue
            own, design = [], []
            for size in LINE_SIZES:
                em = pixels(size, DISPLAY)
                small = rounded(2 * em / 3)
                own.append(mark_law(em, *gdi_metrics(family, em, slope)[1:4], *gdi_metrics(family, small, slope)[1:3], *line))
                design.append(mark_law(em, *(rounded(em * v / 2048) for v in (ascent, descent, leading)),
                                       *(rounded(small * v / 2048) for v in (ascent, descent)), *line))
            lists = ["" if has == law else " ".join(map(str, has)) for has, law in zip(zip(*own), zip(*design))]
            rows.setdefault(";".join(["%d;%d" % line, *lists]), []).append(slope or "r")
        out += ["marks;%s;%s;%s" % (family, " ".join(slopes), text) for text, slopes in rows.items()]
    return out


# The characters beside ASCII that each font states one by one. An accented letter is as wide as the letter without its
# accent, but for the few where a font says otherwise.
SIGNS = [*range(0xA1, 0xAD), *range(0xAE, 0xC0), 0xC6, 0xD0, 0xD7, 0xD8, 0xDE, 0xDF, 0xE6, 0xF0, 0xF7, 0xF8, 0xFE, 0x110, 0x111,
         0x126, 0x127, 0x131, 0x141, 0x142, 0x152, 0x153, 0x1A0, 0x1A1, 0x1AF, 0x1B0, *range(0x391, 0x3A2), *range(0x3A3, 0x3AA),
         *range(0x3B1, 0x3CA), 0x402, 0x404, 0x405, 0x406, *range(0x408, 0x40C), 0x40F, *range(0x410, 0x450), 0x452,
         *range(0x454, 0x457), *range(0x458, 0x45C), 0x45F, 0x490, 0x491, *range(0x2010, 0x2016), *range(0x2018, 0x201F),
         0x2020, 0x2021, 0x2022, 0x2026, 0x2030, 0x2032, 0x2033, 0x2039, 0x203A, 0x2044, 0x20AC, 0x2116, 0x2122, 0x2126,
         0x2190, 0x2191, 0x2192, 0x2193, 0x2202, 0x2206, 0x220F, 0x2211, 0x2212, 0x221A, 0x221E, 0x222B, 0x2248, 0x2260, 0x2264,
         0x2265]
ACCENTED = [*range(0xC0, 0x180), *range(0x218, 0x21C), *range(0x386, 0x3CF), *range(0x400, 0x460), *range(0x1EA0, 0x1EFA)]
# Fonts of East Asia, where such a character may come from another font, and fonts of pictures: nobody measured them.
NO_SIGNS = {"Batang", "Dotum", "Gulim", "Malgun Gothic", "Meiryo", "Microsoft YaHei", "MS Gothic", "MS PGothic", "MS UI Gothic",
            "PMingLiU", "SimHei", "SimSun", "Yu Gothic", "Symbol", "Webdings", "Wingdings"}


def like():
    """{letter: the one it is as wide as}: each accented letter, and the blank that does not break."""
    found = {0xA0: 0x20}
    for code in ACCENTED:
        parts = unicodedata.decomposition(chr(code)).split()
        if code not in SIGNS and len(parts) == 2 and not parts[0].startswith("<"):
            base = int(parts[0], 16)
            base = found.get(base, base)
            if 0x20 <= base < 0x7F or base in SIGNS:
                found[code] = base
    return found


def signs(families):
    """How wide the characters beside ASCII are, a line for each face, and which letters are as wide as another.

    Excel measures such a character in the font the cell names, when that font has it: 54 of 54 texts of them are divided
    where Windows' own widths say, in six fonts.
    """
    alike = like()
    bases = {}
    for code, base in alike.items():
        bases.setdefault(base, []).append(code)
    spans, start = [], None
    for code, behind in zip(SIGNS, [*SIGNS[1:], None]):
        start = code if start is None else start
        if behind != code + 1:
            spans.append("%X" % start if start == code else "%X-%X" % (start, code))
            start = None
    out = ["# like;a character;those that are as wide, but where a font says otherwise (all as code points)"]
    out += ["like;%X;%s" % (base, " ".join("%X" % code for code in codes)) for base, codes in bases.items()]
    out += ["# signs;family;styles;the design advances of these characters (1/2048 em), 0 for one the font does not have;"
            "the letters that are not as wide as `like` says, and their advances", "characters " + " ".join(spans)]
    for family in families:
        rows = {}
        for slope in ("", "b", "i", "bi"):
            if family in NO_SIGNS or gdi_metrics(family, 2048, slope)[4].lower() != family.lower():
                continue
            own = dict(zip(SIGNS, sign_widths(family, slope, SIGNS)))
            own |= dict(zip(range(0x20, 0x7F), character_widths(family, 2048, slope)))
            others = ["%X %d" % (code, width) for code, width in zip(alike, sign_widths(family, slope, alike)) if width != own[alike[code]]]
            rows.setdefault(" ".join(str(own[code]) for code in SIGNS) + ";" + " ".join(others), []).append(slope or "r")
        out += ["signs;%s;%s;%s" % (family, " ".join(slopes), text) for text, slopes in rows.items()]
    return out


ADVANCE_FACES = [("Arial", s) for s in ("", "b", "i", "bi")] + [("Times New Roman", s) for s in ("", "b", "i", "bi")] + [
    ("Verdana", ""), ("Century Gothic", ""), ("Bookman Old Style", ""), ("Bookman Old Style", "i"), ("Georgia", ""),
    ("Comic Sans MS", ""), ("Palatino Linotype", ""), ("Microsoft Sans Serif", ""), ("Microsoft Sans Serif", "b"),
    ("Franklin Gothic Medium", "b"), ("Century", "b"), ("Calibri Light", "b"), ("Segoe UI Light", "b"), ("Calibri", ""),
    ("Segoe UI", ""), ("Tahoma", "b"), ("Symbol", "b"), ("MS PGothic", "b"), ("Courier New", "b"), ("Lucida Sans", "")]
ADVANCE_SCALES = [100, 90, 85, 75, 66, 50, 45, 33]
ADVANCE_ROWS = [(family, size, slope, "".join(chr(c) + "n" for c in range(first, min(first + 32, 0x7F))))
                for size in (8, 10, 11, 12) for family, slope in ADVANCE_FACES for first in (0x21, 0x41, 0x61)]


def write_advances(directory):
    """Every character of U+0021..U+007E with an n behind it, one row a third of them, at eight scales of the page."""
    fonts = [("Calibri", 11), ("Courier New", 6)] + [row[:3] for row in ADVANCE_ROWS[::3]]
    rows = {i + 1: ({}, {1: (i + 1, 1), 2: (row[3], 2 + i // 3)}) for i, row in enumerate(ADVANCE_ROWS)}
    write_book(directory, "advances", [
        Sheet("S%d" % scale, stated([4, 95]), rows, {"defaultRowHeight": 15}, {"scale": scale, "orientation": "landscape"}, 0.3)
        for scale in ADVANCE_SCALES], styles_xml(fonts, cell_xfs=[(i, "") for i in range(len(fonts))]))


def read_advances(directory):
    """Per face: how many of Excel's advances are the design value rounded to a pixel, and how many are Windows' own."""
    import pymupdf
    counts = {}
    with pymupdf.open(os.path.join(directory, "advances.pdf")) as document:
        for page in document:
            spans = [span for block in page.get_text("rawdict")["blocks"] for line in block.get("lines", []) for span in line["spans"]]
            numbers = {span["origin"][1]: int(text) for span in spans
                       for text in ["".join(c["c"] for c in span["chars"]).strip()] if text.isdigit() and "Courier" in span["font"]}
            for span in spans:
                row = min(numbers, key=lambda y: abs(y - span["origin"][1]), default=None)
                if row is None or abs(row - span["origin"][1]) > 4 or len(span["chars"]) < 4:
                    continue
                family, _, slope, _ = ADVANCE_ROWS[numbers[row] - 1]
                em = round(span["size"] / 0.12)
                design, own = character_widths(family, 2048, slope), character_widths(family, em, slope)
                count = counts.setdefault((family, slope), [0, 0, 0])
                for char, following in zip(span["chars"], span["chars"][1:]):
                    at = ord(char["c"]) - 0x20
                    if 0 < at < 95:  # a blank carries what the exporter's own rounding left over
                        advance = (following["origin"][0] - char["origin"][0]) / 0.12
                        count[0] += 1
                        count[1] += abs(advance - rounded(design[at] * em / 2048)) < 0.6
                        count[2] += abs(advance - own[at]) < 0.6
    for (family, slope), count in counts.items():
        print("%-24s %-2s %5d letters, %5d as rounding has them, %5d as Windows has them" % (family, slope, *count))
    print("all %d, %d, %d" % tuple(map(sum, zip(*counts.values()))))


def pixels(size, dpi):
    return int(float(size) * dpi / 72 + 0.5)


def gdi_max_digit(family, size, slope="", dpi=600):
    """(MDW, face) as GDI answers at `dpi`: what Excel's own measure of the grid font is."""
    digit, _, _, _, face = gdi_metrics(family, pixels(size, dpi), slope)
    return digit, face


# One device pixel in the points of Excel's PDF: a little more than 0.12, on every paper (fitted to six thousand
# lines on Letter and A4). Dividing by 0.12 puts a jump of one pixel into the middle of a page.
UNIT = 595.32 / 4960, 841.92 / 7015


def printed_edges(page):
    """The painted lines of a page in device pixels: (columns, rows, heavy boxes)."""
    vertical, horizontal, heavy = set(), set(), []
    ux, uy = UNIT
    for drawing in page.get_drawings():
        if "f" not in drawing["type"]:
            continue
        for item in drawing["items"]:
            if item[0] != "re":
                continue
            r = item[1]
            w, h = r.x1 - r.x0, r.y1 - r.y0
            if w <= 0.2 and h > 0.5:
                vertical.add(round(r.x0 / ux))
            elif h <= 0.2 and w > 0.5:
                horizontal.add(round(r.y0 / uy))
            elif w <= 1.3 or h <= 1.3:
                heavy.append((round(r.x0 / ux, 1), round(r.y0 / uy, 1), round(w / ux, 1), round(h / uy, 1)))
    return sorted(vertical), sorted(horizontal), heavy


def pitches(edges):
    return [b - a for a, b in zip(edges, edges[1:])]


def read(directory, prefix):
    import pymupdf
    for file in sorted(os.listdir(directory)):
        if not file.endswith(".pdf") or not file.startswith(prefix):
            continue
        name = file[:-4]
        side = {}
        if os.path.exists(os.path.join(directory, name + ".json")):
            with open(os.path.join(directory, name + ".json"), encoding="utf-8-sig") as f:
                side = json.load(f)
        with pymupdf.open(os.path.join(directory, file)) as document:
            print("==", name, "pages", document.page_count, "fonts",
                  sorted({f[3].split("+")[-1] for p in document for f in p.get_fonts()}))
            page_index = 0
            for sheet in side.get("sheets", [{"name": "?", "pages": document.page_count}]):
                columns, rows = [], []
                for _ in range(sheet["pages"]):
                    v, h, _heavy = printed_edges(document[page_index])
                    columns.append(pitches(v))
                    rows.append(pitches(h))
                    page_index += 1
                print("  %-10s cols %s" % (sheet["name"], columns))
                print("  %-10s rows %s" % ("", rows))


# ---------------------------------------------------------------------------------------------------
# table
# ---------------------------------------------------------------------------------------------------

DISPLAY = 168  # the dpi of the display every reading was taken at
PRINTED_SIZES = [8, 9, 10, 11, 12, 13, 14, 16, 18, 20]
ALIASES = {
    "\u5b8b\u4f53": "SimSun", "\uff2d\uff33 \uff30\u30b4\u30b7\u30c3\u30af": "MS PGothic",
    "\uff2d\uff33 \u30b4\u30b7\u30c3\u30af": "MS Gothic", "\ub9d1\uc740 \uace0\ub515": "Malgun Gothic",
    "\u65b0\u7d30\u660e\u9ad4": "PMingLiU", "\u6e38\u30b4\u30b7\u30c3\u30af": "Yu Gothic",
    "\ub3cb\uc6c0": "Dotum", "\uad74\ub9bc": "Gulim", "\u5fae\u8f6f\u96c5\u9ed1": "Microsoft YaHei",
    "\u9ed1\u4f53": "SimHei", "\u30e1\u30a4\u30ea\u30aa": "Meiryo"}


# The engine's own faces are listed too: a workbook may name one, and then it is measured as itself.
OWN = {"Caladea", "Carlito", "Gelasio", "Liberation Mono", "Liberation Sans", "Liberation Serif", "Selawik"}


def read_scales(directory):
    """Per sheet of the group fit-scale: its pages, the scale, and the pixels of its columns and rows on page 1."""
    import pymupdf
    for name, digit in (("fit-width", 434), ("fit-width-arial", 425), ("fit-height", 434), ("fit-pages", 434)):
        side, at = load(directory, name + ".json"), 0
        with pymupdf.open(os.path.join(directory, name + ".pdf")) as document:
            for sheet in side["sheets"]:
                columns, rows, _ = printed_edges(document[at])
                at += sheet["pages"]
                first = round(columns[1] - columns[0])
                scales = [s for s in range(10, 101) if int(digit * s / 100 + 0.5) == first]
                print("%-16s %-6s %d pages, scale %s, %d columns to %d px, %d rows to %d px" % (
                    name, sheet["name"], sheet["pages"], scales, len(columns) - 1, round(columns[-1] - columns[0]),
                    len(rows) - 1, round(rows[-1] - rows[0])))


def rounded(value):
    return int(value + 0.5)


def above_em(em, ascent, leading):
    """What a line has above its em, and once more below its descent: the rest of the ascent and half of the leading."""
    return max(0, ascent - em + leading // 2, (leading - 1) // 2)


def windows_line(family, size, slope):
    """(line, descent) in display pixels from those Windows gives the font: Excel's own line, but in three fonts of East Asia."""
    em = pixels(size, DISPLAY)
    _, ascent, descent, leading = gdi_metrics(family, em, slope)[:4]
    extra = above_em(em, ascent, leading)
    return em + descent + 2 * extra + 1, descent + extra


def windows_printed(family, size, slope):
    """The height of an empty row of the grid font in printer pixels: Excel's own in every font that was asked."""
    em = pixels(size, 600)
    _, ascent, descent, leading = gdi_metrics(family, em, slope)[:4]
    over = ascent - em + leading // 2
    return 8 + em + descent + 2 * over if over > 0 else 8 + min(max(ascent + descent + leading, em + 2), em + descent)


def digits(family, slope, digit, dpi):
    """The widest digit at every size as GDI hints it, or nothing where rounding the design value says the same."""
    hinted = [gdi_metrics(family, pixels(s, dpi), slope)[0] for s in LINE_SIZES]
    return "" if hinted == [rounded(pixels(s, dpi) * digit / 2048) for s in LINE_SIZES] else " ".join(map(str, hinted))


def check(directory):
    """Excel's columns, printed rows and lines against the pixels Windows gives each font: what the table rests on."""
    import pymupdf
    # Without the one font that has no outlines, MS Sans Serif: the printer does not know it, and the table does not have it.
    names = {book_name((f, s, k)): (f, s, k) for f in LINE_FAMILIES if f != "MS Sans Serif"
             for s in PRINTED_SIZES for k in ("", "b", "i", "bi")}
    names |= {"x-%02d-%d" % (i, s): (f, s, "") for i, f in enumerate(OTHER_FAMILIES) for s in PRINTED_SIZES}
    count = dict.fromkeys(("workbooks", "columns", "off", "printed columns", "printed off", "rows", "rows off", "lines", "lines off"), 0)
    for name, (family, size, slope) in names.items():
        side = load(directory, name + ".json")
        if not side:
            continue
        mdw, paper = (gdi_metrics(family, pixels(size, dpi), slope)[0] for dpi in (DISPLAY, 600))
        wanted = [int((int(256 * w) + int(128 / mdw)) / 256 * mdw) for w in WIDTHS]
        got = [rounded(w * DISPLAY / 72) for w in side["sheets"][0]["columnWidths"]]
        count["workbooks"] += 1
        count["columns"] += len(got)
        count["off"] += sum(a != b for a, b in zip(got, wanted))
        if got != wanted:
            fits = [k for k in range(3, 70) if [int((int(256 * w) + int(128 / k)) / 256 * k) for w in WIDTHS] == got]
            print("  columns:", ascii(name), ascii(family), size, slope, "Windows", mdw, "Excel", fits)
        path = os.path.join(directory, name + ".pdf")
        if not os.path.exists(path):
            continue
        with pymupdf.open(path) as document:
            edges, rows, _ = printed_edges(document[0])
        first, row = pitches(edges), windows_printed(family, size, slope)
        printed = [rounded(px * paper / mdw) for px in wanted[:len(first)]]
        count["printed columns"] += len(first)
        count["printed off"] += sum(a != b for a, b in zip(first, printed))
        count["rows"] += 1
        count["rows off"] += rows[1] - rows[0] != row
        if first != printed or rows[1] - rows[0] != row:
            print("  printed:", ascii(name), ascii(family), size, slope, "Windows", row, printed[:4], "Excel", rows[1] - rows[0], first[:4])
    for (family, size, slope), line in measured_lines(directory).items():
        count["lines"] += 1
        if line != windows_line(family, size, slope):
            count["lines off"] += 1
            print("  line:", ascii(family), size, slope, "Windows", windows_line(family, size, slope), "Excel", line)
    print(", ".join("%s %d" % (k, v) for k, v in count.items()))


def load(directory, name):
    path = os.path.join(directory, name)
    if not os.path.exists(path):
        return None
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)


def measured_lines(directory):
    """{(family, size, slope): (line, descent)} from the `lines` books."""
    found = {}
    for part in range(20):
        asked, side = load(directory, "lines-%d.fonts" % part), load(directory, "lines-%d.json" % part)
        if not asked or not side:
            continue
        lines, tall = ([rounded(h * DISPLAY / 72) for h in s["rowHeights"]] for s in side["sheets"])
        for (family, size, slope), line, with_block in zip(asked, lines, tall):
            found[family, size, slope] = (line, with_block - 538)
    return found


def kept_lines():
    """The same out of the table as it is: what Excel gave that Windows' pixels do not."""
    found = {}
    with open(TABLE, encoding="utf-8") as f:
        for text in f:
            cells = text.rstrip(LF).split(";")
            if cells[0] == "alias":
                break
            if text.startswith("#") or len(cells) != 10:
                continue
            for style in cells[1].split(" "):
                found |= {(cells[0], s, "" if style == "r" else style): line for s, line in zip(
                    LINE_SIZES, zip(map(int, cells[6].split()), map(int, cells[7].split())))}
    return found


def table(lines):
    """The data the engine lays a grid out with. One line per face; the lists only where Windows' pixels are not enough.

    `lines` are Excel's own. What is not among them is made of those pixels (`check` holds them against Excel).
    """
    out = ["# How Excel measures a font. Written by tools/oracle-probe/fs03-printed-grid.py table; never edited by hand.",
           "# family;styles;digit;ascent;descent;leading (1/2048 em);line px;descent px;digit px;printed digit px",
           "display " + str(DISPLAY), "sizes " + " ".join("%g" % s for s in LINE_SIZES)]
    for family in sorted({*LINE_FAMILIES} | OWN, key=str.lower):
        rows = {}
        for slope in ("", "b", "i", "bi"):
            face = gdi_metrics(family, 2048, slope)
            if face[4].lower() != family.lower():
                break
            upright = slope.replace("i", "") if family in NO_SIGNS else slope
            law = [windows_line(family, s, slope) for s in LINE_SIZES]
            read = law if family in OWN else [
                lines.get((family, s, slope)) or lines.get((family, s, upright)) or own for s, own in zip(LINE_SIZES, law)]
            rows.setdefault(";".join([
                "%d;%d;%d;%d" % face[:4], *("" if read == law else " ".join(str(line[at]) for line in read) for at in (0, 1)),
                digits(family, slope, face[0], DISPLAY), digits(family, slope, face[0], 600)]), []).append(slope or "r")
        for text, slopes in rows.items():
            out.append("%s;%s;%s" % (family, " ".join(slopes), text))
    out += ["alias;%s;%s" % pair for pair in ALIASES.items()]
    out.append("# advances;family;styles;the design advances of U+0020..U+007E (1/2048 em)")
    for family in sorted({*LINE_FAMILIES}, key=str.lower):
        rows = {}
        for slope in ("", "b", "i", "bi"):
            if gdi_metrics(family, 2048, slope)[4].lower() == family.lower():
                rows.setdefault(" ".join(map(str, character_widths(family, 2048, slope))), []).append(slope or "r")
        out += ["advances;%s;%s;%s" % (family, " ".join(slopes), text) for text, slopes in rows.items()]
    out.append("# text;family;style;size;how far the display advances of U+0020..U+007E are from rounding: M not at all")
    for family in TEXT_FAMILIES:
        for slope in ("", "b", "i", "bi"):
            for size in TEXT_SIZES:
                line = text_differences(family, slope, size)
                if len(line) - line.count("M") > 3 or set(line[0x61 - 0x20:0x7B - 0x20]) != {"M"}:
                    out.append("text;%s;%s;%g;%s" % (family, slope or "r", size, line))
    return out + from_the_fonts(out)


def from_the_fonts(lines):
    """The parts that need no reading of Excel's, for the families the table has."""
    measured = sorted({line.split(";")[1] for line in lines if line.startswith("advances;")}, key=str.lower)
    every = sorted({line.split(";")[0] for line in lines if line.count(";") == 9 and line.split(";")[0] not in ("# family", "text")}, key=str.lower)
    return printer_advances(measured) + heights(measured) + marks(every) + signs(measured)


TABLE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fonts", "excel-line-metrics.txt")


def write_table(lines):
    with open(TABLE, "w", encoding="utf-8", newline="") as f:
        f.write(LF.join(lines) + LF)


if __name__ == "__main__":
    if len(sys.argv) >= 3 and sys.argv[1] == "author":
        author(sys.argv[2], set(sys.argv[3:]))
    elif len(sys.argv) >= 3 and sys.argv[1] == "read":
        read(sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else "")
    elif len(sys.argv) == 3 and sys.argv[1] == "fixture":
        print(json.dumps(fixture_answers(sys.argv[2]), separators=(",", ":")).replace('{"columns"', LF + '{"columns"'))
    elif len(sys.argv) == 3 and sys.argv[1] == "template-fonts":
        print(json.dumps(template_font_answers(sys.argv[2]), separators=(",", ":")).replace('{"columns"', LF + '{"columns"'))
    elif len(sys.argv) == 3 and sys.argv[1] == "check":
        check(sys.argv[2])
    elif len(sys.argv) == 3 and sys.argv[1] == "number-room":
        print(json.dumps(number_room_answers(sys.argv[2]), separators=(",", ":")).replace("[[", "[" + LF + "[").replace("],[", "]," + LF + "["))
    elif len(sys.argv) == 3 and sys.argv[1] == "scales":
        read_scales(sys.argv[2])
    elif len(sys.argv) == 3 and sys.argv[1] == "hash":
        read_hash(sys.argv[2])
    elif len(sys.argv) == 3 and sys.argv[1] == "table":
        write_table(table(measured_lines(sys.argv[2])))
    elif len(sys.argv) == 2 and sys.argv[1] == "printer":
        write_table(table(kept_lines()))
    elif len(sys.argv) == 3 and sys.argv[1] == "advances":
        read_advances(sys.argv[2])
    else:
        sys.exit(__doc__)
