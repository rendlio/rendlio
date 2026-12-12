#Requires -Version 7
<#
.SYNOPSIS
    FS-04 §9 oracle probe — the markup desktop Excel writes for a sparkline, and what it draws.

.DESCRIPTION
    Drives licensed desktop Excel over COM and produces the two read-out paths recorded in
    the unpublished oracle-probe record FS-04-sparklines:

      markup   — asks Excel to author a line, a column and a win/loss sparkline group with every
                 optional marker turned on, saves the workbook, and dumps the `extLst` its own
                 writer produced. This is where §9.1's element and attribute list comes from: the
                 x14 sparkline schema is read off Excel's output rather than remembered.
      geometry — authors two calibration workbooks whose host cells have a stated width and
                 height, exports each through Excel's own PDF exporter, and leaves the PDFs for
                 pixel measurement. Excel RASTERISES a sparkline into one image XObject per host
                 cell, so the plot geometry is not in the content stream as vectors and the
                 measurement is over the extracted raster — see §4 of the write-up for the
                 analysis, which is deliberately not in this script (it needs a PDF reader this
                 repo does not depend on).

    Output goes to `oracle-output/FS-04-sparklines/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the write-up; this
    script exists so its numbers can be re-derived instead of trusted.

    Neither verb reads a committed fixture. Both AUTHOR their input through Excel, because the
    question is what Excel's own writer emits and what its own exporter draws — a hand-authored
    input could only confirm that Excel reads back what we wrote.

.NOTES
    Deviates from FS-13 §2 exactly as `fs04-open-9.ps1` does: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build instead of pinning a channel. The
    §2.2 pinned settings ARE applied, verbatim, below.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the write-up were
    produced by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs04-sparklines.ps1 -Verb markup
#>
[CmdletBinding()]
param(
    [ValidateSet('markup', 'geometry', 'defaults', 'all')]
    [string] $Verb = 'all'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-04-sparklines'

# --- FS-13 §2.2 pinned settings, and the ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# XlSparkType. Measured, not remembered: `markup` dumps the `@type` Excel wrote for each, and
# §2 of the write-up is the mapping those three dumps establish.
$XlSparkLine = 1
$XlSparkColumn = 2
$XlSparkColumnStacked100 = 3

$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Id)

    $excel = New-Object -ComObject Excel.Application
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    Write-Host "Excel $($excel.Version) build $($excel.Build)"
    $excel
}

function Remove-Excel {
    param([object] $Excel)

    if ($null -eq $Excel) { return }
    try { $Excel.Quit() } catch { }
    try { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Excel) } catch { }
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()

    # Only a process this driver started may be reaped, and only if it is still an EXCEL. Same
    # asymmetry as fs04-open-9.ps1: leaking one hidden Excel is an annoyance, killing the
    # operator's open spreadsheet is not.
    foreach ($process in @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue)) {
        if ($script:PreexistingExcel -notcontains $process.Id) {
            try { $process | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue } catch { }
            try { $process | Stop-Process -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
}

function Set-Row {
    param([object] $Sheet, [int] $Row, [double[]] $Values)

    for ($i = 0; $i -lt $Values.Count; $i++) {
        $Sheet.Cells.Item($Row, $i + 1).Value2 = $Values[$i]
    }
}

function Get-SheetXml {
    param([string] $Workbook)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Workbook)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq 'xl/worksheets/sheet1.xml' }
        $stream = New-Object IO.StreamReader($entry.Open())
        try { $stream.ReadToEnd() } finally { $stream.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Invoke-Markup {
    $book = Join-Path $OutDir 'markup.xlsx'
    if (Test-Path $book) { Remove-Item -Force $book }

    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'Spark'

        # One source row per group. The values matter only in that they are not all equal — the
        # question this verb asks is about markup, not geometry.
        foreach ($row in 1..3) { Set-Row -Sheet $sheet -Row $row -Values @(3, -1, 7, 2, 9, 4) }

        $sheet.Range('H1').SparklineGroups.Add($XlSparkLine, 'Spark!A1:F1') | Out-Null
        $sheet.Range('H2').SparklineGroups.Add($XlSparkColumn, 'Spark!A2:F2') | Out-Null
        $sheet.Range('H3').SparklineGroups.Add($XlSparkColumnStacked100, 'Spark!A3:F3') | Out-Null

        # Every optional flag and colour on the LINE group, so the writer emits the whole
        # attribute family rather than only the ones a default workbook carries.
        $group = $sheet.Range('H1').SparklineGroups.Item(1)
        $group.Points.Highpoint.Visible = $true
        $group.Points.Lowpoint.Visible = $true
        $group.Points.Firstpoint.Visible = $true
        $group.Points.Lastpoint.Visible = $true
        $group.Points.Negative.Visible = $true
        $group.Points.Markers.Visible = $true
        $group.Axes.Horizontal.Axis.Visible = $true
        $group.LineWeight = 1.25

        $workbook.SaveAs($book, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    $xml = Get-SheetXml -Workbook $book
    $at = $xml.IndexOf('<extLst')
    $dump = Join-Path $OutDir 'markup-extlst.xml'
    if ($at -lt 0) { throw 'Excel wrote no extLst for the sparkline groups.' }
    $xml.Substring($at) | Set-Content -Path $dump -Encoding utf8
    Write-Host "markup: $dump"
}

function Invoke-Geometry {
    # Two workbooks. The first varies the DATA against a fixed point count; the second varies the
    # point COUNT against fixed data shapes. Between them they separate "how tall is a mark" from
    # "how wide is a slot", which one workbook cannot.
    $plans = @(
        @{
            Name = 'geom-data'
            Rows = @(
                @{ Row = 1; Kind = $XlSparkLine;             Values = @(0, 25, 50, 75, 100, 50) }
                @{ Row = 2; Kind = $XlSparkColumn;           Values = @(0, 25, 50, 75, 100, 50) }
                @{ Row = 3; Kind = $XlSparkColumnStacked100; Values = @(1, -1, 1, 1, -1, 1) }
                @{ Row = 4; Kind = $XlSparkColumn;           Values = @(-100, -50, 0, 50, 100, 0) }
            )
        }
        @{
            Name = 'geom-count'
            Rows = @(
                @{ Row = 1; Kind = $XlSparkColumn; Values = @(25, 50, 75, 100) }
                @{ Row = 2; Kind = $XlSparkColumn; Values = @(10, 20, 30) }
                @{ Row = 3; Kind = $XlSparkColumn; Values = @(1, 2, 3, 4, 5, 6, 7, 8, 9, 10) }
                @{ Row = 4; Kind = $XlSparkLine;   Values = @(0, 25, 50, 75, 100, 50) }
                @{ Row = 5; Kind = $XlSparkLine;   Values = @(0, 25, 50, 75, 100, 50); Markers = $true }
            )
        }
        # The third workbook is the SIGN of the data, at a fixed n = 6 so every row is directly
        # comparable with `geom-data`'s. `geom-data` varied the data only over min > 0 and over a
        # span containing zero, which leaves the all-negative arm of §9.4's one-sign bullet — the
        # arm where the baseline is the plot's TOP edge — asserted by nothing. Rows 1-3 export it
        # for each type; rows 4 and 5 are the constant-data guard (`hi <= lo`) on each sign, which
        # §9.4 states as a rule and no cell of the first two workbooks reaches.
        @{
            Name = 'geom-sign'
            Rows = @(
                @{ Row = 1; Kind = $XlSparkColumn;           Values = @(-100, -75, -50, -25, -10, -50) }
                @{ Row = 2; Kind = $XlSparkLine;             Values = @(-100, -75, -50, -25, -10, -50) }
                @{ Row = 3; Kind = $XlSparkColumnStacked100; Values = @(-1, -2, -1, -3, -1, -2) }
                @{ Row = 4; Kind = $XlSparkColumn;           Values = @(-30, -30, -30, -30, -30, -30) }
                @{ Row = 5; Kind = $XlSparkColumn;           Values = @(30, 30, 30, 30, 30, 30) }
            )
        }
        # The fourth finishes the constant-data guard that `geom-sign` rows 4-5 opened for `column`:
        # what a `line` does with a span of zero, and what BOTH types do when the constant is zero
        # itself, where §9.4's "a value of exactly zero draws no column" meets the guard. Row 5 is
        # the direction control for the all-negative line — `geom-sign` row 2 is one ink run, and
        # only markers separate "the minimum is at the bottom" from the mirror, exactly as
        # `geom-count` row 5 did for the all-positive line.
        @{
            Name = 'geom-flat'
            Rows = @(
                @{ Row = 1; Kind = $XlSparkLine;   Values = @(30, 30, 30, 30, 30, 30) }
                @{ Row = 2; Kind = $XlSparkLine;   Values = @(-30, -30, -30, -30, -30, -30) }
                @{ Row = 3; Kind = $XlSparkColumn; Values = @(0, 0, 0, 0, 0, 0) }
                @{ Row = 4; Kind = $XlSparkLine;   Values = @(0, 0, 0, 0, 0, 0) }
                @{ Row = 5; Kind = $XlSparkLine;   Values = @(-100, -75, -50, -25, -10, -50); Markers = $true }
            )
        }
    )

    foreach ($plan in $plans) {
        $book = Join-Path $OutDir "$($plan.Name).xlsx"
        $pdf = Join-Path $OutDir "$($plan.Name).pdf"
        foreach ($file in @($book, $pdf)) { if (Test-Path $file) { Remove-Item -Force $file } }

        $excel = $null
        try {
            $excel = New-Excel
            $workbook = $excel.Workbooks.Add()
            $sheet = $workbook.Worksheets.Item(1)
            $sheet.Name = 'S'

            $host_ = 'N'
            foreach ($row in $plan.Rows) { Set-Row -Sheet $sheet -Row $row.Row -Values $row.Values }

            # A STATED host geometry, so the raster's own dimensions can be compared with a cell
            # rather than with a default nobody wrote down.
            $sheet.Columns.Item($host_).ColumnWidth = 20
            foreach ($row in $plan.Rows) { $sheet.Rows.Item($row.Row).RowHeight = 60 }
            Write-Host ("$($plan.Name): host column {0} chars = {1} pt; rows = {2} pt" -f `
                    $sheet.Columns.Item($host_).ColumnWidth,
                $sheet.Columns.Item($host_).Width,
                $sheet.Rows.Item(1).RowHeight)

            foreach ($row in $plan.Rows) {
                $last = [char]([byte][char]'A' + $row.Values.Count - 1)
                $source = "S!A$($row.Row):$last$($row.Row)"
                $cell = $sheet.Range("$host_$($row.Row)")
                $cell.SparklineGroups.Add($row.Kind, $source) | Out-Null
                if ($row.ContainsKey('Markers') -and $row.Markers) {
                    $group = $cell.SparklineGroups.Item(1)
                    $group.Points.Markers.Visible = $true
                    $group.Points.Highpoint.Visible = $true
                    $group.Points.Lowpoint.Visible = $true
                }
            }

            $first = $plan.Rows[0].Row
            $final = $plan.Rows[-1].Row
            $sheet.PageSetup.PrintArea = "`$$host_`$$first`:`$$host_`$$final"
            $workbook.SaveAs($book, $XlOpenXMLWorkbook)
            $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }

        Write-Host "geometry: $pdf ($((Get-Item $pdf).Length) bytes)"
    }

    Write-Host 'geometry: measure the rasters per the unpublished oracle-probe record FS-04-sparklines §4.'
}

function Invoke-Defaults {
    # What does Excel resolve an ABSENT @lineWeight / @displayEmptyCellsAs to? Neither can be read
    # off `markup`, because Excel omits an attribute that is at its default — which is the whole
    # question. So: author a group, strip both attributes out of the saved part, re-open the
    # stripped package, and ask the object model what it resolved them to. A round trip through
    # Excel's own reader, which is the only thing that can answer it.
    $authored = Join-Path $OutDir 'defaults-authored.xlsx'
    $stripped = Join-Path $OutDir 'defaults-stripped.xlsx'
    foreach ($file in @($authored, $stripped)) { if (Test-Path $file) { Remove-Item -Force $file } }

    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'S'
        Set-Row -Sheet $sheet -Row 1 -Values @(3, -1, 7, 2, 9, 4)
        $sheet.Range('H1').SparklineGroups.Add($XlSparkLine, 'S!A1:F1') | Out-Null
        $workbook.SaveAs($authored, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Copy-Item -Path $authored -Destination $stripped -Force
    $zip = [IO.Compression.ZipFile]::Open($stripped, 'Update')
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq 'xl/worksheets/sheet1.xml' }
        $stream = New-Object IO.StreamReader($entry.Open())
        try { $xml = $stream.ReadToEnd() } finally { $stream.Dispose() }

        $xml = $xml -replace ' displayEmptyCellsAs="[^"]*"', '' -replace ' lineWeight="[^"]*"', ''
        if ($xml -match 'displayEmptyCellsAs|lineWeight') { throw 'strip failed' }

        $entry.Delete()
        $fresh = $zip.CreateEntry('xl/worksheets/sheet1.xml')
        $writer = New-Object IO.StreamWriter($fresh.Open())
        try { $writer.Write($xml) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }

    $excel = $null
    try {
        $excel = New-Excel
        # FS-13 §2.2's open arguments, so the read-back runs under the pinned settings too.
        $workbook = $excel.Workbooks.Open($stripped, 0, $true, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, $false)
        $group = $workbook.Worksheets.Item(1).Range('H1').SparklineGroups.Item(1)

        # The two enums are printed raw and then CALIBRATED below, rather than mapped against a
        # remembered constant table — the same discipline fs04-open-9.ps1's `calibrate` verb
        # applies to its own.
        Write-Host ("defaults: attributes stripped -> Type={0} LineWeight={1} DisplayBlanksAs={2}" -f `
                $group.Type, $group.LineWeight, $group.DisplayBlanksAs)

        # Round-trip every XlDisplayBlanksAs value through Excel's own writer, so the number above
        # is mapped to an `@displayEmptyCellsAs` spelling by measurement.
        $calibration = Join-Path $OutDir 'defaults-calibrate.xlsx'
        foreach ($value in @(1, 2, 3)) {
            if (Test-Path $calibration) { Remove-Item -Force $calibration }
            $group.DisplayBlanksAs = $value

            # SaveCopyAs, not SaveAs: SaveAs retargets the open workbook at the copy and Excel then
            # holds the handle, so the read below cannot open it.
            $workbook.SaveCopyAs($calibration)
            $written = Get-SheetXml -Workbook $calibration
            $spelling = if ($written -match 'displayEmptyCellsAs="([^"]*)"') { $Matches[1] } else { '(omitted)' }
            Write-Host "defaults: DisplayBlanksAs=$value wrote displayEmptyCellsAs=$spelling"
        }

        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -in @('markup', 'all')) { Invoke-Markup }
if ($Verb -in @('geometry', 'all')) { Invoke-Geometry }
if ($Verb -in @('defaults', 'all')) { Invoke-Defaults }
