#Requires -Version 7
<#
.SYNOPSIS
    FS-03 OPEN-1 oracle probe — Excel's Maximum Digit Width for the Normal cell style's font.

.DESCRIPTION
    FS-03 §2.1 stores column widths in units of 1/256 of the MDW of the Normal font, "measured in
    pixels at 96 dpi", and shipped a calibration table whose only row was the one §2.1 step 2 prints
    (Calibri 11 regular -> 7 px) until this driver's sweep grew it to 126. OPEN-1's discovery task is
    that sweep: "Collect Excel-written files with Normal = Arial 10, Times 12, Aptos 11, Calibri 11
    (+bold variants); derive Excel's MDW from stored widths of known-char columns; diff against §2.1
    step 3; extend the calibration table."

    This driver is that sweep, and it has a problem the task does not anticipate, which is why it
    has four verbs rather than one.

    THE 96-DPI PROBLEM. Excel does not measure the Normal font at 96 dpi. It measures it at the
    DISPLAY's dpi, in whole DEVICE pixels — the same finding FS-06 OPEN-2 made for row heights, in
    the same place. On a 168-dpi display Calibri 11 pt comes out 13 device px (7.4286 px at 96 dpi)
    and NOT the 7 §2.1 prints, and no arithmetic recovers 7 from 13: GDI hints per ppem, so a
    device reading is not a scaled 96-dpi reading. A rig whose display is scaled therefore cannot
    answer OPEN-1 by authoring alone, and nothing about that is fixable in Excel — the process-level
    DPI compatibility layer (`__COMPAT_LAYER=DPIUNAWARE`) is applied and ignored, because Excel
    reads the monitor's effective dpi rather than its own process context.

    WHAT THIS DRIVER DOES INSTEAD. Excel stays the oracle; GDI becomes the instrument, and the
    instrument is calibrated against the oracle before it is read.

      author     Authors one workbook per (family, size, bold) in desktop Excel over COM, each with
                 seven columns typed to exact character widths, saves it, and derives Excel's MDW
                 and padding IN DEVICE PIXELS two independent ways: from `Range.Width` (points) and
                 by inverting §2.2's reverse formula over the stored `cols/col/@width`. Needs Excel.
      calibrate  For every cell `author` measured, reads GDI's own max digit advance at the SAME em
                 pixel height Excel had, and reports agreement. This is the step that earns the
                 right to read GDI at 96 dpi: if GDI reproduces Excel on every cell at the display's
                 dpi, then GDI is the function Excel applies, and reading it at another dpi is a
                 measurement rather than an inference. Needs the `author` run's output.
      measure    Reads the instrument at 96 dpi: GDI's max digit advance at `MulDiv(sizePt, 96, 72)`
                 px per em. This is the table FS-03 §2.1 step 2 holds. Needs no Excel, so the
                 arithmetic is checkable on any Windows box. Its two controls are the readings that
                 already exist independently of it: Calibri 11 regular must read 7 (FS-03 §2.1 step
                 2) and Arial 10 regular must read 7 (the same value the compat report's About-sheet
                 finding attributes to Excel).
      read       Re-derives the committed evidence from the promoted fixture bytes, with no Excel in
                 the loop.
      absent     The one reading decision §2 of the record asks the rig to settle: author a workbook
                 whose Normal font is a family the machine does not have, and read whether the
                 stored widths are the fallback face's.

    Record: the unpublished oracle-probe record FS-03-open-1-mdw.

.NOTES
    `measure` is the only verb whose output reaches `src/`. `author` and `calibrate` are what make
    it admissible, and a `measure` table quoted without a `calibrate` run behind it on the same box
    is a font measurement with no Excel in its provenance — which is what §2.1 step 3 already does,
    and the reason the calibration table exists is that step 3 is not what Excel did.

    Aptos and Aptos Narrow are NOT measurable here and the driver says so rather than guessing:
    they are Office cloud fonts on this machine (present under
    `%LOCALAPPDATA%\Microsoft\FontCache\4\CloudFonts\`, absent from the system font set), so GDI
    resolves both to Arial. `calibrate` reports the substituted face beside every reading and
    `measure` refuses to emit a row for a family GDI did not resolve.

    Not a member of `rendlio.sln`: it is a COM driver plus a GDI P/Invoke, and the numbers in the
    record were produced by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-open-1-mdw.ps1 -Verb measure

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-open-1-mdw.ps1 -Verb author -Families Calibri,Arial
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'calibrate', 'measure', 'read', 'absent', 'all')]
    [string] $Verb = 'all',

    # Narrow the matrix — the full one is 126 workbooks and Excel is the slow part.
    #
    # PASS THESE THROUGH -Command, NOT -File. `pwsh -File … -Sizes 10,11` hands the binder the single
    # string "10,11", and [int[]] parses that as the one number 1011 with the comma read as a group
    # separator — a run that measures 1011 pt and labels it nothing. `pwsh -File … -Sizes 10 11` binds
    # 10 and drops 11. Only `pwsh -Command "& ./fs03-open-1-mdw.ps1 -Sizes 10,11"` binds two sizes.
    # `-Verb all`, the documented re-take, takes neither parameter and is unaffected.
    [string[]] $Families,
    [int[]] $Sizes,

    # Where `author` writes. The default is the gitignored `oracle-output/`, which is right for the
    # 118 workbooks that stay there — but NOT for the eight that get promoted into `spec/fixtures/`,
    # because Excel writes the saving directory into `xl/workbook.xml` as an `x15ac:absPath`. A
    # checkout under a path that names something internal then ships that name inside a committed
    # fixture, which is the one thing a probe input must not smuggle. Author the promoted eight
    # somewhere neutral and short.
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$FixtureDir = Join-Path $RepoRoot 'spec/fixtures/LAY/mdw-probes'
$OutDir = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $RepoRoot 'oracle-output/FS-03-open-1' }
$ReadingsPath = Join-Path $OutDir 'excel-readings.json'

# The nine families and seven sizes the sweep covers. OPEN-1's own row names four families —
# Arial 10, Times 12, Aptos 11, Calibri 11 — and those four are the ones promoted to committed
# fixtures; the other five are the control that says whether MDW is a per-family constant or a
# function a formula could replace the table with. Segoe UI, Verdana and Century Gothic are in the
# list because they are the three non-Office families the corpus' Normal styles actually name;
# Cambria is FS-06 §3's mapped serif.
$AllFamilies = @(
    'Calibri'
    'Aptos'
    'Aptos Narrow'
    'Arial'
    'Segoe UI'
    'Verdana'
    'Century Gothic'
    'Times New Roman'
    'Cambria'
)

# 8..14 pt: the band real Normal styles sit in. Below 8 the corpus has nothing, above 14 a Normal
# font is a design choice rather than a default.
$AllSizes = @(8, 9, 10, 11, 12, 13, 14)

# The exact character widths typed into each probe column. Spread rather than adjacent so that a
# dragged (rather than typed) width shows up as a per-column disagreement instead of averaging away.
$ProbeChars = @(1, 2, 5, 8, 10, 20, 50)

# The four (family, size) pairs FS-03 OPEN-1's own discovery task names, each with its bold
# variant. These are the eight workbooks promoted out of `oracle-output/` into `spec/fixtures/`,
# and the file name each is promoted as.
#
# Calibri 11 regular is promoted as the bare `input.xlsx`, which is the name the LAY fixture
# machinery requires of a fixture directory and which that cell has the better claim to anyway: it
# is the row §2.1 step 2 already printed, the one §2.2's and §2.3's worked examples are built on,
# and the control the whole run had to reproduce before any other reading could be believed.
$PromotedCells = @(
    [pscustomobject]@{ Family = 'Arial'; SizePt = 10; Bold = $false; File = 'input-arial-10.xlsx' }
    [pscustomobject]@{ Family = 'Arial'; SizePt = 10; Bold = $true; File = 'input-arial-10-bold.xlsx' }
    [pscustomobject]@{ Family = 'Times New Roman'; SizePt = 12; Bold = $false; File = 'input-times-new-roman-12.xlsx' }
    [pscustomobject]@{ Family = 'Times New Roman'; SizePt = 12; Bold = $true; File = 'input-times-new-roman-12-bold.xlsx' }
    [pscustomobject]@{ Family = 'Aptos'; SizePt = 11; Bold = $false; File = 'input-aptos-11.xlsx' }
    [pscustomobject]@{ Family = 'Aptos'; SizePt = 11; Bold = $true; File = 'input-aptos-11-bold.xlsx' }
    [pscustomobject]@{ Family = 'Calibri'; SizePt = 11; Bold = $false; File = 'input.xlsx' }
    [pscustomobject]@{ Family = 'Calibri'; SizePt = 11; Bold = $true; File = 'input-calibri-11-bold.xlsx' }
)

# The family used for the `absent` verb. Not a typo of a real face and not a plausible one: the
# question is what Excel does when the Normal style names something it cannot resolve at all.
$AbsentFamily = 'Rendlio Probe No Such Face'

# --- FS-13 §2.2 pinned settings, and the SaveAs format constant.
$MsoAutomationSecurityForceDisable = 3
$XlOpenXMLWorkbook = 51

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's.
$script:PreexistingExcel = @()

function Get-Cells {
    $families = if ($Families) { $Families } else { $AllFamilies }
    $sizes = if ($Sizes) { $Sizes } else { $AllSizes }
    foreach ($family in $families) {
        foreach ($sizePt in $sizes) {
            foreach ($bold in @($false, $true)) {
                [pscustomobject]@{ Family = $family; SizePt = $sizePt; Bold = $bold }
            }
        }
    }
}

function Get-CellSlug([object] $cell) {
    return ('{0}-{1}{2}' -f ($cell.Family -replace ' ', '-').ToLowerInvariant(), $cell.SizePt,
        $(if ($cell.Bold) { '-bold' } else { '' }))
}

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
    # take the operator's unsaved workbooks with it.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

# The display dpi Excel measures in. Read from a DPI-AWARE context on purpose: PowerShell is
# DPI-unaware and its own GetDeviceCaps answers a virtualised 96 on any scaled display, which is
# the reading that would make this probe look like it ran at 96 dpi when it did not.
function Get-DisplayDpi {
    if (-not ('Fs03Open1Dpi' -as [type])) {
        Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Fs03Open1Dpi {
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
    return [Fs03Open1Dpi]::Read()
}

# GDI's own max digit advance, in whole pixels, for a font of `emPx` pixels per em. The instrument.
#
# `lfHeight` is negative, which is GDI for "this is the character (em) height" rather than the cell
# height, and it is in DEVICE pixels — so the reading is a function of the em pixel height alone and
# of no display. That is the whole reason this route exists: it lets the same instrument be read at
# the dpi Excel had (to calibrate it) and at the 96 dpi FS-03 §2.1 defines MDW in.
#
# The resolved face is returned beside the advance because GDI substitutes silently: a family the
# system font set does not carry answers with some other face's metrics under the requested name,
# and a reading taken without checking would be a measurement of Arial filed under Aptos.
function Measure-GdiMaxDigitPx([string] $family, [int] $emPx, [bool] $bold, [ref] $resolvedFace) {
    if (-not ('Fs03Open1Gdi' -as [type])) {
        Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Fs03Open1Gdi {
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic,
    uint underline, uint strikeout, uint charset, uint outPrec, uint clipPrec, uint quality,
    uint pitch, string face);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  static extern bool GetCharWidth32W(IntPtr hdc, uint first, uint last, [Out] int[] buffer);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  static extern int GetTextFaceW(IntPtr hdc, int count, StringBuilder face);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  public static extern int AddFontResourceExW(string file, uint flags, IntPtr reserved);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
  public static extern bool RemoveFontResourceExW(string file, uint flags, IntPtr reserved);

  public static int MaxDigit(string family, int emPx, bool bold, out string resolvedFace) {
    IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
    IntPtr font = CreateFontW(-emPx, 0, 0, 0, bold ? 700 : 400, 0, 0, 0,
      1 /* DEFAULT_CHARSET */, 0, 0, 0, 0, family);
    IntPtr previous = SelectObject(dc, font);
    int[] widths = new int[10];
    GetCharWidth32W(dc, 0x30, 0x39, widths);
    StringBuilder face = new StringBuilder(64);
    GetTextFaceW(dc, 64, face);
    resolvedFace = face.ToString();
    SelectObject(dc, previous);
    DeleteObject(font);
    DeleteDC(dc);
    int max = 0;
    foreach (int width in widths) { if (width > max) { max = width; } }
    return max;
  }
}
'@
    }

    $face = ''
    $advance = [Fs03Open1Gdi]::MaxDigit($family, $emPx, $bold, [ref] $face)
    $resolvedFace.Value = $face
    return $advance
}

# The em height in whole pixels a `sizePt` font has at `dpi` — GDI's own MulDiv, which is what
# Excel passes to CreateFont. Rounds half away from zero, so 11 pt at 96 dpi is 15 px and not 14.
function Get-EmPixels([double] $sizePt, [int] $dpi) {
    return [int][Math]::Floor((($sizePt * $dpi) / 72.0) + 0.5)
}

# Office's cloud-font cache, made visible to THIS PROCESS ONLY.
#
# Aptos and Aptos Narrow are the Normal font of every workbook current Excel creates, and on this
# machine they are not in the system font set at all: Office keeps them under
# `%LOCALAPPDATA%\Microsoft\FontCache\4\CloudFonts\`, where Excel reaches them and GDI does not.
# Without this the instrument answers `Arial` for both and the sweep's two most important families
# are unmeasurable.
#
# `FR_PRIVATE` is the whole point. The faces become available to this process and to nothing else:
# no file is copied, no font is installed, `C:\WINDOWS\Fonts` is untouched, and the font-list hash
# FS-13 §2.1 registers for this rig — the row that makes a font install a detectable event rather
# than a silent re-baseline — cannot move. They are removed again in a `finally`.
#
# The bytes are Excel's own copies, which is what makes the reading admissible: the instrument is
# measuring the same file the oracle measured, and `calibrate` proves it cell by cell.
$script:PrivateFonts = @()

function Register-CloudFonts {
    $FR_PRIVATE = 0x10
    $root = Join-Path $env:LOCALAPPDATA 'Microsoft\FontCache\4\CloudFonts'
    if (-not (Test-Path -LiteralPath $root)) { return @() }

    # Load the whole cache rather than a guessed file name: the files are content-addressed
    # (`26205970649.ttf`), so which one is "Aptos Regular" is a property of the name table and not
    # of the path, and GDI picks the face by family + weight once they are all present.
    $added = @()
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Filter '*.ttf' -ErrorAction SilentlyContinue) {
        if ([Fs03Open1Gdi]::AddFontResourceExW($file.FullName, $FR_PRIVATE, [IntPtr]::Zero) -gt 0) {
            $added += $file.FullName
        }
    }
    $script:PrivateFonts = $added
    return $added
}

function Unregister-CloudFonts {
    $FR_PRIVATE = 0x10
    foreach ($file in $script:PrivateFonts) {
        [void][Fs03Open1Gdi]::RemoveFontResourceExW($file, $FR_PRIVATE, [IntPtr]::Zero)
    }
    $script:PrivateFonts = @()
}

# Forces the P/Invoke type to exist before Register-CloudFonts reaches for it.
function Initialize-Gdi {
    $face = ''
    [void](Measure-GdiMaxDigitPx 'Arial' 16 $false ([ref] $face))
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

# Everything the saved bytes say about one probe workbook: the Normal font Excel actually recorded,
# and the stored width of each of the seven typed columns.
function Read-StoredWidths([string] $path) {
    $sheet = Read-Part $path 'xl/worksheets/sheet1.xml'
    $styles = Read-Part $path 'xl/styles.xml'

    $widths = @{}
    foreach ($match in [regex]::Matches($sheet, '<col ([^>]*)/>')) {
        $attributes = $match.Groups[1].Value
        $min = [int][regex]::Match($attributes, 'min="([0-9]+)"').Groups[1].Value
        $max = [int][regex]::Match($attributes, 'max="([0-9]+)"').Groups[1].Value
        $width = [double]::Parse(
            [regex]::Match($attributes, 'width="([0-9.]+)"').Groups[1].Value,
            [Globalization.CultureInfo]::InvariantCulture)
        for ($column = $min; $column -le $max; $column++) { $widths[$column] = $width }
    }

    # Font 0 is the Normal style's, and setting `Styles("Normal").Font` is what rewrites it — so the
    # slope is read out of the FIRST `<font>` element rather than off the COM object. Without this
    # read-back a bold row would be indistinguishable from a bold flag Excel silently dropped, and
    # every bold reading in the sweep would be a second copy of its regular one.
    $font0 = [regex]::Match($styles, '<font>.*?</font>', [Text.RegularExpressions.RegexOptions]::Singleline).Value

    return [pscustomobject]@{
        Widths          = $widths
        Bold            = $font0.Contains('<b/>')
        Family          = [regex]::Match($styles, '<name val="([^"]+)"').Groups[1].Value
        SizePt          = [regex]::Match($styles, '<sz val="([0-9.]+)"').Groups[1].Value
        DefaultColWidth = [regex]::Match($sheet, 'defaultColWidth="([0-9.]+)"').Groups[1].Value
        BaseColWidth    = [regex]::Match($sheet, 'baseColWidth="([0-9]+)"').Groups[1].Value
        Sha256          = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

# Excel's MDW and padding, in DEVICE pixels at `dpi`, from the point widths it reports for columns
# of known character counts.
#
# `Range.Width` is in points and Excel's own model is `pixels = chars * MDW + padding`, so the slope
# of (chars -> device pixels) IS the MDW and the intercept IS the padding — both whole numbers when
# the readings are Excel's own, and a fractional one is the signal that something in the column set
# was not typed. Two points would do; every pair is checked instead, because a single pair cannot
# tell a wrong MDW from a wrong padding.
function Get-ExcelMdwFromPoints([double[]] $pointWidths, [int[]] $chars, [int] $dpi) {
    $devicePixels = @()
    for ($i = 0; $i -lt $chars.Count; $i++) {
        $devicePixels += $pointWidths[$i] * $dpi / 72.0
    }

    $slope = ($devicePixels[-1] - $devicePixels[0]) / ($chars[-1] - $chars[0])
    $intercept = $devicePixels[0] - ($chars[0] * $slope)

    $residual = 0.0
    for ($i = 0; $i -lt $chars.Count; $i++) {
        $predicted = ($chars[$i] * $slope) + $intercept
        $residual = [Math]::Max($residual, [Math]::Abs($predicted - $devicePixels[$i]))
    }

    return [pscustomobject]@{
        MdwDevicePx      = $slope
        PaddingDevicePx  = $intercept
        MaxResidualPx    = $residual
        DevicePixels     = $devicePixels
    }
}

# The same two numbers taken the way §3 of the record specifies — by inverting §2.2's reverse
# formula over the STORED widths, with no Excel object in the loop.
#
# `width = Truncate((chars * MDW + pad) / MDW * 256) / 256`, and `chars * MDW / MDW * 256` is exactly
# `chars * 256`, so `width - chars = Truncate(256 * pad / MDW) / 256` — independent of `chars`. That
# identity is the self-check the record asks for: every column must give the same difference, and a
# set that does not was dragged rather than typed.
function Get-StoredWidthDelta([hashtable] $widths, [int[]] $chars) {
    $deltas = @()
    for ($i = 0; $i -lt $chars.Count; $i++) {
        $deltas += $widths[$i + 1] - $chars[$i]
    }
    $spread = ($deltas | Measure-Object -Maximum).Maximum - ($deltas | Measure-Object -Minimum).Minimum
    return [pscustomobject]@{
        Delta       = $deltas[0]
        DeltaBy256  = [int][Math]::Round($deltas[0] * 256)
        Spread      = $spread
    }
}

function New-MdwProbeWorkbook([object] $excel, [object] $cell, [string] $path) {
    $workbook = $excel.Workbooks.Add()
    try {
        # The Normal STYLE and not a cell's font: FS-03 §2.1 step 1 keys the MDW to
        # `cellStyles/cellStyle[@builtinId="0"]`, and a cell-level override moves no column.
        $normal = $workbook.Styles.Item('Normal')
        $normal.Font.Name = $cell.Family
        $normal.Font.Size = $cell.SizePt
        $normal.Font.Bold = $cell.Bold

        $sheet = $workbook.Worksheets.Item(1)
        for ($i = 0; $i -lt $ProbeChars.Count; $i++) {
            $sheet.Columns.Item($i + 1).ColumnWidth = $ProbeChars[$i]
        }

        # Read the point widths BEFORE saving: they are Excel's own resolved geometry and the
        # primary reading. The stored widths are the second, independent one.
        $pointWidths = @()
        for ($i = 0; $i -lt $ProbeChars.Count; $i++) {
            $pointWidths += [double]$sheet.Columns.Item($i + 1).Width
        }
        $standardWidth = [double]$sheet.StandardWidth

        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        $workbook.SaveAs($path, $XlOpenXMLWorkbook)

        return [pscustomobject]@{ PointWidths = $pointWidths; StandardWidth = $standardWidth }
    }
    finally {
        try { $workbook.Close($false) } catch { Write-Verbose "close: $_" }
    }
}

function Invoke-Author {
    $dpi = Get-DisplayDpi
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    Write-Host ''
    Write-Host "=== author — Excel authors the matrix, display dpi $dpi ===" -ForegroundColor Cyan
    Write-Host 'MDW and padding are in DEVICE pixels at that dpi. FS-03 §2.1 wants 96; see `measure`.'
    Write-Host ''

    $readings = @()
    $excel = $null
    try {
        $excel = New-Excel
        Write-Host ("Excel {0} build {1}; AutomationSecurity {2}" -f $excel.Version, $excel.Build, $excel.AutomationSecurity)
        Write-Host ''
        Write-Host ('{0,-18} {1,4} {2,5} {3,8} {4,8} {5,9} {6,9} {7,7}' -f `
                'family', 'size', 'bold', 'mdwDev', 'padDev', 'residual', 'storedD*256', 'spread')

        foreach ($cell in Get-Cells) {
            $promoted = $PromotedCells | Where-Object {
                $_.Family -eq $cell.Family -and $_.SizePt -eq $cell.SizePt -and $_.Bold -eq $cell.Bold
            } | Select-Object -First 1

            # A promoted cell is written under the name it is committed as, so that promoting is a
            # copy rather than a rename — a rename is where a file ends up under the wrong family.
            $path = Join-Path $OutDir $(
                if ($promoted) { $promoted.File } else { 'input-{0}.xlsx' -f (Get-CellSlug $cell) })
            $authored = New-MdwProbeWorkbook $excel $cell $path
            $stored = Read-StoredWidths $path
            $fromPoints = Get-ExcelMdwFromPoints $authored.PointWidths $ProbeChars $dpi
            $fromStored = Get-StoredWidthDelta $stored.Widths $ProbeChars

            if ($stored.Family -ne $cell.Family) {
                Write-Warning ("$($cell.Family) $($cell.SizePt)pt: Excel recorded Normal font " +
                    "'$($stored.Family)' — the workbook does not name the family asked for.")
            }

            if ($stored.Bold -ne $cell.Bold) {
                throw ("$($cell.Family) $($cell.SizePt)pt: asked for bold=$($cell.Bold) and the saved " +
                    "styles.xml font record says bold=$($stored.Bold) — the slope did not take, so this " +
                    'reading is not the one it claims to be.')
            }

            Write-Host ('{0,-18} {1,4} {2,5} {3,8:F4} {4,8:F4} {5,9:F4} {6,9} {7,7:F6}' -f `
                    $cell.Family, $cell.SizePt, $cell.Bold, $fromPoints.MdwDevicePx, $fromPoints.PaddingDevicePx,
                $fromPoints.MaxResidualPx, $fromStored.DeltaBy256, $fromStored.Spread)

            $readings += [pscustomobject]@{
                family          = $cell.Family
                sizePt          = $cell.SizePt
                bold            = $cell.Bold
                dpi             = $dpi
                emPxAtDpi       = Get-EmPixels $cell.SizePt $dpi
                mdwDevicePx     = $fromPoints.MdwDevicePx
                paddingDevicePx = $fromPoints.PaddingDevicePx
                maxResidualPx   = $fromPoints.MaxResidualPx
                storedDeltaBy256 = $fromStored.DeltaBy256
                storedSpread    = $fromStored.Spread
                storedFamily    = $stored.Family
                standardWidth   = $authored.StandardWidth
                sha256          = $stored.Sha256
                file            = [IO.Path]::GetFileName($path)
            }
        }
    }
    finally { Stop-Excel $excel }

    $readings | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ReadingsPath -Encoding utf8NoBOM
    Write-Host ''
    Write-Host "Wrote $($readings.Count) readings to $ReadingsPath" -ForegroundColor Yellow
    Write-Host 'Promote the eight OPEN-1 cells into spec/fixtures/LAY/mdw-probes/ by hand —'
    Write-Host 'oracle-output/ is gitignored (FS-13; URS SEC-07).'
}

function Invoke-Calibrate {
    if (-not (Test-Path -LiteralPath $ReadingsPath)) {
        throw "no $ReadingsPath — run `-Verb author` on a box with desktop Excel first."
    }

    $dpi = Get-DisplayDpi
    $readings = Get-Content -LiteralPath $ReadingsPath -Raw | ConvertFrom-Json

    Initialize-Gdi
    $cloud = Register-CloudFonts
    try {

    Write-Host ''
    Write-Host '=== calibrate — GDI against Excel, cell by cell, at the dpi Excel measured in ===' -ForegroundColor Cyan
    Write-Host 'Every row must agree. A disagreement means GDI is not the function Excel applies for'
    Write-Host 'that face, and `measure` may not speak for it.'
    Write-Host "Office cloud fonts loaded process-privately: $($cloud.Count) file(s)."
    Write-Host ''
    Write-Host ('{0,-18} {1,4} {2,5} {3,6} {4,8} {5,8} {6,-18} {7}' -f `
            'family', 'size', 'bold', 'emPx', 'excel', 'gdi', 'gdiFace', 'verdict')

    $agree = 0
    $disagree = @()
    foreach ($reading in $readings) {
        if ($reading.dpi -ne $dpi) {
            throw ("the readings were taken at $($reading.dpi) dpi and this display is $dpi — " +
                'calibration compares the instrument against the oracle at ONE dpi.')
        }

        $face = ''
        $gdi = Measure-GdiMaxDigitPx $reading.family $reading.emPxAtDpi ([bool]$reading.bold) ([ref] $face)
        $excelMdw = [Math]::Round($reading.mdwDevicePx, 6)
        $substituted = -not [string]::Equals($face, $reading.family, 'OrdinalIgnoreCase')
        $agrees = ([Math]::Abs($excelMdw - $gdi) -lt 1e-6)

        $verdict = if ($substituted -and $agrees) { 'agree (GDI SUBSTITUTED)' }
        elseif ($substituted) { 'DISAGREE (GDI SUBSTITUTED)' }
        elseif ($agrees) { 'agree' }
        else { 'DISAGREE' }

        if ($agrees) { $agree++ } else { $disagree += $reading }

        Write-Host ('{0,-18} {1,4} {2,5} {3,6} {4,8:F4} {5,8} {6,-18} {7}' -f `
                $reading.family, $reading.sizePt, $reading.bold, $reading.emPxAtDpi, $excelMdw, $gdi, $face, $verdict)
    }

    Write-Host ''
    Write-Host ("$agree of $($readings.Count) cells agree.") -ForegroundColor $(if ($disagree.Count -eq 0) { 'Green' } else { 'Red' })
    if ($disagree.Count -gt 0) {
        Write-Host 'Disagreeing cells may NOT take a calibration row from `measure`:' -ForegroundColor Red
        foreach ($cell in $disagree) {
            Write-Host ("  {0} {1} pt bold={2}: Excel {3}, GDI differs" -f $cell.family, $cell.sizePt, $cell.bold, $cell.mdwDevicePx)
        }
    }

    }
    finally { Unregister-CloudFonts }
}

function Invoke-Measure {
    Initialize-Gdi
    $cloud = Register-CloudFonts
    try {
        Write-Host ''
        Write-Host '=== measure — the instrument read at 96 dpi: the FS-03 §2.1 step 2 table ===' -ForegroundColor Cyan
        Write-Host 'Controls: Calibri 11 regular must be 7 (FS-03 §2.1 step 2 prints it) and Arial 10'
        Write-Host 'regular must be 7. Both are readings taken elsewhere, so a run that misses either is'
        Write-Host 'not measuring what this table is for.'
        Write-Host "Office cloud fonts loaded process-privately: $($cloud.Count) file(s)."
        Write-Host ''
        Write-Host ('{0,-18} {1,5} {2,5} {3,6} {4,7} {5,-18}' -f 'family', 'size', 'bold', 'emPx96', 'mdwPx96', 'gdiFace')

        $rows = @()
        foreach ($cell in Get-Cells) {
            $emPx = Get-EmPixels $cell.SizePt 96
            $face = ''
            $mdw = Measure-GdiMaxDigitPx $cell.Family $emPx ([bool]$cell.Bold) ([ref] $face)
            $substituted = -not [string]::Equals($face, $cell.Family, 'OrdinalIgnoreCase')

            Write-Host ('{0,-18} {1,5} {2,5} {3,6} {4,7} {5,-18} {6}' -f `
                    $cell.Family, $cell.SizePt, $cell.Bold, $emPx, $mdw, $face,
                $(if ($substituted) { 'NOT MEASURED — GDI substituted' } else { '' }))

            if (-not $substituted) {
                $rows += [pscustomobject]@{ Family = $cell.Family; SizePt = $cell.SizePt; Bold = $cell.Bold; MdwPx = $mdw }
            }
        }

        $face = ''
        $calibri = Measure-GdiMaxDigitPx 'Calibri' (Get-EmPixels 11 96) $false ([ref] $face)
        $arial = Measure-GdiMaxDigitPx 'Arial' (Get-EmPixels 10 96) $false ([ref] $face)
        Write-Host ''
        Write-Host ("control: Calibri 11 regular = $calibri (must be 7); Arial 10 regular = $arial (must be 7)") `
            -ForegroundColor $(if ($calibri -eq 7 -and $arial -eq 7) { 'Green' } else { 'Red' })
        Write-Host ("$($rows.Count) measurable rows of $((Get-Cells | Measure-Object).Count) cells.")

        # The same table again, shaped as the `Add(...)` calls `MdwCalibration.BuildRows` is made of,
        # so the transcription into C# is a copy rather than a retype — one line per family, seven
        # regular readings then seven bold, aligned the way the committed file aligns them. A family
        # whose bold readings all equal its regular ones is still emitted as two arrays: FS-03 §2.1
        # step 2's key is a four-tuple, and a bold Normal font that took step 3's measurement instead
        # would be a different number.
        #
        # The arrays are POSITIONAL over `MdwCalibration.CalibratedSizesPt`, which is 8..14 pt, so a
        # cell this run could not measure may NOT be quietly dropped out of one: the readings behind
        # it would shift by a size each and the shift would read as a measurement. A family with a
        # hole in it is therefore named rather than emitted — an unlisted family takes §2.1 step 3's
        # own measurement, which is the honest answer for a cell no rig read — and a run narrowed
        # with -Sizes emits nothing at all, because every line it could print would be positional
        # over a different size list than the engine's.
        Write-Host ''
        Write-Host '--- as MdwCalibration.BuildRows ---' -ForegroundColor Cyan
        $sizesEmitted = if ($Sizes) { $Sizes } else { $AllSizes }
        $familiesEmitted = if ($Families) { $Families } else { $AllFamilies }
        if ((@($sizesEmitted) -join ',') -ne '8,9,10,11,12,13,14') {
            Write-Host ('NOT EMITTED: the engine indexes these arrays by CalibratedSizesPt = 8, 9, 10, ' +
                "11, 12, 13, 14 pt and this run measured $(@($sizesEmitted) -join ', '). " +
                'Re-run without -Sizes for lines that can be pasted.') -ForegroundColor Yellow
        }
        else {
            $measured = @{}
            foreach ($row in $rows) { $measured["$($row.Family)|$($row.SizePt)|$($row.Bold)"] = $row.MdwPx }

            Write-Host '        //                        8   9  10  11  12  13  14 pt'
            foreach ($family in $familiesEmitted) {
                $regularPx = [System.Collections.Generic.List[int]]::new()
                $boldPx = [System.Collections.Generic.List[int]]::new()
                $holes = [System.Collections.Generic.List[string]]::new()
                foreach ($sizePt in $sizesEmitted) {
                    foreach ($isBold in @($false, $true)) {
                        $key = "$family|$sizePt|$isBold"
                        if (-not $measured.ContainsKey($key)) {
                            $holes.Add(('{0} pt{1}' -f $sizePt, $(if ($isBold) { ' bold' } else { '' })))
                        }
                        elseif ($isBold) { $boldPx.Add([int] $measured[$key]) }
                        else { $regularPx.Add([int] $measured[$key]) }
                    }
                }

                if ($holes.Count -gt 0) {
                    Write-Host ('        // NOT EMITTED — {0}: {1} not measured on this box.' -f `
                            $family, ($holes -join ', ')) -ForegroundColor Yellow
                    continue
                }

                # `Add("<family>", ` padded to the committed file's column with a filler comment. The
                # two long family names overrun it and take the minimal `/**/`, which is what the
                # file does with them too.
                $prefix = '        Add("{0}", ' -f $family
                $pad = 33 - $prefix.Length
                $filler = if ($pad -ge 4) { '/*' + (' ' * ($pad - 4)) + '*/' } else { '/**/' }
                Write-Host ('{0}{1} [{2}], [{3}]);' -f `
                        $prefix, $filler, ($regularPx -join ', '), ($boldPx -join ', '))
            }
        }
    }
    finally { Unregister-CloudFonts }
}

function Invoke-Read {
    Write-Host ''
    Write-Host '=== read — the committed evidence, re-derived from the fixture bytes ===' -ForegroundColor Cyan
    Write-Host 'No Excel. The stored-width identity is `width - chars = Truncate(256 * pad / MDW) / 256`,'
    Write-Host 'so a spread above zero across the seven columns means the widths were not typed.'
    Write-Host ''
    Write-Host ('{0,-34} {1,-18} {2,6} {3,11} {4,9} {5,8}' -f 'file', 'normalFont', 'size', 'delta*256', 'spread', 'stdWidth')

    foreach ($cell in $PromotedCells) {
        $path = Join-Path $FixtureDir $cell.File
        if (-not (Test-Path -LiteralPath $path)) { throw "missing committed probe '$path'" }
        $stored = Read-StoredWidths $path
        $delta = Get-StoredWidthDelta $stored.Widths $ProbeChars

        if ($stored.Family -ne $cell.Family) {
            throw "${path}: Normal style is '$($stored.Family)', expected '$($cell.Family)'"
        }

        Write-Host ('{0,-34} {1,-18} {2,6} {3,11} {4,9:F6} {5,8}' -f `
            ([IO.Path]::GetFileName($path)), $stored.Family, $stored.SizePt, $delta.DeltaBy256, $delta.Spread,
            $stored.DefaultColWidth)
    }
}

function Invoke-Absent {
    $dpi = Get-DisplayDpi
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    Write-Host ''
    Write-Host '=== absent — §2 of the record: does an unresolvable family change the stored widths? ===' -ForegroundColor Cyan
    Write-Host "Normal font '$AbsentFamily' at 11 pt, against Calibri 11 on the same box."
    Write-Host ''

    $excel = $null
    try {
        $excel = New-Excel
        foreach ($family in @($AbsentFamily, 'Calibri')) {
            $cell = [pscustomobject]@{ Family = $family; SizePt = 11; Bold = $false }
            $path = Join-Path $OutDir ('absent-{0}.xlsx' -f (($family -replace ' ', '-').ToLowerInvariant()))
            $authored = New-MdwProbeWorkbook $excel $cell $path
            $stored = Read-StoredWidths $path
            $fromPoints = Get-ExcelMdwFromPoints $authored.PointWidths $ProbeChars $dpi
            $delta = Get-StoredWidthDelta $stored.Widths $ProbeChars

            Write-Host ('{0,-28} storedNormal={1,-18} mdwDev={2,7:F3} padDev={3,6:F3} delta*256={4,4} w(10 chars)={5}' -f `
                    $family, $stored.Family, $fromPoints.MdwDevicePx, $fromPoints.PaddingDevicePx, $delta.DeltaBy256,
                $stored.Widths[5])
        }
    }
    finally { Stop-Excel $excel }

    Write-Host ''
    Write-Host 'Same numbers on both rows => Excel measured its fallback face, so the stored widths are'
    Write-Host 'a function of the host font set and the table would have to key on the RESOLVED face.'
    Write-Host 'Different numbers => the file names the family and the widths are the file''s own.'

    Invoke-AbsentOnOpen
}

# The other half of §2's question, and the half that decides it for a RENDERER.
#
# `absent` above measures what Excel writes when it cannot resolve the Normal family. This measures
# what Excel *reads*: the same stored width, in a file whose Normal font names a family this machine
# does not have, opened rather than authored. If the point width comes back as the fallback face's
# geometry, Excel re-derives px(w) on open from whatever face it resolved — so a file's printed
# column widths are a function of the host's font inventory, and FS-00 §3 R4 is Rendlio deliberately
# not doing that. If it comes back unchanged, the stored width is self-describing and the two
# readings never diverge.
#
# The renamed workbook is made by rewriting ONE attribute of `xl/styles.xml` in a copy of the
# Calibri original, so the two differ in the family name and in nothing else — no second authoring
# run, no second set of stored widths.
function Invoke-AbsentOnOpen {
    Write-Host ''
    Write-Host '--- the same question on OPEN rather than on save ---' -ForegroundColor Cyan

    $source = Join-Path $OutDir 'absent-calibri.xlsx'
    $renamed = Join-Path $OutDir 'absent-calibri-renamed.xlsx'
    if (-not (Test-Path -LiteralPath $source)) { throw "expected $source from the authoring leg above" }

    Copy-Item -LiteralPath $source -Destination $renamed -Force
    $zip = [IO.Compression.ZipFile]::Open($renamed, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq 'xl/styles.xml' }
        $reader = New-Object IO.StreamReader($entry.Open())
        $xml = $reader.ReadToEnd(); $reader.Dispose()
        $xml = $xml -replace '<name val="Calibri"/>', ('<name val="{0}"/>' -f $AbsentFamily)
        $stream = $entry.Open()
        $stream.SetLength(0)
        $writer = New-Object IO.StreamWriter($stream)
        $writer.Write($xml); $writer.Flush(); $writer.Dispose()
    }
    finally { $zip.Dispose() }

    # Read the bytes BEFORE Excel opens them: `Get-FileHash` takes an exclusive handle and an open
    # workbook denies it, which fails the run at the one step that has nothing to do with Excel.
    $before = @{}
    foreach ($path in @($source, $renamed)) { $before[$path] = Read-StoredWidths $path }

    $excel = $null
    try {
        $excel = New-Excel
        foreach ($path in @($source, $renamed)) {
            $workbook = $excel.Workbooks.Open($path)
            try {
                $sheet = $workbook.Worksheets.Item(1)
                $stored = $before[$path]
                Write-Host ('{0,-30} storedNormal={1,-28} stored w(10 chars)={2,-12} Excel reads {3,8:F4} pt' -f `
                    ([IO.Path]::GetFileName($path)), $stored.Family, $stored.Widths[5], $sheet.Columns.Item(5).Width)
            }
            finally { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
        }
    }
    finally { Stop-Excel $excel }

    Write-Host ''
    Write-Host 'Two different point widths from ONE stored width => Excel re-derives px(w) on open from'
    Write-Host 'the face it resolved, and a file''s printed geometry depends on the reading machine.'
}

switch ($Verb) {
    'author' { Invoke-Author }
    'calibrate' { Invoke-Calibrate }
    'measure' { Invoke-Measure }
    'read' { Invoke-Read }
    'absent' { Invoke-Absent }
    'all' { Invoke-Author; Invoke-Calibrate; Invoke-Measure; Invoke-Absent }
}
