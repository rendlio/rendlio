#Requires -Version 7
<#
.SYNOPSIS
    The public test workbooks and the PDFs Excel printed of them, so that a computer without Excel can measure.
.DESCRIPTION
    Takes the file that stored.json names, holds its SHA-256 against the one written there, and puts what is in it
    into the store. run.ps1 -Store <the same folder> then measures our own workbooks, the hard ones and the public ones, and
    `harness score` finds its workbooks and Excel's PDFs there with RENDLIO_HARNESS_DATA set to the folder.

    A few of the public workbooks are not in the file, because of the rights of others or because they are about private
    people. left-out.json in it names them; both measures say so, and compare the others.
.PARAMETER Store
    A folder outside the repository. It is made if it is not there. What is in it is overwritten by files of the
    same name; a groups.json that is there already is refused, because it says where somebody's own workbooks lie.
.PARAMETER Hard
    Only the hard workbooks out of the file, and none of the public ones: what GitHub measures on every change, beside the
    workbooks that are in the repository.
.PARAMETER Archive
    The file itself, for whoever has it already. It has to be the same one, and nothing is asked of the network.
#>
param(
    [Parameter(Mandatory)] [string] $Store,
    [switch] $Hard,
    [string] $Archive
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$stored = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'stored.json') -Raw | ConvertFrom-Json
$Store = [IO.Path]::GetFullPath($Store, (Get-Location).ProviderPath)
if (Test-Path -LiteralPath (Join-Path $Store 'groups.json')) {
    throw "$Store is a store already: there is a groups.json in it. Take a new folder, or an empty one."
}
[void] (New-Item -ItemType Directory -Force $Store)

$file = $Archive ? (Resolve-Path -LiteralPath $Archive).ProviderPath : (Join-Path $Store 'fetched.zip')
try {
    if (-not $Archive) {
        try { Invoke-WebRequest -Uri $stored.address -OutFile $file -MaximumRetryCount 3 -RetryIntervalSec 10 }
        catch { throw "The workbooks and Excel's PDFs could not be fetched from $($stored.address): $($_.Exception.Message)" }
    }
    $sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha256 -ne $stored.sha256) {
        throw "This is not the file that stored.json names: its SHA-256 is $sha256 and not $($stored.sha256). Nothing was taken from it."
    }
    if ($Hard) {
        $zip = [IO.Compression.ZipFile]::OpenRead($file)
        try {
            foreach ($entry in $zip.Entries | Where-Object FullName -CLike 'hard/*') {
                $to = Join-Path $Store $entry.FullName
                [void] (New-Item -ItemType Directory -Force (Split-Path $to))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $to, $true)
            }
        }
        finally { $zip.Dispose() }
        Set-Content -LiteralPath (Join-Path $Store 'groups.json') -Value '{ "hard": "hard" }'
    }
    else { [IO.Compression.ZipFile]::ExtractToDirectory($file, $Store, $true) }
}
finally {
    if (-not $Archive -and (Test-Path -LiteralPath $file)) { Remove-Item -LiteralPath $file }
}
"$(@(Get-ChildItem -LiteralPath (Join-Path $Store 'hard') -Directory).Count) hard workbooks and Excel's PDFs of them are in $Store."
if ($Hard) { return }
"$(@(Get-ChildItem -LiteralPath (Join-Path $Store 'corpus/public') -Directory).Count) public workbooks and Excel's PDFs of them are there too."
"Not in the file, and so not compared from here: $((Get-Content -LiteralPath (Join-Path $Store 'left-out.json') -Raw | ConvertFrom-Json) -join ', ')."
