"""FS-01 section 6.5, OPEN-2: the dotted and hatched fills, counted out of Excel's own PDF.

    python fs01-pattern-fills.py author <dir>    # one workbook: every fill of a cell, every hatch of a shape
    python fs01-pattern-fills.py export <dir>    # Excel's own PDF of it, through a hidden Excel of its own
    python fs01-pattern-fills.py read <dir>      # every tile: its dots, its share of colour, its size and place

Excel writes a fill that is neither empty nor solid as a small picture and repeats it, so the share is counted and
not estimated. Four sheets, a page each: the cells, the same cells at half size, the same fills given by conditional
formatting, and the shapes of FS-19 section 4.1.

Needs openpyxl to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import os
import re
import subprocess
import sys
import zipfile

# In the order of the table in FS-01 section 6.5, without `none` and `solid`.
CELLS = ("gray0625 gray125 lightGray mediumGray darkGray lightHorizontal lightVertical lightDown lightUp lightGrid "
         "lightTrellis darkHorizontal darkVertical darkDown darkUp darkGrid darkTrellis").split()

# ST_PresetPatternVal, in the order of the schema.
SHAPES = ("pct5 pct10 pct20 pct25 pct30 pct40 pct50 pct60 pct70 pct75 pct80 pct90 horz vert ltHorz ltVert dkHorz dkVert "
          "narHorz narVert dashHorz dashVert cross dnDiag upDiag ltDnDiag ltUpDiag dkDnDiag dkUpDiag wdDnDiag wdUpDiag "
          "dashDnDiag dashUpDiag diagCross smCheck lgCheck smGrid lgGrid dotGrid smConfetti lgConfetti horzBrick "
          "diagBrick solidDmnd openDmnd dotDmnd plaid sphere weave divot shingle wave trellis zigZag").split()

SHEETS = ("Cells", "Half", "Conditional", "Shapes")
FRONT, BACK = "FF8000", "0040FF"  # the pair of spec/fixtures/STY/pattern-fills-all

DRAWING = "http://schemas.openxmlformats.org/drawingml/2006/"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/relationships"


def shapes():
    """One rectangle of an inch by half an inch for every hatch, five in a row."""
    frames = []
    for at, preset in enumerate(SHAPES):
        x, y = 914400 * (at % 5) * 11 // 10, 457200 * (at // 5) * 13 // 10
        frames.append(
            '<xdr:absoluteAnchor><xdr:pos x="%d" y="%d"/><xdr:ext cx="914400" cy="457200"/><xdr:sp macro="" textlink="">'
            '<xdr:nvSpPr><xdr:cNvPr id="%d" name="%s"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="%d" y="%d"/>'
            '<a:ext cx="914400" cy="457200"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:pattFill prst="%s">'
            '<a:fgClr><a:srgbClr val="%s"/></a:fgClr><a:bgClr><a:srgbClr val="%s"/></a:bgClr></a:pattFill><a:ln><a:noFill/>'
            '</a:ln></xdr:spPr></xdr:sp><xdr:clientData/></xdr:absoluteAnchor>'
            % (x, y, at + 2, preset, x, y, preset, FRONT, BACK))
    return ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<xdr:wsDr xmlns:xdr="%sspreadsheetDrawing" '
            'xmlns:a="%smain">%s</xdr:wsDr>' % (DRAWING, DRAWING, "".join(frames)))


def author(directory):
    from openpyxl import Workbook
    from openpyxl.formatting.rule import Rule
    from openpyxl.styles import Color, PatternFill
    from openpyxl.styles.differential import DifferentialStyle
    os.makedirs(directory, exist_ok=True)
    book = Workbook()
    book.properties.creator = "Rendlio"
    for name in SHEETS:
        sheet = book.create_sheet(name)
        sheet.page_setup.paperSize = 1
        for side in ("left", "right", "top", "bottom"):
            setattr(sheet.page_margins, side, 1)
        if name == "Shapes":
            sheet["A1"] = "x"
            continue
        sheet.column_dimensions["A"].width = 18
        for row, kind in enumerate(CELLS, 1):
            sheet.cell(row, 1, kind)
            fill = PatternFill(kind, Color(rgb="FF" + FRONT), Color(rgb="FF" + BACK))
            if name == "Conditional":
                # A rule that always holds, in a cell with something in it: Excel prints up to the last of those.
                sheet.cell(row, 3, "x")
                rule = Rule(type="cellIs", operator="equal", dxf=DifferentialStyle(fill=fill), formula=['"x"'])
                sheet.conditional_formatting.add("C%d" % row, rule)
                continue
            # One cell alone, two beside each other, and one cell black on white.
            for column in (3, 5, 6):
                sheet.cell(row, column).fill = fill
            sheet.cell(row, 8).fill = PatternFill(kind, Color(rgb="FF000000"), Color(rgb="FFFFFFFF"))
    book["Half"].page_setup.scale = 50
    del book["Sheet"]
    plain, path = os.path.join(directory, "plain.xlsx"), os.path.join(directory, "patterns.xlsx")
    book.save(plain)

    # openpyxl writes no shapes.
    part = "xl/worksheets/sheet%d.xml" % len(SHEETS)
    with zipfile.ZipFile(plain) as old, zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as new:
        for name in old.namelist():
            data = old.read(name)
            if name == part:
                data = data.replace(b"</worksheet>", ('<drawing xmlns:r="%s" r:id="rId1"/></worksheet>' % OFFICE).encode())
            if name == "[Content_Types].xml":
                data = data.replace(b"</Types>", b'<Override PartName="/xl/drawings/drawing1.xml" ContentType='
                                    b'"application/vnd.openxmlformats-officedocument.drawing+xml"/></Types>')
            new.writestr(name, data)
        new.writestr("xl/worksheets/_rels/sheet%d.xml.rels" % len(SHEETS),
                     '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<Relationships xmlns="%s"><Relationship '
                     'Id="rId1" Type="%s/drawing" Target="../drawings/drawing1.xml"/></Relationships>' % (PACKAGE, OFFICE))
        new.writestr("xl/drawings/drawing1.xml", shapes())
    os.remove(plain)


EXPORT = r"""
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Fs01 -Name Win -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Fs01.Win]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
$map = $null
try {
    $excel.Visible = $false; $excel.DisplayAlerts = $false; $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $map = $excel.MapPaperSize; $excel.MapPaperSize = $false
    "Excel $($excel.Version).$($excel.Build), pid $own"
    $book = $excel.Workbooks.Open($env:PROBE_BOOK, 0, $true)
    $book.ExportAsFixedFormat(0, [IO.Path]::ChangeExtension($env:PROBE_BOOK, '.pdf'), 0, $true, $false)
    foreach ($sheet in $book.Worksheets) { "$($sheet.Name): $($sheet.PageSetup.Pages.Count) page" }
    $book.Close($false)
}
finally {
    if ($null -ne $map) { $excel.MapPaperSize = $map }
    $excel.Quit()
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    $p = Get-Process -Id $own -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq 'EXCEL' -and -not $p.WaitForExit(5000)) { Stop-Process -Id $own -Force }
}
"""


def export(directory):
    environment = dict(os.environ, PROBE_BOOK=os.path.abspath(os.path.join(directory, "patterns.xlsx")))
    return subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT], env=environment,
                          stdout=sys.stdout, stderr=sys.stderr, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).returncode


def tiles(document, page):
    """Every tiled area of a page: where it stands, where the tiles begin, how far one is from the next, the tile."""
    names = dict(re.findall(r"/(P\d+) (\d+) 0 R", document.xref_object(page.xref)))
    content = page.read_contents().decode("latin-1")
    for name, left, bottom in re.findall(r"/Pattern cs /(P\d+) scn\s+([-\d.]+) ([-\d.]+) ", content):
        pattern = document.xref_object(int(names[name]))
        matrix, across, down = ([float(n) for n in re.search(r"/%s\s*\[?([-\d.\s]+)" % key, pattern)[1].split()]
                                for key in ("Matrix", "XStep", "YStep"))
        image = int(re.search(r"/Image\d+ (\d+) 0 R", pattern)[1])
        size, high = (int(re.search(r"/%s (\d+)" % key, document.xref_object(image))[1]) for key in ("Width", "Height"))
        data = document.xref_stream(image)
        assert size == high and across == down and matrix[0] == matrix[3] and len(data) == 3 * size * size
        # The first row of a picture is its top one.
        yield (float(left), float(bottom)), tuple(matrix[4:]), across[0] * matrix[0], [
            [tuple(data[3 * (size * y + x):][:3]) for x in range(size)] for y in range(size)]


def share(colour, front, back):
    """How much of the foreground is in a colour: none or all, or a part where Excel has smoothed an edge."""
    at = max(range(3), key=lambda channel: abs(front[channel] - back[channel]))
    return (colour[at] - back[at]) / (front[at] - back[at])


def read(directory):
    import pymupdf
    document = pymupdf.open(os.path.join(directory, "patterns.pdf"))
    assert document.page_count == len(SHEETS)
    colours, blank = [tuple(bytes.fromhex(c)) for c in (FRONT, BACK)], [(0, 0, 0), (255, 255, 255)]
    known = {}
    for sheet, page in zip(SHEETS, document):
        areas = list(tiles(document, page))
        rows = sorted({bottom for (_, bottom), *_ in areas}, reverse=True)
        print("%s: %d tiled areas" % (sheet, len(areas)))
        for (_, bottom), place, step, tile in areas:
            used = {colour for row in tile for colour in row}
            dots = [[share(colour, *(blank if used == set(blank) else colours)) for colour in row] for row in tile]
            count = sum(map(sum, dots)) * 64 / len(dots) ** 2
            where = "every %.2f pt from (%.2f, %.2f)" % (step, *place)
            if sheet == "Shapes":
                # Here the tiles begin at the shape's own corner, which says which shape it is.
                kind = SHAPES[5 * round((720 - place[1]) / 46.8) + round((place[0] - 72) / 79.2)]
                print("  %-15s %5.2f/64  %d x %d dots %s" % (kind, count, len(dots), len(dots), where))
                continue
            kind = CELLS[rows.index(bottom)]
            hexadecimal = "".join("%02X" % sum(int(dot) << 7 - x for x, dot in enumerate(row)) for row in dots)
            assert len(rows) == len(CELLS) and all(dot in (0, 1) for row in dots for dot in row), kind
            assert known.setdefault((sheet, kind), hexadecimal) == known["Cells", kind] == hexadecimal, kind
            if used != set(blank) or sheet == "Cells":
                print("  %-15s %5d/64  %s  %s" % (kind, count, hexadecimal, where))


if __name__ == "__main__":
    verbs = {"author": author, "export": export, "read": read}
    if len(sys.argv) != 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](sys.argv[2]))
