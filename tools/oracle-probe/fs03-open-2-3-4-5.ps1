<#
.SYNOPSIS
    FS-03 OPEN-2 / OPEN-3 / OPEN-4 / OPEN-5 — the four provisional layout constants, measured by
    exporting Excel's own print to PDF on the FS-13 §2.1 rig and reading the content stream.

.DESCRIPTION
    Four open rows, one method, which is why they are one driver: each names a fixture under
    `spec/fixtures/LAY/`, and each is settled by a reading taken off what desktop Excel PRINTS
    rather than off what this repository renders.

      OPEN-2  indent unit          LAY/indent-units     text x-offsets for indent 1..5
      OPEN-3  auto row height      LAY/row-auto-metrics  the `ht` Excel computes for 1..4 lines
      OPEN-4  shrink-to-fit        LAY/shrink-to-fit     the `Tf` size Excel renders a shrunk cell at
      OPEN-5  printed gridline     LAY/grid-color        the stroke/fill colour and width objects

    Verbs:

      rig       — the provenance every reading is labelled with: Excel build, display dpi, printer
                  and its device resolution, and the FS-13 §2.2 settings this driver pins. Needs
                  Excel. Run it first; a build that is not the pinned one is HRN003 and it says so.
      author    — writes the four probe workbooks into `oracle-output/`. These are NOT the committed
                  fixtures: they are the wider grids the OPEN rows' discovery tasks ask for (three
                  families x three sizes for the indent unit, four families x 1..4 lines for the row
                  height, a width sweep for shrink-to-fit) plus, on every sheet, a CONTROL whose
                  answer is known before the run. Authored BY Excel, so the stored geometry is
                  Excel's own.
      export    — exports the four probe workbooks and the four committed fixtures to PDF.
      measure   — reads the exported PDFs and prints the four tables the record is written from.
      heights   — OPEN-3's primary reading: the `ht` Excel STORED for each auto-fitted row, taken
                  out of the saved package rather than off a page. Exact, and in points.
      read      — re-derives everything this driver can re-derive with NO Excel: the stored grids
                  out of the authored packages, and the PDF tables out of the exported PDFs. This
                  is the verb that lets the next contributor check the record instead of trusting it.
      all       — rig, author, export, heights, measure.

    THE TRAP THIS DRIVER EXISTS TO AVOID, and it is not optional. `Application.MapPaperSize` is
    TRUE by default on this rig: with a sheet stating A4 and a printer defaulting to Letter, Excel
    silently RESCALES the whole layout onto the printer's paper. Measured here — the same workbook
    exported both ways gives `11.04 Tf` for an 11 pt font with the mapping off and `10.08 Tf` with
    it on, and the row and column pitches move by different factors, because the rescale is not
    even isotropic. A probe that did not turn it off would have read every one of these four
    constants through a ~4 % anisotropic scale and reported the product as Excel's answer. It is
    saved, cleared, and restored in a `finally`.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-open-2-3-4-5.ps1 -Verb rig

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-open-2-3-4-5.ps1 -Verb all
#>
[CmdletBinding()]
param(
    [ValidateSet('rig', 'author', 'export', 'measure', 'heights', 'read', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-03-open-2-3-4-5'

# --- FS-13 §2.2 pinned settings, and the Workbooks.Open / ExportAsFixedFormat argument positions.
# Same constants and the same ordinal discipline as `fs04-open-1-8.ps1`; see that driver's
# Open-Probe comment for why parameter 15 needs InvokeMember.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51
$XlPaperA4 = 9
$XlLeft = -4131
$XlRight = -4152

# The four committed fixtures, and the OPEN row each one is the discovery vehicle for.
$Fixtures = @(
    [pscustomobject]@{ Open = 'OPEN-2'; Id = 'LAY/indent-units' }
    [pscustomobject]@{ Open = 'OPEN-3'; Id = 'LAY/row-auto-metrics' }
    [pscustomobject]@{ Open = 'OPEN-4'; Id = 'LAY/shrink-to-fit' }
    [pscustomobject]@{ Open = 'OPEN-5'; Id = 'LAY/grid-color' }
)

# The probe workbooks this driver authors, wider than the fixtures because the OPEN rows' discovery
# tasks are wider than the fixtures' regression job. Named by row so a transcript reads as a table.
$IndentNormals = @(
    [pscustomobject]@{ Name = 'open-2-normal-calibri'; Family = 'Calibri'; Size = 11 }
    [pscustomobject]@{ Name = 'open-2-normal-times'; Family = 'Times New Roman'; Size = 11 }
    [pscustomobject]@{ Name = 'open-2-normal-cambria'; Family = 'Cambria'; Size = 11 }
)

$Probes = @('open-2-indent', 'open-3-rowauto', 'open-4-shrink', 'open-5-grid') +
    @($IndentNormals | ForEach-Object { $_.Name })

# The families the grids cross. Calibri and Cambria are what the committed fixtures use; Arial and
# Times New Roman are here because FS-06 OPEN-2's record found Excel gives those two DIFFERENT row
# heights from identical metric tables, which is the finding OPEN-3 has to be measured against.
$IndentFamilies = @('Calibri', 'Arial', 'Times New Roman')
$IndentSizes = @(8, 11, 14)
$RowAutoCells = @(
    [pscustomobject]@{ Family = 'Calibri'; Size = 8 }
    [pscustomobject]@{ Family = 'Calibri'; Size = 11 }
    [pscustomobject]@{ Family = 'Calibri'; Size = 14 }
    [pscustomobject]@{ Family = 'Arial'; Size = 10 }
    [pscustomobject]@{ Family = 'Arial'; Size = 11 }
    [pscustomobject]@{ Family = 'Times New Roman'; Size = 11 }
    [pscustomobject]@{ Family = 'Times New Roman'; Size = 12 }
    [pscustomobject]@{ Family = 'Cambria'; Size = 11 }
)

# ---------------------------------------------------------------------------------------------
# Excel lifecycle. Borrowed from `fs04-open-1-8.ps1` — including its reason for every line, which
# is that `Quit()` does not end the process and a surviving EXCEL.EXE holds a handle on the tree.
# ---------------------------------------------------------------------------------------------

$script:PreexistingExcel = @()
$script:MapPaperSizeWas = $null

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the numbers matter — ' +
            'the FS-13 §2.2 settings and MapPaperSize are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false

    # The measured trap, cleared here and restored in Stop-Excel. See the .DESCRIPTION block.
    $script:MapPaperSizeWas = $excel.MapPaperSize
    $excel.MapPaperSize = $false
    return $excel
}

function Stop-Excel([object] $excel) {
    if ($excel -and $null -ne $script:MapPaperSizeWas) {
        try { $excel.MapPaperSize = $script:MapPaperSizeWas } catch { Write-Verbose "map: $_" }
    }
    $script:MapPaperSizeWas = $null
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

function Open-Probe([object] $excel, [string] $path, [bool] $readOnly = $true) {
    $books = $excel.Workbooks
    return $books.GetType().InvokeMember(
        'Open', [System.Reflection.BindingFlags]::InvokeMethod, $null, $books,
        @($path, 0, $readOnly,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $XlNormalLoad))
}

function Get-ExcelBuild([object] $excel) {
    $path = $excel.Path
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $path $name
        if (Test-Path $exe) { return (Get-Item $exe).VersionInfo.ProductVersion }
    }

    return "$($excel.Version).$($excel.Build)"
}

function Fixture([string] $id) { Join-Path $RepoRoot "spec/fixtures/$id/input.xlsx" }
function ProbeBook([string] $name) { Join-Path $OutDir "$name.xlsx" }
function ProbePdf([string] $name) { Join-Path $OutDir "$name.pdf" }
function Get-Sha([string] $path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant() }

# ---------------------------------------------------------------------------------------------
# The rig's own metrics. OPEN-3's device-pixel finding makes the display dpi an INPUT to a row
# height, so a reading not labelled with it is not a reading.
# ---------------------------------------------------------------------------------------------

function Get-RigDisplay {
    if (-not ('Fs03Open2345Dpi' -as [type])) {
        Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Fs03Open2345Dpi {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr hdc);
  [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  static extern IntPtr CreateDCW(string driver, string device, string port, IntPtr mode);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);

  // LOGPIXELSX 88, LOGPIXELSY 90, HORZRES 8, VERTRES 10.
  // SetProcessDPIAware on purpose: PowerShell is DPI-UNAWARE and its own GetDeviceCaps answers a
  // virtualised 96 on any scaled display -- the reading that would make a probe on a 175 % box
  // look like it ran at 100 %. Measured here: 96 unaware, 168 aware.
  public static string Display() {
    SetProcessDPIAware();
    IntPtr hdc = GetDC(IntPtr.Zero);
    string s = GetDeviceCaps(hdc, 88) + "x" + GetDeviceCaps(hdc, 90) + " dpi, "
             + GetDeviceCaps(hdc, 8) + "x" + GetDeviceCaps(hdc, 10) + " px";
    ReleaseDC(IntPtr.Zero, hdc);
    return s;
  }

  // The PRINTER's device resolution. Excel lays a printed page out against the printer DC, so a
  // page geometry that does not reduce to the display's pixels may still reduce to this one.
  public static string Printer(string device) {
    IntPtr hdc = CreateDCW(null, device, null, IntPtr.Zero);
    if (hdc == IntPtr.Zero) { return "(no DC)"; }
    string s = GetDeviceCaps(hdc, 88) + "x" + GetDeviceCaps(hdc, 90) + " dpi, "
             + GetDeviceCaps(hdc, 8) + "x" + GetDeviceCaps(hdc, 10) + " px printable";
    DeleteDC(hdc);
    return s;
  }
}
'@
    }
    return [Fs03Open2345Dpi]::Display()
}

function Get-RigPrinter([string] $device) {
    [void](Get-RigDisplay)
    return [Fs03Open2345Dpi]::Printer($device)
}

# The build `spec/harness-config.yaml` pins. A reading taken under any other build is HRN003
# (FS-13 §2.2 rule 3, §4's code table), and this driver says so rather than filing it quietly.
function Get-PinnedBuild {
    $config = Get-Content -LiteralPath (Join-Path $RepoRoot 'spec/harness-config.yaml') -Raw
    $match = [regex]::Match($config, '(?m)^oracle:\s*$\s*^\s+build:\s*(\S+)\s*$')
    if (-not $match.Success) { return $null }
    return $match.Groups[1].Value
}

function Invoke-Rig {
    $excel = $null
    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        $pinned = Get-PinnedBuild
        $printer = "$($excel.ActivePrinter)"
        $device = ($printer -replace '\s+on\s+\S+$', '')

        ''
        '=== rig provenance (FS-13 §2.1 / §2.2) ==='
        "  machine        : $env:COMPUTERNAME"
        "  Excel build    : $build"
        "  pinned build   : $pinned"
        if ($pinned -and $build -notlike "$pinned*") {
            "  *** HRN003     : build $build is NOT the pinned $pinned — every reading below is"
            '                   labelled with the ACTUAL build and may not be filed as a baseline'
            '                   under the pinned one (FS-13 §2.2 rule 3).'
        }
        "  display        : $(Get-RigDisplay)"
        "  active printer : $printer"
        "  printer device : $(Get-RigPrinter $device)"
        "  MapPaperSize   : $($excel.MapPaperSize) (driver forces False; was $script:MapPaperSizeWas)"
        "  export route   : Workbook.ExportAsFixedFormat xlTypePDF, xlQualityStandard"
    }
    finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# author — the four probe workbooks, written BY Excel.
#
# Every sheet carries a CONTROL whose answer is known before the run, because a page of unknowns
# cannot report its own error bar: the indent grid carries an indent-0 row, the shrink sweep a
# column of stated font sizes, the gridline sheet a cell filled with the very grey FS-03 §7
# provisionally states, and the row grid a `customHeight` row. A control that comes out wrong
# invalidates the page it is on rather than being averaged into it.
# ---------------------------------------------------------------------------------------------

function New-ProbeBook([object] $excel, [string] $name) {
    $workbook = $excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) {
        $workbook.Worksheets.Item($workbook.Worksheets.Count).Delete()
    }
    return $workbook
}

function Set-PrintSetup([object] $sheet, [bool] $gridlines = $false) {
    $setup = $sheet.PageSetup
    $setup.PaperSize = $XlPaperA4
    $setup.Orientation = 1
    $setup.LeftMargin = 50.4; $setup.RightMargin = 50.4
    $setup.TopMargin = 54; $setup.BottomMargin = 54
    $setup.HeaderMargin = 21.6; $setup.FooterMargin = 21.6
    $setup.CenterHorizontally = $false; $setup.CenterVertically = $false
    $setup.Zoom = 100
    $setup.PrintGridlines = $gridlines
    $setup.PrintHeadings = $false
}

function Save-ProbeBook([object] $workbook, [string] $name) {
    $path = ProbeBook $name
    if (Test-Path -LiteralPath $path) { [IO.File]::Delete($path) }
    $workbook.SaveAs($path, $XlOpenXMLWorkbook)
    return $path
}

# OPEN-2. One sheet per family; one row per (size, indent). The measured quantity is the x of the
# text origin, so every cell holds ONE glyph and nothing else: a string's origin is its left edge,
# and a second glyph would only add an advance this reading does not want.
#
# The RIGHT-ALIGNED ruler rows are the instrument for the hypothesis test. §8.4's candidates are
# "2x the space advance", "3x the space advance" and "MDW-based", and the first two are only
# separable if the space advance is known IN THE SAME UNITS as the indent offset. A right-aligned
# cell ends its string at a fixed inner edge, so adding leading spaces walks the ORIGIN left by
# exactly one space advance each — which is that advance, measured on the page being measured,
# rather than taken from a font file this print may not have used.
function New-IndentBook([object] $excel) {
    $workbook = New-ProbeBook $excel 'open-2-indent'
    $first = $true
    foreach ($family in $IndentFamilies) {
        $sheet = if ($first) { $workbook.Worksheets.Item(1) } else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
        $first = $false
        $sheet.Name = ($family -replace '\s', '')
        # 30 characters wide: 5 indent units of the biggest size still leave the glyph on the page.
        $sheet.Columns.Item(1).ColumnWidth = 30
        $sheet.Columns.Item(2).ColumnWidth = 30

        $row = 1
        foreach ($size in $IndentSizes) {
            foreach ($indent in 0..5) {
                $cell = $sheet.Cells.Item($row, 1)
                $cell.Value2 = 'H'
                $cell.Font.Name = $family
                $cell.Font.Size = [double]$size
                $cell.HorizontalAlignment = $XlLeft
                $cell.IndentLevel = $indent
                $label = $sheet.Cells.Item($row, 2)
                $label.Value2 = "$family $size indent $indent"
                $label.Font.Name = 'Calibri'
                $label.Font.Size = 8
                $row++
            }
            # The space-advance ruler for this (family, size): right-aligned, 0..4 leading spaces.
            foreach ($spaces in 0..4) {
                $cell = $sheet.Cells.Item($row, 1)
                $cell.Value2 = (' ' * $spaces) + 'H'
                $cell.Font.Name = $family
                $cell.Font.Size = [double]$size
                $cell.HorizontalAlignment = $XlRight
                $cell.IndentLevel = 0
                $label = $sheet.Cells.Item($row, 2)
                $label.Value2 = "$family $size ruler $spaces"
                $label.Font.Name = 'Calibri'
                $label.Font.Size = 8
                $row++
            }
        }
        Set-PrintSetup $sheet $false
    }
    $workbook.Worksheets.Item(1).Activate()
    return $workbook
}

# OPEN-3. One sheet, one cell to a row, (family, size) x 1..4 hard-LF lines, then AutoFit.
# Hard LFs and never the soft fill, for the reason the committed fixture's README gives: a division
# that depended on a shaped advance would make this measure Excel's line breaking instead.
#
# TWO ARMS, and the second one is not decoration. FS-03 §3.2 step 1 states that a hard LF triggers
# auto-height "unconditionally", and `LAY/row-auto-metrics`' own `Cases` row 3 asserts a row grows
# for LF-divided text with `wrapText` CLEARED. The first take of this probe wrote the grid with
# `WrapText = $false` and Excel grew nothing — every multi-line row came back at the sheet default.
# So whether the LF alone is enough is a question this grid must ANSWER rather than assume, and it
# answers it by running the same thirty-two cells both ways in one workbook — `$RowAutoCells`' eight
# (family, size) pairs at one to four lines each, so the two arms are sixty-four rows, 2 to 65.
#
# Row 1 is the control: a `customHeight` row at a stated 33 pt that AutoFit is not asked to touch.
function New-RowAutoBook([object] $excel) {
    $workbook = New-ProbeBook $excel 'open-3-rowauto'
    $sheet = $workbook.Worksheets.Item(1)
    $sheet.Name = 'Probe'
    $sheet.Columns.Item(1).ColumnWidth = 40
    $sheet.Columns.Item(2).ColumnWidth = 24

    $control = $sheet.Cells.Item(1, 1)
    $control.Value2 = 'control: stated 33 pt, never auto-fitted'
    $control.Font.Name = 'Calibri'; $control.Font.Size = 11
    $sheet.Rows.Item(1).RowHeight = 33
    $sheet.Cells.Item(1, 2).Value2 = 'control 33'

    $row = 2
    $plan = [Collections.Generic.List[object]]::new()
    foreach ($arm in @('wrap', 'nowrap')) {
        foreach ($spec in $RowAutoCells) {
            foreach ($lines in 1..4) {
                $cell = $sheet.Cells.Item($row, 1)
                $text = (1..$lines | ForEach-Object { "$($spec.Family) $($spec.Size) L$_" }) -join "`n"
                $cell.Value2 = $text
                $cell.Font.Name = $spec.Family
                $cell.Font.Size = [double]$spec.Size
                $cell.WrapText = ($arm -eq 'wrap')
                $sheet.Cells.Item($row, 2).Value2 = "$arm|$($spec.Family)|$($spec.Size)|$lines"
                $sheet.Cells.Item($row, 2).Font.Size = 8
                $plan.Add([pscustomobject]@{ Sheet = 'sheet1'; Row = $row; Arm = $arm; Family = $spec.Family; Size = $spec.Size; Lines = $lines })
                $row++
            }
        }
    }

    # AutoFit the measured rows only. Row 1 keeps its stated height, which is what makes it a
    # control rather than a sixty-fifth reading.
    $sheet.Range("A2:A$($row - 1)").EntireRow.AutoFit() | Out-Null
    Set-PrintSetup $sheet $true

    # Sheet 2 — the SIZE sweep, and it is what turns the grid above from an anecdote into a model.
    #
    # Eight (family, size) pairs determine no line-height rule: two points per family fit any
    # straight line you like, and the first take of this probe produced a "slope" of 9/7 for four
    # families whose metric tables differ in every field, which is what over-fitting looks like.
    # Ten sizes per family makes the slope a measurement.
    #
    # TWO and THREE lines, never one: a one-line row is clipped from below by the sheet default
    # (§3.2 step 5's grow-only maximum), so `ht(3) - ht(2)` is the line height with the floor
    # divided out, and `ht(2) - 2 x delta` is whatever additive padding there is.
    $sweep = $workbook.Worksheets.Add([Type]::Missing, $sheet)
    $sweep.Name = 'Sizes'
    $sweep.Columns.Item(1).ColumnWidth = 40
    $sweep.Columns.Item(2).ColumnWidth = 24
    $sweepSizes = @(8, 9, 10, 11, 12, 14, 16, 18, 20, 24)
    $row = 1
    foreach ($family in @('Calibri', 'Arial', 'Times New Roman', 'Cambria')) {
        foreach ($size in $sweepSizes) {
            foreach ($lines in @(2, 3)) {
                $cell = $sweep.Cells.Item($row, 1)
                $cell.Value2 = ((1..$lines | ForEach-Object { "L$_" }) -join "`n")
                $cell.Font.Name = $family
                $cell.Font.Size = [double]$size
                $cell.WrapText = $true
                $sweep.Cells.Item($row, 2).Value2 = "sweep|$family|$size|$lines"
                $sweep.Cells.Item($row, 2).Font.Size = 8
                $plan.Add([pscustomobject]@{ Sheet = 'sheet2'; Row = $row; Arm = 'sweep'; Family = $family; Size = $size; Lines = $lines })
                $row++
            }
        }
    }
    $sweep.Range("A1:A$($row - 1)").EntireRow.AutoFit() | Out-Null
    Set-PrintSetup $sweep $false
    $sheet.Activate()
    return @{ Workbook = $workbook; Plan = $plan }
}

# OPEN-4. A width sweep, because the row asks two questions and only one of them is answered by
# the three widths the committed fixture states: the FLOOR needs a column narrow enough to reach
# it, and the QUANTUM needs enough distinct widths that the step between consecutive answers is
# observable. Column 1 is the control — stated sizes, no shrink — so that the page's own mapping
# from a font size to a `Tf` operand is read rather than assumed.
function New-ShrinkBook([object] $excel) {
    $workbook = New-ProbeBook $excel 'open-4-shrink'
    $sheet = $workbook.Worksheets.Item(1)
    $sheet.Name = 'Shrink'

    $controlSizes = @(1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 11)
    $sheet.Columns.Item(1).ColumnWidth = 24
    $row = 1
    foreach ($size in $controlSizes) {
        $cell = $sheet.Cells.Item($row, 1)
        $cell.Value2 = "control $size"
        $cell.Font.Name = 'Calibri'
        $cell.Font.Size = [double]$size
        $row++
    }

    # The sweep: one long string, one column per width, every cell shrink-to-fit and nothing else.
    $sweep = @(1.0, 1.375, 1.75, 2.125, 2.5, 2.875, 3.25, 3.625, 4.0, 4.25, 4.625, 5.0, 6.0, 8.0, 12.0, 16.0)
    $column = 3
    foreach ($width in $sweep) {
        $sheet.Columns.Item($column).ColumnWidth = [double]$width
        $cell = $sheet.Cells.Item(1, $column)
        $cell.Value2 = 'shrink to fit please'
        $cell.Font.Name = 'Calibri'
        $cell.Font.Size = 11
        $cell.ShrinkToFit = $true
        $cell.WrapText = $false
        $column++
    }
    $sheet.Rows.Item(1).RowHeight = 60
    Set-PrintSetup $sheet $true

    # Sheet 2 — the SAME sweep over a 72 pt base, and it is what makes the quantum readable.
    #
    # The export quantises every `Tf` operand to 0.12 pt (one pixel at the printer's 600 dpi), so on
    # an 11 pt base a 1 % step is 0.11 pt and lands INSIDE the quantum: the readings are then
    # consistent with a 1 % grid, a 0.25 pt grid and several others, and consistent-with is not
    # measured. At 72 pt a 1 % step is 0.72 pt, six times the quantum, and the grid Excel actually
    # searches is the one the readings fall on.
    $big = $workbook.Worksheets.Add([Type]::Missing, $sheet)
    $big.Name = 'Big'
    $bigSweep = @(2.0, 2.5, 3.0, 3.5, 4.0, 4.5, 5.0, 5.5, 6.0, 7.0, 8.0, 9.0)
    $column = 1
    foreach ($width in $bigSweep) {
        $big.Columns.Item($column).ColumnWidth = [double]$width
        $cell = $big.Cells.Item(1, $column)
        $cell.Value2 = 'shrink'
        $cell.Font.Name = 'Calibri'
        $cell.Font.Size = 72
        $cell.ShrinkToFit = $true
        $cell.WrapText = $false
        $column++
    }
    # A control row in the same font at stated sizes, so the page carries its own size->Tf map.
    $row = 3
    foreach ($size in @(72, 36, 18, 9, 4.5)) {
        $cell = $big.Cells.Item($row, 1)
        $cell.Value2 = "control $size"
        $cell.Font.Name = 'Calibri'
        $cell.Font.Size = [double]$size
        $row++
    }
    $big.Rows.Item(1).RowHeight = 90
    Set-PrintSetup $big $false
    $sheet.Activate()
    return @{ Workbook = $workbook; Sweep = $sweep; BigSweep = $bigSweep; Controls = $controlSizes }
}

# OPEN-5. The committed fixture is the reading; this book is its CONTROL, and it is the whole
# reason the colour answer can be stated at all. Sheet `Grid` prints gridlines over empty cells.
# Sheet `Swatch` prints no gridlines and instead FILLS cells with colours known to the byte —
# including sRGB (128,128,128), the very grey FS-03 §7 provisionally states. Reading both from one
# driver settles "is Excel's printed gridline that grey?" by comparing two colour operators in two
# PDFs written by the same writer, instead of by interpreting one operator in isolation.
function New-GridBook([object] $excel) {
    $workbook = New-ProbeBook $excel 'open-5-grid'
    $grid = $workbook.Worksheets.Item(1)
    $grid.Name = 'Grid'
    foreach ($row in 1..4) {
        foreach ($column in 1..4) { $grid.Cells.Item($row, $column).Value2 = 'x' }
    }
    Set-PrintSetup $grid $true

    $swatch = $workbook.Worksheets.Add([Type]::Missing, $grid)
    $swatch.Name = 'Swatch'
    $swatches = @(
        @{ Cell = 'A1'; Rgb = @(128, 128, 128); Label = 'FS-03 §7 provisional grey' }
        @{ Cell = 'A2'; Rgb = @(0, 0, 0); Label = 'black' }
        @{ Cell = 'A3'; Rgb = @(217, 217, 217); Label = 'Excel screen gridline grey' }
        @{ Cell = 'A4'; Rgb = @(255, 0, 0); Label = 'red, an order control' }
    )
    foreach ($entry in $swatches) {
        $cell = $swatch.Range($entry.Cell)
        # COM takes BGR in one 24-bit integer; the FS stores RGBA. Spelled out rather than packed
        # in one expression, because a byte-order slip is invisible on a grey.
        $rgb = $entry.Rgb
        $cell.Interior.Color = [int]($rgb[0] + ($rgb[1] * 256) + ($rgb[2] * 65536))
        $swatch.Range($entry.Cell).Offset(0, 2).Value2 = $entry.Label
    }
    $swatch.Rows.Item(1).RowHeight = 24
    Set-PrintSetup $swatch $false
    $grid.Activate()
    return $workbook
}

# OPEN-2's decisive arm: the SAME cells under three different NORMAL fonts.
#
# The two grids above disagreed -- the committed fixture's unit came out 7.56 pt and this driver's
# probe 6.12 pt -- and the only thing that differs between them is the workbook's Normal style
# (Calibri 11 in the fixture, Aptos Narrow 11 in anything Excel creates). That is a hypothesis, and
# a hypothesis is not a reading. These three workbooks hold the cell font FIXED at Calibri 11 and
# vary ONLY the Normal style, so the unit either moves with it or it does not.
#
# Each sheet carries its own right-aligned ruler IN THE NORMAL FONT, so the space advance the
# prediction is made from is measured on the page it is tested against rather than taken from a
# font file -- which matters here, because GDI on this rig cannot resolve `Aptos Narrow` at all
# (it substitutes Arial) while Excel renders it from Office's cloud-font cache.
function New-IndentNormalBook([object] $excel, [string] $normalFamily, [double] $normalSize) {
    $workbook = New-ProbeBook $excel "open-2-normal"
    $normal = $workbook.Styles.Item('Normal')
    $normal.Font.Name = $normalFamily
    $normal.Font.Size = $normalSize

    $sheet = $workbook.Worksheets.Item(1)
    $sheet.Name = 'Indent'
    $sheet.Columns.Item(1).ColumnWidth = 30
    $sheet.Columns.Item(2).ColumnWidth = 30

    $row = 1
    foreach ($indent in 0..5) {
        $cell = $sheet.Cells.Item($row, 1)
        $cell.Value2 = 'H'
        $cell.Font.Name = 'Calibri'
        $cell.Font.Size = 11
        $cell.HorizontalAlignment = $XlLeft
        $cell.IndentLevel = $indent
        $label = $sheet.Cells.Item($row, 2)
        $label.Value2 = "indent $indent"
        $label.Font.Name = 'Calibri'; $label.Font.Size = 8
        $row++
    }
    foreach ($spaces in 0..4) {
        $cell = $sheet.Cells.Item($row, 1)
        $cell.Value2 = (' ' * $spaces) + 'H'
        $cell.Font.Name = $normalFamily
        $cell.Font.Size = $normalSize
        $cell.HorizontalAlignment = $XlRight
        $label = $sheet.Cells.Item($row, 2)
        $label.Value2 = "ruler $spaces"
        $label.Font.Name = 'Calibri'; $label.Font.Size = 8
        $row++
    }
    Set-PrintSetup $sheet $false
    return $workbook
}

function Invoke-Author {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $excel = $null
    try {
        $excel = New-Excel
        ''
        "=== author (build $(Get-ExcelBuild $excel), display $(Get-RigDisplay)) ==="

        $book = New-IndentBook $excel
        $path = Save-ProbeBook $book 'open-2-indent'
        $book.Close($false)
        "  OPEN-2 $path"

        foreach ($normal in $IndentNormals) {
            $book = New-IndentNormalBook $excel $normal.Family $normal.Size
            $path = Save-ProbeBook $book $normal.Name
            $book.Close($false)
            "  OPEN-2 $path  (Normal = $($normal.Family) $($normal.Size))"
        }

        $made = New-RowAutoBook $excel
        $path = Save-ProbeBook $made.Workbook 'open-3-rowauto'
        $made.Workbook.Close($false)
        $made.Plan | Export-Csv -NoTypeInformation -LiteralPath (Join-Path $OutDir 'open-3-plan.csv')
        "  OPEN-3 $path"

        $made = New-ShrinkBook $excel
        $path = Save-ProbeBook $made.Workbook 'open-4-shrink'
        $made.Workbook.Close($false)
        @("fine: $($made.Sweep -join ',')", "big:  $($made.BigSweep -join ',')") | Set-Content -LiteralPath (Join-Path $OutDir 'open-4-sweep.txt')
        "  OPEN-4 $path"

        $book = New-GridBook $excel
        $path = Save-ProbeBook $book 'open-5-grid'
        $book.Close($false)
        "  OPEN-5 $path"
    }
    finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# export
# ---------------------------------------------------------------------------------------------

function Invoke-Export {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    # Last run's PDFs go before this run's are written. A stale page read as current evidence is
    # the trap the FS-04 OPEN-9 record's §3.5 fell into, and it is cheap to make impossible.
    Get-ChildItem -LiteralPath $OutDir -Filter '*.pdf' -File -ErrorAction SilentlyContinue |
        ForEach-Object { [IO.File]::Delete($_.FullName) }

    $excel = $null
    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        ''
        "=== export (build $build, MapPaperSize $($excel.MapPaperSize)) ==="

        $jobs = [Collections.Generic.List[object]]::new()
        foreach ($name in $Probes) {
            $source = ProbeBook $name
            if (-not (Test-Path -LiteralPath $source)) {
                "  SKIP $name — no authored workbook; run -Verb author first."
                continue
            }
            $jobs.Add([pscustomobject]@{ Label = "probe/$name"; Source = $source; Pdf = ProbePdf $name })
        }
        foreach ($fixture in $Fixtures) {
            $name = 'fixture-' + ($fixture.Id -replace '.*/', '')
            $jobs.Add([pscustomobject]@{ Label = "$($fixture.Open) $($fixture.Id)"; Source = (Fixture $fixture.Id); Pdf = ProbePdf $name })
        }

        foreach ($job in $jobs) {
            $workbook = $null
            try {
                $workbook = Open-Probe $excel $job.Source $true
                $workbook.ExportAsFixedFormat(
                    $XlTypePDF, $job.Pdf, $XlQualityStandard, $false, $false,
                    [Type]::Missing, [Type]::Missing, $false)
            }
            finally { if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } } }

            '  {0,-34} in {1} -> pdf {2}' -f $job.Label, (Get-Sha $job.Source).Substring(0, 16), (Get-Sha $job.Pdf).Substring(0, 16)
        }
    }
    finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# The content-stream reader.
#
# An operand-stack walk and deliberately not a regex over `Tm` or `re`: a coordinate means nothing
# until the graphics state that placed it is known, and Excel nests `q`/`Q` around every cell. The
# same argument `fs04-open-1-8.ps1` makes for its rectangle reader, applied to text.
#
# What this reader establishes about the space it reports in, measured rather than assumed: with
# MapPaperSize off, an 18 pt font arrives as `18 Tf` and an 11 pt one as `11.04 Tf`, the page's
# MediaBox is its stated paper to within 0.12 pt, and the first gridline sits on the stated margin.
# So the numbers ARE points, quantised to 0.12 pt = one pixel at the printer's 600 dpi.
# ---------------------------------------------------------------------------------------------

function Get-ContentStreams([string] $pdf) {
    $bytes = [IO.File]::ReadAllBytes($pdf)
    $latin = [Text.Encoding]::Latin1.GetString($bytes)
    $streams = [Collections.Generic.List[string]]::new()

    foreach ($match in [regex]::Matches($latin, 'stream\r?\n')) {
        $start = $match.Index + $match.Length
        $end = $latin.IndexOf('endstream', $start)
        if ($end -lt 0) { continue }
        $raw = New-Object byte[] ($end - $start)
        [Array]::Copy($bytes, $start, $raw, 0, $raw.Length)
        try {
            $source = New-Object IO.MemoryStream(, $raw)
            $source.Position = 2      # skip the 2-byte zlib header
            $inflate = New-Object IO.Compression.DeflateStream($source, [IO.Compression.CompressionMode]::Decompress)
            $sink = New-Object IO.MemoryStream
            $inflate.CopyTo($sink); $inflate.Dispose()
            $text = [Text.Encoding]::Latin1.GetString($sink.ToArray())
        }
        catch { continue }

        if ($text -match '\bTf\b' -or $text -match '(?m)^f\*?\s*$') { $streams.Add($text) }
    }

    return $streams
}

function Get-PageBoxes([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $boxes = [Collections.Generic.List[object]]::new()
    foreach ($match in [regex]::Matches($latin, '/MediaBox\s*\[\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s*\]')) {
        $boxes.Add([pscustomobject]@{
                Width  = [double]$match.Groups[3].Value - [double]$match.Groups[1].Value
                Height = [double]$match.Groups[4].Value - [double]$match.Groups[2].Value
            })
    }
    return $boxes
}

# A point through a matrix, returned as a two-element double[].
#
# The two components are computed into variables and only then put in the array, and that is NOT
# style. PowerShell's comma operator binds TIGHTER than `+`, so the obvious one-liner
#
#     @($m[0] * $x + $m[2] * $y + $m[4], $m[1] * $x + $m[3] * $y + $m[5])
#
# parses as `... + ($m[4], $m[1] * $x + ...)` -- a number plus an ARRAY -- and fails at runtime
# with "[System.Object[]] does not contain a method named 'op_Addition'", pointing at this line
# while looking like a bad matrix several frames up. Measured: `[double[]]@(1*2 + 3*4 + 5, 6)`
# throws and `[double[]]@(1, 2)` does not.
function Convert-MatrixPoint([double[]] $m, [double] $x, [double] $y) {
    $px = ($m[0] * $x) + ($m[2] * $y) + $m[4]
    $py = ($m[1] * $x) + ($m[3] * $y) + $m[5]
    return [double[]]@($px, $py)
}

function Join-Matrix([double[]] $left, [double[]] $right) {
    return @(
        $left[0] * $right[0] + $left[1] * $right[2]
        $left[0] * $right[1] + $left[1] * $right[3]
        $left[2] * $right[0] + $left[3] * $right[2]
        $left[2] * $right[1] + $left[3] * $right[3]
        $left[4] * $right[0] + $left[5] * $right[2] + $right[4]
        $left[4] * $right[1] + $left[5] * $right[3] + $right[5]
    )
}

# Every text-showing operator in one stream, with the CTM applied and y flipped to run downward
# from the page top (FS-00 §6's origin), plus the effective font size and the string shown.
function Read-TextRuns([string] $stream, [double] $pageHeight) {
    $runs = [Collections.Generic.List[object]]::new()
    $identity = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $ctm = $identity
    $stack = [Collections.Generic.Stack[object]]::new()
    $textMatrix = $identity
    $lineMatrix = $identity
    $size = 0.0
    $font = ''
    $operands = [Collections.Generic.List[string]]::new()
    $pending = ''

    # Tokens: strings in parentheses are kept whole, everything else splits on whitespace.
    foreach ($token in [regex]::Matches($stream, '\((?:\\.|[^\\()])*\)|<[0-9A-Fa-f\s]*>|[^\s]+')) {
        $text = $token.Value
        switch -CaseSensitive ($text) {
            'q' { $stack.Push($ctm); $operands.Clear(); continue }
            'Q' { if ($stack.Count -gt 0) { $ctm = $stack.Pop() }; $operands.Clear(); continue }
            'cm' {
                if ($operands.Count -ge 6) {
                    $m = @(); foreach ($v in $operands[($operands.Count - 6)..($operands.Count - 1)]) { $m += [double]$v }
                    $ctm = Join-Matrix $m $ctm
                }
                $operands.Clear(); continue
            }
            'BT' { $textMatrix = $identity; $lineMatrix = $identity; $operands.Clear(); continue }
            'ET' { $operands.Clear(); continue }
            'Tf' {
                if ($operands.Count -ge 2) {
                    $font = $operands[$operands.Count - 2]
                    $size = [double]$operands[$operands.Count - 1]
                }
                $operands.Clear(); continue
            }
            'Tm' {
                if ($operands.Count -ge 6) {
                    $m = @(); foreach ($v in $operands[($operands.Count - 6)..($operands.Count - 1)]) { $m += [double]$v }
                    $textMatrix = $m; $lineMatrix = $m
                }
                $operands.Clear(); continue
            }
            { $_ -eq 'Td' -or $_ -eq 'TD' } {
                if ($operands.Count -ge 2) {
                    $translate = @(1.0, 0.0, 0.0, 1.0, [double]$operands[$operands.Count - 2], [double]$operands[$operands.Count - 1])
                    $lineMatrix = Join-Matrix $translate $lineMatrix
                    $textMatrix = $lineMatrix
                }
                $operands.Clear(); continue
            }
            'T*' { $operands.Clear(); continue }
            { $_ -eq 'Tj' -or $_ -eq 'TJ' -or $_ -eq "'" -or $_ -eq '"' } {
                $full = Join-Matrix $textMatrix $ctm
                # `TJ` takes an ARRAY, and Excel writes it without spaces: the token before the
                # operator is `[(H)]`, not `(H)`. Pulling the parenthesised runs out of every
                # operand rather than testing whether an operand IS one is the difference between
                # this reader returning the shown text and returning empty strings for every run
                # on the page -- which is what the first take of this verb did.
                $shown = ''
                foreach ($operand in $operands) {
                    foreach ($literal in [regex]::Matches($operand, '\((?:\\.|[^\\()])*\)')) {
                        $shown += $literal.Value.Substring(1, $literal.Value.Length - 2)
                    }
                }
                $runs.Add([pscustomobject]@{
                        X    = [Math]::Round($full[4], 4)
                        Y    = [Math]::Round($pageHeight - $full[5], 4)
                        Size = [Math]::Round($size * [Math]::Sqrt([Math]::Abs($full[0] * $full[3] - $full[1] * $full[2])), 4)
                        Font = $font
                        Text = ($shown -replace '\\(.)', '$1')
                    })
                $operands.Clear(); continue
            }
            default { $operands.Add($text); if ($operands.Count -gt 12) { $operands.RemoveAt(0) } }
        }
        $pending = $text
    }
    [void]$pending
    return $runs
}

# Every painted rectangle and stroked segment, with the colour in force. The gridline reading is
# this: Excel paints each printed gridline TWICE — a stroked hairline and a filled sliver — so a
# reader that saw only one operator would report half the evidence.
#
# Written against plain arrays and an explicit `Tail` accessor rather than range-indexing a
# `List[string]`. The first take did the latter, and a range whose low bound went negative wrapped
# around the end of the list and fed an operator its own operator name as a coordinate — which
# surfaced as `op_Addition` on `System.Object[]` several tokens later, in a clause that was not the
# one at fault. An operand accessor that returns `$null` when the stack is short cannot do that.
#
# Both helpers return with a LEADING COMMA, and both re-wrap what they are given. PowerShell
# unrolls a one-element array on return, so a one-operand tail (`0.14 w`, `0.502 g`) came back as a
# bare STRING -- and `$tokens[0]` on a string is its first CHARACTER. That read `0.502` as `0` and
# `0.14` as `0`, which is not an error anywhere: it is a gridline reported as black at zero width,
# by a reader that had measured a grey one at 0.14. The one-element case is the whole point of
# these two functions, so it is the case they are written for.
function Get-Tail($operands, [int] $count) {
    if ($null -eq $operands -or $operands.Count -lt $count) { return $null }
    return , @($operands[($operands.Count - $count)..($operands.Count - 1)])
}

function ConvertTo-Numbers($tokens) {
    if ($null -eq $tokens) { return $null }
    $tokens = @($tokens)
    $values = New-Object double[] $tokens.Count
    for ($i = 0; $i -lt $tokens.Count; $i++) {
        $parsed = 0.0
        if (-not [double]::TryParse([string]$tokens[$i], [Globalization.NumberStyles]::Float,
                [Globalization.CultureInfo]::InvariantCulture, [ref] $parsed)) {
            return $null
        }
        $values[$i] = $parsed
    }
    return , $values
}

function Read-Paints([string] $stream, [double] $pageHeight) {
    $paints = [Collections.Generic.List[object]]::new()
    $ctm = [double[]]@(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $stack = [Collections.Generic.Stack[object]]::new()
    $fill = 'none'; $stroke = 'none'; $width = 1.0
    $operands = [Collections.Generic.List[string]]::new()
    $rects = [Collections.Generic.List[object]]::new()
    $points = [Collections.Generic.List[object]]::new()

    foreach ($token in [regex]::Matches($stream, '\((?:\\.|[^\\()])*\)|[^\s]+')) {
        $text = $token.Value
        $handled = $true
        switch -CaseSensitive ($text) {
            'q' {
                $stack.Push([pscustomobject]@{ Ctm = $ctm; Fill = $fill; Stroke = $stroke; Width = $width })
            }
            'Q' {
                if ($stack.Count -gt 0) {
                    $saved = $stack.Pop()
                    $ctm = $saved.Ctm; $fill = $saved.Fill; $stroke = $saved.Stroke; $width = $saved.Width
                }
            }
            'cm' {
                $m = ConvertTo-Numbers (Get-Tail $operands 6)
                if ($null -ne $m) { $ctm = [double[]](Join-Matrix $m $ctm) }
            }
            'w' {
                $v = ConvertTo-Numbers (Get-Tail $operands 1)
                if ($null -ne $v) { $width = $v[0] }
            }
            'g' {
                $v = ConvertTo-Numbers (Get-Tail $operands 1)
                if ($null -ne $v) { $fill = 'gray ' + $v[0] }
            }
            'G' {
                $v = ConvertTo-Numbers (Get-Tail $operands 1)
                if ($null -ne $v) { $stroke = 'gray ' + $v[0] }
            }
            'rg' {
                $v = ConvertTo-Numbers (Get-Tail $operands 3)
                if ($null -ne $v) { $fill = 'rgb ' + ($v -join ' ') }
            }
            'RG' {
                $v = ConvertTo-Numbers (Get-Tail $operands 3)
                if ($null -ne $v) { $stroke = 'rgb ' + ($v -join ' ') }
            }
            'k' {
                $v = ConvertTo-Numbers (Get-Tail $operands 4)
                if ($null -ne $v) { $fill = 'cmyk ' + ($v -join ' ') }
            }
            'K' {
                $v = ConvertTo-Numbers (Get-Tail $operands 4)
                if ($null -ne $v) { $stroke = 'cmyk ' + ($v -join ' ') }
            }
            're' {
                $v = ConvertTo-Numbers (Get-Tail $operands 4)
                if ($null -ne $v) {
                    $corner = Convert-MatrixPoint $ctm $v[0] $v[1]
                    $far = Convert-MatrixPoint $ctm ($v[0] + $v[2]) ($v[1] + $v[3])
                    $rects.Add([pscustomobject]@{
                            X = [Math]::Round([Math]::Min($corner[0], $far[0]), 4)
                            Y = [Math]::Round($pageHeight - [Math]::Max($corner[1], $far[1]), 4)
                            W = [Math]::Round([Math]::Abs($far[0] - $corner[0]), 4)
                            H = [Math]::Round([Math]::Abs($far[1] - $corner[1]), 4)
                        })
                }
            }
            'm' {
                $v = ConvertTo-Numbers (Get-Tail $operands 2)
                if ($null -ne $v) {
                    $p = Convert-MatrixPoint $ctm $v[0] $v[1]
                    $points.Clear()
                    $points.Add([pscustomobject]@{ X = $p[0]; Y = $pageHeight - $p[1] })
                }
            }
            'l' {
                $v = ConvertTo-Numbers (Get-Tail $operands 2)
                if ($null -ne $v) {
                    $p = Convert-MatrixPoint $ctm $v[0] $v[1]
                    $points.Add([pscustomobject]@{ X = $p[0]; Y = $pageHeight - $p[1] })
                }
            }
            { $_ -ceq 'S' -or $_ -ceq 's' } {
                if ($points.Count -ge 2) {
                    $a = $points[0]; $b = $points[$points.Count - 1]
                    $paints.Add([pscustomobject]@{
                            Kind = 'stroke'; Colour = $stroke; Width = [Math]::Round($width, 4)
                            X = [Math]::Round($a.X, 4); Y = [Math]::Round($a.Y, 4)
                            W = [Math]::Round($b.X - $a.X, 4); H = [Math]::Round($b.Y - $a.Y, 4)
                        })
                }
                $points.Clear(); $rects.Clear()
            }
            { $_ -ceq 'f' -or $_ -ceq 'f*' -or $_ -ceq 'F' -or $_ -ceq 'B' -or $_ -ceq 'B*' } {
                foreach ($rect in $rects) {
                    $paints.Add([pscustomobject]@{
                            Kind = 'fill'; Colour = $fill; Width = 0.0
                            X = $rect.X; Y = $rect.Y; W = $rect.W; H = $rect.H
                        })
                }
                $rects.Clear(); $points.Clear()
            }
            { $_ -ceq 'n' -or $_ -ceq 'W' -or $_ -ceq 'W*' -or $_ -ceq 'h' } {
                $rects.Clear(); $points.Clear()
            }
            default { $handled = $false }
        }

        if ($handled) { $operands.Clear() }
        else {
            $operands.Add($text)
            if ($operands.Count -gt 12) { $operands.RemoveAt(0) }
        }
    }
    return $paints
}

# ---------------------------------------------------------------------------------------------
# measure
# ---------------------------------------------------------------------------------------------

function Show-Open2([string] $pdf) {
    ''
    '=== OPEN-2 — indent unit ==='
    if (-not (Test-Path -LiteralPath $pdf)) { "  no $pdf"; return }
    $boxes = Get-PageBoxes $pdf
    $page = 0
    foreach ($stream in (Get-ContentStreams $pdf)) {
        $height = if ($page -lt $boxes.Count) { $boxes[$page].Height } else { 792.0 }
        $runs = @(Read-TextRuns $stream $height)
        $page++
        # The label column is Calibri 8; the measured cell is the only other font on the row.
        $rows = @($runs | Where-Object { $_.Text -notmatch 'indent|ruler' })
        $labels = @($runs | Where-Object { $_.Text -match 'indent|ruler' })
        if ($labels.Count -eq 0) { continue }
        "  -- page $page --"
        foreach ($label in $labels) {
            $match = $rows | Where-Object { [Math]::Abs($_.Y - $label.Y) -lt 0.75 } | Select-Object -First 1
            if ($null -eq $match) { continue }
            '    {0,-34} x {1,9} size {2,7}' -f $label.Text, $match.X, $match.Size
        }
    }
}

function Show-Open4([string] $pdf) {
    ''
    '=== OPEN-4 — shrink-to-fit floor and quantum ==='
    if (-not (Test-Path -LiteralPath $pdf)) { "  no $pdf"; return }
    $boxes = Get-PageBoxes $pdf
    $page = 0
    foreach ($stream in (Get-ContentStreams $pdf)) {
        $height = if ($page -lt $boxes.Count) { $boxes[$page].Height } else { 792.0 }
        $runs = @(Read-TextRuns $stream $height)
        $page++
        foreach ($run in ($runs | Where-Object { $_.Text -match 'control' })) {
            '    {0,-22} Tf {1,8}  x {2,9}' -f $run.Text, $run.Size, $run.X
        }
        $shrunk = @($runs | Where-Object { $_.Text -match 'shrink' } | Sort-Object X)
        foreach ($run in $shrunk) {
            '    {0,-22} Tf {1,8}  x {2,9}' -f 'shrink sweep', $run.Size, $run.X
        }
    }
}

function Show-Open5([string] $pdf, [string] $label) {
    ''
    "=== OPEN-5 — printed gridline colour and width ($label) ==="
    if (-not (Test-Path -LiteralPath $pdf)) { "  no $pdf"; return }
    $boxes = Get-PageBoxes $pdf
    $page = 0
    foreach ($stream in (Get-ContentStreams $pdf)) {
        $height = if ($page -lt $boxes.Count) { $boxes[$page].Height } else { 792.0 }
        $paints = @(Read-Paints $stream $height)
        $page++
        if ($paints.Count -eq 0) { continue }
        "  -- page $page ($($paints.Count) paints) --"
        $strokes = @($paints | Where-Object { $_.Kind -eq 'stroke' })
        if ($strokes.Count -gt 0) {
            '    strokes : ' + (($strokes | Group-Object { "$($_.Colour) @ $($_.Width) pt" } |
                        ForEach-Object { "$($_.Name) x$($_.Count)" }) -join '; ')
        }
        $slivers = @($paints | Where-Object { $_.Kind -eq 'fill' -and ([Math]::Min($_.W, $_.H) -lt 1.0) })
        if ($slivers.Count -gt 0) {
            '    hairline fills : ' + (($slivers | Group-Object { "$($_.Colour) thickness $([Math]::Round([Math]::Min($_.W,$_.H),4)) pt" } |
                        ForEach-Object { "$($_.Name) x$($_.Count)" }) -join '; ')
        }
        $blocks = @($paints | Where-Object { $_.Kind -eq 'fill' -and ([Math]::Min($_.W, $_.H) -ge 1.0) })
        if ($blocks.Count -gt 0) {
            '    block fills    : ' + (($blocks | Group-Object Colour |
                        ForEach-Object { "$($_.Name) x$($_.Count)" }) -join '; ')
        }
    }
}

function Invoke-Measure {
    ''
    '=== page boxes (paper arrived as stated?) ==='
    foreach ($name in ($Probes + @('fixture-indent-units', 'fixture-row-auto-metrics', 'fixture-shrink-to-fit', 'fixture-grid-color'))) {
        $pdf = ProbePdf $name
        if (-not (Test-Path -LiteralPath $pdf)) { continue }
        $boxes = Get-PageBoxes $pdf
        '  {0,-26} {1} page(s) {2}' -f $name, $boxes.Count, (($boxes | ForEach-Object { "$($_.Width)x$($_.Height)" } | Select-Object -Unique) -join ', ')
    }

    Show-Open2 (ProbePdf 'open-2-indent')
    foreach ($normal in $IndentNormals) { Show-Open2 (ProbePdf $normal.Name) }
    Show-Open2 (ProbePdf 'fixture-indent-units')
    Show-Open4 (ProbePdf 'open-4-shrink')
    Show-Open5 (ProbePdf 'open-5-grid') 'authored probe + swatch control'
    Show-Open5 (ProbePdf 'fixture-grid-color') 'committed fixture LAY/grid-color'
}

# ---------------------------------------------------------------------------------------------
# heights — OPEN-3's primary reading.
#
# Taken out of the SAVED PACKAGE and not off a page, because `row/@ht` is Excel's own answer in
# points and a page extent is that answer after the print pipeline has quantised it. No Excel:
# the workbook `author` wrote is the evidence, and this verb re-reads it.
# ---------------------------------------------------------------------------------------------

function Read-StoredRowHeights([string] $path, [string] $part = 'sheet1') {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    # A plain hashtable and NOT [ordered]: an OrderedDictionary indexed by an int resolves the int
    # as a POSITIONAL index rather than as a key, so `$heights[1]` returns the first entry (or
    # throws on an empty one) instead of row 1. Measured -- it is what made the control row print
    # blank on this verb's first take.
    $heights = @{}
    $default = $null
    $archive = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($entry in $archive.Entries) {
            if ($entry.FullName -notmatch "xl/worksheets/$part\.xml`$") { continue }
            $reader = New-Object IO.StreamReader($entry.Open())
            $xml = $reader.ReadToEnd(); $reader.Dispose()
            $format = [regex]::Match($xml, '<sheetFormatPr[^>]*defaultRowHeight="([\d.]+)"')
            if ($format.Success) { $default = [double]$format.Groups[1].Value }

            # Two steps on purpose. One pattern with an optional `ht` group inside a lazy `[^>]*?`
            # run matches EVERY row whether or not it states one, and the group silently reports
            # absent — which is how the first take of this verb printed an empty table for a
            # workbook that did state heights. The element is isolated first, then read.
            foreach ($row in [regex]::Matches($xml, '<row [^>]*>')) {
                $number = [regex]::Match($row.Value, '\sr="(\d+)"')
                $height = [regex]::Match($row.Value, '\sht="([\d.]+)"')
                if (-not ($number.Success -and $height.Success)) { continue }
                $heights[[int]$number.Groups[1].Value] = [double]$height.Groups[1].Value
            }
        }
    }
    finally { $archive.Dispose() }
    return @{ Default = $default; Heights = $heights }
}

function Invoke-Heights {
    ''
    '=== OPEN-3 — the row heights Excel COMPUTED, read out of the saved package ==='
    $book = ProbeBook 'open-3-rowauto'
    $planPath = Join-Path $OutDir 'open-3-plan.csv'
    if (-not (Test-Path -LiteralPath $book)) { "  no $book — run -Verb author first."; return }
    $stored = Read-StoredRowHeights $book
    "  sha256           : $(Get-Sha $book)"
    "  defaultRowHeight : $($stored.Default) pt   (display $(Get-RigDisplay))"
    "  control row 1    : $($stored.Heights[1]) pt   (stated 33, customHeight, never auto-fitted)"
    if (-not (Test-Path -LiteralPath $planPath)) { "  no $planPath"; return }
    $plan = Import-Csv -LiteralPath $planPath
    $sweepStored = Read-StoredRowHeights $book 'sheet2'

    # A row Excel left WITHOUT an `ht` is the sheet default, and printing it as such is the point:
    # in the `nowrap` arm that absence IS the reading, and a table that dropped those rows would
    # report the arm as unmeasured instead of as measured-and-flat.
    $heightOf = {
        param($row)
        if ($stored.Heights.ContainsKey([int]$row)) { return [double]$stored.Heights[[int]$row] }
        return [double]$stored.Default
    }

    # The size sweep first: it is the reading that decides whether a per-family LINE HEIGHT is a
    # function of the size at all, and the grid below is only interpretable once it has.
    ''
    '  --- size sweep (sheet Sizes, wrapText TRUE, 2 and 3 lines) ---'
    '    Excel px at the rig dpi, and the line height as ht(3) - ht(2); the PADDING is'
    '    ht(2) - 2 x lineHeight, which is zero exactly when the row is n whole line heights.'
    '    family              size   ht2 pt   ht3 pt   line pt   line px   pad pt   pad px'
    $ptPerPx = 72.0 / 168.0
    $sweepRows = @($plan | Where-Object { $_.Arm -eq 'sweep' })
    foreach ($key in ($sweepRows | ForEach-Object { "$($_.Family)|$($_.Size)" } | Select-Object -Unique)) {
        $parts = $key -split '\|'
        $two = @($sweepRows | Where-Object { "$($_.Family)|$($_.Size)" -eq $key -and [int]$_.Lines -eq 2 })[0]
        $three = @($sweepRows | Where-Object { "$($_.Family)|$($_.Size)" -eq $key -and [int]$_.Lines -eq 3 })[0]
        if ($null -eq $two -or $null -eq $three) { continue }
        $h2 = if ($sweepStored.Heights.ContainsKey([int]$two.Row)) { [double]$sweepStored.Heights[[int]$two.Row] } else { [double]$sweepStored.Default }
        $h3 = if ($sweepStored.Heights.ContainsKey([int]$three.Row)) { [double]$sweepStored.Heights[[int]$three.Row] } else { [double]$sweepStored.Default }
        $line = $h3 - $h2
        $pad = $h2 - (2 * $line)
        '    {0,-18} {1,4}  {2,7}  {3,7}  {4,8}  {5,8}  {6,7}  {7,7}' -f `
            $parts[0], $parts[1], $h2, $h3, [Math]::Round($line, 4), [Math]::Round($line / $ptPerPx, 3),
        [Math]::Round($pad, 4), [Math]::Round($pad / $ptPerPx, 3)
    }

    foreach ($arm in @('wrap', 'nowrap')) {
        ''
        "  --- arm: wrapText = $(if ($arm -eq 'wrap') { 'TRUE' } else { 'FALSE' }) ---"
        '    family                 size  lines   ht pt   stated   d(ht)/d(lines)'
        $previous = @{}
        foreach ($entry in ($plan | Where-Object { $_.Arm -eq $arm })) {
            $height = & $heightOf $entry.Row
            $key = "$($entry.Family)|$($entry.Size)"
            $delta = if ($previous.ContainsKey($key)) { [Math]::Round($height - $previous[$key], 4) } else { [double]::NaN }
            $previous[$key] = $height
            '    {0,-22} {1,4}  {2,4}   {3,7}   {4,6}   {5,8}' -f `
                $entry.Family, $entry.Size, $entry.Lines, $height,
            $(if ($stored.Heights.ContainsKey([int]$entry.Row)) { 'ht' } else { 'default' }),
            $(if ([double]::IsNaN($delta)) { '-' } else { $delta })
        }

        ''
        '    ht(n) = n x lineHeight + padding, so lineHeight is the DELTA and padding = ht(1) - delta:'
        foreach ($key in ($plan | Where-Object { $_.Arm -eq $arm } | ForEach-Object { "$($_.Family)|$($_.Size)" } | Select-Object -Unique)) {
            $parts = $key -split '\|'
            $rows = @($plan | Where-Object { $_.Arm -eq $arm -and "$($_.Family)|$($_.Size)" -eq $key } | Sort-Object { [int]$_.Lines })
            $values = @(); foreach ($entry in $rows) { $values += (& $heightOf $entry.Row) }
            if ($values.Count -lt 2) { continue }
            $deltas = @(); for ($i = 1; $i -lt $values.Count; $i++) { $deltas += [Math]::Round($values[$i] - $values[$i - 1], 4) }
            $mean = ($deltas | Measure-Object -Average).Average
            '    {0,-18} {1,4}  lineHeight {2,8} pt (deltas {3})  padding {4,8} pt' -f `
                $parts[0], $parts[1], [Math]::Round($mean, 4), ($deltas -join '/'),
            [Math]::Round($values[0] - $mean, 4)
        }
    }
}

# ---------------------------------------------------------------------------------------------
# read — everything re-derivable with NO Excel.
# ---------------------------------------------------------------------------------------------

function Invoke-Read {
    ''
    '=== re-derived with no Excel (inputs and outputs of the last run) ==='
    if (-not (Test-Path -LiteralPath $OutDir)) { "  no $OutDir — nothing has been run here."; return }
    foreach ($file in (Get-ChildItem -LiteralPath $OutDir -File | Sort-Object Name)) {
        '  {0,-30} {1,9} bytes  {2}' -f $file.Name, $file.Length, (Get-Sha $file.FullName)
    }
    Invoke-Heights
    Invoke-Measure
}

switch ($Verb) {
    'rig' { Invoke-Rig }
    'author' { Invoke-Author }
    'export' { Invoke-Export }
    'measure' { Invoke-Measure }
    'heights' { Invoke-Heights }
    'read' { Invoke-Read }
    'all' { Invoke-Rig; Invoke-Author; Invoke-Export; Invoke-Heights; Invoke-Measure }
}
