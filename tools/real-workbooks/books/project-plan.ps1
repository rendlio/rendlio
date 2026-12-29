# A project plan. The bars, the weekends and the line for the reporting day are conditional formatting.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Plan'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Calibri'; size = 10 }
Widths $sheet A (@(4.5, 34, 14, 9, 9, 6, 7) + @(2.4) * 84)

Put $sheet 'A1' @(@('Moving the library to the old mill'), @(''), @(''))
Put $sheet 'B2' @(@('Start of the project', [DateTime]::new(2026, 3, 2)), @('Reporting day', [DateTime]::new(2026, 4, 15)))
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = (Rgb 68 84 106) }
Style $sheet.Range('C2:C3') @{ format = 'd mmm yyyy'; across = 'Left'; bold = $true }

$tasks = @(
    @('1', 'Preparation', '', 0, 0, 0), @('1.1', 'Contract with the owner', 'Alder', 0, 9, 1), @('1.2', 'Plans and permits', 'Birch', 4, 24, 1), @('1.3', 'Quotes from three builders', 'Birch', 14, 14, 1),
    @('2', 'Building work', '', 0, 0, 0), @('2.1', 'Floors and walls', 'Firm A', 29, 18, 0.7), @('2.2', 'Electricity and light', 'Firm B', 36, 16, 0.4), @('2.3', 'Heating', 'Firm C', 38, 11, 0.25), @('2.4', 'Painting', 'Firm A', 50, 10, 0), @('2.5', 'Shelves, 640 m', 'Firm D', 57, 9, 0),
    @('3', 'Moving', '', 0, 0, 0), @('3.1', 'Sorting out and counting', 'Cedar', 21, 35, 0.5), @('3.2', 'Packing 41,000 books', 'Volunteers', 56, 12, 0), @('3.3', 'Transport', 'Firm E', 66, 4, 0), @('3.4', 'Unpacking and shelving', 'Volunteers', 68, 10, 0),
    @('4', 'Opening', '', 0, 0, 0), @('4.1', 'Invitations and press', 'Dogwood', 49, 14, 0), @('4.2', 'Trial week', 'Everybody', 75, 5, 0), @('4.3', 'Opening day', 'Everybody', 82, 1, 0))
$rows = @(, @('No.', 'Task', 'Who', 'Start', 'End', 'Days', 'Done'))
$heads = @()
for ($at = 0; $at -lt $tasks.Count; $at++) {
    $row = 7 + $at
    $task = $tasks[$at]
    if ($task[4] -eq 0) {
        $to = $row + 1
        while ($to - 7 -lt $tasks.Count -and $tasks[$to - 7][4] -ne 0) { $to++ }
        $heads += $row
        $rows += , @("'$($task[0])", $task[1], '', "=MIN(D$($row + 1):D$($to - 1))", "=MAX(E$($row + 1):E$($to - 1))", "=E$row-D$row+1", "=SUMPRODUCT(F$($row + 1):F$($to - 1),G$($row + 1):G$($to - 1))/SUM(F$($row + 1):F$($to - 1))")
    }
    else { $rows += , @("'$($task[0])", $task[1], $task[2], "=`$C`$2+$($task[3])", "=D$row+F$row-1", $task[4], $task[5]) }
}
Put $sheet 'A6' $rows
$last = 6 + $tasks.Count

$letters = 0..83 | ForEach-Object { ($sheet.Cells.Item(6, 8 + $_).Address($false, $false)) -replace '[0-9]' }
$end = $letters[83]
$sheet.Range('H6').Formula = '=$C$2'
$sheet.Range("I6:$($end)6").Formula = '=H6+1'
for ($week = 0; $week -lt 12; $week++) {
    $from = $letters[7 * $week]; $to = $letters[7 * $week + 6]
    $sheet.Range("$($from)4").Formula = "=$($from)6"
    $sheet.Range("$($from)5").Formula = "=`"Week `"&ISOWEEKNUM($($from)6)"
    foreach ($row in 4, 5) { Style $sheet.Range("$from$($row):$to$row") @{ merge = $true; across = 'Center' } }
    Border $sheet.Range("$($from)4:$to$last") 'Left' 'Thin' (Rgb 191 191 191)
}
Style $sheet.Range("H4:$($end)4") @{ format = 'd mmm yyyy'; size = 8 }
Style $sheet.Range("H5:$($end)5") @{ size = 8; bold = $true; fill = (Rgb 217 226 243) }
Style $sheet.Range("H6:$($end)6") @{ format = 'd'; size = 7; across = 'Center' }
Style $sheet.Range('A6:G6') @{ bold = $true; fill = (Rgb 68 84 106); color = (Rgb 255 255 255) }
Style $sheet.Range("D7:E$last") @{ format = 'dd/mm/yy'; across = 'Center'; size = 9 }
Style $sheet.Range("F7:F$last") @{ across = 'Center' }
Style $sheet.Range("G7:G$last") @{ format = '0%' }
foreach ($head in $heads) { Style $sheet.Range("A$($head):G$head") @{ bold = $true; fill = (Rgb 237 237 237) } }
foreach ($row in 7..$last | Where-Object { $_ -notin $heads }) { Style $sheet.Range("B$row") @{ indent = 1 } }
Border $sheet.Range("A6:$end$last") 'InsideH', 'Bottom', 'Top' 'Hair' (Rgb 166 166 166)
Style $sheet.Range("A7:A$last") @{ height = 17 }

$area = "H7:$end$last"
Rule $sheet $area '=H$6=$C$3' @{ left = (Rgb 192 0 0) }
Rule $sheet $area '=AND($C7="",H$6>=$D7,H$6<=$E7)' @{ fill = (Rgb 68 84 106); stop = $true }
Rule $sheet $area '=AND(H$6>=$D7,H$6<$D7+$F7*$G7)' @{ fill = (Rgb 84 130 53); stop = $true }
Rule $sheet $area '=AND(H$6>=$D7,H$6<=$E7)' @{ fill = (Rgb 169 208 142); stop = $true }
Rule $sheet $area '=WEEKDAY(H$6,2)>5' @{ fill = (Rgb 242 242 242) }
Rule $sheet "A7:G$last" '=AND($E7<$C$3,$G7<1)' @{ color = (Rgb 192 0 0); bold = $true }
$bars = $sheet.Range("G7:G$last").FormatConditions.AddDatabar()
$bars.BarColor.Color = (Rgb 155 194 230)
[void] $bars.MinPoint.Modify(0, 0)
[void] $bars.MaxPoint.Modify(0, 1)

Page $sheet @{ landscape = $true; paper = 'A3'; margins = 1.2, 1.6, 1.2, 1.4, 0.7, 0.6; fit = 1, 1; columns = '$A:$G'; LeftFooter = 'Bramblewick library'; CenterFooter = 'Bars: green done, light green to do'; RightFooter = 'Printed page &P of &N' }

$sheet = New-Sheet $book 'Risks'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Widths $sheet A 5, 44, 12, 12, 10, 46
Put $sheet 'A1' @(, @('Risks'))
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = (Rgb 68 84 106) }
$risks = @(
    @('The permit takes longer than eight weeks', 3, 4, 'Ask for a first answer in writing; keep the old rooms until the end of July'), @('Damp in the north wall', 2, 5, 'Measure before the floor is laid; reserve of 9,000 in the budget'),
    @('Too few volunteers in the packing week', 3, 3, 'Ask the school and both clubs; one firm on call'), @('Shelves arrive late', 2, 3, 'Fixed date in the contract, 1 % for each week'),
    @('Books get lost or mixed up', 2, 4, 'Number every box and note the shelf; two people count'), @('Costs go more than 10 % over the budget', 2, 4, 'Report to the board every month'))
$rows = @(, @('No.', 'What may happen', 'How likely', 'How bad', 'Points', 'What we do'))
for ($at = 0; $at -lt $risks.Count; $at++) { $rows += , @(($at + 1), $risks[$at][0], $risks[$at][1], $risks[$at][2], "=C$(4 + $at)*D$(4 + $at)", $risks[$at][3]) }
Put $sheet 'A3' $rows
Style $sheet.Range('A3:F3') @{ bold = $true; fill = (Rgb 68 84 106); color = (Rgb 255 255 255) }
Style $sheet.Range('A4:F9') @{ wrap = $true; down = 'Center' }
Style $sheet.Range('C3:E9') @{ across = 'Center' }
Border $sheet.Range('A3:F9') 'Grid' 'Thin' (Rgb 166 166 166)
$scale = $sheet.Range('E4:E9').FormatConditions.AddColorScale(3)
$scale.ColorScaleCriteria.Item(1).FormatColor.Color = (Rgb 99 190 123)
$scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 255 235 132)
$scale.ColorScaleCriteria.Item(3).FormatColor.Color = (Rgb 248 105 107)
Page $sheet @{ landscape = $true; margins = 1.5, 1.8, 1.5, 1.5, 0.8, 0.8; centered = $true; fit = 1, 0; RightFooter = 'Page &P of &N' }
