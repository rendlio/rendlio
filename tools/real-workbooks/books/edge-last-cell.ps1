# A duty list of one page, with a word somebody left in the very last cell of the sheet. The print area says what belongs on paper.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1); $sheet.Name = 'Duty'
$dice = @{ state = 5 }
$rows = @(, @('Day', 'Early', 'Late', 'Night', 'Hours'))
for ($day = 0; $day -lt 31; $day++) { $rows += , @([DateTime]::new(2026, 5, 1).AddDays($day), (Pick $dice 'Aas', 'Berg', 'Crane'), (Pick $dice 'Dahl', 'Ek', 'Falk'), (Pick $dice 'Holm', 'Ihle', ''), "=COUNTA(B$($day + 2):D$($day + 2))*8") }
Put $sheet 'A1' $rows
Style $sheet.Range('A1:E1') @{ bold = $true; fill = (Rgb 12 68 92); color = (Rgb 255 255 255) }
Style $sheet.Range('A2:A32') @{ format = 'ddd d mmm'; across = 'Left' }
Border $sheet.Range('A1:E32') 'Grid' 'Thin' (Rgb 150 170 180)
Widths $sheet A 14, 14, 14, 14, 9
Rule $sheet 'A2:E32' '=WEEKDAY($A2,2)>5' @{ fill = (Rgb 244 230 200) }
Put $sheet 'XFD1048576' @(, @('left here by mistake'))
Page $sheet @{ margins = 2, 2, 2, 2, 1, 1; area = 'A1:E32'; centered = $true; CenterHeader = 'Duty list, May 2026' }
