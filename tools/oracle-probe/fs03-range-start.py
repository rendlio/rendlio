"""FS-03 section 4.2: where Excel's automatic print range begins.

    python fs03-range-start.py author <dir>    # one workbook per case
    python fs03-range-start.py export <dir>    # Excel's own PDF of each that has none, through a hidden Excel of its own
    python fs03-range-start.py read <dir>      # pages, scale, and where the first word, line and picture stand

No sheet states a print area (but the two "area" cases) and none has a value in A1, unless the case says so. Every sheet prints its
gridlines, so the printed range is what the lines enclose. Letter paper, all margins one inch: the paper's
corner is (0, 0), and the block's own corner is (72, 72) but for the 0.48 pt Excel sets the cells in.

Needs openpyxl and Pillow to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import io
import os
import subprocess
import sys
import zipfile

COLUMN, ROW = 52.08, 14.52  # a default column and row of Calibri 11 on paper, in points


def value(sheet, cell="D4", text="x"):
    sheet[cell] = text


def bold(sheet, cell):
    from openpyxl.styles import Font
    sheet[cell].font = Font(name="Calibri", size=11, bold=True)


def hide(sheet, rows=(), columns=()):
    for row in rows:
        sheet.row_dimensions[row].hidden = True
    for column in columns:
        sheet.column_dimensions[column].hidden = True


def picture(sheet, anchor):
    from openpyxl.drawing.image import Image
    from PIL import Image as Pixels
    data = io.BytesIO()
    Pixels.new("RGB", (96, 48), (0, 90, 200)).save(data, "PNG")
    image = Image(data)
    image.width, image.height, image.anchor = 96, 48, anchor
    sheet.add_image(image)


def fit(sheet):
    sheet.sheet_properties.pageSetUpPr.fitToPage = True
    sheet.page_setup.fitToWidth = sheet.page_setup.fitToHeight = 1


def centre(sheet):
    sheet.print_options.horizontalCentered = sheet.print_options.verticalCentered = True


def merge(sheet, hidden, zero_height=False):
    """A value in C5 of the merged C5:C9; the other four rows are in the file only where they are hidden."""
    value(sheet, "C5")
    sheet.merge_cells("C5:C9")
    hide(sheet, rows=hidden)
    sheet.sheet_format.zeroHeight = zero_height or None


def area(sheet, reference):
    from openpyxl.workbook.defined_name import DefinedName
    name = "_xlnm.Print_Area"
    sheet.defined_names[name] = DefinedName(name, attr_text="%s!%s" % (sheet.title, reference))


def block(sheet, first_row, first_column):
    for row in range(first_row, 81):
        for column in range(first_column, 13):
            sheet.cell(row, column, row)


LONG = "0123456789" * 3  # 169 points in Calibri 11: a little more than three default columns


def align(sheet, cell, **how):
    from openpyxl.styles import Alignment
    sheet[cell].alignment = Alignment(**how)


def fill(sheet, cell):
    from openpyxl.styles import PatternFill
    sheet[cell].fill = PatternFill("solid", fgColor="FFF2CC")


def column_fill(sheet, column):
    from openpyxl.styles import PatternFill
    sheet.column_dimensions[column].fill = PatternFill("solid", fgColor="FFF2CC")


def gradient(sheet, cell):
    from openpyxl.styles import GradientFill
    sheet[cell].fill = GradientFill(stop=("FFFFFF", "4472C4"))


def diagonal_line(sheet, cell):
    from openpyxl.styles import Border, Side
    sheet[cell].border = Border(diagonal=Side(style="thin"), diagonalUp=True)


def bottom_line(sheet, cell):
    from openpyxl.styles import Border, Side
    sheet[cell].border = Border(bottom=Side(style="thin"))


def rule_fill(sheet, reference):
    from openpyxl.formatting.rule import FormulaRule
    from openpyxl.styles import PatternFill
    sheet.conditional_formatting.add(reference, FormulaRule(formula=["TRUE"], fill=PatternFill("solid", bgColor="FFC7CE")))


def empty_merge(sheet):
    value(sheet, "A1")
    sheet.merge_cells("D4:E6")


def digits(count):
    return ("0123456789" * 20)[:count]


def column_break(sheet, after):
    from openpyxl.worksheet.pagebreak import Break
    sheet.col_breaks.append(Break(id=after))


def underline(sheet, cell):
    from openpyxl.styles import Font
    sheet[cell].font = Font(name="Calibri", size=11, underline="single")


def words(count):
    """Numbered words, so that what a page shows of a text can be read off it."""
    return " ".join("w%03d" % i for i in range(1, count + 1))


def titles(sheet, columns):
    sheet.print_title_cols = columns


CASES = {
    "value-a1": lambda s: value(s, "A1"),
    "value-d4": value,
    "hidden-row-below-empty": lambda s: (value(s, "C5"), hide(s, rows=[5])),
    "hidden-row-below-stated": lambda s: (value(s, "C5"), hide(s, rows=[5]),
                                          [setattr(s.row_dimensions[r], "height", 20) for r in range(1, 5)]),
    "hidden-row-between": lambda s: (value(s, "C5"), value(s, "C2"), hide(s, rows=[2, 5])),
    "hidden-all-rows": lambda s: (value(s, "C5"), hide(s, rows=range(1, 6))),
    "hidden-column-right-of-empty": lambda s: (value(s, "E2"), hide(s, columns=["E"])),
    "hidden-column-visible-row": lambda s: (value(s, "C5"), hide(s, columns=["C"])),
    "hidden-row-last": lambda s: (value(s, "A1"), value(s, "C60"), hide(s, rows=[60])),
    "hidden-column-last": lambda s: (value(s, "A1"), value(s, "M3"), hide(s, columns=["M"])),
    "hidden-row-first": lambda s: (value(s, "A1"), value(s, "C5"), hide(s, rows=[1])),
    "hidden-merge-anchor": lambda s: merge(s, [5]),
    "hidden-merge-whole": lambda s: merge(s, range(5, 10)),
    "hidden-merge-zero-height": lambda s: merge(s, [5], zero_height=True),
    "zero-column-width": lambda s: value(s, "E2"),
    "zero-column-rounded": lambda s: (value(s, "E2"), setattr(s.column_dimensions["E"], "width", 0.03)),
    "zero-row-height": lambda s: value(s, "C5"),
    "area-whole-columns": lambda s: (value(s), area(s, "$A:$E")),
    "area-whole-rows": lambda s: (value(s), area(s, "$2:$6")),
    "area-past-content": lambda s: (value(s), area(s, "$J:$K")),
    "area-before-content": lambda s: (value(s), area(s, "$A:$B")),
    "area-longer-beside": lambda s: (value(s, "A5"), value(s, "D40"), area(s, "$A:$B")),
    "area-rows-past-content": lambda s: (value(s), area(s, "$9:$12")),
    "area-merge-below": lambda s: (value(s), value(s, "A10"), s.merge_cells("A10:B12"), area(s, "$A:$E")),
    "area-merge-from-beside": lambda s: (value(s), value(s, "D10"), s.merge_cells("D10:F12"), area(s, "$F:$G")),
    "area-picture-below": lambda s: (value(s), picture(s, "B20"), area(s, "$A:$E")),
    "area-picture-beside": lambda s: (value(s), picture(s, "H20"), area(s, "$A:$E")),
    "area-empty-sheet": lambda s: area(s, "$A:$A"),
    "area-hidden-last": lambda s: (value(s), value(s, "B60"), hide(s, rows=[60]), area(s, "$A:$E")),
    "area-styled-last": lambda s: (value(s), bold(s, "B60"), area(s, "$A:$E")),
    "text-past-last": lambda s: value(s, "A1", "0123456789" * 3),
    "text-past-paper": lambda s: value(s, "A1", "0123456789" * 12),
    "fit-from-a1": lambda s: (block(s, 1, 1), fit(s)),
    "fit-from-e41": lambda s: (block(s, 41, 5), fit(s)),
    "centre-d4": lambda s: (value(s), centre(s)),
    "right-to-left-d4": lambda s: (value(s), setattr(s.sheet_view, "rightToLeft", True)),
    "right-to-left-a1": lambda s: (value(s, "A1"), value(s), setattr(s.sheet_view, "rightToLeft", True)),
    "picture-d4": lambda s: picture(s, "D4"),
    "picture-m60": lambda s: picture(s, "M60"),
    "picture-m60-fit": lambda s: (picture(s, "M60"), fit(s)),
    "picture-hidden-rows": lambda s: (picture(s, "D4"), hide(s, rows=range(4, 9))),
    # What makes the range wider: texts that run past their column, and what else counts.
    "touch-right": lambda s: (value(s, "C3", LONG), align(s, "C3", horizontal="right")),
    "touch-right-short": lambda s: (value(s, "E3", LONG), align(s, "E3", horizontal="right")),
    "touch-centre": lambda s: (value(s, "C3", LONG), align(s, "C3", horizontal="center")),
    "touch-centre-a": lambda s: (value(s, "A1", LONG), align(s, "A1", horizontal="center")),
    "touch-wrap": lambda s: (value(s, "A1", LONG), align(s, "A1", wrap_text=True)),
    "touch-blocked": lambda s: (value(s, "A1", LONG), value(s, "B1")),
    "touch-blocked-far": lambda s: (value(s, "A1", LONG), value(s, "C1")),
    "touch-filled": lambda s: (value(s, "A1", LONG), fill(s, "B1")),
    "touch-hidden-column": lambda s: (value(s, "A1", LONG), hide(s, columns=["B"])),
    "touch-number": lambda s: (value(s, "A1", 123456789012), setattr(s["A1"], "number_format", "0")),
    "touch-hidden-row": lambda s: (value(s, "A1"), value(s, "A5", LONG), hide(s, rows=[5])),
    "touch-fill": lambda s: (value(s, "A1", LONG), align(s, "A1", horizontal="fill")),
    "touch-continuous": lambda s: (value(s, "A1", LONG), align(s, "A1", horizontal="centerContinuous"),
        align(s, "B1", horizontal="centerContinuous")),
    "touch-turned": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=45)),
    "touch-merged": lambda s: (value(s, "A1", LONG), s.merge_cells("A1:B1")),
    "touch-shrink": lambda s: (value(s, "A1", LONG), align(s, "A1", shrink_to_fit=True)),
    "touch-fit": lambda s: (value(s, "A1", "0123456789" * 12), fit(s)),
    "touch-area-rows": lambda s: (value(s, "A1", LONG), area(s, "$1:$3")),
    "touch-area-columns": lambda s: (value(s, "A1", LONG), area(s, "$A:$B")),
    "touch-bool-error": lambda s: (value(s, "A1", True), setattr(s.column_dimensions["A"], "width", 2)),
    "touch-diagonal": lambda s: (value(s, "A1"), diagonal_line(s, "D4")),
    "touch-column-style": lambda s: (value(s, "A1"), column_fill(s, "D")),
    "touch-gradient": lambda s: (value(s, "A1"), gradient(s, "D4")),
    "touch-empty-text": lambda s: (value(s, "A1"), value(s, "D4", "EMPTY")),
    "touch-space": lambda s: (value(s, "A1"), value(s, "D4", " ")),
    "touch-cf-past": lambda s: ([value(s, "A%d" % i) for i in (1, 2, 3)], rule_fill(s, "A1:D200")),
    "touch-cf-inside": lambda s: ([value(s, "A%d" % i) for i in (1, 2, 3)], bold(s, "F9"), rule_fill(s, "C2:D6")),
    "touch-row-style": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-formula-empty": lambda s: (value(s, "A1"), value(s, "D4", "EMPTY")),
    "touch-inline-empty": lambda s: (value(s, "A1"), value(s, "D4", "EMPTY")),
    "touch-cf-styled": lambda s: ([value(s, "A%d" % i) for i in (1, 2, 3)],
        [bold(s, c + str(k)) for c in "BCD" for k in (4, 5, 6)], rule_fill(s, "C2:D6")),
    "touch-row-border": lambda s: (value(s, "A1"), bottom_line(s, "A1")),
    "touch-row-bold": lambda s: (value(s, "A1"), bold(s, "A1")),
    "touch-row-plain": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-row-height": lambda s: value(s, "A1"),
    "touch-row-hidden": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-row-gap": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-row-alone": lambda s: fill(s, "A1"),
    "touch-row-many": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-row-two-columns": lambda s: (value(s, "A1"), value(s, "B1"), fill(s, "A1")),
    "touch-justify": lambda s: (value(s, "A1", LONG), align(s, "A1", horizontal="justify")),
    "touch-line-feed": lambda s: (value(s, "A1", "01234567\n01234567"), align(s, "A1", wrap_text=False)),
    "touch-hidden-last": lambda s: (value(s, "A1", LONG), hide(s, columns=["D", "E"])),
    "touch-hidden-value": lambda s: (value(s, "A1", LONG), value(s, "B1"), hide(s, columns=["B"])),
    "touch-merged-right": lambda s: (value(s, "A1", LONG), s.merge_cells("B1:C2")),
    "touch-merged-spill": lambda s: (value(s, "A1", LONG), align(s, "A1", horizontal="center"),
        s.merge_cells("A1:B1")),
    "touch-stacked": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=255)),
    "touch-turned90": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=90)),
    "touch-turned-left": lambda s: (value(s, "C3", LONG), align(s, "C3", text_rotation=135)),
    "touch-error": lambda s: (value(s, "A1", "#N/A"), setattr(s.column_dimensions["A"], "width", 1)),
    "touch-format-text": lambda s: (value(s, "A1", 5),
        setattr(s["A1"], "number_format", '"a long literal beside the number" 0')),
    "touch-format-of-text": lambda s: (value(s, "A1", "ab"),
        setattr(s["A1"], "number_format", '"a long literal beside "@')),
    "touch-merge-empty": empty_merge,
    "touch-merge-hidden": lambda s: (empty_merge(s), hide(s, rows=[4, 5, 6])),
    "touch-text-to-merge": lambda s: (value(s, "A1", LONG), s.merge_cells("C1:D1")),
    "touch-text-over-bold": lambda s: (value(s, "A1", LONG), bold(s, "B1"), bold(s, "C1")),
    "touch-rows-after-20": lambda s: (value(s, "A20"), fill(s, "A20")),
    "touch-rows-after-16": lambda s: (value(s, "A16"), fill(s, "A16")),
    "touch-text-empty-neighbour": lambda s: (value(s, "A1", LONG), value(s, "B1", "EMPTY")),
    "touch-turned-off-left": lambda s: (value(s, "B1", LONG), align(s, "B1", text_rotation=30, horizontal="right")),
    "touch-turned-centre": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=60, horizontal="center")),
    "touch-turned-down": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=120)),
    "touch-turned-wrap": lambda s: (value(s, "A1", LONG), align(s, "A1", text_rotation=45, wrap_text=True)),
    "touch-rows-6to30": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-rows-6to15": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-rows-40": lambda s: (value(s, "A1"), fill(s, "A1")),
    "touch-rows-6and40": lambda s: (value(s, "A1"), fill(s, "A1")),
    # Texts over the edge of a page: nine default columns to a page, A to I, J to R, S to AA.
    "edge-left": lambda s: value(s, "A1", words(40)),
    "edge-last-column": lambda s: (value(s, "I2", words(8)), value(s, "I4", "short"), value(s, "J6", "x")),
    "edge-right": lambda s: (value(s, "K1", words(30)), align(s, "K1", horizontal="right"), value(s, "A3")),
    "edge-centre": lambda s: (value(s, "I1", words(12)), align(s, "I1", horizontal="center"), value(s, "A3")),
    "edge-value": lambda s: (value(s, "H1", words(20)), value(s, "K1", "stop"), value(s, "H3", words(20)), value(s, "J3", "stop")),
    "edge-area": lambda s: (value(s, "A1", words(40)), area(s, "$A$1:$L$4")),
    "edge-area-inside": lambda s: (value(s, "A1", words(40)), value(s, "C3", words(40)), area(s, "$C$1:$N$4")),
    "edge-run": lambda s: (value(s, "H1", words(6)), [align(s, c + "1", horizontal="centerContinuous") for c in "HIJKL"], value(s, "A3")),
    "edge-titles": lambda s: (value(s, "B1", words(30)), value(s, "H2", words(8)), value(s, "A3", "t"), titles(s, "A:B")),
    "edge-titles-short": lambda s: (value(s, "B1", words(5)), value(s, "T3", "x"), titles(s, "A:B")),
    "edge-break": lambda s: (value(s, "A1", words(12)), column_break(s, 3)),
    "edge-rows": lambda s: (value(s, "A1", words(40)), value(s, "A60", words(40)), align(s, "A60", vertical="top")),
    "edge-underline": lambda s: (value(s, "H1", words(12)), underline(s, "H1")),
    "edge-merge": lambda s: (value(s, "H1", words(12)), s.merge_cells("H1:M1"), value(s, "F2", words(30)), s.merge_cells("K2:L2")),
    # The same with a value 1 to 7 columns behind the text, in rows of their own; shorter texts; and one from further off.
    "edge-stops": lambda s: ([(value(s, "H%d" % (r + 1), words(20)), value(s, c + str(r + 1), "stop")) for r, c in enumerate("IJKLMNO")],
        value(s, "H8", words(20)), value(s, "H9", words(4)), (value(s, "H10", words(4)), value(s, "J10", "stop")),
        (value(s, "G11", words(20)), value(s, "J11", "stop")), (value(s, "A12", words(20)), value(s, "J12", "stop")),
        (value(s, "H13", words(20)), value(s, "J13", 5)), (value(s, "H14", words(20)), value(s, "J14", "stop"), value(s, "L14", "stop"))),
    "edge-titles-more": lambda s: (value(s, "H1", words(8)), value(s, "C2", words(20)), value(s, "B3", words(20)),
        (value(s, "A4", words(20)), value(s, "B4", "v")), value(s, "A5", words(20)), (value(s, "A6", "t"), value(s, "H6", words(20))),
        (value(s, "C7", words(20)), value(s, "J7", "stop")), (value(s, "B8", words(20)), value(s, "J8", "stop")), titles(s, "A:B")),
    "edge-back": lambda s: [(value(s, "K%d" % r, words(20)), align(s, "K%d" % r, horizontal="right")) for r in range(1, 8)]
        + [value(s, c + str(r), "stop") for r, c in ((2, "H"), (3, "G"), (4, "F"), (5, "J"), (6, "I"), (7, "A"))],
    "edge-scale": lambda s: (value(s, "A1", words(60)), setattr(s.page_setup, "scale", 60)),
}


# A size of nothing in a row or column that is not hidden, which openpyxl does not write.
def texts(cells):
    """A sheet of nothing but these cells; a number stands for a text of so many words."""
    return lambda sheet: [value(sheet, cell, words(text) if isinstance(text, int) else text) for cell, text in cells.items()]


STOPPED = {**{"H%d" % r: 20 for r in range(1, 9)}, **{"J%d" % r: "stop" for r in range(1, 9)}}

# With which texts Excel goes on on the next page (FS-03 OPEN-61): H is the last column of the first one.
CASES.update({"next-" + name: texts(cells) for name, cells in {
    "stops-k-j": dict(H1=20, K1="stop", H3=20, J3="stop"), "stops-k-j-filled": dict(H1=20, K1="stop", A2="x", H3=20, J3="stop"),
    "stops-j-k": dict(H1=20, J1="stop", H3=20, K3="stop"), "stops-k-j-other": dict(H1=19, K1="stop", H3=20, J3="stop"),
    "stop-j-row-3": dict(H3=20, J3="stop"), "stop-j": dict(H1=20, J1="stop"), "stop-l": dict(H1=20, L1="stop"), "stop-m": dict(H1=20, M1="stop"),
    "stop-j-value-k": dict(H1=20, J1="stop", K3="x"), "stop-k-value-l": dict(H1=20, K1="stop", L3="x"),
    "stop-k-value-z": dict(H1=20, K1="stop", Z3="x"), "stop-n-value-j": dict(H1=20, N1="stop", J3="x"),
    "short": dict(H1=4, A3="x"), "short-row-3": dict(H3=4, A5="x"), "short-value-k": dict(H3=4, K5="x"), "short-value-beside": dict(H3=4, K3="x"),
    "short-rows": {"H%d" % r: 4 for r in range(1, 9)}, "short-rows-gaps": {"H%d" % r: 4 for r in range(1, 17, 2)},
    "rows": STOPPED, "rows-gaps": {column + str(r): text for r in range(1, 17, 2) for column, text in (("H", 20), ("J", "stop"))},
    "rows-and-text": {**STOPPED, "H9": 20}, "rows-and-value": {**STOPPED, "Z9": "x"}, "rows-and-both": {**STOPPED, "H9": 20, "Z9": "x"},
    "short-and-text": dict(H3=4, K5="x", H7=20), "title-and-text": dict(B1=30, H2=8, A3="t"),
    "value-z": dict(H1=20, Z3="x"), "eight-value-z": dict(H1=8, Z3="x"), "thirty-value-z": dict(H1=30, Z3="x"),
    "from-a-value-z": dict(A1=16, Z3="x"), "long-from-a-value-z": dict(A1=40, Z3="x"),
    "from-a-value-j": dict(A1=16, J3="x"), "long-from-a-value-j": dict(A1=40, J3="x"),
    "eight-value-k": dict(H1=8, K3="x"), "eight-value-l": dict(H1=8, L3="x"), "eight-value-m": dict(H1=8, M3="x"),
}.items()})



def numbers(count):
    """So many characters, every fifth place a new number: the last number read says where a text ends."""
    return "".join("%04d " % i for i in range(count // 5 + 1))[:count]


def runs(*parts):
    """One cell of several runs, each (text, whether it is bold) or (text, None) for one without a format of its own."""
    from openpyxl.cell.rich_text import CellRichText, TextBlock
    from openpyxl.cell.text import InlineFont
    return CellRichText(*(text if bold is None else TextBlock(InlineFont(rFont="Calibri", sz=11, b=bold or None), text)
                          for text, bold in parts))


def slope(angle, height, cell="A1", text=LONG * 3, **how):
    """A text turned by an angle in a row somebody set to a height."""
    return lambda sheet: (value(sheet, cell, text), align(sheet, cell, text_rotation=angle, **how),
                          setattr(sheet.row_dimensions[1], "height", height))


# How much of a text on one line Excel prints (FS-03 section 8.8): its first 1,024 characters.
MANY = numbers(3000)
CASES.update({
    "long-plain": lambda s: value(s, "A1", MANY),
    "long-code-before": lambda s: (value(s, "A1", MANY), setattr(s["A1"], "number_format", '"a literal of thirty characters"@')),
    "long-code-behind": lambda s: (value(s, "A1", numbers(1010)), setattr(s["A1"], "number_format", '@"a literal of thirty characters"')),
    "long-formula": lambda s: value(s, "A1", "EMPTY"),
    "long-continuous": lambda s: (value(s, "C1", MANY), [align(s, c + "1", horizontal="centerContinuous") for c in "CD"]),
    "long-shrunk": lambda s: (value(s, "A1", numbers(2000)), align(s, "A1", shrink_to_fit=True), setattr(s.column_dimensions["A"], "width", 80)),
    "long-turned": lambda s: (value(s, "A1", MANY), align(s, "A1", text_rotation=1)),
    "long-turned-set": slope(1, 200, text=MANY),
    "long-runs-bold": lambda s: value(s, "A1", runs((MANY[:1500], True), (MANY[1500:], True))),
    "long-runs-cell-font": lambda s: value(s, "A1", runs((MANY[:1500], None), (MANY[1500:], False))),
    "long-runs-three": lambda s: value(s, "A1", runs((MANY[:600], None), (MANY[600:1200], True), (MANY[1200:], None))),
    "long-runs-right": lambda s: (value(s, "CZ1", runs((MANY[:1500], None), (MANY[1500:], True))), align(s, "CZ1", horizontal="right")),
})

# The same in a cell whose format is a code of its own.
CASES.update({"code-%s-%d" % (name, count): (lambda s, code=code, count=count, wrap=wrap: (
    value(s, "A1", numbers(count)), setattr(s["A1"], "number_format", code), align(s, "A1", wrap_text=wrap)))
    for name, code, wrap, counts in (("text", "@", False, (250, 260, 1000, 3000)), ("adds", '"abcd"@', False, (250, 251, 252, 255, 256, 260)),
                                     ("adds-wrap", '"abcd"@', True, (250, 260)), ("date", "yyyy-mm-dd", False, (250, 260, 3000)))
    for count in counts})

# An indent is kept in a byte (section 8.4). openpyxl writes none above 255, so the file gets it afterwards.
INDENTS = {"indent-%s-%d" % (side, count): (side, count) for side in ("left", "right") for count in (250, 255, 256, 257, 300, 1000, 100000)}
CASES.update({name: (lambda s, side=side: (value(s, "A1" if side == "left" else "AZ1"),
                                          align(s, "A1" if side == "left" else "AZ1", horizontal=side, indent=97)))
              for name, (side, _) in INDENTS.items()})

# How far a turned text reaches in a row lower than the text is high (section 4.2 (f)).
CASES.update({"slope-%d-%g" % (angle, height): slope(angle, height) for angle, heights in {
    10: (6, 7.5, 9, 10.5, 12), 30: (22.5, 24, 25.5, 27, 28.5, 30, 31.5, 54, 57, 60), 45: (39, 40.5, 42, 43.5, 45, 48, 51, 54, 93, 96, 99, 102, 105),
    60: (66, 69, 72, 75, 78, 81, 84, 87, 90), 75: (138, 144, 150, 156, 162, 168, 180, 192)}.items() for height in heights})
CASES.update({"slope-%s-%g" % (name, height): slope(45, height, **how) for name, how in {
    "left": dict(horizontal="left"), "indent": dict(horizontal="left", indent=2), "centre": dict(cell="C1", horizontal="center"),
    "top": dict(vertical="top"), "middle": dict(vertical="center"), "right": dict(cell="C1", horizontal="right")}.items()
    for height in (36, 42, 48, 54, 96)})
CASES.update({"slope-down-%s-%g" % (side, height): slope(135, height, cell="C1", horizontal=side)
              for side in ("left", "center") for height in (36, 48, 96)})

EMPTY = '<c r="D4" t="inlineStr"><is><t>EMPTY</t></is></c>'


def whole(*rows):
    """Rows that hold nothing and are formatted as a whole, below the last one with a cell."""
    return "</sheetData>", "".join('<row r="%d" s="1" customFormat="1"/>' % row for row in rows) + "</sheetData>"


ZERO = {"zero-column-width": ('<sheetData>', '<cols><col min="5" max="5" width="0" customWidth="1"/></cols><sheetData>'),
        "zero-row-height": ('<row r="5"', '<row r="5" ht="0" customHeight="1"'),
        "touch-empty-text": (EMPTY, '<c r="D4" t="str"><v></v></c>'),
        "touch-formula-empty": (EMPTY, '<c r="D4" t="str"><f>IF(A9="","","")</f><v></v></c>'),
        "touch-inline-empty": (EMPTY, '<c r="D4" t="inlineStr"><is><t></t></is></c>'),
        "touch-text-empty-neighbour": (EMPTY.replace("D4", "B1"), '<c r="B1" t="str"><v></v></c>'),
        "long-formula": (EMPTY.replace("D4", "A1"), '<c r="A1" t="str"><f>REPT("0123 ",600)</f><v>%s</v></c>' % ("0123 " * 600)),
        "touch-row-style": whole(6), "touch-row-border": whole(6), "touch-row-bold": whole(6),
        "touch-row-hidden": ("</sheetData>", '<row r="6" s="1" customFormat="1" hidden="1"/></sheetData>'),
        "touch-row-plain": ("</sheetData>", '<row r="6" s="1"/></sheetData>'),
        "touch-row-height": ("</sheetData>", '<row r="6" ht="40" customHeight="1"/></sheetData>'),
        "touch-row-gap": whole(6, 9), "touch-row-alone": whole(6), "touch-row-two-columns": whole(6),
        "touch-row-many": whole(*range(6, 120)), "touch-rows-6to30": whole(*range(6, 31)),
        "touch-rows-6to15": whole(*range(6, 16)), "touch-rows-40": whole(40), "touch-rows-6and40": whole(6, 40),
        "touch-rows-after-20": whole(*range(22, 90)), "touch-rows-after-16": whole(*range(17, 90))}


def patch(path, old, new, part="xl/worksheets/sheet1.xml"):
    with zipfile.ZipFile(path) as package:
        parts = {name: package.read(name) for name in package.namelist()}
    text = parts[part].decode()
    assert text.count(old) == 1, path
    parts[part] = text.replace(old, new).encode()
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as package:
        for name, data in parts.items():
            package.writestr(name, data)


def author(directory):
    from openpyxl import Workbook
    from openpyxl.worksheet.properties import PageSetupProperties
    os.makedirs(directory, exist_ok=True)
    for name, build in CASES.items():
        book = Workbook()
        sheet = book.active
        sheet.sheet_properties.pageSetUpPr = PageSetupProperties()
        sheet.print_options.gridLines = True
        sheet.page_setup.paperSize = 1
        for side in ("left", "right", "top", "bottom"):
            setattr(sheet.page_margins, side, 1)
        build(sheet)
        path = os.path.join(directory, name + ".xlsx")
        book.save(path)
        if name in ZERO:
            patch(path, *ZERO[name])
        if name in INDENTS:
            patch(path, 'indent="97"', 'indent="%d"' % INDENTS[name][1], "xl/styles.xml")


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
    foreach ($name in $env:PROBE_CASES -split ' ') {
        $file = Get-Item -LiteralPath (Join-Path $env:PROBE_DIR "$name.xlsx")
        $book = $excel.Workbooks.Open($file.FullName, 0, $true)
        $pdf = [IO.Path]::ChangeExtension($file.FullName, '.pdf')
        try { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false) } catch { "$($file.Name): $_" }
        "$($file.BaseName) $($book.Worksheets.Item(1).PageSetup.Pages.Count)"
        $book.Close($false)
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
    # Excel is ended by its own number: one that somebody else has open is never touched. A new one for every
    # eight workbooks, because one that has lived for a minute may show a window.
    names = [name for name in CASES if not os.path.exists(os.path.join(directory, name + ".pdf"))]
    for first in range(0, len(names), 8):
        environment = dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_CASES=" ".join(names[first:first + 8]))
        code = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT], env=environment,
                              creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).returncode
        if code:
            return code
    return 0


def read(directory):
    import pymupdf
    for name in CASES:
        path = os.path.join(directory, name + ".pdf")
        if not os.path.exists(path):
            print("%-30s no document" % name)
            continue
        try:
            document = pymupdf.open(path)
            count = document.page_count
        except pymupdf.EmptyFileError:
            count = 0
        if not count:
            print("%-30s 0 pages" % name)
            continue
        page = document[0]
        spans = [s for b in page.get_text("dict")["blocks"] for l in b.get("lines", ()) for s in l["spans"]]
        lines = [i[1] for d in page.get_drawings() if "f" in d["type"] for i in d["items"] if i[0] == "re"]
        across = sorted({round(r.x0, 2) for r in lines if r.width <= 0.2 < r.height})
        down = sorted({round(r.y0, 2) for r in lines if r.height <= 0.2 < r.width})
        text = "size %.2f first (%.2f, %.2f)" % (spans[0]["size"], *spans[0]["origin"]) if spans else "no text"
        shown = " ".join(leaf.get_text() for leaf in document).split()
        images = [tuple(round(v, 2) for v in i["bbox"]) for i in page.get_image_info()]
        print("%-30s %d pages, %s, last word %s, %d columns from %s to %s, %d rows from %s to %s%s" % (
            name, count, text, shown[-1:], max(0, len(across) - 1), across[:1], across[-1:], max(0, len(down) - 1), down[:1],
            down[-1:], ", picture " + str(images) if images else ""))


if __name__ == "__main__":
    verbs = {"author": author, "export": export, "read": read}
    if len(sys.argv) != 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](sys.argv[2]))
