# The bulletin of a harbour: the weather of a month, the prices of a week, and the ships at the quay, in every round chart
# and every chart of prices, bubbles and points that Excel has.
param($book, $pictures)
. (Join-Path $PSScriptRoot '..' 'lib' 'charts.ps1')

$dice = @{ state = 77121 }
$navy = Rgb 18 44 84; $sky = Rgb 74 144 196; $foam = Rgb 176 214 226; $sun = Rgb 240 176 48; $coral = Rgb 220 90 72; $weed = Rgb 84 134 96; $mist = Rgb 150 160 170; $white = Rgb 255 255 255
$palette = $navy, $sky, $sun, $coral, $weed, $mist, $foam, (Rgb 130 84 150)
$weather = $book.Worksheets.Item(1); $weather.Name = 'Weather'
$market = New-Sheet $book 'Market'
$quay = New-Sheet $book 'Quay'
$numbers = New-Sheet $book 'Numbers'

Style $numbers.Cells @{ font = 'Tahoma'; size = 9 }
Put $numbers 'A1' @(, @('Numbers behind the bulletin of the Port of Skarvhaven, week 23'))
Style $numbers.Range('A1') @{ size = 14; bold = $true; color = $navy }
$winds = 'N', 'NNE', 'NE', 'ENE', 'E', 'ESE', 'SE', 'SSE', 'S', 'SSW', 'SW', 'WSW', 'W', 'WNW', 'NW', 'NNW'
$rows = @(, @('Wind from', 'Morning', 'Noon', 'Night', 'Gusts'))
foreach ($w in $winds) { $rows += , @($w, (Roll $dice 2 14), (Roll $dice 4 22), ($w -eq 'SE' ? '' : (Roll $dice 1 9)), (Roll $dice 20 41)) }
Put $numbers 'A3' $rows
$rows = @(, @('Day', 'Rain in mm', 'Highest °C', 'Lowest °C', 'Sea °C', 'Sun h'))
for ($d = 1; $d -le 30; $d++) { $rows += , @([DateTime]::new(2026, 6, $d), ((Roll $dice 1 3) -eq 1 ? (Roll $dice 1 380) / 10 : 0), ((Roll $dice 90 240) / 10), ((Roll $dice -25 88) / 10), (9 + $d * 0.12), ((Roll $dice 0 170) / 10)) }
Put $numbers 'G3' $rows
Style $numbers.Range('G4:G33') @{ format = 'ddd d mmm'; across = 'Left' }
Style $numbers.Range('H4:L33') @{ format = '0.0;[Blue]-0.0;"·"' }

$rows = @(, @('Session', 'Tonnes', 'Opened', 'Highest', 'Lowest', 'Closed')); $price = 212.0
for ($d = 0; $d -lt 24; $d++) {
    $date = [DateTime]::new(2026, 5, 4).AddDays($d + 2 * [Math]::Floor($d / 5))
    $open = $price + (Roll $dice -30 30) / 10; $price = $open + (Roll $dice -90 95) / 10
    $rows += , @($date, (Roll $dice 40 900), $open, ([Math]::Max($open, $price) + (Roll $dice 0 40) / 10), ([Math]::Min($open, $price) - (Roll $dice 0 40) / 10), $price)
}
Put $numbers 'A36' $rows
Style $numbers.Range('A37:A60') @{ format = 'yyyy-mm-dd'; across = 'Left' }
Style $numbers.Range('B37:B60') @{ format = '#,##0' }
Style $numbers.Range('C37:F60') @{ format = '0.00' }

Put $numbers 'I36' @(@('Landed', 'Tonnes', 'Last year', 'Ten years ago', 'Colour'), @('Herring', 4120, 3900, 7100, ''), @('Cod', 2210, 2600, 3900, ''), @('Haddock', 1240, 990, 1500, ''), @('Prawns', 610, 540, 120, ''), @('Halibut', 88, 102, 260, ''),
    @('Crab', 61, 44, 30, ''), @('Wolffish', 24, 31, 80, ''), @('Squid', 9, 0, 0, ''), @('Sea cucumber (trial)', 0, 0, 0, ''), @('Thrown back', -35, 0, 0, ''))
Style $numbers.Range('J37:L46') @{ format = '#,##0" t"' }
for ($i = 0; $i -lt 8; $i++) { $numbers.Range("M$(37 + $i)").Interior.Color = $palette[$i] }

Put $numbers 'I50' @(@('Ship', 'Length m', 'Draught m', 'Balance k€', 'Flag'), @('Aurora Skarv', 88, 4.1, 310, 'NO'), @('Marit', 34, 2.2, 45, 'NO'), @('Boreas', 142, 7.8, -260, 'DK'), @('Little Tern', 12, 1.1, -18, 'NO'), @('Hanne K.', 61, 3.7, 120, 'SE'), @('Leviathan', 299, 12.4, 980, 'PA'), @('Rust Bucket II', 77, 5.9, 0, '?'))
$rows = @(, @('Hour', 'Tide', 'Current', 'Model', 'Buoy 7'))
for ($h = 0; $h -le 24; $h += 1) { $rows += , @($h, "=ROUND(1.9*SIN((A$(64 + $h)-2.3)*PI()/6.21),2)", "=ROUND(1.2*COS((A$(64 + $h)-1.1)*PI()/6.21),2)", "=ROUND(1.9*SIN((A$(64 + $h)-2.0)*PI()/6.21)+0.2,2)", ($h % 5 -eq 3 ? '' : (Roll $dice -20 22) / 10)) }
Put $numbers 'A63' $rows
foreach ($a in 'A3:E3', 'G3:L3', 'A36:F36', 'I36:M36', 'I50:M50', 'A63:E63') { Style $numbers.Range($a) @{ bold = $true; fill = $navy; color = $white; wrap = $true; down = 'Center' } }
Widths $numbers A 12, 9, 9, 9, 9, 9, 11, 9, 14, 9, 9, 10, 8
Page $numbers @{ paper = 'A4'; margins = 1.2, 1.8, 1.2, 1.5, 0.7, 0.7; fit = 1, 0; rows = '$1:$1'; CenterFooter = '&"Tahoma"&8Numbers, page &P'; gridlines = $true }

$n = '=Numbers!'
function Front($sheet, [string] $title, [string] $sub) {
    [void] $sheet.Activate(); $book.Application.ActiveWindow.DisplayGridlines = $false
    Style $sheet.Cells @{ font = 'Tahoma'; size = 10 }
    Widths $sheet A (@(1.5) + @(10.5) * 12)
    Put $sheet 'B1' @(@($title), @($sub))
    Style $sheet.Range('B1:M1') @{ merge = $true; size = 24; bold = $true; color = $white; fill = $navy; height = 36; down = 'Center'; indent = 1 }
    Style $sheet.Range('B2:M2') @{ merge = $true; color = $navy; fill = $foam; across = 'Right'; italic = $true }
}

# --- Weather -------------------------------------------------------------------------------------------------------
Front $weather 'Harbour bulletin: weather' 'Port of Skarvhaven, June 2026'
$kinds = @(@(-4151, 'B4:E19', 'Morning, outline'), @(81, 'F4:I19', 'Noon and night, points'), @(82, 'J4:M19', 'Gusts, filled'))
$c = New-Chart $weather 'B4:E19' -4151 'Rose 1'
[void] (Add-Series $c "$n`$B`$3" "$n`$B`$4:`$B`$19" "$n`$A`$4:`$A`$19" @{ line = $navy; weight = 2.5 })
Let $c @('HasLegend', $false, 'Axes(2).MajorUnit', 5, 'Axes(2).TickLabels.NumberFormat', '0" m/s"', 'Axes(2).HasMajorGridlines', $true, 'Axes(2).Format.Line.ForeColor.RGB', $mist)
Title $c 'Wind in the morning'
$c = New-Chart $weather 'F4:I19' 81 'Rose 2'
[void] (Add-Series $c "$n`$C`$3" "$n`$C`$4:`$C`$19" "$n`$A`$4:`$A`$19" @{ line = $sun })
$s = Add-Series $c "$n`$D`$3" "$n`$D`$4:`$D`$19" "$n`$A`$4:`$A`$19" @{ line = $sky }
Let $s @('MarkerStyle', 3, 'MarkerSize', 8, 'HasDataLabels', $true, 'DataLabels.Font.Size', 6)
Let $c @('HasLegend', $true, 'Legend.Position', -4107, 'DisplayBlanksAs', 1, 'Axes(2).MaximumScale', 20)
Title $c 'Noon and night'
$c = New-Chart $weather 'J4:M19' 82 'Rose 3'
[void] (Add-Series $c "$n`$E`$3" "$n`$E`$4:`$E`$19" "$n`$A`$4:`$A`$19" @{ color = $coral })
$s = Add-Series $c "$n`$C`$3" "$n`$C`$4:`$C`$19" "$n`$A`$4:`$A`$19" @{ color = $navy }
$s.Format.Fill.Transparency = 0.45
Let $c @('HasLegend', $true, 'Legend.Position', -4160, 'Axes(2).MinimumScale', 0, 'ChartGroups(1).HasRadarAxisLabels', $true)
Title $c 'Gusts over the noon wind'

# Rain hangs from the top, temperatures below it, two value axes, and the month begins in the middle of a week.
$c = New-Chart $weather 'B21:M39' 51 'Month'
$s = Add-Series $c "$n`$H`$3" "$n`$H`$4:`$H`$33" "$n`$G`$4:`$G`$33" @{ second = $false; color = $sky }
$s = Add-Series $c "$n`$I`$3" "$n`$I`$4:`$I`$33" "$n`$G`$4:`$G`$33" @{ kind = 4; second = $true; line = $coral }
$s = Add-Series $c "$n`$J`$3" "$n`$J`$4:`$J`$33" "$n`$G`$4:`$G`$33" @{ kind = 4; second = $true; line = $navy }
$s = Add-Series $c "$n`$K`$3" "$n`$K`$4:`$K`$33" "$n`$G`$4:`$G`$33" @{ kind = 4; second = $true; line = $weed }
Let $s @('Smooth', $true, 'Format.Line.DashStyle', 10)
Let $c @('Axes(2).ReversePlotOrder', $true, 'Axes(2).MaximumScale', 90, 'Axes(2).TickLabels.NumberFormat', '0 "mm"', 'Axes(1).TickLabelPosition', -4127, 'Axes(1).TickLabels.NumberFormat', 'd.', 'Axes(1).MajorUnit', 2, 'Axes(1).HasMajorGridlines', $true,
    'Axes(2).HasMajorGridlines', $false, 'Axes(2,2).HasMajorGridlines', $true, 'Axes(2,2).MinimumScale', -5, 'Axes(2,2).MaximumScale', 30, 'Axes(2,2).TickLabels.NumberFormat', '+0°;[Blue]-0°;0°', 'ChartGroups(1).GapWidth', 20,
    'HasLegend', $true, 'Legend.Position', -4107)
$g = 0; foreach ($i in 1..2) { if ((At $c "ChartGroups($i)").AxisGroup -eq 2) { $g = $i } }
Let $c @("ChartGroups($g).HasHiLoLines", $true)
Title $c "Rain from above, warmth from below: June 2026"

# Rings: four of them, a hole, turned, one slice cut out; and one with a single slice only.
$c = New-Chart $weather 'B41:G58' -4120 'Rings'
foreach ($column in 'J', 'K', 'L') { [void] (Add-Series $c "$n`$$column`$36" "$n`$$column`$37:`$$column`$44" "$n`$I`$37:`$I`$44") }
Let $c @('ChartGroups(1).DoughnutHoleSize', 25, 'ChartGroups(1).FirstSliceAngle', 210, 'HasLegend', $true, 'Legend.Position', -4131, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowPercentage', $true, 'SeriesCollection(1).DataLabels.ShowValue', $false,
    'SeriesCollection(3).HasDataLabels', $true, 'SeriesCollection(3).DataLabels.Font.Color', $white, 'SeriesCollection(3).DataLabels.NumberFormat', '#,##0', 'SeriesCollection(3).Points(2).Explosion', 25)
Title $c 'Landed: this year inside, ten years ago outside'
$c = New-Chart $weather 'H41:M58' 80 'Day and night'
[void] (Add-Series $c 'Light' '={19.5,3,1.5}' '={"Day","Twilight","Night"}')
Let $c @('ChartGroups(1).DoughnutHoleSize', 75, 'HasLegend', $false, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowCategoryName', $true, 'SeriesCollection(1).DataLabels.ShowLegendKey', $true, 'SeriesCollection(1).DataLabels.Separator', ' = ', 'SeriesCollection(1).DataLabels.NumberFormat', '0.0 "h"',
    'SeriesCollection(1).Points(1).Format.Fill.ForeColor.RGB', $sun, 'SeriesCollection(1).Points(3).Format.Fill.ForeColor.RGB', $navy, 'SeriesCollection(1).Explosion', 12)
Title $c 'Light on Midsummer Day'
Page $weather @{ margins = 1.2, 1.4, 1.2, 1.4, 0.6, 0.6; area = 'A1:N59'; fit = 1, 1; centered = $true; RightFooter = '&P' }

# --- Market --------------------------------------------------------------------------------------------------------
Front $market 'Harbour bulletin: market' 'Prices in EUR a tonne; herring, whole, on ice'
$spot = @{ 88 = 'B4:G18'; 89 = 'H4:M18'; 90 = 'B20:G34'; 91 = 'H20:M34' }
foreach ($kind in 88, 89, 90, 91) {
    # A chart of prices only comes to be from a range that has the right columns.
    $source = @{ 88 = 'A36:A60,D36:F60'; 89 = 'A36:A60,C36:F60'; 90 = 'A36:B60,D36:F60'; 91 = 'A36:F60' }[$kind]
    $place = $market.Range($spot[$kind])
    [void] $market.Activate(); [void] $market.Range('XFD1').Select()
    $c = $market.Shapes.AddChart2(-1, 65, $place.Left, $place.Top, $place.Width, $place.Height).Chart
    [void] $c.SetSourceData($numbers.Range($source), 2)
    $c.ChartType = $kind
    Title $c @{ 88 = 'Highest, lowest, closed'; 89 = 'With the opening price'; 90 = 'With what was sold'; 91 = 'Everything at once' }[$kind]
    Let $c @('HasLegend', ($kind -ne 89), 'Axes(1).TickLabels.NumberFormat', 'd mmm')
    if ($kind -in 88, 89) { Let $c @('Axes(2).TickLabels.NumberFormat', '0', 'Axes(1).CategoryType', ($kind -eq 88 ? 3 : 2)) }
    if ($kind -eq 89) { Let $c @('ChartGroups(1).UpBars.Format.Fill.ForeColor.RGB', $weed, 'ChartGroups(1).DownBars.Format.Fill.ForeColor.RGB', $coral, 'ChartGroups(1).GapWidth', 40, 'ChartGroups(1).HiLoLines.Format.Line.Weight', 1.5) }
    if ($kind -eq 91) { Let $c @('Legend.Position', -4107, 'Axes(2).MaximumScale', 3000, 'Axes(1).CategoryType', 2, 'Axes(1).TickLabelSpacing', 3) }
}
$c = New-Chart $market 'B36:G52' 68 'Pie of pie'
[void] (Add-Series $c "$n`$J`$36" "$n`$J`$37:`$J`$45" "$n`$I`$37:`$I`$45")
Let $c @('ChartGroups(1).SplitType', 2, 'ChartGroups(1).SplitValue', 200, 'ChartGroups(1).SecondPlotSize', 60, 'ChartGroups(1).GapWidth', 80, 'HasLegend', $false, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowCategoryName', $true, 'SeriesCollection(1).DataLabels.Position', 2, 'SeriesCollection(1).DataLabels.Font.Size', 8)
Title $c 'Landed this week, the small ones apart'
$c = New-Chart $market 'H36:M52' 71 'Bar of pie'
[void] (Add-Series $c "$n`$K`$36" "$n`$K`$37:`$K`$44" "$n`$I`$37:`$I`$44")
Let $c @('ChartGroups(1).SplitType', 3, 'ChartGroups(1).SplitValue', 6, 'ChartGroups(1).SecondPlotSize', 110, 'HasLegend', $true, 'Legend.Position', -4107, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowPercentage', $true, 'SeriesCollection(1).DataLabels.ShowValue', $false, 'SeriesCollection(1).DataLabels.Position', 3, 'SeriesCollection(1).DataLabels.NumberFormat', '0.00%')
Title $c 'The same last year, what is below six per cent as a bar'
$c = New-Chart $market 'B54:G70' 69 'Exploded'
[void] (Add-Series $c "$n`$L`$36" "$n`$L`$37:`$L`$46" "$n`$I`$37:`$I`$46")
Let $c @('ChartGroups(1).FirstSliceAngle', 75, 'SeriesCollection(1).Explosion', 18, 'SeriesCollection(1).Points(1).Explosion', 0, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowCategoryName', $true, 'SeriesCollection(1).DataLabels.ShowPercentage', $true, 'SeriesCollection(1).DataLabels.Separator', "`n", 'SeriesCollection(1).DataLabels.Position', 5,
    'SeriesCollection(1).HasLeaderLines', $true, 'SeriesCollection(1).DataLabels.Font.Size', 7, 'HasLegend', $false)
Title $c 'Ten years ago'
$c = New-Chart $market 'H54:M70' 5 'With what is negative'
[void] (Add-Series $c "$n`$J`$36" "$n`$J`$42:`$J`$46" "$n`$I`$42:`$I`$46")
[void] (Add-Series $c 'never seen' '={1,2,3,4,5}' '')
Let $c @('HasLegend', $true, 'Legend.Position', -4152, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.Position', 3, 'ChartGroups(1).VaryByCategories', $true)
Title $c 'The rest: nought and less than nought'
Page $market @{ margins = 1.2, 1.4, 1.2, 1.4, 0.6, 0.6; area = 'A1:N71'; fit = 1, 1; centered = $true; RightFooter = '&P' }

# --- Quay ----------------------------------------------------------------------------------------------------------
Front $quay 'Harbour bulletin: quay' 'Ships in port, tides, and what the buoys said'
$c = New-Chart $quay 'B4:G22' 15 'Fleet'
$s = Add-Series $c 'Balance' "$n`$K`$51:`$K`$57" "$n`$J`$51:`$J`$57" @{ size = "$n`$L`$51:`$L`$57"; color = $sky }
Let $s @('InvertIfNegative', $true, 'InvertColor', $coral, 'Format.Fill.Transparency', 0.35)
Let $c @('ChartGroups(1).ShowNegativeBubbles', $true, 'ChartGroups(1).BubbleScale', 60, 'ChartGroups(1).SizeRepresents', 1, 'HasLegend', $false, 'Axes(2).ReversePlotOrder', $true, 'Axes(2).HasTitle', $true, 'Axes(2).AxisTitle.Text', 'Draught, m', 'Axes(1).HasTitle', $true, 'Axes(1).AxisTitle.Text', 'Length, m')
$s.HasDataLabels = $true
$labels = At $s 'DataLabels'
[void] $labels.Format.TextFrame2.TextRange.InsertChartField(7, "$n`$I`$51:`$I`$57", 0)
Let $labels @('ShowRange', $true, 'ShowValue', $false, 'Position', -4152, 'Font.Size', 8)
Title $c 'Fleet: size is the balance, red is owed'
$c = New-Chart $quay 'H4:M22' 87 'Balls'
$s = Add-Series $c 'Width stands for it' "$n`$K`$51:`$K`$57" "$n`$J`$51:`$J`$57" @{ size = "$n`$L`$51:`$L`$57" }
Let $c @('ChartGroups(1).ShowNegativeBubbles', $false, 'ChartGroups(1).SizeRepresents', 2, 'ChartGroups(1).VaryByCategories', $true, 'HasLegend', $true, 'Legend.Position', -4107, 'Axes(1).MinimumScale', 0, 'Axes(1).MaximumScale', 250)
Title $c 'Without the debtors, as balls'

$c = New-Chart $quay 'B24:M42' 72 'Tide'
$t = 'A$64:$A$88'
$s = Add-Series $c "$n`$B`$63" "$n`$B`$64:`$B`$88" "$n`$$t" @{ kind = 73; line = $navy; weight = 2.25 }
$s = Add-Series $c "$n`$C`$63" "$n`$C`$64:`$C`$88" "$n`$$t" @{ kind = 72; line = $sky; weight = 1 }
$s = Add-Series $c "$n`$D`$63" "$n`$D`$64:`$D`$88" "$n`$$t" @{ kind = 75; line = $sun; weight = 1.5 }
$s = Add-Series $c "$n`$E`$63" "$n`$E`$64:`$E`$88" "$n`$$t" @{ kind = -4169 }
Let $s @('MarkerStyle', 4, 'MarkerSize', 10, 'MarkerForegroundColor', $coral)
[void] $s.ErrorBar(1, 1, 1, 0.4); [void] $s.ErrorBar(-4168, 1, 1, 0.5)
$t2 = [RealWorkbooks.Com]::Call((At $c 'SeriesCollection(4).Trendlines'), 'Add', 3, 4, $null, 2, 1, $null, $true, $true, 'Curve through buoy 7')
$t2 = [RealWorkbooks.Com]::Call((At $c 'SeriesCollection(2).Trendlines'), 'Add', -4132, $null, $null, $null, $null, 0, $true, $false, $null)
Let $c @('DisplayBlanksAs', 1, 'Axes(1).MinimumScale', -2, 'Axes(1).MaximumScale', 27, 'Axes(1).MajorUnit', 3, 'Axes(1).TickLabels.NumberFormat', '00":00"', 'Axes(1).TickLabelPosition', -4134, 'Axes(1).CrossesAt', 12, 'Axes(2).TickLabels.NumberFormat', '+0.0;-0.0;0', 'Axes(1).HasMinorGridlines', $true, 'Axes(1).MinorUnit', 1,
    'HasLegend', $true, 'Legend.Position', -4107)
Title $c 'Tide, current, model, and buoy 7 with its gaps'

# Every mark a point can have, in nine sizes, and one of them invisible.
$c = New-Chart $quay 'B44:M58' -4169 'Marks'
$marks = @(@(2, 'diamond'), @(1, 'square'), @(3, 'triangle'), @(-4168, 'cross'), @(5, 'star'), @(-4118, 'dot'), @(-4115, 'dash'), @(8, 'circle'), @(9, 'plus'), @(-4142, 'none'))
for ($i = 0; $i -lt $marks.Count; $i++) {
    $s = Add-Series $c $marks[$i][1] ('={' + ((1..9 | ForEach-Object { 10 - $i }) -join ',') + '}') '={1,2,3,4,5,6,7,8,9}'
    Let $s @('MarkerStyle', $marks[$i][0], 'MarkerSize', 7, 'MarkerForegroundColor', $navy, 'MarkerBackgroundColor', $palette[$i % 8])
    if ($marks[$i][1] -eq 'none') { Let $s @('MarkerStyle', -4142); continue }
    foreach ($p in 1, 5, 9) { Let $s @("Points($p).MarkerSize", @{ 1 = 2; 5 = 13; 9 = 26 }[$p]) }
}
Let $c @('HasLegend', $true, 'Legend.Position', -4152, 'Axes(2).MinimumScale', 0, 'Axes(2).MaximumScale', 11, 'Axes(2).TickLabelPosition', -4142, 'Axes(1).MinimumScale', 0, 'Axes(1).MaximumScale', 10, 'Axes(2).MajorUnit', 1)
Title $c 'Marks on the chart of the fairway, from 2 to 26 points'
Page $quay @{ margins = 1.2, 1.4, 1.2, 1.4, 0.6, 0.6; area = 'A1:N59'; fit = 1, 1; centered = $true; RightFooter = '&P' }
