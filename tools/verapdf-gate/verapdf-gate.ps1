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

    WHERE THE DOCUMENTS COME FROM, ON A DEFAULT RUN. Three suites write into `artifacts/pdf-a2b`,
    and the input set is their recursive union. `Fs07PdfA2bChecklistTests` emits every
    `spec/fixtures/PDF/*/input.ir.json` under `PdfProfile.PdfA2b` into
    `artifacts/pdf-a2b/<tfm>/`, discovered rather than listed, and asserts the set of files it
    wrote. `WorkbookToPdfaFixtureTests` adds one more under `artifacts/pdf-a2b/engine-<tfm>/`: the
    emission of `spec/fixtures/PDF/workbook-to-pdfa`, which is a WORKBOOK converted through the
    engine rather than a hand-authored display list (RE-991). `MetricSubstituteSubsetPdfaTests`
    adds three under `artifacts/pdf-a2b/substitutes-<tfm>/`, whose faces came out of FS-06 §3's
    metric-substitute path rather than from the family the workbook asked for. Both of those are
    sibling directories because the checklist test's clear and its set-equality are both
    top-directory-only and the assemblies run concurrently. Run the suite before this script; an
    empty input directory is a FAILURE here rather than a pass, because a gate that validates
    nothing is a green row with no evidence behind it.

    The corpus half's documents come from somewhere else entirely — `harness pdfa-sample`, into
    `artifacts/pdf-a2b-corpus` — which is what the next paragraph is about.

    WHAT IT LEAVES BEHIND. `artifacts/verapdf/report.xml` is veraPDF's own machine-readable report
    and `artifacts/verapdf/summary.json` is the failed-rule count as data — the artefact FS-07 §7's
    evidence-pack row can be pointed at, rather than a line in a log that scrolls away.

    THE CORPUS HALF IS CLAIMED NOW, AND THIS SCRIPT IS BOTH HALVES. §7's sentence names "every
    PdfA2b fixture **and the corpus sample**", and one script run answers whichever half it is
    pointed at — the difference is -Documents and nothing else.

      * The FIXTURE half is the default run, over `artifacts/pdf-a2b`, and `build.yml` takes it on
        every push and pull request.
      * The CORPUS half is `-Documents artifacts/pdf-a2b-corpus`, over what `harness pdfa-sample`
        wrote there: the thirty-one public ids of `spec/corpus-sample.json`, rendered under
        PdfProfile.PdfA2b. FS-13 OPEN-20 was ruled on 2026-12-04 (RE-1155), which is what gave that
        phrase an operand, and FS-13 §7's twelfth verb is the emission (RE-980).
        `.github/workflows/corpus-nightly.yml` is where it runs — never `build.yml`, which has no
        corpus checkout, because the corpus is git-ignored and a job has to fetch the mirror first.
      * A run that validates SOME of the declared ids is a FAILURE — note `PARTIAL`, exit 1. That is
        the empty-input rule one level up: a gate that validates less than it was asked to is a
        green row with no evidence behind it, exactly as one that validates nothing is. The input is
        a real one — `harness pdfa-sample` exits 1 on a partial emission and deliberately leaves the
        entries that did render on disk. A FIXTURE run validates none of the declared ids and is not
        a shortfall; it exits 0.

    WIRED IN CI IS NOT EXECUTED IN CI, and the corpus half has not been. That job is disabled behind
    the repo variable NIGHTLY_ENABLED and still names a self-hosted `corpus` runner and a
    CORPUS_STORAGE_ACCOUNT that do not exist (FS-13 §4.2, an operator lane). So no nightly has ever
    taken the corpus half's bar. It HAS been taken locally, once, on 2026-12-09 (RE-980): the
    mirror rebuilt from its committed record, all thirty-one ids rendered by `harness pdfa-sample`
    under the `ofl-only` profile, and this script over them — 31 documents, 31 compliant, 0 failed
    rules, veraPDF 1.30.2. That is one operator's box and not a gate, which is the whole reason
    `summary.json` states which half a run was, and the README's
    "What this gate does not cover" states what is left.

.PARAMETER Documents
    The directory of PDF/A-2b documents to validate, searched recursively. Defaults to
    `artifacts/pdf-a2b`, which is where the test suite writes them.

.PARAMETER Output
    Where the report and the summary are written. Defaults to `artifacts/verapdf`.

.PARAMETER Home_
    An existing veraPDF installation to use. Defaults to `$env:VERAPDF_HOME` when set, otherwise a
    cached install under `artifacts/verapdf-tool/<version>` that this script creates on first run.
    The trailing underscore is not a typo: `$Home` is one of PowerShell's automatic variables and a
    parameter of that name cannot be bound. Whatever the installation's provenance, its version is
    read back and checked against -Version before a document is validated.

.PARAMETER Version
    The veraPDF release this gate runs. Pinned rather than "latest", and the pin is ENFORCED in
    three places rather than asserted in one: the download URL is built from it, the archive's
    SHA-256 is checked against the constant recorded for it, and the installed tool is asked its own
    version and refused when it disagrees. A validator that changed under a green gate would change
    the verdict without a commit, so a new upstream release fails this gate — loudly, as an
    environment error — until someone moves the pin deliberately.

.PARAMETER Sha256
    The SHA-256 of the installer archive for -Version, checked before the archive is unpacked. It
    travels WITH -Version: moving one without the other is what the mismatch message says has
    happened. Reproduce with `Get-FileHash -Algorithm SHA256` over the URL the install step builds.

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
    [string] $Sha256 = '6cc6341cb1af644044054b81f00a6590a7918abb18f762243de115258bcad838',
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

# The version the installed tool reports about ITSELF, which is the only reading of it this script
# trusts. `--version` prints `veraPDF <version>` on its first line; anything else means the CLI is
# not the one this gate knows how to interrogate, and a null return is treated as an environment
# failure by the caller rather than as a pass.
function Read-VeraPdfVersion([string] $binaries) {
    # The classpath is bound and passed QUOTED, and on the only platform this gate runs on in CI
    # that is not decoration. PowerShell glob-expands an argument to a native command on Unix when
    # the argument is not quoted and files match it — and never on Windows. So the earlier
    # `-cp (Join-Path $binaries '*')` reached java as TWO arguments, `cli-<version>.jar` and
    # `gui-<version>.jar`, with the second in the main-class position: java exited 1 with
    # ClassNotFoundException and no stdout, this function returned $null, and check 3 below —
    # correctly, on the information it had — called that an environment failure and exited 2. The
    # gate was green here and dead on `ubuntu-latest`, which is where `build.yml` runs it.
    #
    # A quoted argument is passed through verbatim on both platforms, and java expands the `*`
    # itself, which is what a wildcard classpath has always meant.
    $classpath = Join-Path $binaries '*'
    $output = & java -cp "$classpath" org.verapdf.apps.GreenfieldCliWrapper --version 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }

    $match = [regex]::Match(($output -join "`n"), 'veraPDF\s+(?<version>\d+\.\d+\.\d+)')
    if (-not $match.Success) { return $null }

    return $match.Groups['version'].Value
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
        # The VERSIONED release, not `releases/verapdf-installer.zip` — that URL is upstream's
        # "latest" and installs whatever veraPDF currently publishes, which on a fresh CI runner
        # (never a cache hit) made -Version a label on the artefact rather than a pin on the tool.
        # The path shape is upstream's own: releases/<major>.<minor>/verapdf-greenfield-<version>-installer.zip.
        $release = ($Version -split '\.')[0..1] -join '.'
        $url = "https://software.verapdf.org/releases/$release/verapdf-greenfield-$Version-installer.zip"

        $archive = Join-Path $staging 'installer.zip'
        Invoke-WebRequest -Uri $url -OutFile $archive

        # ...and the bytes are checked before java is pointed at them. A pinned URL still trusts
        # whatever is served from it; this is the half that does not.
        $digest = (Get-FileHash -Path $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($digest -ne $Sha256.ToLowerInvariant()) {
            Fail-Environment "the veraPDF $Version installer at $url hashed $digest, not the pinned $Sha256. Either the archive upstream changed under its version, or -Version and -Sha256 have parted; neither is a thing to install past."
        }

        Expand-Archive -Path $archive -DestinationPath $staging -Force

        $jar = Get-ChildItem -Path $staging -Recurse -Filter 'verapdf-izpack-installer-*.jar' | Select-Object -First 1
        if (-not $jar) { Fail-Environment 'the veraPDF installer archive carried no izpack jar.' }

        # IzPack's unattended mode. The pack list is the installer's own, in its own name order, and
        # each `selected` below is a deliberate answer to it. Two are taken: pack 0, which upstream
        # names "veraPDF GUI" but which is the pack carrying the jars every entry point loads —
        # including the CLI class this script invokes — and pack 1, the launcher scripts. Three are
        # declined: the validation model, the documentation and the sample plugins are megabytes
        # this gate never reads. The names are upstream's; what pack 0 actually contains is why it
        # cannot be dropped, and an earlier version of this comment said the opposite of the four
        # lines below it.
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

# The pin, enforced rather than asserted. This catches all three ways the tool could differ from
# -Version: a cache directory named for one version holding another, a $env:VERAPDF_HOME pointing
# at a developer's own install, and an upstream that moved under a URL. Everything downstream —
# summary.json included — reports THIS value, so the artefact states a version something measured.
$installedVersion = Read-VeraPdfVersion $binaries
if (-not $installedVersion) {
    Fail-Environment "the veraPDF at $Home_ could not be asked its version. Expected 'veraPDF <version>' from GreenfieldCliWrapper --version; a CLI that does not answer that is not the one this gate validates with."
}

if ($installedVersion -ne $Version) {
    Fail-Environment "the veraPDF at $Home_ reports $installedVersion, and this gate is pinned to $Version. A validator that changes under a green gate changes the verdict without a commit — move the pin in this script (and its README) deliberately, or point VERAPDF_HOME at $Version."
}

# ---------------------------------------------------------------------------------------------
# 2. The documents.
# ---------------------------------------------------------------------------------------------

if (-not (Test-Path $Documents)) {
    Write-Host "verapdf-gate: FAIL — $Documents does not exist." -ForegroundColor Red
    Write-Host '  Run the suite first: Fs07PdfA2bChecklistTests writes the PdfA2b emission of every emitter'
    Write-Host '  fixture under <tfm>/, and WorkbookToPdfaFixtureTests writes the workbook-derived one under engine-<tfm>/.'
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
# starts. A wildcard classpath is the same set and one argument — and it stays ONE argument only
# because it is bound and quoted, for the reason Read-VeraPdfVersion sets out above.
$classpath = Join-Path $binaries '*'
& java -cp "$classpath" org.verapdf.apps.GreenfieldCliWrapper `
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

# ---------------------------------------------------------------------------------------------
# 4a. Which half of FS-07 §7's sentence this run is.
# ---------------------------------------------------------------------------------------------

# §7 runs "on every PdfA2b fixture AND on the corpus sample", and one script takes either half: the
# fixture half over artifacts/pdf-a2b, the corpus half over what `harness pdfa-sample` wrote (FS-13
# §7, RE-980). Read from the committed declaration — FS-13 OPEN-20's ruling put the set in exactly
# one file — so this is a measurement of the documents in hand rather than a claim derived from the
# directory's name.
$declarationPath = 'spec/corpus-sample.json'
$declaration = Join-Path $root $declarationPath

$sampleIds = @()
if (Test-Path $declaration) {
    $parsedSample = Get-Content -Path $declaration -Raw | ConvertFrom-Json
    if ($parsedSample.PSObject.Properties.Name -contains 'ids') {
        $sampleIds = @($parsedSample.ids)
    }
}

# A validated file counts for an id when its path carries that id, which is the layout
# `harness pdfa-sample` writes: <out>/<id>/<id>.pdf. Ordinal, via the BCL overload — a PowerShell
# `-like` here would be a wildcard match and `-match` a regex, and a corpus id is neither.
$validated = @($records | Where-Object { $null -ne $_.file })
$validatedIds = @($sampleIds | Where-Object {
        $id = $_
        @($validated | Where-Object { $_.file.Contains($id, [StringComparison]::Ordinal) }).Count -gt 0
    })

# Never "the nightly has verified this". `.github/workflows/corpus-nightly.yml` carries the corpus
# half and is disabled behind NIGHTLY_ENABLED, with a self-hosted `corpus` runner and a
# CORPUS_STORAGE_ACCOUNT that do not exist (FS-13 §4.2, an operator lane) — so a reader of this
# field is told what THIS run measured and nothing about a run that has never happened.
#
# A shortfall is a FAILURE and not just a note — see the exit below. The absent-declaration case is
# deliberately NOT one: there is then no declared population to fall short OF, and failing the
# default fixture run because a corpus declaration went missing would red build.yml for a reason
# that has nothing to do with the half it takes. Fs07DoubleRunGateTests is what holds that file
# present.
$sampleShortfall = $false

if ($sampleIds.Count -eq 0) {
    $note = "$declarationPath is absent or declares no id, so this run cannot say which half of FS-07 section 7 it took"
}
elseif ($validatedIds.Count -eq 0) {
    $note = 'the FIXTURE half of FS-07 section 7: no document in this run is rendered from the corpus sample. The corpus half runs in corpus-nightly.yml over artifacts/pdf-a2b-corpus, and that job is disabled'
}
elseif ($validatedIds.Count -eq $sampleIds.Count) {
    $note = 'the CORPUS half of FS-07 section 7: every id the sample declares was validated in this run'
}
else {
    $note = 'PARTIAL: fewer of the declared ids were validated than the sample names, so zero failed rules here is NOT FS-07 section 7 bar over the corpus sample'
    $sampleShortfall = $true
}

$sample = [ordered]@{
    declaration = $declarationPath
    declaredIds = $sampleIds.Count
    validatedIds = $validatedIds.Count
    note = $note
}

$summary = [ordered]@{
    profile = "PDF/A-$Flavour"

    # Read out of the installed tool, not copied from the -Version parameter: an evidence artefact
    # that states the version it was ASKED for says nothing about the one that ran.
    veraPdfVersion = $installedVersion
    veraPdfVersionPinned = $Version
    documents = $records.Count
    compliant = @($records | Where-Object { $_.compliant }).Count
    unparsed = $unparsed
    failedRules = $failedRules
    failedChecks = $failedChecks

    # WHICH HALF OF §7'S SENTENCE THIS RUN TOOK, as data rather than as a sentence in this script's
    # help — the artefact is what an evidence-pack review reads, and one script answers either half
    # depending only on -Documents. Counted against the committed declaration instead of inferred
    # from the directory's name: a corpus-half run reports every id it validated, a fixture-half run
    # reports none, and a run pointed at half the sample reports the shortfall rather than a clean
    # verdict over a population nobody declared.
    corpusSample = $sample
    files = $records
}

$summary | ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $Output 'summary.json') -Encoding utf8

Write-Host ''
Write-Host "verapdf-gate: veraPDF $installedVersion (pinned $Version), profile PDF/A-$Flavour"
Write-Host "  documents   : $($records.Count)"
Write-Host "  compliant   : $($summary.compliant)"
Write-Host "  failed rules: $failedRules"
Write-Host "  sample ids  : $($sample.validatedIds)/$($sample.declaredIds) — $note"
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

# Every document here passed, and that is still not the bar: the population is short of the one the
# sample declares. This is the empty-input rule one level up — a gate that validates LESS than it was
# asked to is a green row with no evidence behind it, exactly as a gate that validates nothing is —
# and the input that reaches it is real: `harness pdfa-sample` exits 1 on a partial emission and
# deliberately leaves the entries that did render on disk for the operator to look at.
if ($sampleShortfall) {
    Write-Host ''
    Write-Host "verapdf-gate: FAIL — $($sample.validatedIds) of $($sample.declaredIds) declared sample id(s) were validated, and every one of them passed." -ForegroundColor Red
    Write-Host "  Zero failed rules over PART of the sample is not FS-07 §7's bar, which is set over the whole of it."
    Write-Host "  Re-run the emission (``harness pdfa-sample``) and point this gate at a complete sample;"
    Write-Host "  $declarationPath is the list it is counted against."
    exit 1
}

Write-Host ''
Write-Host "verapdf-gate: PASS — $($records.Count) document(s), 0 failed rules." -ForegroundColor Green
exit 0
