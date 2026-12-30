#Requires -Version 7
<#
.SYNOPSIS
    FS-04 paint probe — exports workbooks from desktop Excel as PDF, to be measured there.

.DESCRIPTION
    `author` writes the probe's workbook with fs04-cf-paint-author.py. `export` opens every workbook of a
    folder read-only and exports it with ExportAsFixedFormat. `all` does the one and then the other.

    The measurements are in FS-04 §1, §5, §6 and §9 and in FS-03 §4.2, each beside the name of the sheet
    it was read from. How to read them: a bar is a filled rectangle in the page's content stream, an icon
    and a sparkline are images whose placement and pixels both count, and the grey fill of the cell under
    each states the cell's own rectangle on the same page.

    The output goes to `oracle-output/FS-04-cf-paint/`, which `.gitignore` keeps out of the tree. Point
    -In at a folder of copies of spec/fixtures/CF/*/input.xlsx to compare a fixture's page with Excel's.

.NOTES
    Runs on a workstation and prints the Excel build. It starts an instance of its own, never shows it,
    and ends that one process and no other.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs04-cf-paint.ps1 -Verb all
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'export', 'all')]
    [string] $Verb = 'all',
    [string] $In,
    [string] $Out
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$Work = Join-Path $RepoRoot 'oracle-output/FS-04-cf-paint'
if (-not $In) { $In = Join-Path $Work 'in' }
if (-not $Out) { $Out = Join-Path $Work 'out' }
New-Item -ItemType Directory -Force $In, $Out | Out-Null

if ($Verb -ne 'export') {
    python -I (Join-Path $PSScriptRoot 'fs04-cf-paint-author.py') (Join-Path $In 'cf-paint.xlsx')
    if ($LASTEXITCODE -ne 0) { throw 'The workbook was not written.' }
}

if ($Verb -eq 'author') { return }

Add-Type -Namespace Rendlio -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@

$before = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object Id)
$excel = New-Object -ComObject Excel.Application
$own = [uint32] 0
[void] [Rendlio.Window]::GetWindowThreadProcessId([IntPtr] $excel.Hwnd, [ref] $own)
if ($before -contains [int] $own) { throw 'COM handed out an Excel that was already running.' }

$missing = [Type]::Missing
try {
    # FS-13 §2.2's settings. MapPaperSize would print A4 on the paper of the computer's region.
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.ScreenUpdating = $false
    $excel.EnableEvents = $false
    $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $excel.MapPaperSize = $false
    "Excel $($excel.Version) build $($excel.Build)"

    foreach ($file in Get-ChildItem $In -Filter '*.xlsx' | Sort-Object Name) {
        $pdf = Join-Path $Out ($file.BaseName + '.pdf')
        $book = $null
        try {
            # Not updating links, read-only, ignoring read-only advice, and without repairing the file: a
            # workbook Excel would repair is another workbook.
            $book = $excel.Workbooks.Open($file.FullName, 0, $true, $missing, $missing, $missing, $true,
                $missing, $missing, $missing, $missing, $missing, $missing, 0)
            $book.ExportAsFixedFormat(0, $pdf, 0, $false, $false, $missing, $missing, $false)
            "$($file.Name) -> $pdf"
        } catch {
            "$($file.Name): $($_.Exception.Message)"
        } finally {
            if ($null -ne $book) { $book.Close($false) }
        }
    }
} finally {
    $excel.Quit()
    [void] [Runtime.InteropServices.Marshal]::ReleaseComObject($excel)
    $left = Get-Process -Id $own -ErrorAction SilentlyContinue
    if ($null -ne $left -and -not $left.WaitForExit(5000) -and $left.ProcessName -eq 'EXCEL') {
        Stop-Process -Id $own -Force
    }
}
