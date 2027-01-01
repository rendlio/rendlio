"""FS-03 sections 14.4 and 8.11: where Excel prints form controls and the check boxes of cells.

    python -P fs03-form-controls.py controls <dir>   # Excel's answers for LAY/form-controls, from controls.xlsx and controls.pdf
    python -P fs03-form-controls.py boxes <dir>      # and for LAY/cell-check-boxes, from boxes.pdf
    python -P fs03-form-controls.py stored <dir>     # and for LAY/form-control-entries, from stored.xlsx and stored.pdf
    python -P fs03-form-controls.py legacy <dir>     # and for LAY/form-control-entries-legacy, from stored.xlsx and legacy.pdf

fs03-form-controls.ps1 makes the workbooks and Excel's documents. Every number is in points from the paper's corner.
Needs PyMuPDF. Dev-time tooling: no gate depends on it.
"""

import json
import os
import re
import sys
import zipfile

BUILD = "16.0.20625"
NOT_PRINTED = ("Hidden", "Not printed")
EMPTY, TICKED = 0xE258, 0xE259  # the two letters Excel prints for the check box of a cell


def compact(value):
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"))


def words(page):
    """The left end and the baseline of every piece of text."""
    out = []
    for piece in page.get_texttrace():
        text = "".join(chr(c[0]) for c in piece["chars"]).rstrip()
        if text and piece["chars"][0][0] not in (EMPTY, TICKED):
            x, y = piece["chars"][0][2]
            out.append([round(x, 2), round(y, 2), text])
    return out


def mark(page, box):
    """What the middle of a check box or an option button shows. Excel draws both 7.6 pt from the left of the control's picture, as pixels."""
    import pymupdf
    x, y = box[0] + 4.9, (box[1] + box[3]) / 2
    pixels = page.get_pixmap(matrix=pymupdf.Matrix(8, 8), clip=pymupdf.Rect(x - 1.5, y - 1.5, x + 1.5, y + 1.5), colorspace=pymupdf.csGRAY).samples
    dark = sum(p < 90 for p in pixels) / len(pixels)
    light = sum(p > 200 for p in pixels) / len(pixels)
    return "off" if light > 0.95 else "mixed" if dark + light < 0.1 else "on"


def controls(directory):
    """One picture for each control that prints, in the order of the workbook; its words are text beside it."""
    import pymupdf
    pages = []
    with zipfile.ZipFile(os.path.join(directory, "controls.xlsx")) as book, pymupdf.open(os.path.join(directory, "controls.pdf")) as document:
        for number, page in enumerate(document, 1):
            sheet = book.read("xl/worksheets/sheet%d.xml" % number).decode()
            names = [n for n in dict.fromkeys(re.findall(r'<control [^>]*name="([^"]*)"', sheet)) if n not in NOT_PRINTED]
            kinds = [kind(book, number, name, sheet) for name in names]
            boxes = [[round(v, 2) for v in i["bbox"]] for i in page.get_image_info()]
            if len(boxes) != len(names):
                sys.exit("page %d: %d pictures for %d controls" % (number, len(boxes), len(names)))
            told = [compact(n) + ":" + compact(b + [mark(page, b)] if k in ("CheckBox", "Radio") else b) for n, k, b in zip(names, kinds, boxes)]
            pages.append('{"controls":{%s},\n"words":[%s]}' % (",\n".join(told), ",\n".join(compact(w) for w in words(page))))
    return pages


def look(page, box):
    """The fill and the line of a check box or an option button, each with its opacity, and the width of the line; nothing for one that is not there."""
    middle = ((box[0] + box[2]) / 2, (box[1] + box[3]) / 2)
    told = [None, None, None]
    for drawn in page.get_drawings():
        r = drawn["rect"]
        if abs((r.x0 + r.x1) / 2 - middle[0]) > 1.5 or abs((r.y0 + r.y1) / 2 - middle[1]) > 1.5 or r.width < (box[2] - box[0]) * 0.9:
            continue
        for at, name, opacity in ((0, "fill", "fill_opacity"), (1, "color", "stroke_opacity")):
            if drawn.get(name):
                told[at] = "%02x%02x%02x%02x" % tuple(round(255 * v) for v in (*drawn[name], drawn[opacity]))
        if drawn.get("color"):
            told[2] = round(drawn["width"], 2)
    return told


def stored(directory, document="stored"):
    """The place of each control and, where it may have them, its fill and its line. The names are those of the workbook that still has them."""
    import pymupdf
    with zipfile.ZipFile(os.path.join(directory, "stored.xlsx")) as book, pymupdf.open(os.path.join(directory, document + ".pdf")) as pages:
        sheet = book.read("xl/worksheets/sheet1.xml").decode()
        names = list(dict.fromkeys(re.findall(r'<control [^>]*name="([^"]*)"', sheet)))
        [page] = pages
        boxes = [[round(v, 2) for v in i["bbox"]] for i in page.get_image_info()]
        if len(boxes) != len(names):
            sys.exit("%d pictures for %d controls" % (len(boxes), len(names)))
        told = [compact(n) + ":" + compact(b + look(page, b) if kind(book, 1, n, sheet) in ("CheckBox", "Radio") else b) for n, b in zip(names, boxes)]
        return ['{"controls":{%s},\n"words":[%s]}' % (",\n".join(told), ",\n".join(compact(w) for w in words(page)))]


def kind(book, number, name, sheet):
    part = re.search(r'<control [^>]*r:id="([^"]*)" name="%s"' % re.escape(name), sheet).group(1)
    links = book.read("xl/worksheets/_rels/sheet%d.xml.rels" % number).decode()
    target = re.search(r'<Relationship [^>]*Id="%s"[^>]*>' % part, links).group(0)
    target = re.search(r'Target="\.\./([^"]*)"', target).group(1)
    return re.search(r'objectType="(\w+)"', book.read("xl/" + target).decode()).group(1)


def boxes(directory):
    """Every box: its left side, its foot, its size and whether it is ticked."""
    import pymupdf
    pages = []
    with pymupdf.open(os.path.join(directory, "boxes.pdf")) as document:
        for page in document:
            found = [[round(c[2][0], 2), round(c[2][1], 2), round(piece["size"], 2), c[0] == TICKED]
                     for piece in page.get_texttrace() for c in piece["chars"] if c[0] in (EMPTY, TICKED)]
            pages.append('{"boxes":[%s],\n"words":[%s]}' % (",\n".join(compact(b) for b in found), ",\n".join(compact(w) for w in words(page))))
    return pages


if __name__ == "__main__":
    verbs = {"controls": controls, "boxes": boxes, "stored": stored, "legacy": lambda directory: stored(directory, "legacy")}
    if len(sys.argv) != 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    print('{"build":"%s","pages":[%s]}' % (BUILD, ",\n".join(verbs[sys.argv[1]](sys.argv[2]))))
