"""FS-01 sections 4.11 and 6.9: the questions about tables, and Excel's built-in table styles as a data file.

    python -I fs01_table_styles.py write <dir>    # one workbook per question, into <dir>/ask
    python -I fs01_table_styles.py store <dir>    # spec/table-styles/built-in.json out of what Excel saved
    python -I fs01_table_styles.py fixture <dir>  # spec/fixtures/PARSE/tables out of the workbook Excel made

fs01-table-styles.ps1 is the half that talks to Excel; its head says in which order the two run.
"""

import json
import os
import re
import sys
import xml.etree.ElementTree as ET
import zipfile

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
S = "{%s}" % MAIN
RELS = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = os.path.join(HERE, "..", "..", "spec")
TARGET = os.path.join(SPEC, "table-styles", "built-in.json")

INFO = ('<tableStyleInfo name="%s" showFirstColumn="0" showLastColumn="0" showRowStripes="1" '
        'showColumnStripes="0"/>')
OWN = '<tableStyles count="1"><tableStyle name="%s"%s count="1"><tableStyleElement type="headerRow" dxfId="0"/></tableStyle></tableStyles>'


def table(info=INFO % "TableStyleMedium9", ref="A1:B4", more=""):
    return ('<table xmlns="%s" id="1" name="T" displayName="T" ref="%s"%s><tableColumns count="2">'
            '<tableColumn id="1" name="a"/><tableColumn id="2" name="b"/></tableColumns>%s</table>' % (MAIN, ref, more, info))


# name -> (table part, tableStyles element, whether the sheet names the table)
QUESTIONS = {
    "plain": (table(), "", True),
    "no-table-part-element": (table(), "", False),
    "name-lower-case": (table(INFO % "tablestylemedium9"), "", True),
    "name-unknown": (table(INFO % "No such style"), "", True),
    "name-empty": (table(INFO % ""), "", True),
    "name-absent": (table('<tableStyleInfo showRowStripes="1"/>'), "", True),
    "info-absent": (table(""), "", True),
    "info-absent-default-dark": (table(""), '<tableStyles count="0" defaultTableStyle="TableStyleDark3"/>', True),
    "flags-absent": (table('<tableStyleInfo name="TableStyleMedium9"/>'), "", True),
    "header-0": (table(more=' headerRowCount="0"'), "", True),
    "header-2": (table(more=' headerRowCount="2"'), "", True),
    "total-1": (table(more=' totalsRowCount="1"'), "", True),
    "total-2": (table(more=' totalsRowCount="2"'), "", True),
    "total-shown-only": (table(more=' totalsRowShown="1"'), "", True),
    "insert-row": (table(ref="A1:B2", more=' insertRow="1"'), "", True),
    "own-named-like-built-in": (table(), OWN % ("TableStyleMedium9", ""), True),
    "own-lower-case": (table(INFO % "mine"), OWN % ("Mine", ""), True),
    "own-not-for-tables": (table(INFO % "Mine"), OWN % ("Mine", ' table="0"'), True),
    "own-line-end": (table(INFO % "Mi_x000a_ne"), OWN % ("Mi&#10;ne", ""), True),
    "own-line-end-bare": (table(INFO % "Mi&#10;ne"), OWN % ("Mi&#10;ne", ""), True),
    "own-line-end-escaped": (table(INFO % "Mi_x000a_ne"), OWN % ("Mi_x000a_ne", ""), True),
}


def write(directory):
    folder = os.path.join(directory, "ask")
    os.makedirs(folder, exist_ok=True)
    kind = "application/vnd.openxmlformats-officedocument.spreadsheetml."
    for name, (part, styles, named) in QUESTIONS.items():
        rows = "".join('<row r="%d"><c r="A%d" t="inlineStr"><is><t>%s</t></is></c><c r="B%d" t="inlineStr"><is><t>%s</t></is></c></row>'
                       % (r, r, "a" if r == 1 else "x", r, "b" if r == 1 else "y") for r in range(1, 6))
        parts = {
            "[Content_Types].xml": '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>'
            + "".join('<Override PartName="/xl/%s.xml" ContentType="%s%s+xml"/>' % one for one in (
                ("workbook", kind, "sheet.main"), ("worksheets/sheet1", kind, "worksheet"),
                ("styles", kind, "styles"), ("tables/table1", kind, "table"))) + "</Types>",
            "_rels/.rels": relationships(("officeDocument", "xl/workbook.xml")),
            "xl/workbook.xml": '<workbook xmlns="%s" xmlns:r="%s"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>' % (MAIN, RELS),
            "xl/_rels/workbook.xml.rels": relationships(("worksheet", "worksheets/sheet1.xml"), ("styles", "styles.xml")),
            "xl/worksheets/sheet1.xml": '<worksheet xmlns="%s" xmlns:r="%s"><sheetData>%s</sheetData>%s</worksheet>'
            % (MAIN, RELS, rows, '<tableParts count="1"><tablePart r:id="rId1"/></tableParts>' if named else ""),
            "xl/worksheets/_rels/sheet1.xml.rels": relationships(("table", "../tables/table1.xml")),
            "xl/tables/table1.xml": part,
            "xl/styles.xml": '<styleSheet xmlns="%s"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>'
            '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
            '<borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="1"><xf xfId="0"/></cellXfs>'
            '<dxfs count="1"><dxf><fill><patternFill><bgColor rgb="FFFF0000"/></patternFill></fill></dxf></dxfs>%s</styleSheet>' % (MAIN, styles),
        }
        with zipfile.ZipFile(os.path.join(folder, name + ".xlsx"), "w", zipfile.ZIP_DEFLATED) as package:
            for path, text in parts.items():
                package.writestr(path, HEAD + text)
    print(len(QUESTIONS), "questions")


def relationships(*targets):
    return '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' + "".join(
        '<Relationship Id="rId%d" Type="%s/%s" Target="%s"/>' % (i, RELS, kind, target)
        for i, (kind, target) in enumerate(targets, 1)) + "</Relationships>"


SIDES = ("left", "right", "top", "bottom", "vertical", "horizontal")

# Excel's object model on a line: LineStyle and Weight.
LINES = {(1, 2): "thin", (1, -4138): "medium", (1, 4): "thick", (-4119, 4): "double"}


def shade(element):
    """A colour as the file states it. Every colour of a built-in style is a slot of the workbook's theme."""
    assert set(element.attrib) <= {"theme", "tint"} and "theme" in element.attrib, element.attrib
    says = {"theme": int(element.get("theme"))}
    if "tint" in element.attrib:
        says["tint"] = float(element.get("tint"))
    return says


def look(dxf):
    """One dxf of a built-in style, and proof that it holds nothing this does not carry."""
    says = {}
    for child in dxf:
        kind = child.tag.replace(S, "")
        if kind == "font":
            for one in child:
                if one.tag == S + "b" and not one.attrib:
                    says["bold"] = True
                else:
                    assert one.tag == S + "color", one.tag
                    says["text"] = shade(one)
        elif kind == "fill":
            pattern, = child
            front, back = pattern
            assert pattern.attrib == {"patternType": "solid"} and front.attrib == back.attrib
            says["fill"] = shade(front)
        else:
            assert kind == "border" and not child.attrib, kind
            says["lines"] = lines = {}
            for side in child:
                name = side.tag.replace(S, "")
                assert name in SIDES
                # 42 sides state no style. They are kept as "none": stated is not the same as left out.
                lines[name] = dict({"style": side.get("style", "none")}, **(shade(side[0]) if len(side) else {}))
    return says


def store(directory):
    with zipfile.ZipFile(os.path.join(directory, "styles.xlsx")) as package:
        root = ET.fromstring(package.read("xl/styles.xml"))
    with open(os.path.join(directory, "names.json"), encoding="utf-8") as file:
        told = json.load(file)
    formats = root.find(S + "dxfs")
    kinds = {"tables": {}, "pivotTables": {}}
    for style in root.find(S + "tableStyles"):
        name = style.get("name").removeprefix("copy of ")
        parts = {}
        for part in style:
            assert set(part.attrib) == {"type", "dxfId"}, "%s: %s" % (name, part.attrib)  # every stripe is one row
            parts[part.get("type")] = look(formats[int(part.get("dxfId"))])
        compare(name, parts, directory)
        kinds["tables" if style.get("pivot") == "0" else "pivotTables"][name] = parts
    assert sorted(told["names"]) == sorted([*kinds["tables"], *kinds["pivotTables"]])

    text = ['{', '  "excel": "%s",' % told["excel"], '  "read": "%s",' % told["read"],
            '  "defaultTable": "%s",' % told["defaultTableStyle"],
            '  "defaultPivotTable": "%s",' % told["defaultPivotTableStyle"]]
    for kind, styles in kinds.items():
        text.append('  "%s": {' % kind)
        for name in sorted(styles, key=order):
            text.append('    "%s": {' % name)
            text += ['      "%s": %s,' % (part, json.dumps(says)) for part, says in styles[name].items()]
            text[-1] = text[-1][:-1]
            text.append("    },")
        text[-1] = "    }"
        text.append("  }," if kind == "tables" else "  }")
    os.makedirs(os.path.dirname(TARGET), exist_ok=True)
    with open(TARGET, "w", encoding="utf-8", newline="\n") as file:
        file.write("\n".join(text) + "\n}\n")
    print(", ".join("%d %s" % (len(styles), kind) for kind, styles in kinds.items()))


def order(name):
    letters = name.rstrip("0123456789")
    return ("Light", "Medium", "Dark").index(letters.split("Style")[1]), int(name[len(letters):])


def compare(name, parts, directory):
    """The same style through the object model, which reads the original and not the copy."""
    with open(os.path.join(directory, "styles", name + ".json"), encoding="utf-8") as file:
        model = json.load(file)["parts"]
    assert list(model) == list(parts), name

    def same(file_says, model_says, where):
        assert model_says["theme"] == file_says["theme"] + 1, where
        assert abs((model_says["tint"] or 0) - file_says.get("tint", 0)) < 1e-6, where

    for part, says in parts.items():
        where, seen = "%s %s" % (name, part), model[part]
        assert bool(seen["bold"]) == says.get("bold", False) and not seen["italic"], where
        assert (seen["pattern"] == 1) == ("fill" in says), where
        if "fill" in says:
            same(says["fill"], seen["fill"], where)
        if "text" in says:
            same(says["text"], seen["font"], where)
        drawn = {side: line for side, line in says.get("lines", {}).items() if line["style"] != "none"}
        assert sorted(seen["borders"]) == sorted(drawn), where
        for side, line in drawn.items():
            there = seen["borders"][side]
            assert LINES[there["style"], there["weight"]] == line["style"], where
            same(line, there, where)


# Excel writes who saved a workbook, where and when into it. None of that goes into the repository, and
# fileVersion goes with it: it says that the part is as Excel wrote it.
TRACES = (
    (r"<fileVersion [^>]*/>", ""),
    (r'<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ""),
    (r"(?<=<dc:creator>)[^<]*", "Rendlio"),
    (r"(?<=<cp:lastModifiedBy>)[^<]*", "Rendlio"),
    (r'(?<= refreshedBy=")[^"]*', "Rendlio"),
    (r'(?<="dcterms:W3CDTF">)[^<]*', "2026-12-29T08:00:00Z"),
    (r"<(Company|Manager)>[^<]*</(Company|Manager)>", ""),
)


def fixture(directory):
    folder = os.path.join(SPEC, "fixtures", "PARSE", "tables")
    os.makedirs(folder, exist_ok=True)
    traced = re.compile(r"(xl/workbook|docProps/(core|app)|xl/pivotCache/pivotCacheDefinition[0-9]+)[.]xml$")
    with zipfile.ZipFile(os.path.join(directory, "fixture.xlsx")) as made:
        parts = {name: made.read(name) for name in made.namelist()}
    with zipfile.ZipFile(os.path.join(folder, "input.xlsx"), "w", zipfile.ZIP_STORED) as package:
        for name, data in parts.items():
            if traced.match(name):
                text = data.decode("utf-8")
                for old, new in TRACES:
                    text = re.sub(old, new, text, flags=re.S)
                data = text.encode("utf-8")
            elif name == "xl/_rels/workbook.xml.rels":
                # Excel states them last first; the tests that pair sheets with parts want them in the sheets' order.
                every = re.findall(rb"<Relationship [^>]*/>", data)
                data = data.replace(b"".join(every), b"".join(sorted(every)))
            package.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), data)
    with open(os.path.join(directory, "fixture.xlsx.tables.json"), encoding="utf-8") as file:
        sheets = json.load(file)
    for sheet in sheets:
        for one in sheet["tables"] + sheet["pivots"]:
            del one["firstCell"]
    with open(os.path.join(folder, "expected-tables.json"), "w", encoding="utf-8", newline=chr(10)) as file:
        json.dump(sheets, file, indent=2, ensure_ascii=False)
        print(file=file)


if __name__ == "__main__":
    {"write": write, "store": store, "fixture": fixture}[sys.argv[1]](sys.argv[2])
