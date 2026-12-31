# The quarterly controlling of a chain of bakeries, in the charts that came to Excel after 2013: waterfall, treemap, sunburst,
# histogram, Pareto, box and whisker, funnel, beside old ones and rules in the cells.
param($book, $pictures)
. (Join-Path $PSScriptRoot '..' 'lib' 'charts.ps1')

$dice = @{ state = 31415 }
$crust = Rgb 140 84 44; $wheat = Rgb 226 184 108; $jam = Rgb 176 36 72; $mint = Rgb 92 160 132; $coal = Rgb 48 46 52; $cream = Rgb 253 248 238; $white = Rgb 255 255 255; $grey = Rgb 130 126 122
$view = $book.Worksheets.Item(1); $view.Name = 'Quarter'
$spread = New-Sheet $book 'Shops'
$base = New-Sheet $book 'Base'

Style $base.Cells @{ font = 'Calibri'; size = 9 }
Put $base 'A1' @(, @('What the charts are made of; thousands of CHF unless it says otherwise'))
Style $base.Range('A1') @{ size = 13; bold = $true; color = $crust }
Put $base 'A3' @(@('Step', 'kCHF'), @('Result Q2', 412.4), @('More customers', 96.1), @('Dearer flour', -148.75), @('Wages', -61.2), @('One oven sold', 0), @('Bread at night', 33.3), @('Result before tax', '=SUM(B4:B9)'), @('Tax', '=-ROUND(B10*0.142,1)'), @('Fine', -420), @('Result Q3', '=SUM(B10:B12)'))
Put $base 'D3' @(
    @('Range', 'Group', 'Article', 'Sales', 'Margin'),
    @('Bread', 'Dark', 'Rye loaf', 310, 0.31), @('Bread', 'Dark', 'Spelt with nuts and pumpkin seeds', 145, 0.42), @('Bread', 'Light', 'Sunday plait', 402, 0.37), @('Bread', 'Light', 'Baguette', 96, 0.18), @('Bread', 'Flat', '', 38, 0.22),
    @('Sweet', 'Cakes', 'Apple tart', 188, 0.55), @('Sweet', 'Cakes', 'Black Forest', 120, 0.49), @('Sweet', 'Small', 'Nut croissant', 264, 0.44), @('Sweet', 'Small', 'Carnival fritters', 12, -0.06), @('Sweet', '', '', 45, 0.3),
    @('Coffee', '', '', 511, 0.71), @('Things', 'Aprons', '', 6, 0.12), @('Things', 'Vouchers', '', 31, 0), @('Things', 'Lost and found', '', 0, 0))
Put $base 'J3' @(@('Complaint', 'Count'), @('Too dark', 48), @('Sold out', 131), @('Waiting', 77), @('Wrong change', 9), @('Stone in the bread', 2), @('No reason given', 21), @('Music', 5), @('Closed', 64))
Put $base 'M3' @(@('Way to a wedding cake', 'People'), @('Saw the poster', 18400), @('Came in', 6120), @('Asked', 1310), @('Tasted', 402), @('Ordered', 188), @('Paid', 187), @('Complained', 1))
$rows = @(, @('Shop', 'Morning', 'Midday', 'Evening')); $names = 'Mill Street', 'Station', 'Old Town', 'Lakeside'
for ($i = 0; $i -lt 72; $i++) {
    $shop = $i % 4; $late = $i % 24 -eq 5
    $rows += , @($names[$shop], (2.1 + $shop * 0.8 + (Roll $dice 0 40) / 10 + $(if ($late) { 11 } else { 0 })), $(if ($i -in 9, 30) { '' } else { 3.0 + (Roll $dice 0 90) / 10 }), (1.2 + (Roll $dice -14 25) / 10 - $(if ($shop -eq 3) { 1.5 } else { 0 })))
}
Put $base 'A20' $rows
Style $base.Range('B21:D92') @{ format = '0.0' }
foreach ($a in 'A3:B3', 'D3:H3', 'J3:K3', 'M3:N3', 'A20:D20') { Style $base.Range($a) @{ bold = $true; fill = $crust; color = $white } }
Style $base.Range('B4:B13') @{ format = '#,##0.0;[Red]-#,##0.0' }
Style $base.Range('H4:H17') @{ format = '0 %;[Red]-0 %' }
Widths $base A 18, 9, 9, 9, 10, 26, 8, 8, 3, 18, 7, 2, 22, 8
Page $base @{ margins = 1.4, 1.7, 1.4, 1.5, 0.7, 0.7; fit = 1, 0; rows = '$1:$1'; CenterFooter = '&A &P'; gridlines = $true }

function Front($sheet, [string] $title, [string] $sub) {
    [void] $sheet.Activate(); $book.Application.ActiveWindow.DisplayGridlines = $false
    Style $sheet.Cells @{ font = 'Georgia'; size = 10 }
    Widths $sheet A (@(1.5) + @(10) * 12 + @(1.5))
    Put $sheet 'B1' @(@($title), @($sub))
    Style $sheet.Range('B1') @{ size = 22; bold = $true; color = $crust; height = 34 }
    Style $sheet.Range('B2') @{ italic = $true; color = $grey }
    Border $sheet.Range('B2:M2') 'Bottom' 'Medium' $crust
}
# The newer charts take their figures from what is selected when they come to be.
function Newer($sheet, [string] $over, [int] $kind, [string] $from, [string] $title) {
    [void] $base.Activate(); [void] $base.Range($from).Select()
    $place = $sheet.Range($over)
    $shape = $base.Shapes.AddChart2(-1, $kind, 10, 10, $place.Width, $place.Height)
    if ($sheet.Name -ne $base.Name) {
        [void] $shape.Cut(); [void] $sheet.Activate(); [void] $place.Cells.Item(1, 1).Select(); [void] $sheet.Paste()
        $shape = $sheet.Shapes.Item($sheet.Shapes.Count)
    }
    $shape.Left = $place.Left; $shape.Top = $place.Top; $shape.Width = $place.Width; $shape.Height = $place.Height
    $shape.Name = $title
    Title $shape.Chart $title
    return , $shape.Chart
}

Front $view 'Controlling: third quarter 2026' 'Kornblum bakeries, 4 shops, 1 bakehouse; the fine for the oven is in it'
Put $view 'B4' @(@('Key figure', '', '', 'Q3', 'Q2', 'Change', 'Goal', 'Reached'), @('Sales', '', '', '=SUM(Base!G4:G17)', 2055, '=E5/F5-1', 2200, '=E5/H5'), @('Result before tax', '', '', '=Base!B10', 412.4, '=E6/F6-1', 400, '=E6/H6'), @('Result after everything', '', '', '=Base!B13', 353.8, '=E7/F7-1', 340, '=E7/H7'), @('Complaints', '', '', '=SUM(Base!K4:K11)', 298, '=E8/F8-1', 250, '=H8/E8'))
Style $view.Range('B4:I4') @{ bold = $true; fill = $crust; color = $white; across = 'Center' }
Style $view.Range('E5:F8') @{ format = '#,##0.0;[Red]-#,##0.0' }
Style $view.Range('H5:H8') @{ format = '#,##0' }
Style $view.Range('G5:G8') @{ format = '▲ 0.0 %;[Red]▼ 0.0 %;=' }
Style $view.Range('I5:I8') @{ format = '0 %' }
foreach ($r in 4..8) { Style $view.Range("B$($r):D$r") @{ merge = $true; across = 'Left'; indent = 1 }; Border $view.Range("B$($r):I$r") 'Bottom' 'Hair' $grey }
$bars = $view.Range('I5:I8').FormatConditions.AddDatabar(); $bars.BarColor.Color = $wheat; [void] $bars.MinPoint.Modify(0, 0); [void] $bars.MaxPoint.Modify(0, 1.2)
Rule $view 'B5:I8' '=$I5<0.9' @{ fill = (Rgb 250 224 226) }

$c = Newer $view 'B10:M28' 119 'A3:B13' 'From one quarter to the next'
Let $c @('SeriesCollection(1).Points(1).IsTotal', $true, 'SeriesCollection(1).Points(7).IsTotal', $true, 'SeriesCollection(1).Points(10).IsTotal', $true)
Let $c @('SeriesCollection(1).HasDataLabels', $true, 'HasLegend', $true, 'Legend.Position', -4160, 'ChartGroups(1).GapWidth', 30)
Let $c @('SeriesCollection(1).Points(9).Format.Fill.ForeColor.RGB', $jam)
$c = Newer $view 'B30:G48' 117 'D3:G17' 'Sales as areas'
Let $c @('SeriesCollection(1).ParentDataLabelOption', 1, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowValue', $true, 'HasLegend', $false)
$c = Newer $view 'H30:M48' 120 'D3:G17' 'Sales as rings'
Let $c @('SeriesCollection(1).Points(1).Format.Fill.ForeColor.RGB', $crust)
$c = Newer $view 'B50:G66' 122 'J3:K11' 'What people complain about'
$c = Newer $view 'H50:M66' 123 'M3:N10' 'From the poster to the cake'
Let $c @('ChartGroups(1).GapWidth', 5, 'HasLegend', $false)
[void] $view.Range('A1').Select()
Page $view @{ margins = 1.3, 1.5, 1.3, 1.5, 0.6, 0.6; area = 'A1:N67'; fit = 1, 1; centered = $true; RightFooter = '&P / &N' }

Front $spread 'Waiting at the counter' 'Minutes until somebody was served, 72 samples in four shops, three times a day'
$c = Newer $spread 'B4:M24' 121 'A20:D92' 'Minutes, by shop and time of day'
Let $c @('HasLegend', $true, 'Legend.Position', -4107)
$c = Newer $spread 'B26:G42' 118 'B20:B92' 'Mornings, all shops'
Let $c @('ChartGroups(1).BinsType', 3, 'ChartGroups(1).BinWidthValue', 1.5, 'ChartGroups(1).BinsOverflowEnabled', $true, 'ChartGroups(1).BinsOverflowValue', 11, 'ChartGroups(1).BinsUnderflowEnabled', $true, 'ChartGroups(1).BinsUnderflowValue', 3, 'SeriesCollection(1).HasDataLabels', $true)
$c = Newer $spread 'H26:M42' 118 'D20:D92' 'Evenings, five bins'
Let $c @('ChartGroups(1).BinsType', 4, 'ChartGroups(1).BinsCountValue', 5)
# An old chart between the new ones: average with the spread as error bars.
Put $spread 'B45' @(@('Shop', '', 'Mean', 'Median', 'Spread', 'Worst'), @('Mill Street'), @('Station'), @('Old Town'), @('Lakeside'))
foreach ($r in 46..49) { $spread.Range("D$r").Formula = "=AVERAGEIF(Base!A`$21:A`$92,B$r,Base!B`$21:B`$92)"; foreach ($k in @('E', 'MEDIAN'), @('F', 'STDEV.S'), @('G', 'MAX')) { $spread.Range("$($k[0])$r").FormulaArray = "=$($k[1])(IF(Base!A`$21:A`$92=B$r,Base!B`$21:B`$92))" } }
Style $spread.Range('B45:G45') @{ bold = $true; fill = $crust; color = $white }
Style $spread.Range('D46:G49') @{ format = '0.00' }
$rule_ = $spread.Range('G46:G49').FormatConditions.AddTop10(); $rule_.TopBottom = 1; $rule_.Rank = 1; $rule_.Font.Color = $jam; $rule_.Font.Bold = $true
$c = New-Chart $spread 'H44:M58' 51 'Mean'
$s = Add-Series $c '=Shops!$D$45' '=Shops!$D$46:$D$49' '=Shops!$B$46:$B$49' @{ color = $wheat }
[void] $s.ErrorBar(1, 1, -4114, '=Shops!$F$46:$F$49', '=Shops!$F$46:$F$49')
$s = Add-Series $c '=Shops!$G$45' '=Shops!$G$46:$G$49' '=Shops!$B$46:$B$49' @{ kind = 65; line = $jam }
Let $s @('Format.Line.Visible', 0, 'MarkerStyle', -4115, 'MarkerSize', 14, 'MarkerForegroundColor', $jam)
Let $c @('HasLegend', $true, 'Legend.Position', -4107)
Title $c 'Mean with its spread, and the worst'
[void] $spread.Range('A1').Select()
Page $spread @{ margins = 1.3, 1.5, 1.3, 1.5, 0.6, 0.6; area = 'A1:N59'; fit = 1, 1; centered = $true; RightFooter = '&P / &N' }
