# An invoice with a logo, an address block, a table of positions, VAT and payment terms. One page of A4.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Invoice'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Widths $sheet A 5, 33, 8, 7, 11, 12

$teal = Rgb 15 110 120
Style $sheet.Rows.Item('1:3') @{ height = 16 }
Style $sheet.Rows.Item(1) @{ height = 32 }
Picture $sheet (Join-Path $pictures 'logo.png') 'A1' 171 57
Put $sheet 'E1' @(@('INVOICE'), @('No. 2026-0412'))
Style $sheet.Range('E1:F1') @{ merge = $true; size = 24; bold = $true; color = $teal; across = 'Right' }
Style $sheet.Range('E2:F2') @{ merge = $true; size = 12; across = 'Right' }

Put $sheet 'A5' @(
    @('Lindenhof Garden Supply, 12 Sample Street, 1000 Exampleton', ''), @('', ''),
    @('Bill to', ''), @('Bramblewick Allotment Society', ''), @('Attn. The Treasurer', ''),
    @('Plot House, 7 Orchard Lane', ''), @('2040 Little Exampleton', ''))
Style $sheet.Range('A5') @{ size = 8; underline = 2; color = (Rgb 110 110 110) }
Style $sheet.Range('A7') @{ bold = $true; color = $teal }

Put $sheet 'D7' @(
    @('Invoice date', '', [DateTime]::new(2026, 11, 16)), @('Due date', '', '=F7+30'),
    @('Customer no.', '', 'K-10482'), @('Order no.', '', 'A-77310'), @('Terms', '', '30 days net'))
Style $sheet.Range('D7:D11') @{ bold = $true }
Style $sheet.Range('F7:F8') @{ format = 'd mmm yyyy' }
Style $sheet.Range('F7:F11') @{ across = 'Right' }
Border $sheet.Range('D7:F11') 'Bottom', 'InsideH' 'Hair' (Rgb 150 150 150)

Put $sheet 'A13' @(, @('Thank you for your order. We have delivered the following goods and services and invoice you for them:'))

$rows = @(, @('Pos.', 'Description', 'Quantity', 'Unit', 'Unit price', 'Amount'))
$goods = @(
    @('Raised bed kit, larch, 200 x 100 x 40 cm', 6, 'pcs', 149.90), @('Potting soil, peat-free, 70 l', 48, 'bags', 9.45),
    @('Drip irrigation set for 25 m²', 3, 'sets', 84.00), @('Secateurs, bypass, 21 cm', 12, 'pcs', 24.50),
    @('Compost bin with lid, 600 l, black', 4, 'pcs', 62.75), @('Fleece against frost, 2 x 10 m', 10, 'rolls', 11.20),
    @('Assembly on site, two people', 7.5, 'hours', 58.00), @('Delivery, pallet, zone 2', 1, 'flat', 75.00))
for ($at = 0; $at -lt $goods.Count; $at++) {
    $row = 15 + $at + 1
    $rows += , @(($at + 1), $goods[$at][0], $goods[$at][1], $goods[$at][2], $goods[$at][3], "=C$row*E$row")
}
Put $sheet 'A15' $rows
$last = 15 + $goods.Count
$table = Table $sheet "A15:F$last" 'Positions' 'TableStyleMedium2'
$table.ShowAutoFilterDropDown = $false
Style $sheet.Range("E16:F$last") @{ format = '#,##0.00' }
Style $sheet.Range("C16:C$last") @{ format = '#,##0.0##;-#,##0.0##'; across = 'Right' }
Style $sheet.Range("A15:A$last") @{ across = 'Center' }
Style $sheet.Range('C15:F15') @{ across = 'Right' }
Style $sheet.Range("D16:D$last") @{ across = 'Right' }

$sum = $last + 2
Put $sheet "D$sum" @(
    @('Net amount', '', "=SUM(F16:F$last)"), @('Discount 3 %', '', "=-ROUND(F$sum*0.03,2)"),
    @('VAT 8.1 %', '', "=ROUND((F$sum+F$($sum + 1))*0.081,2)"), @('Total EUR', '', "=SUM(F$($sum):F$($sum + 2))"))
Style $sheet.Range("F$($sum):F$($sum + 3)") @{ format = '#,##0.00;[Red]-#,##0.00' }
Style $sheet.Range("D$($sum + 3):F$($sum + 3)") @{ bold = $true; size = 13; color = $teal }
Border $sheet.Range("D$($sum + 3):F$($sum + 3)") 'Top' 'Thin'
$double = $sheet.Range("D$($sum + 3):F$($sum + 3)").Borders.Item(9)
$double.LineStyle = -4119

$pay = $sum + 6
Put $sheet "A$pay" @(
    @('Payment'), @('Please pay within 30 days to IBAN XX00 0000 0000 0000 0000 0, stating the invoice number.'),
    @('Goods remain our property until they are paid in full. Complaints about visible damage within 8 days of delivery.'))
Style $sheet.Range("A$pay") @{ bold = $true; color = $teal }
foreach ($row in ($pay + 1), ($pay + 2)) {
    Style $sheet.Range("A$($row):F$row") @{ merge = $true; wrap = $true; down = 'Top'; size = 10; height = 27 }
}

Page $sheet @{
    margins = 2, 1.8, 1.8, 2, 0.8, 0.8; area = "A1:F$($pay + 2)"; centered = $true
    CenterFooter = '&8Lindenhof Garden Supply  |  12 Sample Street, 1000 Exampleton  |  VAT no. XX 000 000 000'
    RightFooter = '&8Page &P of &N'
}
