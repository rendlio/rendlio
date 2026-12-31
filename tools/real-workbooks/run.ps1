#Requires -Version 7
<#
.SYNOPSIS
    Real workbooks, every page against Excel's page: everything, with one command.
.DESCRIPTION
    Builds the program, has Excel print what it has not printed yet, converts every workbook, compares every
    page, and says the number before and after, and beside it that of the hard workbooks. README.md beside this file
    says what they mean.

    A change that moves pages names that number in its description and in its commit's message, and every workbook that
    falls. It commits nothing in data/benchmarks: the tables there are written from main, once a day.
.PARAMETER Store
    A folder outside the repository, shared by everybody on the computer: groups.json in it says where the
    workbooks lie that are not in the repository, and Excel's PDFs of those are kept there.
.PARAMETER Out
    Where our PDFs and the page to look at (index.html) go. By default artifacts/real-workbooks of this
    checkout, so that two checkouts can be measured at the same time.
.PARAMETER Only
    Some workbooks instead of all, by their names in the table.
.PARAMETER Against
    The folder of an earlier run (its -Out): what is said as "before", and what -NoWorse goes by, is that run and not the
    published table. For a change that is measured after others have moved pages on main: measure what it starts from once,
    before it changes anything.
.PARAMETER Publish
    Also writes data/benchmarks/real-files.md and real-files.json. Only where what makes the numbers is main's
    (from-main.ps1), only after a run over everything, and not if the table that is there has workbooks that were
    not measured now.
.PARAMETER Fewer
    With -Publish: those workbooks are meant to be gone.
.PARAMETER NoWorse
    Ends with exit code 1 when a page is worse than the published table says. This is what a run on GitHub asks.
.PARAMETER Floor
    The same for main, where the published table is one landing behind: says what is worse, as a warning beside the run too,
    and ends with exit code 1 only for a loss. README.md says what one is.
#>
param(
    [Parameter(Mandatory)] [string] $Store,
    [string] $Out,
    [string[]] $Only,
    [string] $Against,
    [int] $Parallel = 3,
    [switch] $Publish,
    [switch] $Fewer,
    [switch] $NoWorse,
    [switch] $Floor
)
$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path

# A path that is not a whole one starts where the caller stands, not in the folder this goes into.
$Store = [IO.Path]::GetFullPath($Store, (Get-Location).ProviderPath)
$Out = $Out ? [IO.Path]::GetFullPath($Out, (Get-Location).ProviderPath) : (Join-Path $engine 'artifacts' 'real-workbooks')
if (-not (Test-Path -LiteralPath (Join-Path $Store 'groups.json'))) {
    throw "There is no groups.json in $Store. It says where the workbooks lie; {} in it means: only our own. See README.md."
}
if ($Against) {
    $Against = [IO.Path]::GetFullPath($Against, (Get-Location).ProviderPath)
    if ($Publish) { throw 'A table that is published is held against the one before it: -Publish or -Against.' }
    if (-not (Test-Path -LiteralPath (Join-Path $Against 'real-files.json'))) {
        throw "There is no real-files.json in $Against. Every run of this script leaves one in its folder (-Out)."
    }
    if ([IO.Path]::GetRelativePath($Out, $Against) -eq '.') {
        throw "This run would write over the one in $Against. Give it another folder with -Out."
    }
}
if ($Publish) {
    # Before anything is built or measured: whoever may not publish does not wait for it. `measure` asks once more.
    $said = & (Join-Path $PSScriptRoot 'from-main.ps1')
    if ($LASTEXITCODE -eq 1) {
        $said | ForEach-Object { [Console]::Error.WriteLine($_) }
        exit 2
    }
}
Push-Location $engine
try {
    foreach ($project in 'src/Rendlio.Cli', 'tests/Rendlio.Harness.RealWorkbooks') {
        dotnet build $project -c Release --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "$project does not build." }
    }
    $tool = Join-Path $engine 'tests/Rendlio.Harness.RealWorkbooks/bin/Release/net10.0/real-workbooks.dll'

    # Where several people or programs share one Excel, a script above this folder hands out the turns.
    $turn = Join-Path $engine '..' 'tools' 'excel_turn.py'
    function Invoke-Excel([string] $script, [string[]] $arguments) {
        $command = @('pwsh', '-NoProfile', '-File', (Join-Path $PSScriptRoot $script)) + $arguments
        if (Test-Path $turn) { python -I $turn --wait 60 -- @command }
        else { & $command[0] $command[1..($command.Count - 1)] }
    }

    # Only a Windows with Office has them.
    $templates = Join-Path $Store 'templates'
    $office = $env:ProgramFiles ? (Join-Path $env:ProgramFiles 'Microsoft Office/root/Templates/1033') : $null
    if ($office -and (Test-Path $office) -and -not (Test-Path $templates)) {
        Invoke-Excel 'make.ps1' @('-Templates', $office, '-To', $templates)
        if ($LASTEXITCODE -ne 0) { throw "The templates could not be opened in Excel (exit code $LASTEXITCODE)." }
    }

    # What Excel cannot print does not keep the others from being measured: `measure` names what has no PDF, and
    # gives no total if it is one of those the number is made of.
    $some = $Only ? @('--only', ($Only -join ',')) : @()
    $plan = Join-Path $Out 'plan.json'
    $before = [int]::MaxValue
    while ($true) {
        dotnet $tool plan --store $Store --out $Out @some
        if ($LASTEXITCODE -ne 0) { throw 'The workbooks could not be collected.' }
        $waiting = @((Get-Content -LiteralPath $plan -Raw | ConvertFrom-Json).workbooks)
        if ($waiting.Count -eq 0) { break }
        if (-not $IsWindows) { Write-Warning "Excel has not printed $($waiting.id -join ', ') yet, and that takes a Windows with Excel."; break }
        if ($waiting.Count -ge $before) { Write-Warning "Excel gets no further with $($waiting.id -join ', ')."; break }
        $before = $waiting.Count
        Invoke-Excel 'excel-pdf.ps1' @('-Plan', $plan)
        if ($LASTEXITCODE -notin 0, 3) { Write-Warning "Not all of Excel's PDFs could be made (exit code $LASTEXITCODE)."; break }
    }

    $arguments = @('measure', '--store', $Store, '--out', $Out, '--parallel', $Parallel) + $some
    if ($Against) { $arguments += '--against', $Against }
    if ($Publish) { $arguments += '--publish' }
    if ($Fewer) { $arguments += '--fewer' }
    if ($NoWorse) { $arguments += '--no-worse' }
    if ($Floor) { $arguments += '--floor' }
    dotnet $tool @arguments
    exit $LASTEXITCODE
}
finally { Pop-Location }
