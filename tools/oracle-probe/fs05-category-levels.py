"""FS-05 section 5.3: names in several levels along a chart's axis, on Excel's page.

    python fs05-category-levels.py author <dir>              # Excel makes the charts, one to a sheet
    python fs05-category-levels.py ask <dir>                 # Excel's PDF of them
    python fs05-category-levels.py fixture <dir> <fixtures>  # the workbook with Excel's answers, CHT/category-levels

`author` and `ask` take no turn at the computer's Excel by themselves. PyMuPDF to read. Dev-time tooling: no gate depends
on it.
"""

import importlib.util
import json
import os
import re
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
loaded = importlib.util.spec_from_file_location("fs01_pivot_paint", os.path.join(HERE, "fs01-pivot-paint.py"))
pivots = importlib.util.module_from_spec(loaded)
loaded.loader.exec_module(pivots)

NAME = "levels"
FIXTURE = "CHT/category-levels"
COLUMNS, BARS, LINE, PIE = 51, 57, 4, 5
MONTHS = "Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec".split()
PLACES = ["Kiln Lane", "Hollow Spring", "Upper Lock", "Abbey Mill", "Dyke Road North", "Quarry"]
LONG = "desalination of the works in the country by the sea and the islands"
MANY = " ".join("sun sea ice ore oak elm fir ash yew ivy hop rye oat pea fig nut bay cod eel ray".split() * 3)


def months(levels, n=12):
    """Months, quarters, halves and years, the outermost first."""
    return [["%d" % (2025 + i // 12) if i % 12 == 0 else None, "Half %d" % (i % 12 // 6 + 1) if i % 6 == 0 else None,
             "Qtr%d" % (i % 12 // 3 + 1) if i % 3 == 0 else None, MONTHS[i % 12]][-levels:] for i in range(n)]


def groups(*outer):
    """Places under the names of regions, each over as many of them as it says."""
    return [[name if i == 0 else None] for name, n in outer for i in range(n)]


def over(outer, inner):
    return [row + [name] for row, name in zip(outer, inner)]


def first(name, n=12):
    """One name round the first category, another round the others."""
    return [[name if i == 0 else "x" if i == 1 else None, chr(ord("a") + i)] for i in range(n)]


REGIONS = over(groups(("North", 2), ("East", 1), ("South and West", 3)), PLACES)
WORDS = "Kilnlane Hollowspring Upperlock Abbeymill Dykeroad Quarryside".split()
WIDE = over(groups(("Northern region with the islands", 2), ("East", 1), ("Southern and western districts of the country", 3)), "abcdef")

# name, kind, width, height, the categories, what is set, series
CASES = [
    ("Two", COLUMNS, 360, 216, months(2), "", 1),
    ("Three", COLUMNS, 360, 216, months(3), "", 1),
    ("Four", COLUMNS, 360, 216, months(4), "", 1),
    ("OnEnd", COLUMNS, 360, 216, months(4, 24), "", 1),
    ("Regions", COLUMNS, 260, 216, REGIONS, "", 1),
    ("Wrapped", COLUMNS, 200, 216, WIDE, "", 1),
    ("WideWord", COLUMNS, 200, 300, first(LONG), "", 1),
    ("WideWordSkip", COLUMNS, 200, 300, first(LONG), "$k.Axes(1).TickLabelSpacing=2", 1),
    ("TooManyLines", COLUMNS, 200, 120, first(MANY), "$k.Axes(1).TickLabelSpacing=1", 1),
    ("ManyLines", COLUMNS, 360, 110, [["one or two of the men who saw it at sea and on land in May and in June, all of them before noon", "a"], ["x", "b"], ["y", "c"], ["z", "d"]], "", 1),
    ("HiddenLong", COLUMNS, 260, 216, [["North", "a"], [None, "b"], ["East", "c"], ["The south and the west", "d"], ["Isles", "e"], [None, "f"]],
     "$k.Axes(1).TickLabelSpacing=2", 1),
    ("Aslant", COLUMNS, 360, 216, over(groups(("North", 6), ("South", 6)), WORDS * 2), "", 1),
    ("Low", COLUMNS, 360, 60, months(3), "", 1),
    ("NoFirst", COLUMNS, 360, 216, [[None, "a"], [None, "b"], ["East", "c"], [None, "d"], ["South", "e"], [None, "f"]], "", 1),
    ("NoInner", COLUMNS, 360, 216, [["North", "a"], [None, None], ["East", None], ["South", None], [None, None]], "", 1),
    ("NoMiddle", COLUMNS, 360, 216, [[row[0], None, row[2]] for row in months(3)], "", 1),
    ("OneEach", COLUMNS, 360, 216, [["North", "a"], ["East", "b"], ["South", "c"], ["West", "d"]], "", 1),
    ("NewOuter", COLUMNS, 360, 216, [["2025", "Qtr4", "Nov"], [None, None, "Dec"], ["2026", None, "Jan"], [None, None, "Feb"], [None, "Qtr2", "Apr"]], "", 1),
    ("Line", LINE, 360, 216, months(3), "$k.Axes(1).AxisBetweenCategories=$false", 1),
    ("Second", COLUMNS, 360, 216, months(3), "$k.SeriesCollection(2).AxisGroup=2;$k.HasAxis(1,2)=$true", 2),
    ("Marks", COLUMNS, 360, 216, months(3), "$k.Axes(1).MajorTickMark=4;$k.Axes(1).TickMarkSpacing=2", 1),
    ("Skip", COLUMNS, 360, 216, months(3), "$k.Axes(1).TickLabelSpacing=2", 1),
    ("NoLine", COLUMNS, 360, 216, months(3), "$k.Axes(1).Format.Line.Visible=0", 1),
    ("High", COLUMNS, 260, 216, REGIONS, "$k.Axes(1).TickLabelPosition=-4127", 1),
    ("Reversed", COLUMNS, 360, 216, months(3), "$k.Axes(1).ReversePlotOrder=$true", 1),
    ("Titled", COLUMNS, 360, 216, months(3), "$k.Axes(1).HasTitle=$true;$k.Axes(1).AxisTitle.Text='Period'", 1),
    ("Offset", COLUMNS, 360, 216, months(3), "$k.Axes(1).TickLabels.Offset=300", 1),
    ("OffsetOne", COLUMNS, 360, 216, months(1), "$k.Axes(1).TickLabels.Offset=0", 1),
    ("NoLevels", COLUMNS, 360, 216, months(3), "$k.Axes(1).TickLabels.MultiLevel=$false", 1),
    ("Lying", BARS, 360, 216, months(3), "", 1),
    ("LyingFour", BARS, 360, 216, months(4), "", 1),
    ("LyingWrapped", BARS, 360, 216, WIDE, "", 1),
    ("LyingLow", BARS, 360, 130, WIDE, "", 1),
    ("LyingTooMany", BARS, 200, 200, first(MANY), "$k.Axes(1).TickLabelSpacing=1", 1),
    ("LyingHigh", BARS, 360, 216, REGIONS, "$k.Axes(1).TickLabelPosition=-4127", 1),
    ("LyingSkip", BARS, 360, 216, months(3), "$k.Axes(1).TickLabelSpacing=2", 1),
    ("LyingEnds", BARS, 200, 400, [["the men who saw it at sea and on land in the month of May and the women too, one or two of them, and all of the old and the young ones, three or four of these"], ["b"], ["c"], ["d"]], "", 1),
    ("LyingOffset", BARS, 360, 216, months(3), "$k.Axes(1).TickLabels.Offset=300", 1),
    ("Pie", PIE, 360, 216, months(3)[:5], "$k.HasLegend=$true", 1),
]

AUTHOR = r"""
$ErrorActionPreference = 'Stop'
. $env:PROBE_LIB
$plan = Get-Content -Raw -LiteralPath $env:PROBE_PLAN | ConvertFrom-Json
$excel = Start-Excel
try {
    Set-Limit $excel 8
    $excel.App.ScreenUpdating = $false
    $book = $excel.App.Workbooks.Add(-4167)
    $n = 0
    foreach ($case in $plan) {
        $n++
        $sheet = $n -eq 1 ? $book.Worksheets.Item(1) : $book.Worksheets.Add([Type]::Missing, $book.Worksheets.Item($book.Worksheets.Count))
        $sheet.Name = $case.name
        $rows = $case.names.Count; $levels = $case.names[0].Count
        $cells = [object[,]]::new($rows + 1, $levels + $case.series)
        for ($s = 0; $s -lt $case.series; $s++) { $cells[0, ($levels + $s)] = "Sum $($s + 1)" }
        for ($r = 0; $r -lt $rows; $r++) {
            for ($l = 0; $l -lt $levels; $l++) { $cells[($r + 1), $l] = $case.names[$r][$l] }
            for ($s = 0; $s -lt $case.series; $s++) { $cells[($r + 1), ($levels + $s)] = 3 + ($r + $s) * 7 % 5 + ($r * 3 + $s) % 4 }
        }
        $area = $sheet.Range($sheet.Cells.Item(1, 1), $sheet.Cells.Item($rows + 1, $levels + $case.series))
        $area.NumberFormat = '@'
        $sheet.Range($sheet.Cells.Item(2, $levels + 1), $sheet.Cells.Item($rows + 1, $levels + $case.series)).NumberFormat = 'General'
        $area.Value2 = $cells
        $k = $sheet.Shapes.AddChart2(-1, $case.kind, 10, $sheet.Cells.Item($rows + 3, 1).Top, $case.width, $case.height, $true).Chart
        while ($k.SeriesCollection().Count -gt 0) { [void] $k.SeriesCollection(1).Delete() }
        for ($s = 0; $s -lt $case.series; $s++) {
            $one = $k.SeriesCollection().NewSeries()
            $one.Name = "='$($case.name)'!" + $sheet.Cells.Item(1, $levels + $s + 1).Address()
            $one.Values = "='$($case.name)'!" + $sheet.Range($sheet.Cells.Item(2, $levels + $s + 1), $sheet.Cells.Item($rows + 1, $levels + $s + 1)).Address()
            $one.XValues = "='$($case.name)'!" + $sheet.Range($sheet.Cells.Item(2, 1), $sheet.Cells.Item($rows + 1, $levels)).Address()
        }
        $k.HasTitle = $false
        $k.HasLegend = $false
        if ($case.set) { & ([scriptblock]::Create("param(`$k) $($case.set)")) $k }
        $k.ChartArea.Font.Name = 'Arial'
        $k.ChartArea.Font.Size = 9
    }
    $book.SaveAs((Join-Path $env:PROBE_DIR 'levels.raw.xlsx'), 51)
    "$n charts"
    $book.Close($false)
}
catch { "$($case.name): $($_.Exception.Message) $($_.ScriptStackTrace)"; exit 1 }
finally { $one = $k = $area = $sheet = $book = $null; Stop-Excel $excel }
"""


def author(directory):
    os.makedirs(directory, exist_ok=True)
    plan = os.path.join(os.path.abspath(directory), "plan.json")
    with open(plan, "w", encoding="utf-8") as out:
        json.dump([dict(zip(("name", "kind", "width", "height", "names", "set", "series"), case)) for case in CASES], out)
    code = pivots.excel(AUTHOR, directory, PROBE_PLAN=plan)
    if code == 0:
        dress(os.path.join(directory, NAME + ".raw.xlsx"), os.path.join(directory, NAME + ".xlsx"))
    return code


def dress(raw, target):
    """Nobody's name, nobody's printer, and every sheet on a page of its own."""
    source = zipfile.ZipFile(raw)
    sheets = {"xl/worksheets/sheet%d.xml" % (n + 1) for n in range(len(CASES))}
    with zipfile.ZipFile(target, "w", zipfile.ZIP_STORED) as out:
        for part in source.namelist():
            data = source.read(part)
            if re.match(r"xl/printerSettings/|xl/charts/(style|colors)\d", part):
                continue
            if part.endswith((".xml", ".rels")):
                text = pivots.clean(part, data.decode("utf-8"))
                text = re.sub(r'<Relationship [^>]*?/(printerSettings|chartStyle|chartColorStyle)"[^>]*>', "", text)
                text = re.sub(r'<Override PartName="/xl/charts/(style|colors)\d+\.xml"[^>]*>', "", text)
                if part in sheets:
                    text = re.sub(r"<pageSetup[^>]*/>", "", text).replace("<drawing ", '<pageSetup paperSize="9"/><drawing ')
                data = text.encode("utf-8")
            out.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), data)


def answers(pdf, own):
    """Excel's page as excel.json, in points from the chart's corner: each text with where its letters begin and end, and the grey lines."""
    import pymupdf
    pages = []
    for page, case in zip(pymupdf.open(pdf), CASES, strict=True):
        drawn = page.get_drawings()
        chart = max((d["rect"] for d in drawn if d["fill"] == (1.0, 1.0, 1.0)), key=lambda box: box.width * box.height)
        level, upright, lines = [], [], []
        for t in page.get_texttrace():
            text = "".join(chr(c[0]) for c in t["chars"])
            (x, y), box = t["chars"][0][2], t["chars"][-1][3]
            if not text.strip() or not (chart.y0 - 2 < y < chart.y1 + 60 and abs(t["size"] - 9) < 0.3):
                continue
            x, y = x - chart.x0, y - chart.y0
            if abs(t["dir"][0] - 1) < 0.01:
                level.append([text.strip(), round(x, 1), round(box[2] - chart.x0, 1), round(y, 1)])
            else:
                upright.append([text.strip(), round(x, 1), round(y, 1), round(box[1] - chart.y0, 1)])
        for d in drawn:
            for item in d["items"] if d["color"] and max(d["color"]) - min(d["color"]) < 0.01 and 0.8 < d["color"][0] < 0.9 else ():
                if item[0] == "l":
                    (a, b) = sorted((item[1], item[2]), key=lambda p: (p.x, p.y))
                    edge = [round(v, 1) for v in (a.x - chart.x0, a.y - chart.y0, b.x - chart.x0, b.y - chart.y0)]
                    inside = 2 < (edge[0] + edge[2]) / 2 < chart.width - 2 and 2 < (edge[1] + edge[3]) / 2 < chart.height - 2
                    if inside and edge not in lines:
                        lines.append(edge)
        pages.append({"sheet": case[0], "level": level, "upright": upright, "lines": sorted(lines)})
    with open(os.path.join(own, "excel.json"), "w", encoding="utf-8", newline="\n") as out:
        out.write('{"build":"16.0.20625","pages":[\n%s\n]}\n' % ",\n".join(json.dumps(page, separators=(",", ":")) for page in pages))


def fixture(directory, target):
    own = os.path.join(target, FIXTURE)
    os.makedirs(own, exist_ok=True)
    with open(os.path.join(directory, NAME + ".xlsx"), "rb") as source, open(os.path.join(own, "input.xlsx"), "wb") as out:
        out.write(source.read())
    answers(os.path.join(directory, NAME + ".pdf"), own)


if __name__ == "__main__":
    what, where = (sys.argv + ["", ""])[1:3]
    if what == "author" and where:
        sys.exit(author(where))
    if what == "ask" and where:
        sys.exit(pivots.excel(pivots.ASK, where, PROBE_NAMES=NAME))
    if what == "fixture" and len(sys.argv) > 3:
        sys.exit(fixture(where, sys.argv[3]))
    sys.exit(__doc__)
