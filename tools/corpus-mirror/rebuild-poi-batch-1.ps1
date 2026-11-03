#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Reconstitutes the Apache POI half of the local corpus mirror from its committed record.

.DESCRIPTION
    FS-13 §1.1 keeps `corpus/` out of git, so the 328 entries the first intake batch admitted exist
    only in whatever working copy last wrote them — and a removed worktree takes them with it. What
    IS committed is `docs/internal/corpus-intake/poi-batch-1.json`: for every `PUB-nnnn` it records
    the source file name, its SHA-256, its byte length, its §1.4 size class, its `locale`, the
    canonical URL and its feature tags. Given the same Apache POI checkout, that is enough to write
    the mirror back, byte for byte, and this script is that operation.

    It verifies rather than trusts: a source file whose SHA-256 does not match the record is not
    copied and is reported, because the record's hash is what every later run re-checks (§1.3
    rule 2). Nothing is written outside the corpus root.

    THREE sidecar fields are RE-DERIVED rather than restored, because `poi-batch-1.json` carries
    none of them: `title` (from the source file name), `notes`, and `addedDate` (the `-AddedDate`
    parameter). A rebuilt sidecar is therefore not byte-identical to the original in those three
    fields. No gate reads any of them — `harness validate` checks the id, the hash, the size class,
    the locale, the tags and the permission reference, and `harness coverage` counts tags — but the
    gap is real and is recorded in the batch summary.

    `addedDate` is the one worth watching, and it is a parameter rather than a constant for that
    reason. `harness validate` only checks that the value parses as a date, so a wrong one restamps
    328 entries' provenance and still exits 0. The default is the value `poi-batch-1.md` records for
    that batch; a batch intaken on another day needs it passed.

.PARAMETER PoiPath
    The Apache POI checkout's `test-data/spreadsheet` directory, at the commit the record pins.

.PARAMETER CorpusRoot
    The corpus root. Defaults to `corpus` beside this repository, which is `paths.corpus` in
    `spec/harness-config.yaml`.

.PARAMETER SmokeRecord
    The batch record whose `smokeSet` decides which entries get `smoke: true`. Defaults to the
    committed `docs/internal/corpus-intake/gap-batch-2.json`.

.PARAMETER AddedDate
    The `addedDate` every rebuilt sidecar gets, ISO `yyyy-MM-dd`. Defaults to `2026-08-30`, which is
    what `poi-batch-1.md` records for that batch. `poi-batch-1.json` does not carry the field, so
    this is a re-derivation and not a restore.

.EXAMPLE
    pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath C:\src\poi\test-data\spreadsheet
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $PoiPath,

    [string] $CorpusRoot,

    [string] $SmokeRecord,

    [ValidatePattern('^\d{4}-\d{2}-\d{2}$')]
    [string] $AddedDate = '2026-08-30'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $CorpusRoot) { $CorpusRoot = Join-Path $repoRoot 'corpus' }
if (-not $SmokeRecord) { $SmokeRecord = Join-Path $repoRoot 'docs/internal/corpus-intake/gap-batch-2.json' }

$recordPath = Join-Path $repoRoot 'docs/internal/corpus-intake/poi-batch-1.json'
if (-not (Test-Path -LiteralPath $recordPath)) {
    throw "The batch record is missing: $recordPath"
}
if (-not (Test-Path -LiteralPath $PoiPath)) {
    throw "The Apache POI test-data directory is missing: $PoiPath"
}

$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
$commit = $record.dataset.commit

$smoke = @{}
if (Test-Path -LiteralPath $SmokeRecord) {
    $set = (Get-Content -LiteralPath $SmokeRecord -Raw | ConvertFrom-Json).smokeSet
    foreach ($pick in $set) { $smoke[$pick.id] = $true }
}

$publicRoot = Join-Path $CorpusRoot 'public'
New-Item -ItemType Directory -Force -Path $publicRoot | Out-Null

$written = 0
$mismatched = New-Object System.Collections.Generic.List[string]
$missing = New-Object System.Collections.Generic.List[string]
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

foreach ($entry in $record.entries) {
    $source = Join-Path $PoiPath $entry.sourceFile
    if (-not (Test-Path -LiteralPath $source)) {
        $missing.Add("$($entry.id) $($entry.sourceFile)")
        continue
    }

    $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $entry.sha256) {
        $mismatched.Add("$($entry.id) $($entry.sourceFile): record $($entry.sha256), found $hash")
        continue
    }

    $directory = Join-Path $publicRoot $entry.id
    New-Item -ItemType Directory -Force -Path $directory | Out-Null

    # FS-13 §1.2: an entry holds exactly one workbook, so the other spelling must not survive a
    # rerun — both present at once is HRN005.
    $other = if ($entry.workbook -eq 'workbook.xlsm') { 'workbook.xlsx' } else { 'workbook.xlsm' }
    $otherPath = Join-Path $directory $other
    if (Test-Path -LiteralPath $otherPath) { Remove-Item -LiteralPath $otherPath -Force }

    Copy-Item -LiteralPath $source -Destination (Join-Path $directory $entry.workbook) -Force

    $title = [System.IO.Path]::GetFileNameWithoutExtension($entry.sourceFile)
    $isSmoke = if ($smoke.ContainsKey($entry.id)) { 'true' } else { 'false' }

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("id: $($entry.id)")
    $lines.Add("title: `"$title`"")
    $lines.Add('source:')
    $lines.Add('  kind: public-licence')
    $lines.Add("  origin: `"Apache POI test-data/spreadsheet at $commit`"")
    $lines.Add("  url: `"$($entry.url)`"")
    $lines.Add('  licence: Apache-2.0')
    $lines.Add('  permissionRef: null')
    $lines.Add("sha256: `"$($entry.sha256)`"")
    $lines.Add("sizeClass: $($entry.sizeClass)")
    $lines.Add("locale: $($entry.locale)")
    $lines.Add('features:')
    foreach ($feature in $entry.features) { $lines.Add("  - $feature") }
    $lines.Add("smoke: $isSmoke")
    $lines.Add("addedDate: $AddedDate")
    $lines.Add("notes: `"Apache POI test-data entry $($entry.sourceFile); locale basis $($entry.localeBasis).`"")

    $text = ($lines -join "`n") + "`n"
    [System.IO.File]::WriteAllBytes((Join-Path $directory 'meta.yaml'), $utf8NoBom.GetBytes($text))
    $written++
}

Write-Output "corpus: $written of $($record.entries.Count) entries written to $publicRoot."
if ($missing.Count -gt 0) {
    Write-Output "missing from the POI checkout ($($missing.Count)):"
    foreach ($line in $missing) { Write-Output "  $line" }
}
if ($mismatched.Count -gt 0) {
    Write-Output "SHA-256 mismatch ($($mismatched.Count)) - not written:"
    foreach ($line in $mismatched) { Write-Output "  $line" }
}

if ($missing.Count -gt 0 -or $mismatched.Count -gt 0) { exit 1 }
exit 0
