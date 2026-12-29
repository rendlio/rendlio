# French: a loan with 180 monthly payments, every line a formula, a yearly table and a chart of what is left.
param($book, $pictures)

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Prêt'
$euro = '#,##0.00\ [$€-40C]'
$blue = Rgb 0 85 140
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Widths $sheet A 8, 20, 17, 16, 16, 16, 18

Put $sheet 'A1' @(@("Tableau d'amortissement"), @('Prêt pour la rénovation de la salle des fêtes'))
Style $sheet.Range('A1') @{ size = 22; bold = $true; color = $blue }
Style $sheet.Range('A2') @{ size = 12; italic = $true }
Put $sheet 'A4' @(
    @('Montant emprunté', '', '', 185000), @('Taux annuel', '', '', 0.0345), @('Durée en années', '', '', 15), @('Date de la première échéance', '', '', [DateTime]::new(2027, 1, 31)),
    @('Mensualité', '', '', '=ROUND(PMT(D5/12,D6*12,-D4),2)'), @('Coût total des intérêts', '', '', '=SUM(D13:D192)'))
Style $sheet.Range('A4:A9') @{ bold = $true }
Style $sheet.Range('D4:D9') @{ across = 'Right' }
Style $sheet.Range('D4,D8:D9') @{ format = $euro }
Style $sheet.Range('D5') @{ format = '0.00\ %' }
Style $sheet.Range('D7') @{ format = '[$-40C]d mmmm yyyy' }
Style $sheet.Range('D4:D7') @{ fill = (Rgb 255 242 204); color = (Rgb 0 0 192) }
Border $sheet.Range('A4:D9') 'InsideH', 'Top', 'Bottom' 'Hair' (Rgb 120 120 120)

$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('N°', 'Échéance', 'Capital dû', 'Intérêts', 'Capital remboursé', 'Mensualité', 'Capital restant'))
for ($at = 1; $at -le 180; $at++) {
    $row = 12 + $at
    $rows.Add(@($at, ($at -eq 1 ? '=D7' : "=EOMONTH(B$($row - 1),1)"), ($at -eq 1 ? '=D4' : "=G$($row - 1)"), "=ROUND(C$row*`$D`$5/12,2)", "=F$row-D$row", "=IF(A$row=`$D`$6*12,C$row+D$row,`$D`$8)", "=C$row-E$row"))
}
Put $sheet 'A12' $rows.ToArray()
Style $sheet.Range('B13:B192') @{ format = '[$-40C]d mmm yyyy'; across = 'Center' }
Style $sheet.Range('C13:G192') @{ format = $euro }
Style $sheet.Range('A13:A192') @{ across = 'Center' }
Style $sheet.Range('A12:G12') @{ bold = $true; fill = $blue; color = (Rgb 255 255 255); across = 'Center'; wrap = $true; down = 'Center'; height = 32 }
Border $sheet.Range('A12:G192') 'InsideH' 'Hair' (Rgb 170 190 205)
Rule $sheet 'A13:G192' '=MOD($A13,12)=0' @{ fill = (Rgb 221 235 247); bold = $true }
Page $sheet @{ margins = 1.5, 1.8, 1.5, 1.8, 0.8, 0.8; rows = '$12:$12'; centered = $true; fit = 1, 0; LeftHeader = 'Commune de Saint-Exemple'; RightHeader = '&D'; CenterFooter = 'Page &P sur &N' }

$sheet = New-Sheet $book 'Par année'
Style $sheet.Cells @{ font = 'Calibri'; size = 11 }
Widths $sheet A 11, 18, 18, 18, 20
$rows = @(, @('Année', 'Intérêts', 'Capital remboursé', 'Total payé', 'Capital restant'))
for ($at = 0; $at -lt 15; $at++) {
    $row = 4 + $at
    $from = 13 + 12 * $at
    $rows += , @((2027 + $at), "=SUM(Prêt!D$($from):D$($from + 11))", "=SUM(Prêt!E$($from):E$($from + 11))", "=B$row+C$row", "=Prêt!G$($from + 11)")
}
$rows += , @('Total', '=SUM(B4:B18)', '=SUM(C4:C18)', '=SUM(D4:D18)', '')
Put $sheet 'A1' @(, @('Le prêt année par année'))
Put $sheet 'A3' $rows
Style $sheet.Range('A1') @{ size = 18; bold = $true; color = $blue }
Style $sheet.Range('B4:E19') @{ format = $euro }
Style $sheet.Range('A4:A19') @{ across = 'Center' }
Style $sheet.Range('A3:E3') @{ bold = $true; fill = $blue; color = (Rgb 255 255 255); across = 'Center' }
Style $sheet.Range('A19:E19') @{ bold = $true }
Border $sheet.Range('A3:E19') 'Grid' 'Thin' (Rgb 170 190 205)
Border $sheet.Range('A19:E19') 'Top' 'Medium' $blue
$chart = Chart $sheet 'A21:E40' 52 $sheet.Range('A3:C18') 'Intérêts et capital par année'
if ($chart.SeriesCollection().Count -eq 3) { [void] $chart.SeriesCollection(1).Delete() }
foreach ($series in 1, 2) { $chart.SeriesCollection($series).XValues = $sheet.Range('A4:A18') }
$chart.HasLegend = $true
$chart.Legend.Position = -4107
$chart.Axes(2).TickLabels.NumberFormat = '#,##0'
Page $sheet @{ margins = 1.5, 1.8, 1.5, 1.8, 0.8, 0.8; centered = $true; fit = 1, 1; LeftHeader = 'Commune de Saint-Exemple'; CenterFooter = 'Page &P sur &N' }
