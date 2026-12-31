# The operating manual of a filling machine: drawings made of shapes in groups in groups, plans whose lines hold on to
# their boxes, signs, turned and mirrored parts, pictures changed in every way, over hidden rows and over the edges of pages.
param($book, $pictures)

$app = $book.Application
$dice = @{ state = 12 }
$steel = Rgb 96 112 126
$light = Rgb 214 222 229
$blue = Rgb 24 82 122
$amber = Rgb 240 164 28
$red = Rgb 196 44 36
$green = Rgb 58 132 82
$white = Rgb 255 255 255
$black = Rgb 20 24 28
$kind = @{ box = 1; trapezoid = 3; diamond = 4; round = 5; octagon = 6; triangle = 7; right = 8; oval = 9; hexagon = 10; cross = 11; can = 13; cube = 14; bevel = 15; donut = 18; no = 19; arc = 25; brace = 32; moon = 24; sun = 23; bolt = 22; heart = 21; gear6 = 172; gear9 = 173; star = 92; wave = 103; plaque = 28; left = 34; bent = 41; uturn = 42; chevron = 52; pentagon = 51; block = 20; call = 105; callround = 106; line1 = 109; cloud = 108; scroll = 101; funnel = 174; chord = 161; pie = 142; tear = 160; frame = 158; decision = 63; data = 64; document = 67; process = 61; end = 69; manual = 71; store = 83; tape = 130 }

function Shape($sheet, [string] $what, $at, [string] $name, [int] $fill = -1, [string] $text = '') {
    $s = $sheet.Shapes.AddShape($kind[$what], $at[0], $at[1], $at[2], $at[3])
    if ($name) { $s.Name = $name }
    if ($fill -ge 0) { $s.Fill.ForeColor.RGB = $fill } elseif ($fill -eq -2) { $s.Fill.Visible = 0 }
    $s.Line.ForeColor.RGB = $black
    $s.Line.Weight = 0.75
    if ($text) {
        $s.TextFrame2.TextRange.Text = $text.Replace("`n", "`r")
        $s.TextFrame2.TextRange.Font.Size = 9
        $s.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = ($fill -in $blue, $steel, $red, $green, $black ? $white : $black)
        $s.TextFrame2.VerticalAnchor = 3
        $s.TextFrame2.TextRange.ParagraphFormat.Alignment = 2
    }
    return , $s
}
function Say($sheet, $at, [string] $text, [double] $size = 9, [int] $color = 0) {
    $s = $sheet.Shapes.AddTextbox(1, $at[0], $at[1], $at[2], $at[3])
    $s.TextFrame2.TextRange.Text = $text.Replace("`n", "`r")
    $s.TextFrame2.TextRange.Font.Size = $size
    $s.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $color
    return , $s
}
function Together($sheet, [string] $name, [string[]] $names) {
    $g = $sheet.Shapes.Range([object[]] $names).Group()
    $g.Name = $name
    return , $g
}
function Join-Shapes($sheet, [int] $how, $from, [int] $out, $to, [int] $in, [int] $color, [double] $weight = 1.5) {
    $c = $sheet.Shapes.AddConnector($how, 0, 0, 10, 10)
    $c.ConnectorFormat.BeginConnect($from, $out)
    $c.ConnectorFormat.EndConnect($to, $in)
    $c.Line.ForeColor.RGB = $color
    $c.Line.Weight = $weight
    $c.Line.EndArrowheadStyle = 2
    return , $c
}

# The machine's own signet, as an SVG and as a picture with a see-through ground.
[IO.File]::WriteAllText((Join-Path $pictures 'kestrel.svg'), @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 120" width="200" height="120">
<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#18527A"/><stop offset="1" stop-color="#3A8452"/></linearGradient></defs>
<path d="M10 70 C40 10 90 10 100 60 C110 10 160 10 190 70 C150 50 120 70 100 110 C80 70 50 50 10 70 Z" fill="url(#g)" stroke="#14181C" stroke-width="3" stroke-linejoin="round"/>
<circle cx="100" cy="48" r="9" fill="#F0A41C" fill-opacity=".85"/><g transform="rotate(-12 100 60)"><rect x="60" y="100" width="80" height="6" rx="3" fill="#C42C24"/></g>
<path d="M20 112 H180" stroke="#60707E" stroke-width="2" stroke-dasharray="8 4 2 4"/></svg>
'@)
# Linen, thread over thread. The textures Excel offers for a fill are Microsoft's, and this workbook is given away.
New-Drawing (Join-Path $pictures 'linen.png') 96 96 {
    param($on)
    $on.Clear((Get-Color '#CDBB95'))
    $light_ = [Drawing.SolidBrush]::new((Get-Color '#EFE5CC'))
    $dark = [Drawing.SolidBrush]::new((Get-Color '#DCCCA6'))
    foreach ($row in 0..11) {
        foreach ($column in 0..11) {
            $over = ($row + $column) % 2 -eq 0
            $x = 8 * $column; $y = 8 * $row
            if ($over) { $on.FillRectangle($light_, $x, $y + 1, 8, 6) } else { $on.FillRectangle($dark, $x + 1, $y, 6, 8) }
        }
    }
}
$linen = Join-Path $pictures 'linen.png'
$pump = Join-Path $pictures 'pump.jpg'
$outline = Join-Path $pictures 'outline.png'
$curve = Join-Path $pictures 'curve.png'

# --- 1 Title: WordArt over a gradient with see-through stops, a photograph in the shape of a hexagon, turned
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Title'
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Segoe UI'; size = 10 }
Widths $sheet A 12, 12, 12, 12, 12, 12, 12
$ground = Shape $sheet 'box' @(6, 6, 470, 300) 'Ground' $blue
$ground.Fill.TwoColorGradient(1, 1)
$ground.Fill.ForeColor.RGB = $blue
$ground.Fill.BackColor.RGB = (Rgb 160 206 220)
$ground.Fill.GradientAngle = 35
$ground.Fill.GradientStops.Insert($amber, 0.62, 0.35)
$ground.Line.Visible = 0
$word = $sheet.Shapes.AddTextEffect(0, 'KESTREL 12', 'Georgia', 54, -1, 0, 40, 30)
$word.TextEffect.PresetShape = 19
$word.Left = 40; $word.Top = 24; $word.Width = 390; $word.Height = 96
$word.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $white
$word.TextFrame2.TextRange.Font.Line.ForeColor.RGB = $black
$word.TextFrame2.TextRange.Font.Line.Weight = 1.25
$word.TextFrame2.TextRange.Font.Shadow.Visible = -1
$word = $sheet.Shapes.AddTextEffect(0, 'fills · closes · labels · counts', 'Verdana', 20, 0, -1, 40, 230)
$word.TextEffect.PresetShape = 12
$word.Left = 60; $word.Top = 236; $word.Width = 360; $word.Height = 58
$word.TextFrame2.TextRange.Font.Fill.TwoColorGradient(1, 1)
$photo = $sheet.Shapes.AddPicture($pump, 0, -1, 150, 118, 190, 126)
$photo.AutoShapeType = 10
$photo.Rotation = -8
$photo.Line.Visible = -1; $photo.Line.ForeColor.RGB = $white; $photo.Line.Weight = 4.5
$photo.Shadow.Visible = -1; $photo.Shadow.OffsetX = 5; $photo.Shadow.OffsetY = 7; $photo.Shadow.Blur = 8; $photo.Shadow.Transparency = 0.45
[void] $sheet.Shapes.AddPicture((Join-Path $pictures 'kestrel.svg'), 0, -1, 388, 122, 80, 48)
Put $sheet 'A23' @(@('Operating manual'), @('Filling machine for bottles of 0.25 to 1.5 litres'), @(''), @('Machine no.', '', 'K12-0', '', 'Year', 2026), @('Mass', '', 1240, '', 'Voltage', '3 × 400 V'))
Style $sheet.Range('A23') @{ size = 26; bold = $true; color = $blue; height = 40 }
$sheet.Range('C27').NumberFormat = '#,##0 "kg"'
Border $sheet.Range('A26:G27') 'Top', 'Bottom', 'InsideH' 'Thin' $steel
$stamp = Shape $sheet 'plaque' @(330, 400, 130, 60) 'Stamp' -2 "CHECKED`nno. 0417"
$stamp.Rotation = 17
$stamp.Line.ForeColor.RGB = $red; $stamp.Line.Weight = 3; $stamp.Line.Style = 3
$stamp.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $red
$stamp.TextFrame2.TextRange.Font.Size = 15
$stamp.TextFrame2.TextRange.Font.Bold = -1
Page $sheet @{ margins = 1.8, 1.8, 1.8, 1.8, 0.8, 0.8; centered = $true; CenterFooter = 'Kestrel 12, manual 3' }

# --- 2 Overview: the machine itself, groups in groups, one of them mirrored, one turned, one with a chart in it
$sheet = New-Sheet $book 'Overview'
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Segoe UI'; size = 9 }
Put $sheet 'A1' @(, @('1  The machine from the front'))
Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $blue }
$frame = Shape $sheet 'box' @(60, 300, 560, 26) 'Bed' $steel
$frame.Fill.Patterned(22); $frame.Fill.ForeColor.RGB = $steel; $frame.Fill.BackColor.RGB = $light
function Station([double] $x, [string] $id, [int] $color) {
    $names = @()
    foreach ($part in @(@('can', 14, 96, 52, 74, $color), @('trapezoid', 22, 168, 36, 24, $light), @('box', 36, 190, 8, 30, $steel), @('round', 6, 60, 68, 34, $light))) {
        $s = Shape $sheet $part[0] @(($x + $part[1]), $part[2], $part[3], $part[4]) "$id-$($names.Count)" $part[5]
        $names += $s.Name
    }
    $sheet.Shapes.Item("$id-1").Flip(1)
    $sheet.Shapes.Item("$id-3").TextFrame2.TextRange.Text = $id
    $sheet.Shapes.Item("$id-3").TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $black
    $sheet.Shapes.Item("$id-0").Fill.OneColorGradient(2, 3, 0.4)
    $head = Together $sheet "$id head" $names
    $bottle = @()
    foreach ($part in @(@('round', 26, 246, 28, 54), @('box', 34, 226, 12, 22), @('box', 32, 220, 16, 8))) {
        $s = Shape $sheet $part[0] @(($x + $part[1]), $part[2], $part[3], $part[4]) "$id b$($bottle.Count)" $green
        $s.Fill.Transparency = 0.45
        $bottle += $s.Name
    }
    $flask = Together $sheet "$id bottle" $bottle
    $both = Together $sheet "$id station" @($head.Name, $flask.Name)
    return , $both
}
$one = Station 80 'F1' $blue
$two = Station 180 'F2' $amber
$three = Station 280 'C1' $red
$three.Flip(0)
$four = Station 380 'L1' $green
$four.Rotation = 12
$all = Together $sheet 'Row of stations' @($one.Name, $two.Name, $three.Name, $four.Name)
$all.Shadow.Visible = -1; $all.Shadow.OffsetX = 3; $all.Shadow.OffsetY = 3; $all.Shadow.Transparency = 0.6
$gear = Shape $sheet 'gear9' @(500, 210, 84, 84) 'Gear' $steel
$small = Shape $sheet 'gear6' @(560, 170, 52, 52) 'Pinion' $amber
$small.Rotation = 20
$axis = Shape $sheet 'donut' @(530, 240, 24, 24) 'Axis' $white
$drive = Together $sheet 'Drive' @('Gear', 'Pinion', 'Axis')
$drive.Flip(0); $drive.Rotation = 350
Put $sheet 'M4' @(@('Hour', 'Bottles'), @(8, 410), @(9, 880), @(10, 910), @(11, 730), @(12, 120))
$place = $sheet.Shapes.AddChart2(-1, 51, 470, 40, 150, 100)
$place.Name = 'Meter'
[void] $place.Chart.SetSourceData($sheet.Range('N4:N9'))
$place.Chart.HasTitle = $false; $place.Chart.HasLegend = $false
$dial = Shape $sheet 'frame' @(462, 32, 166, 116) 'Screen' $black
$dial.Adjustments.Item(1) = 0.06
$panel = Together $sheet 'Panel' @('Meter', 'Screen')
foreach ($note in @(@('line1', 40, 380, 120, 40, "Inlet: bottles come in with the neck up", 0.1, 0.3, -1.7, 0.6), @('callround', 210, 372, 130, 44, 'Closing head, turned by a cam', 0.45, -1.6, 0, 0), @('call', 380, 380, 120, 36, "Drive, 1.1 kW", 0.9, -2.4, 0, 0), @('cloud', 520, 360, 110, 56, 'Air 6 bar', -0.2, -1.2, 0, 0))) {
    $s = Shape $sheet $note[0] @($note[1], $note[2], $note[3], $note[4]) '' (Rgb 255 250 225) $note[5]
    for ($at = 1; $at -le [Math]::Min(4, $s.Adjustments.Count); $at++) { if ($note[5 + $at] -ne 0) { $s.Adjustments.Item($at) = [single] $note[5 + $at] } }
}
$brace = $sheet.Shapes.AddShape(31, 60, 330, 14, 30); $brace.Line.Weight = 1.5; $brace.Line.ForeColor.RGB = $red
$measure = $sheet.Shapes.AddConnector(1, 60, 350, 620, 350)
$measure.Line.BeginArrowheadStyle = 6; $measure.Line.EndArrowheadStyle = 3; $measure.Line.ForeColor.RGB = $red; $measure.Line.DashStyle = 5
$t = Say $sheet @(300, 336, 70, 20) '2 640 mm' 9 $red
$t.Fill.ForeColor.RGB = $white; $t.Line.Visible = 0
$t.TextFrame2.MarginTop = 1; $t.TextFrame2.MarginBottom = 1; $t.TextFrame2.AutoSize = 1
Page $sheet @{ landscape = $true; margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; area = 'A1:L30'; fit = 1, 1; CenterFooter = 'Kestrel 12, manual 3 — &P' }

# --- 3 Plan: start, stop and faults; every kind of line, held by its boxes
$sheet = New-Sheet $book 'Plan'
Style $sheet.Cells @{ font = 'Segoe UI'; size = 9 }
Put $sheet 'A1' @(, @('2  From the switch to the first bottle'))
Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $blue }
$start = Shape $sheet 'end' @(190, 40, 100, 34) 'Start' $green 'Main switch on'
$look = Shape $sheet 'process' @(180, 104, 120, 40) 'Look' $light 'Guards closed? Look at all four.'
$ask = Shape $sheet 'decision' @(170, 172, 140, 76) 'Ask' $amber 'Pressure over 5.5 bar?'
$wait = Shape $sheet 'manual' @(350, 184, 110, 52) 'Wait' $light 'Open the air by hand'
$read = Shape $sheet 'data' @(20, 184, 116, 50) 'Read' $light 'Read the counter'
$paper = Shape $sheet 'document' @(20, 280, 110, 56) 'Paper' $white 'Write it in the log'
$fill = Shape $sheet 'process' @(180, 284, 120, 44) 'Fill' $blue 'Fill 10 bottles by way of trial'
$good = Shape $sheet 'decision' @(170, 360, 140, 80) 'Good' $amber "All level?`n± 2 ml"
$keep = Shape $sheet 'store' @(360, 372, 100, 56) 'Keep' $light 'Keep the recipe'
$stop = Shape $sheet 'end' @(190, 476, 100, 34) 'Run' $green 'Run'
$k = Join-Shapes $sheet 1 $start 3 $look 1 $black
$k = Join-Shapes $sheet 1 $look 3 $ask 1 $black 3; $k.Line.DashStyle = 4; $k.Line.EndArrowheadLength = 3; $k.Line.EndArrowheadWidth = 3
$k = Join-Shapes $sheet 1 $ask 4 $wait 2 $red; $k.Line.EndArrowheadStyle = 5
$k = Join-Shapes $sheet 2 $wait 1 $look 4 $red 2; $k.Line.DashStyle = 10
$k = Join-Shapes $sheet 1 $ask 2 $read 5 $steel; $k.Line.BeginArrowheadStyle = 6
$k = Join-Shapes $sheet 3 $read 4 $paper 1 $steel 2.25; $k.Line.EndArrowheadStyle = 4
$k = Join-Shapes $sheet 1 $ask 3 $fill 1 $black
$k = Join-Shapes $sheet 3 $paper 3 $good 2 $steel 1; $k.Line.DashStyle = 3
$k = Join-Shapes $sheet 1 $fill 3 $good 1 $black
$k = Join-Shapes $sheet 2 $good 4 $fill 4 $red 2; $k.Adjustments.Item(1) = 1.9
$k = Join-Shapes $sheet 1 $good 3 $stop 1 $green 4.5; $k.Line.Style = 2
$k = Join-Shapes $sheet 3 $stop 4 $keep 3 $blue 1.5; $k.Line.Transparency = 0.3; $k.Line.EndArrowheadStyle = 6
foreach ($word in @(@(312, 188, 'no'), @(240, 250, 'yes'), @(140, 188, 'yes'), @(240, 444, 'yes'), @(312, 330, 'no: clean the valve'))) { $t = Say $sheet @($word[0], $word[1], 100, 18) $word[2] 8 $red; $t.Fill.Visible = 0; $t.Line.Visible = 0 }
# Moved after the lines were tied on: the lines have to follow.
$keep.Top = 440; $keep.Left = 380
Page $sheet @{ margins = 1.8, 1.8, 1.8, 1.8, 0.8, 0.8; gridlines = $true; CenterFooter = 'Kestrel 12, manual 3 — &P' }

# --- 4 Signs: a sampler of what a shape can wear
$sheet = New-Sheet $book 'Signs (sampler)'
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Segoe UI'; size = 8 }
Put $sheet 'A1' @(, @('3  The signs on the machine (sampler)'))
Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $blue }
$signs = @(
    @('triangle', $amber, 'Shadow, inside', { param($s) $s.Shadow.Style = 1; $s.Shadow.Visible = -1; $s.Shadow.Blur = 9; $s.Shadow.OffsetX = 3; $s.Shadow.OffsetY = 3 }),
    @('no', $red, 'Glow', { param($s) $s.Glow.Color.RGB = $amber; $s.Glow.Radius = 12; $s.Glow.Transparency = 0.3 }),
    @('octagon', $red, 'Soft edge', { param($s) $s.SoftEdge.Radius = 8 }),
    @('hexagon', $blue, 'Reflection', { param($s) $s.Reflection.Type = 5 }),
    @('round', $green, 'Bevel', { param($s) $s.ThreeD.BevelTopType = 3; $s.ThreeD.BevelTopDepth = 8; $s.ThreeD.BevelTopInset = 8 }),
    @('cube', $steel, 'Turned in space', { param($s) $s.ThreeD.SetPresetCamera(15); $s.ThreeD.Depth = 18 }),
    @('bolt', $amber, 'Double line', { param($s) $s.Line.Style = 3; $s.Line.Weight = 6; $s.Line.ForeColor.RGB = $black }),
    @('sun', $amber, 'Rainbow', { param($s) $s.Fill.PresetGradient(5, 1, 7) }),
    @('heart', $red, 'From the middle', { param($s) $s.Fill.TwoColorGradient(7, 1); $s.Fill.BackColor.RGB = $white }),
    @('moon', $steel, 'Linen', { param($s) $s.Fill.UserTextured($linen) }),
    @('cross', $green, 'Pattern', { param($s) $s.Fill.Patterned(34); $s.Fill.ForeColor.RGB = $green; $s.Fill.BackColor.RGB = $white }),
    @('star', $amber, 'Half seen', { param($s) $s.Fill.Transparency = 0.7; $s.Line.Transparency = 0.5; $s.Line.Weight = 5 }),
    @('wave', $blue, 'Adjusted', { param($s) $s.Adjustments.Item(1) = 0.2; $s.Adjustments.Item(2) = -0.1 }),
    @('block', $red, 'Arc of a block', { param($s) $s.Adjustments.Item(1) = 150; $s.Adjustments.Item(2) = -10; $s.Adjustments.Item(3) = 0.12 }),
    @('chord', $blue, 'Chord, mirrored', { param($s) $s.Flip(0) }),
    @('pie', $amber, 'Turned by 45', { param($s) $s.Rotation = 45 }),
    @('uturn', $green, 'Upside down', { param($s) $s.Flip(1); $s.Rotation = 90 }),
    @('tear', $blue, 'A picture inside', { param($s) $s.Fill.UserPicture($pump); $s.Fill.Transparency = 0.3 }),
    @('funnel', $steel, 'Tiles', { param($s) $s.Fill.UserTextured($outline); $s.Fill.TextureHorizontalScale = 0.12; $s.Fill.TextureVerticalScale = 0.12 }),
    @('scroll', $light, 'No line', { param($s) $s.Line.Visible = 0; $s.Shadow.Style = 2; $s.Shadow.Visible = -1; $s.Shadow.OffsetX = 6; $s.Shadow.OffsetY = 6; $s.Shadow.Blur = 0 }))
foreach ($at in 0..19) {
    $sign = $signs[$at]
    $x = 14 + 118 * ($at % 4); $y = 40 + 122 * [Math]::Floor($at / 4)
    $s = Shape $sheet $sign[0] @($x, $y, 82, 74) '' $sign[1]
    & $sign[3] $s
    $t = Say $sheet @(($x - 12), ($y + 88), 106, 18) $sign[2] 8 $black
    $t.TextFrame2.TextRange.ParagraphFormat.Alignment = 2; $t.Line.Visible = 0; $t.Fill.Visible = 0
}
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; CenterFooter = 'Kestrel 12, manual 3 — &P' }

# --- 5 Safety: text in boxes, in columns, upright, turned, too long, with bullets and with a hidden half
$sheet = New-Sheet $book 'Safety'
$app.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Segoe UI'; size = 9 }
$long = 'Before the guard is opened the machine stands still and the air is let out. Whoever cleans the filling heads wears glasses. Bottles that broke are taken away with the tongs and never by hand. The key of the main switch stays with the person who works inside. '
$s = Say $sheet @(10, 10, 470, 150) ($long * 3) 9 $black
$s.TextFrame2.Column.Number = 3; $s.TextFrame2.Column.Spacing = 14
$s.TextFrame2.TextRange.ParagraphFormat.Alignment = 4
$s.TextFrame2.MarginLeft = 14; $s.TextFrame2.MarginRight = 14; $s.TextFrame2.MarginTop = 10
$s.Line.ForeColor.RGB = $red; $s.Line.Weight = 2.25; $s.Line.DashStyle = 4
$s.TextFrame2.TextRange.Characters(1, 31).Font.Bold = -1
$s.TextFrame2.TextRange.Characters(1, 31).Font.Fill.ForeColor.RGB = $red
$s = Say $sheet @(10, 172, 40, 200) 'READ THIS FIRST' 18 $white
$s.Fill.ForeColor.RGB = $red; $s.TextFrame2.Orientation = 2; $s.TextFrame2.TextRange.ParagraphFormat.Alignment = 2; $s.TextFrame2.VerticalAnchor = 3; $s.TextFrame2.TextRange.Font.Bold = -1
$s = Say $sheet @(440, 172, 40, 200) 'DANGER' 18 $black
$s.Fill.ForeColor.RGB = $amber; $s.TextFrame2.Orientation = 5; $s.TextFrame2.VerticalAnchor = 3
$s = Say $sheet @(60, 172, 180, 200) "In this order`nSwitch off`nLet out the air`nHang the sign on the switch`nWait 30 s`nwhile the drum still turns, and longer in the cold`nOpen`nH2O and 10-3 bar" 10 $black
$text = $s.TextFrame2.TextRange
$text.Paragraphs(1, 1).Font.Bold = -1
$text.Paragraphs(1, 1).Font.UnderlineStyle = 3
foreach ($p in 2, 3, 4, 5, 7) { $f = $text.Paragraphs($p, 1).ParagraphFormat; $f.Bullet.Visible = -1; $f.Bullet.Type = 2; $f.Bullet.Style = 3; $f.LeftIndent = 16; $f.FirstLineIndent = -16; $f.SpaceBefore = 4 }
$f = $text.Paragraphs(6, 1).ParagraphFormat; $f.Bullet.Visible = -1; $f.Bullet.Character = 8211; $f.LeftIndent = 34; $f.FirstLineIndent = -10
$text.Paragraphs(6, 1).Font.Italic = -1
$text.Paragraphs(8, 1).Characters(2, 1).Font.Subscript = -1
$text.Paragraphs(8, 1).Characters(11, 2).Font.Superscript = -1
$s = Shape $sheet 'round' @(260, 172, 80, 60) '' $blue 'This sentence is far too long for a box of this size and runs out of it above and below, as it stands on the sheet of the maker.'
$s.TextFrame2.AutoSize = 0
$s = Shape $sheet 'round' @(350, 172, 80, 60) '' $blue 'This sentence is far too long for its box, too, but here the box is told to cut off what does not fit into it.'
$s.TextFrame.VerticalOverflow = 1; $s.TextFrame.HorizontalOverflow = 1
$s = Shape $sheet 'pentagon' @(260, 246, 170, 46) '' $green 'Upright while its arrow is turned'
$s.Rotation = 180
$s = Shape $sheet 'pentagon' @(300, 300, 90, 62) '' $steel 'Turned by 270'
$s.Rotation = 270
$s = Say $sheet @(10, 388, 230, 70) "Left`tmiddle`tright`nPos. 1`t12.50`tpc`nPos. 22`t1,240.00`tkg" 9 $black
[void] $s.TextFrame2.TextRange.ParagraphFormat.TabStops.Add(2, 110)
[void] $s.TextFrame2.TextRange.ParagraphFormat.TabStops.Add(3, 210)
$s = Say $sheet @(250, 388, 230, 70) 'spread letters, SMALL CAPITALS, struck through, and a line of 1.5' 11 $blue
$text = $s.TextFrame2.TextRange
$text.Characters(1, 14).Font.Spacing = 3
$text.Characters(17, 14).Font.Smallcaps = -1
$text.Characters(33, 14).Font.StrikeThrough = -1
$text.ParagraphFormat.LineRuleWithin = -1; $text.ParagraphFormat.SpaceWithin = 1.5
$s = Say $sheet @(10, 470, 470, 40) 'The value in the cell beside is' 12 $black
$s.Fill.ForeColor.RGB = $light
Put $sheet 'A40' @(@('=TEXT(1240,"#,##0")&" kg when empty"'), @('Text of the box above comes from this cell'))
$s = Shape $sheet 'box' @(230, 474, 200, 30) 'From a cell' $white
$s.DrawingObject.Formula = '=$A$40'
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; CenterFooter = 'Kestrel 12, manual 3 — &P' }

# --- 6 Pictures: one photograph, sixteen fates, some of them over hidden rows and columns
$sheet = New-Sheet $book 'Pictures'
Style $sheet.Cells @{ font = 'Segoe UI'; size = 8 }
Put $sheet 'A1' @(, @('4  Damage in transport, as reported'))
Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $blue; height = 26 }
Widths $sheet A 21, 21, 21, 21
$fates = @(
    @('as delivered', { param($p) }), @('cut on all sides', { param($p) $p.PictureFormat.CropLeft = 40; $p.PictureFormat.CropTop = 24; $p.PictureFormat.CropRight = 12; $p.PictureFormat.CropBottom = 18 }),
    @('cut with a negative side', { param($p) $p.PictureFormat.CropLeft = -20; $p.PictureFormat.CropBottom = -14; $p.Line.Visible = -1; $p.Fill.ForeColor.RGB = $amber }), @('turned by 33', { param($p) $p.Rotation = 33 }),
    @('mirrored', { param($p) $p.Flip(0) }), @('upside down', { param($p) $p.Flip(1) }), @('grey', { param($p) $p.PictureFormat.ColorType = 2 }), @('black and white', { param($p) $p.PictureFormat.ColorType = 3 }),
    @('washed out', { param($p) $p.PictureFormat.ColorType = 4 }), @('bright, hard', { param($p) $p.PictureFormat.Brightness = 0.7; $p.PictureFormat.Contrast = 0.8 }), @('dark, soft', { param($p) $p.PictureFormat.Brightness = 0.3; $p.PictureFormat.Contrast = 0.3 }),
    @('in an ellipse', { param($p) $p.AutoShapeType = 9; $p.SoftEdge.Radius = 10 }), @('framed, turned', { param($p) $p.Rotation = 90; $p.Line.Visible = -1; $p.Line.Weight = 6; $p.Line.ForeColor.RGB = $green }),
    @('squeezed', { param($p) $p.LockAspectRatio = 0; $p.Width = 30 }), @('with a glow', { param($p) $p.Glow.Radius = 10; $p.Glow.Color.RGB = $red }), @('leaning', { param($p) $p.ThreeD.SetPresetCamera(14) }))
foreach ($at in 0..15) {
    $cell = $sheet.Cells.Item(2 + 9 * [Math]::Floor($at / 4), 1 + $at % 4)
    $cell.Value2 = "Fig. $($at + 1): $($fates[$at][0])"
    $p = $sheet.Shapes.AddPicture(($at -eq 14 ? $curve : $pump), 0, -1, $cell.Left + 6, $cell.Top + 16, 102, 68)
    & $fates[$at][1] $p
    $p.Placement = 1 + $at % 3
}
# What moves with its cells is squeezed by this, what only moves keeps its size, what does neither stays.
$sheet.Range('A23:A25').EntireRow.Hidden = $true
$sheet.Range('A32:A32').RowHeight = 4
$sheet.Columns.Item(3).ColumnWidth = 25
$see = $sheet.Shapes.AddPicture($outline, 0, -1, 120, 60, 240, 160)
$see.PictureFormat.TransparentBackground = -1
$see.PictureFormat.TransparencyColor = $white
$see.Name = 'Outline over all'
$svg = $sheet.Shapes.AddPicture((Join-Path $pictures 'kestrel.svg'), 0, -1, 200, 470, 200, 120)
$svg.Rotation = 350
$svg.Flip(0)
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; CenterFooter = 'Kestrel 12, manual 3 — &P' }

# --- 7 Wiring: a drawing larger than the paper, under repeated titles, cut by the print area, parts of it not printed
$sheet = New-Sheet $book 'Wiring'
Style $sheet.Cells @{ font = 'Segoe UI'; size = 9 }
$rows = @(, @('Row', 'Clamp', 'Wire', 'Goes to', 'Note'))
foreach ($r in 1..95) { $rows += , @($r, "X$(1 + $r % 6):$r", (Pick $dice @('brown', 'black', 'grey', 'blue', 'green-yellow')), "Q$(Roll $dice 1 9)", '') }
Put $sheet 'A1' $rows
Widths $sheet A 6, 9, 13, 9, 60, 40
Style $sheet.Range('A1:E1') @{ bold = $true; fill = $blue; color = $white }
Border $sheet.Range('A1:E96') 'InsideH', 'Bottom' 'Hair' $steel
$cabinet = Shape $sheet 'box' @(230, 20, 260, 1300) 'Cabinet' $light
$cabinet.Fill.Transparency = 0.5; $cabinet.Line.Weight = 3
foreach ($n in 0..11) {
    $unit = Shape $sheet 'bevel' @(250, (40 + 105 * $n), 80, 60) "Unit $n" $steel "Q$($n + 1)"
    $lamp = Shape $sheet 'oval' @((400 + 14 * $n), (52 + 105 * $n), 36, 36) "Lamp $n" ($n % 2 ? $green : $red)
    $k = Join-Shapes $sheet 2 $unit 1 $lamp 2 ($n % 2 ? $blue : $red) 2
    if ($n) { $k = Join-Shapes $sheet 3 $sheet.Shapes.Item("Lamp $($n - 1)") 5 $unit 3 $black 1 }
    if ($n % 3 -eq 2) { $lamp.DrawingObject.PrintObject = $false }
}
$path = $sheet.Shapes.BuildFreeform(1, 520, 30)
foreach ($n in 1..12) { $path.AddNodes(1, 1, 560, 30 + 100 * $n - 70, 470, 30 + 100 * $n - 40, 520, 30 + 100 * $n) }
$cable = $path.ConvertToShape()
$cable.Fill.Visible = 0; $cable.Line.Weight = 5; $cable.Line.ForeColor.RGB = $amber
$path = $sheet.Shapes.BuildFreeform(0, 560, 200)
foreach ($point in @(@(640, 260), @(600, 380), @(680, 420), @(540, 460))) { $path.AddNodes(0, 0, $point[0], $point[1]) }
$path.AddNodes(0, 0, 560, 200)
$plate = $path.ConvertToShape()
$plate.Fill.Patterned(25); $plate.Fill.ForeColor.RGB = $red; $plate.Fill.BackColor.RGB = $white
$behind = $sheet.Shapes.AddPicture($outline, 0, -1, 240, 640, 300, 206)
$behind.ZOrder(1)
$behind.PictureFormat.ColorType = 4
$sheet.Range('A60:A66').EntireRow.Hidden = $true
$sheet.Range('D:D').EntireColumn.Hidden = $true
Page $sheet @{ paper = 'A4'; margins = 1.5, 1.8, 1, 1.5, 0.7, 0.7; area = 'A1:E88'; rows = '$1:$1'; columns = '$A:$B'; CenterFooter = 'Kestrel 12, manual 3 — &P of &N' }
$sheet.PageSetup.Zoom = 85

# --- 8 Team: SmartArt, a chart sheet and drawings on it
$sheet = New-Sheet $book 'Service'
$app.ActiveWindow.DisplayGridlines = $false
Put $sheet 'A1' @(, @('6  Who helps, and in what order'))
Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $blue; font = 'Segoe UI' }
$art = $sheet.Shapes.AddSmartArt($app.SmartArtLayouts.Item('urn:microsoft.com/office/officeart/2005/8/layout/process1'), 10, 40, 460, 180)
$nodes = $art.SmartArt.AllNodes
$steps = 'Call the operator of the shift', 'Call the works', 'Send the part'
foreach ($at in 1..3) { $nodes.Item($at).TextFrame2.TextRange.Text = $steps[$at - 1] }
$inner = Shape $sheet 'round' @(20, 260, 440, 160) 'Inner' (Rgb 240 246 236)
$inner.Line.DashStyle = 7; $inner.Line.Weight = 2
foreach ($at in 0..4) {
    $s = Shape $sheet 'chevron' @((36 + 82 * $at), 300, 92, 46) "Step $at" ($at -eq 4 ? $green : $blue) "$($at + 1)"
    $s.TextFrame2.TextRange.Font.Size = 16
}
$g = Together $sheet 'Steps' @(0..4 | ForEach-Object { "Step $_" })
$g.Rotation = 8
$g.LockAspectRatio = 0; $g.Height = 90
$t = Say $sheet @(60, 375, 360, 30) 'The five steps of the yearly service, turned as they stand on the plate' 9 $black
$t.Fill.Visible = 0; $t.Line.Visible = 0; $t.Rotation = 8
Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; CenterFooter = 'Kestrel 12, manual 3 — &P' }
