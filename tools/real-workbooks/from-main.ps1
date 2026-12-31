#Requires -Version 7
<#
.SYNOPSIS
    Whether the tables in data/benchmarks may be written here: what makes their numbers has to be main's.
.DESCRIPTION
    The tables are written from main alone, once a day. Every program that writes them asks this first, before it
    builds or measures anything. The folder as it stands is held against the commit `main`, so a change that is not
    committed counts too. Which branch is checked out does not matter, nor do documents and tests.

    Exit code 0: it is main's. Said is the number git gives main's content, which the tables carry; data/benchmarks/schema.md
    explains it. 1: it is not, or git could not compare. Said is what to do instead, and what differs. 3: there is no commit
    main to compare with. That is said, and the caller goes on.
.PARAMETER Engine
    The folder of the engine; this checkout's by default.
.PARAMETER Also
    One more file that makes the numbers, from that folder: a program outside it that starts the measuring.
#>
param(
    [string] $Engine = (Join-Path $PSScriptRoot '..' '..'),
    [string] $Also
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

$makesTheNumbers = @(
    # The engine and the fonts it brings along, and what is built into it from outside src/.
    'src', 'schemas', 'spec/drawing', 'spec/fonts', 'spec/icons', 'spec/recalc-profile-v1.yaml', 'spec/regional-profiles', 'spec/slicer-styles', 'spec/table-styles'
    # Its packages, and how it is built.
    'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props', 'global.json'
    # The two programs that measure, and what they go by.
    'tests/Rendlio.Harness.Cli', 'tests/Rendlio.Harness.Pipeline', 'tests/Rendlio.Harness.RealWorkbooks'
    'tools/font-profiles', 'tools/gen-features', 'tools/real-workbooks'
    'spec/features.yaml', 'spec/font-profiles', 'spec/harness-config.yaml'
    # Our own workbooks, and Excel's pages of them.
    'spec/fixtures/REAL'
    # A document makes no number, and neither do the words of a person who looked at the pages.
    ':(exclude)*.md', ':(exclude)tools/real-workbooks/reasons.json'
)
if ($Also) { $makesTheNumbers += $Also }

function Exit-WithoutMain([string] $why) {
    "There is no commit main here to compare with ($why), so nobody can say whether these are main's numbers."
    exit 3
}

if (-not (Get-Command git -CommandType Application -ErrorAction Ignore)) { Exit-WithoutMain 'git is not installed' }
Push-Location -LiteralPath $Engine
try {
    # `<commit>:./` is the content of the folder one stands in: a folder of a larger repository, or all of one.
    $main = (git rev-parse --verify --quiet 'refs/heads/main^{commit}' 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -eq 1) { Exit-WithoutMain 'no branch of that name' }
    if ($LASTEXITCODE -and $main -match 'not a git repository') { Exit-WithoutMain 'not a git repository' }
    if ($LASTEXITCODE) { throw "git could not look for main: $main" }
    $content = git rev-parse --verify --quiet "${main}:./" 2>$null
    if ($LASTEXITCODE) { Exit-WithoutMain 'this folder is not in it' }

    $differs = @(git --no-optional-locks -c core.quotePath=false diff --name-only --no-renames $main -- @makesTheNumbers)
    if ($LASTEXITCODE) { throw 'git could not compare this folder with main.' }
    $differs += @(git -c core.quotePath=false ls-files --others --exclude-standard --full-name -- @makesTheNumbers)
    if ($LASTEXITCODE) { throw 'git could not list what is not committed.' }
}
finally { Pop-Location }

if ($differs.Count -eq 0) { $content; exit 0 }
'The tables are written once a day from main. Name before and after in your hand-over.'
$more = $differs.Count -gt 5 ? " and $($differs.Count - 5) more" : ''
"Not main's here: $($differs[0..4] -join ', ')$more"
exit 1
