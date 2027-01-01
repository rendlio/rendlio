"""FS-03 sections 8.2 and 8.6: at which side of its cell Excel prints turned and stacked content.

    python -I fs03-turned-cells.py author <dir>                 # writes <dir>/turned-cells.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir>           # prints it through a hidden Excel
    python fs03-turned-cells.py answers <dir>                   # prints excel.json of LAY/turned-cells

The workbook is the one of spec/fixtures/LAY/turned-cells, written part by part. Every sheet prints its
gridlines, so the cells are read off the page itself; `answers` measures the ink between them.

Requires PyMuPDF and numpy for `answers`. Dev-time tooling: no gate depends on it.
"""

import json
import os
import sys
import zipfile
from xml.sax.saxutils import escape

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG = "http://schemas.openxmlformats.org/package/2006"
PART = "application/vnd.openxmlformats-officedocument.spreadsheetml."
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

# Counter-clockwise degrees; None is stacked text.
ANGLES = [0, 90, 75, 45, -45, -75, -90, None]
TEXT = ("s", "Heading")
NUMBER = ("n", "1234.5")
LINES = ("s", "long heading\nof")

# name, row height, the cell at every angle, one row each: value, number format, alignment.
SHEETS = [
    ("Kinds", 90, ANGLES, [
        (TEXT, 0, {}), (NUMBER, 0, {}), (("n", "45000"), 14, {}), (("b", "1"), 0, {}), (("e", "#N/A"), 0, {}),
        (TEXT, 0, {"indent": 2}), (NUMBER, 0, {"indent": 2}), (TEXT, 0, {"horizontal": "fill"})]),
    ("Hashes", 30, [90, 75, 45, -45, -75, -90], [
        (("n", "1234567"), 1, {}), (("n", "1234567"), 1, {"horizontal": "left"}),
        (("n", "1234567"), 1, {"horizontal": "right", "indent": 2})]),
    ("Filled", 90, [90, -90], [(NUMBER, 164, {})]),
    ("Lines", 90, [90, 75, -75, -90], [
        (LINES, 0, {"wrapText": 1}), (LINES, 0, {"wrapText": 1, "vertical": "center"}), (LINES, 0, {"wrapText": 1, "vertical": "top"}),
        (LINES, 0, {"wrapText": 1, "horizontal": "left"}), (LINES, 0, {"wrapText": 1, "horizontal": "center"}),
        (LINES, 0, {"wrapText": 1, "horizontal": "right"}), (LINES, 0, {"wrapText": 1, "horizontal": "left", "vertical": "top"}),
        (LINES, 0, {"wrapText": 1, "horizontal": "right", "vertical": "top"})]),
]


def author(folder):
    formats = ['<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>']
    sheets = []
    for name, height, angles, rows in SHEETS:
        body = []
        for row, ((kind, value), number_format, alignment) in enumerate(rows, 1):
            cells = []
            for column, angle in enumerate(angles):
                stated = dict(alignment)
                if angle != 0:
                    stated["textRotation"] = 255 if angle is None else angle if angle > 0 else 90 - angle
                attributes = "".join(f' {key}="{stated[key]}"' for key in sorted(stated))
                xf = (f'<xf numFmtId="{number_format}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"'
                      + (f' applyAlignment="1"><alignment{attributes}/></xf>' if stated else "/>"))
                if xf not in formats:
                    formats.append(xf)
                cell = f'<c r="{chr(65 + column)}{row}" s="{formats.index(xf)}"'
                cells.append(f'{cell} t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>' if kind == "s"
                             else f"{cell}><v>{value}</v></c>" if kind == "n" else f'{cell} t="{kind}"><v>{value}</v></c>')
            body.append(f'<row r="{row}" ht="{height}" customHeight="1">{"".join(cells)}</row>')
        sheets.append((name, f'{HEAD}<worksheet xmlns="{MAIN}"><sheetViews><sheetView workbookViewId="0"/></sheetViews>'
                       f'<sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="{len(angles)}" width="11" customWidth="1"/></cols>'
                       f'<sheetData>{"".join(body)}</sheetData><printOptions gridLines="1"/>'
                       '<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
                       '<pageSetup paperSize="9" orientation="portrait"/></worksheet>'))

    count = len(sheets)
    each = range(1, count + 1)
    accounting = escape('_-* #,##0.00_-;-* #,##0.00_-;_-* "-"??_-;_-@_-', {'"': "&quot;"})
    parts = {
        "[Content_Types].xml": f'{HEAD}<Types xmlns="{PKG}/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>'
            f'<Override PartName="/xl/workbook.xml" ContentType="{PART}sheet.main+xml"/>'
            f'<Override PartName="/xl/styles.xml" ContentType="{PART}styles+xml"/>'
            + "".join(f'<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="{PART}worksheet+xml"/>' for i in each) + "</Types>",
        "_rels/.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships"><Relationship Id="rId1" Type="{REL}/officeDocument" Target="xl/workbook.xml"/></Relationships>',
        "xl/workbook.xml": f'{HEAD}<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets>'
            + "".join(f'<sheet name="{name}" sheetId="{i}" r:id="rId{i}"/>' for i, (name, _) in enumerate(sheets, 1)) + "</sheets></workbook>",
        "xl/_rels/workbook.xml.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships">'
            + "".join(f'<Relationship Id="rId{i}" Type="{REL}/worksheet" Target="worksheets/sheet{i}.xml"/>' for i in each)
            + f'<Relationship Id="rId{count + 1}" Type="{REL}/styles" Target="styles.xml"/></Relationships>',
        "xl/styles.xml": f'{HEAD}<styleSheet xmlns="{MAIN}"><numFmts count="1"><numFmt numFmtId="164" formatCode="{accounting}"/></numFmts>'
            '<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>'
            '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
            '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
            f'<cellXfs count="{len(formats)}">{"".join(formats)}</cellXfs>'
            '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>',
    }
    parts.update({f"xl/worksheets/sheet{i}.xml": xml for i, (_, xml) in enumerate(sheets, 1)})
    with zipfile.ZipFile(os.path.join(folder, "turned-cells.xlsx"), "w", zipfile.ZIP_STORED) as package:
        for part, xml in parts.items():
            package.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), xml, zipfile.ZIP_STORED)


def answers(folder):
    import fitz
    import numpy

    zoom = 8
    result = {"excel": "16.0.20625", "sheets": {}}
    for page, (name, _, angles, rows) in zip(fitz.open(os.path.join(folder, "turned-cells.pdf")), SHEETS):
        picture = page.get_pixmap(matrix=fitz.Matrix(zoom, zoom), colorspace=fitz.csGRAY)
        ink = numpy.frombuffer(picture.samples, numpy.uint8).reshape(picture.height, picture.stride)[:, :picture.width] < 250

        # A gridline is a line of ink over nearly the whole range.
        edges = []
        for axis in (0, 1):
            along = ink.sum(axis=axis)
            found = numpy.flatnonzero(along > along.max() * 0.8)
            edges.append([float(line.mean()) / zoom for line in numpy.split(found, numpy.flatnonzero(numpy.diff(found) > 2) + 1)])
        (lefts, tops) = edges
        assert (len(lefts), len(tops)) == (len(angles) + 1, len(rows) + 1), (name, edges)

        words = page.get_text("words")
        table = []
        for row in range(len(rows)):
            table.append([])
            for column in range(len(angles)):
                box = lefts[column], tops[row], lefts[column + 1], tops[row + 1]
                if name == "Lines":
                    long, short = ([w for w in words if box[0] < (w[0] + w[2]) / 2 < box[2] and box[1] < (w[1] + w[3]) / 2 < box[3]
                                    and (w[4] == "of") == second] for second in (False, True))
                    head = min(w[1] for w in short) - min(w[1] for w in long)
                    foot = max(w[3] for w in long) - max(w[3] for w in short)
                    table[row].append("head" if head < foot - 8 else "foot" if foot < head - 8 else "middle")
                    continue
                frame = [int(round(side * zoom)) for side in box]
                inside = ink[frame[1] + 6:frame[3] - 6, frame[0] + 6:frame[2] - 6]
                across, down = numpy.flatnonzero(inside.any(axis=0)), numpy.flatnonzero(inside.any(axis=1))
                table[row].append([round(float(gap + 6) / zoom, 1) for gap in (
                    across[0], inside.shape[1] - 1 - across[-1], down[0], inside.shape[0] - 1 - down[-1])])
        result["sheets"][name] = {"angles": [255 if angle is None else angle for angle in angles], "rows": table}

    # One row of a table to a line.
    text = json.dumps(result)
    sys.stdout.write(text.replace('"rows": [[', '"rows": [\n[').replace("]], [[", "]],\n[[").replace('"], ["', '"],\n["') + "\n")


if __name__ == "__main__":
    verb = sys.argv[1] if len(sys.argv) == 3 else ""
    if verb not in ("author", "answers"):
        sys.exit(__doc__)
    author(sys.argv[2]) if verb == "author" else answers(sys.argv[2])
