#Requires -Version 7
<#
.SYNOPSIS
    What Excel knows about slicers and timelines: the styles that come with it, and the pages it prints of a workbook
    (FS-03 section 14.2, FS-01 section 6.10).

.DESCRIPTION
        pwsh -File tools/oracle-probe/fs03-slicers.ps1 -Verb styles -Dir C:\probe\slicers
        python -I tools/oracle-probe/fs03_slicer_styles.py C:\probe\slicers\styles.xlsx

    writes spec/slicer-styles/built-in.xml. And

        python -I tools/oracle-probe/fs03-slicers.py C:\probe\slicers
        pwsh -File tools/oracle-probe/fs03-slicers.ps1 -Verb export -Dir C:\probe\slicers

    writes the two workbooks of the fixtures and Excel's PDF beside each.

    It uses an Excel of its own, invisible, and ends that one only.

.PARAMETER Verb
    styles   duplicates every built-in style of slicers and timelines into <Dir>\styles.xlsx, which makes Excel write
             the style down in the words of the file format
    export   exports every input.xlsx under <Dir> to an excel.pdf beside it
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('styles', 'export')][string] $Verb,
    [Parameter(Mandatory)][string] $Dir
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..' 'real-workbooks' 'lib' 'excel.ps1')
$Dir = (New-Item -ItemType Directory -Force $Dir).FullName

$excel = Start-Excel
try {
    Set-Limit $excel 3
    if ($Verb -eq 'styles') {
        $book = $excel.App.Workbooks.Add(-4167)
        $names = foreach ($style in $book.TableStyles) {
            if ($style.BuiltIn -and ($style.ShowAsAvailableSlicerStyle -or $style.ShowAsAvailableTimelineStyle)) {
                [string] $style.Name
            }
        }
        foreach ($name in $names) { [void] $book.TableStyles.Item($name).Duplicate("copy of $name") }
        $book.SaveAs((Join-Path $Dir 'styles.xlsx'), 51)
        $book.Close($false)
        "styles: $($names.Count)"
    }
    else {
        foreach ($file in Get-ChildItem -LiteralPath $Dir -Recurse -Filter input.xlsx) {
            $book = $excel.App.Workbooks.Open($file.FullName, 0, $true)
            $pdf = Join-Path $file.DirectoryName 'excel.pdf'
            [void][RealWorkbooks.Com]::Call($book, 'ExportAsFixedFormat', 0, $pdf, 0, $false, $false, $null, $null, $false, $null)
            $book.Close($false)
            $pdf
        }
    }
}
finally {
    $style = $book = $null
    Stop-Excel $excel
}
