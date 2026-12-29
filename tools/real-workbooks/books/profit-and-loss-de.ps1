# German: profit and loss account, balance sheet and notes, with two years side by side, in euros.
param($book, $pictures)

$euro = '#,##0.00\ [$€-407];[Red]-#,##0.00\ [$€-407]'
$grey = Rgb 242 242 242
$blue = Rgb 47 84 150

function Statement($sheet, [string] $title, [object[]] $lines) {
    Style $sheet.Cells @{ font = 'Cambria'; size = 11 }
    Widths $sheet A 5, 52, 18, 18, 11
    Put $sheet 'A1' @(@($title), @('Mühlbach Holzwaren GmbH (Muster), Beispielstadt'), @('für das Geschäftsjahr vom'), @(''))
    Put $sheet 'C3' @(, @([DateTime]::new(2025, 1, 1), [DateTime]::new(2025, 12, 31)))
    Style $sheet.Range('A1') @{ size = 20; bold = $true; color = $blue }
    Style $sheet.Range('A2') @{ size = 12; italic = $true }
    Style $sheet.Range('C3:D3') @{ format = '[$-407]d. mmmm yyyy'; across = 'Right' }

    $rows = @(, @('', 'Bezeichnung', '2025', '2024', 'Veränd.'))
    $bold = @(); $double = @(); $row = 6
    foreach ($line in $lines) {
        $change = $line.Count -gt 2 ? "=IF(D$row=0,`"-`",C$row/D$row-1)" : ''
        $rows += , @("'$($line[0])", $line[1], $line[2], $line[3], $change)
        if ($line.Count -gt 4) { if ($line[4] -eq 'sum') { $bold += $row } else { $double += $row } }
        elseif ($line.Count -eq 2) { $bold += $row }
        $row++
    }
    $rows[0][2] = "'2025"; $rows[0][3] = "'2024"
    Put $sheet 'A5' $rows
    $last = $row - 1
    Style $sheet.Range("C6:D$last") @{ format = $euro }
    Style $sheet.Range("E6:E$last") @{ format = '+0.0%;[Red]-0.0%;0.0%'; across = 'Right'; size = 10 }
    Style $sheet.Range('A5:E5') @{ bold = $true; fill = $blue; color = (Rgb 255 255 255) }
    Style $sheet.Range('C5:E5') @{ across = 'Right' }
    foreach ($at in $bold + $double) { Style $sheet.Range("A$($at):E$at") @{ bold = $true; fill = $grey } }
    foreach ($at in $double) { Border $sheet.Range("C$($at):D$at") 'Top' 'Thin'; $sheet.Range("C$($at):D$at").Borders.Item(9).LineStyle = -4119 }
    Border $sheet.Range("A6:E$last") 'InsideH' 'Hair' (Rgb 170 170 170)
    Page $sheet @{
        margins = 2, 2.4, 1.5, 2, 1, 1; fit = 1, 1
        LeftHeader = '&"Cambria,Kursiv"Jahresabschluss 2025'; RightHeader = '&"Cambria,Regular"&A'
        LeftFooter = 'Alle Beträge in Euro'; RightFooter = 'Seite &P von &N'
    }
}

$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'GuV'
Statement $sheet 'Gewinn- und Verlustrechnung' @(
    @('1.', 'Umsatzerlöse', 2846310.45, 2611870.20), @('2.', 'Bestandsveränderung an fertigen Erzeugnissen', -18240.00, 32115.75),
    @('3.', 'Andere aktivierte Eigenleistungen', 12400.00, 0), @('4.', 'Sonstige betriebliche Erträge', 41872.33, 38904.10),
    @('', 'Gesamtleistung', '=SUM(C6:C9)', '=SUM(D6:D9)', 'sum'),
    @('5.', 'Materialaufwand'), @('', '   a) Roh-, Hilfs- und Betriebsstoffe', -1024518.90, -968410.44), @('', '   b) Bezogene Leistungen', -186330.15, -172048.00),
    @('', 'Rohergebnis', '=C10+C12+C13', '=D10+D12+D13', 'sum'),
    @('6.', 'Personalaufwand'), @('', '   a) Löhne und Gehälter', -812400.00, -774950.00), @('', '   b) Soziale Abgaben und Aufwendungen für Altersversorgung', -171216.72, -163102.55),
    @('7.', 'Abschreibungen auf Sachanlagen', -142870.00, -139450.00), @('8.', 'Sonstige betriebliche Aufwendungen', -318905.61, -301774.28),
    @('', 'Betriebsergebnis', '=C14+SUM(C16:C19)', '=D14+SUM(D16:D19)', 'sum'),
    @('9.', 'Zinsen und ähnliche Erträge', 1840.12, 960.75), @('10.', 'Zinsen und ähnliche Aufwendungen', -36415.00, -41280.00),
    @('', 'Ergebnis vor Steuern', '=SUM(C20:C22)', '=SUM(D20:D22)', 'sum'),
    @('11.', 'Steuern vom Einkommen und vom Ertrag', '=-ROUND(MAX(C23,0)*0.298,2)', '=-ROUND(MAX(D23,0)*0.298,2)'), @('12.', 'Sonstige Steuern', -4310.00, -4310.00),
    @('', 'Jahresüberschuss', '=SUM(C23:C25)', '=SUM(D23:D25)', 'double'))

$sheet = New-Sheet $book 'Bilanz'
Statement $sheet 'Bilanz zum 31. Dezember 2025' @(
    @('', 'AKTIVA'), @('A.', 'Anlagevermögen'), @('I.', 'Immaterielle Vermögensgegenstände', 18450.00, 24600.00), @('II.', 'Grundstücke und Bauten', 684200.00, 712900.00),
    @('', 'Technische Anlagen und Maschinen', 412675.50, 438120.00), @('', 'Betriebs- und Geschäftsausstattung', 96310.25, 88745.00),
    @('B.', 'Umlaufvermögen'), @('I.', 'Vorräte', 356210.00, 374450.00), @('II.', 'Forderungen aus Lieferungen und Leistungen', 298764.18, 271330.92),
    @('', 'Sonstige Vermögensgegenstände', 22140.60, 19875.10), @('III.', 'Kassenbestand und Guthaben bei Kreditinstituten', 187340.72, 124108.35), @('C.', 'Rechnungsabgrenzungsposten', 8420.00, 7950.00),
    @('', 'Summe Aktiva', '=SUM(C8:C17)', '=SUM(D8:D17)', 'double'),
    @('', 'PASSIVA'), @('A.', 'Eigenkapital'), @('I.', 'Gezeichnetes Kapital', 100000.00, 100000.00), @('II.', 'Gewinnrücklagen', 420000.00, 380000.00),
    @('III.', 'Gewinnvortrag', "=C18-C21-C22-C24-SUM(C25:C31)", "=D18-D21-D22-D24-SUM(D25:D31)"), @('IV.', 'Jahresüberschuss', '=GuV!C26', '=GuV!D26'),
    @('B.', 'Rückstellungen für Pensionen', 146200.00, 139800.00), @('', 'Steuerrückstellungen', 38400.00, 21150.00), @('', 'Sonstige Rückstellungen', 61730.00, 57910.00),
    @('C.', 'Verbindlichkeiten gegenüber Kreditinstituten', 612500.00, 687500.00), @('', 'Verbindlichkeiten aus Lieferungen und Leistungen', 164218.44, 172904.33),
    @('', 'Sonstige Verbindlichkeiten', 48915.21, 45120.04), @('D.', 'Rechnungsabgrenzungsposten', 3600.00, 2900.00),
    @('', 'Summe Passiva', '=SUM(C21:C31)', '=SUM(D21:D31)', 'double'))

$sheet = New-Sheet $book 'Erläuterungen'
Style $sheet.Cells @{ font = 'Cambria'; size = 11 }
Widths $sheet A 5, 73
$notes = @(
    @('1', 'Der Jahresabschluss wurde nach den für kleine Kapitalgesellschaften geltenden Vorschriften aufgestellt. Die Gewinn- und Verlustrechnung ist nach dem Gesamtkostenverfahren gegliedert.'),
    @('2', 'Sachanlagen sind zu Anschaffungs- oder Herstellungskosten angesetzt, vermindert um planmäßige Abschreibungen. Geringwertige Wirtschaftsgüter bis 800 € werden im Jahr des Zugangs voll abgeschrieben.'),
    @('3', 'Die Vorräte wurden am 30. und 31. Dezember körperlich aufgenommen. Für Holz mit einer Lagerdauer von mehr als 18 Monaten besteht ein Abschlag von 15 %.'),
    @('4', 'Forderungen sind zum Nennwert bilanziert. Erkennbare Risiken sind durch Einzelwertberichtigungen in Höhe von 6.480,00 € berücksichtigt, das allgemeine Kreditrisiko durch einen pauschalen Abschlag von 1 %.'),
    @('5', 'Von den Verbindlichkeiten gegenüber Kreditinstituten haben 312.500 € eine Restlaufzeit von mehr als fünf Jahren. Sie sind durch Grundpfandrechte gesichert.'),
    @('6', 'Im Jahresdurchschnitt waren 21 Mitarbeiterinnen und Mitarbeiter beschäftigt (Vorjahr: 20), davon vier in Teilzeit und zwei in Ausbildung.'))
Put $sheet 'A1' @(, @('Erläuterungen'))
Put $sheet 'A3' $notes
Style $sheet.Range('A1') @{ size = 20; bold = $true; color = $blue }
Style $sheet.Range('A3:B8') @{ wrap = $true; down = 'Top' }
Style $sheet.Range('A3:A8') @{ bold = $true; across = 'Center' }
Style $sheet.Range('B3:B8') @{ across = 'Justify' }
[void] $sheet.Rows.Item('3:8').AutoFit()
Page $sheet @{ margins = 2, 2.4, 1.5, 2, 1, 1; LeftHeader = '&"Cambria,Kursiv"Jahresabschluss 2025'; RightHeader = '&"Cambria,Regular"&A'; RightFooter = 'Seite &P von &N' }
