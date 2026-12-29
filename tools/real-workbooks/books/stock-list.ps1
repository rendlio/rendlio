# A stock list as a table: filter buttons, stripes, a total row, data bars, icons, and late orders in red.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Stock'
$dice = @{ state = 4711 }
$parts = @(
    'Hex bolt M6 x 20', 'Hex bolt M8 x 30', 'Hex bolt M10 x 40', 'Lock nut M6', 'Lock nut M8', 'Washer M6', 'Washer M8', 'Wood screw 4 x 40', 'Wood screw 5 x 60', 'Threaded rod M8, 1 m',
    'Cable tie 200 mm', 'Cable 3 x 1.5 mm²', 'Cable 5 x 2.5 mm²', 'Junction box IP54', 'Socket, double', 'Switch, two-way', 'Fuse 10 A', 'Fuse 16 A', 'LED tube 120 cm', 'LED bulb E27',
    'Copper pipe 15 mm', 'Copper pipe 22 mm', 'Elbow 15 mm', 'Tee 15 mm', 'Ball valve 1/2"', 'Sealing tape', 'Hemp and paste', 'Silicone, clear', 'Mounting foam', 'Grease, 400 g',
    'Drill bit 6 mm', 'Drill bit 8 mm', 'Cutting disc 125 mm', 'Grinding disc 125 mm', 'Sandpaper P80', 'Sandpaper P120', 'Work gloves, size 9', 'Work gloves, size 10', 'Safety glasses', 'Ear plugs, 200 pairs')
$places = 'A1', 'A2', 'A3', 'B1', 'B2', 'C1', 'C4', 'Yard'
Style $sheet.Cells @{ font = 'Arial'; size = 9 }
Widths $sheet A 11, 28, 9, 10, 10, 10, 11, 12, 13, 13

Put $sheet 'A1' @(@('Stock list'), @('Counted on'), @(''))
$sheet.Range('B2').Value2 = [DateTime]::new(2026, 12, 18).ToOADate()
Style $sheet.Range('A1') @{ size = 18; bold = $true }
Style $sheet.Range('B2') @{ format = 'dddd, d mmmm yyyy'; across = 'Left' }

$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('Number', 'Part', 'Place', 'In stock', 'At least', 'Ordered', 'Arrives', 'Price', 'Value', 'State'))
for ($at = 0; $at -lt 150; $at++) {
    $part = $parts[$at % $parts.Count] + ($at -ge $parts.Count ? ", box $([Math]::Floor($at / $parts.Count) + 1)" : '')
    $least = 10 * (Roll $dice 1 30)
    $stock = Roll $dice 0 ($least * 3)
    $ordered = $stock -lt $least ? $least * 2 : ''
    $arrives = $ordered ? [DateTime]::new(2026, 12, 7).AddDays((Roll $dice 0 40)) : ''
    $rows.Add(@("P-$(20000 + 13 * $at)", $part, (Pick $dice $places), $stock, $least, $ordered, $arrives, ((Roll $dice 4 2400) / 100.0),
        '=[@[In stock]]*[@Price]', '=IF([@[In stock]]=0,"empty",IF([@[In stock]]<[@[At least]],"order","enough"))'))
}
Put $sheet 'A4' (, $rows[0])
$table = Table $sheet 'A4:J154' 'Stock' 'TableStyleMedium4'
Put $sheet 'A5' $rows.GetRange(1, 150).ToArray()
$table.ShowTotals = $true
$table.ListColumns.Item('In stock').TotalsCalculation = 1
$table.ListColumns.Item('Value').TotalsCalculation = 1
$table.ListColumns.Item('State').TotalsCalculation = 0
Style $sheet.Range('D5:F155') @{ format = '#,##0' }
Style $sheet.Range('G5:G154') @{ format = 'dd.mm.yyyy'; across = 'Center' }
Style $sheet.Range('H5:I155') @{ format = '#,##0.00' }
Style $sheet.Range('C5:C154') @{ across = 'Center' }
Style $sheet.Range('J5:J154') @{ across = 'Center' }

$bars = $sheet.Range('D5:D154').FormatConditions.AddDatabar()
$bars.BarColor.Color = (Rgb 142 187 224)
$bars.BarFillType = 0
$icons = $sheet.Range('I5:I154').FormatConditions.AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(4)
Rule $sheet 'J5:J154' '=$J5="empty"' @{ fill = (Rgb 255 199 206); color = (Rgb 156 0 6); bold = $true }
Rule $sheet 'J5:J154' '=$J5="order"' @{ fill = (Rgb 255 235 156); color = (Rgb 156 87 0) }
Rule $sheet 'G5:G154' '=AND($G5<>"",$G5<$B$2)' @{ color = (Rgb 192 0 0); bold = $true }
[void] $sheet.Activate()
$book.Application.ActiveWindow.SplitRow = 4
$book.Application.ActiveWindow.FreezePanes = $true
Page $sheet @{ margins = 1.2, 1.6, 1.2, 1.6, 0.7, 0.7; rows = '$4:$4'; fit = 1, 0; CenterHeader = 'Workshop store'; LeftFooter = '&A'; RightFooter = 'Page &P of &N' }

$sheet = New-Sheet $book 'By place'
Style $sheet.Cells @{ font = 'Arial'; size = 10 }
Widths $sheet A 14, 12, 14, 14, 12
$rows = @(, @('Place', 'Parts', 'Value', 'Share', 'To order'))
for ($at = 0; $at -lt $places.Count; $at++) {
    $row = 4 + $at
    $rows += , @($places[$at], "=COUNTIF(Stock[Place],A$row)", "=SUMIF(Stock[Place],A$row,Stock[Value])", "=C$row/SUM(C`$4:C`$11)", "=COUNTIFS(Stock[Place],A$row,Stock[State],`"<>enough`")")
}
$rows += , @('All', '=SUM(B4:B11)', '=SUM(C4:C11)', '=SUM(D4:D11)', '=SUM(E4:E11)')
Put $sheet 'A1' @(, @('Stock by place'))
Put $sheet 'A3' $rows
Style $sheet.Range('A1') @{ size = 16; bold = $true }
Style $sheet.Range('A3:E3') @{ bold = $true; fill = (Rgb 0 0 0); color = (Rgb 255 255 255) }
Style $sheet.Range('C4:C12') @{ format = '#,##0.00' }
Style $sheet.Range('D4:D12') @{ format = '0.0%' }
Style $sheet.Range('A12:E12') @{ bold = $true }
Border $sheet.Range('A3:E12') 'Grid' 'Thin' (Rgb 128 128 128)
$chart = Chart $sheet 'A14:E32' 57 $sheet.Range('A3:A11,C3:C11') 'Value by place'
$chart.HasLegend = $false
Page $sheet @{ margins = 2, 2, 2, 2, 0.8, 0.8; centered = $true; CenterHeader = 'Workshop store'; RightFooter = 'Page &P of &N' }
