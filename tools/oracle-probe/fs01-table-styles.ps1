#Requires -Version 7
<#
.SYNOPSIS
    What Excel knows about table styles, and which tables it sees in a workbook (FS-01 section 6.9 and 4.11).

.DESCRIPTION
    The built-in styles are read twice in one sitting: each is duplicated and the workbook saved, which makes
    Excel write the style down in the file format's own words, and each part of the original is read through the
    object model. fs01_table_styles.py stores the first and holds it against the second.

        python -I tools/oracle-probe/fs01_table_styles.py write C:\probe\ts
        pwsh -File tools/oracle-probe/fs01-table-styles.ps1 -Verb styles -Dir C:\probe\ts
        python -I tools/oracle-probe/fs01_table_styles.py store C:\probe\ts
        pwsh -File tools/oracle-probe/fs01-table-styles.ps1 -Verb read -Dir C:\probe\ts\ask

    Every verb uses Excels of its own, invisible, one after the other and none older than a minute, and ends
    those only. `styles` and `read` take up where the last run stopped.

.PARAMETER Repair
    `read` lets Excel repair a workbook it would refuse, and reads what is left of it.

.PARAMETER Verb
    styles   duplicates every built-in style of tables and pivot tables into <Dir>\styles.xlsx, and writes
             what the object model says of each to <Dir>\styles\<name>.json
    read     opens every workbook under <Dir> and writes its tables and pivot tables to <workbook>.tables.json
    fixture  makes the workbook of spec/fixtures/PARSE/tables, and Excel's reading of it beside it
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('styles', 'read', 'fixture')][string] $Verb,
    [Parameter(Mandatory)][string] $Dir,
    [double] $Minutes = 12,
    [switch] $Repair
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..' 'real-workbooks' 'lib' 'excel.ps1')
$end = [DateTime]::Now.AddMinutes($Minutes)
$Dir = (New-Item -ItemType Directory -Force $Dir).FullName

# ST_TableStyleType in the order of the format; xlTableStyleElementType counts them the same way from 0.
$parts = 'wholeTable', 'headerRow', 'totalRow', 'firstColumn', 'lastColumn', 'firstRowStripe', 'secondRowStripe',
    'firstColumnStripe', 'secondColumnStripe', 'firstHeaderCell', 'lastHeaderCell', 'firstTotalCell', 'lastTotalCell',
    'firstSubtotalColumn', 'secondSubtotalColumn', 'thirdSubtotalColumn', 'firstSubtotalRow', 'secondSubtotalRow',
    'thirdSubtotalRow', 'blankRow', 'firstColumnSubheading', 'secondColumnSubheading', 'thirdColumnSubheading',
    'firstRowSubheading', 'secondRowSubheading', 'thirdRowSubheading', 'pageFieldLabels', 'pageFieldValues'
$sides = [ordered]@{ left = 7; right = 10; top = 8; bottom = 9; vertical = 11; horizontal = 12 }

function Get-Shade($of) {
    [ordered]@{ color = $of.Color; theme = $of.ThemeColor; tint = $of.TintAndShade }
}

function Read-Style($style) {
    $found = [ordered]@{
        name = [string] $style.Name
        table = [bool] $style.ShowAsAvailableTableStyle
        pivot = [bool] $style.ShowAsAvailablePivotTableStyle
        parts = [ordered]@{}
    }
    for ($i = 0; $i -lt $parts.Count; $i++) {
        $part = $style.TableStyleElements.Item($i)
        if (-not $part.HasFormat) { continue }
        $says = [ordered]@{ fill = Get-Shade $part.Interior; pattern = $part.Interior.Pattern; font = Get-Shade $part.Font }
        $says.bold = $part.Font.Bold
        $says.italic = $part.Font.Italic
        if ($i -ge 5 -and $i -le 8) { $says.size = $part.StripeSize }
        $says.borders = [ordered]@{}
        foreach ($side in $sides.Keys) {
            $border = $part.Borders.Item($sides[$side])
            if ($border.LineStyle -is [DBNull] -or $border.LineStyle -eq -4142) { continue }
            $line = Get-Shade $border
            $line.style = $border.LineStyle
            $line.weight = $border.Weight
            $says.borders[$side] = $line
        }
        $found.parts[$parts[$i]] = $says
    }
    $found
}

# Of a table without a style Excel says a text of one character, the one with the number 0.
function Get-StyleName($style) {
    if ($null -eq $style -or $style -is [string]) { return [string] $style ? $style.Trim([char] 0) : $null }
    [string] $style.Name
}

function Get-Place($range) {
    if ($null -eq $range) { return $null }
    $range.Address($false, $false)
}

function Read-Book($book) {
    $sheets = foreach ($sheet in $book.Worksheets) {
        $tables = foreach ($table in $sheet.ListObjects) {
            $first = $table.Range.Cells.Item(1, 1).DisplayFormat
            [ordered]@{
                name = [string] $table.DisplayName
                range = Get-Place $table.Range
                header = Get-Place $table.HeaderRowRange
                body = Get-Place $table.DataBodyRange
                total = Get-Place $table.TotalsRowRange
                style = Get-StyleName $table.TableStyle
                firstColumn = [bool] $table.ShowTableStyleFirstColumn
                lastColumn = [bool] $table.ShowTableStyleLastColumn
                rowStripes = [bool] $table.ShowTableStyleRowStripes
                columnStripes = [bool] $table.ShowTableStyleColumnStripes
                firstCell = [ordered]@{ fill = $first.Interior.Color; font = $first.Font.Color; bold = $first.Font.Bold }
            }
        }
        $pivots = foreach ($pivot in $sheet.PivotTables()) {
            $first = $pivot.TableRange1.Cells.Item(1, 1).DisplayFormat
            [ordered]@{
                name = [string] $pivot.Name
                range = Get-Place $pivot.TableRange1
                withPages = Get-Place $pivot.TableRange2
                style = Get-StyleName $pivot.TableStyle2
                rowHeaders = [bool] $pivot.ShowTableStyleRowHeaders
                columnHeaders = [bool] $pivot.ShowTableStyleColumnHeaders
                rowStripes = [bool] $pivot.ShowTableStyleRowStripes
                columnStripes = [bool] $pivot.ShowTableStyleColumnStripes
                firstCell = [ordered]@{ fill = $first.Interior.Color; font = $first.Font.Color; bold = $first.Font.Bold }
            }
        }
        if ($tables -or $pivots) {
            [ordered]@{ sheet = [string] $sheet.Name; tables = @($tables); pivots = @($pivots) }
        }
    }
    , @($sheets)
}

function Write-Json($what, [string] $path) {
    [IO.File]::WriteAllText($path, ((ConvertTo-Json -InputObject $what -Depth 9) -replace "`r", '') + "`n")
}

function Open-Book($excel, [string] $path) {
    # All fifteen arguments, so that xlNormalLoad reaches CorruptLoad: a file Excel would offer to repair is
    # refused instead.
    $books = $excel.App.Workbooks
    [RealWorkbooks.Com]::Call($books, 'Open', $path, 0, $true, $null, 'x', 'x', $true, $null, $null, $null, $false,
        $null, $false, $null, [int] [bool] $Repair)
}

$excel = Start-Excel
try {
    "Excel $((Get-Item (Join-Path $excel.App.Path 'EXCEL.EXE')).VersionInfo.ProductVersion)"
    switch ($Verb) {
        'styles' {
            $saved = Join-Path $Dir 'styles.xlsx'
            if (-not (Test-Path -LiteralPath $saved)) {
                Set-Limit $excel 3
                $book = $excel.App.Workbooks.Add(-4167)
                $names = foreach ($style in $book.TableStyles) {
                    if ($style.BuiltIn -and ($style.ShowAsAvailableTableStyle -or $style.ShowAsAvailablePivotTableStyle)) {
                        [string] $style.Name
                    }
                }
                foreach ($name in $names) { [void] $book.TableStyles.Item($name).Duplicate("copy of $name") }
                Write-Json ([ordered]@{
                        excel = (Get-Item (Join-Path $excel.App.Path 'EXCEL.EXE')).VersionInfo.ProductVersion
                        read = [DateTime]::Now.ToString('yyyy-MM-dd')
                        defaultTableStyle = Get-StyleName $book.DefaultTableStyle
                        defaultPivotTableStyle = Get-StyleName $book.DefaultPivotTableStyle
                        names = @($names)
                    }) (Join-Path $Dir 'names.json')
                $book.SaveAs($saved, 51)
                $book.Close($false)
                "duplicated: $($names.Count)"
            }

            $answers = (New-Item -ItemType Directory -Force (Join-Path $Dir 'styles')).FullName
            $names = (Get-Content -LiteralPath (Join-Path $Dir 'names.json') -Raw | ConvertFrom-Json).names
            $book = $null
            foreach ($name in $names) {
                $answer = Join-Path $answers "$name.json"
                if ((Test-Path -LiteralPath $answer) -or [DateTime]::Now -gt $end) { continue }
                if (Test-Old $excel) { $style = $book = $null; Stop-Excel $excel; $excel = Start-Excel }
                if ($null -eq $book) { Set-Limit $excel 2; $book = $excel.App.Workbooks.Add(-4167) }
                $style = $book.TableStyles.Item($name)
                Write-Json (Read-Style $style) $answer
            }
            "read: $(@(Get-ChildItem $answers -Filter *.json).Count) of $($names.Count)"
        }

        'read' {
            $left = 0
            foreach ($file in Get-ChildItem -LiteralPath $Dir -File | Where-Object Extension -In '.xlsx', '.xlsm' | Sort-Object Name) {
                $answer = "$($file.FullName).tables.json"
                if (Test-Path -LiteralPath $answer) { continue }
                if ([DateTime]::Now -gt $end) { $left++; continue }
                if (Test-Old $excel) { $book = $null; Stop-Excel $excel; $excel = Start-Excel }
                Set-Limit $excel 2
                try { $book = Open-Book $excel $file.FullName }
                catch {
                    if (-not (Test-Excel $excel)) { throw }
                    Write-Json ([ordered]@{ refused = $true }) $answer
                    continue
                }
                Write-Json (Read-Book $book) $answer
                $book.Close($false)
            }
            "left: $left"
        }

        'fixture' {
            Set-Limit $excel 3
            $book = $excel.App.Workbooks.Add(-4167)
            $data = $book.Worksheets.Item(1)
            $data.Name = 'Tables'
            $words = 'Region', 'Kind', 'Amount', 'Tax'
            function Set-Block($sheet, [int] $row, [int] $column, [int] $rows) {
                $cells = [object[, ]]::new($rows + 1, 4)
                for ($c = 0; $c -lt 4; $c++) { $cells[0, $c] = $words[$c] }
                for ($r = 1; $r -le $rows; $r++) {
                    $cells[$r, 0] = @('North', 'South')[$r % 2]
                    $cells[$r, 1] = @('Old', 'New', 'Odd')[$r % 3]
                    $cells[$r, 2] = [double] (100 * $r)
                    $cells[$r, 3] = [double] (8 * $r)
                }
                $block = $sheet.Range($sheet.Cells.Item($row, $column), $sheet.Cells.Item($row + $rows, $column + 3))
                [RealWorkbooks.Com]::Set($block, 'Value2', $cells)
                , $block   # the comma: a range handed out bare arrives as a list of its cells
            }

            # Excel's own first choice, a total row with every part switched the other way, no header row, no
            # style, and a style of the workbook's own.
            $range = Set-Block $data 2 2 6
            $plain = [RealWorkbooks.Com]::Call($data.ListObjects, 'Add', 1, $range, $null, 1)
            $plain.Name = 'Plain'
            $range = Set-Block $data 12 2 5
            $total = [RealWorkbooks.Com]::Call($data.ListObjects, 'Add', 1, $range, $null, 1)
            $total.Name = 'Totals'
            $total.ShowTotals = $true
            $total.TableStyle = 'TableStyleLight9'
            $total.ShowTableStyleRowStripes = $false
            $total.ShowTableStyleColumnStripes = $true
            $total.ShowTableStyleFirstColumn = $true
            $total.ShowTableStyleLastColumn = $true
            $range = Set-Block $data 2 8 4
            $bare = [RealWorkbooks.Com]::Call($data.ListObjects, 'Add', 1, $range, $null, 1)
            $bare.Name = 'NoHeader'
            $bare.TableStyle = 'TableStyleDark3'
            $bare.ShowHeaders = $false
            $range = Set-Block $data 12 8 3
            $none = [RealWorkbooks.Com]::Call($data.ListObjects, 'Add', 1, $range, $null, 1)
            $none.Name = 'NoStyle'
            $none.TableStyle = ''

            $second = $book.Worksheets.Add([Type]::Missing, $data)
            $second.Name = 'Own style'
            $own = $book.TableStyles.Add('Ours & theirs')
            $own.ShowAsAvailablePivotTableStyle = $false
            $own.TableStyleElements.Item(1).Font.Bold = $true
            $own.TableStyleElements.Item(1).Interior.Color = 0x99CCFF
            $own.TableStyleElements.Item(5).StripeSize = 2
            $own.TableStyleElements.Item(5).Interior.ThemeColor = 5
            $range = Set-Block $second 1 1 6
            $ours = [RealWorkbooks.Com]::Call($second.ListObjects, 'Add', 1, $range, $null, 1)
            $ours.Name = 'Own'
            $ours.TableStyle = 'Ours & theirs'

            $third = $book.Worksheets.Add([Type]::Missing, $second)
            $third.Name = 'Pivots'
            $cache = $book.PivotCaches().Create(1, 'Plain')
            $pivot = [RealWorkbooks.Com]::Call($cache, 'CreatePivotTable', $third.Range('B4'), 'Paged')
            $pivot.PivotFields('Region').Orientation = 1
            $pivot.PivotFields('Kind').Orientation = 3
            [void] [RealWorkbooks.Com]::Call($pivot, 'AddDataField', $pivot.PivotFields('Amount'), 'Sum', -4157)
            $pivot.TableStyle2 = 'PivotStyleMedium9'
            $pivot.ShowTableStyleRowStripes = $true
            $pivot.ShowTableStyleColumnHeaders = $false
            $pivot = [RealWorkbooks.Com]::Call($cache, 'CreatePivotTable', $third.Range('F4'), 'Unstyled')
            $pivot.PivotFields('Region').Orientation = 1
            $pivot.PivotFields('Kind').Orientation = 2
            [void] [RealWorkbooks.Com]::Call($pivot, 'AddDataField', $pivot.PivotFields('Tax'), 'Taxes', -4157)
            $pivot.TableStyle2 = ''

            $file = Join-Path $Dir 'fixture.xlsx'
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
            $book.SaveAs($file, 51)
            $book.Close($false)
            $book = Open-Book $excel $file
            Write-Json (Read-Book $book) (Join-Path $Dir 'fixture.xlsx.tables.json')
            $book.Close($false)
            $file
        }
    }
}
finally {
    $style = $book = $data = $second = $third = $range = $plain = $total = $bare = $none = $own = $ours = $cache = $pivot = $null
    Stop-Excel $excel
}
