#!/usr/bin/env pwsh
# Regenerates spec/regional-profiles/<name>.json from .NET's CultureInfo.
#
# What this is, and what it is NOT. The files it writes are a snapshot of a STOCK locale as .NET
# (ICU) reports it. They are not a reading of any particular Windows machine, and FS-02 §16.4 says
# so where a user meets them: Excel composes its built-in date and currency formats from the
# authoring machine's own regional settings, which a user is free to change, so two boxes of the
# same locale can export two different date strings. A preset is a good default and a starting
# point; the way to match one user's Excel exactly is a profile FILE, which is why
# `--regional-profile` takes a path as well as a name.
#
# Deterministic: no clock, no network, no host-culture dependence in the OUTPUT shape (every value
# is read from an explicitly named CultureInfo, never from CurrentCulture). Re-running it on a
# machine with a different ICU version can move the DATA, which is why the files are committed and
# regenerating them is a deliberate maintenance step rather than a build step — the same rule
# `tools/gen-cultures` states for CultureData.g.cs.
#
#   pwsh -File tools/gen-regional-profiles/gen-regional-profiles.ps1
#
# `en-US-dash` is not a locale and is not generated: it is a hand-written record of the operator's
# own machine (report §1, "9-11-26"), an en-US box whose short date separator is a hyphen. It lives
# beside the generated files and this script leaves it alone.

[CmdletBinding()]
param(
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The locales FS-02 §16.4 ships a preset for. Every one of them except ro-RO is also a row of
# FS-02 §15.4's engine-culture snapshot, so `--regional-profile <name>` implies a culture the
# engine has; ro-RO is not, and the CLI refuses it without an explicit `--culture` rather than
# approximating one. See spec/regional-profiles/README.md.
$targets = @(
    'en-US', 'en-GB', 'de-DE', 'de-CH', 'fr-FR', 'fr-CH',
    'it-IT', 'es-ES', 'nl-NL', 'ro-RO', 'ja-JP', 'zh-CN'
)

if (-not $OutputDirectory) {
    $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
    $OutputDirectory = Join-Path $repoRoot 'spec' 'regional-profiles'
}

if (-not (Test-Path $OutputDirectory)) {
    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
}

foreach ($tag in $targets) {
    $culture = [System.Globalization.CultureInfo]::GetCultureInfo($tag)
    $dtf = $culture.DateTimeFormat
    $nf = $culture.NumberFormat

    # An ordered hashtable so the emitted key order is this file's and not a hashtable's; the
    # schema and the loader both read by name, but a stable order keeps the committed diff legible.
    $profile = [ordered]@{
        name                    = $tag
        culture                 = $tag
        lcid                    = $culture.LCID
        shortDate               = $dtf.ShortDatePattern
        longDate                = $dtf.LongDatePattern
        shortTime               = $dtf.ShortTimePattern
        longTime                = $dtf.LongTimePattern
        dateSeparator           = $dtf.DateSeparator
        timeSeparator           = $dtf.TimeSeparator
        listSeparator           = $culture.TextInfo.ListSeparator
        decimalSeparator        = $nf.NumberDecimalSeparator
        groupSeparator          = $nf.NumberGroupSeparator
        currencySymbol          = $nf.CurrencySymbol
        currencyPositivePattern = $nf.CurrencyPositivePattern
        currencyNegativePattern = $nf.CurrencyNegativePattern
        am                      = $dtf.AMDesignator
        pm                      = $dtf.PMDesignator
        firstDayOfWeek          = [int]$dtf.FirstDayOfWeek
    }

    $path = Join-Path $OutputDirectory "$tag.json"
    $json = ($profile | ConvertTo-Json -Depth 3) -replace "`r`n", "`n"

    # LF endings, a final newline, UTF-8 with no BOM — the repo's .editorconfig gate, which the
    # format check enforces on every file in the tree.
    [System.IO.File]::WriteAllText($path, $json + "`n", (New-Object System.Text.UTF8Encoding $false))
    Write-Output "wrote $path"
}
