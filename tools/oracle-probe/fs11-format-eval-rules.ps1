#Requires -Version 7
<#
.SYNOPSIS
    Reads off desktop Excel which cells every rule of `spec/fixtures/REC/format-eval-rules` paints.

.DESCRIPTION
    `rules.tsv` holds one rule per line: the sheet, the cells, the formula, and the painted cells,
    which `fs11-format-eval-rules.py` leaves as `?`; `-` is none. This opens the workbook read-only
    and fills the last column from `Range.DisplayFormat`, the colour a person sees. Every rule has
    its cells to itself, so a coloured cell is that rule's.

    One cell at a time, because over several cells `DisplayFormat` answers for the first one only.

    An Excel of its own, invisible, macros off, links not updated, and ended by its own number: an
    Excel somebody has open is not touched.
#>
$ErrorActionPreference = 'Stop'

Add-Type -Namespace Win32 -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);
'@

$fixture = Join-Path $PSScriptRoot '../../spec/fixtures/REC/format-eval-rules' | Resolve-Path
$list = Join-Path $fixture 'rules.tsv'
$painted = 255      # the rules' own fill, FF0000, as Excel numbers a colour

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
        $sheet, $sqref, $formula, $null = $line -split "`t"
        $cells = $workbook.Worksheets.Item($sheet).Cells
        $hit = foreach ($area in $sqref -split ' ') {
            $range = $workbook.Worksheets.Item($sheet).Range($area)
            for ($r = $range.Row; $r -lt $range.Row + $range.Rows.Count; $r++) {
                for ($c = $range.Column; $c -lt $range.Column + $range.Columns.Count; $c++) {
                    $cell = $cells.Item($r, $c)
                    if ([int64]$cell.DisplayFormat.Interior.Color -eq $painted) { $cell.Address($false, $false) }
                }
            }
        }
        $sheet, $sqref, $formula, ($hit ? $hit -join ' ' : '-') -join "`t"
    }
    $workbook.Close($false)
    [IO.File]::WriteAllText($list, ($lines -join "`n") + "`n")
    Write-Host "$($lines.Count) rules read off Excel $($excel.Version).$($excel.Build) on $(Get-Date -Format yyyy-MM-dd)"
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
