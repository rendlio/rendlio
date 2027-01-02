#Requires -Version 7
<#
.SYNOPSIS
    Excel's own PDF of every workbook in a plan, once.
.DESCRIPTION
    The plan is what `real-workbooks plan` wrote: per workbook its path, where the PDF goes, whether Excel
    may calculate it, and the sheets that name no paper of their own. Beside each PDF lands an excel.json
    with the workbook's SHA-256, the version of Excel, the day, the regional profile and the pages of every
    sheet. A workbook Excel refuses, or does not finish in time, gets the excel.json without the PDF.

    Excel opens a copy in a folder that says nothing about the computer: where a header asks for the folder
    of the file, Excel prints it onto the page.

    Every workbook has an Excel of its own. What an Excel has opened before can change where it divides the
    lines of the next one and how high it makes the row (measured 2027-01-01, Excel 16.0.20625).

    Stops taking new workbooks after -Minutes and says so with exit code 3: run it again for the rest.
    -PerWorkbook has to be less than that, so that one workbook can have all of its time in one turn.
#>
param(
    [Parameter(Mandatory)] [string] $Plan,
    [double] $Minutes = 12,
    [double] $PerWorkbook = 10,
    [string] $Neutral = 'C:/rendlio-oracle/real-workbooks'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib' 'excel.ps1')

$jobs = @((Get-Content -LiteralPath $Plan -Raw | ConvertFrom-Json).workbooks)
if ($jobs.Count -eq 0) { 'Every workbook has its PDF.'; exit 0 }

# A workbook with a password would have Excel ask for it, on the screen, and wait. With a wrong one it is
# refused at once; one without a password does not mind.
$nobodys = 'no password is known here'

# Prints one workbook. Gives back the pages of its sheets, or why Excel does not print it, or that Excel itself
# has gone: that is no answer about the workbook, so nothing may be written down.
function Export($excel, $job, [string] $copy, [double] $given) {
    $app = $excel.App
    $sheets = @()
    $book = $blank = $strike = $null
    try {
        if ($job.storedValues) {
            # The mode of calculation belongs to Excel and not to the workbook, and it can be set only
            # while some workbook is open.
            $blank = $app.Workbooks.Add()
            $app.Calculation = -4135

            # Excel strikes a value through that it was not allowed to calculate anew, on paper too.
            $strike = $app.FormatStaleValues
            $app.FormatStaleValues = $false
        }

        $book = [RealWorkbooks.Com]::Call($app.Workbooks, 'Open', $copy, 0, $true, $null, $nobodys, $null,
            $true, $null, $null, $null, $false, $null, $false, $null, 0)
        foreach ($ordinal in $job.letterSheets) {
            if ($book.Sheets.Item([int] $ordinal).Visible -ne -1) { continue }
            $setup = $book.Sheets.Item([int] $ordinal).PageSetup
            if ($setup.PaperSize -ne 1) { [RealWorkbooks.Com]::Set($setup, 'PaperSize', 1) }
        }
        [void] [RealWorkbooks.Com]::Call($book, 'ExportAsFixedFormat', 0, $job.pdf, 0, $false, $false,
            $null, $null, $false, $null)

        # Of sheets that were saved as a group Excel counts the pages of the first one only.
        for ($at = 1; $at -le $book.Sheets.Count; $at++) {
            $sheet = $book.Sheets.Item($at)
            $visible = $sheet.Visible -eq -1
            if ($visible) { [void] [RealWorkbooks.Com]::Call($sheet, 'Select', $true) }
            $sheets += [ordered]@{ name = $sheet.Name; visible = $visible; pages = $visible ? [int] $sheet.PageSetup.Pages.Count : 0 }
        }
        return @{ Sheets = $sheets }
    }
    catch {
        if ($excel.Limit.Ended) {
            # Too slow is an answer only if it had all of its time, and not the rest of a turn.
            if ($given -lt $PerWorkbook) { return @{ Gone = $true; Slow = $true } }
            return @{ Failure = "did not finish within $PerWorkbook minutes" }
        }
        if ([RealWorkbooks.Com]::IsGone($_.Exception) -or -not (Test-Excel $excel)) { return @{ Gone = $true } }
        if ($null -eq $book) { return @{ Failure = 'Excel does not open it' } }
        if ($job.quiet) { return @{ Failure = 'Excel does not print it' } }
        $text = ($_.Exception.InnerException ?? $_.Exception).Message -replace '\s+', ' '
        return @{ Failure = $text.Replace((Split-Path $copy) + '\', '') }
    }
    finally {
        if (Test-Excel $excel) {
            try {
                if ($null -ne $book) { $book.Close($false) }
                if ($null -ne $strike) { $app.FormatStaleValues = $strike }
                if ($null -ne $blank) { $app.Calculation = -4105; $blank.Close($false) }
            }
            catch { Write-Warning "$($job.id): Excel would not close it: $($_.Exception.Message)" }
        }
    }
}

$region = Get-Region
$end = [DateTime]::UtcNow.AddMinutes($Minutes)
$excel = $null
$left = 0
$first = $true
try {
    foreach ($job in $jobs) {
        $remaining = ($end - [DateTime]::UtcNow).TotalMinutes
        if (-not $first -and $remaining -le $job.minutes) { $left++; continue }
        $first = $false

        [void](New-Item -ItemType Directory -Force (Split-Path $job.pdf))
        $folder = (New-Item -ItemType Directory -Force (Join-Path $Neutral $job.id)).FullName
        $copy = Join-Path $folder (Split-Path -Leaf $job.workbook)
        Copy-Item -LiteralPath $job.workbook -Destination $copy
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $answer = $null
        foreach ($try in 1, 2) {
            if (Test-Path -LiteralPath $job.pdf) { Remove-Item -LiteralPath $job.pdf }
            if ($null -ne $excel) { Stop-Excel $excel; $excel = $null }
            $excel = Start-Excel
            # Counted anew for the second try: both together have to fit into the turn.
            $given = [Math]::Min($PerWorkbook, [Math]::Max(($end - [DateTime]::UtcNow).TotalMinutes, 1))
            Set-Limit $excel $given
            $version = "$($excel.App.Version).$($excel.App.Build)"
            $answer = Export $excel $job $copy $given
            Set-Limit $excel 0
            if (-not (Test-Excel $excel)) { Remove-Excel $excel; $excel = $null }
            if (-not $answer.Gone -or $answer.Slow) { break }
        }
        Remove-Item -LiteralPath $folder -Recurse -Force
        if ($answer.Gone) {
            $left++
            '{0,6:0.0} s  {1}  {2}' -f $watch.Elapsed.TotalSeconds, $job.id, ($answer.Slow ?
                'needs more than the rest of this turn' : 'Excel ended twice, so nothing is known about it')
            continue
        }

        [ordered]@{
            sha256   = $job.sha256
            excel    = $version
            day      = (Get-Date).ToString('yyyy-MM-dd')
            region   = $region
            seconds  = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
            failure  = $answer.Failure
            sheets   = @($answer.Sheets ?? @())
        } | ConvertTo-Json -Depth 4 | ForEach-Object { $_.Replace("`r`n", "`n") + "`n" } |
            Set-Content -LiteralPath $job.record -Encoding utf8NoBOM -NoNewline
        '{0,6:0.0} s  {1}  {2}' -f $watch.Elapsed.TotalSeconds, $job.id,
            ($answer.Failure ?? "$(($answer.Sheets | ForEach-Object { $_.pages } | Measure-Object -Sum).Sum) pages")
    }
}
finally {
    if ($null -ne $excel) { Stop-Excel $excel }
    if ((Test-Path -LiteralPath $Neutral) -and -not (Get-ChildItem -LiteralPath $Neutral)) { Remove-Item -LiteralPath $Neutral }
}

if ($left -gt 0) { "$left workbooks are left for the next turn."; exit 3 }
exit 0
