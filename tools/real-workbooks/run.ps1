#Requires -Version 7
<#
.SYNOPSIS
    Real workbooks, every page against Excel's page: everything, with one command.
.DESCRIPTION
    Builds the program, has Excel print what it has not printed yet, converts every workbook, compares every
    page, and says the number before and after. README.md beside this file says what it means.
.PARAMETER Store
    A folder outside the repository. groups.json in it says where the workbooks lie that are not in the
    repository; Excel's PDFs, ours and the page to look at (index.html) are written there.
.PARAMETER Only
    Some workbooks instead of all, by their names in the table.
.PARAMETER Publish
    Also writes data/benchmarks/real-files.md and real-files.json. Only after a run over everything.
#>
param(
    [Parameter(Mandatory)] [string] $Store,
    [string[]] $Only,
    [int] $Parallel = 3,
    [switch] $Publish
)
$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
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

    $templates = Join-Path $Store 'templates'
    $office = Join-Path $env:ProgramFiles 'Microsoft Office/root/Templates/1033'
    if (-not (Test-Path $templates) -and (Test-Path $office)) {
        Invoke-Excel 'make.ps1' @('-Templates', $office, '-To', $templates)
    }

    do {
        dotnet $tool plan --store $Store
        if ($LASTEXITCODE -ne 0) { throw 'The workbooks could not be collected.' }
        $plan = Join-Path $Store 'plan.json'
        if (@((Get-Content -LiteralPath $plan -Raw | ConvertFrom-Json).workbooks).Count -eq 0) { break }
        Invoke-Excel 'excel-pdf.ps1' @('-Plan', $plan)
        if ($LASTEXITCODE -notin 0, 3) { throw "Excel's PDFs could not be made (exit code $LASTEXITCODE)." }
    } while ($LASTEXITCODE -eq 3)

    $arguments = @('measure', '--store', $Store, '--parallel', $Parallel)
    if ($Only) { $arguments += '--only', ($Only -join ',') }
    if ($Publish) { $arguments += '--publish' }
    dotnet $tool @arguments
    exit $LASTEXITCODE
}
finally { Pop-Location }
