# The report on a quarry that becomes a lake: charts with depth, surfaces, fills of every kind, and charts that are sheets
# of their own between ordinary sheets.
param($book, $pictures)
. (Join-Path $PSScriptRoot '..' 'lib' 'charts.ps1')

$dice = @{ state = 4410 }
$earth = Rgb 122 84 52; $clay = Rgb 200 128 84; $lake = Rgb 36 110 150; $moss = Rgb 104 136 60; $stone = Rgb 128 132 136; $gold = Rgb 236 184 60; $night = Rgb 34 40 48; $white = Rgb 255 255 255
$site = $book.Worksheets.Item(1); $site.Name = 'Site'
$survey = New-Sheet $book 'Survey'

# --- The survey: a grid of depths, computed, so that the ground is the same everywhere -----------------------------
Style $survey.Cells @{ font = 'Arial'; size = 8 }
Put $survey 'A1' @(@('Halden Quarry: depth below the rim, in metres'), @('Rows are metres to the north, columns metres to the east. The pit has a second, shallow basin.'))
Style $survey.Range('A1') @{ size = 14; bold = $true; color = $earth }
$rows = @(, (@('north \ east') + (0..15 | ForEach-Object { "$($_ * 20) m" })))
for ($y = 0; $y -lt 14; $y++) { $rows += , (@("$($y * 25) m") + (0..15 | ForEach-Object { $c = [char](66 + $_); "=ROUND(-38*EXP(-((COLUMN()-6)^2+(ROW()-10)^2)/14)-17*EXP(-((COLUMN()-13)^2+(ROW()-7)^2)/6)+2*SIN(ROW()*1.3)*COS(COLUMN()),1)" })) }
Put $survey 'A4' $rows
$survey.Range('H9').Value2 = ''            # one probe was lost
Style $survey.Range('B5:Q18') @{ format = '0.0' }
Style $survey.Range('A4:Q4') @{ bold = $true; fill = $earth; color = $white; turn = 60 }
[void] $survey.Range('B5:Q18').FormatConditions.AddColorScale(3)
Put $survey 'A21' @(
    @('Year', 'Granite', 'Gravel', 'Sand', 'Spoil', 'Water'), @('2019', 310, 220, 90, 45, 0), @('2020', 280, 260, 110, 60, 0), @('2021', 190, 240, 95, 88, 12), @('2022', 60, 130, 140, 120, 85), @('2023', 0, 40, 70, 150, 240), @('2024', 0, 0, 20, -30, 410), @('2025', 0, 0, 0, -80, 620), @('2026', 0, 0, 0, -95, 760))
Put $survey 'H21' @(@('Species', 'Pairs'), @('Sand martin', 142), @('Lapwing', 9), @('Little ringed plover', 6), @('Eagle owl', 1), @('Coot', 38))
foreach ($a in 'A21:F21', 'H21:I21') { Style $survey.Range($a) @{ bold = $true; fill = $moss; color = $white } }
$survey.Range('H22:H26').WrapText = $true
Style $survey.Range('B22:F29') @{ format = '#,##0;[Red]▼ #,##0;–' }
Widths $survey A (@(11) + @(6.5) * 6 + @(9) + @(6.5) * 9)
Page $survey @{ landscape = $true; margins = 1.5, 2, 1.5, 1.5, 0.8, 0.8; fit = 1, 1; gridlines = $true; CenterHeader = '&A &P'; RightFooter = 'Halden Quarry' }
$v = '=Survey!'

function Ground($chart, [int] $kind) { for ($y = 0; $y -lt 14; $y++) { [void] (Add-Series $chart "$v`$A`$$(5 + $y)" "$v`$B`$$(5 + $y):`$Q`$$(5 + $y)" "$v`$B`$4:`$Q`$4") }; $chart.ChartType = $kind }
function Years($chart, [string[]] $columns = @('B', 'C', 'D', 'E', 'F')) {
    foreach ($k in $columns) { [void] (Add-Series $chart "$v`$$k`$21" "$v`$$k`$22:`$$k`$29" "$v`$A`$22:`$A`$29" @{ color = @{ B = $stone; C = $clay; D = $gold; E = $earth; F = $lake }[$k] }) }
}

# --- The page of the site ------------------------------------------------------------------------------------------
[void] $site.Activate(); $book.Application.ActiveWindow.DisplayGridlines = $false
Style $site.Cells @{ font = 'Verdana'; size = 9 }
Widths $site A (@(1.5) + @(10) * 12 + @(1.5))
Style $site.Range('A1:N160') @{ fill = (Rgb 247 244 238) }
Put $site 'B1' @(@('From quarry to lake'), @('Halden, eighth report to the neighbours, December 2026'))
Style $site.Range('B1') @{ size = 26; bold = $true; color = $earth; height = 40 }
Style $site.Range('B2') @{ size = 11; color = $lake; italic = $true }

$c = New-Chart $site 'B4:G20' 54 'Depth 1'
Years $c
Let $c @('Rotation', 25, 'Elevation', 20, 'RightAngleAxes', $true, 'HasLegend', $true, 'Legend.Position', -4107, 'ChartGroups(1).GapWidth', 40, 'Axes(2).TickLabels.NumberFormat', '#,##0')
Title $c 'Taken out, by kind (thousand t)'
$c = New-Chart $site 'H4:M20' -4100 'Depth 2'
Years $c
Let $c @('RightAngleAxes', $false, 'Rotation', 130, 'Elevation', 25, 'Perspective', 40, 'HeightPercent', 80, 'DepthPercent', 150, 'HasLegend', $false, 'ChartGroups(1).GapWidth', 60, 'Floor.Format.Fill.ForeColor.RGB', (Rgb 220 210 190), 'BackWall.Format.Fill.ForeColor.RGB', (Rgb 235 240 244), 'SideWall.Format.Fill.ForeColor.RGB', (Rgb 214 222 228))
Title $c 'The same from behind'
$c = New-Chart $site 'B22:G36' 61 'Depth 3'
Years $c 'B', 'C', 'D'
Let $c @('SeriesCollection(1).BarShape', 3, 'SeriesCollection(2).BarShape', 4, 'SeriesCollection(3).BarShape', 1, 'Axes(1).ReversePlotOrder', $true, 'HasLegend', $true, 'Legend.Position', -4160, 'ChartGroups(1).GapWidth', 30)
Title $c 'Cylinders, cones and pyramids, lying'
$c = New-Chart $site 'H22:M36' -4102 'Depth 4'
[void] (Add-Series $c "$v`$I`$21" "$v`$I`$22:`$I`$26" "$v`$H`$22:`$H`$26")
Let $c @('Elevation', 35, 'Rotation', 200, 'HasLegend', $true, 'Legend.Position', -4152, 'SeriesCollection(1).Points(4).Explosion', 40, 'SeriesCollection(1).HasDataLabels', $true, 'SeriesCollection(1).DataLabels.ShowPercentage', $true, 'SeriesCollection(1).DataLabels.ShowValue', $false, 'SeriesCollection(1).DataLabels.NumberFormat', '0.0 %')
Title $c 'Birds that breed here'
$c = New-Chart $site 'B38:G54' -4101 'Depth 5'
Years $c 'E', 'F', 'B'
Let $c @('HasLegend', $false, 'Rotation', 20, 'Elevation', 15, 'DepthPercent', 100, 'Axes(3).TickLabels.Font.Size', 8)
Title $c 'Ribbons: spoil, water, granite'
$c = New-Chart $site 'H38:M54' 78 'Depth 6'
Years $c 'B', 'C', 'D', 'F'
Let $c @('HasLegend', $true, 'Legend.Position', -4107, 'ChartGroups(1).HasDropLines', $true)
Title $c 'Stacked, as a mountain'

# Surfaces: filled, as a wire, and from above.
$c = New-Chart $site 'B56:G74' 83 'Ground 1'
Ground $c 83
Let $c @('Rotation', 40, 'Elevation', 35, 'Perspective', 30, 'Axes(2).MajorUnit', 10, 'Axes(2).MinimumScale', -40, 'Axes(2).MaximumScale', 10, 'HasLegend', $true, 'Legend.Position', -4152, 'Axes(2).TickLabels.NumberFormat', '0 "m"')
Title $c 'The pit'
$c = New-Chart $site 'H56:M74' 84 'Ground 2'
Ground $c 84
Let $c @('Rotation', 300, 'Elevation', 25, 'HasLegend', $false)
Title $c 'As a wire'
$c = New-Chart $site 'B76:G94' 85 'Ground 3'
Ground $c 85
Let $c @('Axes(2).MajorUnit', 5, 'HasLegend', $true, 'Legend.Position', -4107)
Title $c 'From above'
$c = New-Chart $site 'H76:M94' 86 'Ground 4'
Ground $c 86
Let $c @('HasLegend', $false)
Title $c 'Contours'

# Fills: gradients, patterns, pictures, clear ones, shadows, glow, rounded frames.
function Bars([string] $place, [string] $title) {
    $one = New-Chart $site $place 51 $title
    $two = Add-Series $one "$v`$F`$21" "$v`$F`$24:`$F`$29" "$v`$A`$24:`$A`$29"
    Let $one @('HasLegend', $false, 'ChartGroups(1).GapWidth', 35)
    Title $one $title
    return , $one
}
$c = Bars 'B96:E110' 'Gradients'
$f = (At $c 'SeriesCollection(1)').Format.Fill
$f.TwoColorGradient(1, 1); $f.ForeColor.RGB = $lake; $f.BackColor.RGB = $white
$f = (At $c 'SeriesCollection(1).Points(3)').Format.Fill
$f.PresetGradient(7, 1, 7)
$f = (At $c 'ChartArea').Format.Fill
$f.TwoColorGradient(5, 1); $f.ForeColor.RGB = $white; $f.BackColor.RGB = (Rgb 220 206 180)
$f = (At $c 'PlotArea').Format.Fill
$f.TwoColorGradient(2, 2); $f.ForeColor.RGB = (Rgb 255 244 214); $f.BackColor.RGB = (Rgb 196 220 230)
Let $c @('ChartArea.RoundedCorners', $true)
$c = Bars 'F96:I110' 'Patterns'
$number = 1
foreach ($p in 9, 15, 21, 46, 35, 43) { $f = (At $c "SeriesCollection(1).Points($number)").Format.Fill; $f.Patterned($p); $f.ForeColor.RGB = $earth; $f.BackColor.RGB = $white; $number++ }
$f = (At $c 'PlotArea').Format.Fill; $f.Patterned(4); $f.ForeColor.RGB = (Rgb 200 200 200); $f.BackColor.RGB = $white
$c = Bars 'J96:M110' 'Pictures'
$f = (At $c 'SeriesCollection(1)').Format.Fill; $f.UserPicture((Join-Path $pictures 'pump.jpg'))
Let $c @('SeriesCollection(1).PictureType', 2)
$f = (At $c 'SeriesCollection(1).Points(6)').Format.Fill; $f.UserPicture((Join-Path $pictures 'outline.png'))
Let $c @('SeriesCollection(1).Points(6).PictureType', 1)
$f = (At $c 'PlotArea').Format.Fill; $f.UserPicture((Join-Path $pictures 'curve.png')); $f.Transparency = 0.6
$c = Bars 'B112:E126' 'Clear, with a shadow'
$s = At $c 'SeriesCollection(1)'
$s.Format.Fill.ForeColor.RGB = $lake; $s.Format.Fill.Transparency = 0.55; $s.Format.Line.ForeColor.RGB = $night; $s.Format.Line.Weight = 1.5
$s.Format.Shadow.Visible = -1; $s.Format.Shadow.OffsetX = 4; $s.Format.Shadow.OffsetY = 4; $s.Format.Shadow.Blur = 5
$a = At $c 'ChartArea'; $a.Format.Fill.Visible = 0; $a.Format.Line.Visible = 0
$c = Bars 'F112:I126' 'Glow and bevel'
$s = At $c 'SeriesCollection(1)'
$s.Format.Fill.ForeColor.RGB = $gold; $s.Format.Glow.Color.RGB = $clay; $s.Format.Glow.Radius = 8; $s.Format.ThreeD.BevelTopType = 3; $s.Format.ThreeD.BevelTopDepth = 6
$a = At $c 'ChartArea'; $a.Format.Shadow.Visible = -1; $a.Format.Shadow.OffsetX = 5; $a.Format.Shadow.OffsetY = 5; $a.Format.Line.ForeColor.RGB = $earth; $a.Format.Line.DashStyle = 5; $a.Format.Line.Weight = 3
$c = Bars 'J112:M126' 'House style 14'
$c.ChartStyle = 209
# A clear chart over cells that show through it.
Put $site 'B128' @(@('Water in the pit', '', '', 'The chart to the right has no ground of its own: the cells are seen through it.'), @('Year', 'thousand m³', 'share'), @(2024, 410, '=C130/C$133'), @(2025, 620, '=C131/C$133'), @(2026, 760, '=C132/C$133'), @('full', 1100, 1))
Style $site.Range('B128') @{ bold = $true; size = 12; color = $lake }
Style $site.Range('D130:D133') @{ format = '0 %' }
Style $site.Range('E129:M142') @{ fill = (Rgb 225 236 242) }
foreach ($r in 131, 134, 137, 140) { Style $site.Range("E$($r):M$r") @{ fill = (Rgb 196 218 230) } }
$c = New-Chart $site 'E129:M142' 1 'Clear'
$s = Add-Series $c "$v`$F`$21" "$v`$F`$22:`$F`$29" "$v`$A`$22:`$A`$29" @{ color = $lake }; $s.Format.Fill.Transparency = 0.5
$s = Add-Series $c "$v`$E`$21" "$v`$E`$22:`$E`$29" "$v`$A`$22:`$A`$29" @{ color = $earth }; $s.Format.Fill.Transparency = 0.3
(At $c 'ChartArea').Format.Fill.Visible = 0; (At $c 'PlotArea').Format.Fill.Visible = 0
Let $c @('HasTitle', $false, 'HasLegend', $true, 'Legend.Position', -4160)
$b = $c.Shapes.AddTextbox(1, 40, 60, 170, 30); $b.TextFrame2.TextRange.Text = 'Pumps off: March 2021'; $b.Fill.ForeColor.RGB = $white; $b.Line.ForeColor.RGB = $lake
$b = $c.Shapes.AddShape(33, 215, 66, 60, 18); $b.Fill.ForeColor.RGB = $clay
[void] $site.Range('A1').Select()
Page $site @{ margins = 1.3, 1.5, 1.3, 1.5, 0.6, 0.6; area = 'A1:N143'; fit = 1, 0; centered = $true; rows = '$1:$2'; CenterFooter = 'Page &P of &N' }
foreach ($row in 56, 96) { [void] $site.HPageBreaks.Add($site.Range("A$row")) }

# --- Charts that are sheets ----------------------------------------------------------------------------------------
function Chart-Sheet([int] $kind, [string] $name, $after) {
    $one = [RealWorkbooks.Com]::Call($book.Charts, 'Add', $null, $after)
    $one.ChartType = $kind
    while ($one.SeriesCollection().Count -gt 0) { [void] $one.SeriesCollection(1).Delete() }
    $one.Name = $name
    return , $one
}
$c = Chart-Sheet 51 'Lake level' $site
Years $c
$c.ChartType = 53
Let $c @('HasLegend', $true, 'Legend.Position', -4107, 'Axes(2).TickLabels.NumberFormat', '0%', 'HasDataTable', $true, 'ChartGroups(1).GapWidth', 50, 'ChartGroups(1).HasSeriesLines', $true)
Title $c 'What came out of the ground, in per cent, and what went back'
Let $c.PageSetup @('Orientation', 2, 'PaperSize', 9, 'LeftMargin', 50, 'RightMargin', 50, 'TopMargin', 60, 'BottomMargin', 60, 'CenterHeader', '&"Verdana,Bold"&14&A', 'RightFooter', 'Page &P', 'LeftFooter', 'A chart that is a sheet')
$last = $book.Sheets.Item($book.Sheets.Count)
$c = Chart-Sheet 65 'Upright' $last
Let $c.PageSetup @('Orientation', 1, 'PaperSize', 9, 'CenterFooter', '&A, &P of &N', 'ChartSize', 2)
foreach ($k in 'E', 'F') { [void] (Add-Series $c "$v`$$k`$21" "$v`$$k`$22:`$$k`$29" "$v`$A`$22:`$A`$29" @{ line = @{ E = $earth; F = $lake }[$k]; weight = 4 }) }
Let $c @('HasLegend', $true, 'Legend.Position', -4160, 'ChartArea.Font.Size', 14, 'Axes(1).HasTitle', $true, 'Axes(1).AxisTitle.Text', 'Year of the report', 'Axes(1).TickLabelPosition', -4134)
Title $c 'Spoil and water on an upright page'
$b = $c.Shapes.AddShape(5, 120, 160, 180, 50); $b.TextFrame2.TextRange.Text = 'From here on the lake is deeper than the pit was in 1980'; $b.Fill.ForeColor.RGB = $gold; $b.TextFrame2.TextRange.Font.Size = 11
$c.Tab.Color = $lake
$c = Chart-Sheet 51 'The pit in the round' ($book.Sheets.Item($book.Sheets.Count))
Ground $c 83
Let $c @('Rotation', 50, 'Elevation', 40, 'HasLegend', $true, 'Legend.Position', -4152, 'Axes(1).HasTitle', $true, 'Axes(1).AxisTitle.Text', 'to the east', 'Axes(3).HasTitle', $true, 'Axes(3).AxisTitle.Text', 'to the north', 'Axes(2).HasTitle', $true, 'Axes(2).AxisTitle.Text', 'depth')
Title $c 'Halden Quarry in 2018'
Let $c.PageSetup @('Orientation', 2, 'PaperSize', 8, 'CenterHeader', 'A3: &A')
