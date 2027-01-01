#Requires -Version 7
<#
.SYNOPSIS
    Reads off desktop Excel what every formula of `spec/fixtures/REC/calculated-cells` comes to.

.DESCRIPTION
    `results.tsv` holds one formula per line: the sheet, the cell or the cells of an array formula, the
    formula, and one column for the result of each cell, which this fills in. The workbook has no result in
    it, so Excel calculates all of them when it opens it.

    A result is written with its kind: `n:` a number with all its digits, `s:` a text, `b:` a truth value,
    `e:` an error.

    An Excel of its own, invisible, macros off, links not updated, and ended by its own number: an Excel
    somebody has open is not touched.
#>
$ErrorActionPreference = 'Stop'

Add-Type -Namespace Win32 -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);
'@

$fixture = Join-Path $PSScriptRoot '../../spec/fixtures/REC/calculated-cells' | Resolve-Path
$list = Join-Path $fixture 'results.tsv'
$errors = @{
    -2146826288 = 'Null'; -2146826281 = 'Div0'; -2146826273 = 'Value'; -2146826265 = 'Ref'
    -2146826259 = 'Name'; -2146826252 = 'Num'; -2146826246 = 'NA'
}
$invariant = [Globalization.CultureInfo]::InvariantCulture

function Get-Code($value) {
    switch ($value) {
        { $_ -is [double] } { return 'n:' + $_.ToString('R', $invariant) }
        { $_ -is [string] } { return 's:' + $_.Replace('\', '\\').Replace("`t", '\t').Replace("`n", '\n') }
        { $_ -is [bool] } { return $_ ? 'b:1' : 'b:0' }
        { $_ -is [int] } { return 'e:' + $errors[$_] }
        default { return 'n:0' }
    }
}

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
    $lines = foreach ($line in [IO.File]::ReadAllLines($list)) {
        $sheet, $cells, $formula, $null = $line -split "`t"
        $range = $workbook.Worksheets.Item($sheet).Range($cells)
        $values = foreach ($r in 1..$range.Rows.Count) {
            foreach ($c in 1..$range.Columns.Count) { Get-Code $range.Cells.Item($r, $c).Value2 }
        }
        (@($sheet, $cells, $formula) + $values) -join "`t"
    }
    $workbook.Close($false)
    [IO.File]::WriteAllText($list, ($lines -join "`n") + "`n")
    Write-Host "$($lines.Count) formulas read off Excel $($excel.Version).$($excel.Build) on $(Get-Date -Format yyyy-MM-dd)"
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
