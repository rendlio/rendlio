r"""Stores the slicer styles and the timeline styles that come with Excel (FS-01 section 6.10).

    pwsh -File tools/oracle-probe/fs03-slicers.ps1 -Verb styles -Dir C:\probe\slicers
    python -I tools/oracle-probe/fs03_slicer_styles.py C:\probe\slicers\styles.xlsx

The workbook holds a copy of each style, written by Excel itself. This keeps the style part of it: the same elements in
the same words, under the names of the originals, each format once, and without the parts for the button under the
pointer, which no page has.
"""
import pathlib
import re
import sys
import zipfile

TARGET = pathlib.Path(__file__).resolve().parents[2] / "spec" / "slicer-styles" / "built-in.xml"
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
X14 = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"
X15 = "http://schemas.microsoft.com/office/spreadsheetml/2010/11/main"


def formats(text, prefix):
    """The dxf elements of one table of formats, in its order."""
    table = re.search(rf"<{prefix}dxfs [^>]*>(.*?)</{prefix}dxfs>", text, re.S).group(1)
    return re.findall(r"<dxf>.*?</dxf>", table, re.S)


def styles(text, element, prefix, part):
    """Each style by its own name: the parts it states, and the format of each."""
    found = {}
    for name, body in re.findall(rf'<{prefix}{element} name="copy of ([^"]+)"[^>]*>(.*?)</{prefix}{element}>', text, re.S):
        parts = re.findall(rf'<{prefix}{part} type="(\w+)" dxfId="(\d+)"/>', body)
        found[name] = [(kind, int(index)) for kind, index in parts if not kind.startswith("hovered")]
    return found


class Kept:
    """The formats that a style still names, each once."""

    def __init__(self, all_of_them):
        self.all, self.kept = all_of_them, []

    def index(self, old):
        if self.all[old] not in self.kept:
            self.kept.append(self.all[old])
        return self.kept.index(self.all[old])

    def written(self, prefix, indent):
        lines = "".join(f"{indent}  {one}\n" for one in self.kept)
        return f'{indent}<{prefix}dxfs count="{len(self.kept)}">\n{lines}{indent}</{prefix}dxfs>\n'


def main(path):
    with zipfile.ZipFile(path) as book:
        text = book.read("xl/styles.xml").decode("utf-8")

    whole = styles(text, "tableStyle", "", "tableStyleElement")
    slicers = styles(text, "slicerStyle", "x14:", "slicerStyleElement")
    timelines = styles(text, "timelineStyle", "x15:", "timelineStyleElement")
    assert (len(slicers), len(timelines)) == (14, 12) and set(whole) == set(slicers) | set(timelines)

    frame, button, block = (Kept(formats(text, prefix)) for prefix in ("", "x14:", "x15:"))

    def written(of, kept, prefix, element, part, wrapper, indent):
        out = ""
        for name in sorted(of):
            lines = "".join(
                f'{indent}  <{prefix}{part} type="{kind}" dxfId="{kept.index(index)}"/>\n' for kind, index in of[name])
            body = f"{indent}  <{wrapper}>\n{lines}{indent}  </{wrapper}>\n" if wrapper else lines
            more = ' pivot="0" table="0"' if not wrapper else ""
            out += f'{indent}<{prefix}{element} name="{name}"{more}>\n{body}{indent}</{prefix}{element}>\n'
        return out

    a = written(whole, frame, "", "tableStyle", "tableStyleElement", None, "    ")
    b = written(slicers, button, "x14:", "slicerStyle", "slicerStyleElement", "x14:slicerStyleElements", "        ")
    c = written(timelines, block, "x15:", "timelineStyle", "timelineStyleElement", "x15:timelineStyleElements", "        ")
    TARGET.parent.mkdir(exist_ok=True)
    TARGET.write_text(
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
        "<!-- The slicer styles and the timeline styles that come with Excel. README.md says how they were read out;\n"
        "     tools/oracle-probe/fs03_slicer_styles.py writes this file, never a hand. -->\n"
        f'<styleSheet xmlns="{MAIN}">\n'
        f'{frame.written("", "  ")}'
        f'  <tableStyles count="{len(whole)}">\n{a}  </tableStyles>\n'
        "  <extLst>\n"
        f'    <ext uri="{{46F421CA-312F-682f-3DD2-61675219B42D}}" xmlns:x14="{X14}">\n{button.written("x14:", "      ")}    </ext>\n'
        f'    <ext uri="{{EB79DEF2-80B8-43e5-95BD-54CBDDF9020C}}" xmlns:x14="{X14}">\n'
        f'      <x14:slicerStyles defaultSlicerStyle="SlicerStyleLight1">\n{b}      </x14:slicerStyles>\n    </ext>\n'
        f'    <ext uri="{{A0A4C193-F2C1-4fcb-8827-314CF55A85BB}}" xmlns:x15="{X15}">\n{block.written("x15:", "      ")}    </ext>\n'
        f'    <ext uri="{{9260A510-F301-46a8-8635-F512D64BE5F5}}" xmlns:x15="{X15}">\n'
        f'      <x15:timelineStyles defaultTimelineStyle="TimeSlicerStyleLight1">\n{c}      </x15:timelineStyles>\n    </ext>\n'
        "  </extLst>\n"
        "</styleSheet>\n",
        encoding="utf-8",
        newline="\n",
    )
    print(f"{len(slicers)} slicer styles, {len(timelines)} timeline styles; formats {len(frame.kept)}, {len(button.kept)}, {len(block.kept)}")


if __name__ == "__main__":
    main(sys.argv[1])
