#Requires -Version 7
<#
.SYNOPSIS
    FS-06 Open 2 oracle probe — what desktop Excel stores as `defaultRowHeight` across Normal-style
    font sizes.

.DESCRIPTION
    FS-06 §5 derives a workbook's default row height as
    `(ceil(lineHeightPt × 96/72) + ROW_PADDING_PX) × 0.75`, with the padding provisional under
    OPEN-2 and fitted at a single size (Calibri/Carlito 11 pt → 20 px = 15.0 pt). OPEN-2's
    discovery task is the eight-size sweep that decides whether the padding is a constant at all.
    This driver is that sweep.

      author  — authors one workbook per Normal-style font size in Excel, saves it as .xlsx, and
                prints the stored `sheetFormatPr/@defaultRowHeight` of each. Needs Excel. Writes
                to `oracle-output/FS-06-open-2/`, which `.gitignore` keeps out of the tree; the
                eight readings promoted into `spec/fixtures/TXT/default-row-height-excel-sweep/`
                were produced by this verb and are the committed evidence.
      read    — re-derives the whole evidence table from the COMMITTED fixture bytes: stored
                height, the FS-06 §5 derivation beside it, the implied padding, and the
                device-pixel fit of §7 of the record. Needs no Excel, so the record's arithmetic
                is checkable on any box.
      fonts   — the cross-family control: eight families at four sizes. This is the reading that
                falsifies the SHAPE of §5's rule rather than the value of its constant, because
                Arial and Times New Roman are identical in every field §5 reads and Excel gives
                them different heights.

    Record: the unpublished oracle-probe record FS-06-open-2-row-padding.

.NOTES
    **The reading is host-dependent and the record says so.** Excel stores a whole number of
    DEVICE pixels at the display's DPI, so this box's 168 dpi (3840×2160 at 175%) does not
    reproduce FS-06 §5's 96-dpi anchor: Calibri 11 pt reads 14.6 pt here, not 15.0. `author`
    therefore records the DPI it measured, and every reading is stated against it. Re-running on a
    96-dpi display is the remaining half of OPEN-2's discovery task.

    Deviates from FS-13 §2 the same way the FS-04 and FS-01 probes did: no oracle VM exists yet,
    so this runs on the dev workstation and records the Excel build instead of pinning a channel.
    Every §2.2 setting IS applied, verbatim, below.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the record were produced
    by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs06-open-2.ps1 -Verb read
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'read', 'fonts', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$FixtureDir = Join-Path $RepoRoot 'spec/fixtures/TXT/default-row-height-excel-sweep'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-06-open-2'

# The eight Normal-style font sizes FS-06 OPEN-2's discovery task names, and the fixture file each
# one is committed as. 11 pt is `input.xlsx` because it is the only size either FS module states an
# expectation for — the acceptance anchor — so it is the canonical member of the set.
#
# An array of pairs and NOT a hashtable keyed by size: an [ordered] dictionary with integer keys
# indexes by POSITION, so `$sizes[8]` is the ninth entry rather than the 8 pt one and every lookup
# past the end answers $null. The failure that produces is a SaveAs onto the output DIRECTORY,
# which Excel reports as "the file could not be accessed" — a path error, naming nothing about the
# lookup that built it.
$Open2Sizes = @(
    [pscustomobject]@{ SizePt = 8; File = 'input-8pt.xlsx' }
    [pscustomobject]@{ SizePt = 9; File = 'input-9pt.xlsx' }
    [pscustomobject]@{ SizePt = 10; File = 'input-10pt.xlsx' }
    [pscustomobject]@{ SizePt = 11; File = 'input.xlsx' }
    [pscustomobject]@{ SizePt = 12; File = 'input-12pt.xlsx' }
    [pscustomobject]@{ SizePt = 14; File = 'input-14pt.xlsx' }
    [pscustomobject]@{ SizePt = 18; File = 'input-18pt.xlsx' }
    [pscustomobject]@{ SizePt = 24; File = 'input-24pt.xlsx' }
)

# The cross-family control of the `fonts` verb. Cambria is in the list because FS-06 §3 maps it,
# and Arial/Times New Roman are in it because they are the pair that settles the shape question.
$ControlFamilies = @('Calibri', 'Aptos Narrow', 'Cambria', 'Arial', 'Times New Roman', 'Consolas', 'Verdana', 'Segoe UI')
$ControlSizes = @(8, 11, 18, 24)

# --- FS-13 §2.2 pinned settings, and the SaveAs format constant.
$MsoAutomationSecurityForceDisable = 3
$XlOpenXMLWorkbook = 51

# Carlito's summed vertical extent and em square, which are also real Calibri's under FS-06 §5's
# rule 1: Calibri states hhea 1536/-512/452 and Carlito states 1950/-550/0, and both sum to 2500
# design units over a 2048 em. See §9 of the record — it is why a Carlito-derived padding may be
# compared against a Calibri-authored workbook at all.
$SummedExtentDu = 2500
$UnitsPerEm = 2048

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched.
$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the numbers matter — ' +
            'the FS-13 §2.2 settings are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false
    return $excel
}

function Stop-Excel([object] $excel) {
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    # A leaked EXCEL.EXE holds a handle on the worktree and blocks the next run there, so a survivor of
    # Quit() has to go. Scoped to the processes this driver created: killing every EXCEL.EXE would
    # take the operator's unsaved workbooks with it, force-closed with no prompt and no recovery
    # dialog.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

# The display DPI Excel computes in. Read from a DPI-AWARE context on purpose: PowerShell is
# DPI-unaware and its own GetDeviceCaps answers a virtualised 96 on any scaled display, which is
# the reading that would make this probe look like it ran at 96 dpi when it did not.
function Get-DisplayDpi {
    if (-not ('Fs06Open2Dpi' -as [type])) {
        Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Fs06Open2Dpi {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr hdc);
  public static int Read() {
    SetProcessDPIAware();
    IntPtr hdc = GetDC(IntPtr.Zero);
    int dpi = GetDeviceCaps(hdc, 90); // LOGPIXELSY
    ReleaseDC(IntPtr.Zero, hdc);
    return dpi;
  }
}
'@
    }
    return [Fs06Open2Dpi]::Read()
}

# Reads a part out of a package Excel may still hold open (SaveAs keeps the lock).
function Read-Part([string] $path, [string] $part) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $buffer = New-Object IO.MemoryStream
    $stream.CopyTo($buffer); $stream.Dispose(); $buffer.Position = 0
    $zip = New-Object IO.Compression.ZipArchive($buffer, [IO.Compression.ZipArchiveMode]::Read)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $part }
        if (-not $entry) { throw "part '$part' is not in '$path'" }
        $reader = New-Object IO.StreamReader($entry.Open())
        $text = $reader.ReadToEnd()
        $reader.Dispose()
        return $text
    }
    finally { $zip.Dispose(); $buffer.Dispose() }
}

# The stored reading, and the Normal-style font it is a reading OF. Both come out of the saved
# bytes rather than off the Application object: `Worksheet.StandardHeight` is rounded for display
# (it answers 10.8 where the package says 10.75, and 18.5 where the package says 18.45), and a
# probe that trusted it would have recorded four of the eight readings wrong.
function Read-StoredHeight([string] $path) {
    $sheet = Read-Part $path 'xl/worksheets/sheet1.xml'
    $styles = Read-Part $path 'xl/styles.xml'
    $height = [regex]::Match($sheet, 'defaultRowHeight="([0-9.]+)"')
    if (-not $height.Success) { throw "no sheetFormatPr/@defaultRowHeight in '$path'" }
    return [pscustomobject]@{
        HeightPt = [double]::Parse($height.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture)
        Twips    = [double]::Parse($height.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture) * 20
        Family   = [regex]::Match($styles, '<name val="([^"]+)"').Groups[1].Value
        SizePt   = [regex]::Match($styles, '<sz val="([0-9.]+)"').Groups[1].Value
        Sha256   = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

# One workbook whose Normal cell style is the given family at the given size. The Normal STYLE and
# not a cell's font: FS-01 §6.1 keys the derivation to `cellStyles/cellStyle[@name='Normal']`, and
# a cell-level override does not move sheetFormatPr/@defaultRowHeight at all.
function New-ProbeWorkbook([object] $excel, [string] $family, [double] $sizePt, [string] $path) {
    $workbook = $excel.Workbooks.Add()
    try {
        $normal = $workbook.Styles.Item('Normal')
        $normal.Font.Name = $family
        $normal.Font.Size = $sizePt
        $workbook.SaveAs($path, $XlOpenXMLWorkbook)
    }
    finally {
        try { $workbook.Close($false) } catch { Write-Verbose "close: $_" }
    }
}

# FS-06 §5's derivation, in points, for the vendored Carlito metrics.
function Get-Fs06LineHeightPt([double] $sizePt) {
    return $SummedExtentDu / $UnitsPerEm * $sizePt
}

function Get-Fs06LineHeightPx([double] $sizePt) {
    return [Math]::Ceiling((Get-Fs06LineHeightPt $sizePt) * 96.0 / 72.0)
}

# §7 of the record: the model that reproduces every reading taken so far. Excel stores a whole
# number of device pixels at the display DPI, converted to points and rounded UP to the next twip
# (1/20 pt, which is the unit row heights are stored in). Returns the integer pixel count the
# stored height implies, or $null when no integer count reproduces it — which is the shape of the
# assertion, not a formatting detail: on a 96-dpi display the same model predicts a whole number
# of 96-dpi pixels, i.e. an exact multiple of 0.75 pt, which is what FS-06 §5 assumes.
function Get-DevicePixelFit([double] $heightPt, [int] $dpi) {
    $twips = $heightPt * 20.0
    $twipsPerPixel = 1440.0 / $dpi
    $pixels = [Math]::Round($twips / $twipsPerPixel)
    if ([Math]::Ceiling(($pixels * $twipsPerPixel) - 1e-9) -eq [Math]::Round($twips)) { return [int]$pixels }
    return $null
}

function Invoke-Author {
    $dpi = Get-DisplayDpi
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    Write-Host ''
    Write-Host "=== author — eight Normal-style sizes, Calibri, display DPI $dpi ===" -ForegroundColor Cyan

    $excel = $null
    try {
        $excel = New-Excel
        Write-Host ("Excel {0} build {1}; AutomationSecurity {2}" -f $excel.Version, $excel.Build, $excel.AutomationSecurity)
        foreach ($probe in $Open2Sizes) {
            $path = Join-Path $OutDir $probe.File
            New-ProbeWorkbook $excel 'Calibri' $probe.SizePt $path
            $stored = Read-StoredHeight $path
            Write-Host ("{0,2} pt -> defaultRowHeight={1,7} pt ({2,5} twips)  normal={3}/{4}  sha256={5}" -f `
                    $probe.SizePt, $stored.HeightPt, $stored.Twips, $stored.Family, $stored.SizePt, $stored.Sha256)
        }
    }
    finally { Stop-Excel $excel }

    Write-Host ''
    Write-Host "Promote into $FixtureDir by hand — oracle-output/ is gitignored (FS-13; URS SEC-07)." -ForegroundColor Yellow
}

function Invoke-Read {
    $dpi = Get-DisplayDpi
    Write-Host ''
    Write-Host '=== read — the committed evidence, re-derived from the fixture bytes ===' -ForegroundColor Cyan
    Write-Host "This box's display DPI is $dpi. The readings were TAKEN at 168 dpi (record §6; §7 is why it matters)."
    Write-Host ''
    Write-Host ('{0,6} {1,10} {2,7} {3,12} {4,7} {5,10} {6,8} {7,8}' -f `
            'sizePt', 'ExcelPt', 'twips', 'lineHeightPt', 'lhPx96', 'ExcelPx96', 'padPx96', 'devPx168')

    $pads = @()
    foreach ($probe in $Open2Sizes) {
        $sizePt = $probe.SizePt
        $path = Join-Path $FixtureDir $probe.File
        $stored = Read-StoredHeight $path
        if ($stored.Family -ne 'Calibri' -or [double]$stored.SizePt -ne [double]$sizePt) {
            throw "$($probe.File): Normal style is $($stored.Family)/$($stored.SizePt), expected Calibri/$sizePt"
        }
        $linePx = Get-Fs06LineHeightPx $sizePt
        $excelPx96 = $stored.HeightPt / 0.75
        $pad = $excelPx96 - $linePx
        $pads += $pad
        $devPx = Get-DevicePixelFit $stored.HeightPt 168
        Write-Host ('{0,6} {1,10} {2,7} {3,12:F6} {4,7} {5,10:F4} {6,8:F4} {7,8}' -f `
                $sizePt, $stored.HeightPt, $stored.Twips, (Get-Fs06LineHeightPt $sizePt), $linePx, $excelPx96, $pad, `
            $(if ($null -eq $devPx) { 'NO FIT' } else { $devPx }))
    }

    $spread = ($pads | Measure-Object -Maximum).Maximum - ($pads | Measure-Object -Minimum).Minimum
    Write-Host ''
    Write-Host ("padPx96 spread across the eight sizes: {0:F4} px. A constant padding would be 0." -f $spread)
    Write-Host 'ROW_PADDING_PX = 2 is what ships and is NOT refitted from these readings: they were'
    Write-Host 'taken at 168 dpi, where FS-06 §5''s 96-dpi pixel grid is not the grid Excel rounded on.'
}

function Invoke-Fonts {
    $dpi = Get-DisplayDpi
    $dir = Join-Path $OutDir 'fonts'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Write-Host ''
    Write-Host "=== fonts — cross-family control, display DPI $dpi ===" -ForegroundColor Cyan

    $excel = $null
    try {
        $excel = New-Excel
        Write-Host ('{0,-16} {1,6} {2,10} {3,7} {4,9}' -f 'family', 'sizePt', 'ExcelPt', 'twips', "devPx@$dpi")
        foreach ($family in $ControlFamilies) {
            foreach ($sizePt in $ControlSizes) {
                $path = Join-Path $dir ('{0}-{1}pt.xlsx' -f ($family -replace ' ', '_'), $sizePt)
                New-ProbeWorkbook $excel $family $sizePt $path
                $stored = Read-StoredHeight $path
                if ($stored.Family -ne $family) {
                    Write-Warning "$family at $sizePt pt: Excel stored Normal font '$($stored.Family)' — family not installed?"
                }
                $devPx = Get-DevicePixelFit $stored.HeightPt $dpi
                Write-Host ('{0,-16} {1,6} {2,10} {3,7} {4,9}' -f $family, $sizePt, $stored.HeightPt, $stored.Twips, `
                    $(if ($null -eq $devPx) { 'NO FIT' } else { $devPx }))
            }
        }
    }
    finally { Stop-Excel $excel }

    Write-Host ''
    Write-Host 'Read the Arial and Times New Roman rows together. Both state hhea 1854/-434/67 and' -ForegroundColor Yellow
    Write-Host '1825/-443/87 over a 2048 em — summed extent 2355 design units for BOTH, so FS-06 §5' -ForegroundColor Yellow
    Write-Host 'derives ONE line height for them and any padding rule must give them one height.' -ForegroundColor Yellow
    Write-Host 'Excel does not. That is a statement about the rule''s shape, not about its constant.' -ForegroundColor Yellow
}

switch ($Verb) {
    'author' { Invoke-Author }
    'read' { Invoke-Read }
    'fonts' { Invoke-Fonts }
    'all' { Invoke-Author; Invoke-Read; Invoke-Fonts }
}
