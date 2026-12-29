# Minutes of a meeting: long wrapped text, rows that grew with it, bold words inside a cell, decisions and tasks.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Minutes'
$book.Application.ActiveWindow.DisplayGridlines = $false
$plum = Rgb 95 50 90
Style $sheet.Cells @{ font = 'Garamond'; size = 12 }
Widths $sheet A 6, 66, 15, 13

Put $sheet 'A1' @(@('Minutes of the general meeting'), @('Bramblewick Allotment Society'))
Style $sheet.Range('A1:D1') @{ merge = $true; size = 26; bold = $true; color = $plum }
Style $sheet.Range('A2:D2') @{ merge = $true; size = 14; italic = $true }
Put $sheet 'A4' @(
    @('When', 'Friday, 13 November 2026, 7.00 pm to 9.20 pm'), @('Where', 'Clubhouse, large room'), @('In the chair', 'A. Alder'), @('Minutes', 'B. Birch'),
    @('Present', '47 members of 82, of whom 44 may vote; three guests from the neighbouring society'), @('Apologies', 'C. Cedar, D. Dogwood, E. Elm, F. Fir'))
$sheet.Columns.Item(1).ColumnWidth = 12
Style $sheet.Range('A4:A9') @{ bold = $true; down = 'Top' }
Style $sheet.Range('B4:B9') @{ wrap = $true }

$items = @(
    @('1', 'Welcome', "The chair opens the meeting at 7.00 pm and welcomes everybody. The invitation went out on 23 October, in time and with the agenda. Nobody objects to the agenda. The meeting can take decisions because more than a third of the members are present.", '', ''),
    @('2', 'Report of the board', "It was a dry year. Between May and August the society used 1,840 m³ of water, a quarter more than in the year before, and twice the pressure in the upper rows was too low to water in the evening. The board has asked the waterworks for a second connection; the answer is expected in January.`n`nSix plots changed hands. The waiting list now has 31 names, the longest anybody has waited is four years. The summer party brought in 1,260, which goes into the fund for the playground.", '', ''),
    @('3', 'Accounts and audit', "The treasurer explains the accounts, which were sent round beforehand. Income was 24,310 and spending 22,875, so that 1,435 are left over. The largest item was the roof of the clubhouse with 7,900. The auditors have checked every receipt and found one of them booked twice; that has been put right. They propose to discharge the board.", 'Board discharged: 41 for, none against, 3 abstentions', ''),
    @('4', 'Fee for 2027', "The board proposes to raise the yearly fee from 145 to 160 because water and insurance have both become dearer. In the discussion several members ask for a lower fee for those with a small pension. After a break of ten minutes the board changes its proposal: 160 for everybody, and on request 120 for members who receive housing benefit or a basic pension. The request goes to the treasurer in confidence and need not be explained at a meeting.", 'Accepted as changed: 38 for, 5 against, 1 abstention', '1 January 2027'),
    @('5', 'Water: tanks and hours', "Three proposals are on the table: a tank of 10 m³ behind the clubhouse, watering by row on fixed days, and a ban on lawn sprinklers. The first costs about 6,400, of which the town may pay a half. The second is unpopular with those who work shifts. The third finds broad agreement, except that newly sown lawn should be allowed for three weeks.", 'Tank: the board asks for three quotes. Sprinklers: not allowed from 1 May 2027. Fixed days: rejected, 12 for, 29 against', '1 May 2027'),
    @('6', 'Election of the auditors', "F. Fir has been an auditor for six years and does not stand again. The meeting thanks F. Fir with applause and a basket of quinces. G. Gorse and H. Hazel are proposed; both accept.", 'G. Gorse and H. Hazel elected, all in favour', ''),
    @('7', 'Other business', "• The gate by the stream does not close by itself. Whoever goes through it last shuts it.`n• The shredder may be borrowed again from March; there is a list in the clubhouse.`n• Potato blight: please do not put affected plants on the common compost heap.`n• The next work days are 20 March and 25 September 2027, from 9 am, with lunch.", '', ''))

$rows = @(, @('Item', 'Discussion', 'Decision', 'From'))
foreach ($item in $items) { $rows += , @("'$($item[0])", "$($item[1])`n$($item[2])", $item[3], $item[4]) }
Put $sheet 'A11' $rows
$last = 11 + $items.Count
Style $sheet.Range('A11:D11') @{ bold = $true; fill = $plum; color = (Rgb 255 255 255) }
Style $sheet.Range("A12:D$last") @{ wrap = $true; down = 'Top' }
Style $sheet.Range("A12:A$last") @{ across = 'Center'; bold = $true; size = 14 }
Style $sheet.Range("C12:D$last") @{ size = 10 }
for ($at = 0; $at -lt $items.Count; $at++) {
    $title = $sheet.Range("B$(12 + $at)").Characters(1, $items[$at][1].Length)
    $title.Font.Bold = $true
    $title.Font.Color = $plum
}
Border $sheet.Range("A11:D$last") 'InsideH', 'Bottom' 'Thin' (Rgb 190 170 188)
[void] $sheet.Range("A4:D$last").Rows.AutoFit()

$row = $last + 2
$tasks = @(, @('No.', 'What is to be done', 'Who', 'By'))
$tasks += , @(1, 'Three quotes for a tank of 10 m³, with the foundation', 'Board', [DateTime]::new(2027, 1, 31))
$tasks += , @(2, 'Ask the town for half of the cost; the form is on its website', 'A. Alder', [DateTime]::new(2027, 2, 15))
$tasks += , @(3, 'Write to all members about the new fee and the reduced one', 'Treasurer', [DateTime]::new(2026, 12, 10))
$tasks += , @(4, 'Repair the gate by the stream', 'I. Ivy', [DateTime]::new(2026, 12, 1))
$tasks += , @(5, 'New notice for the shredder, with a drawing', 'H. Hazel', [DateTime]::new(2027, 3, 1))
Put $sheet "A$row" @(, @('Tasks'))
Style $sheet.Range("A$row") @{ size = 16; bold = $true; color = $plum }
Put $sheet "A$($row + 1)" $tasks
Style $sheet.Range("A$($row + 1):D$($row + 1)") @{ bold = $true; fill = (Rgb 235 225 234) }
Style $sheet.Range("D$($row + 2):D$($row + 6)") @{ format = 'd mmm yyyy'; across = 'Left' }
Style $sheet.Range("A$($row + 1):A$($row + 6)") @{ across = 'Center' }
Border $sheet.Range("A$($row + 1):D$($row + 6)") 'Grid' 'Hair' (Rgb 95 50 90)
Put $sheet "A$($row + 10)" @(, @('In the chair', '', 'Minutes'))
Border $sheet.Range("A$($row + 10):B$($row + 10)") 'Top' 'Thin'
Border $sheet.Range("C$($row + 10):D$($row + 10)") 'Top' 'Thin'

Page $sheet @{ margins = 2.2, 2, 1.8, 2, 0.9, 0.9; fit = 1, 0; LeftHeader = '&"Garamond,Italic"General meeting, 13 November 2026'; CenterFooter = '&"Garamond,Regular"- &P -' }
