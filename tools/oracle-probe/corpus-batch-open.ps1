#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Asks desktop Excel whether it opens the synthetic corpus batch's workbooks.

.DESCRIPTION
    The FS-13 §1.7 gap-closure batch is authored byte by byte rather than saved by Excel, and every
    one of its files is destined for the §1.5 step-5 oracle export on the rig. A package Excel has
    to repair before it opens is useless as an oracle input and worse than useless in a corpus: its
    baseline would be a render of something we did not author. This driver is the pre-flight — it
    opens each entry under the §2.2 pinned settings and records what Excel found.

    What it measures, per entry: whether `Workbooks.Open` threw, the sheet count and names, the value
    Excel read out of A1, and — for the macro-enabled entries — `HasVBProject`, which is Excel's own
    answer to whether it accepted the `vbaProject.bin` the package declares.

    What it does NOT measure: a *silent* repair. With `DisplayAlerts = $false` Excel suppresses the
    repair dialog and proceeds, and there is no property that reports it happened. A repaired file
    would show up here as an open that succeeded with the wrong sheet count or a null A1, so the
    columns are the evidence rather than a verdict; read them.

    It writes no PDF and exports nothing — the export is §2.2's, through
    `Rendlio.Harness.OracleRunner` on the registered rig, which since 2026-11-27 is this machine
    (`spec/harness-config.yaml` pins `16.0.20326.20144-CC`). This script only opens and reports.

.PARAMETER CorpusRoot
    The corpus root. Defaults to `corpus` beside this repository.

.PARAMETER First
    Only probe entries at or after this id, e.g. `PUB-0329`. Defaults to the whole tree.

.PARAMETER Report
    Where to write the machine-readable table. Defaults to `artifacts/corpus-mirror/excel-open.json`.

.EXAMPLE
    pwsh -File tools/oracle-probe/corpus-batch-open.ps1 -First PUB-0329
#>
[CmdletBinding()]
param(
    [string] $CorpusRoot,
    [string] $First,
    [string] $Report
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $CorpusRoot) { $CorpusRoot = Join-Path $repoRoot 'corpus' }
if (-not $Report) { $Report = Join-Path $repoRoot 'artifacts/corpus-mirror/excel-open.json' }

# FS-13 §2.2's pinned Workbooks.Open arguments, and the automation-security constant that keeps a
# macro-enabled workbook from running anything.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0

$script:PreexistingExcel = @(
    Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
if ($script:PreexistingExcel.Count -gt 0) {
    Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
        'Those processes will NOT be killed; close them and re-run if the readings matter.')
}

$excel = New-Object -ComObject Excel.Application
$excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
$excel.DisplayAlerts = $false
$excel.AskToUpdateLinks = $false
$excel.Visible = $false

$rows = New-Object System.Collections.Generic.List[object]
$failed = 0

try {
    $entries = Get-ChildItem -LiteralPath (Join-Path $CorpusRoot 'public') -Directory | Sort-Object Name
    if ($First) { $entries = $entries | Where-Object { $_.Name -ge $First } }

    foreach ($entry in $entries) {
        $workbookPath = Join-Path $entry.FullName 'workbook.xlsx'
        if (-not (Test-Path -LiteralPath $workbookPath)) {
            $workbookPath = Join-Path $entry.FullName 'workbook.xlsm'
        }
        if (-not (Test-Path -LiteralPath $workbookPath)) { continue }

        $book = $null
        try {
            $book = $excel.Workbooks.Open(
                $workbookPath, 0, $true,
                [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
                [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, [Type]::Missing, $XlNormalLoad)

            $names = @($book.Worksheets | ForEach-Object { $_.Name })
            $a1 = $book.Worksheets.Item(1).Range('A1').Text
            $hasVba = $false
            try { $hasVba = [bool]$book.HasVBProject } catch { $hasVba = $false }

            $rows.Add([ordered]@{
                    id          = $entry.Name
                    workbook    = [System.IO.Path]::GetFileName($workbookPath)
                    opened      = $true
                    sheets      = $names.Count
                    sheetNames  = $names
                    a1          = $a1
                    hasVbProject = $hasVba
                    error       = $null
                })
        }
        catch {
            $failed++
            $rows.Add([ordered]@{
                    id          = $entry.Name
                    workbook    = [System.IO.Path]::GetFileName($workbookPath)
                    opened      = $false
                    sheets      = 0
                    sheetNames  = @()
                    a1          = $null
                    hasVbProject = $false
                    error       = $_.Exception.Message
                })
        }
        finally {
            if ($book) { try { $book.Close($false) } catch { Write-Verbose "close: $_" } }
        }
    }
}
finally {
    try { $excel.Quit() } catch { Write-Verbose "quit: $_" }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    # A leaked EXCEL.EXE holds a handle on the worktree and blocks the next run there. Scoped to the
    # processes this driver created, so the operator's own unsaved workbooks are never touched.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

$document = [ordered]@{
    schemaVersion = 1
    probe         = 'corpus-batch-open'
    entries       = $rows.Count
    failed        = $failed
    rows          = $rows
}

$directory = Split-Path -Parent $Report
if ($directory) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
$json = ($document | ConvertTo-Json -Depth 6) -replace "`r`n", "`n"
[System.IO.File]::WriteAllBytes($Report, (New-Object System.Text.UTF8Encoding($false)).GetBytes($json + "`n"))

Write-Output "excel open: $($rows.Count - $failed) of $($rows.Count) opened; report at $Report"
exit 0
