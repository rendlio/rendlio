# A tender as it goes to the printer: eighteen sheets, and hardly two of them on the same paper, at the same scale or
# with the same titles, breaks, headers and page numbers.
param($book, $pictures)

$app = $book.Application
$dice = @{ state = 114 }
$ink = Rgb 28 52 74
$sand = Rgb 236 228 210
$pale = Rgb 226 236 240
$red = Rgb 176 32 32
$grey = Rgb 120 130 138
$white = Rgb 255 255 255

# Print settings of any name, sent to Excel in one go.
function Setup($sheet, $with) {
    $app.PrintCommunication = $false
    foreach ($name in $with.Keys) { [RealWorkbooks.Com]::Set($sheet.PageSetup, $name, $with[$name]) }
    $app.PrintCommunication = $true
}
function Sides([double] $left, [double] $top, [double] $right, [double] $bottom, [double] $head, [double] $foot) {
    $cm = 72 / 2.54
    @{ LeftMargin = $left * $cm; TopMargin = $top * $cm; RightMargin = $right * $cm; BottomMargin = $bottom * $cm; HeaderMargin = $head * $cm; FooterMargin = $foot * $cm }
}
New-Drawing (Join-Path $pictures 'bridge.png') 640 160 {
    param($on)
    $on.Clear([Drawing.Color]::Transparent)
    $pen = [Drawing.Pen]::new((Get-Color '#1C344A'), 10)
    $on.DrawArc($pen, 40, 30, 560, 220, 180, 180)
    $on.DrawLine($pen, 10, 110, 630, 110)
    foreach ($x in 1..9) { $on.DrawLine([Drawing.Pen]::new((Get-Color '#B8862F'), 5), 60 * $x + 20, 110, 60 * $x + 20, (140 - 105 * [Math]::Sqrt([Math]::Max(0, 1 - [Math]::Pow(($x - 5) / 4.7, 2))))) }
}

# --- 1 Cover: A4, in the middle both ways, a header on the first page only
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Cover'
Style $sheet.Cells @{ font = 'Cambria'; size = 11 }
Widths $sheet A 4, 22, 30, 22, 4
Put $sheet 'B2' @(@('Municipality of Ostrand'), @('Department of Bridges & Embankments'), @(''), @('Tender 26/114'), @('Rebuilding of the footbridge at Marrow Weir'), @(''), @('Volume I of I — conditions, bill of quantities, drawings, forms'))
Style $sheet.Range('B2:D2') @{ merge = $true; across = 'Center'; size = 14; color = $grey }
Style $sheet.Range('B3:D3') @{ merge = $true; across = 'Center'; italic = $true; color = $grey }
Style $sheet.Range('B5:D5') @{ merge = $true; across = 'Center'; down = 'Center'; size = 40; bold = $true; color = $white; fill = $ink; height = 84 }
Style $sheet.Range('B6:D6') @{ merge = $true; across = 'Center'; down = 'Center'; size = 20; wrap = $true; height = 66; fill = $sand }
$sheet.Range('B6').Characters(19, 10).Font.Color = $red
$sheet.Range('B6').Characters(33, 11).Font.Italic = $true
Style $sheet.Range('B8:D8') @{ merge = $true; across = 'Center'; size = 9 }
Put $sheet 'B10' @(@('Published', [DateTime]::new(2026, 11, 2), ''), @('Questions until', [DateTime]::new(2026, 12, 4), ''), @('Opening of the bids', [DateTime]::new(2027, 1, 14), 'at 10:30'), @('Estimated value', 1482650.5, 'without tax'), @('Copies', 3, ''))
$sheet.Range('C10:C12').NumberFormat = '[$-809]dddd, d mmmm yyyy'
$sheet.Range('C13').NumberFormat = '#,##0.00 "Mk"'
Style $sheet.Range('C10:C14') @{ across = 'Left' }
Border $sheet.Range('B10:D14') 'Top', 'Bottom', 'InsideH' 'Hair' $grey
$around = $sheet.Range('A1:E16')
foreach ($edge in 7, 8, 9, 10) { $line = $around.Borders.Item($edge); $line.LineStyle = -4119; $line.Color = $ink }
Setup $sheet (@{ PaperSize = 9; CenterHorizontally = $true; CenterVertically = $true; DifferentFirstPageHeaderFooter = $true; CenterFooter = 'never on a cover of one page' } + (Sides 2 3 2 3 1 1))
$sheet.PageSetup.FirstPage.CenterHeader.Text = '&"Georgia,Italic"&10&K1C344AFile copy && master for the printer'
$sheet.PageSetup.FirstPage.RightFooter.Text = '&8Sheet &A'

# --- 2 Contents: A5, dots that fill a cell, links, page numbers in roman letters by hand
$sheet = New-Sheet $book 'Contents'
Style $sheet.Cells @{ font = 'Cambria'; size = 10 }
Widths $sheet A 5, 27, 12, 5
$parts = 'Conditions', 'Bill', 'Levels', 'Door sign', 'Areas', 'Checks', 'Remarks', 'Schedule', 'Long title', 'Annex', 'Envelope', 'Wide', 'Narrow', 'Drawings', 'Dashes'
$rows = @(, @('', 'What is in this volume', '', ''))
foreach ($at in 0..($parts.Count - 1)) { $rows += , @("=ROMAN($($at + 1))", $parts[$at], '.', ($at * 7 % 23 + 2)) }
Put $sheet 'A1' $rows
Style $sheet.Range('A1:D1') @{ size = 15; bold = $true; color = $ink; height = 30 }
Style $sheet.Range('C2:C16') @{ across = 'Fill'; color = $grey }
Style $sheet.Range('D2:D16') @{ across = 'Right' }
foreach ($at in 0..($parts.Count - 1)) { [void] [RealWorkbooks.Com]::Call($sheet.Hyperlinks, 'Add', $sheet.Range("B$($at + 2)"), '', "'$($parts[$at])'!A1", 'Go there', $parts[$at]) }
Style $sheet.Range('B2:B16') @{ font = 'Cambria'; size = 10 }
Setup $sheet ([ordered]@{ PaperSize = 11; Orientation = 1; CenterFooter = '– &P –'; FirstPageNumber = 2; CenterHorizontally = $true } + (Sides 1.6 1.8 1.6 1.6 0.7 0.7))

# --- 3 Conditions: Legal paper, long clauses in merged cells, justified, odd and even pages not the same
$sheet = New-Sheet $book 'Conditions'
Style $sheet.Cells @{ font = 'Times New Roman'; size = 11 }
Widths $sheet A 6, 30, 30, 26
$heads = 'Subject', 'Order of the papers', 'Language', 'Visits', 'Guarantee', 'Prices', 'Variants', 'Partners', 'Insurance', 'Night work', 'Water levels', 'Delay', 'Payment', 'Retention', 'Defects', 'Disputes', 'Samples', 'Dismantling', 'Safety', 'Neighbours', 'Records', 'Taking over', 'Termination', 'Signature'
$pieces = 'The contractor carries out the work as it is described in the bill of quantities and in the drawings, and asks before he departs from either.',
'Where two papers contradict each other, the one that is named first in clause 2 holds; a figure in words goes before a figure in digits.',
'No claim arises from a level of the river below 4.20 m at the gauge of Marrow Weir, measured at 7 o''clock on each morning of the works.',
'A sum of 5 % is kept back until the end of the second winter, unless a bank of the country stands surety for it without a term.',
'The site is handed over free of charges, and it is given back in the state in which it was found, with the grass sown and the fence closed.',
'Notices are valid in writing only; a message by telephone is confirmed by the end of the following day, or it has not been given.'
$rows = @()
foreach ($at in 0..23) {
    $count = 1 + ($at * 5 % 4)
    $text = @(foreach ($more in 0..$count) { $pieces[($at + $more) % 6] }) -join ($at % 3 -eq 0 ? "`n" : ' ')
    $rows += , @("§ $($at + 1)", $heads[$at])
    $rows += , @('', $text)
}
Put $sheet 'A1' @(, @('Conditions of contract'))
Style $sheet.Range('A1:D1') @{ merge = $true; size = 18; bold = $true; across = 'Center'; height = 40; down = 'Center' }
Put $sheet 'A2' $rows
foreach ($at in 0..23) {
    $row = 2 + 2 * $at
    $count = 1 + ($at * 5 % 4)
    Style $sheet.Range("A$($row):B$row") @{ bold = $true; color = $ink; height = 22; down = 'Bottom' }
    Style $sheet.Range("B$($row + 1):D$($row + 1)") @{ merge = $true; wrap = $true; across = ($at % 2 ? 'Justify' : 'Left'); down = ($at % 5 -eq 2 ? 'Justify' : 'Top'); height = (36 + 31 * $count) }
}
# One clause higher than anything Excel lets a row be, and one that a page break cuts in two.
$sheet.Rows.Item(19).RowHeight = 409
Style $sheet.Range('B19:D19') @{ down = 'Justify'; size = 16; fill = $sand }
$text = $sheet.Range('B19')
$text.Characters(1, 14).Font.Bold = $true
$text.Characters(20, 30).Font.Underline = -4119
$text.Characters(60, 20).Font.Strikethrough = $true
$text.Characters(90, 12).Font.Name = 'Courier New'
$text.Characters(110, 9).Font.Superscript = $true
Border $sheet.Range('B19:D19') 'Left', 'Right', 'Top', 'Bottom' 'Thick' $red
Setup $sheet ([ordered]@{ PaperSize = 5; Orientation = 1; OddAndEvenPagesHeaderFooter = $true; DifferentFirstPageHeaderFooter = $true; FirstPageNumber = 5
        LeftHeader = '&"Times New Roman,Bold"&12&K1C344AConditions&"Times New Roman,Regular" of contract'; RightHeader = '&9Tender 26/114'; RightFooter = '&P'; LeftFooter = '&8Initials: ________' } + (Sides 2.5 2.4 1.5 2.2 1 0.9))
$even = $sheet.PageSetup.EvenPage
$even.LeftHeader.Text = '&9Tender 26/114'
$even.RightHeader.Text = '&"Times New Roman,Italic"&12&KB02020Even side &E&A&E'
$even.LeftFooter.Text = '&P'
$first = $sheet.PageSetup.FirstPage
$first.CenterHeader.Text = '&14&UMunicipality of Ostrand&U' + "`n" + '&9&SDraft&S  Final X&Y2&Y and m&X3&X'

# --- 4 Bill of quantities: titles above and at the left together, own breaks both ways, merged cells across them
$sheet = New-Sheet $book 'Bill'
Style $sheet.Cells @{ font = 'Arial'; size = 9 }
Widths $sheet A 8, 34, 6, 10, 11, 14, 11, 14, 11, 14, 11, 14, 9, 9, 24, 5
Put $sheet 'A1' @(@('Bill of quantities', '', '', '', 'Estimate', '', 'Bidder A', '', 'Bidder B', '', 'Bidder C', '', 'Difference to the estimate', '', 'Remark', 'Lot'),
    @('Item', 'Description of the work', 'Unit', 'Quantity', 'Rate', 'Amount', 'Rate', 'Amount', 'Rate', 'Amount', 'Rate', 'Amount', 'lowest', 'highest', '', ''))
foreach ($pair in 'A1:D1', 'E1:F1', 'G1:H1', 'I1:J1', 'K1:L1', 'M1:N1') { Style $sheet.Range($pair) @{ merge = $true; across = 'Center' } }
Style $sheet.Range('O1:O2') @{ merge = $true; down = 'Center' }
Style $sheet.Range('P1:P2') @{ merge = $true; turn = 90; across = 'Center' }
Style $sheet.Range('A1:P1') @{ bold = $true; fill = $ink; color = $white; height = 24; down = 'Center' }
Style $sheet.Range('A2:P2') @{ bold = $true; fill = $sand; height = 40; down = 'Bottom'; wrap = $true }
Style $sheet.Range('C2:N2') @{ turn = 45; across = 'Left' }
$groups = 'Setting up the site', 'Taking down the old deck', 'Earthworks', 'Foundations', 'Steel', 'Deck of oak', 'Railings', 'Lighting', 'Banks and paths'
$works = 'Fence of the site, two metres high', 'Clearing', 'Excavation in soil class 3 to 5, by hand near the pipes, with the spoil kept apart for the banks', 'Concrete C30/37', 'Reinforcement', 'Formwork, smooth', 'Welding on site, tested', 'Boards 45 × 140 mm, grooved, planed on three sides', 'Screws A4', 'Coating in three layers', 'Handrail', 'Cable in a duct', 'Turf', 'Measuring', 'Removal'
$units = 'm', 'm²', 'm³', 'pc', 'kg', 't', 'h', 'lump'
$rows = @(); $heading = @(); $sums = @(); $row = 3
foreach ($g in 0..8) {
    $heading += $row
    $count = 14 + $g % 4
    $rows += , @("$($g + 1)", $groups[$g], '', '', '', '', '', '', '', '', '', '', '', '', '', '')
    $from = $row + 1; $to = $row + $count
    foreach ($i in 1..$count) {
        $at = $row + $i
        $rate = (Roll $dice 150 98000) / 100
        $line = @("$($g + 1).$('{0:00}' -f $i)", (Pick $dice $works), (Pick $dice $units), ((Roll $dice 1 4800) / 4), $rate, "=ROUND(D$at*E$at,2)")
        foreach ($column in 'G', 'I', 'K') { $line += ($i -eq 9 -and $column -eq 'I') ? '' : [Math]::Round($rate * (Roll $dice 78 131) / 100, 2); $line += "=IF($column$at="""","""",ROUND(`$D$at*$column$at,2))" }
        $line += "=MIN(H$at,J$at,L$at)/F$at-1", "=MAX(H$at,J$at,L$at)/F$at-1", ($i % 6 -eq 0 ? 'Only together with item ' + "$($g + 1).01" + ', see drawing ' + (Roll $dice 100 140) : ''), ''
        $rows += , $line
    }
    $row = $to + 1
    $sums += $row
    $line = @('', "Total $($groups[$g].ToLower())", '', '')
    foreach ($column in 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L') { $line += ($column -in 'F', 'H', 'J', 'L') ? "=SUBTOTAL(9,$column$($from):$column$to)" : '' }
    $rows += , ($line + @('', '', '', ''))
    $row++
}
$last = $row
$rows += , @('', 'Total of the tender', '', '', '', "=SUBTOTAL(9,F3:F$($last - 1))", '', "=SUBTOTAL(9,H3:H$($last - 1))", '', "=SUBTOTAL(9,J3:J$($last - 1))", '', "=SUBTOTAL(9,L3:L$($last - 1))", '', '', '', '')
$sheet.Range('A3:A200').NumberFormat = '@'
Put $sheet 'A3' $rows
$body = $sheet.Range("A3:P$last")
Style $body @{ down = 'Center' }
Style $sheet.Range("A3:A$last") @{ format = '@' }
Style $sheet.Range("B3:B$last") @{ wrap = $true }
Style $sheet.Range("D3:D$last") @{ format = '#,##0.00;[Red]-#,##0.00' }
Style $sheet.Range("E3:L$last") @{ format = '#,##0.00_);[Red](#,##0.00);"–"??_)' }
Style $sheet.Range("M3:N$last") @{ format = '[Color10]+0.0%;[Red]-0.0%;0.0%' }
Style $sheet.Range("O3:O$last") @{ size = 7; italic = $true; wrap = $true; color = $grey }
Border $body 'InsideH', 'Bottom' 'Hair' $grey
Border $sheet.Range("E3:L$last") 'InsideV', 'Left', 'Right' 'Thin' $grey
foreach ($g in 0..8) {
    Style $sheet.Range("A$($heading[$g]):O$($heading[$g])") @{ bold = $true; size = 11; fill = $pale; color = $ink; height = 20 }
    $sum = $sheet.Range("A$($sums[$g]):O$($sums[$g])")
    Style $sum @{ bold = $true }
    $line = $sum.Borders.Item(9); $line.LineStyle = -4119; $line.Color = $ink
    [void] $sheet.Range("A$($heading[$g] + 1):A$($sums[$g] - 1)").Rows.Group()
}
Style $sheet.Range("A$($last):P$last") @{ bold = $true; size = 12; fill = $ink; color = $white; height = 26 }
# The lot stands beside its groups, turned, over every break that lies between.
foreach ($lot in @(@(3, $sums[2], 'LOT 1 — ground'), @($heading[3], $sums[6], 'LOT 2 — the bridge itself, with everything that is fixed to it'), @($heading[7], $sums[8], 'LOT 3'))) {
    $cell = $sheet.Range("P$($lot[0]):P$($lot[1])")
    Style $cell @{ merge = $true; turn = 90; across = 'Center'; down = 'Center'; fill = $sand }
    $cell.Cells.Item(1, 1).Value2 = $lot[2]
    $cell.Cells.Item(1, 1).Characters(1, 5).Font.Bold = $true
    $cell.Cells.Item(1, 1).Characters(1, 5).Font.Size = 14
    $cell.Cells.Item(1, 1).Characters(1, 5).Font.Color = $red
    Border $cell 'Left', 'Right', 'Top', 'Bottom' 'Medium' $ink
}
# A remark merged over rows and columns, across the break between two pages in both directions.
$over = $sheet.Range("F$($sums[1] - 3):H$($sums[1] + 3)")
$app.DisplayAlerts = $false
$over.ClearContents() > $null
Style $over @{ merge = $true; wrap = $true; across = 'Center'; down = 'Center'; fill = (Rgb 255 243 205); size = 14; turn = 20 }
$over.Cells.Item(1, 1).Value2 = 'Items kept open: the rates are asked for once the old deck is down'
Rule $sheet "D3:D$($last - 1)" '=AND(ISNUMBER($D3),$D3>1000)' @{ bold = $true; color = $red; left = $red }
[void] $sheet.Range("A$($heading[5] + 1):A$($sums[5] - 1)").EntireRow.Hide
$sheet.Range("A$($heading[5] + 1):A$($sums[5] - 1)").EntireRow.Hidden = $true
foreach ($at in $heading[1], $sums[1], $heading[4], ($heading[6] + 3)) { [void] $sheet.HPageBreaks.Add($sheet.Range("A$at")) }
foreach ($at in 'G1', 'K1') { [void] $sheet.VPageBreaks.Add($sheet.Range($at)) }
$sheet.PageSetup.LeftHeaderPicture.Filename = (Join-Path $pictures 'bridge.png')
$sheet.PageSetup.LeftHeaderPicture.Height = 30
$sheet.PageSetup.RightFooterPicture.Filename = (Join-Path $pictures 'logo.png')
$sheet.PageSetup.RightFooterPicture.Height = 18
$sheet.PageSetup.RightFooterPicture.ColorType = 2
Setup $sheet ([ordered]@{ PaperSize = 9; Orientation = 2; Order = 2; Zoom = 72; PrintTitleRows = '$1:$2'; PrintTitleColumns = '$A:$B'; FirstPageNumber = 17; OddAndEvenPagesHeaderFooter = $true
        LeftHeader = '&G'; CenterHeader = '&"Cambria,Bold Italic"&14&K1C344ABill of quantities && rates'; RightHeader = '&8&K04-024Page &P+100 of &N'; LeftFooter = '&"Courier New,Regular"&7&A / 26&&114'; RightFooter = '&G' } + (Sides 1.5 2.3 1 1.8 0.6 0.6))
$even = $sheet.PageSetup.EvenPage
$even.CenterHeader.Text = '&"Cambria,Regular"&10even page, &P'
$even.LeftFooter.Text = '&"Verdana,Bold"&18&KB020202&K0000007'

# --- 5 Levels: 10 %, a survey of 90 columns and 420 rows on one sheet
$sheet = New-Sheet $book 'Levels'
Style $sheet.Cells @{ font = 'Verdana'; size = 10 }
$rows = @(, (@('m') + (1..90 | ForEach-Object { $_ * 5 })))
foreach ($r in 1..420) { $rows += , (@($r) + @(foreach ($c in 1..90) { [Math]::Round(412 + 9 * [Math]::Sin($r / 37) + 4 * [Math]::Cos($c / 11) + (Roll $dice 0 90) / 100, 2) })) }
Put $sheet 'A1' $rows
$sheet.Range('B2:CM421').NumberFormat = '0.00'
Style $sheet.Range('A1:CM1') @{ bold = $true; fill = $sand; across = 'Center' }
Style $sheet.Range('A1:A421') @{ bold = $true; fill = $sand }
$scale = $sheet.Range('B2:CM421').FormatConditions.AddColorScale(3)
$colors = (Rgb 70 130 180), (Rgb 255 250 220), (Rgb 196 120 60)
foreach ($at in 1..3) { $scale.ColorScaleCriteria.Item($at).FormatColor.Color = $colors[$at - 1] }
Setup $sheet ([ordered]@{ PaperSize = 9; Orientation = 2; Zoom = 10; CenterHeader = '&14Levels of the river bed, 1 : 10'; ScaleWithDocHeaderFooter = $true; AlignMarginsHeaderFooter = $false } + (Sides 1 2 1 1 0.8 0.5))

# --- 6 Door sign: 400 %
$sheet = New-Sheet $book 'Door sign'
Style $sheet.Cells @{ font = 'Tahoma'; size = 10 }
Widths $sheet A 7, 9, 7
Put $sheet 'A1' @(@('Bids', '→', ''), @('Room', 214, ''), @('Ring', 'twice', '☎'), @('closed', 0.4375, 'on'))
Style $sheet.Range('A1:C4') @{ height = 24; down = 'Center' }
Style $sheet.Range('A1') @{ bold = $true; fill = $red; color = $white }
Style $sheet.Range('B4') @{ format = 'h:mm AM/PM'; across = 'Left' }
Border $sheet.Range('A1:C4') 'Grid' 'Hair' $ink
Border $sheet.Range('A1:C4') 'Left', 'Right', 'Top', 'Bottom' 'Thick' $ink
Setup $sheet ([ordered]@{ PaperSize = 9; Orientation = 1; Zoom = 400; ScaleWithDocHeaderFooter = $true; LeftFooter = '&6fourfold &P/&N' } + (Sides 1 1 1 1.5 0.3 0.3))

# --- 7 Areas: five print areas out of order, two of them side by side, with titles that lie inside one and outside the others
$sheet = New-Sheet $book 'Areas'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
$rows = @(, @('Nr', 'Plot', 'Owner', 'Area in m²', 'Right of way', 'Lent until', 'Rent', 'Paid', 'Open', 'Mark'))
$owners = 'Hallgrim & Daughters', 'Parish of St. Odo', 'Widow Terkelsen', 'Mill Company', 'Municipality', 'Angling Club "Pike"', 'unknown'
foreach ($r in 1..60) { $rows += , @($r, "$(Roll $dice 100 999)/$(Roll $dice 1 9)", (Pick $dice $owners), (Roll $dice 90 28000), ($r % 3 ? 'yes' : 'no'), [DateTime]::new(2027, 1 + $r % 12, 1 + $r % 28), (Roll $dice 20 900), "=ROUND(G$($r + 1)*$(Roll $dice 0 10)/10,2)", "=G$($r + 1)-H$($r + 1)", ($r % 7 ? '' : '•')) }
Put $sheet 'A1' $rows
Widths $sheet A 5, 10, 24, 12, 12, 14, 10, 10, 10, 6
$sheet.Range('D2:D61').NumberFormat = '#,##0'
$sheet.Range('F2:F61').NumberFormat = 'dd/mm/yyyy'
$sheet.Range('G2:I61').NumberFormat = '#,##0.00;-#,##0.00;;@'
Style $sheet.Range('A1:J1') @{ bold = $true; fill = $pale; wrap = $true }
Border $sheet.Range('A1:J61') 'Grid' 'Thin' $grey
$sheet.Range('A20:A24').EntireRow.Hidden = $true
$sheet.Range('H:H').EntireColumn.Hidden = $true
Setup $sheet ([ordered]@{ PaperSize = 11; Orientation = 2; PrintArea = 'A40:E52,A1:E12,G1:J12,F18:J30,C61'; PrintTitleRows = '$1:$1'; PrintTitleColumns = '$A:$A'; CenterHeader = 'Plots along the river, part &P of &N'; CenterHorizontally = $true; CenterVertically = $true; PrintGridlines = $true } + (Sides 1 1.6 1 1 0.7 0.5))

# --- 8 Checks: errors in every shape, not printed as such, in black and white, notes at the end
$sheet = New-Sheet $book 'Checks'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Widths $sheet A 30, 16, 16, 34
$checks = @(@('What is checked', 'Result', 'Limit', 'Why'), @('Rate per kilogram', '=1/0', 3.5, 'No weight yet'), @('Bidder D', '=VLOOKUP("D",A1:B2,2,FALSE)', '', 'Has withdrawn'), @('Number of piles', '=VALUE("twelve")', 12, 'Written in words'), @('Old name', '=SQRT(-1)', 0, ''), @('Missing name', '=Nothing_Of_The_Kind', '', ''), @('Crossing', '=A1:A3 C1:C3', '', ''), @('Lost sheet', '=INDEX(A1:B3,9,9)', '', ''), @('Sum of them all', '=SUM(B2:B8)', 100, 'One error spoils all'), @('Without them', '=AGGREGATE(9,6,B2:B8)', 100, ''), @('Error as text', '''#N/A', '', 'Only looks like one'), @('In a longer text', '="Total: "&IFERROR(1/0,"none")', '', ''))
Put $sheet 'A1' $checks
Style $sheet.Range('A1:D1') @{ bold = $true; fill = $ink; color = $white }
Style $sheet.Range('B2:B9') @{ fill = (Rgb 255 199 206); color = (Rgb 156 0 6); across = 'Right'; bold = $true }
Style $sheet.Range('D2:D12') @{ fill = $sand; color = (Rgb 90 140 60); italic = $true }
$sheet.Range('B4').Interior.Pattern = 14
$sheet.Range('B4').Interior.PatternColor = $red
Border $sheet.Range('A1:D12') 'Grid' 'Thin' (Rgb 200 60 60)
$said = @{ B2 = 'Ask the laboratory for the weight before the fourteenth.'; B3 = "Withdrawn by letter.`nThe letter is in the second folder, behind the drawings."; C9 = 'x'; D12 = ('A long note that says the same thing again and again. ' * 12) }
foreach ($at in $said.Keys | Sort-Object) { [void] $sheet.Range($at).AddComment($said[$at]) }
Setup $sheet ([ordered]@{ PaperSize = 9; PrintErrors = 1; BlackAndWhite = $true; PrintHeadings = $true; CenterHeader = '&KFF0000Red in the header, too' } + (Sides 2 2 2 2 1 1))
$sheet.PageSetup.PrintComments = 1

# --- 9 Remarks: the notes where they stand, one of them outside the cells
$sheet = New-Sheet $book 'Remarks'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Put $sheet 'A1' @(@('Milestone', 'Day', 'Ready', '#'), @('Fence', [DateTime]::new(2027, 3, 1), 1, '=NA()'), @('Old deck gone', [DateTime]::new(2027, 4, 12), 0.35, '=NA()'), @('Piles', [DateTime]::new(2027, 6, 30), 0, '=1/0'), @('Steel in place', [DateTime]::new(2027, 9, 8), 0, ''), @('Opening', [DateTime]::new(2027, 11, 20), 0, ''))
$sheet.Range('B2:B6').NumberFormat = '[$-407]ddd, d. MMM yy'
$sheet.Range('C2:C6').NumberFormat = '0%'
Widths $sheet A 20, 16, 10, 8
[void] $sheet.Range('C2:C6').FormatConditions.AddDatabar()
foreach ($one in @(@('A2', 'Shown: the gate is on the north side.', 1), @('C4', "Shown too, in its own size.`nThree lines`nof text", 1), @('D3', 'Hidden, so not on paper', 0))) {
    $note = $sheet.Range($one[0]).AddComment($one[1])
    $note.Visible = [bool] $one[2]
}
$note = $sheet.Range('C4').Comment.Shape
$note.Width = 190; $note.Height = 46; $note.Left = 150; $note.Top = 130
$note.Fill.ForeColor.RGB = (Rgb 220 240 220)
$note.TextFrame.Characters(1, 5).Font.Bold = $true
Setup $sheet ([ordered]@{ PaperSize = 9; PrintErrors = 3; PrintGridlines = $true; PrintHeadings = $true } + (Sides 2 2 2 2 1 1))
$sheet.PageSetup.PrintComments = 16

# --- 10 Schedule: one page high, as many wide as it takes, own breaks that such a setting overrules
$sheet = New-Sheet $book 'Schedule'
Style $sheet.Cells @{ font = 'Segoe UI'; size = 9 }
$tasks = $groups + @('Inspection', 'Clearing up')
$rows = @(, (@('Work') + (1..60 | ForEach-Object { "W$_" })))
foreach ($t in 0..10) { $rows += , (@($tasks[$t]) + (1..60 | ForEach-Object { '' })) }
Put $sheet 'A1' $rows
$sheet.Columns.Item(1).ColumnWidth = 24
$sheet.Range('B:BI').ColumnWidth = 4.3
Style $sheet.Range('A1:BI1') @{ bold = $true; across = 'Center'; fill = $sand }
Style $sheet.Range('A1:BI12') @{ height = 25; down = 'Center' }
foreach ($t in 0..10) {
    $bar = $sheet.Range($sheet.Cells.Item($t + 2, 2 + 5 * $t), $sheet.Cells.Item($t + 2, 9 + 5 * $t))
    if ($t % 2) { [void] $bar.Merge(); $bar.Cells.Item(1, 1).Value2 = "$($tasks[$t]), 8 weeks" } else { $bar.HorizontalAlignment = 7; $bar.Cells.Item(1, 1).Value2 = "$($tasks[$t]) — all of it" }
    $bar.Interior.Color = $t % 3 ? $ink : $red
    $bar.Font.Color = $white
}
Border $sheet.Range('A1:BI12') 'Grid' 'Hair' $grey
[void] $sheet.VPageBreaks.Add($sheet.Range('L1'))
Setup $sheet ([ordered]@{ PaperSize = 8; Orientation = 2; PrintTitleColumns = '$A:$A'; Zoom = $false; FitToPagesWide = $false; FitToPagesTall = 1; Draft = $true; RightHeader = '&A &P/&N' } + (Sides 1 14 1 9 0.8 0.8))

# --- 11 Long title: repeated rows that are nearly as high as the page
$sheet = New-Sheet $book 'Long title'
Style $sheet.Cells @{ font = 'Georgia'; size = 10 }
Widths $sheet A 12, 44, 14
Put $sheet 'A1' @(@('Notice to all bidders'), @('This notice is repeated on every page of the list, as the council has decided. It names the rules of the opening, the order in which the letters are read out, and the persons who may be present.'), @('A letter that comes after half past ten stays closed.'))
foreach ($r in 1..3) { Style $sheet.Range("A$($r):C$r") @{ merge = $true; wrap = $true; down = 'Center'; across = 'Center'; fill = $sand; height = 130 } }
Style $sheet.Range('A1') @{ size = 26; bold = $true }
$rows = @(, @('Letter', 'From', 'At'))
foreach ($r in 1..24) { $rows += , @("L-$('{0:000}' -f $r)", "Bidder from $(Pick $dice @('Ostrand', 'Vellby', 'Karsmoor', 'Little Thorn'))", ((Roll $dice 480 640) / 1440)) }
Put $sheet 'A4' $rows
$sheet.Range('C5:C28').NumberFormat = 'hh:mm'
Border $sheet.Range('A4:C28') 'Grid' 'Thin' $grey
Setup $sheet ([ordered]@{ PaperSize = 11; Orientation = 1; PrintTitleRows = '$1:$4'; CenterFooter = 'Page &P'; FirstPageNumber = -4105 } + (Sides 1 1 1 1.2 0.4 0.4))

# --- 12 Annex: a sheet that runs from right to left
$sheet = New-Sheet $book 'Annex'
$sheet.DisplayRightToLeft = $true
Style $sheet.Cells @{ font = 'Arial'; size = 11 }
$words = 'سياج', 'خشب', 'فولاذ', 'خرسانة', 'إضاءة'
$rows = @(, @('الرقم', 'العمل', 'الكمية', 'السعر', 'المبلغ', 'Note', 'ملاحظة'))
foreach ($r in 1..52) { $rows += , @($r, $words[$r % 5], (Roll $dice 1 400), ((Roll $dice 100 9000) / 100), "=C$($r + 1)*D$($r + 1)", "item $r (new)", ($r % 9 ? '' : 'النص الطويل يمتد إلى الخلية المجاورة 25%')) }
Put $sheet 'A1' $rows
Widths $sheet A 7, 16, 10, 12, 14, 18, 14
$sheet.Range('D2:E53').NumberFormat = '#,##0.00'
Style $sheet.Range('A1:G1') @{ bold = $true; fill = $pale; across = 'Center' }
Border $sheet.Range('A1:G53') 'Grid' 'Thin' $grey
Border $sheet.Range('A1:A53') 'Left' 'Thick' $red
Setup $sheet ([ordered]@{ PaperSize = 11; Orientation = 1; PrintTitleRows = '$1:$1'; PrintTitleColumns = '$A:$A'; LeftHeader = 'left &P'; RightHeader = 'ملحق right'; PrintHeadings = $true } + (Sides 1.2 1.6 0.6 1.2 0.6 0.6))

# --- 13 Envelope: No. 10, across, with next to no margin
$sheet = New-Sheet $book 'Envelope'
Style $sheet.Cells @{ font = 'Arial'; size = 11 }
Widths $sheet A 34, 20, 34
Put $sheet 'A1' @(@('Sender:'), @('_______________________'), @(''), @('TENDER 26/114'), @('NOT TO BE OPENED BEFORE THE DAY'))
Put $sheet 'C7' @(@('Municipality of Ostrand'), @('Department of Bridges & Embankments'), @('Quay 3, room 214'), @('OS-4410 Ostrand'))
Style $sheet.Range('A4:A5') @{ bold = $true; color = $red; size = 14 }
Style $sheet.Range('C7:C10') @{ size = 13 }
$stamp = $sheet.Range('C1:C4')
Style $stamp @{ across = 'Right'; down = 'Top' }
$stamp.Borders.Item(5).LineStyle = 1; $stamp.Borders.Item(6).LineStyle = -4115
Setup $sheet ([ordered]@{ PaperSize = 20; Orientation = 2 } + (Sides 0.4 0.4 0.4 0.4 0 0))

# --- 14 Wide: one page wide and any number high, with the breaks of somebody who did not know that
$sheet = New-Sheet $book 'Wide'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
$rows = @(, (@('Certificate') + (1..17 | ForEach-Object { "Property $_" })))
foreach ($r in 1..150) { $rows += , (@("C-$(1000 + $r)") + @(foreach ($c in 1..17) { ($r * $c) % 13 ? (Roll $dice 1 99999) / 10 : '' })) }
Put $sheet 'A1' $rows
$sheet.Range('A:R').ColumnWidth = 12.7
Style $sheet.Range('A1:R1') @{ bold = $true; fill = $ink; color = $white; turn = -45; height = 70 }
Rule $sheet 'A2:R151' '=MOD(ROW(),2)=0' @{ fill = $pale }
[void] $sheet.HPageBreaks.Add($sheet.Range('A31')); [void] $sheet.VPageBreaks.Add($sheet.Range('G1'))
Setup $sheet ([ordered]@{ PaperSize = 9; Orientation = 1; Zoom = $false; FitToPagesWide = 1; FitToPagesTall = $false; PrintTitleRows = '$1:$1'; PrintGridlines = $true; CenterFooter = '&P of &N in all, &A'; ScaleWithDocHeaderFooter = $false } + (Sides 1 1.5 1 1.5 0.5 0.5))

# --- 15 Narrow: margins that leave a strip of four centimetres
$sheet = New-Sheet $book 'Narrow'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Put $sheet 'A1' @(@('Column wider than the strip between the margins of this page', 'B', 'C'), @('Till slip', 1, 2), @('Copying', 14.2, 3), @('Stamps', 9.9, 4), @('Total', '=SUM(B2:B4)', '=SUM(C2:C4)'))
Widths $sheet A 40, 9, 9
Style $sheet.Range('A1:C5') @{ height = 40; wrap = $true }
Border $sheet.Range('A1:C5') 'Grid' 'Medium' $ink
Setup $sheet ([ordered]@{ PaperSize = 1; Orientation = 1; CenterHeader = "First line`nSecond line`nThird line of a header that runs into the cells"; RightFooter = 'p. &P' } + (Sides 8.5 1 8.5 20 0.5 0.5))

# --- 16 Drawings: A3, gridlines and headings, columns by letters far to the right, first cells empty
$sheet = New-Sheet $book 'Drawings'
Style $sheet.Cells @{ font = 'Arial'; size = 10 }
$rows = @(, @('Drawing', 'Title', 'Scale', 'Size', 'Index', 'Of'))
foreach ($r in 1..40) { $rows += , @("26/114-$(100 + $r)", (Pick $dice @('Plan of the site', 'Section A – A', 'Bearing, detail', 'Railing', 'Pile cap', 'Lamp post')), "1:$(Pick $dice @(5, 20, 50, 200))", (Pick $dice @('A0', 'A1', 'A3')), [string] [char] (Roll $dice 97 105), [DateTime]::new(2026, 1 + $r % 9, 1 + $r % 27)) }
Put $sheet 'Z104' $rows
$sheet.Range('AE105:AE144').NumberFormat = 'yyyy-mm-dd'
Widths $sheet Z 16, 26, 9, 7, 7, 12
$sheet.Range('X103').Interior.Color = $red
Setup $sheet ([ordered]@{ PaperSize = 8; Orientation = 1; PrintGridlines = $true; PrintHeadings = $true; CenterVertically = $true; PrintArea = 'X102:AF146' } + (Sides 3 3 3 3 1 1))

# --- 17, 18 and more: dashes for errors; nothing on it but a header; hidden; very hidden
$sheet = New-Sheet $book 'Dashes'
Put $sheet 'A1' @(@('Bidder', 'Rate', 'Rank'), @('A', 14.2, '=RANK(B2,B2:B4)'), @('B', '=1/0', '=RANK(B3,B2:B4)'), @('C', '=NA()', '=NA()'))
Setup $sheet ([ordered]@{ PaperSize = 9; Orientation = 2; PrintErrors = 2; BottomMargin = 40; CenterFooter = '&72&KD8D8D8COPY' })
$sheet = New-Sheet $book 'Empty'
Setup $sheet @{ CenterHeader = 'This header is on no page' }
foreach ($one in @(@('Internal', 0), @('Reserve', 2))) {
    $sheet = New-Sheet $book $one[0]
    Put $sheet 'A1' @(@('Not for the bidders'), @(1500000))
    $sheet.Visible = $one[1]
}
