# A survey: percentages by question and by age, a chart of stacked bars, and the 240 answers behind them.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Results'
$answers = New-Sheet $book 'Answers'
$dice = @{ state = 2718 }
$questions = @(
    'The opening hours suit me', 'I find what I am looking for', 'The staff are friendly and helpful', 'The rooms are pleasant', 'The website is easy to use',
    'There is enough for children', 'There is enough in my language', 'I would recommend the library')
$lean = 62, 48, 88, 70, 35, 58, 41, 80
$ages = '10 to 17', '18 to 34', '35 to 59', '60 and over'
$steps = 'agree', 'rather agree', 'rather disagree', 'disagree'

$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('No.', 'Age', 'Visits a year') + (1..8 | ForEach-Object { "Q$_" }))
for ($person = 1; $person -le 240; $person++) {
    $row = @($person, (Pick $dice $ages), (Roll $dice 1 40))
    foreach ($at in 0..7) {
        $value = (Roll $dice 0 100) + $lean[$at]
        $row += (Roll $dice 1 25) -eq 1 ? '' : ($value -gt 115 ? 1 : ($value -gt 80 ? 2 : ($value -gt 52 ? 3 : 4)))
    }
    $rows.Add($row)
}
Style $answers.Cells @{ font = 'Tahoma'; size = 9 }
Put $answers 'A1' $rows.ToArray()
Widths $answers A 6, 13, 12, 6, 6, 6, 6, 6, 6, 6, 6
$answers.Range('A1:K241').HorizontalAlignment = $AlignOf.Center
Style $answers.Range('A1:K1') @{ bold = $true; fill = (Rgb 74 85 104); color = (Rgb 255 255 255) }
$scale = $answers.Range('D2:K241').FormatConditions.AddColorScale(2)
$scale.ColorScaleCriteria.Item(1).FormatColor.Color = (Rgb 154 205 170)
$scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 240 160 150)
Page $answers @{ margins = 1.8, 2, 1.8, 1.8, 0.9, 0.8; rows = '$1:$1'; gridlines = $true; centered = $true; CenterHeader = '1 = agree, 4 = disagree, empty = no answer'; CenterFooter = 'Page &P of &N' }

[void] $sheet.Activate()
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Tahoma'; size = 10 }
Widths $sheet A 38, 10, 12, 14, 10, 10, 12
Put $sheet 'A1' @(@('What readers say about the library'), @('="Survey in October 2026, "&COUNT(Answers!A2:A241)&" people answered, "&TEXT(COUNTBLANK(Answers!D2:K241)/(240*8),"0.0%")&" of the questions were left empty"'))
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = (Rgb 43 108 176) }
Style $sheet.Range('A2') @{ color = (Rgb 100 110 125) }

$rows = @(, (@('Question') + $steps + @('Answers', 'Positive')))
for ($at = 0; $at -lt 8; $at++) {
    $row = 5 + $at
    $letter = [char] (68 + $at)
    $rows += , (@($questions[$at]) + (1..4 | ForEach-Object { "=COUNTIF(Answers!$letter`$2:$letter`$241,$_)/`$F$row" }) + @("=COUNT(Answers!$letter`$2:$letter`$241)", "=B$row+C$row"))
}
Put $sheet 'A4' $rows
Style $sheet.Range('B5:E12') @{ format = '0.0%' }
Style $sheet.Range('G5:G12') @{ format = '0%'; bold = $true }
Style $sheet.Range('A4:G4') @{ bold = $true; fill = (Rgb 43 108 176); color = (Rgb 255 255 255); wrap = $true; height = 28; down = 'Center' }
Style $sheet.Range('B4:G4') @{ across = 'Center' }
Style $sheet.Range('B5:G12') @{ across = 'Center' }
Style $sheet.Range('A5:A12') @{ height = 17 }
Border $sheet.Range('A4:G12') 'InsideH', 'Bottom' 'Thin' (Rgb 200 208 218)
$icons = $sheet.Range('G5:G12').FormatConditions.AddIconSetCondition()
$icons.IconSet = $book.IconSets.Item(1)

$chart = Chart $sheet 'A14:G34' 59 $sheet.Range('A4:E12') 'Agreement by question'
$chart.HasLegend = $true
$chart.Legend.Position = -4107
$chart.Axes(1).ReversePlotOrder = $true
$chart.Axes(2).TickLabels.NumberFormat = '0%'
$tones = (Rgb 39 103 73), (Rgb 104 187 129), (Rgb 246 173 85), (Rgb 197 48 48)
foreach ($at in 1..4) {
    $series = $chart.SeriesCollection($at)
    $series.Format.Fill.ForeColor.RGB = $tones[$at - 1]
    $series.HasDataLabels = $true
    $series.DataLabels().NumberFormat = '0%'
    $series.DataLabels().Font.Color = (Rgb 255 255 255)
    $series.DataLabels().Font.Size = 8
}

$rows = @(, (@('Positive answers by age') + $ages + @('All')))
for ($at = 0; $at -lt 8; $at++) {
    $row = 37 + $at
    $letter = [char] (68 + $at)
    $rows += , (@($questions[$at]) + ('B', 'C', 'D', 'E' | ForEach-Object {
                "=COUNTIFS(Answers!`$B`$2:`$B`$241,$_`$36,Answers!$letter`$2:$letter`$241,`"<=2`")/COUNTIFS(Answers!`$B`$2:`$B`$241,$_`$36,Answers!$letter`$2:$letter`$241,`">0`")" }) + @("=G$(5 + $at)"))
}
Put $sheet 'A36' $rows
Style $sheet.Range('B37:F44') @{ format = '0%'; across = 'Center' }
Style $sheet.Range('A36:F36') @{ bold = $true; fill = (Rgb 235 244 251) }
Style $sheet.Range('B36:F36') @{ across = 'Center' }
Border $sheet.Range('A36:F44') 'InsideH', 'Top', 'Bottom' 'Hair' (Rgb 120 130 145)
$scale = $sheet.Range('B37:E44').FormatConditions.AddColorScale(3)
$scale.ColorScaleCriteria.Item(1).FormatColor.Color = (Rgb 248 180 170)
$scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 255 243 205)
$scale.ColorScaleCriteria.Item(3).FormatColor.Color = (Rgb 154 205 170)
Page $sheet @{ margins = 1.5, 1.6, 1.5, 1.6, 0.8, 0.8; fit = 1, 1; area = 'A1:G45'; LeftFooter = 'Reader survey 2026'; RightFooter = 'Page &P of &N' }
