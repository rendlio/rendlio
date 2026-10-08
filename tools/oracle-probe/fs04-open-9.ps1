#Requires -Version 7
<#
.SYNOPSIS
    FS-04 Open 9 oracle probe — what desktop Excel does with a classic-only `dataBar`.

.DESCRIPTION
    Drives licensed desktop Excel over COM against
    `spec/fixtures/CF/data-bar-classic-defaults/input.xlsx` and produces the three read-out
    paths recorded in `docs/internal/oracle-probes/FS-04-open-9.md`:

      export   — Workbooks.Open + ExportAsFixedFormat under the FS-13 §2.2 pinned settings,
                 then inflate the page content streams and dump the shading/pattern objects.
                 This is the authoritative path: Rendlio matches Excel's print, not its UI.
      model    — Excel's own resolved FormatConditions object model for the same bars.
      calibrate— round-trips every object-model enum value through Excel's own XML writer, so
                 the numbers `model` prints are mapped to `x14:dataBar` attribute values by
                 measurement rather than by trusting a remembered constant table.

    Output goes to `oracle-output/FS-04-open-9/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the write-up plus the
    fixture bytes; this script exists so the numbers can be re-derived instead of trusted.

.NOTES
    Deviates from FS-13 §2 the same way the FS-01 probe did: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build instead of pinning a channel. Every
    §2.2 setting IS applied, verbatim, below.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the write-up were
    produced by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs04-open-9.ps1 -Verb export
#>
[CmdletBinding()]
param(
    [ValidateSet('export', 'model', 'calibrate', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$Fixture = Join-Path $RepoRoot 'spec/fixtures/CF/data-bar-classic-defaults/input.xlsx'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-04-open-9'

# --- FS-13 §2.2 pinned settings, and Workbooks.Open / ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51
$XlScreen = 1
$XlBitmap = 2

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched.
$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        # Warned about rather than silently worked around: the FS-13 §2.2 settings below are pinned
        # on the Application object, and CreateObject is not guaranteed on every configuration to
        # hand back a process this driver alone owns. An Excel that was already open is therefore a
        # hazard to the readings as well as to the operator's unsaved work.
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

function Open-Probe([object] $excel, [string] $path) {
    # UpdateLinks 0, ReadOnly, IgnoreReadOnlyRecommended, CorruptLoad xlNormalLoad — FS-13 §2.2.
    return $excel.Workbooks.Open(
        $path, 0, $true,
        [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
        [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
        [Type]::Missing, [Type]::Missing, $XlNormalLoad)
}

function Stop-Excel([object] $workbook, [object] $excel) {
    if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    # A leaked EXCEL.EXE holds a handle on the worktree and blocks the next run there, so a survivor of
    # Quit() has to go. Scoped to the processes this driver created: killing every EXCEL.EXE would
    # take the operator's unsaved workbooks with it, force-closed with no prompt and no recovery
    # dialog — and re-running this probe is invited by both the record's §7 and the fixture README.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

# Reads a part out of a package Excel may still hold open (SaveAs keeps the lock).
function Read-Part([string] $path, [string] $part) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $buffer = New-Object IO.MemoryStream
    $stream.CopyTo($buffer); $stream.Dispose(); $buffer.Position = 0
    $zip = New-Object IO.Compression.ZipArchive($buffer, [IO.Compression.ZipArchiveMode]::Read)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $part }
        $reader = New-Object IO.StreamReader($entry.Open())
        $text = $reader.ReadToEnd()
        $reader.Dispose()
        return $text
    }
    finally { $zip.Dispose(); $buffer.Dispose() }
}

function Invoke-Export {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $pdf = Join-Path $OutDir 'data-bar-classic-defaults.pdf'
    if (Test-Path $pdf) { Remove-Item $pdf -Force }

    "input : $Fixture"
    "sha256: " + (Get-FileHash $Fixture -Algorithm SHA256).Hash.ToLowerInvariant()

    $excel = $null; $workbook = $null
    try {
        $excel = New-Excel
        "excel : build $($excel.Build), version $($excel.Version)"
        $workbook = Open-Probe $excel $Fixture
        "opened: $($workbook.Worksheets.Count) sheet(s), '$($workbook.Worksheets.Item(1).Name)'"
        $workbook.ExportAsFixedFormat(
            $XlTypePDF, $pdf, $XlQualityStandard, $false, $false,
            [Type]::Missing, [Type]::Missing, $false)
        "pdf   : $((Get-Item $pdf).Length) bytes"

        # A second, human-readable read-out of the same bars: Excel's own raster of the range.
        # CopyPicture through a scratch chart is flaky under a hidden Excel — it is corroboration,
        # so a miss is reported rather than fatal.
        $sheet = $workbook.Worksheets.Item(1)
        foreach ($range in @('A1:B7', 'C8:D15')) {
            $png = Join-Path $OutDir "excel-screen-$($range -replace ':', '').png"
            try {
                $target = $sheet.Range($range)
                $target.CopyPicture($XlScreen, $XlBitmap) | Out-Null
                Start-Sleep -Milliseconds 400
                $chart = $sheet.ChartObjects().Add(700, 10, [double]$target.Width + 12, [double]$target.Height + 12)
                $chart.Chart.Paste()
                $chart.Chart.Export($png, 'PNG') | Out-Null
                $chart.Delete()
                "raster: $range -> $((Get-Item $png).Length) bytes"
            }
            catch { "raster: $range -> FAILED ($($_.Exception.Message))" }
        }
    }
    finally { Stop-Excel $workbook $excel }

    Expand-PdfStreams $pdf
    Show-PdfShadings $pdf
}

# Inflates every FlateDecode stream and prints the ones that look like page content.
function Expand-PdfStreams([string] $pdf) {
    $bytes = [IO.File]::ReadAllBytes($pdf)
    $latin = [Text.Encoding]::Latin1.GetString($bytes)
    $streamDir = Join-Path $OutDir 'streams'
    New-Item -ItemType Directory -Force -Path $streamDir | Out-Null
    Get-ChildItem $streamDir -File -ErrorAction SilentlyContinue | Remove-Item -Force

    $index = 0
    foreach ($match in [regex]::Matches($latin, 'stream\r?\n')) {
        $start = $match.Index + $match.Length
        $end = $latin.IndexOf('endstream', $start)
        if ($end -lt 0) { continue }
        $index++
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

        # A page content stream is the one that both builds rectangles and paints them. Excel
        # writes CRLF in its streams, so the fill operator's line end needs the CR allowed for.
        if ($text -match '\bre\b' -and $text -match '(?m)^f\*?\s*$') {
            $path = Join-Path $streamDir ("content-{0:d2}.txt" -f $index)
            [IO.File]::WriteAllText($path, $text)
            ""
            "=== page content stream -> $path ==="
            $text
        }
    }
}

# The shading patterns are small uncompressed objects, so they can be read straight out.
function Show-PdfShadings([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    ""
    "=== pattern / shading / function objects ==="
    foreach ($match in [regex]::Matches($latin, '(?s)(\d+) 0 obj(.*?)endobj')) {
        $body = $match.Groups[2].Value.Trim()
        if ($body -match 'PatternType|ShadingType|FunctionType') {
            "obj $($match.Groups[1].Value): $body"
        }
    }
}

# What Excel itself says the four classic-only rules resolved to. Read against the same bytes the
# export ran on. The numbers are mapped to attribute values by Invoke-Calibrate, not from memory.
function Invoke-Model {
    $excel = $null; $workbook = $null
    try {
        $excel = New-Excel
        $workbook = Open-Probe $excel $Fixture
        $sheet = $workbook.Worksheets.Item(1)
        ""
        "=== resolved object model (excel build $($excel.Build)) ==="
        foreach ($cell in @('A2', 'B2', 'C9', 'D13')) {
            $bar = $sheet.Range($cell).FormatConditions.Item(1)
            "{0}: Type={1} BarColor={2} BarFillType={3} Direction={4} AxisPosition={5} NegColorType={6} NegBorderColorType={7} BarBorderType={8} PercentMin={9} PercentMax={10} ShowValue={11}" -f `
                $cell, $bar.Type, $bar.BarColor.Color, $bar.BarFillType, $bar.Direction, $bar.AxisPosition,
            $bar.NegativeBarFormat.ColorType, $bar.NegativeBarFormat.BorderColorType,
            $bar.BarBorder.Type, $bar.PercentMin, $bar.PercentMax, $bar.ShowValue
        }
    }
    finally { Stop-Excel $workbook $excel }
}

# Maps every object-model enum value to the `x14:dataBar` attribute Excel's own writer emits for
# it. Excel omits an attribute that equals the schema default, so an omission is itself the
# reading — and it doubles as an independent check of FS-04 §1's stated x14 default column.
function Invoke-Calibrate {
    $calibDir = Join-Path $OutDir 'calib'
    New-Item -ItemType Directory -Force -Path $calibDir | Out-Null
    $excel = $null; $workbook = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Range('A1').Value2 = -5
        $sheet.Range('A2').Value2 = 3
        $sheet.Range('A3').Value2 = 9
        $bar = $sheet.Range('A1:A3').FormatConditions.AddDatabar()
        ""
        "=== calibration (excel build $($excel.Build)) ==="
        "AddDatabar defaults: BarFillType=$($bar.BarFillType) Direction=$($bar.Direction) AxisPosition=$($bar.AxisPosition) NegColorType=$($bar.NegativeBarFormat.ColorType) BarBorderType=$($bar.BarBorder.Type) PercentMin=$($bar.PercentMin) PercentMax=$($bar.PercentMax)"
        ""

        # Script-scoped on purpose: `& $write` runs the block in a CHILD scope, so a bare
        # `$snapshot++` would read the parent's value and write a copy that dies with the call —
        # leaving every one of the twelve workbooks saved over c1.xlsx. The printed table would
        # still be right (each Read-Part follows its own SaveAs), so only the artefacts kept for
        # inspection would be lost, which is exactly what committing this driver is for.
        $script:snapshot = 0
        $write = {
            param([string] $label)
            $script:snapshot++
            $path = Join-Path $calibDir "c$($script:snapshot).xlsx"
            $workbook.SaveAs($path, $XlOpenXMLWorkbook)
            $sheetXml = Read-Part $path 'xl/worksheets/sheet1.xml'
            $element = ([regex]::Match($sheetXml, '<x14:dataBar[^>]*>')).Value -replace '\s+xmlns:[^=]+="[^"]*"', ''
            $label.PadRight(38) + ' -> ' + $element
        }

        foreach ($value in @(0, 1)) { $bar.BarFillType = $value; & $write "BarFillType = $value" }
        foreach ($value in @(-5002, -5003, -5004)) { $bar.Direction = $value; & $write "Direction = $value" }
        foreach ($value in @(0, 1, 2)) { $bar.AxisPosition = $value; & $write "AxisPosition = $value" }
        foreach ($value in @(0, 1)) { $bar.NegativeBarFormat.ColorType = $value; & $write "NegativeBarFormat.ColorType = $value" }
        foreach ($value in @(0, 1)) { $bar.BarBorder.Type = $value; & $write "BarBorder.Type = $value" }
    }
    finally { Stop-Excel $workbook $excel }
}

if (-not (Test-Path $Fixture)) {
    throw "Fixture missing: $Fixture. Rebuild it with " +
    "RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration"
}

switch ($Verb) {
    'export' { Invoke-Export }
    'model' { Invoke-Model }
    'calibrate' { Invoke-Calibrate }
    'all' { Invoke-Export; Invoke-Model; Invoke-Calibrate }
}
