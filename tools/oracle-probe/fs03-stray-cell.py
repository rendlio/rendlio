"""What Excel prints of a sheet with one stray cell far down or far across it (FS-03 §4.1 and §4.2).

    python -I fs03-stray-cell.py author <dir>       # writes <dir>/input*.xlsx, the workbooks of LAY/stray-cell
    pwsh -File fs03-printed-grid.ps1 -Directory <dir> -To 20    # opens and exports them in an Excel of its own
    python fs03-stray-cell.py read <dir>            # prints Excel's answers for LAY/stray-cell/excel.json

The pages are counted from the footer Excel prints on them, "<sheet>, <page> of <pages>". `PageSetup.Pages.Count`
says 1 for a print area with nothing in its last rows, and Excel prints 20,972 pages of it.
"""
import json
import pathlib
import re
import sys
import zipfile

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG = "http://schemas.openxmlformats.org/package/2006"
KIND = "application/vnd.openxmlformats-officedocument.spreadsheetml"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

LAST = "XFD1048576"
BOLD, FILLED = 1, 2
STYLES = f"""{HEAD}<styleSheet xmlns="{MAIN}"><fonts count="2"><font><sz val="11"/><name val="Arial"/></font>\
<font><b/><sz val="11"/><name val="Arial"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill>\
<fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFFEE99"/>\
<bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/>\
</border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>\
<cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>\
<xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>\
<xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/></cellXfs>\
<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>"""


def text(ref, words, style=0):
    return f'<c r="{ref}" s="{style}" t="inlineStr"><is><t>{words}</t></is></c>'


def sheet(stray="", filled=""):
    """Five columns and 32 rows of short texts, `stray` in a row of its own, and the whole column `filled`."""
    rows = {r: "".join(text(f"{c}{r}", f"{c} {r}", FILLED if c == filled else 0) for c in "ABCDE")
            for r in range(1, 33)}
    at = ord(filled) - 64 if filled else 0
    cols = f'<cols><col min="{at}" max="{at}" width="9.140625" style="{FILLED}"/></cols>' if filled else ""
    if stray:
        at = int(re.search(r"\d+", stray).group())
        rows[at] = rows.get(at, "") + (stray if stray.startswith("<") else text(stray, "x"))
    body = "".join(f'<row r="{r}">{cells}</row>' for r, cells in sorted(rows.items()))
    return (f'{HEAD}<worksheet xmlns="{MAIN}"><sheetViews><sheetView workbookViewId="0"/></sheetViews>'
            f'<sheetFormatPr defaultRowHeight="15" customHeight="1"/>{cols}'
            f'<sheetData>{body}</sheetData><pageSetup paperSize="9"/>'
            f'<headerFooter><oddFooter>&amp;C&amp;A, &amp;P of &amp;N</oddFooter></headerFooter></worksheet>')


# The sheets of each workbook: what they hold, and their print area.
WORKBOOKS = {
    "input.xlsx": {
        "Area": (sheet(LAST), "$A$1:$E$32"),
        "TwoAreas": (sheet(LAST), "$A$1:$E$10,$A$12:$E$32"),
        "LastColumn": (sheet("XFD5"), "$A$1:$E$32"),
        "AllRows": (sheet(LAST), "$A$1:$E$1048576"),
        "AllColumns": (sheet(LAST), "$A$1:$XFD$20"),
        "AllCells": (sheet(), "$A$1:$XFD$1048576"),
        "Bold": (sheet(f'<c r="A1048576" s="{BOLD}"/>'), None),
        "Column": (sheet(filled="C"), None),
    },
    "input-last-row.xlsx": {"LastRow": (sheet("A1048576"), None)},
    "input-one-row-short.xlsx": {"OneRowShort": (sheet(), "$A$1:$E$1048575")},
}


def author(folder):
    for name, sheets in WORKBOOKS.items():
        numbers = range(1, len(sheets) + 1)
        areas = [(i, title, area) for i, (title, (_, area)) in enumerate(sheets.items()) if area]
        parts = {
            "[Content_Types].xml":
                f'{HEAD}<Types xmlns="{PKG}/content-types"><Default Extension="rels" '
                f'ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
                f'<Override PartName="/xl/workbook.xml" ContentType="{KIND}.sheet.main+xml"/>'
                f'<Override PartName="/xl/styles.xml" ContentType="{KIND}.styles+xml"/>'
                + "".join(f'<Override PartName="/xl/worksheets/sheet{n}.xml" ContentType="{KIND}.worksheet+xml"/>'
                          for n in numbers) + "</Types>",
            "_rels/.rels":
                f'{HEAD}<Relationships xmlns="{PKG}/relationships"><Relationship Id="rId1" '
                f'Type="{REL}/officeDocument" Target="xl/workbook.xml"/></Relationships>',
            "xl/workbook.xml":
                f'{HEAD}<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets>'
                + "".join(f'<sheet name="{title}" sheetId="{n}" r:id="rId{n}"/>' for n, title in zip(numbers, sheets))
                + "</sheets>" + ("<definedNames>" + "".join(
                    f'<definedName name="_xlnm.Print_Area" localSheetId="{i}">'
                    + ",".join(f"{title}!{part}" for part in area.split(",")) + "</definedName>"
                    for i, title, area in areas) + "</definedNames>" if areas else "") + "</workbook>",
            "xl/_rels/workbook.xml.rels":
                f'{HEAD}<Relationships xmlns="{PKG}/relationships">'
                + "".join(f'<Relationship Id="rId{n}" Type="{REL}/worksheet" Target="worksheets/sheet{n}.xml"/>'
                          for n in numbers)
                + f'<Relationship Id="rId{len(sheets) + 1}" Type="{REL}/styles" Target="styles.xml"/></Relationships>',
            "xl/styles.xml": STYLES,
            **{f"xl/worksheets/sheet{n}.xml": body for n, (body, _) in zip(numbers, sheets.values())},
        }
        with zipfile.ZipFile(folder / name, "w", zipfile.ZIP_STORED) as package:
            for part, content in parts.items():
                package.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), content)
        print(name)


def read(folder):
    import pymupdf
    answers = {"build": None, "workbooks": {}}
    for name in WORKBOOKS:
        said = json.loads((folder / name).with_suffix(".json").read_text(encoding="utf-8"))
        answers["build"] = said["build"]
        feet = []
        with pymupdf.open((folder / name).with_suffix(".pdf")) as pdf:
            for page in pdf:
                feet.append(re.search(r"(\w+), (\d+) of (\d+)", page.get_text()).groups())
        # With one sheet the footer says how many pages there are, of which only the first were exported.
        one = len(WORKBOOKS[name]) == 1
        answers["workbooks"][name] = {
            title: int(feet[0][2]) if one else sum(foot[0] == title for foot in feet) for title in WORKBOOKS[name]}
    print(json.dumps(answers, indent=2))


if __name__ == "__main__":
    {"author": author, "read": read}[sys.argv[1]](pathlib.Path(sys.argv[2]))
