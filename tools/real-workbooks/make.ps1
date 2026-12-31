#Requires -Version 7
<#
.SYNOPSIS
    Makes our own workbooks in Excel, or opens a new workbook from each of Excel's own templates.
.EXAMPLE
    pwsh tools/real-workbooks/make.ps1 -Only invoice,price-list
.EXAMPLE
    pwsh tools/real-workbooks/make.ps1 -Only edge-tender -To <the folder with the hard workbooks>
.EXAMPLE
    pwsh tools/real-workbooks/make.ps1 -Templates <folder with .xltx> -To <folder outside the repository>
.DESCRIPTION
    One script under books/ makes one workbook. Excel writes the author's name and the folder it saved to into
    every file, so both are taken out again before a workbook goes into the repository, and the two dates in
    it are fixed. Excel's PDFs are made from the file as it lands there: `excel-pdf.ps1`.

    The workbooks go into spec/fixtures/REAL. The hard ones, whose names begin with edge-, are not in the repository:
    with -To, and only then, they are what is made, into the folder that `hard` in the store's groups.json names. What
    is said of each is the line for hard.json.
#>
param(
    [string[]] $Only,
    [string] $Templates,
    [string] $To
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib' 'excel.ps1')

if ($Templates) {
    if (-not $To) { throw 'Say where the workbooks go: -To. They are Microsoft''s, so never into the repository.' }
    if (Test-Path -LiteralPath $To) { throw "$To is there already." }

    # The folder gets its name when all of them are in it: half of them would be taken for all.
    $part = (New-Item -ItemType Directory -Force "$To.part").FullName
    $excel = Start-Excel
    try {
        foreach ($template in Get-ChildItem -LiteralPath $Templates -Filter *.xltx | Sort-Object Name) {
            Set-Limit $excel 3
            $book = $excel.App.Workbooks.Add($template.FullName)
            $book.SaveAs((Join-Path $part ($template.BaseName + '.xlsx')), 51)
            $book.Close($false)
            $template.BaseName
        }
    }
    finally { $book = $null; Stop-Excel $excel }
    Move-Item -LiteralPath $part -Destination $To
    return
}

. (Join-Path $PSScriptRoot 'lib' 'office.ps1')
. (Join-Path $PSScriptRoot 'lib' 'pictures.ps1')
Add-Type -AssemblyName System.IO.Compression

function Remove-Traces([string] $from, [string] $into) {
    $clean = [IO.MemoryStream]::new()
    $source = [IO.Compression.ZipFile]::OpenRead($from)
    $target = [IO.Compression.ZipArchive]::new($clean, 'Create', $true)
    try {
        foreach ($entry in $source.Entries) {
            $bytes = [IO.MemoryStream]::new()
            $read = $entry.Open()
            $read.CopyTo($bytes)
            $read.Dispose()
            $bytes = $bytes.ToArray()
            if ($entry.FullName -match '^(xl/workbook|docProps/(core|app)|xl/pivotCache/pivotCacheDefinition\d+|xl/comments\d+)\.xml$') {
                $text = [Text.Encoding]::UTF8.GetString($bytes)
                $text = $text -replace '<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ''
                $text = $text -replace '(<dc:creator>|<cp:lastModifiedBy>)[^<]*', '$1Rendlio'
                $text = $text -replace '( refreshedBy=")[^"]*', '$1Rendlio'
                $text = $text -replace '(<author>)[^<]*', '$1Rendlio'
                $text = $text -replace '(<dcterms:(?:created|modified)[^>]*>)[^<]*', '${1}2026-12-29T08:00:00Z'
                $text = $text -replace '<(Company|Manager)>[^<]*</\1>', ''
                $bytes = [Text.Encoding]::UTF8.GetBytes($text)
            }
            $new = $target.CreateEntry($entry.FullName, 'Optimal')
            $new.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $write = $new.Open()
            $write.Write($bytes)
            $write.Dispose()
        }
    }
    finally { $target.Dispose(); $source.Dispose() }
    [IO.File]::WriteAllBytes($into, $clean.ToArray())
}

$scripts = Get-ChildItem (Join-Path $PSScriptRoot 'books') -Filter *.ps1 | Sort-Object Name |
    Where-Object { ($_.BaseName -like 'edge-*') -eq [bool] $To }
if ($Only) {
    # `pwsh make.ps1 -Only a,b` hands the list over as one text.
    $Only = @($Only -split ',' | ForEach-Object Trim)
    $unknown = $Only | Where-Object { $_ -notin $scripts.BaseName }
    if ($unknown) { throw "No such workbook: $($unknown -join ', '). The hard ones (edge-) are made with -To, and the others without." }
    $scripts = $scripts | Where-Object BaseName -In $Only
}

$scratch = (New-Item -ItemType Directory -Force (Join-Path ([IO.Path]::GetTempPath()) "real-workbooks-$PID")).FullName
$target = $To ? $To : (Join-Path $PSScriptRoot '..' '..' 'spec' 'fixtures' 'REAL')
New-Pictures $scratch
$excel = Start-Excel
try {
    foreach ($script in $scripts) {
        if (Test-Old $excel) { $book = $app = $null; Stop-Excel $excel; $excel = Start-Excel }
        Set-Limit $excel 6
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $app = $excel.App
        $book = $app.Workbooks.Add(-4167)
        & $script.FullName -book $book -pictures $scratch
        [void] $book.Worksheets.Item(1).Activate()
        [void] $book.Worksheets.Item(1).Range('A1').Select()
        $file = Join-Path $scratch ($script.BaseName + '.xlsx')
        $book.SaveAs($file, 51)
        $book.Close($false)
        $folder = (New-Item -ItemType Directory -Force (Join-Path $target $script.BaseName)).FullName
        Remove-Traces $file (Join-Path $folder 'input.xlsx')
        $sum = (Get-FileHash -LiteralPath (Join-Path $folder 'input.xlsx')).Hash.ToLowerInvariant()
        '{0,6:0.0} s  {1}' -f $watch.Elapsed.TotalSeconds, ($To ? "`"$($script.BaseName)`": `"$sum`"" : $script.BaseName)
    }
}
finally {
    $book = $app = $null
    Stop-Excel $excel
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
