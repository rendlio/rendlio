"""FS-03 sections 8.2, 8.3, 8.6, 9.2 and 9.3: the lines of turned and stacked text, what leans with them, words that are
spread over their column, and text that is repeated.

    python -I fs03-turned-text.py author <dir>                  # writes <dir>/turned-lines.xlsx and <dir>/spread-text.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir>           # prints them through a hidden Excel
    python fs03-turned-text.py answers <dir>                    # writes <dir>/<name>.excel.json, the excel.json of each

The workbooks are those of spec/fixtures/LAY/turned-lines and spec/fixtures/LAY/spread-text, written part by part. A grey
first row and a grey first column say where the cells are on the page. Every word begins with the only "l" it has, so the
places of that letter are the places of the words, in every direction; of stacked text every letter is taken. The pages of
"Pages" have answers of their own: "Pages", "Pages 2" and "Pages 3".

Requires PyMuPDF for `answers`. Dev-time tooling: no gate depends on it.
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
GREYS = ("E4E4E4", "D4D4D4")
FONTS = (("Calibri", 11), ("Arial", 10))

SIX = "lamp lake lens lane loft lard"
LONG = " ".join([SIX, "lobe lute", SIX, "lobe lute", SIX])
ALIGNMENTS = [
    {}, {"horizontal": "left", "vertical": "top"}, {"horizontal": "center", "vertical": "center"}, {"horizontal": "right"},
    {"horizontal": "justify"}, {"horizontal": "distributed"}, {"vertical": "justify"}, {"vertical": "distributed"}]
WRAP = {"wrapText": 1}
BOX = "left right top bottom"


def cell(text=None, border="", fill=None, font=0, **alignment):
    return text, border, fill, font, alignment


# What a number shows in these formats are words too: a blank between them, and room for signs.
BLANK, ROOM = '"lamp" 0" lake"', '"lamp"_-_-"lake"_)'


def turned_lines():
    """Wrapped: six angles by eight alignments. Stacked: three texts by the same. Leaning: rows of heads side by side.
    Heads: words, blanks and indents at a right angle. Columns: blanks, indents and East Asian letters in stacks."""
    wrapped = {(row, column): cell(SIX, rot=angle, **WRAP, **alignment)
               for row, alignment in enumerate(ALIGNMENTS, 2) for column, angle in enumerate((90, 60, 30, -30, -60, -90), 2)}
    stacked = {(row, column): cell(text, rot=None, **wrap, **alignment)
               for row, alignment in enumerate(ALIGNMENTS, 2)
               for column, (text, wrap) in enumerate((("lamp lake", WRAP), ("la\nken", WRAP), ("la\nken", {}), ("lamp lake lens", WRAP)), 2)}

    def head(angle, fill=None, text="lamp", border=BOX, **alignment):
        return cell(text, border, fill, rot=angle, **alignment)

    rows = {
        # The same angle side by side by alignment, a wrapped one, and an upright cell at each end.
        2: [cell("lute", BOX, "CCFFCC"), head(45, "FFFF99", horizontal="left"), head(45, "FFCC99", horizontal="center"),
            head(45, "99CCFF", horizontal="right"), head(45, None, "lamp lake lens", **WRAP), cell("lobe", BOX, "CCFFCC")],
        4: [cell("lute", BOX, "CCFFCC"), head(-45, "FFFF99"), head(-60, "FFCC99", "lamp lake lens", **WRAP), cell("lobe", BOX, "CCFFCC")],
        # Heads that lean apart and against each other, one without a border of its own, and one that nothing makes lean.
        6: [None, head(-45, "FFFF99"), head(45, "FFCC99"), head(-60, "99CCFF"), head(60, None, border=""), None, head(45, "CCFFCC", border="")],
        # A slanted text over the cells beside it takes their upright lines away, a short one does not reach them.
        8: [head(15, None, SIX + " lobe lute", border=""), cell(None, "right"), cell(None, "right"), cell(None, "right")],
        10: [head(15, None, border=""), cell(None, "right"), cell(None, "right"), cell(None, "right")],
    }
    leaning = {(row, column): one for row, cells in rows.items() for column, one in enumerate(cells, 2) if one}

    quarter = [(angle, alignment) for angle in (90, -90) for alignment in (
        {"vertical": "justify"}, {"vertical": "distributed"}, {"horizontal": "distributed", "indent": 1},
        {"horizontal": "fill", "vertical": "distributed"})]
    heads = {(row, column): cell(text, rot=angle, **alignment)
             for row, text in enumerate(("lamp", "lamp\nlake lens", "lamp  lake lens", "lane lake ", (12, BLANK), (12, ROOM)), 2)
             for column, (angle, alignment) in enumerate(quarter, 2)}

    down = [{"vertical": "justify", **WRAP}, {"vertical": "distributed", **WRAP}, {"vertical": "distributed"}, {"indent": 1, **WRAP},
            {"vertical": "distributed", "indent": 1, **WRAP}, {"vertical": "distributed", "horizontal": "fill"}]
    columns = {(row, column): cell(text, rot=None, **alignment)
               for row, text in enumerate(("a b", "a b\nc d", "abcdefgh", "ab  c d", (12, '0" "0'), (12, "_-0_-_-0_-")), 2)
               for column, alignment in enumerate(down, 2)}
    across = [{}, {"horizontal": "left"}, {"horizontal": "right"}, {"horizontal": "justify"}, {"horizontal": "distributed"}, {"vertical": "distributed"}]
    columns |= {(row, column): cell(text, rot=None, **WRAP, **alignment)
                for row, text in enumerate(("\u30e1\u30e2\nlane", "No.\n\u756a\u53f7"), 8) for column, alignment in enumerate(across, 2)}
    return [("Wrapped", 14, 62, 9, wrapped), ("Stacked", 14, 62, 9, stacked), ("Leaning", 11, 40, 11, leaning),
            ("Heads", 9, 74, 7, heads), ("Columns", 12, 74, 9, columns)]


def spread_text():
    """Justified: one text by what spreads its words and its lines, in two fonts. Filled: runs of cells under `fill`.
    Gaps: blanks side by side, at the ends of a line and in the format of a number. Pages: repeated and centred text over three."""
    spread = [
        (LONG, {"horizontal": "justify"}), (SIX + "\n" + LONG, {"horizontal": "justify"}), (LONG, {"horizontal": "distributed"}),
        ("lamp", {"horizontal": "distributed"}), (LONG, {"horizontal": "distributed", "indent": 2}),
        (LONG, {"horizontal": "justify", "vertical": "justify"}), (LONG, {"horizontal": "justify", "vertical": "distributed"}),
        (LONG, {"vertical": "justify"}), (LONG, {"horizontal": "right", "vertical": "distributed"}), ("lamp", {"vertical": "distributed"})]
    justified = {(row, column): cell(text, font=column - 2, **alignment) for row, (text, alignment) in enumerate(spread, 2) for column in (2, 3)}

    def repeated(text=None, **alignment):
        return cell(text, horizontal="fill", **alignment)

    empty = repeated()
    rows = [
        [repeated("lamp"), empty, empty, None], [repeated("lamp"), empty, cell("lute"), empty],
        [repeated("lamp lake lens lane"), cell("lute")], [repeated("lamp lake lens lane"), None],
        [repeated("lamp lake lens lane"), empty, empty], [repeated("lamp"), repeated("lake"), empty],
        [repeated("lamp", rot=45), empty, empty, None], [repeated("lamp", rot=90), empty], [repeated("lamp lake\nlens"), empty, empty]]
    rows.append([repeated("lamp", vertical="justify"), empty, repeated("lamp lake lens lane", vertical="distributed")])
    filled = {(row, column): one for row, cells in enumerate(rows, 2) for column, one in enumerate(cells, 2) if one}

    texts = ["lamp  lake lens", "lamp ", "lane lake ", "  lamp lake", "lamp lake.  lens  lane loft lard lobe lute",
             (12, BLANK), (12, ROOM), (12, '_-"lamp"'), (1234.5, '_(* "l"#,##0.00_)')]
    gaps = {(row, column): cell(text, **alignment) for row, text in enumerate(texts, 2)
            for column, alignment in enumerate(({"horizontal": "distributed"}, {"horizontal": "justify"}, {"horizontal": "distributed", "indent": 1}), 2)}

    def run(row, first, last, text, kind):
        return {(row, column): cell(text if column == first else None, horizontal=kind) for column in range(first, last + 1)}

    # Six columns on a page. The first value on the second page stands in column J: a run ends with that column, one before
    # it, and a text that is longer than its run reaches it all the same. The third page has no value.
    pages = (run(2, 2, 18, "lamp lake ", "fill") | run(3, 2, 10, "lamp", "fill") | run(4, 2, 9, "lamp", "fill") | run(5, 6, 9, LONG, "fill")
             | run(6, 4, 12, "lamp lake lens", "centerContinuous") | run(7, 6, 9, "lamp lake lens lane loft lard", "centerContinuous")
             | run(8, 2, 18, (12, '"lamp "0'), "fill") | {(9, 10): cell("lute"), (10, 3): cell("lute")})
    return [("Justified", 36, 62, 11, justified), ("Filled", 14, 40, 11, filled), ("Gaps", 24, 40, 10, gaps), ("Pages", 14, 20, 10, pages)]


WORKBOOKS = {"turned-lines": turned_lines, "spread-text": spread_text}


def letter(column):
    return chr(64 + column)


def author(folder, name, sheets):
    fills = ['<fill><patternFill patternType="none"/></fill>', '<fill><patternFill patternType="gray125"/></fill>']
    borders = ["<border><left/><right/><top/><bottom/><diagonal/></border>"]
    formats = ['<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>']
    codes = []

    def index(known, xml):
        if xml not in known:
            known.append(xml)
        return known.index(xml)

    def written(row, column, one):
        text, border, fill, font, alignment = one
        stated = dict(alignment)
        if "rot" in stated:
            angle = stated.pop("rot")
            stated["textRotation"] = 255 if angle is None else angle if angle > 0 else 90 - angle
        sides = "".join(f'<{side} style="thin"><color rgb="FF0000FF"/></{side}>' if side in border.split() else f"<{side}/>"
                        for side in ("left", "right", "top", "bottom"))
        numbers = (font, 0 if fill is None else index(fills, f'<fill><patternFill patternType="solid"><fgColor rgb="FF{fill}"/></patternFill></fill>'),
                   index(borders, f"<border>{sides}<diagonal/></border>"))
        attributes = "".join(f' {key}="{stated[key]}"' for key in sorted(stated))
        value, code = text if isinstance(text, tuple) else (text, None)
        number = 0 if code is None else 164 + index(codes, escape(code, {'"': "&quot;"}))
        xf = index(formats, f'<xf numFmtId="{number}"' + ' fontId="{}" fillId="{}" borderId="{}" xfId="0" applyFont="1" applyFill="1" applyBorder="1"'.format(*numbers)
                   + (' applyNumberFormat="1"' if code else "")
                   + (f' applyAlignment="1"><alignment{attributes}/></xf>' if stated else "/>"))
        start = f'<c r="{letter(column)}{row}" s="{xf}"'
        if not isinstance(value, str):
            return f"{start}/>" if value is None else f"{start}><v>{value}</v></c>"
        return f'{start} t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>'

    parts = {}
    for number, (_, width, height, count, cells) in enumerate(sheets, 1):
        last = max(column for _, column in cells)
        ruled = {(1, column): cell(fill=GREYS[column % 2]) for column in range(1, last + 1)}
        ruled |= {(row, 1): cell(fill=GREYS[row % 2]) for row in range(2, count + 1)}
        body = "".join(
            f'<row r="{row}" ht="{12 if row == 1 else height}" customHeight="1">'
            + "".join(written(row, column, one) for (_, column), one in sorted((ruled | cells).items(), key=lambda item: item[0]) if _ == row) + "</row>"
            for row in range(1, count + 1))
        parts[f"xl/worksheets/sheet{number}.xml"] = (
            f'{HEAD}<worksheet xmlns="{MAIN}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/>'
            f'<cols><col min="1" max="1" width="3" customWidth="1"/><col min="2" max="{last}" width="{width}" customWidth="1"/></cols>'
            f'<sheetData>{body}</sheetData><pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
            '<pageSetup paperSize="9" orientation="portrait"/></worksheet>')

    count = len(sheets)
    each = range(1, count + 1)
    numbers = "".join(f'<numFmt numFmtId="{164 + i}" formatCode="{code}"/>' for i, code in enumerate(codes))
    faces = "".join(f'<font><sz val="{size}"/><name val="{face}"/><family val="2"/></font>' for face, size in FONTS)
    parts |= {
        "[Content_Types].xml": f'{HEAD}<Types xmlns="{PKG}/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>'
            f'<Override PartName="/xl/workbook.xml" ContentType="{PART}sheet.main+xml"/>'
            f'<Override PartName="/xl/styles.xml" ContentType="{PART}styles+xml"/>'
            + "".join(f'<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="{PART}worksheet+xml"/>' for i in each) + "</Types>",
        "_rels/.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships"><Relationship Id="rId1" Type="{REL}/officeDocument" Target="xl/workbook.xml"/></Relationships>',
        "xl/workbook.xml": f'{HEAD}<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets>'
            + "".join(f'<sheet name="{sheet[0]}" sheetId="{i}" r:id="rId{i}"/>' for i, sheet in enumerate(sheets, 1)) + "</sheets></workbook>",
        "xl/_rels/workbook.xml.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships">'
            + "".join(f'<Relationship Id="rId{i}" Type="{REL}/worksheet" Target="worksheets/sheet{i}.xml"/>' for i in each)
            + f'<Relationship Id="rId{count + 1}" Type="{REL}/styles" Target="styles.xml"/></Relationships>',
        "xl/styles.xml": f'{HEAD}<styleSheet xmlns="{MAIN}"><numFmts count="{len(codes)}">{numbers}</numFmts><fonts count="{len(FONTS)}">{faces}</fonts>'
            f'<fills count="{len(fills)}">{"".join(fills)}</fills><borders count="{len(borders)}">{"".join(borders)}</borders>'
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
            f'<cellXfs count="{len(formats)}">{"".join(formats)}</cellXfs>'
            '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>',
    }
    order = ["[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml"]
    with zipfile.ZipFile(os.path.join(folder, name + ".xlsx"), "w", zipfile.ZIP_STORED) as package:
        for part in order + sorted(set(parts) - set(order)):
            package.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), parts[part], zipfile.ZIP_STORED)


def answers(folder, name, sheets):
    import fitz

    result = {"excel": "16.0.20625", "sheets": {}}
    titles = [sheet[0] for sheet in sheets]
    for page, title in zip(fitz.open(os.path.join(folder, name + ".pdf")), titles + [f"{titles[-1]} {number}" for number in (2, 3)]):
        drawings = page.get_drawings()

        # A fill reaches a pixel of the printer over the cell behind it, so a cell begins where its own grey does.
        ruler = [item[1] for drawing in drawings if colour(drawing) in GREYS for item in drawing["items"] if item[0] == "re"]
        left, top = min(box.x0 for box in ruler), min(box.y0 for box in ruler)
        letters = []
        for block in page.get_text("rawdict")["blocks"]:
            for one in (char for line in block.get("lines", ()) for span in line["spans"] for char in span["chars"]):
                if title in ("Stacked", "Columns") and one["c"].strip():
                    letters.append([(one["bbox"][0] + one["bbox"][2]) / 2 - left, one["origin"][1] - top])
                elif title not in ("Stacked", "Columns") and one["c"] == "l":
                    letters.append([one["origin"][0] - left, one["origin"][1] - top])
        sheet = {"letters": sorted([round(x, 2), round(y, 2)] for x, y in letters)}
        if title == "Leaning":
            tops = sorted({round(box.y0 - top, 2) for box in ruler if abs(box.x0 - left) < 0.5})
            sheet |= {"borders": borders(drawings, left, top), "fills": fills(drawings, left, top, tops)}
        result["sheets"][title] = sheet

    with open(os.path.join(folder, name + ".excel.json"), "w", encoding="utf-8", newline="\n") as out:
        out.write(json.dumps(result).replace("]], ", "]],\n").replace("{", "{\n", 2) + "\n")


def colour(drawing):
    return "%02X%02X%02X" % tuple(round(part * 255) for part in drawing.get("fill") or drawing.get("color") or (0, 0, 0))


def borders(drawings, left, top):
    """The blue lines by the middles of their ends, foot first: the leaning ones, and the level and upright ones without their seams."""
    leaning, straight = [], []
    for item in (item for drawing in drawings if colour(drawing) == "0000FF" for item in drawing["items"]):
        if item[0] == "l" and min(abs(item[1].x - item[2].x), abs(item[1].y - item[2].y)) > 0.2:
            leaning.append(sorted([[item[1].x - left, item[1].y - top], [item[2].x - left, item[2].y - top]], key=lambda end: -end[1]))
        elif item[0] == "re":
            box = item[1]
            level = box.width > box.height
            straight.append((level, (box.y0 + box.y1) / 2 - top, box.x0 - left, box.x1 - left) if level
                            else (level, (box.x0 + box.x1) / 2 - left, box.y0 - top, box.y1 - top))
    joined = []
    for level, at, begin, end in sorted(straight):
        if joined and joined[-1][0] == level and abs(joined[-1][1] - at) < 0.3 and begin < joined[-1][3] + 0.3:
            joined[-1][3] = max(joined[-1][3], end)
        else:
            joined.append([level, at, begin, end])
    ends = leaning + [[[begin, at], [end, at]] if level else [[at, end], [at, begin]] for level, at, begin, end in joined]
    return sorted([[round(x, 2), round(y, 2)] for x, y in line] for line in ends)


def fills(drawings, left, top, tops):
    """What colour is seen where, along level lines through a quarter, the half and three quarters of each row: where each begins."""
    shapes = []
    for drawing in drawings:
        if drawing["type"] == "f" and colour(drawing) not in (*GREYS, "0000FF", "000000"):
            item = drawing["items"][0]
            corners = [one[1] for one in drawing["items"]] if item[0] == "l" else [item[1].tl, item[1].tr, item[1].br, item[1].bl]
            shapes.append((colour(drawing), [(corner.x - left, corner.y - top) for corner in corners]))
    seen = []
    for above, below in zip(tops[1:], tops[2:]):
        for part in (0.25, 0.5, 0.75):
            y = above + (below - above) * part
            cuts = []
            for shade, corners in shapes:
                sides = [x0 + (y - y0) / (y1 - y0) * (x1 - x0) for (x0, y0), (x1, y1) in zip(corners, corners[1:] + corners[:1]) if (y0 <= y) != (y1 <= y)]
                if sides:
                    cuts.append((min(sides), max(sides), shade))
            places = sorted({x for begin, end, _ in cuts for x in (begin, end)})
            along = []
            for begin, end in zip(places, places[1:] + places[-1:]):
                shade = next((shade for low, high, shade in reversed(cuts) if low <= (begin + end) / 2 < high), "")
                if end - begin > 0.3 or begin == end:
                    if not along or along[-1][1] != shade:
                        along.append([round(begin, 2), shade])
            if along:
                seen.append([round(y, 2), along])
    return seen


if __name__ == "__main__":
    verb = sys.argv[1] if len(sys.argv) == 3 else ""
    if verb not in ("author", "answers"):
        sys.exit(__doc__)
    for title, build in WORKBOOKS.items():
        (author if verb == "author" else answers)(sys.argv[2], title, build())
