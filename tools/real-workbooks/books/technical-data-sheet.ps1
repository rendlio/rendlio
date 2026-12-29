# A technical data sheet: a photograph and two drawings, merged cells, headings turned by 90 degrees.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'GP 40'
$book.Application.ActiveWindow.DisplayGridlines = $false
$navy = Rgb 22 59 92
$pale = Rgb 226 234 242
$white = Rgb 255 255 255
Style $sheet.Cells @{ font = 'Arial'; size = 9 }
Widths $sheet A 5, 25, 11, 11, 11, 11, 11, 11

Put $sheet 'A1' @(@('Garden pump GP 40'), @('Self-priming centrifugal pump for clean water'))
Style $sheet.Range('A1:F1') @{ merge = $true; size = 22; bold = $true; color = $navy; height = 32 }
Style $sheet.Range('A2:F2') @{ merge = $true; size = 11; color = (Rgb 90 100 110) }
Put $sheet 'G1' @(@('Data sheet'), @('TD-0417 / 3'))
Style $sheet.Range('G1:H1') @{ merge = $true; across = 'Right'; bold = $true; down = 'Bottom' }
Style $sheet.Range('G2:H2') @{ merge = $true; across = 'Right' }
Border $sheet.Range('A2:H2') 'Bottom' 'Medium' $navy

Picture $sheet (Join-Path $pictures 'pump.jpg') 'A4' 252 168
Put $sheet 'E4' @(
    @('In short'), @('• Flow up to 60 l/min, head up to 42 m'), @('• Cast-iron housing, shaft of stainless steel'), @('• Restarts by itself after a power cut'),
    @('• Thermal protection in the winding'), @('• Runs at 230 V, 50 Hz, with a 10 m cable'), @('• Seals without PTFE'))
Style $sheet.Range('E4') @{ bold = $true; size = 12; color = $navy }
foreach ($row in 5..10) { Style $sheet.Range("E$($row):H$row") @{ merge = $true; wrap = $true; down = 'Center'; height = 22 } }
$sheet.Range('E5').Characters(3, 21).Font.Bold = $true

$rows = @(
    @('', 'Property', 'Unit', 'GP 40-1', 'GP 40-2', 'GP 40-3', 'GP 40-4', 'Tolerance'),
    @('Hydraulics', 'Largest flow', 'l/min', 42, 48, 55, 60, '± 5 %'), @('', 'Largest head', 'm', 32, 36, 39, 42, '± 5 %'), @('', 'Suction height', 'm', 7, 7, 8, 8, '- 0.5 m'),
    @('', 'Temperature of the water', '°C', '4 to 35', '', '', '', ''), @('Electrics', 'Rated power P2', 'kW', 0.37, 0.55, 0.75, 1.1, '± 3 %'), @('', 'Current', 'A', 2.8, 4.1, 5.2, 7.4, '± 10 %'),
    @('', 'Capacitor', 'µF', 10, 16, 20, 31.5, ''), @('', 'Protection', '', 'IP X4', '', '', '', ''), @('Mechanics', 'Connections, inlet and outlet', 'inch', 'G 1', 'G 1', 'G 1', 'G 1¼', ''),
    @('', 'Weight without water', 'kg', 9.4, 10.8, 12.1, 15.6, '± 0.3'), @('', 'Sound pressure at 1 m', 'dB(A)', 61, 63, 66, 69, '± 2'))
Put $sheet 'A18' $rows
Style $sheet.Range('A18:H18') @{ bold = $true; fill = $navy; color = $white; height = 20; down = 'Center' }
Style $sheet.Range('C18:H29') @{ across = 'Center' }
foreach ($block in 'A19:A22', 'A23:A26', 'A27:A29') { Style $sheet.Range($block) @{ merge = $true; turn = 90; bold = $true; fill = $pale; color = $navy; across = 'Center'; down = 'Center' } }
foreach ($wide in 'D22:G22', 'D26:G26') { Style $sheet.Range($wide) @{ merge = $true; across = 'Center' } }
Style $sheet.Range('D19:G21') @{ format = '0' }
Style $sheet.Range('D23:G23') @{ format = '0.00' }
Style $sheet.Range('D24:G25') @{ format = '0.0' }
Style $sheet.Range('D28:G28') @{ format = '0.0' }
Border $sheet.Range('A18:H29') 'Grid' 'Thin' (Rgb 150 165 180)
Border $sheet.Range('A18:H29') 'Left', 'Right', 'Top', 'Bottom' 'Medium' $navy
Style $sheet.Range('A19:A29') @{ height = 17 }

Put $sheet 'A31' @(, @('Dimensions in mm', '', '', '', 'Head and power over flow'))
Style $sheet.Range('A31:H31') @{ bold = $true; size = 11; color = $navy }
Picture $sheet (Join-Path $pictures 'outline.png') 'A32' 246 170
Picture $sheet (Join-Path $pictures 'curve.png') 'E32' 246 170

$rows = @(, @('', 'Head in m at a flow of', '10 l/min', '20 l/min', '30 l/min', '40 l/min', '50 l/min', '60 l/min'))
$rows += , @('', 'GP 40-1', 29, 25, 19, 8, '-', '-')
$rows += , @('', 'GP 40-2', 33, 29, 23, 14, '-', '-')
$rows += , @('', 'GP 40-3', 37, 34, 28, 20, 9, '-')
$rows += , @('', 'GP 40-4', 40, 37, 32, 25, 16, 5)
Put $sheet 'A47' $rows
Style $sheet.Range('C47:H47') @{ turn = 60; height = 52; across = 'Center'; down = 'Bottom' }
Style $sheet.Range('B47:H47') @{ bold = $true; fill = $pale }
Style $sheet.Range('C48:H51') @{ across = 'Center' }
Border $sheet.Range('B47:H51') 'Grid' 'Thin' (Rgb 150 165 180)
Put $sheet 'A53' @(, @('The figures hold for clean water at 20 °C and a suction height of 1 m. Subject to change without notice. Read the operating manual before the pump is connected; the connection to the mains is work for an electrician.'))
Style $sheet.Range('A53:H53') @{ merge = $true; wrap = $true; size = 8; italic = $true; height = 34; down = 'Top' }

Page $sheet @{ margins = 1.5, 1.5, 1.5, 1.5, 0.7, 0.7; area = 'A1:H53'; fit = 1, 1; centered = $true; LeftFooter = '&8Lindenhof Garden Supply'; CenterFooter = '&8TD-0417 / 3'; RightFooter = '&8Page &P of &N' }
