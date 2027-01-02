<#
.SYNOPSIS
    Exports every workbook of a directory from desktop Excel to PDF, with a small sidecar beside each.
    The authoring half and the reading half are `fs03-printed-grid.py`; its header says what for.

.DESCRIPTION
    One Excel instance of its own: never visible, no alerts, macros off, links not updated. It is ended by
    its own process number, so an Excel that somebody else has open is never touched.
    `Application.MapPaperSize` is cleared for the run and restored: left on, Excel rescales an A4 sheet
    onto the printer's Letter, and every distance read off the page is then wrong by a few percent.

    The sidecar <name>.json holds, per sheet, the number of printed pages (read after the export) and what
    the object model says: `Columns(n).Width` and `Rows(n).Height` in points, the standard width, the
    vertical and horizontal page breaks. With -NoPdf only the sidecar is written.

    It stops after -Files workbooks, because an Excel that has lived for a minute may show a window, and says
    how many are left. Call it again for the rest: a workbook that has its sidecar is passed over.

    With -To only the pages up to that one are exported, for a sheet that has twenty thousand.

    With -PdfOnly there is no sidecar. Asked for the pages of a sheet whose print area is whole columns, Excel does not
    answer within minutes, although it has exported them at once.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-printed-grid.ps1 -Directory oracle-output/FS-03-printed-grid -Filter 'w-*'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Directory,
    [string[]] $Filter = @('*'),
    [switch] $Again,
    [switch] $NoPdf,
    [switch] $PdfOnly,
    [int] $MaxRows = 80,
    [int] $Files = 25,
    [int] $To = 0
)

$ErrorActionPreference = 'Stop'
$Directory = (Resolve-Path $Directory).Path

Add-Type -Namespace Fs03 -Name Win -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@

# A new Excel may first show a window of Office's own, and turns every call down until that is closed; a property then
# answers nothing, without an error. So whoever asks it something asks again until there is an answer. The commas keep
# PowerShell from taking a collection apart: an empty one would be no answer.
function Get-Answer([scriptblock] $Call) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try { $answer = & $Call; if ($null -ne $answer) { return , $answer } }
        catch {
            $why = "$($_.Exception.Message) $($_.Exception.InnerException.Message)"
            if ($why -notmatch '0x80010001|0x800AC472') { throw }
        }
        if ($clock.Elapsed.TotalSeconds -gt 60) { throw 'Excel turned every call down for a minute.' }
        Start-Sleep -Milliseconds 300
    }
}

$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Fs03.Win]::GetWindowThreadProcessId([IntPtr](Get-Answer { $excel.Hwnd }), [ref]$own)
$map = $null
try {
    $map = Get-Answer {
        $excel.Visible = $false
        $excel.DisplayAlerts = $false
        $excel.AutomationSecurity = 3
        $excel.AskToUpdateLinks = $false
        $excel.ScreenUpdating = $false
        $excel.MapPaperSize
    }
    [void](Get-Answer { $excel.MapPaperSize = $false; $true })
    "Excel $($excel.Version).$($excel.Build), pid $own, printer $($excel.ActivePrinter), MapPaperSize was $map"

    $todo = @($Filter | ForEach-Object { Get-ChildItem -LiteralPath $Directory -Filter "$_.xls?" } | Sort-Object Name |
        Where-Object { $Again -or -not (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($_.FullName, '.json'))) })
    foreach ($file in $todo | Select-Object -First $Files) {
        $pdf = [IO.Path]::ChangeExtension($file.FullName, '.pdf')
        $books = Get-Answer { , $excel.Workbooks }
        $missing = [Type]::Missing
        # A password that is not asked for is ignored; a file that has one is refused instead of asking.
        $book = $null
        try {
            $book = Get-Answer {
                $books.GetType().InvokeMember('Open', [Reflection.BindingFlags]::InvokeMethod, $null, $books,
                    @($file.FullName, 0, $true, $missing, 'no password', 'no password', $true, $missing, $missing, $missing,
                        $missing, $missing, $missing, $missing, 0))
            }
            [void](Get-Answer {
                if (-not $NoPdf -and $To) { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false, 1, $To) }
                elseif (-not $NoPdf) { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false) }
                $true
            })
            if ($PdfOnly) { "exported $($file.Name)"; continue }
            $sheets = foreach ($sheet in $book.Worksheets) {
                $used = $sheet.UsedRange
                $lastColumn = [Math]::Min(60, $used.Column + $used.Columns.Count - 1)
                $lastRow = [Math]::Min($MaxRows, $used.Row + $used.Rows.Count - 1)
                [ordered]@{
                    name          = $sheet.Name
                    pages         = $NoPdf ? 0 : $sheet.PageSetup.Pages.Count
                    standardWidth = $sheet.StandardWidth
                    columnWidths  = @(1..$lastColumn | ForEach-Object { $sheet.Columns.Item($_).Width })
                    rowHeights    = @(1..$lastRow | ForEach-Object { $sheet.Rows.Item($_).Height })
                    columnBreaks  = @($sheet.VPageBreaks | ForEach-Object { $_.Location.Column })
                    rowBreaks     = @($sheet.HPageBreaks | ForEach-Object { $_.Location.Row })
                }
            }
            [ordered]@{ build = "$($excel.Version).$($excel.Build)"; sheets = @($sheets) } |
                ConvertTo-Json -Depth 5 |
                Set-Content -LiteralPath ([IO.Path]::ChangeExtension($file.FullName, '.json')) -Encoding utf8NoBOM
            "exported $($file.Name)"
        }
        catch { "REFUSED $($file.Name): $($_.Exception.InnerException.Message ?? $_.Exception.Message)" }
        finally { if ($book) { [void](Get-Answer { $book.Close($false); $true }) } }
    }

    "left: $([Math]::Max(0, $todo.Count - $Files))"
}
finally {
    if ($null -ne $map) { try { [void](Get-Answer { $excel.MapPaperSize = $map; $true }) } catch { "map: $_" } }
    try { [void](Get-Answer { $excel.Quit(); $true }) } catch { "quit: $_" }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    $process = Get-Process -Id $own -ErrorAction SilentlyContinue
    if ($process -and $process.ProcessName -eq 'EXCEL' -and -not $process.WaitForExit(5000)) {
        Stop-Process -Id $own -Force
    }
}
