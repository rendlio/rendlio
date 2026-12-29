# A plan for the wall: the whole year on one landscape page of A3, holidays and duties by colour and letter.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Year 2027'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Century Gothic'; size = 9 }
$widths = @(4)
for ($month = 0; $month -lt 12; $month++) { $widths += 3.2, 4, 12 }
Widths $sheet A $widths
$dice = @{ state = 365 }
$head = Rgb 0 90 120

Put $sheet 'B1' @(, @('Year planner 2027'))
Style $sheet.Range('B1') @{ size = 30; bold = $true; color = $head }
$sheet.Rows.Item(1).RowHeight = 44
$sheet.Range('A3').Value2 = 2027
$sheet.Range('A3').Font.Color = (Rgb 255 255 255)

$fixed = @{
    '1-1' = 'New Year'; '3-26' = 'Good Friday'; '3-29' = 'Easter Monday'; '5-1' = 'Labour Day'; '5-6' = 'Ascension'; '5-17' = 'Whit Monday'
    '12-24' = 'Christmas Eve'; '12-25' = 'Christmas'; '12-26' = 'Boxing Day'; '12-31' = "New Year's Eve"
}
$duties = 'Stocktaking', 'Board', 'Fire drill', 'Training', 'Trade fair', 'Audit', 'Team day', 'Window cleaning', 'Reports due'
for ($month = 1; $month -le 12; $month++) {
    $first = 2 + 3 * ($month - 1)
    $days = [DateTime]::DaysInMonth(2027, $month)
    $top = $sheet.Cells.Item(3, $first)
    $top.Formula = "=DATE(`$A`$3,$month,1)"
    $title = $sheet.Range($sheet.Cells.Item(3, $first), $sheet.Cells.Item(3, $first + 2))
    Style $title @{ merge = $true; format = 'mmmm'; bold = $true; size = 13; across = 'Center'; down = 'Center'; fill = $head; color = (Rgb 255 255 255); height = 24 }
    $rows = @()
    for ($day = 1; $day -le $days; $day++) {
        $date = [DateTime]::new(2027, $month, $day)
        $note = $fixed["$month-$day"] ?? ($date.DayOfWeek -notin 'Saturday', 'Sunday' -and (Roll $dice 1 12) -eq 1 ? (Pick $dice $duties) : '')
        if ($date.DayOfWeek -eq 'Monday' -and -not $note) { $note = "=`"Week `"&ISOWEEKNUM(DATE(`$A`$3,$month,$day))" }
        $rows += , @("=DATE(`$A`$3,$month,$day)", "=TEXT(DATE(`$A`$3,$month,$day),`"ddd`")", $note)
    }
    Put $sheet ($sheet.Cells.Item(4, $first).Address($false, $false)) $rows
    $block = $sheet.Range($sheet.Cells.Item(4, $first), $sheet.Cells.Item(34, $first + 2))
    Border $block 'InsideH' 'Hair' (Rgb 150 170 180)
    Border $block 'Left', 'Right', 'Bottom', 'Top' 'Thin' $head
    Style $block.Columns.Item(1) @{ format = 'd'; across = 'Right'; bold = $true }
    Style $block.Columns.Item(2) @{ size = 8; color = (Rgb 90 100 105) }
    Style $block.Columns.Item(3) @{ size = 8 }
    $from = $sheet.Cells.Item(4, $first).Address($false, $true)
    $noteAt = $sheet.Cells.Item(4, $first + 2).Address($false, $true)
    $range = $block.Address($false, $false)
    Rule $sheet $range "=AND($from<>`"`",ISNUMBER(MATCH($noteAt,`$B`$38:`$B`$47,0)))" @{ fill = (Rgb 248 203 173); stop = $true }
    Rule $sheet $range "=AND($from<>`"`",WEEKDAY($from,2)>5)" @{ fill = (Rgb 221 235 240); stop = $true }
    Rule $sheet $range "=AND($noteAt<>`"`",LEFT($noteAt,4)<>`"Week`")" @{ fill = (Rgb 255 242 204) }
}
Style $sheet.Range('A4:A34') @{ height = 17.5; down = 'Center' }
$sheet.Range('B4:AK34').VerticalAlignment = $AlignOf.Center

Put $sheet 'B36' @(, @('Holidays', '', '', '', 'Duties'))
Style $sheet.Range('B36:F36') @{ bold = $true; size = 11; color = $head }
Put $sheet 'B38' @($fixed.GetEnumerator() | Sort-Object { [int] ($_.Key -split '-')[0] * 100 + [int] ($_.Key -split '-')[1] } | ForEach-Object { , @($_.Value) })
Put $sheet 'F38' @($duties | ForEach-Object { , @($_) })
for ($at = 0; $at -lt $duties.Count; $at++) { $sheet.Range("I$(38 + $at)").Formula = "=COUNTIF(`$B`$4:`$AK`$34,F$(38 + $at))&`" times`"" }

Page $sheet @{ landscape = $true; paper = 'A3'; margins = 1, 1, 1, 1.2, 0.5, 0.5; area = 'A1:AK48'; fit = 1, 1; centered = $true; middle = $true; RightFooter = '&8Printed on &D' }
