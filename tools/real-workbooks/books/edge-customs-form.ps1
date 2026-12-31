# The customs form of a port and the plan of its warehouse: every line, every pattern, every colour, the narrowest and the widest.
param($book, $pictures)

$com = [RealWorkbooks.Com]
$ink = Rgb 20 40 60
$white = Rgb 255 255 255
$grey = Rgb 130 135 140
$red = Rgb 192 0 0
$dice = @{ state = 409 }

# A theme and a palette of our own.
$theme = $book.Theme.ThemeColorScheme
$ours = @{ 1 = (Rgb 20 30 40); 2 = (Rgb 255 253 245); 3 = (Rgb 60 40 90); 4 = (Rgb 235 225 205); 5 = (Rgb 0 120 130); 6 = (Rgb 220 130 30); 7 = (Rgb 120 60 140); 8 = (Rgb 90 150 60); 9 = (Rgb 200 60 80); 10 = (Rgb 70 110 190); 11 = (Rgb 0 90 200); 12 = (Rgb 130 60 130) }
foreach ($at in $ours.Keys) { $theme.Colors($at).RGB = $ours[$at] }
$book.Theme.ThemeFontScheme.MajorFont.Item(1).Name = 'Georgia'
$book.Theme.ThemeFontScheme.MinorFont.Item(1).Name = 'Tahoma'

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Declaration'
$book.Application.ActiveWindow.DisplayGridlines = $false

# The lines Excel knows: LineStyle, Weight.
$lines = [ordered]@{
    'hair' = 1, 1; 'thin' = 1, 2; 'medium' = 1, -4138; 'thick' = 1, 4; 'dotted' = -4118, 2; 'dashed' = -4115, 2; 'dash-dot' = 4, 2; 'dash-dot-dot' = 5, 2
    'medium dashed' = -4115, -4138; 'medium dash-dot' = 4, -4138; 'medium dash-dot-dot' = 5, -4138; 'slanted' = 13, -4138; 'double' = -4119, 4
}
$edges = @{ Left = 7; Top = 8; Bottom = 9; Right = 10; InsideV = 11; InsideH = 12; Down = 5; Up = 6 }
function Line($range, [string[]] $where, [string] $kind, [int] $color = 0) {
    foreach ($edge in $where) {
        $one = $range.Borders.Item($edges[$edge])
        $one.LineStyle = $lines[$kind][0]
        if ($kind -ne 'double') { $one.Weight = $lines[$kind][1] }
        $one.Color = $color
    }
}
$names = @($lines.Keys)

$sheet.Cells.Font.ThemeFont = 2
Style $sheet.Cells @{ size = 8.5 }
Widths $sheet A (@(1.2) + @(5.1) * 16 + 1.2)
Style $sheet.Range('B2:M3') @{ merge = $true; size = 18; bold = $true; down = 'Center'; height = 20 }
$sheet.Range('B2').Value2 = 'Declaration of goods'
$sheet.Range('B2').Font.ThemeFont = 1
$sheet.Range('B2').Font.ThemeColor = 5
Style $sheet.Range('N2:Q3') @{ merge = $true; across = 'Center'; down = 'Center'; bold = $true; size = 13; format = '"PQ "00\ 000' }
$sheet.Range('N2').Value2 = 7315
Line $sheet.Range('N2:Q3') 'Left', 'Right', 'Top', 'Bottom' 'double' $red
Line $sheet.Range('B2:M3') 'Bottom' 'slanted' $ink
$sheet.Range('B4').Value2 = 'Port of Quillhaven, gate 4. Strike through what does not apply. Fields with a diagonal stay empty.'
Style $sheet.Range('B4') @{ italic = $true; size = 7 }

# Boxes with a small label in the corner; each frame another line, so every two neighbours disagree.
$boxes = @(@('B6:F7', '1 Sender', 'Brackwater Mills Ltd., 3 Weir Road, Quillhaven'), @('G6:K7', '2 Receiver', 'Orchard & Sons, 18 Long Quay'), @('L6:N7', '3 Lists', 3), @('O6:Q7', '4 Pieces', 1240),
    @('B8:D10', '5 Ship', 'MV Petrel'), @('E8:H10', '6 From', 'Quillhaven'), @('I8:K10', '7 To', 'Saint Orlo'), @('L8:Q8', '8 Weight, kg', 48250.5), @('L9:N10', '9 Danger', ''), @('O9:Q10', '10 Sealed', 'yes'),
    @('B11:H12', '11 Reference', 'QH/2027/000173-B'), @('I11:L12', '12 Value', 731500.4), @('M11:Q12', '13 Money', 'CHF'))
for ($at = 0; $at -lt $boxes.Count; $at++) {
    $range = $sheet.Range($boxes[$at][0])
    $range.Merge()
    $range.Cells.Item(1, 1).Value2 = $boxes[$at][1] + "`n" + $boxes[$at][2]
    $range.WrapText = $true
    $range.VerticalAlignment = $AlignOf.Top
    $range.Cells.Item(1, 1).Characters(1, $boxes[$at][1].Length).Font.Size = 6
    Line $range 'Left', 'Right', 'Top', 'Bottom' $names[$at] @($ink, $red, (Rgb 0 110 60))[$at % 3]
}
$sheet.Range('6:12').RowHeight = 17
Line $sheet.Range('L9:N10') 'Down', 'Up' 'thin' $red
$sheet.Range('L9').Value2 = ''

# Goods, a grid whose lines are thin, over it what single cells ask for.
Put $sheet 'B14' @(@('Mark', '', 'Goods', '', '', '', '', 'Tariff', '', 'Gross', '', 'Net', '', 'Duty', '', 'X'),
    @('BM 1/40', '', 'Flour, wheat, in bags of 25 kg', '', '', '', '', '1101.00', '', 25000, '', 24500, '', 0.025, '', 'x'), @('BM 41/90', '', 'Rye, whole grain, loose', '', '', '', '', '1002.90', '', 18000, '', 18000, '', 0, '', ''),
    @('QH 7', '', 'Machine for sifting, used, in three parts, the third in a crate of its own', '', '', '', '', '8437.10', '', 5250.5, '', 4980, '', 0.12, '', 'x'), @('', '', '', '', '', '', '', '', '', '', '', '', '', '', '', ''), @('Sum', '', '', '', '', '', '', '', '', '=SUM(K15:K18)', '', '=SUM(M15:M18)', '', '=SUMPRODUCT(M15:M17,O15:O17)', '', ''))
for ($row = 14; $row -le 19; $row++) { foreach ($part in 'B{0}:C{0}', 'D{0}:H{0}', 'I{0}:J{0}', 'K{0}:L{0}', 'M{0}:N{0}', 'O{0}:P{0}') { Style $sheet.Range(($part -f $row)) @{ merge = $true; wrap = $true; down = 'Center' } } }
Line $sheet.Range('B14:Q19') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'thin' $ink
Line $sheet.Range('B14:Q14') 'Bottom' 'double' $ink
Line $sheet.Range('B19:Q19') 'Top' 'medium' $ink
Line $sheet.Range('D17:H17') 'Left', 'Right', 'Top', 'Bottom' 'medium dashed' $red
Line $sheet.Range('B18:Q18') 'Up' 'dash-dot' $grey
Line $sheet.Range('Q15:Q18') 'Down' 'hair' $red
$sheet.Range('I16:J16').Borders.Item(8).LineStyle = -4142
$sheet.Range('14:19').RowHeight = 24
Style $sheet.Range('K15:N19') @{ format = '#,##0.0' }
Style $sheet.Range('O15:P18') @{ format = '0.0%' }
Style $sheet.Range('B14:Q14') @{ bold = $true; across = 'Center' }
$sheet.Range('B14:Q14').Interior.ThemeColor = 5
$sheet.Range('B14:Q14').Interior.TintAndShade = 0.6
Style $sheet.Range('Q15:Q18') @{ across = 'Center'; font = 'Arial'; bold = $true }

# Every line in a box, with both diagonals, beside a box with the next line. Turned text gets turned edges.
$sheet.Range('B21').Value2 = 'Lines for stamps and seals'
Style $sheet.Range('B21') @{ bold = $true; size = 11 }
for ($at = 0; $at -lt 13; $at++) {
    $cell = $sheet.Range($sheet.Cells.Item(22 + 2 * [Math]::Floor($at / 7), 2 + 2 * ($at % 7)), $sheet.Cells.Item(23 + 2 * [Math]::Floor($at / 7), 3 + 2 * ($at % 7)))
    $cell.Merge()
    $cell.Cells.Item(1, 1).Value2 = $names[$at]
    Style $cell @{ across = 'Center'; down = 'Center'; wrap = $true; size = 7 }
    Line $cell 'Left', 'Right', 'Top', 'Bottom' $names[$at] @($ink, $red, (Rgb 0 110 60))[$at % 3]
    if ($at % 2) { Line $cell 'Down' $names[$at] $grey } else { Line $cell 'Up' $names[$at] $grey }
}
$sheet.Range('22:25').RowHeight = 21
Put $sheet 'P22' @(@('a'), @('b'), @('c'), @('d'))
Line $sheet.Range('P22:Q25') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'dotted' $ink
Line $sheet.Range('P22') 'Right' 'thick' $red
Line $sheet.Range('Q22') 'Left' 'hair' $ink
Line $sheet.Range('P23') 'Bottom' 'double' $red
Line $sheet.Range('P24') 'Top' 'medium' $ink
Line $sheet.Range('Q24') 'Down', 'Up' 'double' (Rgb 0 110 60)
Line $sheet.Range('Q25') 'Down', 'Up' 'thick' $grey

Put $sheet 'B27' @(, @('Received', '', 'Checked', '', 'Weighed', '', 'Opened', '', 'Sealed', '', 'Paid', '', 'Left', '', '', ''))
Style $sheet.Range('B27:N27') @{ turn = 55; height = 52; across = 'Center'; bold = $true; down = 'Bottom' }
foreach ($at in 0..6) { Line $sheet.Range($sheet.Cells.Item(27, 2 + 2 * $at), $sheet.Cells.Item(27, 3 + 2 * $at)) 'Left', 'Right', 'Top', 'Bottom' $names[$at + 1] $ink }
Line $sheet.Range('B28:O29') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'thin' $ink
$sheet.Range('28:29').RowHeight = 16
$sheet.Range('D28:E29').Merge()
Line $sheet.Range('F28:G28') 'Bottom' 'medium' $red
$sheet.Range('H28:J29').Merge()
Line $sheet.Range('K28:K29') 'Left' 'thick' $red
Style $sheet.Range('B31:Q34') @{ merge = $true; wrap = $true; down = 'Justify'; across = 'Justify' }
$sheet.Range('B31').Value2 = 'I declare that what is written above is true and complete, that the goods are not subject to any prohibition of which I know, and that I shall show them, their packing and their papers to the officers of the port at any hour. Whoever declares what is not so pays the duty twice and the costs of the inspection. This form is valid for thirty days from the day of the stamp and is kept for ten years.'
Line $sheet.Range('B31:Q34') 'Left', 'Right' 'medium dash-dot-dot' $ink
$sheet.Range('31:34').RowHeight = 15
Page $sheet @{ margins = 1.3, 1.5, 1.3, 1.5, 0.7, 0.7; area = 'A1:R35'; fit = 1, 1; centered = $true; LeftFooter = '&8Form QH-4'; RightFooter = '&8&P of &N' }

# ---------------------------------------------------------------- 2. The plan of the warehouse: patterns, gradients, colours
$plan = New-Sheet $book 'Warehouse'
$plan.Cells.Font.ThemeFont = 2
Style $plan.Cells @{ size = 8 }
Widths $plan A (@(9) * 10)
$plan.Range('A1').Value2 = 'Plan of warehouse 4, and what the surfaces mean'
Style $plan.Range('A1') @{ size = 15; bold = $true; height = 24 }
$plan.Range('A1').Font.ThemeFont = 1
$patterns = [ordered]@{ 'solid' = 1; 'grey 75' = -4126; 'grey 50' = -4125; 'grey 25' = -4124; 'grey 16' = 17; 'grey 8' = 18; 'horizontal' = -4128; 'vertical' = -4166; 'down' = -4121; 'up' = -4162; 'checker' = 9; 'semi grey' = 10; 'light horizontal' = 11; 'light vertical' = 12; 'light down' = 13; 'light up' = 14; 'grid' = 15; 'criss-cross' = 16 }
$at = 0
foreach ($name in $patterns.Keys) {
    $cell = $plan.Cells.Item(3 + [Math]::Floor($at / 9) * 2, 1 + $at % 9)
    $cell.Value2 = $name
    $cell.Interior.Pattern = $patterns[$name]
    $cell.Interior.Color = @((Rgb 255 240 200), (Rgb 210 235 250), $white)[$at % 3]
    if ($name -ne 'solid') { $cell.Interior.PatternColor = @((Rgb 200 120 0), (Rgb 0 90 160), 0)[$at % 3] }
    Style $cell @{ across = 'Center'; down = 'Center'; wrap = $true; bold = $true }
    # The same without colours of its own.
    $plain = $cell.Offset(1, 0)
    $plain.Interior.Pattern = $patterns[$name]
    $at++
}
$plan.Range('3:6').RowHeight = 34
Line $plan.Range('A3:I6') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'thin' $ink

# Gradients, in every direction, over merged cells, with two, three and five colours.
Put $plan 'A8' @(, @('Lane 1', 'Lane 2', 'Lane 3', 'Lane 4', 'Lane 5', 'Lane 6', 'Lane 7', 'Lane 8', 'Lane 9'))
$turns = 0, 45, 90, 135, 180, 225, 270, 315, 30
for ($at = 0; $at -lt 9; $at++) {
    $fill = $plan.Cells.Item(8, 1 + $at).Interior
    $fill.Pattern = 4000
    $fill.Gradient.Degree = $turns[$at]
    $fill.Gradient.ColorStops.Clear()
    $fill.Gradient.ColorStops.Add([double] 0).ThemeColor = 5 + $at % 6
    $end = $fill.Gradient.ColorStops.Add([double] 1)
    $end.Color = $white
    if ($at % 3 -eq 2) { $fill.Gradient.ColorStops.Add([double] 0.5).Color = (Rgb 255 220 90) }
}
$boxes = @(@('A9:C12', 0.5, 0.5), @('D9:F10', 0, 0), @('D11:F12', 1, 1), @('G9:I12', 0.2, 0.8))
foreach ($box in $boxes) {
    $plan.Range($box[0]).Merge()
    $fill = $plan.Range($box[0]).Interior
    $fill.Pattern = 4001
    $fill.Gradient.RectangleLeft = [double] $box[1]; $fill.Gradient.RectangleRight = [double] $box[1]
    $fill.Gradient.RectangleTop = [double] $box[2]; $fill.Gradient.RectangleBottom = [double] $box[2]
    $fill.Gradient.ColorStops.Clear()
    $fill.Gradient.ColorStops.Add([double] 0).Color = (Rgb 255 250 220)
    $fill.Gradient.ColorStops.Add([double] 0.4).Color = (Rgb 240 170 60)
    $fill.Gradient.ColorStops.Add([double] 1).Color = (Rgb 120 30 50)
    $plan.Range($box[0]).Cells.Item(1, 1).Value2 = 'Cold store ' + ($box[1] * 10)
    Style $plan.Range($box[0]) @{ across = 'Center'; down = 'Center'; bold = $true; size = 11 }
}
$plan.Range('8:12').RowHeight = 30
Line $plan.Range('A8:I12') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'medium' $ink

# The colours of the theme, ten of them in seven shades, and those of our own palette.
$plan.Range('A14').Value2 = 'Colours of the theme, from light to dark'
Style $plan.Range('A14') @{ bold = $true }
[double[]] $tints = 0.9, 0.6, 0.3, 0, -0.25, -0.5, -0.9
for ($row = 0; $row -lt 7; $row++) {
    for ($at = 0; $at -lt 10; $at++) {
        $cell = $plan.Cells.Item(15 + $row, 1 + $at)
        $cell.Interior.ThemeColor = $at + 1
        $cell.Interior.TintAndShade = $tints[$row]
        $com::Set($cell, "Value2", $tints[$row])
        $cell.Font.ThemeColor = $row -gt 3 ? 1 : 2
        $cell.Font.TintAndShade = -$tints[$row] / 2
    }
}
Style $plan.Range('A15:J21') @{ format = '+0%;-0%;"pure"'; across = 'Center' }
$plan.Range('A23').Value2 = 'Colours of the palette, sixteen of them our own'
Style $plan.Range('A23') @{ bold = $true }
$set = [Reflection.BindingFlags]::SetProperty
for ($at = 0; $at -lt 16; $at++) { [void] $book.GetType().InvokeMember('Colors', $set, $null, $book, @(($at + 17), (Rgb (15 * $at) (255 - 12 * $at) (90 + 10 * $at)))) }
for ($at = 0; $at -lt 56; $at++) {
    $cell = $plan.Cells.Item(24 + [Math]::Floor($at / 10), 1 + $at % 10)
    $cell.Interior.ColorIndex = $at + 1
    $com::Set($cell, "Value2", $at + 1)
    $cell.Font.ColorIndex = 56 - $at
}
Style $plan.Range('A24:J29') @{ across = 'Center' }
Page $plan @{ margins = 1.3, 1.5, 1.3, 1.5, 0.7, 0.7; fit = 1, 1; RightFooter = '&8&P of &N'; LeftHeader = '&A' }

# ---------------------------------------------------------------- 3. The rack: columns from a hair to the widest there is, rows too
$rack = New-Sheet $book 'Rack'
$rack.Cells.Font.ThemeFont = 2
Style $rack.Cells @{ size = 9 }
[double[]] $widths = 0.1, 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 5, 8.43, 13, 21, 34, 55, 255, 0, 6
Widths $rack A $widths
[double[]] $heights = 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144, 409, 0, 15.75
$rows = @()
for ($row = 0; $row -lt $heights.Count; $row++) {
    $line = @()
    for ($at = 0; $at -lt $widths.Count; $at++) { $line += "$($heights[$row])×$($widths[$at])" }
    $rows += , $line
}
Put $rack 'A1' $rows
for ($row = 0; $row -lt $heights.Count; $row++) { $rack.Rows.Item($row + 1).RowHeight = $heights[$row] }
Style $rack.Range('A1:Q14') @{ across = 'Center'; down = 'Center'; wrap = $true }
$rack.Range('O9').WrapText = $false
Line $rack.Range('A1:Q14') 'Left', 'Right', 'Top', 'Bottom', 'InsideV', 'InsideH' 'thin' $ink
for ($at = 1; $at -le 17; $at += 2) { $rack.Range($rack.Cells.Item(1, $at), $rack.Cells.Item(14, $at)).Interior.ThemeColor = 5; $rack.Range($rack.Cells.Item(1, $at), $rack.Cells.Item(14, $at)).Interior.TintAndShade = [double]0.8 }
Style $rack.Range('O10:O11') @{ merge = $true; size = 72; bold = $true }
$rack.Range('O10').Value2 = 'The widest bay of the port'
Style $rack.Range('N12:O12') @{ merge = $true; size = 200; turn = 20 }
$rack.Range('N12').Value2 = 'Bay 409'
$rack.Range('M10:M12').Merge()
Style $rack.Range('M10:M12') @{ turn = 90; size = 36; across = 'Center'; down = 'Center' }
$rack.Range('M10').Value2 = 'Runs over the page'
Line $rack.Range('M10:M12') 'Left', 'Right', 'Top', 'Bottom' 'double' $red
Line $rack.Range('M10:M12') 'Up' 'thick' (Rgb 230 190 190)
Page $rack @{ landscape = $true; margins = 1, 1.4, 1, 1.4, 0.6, 0.6; rows = '$1:$8'; columns = '$I:$I'; RightFooter = '&8&P of &N'; CenterHeader = '&A' }
$rack.PageSetup.Order = 2
