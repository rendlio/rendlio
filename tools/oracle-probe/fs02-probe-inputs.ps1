#Requires -Version 7
<#
.SYNOPSIS
    FS-02 open decisions 1, 2, 3, 5, 6, 8 and 9 — the seven probe-tier inputs under
    `corpus/probe/FS-02/`: regenerate them, and ask desktop Excel whether it loads them.

.DESCRIPTION
    The seven workbooks are written by `tests/Rendlio.Harness/NumFixtures.ProbeInputs.cs` into the
    git-ignored probe tier (FS-13 §1.2), so nothing under `corpus/` is committed and the durable
    evidence is three things: the generator, the SHA-256 of what it writes, and the load verdict
    desktop Excel gave those bytes — `docs/internal/oracle-probes/FS-02-num-fixture-load.md` §13.
    `NumProbeInputTests` holds the generator to the recorded hashes; this script is what produced
    the verdicts beside them, so the next contributor can re-derive the table instead of trusting it.

      write — regenerates the seven inputs through the test project's opt-in switch
              (RENDLIO_WRITE_PROBE_INPUTS=1), the same shape as NumFixtureRegeneration's. Last
              run's inputs are deleted first, so a directory the generator no longer owns cannot be
              probed as though it did.
      open  — opens each input in its OWN fresh Excel instance under the FS-13 §2.2 pinned
              settings and prints one table row per input: path, SHA-256, verdict. A refusal can
              leave an automation instance unable to open the next file — the load record's §1 and
              §9.3 measured exactly that — so no instance is shared between two inputs.
      all   — write, then open.

    It settles NOTHING about what Excel prints. "Excel loads these bytes" is a file-level fact the
    ledger needs and is not an answer to any of the seven open decisions, all of which stay queued
    to the FS-13 §2 rig (`docs/internal/oracle-probes/FS-02-open-1-2-3-5-6-7-8-9.md`). The one
    input of the eight that is also a gating assertion, OPEN-7's `spec/fixtures/NUM/ampm-case/`,
    is a committed fixture and is probed by `tools/fixture-verdicts` like every other one.

    Output goes to `oracle-output/FS-02-probe-inputs/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the record plus the
    generator.

.NOTES
    Deviates from FS-13 §2 the same way every driver here does: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build it observed, claiming nothing about
    any other. Every §2.2 setting IS applied, verbatim, below.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs02-probe-inputs.ps1 -Verb all
#>
[CmdletBinding()]
param(
    [ValidateSet('write', 'open', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$ProbeRoot = Join-Path $RepoRoot 'corpus/probe/FS-02'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-02-probe-inputs'
$TestProject = Join-Path $RepoRoot 'tests/Rendlio.NumberFormats.Tests'
$WriterTest = 'FullyQualifiedName~NumProbeInputTests.Writes_the_probe_inputs_only_when_asked'

# --- FS-13 §2.2 pinned settings, and Workbooks.Open's argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched. Same rule as fs04-open-1-8.ps1, and for the same reason: this script is meant to
# be re-run, and a blanket sweep force-closes somebody's unsaved workbook with no recovery dialog.
$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the verdicts matter — ' +
            'the FS-13 §2.2 settings are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false
    return $excel
}

# Workbooks.Open through Type.InvokeMember with all FIFTEEN arguments — Filename, UpdateLinks,
# ReadOnly, Format, Password, WriteResPassword, IgnoreReadOnlyRecommended, Origin, Delimiter,
# Editable, Notify, Converter, AddToMru, Local, CorruptLoad — so `xlNormalLoad` lands in
# CorruptLoad and not in Local. PowerShell's own COM adapter refuses the fifteen-argument call in
# every form (tools/oracle-probe/README.md §3), which is why this is not `$excel.Workbooks.Open(…)`.
function Open-Probe([object] $excel, [string] $path) {
    $books = $excel.Workbooks
    return $books.GetType().InvokeMember(
        'Open', [System.Reflection.BindingFlags]::InvokeMethod, $null, $books,
        @($path, 0, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $false,
            [Type]::Missing, $false, [Type]::Missing, $XlNormalLoad))
}

function Stop-Excel([object] $workbook, [object] $excel) {
    if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue

    # WAIT for them rather than trusting the kill: `open` starts one instance per input, back to
    # back, and a dying instance the next New-Excel snapshots as PRE-EXISTING is un-killable for
    # the rest of the run — the one leak this driver must not have, because a surviving EXCEL.EXE
    # holds a handle on the worktree.
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

# The four-part file version of the EXCEL.EXE this instance runs from — the build the record
# states, and the only thing it claims about Excel. `Application.Build` is the third part alone.
function Get-ExcelBuild([object] $excel) {
    $path = $excel.Path
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $path $name
        if (Test-Path $exe) { return (Get-Item $exe).VersionInfo.ProductVersion }
    }

    return "$($excel.Version).$($excel.Build)"
}

function Invoke-Write {
    if (Test-Path -LiteralPath $ProbeRoot) { Remove-Item -LiteralPath $ProbeRoot -Recurse -Force }

    $env:RENDLIO_WRITE_PROBE_INPUTS = '1'
    try {
        & dotnet test $TestProject --filter $WriterTest -nologo -v q
        if ($LASTEXITCODE -ne 0) { throw "dotnet test exited $LASTEXITCODE; the probe-tier inputs were not written." }
    }
    finally {
        Remove-Item Env:RENDLIO_WRITE_PROBE_INPUTS -ErrorAction SilentlyContinue
    }

    $written = @(Get-ChildItem -LiteralPath $ProbeRoot -Filter input.xlsx -Recurse)
    ''
    "=== wrote $($written.Count) probe-tier input(s) under corpus/probe/FS-02/ ==="
    foreach ($file in $written) {
        "  " + [IO.Path]::GetRelativePath($RepoRoot, $file.FullName).Replace('\', '/')
    }
}

function Invoke-Open {
    if (-not (Test-Path -LiteralPath $ProbeRoot)) {
        throw "No probe-tier inputs under $ProbeRoot. Run -Verb write first."
    }

    $inputs = @(Get-ChildItem -LiteralPath $ProbeRoot -Directory | Sort-Object Name |
            ForEach-Object { Join-Path $_.FullName 'input.xlsx' } | Where-Object { Test-Path -LiteralPath $_ })
    if ($inputs.Count -eq 0) { throw "No input.xlsx under $ProbeRoot. Run -Verb write first." }

    # Delete last run's artefacts before writing this run's, so a stale table from a luckier run
    # cannot be mistaken for current evidence.
    New-Item -ItemType Directory -Force $OutDir | Out-Null
    $report = Join-Path $OutDir 'verdicts.md'
    if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report -Force }

    $build = $null
    $rows = @('| input | sha256 | verdict |', '|---|---|---|')
    ''
    '=== Excel load verdicts, one fresh instance per input ==='
    foreach ($path in $inputs) {
        $relative = [IO.Path]::GetRelativePath($RepoRoot, $path).Replace('\', '/')
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $excel = $null
        $workbook = $null
        $detail = ''
        try {
            $excel = New-Excel
            if (-not $build) { $build = Get-ExcelBuild $excel }
            try {
                $workbook = Open-Probe $excel $path
                $verdict = 'opens'
            }
            catch {
                # The observation, not an error in the driver: with DisplayAlerts off, the repair
                # prompt a human sees is a failed Open, and the two are the same reading.
                $verdict = 'refuses'
                $detail = '  (' + ($_.Exception.Message -replace '\s+', ' ') + ')'
            }
        }
        finally { Stop-Excel $workbook $excel }

        $rows += "| ``$relative`` | ``$hash`` | **$verdict** |"
        "{0,-46} {1,-8} {2}{3}" -f $relative, $verdict, $hash, $detail
    }

    ''
    "Excel build (EXCEL.EXE file version): $build"
    ''
    $rows
    $rows | Set-Content -LiteralPath $report -Encoding utf8
    "written to $([IO.Path]::GetRelativePath($RepoRoot, $report).Replace('\', '/'))"
}

switch ($Verb) {
    'write' { Invoke-Write }
    'open' { Invoke-Open }
    'all' { Invoke-Write; Invoke-Open }
}
