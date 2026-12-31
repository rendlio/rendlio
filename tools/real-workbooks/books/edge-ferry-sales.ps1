# What a ferry line sold in two years: seven pivot tables of every layout over the same 960 tickets, with groups of dates
# and of prices, shares, own fields, page breaks by item, rules that belong to a pivot, a pivot chart, slicers and a timeline.
param($book, $pictures)

$app = $book.Application
$dice = @{ state = 2026 }
$sea = Rgb 14 78 104
$foam = Rgb 222 238 240
$coral = Rgb 214 92 68
$white = Rgb 255 255 255

# --- the tickets, on the last sheet
$front = $book.Worksheets.Item(1)
$front.Name = 'Summary'
$data = New-Sheet $book 'Tickets'
Style $data.Cells @{ font = 'Calibri'; size = 9 }
$routes = 'Ostrand – Holm', 'Ostrand – Vellby', 'Holm – Skarn', 'Vellby – Skarn (night)'
$ships = @{ 0 = @('Gannet', 'Puffin'); 1 = @('Gannet', 'Merganser', 'Tern'); 2 = @('Puffin'); 3 = @('Merganser', 'Old Tern, chartered from the pilots') }
$kinds = 'Adult', 'Child', 'Car', 'Bicycle', 'Dog', 'Lorry over 7.5 t'
$price = 24, 11.5, 68, 9, 6, 214
$ways = 'Counter', 'Web', 'Machine', 'On board', ''
$rows = @(, @('Date', 'Route', 'Ship', 'Kind', 'Sold by', 'Price', 'Pieces', 'Revenue', 'Cost'))
foreach ($n in 1..960) {
    $r = Roll $dice 0 3
    $k = Roll $dice 0 5
    $day = [DateTime]::new(2025, 1, 1).AddDays((Roll $dice 0 729))
    if ($r -eq 3 -and $day.Month -in 1, 2, 12) { $r = 0 }
    $p = $price[$k] * (($day.Month -in 6, 7, 8) ? 1.25 : 1) + (Roll $dice 0 4)
    $c = Roll $dice 1 60
    if ($n % 97 -eq 0) { $c = -$c }
    $rows += , @($day, $routes[$r], (Pick $dice $ships[$r]), $kinds[$k], (Pick $dice $ways), $p, $c, "=F$($n + 1)*G$($n + 1)", "=ROUND(H$($n + 1)*$((Roll $dice 55 118) / 100),2)")
}
Put $data 'A1' $rows
$data.Range('A2:A961').NumberFormat = 'dd.mm.yyyy'
$data.Range('F2:F961').NumberFormat = '#,##0.00'
$data.Range('H2:I961').NumberFormat = '#,##0.00;[Red]-#,##0.00'
Widths $data A 10, 22, 32, 15, 11, 9, 8, 12, 12
$table = Table $data 'A1:I961' 'Tickets' 'TableStyleMedium3'
$table.ShowTableStyleFirstColumn = $true
Page $data @{ margins = 1.2, 1.4, 1.2, 1.4, 0.6, 0.6; rows = '$1:$1'; fit = 1, 0; CenterFooter = '&A, &P of &N' }
$cache = $book.PivotCaches().Create(1, 'Tickets', 8)

function Pivot([string] $on, [string] $at, [string] $name, [string[]] $down, [string[]] $across, [string] $style) {
    $sheet = $null
    foreach ($one in $book.Worksheets) { if ($one.Name -eq $on) { $sheet = $one } }
    if ($null -eq $sheet) {
        $sheet = [RealWorkbooks.Com]::Call($book.Worksheets, 'Add', $data)
        $sheet.Name = $on
        Style $sheet.Cells @{ font = 'Calibri'; size = 10 }
    }
    $p = $cache.CreatePivotTable($sheet.Range($at), $name)
    $p.ManualUpdate = $true
    $n = 1
    foreach ($field in $down) { $p.PivotFields($field).Orientation = 1; $p.PivotFields($field).Position = $n; $n++ }
    $n = 1
    foreach ($field in $across) { $p.PivotFields($field).Orientation = 2; $p.PivotFields($field).Position = $n; $n++ }
    $p.TableStyle2 = $style
    return , $p
}
function Value($p, [string] $of, [string] $name, [int] $how, [string] $format, [int] $as = 0, [string] $base = '', $item = $null) {
    $f = $p.AddDataField($p.PivotFields($of), $name, $how)
    if ($format) { $f.NumberFormat = $format }
    if ($as) { $f.Calculation = $as; if ($base) { $f.BaseField = $base }; if ($null -ne $item) { $f.BaseItem = $item } }
}

# --- 1 compact, three deep, the days grouped into years, quarters and months across; the subtotals below
$p = Pivot 'By route' 'A4' 'ByRoute' @('Route', 'Ship', 'Kind') @('Date') 'PivotStyleMedium3'
Value $p 'Revenue' 'Revenue in Mk' -4157 '#,##0;[Red]-#,##0;–'
$p.ManualUpdate = $false
[void] $p.PivotFields('Date').DataRange.Cells.Item(1, 1).Group($true, $true, 1, [object[]] @($false, $false, $false, $false, $true, $true, $true))
$p.CompactLayoutRowHeader = 'Route, ship, what was carried'
$p.CompactLayoutColumnHeader = 'When'
$p.CompactRowIndent = 3
$p.SubtotalLocation(2)
$p.ShowTableStyleRowStripes = $true
$p.NullString = '·'
$p.DisplayNullString = $true
$p.PrintTitles = $true
$p.RepeatItemsOnEachPrintedPage = $true
$p.PivotFields('Ship').PivotItems('Tern').ShowDetail = $false
$sheet = $p.Parent
Put $sheet 'A1' @(, @('Revenue by route, ship and kind'))
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = $sea }
Page $sheet @{ landscape = $true; margins = 1, 1.8, 1, 1.5, 0.7, 0.6; CenterFooter = '&A, &P of &N' }
$sheet.PageSetup.Zoom = 65

# --- 2 outline: subtotals above, a blank line after each, three values below each other, one of them our own field
$p = Pivot 'Margin' 'B6' 'Margin' @('Route', 'Kind') @('Sold by') 'PivotStyleDark6'
[void] $p.CalculatedFields().Add('Margin', '=(Revenue-Cost)/Revenue', $true)
[void] $p.CalculatedFields().Add('Per piece', '=IF(Pieces>30,Revenue/Pieces,NA())', $true)
Value $p 'Revenue' 'Revenue ' -4157 '#,##0.00'
Value $p 'Margin' 'Margin ' -4157 '0.0%;[Red]-0.0%'
Value $p 'Per piece' 'Mk per piece' -4157 '0.00'
Value $p 'Revenue' 'Share of the route' -4157 '0.0%' 10
$p.DataPivotField.Orientation = 1
$p.DataPivotField.Position = 3
$p.ManualUpdate = $false
$p.RowAxisLayout(2)
$p.SubtotalLocation(1)
$p.PivotFields('Kind').LayoutBlankLine = $true
$p.DisplayErrorString = $true
$p.ErrorString = 'n/a'
$p.ShowTableStyleColumnStripes = $true
$p.PivotFields('Route').LayoutPageBreak = $true
$p.PivotFields('Route').AutoSort(2, 'Revenue ')
$p.PivotFields('Sold by').PivotItems('(blank)').Caption = 'not known'
$sheet = $p.Parent
Put $sheet 'B2' @(@('Margin by route and kind'), @('Every route begins on a page of its own; what is n/a was sold in too small numbers.'))
Style $sheet.Range('B2') @{ size = 18; bold = $true; color = $sea }
Page $sheet @{ margins = 1.5, 1.5, 1, 1.5, 0.7, 0.6; rows = '$6:$7'; CenterFooter = '&A, &P of &N'; centered = $true }

# --- 3 tabular, labels repeated and merged, prices grouped in bands, rules that belong to the pivot
$p = Pivot 'Price bands' 'A5' 'Bands' @('Price', 'Ship', 'Route') @() 'PivotStyleLight20'
Value $p 'Pieces' 'Sold' -4157 '#,##0'
Value $p 'Revenue' 'Takings' -4157 '#,##0.00'
Value $p 'Revenue' 'Best ticket' -4136 '#,##0.00'
Value $p 'Revenue' 'Tickets' -4112 '0'
Value $p 'Revenue' 'Spread' -4155 '0.00E+00'
Value $p 'Revenue' 'Of all' -4157 '0.00%' 8
$p.ManualUpdate = $false
[void] $p.PivotFields('Price').DataRange.Cells.Item(1, 1).Group(0, 250, 50)
$p.RowAxisLayout(1)
$p.PivotFields('Price').RepeatLabels = $false
$p.PivotFields('Ship').RepeatLabels = $true
$p.MergeLabels = $true
$p.PivotFields('Ship').Subtotals(1) = $false
$p.ColumnGrand = $true
$p.GrandTotalName = 'All prices together'
$sheet = $p.Parent
$bars = $sheet.Range('D7').FormatConditions.AddDatabar()
$bars.ScopeType = 2
$bars.BarColor.Color = $coral
$tone = $sheet.Range('E7').FormatConditions.AddColorScale(2)
$tone.ScopeType = 1
$icons = $sheet.Range('I7').FormatConditions.AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(4)
$icons.ScopeType = 2
Put $sheet 'A1' @(@('Which price sells'), @('Bands of 50 Mk; the bars leave out the totals'))
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = $sea }
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.6; fit = 1, 0; rows = '$5:$5'; CenterFooter = '&A, &P of &N' }

# --- 4 filters above, only the best, running sums, ranks, a difference; two pivots under and beside each other
$p = Pivot 'Months' 'A9' 'Running' @('Years (Date)', 'Months (Date)') @() 'PivotStyleMedium14'
Value $p 'Revenue' 'Month' -4157 '#,##0'
Value $p 'Revenue' 'Since January' -4157 '#,##0' 5 'Months (Date)'
Value $p 'Revenue' 'Against the month before' -4157 '+#,##0;[Red]-#,##0' 2 'Months (Date)' '(previous)'
Value $p 'Revenue' 'Rank' -4157 '0' 15 'Months (Date)'
foreach ($field in 'Kind', 'Sold by', 'Ship') { $p.PivotFields($field).Orientation = 3 }
$p.PageFieldOrder = 2
$p.PageFieldWrapCount = 2
$p.ManualUpdate = $false
$p.PivotFields('Kind').CurrentPage = 'Car'
$p.PivotFields('Ship').EnableMultiplePageItems = $true
$p.PivotFields('Ship').PivotItems('Tern').Visible = $false
$q = Pivot 'Months' 'H9' 'BestShips' @('Ship') @('Route') 'PivotStyleLight25'
Value $q 'Revenue' 'Index' -4157 '0.00' 9
$q.ManualUpdate = $false
[void] $q.PivotFields('Ship').PivotFilters.Add2(1, $q.PivotFields('Index'), 3)
$q.RowGrand = $false
$sheet = $p.Parent
Put $sheet 'A1' @(, @('Cars, month by month'))
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = $sea }
Page $sheet @{ landscape = $true; margins = 1, 1.5, 1, 1.5, 0.7, 0.6; fit = 1, 1; CenterFooter = '&A, &P of &N' }

# --- 5 a style of the house's own, dark, with every piece of it set
$own = $book.TableStyles.Add('Harbour')
$own.ShowAsAvailablePivotTableStyle = $true
foreach ($piece in @(@(0, $null, $null, $true), @(1, $sea, $white, $true), @(2, $sea, $white, $true), @(5, $foam, $null, $false), @(16, $coral, $white, $true), @(13, (Rgb 170 206 214), $null, $true), @(20, $null, $sea, $true), @(21, $null, $coral, $true))) {
    try {
        $element = $own.TableStyleElements.Item($piece[0])
        if ($null -ne $piece[1]) { $element.Interior.Color = $piece[1] }
        if ($null -ne $piece[2]) { $element.Font.Color = $piece[2] }
        if ($piece[3]) { $element.Font.Bold = $true }
        if ($piece[0] -eq 0) { foreach ($edge in 7, 8, 9, 10, 12) { $element.Borders.Item($edge).LineStyle = 1; $element.Borders.Item($edge).Color = $sea } }
    }
    catch { Write-Host "style element $($piece[0]): $_" }
}
$p = Pivot 'Own style' 'A3' 'House' @('Kind', 'Sold by') @('Route') 'Harbour'
Value $p 'Pieces' 'Pieces ' -4157 '#,##0;[Red]-#,##0'
Value $p 'Revenue' 'Mean' -4106 '#,##0.0'
$p.ManualUpdate = $false
$p.ShowTableStyleRowStripes = $true
$p.ShowTableStyleRowHeaders = $true
$p.ShowTableStyleColumnHeaders = $true
$p.PivotFields('Kind').ShowAllItems = $true
$p.PivotFields('Kind').PivotItems('Dog').Position = 1
foreach ($kind in 'Bicycle', 'Child') { $p.PivotFields('Kind').PivotItems($kind).ShowDetail = $false }
$sheet = $p.Parent
Put $sheet 'A1' @(, @('Pieces and the mean ticket, in the colours of the house'))
Style $sheet.Range('A1') @{ size = 14; bold = $true; color = $sea }
# Written over the pivot by hand: that stays when the pivot is laid out again.
$p.PivotFields('Kind').PivotItems('Car').LabelRange.Font.Italic = $true
$p.DataBodyRange.Cells.Item(3, 2).Interior.Color = (Rgb 255 230 120)
Page $sheet @{ landscape = $true; margins = 1, 1.5, 1, 1.5, 0.7, 0.6; fit = 1, 1; centered = $true; middle = $true; CenterFooter = '&A, &P of &N' }

# --- the summary in front: cells that ask the pivots, a pivot chart with its buttons, three slicers and a timeline
$sheet = $front
[void] $sheet.Activate()
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Calibri'; size = 10 }
Widths $sheet A 26, 13, 13, 13, 13, 13
Put $sheet 'A1' @(@('Ferries of Ostrand, 2025 and 2026'), @('All figures in Mk'), @(''), (@('Route') + @('Revenue', 'Cost', 'Margin', 'Share', 'Course')))
$rows = @()
foreach ($r in 0..3) {
    $at = 5 + $r
    $rows += , @($routes[$r], "=GETPIVOTDATA(""Revenue "",Margin!`$B`$6,""Route"",A$at)", "=SUMIFS(Tickets[Cost],Tickets[Route],A$at)", "=(B$at-C$at)/B$at", "=B$at/SUM(B`$5:B`$8)", '')
}
$rows += , @('Total', '=SUM(B5:B8)', '=SUM(C5:C8)', '=(B9-C9)/B9', '=SUM(E5:E8)', '')
Put $sheet 'A5' $rows
Style $sheet.Range('A1') @{ size = 24; bold = $true; color = $sea }
Style $sheet.Range('A4:F4') @{ bold = $true; fill = $sea; color = $white; across = 'Center' }
$sheet.Range('B5:C9').NumberFormat = '#,##0'
$sheet.Range('D5:E9').NumberFormat = '0.0%;[Red]-0.0%'
Style $sheet.Range('A9:F9') @{ bold = $true }
Border $sheet.Range('A9:F9') 'Top' 'Medium' $sea
$p = Pivot 'Chart data' 'A3' 'ForChart' @('Years (Date)', 'Quarters (Date)', 'Months (Date)') @('Kind') 'PivotStyleLight1'
Value $p 'Revenue' 'Revenue  ' -4157 '#,##0'
$p.ManualUpdate = $false
$source = $p.Parent
$place = $sheet.Range('A11:F27')
$shape = $sheet.Shapes.AddChart2(-1, 52, $place.Left, $place.Top, $place.Width, $place.Height)
[void] $shape.Chart.SetSourceData($p.TableRange1)
$shape.Chart.HasTitle = $true
$shape.Chart.ChartTitle.Text = 'Revenue by quarter and month'
$shape.Chart.ShowAllFieldButtons = $true
$top = 440
$left = 4
foreach ($one in @(@('Route', 'The route', 1, 'SlicerStyleDark1'), @('Kind', 'Carried', 2, 'SlicerStyleLight3'), @('Sold by', 'Sold by', 1, 'SlicerStyleOther1'))) {
    $slices = $book.SlicerCaches.Add2($p, $one[0])
    $slicer = [RealWorkbooks.Com]::Call($slices.Slicers, 'Add', $sheet, $null, "Slicer $($one[0])", $one[1], $top, $left, 150, 130)
    $slicer.NumberOfColumns = $one[2]
    $slicer.Style = $one[3]
    $left += 158
    if ($one[0] -eq 'Kind') { $slices.SlicerItems.Item('Dog').Selected = $false; $slices.SlicerItems.Item('Bicycle').Selected = $false }
}
$slices = [RealWorkbooks.Com]::Call($book.SlicerCaches, 'Add2', $p, 'Date', 'Time', 2)
$line = [RealWorkbooks.Com]::Call($slices.Slicers, 'Add', $sheet, $null, 'When', 'Travelled in', 580, 4, 466, 110)
[void] $slices.TimelineState.SetFilterDateRange('2025-03-01', '2026-09-30')
$line.TimelineViewState.Level = 1
foreach ($r in 0..3) {
    $group = $sheet.Range("F$(5 + $r)").SparklineGroups.Add(1 + $r % 2, "'By route'!B$(8 + 3 * $r):M$(8 + 3 * $r)")
    $group.SeriesColor.Color = $coral
    $group.Points.Highpoint.Visible = $true
}
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.6; CenterFooter = '&A, &P of &N' }
Page $source @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.6; fit = 1, 0; CenterFooter = '&A, &P of &N' }
