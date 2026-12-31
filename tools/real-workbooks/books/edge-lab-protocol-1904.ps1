# A laboratory protocol in the calendar that begins in 1904: hours below zero, runs over midnight, very small and very large.
param($book, $pictures)

$book.Date1904 = $true
$ink = Rgb 70 40 100
$band = Rgb 238 232 245
$white = Rgb 255 255 255
$grey = Rgb 125 120 135
$dice = @{ state = 1904 }

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Protocol'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Verdana'; size = 8.5 }
Widths $sheet A 3.5, 16, 11, 11, 11, 11, 12, 13, 10

Style $sheet.Range('A1:G2') @{ merge = $true; size = 17; bold = $true; color = $ink; down = 'Center'; wrap = $true; height = 27 }
$sheet.Range('A1').Value2 = "Calibration of the balances`nNight shift, room K-12"
$sheet.Range('A1').Characters(29, 24).Font.Size = 9
$sheet.Range('A1').Characters(29, 24).Font.Bold = $false
Style $sheet.Range('H1:I2') @{ merge = $true; format = '"No "000\-000'; size = 13; across = 'Center'; down = 'Center'; turn = 12 }
$sheet.Range('H1').Value2 = 90417
Border $sheet.Range('H1:I2') 'Left', 'Right', 'Top', 'Bottom' 'Thick' $ink

Put $sheet 'A4' @(@('', 'What', 'Begin', 'End', 'Took', 'Planned', 'Ahead', 'Room, °C', 'by'),
    @(1, 'Warming up', '=DATE(2027,1,15)+TIME(21,40,0)', '=DATE(2027,1,15)+TIME(23,5,30)', '=D5-C5', '=TIME(1,30,0)', '=F5-E5', 20.05, 'ab'),
    @(2, 'Zero point', '=D5', '=C6+TIME(0,48,12)', '=D6-C6', '=TIME(0,40,0)', '=F6-E6', 19.95, 'ab'),
    @(3, 'Over midnight', '=D6', '=C7+TIME(3,59,59)', '=D7-C7', '=TIME(2,0,0)', '=F7-E7', 21, 'cd'),
    @(4, 'Endurance', '=D7', '=C8+2.75', '=D8-C8', '=3', '=F8-E8', -40, 'cd'),
    @(5, 'Repeated', '=D8', '=C9+TIME(0,0,1)/8', '=D9-C9', '=TIME(0,0,1)', '=F9-E9', 0, 'ef'),
    @(6, 'Not finished', '=D9', '', '=D10-C10', 1, '=F10-E10', '', 'ef'),
    @('', 'Sum', '', '', '=SUM(E5:E9)', '=SUM(F5:F9)', '=SUM(G5:G9)', '=AVERAGE(H5:H9)', ''))
Style $sheet.Range('C5:D10') @{ format = 'd.m.yy hh:mm' }
Style $sheet.Range('E5:F11') @{ format = '[h]:mm:ss' }
Style $sheet.Range('G5:G11') @{ format = '[h]:mm:ss;[Red]-[h]:mm:ss' }
Style $sheet.Range('E9') @{ format = 's.000" s"' }
Style $sheet.Range('G9') @{ format = '[ss].00;[Red]-[ss].00' }
Style $sheet.Range('G10') @{ format = 'h:mm' }
Style $sheet.Range('H5:H11') @{ format = '+0.00" °C";[Color5]−0.00" °C";"±0 °C"' }
Style $sheet.Range('A5:A10') @{ format = '0"."'; across = 'Center' }
Style $sheet.Range('A4:I4') @{ bold = $true; fill = $ink; color = $white; across = 'Center'; height = 20; down = 'Center' }
Style $sheet.Range('A11:I11') @{ bold = $true; fill = $band }
Style $sheet.Range('I5:I10') @{ font = 'Courier New'; across = 'Center' }
$sheet.Range('I5:I10').Font.Superscript = $true
Border $sheet.Range('A4:I11') 'Grid' 'Hair' $grey
Border $sheet.Range('A11:I11') 'Top' 'Medium' $ink

$sheet.Range('A13').Value2 = 'Days of the calendar that begins in 1904'
Style $sheet.Range('A13') @{ bold = $true; size = 11; color = $ink }
Put $sheet 'B14' @(@('Number', 0, 0.5, 1, 58, 59, 60, -1), @('ISO', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'), @('In words', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'),
    @('Weekday', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'), @('Hours', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'), @('Era', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'), @('Buddhist', '=C$14', '=D$14', '=E$14', '=F$14', '=G$14', '=H$14', '=I$14'))
$formats = 'General', 'yyyy-mm-dd', '[$-407]d. mmmm yy', '[$-40C]dddd', '[hh]:mm', '[$-411]ge.m.d', '[$-41E]d mmm bbbb'
for ($at = 0; $at -lt 7; $at++) { Style $sheet.Range("C$(14 + $at):I$(14 + $at)") @{ format = $formats[$at]; across = 'Right'; size = 7.5 } }
Style $sheet.Range('B14:I14') @{ bold = $true; fill = $band }
Border $sheet.Range('B14:I20') 'Grid' 'Hair' $grey

$sheet.Range('A22').Value2 = 'Constants, and what they were measured with'
Style $sheet.Range('A22') @{ bold = $true; size = 11; color = $ink }
$constants = @(@('Speed of light', 299792458, '#,##0" m/s"'), @('Charge of the electron', -1.602176634e-19, '0.000000000E+00" C"'), @('Avogadro', 6.02214076e23, '0.00000000E+00" /mol"'), @('Planck', 6.62607015e-34, '##0.000E+0" J·s"'), @('Planck, longer', 1.616255e-35, '0.0000000000000E+000'),
    @('Fine structure', 0.0072973525693, '# ???/???'), @('Pressure', 101325, '###0.0E+0" Pa"'), @('pH', 7.4, '0.0?'), @('Dilution', 0.000125, '#/????'), @('Dilution, fixed', 0.000125, '0/8000'), @('Resistance', 4700, '0.0,"k"'), @('Lost', 'below the limit', '0.00;-0.00;0;"» "@" «"'))
$rows = @()
for ($at = 0; $at -lt 12; $at++) { $rows += , @(($at + 1), $constants[$at][0], '', $constants[$at][1], '', '', ('=IF(ISNUMBER(D{0}),1/D{0},"–")' -f (23 + $at))) }
Put $sheet 'A23' $rows
for ($at = 0; $at -lt 12; $at++) {
    $row = 23 + $at
    Style $sheet.Range("D$($row):F$row") @{ merge = $true; format = $constants[$at][2]; across = 'Right'; font = 'Courier New'; size = 9 }
    Style $sheet.Range("G$($row):H$row") @{ merge = $true; across = 'Right' }
}
Style $sheet.Range('G23:G34') @{ format = 'General' }
Border $sheet.Range('A23:I34') 'InsideH', 'Top', 'Bottom' 'Hair' $grey
Style $sheet.Range('I23:I34') @{ merge = $true; turn = 90; across = 'Center'; down = 'Center'; fill = $band; bold = $true }
$sheet.Range('I23').Value2 = 'the reciprocal'
Page $sheet @{ margins = 1.3, 2, 1.3, 1.8, 0.8, 0.8; LeftHeader = '&"Verdana,Bold"&9Laboratory protocol'; RightHeader = '&9K-12 / 0417'; CenterFooter = '&8&P of &N'; fit = 1, 0 }

# ---------------------------------------------------------------- Readings over three nights, with a chart over time
$data = New-Sheet $book 'Readings'
Style $data.Cells @{ font = 'Verdana'; size = 8 }
Widths $data A 17, 13, 13, 12, 9, 9, 3, 13, 13
Put $data 'A1' @(@('Readings, every twenty minutes'), @('When', 'Mass, g', 'Drift, µg', 'Relative', 'Fraction', 'Since start'))
$rows = @()
$mass = 100.0
for ($at = 0; $at -lt 96; $at++) {
    $drift = (Roll $dice -900 1000) / 7.0
    $row = 3 + $at
    $rows += , @(($at -eq 0 ? '=Protocol!C5' : "=A$($row - 1)+TIME(0,20,0)"), ($at -eq 41 ? '=NA()' : ($mass + $drift / 1e6)), $drift, "=C$row/1000000/100", "=C$row/1000", "=A$row-A`$51")
}
Put $data 'A3' $rows
Style $data.Range('A1') @{ size = 14; bold = $true; color = $ink; height = 24 }
Style $data.Range('A2:F2') @{ bold = $true; fill = $ink; color = $white; across = 'Right' }
Style $data.Range('A3:A98') @{ format = '[$-809]ddd d mmm, hh:mm;@'; across = 'Left' }
Style $data.Range('B3:B98') @{ format = '0.000 000 0' }
Style $data.Range('C3:C98') @{ format = '* +0.0?;[Red]* -0.0?;* 0.0?' }
Style $data.Range('D3:D98') @{ format = '0.0E+0;[Red]-0.0E+0' }
Style $data.Range('E3:E98') @{ format = '# ?/16;[Red]-# ?/16' }
Style $data.Range('F3:F98') @{ format = '[h]:mm' }
Border $data.Range('A3:F98') 'InsideH' 'Hair' $grey
$scale = $data.Range('C3:C98').FormatConditions.AddDatabar()
$scale.BarColor.Color = (Rgb 170 140 210)
$chart = Chart $data 'H2:N22' 74 $data.Range('A3:B98') 'Mass over the night'
$chart.HasLegend = $false
$chart.Axes(1).TickLabels.NumberFormat = 'd.m. hh:mm'
$chart.Axes(1).TickLabels.Orientation = 45
$chart.Axes(2).TickLabels.NumberFormat = '0.0000000'
$days = Chart $data 'H24:N42' 51 $data.Range('A3:A5,C3:C5') 'Drift of the first hour'
$days.HasLegend = $false
Page $data @{ landscape = $true; margins = 1.2, 1.6, 1.2, 1.4, 0.7, 0.6; rows = '$1:$2'; CenterFooter = '&8&P of &N'; fit = 1, 0 }
