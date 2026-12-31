# The register of risks of a power company: every kind of conditional rule, one over the other, and where they stop.
param($book, $pictures)

$ink = Rgb 40 44 72
$white = Rgb 255 255 255
$grey = Rgb 130 134 150
$dice = @{ state = 4711 }
$com = [RealWorkbooks.Com]

# A rule of another kind than a formula. Everything a rule can set goes through Dress.
function Dress($rule_, [hashtable] $with) {
    if ($with.ContainsKey('fill')) { $rule_.Interior.Color = $with.fill }
    if ($with.ContainsKey('pattern')) { $rule_.Interior.Pattern = $with.pattern; $rule_.Interior.PatternColor = $with.patternColor }
    if ($with.ContainsKey('color')) { $rule_.Font.Color = $with.color }
    if ($with.ContainsKey('bold')) { $rule_.Font.Bold = $with.bold }
    if ($with.ContainsKey('italic')) { $rule_.Font.Italic = $with.italic }
    if ($with.ContainsKey('strike')) { $rule_.Font.Strikethrough = $with.strike }
    if ($with.ContainsKey('underline')) { $com::Set($rule_.Font, 'Underline', $with.underline) }
    if ($with.ContainsKey('format')) { $com::Set($rule_, 'NumberFormat', $with.format) }
    if ($with.ContainsKey('edges')) {
        foreach ($edge in 1, 2, 3, 4) {
            $line_ = $rule_.Borders.Item(@{ 1 = -4131; 2 = -4152; 3 = -4160; 4 = -4107 }[$edge])
            $line_.LineStyle = $with.lineStyle ?? 1
            $line_.Color = $with.edges
        }
    }
    $rule_.StopIfTrue = [bool] $with.stop
}
function At($sheet, [string] $range) { [void] $sheet.Activate(); [void] $sheet.Range($range).Cells.Item(1, 1).Select(); return , $sheet.Range($range).FormatConditions }
function Compare_($sheet, [string] $range, [int] $how, $one, $two, [hashtable] $with) { Dress ($com::Call((At $sheet $range), 'Add', 1, $how, $one, $two)) $with }
function Formula_($sheet, [string] $range, [string] $formula, [hashtable] $with) { Dress ($com::Call((At $sheet $range), 'Add', 2, $null, $formula)) $with }
function Text_($sheet, [string] $range, [string] $text, [int] $how, [hashtable] $with) { Dress ($com::Call((At $sheet $range), 'Add', 9, $null, $null, $null, $text, $how)) $with }
function Kind_($sheet, [string] $range, [int] $kind, [hashtable] $with) { Dress ($com::Call((At $sheet $range), 'Add', $kind)) $with }

# ---------------------------------------------------------------- 1. The register, a table
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Register'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Segoe UI'; size = 8.5 }
Widths $sheet A 6, 27, 11, 8, 8, 9, 11, 13, 10, 10, 9, 13
Style $sheet.Range('A1:L1') @{ merge = $true; size = 17; bold = $true; color = $white; fill = $ink; height = 34; down = 'Center'; indent = 1 }
$sheet.Range('A1').Value2 = 'Alpenstrom Grid: register of risks, fourth quarter of 2026'
Put $sheet 'A2' @(, @('Above', '', '', 3, 'appetite', '', 40000, '', '', '', '', ''))
Style $sheet.Range('A2:L2') @{ size = 8; italic = $true; color = $grey }
$heads = 'No', 'Risk', 'Area', 'Chance', 'Harm', 'Score', 'Loss, kCHF', 'Change', 'Trend', 'Owner', 'Due', 'State'
$areas = 'Network', 'Trade', 'People', 'IT', 'Law', 'Weather'
$what = 'Ice on the line {0}', 'Transformer {0} fails', 'Price of gas above {0}', 'Dam gate {0} sticks', 'Data centre {0} dark', 'Strike in depot {0}', 'Licence {0} runs out', 'Rock fall at mast {0}', 'Phishing wave {0}', 'Flood at plant {0}'
$owners = 'Keel', 'Marlow', 'Quist', 'Orrin', 'Tamsin', ''
$states = 'open', 'open', 'in work', 'closed', 'overdue', 'accepted', ''
$rows = @(, $heads)
for ($at = 1; $at -le 72; $at++) {
    $row = $at + 3
    $loss = @{ 7 = '=NA()'; 19 = '=1/0'; 31 = ''; 40 = 0; 55 = 'unknown'; 60 = 12500000 }[$at] ?? (Roll $dice -900 90000)
    $rows += , @($at, ((Pick $dice $what) -f (Roll $dice 1 40)), (Pick $dice $areas), (Roll $dice 1 5), (Roll $dice 1 5), "=D$row*E$row", $loss, ((Roll $dice -1000 1000) / 1000), (Roll $dice -5 5), (Pick $dice $owners), (46300 + (Roll $dice 0 200)), (Pick $dice $states))
}
Put $sheet 'A3' $rows
$table = Table $sheet 'A3:L75' 'Risks' 'TableStyleMedium2'
$table.ShowTotals = $true
$table.ListColumns.Item(7).TotalsCalculation = 0
$table.ListColumns.Item(6).TotalsCalculation = 2
$table.ListColumns.Item(12).TotalsCalculation = 3
$table.ListColumns.Item(8).TotalsCalculation = 1
Style $sheet.Range('G4:G76') @{ format = '#,##0;-#,##0;"nil"' }
Style $sheet.Range('H4:H76') @{ format = '+0.0%;-0.0%;0%' }
Style $sheet.Range('K4:K75') @{ format = 'dd.mm.yy' }
Style $sheet.Range('A4:A75') @{ format = '"R-"00' }
# The colour of the score: a formula and a percentile at the ends, and three rules over it.
$three = (At $sheet 'F4:F75').AddColorScale(3)
$com::Set($three.ColorScaleCriteria.Item(1), 'Type', 5); $com::Set($three.ColorScaleCriteria.Item(1), 'Value', 10); $com::Set($three.ColorScaleCriteria.Item(1).FormatColor, 'Color', (Rgb 99 190 123))
$com::Set($three.ColorScaleCriteria.Item(2), 'Type', 4); $com::Set($three.ColorScaleCriteria.Item(2), 'Value', '=$D$2*3'); $com::Set($three.ColorScaleCriteria.Item(2).FormatColor, 'Color', (Rgb 255 235 132))
$com::Set($three.ColorScaleCriteria.Item(3), 'Type', 0); $com::Set($three.ColorScaleCriteria.Item(3), 'Value', 20); $com::Set($three.ColorScaleCriteria.Item(3).FormatColor, 'Color', (Rgb 248 105 107))
Compare_ $sheet 'F4:F75' 7 '20' $null @{ bold = $true; color = $white; edges = 0 }
$two = (At $sheet 'D4:E75').AddColorScale(2)
$com::Set($two.ColorScaleCriteria.Item(1).FormatColor, 'Color', $white)
$com::Set($two.ColorScaleCriteria.Item(2).FormatColor, 'Color', (Rgb 90 138 198))
# Losses: bars with a gradient, whose longest is a percentile, over words, errors, blanks and a very large one.
$bar = (At $sheet 'G4:G75').AddDatabar()
$bar.MinPoint.Modify(0, 0)
$bar.MaxPoint.Modify(5, 95)
$bar.BarColor.Color = (Rgb 255 170 80)
$bar.BarFillType = 1
$bar.BarBorder.Type = 1
$bar.BarBorder.Color.Color = (Rgb 200 110 20)
Kind_ $sheet 'G4:G75' 16 @{ color = $white; fill = (Rgb 160 0 0) }
Kind_ $sheet 'G4:G75' 10 @{ pattern = -4124; patternColor = $grey; fill = (Rgb 235 235 235) }
Text_ $sheet 'G4:G75' 'unknown' 0 @{ italic = $true; format = '"» "@' }
# Change: solid bars on both sides of an axis in the middle.
$both = (At $sheet 'H4:H75').AddDatabar()
$both.BarFillType = 0
$both.BarColor.Color = (Rgb 99 142 198)
$both.NegativeBarFormat.ColorType = 0
$both.NegativeBarFormat.Color.Color = (Rgb 220 80 80)
$both.AxisPosition = 1
$both.AxisColor.Color = 0
$icons = (At $sheet 'I4:I75').AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(12)
$com::Set($icons.IconCriteria.Item(2), 'Type', 0); $com::Set($icons.IconCriteria.Item(2), 'Value', -3); $com::Set($icons.IconCriteria.Item(2), 'Operator', 7)
$com::Set($icons.IconCriteria.Item(3), 'Type', 0); $com::Set($icons.IconCriteria.Item(3), 'Value', -1); $com::Set($icons.IconCriteria.Item(3), 'Operator', 7)
$com::Set($icons.IconCriteria.Item(4), 'Type', 0); $com::Set($icons.IconCriteria.Item(4), 'Value', 1); $com::Set($icons.IconCriteria.Item(4), 'Operator', 5)
Kind_ $sheet 'J4:J75' 10 @{ fill = (Rgb 255 199 206) }
# The whole row by a formula, before or after what the columns say, and with a stop.
Formula_ $sheet 'A4:L75' '=$L4="closed"' @{ color = (Rgb 160 160 160); strike = $true; stop = $true }
Formula_ $sheet 'A4:L75' '=AND($G4>$G$2,ISNUMBER($G4),$D4>=$D$2)' @{ bold = $true; edges = (Rgb 192 0 0) }
Text_ $sheet 'L4:L75' 'due' 0 @{ fill = (Rgb 192 0 0); color = $white; bold = $true }
Text_ $sheet 'L4:L75' 'in' 2 @{ fill = (Rgb 255 235 156); color = (Rgb 156 87 0) }
Text_ $sheet 'L4:L75' 'ed' 3 @{ underline = 2 }
Text_ $sheet 'L4:L75' 'e' 1 @{ fill = (Rgb 200 200 240) }
Compare_ $sheet 'K4:K75' 1 '46387' '46430' @{ fill = (Rgb 198 239 206); format = '[$-809]d mmm yyyy' }
$sheet.Range('L4:L75').FormatConditions.Item(1).SetFirstPriority()
[void] $sheet.Range('A4').Select()
$sheet.Range('30:33').EntireRow.Hidden = $true
Page $sheet @{ landscape = $true; margins = 1, 1.6, 1, 1.4, 0.7, 0.6; rows = '$1:$3'; CenterFooter = '&8&P of &N'; LeftFooter = '&8&A'; centered = $true; fit = 1, 0 }

# ---------------------------------------------------------------- 2. Every hour of a week, a colour each
$heat = New-Sheet $book 'Load'
Style $heat.Cells @{ font = 'Calibri'; size = 8 }
Widths $heat A (@(10) + @(5) * 24 + 7, 9)
Put $heat 'A1' @(, @('Load of the network, megawatts, by hour'))
Style $heat.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
$rows = @(, (@('Day') + @(0..23) + 'Day', 'State'))
$names = 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'
for ($week = 0; $week -lt 4; $week++) {
    for ($day = 0; $day -lt 7; $day++) {
        $line = @($names[$day])
        for ($hour = 0; $hour -lt 24; $hour++) { $line += [Math]::Round(400 + 220 * [Math]::Sin(($hour - 6) / 24.0 * 6.2832) - ($day -gt 4 ? 120 : 0) + (Roll $dice -60 60)) }
        $row = 3 + $week * 7 + $day
        $rows += , ($line + "=AVERAGE(B$($row):Y$row)" + "=IF(Z$row>420,`"high`",IF(Z$row<330,`"low`",`"`"))")
    }
}
Put $heat 'A2' $rows
$heat.Range('F9').Value2 = 'fault'
$heat.Range('G9').Formula = '=NA()'
$heat.Range('H9:J9').ClearContents()
$blocks = 'B3:Y9', 'B10:Y16', 'B17:Y23', 'B24:Y30'
$scale = (At $heat $blocks[0]).AddColorScale(3)
$scale = (At $heat $blocks[1]).AddColorScale(2)
$com::Set($scale.ColorScaleCriteria.Item(1), 'Type', 3); $com::Set($scale.ColorScaleCriteria.Item(1), 'Value', 25); $com::Set($scale.ColorScaleCriteria.Item(1).FormatColor, 'Color', (Rgb 255 255 255))
$com::Set($scale.ColorScaleCriteria.Item(2), 'Type', 3); $com::Set($scale.ColorScaleCriteria.Item(2), 'Value', 75); $com::Set($scale.ColorScaleCriteria.Item(2).FormatColor, 'Color', (Rgb 84 48 5))
foreach ($one in @(1, 10, $false, (Rgb 0 97 0), (Rgb 198 239 206)), @(0, 5, $true, (Rgb 156 0 6), (Rgb 255 199 206))) {
    $top = (At $heat $blocks[2]).AddTop10()
    $top.TopBottom = $one[0]; $top.Rank = $one[1]; $top.Percent = $one[2]
    $top.Font.Color = $one[3]; $top.Interior.Color = $one[4]
}
foreach ($one in @(0, 0, (Rgb 221 235 247)), @(1, 0, (Rgb 252 228 214)), @(4, 1, (Rgb 91 155 213)), @(5, 2, (Rgb 237 125 49))) {
    $mean = (At $heat $blocks[3]).AddAboveAverage()
    $mean.AboveBelow = $one[0]
    if ($one[1]) { $mean.NumStdDev = $one[1] }
    $mean.Interior.Color = $one[2]
    $mean.SetFirstPriority()
}
$same = (At $heat 'A3:A30').AddUniqueValues(); $same.DupeUnique = 1; $same.Font.Italic = $true
$solo = (At $heat 'Z3:Z30').AddUniqueValues(); $solo.DupeUnique = 0; $solo.Font.Bold = $true
$total = (At $heat 'Z3:Z30').AddDatabar(); $total.ShowValue = $false; $total.Direction = -5004; $total.BarFillType = 0; $total.BarColor.Color = (Rgb 112 173 71)
$total.MinPoint.Modify(0, 200)
Text_ $heat 'AA3:AA30' 'high' 0 @{ color = (Rgb 192 0 0) }
Style $heat.Range('A2:AA2') @{ bold = $true; color = $white; fill = $ink; across = 'Center' }
Style $heat.Range('B3:Y30') @{ across = 'Center'; format = '0' }
$heat.Range('3:30').RowHeight = 13.5
foreach ($row in 9, 16, 23) { Border $heat.Range("A$($row):AA$row") 'Bottom' 'Medium' $ink }
$heat.Range('M:N').EntireColumn.Hidden = $true
# One range with a colour scale over cells that are merged, and in part hidden.
Put $heat 'A33' @(@('By week', '=SUM(B3:Y9)', '', '', '', '=SUM(B10:Y16)', '', '', '', '=SUM(B17:Y23)', '', '', '', '', '', '=SUM(B24:Y30)'), @('', '', '', '', '', '', '', '', '', '', '', '', '', '', '', ''))
$heat.Range('B33').Formula = '=SUMIF(B3:Y9,">0")'
foreach ($block in 'B33:E34', 'F33:I34', 'J33:O34', 'P33:S34') { Style $heat.Range($block) @{ merge = $true; across = 'Center'; down = 'Center'; size = 12; bold = $true; format = '#,##0' } }
$weeks = (At $heat 'B33:S34').AddColorScale(3)
Compare_ $heat 'B33:S34' 5 '=AVERAGE($B$33:$S$34)' $null @{ edges = (Rgb 192 0 0); format = '"▲ "#,##0' }
Page $heat @{ landscape = $true; margins = 1, 1.5, 1, 1.3, 0.6, 0.6; fit = 1, 1; centered = $true; RightFooter = '&8&P' }

# ---------------------------------------------------------------- 3. The page of signs: all sets, bars of every kind, order
$signs = New-Sheet $book 'Signs'
Style $signs.Cells @{ font = 'Calibri'; size = 10 }
Widths $signs A 24, 7.5, 7.5, 7.5, 7.5, 7.5, 7.5, 7.5, 7.5, 3, 17
Put $signs 'A1' @(, @('What the signs in our reports mean'))
Style $signs.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
$sets = 'Three arrows', 'Three arrows, grey', 'Three flags', 'Three lights', 'Three lights, framed', 'Three signs', 'Three marks, round', 'Three marks', 'Four arrows', 'Four arrows, grey', 'Red to black', 'Four bars', 'Four lights', 'Five arrows', 'Five arrows, grey', 'Five bars', 'Five quarters', 'Three stars', 'Three triangles', 'Five boxes'
$order = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20
$rows = @()
for ($at = 0; $at -lt 20; $at++) { $rows += , @($sets[$at], 0, 15, 25, 40, 55, 75, 90, 100) }
Put $signs 'A2' $rows
for ($at = 0; $at -lt 20; $at++) {
    $row = 2 + $at
    $set = (At $signs "B$($row):I$row").AddIconSetCondition()
    $set.IconSet = $book.IconSets.Item($order[$at])
    if ($at % 3 -eq 1) { $set.ReverseOrder = $true }
    if ($at % 4 -eq 3) { $set.ShowIconOnly = $true }
}
$signs.Range('2:21').RowHeight = 15
$signs.Range('5:5').RowHeight = 28
$signs.Range('B5:I5').Font.Size = 20
$signs.Range('B7:I7').HorizontalAlignment = $AlignOf.Left
$signs.Range('B8:I8').HorizontalAlignment = $AlignOf.Center
$signs.Range('B9:I9').VerticalAlignment = $AlignOf.Top
Border $signs.Range('A2:I21') 'InsideH', 'Bottom', 'Top' 'Hair' $grey
# A set of icons from several sets, and one without an icon.
Put $signs 'A23' @(@('Mixed', 0, 15, 25, 40, 55, 75, 90, 100), @('Bars, gradient', -100, -60, -20, 0, 20, 60, 100, 5), @('Bars, solid, from the right', -100, -60, -20, 0, 20, 60, 100, 5), @('Bars, axis in the middle', -100, -60, -20, 0, 20, 60, 100, 5), @('Bars, no axis', -100, -60, -20, 0, 20, 60, 100, 5), @('Bars without numbers', 10, 20, 30, 40, 50, 60, 70, 80), @('Only below zero', -8, -7, -6, -5, -4, -3, -2, -1), @('All alike', 5, 5, 5, 5, 5, 5, 5, 5))
$mixed = (At $signs 'B23:I23').AddIconSetCondition()
$mixed.IconSet = $book.IconSets.Item(4)
$com::Set($mixed.IconCriteria.Item(1), 'Icon', 7)
$com::Set($mixed.IconCriteria.Item(2), 'Icon', -1)
$com::Set($mixed.IconCriteria.Item(3), 'Icon', 47)
$way = 0
foreach ($row in 24..30) {
    $one = (At $signs "B$($row):I$row").AddDatabar()
    $one.BarColor.Color = @((Rgb 99 142 198), (Rgb 99 195 132), (Rgb 255 85 90), (Rgb 255 182 40), (Rgb 0 138 239), (Rgb 214 0 123), (Rgb 120 120 120))[$way]
    $one.BarFillType = $way -in 1, 3, 5 ? 0 : 1
    if ($row -eq 25) { $one.Direction = -5004 }
    if ($row -eq 26) { $one.AxisPosition = 1; $one.AxisColor.Color = (Rgb 192 0 0) }
    if ($row -eq 27) { $one.AxisPosition = 2 }
    if ($row -eq 28) { $one.ShowValue = $false }
    if ($row -in 24, 26) { $one.BarBorder.Type = 1; $one.BarBorder.Color.Color = $ink; $one.NegativeBarFormat.BorderColorType = 0; $one.NegativeBarFormat.BorderColor.Color = (Rgb 192 0 0) }
    $way++
}
$signs.Range('24:30').RowHeight = 18
Border $signs.Range('A23:I30') 'Grid' 'Hair' $grey
# The same nine cells under five rules, that stop or do not.
Put $signs 'K2' @(@('Order and stop'), @(1), @(2), @(3), @(4), @(5), @(6), @(7), @(8), @(9), @(''), @('Borders by rule'), @('left'), @('right'), @('all'), @('none'))
Style $signs.Range('K2') @{ bold = $true }
Style $signs.Range('K13') @{ bold = $true }
Style $signs.Range('K3:K11') @{ across = 'Center'; format = '0.0' }
Compare_ $signs 'K3:K11' 5 '2' $null @{ fill = (Rgb 255 255 0) }
Compare_ $signs 'K3:K11' 5 '4' $null @{ color = (Rgb 192 0 0); fill = (Rgb 0 176 240) }
Compare_ $signs 'K3:K11' 3 '6' $null @{ format = '"six"'; stop = $true; edges = 0 }
Compare_ $signs 'K3:K11' 5 '5' $null @{ bold = $true; italic = $true; format = '0.000' }
Compare_ $signs 'K3:K11' 5 '7' $null @{ underline = -4119; strike = $true }
$last = (At $signs 'K3:K11').AddDatabar(); $last.BarColor.Color = (Rgb 146 208 80)
Border $signs.Range('K14:K17') 'Grid' 'Medium' $ink
Formula_ $signs 'K14:K17' '=K14="all"' @{ edges = (Rgb 192 0 0); lineStyle = -4115; fill = (Rgb 255 235 235) }
Formula_ $signs 'K14:K17' '=K14="none"' @{ edges = (Rgb 0 176 80); lineStyle = -4118 }
Text_ $signs 'K14:K17' 'left' 0 @{ edges = (Rgb 0 112 192) }
Page $signs @{ margins = 1.3, 1.6, 1.3, 1.4, 0.7, 0.7; fit = 1, 1; RightFooter = '&8&P' }
[void] $sheet.Activate()
