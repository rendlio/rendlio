"""FS-03 section 4.2: where Excel's automatic print range begins.

    python fs03-range-start.py author <dir>    # one workbook per case
    python fs03-range-start.py export <dir>    # Excel's own PDF of each that has none, through a hidden Excel of its own
    python fs03-range-start.py read <dir>      # pages, scale, and where the first word, line and picture stand

No sheet states a print area (but the two "area" cases) and none has a value in A1, unless the case says so. Every sheet prints its
gridlines, so the printed range is what the lines enclose. Letter paper, all margins one inch: the paper's
corner is (0, 0), and the block's own corner is (72, 72) but for the 0.48 pt Excel sets the cells in.

Needs openpyxl and Pillow to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import io
import os
import subprocess
import sys
import zipfile

COLUMN, ROW = 52.08, 14.52  # a default column and row of Calibri 11 on paper, in points


def value(sheet, cell="D4", text="x"):
    sheet[cell] = text


def bold(sheet, cell):
    from openpyxl.styles import Font
    sheet[cell].font = Font(name="Calibri", size=11, bold=True)


def hide(sheet, rows=(), columns=()):
    for row in rows:
        sheet.row_dimensions[row].hidden = True
    for column in columns:
        sheet.column_dimensions[column].hidden = True


def picture(sheet, anchor):
    from openpyxl.drawing.image import Image
    from PIL import Image as Pixels
    data = io.BytesIO()
    Pixels.new("RGB", (96, 48), (0, 90, 200)).save(data, "PNG")
    image = Image(data)
    image.width, image.height, image.anchor = 96, 48, anchor
    sheet.add_image(image)


def fit(sheet):
    sheet.sheet_properties.pageSetUpPr.fitToPage = True
    sheet.page_setup.fitToWidth = sheet.page_setup.fitToHeight = 1


def centre(sheet):
    sheet.print_options.horizontalCentered = sheet.print_options.verticalCentered = True


def merge(sheet, hidden, zero_height=False):
    """A value in C5 of the merged C5:C9; the other four rows are in the file only where they are hidden."""
    value(sheet, "C5")
    sheet.merge_cells("C5:C9")
    hide(sheet, rows=hidden)
    sheet.sheet_format.zeroHeight = zero_height or None


def area(sheet, reference):
    from openpyxl.workbook.defined_name import DefinedName
    name = "_xlnm.Print_Area"
    sheet.defined_names[name] = DefinedName(name, attr_text="%s!%s" % (sheet.title, reference))


def block(sheet, first_row, first_column):
    for row in range(first_row, 81):
        for column in range(first_column, 13):
            sheet.cell(row, column, row)


CASES = {
    "value-a1": lambda s: value(s, "A1"),
    "value-d4": value,
    "hidden-row-below-empty": lambda s: (value(s, "C5"), hide(s, rows=[5])),
    "hidden-row-below-stated": lambda s: (value(s, "C5"), hide(s, rows=[5]),
                                          [setattr(s.row_dimensions[r], "height", 20) for r in range(1, 5)]),
    "hidden-row-between": lambda s: (value(s, "C5"), value(s, "C2"), hide(s, rows=[2, 5])),
    "hidden-all-rows": lambda s: (value(s, "C5"), hide(s, rows=range(1, 6))),
    "hidden-column-right-of-empty": lambda s: (value(s, "E2"), hide(s, columns=["E"])),
    "hidden-column-visible-row": lambda s: (value(s, "C5"), hide(s, columns=["C"])),
    "hidden-row-last": lambda s: (value(s, "A1"), value(s, "C60"), hide(s, rows=[60])),
    "hidden-column-last": lambda s: (value(s, "A1"), value(s, "M3"), hide(s, columns=["M"])),
    "hidden-row-first": lambda s: (value(s, "A1"), value(s, "C5"), hide(s, rows=[1])),
    "hidden-merge-anchor": lambda s: merge(s, [5]),
    "hidden-merge-whole": lambda s: merge(s, range(5, 10)),
    "hidden-merge-zero-height": lambda s: merge(s, [5], zero_height=True),
    "zero-column-width": lambda s: value(s, "E2"),
    "zero-column-rounded": lambda s: (value(s, "E2"), setattr(s.column_dimensions["E"], "width", 0.03)),
    "zero-row-height": lambda s: value(s, "C5"),
    "area-whole-columns": lambda s: (value(s), area(s, "$A:$E")),
    "area-whole-rows": lambda s: (value(s), area(s, "$2:$6")),
    "area-past-content": lambda s: (value(s), area(s, "$J:$K")),
    "area-before-content": lambda s: (value(s), area(s, "$A:$B")),
    "area-longer-beside": lambda s: (value(s, "A5"), value(s, "D40"), area(s, "$A:$B")),
    "area-rows-past-content": lambda s: (value(s), area(s, "$9:$12")),
    "area-merge-below": lambda s: (value(s), value(s, "A10"), s.merge_cells("A10:B12"), area(s, "$A:$E")),
    "area-merge-from-beside": lambda s: (value(s), value(s, "D10"), s.merge_cells("D10:F12"), area(s, "$F:$G")),
    "area-picture-below": lambda s: (value(s), picture(s, "B20"), area(s, "$A:$E")),
    "area-picture-beside": lambda s: (value(s), picture(s, "H20"), area(s, "$A:$E")),
    "area-empty-sheet": lambda s: area(s, "$A:$A"),
    "area-hidden-last": lambda s: (value(s), value(s, "B60"), hide(s, rows=[60]), area(s, "$A:$E")),
    "area-styled-last": lambda s: (value(s), bold(s, "B60"), area(s, "$A:$E")),
    "text-past-last": lambda s: value(s, "A1", "0123456789" * 3),
    "text-past-paper": lambda s: value(s, "A1", "0123456789" * 12),
    "fit-from-a1": lambda s: (block(s, 1, 1), fit(s)),
    "fit-from-e41": lambda s: (block(s, 41, 5), fit(s)),
    "centre-d4": lambda s: (value(s), centre(s)),
    "right-to-left-d4": lambda s: (value(s), setattr(s.sheet_view, "rightToLeft", True)),
    "right-to-left-a1": lambda s: (value(s, "A1"), value(s), setattr(s.sheet_view, "rightToLeft", True)),
    "picture-d4": lambda s: picture(s, "D4"),
    "picture-m60": lambda s: picture(s, "M60"),
    "picture-m60-fit": lambda s: (picture(s, "M60"), fit(s)),
    "picture-hidden-rows": lambda s: (picture(s, "D4"), hide(s, rows=range(4, 9))),
}


# A size of nothing in a row or column that is not hidden, which openpyxl does not write.
ZERO = {"zero-column-width": ('<sheetData>', '<cols><col min="5" max="5" width="0" customWidth="1"/></cols><sheetData>'),
        "zero-row-height": ('<row r="5"', '<row r="5" ht="0" customHeight="1"')}


def patch(path, old, new):
    with zipfile.ZipFile(path) as package:
        parts = {name: package.read(name) for name in package.namelist()}
    sheet = parts["xl/worksheets/sheet1.xml"].decode()
    assert sheet.count(old) == 1, path
    parts["xl/worksheets/sheet1.xml"] = sheet.replace(old, new).encode()
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as package:
        for name, data in parts.items():
            package.writestr(name, data)


def author(directory):
    from openpyxl import Workbook
    from openpyxl.worksheet.properties import PageSetupProperties
    os.makedirs(directory, exist_ok=True)
    for name, build in CASES.items():
        book = Workbook()
        sheet = book.active
        sheet.sheet_properties.pageSetUpPr = PageSetupProperties()
        sheet.print_options.gridLines = True
        sheet.page_setup.paperSize = 1
        for side in ("left", "right", "top", "bottom"):
            setattr(sheet.page_margins, side, 1)
        build(sheet)
        path = os.path.join(directory, name + ".xlsx")
        book.save(path)
        if name in ZERO:
            patch(path, *ZERO[name])


EXPORT = r"""
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Fs03 -Name Win -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Fs03.Win]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
$map = $null
try {
    $excel.Visible = $false; $excel.DisplayAlerts = $false; $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $map = $excel.MapPaperSize; $excel.MapPaperSize = $false
    "Excel $($excel.Version).$($excel.Build), pid $own"
    foreach ($name in $env:PROBE_CASES -split ' ') {
        $file = Get-Item -LiteralPath (Join-Path $env:PROBE_DIR "$name.xlsx")
        $book = $excel.Workbooks.Open($file.FullName, 0, $true)
        $pdf = [IO.Path]::ChangeExtension($file.FullName, '.pdf')
        try { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false) } catch { "$($file.Name): $_" }
        "$($file.BaseName) $($book.Worksheets.Item(1).PageSetup.Pages.Count)"
        $book.Close($false)
    }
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
    # Excel is ended by its own number: one that somebody else has open is never touched. A new one for every
    # eight workbooks, because one that has lived for a minute may show a window.
    names = [name for name in CASES if not os.path.exists(os.path.join(directory, name + ".pdf"))]
    for first in range(0, len(names), 8):
        environment = dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_CASES=" ".join(names[first:first + 8]))
        code = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT], env=environment,
                              creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).returncode
        if code:
            return code
    return 0


def read(directory):
    import pymupdf
    for name in CASES:
        path = os.path.join(directory, name + ".pdf")
        if not os.path.exists(path):
            print("%-30s no document" % name)
            continue
        try:
            document = pymupdf.open(path)
            count = document.page_count
        except pymupdf.EmptyFileError:
            count = 0
        if not count:
            print("%-30s 0 pages" % name)
            continue
        page = document[0]
        spans = [s for b in page.get_text("dict")["blocks"] for l in b.get("lines", ()) for s in l["spans"]]
        lines = [i[1] for d in page.get_drawings() if "f" in d["type"] for i in d["items"] if i[0] == "re"]
        across = sorted({round(r.x0, 2) for r in lines if r.width <= 0.2 < r.height})
        down = sorted({round(r.y0, 2) for r in lines if r.height <= 0.2 < r.width})
        text = "size %.2f first (%.2f, %.2f)" % (spans[0]["size"], *spans[0]["origin"]) if spans else "no text"
        images = [tuple(round(v, 2) for v in i["bbox"]) for i in page.get_image_info()]
        print("%-30s %d pages, %s, %d columns from %s to %s, %d rows from %s to %s%s" % (
            name, count, text, max(0, len(across) - 1), across[:1], across[-1:], max(0, len(down) - 1), down[:1],
            down[-1:], ", picture " + str(images) if images else ""))


if __name__ == "__main__":
    verbs = {"author": author, "export": export, "read": read}
    if len(sys.argv) != 3 or sys.argv[1] not in verbs:
        sys.exit(__doc__)
    sys.exit(verbs[sys.argv[1]](sys.argv[2]))
