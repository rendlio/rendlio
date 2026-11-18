#Requires -Version 7
<#
.SYNOPSIS
    FS-07 §7's acceptance instrument: veraPDF over every PDF/A-2b document the emitter produced,
    with zero failed rules as the bar.

.DESCRIPTION
    FS-07 §7's checklist gives eight of its ten rows the same acceptance column — "veraPDF" — and
    closes with "CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture and on the
    corpus sample; **zero** failed rules is the acceptance bar." This script is that gate.

    It is deliberately NOT engine code and never becomes a dependency. veraPDF is GPL and Java;
    `spec/dependency-policy.json` records it as never-a-dependency and the licence gate asserts
    that, FS-00 §5 admits Java in CI only, and RENDLIO001 forbids `Process.Start` from
    `src/Rendlio.*`. So the validator is invoked from here — a workflow step and a developer's
    shell — over documents the test suite has already written to disk.

    WHERE THE DOCUMENTS COME FROM. `Fs07PdfA2bChecklistTests` emits every
    `spec/fixtures/PDF/*/input.ir.json` under `PdfProfile.PdfA2b` into
    `artifacts/pdf-a2b/<tfm>/`, discovered rather than listed, and asserts the set of files it
    wrote. Run the suite (or at least that class) before this script; an empty input directory is a
    FAILURE here rather than a pass, because a gate that validates nothing is a green row with no
    evidence behind it.

    WHAT IT LEAVES BEHIND. `artifacts/verapdf/report.xml` is veraPDF's own machine-readable report
    and `artifacts/verapdf/summary.json` is the failed-rule count as data — the artefact FS-07 §7's
    evidence-pack row can be pointed at, rather than a line in a log that scrolls away.

    THE CORPUS HALF IS NOT CLAIMED. §7's sentence names "every PdfA2b fixture **and the corpus
    sample**". The corpus is not in this repository (`.github/workflows/corpus-nightly.yml`'s header
    says why) and the sample is FS-13's front to define — FS-13 OPEN-20 is the row that holds the
    gap, and `Fs07DoubleRunGateTests` carries the guards that watch for it landing. This gate runs
    the fixture half, really, and says so; it does not pretend to the other.

.PARAMETER Documents
    The directory of PDF/A-2b documents to validate, searched recursively. Defaults to
    `artifacts/pdf-a2b`, which is where the test suite writes them.

.PARAMETER Output
    Where the report and the summary are written. Defaults to `artifacts/verapdf`.

.PARAMETER Home
    An existing veraPDF installation to use. Defaults to `$env:VERAPDF_HOME` when set, otherwise a
    cached install under `artifacts/verapdf-tool/<version>` that this script creates on first run.

.PARAMETER Version
    The veraPDF release to install when there is no cached one. Pinned rather than "latest": a
    validator that changes under a green gate changes the verdict without a commit.

.PARAMETER Flavour
    The validation profile. `2b` is FS-07 §7's, and nothing else is a bar this project has set.

.EXAMPLE
    dotnet test tests/Rendlio.Render.Pdf.Tests
    pwsh -File tools/verapdf-gate/verapdf-gate.ps1

.NOTES
    Exit codes: 0 — every document validated with zero failed rules. 1 — a failed rule, a document
    veraPDF could not parse, or no documents at all. 2 — the tool could not be installed or run,
    which is an environment failure rather than a verdict on the documents.
#>
[CmdletBinding()]
param(
    [string] $Documents,
    [string] $Output,
    [string] $Home_,
    [string] $Version = '1.30.2',
    [ValidateSet('2b')]
    [string] $Flavour = '2b'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The repository root is the directory holding spec/features.yaml — the same recogniser the test
# assemblies use, so a run from any working directory resolves the same paths.
function Resolve-RepositoryRoot {
    $directory = Split-Path -Parent $PSCommandPath
    while ($directory) {
        if (Test-Path (Join-Path $directory 'spec/features.yaml')) { return $directory }
        $parent = Split-Path -Parent $directory
        if ($parent -eq $directory) { break }
        $directory = $parent
    }

    throw 'Could not find the repository root: no ancestor of this script holds spec/features.yaml.'
}

$root = Resolve-RepositoryRoot
if (-not $Documents) { $Documents = Join-Path $root 'artifacts/pdf-a2b' }
if (-not $Output) { $Output = Join-Path $root 'artifacts/verapdf' }

if (-not $Home_) {
    $Home_ = if ($env:VERAPDF_HOME) { $env:VERAPDF_HOME } else { Join-Path $root "artifacts/verapdf-tool/$Version" }
}

function Fail-Environment([string] $message) {
    Write-Host "verapdf-gate: $message" -ForegroundColor Red
    exit 2
}

# ---------------------------------------------------------------------------------------------
# 1. The validator.
# ---------------------------------------------------------------------------------------------

if (-not (Get-Command java -ErrorAction SilentlyContinue)) {
    Fail-Environment 'java is not on PATH. veraPDF is a Java application (FS-00 §5: Java is acceptable in CI, never as an engine dependency).'
}

$binaries = Join-Path $Home_ 'bin'
if (-not (Test-Path $binaries)) {
    Write-Host "verapdf-gate: installing veraPDF $Version into $Home_"

    $staging = Join-Path ([System.IO.Path]::GetTempPath()) ("verapdf-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $staging -Force | Out-Null

    try {
        $archive = Join-Path $staging 'installer.zip'
        Invoke-WebRequest -Uri 'https://software.verapdf.org/releases/verapdf-installer.zip' -OutFile $archive
        Expand-Archive -Path $archive -DestinationPath $staging -Force

        $jar = Get-ChildItem -Path $staging -Recurse -Filter 'verapdf-izpack-installer-*.jar' | Select-Object -First 1
        if (-not $jar) { Fail-Environment 'the veraPDF installer archive carried no izpack jar.' }

        # IzPack's unattended mode. The pack list is the installer's own, in its own order; only the
        # CLI and the scripts are selected, because the GUI, the validation model, the docs and the
        # sample plugins are megabytes this gate never reads.
        $auto = Join-Path $staging 'auto-install.xml'
        @"
<?xml version="1.0" encoding="UTF-8" standalone="no"?>
<AutomatedInstallation langpack="eng">
  <com.izforge.izpack.panels.htmlhello.HTMLHelloPanel id="welcome"/>
  <com.izforge.izpack.panels.target.TargetPanel id="install_dir">
    <installpath>$Home_</installpath>
  </com.izforge.izpack.panels.target.TargetPanel>
  <com.izforge.izpack.panels.packs.PacksPanel id="sdk_pack_select">
    <pack index="0" name="veraPDF GUI" selected="true"/>
    <pack index="1" name="veraPDF Mac and *nix Scripts" selected="true"/>
    <pack index="2" name="veraPDF Validation model" selected="false"/>
    <pack index="3" name="veraPDF Documentation" selected="false"/>
    <pack index="4" name="veraPDF Sample Plugins" selected="false"/>
  </com.izforge.izpack.panels.packs.PacksPanel>
  <com.izforge.izpack.panels.install.InstallPanel id="install"/>
  <com.izforge.izpack.panels.finish.FinishPanel id="finish"/>
</AutomatedInstallation>
"@ | Set-Content -Path $auto -Encoding utf8

        & java -jar $jar.FullName $auto | Out-Null
        if ($LASTEXITCODE -ne 0) { Fail-Environment "the veraPDF installer exited $LASTEXITCODE." }
    }
    finally {
        Remove-Item -Path $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if (-not (Test-Path $binaries)) { Fail-Environment "no veraPDF installation at $Home_." }

# ---------------------------------------------------------------------------------------------
# 2. The documents.
# ---------------------------------------------------------------------------------------------

if (-not (Test-Path $Documents)) {
    Write-Host "verapdf-gate: FAIL — $Documents does not exist." -ForegroundColor Red
    Write-Host '  Run the PDF suite first; Fs07PdfA2bChecklistTests writes the PdfA2b emission of every fixture there.'
    exit 1
}

$files = @(Get-ChildItem -Path $Documents -Recurse -Filter '*.pdf' | Sort-Object FullName)
if ($files.Count -eq 0) {
    Write-Host "verapdf-gate: FAIL — no PDF under $Documents." -ForegroundColor Red
    Write-Host '  A gate that validates nothing is a green row with no evidence behind it, so this is a failure.'
    exit 1
}

# ---------------------------------------------------------------------------------------------
# 3. The run.
# ---------------------------------------------------------------------------------------------

New-Item -ItemType Directory -Path $Output -Force | Out-Null
$report = Join-Path $Output 'report.xml'

# The bare binary rather than the installed launcher: verapdf.bat builds a classpath by listing every
# jar, and on Windows that line exceeds the command-line limit and the launcher dies before Java
# starts. A wildcard classpath is the same set and one argument.
& java -cp (Join-Path $binaries '*') org.verapdf.apps.GreenfieldCliWrapper `
    -f $Flavour --format mrr --recurse $Documents 2>$null | Set-Content -Path $report -Encoding utf8

if (-not (Test-Path $report) -or (Get-Item $report).Length -eq 0) {
    Fail-Environment 'veraPDF produced no report.'
}

# ---------------------------------------------------------------------------------------------
# 4. The verdict, as data.
# ---------------------------------------------------------------------------------------------

[xml] $parsed = Get-Content -Path $report -Raw
$jobs = @($parsed.report.jobs.job)

# A typed list rather than an array with +=: PowerShell's += ENUMERATES an IEnumerable
# right-hand side, and [ordered]@{} is one — each record would be flattened into its own
# DictionaryEntry items and the collection would stop being a list of documents.
# NOT $documents: PowerShell variable names are case-insensitive, so that name IS the -Documents
# parameter and assigning to it would replace the input directory with this list.
$records = [System.Collections.Generic.List[object]]::new()
$failedRules = 0
$failedChecks = 0
$unparsed = 0

foreach ($job in $jobs) {
    $name = $job.item.name
    $validation = $job.validationReport

    if (-not $validation) {
        # A file veraPDF could not open at all: it has no verdict, and treating "no rules failed" as
        # a pass would let a corrupt document through the one gate that exists to read it.
        $unparsed++
        $records.Add([ordered]@{ file = $name; parsed = $false; compliant = $false; failedRules = $null })
        continue
    }

    $failed = [int] $validation.details.failedRules
    $failedRules += $failed
    $failedChecks += [int] $validation.details.failedChecks

    $records.Add([ordered]@{
        file = $name
        parsed = $true
        compliant = ($validation.isCompliant -eq 'true')
        passedRules = [int] $validation.details.passedRules
        failedRules = $failed
        failedChecks = [int] $validation.details.failedChecks
        # A clean document's <details> carries no <rule> child at all, so the element is reached
        # through the node API rather than through PowerShell's XML property adapter — Set-StrictMode
        # turns a missing adapted property into a terminating error, which would make the gate throw
        # on exactly the runs it is supposed to pass.
        rules = @(
            $validation.details.SelectNodes('rule') |
                Where-Object { $_.status -eq 'failed' } |
                ForEach-Object {
                    [ordered]@{
                        clause = $_.clause
                        test = [int] $_.testNumber
                        failedChecks = [int] $_.failedChecks
                        description = $_.description
                    }
                }
        )
    })
}

$summary = [ordered]@{
    profile = "PDF/A-$Flavour"
    veraPdfVersion = $Version
    documents = $records.Count
    compliant = @($records | Where-Object { $_.compliant }).Count
    unparsed = $unparsed
    failedRules = $failedRules
    failedChecks = $failedChecks

    # Stated in the artefact rather than only in this script's help, because the artefact is what an
    # evidence-pack review reads: this run is the fixture half of FS-07 §7's sentence and not the
    # corpus half, and FS-13 OPEN-20 is where the other half's definition is owed.
    corpusSample = 'not claimed — FS-13 OPEN-20 owes the sample definition; this run is the fixture half of FS-07 §7'
    files = $records
}

$summary | ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $Output 'summary.json') -Encoding utf8

Write-Host ''
Write-Host "verapdf-gate: veraPDF $Version, profile PDF/A-$Flavour"
Write-Host "  documents   : $($records.Count)"
Write-Host "  compliant   : $($summary.compliant)"
Write-Host "  failed rules: $failedRules"
Write-Host "  report      : $report"
Write-Host "  summary     : $(Join-Path $Output 'summary.json')"

if ($unparsed -gt 0) {
    Write-Host ''
    Write-Host "verapdf-gate: FAIL — $unparsed document(s) could not be parsed." -ForegroundColor Red
    exit 1
}

if ($failedRules -gt 0) {
    Write-Host ''
    Write-Host 'verapdf-gate: FAIL — FS-07 §7 sets the bar at ZERO failed rules.' -ForegroundColor Red
    foreach ($document in $records | Where-Object { $_.failedRules -gt 0 }) {
        Write-Host "  $($document.file)"
        foreach ($rule in $document.rules) {
            Write-Host "    ISO 19005-2 $($rule.clause) test $($rule.test): $($rule.description)"
        }
    }

    exit 1
}

Write-Host ''
Write-Host "verapdf-gate: PASS — $($records.Count) document(s), 0 failed rules." -ForegroundColor Green
exit 0
