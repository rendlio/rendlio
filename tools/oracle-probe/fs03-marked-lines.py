"""FS-03 sections 3.2, 8.3 and 8.5: lines that hold raised, lowered or underlined text, and where Excel divides a text.

    python fs03-marked-lines.py author <dir>             # writes input.xlsx and input-small.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir>    # prints them through a hidden Excel
    python fs03-marked-lines.py answers <dir>            # prints excel.json of LAY/marked-lines

The workbooks are those of spec/fixtures/LAY/marked-lines. Every row holds one cell and every sheet prints its gridlines,
so the height that Excel gives a row is read off the page.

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
        self.fonts, self.formats = [first], [(0, "")]

    def of(self, record, alignment=""):
        if record not in self.fonts:
            self.fonts.append(record)
        xf = self.fonts.index(record), "<alignment %s/>" % alignment if alignment else ""
        if xf not in self.formats:
            self.formats.append(xf)
        return self.formats.index(xf)

    def xml(self):
        return grid.styles_xml(self.fonts, cell_xfs=self.formats)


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


def answers(folder):
    """Per page the edges of the rows; of `Places` also each line of a cell (left, top, right, foot) and each baseline."""
    import pymupdf
    answer = {"build": None, "unitPt": 0.12, "workbooks": {}}
    for name in ("input", "input-small"):
        side = grid.load(folder, name + ".json")
        answer["build"] = side["build"]
        pages = []
        with pymupdf.open(os.path.join(folder, name + ".pdf")) as document:
            for page in document:
                columns, rows, _ = grid.printed_edges(page)
                found = {"rows": rows}
                if name == "input" and len(pages) < side["sheets"][0]["pages"]:
                    boxes = [item[1] for drawing in page.get_drawings() for item in drawing["items"] if item[0] == "re"]
                    found["lines"] = sorted(
                        {tuple(round(v / 0.12) for v in box) for box in boxes
                         if columns[0] < box.x0 / 0.12 < columns[1] - 4 and box.width > 18 and box.height > 0.3},  # a run's own is shorter
                        key=lambda box: (box[1], box[0]))
                    found["baselines"] = sorted({round(span["origin"][1] / 0.12) for block in page.get_text("dict")["blocks"]
                                                 for line in block.get("lines", ()) for span in line["spans"]})
                pages.append(found)
        answer["workbooks"][name + ".xlsx"] = {"sheets": {s["name"]: s["pages"] for s in side["sheets"]}, "pages": pages}
    sys.stdout.write(json.dumps(answer, separators=(",", ":")).replace('{"rows"', "\n" + '{"rows"') + "\n")


if __name__ == "__main__":
    verb = sys.argv[1] if len(sys.argv) == 3 else ""
    if verb not in ("author", "answers"):
        sys.exit(__doc__)
    author(sys.argv[2]) if verb == "author" else answers(sys.argv[2])
