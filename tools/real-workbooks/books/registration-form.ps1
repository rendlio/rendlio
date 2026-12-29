# A form to fill in by hand or on the screen: check boxes that are controls, boxes that are borders, a frame.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Registration'
$book.Application.ActiveWindow.DisplayGridlines = $false
$ink = Rgb 60 60 60
Style $sheet.Cells @{ font = 'Arial'; size = 10 }
Widths $sheet A (@(2.6) * 34)
Style $sheet.Range('1:60') @{ height = 14 }

function Field([string] $range, [string] $label, [string] $value = '') {
    $box = $sheet.Range($range)
    $box.Cells.Item(1, 1).Offset(-1, 0).Value2 = $label
    Style $box.Cells.Item(1, 1).Offset(-1, 0) @{ size = 7; color = (Rgb 100 100 100) }
    $box.Cells.Item(1, 1).Value2 = $value
    Style $box @{ merge = $true; indent = 1; down = 'Center'; height = 20 }
    Border $box 'Left', 'Right', 'Top', 'Bottom' 'Thin' $ink
}

function Heading([int] $row, [string] $text) {
    $sheet.Range("B$row").Value2 = $text
    Style $sheet.Range("B$($row):AG$row") @{ merge = $true; bold = $true; fill = (Rgb 217 217 217); size = 11; height = 18; down = 'Center' }
}

function Tick([string] $at, [string] $text, [bool] $on = $false) {
    $place = $sheet.Range($at)
    $shape = $sheet.Shapes.AddFormControl(1, $place.Left, $place.Top - 1, 150, 16)
    $shape.OLEFormat.Object.Caption = $text
    $shape.ControlFormat.Value = $on ? 1 : -4146
    $shape.OLEFormat.Object.Display3DShading = $false
}

$sheet.Range('B2').Value2 = 'Registration for the summer camp 2027'
Style $sheet.Range('B2:Y3') @{ merge = $true; size = 18; bold = $true; down = 'Center'; wrap = $true }
$sheet.Range('Z2').Value2 = 'Leave empty'
Style $sheet.Range('Z2:AG2') @{ merge = $true; size = 7; across = 'Center'; fill = (Rgb 235 235 235) }
Style $sheet.Range('Z3:AG3') @{ merge = $true; height = 24 }
Border $sheet.Range('Z2:AG3') 'Left', 'Right', 'Top', 'Bottom' 'Medium' $ink
$sheet.Range('B5').Value2 = 'Please fill in with capital letters and hand in by 30 April 2027. One form for each child.'
Style $sheet.Range('B5') @{ italic = $true; size = 9 }

Heading 7 '1. The child'
Field 'B10:P10' 'Family name' 'DOGWOOD'
Field 'R10:AG10' 'First name' 'ROBIN'
Field 'B13:H13' 'Date of birth' '14.05.2016'
Field 'J13:P13' 'Class' '5b'
Field 'R13:AG13' 'School' 'GREEN LANE SCHOOL'
$sheet.Range('B15').Value2 = 'Health insurance number'
Style $sheet.Range('B15') @{ size = 7; color = (Rgb 100 100 100) }
Style $sheet.Range('B16:N16') @{ height = 20; across = 'Center'; down = 'Center'; font = 'Courier New'; size = 12 }
Put $sheet 'B16' @(, @('X', 'X', '0', '0', '0', '0', '1', '2', '3', '4', '5', '6', '7'))
Border $sheet.Range('B16:N16') 'Grid' 'Thin' $ink

Heading 18 '2. The camp'
Tick 'B20' 'Week 1: 5 to 10 July' $true
Tick 'B21' 'Week 2: 12 to 17 July'
Tick 'B22' 'Week 3: 19 to 24 July' $true
Tick 'M20' 'Swimming' $true
Tick 'M21' 'Climbing'
Tick 'M22' 'Theatre' $true
Tick 'X20' 'Vegetarian' $true
Tick 'X21' 'No nuts'
Tick 'X22' 'No milk'
$rows = @(@('Fee for a week', '', '', '', '', '', '', '', '', '', 'Weeks', '', '', '', 'Second child', '', '', '', '', '', 'To pay'), @(185, '', '', '', '', '', '', '', '', '', 2, '', '', '', -0.1, '', '', '', '', '', '=ROUND(B25*L25*(1+P25),2)'))
Put $sheet 'B24' $rows
foreach ($part in 'B{0}:K{0}', 'L{0}:O{0}', 'P{0}:U{0}', 'V{0}:AG{0}') {
    foreach ($row in 24, 25) { Style $sheet.Range(($part -f $row)) @{ merge = $true; across = 'Center'; down = 'Center' } }
    Border $sheet.Range((($part -f 24) -replace ':.*') + ':' + (($part -f 25) -replace '.*:')) 'Left', 'Right', 'Top', 'Bottom', 'InsideH' 'Thin' $ink
}
Style $sheet.Range('B24:AG24') @{ size = 8; fill = (Rgb 242 242 242) }
Style $sheet.Range('B25:AG25') @{ height = 22; size = 12 }
Style $sheet.Range('B25') @{ format = '#,##0.00 "EUR"' }
Style $sheet.Range('P25') @{ format = '0 %' }
Style $sheet.Range('V25') @{ format = '#,##0.00 "EUR"'; bold = $true }

Heading 27 '3. Parents or guardians'
Field 'B30:P30' 'Name' 'D. DOGWOOD'
Field 'R30:AG30' 'Telephone, also in the evening' '+00 000 000 00 00'
Field 'B33:P33' 'Street and number' '7 ORCHARD LANE'
Field 'R33:U33' 'Postcode' '2040'
Field 'W33:AG33' 'Town' 'LITTLE EXAMPLETON'

Heading 35 '4. What we should know'
$sheet.Range('B37').Value2 = 'Illnesses, medicines, fears, or anything else that helps us to look after your child well:'
Style $sheet.Range('B37') @{ size = 8 }
foreach ($row in 39, 41, 43) { Border $sheet.Range("B$($row):AG$row") 'Bottom' 'Hair' $ink }

Heading 45 '5. Consent'
Tick 'B47' 'My child may swim and has the badge "Seahorse"' $true
Tick 'B48' 'Photographs of the group may be shown on the website'
Tick 'B49' 'I have read the rules of the camp and agree to them' $true
foreach ($shape in $sheet.Shapes) { if ($shape.Top -gt $sheet.Range('B46').Top) { $shape.Width = 380 } }
$sheet.Range('B54').Value2 = 'Place and date'
$sheet.Range('R54').Value2 = 'Signature'
Style $sheet.Range('B54:AG54') @{ size = 7 }
Border $sheet.Range('B54:O54') 'Top' 'Thin' $ink
Border $sheet.Range('R54:AG54') 'Top' 'Thin' $ink
Border $sheet.Range('A1:AH56') 'Left', 'Right', 'Top', 'Bottom' 'Thick' $ink

Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; area = 'A1:AH56'; fit = 1, 1; centered = $true; middle = $true; LeftFooter = '&8Form SC-1, version of December 2026'; RightFooter = '&8Page &P of &N' }
