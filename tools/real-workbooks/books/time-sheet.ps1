# A time sheet for a month: clock times, breaks, hours over midnight, overtime, weekends shaded, signatures.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$book.Application.ActiveWindow.DisplayGridlines = $false
$dice = @{ state = 1129 }
$months = @(@('October', 10, 31), @('November', 11, 30))
foreach ($month in $months) {
    if ($month[1] -ne 10) { $sheet = New-Sheet $book $month[0] }
    $sheet.Name = $month[0]
    Style $sheet.Cells @{ font = 'Verdana'; size = 8 }
    Widths $sheet A 12, 6, 8.5, 8.5, 8.5, 8.5, 8.5, 9.5, 28

    Put $sheet 'A1' @(@('Time sheet', '', '', '', '', '', '', ''), @(''), @('Name', '', 'C. Cedar', '', '', 'Month', '', [DateTime]::new(2026, $month[1], 1)), @('Department', '', 'Repairs', '', '', 'Hours a day', '', '=8/24'))
    Style $sheet.Range('A1:I1') @{ merge = $true; size = 16; bold = $true; across = 'Center'; fill = (Rgb 64 64 64); color = (Rgb 255 255 255); height = 28; down = 'Center' }
    Style $sheet.Range('A3:A4') @{ bold = $true }
    Style $sheet.Range('F3:F4') @{ bold = $true }
    Style $sheet.Range('H3') @{ format = 'mmmm yyyy'; across = 'Left' }
    Style $sheet.Range('H4') @{ format = 'h:mm'; across = 'Left' }
    foreach ($field in 'C3:D3', 'C4:D4', 'H3:I3', 'H4:I4') { Style $sheet.Range($field) @{ merge = $true }; Border $sheet.Range($field) 'Bottom' 'Thin' }

    $rows = @(, @('Date', 'Day', 'From', 'To', 'Break', 'Hours', 'Target', 'Over', 'Remark'))
    for ($day = 1; $day -le $month[2]; $day++) {
        $row = 6 + $day
        $date = [DateTime]::new(2026, $month[1], $day)
        $free = $date.DayOfWeek -in 'Saturday', 'Sunday'
        $from = $to = $break = $note = ''
        if (-not $free) {
            $from = (450 + 5 * (Roll $dice 0 12)) / 1440.0
            $to = (980 + 5 * (Roll $dice 0 18)) / 1440.0
            $break = (Pick $dice 30, 30, 45, 60) / 1440.0
            switch (Roll $dice 1 16) {
                1 { $from = $to = $break = ''; $note = 'Holiday' }
                2 { $from = 1320 / 1440.0; $to = 330 / 1440.0; $break = 45 / 1440.0; $note = 'Night shift' }
                3 { $note = 'Training in the afternoon' }
            }
        }
        $rows += , @($date, "=TEXT(A$row,`"ddd`")", $from, $to, $break, "=IF(OR(C$row=`"`",D$row=`"`"),0,MOD(D$row-C$row,1)-E$row)", ($free -or $note -eq 'Holiday' ? 0 : '=$H$4'), "=F$row-G$row", $note)
    }
    Put $sheet 'A6' $rows
    $last = 6 + $month[2]
    $sum = $last + 1
    Put $sheet "A$sum" @(, @('Total', '', '', '', "=SUM(E7:E$last)", "=SUM(F7:F$last)", "=SUM(G7:G$last)", "=IF(F$sum>=G$sum,TEXT(F$sum-G$sum,`"[h]:mm`"),`"-`"&TEXT(G$sum-F$sum,`"[h]:mm`"))", ''))
    Style $sheet.Range("A7:A$last") @{ format = 'dd mmm yyyy'; across = 'Left' }
    Style $sheet.Range("C7:E$last") @{ format = 'h:mm;;'; across = 'Center' }
    Style $sheet.Range("F7:G$last") @{ format = 'h:mm;;"-"'; across = 'Right' }
    $sheet.Range("H7:H$last").Formula = '=IF(F7>=G7,F7-G7,0)'
    Style $sheet.Range("H7:H$last") @{ format = '[h]:mm;;'; across = 'Right' }
    Style $sheet.Range("E$($sum):G$sum") @{ format = '[h]:mm' }
    Style $sheet.Range("H$sum") @{ across = 'Right' }
    Style $sheet.Range("I7:I$last") @{ indent = 1; italic = $true }
    Style $sheet.Range('A6:I6') @{ bold = $true; fill = (Rgb 217 217 217); across = 'Center'; wrap = $true }
    Style $sheet.Range("A$($sum):I$sum") @{ bold = $true; fill = (Rgb 217 217 217) }
    Border $sheet.Range("A6:I$sum") 'Grid' 'Thin' (Rgb 128 128 128)
    Border $sheet.Range("A6:I$sum") 'Left', 'Right', 'Top', 'Bottom' 'Medium'
    Rule $sheet "A7:I$last" '=WEEKDAY($A7,2)>5' @{ fill = (Rgb 235 235 235); color = (Rgb 128 128 128) }
    Rule $sheet "A7:I$last" '=$I7="Holiday"' @{ fill = (Rgb 226 239 218) }

    $sign = $sum + 4
    Put $sheet "A$sign" @(, @('Date, employee', '', '', '', '', 'Date, head of department'))
    Border $sheet.Range("A$($sign):D$sign") 'Top' 'Thin'
    Border $sheet.Range("F$($sign):I$sign") 'Top' 'Thin'
    Style $sheet.Range("A$($sign):I$sign") @{ size = 7 }
    Page $sheet @{ margins = 1.8, 1.8, 1.5, 1.5, 0.8, 0.8; centered = $true; fit = 1, 1; area = "A1:I$sign"; LeftFooter = 'Hand in by the 3rd of the next month'; RightFooter = '&A' }
}
