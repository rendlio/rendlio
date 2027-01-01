#Requires -Version 7
# FS-03 section 14.4 and section 8.11: form controls and check boxes in cells, as Excel prints them.
#   pwsh -File fs03-form-controls.ps1 -Directory <dir> [-Names controls,boxes] [-Export]
# Writes <dir>/controls.xlsx (LAY/form-controls) and <dir>/boxes.xlsx (LAY/cell-check-boxes), without the names that
# Excel puts into a workbook, and exports the workbooks of that folder. With -Export it only exports.
# fs03-form-controls.py reads Excel's answers out of the documents.
param([Parameter(Mandatory)][string] $Directory, [string[]] $Names = @('controls', 'boxes'), [switch] $Export)

$ErrorActionPreference = 'Stop'
. $PSScriptRoot/../real-workbooks/lib/excel.ps1
. $PSScriptRoot/../real-workbooks/lib/traces.ps1
$Directory = (New-Item -ItemType Directory -Force -Path $Directory).FullName

$kinds = @{ Button = 0; Check = 1; Drop = 2; Group = 4; Label = 5; List = 6; Option = 7; Scroll = 8; Spin = 9 }
$left = -4131; $center = -4108; $right = -4152; $top = -4160; $bottom = -4107; $justify = -4130; $distributed = -4117

function Put($sheet, [string] $at, $value) { [RealWorkbooks.Com]::Set($sheet.Range($at), 'Value2', $value) }

function Page($sheet, [int] $zoom) {
    $page = $sheet.PageSetup
    $page.PaperSize = 9; $page.Zoom = $zoom; $page.HeaderMargin = 0; $page.FooterMargin = 0
    $page.LeftMargin = 36; $page.RightMargin = 36; $page.TopMargin = 36; $page.BottomMargin = 36
}

function New-Workbook($excel, [string[]] $sheets) {
    $book = $excel.App.Workbooks.Add(-4167)
    $book.Styles.Item('Normal').Font.Name = 'Calibri'
    for ($i = 1; $i -lt $sheets.Count; $i++) { $book.Worksheets.Add([Type]::Missing, $book.Worksheets.Item($i)) | Out-Null }
    for ($i = 0; $i -lt $sheets.Count; $i++) { $book.Worksheets.Item($i + 1).Name = $sheets[$i] }
    $book
}

function Save-Workbook($book, [string] $name) {
    $raw = "$Directory/$name.raw.xlsx".Replace('/', '\')
    $book.SaveAs($raw, 51); $book.Close($false)
    Remove-Traces $raw "$Directory/$name.xlsx"
    Remove-Item $raw
}

# One control, named after what it is there for. The place is in points.
function Add-Control($sheet, [string] $kind, [string] $name, [double[]] $place, [hashtable] $with = @{}) {
    $shape = $sheet.Shapes.AddFormControl($kinds[$kind], $place[0], $place[1], $place[2], $place[3])
    $shape.Name = $name
    $control = $shape.OLEFormat.Object
    foreach ($key in $with.Keys | Sort-Object { $_ -eq 'Value' }) {
        if ($key -ne 'Selected') { [RealWorkbooks.Com]::Set($control, $key, $with[$key]) }
    }
    if ($with.Selected) { $all = [bool[]]::new(12); foreach ($one in $with.Selected) { $all[$one - 1] = $true }; $control.Selected = $all }
    $shape
}

function Write-Controls($excel) {
    $book = New-Workbook $excel 'Form', 'Small', 'Entries'
    $entries = $book.Worksheets.Item('Entries')
    $words = 'Oak', 'Larch', 'Steel', 'Glass and gypsum, in plates', 'Fir', 'Beech', 'Ash', 'Elm', 'Yew', 'Pine', 'Birch', 'Box'
    for ($i = 0; $i -lt 12; $i++) { Put $entries "A$($i + 1)" $words[$i] }
    Put $entries 'B1' 1234.5; $entries.Range('B1').NumberFormat = '#,##0.00 "EUR"'
    Put $entries 'B2' 46000; $entries.Range('B2').NumberFormat = 'yyyy-mm-dd'
    Put $entries 'B3' $true; $entries.Range('B5').Formula = '=1/0'; Put $entries 'B6' "two`nlines"
    Page $entries 100

    $form = $book.Worksheets.Item('Form')
    Put $form 'A1' 'Form'
    Add-Control $form Check 'Ticked' 10, 30, 110, 18 @{ Caption = 'Week 1'; Value = 1 } | Out-Null
    Add-Control $form Check 'Empty' 130, 30, 110, 18 @{ Caption = 'Week 2' } | Out-Null
    Add-Control $form Check 'Mixed' 250, 30, 110, 18 @{ Caption = 'Week 3'; Value = 2 } | Out-Null
    Add-Control $form Check 'Linked to TRUE' 10, 50, 110, 18 @{ Caption = 'Swimming'; LinkedCell = 'J1' } | Out-Null
    Add-Control $form Check 'Linked to NA' 130, 50, 110, 18 @{ Caption = 'Climbing'; LinkedCell = 'J3' } | Out-Null
    Add-Control $form Check 'Two lines' 250, 50, 100, 30 @{ Caption = 'Photographs of the group may be shown'; Value = 1 } | Out-Null
    $boxed = Add-Control $form Check 'Boxed' 10, 72, 110, 18 @{ Caption = 'Vegetarian'; Value = 1 }
    $boxed.Fill.Visible = -1; $boxed.Fill.ForeColor.RGB = 0xCCFFFF; $boxed.Line.Visible = -1; $boxed.Line.ForeColor.RGB = 0xFF0000; $boxed.Line.Weight = 1.5
    Add-Control $form Check 'Hidden' 130, 72, 110, 18 @{ Caption = 'Nobody sees this'; Visible = $false } | Out-Null
    Add-Control $form Check 'Without words' 380, 30, 40, 18 @{ Caption = ''; Value = 1 } | Out-Null

    Add-Control $form Group 'Payment' 10, 100, 230, 60 @{ Caption = 'Payment' } | Out-Null
    Add-Control $form Option 'Cash' 20, 112, 100, 18 @{ Caption = 'Cash' } | Out-Null
    Add-Control $form Option 'Transfer' 20, 132, 100, 18 @{ Caption = 'Transfer'; Value = 1 } | Out-Null
    Add-Control $form Group 'Without a title' 250, 100, 170, 60 @{ Caption = '' } | Out-Null
    Add-Control $form Label 'Label' 260, 110, 150, 30 @{ Caption = 'A label of more than one line, as wide as it is made' } | Out-Null

    Add-Control $form Drop 'Built of' 10, 175, 110, 18 @{ ListFillRange = 'Entries!$A$1:$A$12'; Value = 2 } | Out-Null
    Add-Control $form Drop 'Nothing chosen' 130, 175, 110, 18 @{ ListFillRange = 'Entries!$A$1:$A$12' } | Out-Null
    Add-Control $form Drop 'Linked to 3' 250, 175, 110, 18 @{ ListFillRange = 'Entries!$A$1:$A$12'; LinkedCell = 'J2' } | Out-Null
    Add-Control $form List 'One chosen' 10, 205, 110, 72 @{ ListFillRange = 'Entries!$B$1:$B$6'; Value = 1 } | Out-Null
    Add-Control $form List 'Several chosen' 130, 205, 110, 72 @{ ListFillRange = 'Entries!$A$1:$A$12'; MultiSelect = -4154; Selected = 2, 4 } | Out-Null
    Add-Control $form List 'Scrolled' 250, 205, 110, 72 @{ ListFillRange = 'Entries!$A$1:$A$12'; Value = 9 } | Out-Null

    Add-Control $form Scroll 'Across' 10, 295, 230, 16 @{ Min = 0; Max = 10; Value = 5 } | Out-Null
    Add-Control $form Scroll 'Down' 390, 175, 16, 100 @{ Min = 0; Max = 100; Value = 25 } | Out-Null
    Add-Control $form Spin 'Spinner' 420, 175, 18, 30 | Out-Null
    Add-Control $form Button 'Send' 250, 290, 100, 24 @{ Caption = 'Send'; PrintObject = $true } | Out-Null
    Add-Control $form Button 'Not printed' 360, 290, 90, 24 @{ Caption = 'Nobody sees this' } | Out-Null

    # Linking a control writes its state into the cell, so the answers come last.
    Put $form 'J1' $true; Put $form 'J2' 3; $form.Range('J3').Formula = '=NA()'
    foreach ($i in 0..2) { Add-Control $form Check "Day $($i + 1)" 10, (330 + (18 * $i)), 100, 18 @{ Caption = "Day $($i + 1)"; Value = @(1, 0, 1)[$i] } | Out-Null }
    $form.Shapes.Range(@('Day 1', 'Day 2', 'Day 3')).Group().Name = 'Days'
    Page $form 100

    $small = $book.Worksheets.Item('Small')
    Put $small 'A1' 'The same at 60 %'
    Add-Control $small Check 'Small check' 10, 30, 110, 18 @{ Caption = 'Week 1'; Value = 1 } | Out-Null
    Add-Control $small Group 'Small group' 130, 30, 200, 60 @{ Caption = 'Payment' } | Out-Null
    Add-Control $small Option 'Small option' 140, 50, 100, 18 @{ Caption = 'Transfer'; Value = 1 } | Out-Null
    Add-Control $small Drop 'Small drop-down' 10, 60, 110, 18 @{ ListFillRange = 'Entries!$A$1:$A$12'; Value = 2 } | Out-Null
    Add-Control $small List 'Small list' 10, 100, 110, 72 @{ ListFillRange = 'Entries!$A$1:$A$12'; Value = 3 } | Out-Null
    Add-Control $small Button 'Small button' 130, 100, 100, 24 @{ Caption = 'Send'; PrintObject = $true } | Out-Null
    Page $small 60
    Save-Workbook $book 'controls'
}

function Write-Boxes($excel) {
    $book = New-Workbook $excel 'Places', 'Values', 'Half', 'Large'
    foreach ($name in 'Places', 'Half', 'Large') {
        $sheet = $book.Worksheets.Item($name)
        $row = 0
        $fonts = $name -eq 'Places' ? @('Calibri', 'Arial', 'Segoe UI', 'Times New Roman') : @('Calibri', 'Segoe UI')
        foreach ($font in $fonts) {
            foreach ($size in 8, 11, 18) {
                $row++
                $line = $sheet.Range("A${row}:L$row"); $line.Font.Name = $font; $line.Font.Size = $size; $line.RowHeight = 33
                Put $sheet "A$row" "H$size"
                $i = 0
                foreach ($vertical in $top, $center, $bottom, $justify, $distributed) {
                    foreach ($horizontal in $vertical -in $justify, $distributed ? @($center) : @($left, $center, $right)) {
                        $i++
                        $cell = $sheet.Cells.Item($row, 1 + $i)
                        [RealWorkbooks.Com]::Set($cell, 'Value2', [bool](($row + $i) % 2))
                        $cell.HorizontalAlignment = $horizontal; $cell.VerticalAlignment = $vertical
                    }
                }
            }
        }
        $sheet.Range("B1:L$row").CellControl.SetCheckbox()
        [RealWorkbooks.Com]::Set($sheet.Range('A1:L1'), 'ColumnWidth', 5.0)
        Page $sheet @{ Places = 100; Half = 50; Large = 120 }[$name]
    }

    $sheet = $book.Worksheets.Item('Values')
    [RealWorkbooks.Com]::Set($sheet.Range('A1'), 'ColumnWidth', 26.0)
    $rows = [ordered]@{
        'red and bold' = { param($r) $r.Font.Color = 255; $r.Font.Bold = $true }
        'at the top' = { param($r) $r.VerticalAlignment = $top }
        'in the middle' = { param($r) $r.VerticalAlignment = $center }
        'on a fill' = { param($r) $r.Interior.Color = 0x99E6FF }
        'fill' = { param($r) $r.HorizontalAlignment = 5 }
        'centred over the columns' = { param($r) $r.HorizontalAlignment = 7 }
        'justified' = { param($r) $r.HorizontalAlignment = $justify; $r.VerticalAlignment = $justify }
        'distributed' = { param($r) $r.HorizontalAlignment = $distributed; $r.VerticalAlignment = $distributed }
        'indented' = { param($r) $r.HorizontalAlignment = $left; $r.IndentLevel = 2 }
        'turned' = { param($r) $r.Orientation = 45 }
        'turned upright' = { param($r) $r.Orientation = 90 }
        'wrapped' = { param($r) $r.WrapText = $true }
        'made to fit' = { param($r) $r.ShrinkToFit = $true }
        'a format that hides' = { param($r) $r.NumberFormat = ';;;' }
        'a text format' = { param($r) $r.NumberFormat = '@' }
        'underlined, crossed out' = { param($r) $r.Font.Underline = 2; $r.Font.Strikethrough = $true }
        'a row too low' = { param($r) $r.EntireRow.RowHeight = 8 }
        'a rule' = { param($r) $f = $r.FormatConditions.Add(1, 3, '=TRUE'); $f.Font.Color = 0xC00000; $f.Interior.Color = 0xCCFFCC }
    }
    $row = 0
    foreach ($key in $rows.Keys) {
        $row++
        Put $sheet "A$row" $key; Put $sheet "B$row" $true; Put $sheet "C$row" $false
        & $rows[$key] $sheet.Range("B${row}:C$row")
    }

    # What is neither TRUE nor FALSE shows as ever.
    $row++; Put $sheet "A$row" 'nothing, 1, 0, a text, #N/A'
    Put $sheet "C$row" 1; Put $sheet "D$row" 0; Put $sheet "E$row" 'x'; $sheet.Range("F$row").Formula = '=NA()'
    $row++; Put $sheet "A$row" 'formulas'; $sheet.Range("B$row").Formula = '=1=1'; $sheet.Range("C$row").Formula = '=1=2'
    $row++; Put $sheet "A$row" 'merged'; $sheet.Range("B${row}:C$row").Merge(); Put $sheet "B$row" $true
    $sheet.Range("B1:F$row").CellControl.SetCheckbox()
    $row++; Put $sheet "A$row" 'no check box'; Put $sheet "B$row" $true; Put $sheet "C$row" $false
    Page $sheet 100
    Save-Workbook $book 'boxes'
}

if (-not $Export) {
    $excel = Start-Excel
    try {
        Set-Limit $excel 6
        if ($Names -contains 'controls') { Write-Controls $excel }
        if ($Names -contains 'boxes') { Write-Boxes $excel }
    }
    finally { Stop-Excel $excel }
}

foreach ($name in $Names) {
    $excel = Start-Excel
    try {
        Set-Limit $excel 2
        $book = $excel.App.Workbooks.Open("$Directory\$name.xlsx", 0, $true)
        $book.ExportAsFixedFormat(0, "$Directory\$name.pdf")
        $book.Close($false)
        "$name, by Excel $($excel.App.Version).$($excel.App.Build)"
    }
    finally { Stop-Excel $excel }
}
