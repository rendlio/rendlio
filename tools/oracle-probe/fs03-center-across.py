"""FS-03 sections 8.1, 8.2, 8.5, 8.7 and 8.8: a text that Excel centres across columns, and which texts go on on the next page.

    python -I fs03-center-across.py author <dir>                # writes <dir>/center-across.xlsx
    pwsh -File fs03-printed-grid.ps1 -Directory <dir> -PdfOnly  # prints it through a hidden Excel
    python fs03-center-across.py answers <dir>                  # prints excel.json of LAY/center-across

The workbook is the one of spec/fixtures/LAY/center-across, written part by part. A row holds one text, so `answers` reads a
row as a line of the page: what stands there, and from where to where it is seen. A text of one letter is a mark, which stops
another text or ends a page, and is not read.

Requires pypdfium2 for `answers`. Dev-time tooling: no gate depends on it.
"""

import ctypes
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

ACROSS = {"horizontal": "centerContinuous"}
WRAPS = {**ACROSS, "wrapText": 1}
SHRINKS = {**ACROSS, "shrinkToFit": 1}
QUEUE = "Rufabfrage größer 60 Sekunden"
LONG = "A heading that is a good deal longer than its columns"
LEFT = {"horizontal": "left"}
MARK = ("x", {}, None)
FORMATS = {"#,##0.00": 4, '_(* #,##0.00_)': 164, '_("$"* #,##0.00_)': 165, "dddd, d mmmm yyyy": 166}


def across(column, span, value, alignment=ACROSS, number_format=None, **marks):
    """One text over `span` columns, and a mark in each column that is named."""
    row = {column: (value, alignment, number_format)}
    row.update({column + more: (None, alignment, number_format) for more in range(1, span)})
    row.update({int(at[1:]): value for at, value in marks.items()})
    return row


def reaching(lengths, first):
    """The same text in growing lengths, set to the left, in the middle and across two columns."""
    return [across(column, span, LONG[:length].strip(), {"horizontal": alignment}) for alignment, column, span in (
        ("left", first, 1), ("center", first + 1, 1), ("centerContinuous", first, 2)) for length in lengths]


# name, width of each column, height of a row or None, columns to a page, last column that is printed, the rows.
SHEETS = [
    # The widths of the first four are those at which three pixels of the printer more or less put a word on another line.
    ("Wrap", [2, 8.75333, 1, 3.96, 3.96, 1, 2.64, 2.64, 3.47333, 1, 2.64, 2.64, 4.80667, 1, 7, 7, 7], 62, None, None, [
        across(2, 1, "Name due", WRAPS), across(4, 2, "Name month", WRAPS), across(7, 3, "Name and", WRAPS),
        across(11, 3, "Name week", WRAPS), across(15, 1, QUEUE, WRAPS), across(15, 2, QUEUE, WRAPS), across(15, 3, QUEUE, WRAPS),
        across(15, 2, "5 Sekunden", WRAPS)]),
    ("Shrink", [2, 7, 7, 7], 20, None, None, [across(2, span, QUEUE, SHRINKS) for span in (1, 2, 3)]),
    ("RunsOver", [6] * 14, 20, None, None, [
        across(6, 1, LONG), across(6, 2, LONG), across(6, 3, LONG), across(6, 2, LONG, c8=MARK), across(6, 2, LONG, c5=MARK),
        across(6, 2, LONG, c9=("", {}, None)), across(6, 1, LONG, c5=MARK, c7=MARK), across(6, 2, LONG, c8=(None, {"wrapText": 1}, None))]),
    ("Numbers", [7, 7, 7, 7, 1, 3, 3, 3, 3, 3, 3], 30, None, None, [
        *[across(2, span, 1234.5, number_format=code) for code in ('_(* #,##0.00_)', '_("$"* #,##0.00_)') for span in (1, 2, 3)],
        *[across(6, span, 123456789012.5, number_format="#,##0.00") for span in (1, 2, 3)],
        *[across(6, span, 45000, number_format="dddd, d mmmm yyyy") for span in (2, 3)],
        across(6, 3, 123456789012.5, WRAPS, "#,##0.00"), across(6, 2, True), across(6, 2, 7), across(6, 3, 1234567)]),
    # The fourth column is hidden, with a value, with another alignment, with nothing; behind the run; and behind a text that runs over.
    ("Hidden", [6, 6, 6, 0, 6, 6, 6, 6], 20, None, None, [
        across(3, 3, LONG[:14], c4=MARK), across(3, 3, LONG[:14], c4=(None, {}, None)), across(3, 3, LONG[:14]),
        across(3, 2, LONG[:24], c4=MARK), across(3, 1, LONG[:24], c4=MARK)]),
    # No row has a height; the text in the first column says where each begins.
    ("Rows", [7] * 6, None, None, None, [
        across(3, span, QUEUE, WRAPS, c1=("row", {"vertical": "top"}, None)) for span in (1, 2, 3)] + [{1: ("row", {"vertical": "top"}, None)}]),
    # Three columns to a page. The page behind has a value in E, and the texts end before it, in it, and further on.
    ("Value", [8] * 6, 15, 3, 6, [*reaching((16, 22, 30, 38, 46), 2), {5: MARK}]),
    # Nothing stands on the page behind: then the texts have to reach its last column.
    ("Empty", [8] * 6, 15, 3, 6, reaching((30, 38, 46, 50), 2)),
    # An empty cell with a fill stands in H, behind it: then they have to reach I.
    ("Cell", [8] * 9, 15, 3, 6, [*reaching((30, 46), 2), across(2, 1, LONG + LONG, {"horizontal": "left"}), {8: (None, {"fill": 1}, None)}]),
    # A value stops them on the page behind, and there they show only beside a value that stands further left.
    ("Stopped", [8] * 6, 15, 3, 6, [across(2, 1, LONG, {"horizontal": "left"}, c6=MARK), across(2, 2, LONG, c6=MARK)]),
    ("StoppedToo", [8] * 6, 15, 3, 6, [across(2, 1, LONG, {"horizontal": "left"}, c6=MARK), across(2, 2, LONG, c6=MARK), {5: MARK}]),
    # To the page before they go on in any case.
    ("Back", [8] * 6, 15, 3, 6, [
        across(4, 1, LONG, {"horizontal": "right"}), across(4, 1, LONG, {"horizontal": "center"}), across(4, 2, LONG), across(5, 2, LONG[:20])]),
    # Four rows to a page, and a mark in E stops the texts. They show where a value in D hangs together with the marks of their
    # page: with the one in the first row, above, as far as no row of marks is left out between them.
    ("Above", [8] * 6, 15, 3, 6, [
        {4: MARK, 5: MARK}, *[across(3, 1, LONG, LEFT, c5=MARK) if row in (2, 6, 11) else {} if row == 9 else {5: MARK} for row in range(2, 13)]]),
    # With one below only through the last column of the page before; and not where that leaves a row out.
    *[(name, [8] * 6, 15, 3, 6, [
        {5: MARK}, across(3, 1, LONG, LEFT, c5=MARK), *[{5: MARK} if row == left_out else {3: MARK, 5: MARK} for row in range(3, 7)], {4: MARK, 5: MARK}, {5: MARK}])
      for name, left_out in (("Below", 0), ("BelowNot", 5))],
    # Of a text that wraps Excel asks how far it would run on one line, and shows those of its own lines that fall on the page.
    ("Wrapped", [8] * 6, 46, 3, 6, [
        *[across(3, 2, LONG[:length].strip(), WRAPS) for length in (16, 22, 30, 46)],
        *[across(3, 2, LONG[:length].strip(), {**WRAPS, **SHRINKS}) for length in (16, 22, 46)],
        across(3, 2, "A heading\nof two lines", WRAPS), across(3, 2, LONG[:30], {**ACROSS, "vertical": "justify"}), across(3, 3, LONG[:14], WRAPS), {5: MARK}]),
    # Without a print area and without a value on the next page: there it has to reach the column behind the last one that is printed.
    ("Free", [8] * 6, 46, 3, 4, [across(3, 2, LONG[:length].strip(), WRAPS) for length in (16, 22, 30, 46)]),
    # Two pages lie between the text and the value it ends less than four pixels before: it is seen on both.
    ("Between", [8, 8, 9.57144, 8, 8, 8], 15, 1, 6, [across(3, 1, LONG[:-1]), {6: MARK}]),
]
ROWS_TO_A_PAGE = {"Above": 4, "Below": 4, "BelowNot": 4}
WITHOUT_AN_AREA = {"Free"}


def author(folder):
    formats = ['<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>']
    sheets = []
    for number, (name, widths, height, on_a_page, last, rows) in enumerate(SHEETS):
        body = []
        for row, cells in enumerate(rows, 1):
            line = []
            for column, (value, alignment, number_format) in sorted(cells.items()):
                stated = "".join(f' {key}="{alignment[key]}"' for key in sorted(alignment) if key != "fill")
                xf = (f'<xf numFmtId="{FORMATS.get(number_format, 0)}" fontId="0" fillId="{2 if "fill" in alignment else 0}" borderId="0" xfId="0"'
                      ' applyNumberFormat="1" applyFill="1"' + (f' applyAlignment="1"><alignment{stated}/></xf>' if stated else "/>"))
                if xf not in formats:
                    formats.append(xf)
                cell = f'<c r="{chr(64 + column)}{row}" s="{formats.index(xf)}"'
                line.append(f"{cell}/>" if value is None
                            else f'{cell} t="b"><v>{int(value)}</v></c>' if isinstance(value, bool)
                            else f'{cell} t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>' if isinstance(value, str)
                            else f"{cell}><v>{value}</v></c>")
            stated = f' ht="{height}" customHeight="1"' if height else ""
            body.append(f'<row r="{row}"{stated}>{"".join(line)}</row>')
        columns = "".join(f'<col min="{at}" max="{at}" width="{width}" customWidth="1"{"" if width else " hidden=" + chr(34) + "1" + chr(34)}/>'
                          for at, width in enumerate(widths, 1))
        breaks = [] if on_a_page is None else list(range(on_a_page, last, on_a_page))
        sheets.append((name, None if last is None or name in WITHOUT_AN_AREA else f"'{name}'!$A$1:${chr(64 + last)}${len(rows)}",
                       f'{HEAD}<worksheet xmlns="{MAIN}"><sheetViews><sheetView {"tabSelected=" + chr(34) + "1" + chr(34) + " " if number == 0 else ""}workbookViewId="0"/></sheetViews>'
                       f'<sheetFormatPr defaultRowHeight="15"/><cols>{columns}</cols><sheetData>{"".join(body)}</sheetData>'
                       '<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
                       '<pageSetup paperSize="9" orientation="landscape"/>'
                       + "".join(f'<{kind} count="{len(at)}" manualBreakCount="{len(at)}">' + "".join(f'<brk id="{each}" max="{most}" man="1"/>' for each in at) + f"</{kind}>"
                                 for kind, at, most in (("rowBreaks", list(range(ROWS_TO_A_PAGE.get(name, len(rows)), len(rows), ROWS_TO_A_PAGE.get(name, 1))), 16383), ("colBreaks", breaks, 1048575)) if at)
                       + "</worksheet>"))

    count = len(sheets)
    each = range(1, count + 1)
    quoted = {'"': "&quot;"}
    parts = {
        "[Content_Types].xml": f'{HEAD}<Types xmlns="{PKG}/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>'
            f'<Override PartName="/xl/workbook.xml" ContentType="{PART}sheet.main+xml"/>'
            f'<Override PartName="/xl/styles.xml" ContentType="{PART}styles+xml"/>'
            + "".join(f'<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="{PART}worksheet+xml"/>' for i in each) + "</Types>",
        "_rels/.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships"><Relationship Id="rId1" Type="{REL}/officeDocument" Target="xl/workbook.xml"/></Relationships>',
        "xl/workbook.xml": f'{HEAD}<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets>'
            + "".join(f'<sheet name="{name}" sheetId="{i}" r:id="rId{i}"/>' for i, (name, _, _) in enumerate(sheets, 1)) + "</sheets><definedNames>"
            + "".join(f'<definedName name="_xlnm.Print_Area" localSheetId="{i}">{escape(area)}</definedName>' for i, (_, area, _) in enumerate(sheets) if area)
            + "</definedNames></workbook>",
        "xl/_rels/workbook.xml.rels": f'{HEAD}<Relationships xmlns="{PKG}/relationships">'
            + "".join(f'<Relationship Id="rId{i}" Type="{REL}/worksheet" Target="worksheets/sheet{i}.xml"/>' for i in each)
            + f'<Relationship Id="rId{count + 1}" Type="{REL}/styles" Target="styles.xml"/></Relationships>',
        "xl/styles.xml": f'{HEAD}<styleSheet xmlns="{MAIN}"><numFmts count="{sum(at >= 164 for at in FORMATS.values())}">'
            + "".join(f'<numFmt numFmtId="{at}" formatCode="{escape(code, quoted)}"/>' for code, at in FORMATS.items() if at >= 164) + "</numFmts>"
            '<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>'
            '<fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>'
            '<fill><patternFill patternType="solid"><fgColor rgb="FFDDEBF7"/></patternFill></fill></fills>'
            '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
            f'<cellXfs count="{len(formats)}">{"".join(formats)}</cellXfs>'
            '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>',
    }
    parts.update({f"xl/worksheets/sheet{i}.xml": xml for i, (_, _, xml) in enumerate(sheets, 1)})
    with zipfile.ZipFile(os.path.join(folder, "center-across.xlsx"), "w", zipfile.ZIP_STORED) as package:
        for part, xml in parts.items():
            package.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), xml, zipfile.ZIP_STORED)


def runs(page):
    """Every run of text on a page that is seen: its letters, the baseline, and from where to where it shows."""
    import pypdfium2.raw as raw

    height = page.get_height()
    letters = page.get_textpage()
    for index in range(raw.FPDFPage_CountObjects(page)):
        run = raw.FPDFPage_GetObject(page, index)
        if raw.FPDFPageObj_GetType(run) != raw.FPDF_PAGEOBJ_TEXT:
            continue
        size = raw.FPDFTextObj_GetText(run, letters, None, 0)
        buffer = ctypes.create_string_buffer(size)
        raw.FPDFTextObj_GetText(run, letters, ctypes.cast(buffer, ctypes.POINTER(raw.FPDF_WCHAR)), size)
        text = buffer.raw.decode("utf-16le").rstrip(chr(0)).strip()
        place = raw.FS_MATRIX()
        raw.FPDFPageObj_GetMatrix(run, place)
        box = [ctypes.c_float() for _ in range(4)]
        raw.FPDFPageObj_GetBounds(run, *box)
        baseline, left, right, top = height - place.f, place.e, box[2].value, 0.0
        clip = raw.FPDFPageObj_GetClipPath(run)
        for path in range(max(0, raw.FPDFClipPath_CountPaths(clip))):
            across, down = [], []
            for at in range(raw.FPDFClipPath_CountPathSegments(clip, path)):
                x, y = ctypes.c_float(), ctypes.c_float()
                raw.FPDFPathSegment_GetPoint(raw.FPDFClipPath_GetPathSegment(clip, path, at), x, y)
                across.append(x.value)
                down.append(height - y.value)
            left, right, top = max(left, min(across)), min(right, max(across)), max(top, min(down))
        if right > left and baseline > top and (len(text) > 1 or text in ("#", "7", "$")):
            yield text, baseline, left, right


def answers(folder):
    import pypdfium2

    document = pypdfium2.PdfDocument(os.path.join(folder, "center-across.pdf"))
    pages = iter(document)
    lines = ['{"excel": "16.0.20625", "sheets": {']
    for number, (name, _, _, on_a_page, last, body) in enumerate(SHEETS):
        lines.append(f'"{name}": [')
        count = (1 if on_a_page is None else -(-last // on_a_page)) * -(-len(body) // ROWS_TO_A_PAGE.get(name, len(body)))
        for at in range(count):
            rows = {}
            for text, baseline, left, right in runs(next(pages)):
                rows.setdefault(round(baseline, 1), []).append((left, right, text))
            lines.append("[" + ",\n ".join(json.dumps(
                ["".join("".join(text.split()) for _, _, text in sorted(line)), round(min(run[0] for run in line), 1), round(max(run[1] for run in line), 1), baseline],
                ensure_ascii=False) for baseline, line in sorted(rows.items())) + ("]," if at + 1 < count else "]"))
        lines.append("]," if number + 1 < len(SHEETS) else "]")
    assert next(pages, None) is None, "a page more than the sheets have"
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stdout.write("\n".join(lines) + "\n}}\n")


if __name__ == "__main__":
    verb = sys.argv[1] if len(sys.argv) == 3 else ""
    if verb not in ("author", "answers"):
        sys.exit(__doc__)
    author(sys.argv[2]) if verb == "author" else answers(sys.argv[2])
