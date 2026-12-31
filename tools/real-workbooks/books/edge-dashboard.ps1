# The control room of a tram company on one page: sparklines of all three kinds, big numbers in shapes that read cells,
# small charts, slicers and a timeline, rules with bars and signs, and behind it the table and the pivot table it lives on.
param($book, $pictures)
. (Join-Path $PSScriptRoot '..' 'lib' 'charts.ps1')

$dice = @{ state = 909 }
$ink = Rgb 28 32 44; $red = Rgb 200 40 52; $teal = Rgb 0 128 128; $amber = Rgb 240 164 32; $pale = Rgb 238 241 246; $grey = Rgb 112 120 132; $white = Rgb 255 255 255; $green = Rgb 56 142 80
$desk = $book.Worksheets.Item(1); $desk.Name = 'Control room'
$sumUp = New-Sheet $book 'Pivot'
$trips = New-Sheet $book 'Trips'

# --- The trips -----------------------------------------------------------------------------------------------------
$lines = 'Line 1', 'Line 2', 'Line 3', 'Line 7', 'Night N4'
$depots = 'Harbour', 'Hill', 'Old Works'
Style $trips.Cells @{ font = 'Segoe UI'; size = 9 }
$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('Day', 'Line', 'Depot', 'Riders', 'Late min', 'Cost', 'Fares', 'Balance'))
for ($i = 0; $i -lt 240; $i++) {
    $r = $i + 2; $line = Pick $dice (0..4)
    $rows.Add(@([DateTime]::new(2026, 1, 1).AddDays([Math]::Floor($i * 1.5)), $lines[$line], $depots[($line + (Roll $dice 0 1)) % 3], $(if ($i % 53 -eq 7) { '' } else { Roll $dice 40 (900 - 150 * $line) }), (Roll $dice -3 22), (Roll $dice 300 900), "=ROUND(D$r*1.45,2)", "=G$r-F$r"))
}
Put $trips 'A1' $rows.ToArray()
Style $trips.Range('A2:A241') @{ format = 'dd mmm yyyy'; across = 'Left' }
Style $trips.Range('F2:H241') @{ format = '#,##0.00;[Red]-#,##0.00' }
Widths $trips A 13, 11, 12, 9, 9, 11, 11, 12
$table = Table $trips 'A1:H241' 'Trips' 'TableStyleMedium2'
Page $trips @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; rows = '$1:$1'; CenterFooter = '&P of &N'; LeftHeader = '&A' }

# --- The pivot table with its chart, and what the slicers hang on ---------------------------------------------------
Style $sumUp.Cells @{ font = 'Segoe UI'; size = 10 }
Put $sumUp 'A1' @(, @('Riders by line and depot'))
Style $sumUp.Range('A1') @{ size = 16; bold = $true; color = $ink }
$cache = $book.PivotCaches().Create(1, 'Trips')
$pivot = $cache.CreatePivotTable($sumUp.Range('A4'), 'Riders')
$pivot.PivotFields('Line').Orientation = 1
$pivot.PivotFields('Depot').Orientation = 2
$field = $pivot.AddDataField($pivot.PivotFields('Riders'), 'Riders carried', -4157); $field.NumberFormat = '#,##0'
$pivot.TableStyle2 = 'PivotStyleMedium3'
$place = $sumUp.Range('A14:F32')
[void] $sumUp.Activate(); [void] $sumUp.Range('B6').Select()
$c = $sumUp.Shapes.AddChart2(-1, 52, $place.Left, $place.Top, $place.Width, $place.Height).Chart
[void] $c.SetSourceData($pivot.TableRange1)
Let $c @('HasLegend', $true, 'Legend.Position', -4152)
Title $c 'A chart that belongs to the pivot table, with its buttons'
Page $sumUp @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; CenterFooter = '&P of &N' }

# --- The control room ----------------------------------------------------------------------------------------------
[void] $desk.Activate(); $book.Application.ActiveWindow.DisplayGridlines = $false
Style $desk.Cells @{ font = 'Segoe UI'; size = 9; color = $ink }
Widths $desk A (@(1.5, 12) + @(7) * 12 + @(14, 14, 14, 9, 1.5))
Style $desk.Range('A1:S60') @{ fill = $pale }
Put $desk 'B1' @(@('Brackwater Trams: control room'), @('=COUNTA(Trips[Day])&" trips, "&TEXT(MIN(Trips[Day]),"d mmmm")&" to "&TEXT(MAX(Trips[Day]),"d mmmm yyyy")'))
Style $desk.Range('B1') @{ size = 22; bold = $true; color = $ink; height = 34 }
Style $desk.Range('B2') @{ color = $grey }

$months = 1..12 | ForEach-Object { [DateTime]::new(2026, $_, 1) }
$rows = @(, (@('Riders') + $months + @('Line', 'Columns', 'Above or below')))
for ($i = 0; $i -lt 5; $i++) {
    $r = 12 + 2 * $i
    $rows += , (@($lines[$i]) + (0..11 | ForEach-Object { $k = [char](67 + $_); $i -eq 3 -and $_ -in 4, 5 ? '' : "=SUMPRODUCT((Trips[Line]=`$B$r)*(MONTH(Trips[Day])=MONTH($k`$11))*N(+Trips[Late min]))-20" }))
    $rows += , (@('') + (0..11 | ForEach-Object { $k = [char](67 + $_); "=IF($k$r=`"`",`"`",SUMIFS(Trips[Balance],Trips[Line],`$B$r,Trips[Day],`">=`"&$k`$11,Trips[Day],`"<`"&EDATE($k`$11,1)))" }))
}
Put $desk 'B11' $rows
Style $desk.Range('B11:R11') @{ bold = $true; fill = $ink; color = $white; across = 'Center'; down = 'Center'; height = 20 }
Style $desk.Range('C11:N11') @{ format = 'mmm' }
Style $desk.Range('C12:N21') @{ format = '#,##0;[Red]-#,##0'; size = 8; across = 'Right' }
Style $desk.Range('B12:R21') @{ fill = $white; height = 15; down = 'Center' }
for ($r = 12; $r -le 20; $r += 2) {
    foreach ($k in 'B', 'O', 'P', 'Q', 'R') { Style $desk.Range("$k$($r):$k$($r + 1)") @{ merge = $true; bold = $true } }
    Border $desk.Range("B$($r + 1):R$($r + 1)") 'Bottom' 'Hair' $grey
    Style $desk.Range("C$($r + 1):N$($r + 1)") @{ italic = $true; color = $grey }
}
# Sparklines: one group along all lines with a shared scale, one with scales of their own, single ones with every mark.
$g = $desk.Range('O12,O14,O16,O18,O20').SparklineGroups.Add(1, 'C12:N12,C14:N14,C16:N16,C18:N18,C20:N20')
Let $g @('LineWeight', 1.5, 'SeriesColor.Color', $teal, 'Points.Markers.Visible', $true, 'Points.Markers.Color.Color', $grey, 'Points.Highpoint.Visible', $true, 'Points.Highpoint.Color.Color', $green, 'Points.Lowpoint.Visible', $true, 'Points.Lowpoint.Color.Color', $red, 'Points.Firstpoint.Visible', $true, 'Points.Firstpoint.Color.Color', $ink,
    'Points.Lastpoint.Visible', $true, 'Points.Lastpoint.Color.Color', $amber, 'Points.Negative.Visible', $true, 'Axes.Horizontal.Axis.Visible', $true, 'Axes.Horizontal.Axis.Color.Color', $grey, 'Axes.Vertical.MinScaleType', 1, 'Axes.Vertical.MaxScaleType', 1, 'DisplayBlanksAs', 1)
$g = $desk.Range('P12,P14,P16,P18,P20').SparklineGroups.Add(2, 'C13:N13,C15:N15,C17:N17,C19:N19,C21:N21')
Let $g @('SeriesColor.Color', $teal, 'Points.Negative.Visible', $true, 'Points.Negative.Color.Color', $red, 'Points.Highpoint.Visible', $true, 'Points.Highpoint.Color.Color', $green, 'Axes.Horizontal.Axis.Visible', $true, 'Axes.Vertical.MinScaleType', 2, 'Axes.Vertical.MaxScaleType', 2)
$g = $desk.Range('Q12,Q14,Q16,Q18,Q20').SparklineGroups.Add(3, 'C13:N13,C15:N15,C17:N17,C19:N19,C21:N21')
Let $g @('SeriesColor.Color', $green, 'Points.Negative.Visible', $true, 'Points.Negative.Color.Color', $red, 'Axes.Horizontal.Axis.Visible', $true, 'Axes.Horizontal.RightToLeftPlotOrder', $true)
$desk.Range('R11').Value2 = 'Late'
for ($r = 12; $r -le 20; $r += 2) { $desk.Range("R$r").Formula = "=IFERROR(AVERAGEIFS(Trips[Late min],Trips[Line],B$r),0)" }
Style $desk.Range('R12:R21') @{ format = '0.0'; across = 'Center' }
$icons = $desk.Range('R12:R21').FormatConditions.AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(4); $icons.ReverseOrder = $true
$bars = $desk.Range('C12:N12').FormatConditions.AddDatabar(); $bars.BarColor.Color = (Rgb 180 215 215); $bars.BarFillType = 0

# One long sparkline over merged cells, over dates with holes, with its own bounds, text above it in the same cell.
Put $desk 'B23' @(, @('Riders, trip by trip'))
Style $desk.Range('B23:R25') @{ merge = $true; fill = $white; size = 11; bold = $true; down = 'Top'; color = $grey }
$g = $desk.Range('B23').SparklineGroups.Add(1, 'Trips!D2:D241')
[void] $g.ModifyDateRange('Trips!A2:A241')
Let $g @('LineWeight', 0.75, 'SeriesColor.Color', $red, 'Points.Highpoint.Visible', $true, 'Axes.Vertical.MinScaleType', 3, 'Axes.Vertical.CustomMinScaleValue', -300, 'Axes.Vertical.MaxScaleType', 3, 'Axes.Vertical.CustomMaxScaleValue', 1000, 'DisplayBlanksAs', 3)
Style $desk.Range('23:25') @{ height = 22 }

# Big numbers: rounded shapes that read a cell, each cell with a format of its own.
Put $desk 'B55' @(, @('=SUM(Trips[Riders])', '', '', '=AVERAGE(Trips[Late min])', '', '', '=SUM(Trips[Balance])', '', '', '=COUNTIF(Trips[Late min],">15")/ROWS(Trips[Day])', '', '', '', '=INDEX(Trips[Line],MATCH(MAX(Trips[Late min]),Trips[Late min],0))'))
$cards = @(@('B55', 'Riders', '#,##0', $ink), @('E55', 'Minutes late', '+0.0;-0.0', $teal), @('H55', 'Balance', '€ #,##0;[Red]▼ € #,##0', $red), @('K55', 'Later than 15', '0.0 %', $amber), @('O55', 'Worst line', '@', $green))
$left = $desk.Range('B4').Left; $wide = ($desk.Range('S1').Left - $left - 40) / 5
for ($i = 0; $i -lt 5; $i++) {
    $desk.Range($cards[$i][0]).NumberFormat = $cards[$i][2] -eq '@' ? 'General' : $cards[$i][2]
    $s = $desk.Shapes.AddShape(5, $left + $i * ($wide + 10), $desk.Range('B4').Top, $wide, $desk.Range('B10').Top - $desk.Range('B4').Top)
    $s.Name = "Card $($i + 1)"; $s.Fill.ForeColor.RGB = $white; $s.Line.ForeColor.RGB = $cards[$i][3]; $s.Line.Weight = 2.25; $s.Adjustments.Item(1) = 0.2
    $s.DrawingObject.Formula = "='Control room'!`$$($cards[$i][0][0])`$55"
    $s.TextFrame2.TextRange.Font.Size = 22; $s.TextFrame2.TextRange.Font.Bold = -1; $s.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $cards[$i][3]
    $s.TextFrame2.VerticalAnchor = 4; $s.TextFrame2.TextRange.ParagraphFormat.Alignment = 2
    $s.Shadow.Visible = -1; $s.Shadow.OffsetX = 2; $s.Shadow.OffsetY = 2; $s.Shadow.Blur = 4; $s.Shadow.Transparency = 0.6
    $h = $desk.Shapes.AddTextbox(1, $s.Left + 8, $s.Top + 4, $wide - 16, 18); $h.TextFrame2.TextRange.Text = $cards[$i][1]; $h.Fill.Visible = 0; $h.Line.Visible = 0; $h.TextFrame2.TextRange.Font.Size = 9; $h.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $grey
}

# Small charts: one without anything but its line, a gauge out of a ring, bars in a row, a pie as small as a thumb.
$c = New-Chart $desk 'B27:G38' 4 'Bare'
$s = Add-Series $c "='Control room'!`$B`$12" "='Control room'!`$C`$12:`$N`$12" "='Control room'!`$C`$11:`$N`$11" @{ line = $teal; weight = 3 }
Let $c @('HasLegend', $false, 'HasTitle', $false, 'Axes(2).HasMajorGridlines', $false)
foreach ($i in 1, 2) { [void] $c.GetType().InvokeMember('HasAxis', 'SetProperty', $null, $c, @($i, 1, $false)) }
$c = New-Chart $desk 'H27:K38' -4120 'Gauge'
$s = Add-Series $c 'Gauge' '={42,58,100}' '={"done","open","under"}'
Let $c @('ChartGroups(1).FirstSliceAngle', 270, 'ChartGroups(1).DoughnutHoleSize', 60, 'HasLegend', $false, 'SeriesCollection(1).Points(1).Format.Fill.ForeColor.RGB', $green, 'SeriesCollection(1).Points(2).Format.Fill.ForeColor.RGB', (Rgb 215 220 226), 'SeriesCollection(1).Points(3).Format.Fill.Visible', 0, 'SeriesCollection(1).Points(3).Format.Line.Visible', 0)
Title $c 'Renewed: 42 %'
$c = New-Chart $desk 'L27:O38' 57 'Late'
$s = Add-Series $c 'Late' "='Control room'!`$R`$12:`$R`$21" "='Control room'!`$B`$12:`$B`$21" @{ color = $amber }
Let $c @('HasLegend', $false, 'Axes(1).ReversePlotOrder', $true, 'Axes(2).HasMajorGridlines', $false, 'Axes(2).TickLabelPosition', -4142, 'ChartGroups(1).GapWidth', 0, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.NumberFormat', '0.0;;')
Title $c 'Late, by line'
$c = New-Chart $desk 'P27:R38' 5 'Thumb'
$s = Add-Series $c 'Depots' "=Pivot!`$B`$11:`$D`$11" "=Pivot!`$B`$5:`$D`$5"
Let $c @('HasLegend', $true, 'Legend.Position', -4107, 'Legend.Font.Size', 7)
Title $c 'Depots'

# Slicers and a timeline; two lines are chosen, and the pivot table and the table follow.
$one = $book.SlicerCaches.Add2($pivot, 'Line')
$s = [RealWorkbooks.Com]::Call($one.Slicers, 'Add', $desk, $null, 'Lines', 'Line', $desk.Range('B40').Top, $desk.Range('B40').Left, 150, 150)
$s.Style = 'SlicerStyleDark2'
$two = $book.SlicerCaches.Add2($pivot, 'Depot')
$s = [RealWorkbooks.Com]::Call($two.Slicers, 'Add', $desk, $null, 'Depots', 'Depot of the tram', $desk.Range('B40').Top, $desk.Range('G40').Left - 10, 260, 60)
$s.NumberOfColumns = 3; $s.Style = 'SlicerStyleLight6'
$two.SlicerItems.Item('Hill').Selected = $false
$three = $book.SlicerCaches.Add2($pivot, 'Day', 'Days', 2)
$s = [RealWorkbooks.Com]::Call($three.Slicers, 'Add', $desk, $null, 'Months', 'When', $desk.Range('B40').Top + 70, $desk.Range('G40').Left - 10, 420, 80)
$b = $desk.Shapes.AddShape(106, $desk.Range('O40').Left, $desk.Range('O40').Top + 6, 190, 58)
$b.TextFrame2.TextRange.Text = "Line 7 had no trams in May and June:`nthe bridge was closed."
$b.Fill.ForeColor.RGB = (Rgb 255 246 214); $b.Line.ForeColor.RGB = $amber; $b.TextFrame2.TextRange.Font.Size = 9; $b.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $ink
$b.TextFrame2.TextRange.Characters(1, 6).Font.Bold = -1
Put $desk 'B53' @(, @('The figures the cards read'))
Style $desk.Range('B53:R55') @{ size = 8; color = $grey }
Page $desk @{ landscape = $true; margins = 0.8, 0.8, 0.8, 1.2, 0.4, 0.4; area = 'A1:S56'; fit = 1, 1; centered = $true; middle = $true; RightFooter = '&8&K707884Page &P of &N' }
