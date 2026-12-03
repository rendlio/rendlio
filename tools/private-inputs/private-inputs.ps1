#Requires -Version 7
<#
.SYNOPSIS
    Identify a directory of private inputs — files that may never be committed — by name, byte
    length and SHA-256, and re-identify a restored copy of it later.

.DESCRIPTION
    FS-13 §1.1 keeps the corpus out of git and §1.6 keeps the confidential tier out of every public
    artefact, so the workbooks a local acceptance run measures exist only on the machine that holds
    them. That is the right call and it has the same consequence the corpus mirror has: a set that
    is only on disk is a set nothing can identify once the disk copy moves. A working copy staged
    into a temporary directory is worse than that — it is a set nothing can identify AND nothing
    protects, which is how RE-1206's acceptance battery came to be presumed lost (it was not: a
    COPY under `%TEMP%` was swept, and the registered originals were elsewhere, unhashed and
    unrecorded, so no reading could tell the two cases apart).

    This script is the reading that tells them apart. It writes a **manifest** — one line per file,
    `<sha256>  <length>  <name>`, ordinal by name — and reduces that manifest to one **set digest**,
    the SHA-256 of the manifest text. The manifest names files and therefore stays with them, in the
    store, never in this repository. The set digest names nothing and is what a committed record may
    carry: `docs/ops/private-inputs.md` registers one per set, and a restored copy that reproduces
    the digest IS the registered set, name for name and byte for byte, rather than being assumed to
    be it.

.PARAMETER Write
    Write a manifest for -Path. Prints the set digest. Refuses to overwrite unless -Force.

.PARAMETER Verify
    Re-read -Path and compare it with -Manifest and/or -ExpectedDigest. Exit 1 on any difference.

.PARAMETER Digest
    Print the set digest of -Path and nothing else. The leak-free identification.

.PARAMETER SelfTest
    Run the control. Needs no input, no build and no network: it stages three files of known bytes,
    checks their digest against the constant below, then removes, truncates and adds a file in turn
    and checks that each is reported and reddens the verdict.

.PARAMETER Path
    The set — one directory of files. Top-level files only; a subdirectory is refused rather than
    silently skipped, because a manifest that describes half a tree identifies nothing.

.PARAMETER Manifest
    Where the manifest is read or written. Defaults to a SIBLING of -Path, `<parent>/<leaf>.manifest.json`
    — never inside the set, which would change the set the manifest describes.

.PARAMETER ExpectedDigest
    A 64-hex set digest -Verify must reproduce. This is what a committed record supplies.

.PARAMETER Force
    Allow -Write to replace an existing manifest.

.NOTES
    **Exit codes** (FS-13 §4.2's shape): 0 wrote or verified clean; 1 a difference was found, or the
    self-test failed; 2 the invocation or the input could not be used — no -Path, no such directory,
    a subdirectory inside the set, a manifest that will not parse.

    **The manifest is byte-stable.** Nothing here reads a clock or a machine name, so writing a
    manifest twice over an unchanged set gives the same bytes and the same digest. That is what
    makes the digest quotable in a record; a timestamped manifest would re-identify nothing.

    **What this does NOT do.** It copies no file, moves no file and deletes no file. Where the
    inputs live is an operator decision recorded in `docs/ops/private-inputs.md`; this script only
    reads what is there.
#>
[CmdletBinding()]
param(
    [switch] $Write,
    [switch] $Verify,
    [switch] $Digest,
    [switch] $SelfTest,
    [string] $Path,
    [string] $Manifest,
    [string] $ExpectedDigest,
    [switch] $Force
)

$ErrorActionPreference = 'Stop'

# The self-test's control. Four files of known bytes — "delta\n", "alpha\n", "beta\n", "gamma\n" —
# reduce to this digest, and it is derivable without this script: sha256sum the four files, lay the
# lines out in the documented format, and sha256sum that text. A recipe that changed under the
# script would leave every registered digest un-reproducible with no other sign, so the constant is
# the sign. `Delta.bin` is there to pin the ORDER: ordinally it comes first, and under any
# culture-aware sort it comes third, so a sort that stopped being ordinal moves this number.
$SelfTestDigest = '22ee1ec78871dc9d65b5ab55e68ffcfa3e4a141d7e1db8918e73f51fb499539e'

function Get-SetEntry {
    param([string] $Root)

    $resolved = (Resolve-Path -LiteralPath $Root).Path

    $subdirectories = @(Get-ChildItem -LiteralPath $resolved -Directory -Force)
    if ($subdirectories.Count -gt 0) {
        throw "'$resolved' holds a subdirectory ('$($subdirectories[0].Name)'). A set is one flat directory of files: a manifest that described only its top level would identify a set nobody staged."
    }

    # ORDINAL by name, and it has to be said in .NET rather than in PowerShell: `Sort-Object
    # -CaseSensitive` is case-sensitive and still CULTURE-aware, so it orders 'a.bin' before 'B.bin'
    # where an ordinal sort puts 'B.bin' first. The manifest's line order decides the digest, so a
    # culture-aware sort would give the same set a different identity on a differently-configured
    # box. A SortedDictionary over StringComparer.Ordinal cannot: it is also why two names differing
    # only in case stay two entries, which a PowerShell hashtable — case-insensitive by default —
    # would silently merge on a case-sensitive filesystem.
    $entries = [System.Collections.Generic.SortedDictionary[string, object]]::new([System.StringComparer]::Ordinal)

    foreach ($file in (Get-ChildItem -LiteralPath $resolved -File -Force)) {
        if ($file.Name -match '[\r\n]') {
            throw "'$($file.Name)' carries a line break in its name, which the manifest's one-line-per-file format cannot represent."
        }

        $entries[$file.Name] = [pscustomobject]@{
            name   = $file.Name
            length = [long] $file.Length
            sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash.ToLowerInvariant()
        }
    }

    if ($entries.Count -eq 0) {
        throw "'$resolved' holds no file. An empty set has a digest, and it is the digest of every other empty set."
    }

    return @($entries.Values)
}

function Get-ManifestText {
    param([object[]] $Entries)

    $lines = foreach ($entry in $Entries) { '{0}  {1}  {2}' -f $entry.sha256, $entry.length, $entry.name }
    return ($lines -join "`n") + "`n"
}

function Get-SetDigest {
    param([string] $Text)

    $bytes = [System.Text.UTF8Encoding]::new($false).GetBytes($Text)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        return [System.BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

function Resolve-ManifestPath {
    param([string] $SetPath, [string] $Explicit)

    if ($Explicit) { return $Explicit }

    $set = (Resolve-Path -LiteralPath $SetPath).Path.TrimEnd('\', '/')
    $parent = Split-Path -Path $set -Parent
    $leaf = Split-Path -Path $set -Leaf
    if (-not $parent) {
        throw "'$set' has no parent directory, so there is nowhere beside it to put the manifest. Pass -Manifest."
    }

    return (Join-Path $parent "$leaf.manifest.json")
}

function Write-SetManifest {
    param([string] $SetPath, [string] $ManifestPath, [bool] $Replace)

    if ((Test-Path -LiteralPath $ManifestPath) -and -not $Replace) {
        throw "A manifest already exists at '$ManifestPath'. Verify against it, or pass -Force to replace it."
    }

    $entries = Get-SetEntry -Root $SetPath
    $text = Get-ManifestText -Entries $entries
    $digest = Get-SetDigest -Text $text

    $document = [ordered]@{
        set        = (Split-Path -Path ((Resolve-Path -LiteralPath $SetPath).Path.TrimEnd('\', '/')) -Leaf)
        recipe     = 'sha256 of the UTF-8 lines "<sha256>  <length>  <name>" ordinal by name, each closed by LF'
        count      = $entries.Count
        totalBytes = ($entries | Measure-Object -Property length -Sum).Sum
        digest     = $digest
        files      = $entries
    }

    $json = ($document | ConvertTo-Json -Depth 4) -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText($ManifestPath, $json + "`n", [System.Text.UTF8Encoding]::new($false))

    [pscustomobject]@{ Digest = $digest; Count = $entries.Count; Bytes = $document.totalBytes; Manifest = $ManifestPath }
}

function Read-SetManifest {
    param([string] $ManifestPath)

    if (-not (Test-Path -LiteralPath $ManifestPath)) {
        throw "No manifest at '$ManifestPath'. Write one with -Write while the set is still here."
    }

    $document = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
    if (-not $document.files) {
        throw "'$ManifestPath' carries no 'files' array, so it describes no set."
    }

    return $document
}

function Test-Set {
    param([string] $SetPath, [string] $ManifestPath, [string] $Expected)

    $entries = Get-SetEntry -Root $SetPath
    $text = Get-ManifestText -Entries $entries
    $digest = Get-SetDigest -Text $text

    $differences = @()

    if ($ManifestPath) {
        $recorded = Read-SetManifest -ManifestPath $ManifestPath
        # Ordinal, for the reason Get-SetEntry gives: a default PowerShell hashtable is
        # case-insensitive, and on a case-sensitive filesystem that merges two entries into one and
        # reports the other as missing.
        $byName = [System.Collections.Generic.Dictionary[string, object]]::new([System.StringComparer]::Ordinal)
        foreach ($file in $recorded.files) { $byName[$file.name] = $file }

        foreach ($entry in $entries) {
            if (-not $byName.ContainsKey($entry.name)) {
                $differences += "extra    $($entry.name) — on disk, not in the manifest"
                continue
            }

            $was = $byName[$entry.name]
            if ($was.sha256 -ne $entry.sha256 -or [long] $was.length -ne $entry.length) {
                $differences += "changed  $($entry.name) — manifest $($was.sha256) / $($was.length) B, on disk $($entry.sha256) / $($entry.length) B"
            }

            # [void], because Dictionary<K,V>.Remove RETURNS a bool where Hashtable.Remove is void,
            # and an uncaptured return value in PowerShell is output: one `True` per file, ahead of
            # this function's actual verdict, which then reports 37 files for a set of 36.
            [void] $byName.Remove($entry.name)
        }

        $left = [string[]] @($byName.Keys)
        [System.Array]::Sort($left, [System.StringComparer]::Ordinal)
        foreach ($missing in $left) {
            $differences += "missing  $missing — in the manifest, not on disk"
        }
    }

    if ($Expected) {
        $wanted = $Expected.Trim().ToLowerInvariant()
        if ($wanted -notmatch '^[0-9a-f]{64}$') {
            throw "-ExpectedDigest '$Expected' is not a 64-character hex SHA-256."
        }
        if ($wanted -ne $digest) {
            $differences += "digest   set digest is $digest, the record says $wanted"
        }
    }

    [pscustomobject]@{ Digest = $digest; Count = $entries.Count; Differences = @($differences) }
}

function Invoke-SelfTest {
    $root = Join-Path ([System.IO.Path]::GetTempPath()) ("rendlio-private-inputs-" + [System.Guid]::NewGuid().ToString('N'))
    $set = Join-Path $root 'set'
    $failures = @()

    function Assert-That {
        param([bool] $Condition, [string] $What)
        if ($Condition) { Write-Host "  PASS  $What" } else { $script:selfTestFailures += $What; Write-Host "  FAIL  $What" }
    }

    $script:selfTestFailures = @()

    try {
        New-Item -ItemType Directory -Path $set -Force | Out-Null

        # Bytes, not text: a writer that helpfully added a BOM or a CRLF would change every hash.
        $utf8 = [System.Text.UTF8Encoding]::new($false)
        [System.IO.File]::WriteAllBytes((Join-Path $set 'alpha.bin'), $utf8.GetBytes("alpha`n"))
        [System.IO.File]::WriteAllBytes((Join-Path $set 'beta.bin'), $utf8.GetBytes("beta`n"))
        [System.IO.File]::WriteAllBytes((Join-Path $set 'gamma.bin'), $utf8.GetBytes("gamma`n"))
        [System.IO.File]::WriteAllBytes((Join-Path $set 'Delta.bin'), $utf8.GetBytes("delta`n"))

        $written = Write-SetManifest -SetPath $set -ManifestPath (Join-Path $root 'set.manifest.json') -Replace $false
        $manifestPath = $written.Manifest

        Assert-That ($written.Digest -eq $SelfTestDigest) "the four known files reduce to the recorded set digest ($SelfTestDigest)"
        Assert-That ($written.Count -eq 4) 'the manifest counts four files'
        Assert-That ($written.Bytes -eq 23) 'the manifest totals 23 bytes'

        # The ordering control, stated as its own check so a culture-aware sort is named rather than
        # showing up as a digest that moved for no reason anybody can see.
        $firstLine = ((Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json).files)[0].name
        Assert-That ($firstLine -eq 'Delta.bin') "the manifest is ordered ordinally — 'Delta.bin' first, not third as a culture-aware sort would have it (got '$firstLine')"

        $clean = Test-Set -SetPath $set -ManifestPath $manifestPath -Expected $SelfTestDigest
        Assert-That ($clean.Differences.Count -eq 0) 'an untouched set verifies clean against its own manifest and digest'

        # The verdict is ONE object. A function that also let a statement's return value reach the
        # output stream would hand back an array, and every count read off it would be the array's.
        Assert-That (@($clean).Count -eq 1) 'the verdict is one object and not a pipeline with the verdict at the end'
        Assert-That ($clean.Count -eq 4) "the verdict counts the four files it read (got $($clean.Count))"

        # A changed byte at the SAME length is the case a size-only check cannot see.
        [System.IO.File]::WriteAllBytes((Join-Path $set 'beta.bin'), $utf8.GetBytes("Beta`n"))
        $changed = Test-Set -SetPath $set -ManifestPath $manifestPath -Expected $SelfTestDigest
        Assert-That (($changed.Differences -join "`n") -match 'changed\s+beta\.bin') 'a file edited to the same length is reported as changed'
        Assert-That (($changed.Differences -join "`n") -match 'digest\s+set digest is') 'the set digest moves with it'
        [System.IO.File]::WriteAllBytes((Join-Path $set 'beta.bin'), $utf8.GetBytes("beta`n"))

        Remove-Item -LiteralPath (Join-Path $set 'gamma.bin')
        $removed = Test-Set -SetPath $set -ManifestPath $manifestPath -Expected $null
        Assert-That (($removed.Differences -join "`n") -match 'missing\s+gamma\.bin') 'a removed file is reported as missing'
        [System.IO.File]::WriteAllBytes((Join-Path $set 'gamma.bin'), $utf8.GetBytes("gamma`n"))

        # NOT 'delta.bin': Windows would resolve that to the 'Delta.bin' staged above, and the
        # "extra" case would quietly become an overwrite-then-delete of a file the set needs.
        [System.IO.File]::WriteAllBytes((Join-Path $set 'epsilon.bin'), $utf8.GetBytes("epsilon`n"))
        $added = Test-Set -SetPath $set -ManifestPath $manifestPath -Expected $null
        Assert-That (($added.Differences -join "`n") -match 'extra\s+epsilon\.bin') 'a file added beside the set is reported as extra'
        Remove-Item -LiteralPath (Join-Path $set 'epsilon.bin')

        $restored = Test-Set -SetPath $set -ManifestPath $manifestPath -Expected $SelfTestDigest
        Assert-That ($restored.Differences.Count -eq 0) 'the set verifies clean again once each mutation is undone'

        New-Item -ItemType Directory -Path (Join-Path $set 'nested') -Force | Out-Null
        $refused = $false
        try { Get-SetEntry -Root $set | Out-Null } catch { $refused = $true }
        Assert-That $refused 'a subdirectory inside the set is refused rather than skipped'
    }
    finally {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }

    $failures = $script:selfTestFailures
    if ($failures.Count -gt 0) {
        Write-Host ''
        Write-Host "SELF-TEST FAILED: $($failures.Count) of the checks above did not hold."
        return 1
    }

    Write-Host ''
    Write-Host 'SELF-TEST PASSED.'
    return 0
}

$modes = @($Write, $Verify, $Digest, $SelfTest) | Where-Object { $_ }
if ($modes.Count -ne 1) {
    Write-Host 'Choose exactly one of -Write, -Verify, -Digest, -SelfTest.'
    Write-Host ''
    Write-Host '  private-inputs.ps1 -Write  -Path <dir> [-Manifest <file>] [-Force]'
    Write-Host '  private-inputs.ps1 -Verify -Path <dir> [-Manifest <file>] [-ExpectedDigest <hex>]'
    Write-Host '  private-inputs.ps1 -Digest -Path <dir>'
    Write-Host '  private-inputs.ps1 -SelfTest'
    exit 2
}

if ($SelfTest) {
    exit (Invoke-SelfTest)
}

if (-not $Path) {
    Write-Host 'No -Path. The set is one directory of files; this script reads it and writes nothing into it.'
    exit 2
}

if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
    Write-Host "No directory at '$Path'. A set that is not there cannot be identified — which is the whole reason for the manifest, and why the manifest lives outside the set."
    exit 2
}

try {
    if ($Digest) {
        Write-Host (Get-SetDigest -Text (Get-ManifestText -Entries (Get-SetEntry -Root $Path)))
        exit 0
    }

    if ($Write) {
        $result = Write-SetManifest -SetPath $Path -ManifestPath (Resolve-ManifestPath -SetPath $Path -Explicit $Manifest) -Replace ([bool] $Force)
        Write-Host "manifest: $($result.Manifest)"
        Write-Host "files:    $($result.Count)"
        Write-Host "bytes:    $($result.Bytes)"
        Write-Host "digest:   $($result.Digest)"
        exit 0
    }

    $manifestPath = if ($Manifest) { $Manifest } elseif (-not $ExpectedDigest) { Resolve-ManifestPath -SetPath $Path -Explicit $null } else { $null }
    if ($manifestPath -and -not (Test-Path -LiteralPath $manifestPath)) {
        if ($Manifest) { throw "No manifest at '$manifestPath'." }
        $manifestPath = $null
    }

    if (-not $manifestPath -and -not $ExpectedDigest) {
        Write-Host "Nothing to verify against: no manifest beside '$Path' and no -ExpectedDigest."
        exit 2
    }

    $verdict = Test-Set -SetPath $Path -ManifestPath $manifestPath -Expected $ExpectedDigest
    Write-Host "files:  $($verdict.Count)"
    Write-Host "digest: $($verdict.Digest)"

    if ($verdict.Differences.Count -eq 0) {
        Write-Host 'The set on disk is the set that was recorded.'
        exit 0
    }

    Write-Host ''
    foreach ($difference in $verdict.Differences) { Write-Host $difference }
    Write-Host ''
    Write-Host "$($verdict.Differences.Count) difference(s). This copy is NOT the recorded set."
    exit 1
}
catch {
    Write-Host $_.Exception.Message
    exit 2
}
