#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Reconstitutes the Apache POI half of the local corpus mirror from its committed record.

.DESCRIPTION
    FS-13 §1.1 keeps `corpus/` out of git, so the 328 entries the first intake batch admitted exist
    only in whatever working copy last wrote them — and a removed worktree takes them with it. What
    survives is the batch record `poi-batch-1.json`, an unpublished corpus-intake record this
    repository does not carry: for every `PUB-nnnn` it records
    the source file name, its SHA-256, its byte length, its §1.4 size class, its `locale`, the
    canonical URL, its feature tags, its `title` and its `notes`, and at batch level the one
    `addedDate` every sidecar of the batch carries. Given the same Apache POI checkout, that is
    enough to write the mirror back, byte for byte, and this script is that operation.

    It verifies rather than trusts: a source file whose SHA-256 does not match the record is not
    copied and is reported, because the record's hash is what every later run re-checks (§1.3
    rule 2). Nothing is written outside the corpus root.

    NO sidecar field is re-derived. Every value written below is either a constant of the batch
    (`source.kind`, `licence`, `permissionRef`) or a field read out of the record, and a record
    missing one is an error rather than a guess — which is the whole reason the record grew
    `title`, `notes` and `addedDate` after RE-668 rebuilt the mirror without them.

    That error arrives before the mirror does. The record is read whole — every entry, every field —
    up front, so a record with a gap in it stops a rebuild rather than interrupting one: nothing is
    created, and the operator is not left guessing how much of a git-ignored tree is now half a
    mirror. Only after the read does the first directory appear.

    `addedDate` is the field that made the difference. `harness validate` only checks that the
    value parses as a date, so a wrong one restamps 328 entries' provenance and still exits 0:
    nothing downstream can catch it, so the value has to come from the record and there has to be
    no way to supply another. It is read from the batch, where a per-batch intake date belongs and
    where `gap-batch-2.json` already keeps it.

.PARAMETER PoiPath
    The Apache POI checkout's `test-data/spreadsheet` directory, at the commit the record pins.

.PARAMETER CorpusRoot
    The corpus root. Defaults to `corpus` beside this repository, which is `paths.corpus` in
    `spec/harness-config.yaml`.

.PARAMETER Record
    The batch record to rebuild from: `poi-batch-1.json`, which is the only one that describes this
    batch, or a record whose sources are at hand when the rebuild is being exercised. Required: the
    record is unpublished and this repository does not carry it, so there is no default.

.PARAMETER SmokeRecord
    The batch record whose `smokeSet` decides which entries get `smoke: true`: `gap-batch-2.json`,
    also an unpublished corpus-intake record. Required, for the same reason.

.EXAMPLE
    pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath C:\src\poi\test-data\spreadsheet -Record <records>\poi-batch-1.json -SmokeRecord <records>\gap-batch-2.json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $PoiPath,

    [string] $CorpusRoot,

    [Parameter(Mandatory = $true)]
    [string] $Record,

    [Parameter(Mandatory = $true)]
    [string] $SmokeRecord
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# A field the record must state. Absent or blank is an error and not a fallback: a sidecar written
# from a guessed value passes `harness validate` and is wrong in the mirror, which is exactly the
# failure the three added fields close.
function Get-RecordField {
    param(
        [Parameter(Mandatory = $true)] $Holder,
        [Parameter(Mandatory = $true)] [string] $Name,
        [Parameter(Mandatory = $true)] [string] $Owner
    )

    $property = $Holder.PSObject.Properties[$Name]
    if ($null -eq $property -or [string]::IsNullOrWhiteSpace([string] $property.Value)) {
        throw "$Owner does not state '$Name'. The record is the source of every sidecar field; " +
            'this script re-derives none of them.'
    }

    return [string] $property.Value
}

# A YAML double-quoted scalar. Every value below comes out of a record rather than off a file name,
# so a quote or a backslash in one would end the scalar early and write a sidecar that does not
# parse — a silent corruption, since the writer would still exit 0.
function ConvertTo-YamlQuoted {
    param([Parameter(Mandatory = $true)] [AllowEmptyString()] [string] $Value)

    $escaped = $Value.Replace('\', '\\').Replace('"', '\"').Replace("`r", '\r').Replace("`n", '\n')
    return '"' + $escaped + '"'
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $CorpusRoot) { $CorpusRoot = Join-Path $repoRoot 'corpus' }

if (-not (Test-Path -LiteralPath $Record)) {
    throw "The batch record is missing: $Record"
}
if (-not (Test-Path -LiteralPath $PoiPath)) {
    throw "The Apache POI test-data directory is missing: $PoiPath"
}

$document = Get-Content -LiteralPath $Record -Raw | ConvertFrom-Json
$commit = Get-RecordField $document.dataset 'commit' 'the record dataset'
$addedDate = Get-RecordField $document 'addedDate' 'the batch record'
if ($addedDate -notmatch '^\d{4}-\d{2}-\d{2}$') {
    throw "The record's addedDate is '$addedDate', which is not an ISO yyyy-MM-dd date."
}

$smoke = @{}
if (Test-Path -LiteralPath $SmokeRecord) {
    $set = (Get-Content -LiteralPath $SmokeRecord -Raw | ConvertFrom-Json).smokeSet
    foreach ($pick in $set) { $smoke[$pick.id] = $true }
}

# Every value the mirror gets written from, read out of the record before a byte of it is touched.
# Reading each entry as its turn came would fail on the entry that holds the gap — with the earlier
# ones already on disk under a git-ignored root (FS-13 §1.1), where nothing would show them, and with
# the closing "N of M entries written" line skipped by the throw, so the run's own account of how far
# it got is the one output that never prints. Read whole, a rebuild either starts or does not.
$plan = New-Object System.Collections.Generic.List[object]
foreach ($entry in $document.entries) {
    $id = Get-RecordField $entry 'id' 'an entry'
    $plan.Add([pscustomobject] @{
        Id         = $id
        SourceFile = Get-RecordField $entry 'sourceFile' $id
        Workbook   = Get-RecordField $entry 'workbook' $id
        Sha256     = Get-RecordField $entry 'sha256' $id
        SizeClass  = Get-RecordField $entry 'sizeClass' $id
        Locale     = Get-RecordField $entry 'locale' $id
        Title      = Get-RecordField $entry 'title' $id
        Notes      = Get-RecordField $entry 'notes' $id

        # `url` and `features` are stated values that may legitimately be empty, so the blank rule
        # would be wrong for them: a blank url writes `url: ""`, which is passing a stated value
        # through rather than guessing at one. Naming them here is still what puts them in this
        # pass — Set-StrictMode turns an absent property into a throw at this point.
        Url        = [string] $entry.url
        Features   = @($entry.features)
    })
}

$publicRoot = Join-Path $CorpusRoot 'public'
New-Item -ItemType Directory -Force -Path $publicRoot | Out-Null

$written = 0
$mismatched = New-Object System.Collections.Generic.List[string]
$missing = New-Object System.Collections.Generic.List[string]
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

foreach ($item in $plan) {
    $source = Join-Path $PoiPath $item.SourceFile
    if (-not (Test-Path -LiteralPath $source)) {
        $missing.Add("$($item.Id) $($item.SourceFile)")
        continue
    }

    $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $item.Sha256) {
        $mismatched.Add("$($item.Id) $($item.SourceFile): record $($item.Sha256), found $hash")
        continue
    }

    $directory = Join-Path $publicRoot $item.Id
    New-Item -ItemType Directory -Force -Path $directory | Out-Null

    # FS-13 §1.2: an entry holds exactly one workbook, so the other spelling must not survive a
    # rerun — both present at once is HRN005.
    $other = if ($item.Workbook -eq 'workbook.xlsm') { 'workbook.xlsx' } else { 'workbook.xlsm' }
    $otherPath = Join-Path $directory $other
    if (Test-Path -LiteralPath $otherPath) { Remove-Item -LiteralPath $otherPath -Force }

    Copy-Item -LiteralPath $source -Destination (Join-Path $directory $item.Workbook) -Force

    $isSmoke = if ($smoke.ContainsKey($item.Id)) { 'true' } else { 'false' }

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("id: $($item.Id)")
    $lines.Add("title: $(ConvertTo-YamlQuoted $item.Title)")
    $lines.Add('source:')
    $lines.Add('  kind: public-licence')
    $lines.Add("  origin: $(ConvertTo-YamlQuoted "Apache POI test-data/spreadsheet at $commit")")
    $lines.Add("  url: $(ConvertTo-YamlQuoted $item.Url)")
    $lines.Add('  licence: Apache-2.0')
    $lines.Add('  permissionRef: null')
    $lines.Add("sha256: $(ConvertTo-YamlQuoted $item.Sha256)")
    $lines.Add("sizeClass: $($item.SizeClass)")
    $lines.Add("locale: $($item.Locale)")
    $lines.Add('features:')
    foreach ($feature in $item.Features) { $lines.Add("  - $feature") }
    $lines.Add("smoke: $isSmoke")
    $lines.Add("addedDate: $addedDate")
    $lines.Add("notes: $(ConvertTo-YamlQuoted $item.Notes)")

    $text = ($lines -join "`n") + "`n"
    [System.IO.File]::WriteAllBytes((Join-Path $directory 'meta.yaml'), $utf8NoBom.GetBytes($text))
    $written++
}

Write-Output "corpus: $written of $($plan.Count) entries written to $publicRoot."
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
