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

    Stops taking new workbooks after -Minutes and says so with exit code 3: run it again for the rest.
#>
param(
    [Parameter(Mandatory)] [string] $Plan,
    [double] $Minutes = 12,
    [double] $PerWorkbook = 12,
    [string] $Neutral = 'C:/rendlio-oracle/real-workbooks'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib' 'excel.ps1')

$jobs = @((Get-Content -LiteralPath $Plan -Raw | ConvertFrom-Json).workbooks)
if ($jobs.Count -eq 0) { 'Every workbook has its PDF.'; exit 0 }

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

        if ($null -eq $excel) { $excel = Start-Excel }
        $app = $excel.App
        Set-Limit $excel ([Math]::Min($PerWorkbook, [Math]::Max($remaining, 1)))

        [void](New-Item -ItemType Directory -Force (Split-Path $job.pdf))
        if (Test-Path -LiteralPath $job.pdf) { Remove-Item -LiteralPath $job.pdf }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $failure = $null
        $sheets = @()
        $version = "$($app.Version).$($app.Build)"
        $book = $null
        $blank = $null
        $strike = $null
        try {
            $copy = Join-Path (New-Item -ItemType Directory -Force (Join-Path $Neutral $job.id)).FullName (Split-Path -Leaf $job.workbook)
            Copy-Item -LiteralPath $job.workbook -Destination $copy

            if ($job.storedValues) {
                # The mode of calculation belongs to Excel and not to the workbook, and it can be set only
                # while some workbook is open.
                $blank = $app.Workbooks.Add()
                $app.Calculation = -4135

                # Excel strikes a value through that it was not allowed to calculate anew, on paper too.
                $strike = $app.FormatStaleValues
                $app.FormatStaleValues = $false
            }

            $book = [RealWorkbooks.Com]::Call($app.Workbooks, 'Open', $copy, 0, $true, $null, $null, $null,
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
                if ($sheet.Visible -eq -1) { [void] [RealWorkbooks.Com]::Call($sheet, 'Select', $true) }
                $visible = $sheet.Visible -eq -1
                $pages = 0
                if ($visible) { $pages = [int] $sheet.PageSetup.Pages.Count }
                $sheets += [ordered]@{ name = $sheet.Name; visible = $visible; pages = $pages }
            }
        }
        catch {
            $failure = $excel.Limit.Ended ? "did not finish within $([Math]::Round($watch.Elapsed.TotalMinutes, 1)) minutes" :
                $null -eq $book ? 'Excel does not open it' :
                $job.quiet ? 'Excel does not print it' :
                (($_.Exception.InnerException ?? $_.Exception).Message -replace '\s+', ' ').Replace((Split-Path $copy) + '\', '')
        }
        finally {
            if ($excel.Limit.Ended) {
                $excel.Limit.Stop = $true
                $excel = $null
            }
            else {
                try {
                    if ($null -ne $book) { $book.Close($false) }
                    if ($null -ne $strike) { $app.FormatStaleValues = $strike }
                    if ($null -ne $blank) { $app.Calculation = -4105; $blank.Close($false) }
                }
                catch { Write-Warning "$($job.id): Excel would not close it: $($_.Exception.Message)" }
            }
            $book = $blank = $sheet = $setup = $null
        }

        [ordered]@{
            sha256   = $job.sha256
            excel    = $version
            day      = (Get-Date).ToString('yyyy-MM-dd')
            region   = $region
            seconds  = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
            failure  = $failure
            sheets   = $sheets
        } | ConvertTo-Json -Depth 4 | ForEach-Object { $_.Replace("`r`n", "`n") + "`n" } |
            Set-Content -LiteralPath $job.record -Encoding utf8NoBOM -NoNewline
        '{0,6:0.0} s  {1}  {2}' -f $watch.Elapsed.TotalSeconds, $job.id,
            ($failure ?? "$(($sheets | ForEach-Object { $_.pages } | Measure-Object -Sum).Sum) pages")
    }
}
finally {
    if ($null -ne $excel) { Stop-Excel $excel }
    if (Test-Path -LiteralPath $Neutral) { Remove-Item -LiteralPath $Neutral -Recurse -Force }
}

if ($left -gt 0) { "$left workbooks are left for the next turn."; exit 3 }
exit 0
