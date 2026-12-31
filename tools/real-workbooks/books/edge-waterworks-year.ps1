# The annual report of a waterworks: ordinary charts at their edges, on pages that are scaled, broken and repeated.
param($book, $pictures)
. (Join-Path $PSScriptRoot '..' 'lib' 'charts.ps1')

$dice = @{ state = 1926 }
$ink = Rgb 21 58 82; $blue = Rgb 31 119 180; $sea = Rgb 82 172 190; $sand = Rgb 224 178 92; $rust = Rgb 192 74 44; $grey = Rgb 120 132 140; $moss = Rgb 96 140 74
$report = $book.Worksheets.Item(1)
$report.Name = 'Report'
$figures = New-Sheet $book "Year's figures"
$levels = New-Sheet $book 'Levels'

# --- The figures the charts read -----------------------------------------------------------------------------------
Style $figures.Cells @{ font = 'Calibri'; size = 10 }
Put $figures 'A1' @(@('Osterbeck Waterworks: figures of 2026'), @('Volumes in m³, amounts in EUR; a dash is a meter that was not read'))
Style $figures.Range('A1') @{ size = 16; bold = $true; color = $ink }
$rows = @(, @('Month', 'Homes', 'Industry', 'Farms', 'Losses', 'Revenue', 'Energy', 'Result', 'Plan', 'Bursts', 'Remark'))
$remarks = '', '', 'Main at Kiln Lane renewed', '', '', 'Drought begins', 'Sprinkling forbidden', 'Emergency supply for the farms, paid in September', '', '', '', 'Meters read'
for ($m = 1; $m -le 12; $m++) {
    $r = 4 + $m
    $rows += , @([DateTime]::new(2026, $m, 1), (410000 + (Roll $dice -30000 60000)), (180000 + (Roll $dice -40000 25000)), ($m -in 5..9 ? 60000 + (Roll $dice 0 70000) : (Roll $dice 0 4000)),
        ((62 + (Roll $dice 0 70)) / 1000), "=ROUND((B$r*1.82+C$r*1.31+D$r*0.64)*(1-E$r),2)", (Roll $dice 310000 420000), "=F$r-G$r-H`$19", 540000, (Roll $dice 0 9), $remarks[$m - 1])
}
$rows += , @('Year', '=SUM(B5:B16)', '=SUM(C5:C16)', '=SUM(D5:D16)', '=AVERAGE(E5:E16)', '=SUM(F5:F16)', '=SUM(G5:G16)', '=SUM(H5:H16)', '=SUM(I5:I16)', '=SUM(J5:J16)', '')
$rows += , @('')
$rows += , @('Fixed cost of a month', '', '', '', '', '', '', 610000)
Put $figures 'A4' $rows
Style $figures.Range('A5:A16') @{ format = 'mmm yy'; across = 'Left' }
Style $figures.Range('B5:D17') @{ format = '#,##0;-#,##0;"–"' }
Style $figures.Range('E5:E17') @{ format = '0.0 %' }
Style $figures.Range('F5:I19') @{ format = '#,##0;[Red]-#,##0' }
Style $figures.Range('A4:K4') @{ bold = $true; fill = $ink; color = (Rgb 255 255 255) }
Style $figures.Range('B4:J4') @{ across = 'Right' }
Style $figures.Range('A17:K17') @{ bold = $true }
Border $figures.Range('A17:K17') 'Top', 'Bottom' 'Medium' $ink
$figures.Range('K5:K16').Font.Italic = $true
Rule $figures 'A5:K16' '=$H5<0' @{ fill = (Rgb 252 228 214) }

Put $figures 'A22' @(
    @('Region', 'Plant', 'Capacity', 'Output', 'Age', 'Note for the chart'),
    @('North', 'Hollow Spring', 12400, 11980, 61, 'full since May'), @('', 'Kiln Lane', 8100, 5230, 12, 'new filter'), @('', 'Upper Lock', 2600, 0, 88, 'closed'),
    @('East', 'Saltmarsh desalination and brine recovery works', 21000, 9450, 3, "ramping up:`n45 %"), @('', 'Dyke Road', 6400, 6890, 47, 'above licence!'),
    @('South', 'Abbey Mill', 5200, 3100, 119, ''), @('', 'Quarry', 900, 640, 30, 'wells only'), @('', 'Tern Island', 150, 90, 9, 'by boat'))
Style $figures.Range('A22:F22') @{ bold = $true; fill = $sea }
Style $figures.Range('C23:D30') @{ format = '#,##0' }
foreach ($a in 'A23:A25', 'A26:A27', 'A28:A30') { Style $figures.Range($a) @{ down = 'Top' }; Border $figures.Range($a).Resize($figures.Range($a).Rows.Count, 6) 'Top' 'Thin' $grey }
Style $figures.Range('F23:F30') @{ wrap = $true }

Put $figures 'A33' @(
    @('Flow in l/s', 'Head loss, cast iron', 'Head loss, plastic', '± measured', 'Turbidity', 'Germs'),
    @(1, 0.021, 0.009, 0.004, 0.12, 0), @(2, 0.078, 0.031, 0.011, 0.31, 3), @(5, 0.44, 0.17, 0.06, 0.09, 1), @(10, 1.71, 0.62, 0.21, 4.7, 1200),
    @(20, 6.6, 2.3, 0.9, 0.55, 14), @(50, 39.8, 13.4, 4.1, 0.02, '#N/A'), @(100, 158, 51, 19, 17.5, 88000), @(200, 611, 199, 70, 1.0, 45))
$figures.Range('F39').Formula = '=NA()'
Style $figures.Range('A33:F33') @{ bold = $true; wrap = $true; fill = $sea }

Put $figures 'A44' @(
    @('Pressure at the tower', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'),
    @('Highest', 6.1, 6.0, 6.3, '', 5.9, 6.4, 6.2), @('Lowest', 4.2, 3.9, 4.4, '', 0, 4.8, 4.6), @('Morning', 5.0, 5.4, 4.9, '', 5.7, 5.2, 5.0), @('Evening', 5.6, 4.6, 5.8, '', 2.1, 6.0, 4.7))
Style $figures.Range('A44:H44') @{ bold = $true; fill = $sea }
Style $figures.Range('B45:H48') @{ format = '0.0' }

Put $figures 'A51' @(@('Age', 'Women', 'Men'), @('0–9', 4120, -4310), @('10–19', 4480, -4690), @('20–29', 5210, -5120), @('30–39', 6340, -6010), @('40–49', 6120, -6230),
    @('50–59', 7010, -6880), @('60–69', 5480, -5010), @('70–79', 3920, -3110), @('80–89', 2210, -1240), @('90 and over', 610, -180))
Style $figures.Range('A51:C51') @{ bold = $true; fill = $sea }
Style $figures.Range('B52:C61') @{ format = '#,##0;#,##0' }
Widths $figures A 22, 13, 11, 10, 9, 13, 12, 13, 11, 8, 26
$figures.Range('B23:B30').WrapText = $true
Page $figures @{ landscape = $true; margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; fit = 1, 0; rows = '$1:$2'; gridlines = $true; LeftHeader = '&"Georgia,Bold"&A'; RightFooter = 'Page &P of &N' }

# Daily levels: some days were never written down, the second quarter is folded away.
Style $levels.Cells @{ font = 'Calibri'; size = 9 }
$rows = @(, @('Day', 'Level in m', 'Inflow', 'Note')); $day = [DateTime]::new(2026, 1, 1); $level = 41.0
while ($day.Year -eq 2026) {
    $summer = $day.Month -in 6..9
    $level += ($summer ? -0.045 : 0.03) + (Roll $dice -12 12) / 100
    $note = $day.Day -eq 1 ? 'Gauge cleaned' : ''
    $rows += , @($day, $(if ($day.DayOfYear -in 118..131) { '' } else { [Math]::Round($level, 2) }), (Roll $dice 0 ($summer ? 20 : 160)), $note)
    $day = $day.AddDays((Roll $dice 1 100) -gt 92 ? 9 : 2)
}
Put $levels 'A3' $rows
$last = 2 + $rows.Count
Put $levels 'A1' @(, @('Level of the Hollow Spring reservoir, every second day'))
Style $levels.Range('A1') @{ size = 14; bold = $true; color = $ink }
Style $levels.Range("A4:A$last") @{ format = 'd mmm yyyy'; across = 'Left' }
Style $levels.Range("B4:B$last") @{ format = '0.00' }
[void] (Table $levels "A3:D$last" 'Levels' 'TableStyleMedium6')
$april = 4 + @($rows | Select-Object -Skip 1 | Where-Object { $_[0].Month -lt 4 }).Count
$july = 4 + @($rows | Select-Object -Skip 1 | Where-Object { $_[0].Month -lt 7 }).Count
[void] $levels.Rows.Item("$($april):$($july - 1)").Group()
$levels.Rows.Item("$($april):$($july - 1)").Hidden = $true
Widths $levels A 13, 12, 9, 22, 3, 11, 11, 11, 11, 11
Page $levels @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; fit = 1, 0; rows = '$3:$3'; CenterHeader = '&8&A' }

foreach ($hide in $true, $false) {
    $top = $hide ? 3 : 21
    $c = New-Chart $levels "F$($top):J$($top + 16)" 1 ($hide ? 'Seen days only' : 'All days')
    [void] (Add-Series $c "=Levels!`$B`$3" "=Levels!`$B`$4:`$B`$$last" "=Levels!`$A`$4:`$A`$$last" @{ color = $sea })
    [void] (Add-Series $c "=Levels!`$C`$3" "=Levels!`$C`$4:`$C`$$last" "=Levels!`$A`$4:`$A`$$last" @{ kind = 51; second = $true; color = $ink })
    Let $c @('PlotVisibleOnly', $hide, 'DisplayBlanksAs', ($hide ? 1 : 2), 'HasLegend', $true, 'Legend.Position', -4160,
        'Axes(1).CategoryType', 3, 'Axes(1).BaseUnit', 0, 'Axes(1).MajorUnit', 2, 'Axes(1).MajorUnitScale', 1, 'Axes(1).TickLabels.NumberFormat', 'mmm',
        'Axes(2).MinimumScale', 34, 'Axes(2).TickLabels.NumberFormat', '0 "m"', 'Axes(2,2).MaximumScale', 600, 'Axes(2,2).ReversePlotOrder', $true)
    Title $c ($hide ? 'Without the folded quarter' : 'With it, a missing reading as nought')
}

# --- The report ----------------------------------------------------------------------------------------------------
[void] $report.Activate()
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $report.Cells @{ font = 'Cambria'; size = 11 }
Widths $report A (@(2) + @(9.3) * 12 + @(2))
Put $report 'B1' @(@('Osterbeck Waterworks', '', '', '', '', '', '', '', '', '', '', '2026'), @('Annual report to the council and to the 58,000 people who drink from it'))
Style $report.Range('B1') @{ size = 20; bold = $true; color = $ink }
$report.Range('L1').Value2 = 2026; $report.Range('M1').Value2 = ''
Style $report.Range('L1:M1') @{ merge = $true; size = 26; bold = $true; color = $sand; across = 'Right' }
Style $report.Range('B2') @{ italic = $true; color = $grey }
Border $report.Range('B2:M2') 'Bottom' 'Thick' $ink
function Words([int] $row, [int] $rows, [string] $head, [string] $text) {
    $report.Range("B$row").Value2 = $head
    Style $report.Range("B$row") @{ size = 14; bold = $true; color = $rust }
    $box = $report.Range("B$($row + 1):M$($row + $rows)")
    Style $box @{ merge = $true; wrap = $true; across = 'Justify'; down = 'Top' }
    $box.Cells.Item(1, 1).Value2 = $text
}
$f = "='Year''s figures'!"

Words 4 4 '1  A dry summer, and what it cost' 'The council asked for one page of words and as many of figures as it takes. The summer was the driest since the gauge at Hollow Spring was set in 1926. Homes used less from July on, farms more than ever, and the works bought water from the neighbours for the first time. The year closes with a loss that the plan did not foresee; three months alone make up for most of it.'
$note = $report.Range('B5').Characters(42, 24).Font
$note.Bold = $true; $note.Color = $rust

# 1: columns and a line, with second axes in both directions, the title from a cell
$c = New-Chart $report 'B10:M27' 51 'Supply and losses'
foreach ($one in @(@('B', $blue), @('C', $sea), @('D', $sand))) { [void] (Add-Series $c "$f`$$($one[0])`$4" "$f`$$($one[0])`$5:`$$($one[0])`$16" "$f`$A`$5:`$A`$16" @{ color = $one[1] }) }
$s = Add-Series $c "$f`$E`$4" "$f`$E`$5:`$E`$16" "$f`$A`$5:`$A`$16" @{ kind = 65; second = $true; line = $rust; weight = 2.5 }
[void] (Add-Series $c 'Limit of the association' '={0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1}' '' @{ kind = 4; second = $true; line = $grey; weight = 1 })
Title $c "$f`$A`$1"
[void] $c.GetType().InvokeMember('HasAxis', 'SetProperty', $null, $c, @(1, 2, $true))
Let $c @('SeriesCollection(4).MarkerStyle', 2, 'SeriesCollection(4).MarkerSize', 9, 'SeriesCollection(4).MarkerBackgroundColor', (Rgb 255 255 255), 'SeriesCollection(5).Format.Line.DashStyle', 4,
    'ChartGroups(1).GapWidth', 60, 'ChartGroups(1).Overlap', -10, 'HasLegend', $true, 'Legend.Position', -4107,
    'Axes(1).TickLabels.NumberFormat', 'mmm', 'Axes(1).TickLabels.Orientation', 45,
    'Axes(2).DisplayUnit', -2, 'Axes(2).HasDisplayUnitLabel', $true, 'Axes(2).DisplayUnitLabel.Text', 'thousand m³', 'Axes(2).HasMinorGridlines', $true, 'Axes(2).MinorUnit', 50000,
    'Axes(2,2).TickLabels.NumberFormat', '0 %', 'Axes(2,2).HasTitle', $true, 'Axes(2,2).AxisTitle.Text', 'lost on the way', 'Axes(2,2).AxisTitle.Orientation', -4171,
    'Axes(1,2).TickLabelPosition', -4127, 'Axes(1,2).TickLabels.NumberFormat', 'mmmmm', 'Axes(1,2).MajorTickMark', 4)

Words 29 3 '2  The result, month by month' 'Below nought a column turns red. The data table under the chart carries the same figures as the sheet behind it, down to the cent that nobody needs.'
# 2: negative columns in another colour, a stepped plan, a data table
$c = New-Chart $report 'B33:M50' 51 'Result'
$s = Add-Series $c "$f`$H`$4" "$f`$H`$5:`$H`$16" "$f`$A`$5:`$A`$16" @{ color = $moss }
Let $s @('InvertIfNegative', $true, 'InvertColor', $rust)
$s = Add-Series $c "$f`$I`$4" "$f`$I`$5:`$I`$16" "$f`$A`$5:`$A`$16" @{ kind = 4; line = $ink }
[void] ([RealWorkbooks.Com]::Call((At $c 'SeriesCollection(1).Trendlines'), 'Add', 6, $null, 3, $null, $null, $null, $false, $false, 'Mean of three months'))
Let $c @('HasTitle', $false, 'HasDataTable', $true, 'DataTable.ShowLegendKey', $true, 'DataTable.HasBorderVertical', $false, 'DataTable.Font.Size', 7, 'HasLegend', $false,
    'Axes(2).TickLabels.NumberFormat', '#,##0,"k";[Red]-#,##0,"k";"±0"', 'Axes(2).MajorTickMark', 4, 'Axes(1).TickLabels.NumberFormat', 'mmm', 'ChartGroups(1).GapWidth', 0)

Words 52 3 '3  Plants' 'Capacity and output of the eight plants. One is closed, one runs above its licence, and the longest name in the house belongs to the youngest plant.'
# 3: stacked by region, categories in two levels, labels out of cells, single points on their own
$c = New-Chart $report 'B56:M75' 51 'Plants'
$s = Add-Series $c "$f`$C`$22" "$f`$C`$23:`$C`$30" "$f`$A`$23:`$B`$30" @{ color = (Rgb 205 220 228) }
$s = Add-Series $c "$f`$D`$22" "$f`$D`$23:`$D`$30" "$f`$A`$23:`$B`$30" @{ color = $blue }
Let $c @('ChartGroups(1).Overlap', 100, 'ChartGroups(1).GapWidth', 45)
$s.HasDataLabels = $true
$labels = At $s 'DataLabels'
[void] $labels.Format.TextFrame2.TextRange.InsertChartField(7, "$f`$F`$23:`$F`$30", 0)
Let $labels @('ShowRange', $true, 'ShowValue', $true, 'ShowCategoryName', $false, 'Separator', "`n", 'Position', 2, 'Font.Size', 8, 'NumberFormat', '#,##0" m³"')
Let $s @('HasLeaderLines', $true, 'Points(5).Format.Fill.ForeColor.RGB', $rust, 'Points(5).DataLabel.Font.Bold', $true, 'Points(5).DataLabel.Font.Color', $rust, 'Points(4).DataLabel.Position', 3,
    'Points(6).HasDataLabel', $false, 'Points(1).Format.Line.ForeColor.RGB', 0, 'Points(1).Format.Line.Weight', 2.25)
$one = At $s 'Points(7).DataLabel'; $one.Top = $one.Top - 60; $one.Left = $one.Left + 20
Let $c @('HasLegend', $true, 'Legend.Position', -4152, 'Axes(2).HasTitle', $true, 'Axes(2).AxisTitle.Text', 'm³ a day', 'Axes(2).AxisTitle.Characters(2,1).Font.Superscript', $true)
Title $c 'Capacity and output, 31 December'
$t = At $c 'ChartTitle.Characters(14,6)'; Let $t @('Font.Color', $blue, 'Font.Underline', 2, 'Font.Size', 20)

Words 77 3 '4  What the laboratory measured' 'Both axes of the first chart are logarithmic, the second one stands on its head: the clearer the water, the higher the point. A germ count of nought cannot be drawn on such an axis; Excel says nothing about it.'
# 4: logarithmic scatter with power trends, formula and R squared, error bars out of cells
$c = New-Chart $report 'B81:G100' -4169 'Head loss'
$s = Add-Series $c "$f`$B`$33" "$f`$B`$34:`$B`$41" "$f`$A`$34:`$A`$41"
Let $s @('MarkerStyle', 8, 'MarkerSize', 7, 'MarkerBackgroundColor', $rust, 'MarkerForegroundColor', $rust)
$t = [RealWorkbooks.Com]::Call((At $s 'Trendlines'), 'Add', 4, $null, $null, $null, $null, $null, $true, $true, 'Law for iron')
$s = Add-Series $c "$f`$C`$33" "$f`$C`$34:`$C`$41" "$f`$A`$34:`$A`$41"
Let $s @('MarkerStyle', 1, 'MarkerSize', 6, 'MarkerBackgroundColor', $sea, 'MarkerForegroundColor', $ink)
[void] $s.ErrorBar(1, 1, -4114, "$f`$D`$34:`$D`$41", "$f`$D`$34:`$D`$41")
[void] $s.ErrorBar(-4168, 2, 2, 25)
Let $c @('Axes(1).ScaleType', -4133, 'Axes(2).ScaleType', -4133, 'Axes(1).HasMajorGridlines', $true, 'Axes(1).HasMinorGridlines', $true, 'Axes(2).HasMinorGridlines', $true, 'Axes(2).MinimumScale', 0.001, 'Axes(2).CrossesAt', 0.001,
    'Axes(2).TickLabels.NumberFormat', '0.###', 'Axes(1).HasTitle', $true, 'Axes(1).AxisTitle.Text', 'Flow in l/s', 'HasLegend', $true, 'Legend.Position', -4107)
Title $c 'Head loss on 100 m'
# 5: upside down, crossing elsewhere, one value too many for the axis, #N/A
$c = New-Chart $report 'H81:M100' 65 'Turbidity'
$s = Add-Series $c "$f`$E`$33" "$f`$E`$34:`$E`$41" "$f`$A`$34:`$A`$41" @{ line = $sea }
[void] $s.ErrorBar(1, 1, -4155, 1)
$s = Add-Series $c "$f`$F`$33" "$f`$F`$34:`$F`$41" "$f`$A`$34:`$A`$41" @{ second = $true; line = $rust }
Let $s @('Smooth', $true, 'MarkerStyle', 5)
Let $c @('Axes(2).ReversePlotOrder', $true, 'Axes(2).MaximumScale', 10, 'Axes(2).MinimumScale', -2, 'Axes(2).CrossesAt', 0, 'Axes(1).TickLabelPosition', -4134, 'Axes(1).ReversePlotOrder', $true, 'Axes(2,2).ScaleType', -4133, 'Axes(2,2).LogBase', 5,
    'Axes(2,2).TickLabels.NumberFormat', '0E+0', 'HasLegend', $true, 'Legend.Position', -4160, 'DisplayBlanksAs', 1)
Title $c "Turbidity (left) and germs"

Words 102 3 '5  Pressure, water and people' 'On Thursday nobody read the gauge at the tower, on Friday it read nought. The same week stands here three times, with the gap left open, closed with a line, and filled with nought.'
# 6-8: the same week with three ways of drawing what is missing; bars, lines, drops
$at = 0
foreach ($place in 'B106:E121', 'F106:I121', 'J106:M121') {
    $at++
    $c = New-Chart $report $place 65 "Week $at"
    foreach ($row in (47, 45, 46, 48)) { $s = Add-Series $c "$f`$A`$$row" "$f`$B`$$($row):`$H`$$row" "$f`$B`$44:`$H`$44" @{ weight = 1.25 }; Let $s @('MarkerSize', 4) }
    Let $c @('DisplayBlanksAs', (1, 3, 2)[$at - 1], 'HasLegend', $true, 'Legend.Position', -4107, 'Legend.Font.Size', 7, 'Axes(2).TickLabels.NumberFormat', '0.0', 'Axes(1).TickLabels.Font.Size', 8)
    if ($at -eq 1) { Let $c @('ChartGroups(1).HasUpDownBars', $true, 'ChartGroups(1).UpBars.Format.Fill.ForeColor.RGB', $moss, 'ChartGroups(1).DownBars.Format.Fill.ForeColor.RGB', $rust, 'ChartGroups(1).GapWidth', 80) }
    if ($at -eq 2) { Let $c @('ChartGroups(1).HasHiLoLines', $true, 'Axes(1).AxisBetweenCategories', $false) }
    if ($at -eq 3) { Let $c @('ChartGroups(1).HasDropLines', $true, 'ChartGroups(1).DropLines.Format.Line.DashStyle', 3, 'Legend.LegendEntries(2).Font.Bold', $true); [void] (At $c 'Legend.LegendEntries(1)').Delete() }
    Title $c ('Left open', 'Closed by a line', 'Counted as nought')[$at - 1]
}

# 9: a stacked area in per cent over dates with a gap, drop lines; this chart lies across the end of a page
$c = New-Chart $report 'B123:G142' 77 'Shares'
foreach ($one in @(@('B', $blue), @('C', $sea), @('D', $sand))) { [void] (Add-Series $c "$f`$$($one[0])`$4" "$f`$$($one[0])`$5:`$$($one[0])`$16" "$f`$A`$5:`$A`$16" @{ color = $one[1] }) }
Let $c @('ChartGroups(1).HasDropLines', $true, 'Axes(2).TickLabelPosition', -4127, 'Axes(1).MajorUnit', 3, 'Axes(1).MajorUnitScale', 1, 'Axes(1).TickLabels.NumberFormat', 'mmm yyyy', 'HasLegend', $true, 'Legend.Position', -4131)
Title $c 'Who drinks it'
# 10: the pyramid, two bars at one place, categories far from the axis, labels inside
$c = New-Chart $report 'H123:M142' 57 'People'
[void] (Add-Series $c "$f`$B`$51" "$f`$B`$52:`$B`$61" "$f`$A`$52:`$A`$61" @{ color = $sand })
[void] (Add-Series $c "$f`$C`$51" "$f`$C`$52:`$C`$61" "$f`$A`$52:`$A`$61" @{ color = $ink })
Let $c @('ChartGroups(1).Overlap', 100, 'ChartGroups(1).GapWidth', 8, 'Axes(1).TickLabelPosition', -4134, 'Axes(2).TickLabels.NumberFormat', '#,##0;#,##0', 'Axes(2).MajorUnit', 4000,
    'SeriesCollection(2).HasDataLabels', $true, 'SeriesCollection(2).DataLabels.Position', 4, 'SeriesCollection(2).DataLabels.Font.Color', (Rgb 255 255 255), 'SeriesCollection(2).DataLabels.Font.Size', 7,
    'HasLegend', $true, 'Legend.Position', 2, 'Legend.IncludeInLayout', $false)
Title $c 'People served, by age'

Words 144 2 '6  At the edge of a number' 'Three charts nobody likes to draw: nothing but nought, nothing at all, and the largest beside the smallest.'
# 11-13
$c = New-Chart $report 'B147:E160' 51 'Nought'
[void] (Add-Series $c 'Complaints' '={0,0,0,0}' '={"Q1","Q2","Q3","Q4"}' @{ color = $rust })
Let $c @('SeriesCollection(1).HasDataLabels', $true, 'HasLegend', $false)
Title $c 'Complaints upheld'
$c = New-Chart $report 'F147:I160' 65 'Nothing'
[void] (Add-Series $c 'Not yet counted' "$f`$B`$19:`$F`$19" '={"2027","2028","2029","2030","2031"}')
Title $c 'Next years'
$c = New-Chart $report 'J147:M160' 58 'Large and small'
[void] (Add-Series $c 'Litres' '={9.4E+15,-3.2E+15,0.000001}' '={"Lake","Lent","Drop"}' @{ color = $blue })
[void] (Add-Series $c 'Again' '={2E+15,-1E+15,4.1E+14}' '' @{ color = $sand })
Let $c @('Axes(1).ReversePlotOrder', $true, 'Axes(2).TickLabels.NumberFormat', '0.0E+00', 'ChartGroups(1).HasSeriesLines', $true, 'HasLegend', $false, 'Axes(1).TickLabelPosition', -4134, 'Axes(2).TickLabels.Orientation', 90)
Title $c 'Lake, lent, drop'

# 14: laid out by hand, rounded frame, a shadow, no fill where the grid shows through
$c = New-Chart $report 'B162:M180' 63 'By hand'
foreach ($one in @(@('F', $moss), @('G', $rust))) { [void] (Add-Series $c "$f`$$($one[0])`$4" "$f`$$($one[0])`$5:`$$($one[0])`$16" "$f`$A`$5:`$A`$16" @{ line = $one[1]; weight = 3 }) }
Title $c "Revenue on top of energy`nstacked lines, laid out by hand"
[void] $c.Parent.Activate()    # the parts of a chart can be moved only where it is the active one
Let $c @('HasLegend', $true, 'ChartArea.RoundedCorners', $true, 'ChartArea.Format.Line.ForeColor.RGB', $ink, 'ChartArea.Format.Line.Weight', 2, 'ChartArea.Format.Fill.ForeColor.RGB', (Rgb 250 246 236),
    'PlotArea.InsideLeft', 110, 'PlotArea.InsideTop', 70, 'PlotArea.InsideWidth', 260, 'PlotArea.InsideHeight', 130, 'PlotArea.Format.Fill.ForeColor.RGB', (Rgb 255 255 255), 'Legend.Left', 400, 'Legend.Top', 90,
    'ChartTitle.Left', 6, 'ChartTitle.Top', 4, 'ChartTitle.HorizontalAlignment', -4131, 'Axes(1).TickLabelSpacing', 1, 'Axes(1).TickLabels.Orientation', -4171, 'Axes(1).TickLabels.NumberFormat', 'mmmm yyyy',
    'Axes(2).TickLabels.NumberFormat', '#,##0.00 "€"', 'SeriesCollection(1).Points(7).HasDataLabel', $true, 'SeriesCollection(1).Points(7).DataLabel.ShowSeriesName', $true)

[void] $report.Range('A1').Select()
Page $report @{ margins = 1.6, 2, 1.6, 1.8, 0.8, 0.8; area = 'A1:N181'; fit = 1, 0; rows = '$1:$2'; centered = $true; LeftFooter = 'Osterbeck Waterworks'; CenterFooter = '&P / &N'; RightHeader = '&"Cambria,Italic"&9Annual report 2026' }
foreach ($row in 52, 102, 144) { [void] $report.HPageBreaks.Add($report.Range("A$row")) }
