#requires -Version 7
<#
.SYNOPSIS
    Materialises a candidate font profile (FS-13 §2.5) from its committed fetch manifest.

.DESCRIPTION
    The ONLY thing in this repository that reaches the network for a font, and it is a script rather
    than a verb of tools/font-profiles for exactly that reason: a verifier that could fetch what it
    was missing would verify nothing. Nothing in a gate calls this. An operator or a CI provisioning
    step calls it once, and every gate afterwards reads only committed bytes and local files.

    It reads spec/font-profiles/<profile>/sources.lock.json for WHERE each file comes from and
    spec/font-profiles/<profile>/fonts.lock.json for WHAT it must be, downloads into a cache,
    checks every byte against the lock's sha256 before it is placed, copies the governing licence
    texts in beside the faces, and finally re-runs `font-profiles verify` over the result. A file
    whose hash does not match is never written into the profile directory.

    There is exactly one SHA-256 per file and it lives in fonts.lock.json. This script does not
    carry a second copy to compare against — an archive's own hash is checked too, because an
    archive is not a profile file and has nowhere else to be recorded.

.PARAMETER ProfileName
    The profile to fetch. Only ofl-only has a fetch manifest: the ms-fonts faces are Microsoft's and
    live on the licensed Windows rig, so that profile is materialised with `font-profiles bind`.

.PARAMETER Destination
    Where to materialise the profile. Defaults to <repo>/fonts/<profile>, which is git-ignored.

.PARAMETER CacheDirectory
    Where downloads are kept between runs. Defaults to <repo>/fonts/.cache. Re-running with a warm
    cache re-checks every hash and downloads nothing.

.PARAMETER Force
    Re-download even when the cache already holds a file whose hash matches.

.EXAMPLE
    pwsh -File tools/font-profiles/fetch.ps1 -ProfileName ofl-only

.NOTES
    Exit codes match tools/font-profiles: 0 the profile is materialised and verified, 2 every
    failure this script detects. There is no 1 — nothing here has looked at a workbook (FS-13 §4.2),
    and a 1 in this repository is a gate failure, which is a statement about the corpus and is
    precisely what a failed provisioning step is not.

    PowerShell's own parameter binder is the one rung this cannot cover: an unknown parameter, or a
    -ProfileName outside the set, is refused before the body runs and pwsh exits 1 with a binding
    error on stderr. That is the shell declining the call, not this script returning a verdict.
#>
[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('ofl-only')]
    [string]$ProfileName = 'ofl-only',

    [Parameter()]
    [string]$Destination,

    [Parameter()]
    [string]$CacheDirectory,

    [Parameter()]
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# The whole body is one try, and the exit code is chosen in exactly one place, because under `Stop`
# almost every failure here arrives as a TERMINATING error — `throw`, and `Write-Error` too. A
# script that wrote `exit 2` after one of those would never reach the line, and pwsh would return 1
# for it: the code this repository reserves for a gate failure. `$code` starts at 2 so a path that
# somehow assigns nothing still fails closed.
$code = 2
$client = $null
$staging = $null

function Get-RepoRoot {
    $directory = Get-Item -LiteralPath $PSScriptRoot
    while ($null -ne $directory) {
        if (Test-Path -LiteralPath (Join-Path $directory.FullName 'rendlio.sln')) { return $directory.FullName }
        $directory = $directory.Parent
    }
    throw 'could not locate the repo root (no rendlio.sln above this script)'
}

function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Save-Url([string]$url, [string]$target) {
    $response = $client.GetAsync($url, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
    if (-not $response.IsSuccessStatusCode) { throw "HTTP $([int]$response.StatusCode) for $url" }
    $stream = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
    try {
        $file = [System.IO.File]::Create($target)
        try { $stream.CopyTo($file) } finally { $file.Dispose() }
    }
    finally { $stream.Dispose() }
}

try {
    $repo = Get-RepoRoot
    $specDirectory = Join-Path $repo (Join-Path 'spec' (Join-Path 'font-profiles' $ProfileName))
    if (-not $Destination) { $Destination = Join-Path $repo (Join-Path 'fonts' $ProfileName) }
    if (-not $CacheDirectory) { $CacheDirectory = Join-Path $repo (Join-Path 'fonts' '.cache') }

    $lock = Get-Content -LiteralPath (Join-Path $specDirectory 'fonts.lock.json') -Raw | ConvertFrom-Json
    $sources = Get-Content -LiteralPath (Join-Path $specDirectory 'sources.lock.json') -Raw | ConvertFrom-Json

    if ($lock.state -ne 'locked') {
        throw "profile '$ProfileName' is $($lock.state); there is nothing to fetch against."
    }

    $expected = @{}
    foreach ($row in $lock.fonts) { $expected[$row.file] = $row }

    New-Item -ItemType Directory -Force -Path $CacheDirectory | Out-Null
    $staging = Join-Path $CacheDirectory "staging-$ProfileName"
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $staging | Out-Null

    $client = [System.Net.Http.HttpClient]::new()
    $client.Timeout = [TimeSpan]::FromMinutes(15)
    $client.DefaultRequestHeaders.Add('User-Agent', 'rendlio-font-profiles')

    # ---- archives ---------------------------------------------------------
    # Extracted into the cache once. The archive's own hash is checked BEFORE anything is unpacked:
    # an archive is code as far as a tar reader is concerned, and unpacking one nobody vouched for
    # to find out whether it was the right one is the wrong order.
    $archiveRoots = @{}
    foreach ($archive in $sources.archives) {
        $file = Join-Path $CacheDirectory "$($archive.id).archive"
        if ($Force -or -not (Test-Path -LiteralPath $file) -or (Get-Sha256 $file) -ne $archive.sha256) {
            Write-Host "fetching archive $($archive.id) ..."
            Save-Url $archive.url $file
        }

        $actual = Get-Sha256 $file
        if ($actual -ne $archive.sha256) {
            throw "archive '$($archive.id)' does not match sources.lock.json: expected $($archive.sha256), read $actual"
        }

        $unpacked = Join-Path $CacheDirectory $archive.id
        if (Test-Path -LiteralPath $unpacked) { Remove-Item -LiteralPath $unpacked -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $unpacked | Out-Null

        # bsdtar ships with Windows 10 1803+ and every Linux runner, so one invocation covers both.
        & tar -xzf $file -C $unpacked
        if ($LASTEXITCODE -ne 0) { throw "tar failed on '$($archive.id)' with exit code $LASTEXITCODE" }
        $archiveRoots[$archive.id] = $unpacked
    }

    # ---- files ------------------------------------------------------------
    $placed = 0
    foreach ($source in $sources.files) {
        $row = $expected[$source.file]
        if (-not $row) { throw "sources.lock.json names '$($source.file)', which fonts.lock.json does not lock" }

        $cached = Join-Path $CacheDirectory $source.file
        if ($source.archive) {
            $member = Join-Path $archiveRoots[$source.archive] ($source.member -replace '/', [System.IO.Path]::DirectorySeparatorChar)
            if (-not (Test-Path -LiteralPath $member)) { throw "'$($source.member)' is not in archive '$($source.archive)'" }
            Copy-Item -LiteralPath $member -Destination $cached -Force
        }
        elseif ($Force -or -not (Test-Path -LiteralPath $cached) -or (Get-Sha256 $cached) -ne $row.sha256) {
            Write-Host "fetching $($source.file) ..."
            Save-Url $source.url $cached
        }

        $actual = Get-Sha256 $cached
        if ($actual -ne $row.sha256) {
            throw "'$($source.file)' does not match fonts.lock.json: expected $($row.sha256), read $actual"
        }

        Copy-Item -LiteralPath $cached -Destination (Join-Path $staging $source.file) -Force
        $placed++
    }

    if ($placed -ne $lock.fonts.Count) {
        throw "staged $placed of $($lock.fonts.Count) locked files"
    }

    # ---- licence texts ----------------------------------------------------
    # Beside the faces, in a subdirectory: FS-06 §1 step 1 scans a font directory non-recursively
    # and opens only .ttf/.otf/.ttc, so these change nothing the engine resolves — and anyone who
    # redistributes the materialised profile has the OFL texts that govern it.
    $licenceDirectory = Join-Path $staging 'licenses'
    New-Item -ItemType Directory -Force -Path $licenceDirectory | Out-Null
    foreach ($licence in ($sources.files.licenceFile | Sort-Object -Unique)) {
        $from = if ($licence.StartsWith('licenses/')) {
            Join-Path $specDirectory ($licence -replace '/', [System.IO.Path]::DirectorySeparatorChar)
        }
        else {
            Join-Path $repo ($licence -replace '/', [System.IO.Path]::DirectorySeparatorChar)
        }

        if (-not (Test-Path -LiteralPath $from)) { throw "licence text '$licence' is not in the tree" }
        Copy-Item -LiteralPath $from -Destination (Join-Path $licenceDirectory (Split-Path -Leaf $from)) -Force
    }

    # ---- swap in ----------------------------------------------------------
    # Everything is verified before the destination is touched, so a failed fetch leaves the profile
    # that was there before, rather than half of a new one.
    if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Recurse -Force }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Destination) | Out-Null
    Move-Item -LiteralPath $staging -Destination $Destination

    Write-Host "materialised $($lock.fonts.Count) fonts into $Destination"

    # The verdict is the tool's, not this script's. A fetch that thought it was fine and a verifier
    # that disagrees is the case worth catching, and it is the verifier a scoring run will consult.
    # Its ladder is this script's, so anything but 0 leaves as 2 rather than as itself.
    & dotnet run --project (Join-Path $repo (Join-Path 'tools' 'font-profiles')) -- verify --profile $ProfileName --dir $Destination --repo-root $repo
    $code = if ($LASTEXITCODE -eq 0) { 0 } else { 2 }
}
catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    $code = 2
}
finally {
    if ($null -ne $client) { $client.Dispose() }

    # A cleanup failure may not change the verdict. The profile is either materialised and verified
    # or it is not, and a staging directory a virus scanner still holds a handle on says nothing
    # about which — so this is swallowed, and the next run clears the directory before it stages.
    if ($staging -and (Test-Path -LiteralPath $staging)) {
        try { Remove-Item -LiteralPath $staging -Recurse -Force }
        catch { [Console]::Error.WriteLine("could not remove the staging directory: $($_.Exception.Message)") }
    }
}

exit $code
