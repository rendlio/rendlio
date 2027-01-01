#Requires -Version 7
<#
.SYNOPSIS
    Reads off desktop Excel how `spec/fixtures/REC/calculated-page` looks once its formulas are calculated.

.DESCRIPTION
    Writes `expected.tsv`, one fact on a line: `row`, its number on the sheet `Rows` and its height in points;
    `shape`, its number on the sheet `Board` and the text it shows; `chart`, its number on the sheet `Sales`, its
    values, its categories, the name of its series and its title; `label`, the number of a chart and the texts of its
    data labels; `area`, a sheet and what its print area is; `list`, a row of the sheet `List` and its height in
    points. The workbook does not say which Excel calculated it, so Excel calculates every formula when it opens it.

    An Excel of its own, invisible, macros off, links not updated, and ended by its own number: an Excel
    somebody has open is not touched. It opens no other workbook, because one that states no mode of
    calculating takes over the mode of the one opened before it.

.PARAMETER Pdf
    A file for Excel's own print of the workbook, to look at.
#>
param([string] $Pdf)
$ErrorActionPreference = 'Stop'

Add-Type -Namespace Win32 -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);
'@

$fixture = Join-Path $PSScriptRoot '../../spec/fixtures/REC/calculated-page' | Resolve-Path
$invariant = [Globalization.CultureInfo]::InvariantCulture

$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Win32.Window]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
try {
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $excel.EnableEvents = $false

    $workbook = $excel.Workbooks.Open((Join-Path $fixture 'input.xlsx'), 0, $true)
    if ($Pdf) { $workbook.ExportAsFixedFormat(0, $Pdf) }
    $rows = $workbook.Worksheets.Item('Rows')
    $board = $workbook.Worksheets.Item('Board')
    $lines = @(
        foreach ($n in 1..$rows.UsedRange.Rows.Count) {
            "row`t$n`t" + ([double]$rows.Rows.Item($n).RowHeight).ToString('0.##', $invariant)
        }
        foreach ($shape in $board.Shapes) {
            if ($shape.Type -eq 6) { $shape = $shape.GroupItems.Item(1) }
            $text = [string]$shape.TextFrame2.TextRange.Text
            "shape`t$($shape.Name -replace 'Tile ')`t" + $text.Replace('\', '\\').Replace("`r", '\n').Replace("`n", '\n').Replace("`v", '\n')
        }
        foreach ($shape in $workbook.Worksheets.Item('Sales').Shapes) {
            if (-not $shape.HasChart) { continue }
            $series = $shape.Chart.FullSeriesCollection(1)
            $said = foreach ($points in $series.Values, $series.XValues) { @($points | ForEach-Object { [string]::Format($invariant, '{0}', $_) }) -join '|' }
            "chart`t$($shape.Name -replace 'Chart ')`t$($said -join "`t")`t$($series.Name)`t$($shape.Chart.ChartTitle.Text)"
        }
        foreach ($shape in $workbook.Worksheets.Item('Sales').Shapes) {
            if (-not $shape.HasChart -or -not $shape.Chart.FullSeriesCollection(1).HasDataLabels) { continue }
            $series = $shape.Chart.FullSeriesCollection(1)
            $texts = foreach ($n in 1..$series.Points().Count) { $series.Points($n).DataLabel.Text }
            "label`t$($shape.Name -replace 'Chart ')`t$($texts -join '|')"
        }
        foreach ($name in 'Plan', 'Lines', 'List') {
            $sheet = $workbook.Worksheets.Item($name)
            "area`t$name`t$($sheet.Range('Print_Area').Address($false, $false))"
        }
        $list = $workbook.Worksheets.Item('List')
        foreach ($n in 1..$list.UsedRange.Rows.Count) {
            "list`t$n`t" + ([double]$list.Rows.Item($n).RowHeight).ToString('0.##', $invariant)
        }
    )
    $workbook.Close($false)
    [IO.File]::WriteAllText((Join-Path $fixture 'expected.tsv'), ($lines -join "`n") + "`n")
    Write-Host "$($lines.Count) facts read off Excel $($excel.Version).$($excel.Build) on $(Get-Date -Format yyyy-MM-dd)"
}
finally {
    try { $excel.Quit() } catch { Write-Verbose "$_" }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 500
    if ($own) {
        Get-Process -Id $own -ErrorAction SilentlyContinue |
            Where-Object ProcessName -eq 'EXCEL' |
            Stop-Process -Force -ErrorAction SilentlyContinue
    }
}
