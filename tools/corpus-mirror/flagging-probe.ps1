#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Asks the engine, file by file, whether it tells the truth about what it cannot yet render.

.DESCRIPTION
    RUBRIC §8: for a corpus file f, let O(f) be the tags in f's sidecar whose milestone is beyond the
    release under test. The rule has TWO requirements and this script measures ONE of them.

    MEASURED — §8's first sentence. f passes only if, for every t in O(f), the compat report carries
    a `features[]` entry with `id = t`, a status in {approximated, unsupported, skipped}, and
    `count >= 1`. This runs `rendlio sheets diagnose --report` over each file and reads the
    `features[]` it produced.

    NOT MEASURED — §8's second sentence: "in the `ofl-only` profile, every substituted font must
    additionally appear in `fonts.substitutions`". This script runs `diagnose`, which writes no
    document (FS-10 §3), so no run of it says anything about that sentence either way. It is not a
    half that came out clean; it is a half nobody has looked at, and the honest-flagging population
    was authored with nine workbooks defaulting to Aptos precisely to exercise it. Two blockers on it
    have gone and one has not: `sheets convert` does paginate and emit documents today (RE-886's
    stale line, corrected by RE-1157), and both halves of the mirror rebuild from this repository, so
    all ten Aptos-defaulting files are reachable (RE-1296). What remains is that §8's sentence is
    conditioned on a profile `convert` cannot be told to use — it takes `--fonts-dir` and
    `--use-system-fonts` and no font-profile selector — and whose faces are fetched into a git-ignored
    directory (ADR-014). A `convert` mode here needs a way to select the profile as well.

    That same missing render is why an ABSENT tag is two different findings, and the report says
    which. `absence: unreferenced` means no front references the id anywhere in `src/` — nothing
    detects the construct, so no stage of any build would report it, and that is a gap against "no
    silent approximation". `absence: unreported` means a front DOES reference it and `diagnose` did
    not reach that front — `F-LAY-halign-justify` is the standing example, emitted `approximated`
    by `Rendlio.Layout`'s cell-content pass, which is the layout stage `diagnose` does not run (it was
    `F-LAY-bw-draft` until RE-1458 gave `diagnose` the print-settings classification). The
    first is a statement about the product; the second is a statement about this measurement, and
    reading them as one finding overstates the product's silence. Both still fail §8, which asks for
    the entry to be present and does not care why it is not.

    KNOWN LIMIT OF THAT SPLIT, measured 2026-12-02 (RE-1296) by driving `convert` over every carrier
    of every always-absent id: the reference scan below is TEXTUAL, so a `Features.*` constant
    mentioned inside a string literal counts as a front. `F-PDF-images` is classified `unreported` on
    exactly that basis — its only mention under `src/` is inside a `NotSupportedException` message in
    `PngRasteriser.cs` whose own text says the build cannot raise the entry — and a render reports it
    on 0 of its 21 carriers. `F-CHT-stacked` fails the other way: it has a real `report.Add` site and
    neither mode reports it. So read `unreported` as "some file under `src/` mentions the id", which
    is weaker than the word says, until this scan can tell a call from a string.

    It is a MEASUREMENT, not a gate, and it is not scoring: a fidelity number comes out of
    `harness score`, which still refuses every corpus file — RUBRIC §12 was signed on 2026-11-27
    (RE-1144) and the oracle build pinned the same day (RE-1143), so the refusal is now FS-13 §2.5's
    font-profile lock, `ms-fonts` being unregistered — and this probe produces nothing of the kind
    either way. What this produces is the per-tag verdict table the honest-flagging
    population was authored to produce, and it exits 0 whatever it finds — the finding is the output.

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

# Which ids any front references at all, for the absence split above. CONTRIBUTING.md makes the generated
# `Features.*` constants the only route to a feature id in engine code, so the constant name is the
# whole question — an id nothing names cannot be reported by any stage of any build.
$constants = @{}
$generated = Join-Path $repoRoot 'src/Rendlio.Report/Features.g.cs'
foreach ($line in Get-Content -LiteralPath $generated) {
    if ($line -match '^\s*public const string\s+(?<name>F_[A-Za-z0-9_]+)\s*=\s*"(?<id>F-[A-Za-z0-9-]+)"\s*;') {
        $constants[$Matches['id']] = $Matches['name']
    }
}
if ($constants.Count -lt 100) { throw 'src/Rendlio.Report/Features.g.cs did not read.' }

$referenced = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
$sources = Get-ChildItem -LiteralPath (Join-Path $repoRoot 'src') -Recurse -File -Filter '*.cs' |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.FullName -ne $generated }
foreach ($file in $sources) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    foreach ($match in [regex]::Matches($text, 'Features\.(?<name>F_[A-Za-z0-9_]+)')) {
        [void] $referenced.Add($match.Groups['name'].Value)
    }
}
# Positive control: a scan that matched nothing would call every absence a product gap.
if ($referenced.Count -lt 20) { throw 'no Features.* reference was found under src/.' }

$publicRoot = Join-Path $CorpusRoot 'public'
$entries = Get-ChildItem -LiteralPath $publicRoot -Directory | Sort-Object Name
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("rendlio-flagging-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $temp | Out-Null

$rows = New-Object System.Collections.Generic.List[object]
$filesWithStretch = 0
$passing = 0
$unreferenced = 0
$unreported = 0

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
                $absence = if ($constants.ContainsKey($tag) -and $referenced.Contains($constants[$tag])) {
                    $unreported++
                    'unreported'
                }
                else {
                    $unreferenced++
                    'unreferenced'
                }

                $verdicts.Add([ordered]@{
                    featureId = $tag
                    milestone = $milestones[$tag]
                    status    = 'absent'
                    absence   = $absence
                    count     = 0
                    passes    = $false
                })
                $entryPasses = $false
                continue
            }

            $status = $reported[$tag].status
            $count = $reported[$tag].count
            $ok = ($status -in @('approximated', 'unsupported', 'skipped')) -and ($count -ge 1)
            if (-not $ok) { $entryPasses = $false }
            $verdicts.Add([ordered]@{
                featureId = $tag
                milestone = $milestones[$tag]
                status    = $status
                absence   = $null
                count     = $count
                passes    = $ok
            })
        }

        if ($entryPasses) { $passing++ }
        $rows.Add([ordered]@{ id = $entry.Name; stretchTags = $stretch.Count; passes = $entryPasses; tags = $verdicts })
    }
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

$document = [ordered]@{
    schemaVersion      = 2
    mode               = 'diagnose'
    measured           = 'RUBRIC section 8, first sentence: every tag in O(f) present in features[] with status approximated, unsupported or skipped and count >= 1.'
    notMeasured        = 'RUBRIC section 8, second sentence: in the ofl-only profile every substituted font must additionally appear in fonts.substitutions. This probe runs diagnose, which writes no document (FS-10 section 3). sheets convert does paginate and emit PDF and PNG today and every Aptos-defaulting corpus file reports fonts.substitutions under it, so what blocks this sentence is neither the command nor the population: it is the profile, which convert has no option to select and whose faces are fetched into a git-ignored directory (ADR-014).'
    files              = $filesWithStretch
    passing            = $passing
    failing            = $filesWithStretch - $passing
    absentUnreferenced = $unreferenced
    absentUnreported   = $unreported
    rows               = $rows
}

$directory = Split-Path -Parent $Report
if ($directory) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
$json = ($document | ConvertTo-Json -Depth 8) -replace "`r`n", "`n"
[System.IO.File]::WriteAllBytes($Report, (New-Object System.Text.UTF8Encoding($false)).GetBytes($json + "`n"))

Write-Output "honest flagging (diagnose only): $passing of $filesWithStretch files with a non-M1 tag pass; report at $Report"
Write-Output "absent tags: $unreferenced referenced by no front, $unreported referenced but on a stage diagnose does not run."
Write-Output "not measured: section 8's ofl-only fonts.substitutions half, which needs a render."
exit 0
