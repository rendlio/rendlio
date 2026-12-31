"""FS-03 section 4.3: what Excel prints of a chart sheet.

    python -P fs03-chartsheet.py author <dir>    # one workbook per case, each the fixture with one thing changed
    pwsh fs03-printed-grid.ps1 -Directory <dir>  # Excel's own PDF of each, through a hidden Excel of its own
    python -P fs03-chartsheet.py read <dir>      # per page: its size, the chart's rectangle, the words outside it

The fixture is spec/fixtures/CHT/chartsheet-chart: a data sheet, then a chart sheet on landscape Letter whose
frame is 648 x 432 pt at (0, 0). Here the chart's area is filled with one colour of its own, so that its
rectangle can be found on the page, and both sheets carry a header "Page &P of &N" and a footer "&A".

Needs PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import json
import re
import sys
import zipfile
from pathlib import Path

FIXTURE = Path(__file__).resolve().parents[2] / "spec/fixtures/CHT/chartsheet-chart/input.xlsx"
MARK = "FFC8C8"
BOOK, DATA, SHEET = "xl/workbook.xml", "xl/worksheets/sheet1.xml", "xl/chartsheets/sheet1.xml"
DRAWING, CHART = "xl/drawings/drawing1.xml", "xl/charts/chart1.xml"
WORDS = "<headerFooter><oddHeader>&amp;CPage &amp;P of &amp;N</oddHeader><oddFooter>&amp;C&amp;A</oddFooter></headerFooter>"
SETUP = '<pageSetup orientation="landscape"/>'
MARGINS = '<pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>'
POSITION, SIZE = '<xdr:pos x="0" y="0"/>', '<xdr:ext cx="8229600" cy="5486400"/>'
FRAME = re.compile("<xdr:graphicFrame.*</xdr:graphicFrame>", re.S)
ANCHOR = re.compile("<xdr:absoluteAnchor>.*</xdr:absoluteAnchor>", re.S)
SHAPE = ('<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="{0}" name="Shape {0}"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr>'
         '<a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="00B050"/></a:solidFill></xdr:spPr></xdr:sp>')
CELL = "<xdr:{0}><xdr:col>{1}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{2}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:{0}>"


def change(part, old, new):
    """One statement of one part. A change that finds nothing is a broken case."""
    def apply(parts):
        text = parts[part]
        parts[part] = old.sub(lambda _: new, text, count=1) if isinstance(old, re.Pattern) else text.replace(old, new, 1)
        assert parts[part] != text, (part, old)
    return apply


def size(width, height):
    return change(DRAWING, SIZE, f'<xdr:ext cx="{round(width * 12700)}" cy="{round(height * 12700)}"/>')


def position(x, y):
    return change(DRAWING, POSITION, f'<xdr:pos x="{round(x * 12700)}" y="{round(y * 12700)}"/>')


def setup(attributes):
    return change(SHEET, SETUP, f"<pageSetup {attributes}/>")


def hide(name):
    return change(BOOK, f'<sheet name="{name}"', f'<sheet name="{name}" state="hidden"')


def chart_first(parts):
    data, chart = re.findall("<sheet [^>]*/>", parts[BOOK])
    parts[BOOK] = parts[BOOK].replace(data + chart, chart + data)


def second_frame(anchored):
    def apply(parts):
        frame = ('<xdr:absoluteAnchor><xdr:pos x="5080000" y="3810000"/><xdr:ext cx="2540000" cy="1905000"/>'
                 + anchored(parts) + "<xdr:clientData/></xdr:absoluteAnchor>")
        change(DRAWING, "</xdr:wsDr>", frame + "</xdr:wsDr>")(parts)
    return apply


def shape_first(parts):
    first, second = re.findall("<xdr:absoluteAnchor>.*?</xdr:absoluteAnchor>", parts[DRAWING], re.S)
    parts[DRAWING] = parts[DRAWING].replace(first + second, second + first)


def no_series(parts):
    parts[CHART] = re.sub("<c:ser>.*</c:ser>", "", parts[CHART], flags=re.S)
    assert "<c:ser>" not in parts[CHART]


def same_chart(parts):
    return FRAME.search(parts[DRAWING])[0].replace('id="2" name="Chart 1"', 'id="3" name="Chart 2"')


def cell_anchor(kind, corner, extent):
    def apply(parts):
        change(DRAWING, POSITION + SIZE, corner + extent)(parts)
        parts[DRAWING] = parts[DRAWING].replace("absoluteAnchor", kind)
    return apply


def words(attribute, variant, text):
    return change(SHEET, WORDS, WORDS.replace("<headerFooter>", f'<headerFooter {attribute}="1">')
                  .replace("</headerFooter>", f"<{variant}>&amp;C{text}</{variant}></headerFooter>"))


CASES = {
    "base": [],
    # The size and the place of the chart.
    "ext-300x200": [size(300, 200)],
    "ext-200x500": [size(200, 500)],
    "ext-1000x800": [size(1000, 800)],
    "ext-0x0": [size(0, 0)],
    "ext-300x0": [size(300, 0)],
    "pos-72-36": [position(72, 36)],
    "pos-minus": [position(-72, -36)],
    "pos-past-the-body": [position(720, 0)],
    # The page.
    "margins": [change(SHEET, MARGINS, '<pageMargins left="2" right="0.5" top="1" bottom="2" header="0.3" footer="0.3"/>')],
    "no-margins": [change(SHEET, MARGINS, "")],
    "no-setup": [change(SHEET, SETUP, "")],
    "setup-without-orientation": [setup('paperSize="1"')],
    "paper-0": [setup('paperSize="0" orientation="landscape"')],
    "data-setup-without-paper": [change(DATA, WORDS, '<pageSetup orientation="landscape"/>' + WORDS)],
    "portrait": [setup('orientation="portrait"')],
    "a4-portrait": [setup('paperSize="9" orientation="portrait"')],
    "a3": [setup('paperSize="8" orientation="landscape"')],
    "scale-50": [setup('scale="50" orientation="landscape"')],
    "black-and-white": [setup('orientation="landscape" blackAndWhite="1"')],
    "draft": [setup('orientation="landscape" draft="1"')],
    # The frame: hidden, tied to cells, missing, of another kind, one too many.
    "frame-hidden": [change(DRAWING, 'name="Chart 1"', 'name="Chart 1" hidden="1"')],
    "frame-not-printed": [change(DRAWING, "<xdr:clientData/>", '<xdr:clientData fPrintsWithSheet="0"/>')],
    "one-cell-anchor": [cell_anchor("oneCellAnchor", CELL.format("from", 0, 0), SIZE)],
    "two-cell-anchor": [cell_anchor("twoCellAnchor", CELL.format("from", 0, 0), CELL.format("to", 10, 20))],
    "no-drawing": [change(SHEET, '<drawing r:id="rId1"/>', "")],
    "empty-drawing": [change(DRAWING, ANCHOR, "")],
    "shape-only": [change(DRAWING, FRAME, SHAPE.format(2))],
    "shape-beside": [second_frame(lambda parts: SHAPE.format(3))],
    "shape-before": [second_frame(lambda parts: SHAPE.format(3)), shape_first],
    "two-charts": [second_frame(same_chart)],
    # A chart without a series.
    "no-series": [no_series],
    "no-series-title-without-text": [no_series, change(CHART, re.compile("(?<=<c:title>)<c:tx>.*?</c:tx>", re.S), "")],
    # The sheet among the others, and the page numbers behind it.
    "chart-first": [chart_first],
    "chart-hidden": [hide("Chart")],
    "data-hidden": [hide("Data")],
    "chart-hidden-active": [hide("Chart"), change(BOOK, "<sheets>", '<bookViews><workbookView activeTab="1"/></bookViews><sheets>')],
    "first-number-7": [chart_first, setup('orientation="landscape" firstPageNumber="7" useFirstPageNumber="1"')],
    "first-header": [words("differentFirst", "firstHeader", "first")],
    "first-header-on-page-1": [chart_first, words("differentFirst", "firstHeader", "first")],
    "even-header": [words("differentOddEven", "evenHeader", "even")],
}


def author(folder):
    folder.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(FIXTURE) as source:
        parts = {name: source.read(name).decode("utf-8") for name in source.namelist()}
    change(DATA, "</sheetData>", "</sheetData>" + WORDS)(parts)
    change(SHEET, "<drawing ", WORDS + "<drawing ")(parts)
    change(CHART, "</c:chart>", f'</c:chart><c:spPr><a:solidFill><a:srgbClr val="{MARK}"/></a:solidFill></c:spPr>')(parts)
    for name, changes in CASES.items():
        case = dict(parts)
        for one in changes:
            one(case)
        with zipfile.ZipFile(folder / f"{name}.xlsx", "w", zipfile.ZIP_DEFLATED) as target:
            for part, text in case.items():
                target.writestr(part, text)
    print(len(CASES), "workbooks")


def read(folder):
    import pymupdf
    print("Excel", *{json.loads(path.read_text("utf-8"))["build"] for path in folder.glob("*.json")})
    for name in CASES:
        path = folder / f"{name}.pdf"
        if not path.exists():
            print(f"{name:26} refused")
            continue
        for number, page in enumerate(pymupdf.open(path), 1):
            drawn = page.get_drawings()
            marked = [one["rect"] for one in drawn
                      if one["fill"] and abs(one["fill"][0] - 1) + abs(one["fill"][1] - 0.784) + abs(one["fill"][2] - 0.784) < 0.02]
            frame = f"x {marked[0].x0:.2f} y {marked[0].y0:.2f} w {marked[0].width:.2f} h {marked[0].height:.2f}" if marked else "-"
            lines = [(line[1], line[4].strip()) for line in page.get_text("blocks")]
            edge = [text for y, text in lines if y < 45 or y > page.rect.height - 45]
            print(f"{name if number == 1 else '':26} {number}  {page.rect.width:.0f} x {page.rect.height:.0f}  "
                  f"{frame:44} {len(drawn):3} paths  {' | '.join(edge)}")


if __name__ == "__main__":
    {"author": author, "read": read}[sys.argv[1]](Path(sys.argv[2]))
