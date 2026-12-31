# The ledger of a bank at the end of the year, with every way a number can be written: currencies, fractions, eras, #####.
param($book, $pictures)

$ink = Rgb 30 60 50
$band = Rgb 226 239 232
$white = Rgb 255 255 255
$grey = Rgb 120 130 125
$dice = @{ state = 1931 }

# ---------------------------------------------------------------- 1. Balance
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Balance'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Cambria'; size = 10 }
Widths $sheet A 1.5, 27, 16.5, 16.5, 11.5, 8.5, 6.5
$sheet.Range('B1').Value2 = 'Halden & Moor Bank'
Style $sheet.Range('B1') @{ size = 22; bold = $true; color = $ink; height = 32 }
$sheet.Range('B2').Value2 = 46387
$sheet.Range('B2:E2').Merge()
Style $sheet.Range('B2:E2') @{ format = '"Balance of the treasury on "[$-809]dddd, d mmmm yyyy;@'; italic = $true; across = 'Left' }
Put $sheet 'B4' @(@('In the currency of the account', '2026', '2025', 'Change', 'of all', 'Mark'),
    @('Cash at the central bank', 18450233.45, 17200110.05, '=C5-D5', '=C5/C$17', '=IF(E5<0,-1,1)'),
    @('Nostro, euro', 7712004.1, -250000.5, '=C6-D6', '=C6/C$17', '=IF(E6<0,-1,1)'),
    @('Nostro, US dollar', -1204566.789, 3300120, '=C7-D7', '=C7/C$17', '=IF(E7<0,-1,1)'),
    @('Nostro, yen', 912345678.9, 887654321.1, '=C8-D8', '=C8/C$17', '=IF(E8<0,-1,1)'),
    @('Nostro, rupee', 123456789.01, 98765432.1, '=C9-D9', '=C9/C$17', '=IF(E9<0,-1,1)'),
    @('Nostro, dirham', 45120.75, -45120.75, '=C10-D10', '=C10/C$17', '=IF(E10<0,-1,1)'),
    @('Gold, kilograms', 1.2345, 0, '=C11-D11', '=C11/C$17', '=IF(E11<0,-1,1)'),
    @('Loans to customers', 250000000, 262500000, '=C12-D12', '=C12/C$17', '=IF(E12<0,-1,1)'),
    @('Value adjustments', -3125000.005, -2999999.995, '=C13-D13', '=C13/C$17', '=IF(E13<0,-1,1)'),
    @('Suspense account', '=0*-1', '=-0.001', '=C14-D14', '=C14/C$17', 0),
    @('Not yet known', 'open', 'n/a', '=C15-D15', '=C15/C$17', '?'),
    @('Rounding', '=0.1+0.2-0.3', '=1-0.9-0.1', '=C16-D16', '=C16/C$17', 0),
    @('Sum of all', '=SUM(C5:C16)', '=SUM(D5:D16)', '=C17-D17', '=SUM(F5:F14)', '=SIGN(E17)'))
$account = '_(* #,##0.00_);_(* (#,##0.00);_(* "–"??_);_(@_)'
$formats = '_ [$CHF] * #,##0.00_ ;[Red]_ [$CHF] * -#,##0.00_ ;_ [$CHF] * "-"??_ ;_ @_ ', '_-[$€-2] * #,##0.00_-;-[$€-2] * #,##0.00_-;_-[$€-2] * "-"??_-;_-@_-', '_([$$-409]* #,##0.00_);[Red]_([$$-409]* (#,##0.00);_([$$-409]* "-"??_);_(@_)',
    '[$¥-411]#,##0;[Red]-[$¥-411]#,##0', '[$₹-4009] #,##,##0.00', '[$د.إ.‏-3801] #,##0.00;[Red]([$د.إ.‏-3801] #,##0.00)', '0.0000" kg"', '#,##0.00,,"  million";-#,##0.00,,"  million"', $account, $account, '#,##0.00_);[Red](#,##0.00);"nil"_);[Blue]"» "@_)', '0.00E+00;-0.00E+00;"zero"', '#,##0.00_);[Color10](#,##0.00)'
for ($at = 0; $at -lt $formats.Count; $at++) { Style $sheet.Range("C$(5 + $at):D$(5 + $at)") @{ format = $formats[$at] } }
Style $sheet.Range('E5:E17') @{ format = '[Color10]+#,##0.0,"k";[Red]-#,##0.0,"k";0;[Magenta]@' }
Style $sheet.Range('F5:F17') @{ format = '[>=0.5]"over "0%;[<0][Red]-0.0%;0.00%' }
Style $sheet.Range('G5:G17') @{ format = '[Color10]"▲";[Red]"▼";"■";"?"'; across = 'Center' }
Style $sheet.Range('B4:G4') @{ bold = $true; fill = $ink; color = $white }
Style $sheet.Range('C4:G4') @{ across = 'Right' }
Style $sheet.Range('B17:G17') @{ bold = $true }
Border $sheet.Range('B17:G17') 'Top' 'Thin' $ink
$double = $sheet.Range('B17:G17').Borders.Item(9)
$double.LineStyle = -4119
$double.Color = $ink
Border $sheet.Range('B5:G16') 'InsideH' 'Hair' $grey

# The same sum in columns that are too narrow for it, and what stands there then.
Put $sheet 'B20' @(@('Too wide for its column', '', '', '', ''), @('=C17', '=C17', '=C17', '=C17', '=C17', '=C17'))
Style $sheet.Range('B20') @{ bold = $true; color = $ink }
Style $sheet.Range('B21:G21') @{ format = '[$CHF] #,##0.00' }
Put $sheet 'B22' @(@('=C8*1000', '=C8*1000', '=C8*1000', '=C8*1000', '=C8*1000', '=C8*1000'), @(46387, 46387, 46387, 46387, 46387, 46387), @('Text is never too wide', '', '', '="Text is cut"', '=1/0', 'over'))
Style $sheet.Range('B23:G23') @{ format = 'dddd, d mmmm yyyy' }
Style $sheet.Range('F22') @{ across = 'Left'; format = '#,##0' }
$sheet.Range('G22').ShrinkToFit = $true
$sheet.Range('G22').NumberFormat = '#,##0'
Border $sheet.Range('B21:G24') 'Grid' 'Hair' $grey
Style $sheet.Range('B26:G27') @{ merge = $true; format = '"In words: "[DBNum2][$-804]General"元整"'; size = 13; across = 'Center'; down = 'Center'; fill = $band }
$sheet.Range('B26').Value2 = 1234567
$sheet.Range('B29:C29').Merge()
$sheet.Range('B29').Formula = '=C17'
Style $sheet.Range('B29') @{ format = '**#,##0.00" CHF"'; bold = $true; font = 'Courier New' }
$sheet.Range('D29:G29').Merge()
$sheet.Range('D29').Value2 = 'Pay to'
Style $sheet.Range('D29') @{ format = '@*.' ; font = 'Courier New' }
Border $sheet.Range('B29:G29') 'Left', 'Right', 'Top', 'Bottom' 'Medium' $ink
Page $sheet @{ margins = 1.8, 2, 1.5, 1.8, 0.8, 0.8; LeftHeader = '&"Cambria,Bold"Halden && Moor Bank'; RightHeader = 'Ledger 2026'; CenterFooter = 'Page &P+1 of &N' }

# ---------------------------------------------------------------- 2. Annex A: the formats of the house
$annex = New-Sheet $book 'Annex A'
Style $annex.Cells @{ font = 'Calibri'; size = 9.5 }
Widths $annex A 4.5, 26, 15, 15, 13, 13, 45
Put $annex 'A1' @(@('Annex A: how a number is written in this house'), @('No', 'What', 'Above zero', 'Below zero', 'Zero', 'A word', 'Format'))
Style $annex.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
$list = @(
    @('Whole number', 1234567.5, '0'), @('In thousands with sign', 1234567.5, '+#,##0;-#,##0;±0'), @('No first zero', 0.4567, '.00'), @('Two or no places', 12.5, '0.##'), @('Places under each other', 12.5, '???0.0??'),
    @('Places under each other', 1234.125, '???0.0??'), @('Fixed eight digits', 4711, '00000000'), @('Telephone', 5550199, '000\-00\ 00'), @('Account', 1234567890123, '00-00000-0-000000'), @('Percent', 0.12345, '0.0%'), @('Percent of a percent', 0.12345, '0.00%%'),
    @('Millions with one place', 98765432.1, '0.0,,'), @('Thousands of thousands', 98765432.1, '#,##0,,;(#,##0,,);"less than half"'), @('Third', 0.3333333, '# ?/?'), @('Two digits', 3.14159265, '# ??/??'), @('Three digits', 3.14159265, '# ???/???'), @('Eighths', 99.625, '# ?/8'),
    @('Thirty-seconds, as bonds', 101.71875, '#\-??/32'), @('Hundredths', 0.755, '# ??/100'), @('Only a fraction', 2.75, '?/?'), @('Whole number as fraction', 7, '# ?/?'), @('Almost one', 0.99999, '# ?/?'),
    @('Exponent', 299792458, '0.00E+00'), @('Exponent without plus', 299792458, '0.00E-00'), @('In steps of three', 299792458, '##0.0E+0'), @('In steps of three, small', 0.000001234, '##0.00E+0'), @('The largest', 1e307, '0.0E+0'), @('The largest, General', 9.99999999999999e307, 'General'), @('The smallest', 2.2250738585072e-308, '0.0000E+000'),
    @('Fifteen digits', 123456789012345, '#,##0'), @('More than fifteen', 1234567890123456789, '#,##0'), @('Many places', 0.123456789012345678, '0.000000000000000000'), @('Thirty places', 0.1, '0.000000000000000000000000000000'),
    @('Seconds of a race', 0.0012345678, 'mm:ss.000'), @('Elapsed hours', 12.3456, '[h]:mm:ss'), @('Elapsed minutes', 1.5, '[mm]" min"'), @('Elapsed seconds', 1.5, '[ss].00'), @('Half of the day', 0.75, 'h:mm AM/PM'), @('Half of the day, short', 0.25, 'h A/P'), @('Minutes after hours', 0.52, 'hh"h"mm'),
    @('Literals of every kind', 42, '"No "0\!" ("$0")"_-€'), @('Filled with stars', 42, '**0'), @('Filled in the middle', 42, '"CHF"*.0.00'), @('Filled after', 42, '0*_'), @('Space as wide as a W', 42, '_W0_W'), @('Every sign its colour', 42, '[Blue]0;[Red]-0;[Green]0;[Magenta]@'), @('Colours of the palette', 42, '[Color3]0;[Color46]-0;[Color13]0;[Color50]@'),
    @('Two conditions', 1500, '[>1000][Blue]"high "0;[<-1000][Red]"low "0;"between "0'), @('Below a limit', 0.5, '[<1]0.00" cm";0" m"'), @('Only words', 42, ';;;"only: "@'), @('Hidden', 42, ';;;'), @('Minus is hidden', 42, '0;;0'), @('One section for all', 42, '0.0"x"'), @('General and words', 1234.5678, 'General" pieces"'), @('Negative General', 1234.5678, 'General;[Red]"minus "General;"nothing"'),
    @('Swiss', 1234567.891, "[`$-807]#,##0.00"), @('German', 1234567.891, '[$-407]#,##0.00'), @('Indian', 1234567.891, '[$-4009]#,##0.00'), @('Thai digits', 1234567.891, '[$-D000000]#,##0.00'), @('Arabic digits', 1234567.891, '[$-2000000]#,##0.00'), @('Hindi digits', 1234567.891, '[$-4000000]#,##0.00'),
    @('Chinese, small', 12345.67, '[DBNum1][$-804]General'), @('Chinese, for cheques', 12345.67, '[DBNum2][$-804]General'), @('Chinese, wide', 12345.67, '[DBNum3][$-804]0.00'), @('Japanese, small', 12345, '[DBNum1][$-411]General'), @('Japanese, for deeds', 12345, '[DBNum2][$-411]General'), @('Korean', 12345, '[DBNum4][$-412]General'))
$rows = @()
$row = 3
foreach ($one in $list) { $rows += , @(($row - 2), $one[0], $one[1], "=-C$row", '=0*1', 'word', ("'" + $one[2])); $row++ }
Put $annex 'A3' $rows
$last = $row - 1
$row = 3
$refused = @()
foreach ($one in $list) {
    try { [RealWorkbooks.Com]::Set($annex.Range("C$($row):F$row"), 'NumberFormat', $one[2]) } catch { $refused += $one[2] }
    $row++
}
if ($refused) { Write-Warning "Excel refuses: $($refused -join '  |  ')" }
Style $annex.Range('A2:G2') @{ bold = $true; fill = $ink; color = $white; height = 20; down = 'Center' }
Style $annex.Range("A3:A$last") @{ format = '00'; color = $grey; across = 'Center' }
Style $annex.Range("G3:G$last") @{ font = 'Courier New'; size = 8; color = $grey; indent = 1 }
Border $annex.Range("A3:G$last") 'InsideH', 'Bottom' 'Hair' $grey
Border $annex.Range("C3:F$last") 'InsideV', 'Left', 'Right' 'Hair' $grey
for ($at = 3; $at -le $last; $at += 2) { $annex.Range("A$($at):G$at").Interior.Color = $band }
Page $annex @{ margins = 1.2, 1.6, 1.2, 1.5, 0.7, 0.7; rows = '$1:$2'; fit = 1, 0; CenterFooter = 'A-&P'; RightHeader = '&A' }

# ---------------------------------------------------------------- 3. Annex B: days and hours
$days = New-Sheet $book 'Annex B'
Style $days.Cells @{ font = 'Segoe UI'; size = 9 }
Widths $days A 25, 21, 21, 21, 21, 21
Put $days 'A1' @(@('Annex B: days, hours and calendars'), @('The day', 0, 1, 59, 60, 61), @('Format', 0, 1, 59, 60, 61))
$days.Range('B2').Value2 = 0.5
Put $days 'B2' @(, @(0.5, 1, 60, 46387.75, 2958465.99))
Style $days.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
$moments = @(
    @('ISO', 'yyyy-mm-dd hh:mm'), @('One letter each', 'd/m/yy mmmmm'), @('American', '[$-409]mmmm d, yyyy h:mm AM/PM;@'), @('German', '[$-807]dd. MMMM yyyy'), @('German', '[$-407]ddd, d. mmm yyyy'), @('French', '[$-40C]dddd d mmmm yyyy'), @('Romansh', '[$-417]dddd, d mmmm yyyy'), @('Romanian', '[$-418]d mmmm yyyy'), @('Greek', '[$-408]d mmmm yyyy'), @('Russian', '[$-419]d mmmm yyyy "г."'),
    @('Polish', '[$-415]d mmmm yyyy'), @('Turkish', '[$-41F]d mmmm yyyy dddd'), @('Hebrew', '[$-40D]dddd d mmmm yyyy'), @('Arabic', '[$-401]d mmmm yyyy'), @('Arabic, Hijri', '[$-1170401]B2d mmmm yyyy;@'), @('Persian', '[$-429]d mmmm yyyy'), @('Thai, Buddhist year', '[$-41E]d mmmm bbbb'), @('Thai, Thai digits', '[$-D07041E]d mmmm yyyy;@'), @('Hindi', '[$-4000439]d mmmm yyyy'),
    @('Chinese', '[$-804]yyyy"年"m"月"d"日" aaaa'), @('Chinese, in words', '[DBNum1][$-804]yyyy"年"m"月"d"日"'), @('Taiwan, year of the republic', '[$-404]e"年"m"月"d"日"'), @('Japanese, era', '[$-411]ggge"年"m"月"d"日"'), @('Japanese, era, short', '[$-411]ge.m.d'), @('Japanese, one letter', '[$-411]gge.mm.dd aaa'), @('Korean', '[$-412]yyyy"년" m"월" d"일" dddd'), @('As the computer says, long', '[$-F800]dddd, mmmm dd, yyyy'), @('As the computer says, time', '[$-F400]h:mm:ss AM/PM'),
    @('Built in, number 14', 'm/d/yyyy'), @('Built in, number 22', 'm/d/yyyy h:mm'), @('Elapsed', '[h]:mm'), @('A number', 'General'))
$rows = @()
foreach ($one in $moments) { $rows += , @($one[0], '=B$2', '=C$2', '=D$2', '=E$2', '=F$2') }
Put $days 'A4' $rows
$row = 4
$refused = @()
foreach ($one in $moments) {
    try { [RealWorkbooks.Com]::Set($days.Range("B$($row):F$row"), 'NumberFormat', $one[1]) } catch { $refused += $one[1] }
    $row++
}
if ($refused) { Write-Warning "Excel refuses: $($refused -join '  |  ')" }
Put $days 'A3' @(, @('Format', '="noon of day 0"', '="day 1"', '="29 February 1900"', '="end of 2026"', '="the last day"'))
Style $days.Range('A2:F3') @{ bold = $true; fill = $ink; color = $white; across = 'Right' }
Style $days.Range('A2:A3') @{ across = 'Left' }
$days.Range("B4:F$($row - 1)").HorizontalAlignment = $AlignOf.Right
Border $days.Range("A4:F$($row - 1)") 'InsideH', 'Bottom', 'InsideV' 'Hair' $grey
Put $days "A$($row + 1)" @(@('Before the calendar', -1, -0.5, 2958466, 1e10, '1 January 1899'), @('Hours', -0.25, '=TIME(25,61,61)', 0.999999, 1.999999, '24:00:00'))
Style $days.Range("B$($row + 1):F$($row + 1)") @{ format = 'd mmm yyyy' }
Style $days.Range("B$($row + 2):F$($row + 2)") @{ format = '[h]:mm:ss' }
Border $days.Range("A$($row + 1):F$($row + 2)") 'Grid' 'Thin' $ink
Page $days @{ landscape = $true; margins = 1.2, 1.5, 1.2, 1.3, 0.6, 0.6; rows = '$2:$3'; fit = 1, 2; RightHeader = '&A'; CenterFooter = 'B-&P' }

# ---------------------------------------------------------------- 4. Annex C: General in columns of every width
$plain = New-Sheet $book 'Annex C'
Style $plain.Cells @{ font = 'Calibri'; size = 11 }
$widths = 0.5, 1, 1.5, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 15
Widths $plain A (@(17) + $widths)
$plain.Range('A1').Value2 = 'Annex C: a number without a format, in columns of every width'
Style $plain.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
Put $plain 'A2' @(, (@('Width') + $widths))
$values = '=1/3', '=-1/3', '=2/3', '=1/30000', '=1234567.891', '=-1234567.891', '=123456789012', '=12345678901', '=99999999999.9', '=999999.5', '=0.00001234', '=1E+307', '=-1E-307', '=1E+20', '=1E+21', '=0.1+0.2', '=1-0.9', '=0*-1', '=-9.5', '=100000', '=TRUE', '=NA()', '=1/0', '="text"', '="a longer text"', '=9.99999999999', '=0.0000999999', '=12345.6789012345'
$rows = @()
$row = 3
foreach ($value in $values) { $rows += , (@(("'" + $value.Substring(1))) + @($value) * $widths.Count); $row++ }
Put $plain 'A3' $rows
Style $plain.Range('A2:Q2') @{ bold = $true; fill = $ink; color = $white; size = 7; across = 'Center' }
Style $plain.Range("A3:A$($row - 1)") @{ font = 'Courier New'; size = 8; color = $grey }
Border $plain.Range("A2:Q$($row - 1)") 'Grid' 'Hair' $grey
$plain.Range("B$($row - 1):Q$($row - 1)").Font.Size = 8
Page $plain @{ landscape = $true; margins = 1, 1.4, 1, 1.2, 0.6, 0.6; RightHeader = '&A'; CenterFooter = 'C-&P'; fit = 1, 1 }

# ---------------------------------------------------------------- 5. Postings, without zeros
$book_ = New-Sheet $book 'Postings'
Style $book_.Cells @{ font = 'Calibri'; size = 9 }
Widths $book_ A 9, 8, 25, 12, 12, 13, 8.5, 9.2, 9
Put $book_ 'A1' @(@('Postings of December 2026'), @('Day', 'Hour', 'Text', 'Debit', 'Credit', 'Balance', 'Rate', 'Price', 'Took'))
Style $book_.Range('A1') @{ size = 15; bold = $true; color = $ink; height = 26 }
$texts = 'Transfer', 'Standing order', 'Exchange', 'Bond, coupon', 'Fee', 'Correction', 'Card', 'Interest'
$rows = @()
$row = 3
$first = 3
$sums = @()
for ($day = 1; $day -le 14; $day++) {
    $first = $row
    $count = Roll $dice 5 11
    for ($at = 0; $at -lt $count; $at++) {
        $debit = (Roll $dice 0 3) -eq 0 ? (Roll $dice 1 99999999) / 100 : 0
        $credit = $debit ? 0 : (Roll $dice -500000 9999999) / 100
        $rows += , @((46357 + $day), ((Roll $dice 0 86399) / 86400), ((Pick $dice $texts) + ' ' + (Roll $dice 1000 9999)), $debit, $credit, "=N(F$($row - 1))+E$row-D$row", ((Roll $dice 0 500) / 10000), (98 + (Roll $dice 0 255) / 64), ((Roll $dice 0 300000) / 86400))
        $row++
    }
    $rows += , @("Day $day", '', '', "=SUBTOTAL(9,D$($first):D$($row - 1))", "=SUBTOTAL(9,E$($first):E$($row - 1))", "=F$($row - 1)", '', '', "=SUBTOTAL(9,I$($first):I$($row - 1))")
    $sums += $row
    $row++
}
Put $book_ 'A3' $rows
$last = $row - 1
Style $book_.Range("A3:A$last") @{ format = '[$-807]ddd d.m.;@'; across = 'Left' }
Style $book_.Range("B3:B$last") @{ format = 'hh:mm:ss' }
Style $book_.Range("C3:C$last") @{ format = '@*.' }
Style $book_.Range("D3:F$last") @{ format = '#,##0.00_ ;[Red]-#,##0.00_ ' }
Style $book_.Range("G3:G$last") @{ format = '0.00%' }
Style $book_.Range("H3:H$last") @{ format = '# ??/64' }
Style $book_.Range("I3:I$last") @{ format = '[h]:mm:ss' }
Style $book_.Range('A2:I2') @{ bold = $true; fill = $ink; color = $white; across = 'Right' }
$from = 3
foreach ($sum in $sums) {
    Style $book_.Range("A$($sum):I$sum") @{ bold = $true; fill = $band }
    Border $book_.Range("A$($sum):I$sum") 'Top' 'Thin' $ink
    [void] $book_.Range("$($from):$($sum - 1)").Rows.Group()
    $from = $sum + 1
}
# Three days are folded: their rows are hidden, their sums stay.
foreach ($at in 2, 3, 9) { $book_.Rows.Item($sums[$at]).ShowDetail = $false }
[void] $book_.Activate()
$book.Application.ActiveWindow.DisplayZeros = $false
$book.Application.ActiveWindow.DisplayGridlines = $true
Page $book_ @{ margins = 1.5, 1.8, 1.5, 1.8, 0.8, 0.8; fit = 1, 0; rows = '$1:$2'; gridlines = $true; RightFooter = '&P'; LeftFooter = '&A' }
