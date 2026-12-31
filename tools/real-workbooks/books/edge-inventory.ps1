# The stock of a repair shop for boats: tables of many styles beside and under each other, filtered, with slicers, check boxes
# in the cells, form controls, notes, links and a protected page; a page to fill in, with everything a form can hold.
param($book, $pictures)

$app = $book.Application
$dice = @{ state = 509 }
$tar = Rgb 44 40 36
$rope = Rgb 206 180 132
$moss = Rgb 74 104 62
$rust = Rgb 178 74 36
$white = Rgb 255 255 255
$links = { param($sheet, $at, $to, $inside, $tip, $text) [void] [RealWorkbooks.Com]::Call($sheet.Hyperlinks, 'Add', $sheet.Range($at), $to, $inside, $tip, $text) }

New-Drawing (Join-Path $pictures 'planks.png') 180 120 {
    param($on)
    $on.Clear((Get-Color '#F6EFE2'))
    foreach ($y in 0..3) { $on.DrawLine([Drawing.Pen]::new((Get-Color '#DCCBA8'), 3), 0, 30 * $y, 180, 30 * $y); $on.DrawLine([Drawing.Pen]::new((Get-Color '#DCCBA8'), 2), (40 + 50 * ($y % 3)), 30 * $y, (40 + 50 * ($y % 3)), 30 * $y + 30) }
}

# --- 1 the stock: a long table with a style of our own, a totals row, filters that hide rows, an outline and rules on top
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Stock'
Style $sheet.Cells @{ font = 'Tahoma'; size = 9 }
$own = $book.TableStyles.Add('Shop')
$own.ShowAsAvailableTableStyle = $true
$own.TableStyleElements.Item(5).StripeSize = 2
$own.TableStyleElements.Item(6).StripeSize = 3
foreach ($piece in @(@(0, $null, $null), @(1, $tar, $rope), @(2, $rope, $tar), @(3, $null, $rust), @(4, (Rgb 246 236 214), $null), @(5, (Rgb 250 246 238), $null), @(6, (Rgb 236 242 230), $null), @(9, $rust, $white), @(10, $moss, $white), @(12, $null, $rust))) {
    try {
        $element = $own.TableStyleElements.Item($piece[0])
        if ($null -ne $piece[1]) { $element.Interior.Color = $piece[1] }
        if ($null -ne $piece[2]) { $element.Font.Color = $piece[2]; $element.Font.Bold = $true }
        if ($piece[0] -eq 0) { foreach ($edge in 7, 8, 9, 10) { $element.Borders.Item($edge).LineStyle = 1; $element.Borders.Item($edge).Weight = -4138; $element.Borders.Item($edge).Color = $tar }; $element.Borders.Item(12).LineStyle = 1; $element.Borders.Item(12).Color = $rope }
    }
    catch { Write-Host "table style element $($piece[0]): $_" }
}
$things = 'Shackle, galvanised', 'Rope, hemp, 12 mm', 'Copper nail, square, 40 mm', 'Varnish for spars', 'Oakum', 'Bronze screw', 'Pulley, one wheel', 'Canvas, waxed', 'Oar, spruce', 'Rowlock', 'Epoxy, two parts, for work in the cold (from 5 °C)', 'Brush'
$places = 'A', 'B', 'C', 'Loft', 'Yard'
$rows = @(, @('Code', 'Article', 'Place', 'In stock', 'Least', 'Price', 'Worth', 'To order', 'Last count', 'Checked', 'Mark'))
foreach ($n in 1..140) {
    $stock = $n % 23 -eq 0 ? -3 : (Roll $dice 0 480)
    $rows += , @("'$('{0:00000}' -f ($n * 37))", (Pick $dice $things), (Pick $dice $places), $stock, (Roll $dice 5 90), ((Roll $dice 5 24000) / 100), 0, 0, ($n % 11 -eq 0 ? '' : [DateTime]::new(2026, (Roll $dice 1 12), (Roll $dice 1 28))), ($n % 3 -eq 0), '')
}
Put $sheet 'A4' $rows
Put $sheet 'A1' @(, @('Stock of the boat repair shop at Skarn'))
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = $rust; font = 'Georgia' }
Widths $sheet A 9, 30, 9, 11, 9, 11, 13, 11, 13, 11, 8
$table = Table $sheet 'A4:K144' 'Stock' 'Shop'
$sheet.Range('G5:G144').Formula = '=[@[In stock]]*[@Price]'
$sheet.Range('H5:H144').Formula = '=MAX(0,2*[@Least]-[@[In stock]])'
$table.ShowTotals = $true
$table.ShowTableStyleFirstColumn = $true
$table.ShowTableStyleLastColumn = $true
$table.ShowTableStyleColumnStripes = $true
$columns = $table.ListColumns
$columns.Item(2).TotalsCalculation = 3
$columns.Item(4).TotalsCalculation = 1
$columns.Item(6).TotalsCalculation = 2
$columns.Item(7).TotalsCalculation = 1
$columns.Item(9).TotalsCalculation = 5
$sheet.Range('F5:G145').NumberFormat = '#,##0.00_ ;[Red]-#,##0.00 '
$sheet.Range('D145').NumberFormat = '#,##0'
$sheet.Range('D5:D144').NumberFormat = '#,##0;[Red]-#,##0;"none"'
$sheet.Range('H5:H144').NumberFormat = '0;;;@'
$sheet.Range('I5:I145').NumberFormat = 'd mmm yy'
Style $sheet.Range('B5:B144') @{ wrap = $true }
Style $sheet.Range('J5:J144') @{ across = 'Center' }
Rule $sheet 'A5:K144' '=AND($D5<$E5,$D5>=0)' @{ color = $rust; bold = $true }
$icons = $sheet.Range('D5:D144').FormatConditions.AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(1)
$bars = $sheet.Range('G5:G144').FormatConditions.AddDatabar()
$bars.BarColor.Color = $rope
$bars.BarFillType = 0
[void] $table.Range.AutoFilter(3, [object[]] @('A', 'C', 'Loft'), 7)
[void] $table.Range.AutoFilter(4, '>0')
[void] $sheet.Range('D4').AddComment('Counted by two people')
[void] $sheet.Range('B8').Validation.Add(3, 1, 1, ($things[0..5] -replace ',', ';' -join ','))
$sheet.Range('M4').Value2 = 'beside the filter'
$sheet.Range('M5').Value2 = 'hidden with its row, or not'
Page $sheet @{ margins = 1.2, 1.6, 1.2, 1.6, 0.7, 0.7; rows = '$4:$4'; fit = 1, 0; area = 'A1:K145'; LeftHeader = '&"Georgia,Italic"&9Boat repair shop, Skarn'; CenterFooter = '&A, page &P of &N' }

# --- 2 the shelves: twelve small tables, two and three beside each other, every one in another style and with other switches
$sheet = New-Sheet $book 'Shelves'
Style $sheet.Cells @{ font = 'Calibri'; size = 10 }
Put $sheet 'A1' @(, @('Shelf by shelf'))
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = $rust }
$styles = 'TableStyleLight1', 'TableStyleLight9', 'TableStyleLight16', 'TableStyleMedium2', 'TableStyleMedium10', 'TableStyleMedium15', 'TableStyleMedium21', 'TableStyleMedium27', 'TableStyleDark1', 'TableStyleDark5', 'TableStyleDark10', ''
foreach ($n in 0..11) {
    $row = 3 + 11 * [Math]::Floor($n / 3)
    $column = 1 + 5 * ($n % 3)
    $rows = @(, @('Bin', 'Holds', 'Pieces', 'kg'))
    foreach ($r in 1..6) { $rows += , @("S$($n + 1).$r", (Pick $dice $things), (Roll $dice 0 300), 0) }
    $at = $sheet.Cells.Item($row, $column)
    Put $sheet $at.Address($false, $false) $rows
    $table = Table $sheet $at.Resize(7, 4).Address($false, $false) "Shelf$($n + 1)" $styles[$n]
    $table.ListColumns.Item(4).DataBodyRange.Formula = "=ROUND([@Pieces]*0.0$(Roll $dice 11 99),2)"
    $table.ShowTotals = $n % 2 -eq 0
    if ($n % 2 -eq 0) { $table.ListColumns.Item(3).TotalsCalculation = 1; $table.ListColumns.Item(4).TotalsCalculation = 1 }
    $table.ShowTableStyleFirstColumn = $n % 3 -eq 1
    $table.ShowTableStyleLastColumn = $n % 4 -eq 3
    $table.ShowTableStyleColumnStripes = $n % 5 -eq 2
    $table.ShowTableStyleRowStripes = $n % 5 -ne 2
    $table.ShowAutoFilterDropDown = $n % 2 -eq 1
    if ($n -eq 7) { $table.ShowHeaders = $false }
}
foreach ($n in 0..2) { Widths $sheet ('A', 'F', 'K')[$n] 7, 22, 8, 8, 2 }
# One cell of a table painted by hand, one merged title over two tables, and a line that crosses all three.
$sheet.Range('B6').Interior.Color = (Rgb 255 235 110)
$sheet.Range('G8').Font.Color = $rust
Border $sheet.Range('A17:N17') 'Top' 'Thick' $rust
Page $sheet @{ landscape = $true; margins = 1, 1.5, 1, 1.5, 0.7, 0.7; fit = 1, 1; centered = $true; CenterFooter = '&A, page &P of &N' }

# --- 3 the work of the week: slicers on a table, boxes to tick, threads of notes, links, a background that is not printed
$sheet = New-Sheet $book 'Work'
$sheet.SetBackgroundPicture((Join-Path $pictures 'planks.png'))
Style $sheet.Cells @{ font = 'Segoe UI'; size = 10 }
Put $sheet 'A1' @(@('Work of week 18'), @('Ticked is done. What is crossed out is not wanted any more.'))
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = $moss }
$boats = 'Heron', 'Little Auk', 'Wind of March', 'Number 7'
$jobs = 'Caulk the third plank', 'New rowlocks', 'Varnish', 'Take the mast down', 'Look for the leak', 'Paint the name'
$rows = @(, @('Boat', 'Job', 'Done', 'Hours', 'Until', 'Link'))
foreach ($n in 1..24) { $rows += , @((Pick $dice $boats), (Pick $dice $jobs), ($n % 4 -eq 1), ((Roll $dice 2 40) / 4), [DateTime]::new(2026, 4, 27).AddDays($n % 6), '') }
Put $sheet 'A10' $rows
$table = Table $sheet 'A10:F34' 'Work' 'TableStyleMedium7'
Widths $sheet A 16, 26, 9, 9, 14, 26
$sheet.Range('D11:D34').NumberFormat = '# ?/?'
$sheet.Range('E11:E34').NumberFormat = '[$-809]ddd d mmm'
Style $sheet.Range('C11:C34') @{ across = 'Center'; size = 12; color = $moss }
try { $sheet.Range('C11:C34').CellControl.SetCheckbox() } catch { Write-Host "check boxes in cells: $_" }
Rule $sheet 'A11:B34' '=$C11' @{ color = (Rgb 140 140 140) }
$sheet.Range('A11:B34').FormatConditions.Item(1).Font.Strikethrough = $true
& $links $sheet 'F11' 'https://example.com/plans?boat=heron&sheet=3#keel' '' 'The plans of the Heron' 'Plans of the Heron'
& $links $sheet 'F12' 'mailto:yard@example.com?subject=Varnish' '' '' 'Ask the yard'
& $links $sheet 'F13' '' 'Stock!B5:D9' 'In this book' 'To the stock'
& $links $sheet 'F14' '' 'Work' '' 'The table by its name'
$sheet.Range('F15').Formula2 = '=HYPERLINK("#Form!B4","The form, by a formula")'
$left = $sheet.Range('A4').Left
foreach ($one in @(@('Boat', 0, 210, 4, 'SlicerStyleLight6'), @('Done', 214, 110, 1, 'SlicerStyleDark3'), @('Job', 328, 220, 2, 'SlicerStyleLight1'))) {
    $slices = $book.SlicerCaches.Add2($table, $one[0])
    $slicer = [RealWorkbooks.Com]::Call($slices.Slicers, 'Add', $sheet, $null, "Slicer $($one[0])", $one[0], 48, ($left + $one[1]), $one[2], 86)
    $slicer.NumberOfColumns = $one[3]
    $slicer.Style = $one[4]
    $slicer.RowHeight = 14
    if ($one[0] -eq 'Job') { $slices.SlicerItems.Item('Paint the name').Selected = $false }
}
$sheet.Range('A4:A9').RowHeight = 16.5
$shown = $sheet.Range('B12').AddComment("The old ones are in the box under the bench.")
$shown.Visible = $true
$shown.Shape.Left = 400; $shown.Shape.Top = 470; $shown.Shape.Width = 120; $shown.Shape.Height = 48
$shown.Shape.Fill.ForeColor.RGB = $rope
[void] $sheet.Range('B14').AddComment('Seen on paper only at the end')
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; fit = 1, 0; rows = '$10:$10'; CenterFooter = '&A, page &P of &N' }
$sheet.PageSetup.PrintComments = 1

# --- 4 the form: every control of the old toolbar, a protected sheet, hidden formulas, locked and open cells
$sheet = New-Sheet $book 'Form'
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Tahoma'; size = 10 }
Widths $sheet A 3, 24, 16, 16, 16, 3
Put $sheet 'B2' @(@('Order for a repair'), @(''), @('Name of the boat', 'Heron'), @('Length in m', 5.4), @('Built of', ''), @('Wanted', ''), @('Pay by', ''), @('How soon', ''), @('Hours thought of', 12), @('Boats waiting', 3), @(''), @('Hidden sum', '=C5*C10*18.5'), @('Too long for its cell', 123456789012), @('Ends in a slash', '=REPT("/",60)'))
Style $sheet.Range('B2:E2') @{ merge = $true; size = 18; bold = $true; fill = $moss; color = $white; across = 'Center'; height = 32; down = 'Center' }
Style $sheet.Range('B4:E15') @{ height = 24; down = 'Center' }
Style $sheet.Range('C4:C5') @{ fill = (Rgb 255 250 225) }
$sheet.Range('C4:C5').Locked = $false
$sheet.Range('C13').FormulaHidden = $true
$sheet.Range('C5').NumberFormat = '0.0" m"'
$sheet.Range('C13').NumberFormat = '#,##0.00'
Border $sheet.Range('B4:E15') 'Grid' 'Thin' $rope
Put $sheet 'H4' @(@('Oak'), @('Larch'), @('Steel'), @('Something else that nobody has thought of'))
$controls = $sheet.Shapes
function Control([int] $type, [string] $over, [string] $text) {
    $cell = $sheet.Range($over)
    $c = $controls.AddFormControl($type, $cell.Left + 3, $cell.Top + 3, $cell.Width - 6, $cell.Height - 6)
    if ($text) { $c.OLEFormat.Object.Caption = $text }
    return , $c
}
$c = Control 2 'C6' ''; $c.ControlFormat.ListFillRange = '$H$4:$H$7'; $c.ControlFormat.LinkedCell = '$I$4'; $c.ControlFormat.Value = 2; $c.ControlFormat.DropDownLines = 4
$c = Control 1 'C7' 'New planks'; $c.ControlFormat.Value = 1
$c = Control 1 'D7' 'New paint'; $c.ControlFormat.Value = -4146
$c = Control 1 'E7' 'Whatever is needed'; $c.ControlFormat.Value = 2; $c.OLEFormat.Object.Display3DShading = $true
$c = Control 4 'C8:E8' 'Payment'
$c = Control 7 'C8' 'Cash'; $c.ControlFormat.Value = -4146
$c = Control 7 'D8' 'Transfer'; $c.ControlFormat.Value = 1
$c = Control 8 'C9:D9' ''; $c.ControlFormat.Min = 0; $c.ControlFormat.Max = 100; $c.ControlFormat.Value = 70
$c = Control 9 'E10' ''; $c.ControlFormat.Value = 12
$c = Control 0 'D11:E11' 'Work it out'; $c.OLEFormat.Object.Font.Bold = $true
$c = Control 5 'D12' 'Label, not a cell'
$c = Control 6 'D13:E15' ''; $c.ControlFormat.ListFillRange = '$H$4:$H$7'; $c.ControlFormat.MultiSelect = 1; $c.ControlFormat.Value = 3
Put $sheet 'B18' @(@('Day of the week', 'Pieces'), @('Mon', 4), @('Tue', 0), @('Wed', -2), @('Thu', 9))
$table = Table $sheet 'B18:C22' 'Week' 'TableStyleLight11'
$chart = Chart $sheet 'D17:E23' 57 $sheet.Range('B18:C22') ''
$chart.HasLegend = $false
Put $sheet 'B25' @(, @('Signed in ink:'))
Border $sheet.Range('C25:E25') 'Bottom' 'Medium' $tar
$sheet.Range('B26:E27').Merge()
$box = $sheet.Range('B26')
$box.Value2 = 'The shop answers for its own work, and not for what the sea does. See the notice on the door.'
Style $sheet.Range('B26:E27') @{ wrap = $true; size = 8; italic = $true; down = 'Top' }
Page $sheet @{ margins = 2, 2, 2, 2, 1, 1; area = 'A1:F28'; centered = $true; CenterFooter = '&A, page &P of &N' }
$sheet.Protect('', $true, $true, $true)

# --- 5 tables on their way over the page: a wide one cut in two, one with new functions that spill beside it, one empty
$sheet = New-Sheet $book 'Lists'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
$names = @('Boat') + (1..12 | ForEach-Object { [Globalization.CultureInfo]::InvariantCulture.DateTimeFormat.GetMonthName($_) })
$rows = @(, $names)
foreach ($n in 1..30) { $rows += , (@("Boat no. $n") + (1..12 | ForEach-Object { (Roll $dice 0 9) ? (Roll $dice 40 900) : $null })) }
Put $sheet 'A1' $rows
$table = Table $sheet 'A1:M31' 'Berths' 'TableStyleDark9'
$table.ShowTotals = $true
foreach ($c in 2..13) { $table.ListColumns.Item($c).TotalsCalculation = 1 + $c % 2 }
$table.ShowTableStyleLastColumn = $true
$sheet.Range('B2:M32').NumberFormat = '_(* #,##0.0_);_(* (#,##0.0);_(* "-"??_);_(@_)'
$sheet.Columns.Item(1).ColumnWidth = 13
$sheet.Range('B:M').ColumnWidth = 11.5
$sheet.Range('B1:M1').Orientation = 90
[void] $sheet.Range('A5:A9').EntireRow.Group()
$sheet.Range('A5:A9').EntireRow.Hidden = $true
Put $sheet 'A35' @(, @('Best boats in January', '', '', 'Places', '', 'Empty list'))
$sheet.Range('A36').Formula2 = '=TAKE(SORTBY(Berths[[Boat]:[January]],Berths[January],-1),5)'
$sheet.Range('D36').Formula2 = '=LET(p,UNIQUE(Stock[Place]),HSTACK(p,COUNTIF(Stock[Place],p)))'
$sheet.Range('D43').Formula2 = '=TEXTJOIN(", ",TRUE,FILTER(Stock[Article],Stock[In stock]<0,"none"))'
Put $sheet 'F36' @(, @('First', 'Second'))
$table = Table $sheet 'F36:G37' 'Nothing' 'TableStyleMedium6'
Style $sheet.Range('A35:F35') @{ bold = $true; color = $rust }
$sheet.ListObjects.Item('Berths').Range.AutoFilter(2, '>=100') > $null
Page $sheet @{ paper = 'A4'; margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; columns = '$A:$A'; rows = '$1:$1'; gridlines = $true; CenterFooter = '&A, page &P of &N' }
