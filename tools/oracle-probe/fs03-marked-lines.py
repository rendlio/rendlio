"""FS-03 sections 3.2, 8.3 and 8.5: lines that hold raised, lowered or underlined text, and where Excel divides a text.

    python fs03-marked-lines.py author <dir>             # writes input.xlsx, input-small.xlsx, input-statement.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir>    # prints them through a hidden Excel
    python fs03-marked-lines.py answers <dir>            # prints excel.json of LAY/marked-lines

The workbooks are those of spec/fixtures/LAY/marked-lines. In the first two every row holds one cell and every sheet prints
its gridlines, so the height that Excel gives a row is read off the page. The third is a statement as an accountant writes
it, with accounting underlines under headings, amounts and totals, and under numbers that wrap or have no room.

Requires Windows, whose widths of the letters say how long a text has to be to fall on the edge, and PyMuPDF for
`answers`. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import json
import os
import sys

spec = importlib.util.spec_from_file_location("grid", os.path.join(os.path.dirname(os.path.abspath(__file__)), "fs03-printed-grid.py"))
grid = importlib.util.module_from_spec(spec)
spec.loader.exec_module(grid)

RAISED, LOWERED = '<vertAlign val="superscript"/>', '<vertAlign val="subscript"/>'
ONCE, TWICE, OTHER_LINE = '<u val="singleAccounting"/>', '<u val="doubleAccounting"/>', "<u/>"
MARKS = ["", RAISED, LOWERED, ONCE, TWICE]
MARKED_FONTS = ["Calibri", "Arial", "Times New Roman", "Aptos Narrow", "Courier New"]
SIZES = [8, 11, 14, 20]
TWO = "Hgx" + grid.LF + "two"


def font(name, size, mark="", colour=""):
    """A font record."""
    return '<font>%s<sz val="%s"/>%s<name val="%s"/><family val="2"/></font>' % (mark, size, colour, name)


def run(text, name="Calibri", size=11, mark=""):
    """One run of a rich text."""
    return '<r><rPr>%s<sz val="%s"/><rFont val="%s"/><family val="2"/></rPr><t xml:space="preserve">%s</t></r>' % (
        mark, size, name, text)


class Styles:
    """The fonts and the cell formats of one workbook, each once."""

    def __init__(self, first):
        self.fonts, self.formats, self.codes = [first], [(0, "")], []

    def of(self, record, alignment="", code=""):
        if record not in self.fonts:
            self.fonts.append(record)
        xf = self.fonts.index(record), "<alignment %s/>" % alignment if alignment else ""
        if code:
            if code not in self.codes:
                self.codes.append(code)
            xf += (0, 0, self.codes.index(code) + 1)
        if xf not in self.formats:
            self.formats.append(xf)
        return self.formats.index(xf)

    def xml(self):
        return grid.styles_xml(self.fonts, cell_xfs=self.formats, formats=self.codes)


def marks(styles):
    """One cell of each font, size and mark."""
    return [("Hgx", styles.of(font(f, s, m))) for f in MARKED_FONTS for s in SIZES for m in MARKS]


def mixed(styles):
    """Lines of several runs, and cells whose own font is another one than that of their runs."""
    out = []
    for name, size in (("Calibri", 11), ("Arial", 10), ("Times New Roman", 12)):
        plain = font(name, size)
        for alignment in ("", 'vertical="top"', 'vertical="center"', 'wrapText="1"'):
            for runs, own in (
                    (run("x", name, size) + run("2", name, size, RAISED) + run("n", name, size, LOWERED), plain),
                    (run("Hg", name, size, RAISED) + run("x", name, size, ONCE), plain),
                    (run("Hg", name, size) + run("x", "Courier New", 14), plain),
                    (run("Hg", name, size) + run("x", "Arial", 9, LOWERED), plain),
                    (run("Hgx", name, size), font(name, size, LOWERED)),
                    (run("Hgx", name, size), font("Courier New", 18)),
                    (run("Hg", name, size) + run("x", name, size), font(name, size, ONCE))):
                out.append((grid.Markup(runs), styles.of(own, alignment)))
    return out


# The value of a cell, its underline, its alignment, the height of its row, and the colour of its font.
RED = '<color rgb="FFC00000"/>'
PLACES = [("Hgx", u, a, h, "") for h in (40, 15) for u in (ONCE, TWICE) for a in ("", 'vertical="center"', 'vertical="top"')] + [
    (1234, ONCE, "", 40, ""),
    (1234, TWICE, 'horizontal="left"', 40, ""),
    ("Hgx", ONCE, 'horizontal="left" indent="2"', 40, ""),
    ("Hgx", ONCE, 'horizontal="center"', 40, ""),
    ("Hgx", ONCE, 'horizontal="right" indent="1"', 40, ""),
    ("Hgx", ONCE, "", 40, RED),
    (TWO, ONCE, 'wrapText="1"', 60, ""),
    (TWO, TWICE, 'vertical="top" wrapText="1"', 60, ""),
    (TWO, ONCE, 'vertical="center" wrapText="1"', 60, ""),
    (grid.Markup(run("Hg", mark=OTHER_LINE) + run("x")), ONCE, "", 40, ""),
    (grid.Markup(run("Hg") + run("x", mark=ONCE)), "", "", 40, ""),
    ("Hgx", ONCE, 'vertical="justify"', 40, ""),
    ("Hgx", TWICE, 'vertical="distributed"', 40, ""),
    ("Hgx", ONCE, "", 12, ""),
    ("Hgx", ONCE, "", 9, ""),
    ("Hgx", TWICE, "", 9, ""),
    ("Hgx", ONCE, 'vertical="top"', 12, ""),
    (None, ONCE, "", 40, "")]


def places(styles):
    """Accounting underlines in rows of a stated height."""
    return [(value, styles.of(font("Calibri", 11, line, colour), alignment)) for value, line, alignment, _, colour in PLACES]


# Where a text is divided: the font, the alignment and the first words. The last word is as long as just fits the fourth column.
COLUMNS = range(170, 176)  # display pixels
DIVIDED = [
    ("Calibri", 11, "", "garden knee"),
    ("Calibri", 20, "", "gold"),
    ("Arial", 10, "", "garden knee"),
    ("Times New Roman", 12, "", "garden knee"),
    ("Verdana", 9, "", "garden"),
    ("Aptos Narrow", 11, "", "garden – knee"),
    ("Calibri", 11, 'horizontal="left" indent="1"', "garden knee"),
    ("Calibri", 11, 'horizontal="right" indent="2"', "garden"),
    ("Calibri", 11, 'horizontal="center"', "garden knee"),
    ("Calibri", 11, 'horizontal="justify"', "garden knee"),
    ("Calibri", 11, 'horizontal="justify" indent="1"', "garden"),
    ("Calibri", 11, 'horizontal="distributed" indent="1"', "garden")]


def length(text, name, size):
    """Its width in pixels of the display."""
    em = int(size * grid.DISPLAY / 72 + 0.5)
    widths = grid.character_widths(name, em)
    return sum(widths[ord(c) - 32] if ord(c) < 127 else int(grid.sign_widths(name, "", [ord(c)])[0] * em / 2048 + 0.5) for c in text)


def digit_width(name, size):
    return grid.gdi_metrics(name, int(size * grid.DISPLAY / 72 + 0.5))[0]


def divided(styles):
    """Each text in six columns, a pixel apart: it has one line from the fourth on."""
    out = []
    for name, size, alignment, words in DIVIDED:
        indents = int(alignment.split('indent="')[1][0]) if "indent" in alignment else 0
        sides = 2 if "justify" in alignment or "distributed" in alignment else 1
        free = COLUMNS[3] - (2 * -(-digit_width(name, size) // 4) + 1) - indents * sides * length("   ", "Calibri", 11)
        room = max(n for n in range(1, free) if n + max(2, (n - 1) // (4 * digit_width("Calibri", 11))) <= free)
        rest = room - length(words + " ", name, size)
        last = next("n" * n + "i" * i + "r" * r + "c" * c for c in range(3) for r in range(3) for i in range(30) for n in range(30)
                    if n + i + r + c and length("n" * n + "i" * i + "r" * r + "c" * c, name, size) == rest)
        out.append((words + " " + last, styles.of(font(name, size), (alignment + ' wrapText="1"').strip())))
    return out


# A statement: the accounting formats that Excel offers in three countries, headings over several columns, a total over two rows.
DOLLARS = '_("$"* #,##0.00_);_("$"* \\(#,##0.00\\);_("$"* "-"??_);_(@_)'
EUROS = '_-* #,##0.00\\ "€"_-;\\-* #,##0.00\\ "€"_-;_-* "-"??\\ "€"_-;_-@_-'
POUNDS = '_-* #,##0.00_-;-* #,##0.00_-;_-* "-"??_-;_-@_-'
IN_RED = '#,##0.00_);[Red]\\(#,##0.00\\)'
ACROSS, WRAPPED = 'horizontal="centerContinuous"', 'wrapText="1"'
AMOUNTS = [2, 3, 5, 6, 7]


def statement(styles):
    """The headings, the amounts, a total over two rows, and a row for each of the rarer cases."""
    def of(line="", alignment="", code="", bold=False):
        return styles.of(font("Calibri", 11, ("<b/>" if bold else "") + line), alignment, code)

    def amounts(first, line, code):
        return {c: (round(first * (1 + c / 10), 2), of(line, "", code)) for c in AMOUNTS}

    heading, year = of(ONCE, ACROSS, bold=True), of(ONCE, 'horizontal="center"', bold=True)
    beside, total = of("", ACROSS, bold=True), of(TWICE, "", POUNDS, bold=True)
    rows = [
        {6: ("Unaudited figures", of(ONCE, 'horizontal="right"', bold=True))},
        {2: ("Three months ended", heading), 3: (None, beside),
         5: ("Year ended December 31,", heading), 6: (None, beside), 7: (None, beside)},
        {c: (y, year) for c, y in zip(AMOUNTS, (2025, 2026, 2024, 2025, 2026))},
        {1: ("Revenue", of())} | amounts(123456.78, "", DOLLARS),
        {1: ("Cost of sales", of())} | amounts(-74074.07, ONCE, DOLLARS),
        {1: ("Gross profit", of(bold=True))} | amounts(49382.71, TWICE, DOLLARS),
        {1: ("Taxes, in euros", of())} | amounts(-1234.5, ONCE, EUROS),
        {1: ("Fees, in pounds", of())} | amounts(-987.6, ONCE, POUNDS) | {7: (0, of(ONCE, "", '"n/a"'))},
        {1: ("Income from all", of(ONCE, WRAPPED, bold=True))}
        | {c: (v, total) for c, v in zip(AMOUNTS, (1234567.89, 2345678.9, 123456789012.25, 1234567.89, 2345678.9))}
        | {4: ("*", styles.of(font("Calibri", 20)))},
        {c: (None, total if c > 1 else of(ONCE, WRAPPED, bold=True)) for c in [1] + AMOUNTS},
        # A heading longer than the columns it is centred across, a text over both its neighbours, a column without room.
        {3: ("All figures in thousands", heading), 4: (None, beside)},
        {6: ("Subject to the final audit", of(ONCE, 'horizontal="center"'))},
        {4: (46000, of(ONCE, "", "d mmm yyyy"))},
        {4: (1234.5, of(ONCE, "", "#,##0.00"))},
        # Cells that wrap: the line stands where the number would without that, and the dash of a zero has none.
        {2: (1234.5, of(ONCE, WRAPPED)), 3: (-1234.5, of(ONCE, WRAPPED + ' horizontal="center"', IN_RED)),
         5: (0, of(ONCE, WRAPPED, DOLLARS)), 6: (-1234.5, of(TWICE, WRAPPED, DOLLARS)), 7: (1234.5, of(TWICE, WRAPPED, IN_RED))},
        {2: (-5, of(ONCE, "", "# ?/?")), 3: (-5, of(ONCE, WRAPPED, "# ?/?")), 5: (-1234.5, of(ONCE, "", IN_RED)),
         6: ("to come", of(ONCE, "", DOLLARS)), 7: ("see note", of(ONCE, WRAPPED, "[Red]@"))},
        {2: (46000, of(ONCE, "", "d mmm yyyy_)")), 3: (46000, of(ONCE, WRAPPED, "d mmm yyyy_)")),
         5: (5, of(ONCE, "", '0" units"')), 6: ("at par", of(ONCE)), 7: (1234.5, of(TWICE, 'horizontal="left" indent="1"', IN_RED))},
        # Ranges over one row and over two, some of them wrapping: these stand by what their first row holds, not by their last.
        {1: ("Checked", of(TWICE)), 2: (None, of(TWICE)), 3: ("and signed", of(TWICE, WRAPPED)), 4: (None, of(TWICE, WRAPPED)),
         5: (1234.5, of(TWICE, WRAPPED)), 6: ("by both", of(TWICE, WRAPPED)), 7: (1234.5, of(ONCE, WRAPPED))},
        {5: (None, of(TWICE, WRAPPED)), 7: (None, of(ONCE, WRAPPED))},
        {1: ("Approved", of(ONCE)), 3: ("for the board", of("", WRAPPED)), 5: (-1234.5, of(ONCE, "", IN_RED))},
        {1: (None, of(ONCE)), 2: ("*", styles.of(font("Calibri", 20))), 3: (None, of("", WRAPPED)), 5: (None, of(ONCE, "", IN_RED))},
    ]
    return grid.Sheet("Statement", grid.stated([22, 13, 13, 2, 13, 13, 13]),
                      {i: ({"ht": 24 if i in (9, 10) or i > 14 else 20, "customHeight": 1}, row) for i, row in enumerate(rows, 1)},
                      {"defaultRowHeight": 15}, margins=0.5, options={}, merges=["%s9:%s10" % (c, c) for c in "ABCEFG"] + ["A18:B18", "C18:D18", "E18:E19", "G18:G19", "A20:A21", "C20:C21", "E20:E21"])


def sheet(name, cells, heights=None):
    rows = {i: ({"ht": heights[i - 1], "customHeight": 1} if heights else {}, {1: cell}) for i, cell in enumerate(cells, 1)}
    return grid.Sheet(name, grid.stated([20]), rows, {"defaultRowHeight": 15}, margins=0.5)


def author(folder):
    small = Styles(font("Calibri", 6))
    grid.write_book(folder, "input-small", [sheet("Marks", marks(small)), sheet("Mixed", mixed(small))], small.xml())
    normal = Styles(font("Calibri", 11))
    texts = divided(normal)
    grid.write_book(folder, "input", [
        sheet("Places", places(normal), [place[3] for place in PLACES]),
        grid.Sheet("Divided", grid.stated([(px * 256 // 13 + 1) / 256 for px in COLUMNS]),
                   {1 + 6 * i + c: ({}, {1 + c: text}) for i, text in enumerate(texts) for c in range(6)},
                   {"defaultRowHeight": 15}, margins=0.5),
    ], normal.xml())
    ledger = Styles(font("Calibri", 11))
    page = statement(ledger)
    grid.write_book(folder, "input-statement", [page], ledger.xml())


def lines_of(page, left, right):
    """Every accounting line of a page: left, top, right, foot and colour. A run's own is shorter."""
    boxes = [(item[1], drawing["fill"]) for drawing in page.get_drawings() for item in drawing["items"] if item[0] == "re"]
    return sorted({(*(round(v / 0.12) for v in box), int("".join("%02X" % round(part * 255) for part in fill), 16))
                   for box, fill in boxes if left < box.x0 / 0.12 < right and box.width > 18 and 0.3 < box.height < 2},
                  key=lambda box: (box[1], box[0]))


def baselines_of(page):
    return sorted({round(span["origin"][1] / 0.12) for block in page.get_text("dict")["blocks"]
                   for line in block.get("lines", ()) for span in line["spans"]})


def texts_of(page):
    """Where every text of a page begins: x and baseline. What a format puts at the other side of its cell is a text of its own."""
    return sorted({(round(letters[0]["origin"][1] / 0.12), round(letters[0]["origin"][0] / 0.12))
                   for block in page.get_text("rawdict")["blocks"] for line in block.get("lines", ()) for span in line["spans"]
                   if (letters := [c for c in span["chars"] if c["c"].strip()])})


def answers(folder):
    """Per page the edges of the rows; of `Places` also each baseline and each line of a cell (left, top, right, foot), of the
    statement each line with its colour, and where each text begins."""
    import pymupdf
    answer = {"build": None, "unitPt": 0.12, "workbooks": {}}
    for name in ("input", "input-small", "input-statement"):
        side = grid.load(folder, name + ".json")
        answer["build"] = side["build"]
        pages = []
        with pymupdf.open(os.path.join(folder, name + ".pdf")) as document:
            for page in document:
                if name == "input-statement":
                    pages.append({"rows": [], "lines": lines_of(page, 0, 1e9), "texts": [(x, y) for y, x in texts_of(page)]})
                    continue
                columns, rows, _ = grid.printed_edges(page)
                found = {"rows": rows}
                if name == "input" and len(pages) < side["sheets"][0]["pages"]:
                    found["lines"] = [line[:4] for line in lines_of(page, columns[0], columns[1] - 4)]
                    found["baselines"] = baselines_of(page)
                pages.append(found)
        answer["workbooks"][name + ".xlsx"] = {"sheets": {s["name"]: s["pages"] for s in side["sheets"]}, "pages": pages}
    sys.stdout.write(json.dumps(answer, separators=(",", ":")).replace('{"rows"', "\n" + '{"rows"') + "\n")


if __name__ == "__main__":
    verb = sys.argv[1] if len(sys.argv) == 3 else ""
    if verb not in ("author", "answers"):
        sys.exit(__doc__)
    author(sys.argv[2]) if verb == "author" else answers(sys.argv[2])
