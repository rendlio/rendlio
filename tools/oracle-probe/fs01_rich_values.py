"""The workbooks of spec/fixtures/PARSE/rich-value-errors, for fs01-rich-values.ps1 (FS-01 section 4.3).

    python -I fs01_rich_values.py write <dir>   # kinds.xlsx: an error by each number, and what stands beside it
    python -I fs01_rich_values.py store <dir>   # both workbooks and Excel's answers, into the fixture
"""
import json
import os
import re
import sys
import zipfile

FIXTURE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fixtures", "PARSE", "rich-value-errors")

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
RICH = "http://schemas.microsoft.com/office/spreadsheetml/2017/richdata"
RICH_REL = "http://schemas.microsoft.com/office/2017/06/relationships/"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

# Excel opens no workbook with 7 or 21, and none with a 17 that names no value standing in front of it.
REFUSED = (7, 17, 21)

# The number stands first in one structure and second in the next one; the third is no error. The others have
# what 18 and 17 need beside their number.
STRUCTURES = (
    '<s t="_error"><k n="errorType" t="i"/><k n="propagated" t="b"/></s>'
    '<s t="_error"><k n="subType" t="i"/><k n="errorType" t="i"/></s>'
    '<s t="_entity"><k n="_DisplayString" t="s"/></s>'
    '<s t="_error"><k n="errorType" t="i"/><k n="subType" t="i"/></s>'
    '<s t="_error"><k n="errorType" t="i"/><k n="targetValue" t="r"/></s>')


def cells():
    """What the row is, the cell's own type and value, and its rich value: a structure and its fields."""
    for number in range(41):
        if number not in REFUSED:
            yield "Error %d" % number, ' t="e"', "#VALUE!", (0, (number, 1))
    yield "Saved as #N/A", ' t="e"', "#N/A", (1, (3, 13))
    yield "Saved as a number", "", "5", (1, (8, 8))
    yield "Saved as a text", ' t="str"', "abc", (1, (1, 12))
    yield "Saved as TRUE", ' t="b"', "1", (0, (13, 0))
    yield "Saved without a value", "", None, (0, (13, 0))
    yield "No rich value", ' t="e"', "#VALUE!", None
    for kind in (0, 1, 5, 6):
        yield "Error 18, sub type %d" % kind, ' t="e"', "#VALUE!", (1, (kind, 18))
    yield "Error 18, sub type 3 behind it", ' t="e"', "#VALUE!", (3, (18, 3))
    yield "Error 17, for the record", ' t="e"', "#VALUE!", (4, (17, 0))
    yield "A record", ' t="e"', "#VALUE!", (2, ("A name",))


def kinds(path):
    rows, values = [], []
    for row, (what, kind, saved, rich) in enumerate(cells(), 1):
        block = ""
        if rich is not None:
            values.append(rich)
            block = ' vm="%d"' % len(values)
        rows.append('<row r="%d"><c r="A%d" t="inlineStr"><is><t>%s</t></is></c><c r="B%d"%s%s>%s</c></row>'
                    % (row, row, what, row, kind, block, "" if saved is None else "<v>%s</v>" % saved))
    n = len(values)

    # Three lists between a cell and its value, and each of them the other way round than the one before.
    types = "".join('<metadataType name="%s" minSupportedVersion="120000" copy="1" pasteAll="1" pasteValues="1" merge="1"'
                    ' splitFirst="1" rowColShift="1" clearFormats="1" clearComments="1" assign="1" coerce="1"%s/>' % one
                    for one in (("XLDAPR", ' cellMeta="1"'), ("XLRICHVALUE", "")))
    parts = {
        "[Content_Types].xml": '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>' + "".join(
                '<Override PartName="/xl/%s" ContentType="application/vnd.%s+xml"/>' % one for one in (
                    ("workbook.xml", "openxmlformats-officedocument.spreadsheetml.sheet.main"),
                    ("worksheets/sheet1.xml", "openxmlformats-officedocument.spreadsheetml.worksheet"),
                    ("styles.xml", "openxmlformats-officedocument.spreadsheetml.styles"),
                    ("metadata.xml", "openxmlformats-officedocument.spreadsheetml.sheetMetadata"),
                    ("richData/rdrichvalue.xml", "ms-excel.rdrichvalue"),
                    ("richData/rdrichvaluestructure.xml", "ms-excel.rdrichvaluestructure"))) + "</Types>",
        "_rels/.rels": relationships([(OFFICE + "/officeDocument", "xl/workbook.xml")]),
        "xl/workbook.xml": '<workbook xmlns="%s" xmlns:r="%s"><sheets><sheet name="Kinds" sheetId="1" r:id="rId1"/></sheets></workbook>'
            % (MAIN, OFFICE),
        "xl/_rels/workbook.xml.rels": relationships([
            (OFFICE + "/worksheet", "worksheets/sheet1.xml"),
            (OFFICE + "/styles", "styles.xml"),
            (OFFICE + "/sheetMetadata", "metadata.xml"),
            (RICH_REL + "rdRichValue", "richData/rdrichvalue.xml"),
            (RICH_REL + "rdRichValueStructure", "richData/rdrichvaluestructure.xml")]),
        "xl/styles.xml": '<styleSheet xmlns="%s"><fonts count="1"><font><sz val="10"/><name val="Arial"/><family val="2"/></font></fonts>'
            '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
            '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>'
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>'
            '<cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>'
            '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>' % MAIN,
        "xl/metadata.xml": '<metadata xmlns="%s" xmlns:xlrd="%s" xmlns:xda="http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray">'
            '<metadataTypes count="2">%s</metadataTypes><futureMetadata name="XLDAPR" count="1"><bk><extLst>'
            '<ext uri="{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}"><xda:dynamicArrayProperties fDynamic="1" fCollapsed="0"/></ext></extLst></bk>'
            '</futureMetadata><futureMetadata name="XLRICHVALUE" count="%d">' % (MAIN, RICH, types, n)
            + "".join('<bk><extLst><ext uri="{3e2802c4-a4d2-4d8b-9148-e3be6c30e623}"><xlrd:rvb i="%d"/></ext></extLst></bk>' % i
                      for i in range(n))
            + '</futureMetadata><valueMetadata count="%d">' % n
            + "".join('<bk><rc t="2" v="%d"/></bk>' % i for i in reversed(range(n))) + "</valueMetadata></metadata>",
        "xl/richData/rdrichvaluestructure.xml": '<rvStructures xmlns="%s" count="5">%s</rvStructures>' % (RICH, STRUCTURES),
        "xl/richData/rdrichvalue.xml": '<rvData xmlns="%s" count="%d">' % (RICH, n)
            + "".join('<rv s="%d">%s</rv>' % (s, "".join("<v>%s</v>" % v for v in fields)) for s, fields in reversed(values)) + "</rvData>",
        "xl/worksheets/sheet1.xml": '<worksheet xmlns="%s"><cols><col min="1" max="2" width="24" customWidth="1"/></cols>'
            '<sheetData>%s</sheetData></worksheet>' % (MAIN, "".join(rows)),
    }
    package(path, {name: (HEAD + text).encode("utf-8") for name, text in parts.items()})


def relationships(every):
    return '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">%s</Relationships>' % "".join(
        '<Relationship Id="rId%d" Type="%s" Target="%s"/>' % (i, kind, target) for i, (kind, target) in enumerate(every, 1))


def package(path, parts):
    with zipfile.ZipFile(path, "w", zipfile.ZIP_STORED) as made:
        for name, data in parts.items():
            one = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            one.compress_type = zipfile.ZIP_STORED
            made.writestr(one, data)


# Excel writes who saved a workbook, where and when into it. None of that goes into the repository.
TRACES = (
    (r"<fileVersion [^>]*/>", ""),
    (r'<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ""),
    (r"(?<=<dc:creator>)[^<]*", "Rendlio"),
    (r"(?<=<cp:lastModifiedBy>)[^<]*", "Rendlio"),
    (r'(?<="dcterms:W3CDTF">)[^<]*', "2026-12-30T23:00:00Z"),
    (r"<(Company|Manager)>[^<]*</(Company|Manager)>", ""),
)


def write(directory):
    os.makedirs(directory, exist_ok=True)
    kinds(os.path.join(directory, "kinds.xlsx"))


def store(directory):
    os.makedirs(FIXTURE, exist_ok=True)
    with zipfile.ZipFile(os.path.join(directory, "input.xlsx")) as made:
        parts = {name: made.read(name) for name in made.namelist()}
    for name in ("xl/workbook.xml", "docProps/core.xml", "docProps/app.xml"):
        text = parts[name].decode("utf-8")
        for old, new in TRACES:
            text = re.sub(old, new, text, flags=re.S)
        parts[name] = text.encode("utf-8")
    package(os.path.join(FIXTURE, "input.xlsx"), parts)
    kinds(os.path.join(FIXTURE, "kinds.xlsx"))
    answers = {}
    for name in ("input.xlsx", "kinds.xlsx"):
        with open(os.path.join(directory, name + ".texts.json"), encoding="utf-8") as file:
            answers[name] = json.load(file)
    with open(os.path.join(FIXTURE, "excel.json"), "w", encoding="utf-8", newline="\n") as file:
        json.dump(answers, file, indent=2, ensure_ascii=False)
        print(file=file)


if __name__ == "__main__":
    {"write": write, "store": store}[sys.argv[1]](sys.argv[2])
