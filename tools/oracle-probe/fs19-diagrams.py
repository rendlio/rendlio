"""FS-19 §9.4: SmartArt diagrams, as Excel lays them out, saves them and prints them.

    python fs19-diagrams.py author <dir>   # the workbook of spec/fixtures/LAY/smartart before Excel saw it, into <dir>/in
    python fs19-diagrams.py save <dir>     # Excel opens it, fills one shape with a picture, saves and prints it; then its
                                           # own names and the folder are taken out: <dir>/smartart.xlsx, <dir>/out/smartart.pdf
    python fs19-diagrams.py layouts <dir>  # every layout Excel offers, 240 x 180 points each, saved and printed
    python fs19-diagrams.py middle <dir>   # how far the shapes of each of them stand from the middle of the frame

One Excel serves everybody on a computer: take a turn for `save` and `layouts`. Each starts an Excel of its own, never
shows it and ends that one process. The layouts of the fixture are written here, so that no layout of Excel's is in it.
Dev-time tooling: no gate depends on it.
"""

import importlib.util
import math
import os
import re
import subprocess
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("fs19_shapes", os.path.join(HERE, "fs19-shapes.py"))
shapes = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(shapes)

DGM = "http://schemas.openxmlformats.org/drawingml/2006/diagram"
SPACES = 'xmlns:dgm="%s" xmlns:a="%s" xmlns:r="%s"' % (DGM, shapes.A, shapes.REL)
EMPTY = "<dgm:dataModel><dgm:ptLst/><dgm:bg/><dgm:whole/></dgm:dataModel>"

# ------------------------------------------------------------------------------------------------------- a diagram's parts


def data(nodes, layout, background="", outline=""):
    """The data of a diagram. `nodes` is (number of the parent, or 0, and the text), counted from 1."""
    name = lambda number: "{00000000-0000-0000-0000-%012d}" % number
    text = lambda inner: "<dgm:t><a:bodyPr/><a:lstStyle/><a:p>%s</a:p></dgm:t>" % inner
    empty = text('<a:endParaRPr lang="en-US"/>')
    points = ['<dgm:pt modelId="%s" type="doc"><dgm:prSet loTypeId="urn:rendlio:%s" loCatId="list" qsTypeId="urn:rendlio:style" qsCatId="simple" '
              'csTypeId="urn:rendlio:colours" csCatId="accent1"/><dgm:spPr/>%s</dgm:pt>' % (name(0), layout, empty)]
    lines, children = [], {}
    for number, (parent, words) in enumerate(nodes, 1):
        points.append('<dgm:pt modelId="%s"><dgm:prSet/><dgm:spPr/>%s</dgm:pt>' % (name(number), text(
            '<a:r><a:rPr lang="en-US"><a:latin typeface="Arial"/><a:cs typeface="Arial"/></a:rPr><a:t>%s</a:t></a:r>' % words)))
        for kind, at in (("parTrans", 100 + number), ("sibTrans", 200 + number)):
            points.append('<dgm:pt modelId="%s" type="%s" cxnId="%s"><dgm:prSet/><dgm:spPr/>%s</dgm:pt>' % (name(at), kind, name(300 + number), empty))
        order = children.setdefault(parent, [])
        lines.append('<dgm:cxn modelId="%s" srcId="%s" destId="%s" srcOrd="%d" destOrd="0" parTransId="%s" sibTransId="%s"/>'
                     % (name(300 + number), name(parent), name(number), len(order), name(100 + number), name(200 + number)))
        order.append(number)
    return shapes.HEAD + (
        "<dgm:dataModel %s><dgm:ptLst>%s</dgm:ptLst><dgm:cxnLst>%s</dgm:cxnLst><dgm:bg>%s</dgm:bg><dgm:whole>%s</dgm:whole></dgm:dataModel>"
        % (SPACES, "".join(points), "".join(lines), background, outline))


def layout(name, root):
    return shapes.HEAD + (
        '<dgm:layoutDef %s uniqueId="urn:rendlio:%s"><dgm:title val="%s"/><dgm:desc val=""/><dgm:catLst><dgm:cat type="list" pri="1"/></dgm:catLst>'
        "<dgm:sampData>%s</dgm:sampData><dgm:styleData>%s</dgm:styleData><dgm:clrData>%s</dgm:clrData>%s</dgm:layoutDef>"
        % (SPACES, name, name, EMPTY, EMPTY, EMPTY, root))


def constraint(kind, **more):
    return '<dgm:constr type="%s"%s/>' % (kind, "".join(' %s="%s"' % (key.rstrip("_"), value) for key, value in more.items()))


def like(name, side="w"):
    return dict(refType=side, refFor="ch", refForName=name)


def far(name, side="w"):
    return dict(refType=side, refFor="des", refForName=name)


def node(name, algorithm, shape="", of="", constraints="", inside="", label="", **parameters):
    """One layoutNode; `of` says whose text it shows."""
    how = "".join('<dgm:param type="%s" val="%s"/>' % item for item in parameters.items())
    return ('<dgm:layoutNode name="%s"%s><dgm:alg type="%s">%s</dgm:alg><dgm:shape%s r:blip=""><dgm:adjLst/></dgm:shape><dgm:presOf%s/>'
            "<dgm:constrLst>%s</dgm:constrLst><dgm:ruleLst/>%s</dgm:layoutNode>"
            % (name, ' styleLbl="%s"' % label if label else "", algorithm, how, " " + shape if shape else "", " " + of if of else "", constraints, inside))


def each(inner, name="each", axis="ch", kind="node", more=""):
    return '<dgm:forEach name="%s" axis="%s"%s%s>%s</dgm:forEach>' % (name, axis, ' ptType="%s"' % kind if kind else "", more, inner)


ALL, SELF = 'axis="desOrSelf" ptType="node"', 'axis="self"'


def row():
    """Rounded boxes and an arrow between each two: a background and an outline of the whole."""
    return node("row", "lin", constraints=constraint("w", for_="ch", forName="box", refType="w") + constraint("h", for_="ch", forName="box", fact=0.6, **like("box"))
                + constraint("w", for_="ch", forName="gap", fact=0.4, **like("box")) + constraint("h", for_="ch", forName="gap", fact=0.3, **like("box"))
                + constraint("primFontSz", for_="ch", forName="box", op="equ", val=16),
                inside=each(node("box", "tx", 'type="roundRect"', ALL, label="node1")
                            + each(node("gap", "sp", 'type="rightArrow"', label="sibTrans2D1"), "between", "followSib", "sibTrans", ' cnt="1"')))


def turned():
    """Shapes a quarter turn round, whose texts stay upright."""
    return node("turned", "lin", constraints=constraint("w", for_="ch", forName="tag", refType="w") + constraint("h", for_="ch", forName="tag", fact=0.7, **like("tag"))
                + constraint("primFontSz", for_="ch", forName="tag", op="equ", val=16),
                inside=each(node("tag", "tx", 'type="homePlate" rot="270"', ALL, label="node1")))


def tree():
    """A head and the hands below it, joined by lines whose paths are written in EMU."""
    bend = constraint("bendDist", for_="des", ptType="parTrans", refType="sp", fact=0.5)
    line = node("line", "conn", 'type="conn"', SELF, constraint("begPad") + constraint("endPad"), label="parChTrans1D1", dim="1D", endSty="noArr",
                connRout="bend", bendPt="end", begPts="bCtr", endPts="tCtr", srcNode="head", dstNode="hand")
    single = node("single", "hierRoot", constraints=bend, inside=node("hand", "tx", 'type="rect"', SELF, label="node1") + node("none", "hierChild", linDir="fromL"))
    below = each(each(line, "lines", "self", "parTrans", ' cnt="1"') + each(single, "child", "self"), "next", "ch", "")
    family = node("family", "hierRoot", constraints=bend, inside=node("head", "tx", 'type="rect"', SELF, label="node0") + node("hands", "hierChild", inside=below, linDir="fromL"))
    every = dict(for_="des")
    return node("tree", "hierChild", linDir="fromL", inside=each(family, "top"), constraints=(
        constraint("w", forName="head", refType="w", **every) + constraint("h", forName="head", fact=0.5, **every, **far("head"))
        + constraint("w", forName="hand", **every, **far("head")) + constraint("h", forName="hand", **every, **far("head", "h"))
        + constraint("sibSp", fact=0.2, **far("head")) + constraint("sibSp", forName="hands", refType="sibSp", **every)
        + constraint("sp", forName="family", fact=0.6, **every, **far("head", "h")) + constraint("sp", forName="single", **every, **far("family", "sp"))
        + constraint("primFontSz", ptType="node", op="equ", val=16, **every)))


def pictures():
    """Ellipses that take a picture."""
    return node("pictures", "lin", constraints=constraint("w", for_="ch", forName="photo", refType="w") + constraint("h", for_="ch", forName="photo", fact=0.75, **like("photo"))
                + constraint("w", for_="ch", forName="space", fact=0.2, **like("photo")),
                inside=each(node("photo", "tx", 'type="ellipse" blipPhldr="1"', ALL, label="node1") + node("space", "sp")))


def look(name, font="lt1", fill=1, line=1):
    nothing = '<a:scrgbClr r="0" g="0" b="0"/>'
    return ('<dgm:styleLbl name="%s"><dgm:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></dgm:scene3d><dgm:sp3d/>'
            '<dgm:txPr/><dgm:style><a:lnRef idx="%d">%s</a:lnRef><a:fillRef idx="%d">%s</a:fillRef><a:effectRef idx="0">%s</a:effectRef>'
            '<a:fontRef idx="minor"><a:schemeClr val="%s"/></a:fontRef></dgm:style></dgm:styleLbl>' % (name, line, nothing, fill, nothing, nothing, font))


def colour(name, fill, line):
    return ('<dgm:styleLbl name="%s"><dgm:fillClrLst><a:schemeClr val="%s"/></dgm:fillClrLst><dgm:linClrLst><a:schemeClr val="%s"/></dgm:linClrLst>'
            "<dgm:effectClrLst/><dgm:txLinClrLst/><dgm:txFillClrLst/><dgm:txEffectClrLst/></dgm:styleLbl>" % (name, fill, line))


STYLE = shapes.HEAD + (
    '<dgm:styleDef %s uniqueId="urn:rendlio:style"><dgm:title val=""/><dgm:desc val=""/><dgm:catLst><dgm:cat type="simple" pri="1"/></dgm:catLst>'
    '<dgm:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></dgm:scene3d>%s</dgm:styleDef>'
    % (SPACES, look("node0") + look("node1") + look("sibTrans2D1", line=0) + look("parChTrans1D1", font="tx1", fill=0)))
COLOURS = shapes.HEAD + (
    '<dgm:colorsDef %s uniqueId="urn:rendlio:colours"><dgm:title val=""/><dgm:desc val=""/><dgm:catLst><dgm:cat type="accent1" pri="1"/></dgm:catLst>%s</dgm:colorsDef>'
    % (SPACES, colour("node0", "accent5", "lt1") + colour("node1", "accent1", "lt1") + colour("sibTrans2D1", "accent2", "accent2") + colour("parChTrans1D1", "accent1", "dk1")))


class Diagrams:
    """The parts of a workbook's diagrams, four to each."""

    def __init__(self):
        self.parts, self.count = [], 0

    def frame(self, page, name, box, layout_name, root, nodes, background="", outline=""):
        """The markup of the xdr:graphicFrame that shows a diagram."""
        self.count += 1
        x, y, w, h = (round(v * shapes.EMU) for v in box)
        number, ids = page._next(name), []
        for part, relation, content, text in (
                ("data", "diagramData", "diagramData", data(nodes, layout_name, background, outline)),
                ("layout", "diagramLayout", "diagramLayout", layout(layout_name, root)),
                ("quickStyle", "diagramQuickStyle", "diagramStyle", STYLE), ("colors", "diagramColors", "diagramColors", COLOURS)):
            ids.append("rId%d" % (len(page.relations) + 1))
            page.relations.append((ids[-1], "%s/%s" % (shapes.REL, relation), "../diagrams/%s%d.xml" % (part, self.count)))
            self.parts.append(("xl/diagrams/%s%d.xml" % (part, self.count), "application/vnd.openxmlformats-officedocument.drawingml.%s+xml" % content, text))
        return ('<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="%d" name="%s"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>'
                '<xdr:xfrm><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></xdr:xfrm><a:graphic><a:graphicData uri="%s"><dgm:relIds xmlns:dgm="%s" '
                'r:dm="%s" r:lo="%s" r:qs="%s" r:cs="%s"/></a:graphicData></a:graphic></xdr:graphicFrame>' % (number, name, x, y, w, h, DGM, DGM, *ids))


def fixture():
    parts, pages = Diagrams(), []

    def page(name, box, *more, **looks):
        pages.append(shapes.Page(name, shapes.ONE))
        pages[-1].absolute(box, parts.frame(pages[-1], *more[:1], box, *more[1:], **looks))

    page("Row", (24, 36, 360, 120), "Steps", "row", row(), [(0, "Plan"), (0, "Build with care"), (0, "Check")],
         background=shapes.rgb("FFF0C0"), outline='<a:ln w="38100">%s</a:ln>' % shapes.rgb("C00000"))
    page("Tree", (24, 36, 360, 200), "People", "tree", tree(), [(0, "Head"), (1, "North"), (1, "South"), (1, "West")])
    page("Turned", (24, 36, 300, 140), "Tags", "turned", turned(), [(0, "Up"), (0, "And"), (0, "Away")])
    group, box = shapes.Page("Group", shapes.ONE), (24, 36, 240, 120)
    inner = parts.frame(group, "Inner", (0, 0, 320, 120), "row", row(), [(0, "One"), (0, "Two")])
    beside = group.shape("Beside", (340, 30, 60, 60), fill=shapes.rgb("5A8C28"))
    group.absolute(box, group.group("Pair", box, (0, 0, 400, 120), [inner, beside]))
    pages.append(group)
    page("Pictures", (24, 36, 360, 120), "Photos", "pictures", pictures(), [(0, " "), (0, " ")])
    return pages, parts.parts


def author(directory):
    pages, parts = fixture()
    shapes.write(os.path.join(directory, "in", "smartart.xlsx"), pages, parts=parts)
    with open(os.path.join(directory, "in", "photo.png"), "wb") as photo:
        photo.write(shapes.png(40, 32, lambda x, y: shapes.QUARTERS[(x >= 20) + 2 * (y >= 16)] if (x // 4 + y // 4) % 2 else (255, 255, 255)))


# ------------------------------------------------------------------------------------------------------------- through Excel

BEGIN = r"""
$ErrorActionPreference = 'Stop'
. (Join-Path $env:PROBE_TOOLS 'excel.ps1')
$folder = $env:PROBE_DIR
$excel = Start-Excel
$excel.App.MapPaperSize = $false
"Excel $($excel.App.Version).$($excel.App.Build)"
try {
    Set-Limit $excel 6
"""
END = r"""
    Set-Limit $excel 0
}
finally { Stop-Excel $excel }
"""
SAVE = BEGIN + r"""
    $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', (Join-Path $folder 'in/smartart.xlsx'), 0, $false, $null, $null, $null,
        $true, $null, $null, $null, $false, $null, $false, $null, 0)
    $photos = $book.Worksheets.Item('Pictures').Shapes.Item(1).SmartArt
    $photos.AllNodes.Item(1).Shapes.Item(1).Fill.UserPicture((Join-Path $folder 'in/photo.png'))
    foreach ($sheet in $book.Worksheets) { foreach ($shape in $sheet.Shapes) { if ($shape.Type -eq 24) { "$($sheet.Name): $($shape.SmartArt.Layout.Name)" } } }
    $book.SaveAs((Join-Path $folder 'saved.xlsx'), 51)
    $book.ExportAsFixedFormat(0, (Join-Path $folder 'out/smartart.pdf'))
    $book.Close($false)
""" + END
LAYOUTS = BEGIN + r"""
    $all = $excel.App.SmartArtLayouts
    $book = $excel.App.Workbooks.Add(-4167)
    $words = 'Plan the work', 'Do it with care', 'Look at it twice', 'Hand it over', 'Done', 'More', 'And more'
    $names = @()
    $clock = [Diagnostics.Stopwatch]::StartNew()
    for ($at = [int]$env:PROBE_FROM; $at -le $all.Count -and $clock.Elapsed.TotalSeconds -lt 40; $at++) {
        $sheet = if ($names.Count) { $book.Worksheets.Add([Type]::Missing, $book.Worksheets.Item($book.Worksheets.Count)) } else { $book.Worksheets.Item(1) }
        $shape = $sheet.Shapes.AddSmartArt($all.Item($at), 10, 10, 240, 180)
        $k = 0
        foreach ($node in @($shape.SmartArt.AllNodes)) { if ($k -lt 7) { $node.TextFrame2.TextRange.Text = $words[$k]; $k++ } }
        $names += $all.Item($at).Id.Split('/')[-1]
    }
    $book.SaveAs((Join-Path $folder "layouts$($env:PROBE_FROM).xlsx"), 51)
    $book.ExportAsFixedFormat(0, (Join-Path $folder "out/layouts$($env:PROBE_FROM).pdf"))
    $book.Close($false)
    Set-Content (Join-Path $folder "layouts$($env:PROBE_FROM).txt") $names
""" + END


def excel(script, directory, start=1):
    os.makedirs(os.path.join(directory, "out"), exist_ok=True)
    environment = dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_FROM=str(start), PROBE_TOOLS=os.path.join(HERE, "..", "real-workbooks", "lib"))
    subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", script], env=environment, check=True,
                   stdout=sys.stdout, stderr=sys.stderr, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))


def clean(source, target):
    """A workbook Excel saved, without the names and the folder it writes into one, with fixed dates, and with the
    workbook's relationships in the order of their numbers, which is the order of its sheets."""
    replace = [(r'<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ""),
               (r"(<(dc:creator|cp:lastModifiedBy)>)[^<]*", r"\1Rendlio"), (r"(<(Company|Manager)>)[^<]*", r"\1"),
               (r"(<dcterms:(created|modified)[^>]*>)[^<]*", r"\g<1>2026-12-31T00:00:00Z")]
    with zipfile.ZipFile(source) as book, zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as out:
        for name in ["[Content_Types].xml"] + sorted(n for n in book.namelist() if n != "[Content_Types].xml"):
            part = book.read(name)
            if name.endswith((".xml", ".rels")):
                text = part.decode("utf-8")
                for old, new in replace:
                    text = re.sub(old, new, text, flags=re.S)
                if name == "xl/_rels/workbook.xml.rels":
                    each = re.findall(r"<Relationship .*?/>", text)
                    text = text.replace("".join(each), "".join(sorted(each, key=lambda one: int(re.search(r'Id="rId(\d+)"', one).group(1)))))
                part = text.encode("utf-8")
            info = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            out.writestr(info, part)


def save(directory):
    excel(SAVE, directory)
    clean(os.path.join(directory, "saved.xlsx"), os.path.join(directory, "smartart.xlsx"))


def layouts(directory):
    start = 1
    while True:
        excel(LAYOUTS, directory, start)
        with open(os.path.join(directory, "layouts%d.txt" % start)) as names:
            count = len(names.read().split())
        if count < 2:
            return
        start += count


def middle(directory):
    """For each layout: what is free before its shapes and what is behind them, added up over each axis, in frames."""
    apart = total = 0
    for name in sorted(n for n in os.listdir(directory) if re.fullmatch(r"layouts\d+\.xlsx", n)):
        with zipfile.ZipFile(os.path.join(directory, name)) as book, open(os.path.join(directory, name[:-4] + "txt")) as names:
            for at, layout_name in enumerate(names.read().split(), 1):
                sheet = book.read("xl/worksheets/_rels/sheet%d.xml.rels" % at).decode()
                relations = book.read("xl/drawings/_rels/%s.rels" % re.search(r"drawings/(drawing\d+\.xml)", sheet).group(1)).decode()
                drawing = book.read("xl/diagrams/" + re.search(r"diagrams/(drawing\d+\.xml)", relations).group(1)).decode()
                left, top, right, bottom = [], [], [], []
                for turn, x, y, w, h in re.findall(
                        r'<a:xfrm([^>]*)><a:off x="(-?\d+)" y="(-?\d+)"/><a:ext cx="(\d+)" cy="(\d+)"/></a:xfrm><a:(?:prst|cust)Geom', drawing):
                    x, y, w, h = (int(v) / shapes.EMU for v in (x, y, w, h))
                    angle = math.radians(int((re.search(r'rot="(-?\d+)"', turn) or [0, 0])[1]) / 60000)
                    across = abs(w * math.cos(angle)) + abs(h * math.sin(angle))
                    down = abs(w * math.sin(angle)) + abs(h * math.cos(angle))
                    left.append(x + (w - across) / 2), right.append(x + (w + across) / 2)
                    top.append(y + (h - down) / 2), bottom.append(y + (h + down) / 2)
                sums = (min(left) + max(right)) / 240, (min(top) + max(bottom)) / 180
                total += 1
                if max(abs(v - 1) for v in sums) > 0.01:
                    apart += 1
                    print("%-36s %.3f %.3f" % (layout_name, *sums))
    print("%d layouts, %d of them not in the middle" % (total, apart))


if __name__ == "__main__":
    verbs = dict(author=author, save=save, layouts=layouts, middle=middle)
    if len(sys.argv) != 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](sys.argv[2]))
