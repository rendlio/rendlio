# The week of a harbour. The sheets themselves are at the edge: groups three deep and half of them closed, hidden rows and columns
# inside them, vessels merged across page ends, columns as thin as a line and as wide as three pages, a list that begins at row 40000.
param($book, $pictures)

$dice = @{ state = 90125 }
$sea = Rgb 12 68 92; $foam = Rgb 226 239 243; $sun = Rgb 244 180 60; $line = Rgb 150 170 180; $white = Rgb 255 255 255
$plan = $book.Worksheets.Item(1); $plan.Name = 'Berths'
$tide = New-Sheet $book 'Tide'
$pilots = New-Sheet $book 'Pilots'
$laws = New-Sheet $book 'By-laws'
$cranes = New-Sheet $book 'Cranes'
$old = New-Sheet $book 'Archive'
$late = New-Sheet $book 'Late'
$frame = New-Sheet $book 'Slip'
$blank = New-Sheet $book 'Notes'

# ---- Berths ----
Style $plan.Cells @{ font = 'Tahoma'; size = 7; down = 'Center' }
$plan.StandardWidth = 3.29
$days = 7; $slots = 8; $first = 5
$columns = $days * ($slots + 1)
$top = @('Terminal', 'Quay', 'Berth', 'Depth'); $hours = @('', '', '', 'm')
for ($day = 0; $day -lt $days; $day++) {
    $top += @([DateTime]::new(2026, 6, 1).AddDays($day)) + (@('') * $slots)
    $hours += (0..7 | ForEach-Object { $_ * 3 / 24 }) + @('Calls')
}
Put $plan 'A1' @(@('Port of Skerrow: berths from 1 to 7 June 2026'), @('Grey hours are nights. Closed groups are printed closed. Tug and pilot stand under the ship.'))
Put $plan 'A4' @($top, $hours)
$names = 'Aurora Kestrel', 'Brigid', 'Cape Lomond', 'Drift of the Northern Isles', 'Eide', 'Fjordbulk II', 'Golden Tern', 'Halcyon', 'Isla Verde', 'Juno Maersela', 'Kittiwake', 'Lady of Skerrow', 'MS 4', 'Nordlys Express'
$terminals = @(@('Container', @(@('North quay', 4), @('Inner basin', 3))), @('Bulk and ore', @(@('Coal pier', 2), @('Grain wall', 3), @('Ore jetty', 2))), @('Ferries', @(@('Ro-ro', 3), @('Old town steps', 2))))
$rows = [Collections.Generic.List[object]]::new(); $row = 6; $calls = @(); $spans = @(); $berths = @(); $sums = @()
foreach ($terminal in $terminals) {
    $from = $row
    foreach ($quay in $terminal[1]) {
        $quayFrom = $row
        for ($berth = 1; $berth -le $quay[1]; $berth++) {
            $one = [object[]]::new(4 + $columns); $two = [object[]]::new(4 + $columns)
            $one[0] = $terminal[0]; $one[1] = $quay[0]; $one[2] = "$($quay[0].Substring(0, 1))$berth"; $one[3] = (Roll $dice 40 165) / 10
            $at = Roll $dice 0 4
            while ($at -lt $columns - 2) {
                $long = [Math]::Min((Roll $dice 2 13), $columns - $at)
                $who = Pick $dice $names
                $one[4 + $at] = $who; $two[4 + $at] = "T$(Roll $dice 1 9) P$(Roll $dice 1 30)"
                $calls += , @($row, ($first + $at), $long, (Roll $dice 0 4), $who.Length)
                $at += $long + (Roll $dice 1 5)
            }
            $rows.Add($one); $rows.Add($two); $berths += $row; $row += 2
        }
        $sum = [object[]]::new(4 + $columns); $sum[1] = "$($quay[0]): ships at the quay"
        for ($day = 0; $day -lt $days; $day++) { for ($slot = 0; $slot -le $slots; $slot++) {
                $c = $first + $day * 9 + $slot; $sum[$c - 1] = "=SUMPRODUCT((MOD(ROW(R$($quayFrom)C:R$($row - 1)C)-$quayFrom,2)=0)*(R$($quayFrom)C:R$($row - 1)C<>`"`"))" } }
        $rows.Add($sum); $sums += $row; $spans += , @($quayFrom, ($row - 1), 2); $row++
    }
    $spans += , @($from, ($row - 1), 1)
}
$last = $row - 1; $right = 4 + $columns
$cells = [object[,]]::new($rows.Count, $right)
for ($r = 0; $r -lt $rows.Count; $r++) { for ($c = 0; $c -lt $right; $c++) { $cells[$r, $c] = $rows[$r][$c] } }
$body = $plan.Range($plan.Cells.Item(6, 1), $plan.Cells.Item($last, $right))
$body.FormulaR1C1 = $cells
$end = $plan.Cells.Item(1, $right).Address($false, $false) -replace '\d'
Style $plan.Range("A1:$($end)1") @{ size = 16; bold = $true; color = $white; fill = $sea; height = 26 }
Style $plan.Range("A2:$($end)2") @{ italic = $true; height = 12 }
Style $plan.Range("A4:$($end)5") @{ bold = $true; fill = $foam; across = 'Center' }
$plan.Range("A5:$($end)5").NumberFormat = 'hh'; $plan.Range("A5:$($end)5").Orientation = 90; $plan.Rows.Item(5).RowHeight = 22
$plan.Rows.Item(3).RowHeight = 0
Widths $plan A 4.5, 9, 6, 5
Style $plan.Range("D6:D$last") @{ format = '0.0' }
Border $body 'InsideV' 'Hair' $line
for ($day = 0; $day -lt $days; $day++) {
    $c = $first + $day * 9
    $head = $plan.Range($plan.Cells.Item(4, $c), $plan.Cells.Item(4, $c + 8)); [void] $head.Merge(); $head.NumberFormat = '[$-809]dddd d mmm'
    foreach ($night in 0, 1, 7) { $plan.Range($plan.Cells.Item(6, $c + $night), $plan.Cells.Item($last, $c + $night)).Interior.Color = (Rgb 235 235 238) }
    Border $plan.Range($plan.Cells.Item(4, $c), $plan.Cells.Item($last, $c)) 'Left' 'Medium' $sea
    $sum = $plan.Range($plan.Cells.Item(5, $c + 8), $plan.Cells.Item($last, $c + 8)); $sum.Interior.Color = (Rgb 255 248 220); $sum.ColumnWidth = 4.2
}
$paint = (Rgb 160 205 220), (Rgb 246 205 140), (Rgb 190 215 165), (Rgb 236 170 150), (Rgb 205 190 225)
foreach ($call in $calls) {
    $block = $plan.Range($plan.Cells.Item($call[0], $call[1]), $plan.Cells.Item($call[0], $call[1] + $call[2] - 1))
    [void] $block.Merge(); $block.Interior.Color = $paint[$call[3]]; $block.HorizontalAlignment = -4108; $block.Font.Bold = $true
    if ($call[2] -lt 4) { $block.ShrinkToFit = $true } elseif ($call[4] -gt 15) { $block.WrapText = $true }
    [void] $block.BorderAround(1, 2, 0, $sea)
}
foreach ($span in $spans) {
    $column = $span[2]
    $side = $plan.Range($plan.Cells.Item($span[0], $column), $plan.Cells.Item($span[1] - ($column -eq 2 ? 0 : 0), $column))
    if ($column -eq 1) { [void] $side.Merge(); Style $side @{ turn = 90; across = 'Center'; bold = $true; size = 12; fill = $sea; color = $white } }
    else { $side = $plan.Range($plan.Cells.Item($span[0], 2), $plan.Cells.Item($span[1], 2)); [void] $side.Merge(); Style $side @{ wrap = $true; turn = 45; across = 'Center'; fill = $foam } }
}
foreach ($row in $sums) {
    $r = $plan.Range($plan.Cells.Item($row, 2), $plan.Cells.Item($row, $right))
    Style $r @{ bold = $true; fill = $sun; format = '0;;'; across = 'Center'; height = 11 }; $plan.Cells.Item($row, 2).HorizontalAlignment = -4131
    Border $r 'Top' 'Thin' $sea; $r.Borders.Item(9).LineStyle = -4119
}
$plan.Outline.SummaryRow = 1; $plan.Outline.SummaryColumn = -4152
foreach ($span in $spans) { [void] $plan.Range("$($span[0]):$($span[1])").Rows.Group() }
foreach ($row in $berths) { [void] $plan.Rows.Item($row + 1).Group() }
for ($day = 0; $day -lt $days; $day++) {
    $c = $first + $day * 9
    [void] $plan.Range($plan.Columns.Item($c), $plan.Columns.Item($c + 7)).Group()
    [void] $plan.Range($plan.Columns.Item($c), $plan.Columns.Item($c + 1)).Group()
}
[void] $plan.Range($plan.Columns.Item($first), $plan.Columns.Item($first + 26)).Group()
$plan.Columns.Item($first + 27 + 8).ShowDetail = $false        # the fourth day, closed
$plan.Columns.Item($first + 36 + 2).ShowDetail = $false        # the night of the fifth
$plan.Rows.Item($sums[2]).ShowDetail = $false                  # the coal pier, closed
$plan.Rows.Item($berths[1] + 1).Hidden = $true; $plan.Rows.Item($berths[5]).RowHeight = 1.5; $plan.Rows.Item($berths[9]).RowHeight = 34
$plan.Columns.Item($first + 12).Hidden = $true; $plan.Columns.Item($first + 20).ColumnWidth = 0.4
$cellIs = [RealWorkbooks.Com]::Call($plan.Range("D6:D$last").FormatConditions, 'Add', 1, 6, '=6'); $cellIs.Font.Color = (Rgb 192 0 0); $cellIs.Font.Bold = $true
$icons = $plan.Range("D6:D$last").FormatConditions.AddIconSetCondition(); $icons.IconSet = $book.IconSets.Item(1); $icons.ShowIconOnly = $false
[void] $plan.Activate()
$window = $book.Application.ActiveWindow
$window.SplitColumn = 4; $window.SplitRow = 5; $window.FreezePanes = $true; $window.DisplayGridlines = $false
Page $plan @{ landscape = $true; margins = 1, 1.6, 1, 1.4, 0.6, 0.6; rows = '$4:$5'; columns = '$A:$D'; CenterHeader = '&"Georgia,Bold"&12Skerrow harbour office'; RightHeader = "&8sheet &P+100`nof &N"; LeftFooter = '&A'; RightFooter = '&I&9week 23' }
$plan.PageSetup.Zoom = 96; $plan.PageSetup.Order = 2; $plan.PageSetup.FirstPageNumber = 7
[void] $plan.VPageBreaks.Add($plan.Cells.Item(1, $first + 23)); [void] $plan.HPageBreaks.Add($plan.Range("A$($sums[3] - 1)"))

# ---- Tide: 288 columns, each thinner than a letter ----
Style $tide.Cells @{ font = 'Tahoma'; size = 7 }
Put $tide 'A1' @(@('Tide at the outer mole, every half hour of six days'), @('The picture is made of cells: 288 columns, 26 rows.'))
Style $tide.Range('A1') @{ size = 14; bold = $true; color = $sea }
Put $tide 'A32' @(, @('Metres'))
$tide.Range('B32:KC32').Formula = '=ROUND(2.6+1.9*SIN((COLUMN()-2)/24.83*2*PI())+0.45*SIN((COLUMN()-2)/288*2*PI()),2)'
$tide.Range('A5:A30').Formula = '=(30-ROW())*0.2'
$tide.Range('B5:KC30').Formula = '=IF(B$32>=$A5,B$32,"")'
$tide.Range('B5:KC32').NumberFormat = ';;;'
$tide.Range('A5:A30').NumberFormat = '0.0'
$tide.Range('B:KC').ColumnWidth = 0.31; $tide.Columns.Item(1).ColumnWidth = 7
$tide.Range('5:30').RowHeight = 9; $tide.Range('32:32').RowHeight = 3; $tide.Range('3:3').RowHeight = 0
$tide.Range('12:13').RowHeight = 2; $tide.Rows.Item(20).Hidden = $true
$scale = $tide.Range('B5:KC30').FormatConditions.AddColorScale(3)
$scale.ColorScaleCriteria.Item(1).FormatColor.Color = (Rgb 200 230 240); $scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 90 160 190); $scale.ColorScaleCriteria.Item(3).FormatColor.Color = $sea
for ($day = 0; $day -lt 6; $day++) {
    $c = 2 + 48 * $day
    $head = $tide.Range($tide.Cells.Item(4, $c), $tide.Cells.Item(4, $c + 47)); [RealWorkbooks.Com]::Set($tide.Cells.Item(4, $c), 'Value2', ([DateTime]::new(2026, 6, 1).AddDays($day).ToOADate()))
    [void] $head.Merge(); Style $head @{ format = 'ddd d.m.'; across = 'Center'; bold = $true }
    Border $tide.Range($tide.Cells.Item(4, $c), $tide.Cells.Item(31, $c)) 'Left' 'Thin' $line
}
Border $tide.Range('A5:KC30') @('Top', 'Bottom', 'Right') 'Medium' $sea
$tide.Range('KD1:KD1').ColumnWidth = 255
[RealWorkbooks.Com]::Set($tide.Range('KD5'), 'Value2', ('This column is 255 letters wide. ' + ('Low water springs are given to the nearest ten centimetres, and nobody should sail by this sheet. ' * 7)))
Style $tide.Range('KD5:KD30') @{ merge = $true; wrap = $true; down = 'Center'; size = 11; fill = $foam }
[RealWorkbooks.Com]::Set($tide.Range('A34'), 'Value2', ('Height by day')); $tide.Range('A34').Font.Bold = $true
$drawn = Chart $tide 'A35:KC58' 1 $tide.Range('B32:KC32') 'The same as a chart, from cells that show nothing'
$drawn.HasLegend = $false; $drawn.SeriesCollection(1).Format.Fill.ForeColor.RGB = (Rgb 90 160 190)
Page $tide @{ landscape = $true; margins = 1.2, 1.5, 1.2, 1.5, 0.6, 0.6; CenterFooter = '&A &P' }

# ---- Pilots: rows hidden unless told otherwise, a filter over groups, and a word in the last column ----
Style $pilots.Range('A1:Z120') @{ font = 'Verdana'; size = 8 }
$pilots.StandardWidth = 5.5
Put $pilots 'A1' @(, @('Pilots on duty'))
$list = @(, @('No', 'Pilot', 'Watch', 'Ships', 'Miles', 'Fee', 'Share', 'Remark'))
$watches = 'Morning', 'Evening', 'Night'; $row = 4; $group = @()
foreach ($watch in $watches) {
    $from = $row
    for ($at = 1; $at -le 16; $at++) {
        $list += , @("P$('{0:00}' -f ($row - 3))", "$(Pick $dice 'Aas','Berg','Crane','Dahl','Ek','Falk','Grün','Holm') $([char] (Roll $dice 65 90)).", $watch, (Roll $dice 0 9), ((Roll $dice 0 900) / 10), "=D$row*185+E$row*7.5", "=F$row/SUBTOTAL(9,F`$4:F`$54)", ($at % 7 -eq 0 ? 'relieved early, see the log of the harbour office' : ''))
        $row++
    }
    $list += , @('', "$watch in all", '', "=SUBTOTAL(9,D$($from):D$($row - 1))", "=SUBTOTAL(9,E$($from):E$($row - 1))", "=SUBTOTAL(9,F$($from):F$($row - 1))", "=F$row/SUBTOTAL(9,F`$4:F`$54)", '')
    $group += , @($from, ($row - 1)); $row++
}
Put $pilots 'A3' $list
Widths $pilots A 5.5, 17, 10, 7, 9, 13, 9, 30
Style $pilots.Range('A1:H1') @{ across = 'Across'; size = 14; bold = $true }
Style $pilots.Range('A3:H3') @{ bold = $true; fill = $sea; color = $white }
Style $pilots.Range('E4:F54') @{ format = '#,##0.00' }; Style $pilots.Range('G4:G54') @{ format = '0.0%' }
foreach ($one in $group) {
    [void] $pilots.Range("$($one[0]):$($one[1])").Rows.Group(); [void] $pilots.Range("$($one[0] + 3):$($one[0] + 8)").Rows.Group()
    Style $pilots.Range("A$($one[1] + 1):H$($one[1] + 1)") @{ bold = $true; fill = $sun }
}
[void] $pilots.Range('A3:H54').AutoFilter(4, '>1')
$pilots.Rows.Item($group[1][0] + 9).ShowDetail = $false
$bars = $pilots.Range('E4:E54').FormatConditions.AddDatabar(); $bars.BarColor.Color = (Rgb 90 160 190)
Put $pilots 'A57' @(, @('STACKED', 'Turned by thirty', 'Turned back', 'Fill', 'a-', 'Mid', '', 'Spread over two and more words'))
$pilots.Range('57:57').RowHeight = 92
$pilots.Range('A57').Orientation = -4166; $pilots.Range('B57').Orientation = 30; $pilots.Range('C57').Orientation = -75; $pilots.Range('E57').HorizontalAlignment = 5; $pilots.Range('H57').HorizontalAlignment = -4117; $pilots.Range('F57:G57').HorizontalAlignment = 7
Border $pilots.Range('A57:H57') 'Grid' 'Thin' $line
[RealWorkbooks.Com]::Set($pilots.Range('XFD1'), 'Value2', ('the last column'))
$pilots.Range('60:400').Rows.Hidden = $true
Page $pilots @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; area = 'A1:H59'; gridlines = $true; LeftHeader = '&A' }
$pilots.PageSetup.PrintHeadings = $true; $pilots.PageSetup.Zoom = 82

# ---- By-laws: one cell over four pages ----
Style $laws.Cells @{ font = 'Georgia'; size = 10 }
$words = 'Every master', 'The harbour office', 'A pilot', 'Whoever moors at the old town steps', 'The crane driver', 'A tug'; $does = 'keeps a watch on deck while the tide turns', 'answers on channel twelve within a minute', 'may refuse a berth that is shallower than the ship is deep', 'writes down the hour, the wind and the state of the lines', 'pays the dues before the last line is let go', 'leaves the fairway free for the ferries'
$text = [Text.StringBuilder]::new(); $titles = @()
for ($at = 1; $at -le 34; $at++) {
    $titles += , @(($text.Length + 1), "§ $at".Length)
    [void] $text.Append("§ $at`n")
    for ($n = 0; $n -lt 4; $n++) { [void] $text.Append("$(Pick $dice $words) $(Pick $dice $does). ") }
    [void] $text.Append("`n")
}
[RealWorkbooks.Com]::Set($laws.Range('B2'), 'Value2', ($text.ToString()))
Style $laws.Range('B2:G190') @{ merge = $true; wrap = $true; down = 'Top' }
foreach ($one in $titles) { $run = $laws.Range('B2').Characters($one[0], $one[1]); $run.Font.Bold = $true; $run.Font.Color = $sea }
[RealWorkbooks.Com]::Set($laws.Range('A2'), 'Value2', ('By-laws of the port'))
Style $laws.Range('A2:A190') @{ merge = $true; turn = 90; across = 'Center'; down = 'Center'; size = 22; bold = $true; color = $white; fill = $sea }
Widths $laws A 6, 14, 14, 14, 14, 14, 14
Border $laws.Range('A2:G190') @('Left', 'Top', 'Right', 'Bottom') 'Thick' $sun
[void] $laws.HPageBreaks.Add($laws.Range('A120'))
Page $laws @{ margins = 2, 2, 1.5, 2, 1, 1; CenterFooter = '&"Georgia,Italic"&P'; centered = $true }

# ---- Cranes: widths and heights at their ends ----
Style $cranes.Cells @{ font = 'Arial'; size = 9 }
Put $cranes 'A1' @(@('Crane', 'x', 1234, 'narrow', 55.5, 'Hoist in tons, day by day', 'A column of its own'), @('K1', 'y', 98765, 'thin', 0.25, 'one', 'left'), @('K2', 'z', -1, '', '=1/3', 'two', 'right'), @('K3 is out of service until its rope has been changed', 'w', 12, 'w', 12, 'three', '=REPT("wide ",60)'))
Widths $cranes A 11, 0.08, 1.5, 2.4, 4, 40, 150
$cranes.Rows.Item(1).RowHeight = 409.5; $cranes.Rows.Item(2).RowHeight = 0.75; $cranes.Rows.Item(3).RowHeight = 6; $cranes.Rows.Item(4).RowHeight = 120
Style $cranes.Range('A1:G1') @{ bold = $true; down = 'Center'; fill = $foam }
$cranes.Range('F1').VerticalAlignment = -4117; $cranes.Range('F1').WrapText = $true; $cranes.Range('F1').ColumnWidth = 9; $cranes.Range('G1').HorizontalAlignment = -4152
Style $cranes.Range('A4') @{ wrap = $true; across = 'Justify'; down = 'Justify' }
Border $cranes.Range('A1:G4') 'Grid' 'Thick' $sea
$cranes.Range('A6:E40').Formula = '=ROW()*COLUMN()'
$cranes.Range('F6:F40').Formula = '=REPT("I",ROW())'
$cranes.Range('6:40').RowHeight = 11.3
for ($row = 6; $row -le 40; $row += 5) { $cranes.Rows.Item($row).RowHeight = 0.6 * $row; $cranes.Range("A$($row):F$row").Interior.Color = $foam }
[RealWorkbooks.Com]::Set($cranes.Range('A1').EntireColumn, 'NumberFormat', '0"  t"')
Page $cranes @{ landscape = $true; margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; CenterHeader = '&A &P' }

# ---- Archive: from row 40000 on, far to the right ----
$rows = @(, @('Year', 'Ships', 'Tons', 'Largest', 'Note'))
for ($year = 1901; $year -le 1990; $year++) { $rows += , @($year, (Roll $dice 200 4000), (Roll $dice 10000 9000000), (Pick $dice $names), ($year -in 1914, 1918, 1939, 1945 ? 'closed for part of the year' : '')) }
Put $old 'AZ40000' $rows
Style $old.Range('AZ40000:BD40000') @{ bold = $true; fill = $sea; color = $white }
Style $old.Range('BA40001:BB40090') @{ format = '#,##0' }
Widths $old AZ 8, 10, 14, 26, 28
$old.Range('AZ40000:BD40090').Borders.Item(12).LineStyle = -4118
Page $old @{ margins = 2, 2, 2, 2, 1, 1; area = 'AZ40000:BD40090'; rows = '$40000:$40000'; gridlines = $true; CenterFooter = 'row 40000 and after: page &P' }
$old.PageSetup.PrintHeadings = $true

# ---- Late: begins somewhere, and nobody said what to print ----
Put $late 'J120' @(@('Ships that came late', '', ''), @('Kittiwake', 'nine hours', 9), @('Eide', 'two days', 48), @('MS 4', 'half an hour', 0.5))
Style $late.Range('J120:L120') @{ bold = $true; fill = $sun }
$late.Columns.Item(10).ColumnWidth = 24
Page $late @{ margins = 2, 2, 2, 2, 1, 1; CenterFooter = '&A: &P of &N' }

# ---- Slip: a border and nothing else; Notes: an empty sheet with a print area ----
Border $frame.Range('B2:H46') @('Left', 'Top', 'Right', 'Bottom') 'Thick' $sea
Border $frame.Range('C40:G42') @('Bottom') 'Hair' 0
Page $frame @{ margins = 2, 2, 2, 2, 1, 1 }
Page $blank @{ margins = 2, 2, 2, 2, 1, 1; area = 'A1:H45'; CenterHeader = '&"Georgia,Bold"&16Notes of the watch'; CenterFooter = 'Left empty on purpose' }
