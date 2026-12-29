# German: the timetable of three classes with coloured subjects, merged double lessons, and the list of dates.
param($book, $pictures)

$colors = @{
    'Mathematik' = (Rgb 189 215 238); 'Deutsch' = (Rgb 248 203 173); 'Englisch' = (Rgb 198 224 180); 'Französisch' = (Rgb 217 210 233)
    'Sport' = (Rgb 255 230 153); 'Musik' = (Rgb 244 204 230); 'Biologie' = (Rgb 169 208 142); 'Geschichte' = (Rgb 221 200 170)
    'Physik' = (Rgb 155 194 230); 'Kunst' = (Rgb 255 192 192); 'Erdkunde' = (Rgb 200 220 210); 'Klassenrat' = (Rgb 217 217 217)
}
$rooms = @{ 'Sport' = 'Turnhalle'; 'Musik' = 'R 014'; 'Physik' = 'R 201'; 'Biologie' = 'R 203'; 'Kunst' = 'Atelier' }
$plans = @{
    '7a' = @(
        @('Mathematik', 'Deutsch', 'Englisch', 'Sport', 'Biologie'), @('Mathematik', 'Englisch', 'Deutsch', 'Sport', 'Mathematik'), @('Englisch', 'Französisch', 'Mathematik', 'Geschichte', 'Deutsch'),
        @('Deutsch', 'Physik', 'Musik', 'Französisch', 'Englisch'), @('Geschichte', 'Physik', 'Erdkunde', 'Mathematik', 'Klassenrat'), @('Französisch', 'Kunst', 'Biologie', 'Deutsch', ''), @('', 'Kunst', '', 'Erdkunde', ''))
    '8b' = @(
        @('Deutsch', 'Mathematik', 'Physik', 'Englisch', 'Französisch'), @('Deutsch', 'Mathematik', 'Physik', 'Geschichte', 'Englisch'), @('Biologie', 'Sport', 'Englisch', 'Deutsch', 'Mathematik'),
        @('Mathematik', 'Sport', 'Französisch', 'Musik', 'Deutsch'), @('Englisch', 'Geschichte', 'Mathematik', 'Erdkunde', 'Klassenrat'), @('Kunst', 'Französisch', 'Biologie', 'Mathematik', ''), @('Kunst', '', 'Erdkunde', '', ''))
    '9c' = @(
        @('Englisch', 'Physik', 'Deutsch', 'Mathematik', 'Geschichte'), @('Französisch', 'Physik', 'Mathematik', 'Mathematik', 'Deutsch'), @('Mathematik', 'Deutsch', 'Sport', 'Englisch', 'Biologie'),
        @('Geschichte', 'Englisch', 'Sport', 'Kunst', 'Französisch'), @('Deutsch', 'Biologie', 'Französisch', 'Kunst', 'Klassenrat'), @('Musik', 'Erdkunde', 'Englisch', 'Deutsch', ''), @('', 'Mathematik', '', '', ''))
}
$times = @(@(480, 525), @(530, 575), @(595, 640), @(645, 690), @(710, 755), @(760, 805), @(850, 895))
$blue = Rgb 47 84 150

$sheet = $book.Worksheets.Item(1)
foreach ($class in '7a', '8b', '9c') {
    if ($class -ne '7a') { $sheet = New-Sheet $book "Klasse $class" }
    $sheet.Name = "Klasse $class"
    [void] $sheet.Activate()
    $book.Application.ActiveWindow.DisplayGridlines = $false
    Style $sheet.Cells @{ font = 'Trebuchet MS'; size = 11 }
    Widths $sheet A 5, 14, 20, 20, 20, 20, 20
    Put $sheet 'A1' @(@("Stundenplan Klasse $class"), @('Gesamtschule am Mühlbach, 2. Halbjahr, gültig ab'))
    $sheet.Range('E2').Value2 = [DateTime]::new(2027, 2, 1).ToOADate()
    Style $sheet.Range('E2:G2') @{ merge = $true; format = '[$-407]dddd, d. mmmm yyyy'; across = 'Left'; bold = $true }
    Style $sheet.Range('A1') @{ size = 24; bold = $true; color = $blue }
    Put $sheet 'A4' @(, @('', 'Zeit', 'Montag', 'Dienstag', 'Mittwoch', 'Donnerstag', 'Freitag'))
    Style $sheet.Range('A4:G4') @{ bold = $true; size = 12; fill = $blue; color = (Rgb 255 255 255); across = 'Center'; height = 26; down = 'Center' }

    $row = 5
    $rowsOf = @()
    for ($lesson = 0; $lesson -lt 7; $lesson++) {
        if ($lesson -in 2, 4, 6) {
            Put $sheet "A$row" @(, @(($lesson -eq 6 ? 'Mittagspause' : 'Große Pause')))
            Style $sheet.Range("A$($row):G$row") @{ merge = $true; across = 'Center'; italic = $true; size = 9; fill = (Rgb 242 242 242); height = 15 }
            $row++
        }
        $rowsOf += $row
        $from, $to = $times[$lesson]
        Put $sheet "A$row" @(, (@(($lesson + 1), "=TEXT($from/1440,`"hh:mm`")&`" - `"&TEXT($to/1440,`"hh:mm`")") + $plans[$class][$lesson]))
        Style $sheet.Range("A$($row):G$row") @{ height = 44; across = 'Center'; down = 'Center'; wrap = $true }
        $row++
    }
    $last = $row - 1
    foreach ($day in 0..4) {
        $letter = [char] (67 + $day)
        for ($lesson = 0; $lesson -lt 7; $lesson++) {
            $subject = $plans[$class][$lesson][$day]
            if (-not $subject) { continue }
            $cell = $sheet.Range("$letter$($rowsOf[$lesson])")
            if ($lesson -gt 0 -and $lesson -notin 2, 4, 6 -and $plans[$class][$lesson - 1][$day] -eq $subject) { continue }
            $cell.Value2 = "$subject`n$($rooms[$subject] ?? 'R 11' + $class[0])"
            $cell.Interior.Color = $colors[$subject]
            $cell.Characters($subject.Length + 2, 20).Font.Size = 8
            if ($lesson -notin 1, 3, 5, 6 -and $plans[$class][$lesson + 1][$day] -eq $subject) {
                [void] $sheet.Range("$letter$($rowsOf[$lesson + 1])").ClearContents()
                [void] $sheet.Range("$letter$($rowsOf[$lesson]):$letter$($rowsOf[$lesson + 1])").Merge()
            }
        }
    }
    Style $sheet.Range("B5:B$last") @{ size = 9 }
    Border $sheet.Range("A4:G$last") 'Grid' 'Thin' (Rgb 128 128 128)
    Border $sheet.Range("A4:G$last") 'Left', 'Right', 'Top', 'Bottom' 'Medium' $blue
    Page $sheet @{ landscape = $true; margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; fit = 1, 1; centered = $true; middle = $true; LeftFooter = 'Stand: Dezember 2026'; CenterFooter = 'Änderungen vorbehalten'; RightFooter = 'Seite &P von &N' }
}

$sheet = New-Sheet $book 'Termine'
Style $sheet.Cells @{ font = 'Trebuchet MS'; size = 11 }
Widths $sheet A 34, 24, 24, 10, 18
$rows = @(
    @('Anlass', 'Von', 'Bis', 'Tage', 'Kosten je Kind'), @('Beginn des 2. Halbjahrs', [DateTime]::new(2027, 2, 1), '', '', ''), @('Winterferien', [DateTime]::new(2027, 2, 15), [DateTime]::new(2027, 2, 19), '=C5-B5+1', ''),
    @('Klassenfahrt 8b, Jugendherberge', [DateTime]::new(2027, 3, 8), [DateTime]::new(2027, 3, 12), '=C6-B6+1', 214.5), @('Osterferien', [DateTime]::new(2027, 3, 22), [DateTime]::new(2027, 4, 2), '=C7-B7+1', ''),
    @('Bundesjugendspiele', [DateTime]::new(2027, 5, 20), '', '', 3), @('Elternsprechtag', [DateTime]::new(2027, 4, 22), '', '', ''), @('Theaterbesuch 9c', [DateTime]::new(2027, 6, 9), '', '', 12.5),
    @('Zeugnisse und Sommerfest', [DateTime]::new(2027, 7, 14), '', '', 1250.75))
Put $sheet 'A1' @(, @('Termine im 2. Halbjahr'))
Put $sheet 'A3' $rows
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = $blue }
Style $sheet.Range('A3:E3') @{ bold = $true; fill = $blue; color = (Rgb 255 255 255) }
Style $sheet.Range('B4:C11') @{ format = '[$-407]ddd, d. mmm yyyy'; across = 'Left' }
Style $sheet.Range('E4:E11') @{ format = '_-* #,##0.00\ [$€-407]_-;-* #,##0.00\ [$€-407]_-;_-* "-"??\ [$€-407]_-;_-@_-' }
Border $sheet.Range('A3:E11') 'InsideH', 'Bottom' 'Thin' (Rgb 160 160 160)
Page $sheet @{ landscape = $true; margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; RightFooter = 'Seite &P von &N' }
