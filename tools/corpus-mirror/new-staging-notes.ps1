#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Writes the NOTES.md skeleton for an operator staging directory — one block per staged workbook,
    the four constant keys filled in from the arguments and `visual` left empty for the operator.

.DESCRIPTION
    `harness intake --staging <dir>` reads a NOTES.md whose grammar is `docs/CORPUS-INTAKE.md` §4:
    one `## <file>` block per staged workbook, five keys, one fact per line, each heading naming its
    file relative to the staging root and forward-slashed. Four of the five are the same for every
    file of a batch acquired in one sitting — `origin`, `permissionRef`, `publishable` and `locale`
    — and the fifth, `visual`, is a sentence only the person who opened the workbook can write.

    So this is a TYPING AID and nothing else. It fills the four constants in from its arguments,
    writes an empty `visual` line on every block, and decides nothing: it allocates no id, opens no
    workbook, copies no bytes, and authors no permission evidence. The operator reviews every block
    and writes every `visual` line before the sweep is run, and the SWEEP is what says whether the
    skeleton parses. This script exiting 0 is not a verdict on the batch.

    IT MATCHES THE READER RATHER THAN APPROXIMATING IT. Files are enumerated recursively, named
    relative to the staging root, forward-slashed, and ordered ORDINALLY — which is how
    `IntakeProcedure.OverStaging` orders the tree it walks, and ordinal is what keeps one staging
    tree to one verdict on Windows and on Linux alike (`docs/DEVELOPMENT.md` §6 checklist row 2).
    `.xlsx` and `.xlsm` are matched case-insensitively, as `IsWorkbook` matches them. Everything
    else in the directory gets no block — `PROVENANCE.md`, a `*.reference.pdf` companion — because
    the sweep sets those aside unscreened and a block naming one would be a note about a file that
    is not a candidate.

    FIVE REFUSALS, AND EACH OF THEM IS A DECISION THIS SCRIPT DOES NOT MAKE:

    1. `-Staging` names no directory. There is nothing to enumerate and a skeleton over an empty
       guess is worse than no skeleton.
    2. A NOTES.md is already there. The `visual` lines in it are hand-written and exist in one copy;
       an overwrite would destroy the only part of the file a tool cannot reproduce. Move the old
       one aside deliberately if that is really what you want.
    3. `-PermissionRef` names no file. `docs/CORPUS-INTAKE.md` §1 is flat about it — no evidence, no
       intake, no override — and this script never writes into a legal store, so a reference to a
       record that does not exist is a block that will be refused at step 1 after the operator has
       typed a hundred `visual` lines against it. It is cheaper to hear it now. Where the reference
       resolves is the sweep's own rule, mirrored here: a `publishable: no` batch resolves inside
       the confidential legal store (`<store>/legal/`) on the machine `spec/harness-config.yaml`
       registers, and every other case resolves inside this repository.
    4. No `.xlsx` or `.xlsm` under `-Staging`. A NOTES.md with no block is a file the sweep reports
       as un-triaged, so writing one would turn a staging mistake into a triage finding.
    5. `-Origin`, `-PermissionRef` or `-Locale` carries a line break. The grammar is one fact per
       line and a wrapped sentence is a finding rather than a continuation, so a value with a
       newline in it writes a NOTES.md that cannot parse.

    No network, no clock, no randomness, and no native command is invoked at all: two runs over the
    same directory write the same bytes, and there is no argument for a shell to glob
    (`docs/DEVELOPMENT.md` §6 checklist row 8). Nothing under `src/` calls this and no gate
    depends on it.

.PARAMETER Staging
    The staging directory to enumerate — the batch the operator has just saved. It is read, never
    written to except for the one NOTES.md this script creates, and no path of any machine is baked
    into this file: the root is always an argument.

.PARAMETER Origin
    Where the files came from and who owns them, in the operator's words — the sidecar's
    `source.origin`. One line, written verbatim onto every block.

.PARAMETER PermissionRef
    The permission record the batch rests on, relative to whichever legal store applies (see refusal
    3). Written verbatim onto every block.

.PARAMETER Locale
    BCP-47, the authoring locale of the batch. Written verbatim onto every block.

.PARAMETER Publishable
    `yes` or `no`, exactly — the two words the reader accepts, and the field that decides the tier.
    `no` makes every block a confidential hold and moves where `-PermissionRef` is resolved.

.EXAMPLE
    pwsh -File tools/corpus-mirror/new-staging-notes.ps1 `
        -Staging "$env:USERPROFILE\datasets\staging\templates-2026-12-02" `
        -Origin "Microsoft Excel template gallery, saved through the New pane by the operator" `
        -PermissionRef 'legal/2026-11-microsoft-template-terms.md' `
        -Locale en-US -Publishable no

    Writes one block per staged template, each a confidential hold, with every `visual` line empty.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Staging,

    [Parameter(Mandatory = $true)]
    [string] $Origin,

    [Parameter(Mandatory = $true)]
    [string] $PermissionRef,

    [Parameter(Mandatory = $true)]
    [string] $Locale,

    [Parameter(Mandatory = $true)]
    [ValidateSet('yes', 'no')]
    [string] $Publishable
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The reader's own constants, restated where this script has to agree with them. `NotesFileName`
# is `StagingNotes.FileName`; the two extensions are `IntakeProcedure.WorkbookExtensions`.
$NotesFileName = 'NOTES.md'
$WorkbookExtensions = @('.xlsx', '.xlsm')

# A value that goes onto a `key: value` line. One fact per line is the grammar, so a line break in
# one writes a file the reader reports rather than reads.
function Assert-OneLine {
    param(
        [Parameter(Mandatory = $true)] [AllowEmptyString()] [string] $Value,
        [Parameter(Mandatory = $true)] [string] $Name
    )

    if ([string]::IsNullOrWhiteSpace($Value)) {
        throw "$Name is blank. Every key but 'visual' is required, and a blank value is the same " +
            'finding as a missing one.'
    }

    if ($Value.Contains("`n") -or $Value.Contains("`r")) {
        throw "$Name carries a line break. The NOTES.md grammar is one fact per line " +
            '(docs/CORPUS-INTAKE.md §4), so a wrapped value is a finding rather than a ' +
            'continuation.'
    }
}

# `spec/harness-config.yaml`'s `confidentialRunner` block — the machine that IS the store and the
# store's root. Read rather than assumed, and read as two scalars out of one committed pin: no path
# of the operator's machine belongs in this file.
function Get-ConfidentialRunnerPin {
    param([Parameter(Mandatory = $true)] [string] $ConfigPath)

    if (-not (Test-Path -LiteralPath $ConfigPath -PathType Leaf)) {
        return $null
    }

    $machine = $null
    $root = $null
    $inside = $false

    foreach ($line in [System.IO.File]::ReadAllLines($ConfigPath)) {
        if ($line -match '^confidentialRunner:') {
            $inside = $true
            continue
        }

        if (-not $inside) { continue }
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^\s') { break }

        if ($line -match '^\s+machine:\s*(.+?)\s*$') { $machine = $Matches[1].Trim('"', "'") }
        elseif ($line -match '^\s+store:\s*(.+?)\s*$') { $root = $Matches[1].Trim('"', "'") }
    }

    if ($null -eq $machine -or $null -eq $root) { return $null }
    return [pscustomobject] @{ Machine = $machine; Root = $root }
}

# `RepoLocator.TryResolveInside`, in PowerShell: a rooted or escaping reference resolves to nothing,
# because the point of the check is that the evidence is in the one place that holds evidence.
function Resolve-Inside {
    param(
        [Parameter(Mandatory = $true)] [string] $Root,
        [Parameter(Mandatory = $true)] [string] $Reference
    )

    if ([System.IO.Path]::IsPathRooted($Reference)) { return $null }

    try {
        $full = [System.IO.Path]::GetFullPath($Root)
        $candidate = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($full, $Reference))
    } catch [System.ArgumentException] {
        return $null
    } catch [System.IO.IOException] {
        return $null
    }

    $prefix = $full.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    if (-not $candidate.StartsWith($prefix, [System.StringComparison]::Ordinal)) { return $null }

    return $candidate
}

Assert-OneLine -Value $Origin -Name '-Origin'
Assert-OneLine -Value $PermissionRef -Name '-PermissionRef'
Assert-OneLine -Value $Locale -Name '-Locale'

if (-not (Test-Path -LiteralPath $Staging -PathType Container)) {
    throw "-Staging '$Staging' is not a directory. Point it at the batch you have just saved."
}

$stagingRoot = (Resolve-Path -LiteralPath $Staging).Path
$notesPath = Join-Path $stagingRoot $NotesFileName

if (Test-Path -LiteralPath $notesPath) {
    throw "$notesPath already exists. Its 'visual' lines are hand-written and exist in one copy, " +
        'so this script never overwrites one — move it aside deliberately if that is what you want.'
}

# Where the evidence has to be, decided the way the sweep decides it (IntakeProcedure: a
# `publishable: no` block resolves inside <store>/legal on the registered machine, everything else
# inside the repo). Off that machine there is no store to look in and the repo root is the answer
# on both sides, which is the same behaviour the sweep has there.
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..' '..')).Path
$evidenceRoot = $repoRoot
$evidenceWhere = 'the repository'

if ($Publishable -eq 'no') {
    $pin = Get-ConfidentialRunnerPin -ConfigPath (Join-Path $repoRoot 'spec/harness-config.yaml')
    if ($null -ne $pin -and
        [string]::Equals($pin.Machine, [System.Environment]::MachineName,
            [System.StringComparison]::OrdinalIgnoreCase)) {
        $evidenceRoot = Join-Path $pin.Root 'legal'
        $evidenceWhere = 'the confidential legal store'
    }
}

$evidence = Resolve-Inside -Root $evidenceRoot -Reference $PermissionRef
if ($null -eq $evidence -or -not (Test-Path -LiteralPath $evidence -PathType Leaf)) {
    throw "-PermissionRef '$PermissionRef' names no file inside $evidenceWhere " +
        "('$evidenceRoot'). docs/CORPUS-INTAKE.md §1: no evidence, no intake, and this script " +
        'authors none — write the permission record first.'
}

# The candidates, named and ordered exactly as the sweep names and orders them. No wildcard is
# handed to anything: the extension filter is a comparison here rather than a pattern a shell or an
# argument binder could expand.
$relatives = [System.Collections.Generic.List[string]]::new()
foreach ($item in Get-ChildItem -LiteralPath $stagingRoot -Recurse -File -Force) {
    $extension = [System.IO.Path]::GetExtension($item.Name)
    $isWorkbook = $false
    foreach ($known in $WorkbookExtensions) {
        if ([string]::Equals($extension, $known, [System.StringComparison]::OrdinalIgnoreCase)) {
            $isWorkbook = $true
            break
        }
    }

    if (-not $isWorkbook) { continue }

    $relative = [System.IO.Path]::GetRelativePath($stagingRoot, $item.FullName)
    $relatives.Add($relative.Replace([System.IO.Path]::DirectorySeparatorChar, '/'))
}

if ($relatives.Count -eq 0) {
    throw "No .xlsx or .xlsm under '$stagingRoot'. A NOTES.md with no block is a file the sweep " +
        'reports as holding nothing triaged, so none is written.'
}

$relatives.Sort([System.StringComparer]::Ordinal)

$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('Skeleton written by tools/corpus-mirror/new-staging-notes.ps1. Everything above the')
$lines.Add('first heading is preamble and the sweep ignores it.')
$lines.Add('')
$lines.Add('Every block below carries the four constants of this batch and an EMPTY visual line.')
$lines.Add('Review every block and write every visual line by hand before running')
$lines.Add('`harness intake --staging`: visual is what a person saw in the workbook, and no tool')
$lines.Add('can supply it. Nothing here is a triage decision that has been made for you.')

foreach ($relative in $relatives) {
    $lines.Add('')
    $lines.Add("## $relative")
    $lines.Add("origin: $Origin")
    $lines.Add("permissionRef: $PermissionRef")
    $lines.Add("publishable: $Publishable")
    $lines.Add("locale: $Locale")
    $lines.Add('visual:')
}

# LF and no BOM, written in one call: the reader normalises CRLF, but a skeleton that spelled its
# own line endings by the host's default would make one staging tree two files.
[System.IO.File]::WriteAllText(
    $notesPath,
    ($lines -join "`n") + "`n",
    (New-Object System.Text.UTF8Encoding $false))

$blocks = $relatives.Count
$noun = 'blocks'
if ($blocks -eq 1) { $noun = 'block' }
Write-Output "$notesPath : $blocks $noun written, every visual line empty."
Write-Output "Fill in every visual line, then sweep the tree with 'harness intake --staging'."
