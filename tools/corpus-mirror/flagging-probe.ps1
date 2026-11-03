#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Asks the engine, file by file, whether it tells the truth about what it cannot yet render.

.DESCRIPTION
    RUBRIC §8: for a corpus file f, let O(f) be the tags in f's sidecar whose milestone is beyond the
    release under test. f passes the honest-flagging test only if, for every t in O(f), the compat
    report carries a `features[]` entry with `id = t`, a status in {approximated, unsupported,
    skipped}, and `count >= 1`. This script measures the half of that a build with no layout stage
    and no output stage can measure: it runs `rendlio sheets diagnose --report` over each file and
    reads the `features[]` it produced.

    It is a MEASUREMENT, not a gate, and it is not scoring: `docs/RUBRIC.md` v1.0.0 §12 carries three
    blank signature rows and `spec/harness-config.yaml` records `rubric.signedDate: null`, so no
    fidelity number may exist. What this produces is the per-tag verdict table the honest-flagging
    population was authored to produce, and it exits 0 whatever it finds — the finding is the output.

    `sheets convert` is not available in this build, so a tag the engine only reaches in layout or in
    the writer cannot be observed here at all. Those show as `absent`; that is a statement about this
    build, and the batch summary says so rather than reading it as a defect in the file.

.PARAMETER Report
    Where to write the machine-readable verdict table. Defaults to
    `artifacts/corpus-mirror/flagging-probe.json`.

.PARAMETER CorpusRoot
    The corpus root. Defaults to `corpus` beside this repository.

.EXAMPLE
    pwsh -File tools/corpus-mirror/flagging-probe.ps1
#>
[CmdletBinding()]
param(
    [string] $Report,
    [string] $CorpusRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $CorpusRoot) { $CorpusRoot = Join-Path $repoRoot 'corpus' }
if (-not $Report) { $Report = Join-Path $repoRoot 'artifacts/corpus-mirror/flagging-probe.json' }

$cli = Join-Path $repoRoot 'src/Rendlio.Cli/bin/Debug/net10.0/Rendlio.Cli.exe'
if (-not (Test-Path -LiteralPath $cli)) {
    throw "Build the CLI first: dotnet build src/Rendlio.Cli. Expected $cli"
}

# The registry is the milestone oracle; O(f) is every tag whose milestone is not M1.
$milestones = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $repoRoot 'spec/features.yaml')) {
    if ($line -match '^\s*-\s*\{\s*id:\s*(?<id>F-[A-Za-z0-9-]+)\s*,.*?milestone:\s*(?<m>[A-Za-z0-9]+)\s*,') {
        $milestones[$Matches['id']] = $Matches['m']
    }
}
if ($milestones.Count -lt 100) { throw 'spec/features.yaml did not read.' }

$publicRoot = Join-Path $CorpusRoot 'public'
$entries = Get-ChildItem -LiteralPath $publicRoot -Directory | Sort-Object Name
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("rendlio-flagging-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $temp | Out-Null

$rows = New-Object System.Collections.Generic.List[object]
$filesWithStretch = 0
$passing = 0

try {
    foreach ($entry in $entries) {
        $sidecar = Join-Path $entry.FullName 'meta.yaml'
        if (-not (Test-Path -LiteralPath $sidecar)) { continue }

        $tags = New-Object System.Collections.Generic.List[string]
        $inFeatures = $false
        foreach ($line in Get-Content -LiteralPath $sidecar) {
            if ($line -eq 'features:') { $inFeatures = $true; continue }
            if ($inFeatures) {
                if ($line -match '^\s+-\s+(?<id>F-[A-Za-z0-9-]+)\s*$') { $tags.Add($Matches['id']); continue }
                $inFeatures = $false
            }
        }

        $stretch = @($tags | Where-Object { $milestones.ContainsKey($_) -and $milestones[$_] -ne 'M1' })
        if ($stretch.Count -eq 0) { continue }
        $filesWithStretch++

        $workbook = Join-Path $entry.FullName 'workbook.xlsx'
        if (-not (Test-Path -LiteralPath $workbook)) { $workbook = Join-Path $entry.FullName 'workbook.xlsm' }

        $reportPath = Join-Path $temp ($entry.Name + '.json')
        & $cli sheets diagnose $workbook --report $reportPath *> $null

        $reported = @{}
        if (Test-Path -LiteralPath $reportPath) {
            foreach ($feature in (Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json).features) {
                $reported[$feature.id] = $feature
            }
        }

        $entryPasses = $true
        $verdicts = New-Object System.Collections.Generic.List[object]
        foreach ($tag in ($stretch | Sort-Object)) {
            if (-not $reported.ContainsKey($tag)) {
                $verdicts.Add([ordered]@{ featureId = $tag; milestone = $milestones[$tag]; status = 'absent'; count = 0; passes = $false })
                $entryPasses = $false
                continue
            }

            $status = $reported[$tag].status
            $count = $reported[$tag].count
            $ok = ($status -in @('approximated', 'unsupported', 'skipped')) -and ($count -ge 1)
            if (-not $ok) { $entryPasses = $false }
            $verdicts.Add([ordered]@{ featureId = $tag; milestone = $milestones[$tag]; status = $status; count = $count; passes = $ok })
        }

        if ($entryPasses) { $passing++ }
        $rows.Add([ordered]@{ id = $entry.Name; stretchTags = $stretch.Count; passes = $entryPasses; tags = $verdicts })
    }
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

$document = [ordered]@{
    schemaVersion = 1
    mode          = 'diagnose'
    note          = 'RUBRIC section 8 measured through diagnose only; sheets convert is not available in this build.'
    files         = $filesWithStretch
    passing       = $passing
    failing       = $filesWithStretch - $passing
    rows          = $rows
}

$directory = Split-Path -Parent $Report
if ($directory) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
$json = ($document | ConvertTo-Json -Depth 8) -replace "`r`n", "`n"
[System.IO.File]::WriteAllBytes($Report, (New-Object System.Text.UTF8Encoding($false)).GetBytes($json + "`n"))

Write-Output "honest flagging (diagnose only): $passing of $filesWithStretch files with a non-M1 tag pass; report at $Report"
exit 0
