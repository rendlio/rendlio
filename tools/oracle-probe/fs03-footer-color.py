"""FS-03 section 11.4: when Excel prints the first text of a footer in black though the workbook's first font has another colour.

    python fs03-footer-color.py fixtures <dir>  # the workbook of spec/fixtures/LAY/hf-footer-color, and a copy of it in <dir>
    python fs03-footer-color.py export <dir>    # Excel's own PDF of it, through a hidden Excel of its own (that of fs03-headers.py)
    python fs03-footer-color.py read <dir>      # what stands above and below the cells of every page, and in which colour
    python fs03-footer-color.py answers <dir>   # after `export <dir>`: writes Excel's answer, `excel.json`, beside the workbook

One workbook, one question per sheet. Its first font is Calibri 11 in dark red, and "own" below is a cell in that very font record. The order of
the cells is the order Excel goes through them in: row by row, then the merged ranges.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import os
import shutil
import sys
import zipfile

NAME = "hf-footer-color"
OWN = '<color rgb="FFC00000"/>'
BLUE = '<color rgb="FF0000C0"/>'


def headers():
    """fs03-headers.py, whose Excel, reader and answers serve here as well."""
    at = os.path.join(os.path.dirname(os.path.abspath(__file__)), "fs03-headers.py")
    spec = importlib.util.spec_from_file_location("fs03_headers", at)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.FIXTURES = {NAME: 54.0}
    return module


H = headers()


def font(size=11, colour=OWN, name="Calibri", marks=""):
    return '<font>%s<sz val="%d"/>%s<name val="%s"/><family val="2"/></font>' % (marks, size, colour, name)


# The records of the style part. TWIN looks like the first font and is another record.
FONTS = {"own": font(), "twin": font(), "other": font(name="Arial", colour='<color rgb="FF101010"/>'), "own 14": font(14), "own bold": font(marks="<b/>"),
         "own blue": font(colour=BLUE), "own arial": font(name="Arial")}
FORMATS = {"hidden": ";;;", "blue": "[Blue]0"}
# A cell format per font, and four of the first font: two with a number format, one aligned to the right, one shrunk to fit.
ALIGNED = {"right": 'horizontal="right"', "shrink": 'shrinkToFit="1"'}
STYLES = [(name, 0) for name in FONTS] + [("own", 170), ("own", 171), ("own", "right"), ("own", "shrink")]
HIDDEN, COLOURED, RIGHT, SHRINK = range(len(FONTS), len(STYLES))
# What a rule or a table style may say of a font.
DXFS = [BLUE, '<b val="0"/>', "<b/>"]


def styles():
    names = list(FONTS)
    xfs = "".join('<xf numFmtId="%d" fontId="%d" fillId="0" borderId="0" xfId="0" applyFont="1" applyNumberFormat="1" applyAlignment="1"%s' % (
        0 if fmt in ALIGNED else fmt, names.index(name), "><alignment %s/></xf>" % ALIGNED[fmt] if fmt in ALIGNED else "/>") for name, fmt in STYLES)
    return ('%s<styleSheet xmlns="%s"><numFmts count="2">%s</numFmts><fonts count="%d">%s</fonts><fills count="2"><fill><patternFill patternType="none"/></fill>'
            '<fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs>'
            '<cellXfs count="%d">%s</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>'
            '<dxfs count="%d">%s</dxfs><tableStyles count="1"><tableStyle name="Blue text" pivot="0" count="1">'
            '<tableStyleElement type="wholeTable" dxfId="0"/></tableStyle></tableStyles></styleSheet>') % (
        H.HEAD, H.MAIN, "".join('<numFmt numFmtId="%d" formatCode="%s"/>' % (170 + n, code) for n, code in enumerate(FORMATS.values())),
        len(FONTS), "".join(FONTS.values()), len(STYLES), xfs, len(DXFS), "".join("<dxf><font>%s</font></dxf>" % one for one in DXFS))


def cell(ref, style="own", text="cell"):
    style = style if isinstance(style, int) else list(FONTS).index(style)
    if text is None:
        return '<c r="%s" s="%d"/>' % (ref, style)
    if isinstance(text, int):
        return '<c r="%s" s="%d"><v>%d</v></c>' % (ref, style, text)
    if text.startswith("<"):
        return '<c r="%s" s="%d" t="inlineStr"><is>%s</is></c>' % (ref, style, text)
    if text.startswith("="):
        return '<c r="%s" s="%d" t="str"><f>%s</f><v></v></c>' % (ref, style, text[1:])
    return '<c r="%s" s="%d" t="inlineStr"><is><t>cell %s</t></is></c>' % (ref, style, text)


def row(number, *cells, more=""):
    return '<row r="%d"%s>%s</row>' % (number, more, "".join(cells))


THREE = "&LLeft&CMiddle&RRight"
MERGED = '<mergeCells count="1"><mergeCell ref="A1:C1"/></mergeCells>'
COLUMN = {"breaks": '<colBreaks count="1" manualBreakCount="1"><brk id="1" max="1048575" man="1"/></colBreaks>'}
ROW = '<rowBreaks count="1" manualBreakCount="1"><brk id="2" max="16383" man="1"/></rowBreaks>'
RULE = '<conditionalFormatting sqref="A1"><cfRule type="uniqueValues" dxfId="%d" priority="1"/></conditionalFormatting>'
RUNS = '<r><rPr><b/><sz val="11"/>%s<rFont val="Arial"/></rPr><t>cell blue</t></r>' % BLUE

# name: (rows, the footer, what else the sheet has). README.md of the fixture says what each one asks.
SHEETS = {
    "Own": (row(1, cell("A1")), THREE, {}),
    "Twin": (row(1, cell("A1", "twin")), THREE, {}),
    "Later row": (row(1, cell("A1")) + row(2, cell("A2", "other")), THREE, {}),
    "Later column": (row(1, cell("A1", "other"), cell("B1")), THREE, {}),
    "Merged": (row(1, cell("A1")) + row(2, cell("A2", "other")), THREE, {"after": MERGED}),
    "Merged other": (row(1, cell("A1", "other")) + row(2, cell("A2")), THREE, {"after": MERGED}),
    "Format hides it": (row(1, cell("A1", "other")) + row(2, cell("A2", HIDDEN, 12)), THREE, {}),
    "Empty text": (row(1, cell("A1", "other")) + row(2, cell("A2", "own", '=""')), THREE, {}),
    "No value": (row(1, cell("A1", "other")) + row(2, cell("A2", "own", None)), THREE, {}),
    "Hidden row": (row(1, cell("A1", "other")) + row(2, cell("A2"), more=' hidden="1"'), THREE, {}),
    "Number": (row(1, cell("A1", COLOURED, 12)), THREE, {}),
    "Rich text": (row(1, cell("A1", "own", RUNS)), THREE, {}),
    "Rule": (row(1, cell("A1")), THREE, {"after": RULE % 0}),
    "Table": (row(1, cell("A1", "other", "head")) + row(2, cell("A2")), THREE, {"table": True}),
    "Size": (row(1, cell("A1", "own 14")), "&L&14Left&CMiddle", {}),
    "Bold": (row(1, cell("A1", "own bold")), "&L&BLeft&CMiddle", {}),
    "Color code": (row(1, cell("A1", "own blue")), "&L&K0000C0Left&CMiddle", {}),
    "Font code": (row(1, cell("A1")), '&L&"Calibri,Regular"Left&CMiddle', {}),
    "Arial code": (row(1, cell("A1", "own arial")), '&L&"Arial,Regular"Left&CMiddle', {}),
    "Theme code": (row(1, cell("A1")), '&L&"-,Regular"Left&CMiddle', {}),
    "Two styles": (row(1, cell("A1")), "&LLeft &Bbold&B&CMiddle", {}),
    "Two lines": (row(1, cell("A1")), "&LOne\nTwo&CMiddle", {}),
    "Right alone": (row(1, cell("A1")), "&RRight", {}),
    "Blank first": (row(1, cell("A1")), "&L &CMiddle", {}),
    "Half": (row(1, cell("A1")), THREE, {"setup": ' scale="50"'}),
    "Cells alone at half": (row(1, cell("A1")), THREE, {"setup": ' scale="50"', "header": ' scaleWithDoc="0"'}),
    "Repeated row": (row(1, cell("A1")) + row(2, cell("A2")) + row(3, cell("A3", "other")), THREE, {"breaks": ROW}),
    "Repeated row above": (row(1, cell("A1")) + row(2, cell("A2", "other")), THREE, {"after": MERGED, "breaks": ROW.replace('id="2"', 'id="1"')}),
    "Text to the left": (row(1, cell("B1", "other")) + row(2, cell("A2")), THREE, COLUMN),
    "Number to the left": (row(1, cell("B1", "other")) + row(2, cell("A2", "own", 12)), THREE, COLUMN),
    "Text to the right": (row(1, cell("A1", "other")) + row(2, cell("B2", RIGHT)), THREE, COLUMN),
    "Plain to the right": (row(1, cell("A1", "other")) + row(2, cell("B2")), THREE, COLUMN),
    "Merged below": (row(1, cell("A1", "other")) + row(3, cell("A3")), THREE, {"after": MERGED.replace("A1:C1", "A3:C3"), "breaks": ROW}),
    "Merged farther": (row(1, cell("A1", "other")) + row(4, cell("A4")), THREE, {"after": MERGED.replace("A1:C1", "A4:C4"), "breaks": ROW}),
    "Middle first": (row(1, cell("A1")), "&CMiddle&LLeft&RRight", {}),
    "Right first": (row(1, cell("A1")), "&RRight&LLeft&CMiddle", {}),
    "Blank in the middle first": (row(1, cell("A1")), "&C &LLeft&RRight", {}),
    "Code in the middle first": (row(1, cell("A1")), "&C&B&LLeft&RRight", {}),
    "Shrunk": (row(1, cell("A1", SHRINK, "longer than one column")), THREE, {}),
    "Shrink that fits": (row(1, cell("A1", SHRINK)), THREE, {}),
    "Shrunk and merged": (row(1, cell("A1", SHRINK, "a good deal longer than all of its three columns")), THREE, {"after": MERGED}),
    "Shrink that fits, merged": (row(1, cell("A1", SHRINK, "longer than one column")), THREE, {"after": MERGED}),
    "Rule without effect": (row(1, cell("A1")), THREE, {"after": RULE % 1}),
    "Bold by a rule": (row(1, cell("A1")), "&L&BLeft&CMiddle", {"after": RULE % 2}),
}
# The sheets whose first row is repeated on every page.
REPEATED = ("Repeated row", "Repeated row above")


def sheet(rows, footer, more):
    # Room for the footer below the cells, and none of a cell's text within 54 pt of the edges.
    return ('%s<worksheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/><sheetData>%s</sheetData>%s'
            '<pageMargins left="0.7" right="0.7" top="1" bottom="1" header="0.3" footer="0.3"/><pageSetup%s orientation="portrait"/>'
            '<headerFooter%s><oddHeader>%s</oddHeader><oddFooter>%s</oddFooter></headerFooter>%s%s</worksheet>') % (
        H.HEAD, H.MAIN, H.OFFICE, rows, more.get("after", ""), more.get("setup", ""), more.get("header", ""), H.escape(THREE), H.escape(footer),
        more.get("breaks", ""), '<tableParts count="1"><tablePart r:id="rId1"/></tableParts>' if more.get("table") else "")


def write(path):
    names = list(SHEETS)
    parts = {"xl/theme/theme1.xml": H.theme(), "xl/styles.xml": styles()}
    types = [("xl/workbook.xml", H.SHEETML + "sheet.main+xml"), ("xl/styles.xml", H.SHEETML + "styles+xml"),
             ("xl/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml")]
    links = []
    for n, name in enumerate(names, 1):
        parts["xl/worksheets/sheet%d.xml" % n] = sheet(*SHEETS[name])
        types.append(("xl/worksheets/sheet%d.xml" % n, H.SHEETML + "worksheet+xml"))
        links.append(("rId%d" % n, "worksheet", "worksheets/sheet%d.xml" % n))
        if SHEETS[name][2].get("table"):
            parts["xl/worksheets/_rels/sheet%d.xml.rels" % n] = H.relationships([("rId1", "table", "../tables/table1.xml")])
            parts["xl/tables/table1.xml"] = (
                '%s<table xmlns="%s" id="1" name="Table1" displayName="Table1" ref="A1:A2"><autoFilter ref="A1:A2"/><tableColumns count="1">'
                '<tableColumn id="1" name="cell head"/></tableColumns><tableStyleInfo name="Blue text" showRowStripes="0"/></table>') % (H.HEAD, H.MAIN)
            types.append(("xl/tables/table1.xml", H.SHEETML + "table+xml"))
    parts["xl/workbook.xml"] = (
        '%s<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets><definedNames>%s</definedNames></workbook>') % (
        H.HEAD, H.MAIN, H.OFFICE, "".join('<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (name, n, n) for n, name in enumerate(names, 1)),
        "".join('<definedName name="_xlnm.Print_Titles" localSheetId="%d">\'%s\'!$1:$1</definedName>' % (names.index(name), name) for name in REPEATED))
    parts["xl/_rels/workbook.xml.rels"] = H.relationships(links + [("rIdStyles", "styles", "styles.xml"), ("rIdTheme", "theme", "theme/theme1.xml")])
    parts["_rels/.rels"] = H.relationships([("rId1", "officeDocument", "xl/workbook.xml")])
    parts["[Content_Types].xml"] = (
        '%s<Types xmlns="%scontent-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>%s</Types>') % (H.HEAD, H.OPC, "".join('<Override PartName="/%s" ContentType="%s"/>' % t for t in types))
    with zipfile.ZipFile(path, "w") as target:
        for part, data in parts.items():
            target.writestr(zipfile.ZipInfo(part, (2026, 12, 31, 0, 0, 0)), data)


def fixtures(directory):
    store = os.path.join(H.STORE, NAME)
    os.makedirs(store, exist_ok=True)
    write(os.path.join(store, "input.xlsx"))
    shutil.copyfile(os.path.join(store, "input.xlsx"), os.path.join(directory, NAME + ".xlsx"))


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("fixtures", "export", "read", "answers"):
        sys.exit(__doc__)
    os.makedirs(sys.argv[2], exist_ok=True)
    sys.exit(H.read(sys.argv[2], [NAME]) if sys.argv[1] == "read" else {"fixtures": fixtures, "export": H.export, "answers": H.answers}[sys.argv[1]](sys.argv[2]))
