#Requires -Version 7
<#
.SYNOPSIS
    What Excel shows for a cell whose value stands in a rich value (FS-01 section 4.3): #SPILL!, #CALC!, #FIELD!.

.DESCRIPTION
    Makes the two workbooks of spec/fixtures/PARSE/rich-value-errors and writes down what Excel shows for each
    cell of them. One is made by Excel itself out of formulas. The other one is written by fs01_rich_values.py:
    one cell for each number an error can have.

        python -I tools/oracle-probe/fs01_rich_values.py write C:\probe\rv
        pwsh -File tools/oracle-probe/fs01-rich-values.ps1 -Dir C:\probe\rv
        python -I tools/oracle-probe/fs01_rich_values.py store C:\probe\rv

    Uses an Excel of its own, invisible and for three minutes at most, and ends that one only. Beside each
    workbook it leaves Excel's own PDF, to look at.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Dir)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..' 'real-workbooks' 'lib' 'excel.ps1')
$Dir = (Resolve-Path -LiteralPath $Dir).Path

$excel = Start-Excel
try {
    "Excel $((Get-Item (Join-Path $excel.App.Path 'EXCEL.EXE')).VersionInfo.ProductVersion)"
    Set-Limit $excel 3
    $book = $excel.App.Workbooks.Add(-4167)
    $sheet = $book.Worksheets.Item(1)
    $sheet.Name = 'Errors'
    $sheet.Range('A1').Value2 = 'What'
    $sheet.Range('B1').Value2 = 'Value'
    $sheet.Range('A1:B1').Font.Bold = $true
    $rows = [ordered]@{
        'A list with something in its way' = '=SEQUENCE(1,3)'
        'A list without a row' = '=FILTER({1;2},{0;0})'
        'A field of something that has none' = '=C5.Price'
        'A function without its values' = '=LAMBDA(x,x)'
        'No value' = '=NA()'
        'Divided by nothing' = '=1/0'
        'A number' = '=2*21'
    }
    $row = 2
    foreach ($what in $rows.Keys) {
        $sheet.Cells.Item($row, 1).Value2 = $what
        $sheet.Cells.Item($row, 2).Formula2 = $rows[$what]
        $row++
    }
    $sheet.Range('D2').Value2 = 'in its way'
    $sheet.Range('C5').Value2 = 5
    $sheet.Columns.Item(1).ColumnWidth = 34
    $sheet.Columns.Item(2).ColumnWidth = 14
    $made = Join-Path $Dir 'input.xlsx'
    Remove-Item -LiteralPath $made -ErrorAction SilentlyContinue
    $book.SaveAs($made, 51)
    $book.Close($false)

    foreach ($file in $made, (Join-Path $Dir 'kinds.xlsx')) {
        # All fifteen arguments, so that xlNormalLoad reaches CorruptLoad: a file Excel would offer to repair is
        # refused instead.
        $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', $file, 0, $true, $null, 'x', 'x', $true, $null,
            $null, $null, $false, $null, $false, $null, 0)
        $sheet = $book.Worksheets.Item(1)
        $texts = [ordered]@{}
        for ($row = 1; $row -le $sheet.UsedRange.Rows.Count; $row++) {
            $texts["B$row"] = [string] $sheet.Cells.Item($row, 2).Text
        }
        [IO.File]::WriteAllText("$file.texts.json", ((ConvertTo-Json $texts) -replace "`r", '') + "`n")
        $book.ExportAsFixedFormat(0, "$file.pdf")
        $book.Close($false)
        "$file $($texts.Count) cells"
    }
}
finally {
    $book = $sheet = $null
    Stop-Excel $excel
}
