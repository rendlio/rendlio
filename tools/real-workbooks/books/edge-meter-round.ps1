# The big one: a year of water meters. 1,300 meters with two lines each, every meter merged over its lines, a rule of its own for
# each of 130 rounds, 480 different looks in the key to the signs, 120 remarks that wrap, and 110 small pictures.
param($book, $pictures)

$water = Rgb 16 88 140; $pale = Rgb 232 242 248; $line = Rgb 170 182 192; $white = Rgb 255 255 255
$dice = @{ state = 20261 }
$list = $book.Worksheets.Item(1); $list.Name = 'Readings'
$rounds = New-Sheet $book 'Rounds'
$notes = New-Sheet $book 'Remarks'
$key = New-Sheet $book 'Key'
$streets = 'Am Brunnen', 'Birkenweg', 'Dorfstraße', 'Erlenhof', 'Fichtengrund', 'Gartenzeile', 'Hangweg', 'Im Winkel', 'Kirchsteig', 'Lange Gasse', 'Mühlbach', 'Nordring', 'Obere Reihe'
$people = 'Adler', 'Bach', 'Conradi', 'Dietz', 'Ebner', 'Friesenhausen-Lindenthal', 'Götz', 'Haas', 'Ihle', 'Jost', 'Kornmann & Sons, bakery', 'Lenz'

# ---- Readings ----
$meters = 1300; $rows = 2 * $meters; $last = 5 + $rows
$cells = [object[,]]::new($rows, 18); $state = [long] 77
for ($r = 0; $r -lt $rows; $r += 2) {
    $n = $r / 2; $round = [Math]::Floor($n / 10); $size = 2 + ($n * 37 % 11)
    $cells[$r, 0] = 'W{0:000}-{1:0000}' -f ($round + 1), ($n * 7 + 13); $cells[$r, 1] = $streets[$round % 13]; $cells[$r, 2] = "$(1 + $n % 60)$($n % 9 -eq 4 ? 'a' : '')"; $cells[$r, 3] = $people[$n * 5 % 12]
    $cells[$r, 4] = 'cold'; $cells[($r + 1), 4] = 'warm'
    foreach ($w in 0, 1) {
        for ($m = 0; $m -lt 12; $m++) {
            $state = ($state * 1103515245 + 12345) % 2147483648
            $value = [Math]::Round($size * (1 + 0.25 * [Math]::Sin($m / 2)) * (0.6 + $state / 2147483648.0) * ($w ? 0.4 : 1), 1)
            if ($state % 211 -eq 0) { $value = 'stuck' } elseif ($state % 307 -eq 0) { $value = -$value } elseif ($state % 401 -eq 0) { $value = $null } elseif ($state % 1999 -eq 0) { $value = 1234567.8 }
            $cells[($r + $w), (5 + $m)] = $value
        }
        $cells[($r + $w), 17] = "=SUM(F$(6 + $r + $w):Q$(6 + $r + $w))"
    }
}
$list.Range("A6:R$last").Formula = $cells
Style $list.Range("A1:R$last") @{ font = 'Arial'; size = 7; down = 'Center'; height = 9.75 }
Put $list 'A1' @(@('Water used in 2025, by meter and month, in cubic metres'), @('Waterworks of Tannbrunn. Two lines a meter: cold above, warm below. A colour means: more than this round is wont to use.'))
Style $list.Range('A1') @{ size = 15; bold = $true; color = $water; height = 24 }
Put $list 'A4' @(@('Meter', 'Street', 'No', 'Household', '', 'Month', '', '', '', '', '', '', '', '', '', '', '', 'Year'), @('', '', '', '', '', 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, ''))
$list.Range('F5:Q5').Formula = '=DATE(2025,COLUMN()-5,1)'; $list.Range('F5:Q5').NumberFormat = 'mmm'
Style $list.Range('F4:Q4') @{ across = 'Across' }
foreach ($at in 'A4:A5', 'B4:B5', 'C4:C5', 'D4:D5', 'E4:E5', 'R4:R5') { [void] $list.Range($at).Merge() }
Style $list.Range('A4:R5') @{ bold = $true; color = $white; fill = $water; height = 12 }
Widths $list A 9.5, 11, 4, 13, 4.5, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 8.5
# Two rounds are laid out by hand, and their look, merged cells and all, is drawn down over the rest.
$block = $list.Range('A6:R45')
for ($r = 6; $r -lt 46; $r += 2) {
    foreach ($c in 'A', 'B', 'C', 'D') { [void] $list.Range("$c$($r):$c$($r + 1)").Merge() }
    if (($r / 2) % 2) { $list.Range("A$($r):R$($r + 1)").Interior.Color = $pale }
}
Border $block @('InsideV') 'Hair' $line; Border $block @('InsideH') 'Hair' $line
Border $list.Range('A25:R25') 'Bottom' 'Medium' $water; Border $list.Range('A45:R45') 'Bottom' 'Medium' $water
Style $list.Range('F6:Q45') @{ format = '0.0;[Red]-0.0;-'; across = 'Right' }; Style $list.Range('R6:R45') @{ format = '#,##0.0'; bold = $true }
$list.Range('B6:B45').WrapText = $true; $list.Range('D6:D45').ShrinkToFit = $true; $list.Range('A6:A45').Font.Name = 'Courier New'
Style $list.Range('A6:A25') @{ turn = 0; color = $water }; Style $list.Range('E6:E45') @{ italic = $true; color = (Rgb 120 120 120) }
[void] $block.AutoFill($list.Range("A6:R$last"), 3)
for ($round = 0; $round -lt 130; $round++) {
    $from = 6 + 20 * $round
    $range = $list.Range("F$($from):Q$($from + 19)")
    $rule_ = [RealWorkbooks.Com]::Call($range.FormatConditions, 'Add', 1, 5, "=$(7 + $round * 7 % 9 + 0.5)")
    $rule_.Interior.Color = (Rgb 255 (170 + $round * 13 % 80) (120 + $round * 29 % 90))
    $rule_ = [RealWorkbooks.Com]::Call($range.FormatConditions, 'Add', 1, 3, '="stuck"')
    $rule_.Font.Color = (Rgb 170 0 0); $rule_.Font.Italic = $true
    if ($round % 2) { $rule_ = $list.Range("R$($from):R$($from + 19)").FormatConditions.AddTop10(); $rule_.Rank = 1 + $round % 3; $rule_.Font.Color = $white; $rule_.Interior.Color = $water }
    else { $rule_ = $list.Range("R$($from):R$($from + 19)").FormatConditions.AddDatabar(); $rule_.BarColor.Color = (Rgb 140 190 220) }
}
for ($at = 6 + 78; $at -lt $last; $at += 80 * 6) { [void] $list.HPageBreaks.Add($list.Range("A$at")) }
Page $list @{ margins = 1, 1.5, 1, 1.4, 0.6, 0.6; rows = '$4:$5'; fit = 1, 0; LeftHeader = '&8Tannbrunn'; RightHeader = '&8&A'; CenterFooter = '&8&P of &N' }

# ---- Rounds ----
Style $rounds.Cells @{ font = 'Arial'; size = 8 }
Put $rounds 'A1' @(@('The 130 rounds'), @(''))
Put $rounds 'A3' @(, @('Round', 'Street', 'Cold', 'Warm', 'Share', 'Largest month', 'Stuck', 'Below nought', 'Twelve months', 'Rank'))
$rows = @(for ($round = 0; $round -lt 130; $round++) {
        $from = 6 + 20 * $round; $to = $from + 19; $r = $round + 4
        , @(($round + 1), "=Readings!B$from", "=SUMIFS(Readings!R$($from):R$to,Readings!E$($from):E$to,`"cold`")", "=SUMIFS(Readings!R$($from):R$to,Readings!E$($from):E$to,`"warm`")", "=D$r/(C$r+D$r)", "=MAX(Readings!F$($from):Q$to)", "=COUNTIF(Readings!F$($from):Q$to,`"stuck`")", "=COUNTIF(Readings!F$($from):Q$to,`"<0`")", '', "=RANK(C$r,C`$4:C`$133)")
    })
Put $rounds 'A4' $rows
Put $rounds 'L3' @(, @(1..12)); $rounds.Range('L4:W133').FormulaR1C1 = '=SUM(INDEX(Readings!C[-6],6+20*(ROW()-4)):INDEX(Readings!C[-6],25+20*(ROW()-4)))'
$spark = $rounds.Range('I4:I133').SparklineGroups.Add(1, 'L4:W133'); $spark.SeriesColor.Color = $water; $spark.Points.Highpoint.Visible = $true; $spark.Points.Highpoint.Color.Color = (Rgb 200 60 40)
Widths $rounds A 7, 14, 11, 11, 8, 13, 7, 12, 22, 7
Style $rounds.Range('A1') @{ size = 15; bold = $true; color = $water }
Style $rounds.Range('A3:J3') @{ bold = $true; color = $white; fill = $water; wrap = $true; across = 'Center' }
Style $rounds.Range('C4:D133,F4:F133') @{ format = '#,##0.0' }; Style $rounds.Range('E4:E133') @{ format = '0.0%' }; Style $rounds.Range('G4:H133') @{ format = '0;-0;""' ; across = 'Center' }
$icons = $rounds.Range('J4:J133').FormatConditions.AddIconSetCondition(); $icons.IconSet = $book.IconSets.Item(14); $icons.ReverseOrder = $true
$scale = $rounds.Range('E4:E133').FormatConditions.AddColorScale(2); $scale.ColorScaleCriteria.Item(1).FormatColor.Color = $white; $scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 240 150 110)
$twice = $rounds.Range('F4:F133').FormatConditions.AddUniqueValues(); $twice.DupeUnique = 1; $twice.Font.Bold = $true
Border $rounds.Range('A4:J133') 'InsideH' 'Hair' $line
Page $rounds @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; rows = '$3:$3'; area = 'A1:J133'; fit = 1, 0; centered = $true; CenterFooter = '&P' }

# ---- Remarks: long texts and small pictures ----
$signs = @{ drop = '#1E6FA8'; valve = '#B5482A'; house = '#5B7A3A'; lock = '#6B5B95' }
foreach ($name in $signs.Keys) {
    New-Drawing (Join-Path $pictures "$name.png") 64 64 {
        param($on)
        $on.Clear([Drawing.Color]::Transparent)
        $brush = [Drawing.SolidBrush]::new((Get-Color $signs[$name] 220)); $pen = [Drawing.Pen]::new((Get-Color '#203040'), 3)
        switch ($name) {
            'drop' { $on.FillEllipse($brush, 12, 22, 40, 38); $on.FillPolygon($brush, [Drawing.PointF[]] @([Drawing.PointF]::new(32, 2), [Drawing.PointF]::new(14, 34), [Drawing.PointF]::new(50, 34))) }
            'valve' { $on.FillRectangle($brush, 4, 30, 56, 18); $on.DrawLine($pen, 32, 8, 32, 30); $on.DrawLine($pen, 16, 8, 48, 8) }
            'house' { $on.FillPolygon($brush, [Drawing.PointF[]] @([Drawing.PointF]::new(4, 32), [Drawing.PointF]::new(32, 6), [Drawing.PointF]::new(60, 32))); $on.DrawRectangle($pen, 12, 32, 40, 26) }
            'lock' { $on.FillRectangle($brush, 12, 28, 40, 30); $on.DrawArc($pen, 18, 8, 28, 40, 180, 180) }
        }
    }
}
Style $notes.Cells @{ font = 'Calibri'; size = 10 }
Widths $notes A 6, 12, 60, 14
$what = 'The cellar was locked, and nobody answered the bell', 'The lid of the shaft had frozen fast', 'The dial had fogged over so that the last digit is a guess', 'The dog had to be taken in first', 'A new seal was set and entered in the book', 'Water stood knee-deep in the shaft; it was pumped out and the meter read an hour later', 'The household asks for a second meter for the garden'
$rows = @(, @('No', 'Meter', 'What was seen', 'Sign'))
for ($at = 1; $at -le 120; $at++) {
    $words = (1..(Roll $dice 1 7) | ForEach-Object { Pick $dice $what }) -join '. '
    if ($at % 10 -eq 0) { $words = "First visit: $(Pick $dice $what).`nSecond visit: $(Pick $dice $what).`n`nThird visit: done." }
    if ($at -eq 33) { $words = 'Donaudampfschifffahrtselektrizitätenhauptbetriebswerkbauunterbeamtengesellschaft' * 3 }
    $rows += , @($at, "=Readings!A$(6 + 20 * ($at - 1))", "$words.", ($at % 4 ? '' : 'read again'))
}
Put $notes 'A1' @(, @('Remarks of the readers')); Put $notes 'A3' $rows
Style $notes.Range('A1') @{ size = 15; bold = $true; color = $water }
Style $notes.Range('A3:D3') @{ bold = $true; color = $white; fill = $water }
Style $notes.Range('A4:D123') @{ wrap = $true; down = 'Top' }; Style $notes.Range('C4:C123') @{ across = 'Justify' }; Style $notes.Range('D4:D123') @{ across = 'Right'; down = 'Bottom'; italic = $true; size = 8 }
Border $notes.Range('A3:D123') 'Grid' 'Thin' $line
[void] $notes.Rows.Item('4:123').AutoFit()
$order = 'drop', 'valve', 'house', 'lock'
for ($at = 0; $at -lt 110; $at++) {
    $place = $notes.Range("D$(4 + $at)")
    $shape = $notes.Shapes.AddPicture((Join-Path $pictures "$($order[$at % 4]).png"), 0, -1, $place.Left + 3 + $at % 5 * 6, $place.Top + 1, 11 + $at % 3 * 4, 11 + $at % 3 * 4)
    if ($at % 6 -eq 5) { $shape.Rotation = $at * 11 % 360 }
    if ($at % 17 -eq 16) { $shape.Line.Visible = -1; $shape.Line.ForeColor.RGB = $water }
}
Page $notes @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; rows = '$3:$3'; CenterFooter = '&A &P' }

# ---- Key: every sign has its own look ----
Style $key.Cells @{ font = 'Arial'; size = 8 }
Put $key 'A1' @(, @('Key to the signs: 480 looks, no two of them the same'))
Style $key.Range('A1') @{ size = 15; bold = $true; color = $water }
$formats = '0', '0.0', '0.00', '#,##0', '0%', '0.0E+00', '# ?/?', '"M "0', '0" m³"', '[Blue]0;[Red]-0', '000000', '0.0_)', '+0;-0', '[$€-407] 0', 'd.m.', 'hh:mm', '@', '(0)', '0.000', '* 0'
$faces = 'Arial', 'Calibri', 'Cambria', 'Times New Roman', 'Courier New', 'Verdana', 'Georgia', 'Tahoma'
$key.Range('A3:L42').FormulaR1C1 = '=(ROW()-3)*12+COLUMN()'
# Each property has a rhythm of its own, and 480 cells are too few for all of them to meet again.
function Each([int] $rhythm, [int] $beat, [scriptblock] $do) {
    $names = for ($n = $beat; $n -lt 480; $n += $rhythm) { "$([char] (65 + $n % 12))$(3 + [Math]::Floor($n / 12))" }
    for ($from = 0; $from -lt $names.Count; $from += 48) { & $do $key.Range(($names[$from..[Math]::Min($from + 47, $names.Count - 1)] -join ',')) $beat }
}
foreach ($n in 0..19) { Each 20 $n { param($on, $n) $on.NumberFormat = $formats[$n] } }
foreach ($n in 0..7) { Each 8 $n { param($on, $n) $on.Font.Name = $faces[$n] } }
foreach ($n in 0..4) { Each 5 $n { param($on, $n) $on.Font.Size = 7 + $n } }
foreach ($n in 0..22) { Each 23 $n { param($on, $n) $on.Font.Color = (Rgb ($n * 37 % 140) ($n * 53 % 120) ($n * 29 % 160)) } }
foreach ($n in 0..30) { Each 31 $n { param($on, $n) $on.Interior.Color = (Rgb (200 + $n * 13 % 55) (205 + $n * 7 % 50) (210 + $n * 11 % 45)) } }
Each 11 5 { param($on) $on.Interior.Pattern = 14; $on.Interior.PatternColor = (Rgb 180 200 220) }
Each 3 0 { param($on) $on.Font.Bold = $true; $on.HorizontalAlignment = -4131 }; Each 3 1 { param($on) $on.HorizontalAlignment = -4108 }; Each 3 2 { param($on) $on.HorizontalAlignment = -4152 }
Each 7 0 { param($on) $on.Font.Italic = $true }
foreach ($n in 0..6) { Each 7 $n { param($on, $n) $edge = $on.Borders.Item(9); $edge.LineStyle = (1, -4115, 4, 5, -4118, -4119, 13)[$n]; $edge.Color = (Rgb ($n * 30) 90 140) } }
$key.Range('A3:L42').RowHeight = 17
Page $key @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; landscape = $true; fit = 1, 0; centered = $true; middle = $true }
