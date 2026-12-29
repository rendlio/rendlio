# A yearly budget: a summary with a chart over twelve sheets, one per month, all of them formulas.
param($book, $pictures)

$months = 'January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'
$lines = @(
    @('Income'), @('Membership fees', 8200), @('Course fees', 5400), @('Room hire', 1650), @('Donations', 900), @('Interest', 45),
    @('Staff'), @('Salaries', 6900), @('Social insurance', 1180), @('Training', 220),
    @('Building'), @('Rent', 2450), @('Heating and power', 610), @('Cleaning', 380), @('Repairs', 270),
    @('Office'), @('Telephone and internet', 145), @('Postage', 60), @('Software licences', 210), @('Printing', 95), @('Insurance', 165))
$dark = Rgb 31 56 100
$pale = Rgb 221 230 243
$dice = @{ state = 20260101 }

$summary = $book.Worksheets.Item(1)
$summary.Name = 'Summary'
foreach ($month in $months) {
    $sheet = New-Sheet $book $month
    Style $sheet.Cells @{ font = 'Arial'; size = 10 }
    Widths $sheet A 30, 13, 13, 13, 11, 34
    $index = [Array]::IndexOf($months, $month)
    Put $sheet 'A1' @(@("Budget $month 2026"), @('Bramblewick Community Centre'))
    Style $sheet.Range('A1') @{ size = 16; bold = $true; color = $dark }
    Style $sheet.Range('A2') @{ italic = $true; color = (Rgb 90 90 90) }

    $rows = @(, @('', 'Budget', 'Actual', 'Difference', 'in %', 'Remark'))
    $heads = @(); $sums = @(); $row = 5; $from = 0; $group = $null
    foreach ($line in $lines + , @('End')) {
        if ($line.Count -eq 1) {
            if ($group) {
                $rows += , @("Total $($group.ToLower())", "=SUM(B$($from):B$($row - 1))", "=SUM(C$($from):C$($row - 1))", "=C$row-B$row", "=IF(B$row=0,0,D$row/B$row)", '')
                $sums += $row; $row++
            }
            if ($line[0] -eq 'End') { break }
            $group = $line[0]
            $rows += , @($group, '', '', '', '', '')
            $heads += $row; $row++; $from = $row
        }
        else {
            $plan = $line[1] + ($line[0] -eq 'Heating and power' -and $index -in 0, 1, 2, 10, 11 ? 240 : 0)
            $spent = $index -lt 11 ? [Math]::Round($plan * (Roll $dice 88 113) / 100.0, 2) : 0
            $remark = $index -lt 11 -and (Roll $dice 1 14) -eq 1 ? (Pick $dice 'Invoice still open', 'Two payments in one month', 'Includes December', 'See minutes of the board') : ''
            $rows += , @($line[0], $plan, $spent, "=C$row-B$row", "=IF(B$row=0,0,D$row/B$row)", $remark)
            $row++
        }
    }
    $rows += , @('Result', "=B$($sums[0])-B$($sums[1])-B$($sums[2])-B$($sums[3])", "=C$($sums[0])-C$($sums[1])-C$($sums[2])-C$($sums[3])", "=C$row-B$row", '', '')
    Put $sheet 'A4' $rows

    Style $sheet.Range("B5:D$row") @{ format = '#,##0.00;[Red]-#,##0.00;"-"' }
    Style $sheet.Range("E5:E$row") @{ format = '0.0%;[Red]-0.0%;"-"' }
    Style $sheet.Range('A4:F4') @{ bold = $true; fill = $dark; color = (Rgb 255 255 255) }
    Style $sheet.Range('B4:E4') @{ across = 'Right' }
    foreach ($head in $heads) { Style $sheet.Range("A$($head):F$head") @{ bold = $true; color = $dark }; Border $sheet.Range("A$($head):F$head") 'Bottom' 'Thin' $dark }
    foreach ($sum in $sums) { Style $sheet.Range("A$($sum):F$sum") @{ bold = $true; fill = $pale }; Border $sheet.Range("A$($sum):F$sum") 'Top' 'Hair' }
    Style $sheet.Range("A$($row):F$row") @{ bold = $true; size = 11; fill = $dark; color = (Rgb 255 255 255) }
    Style $sheet.Range("B$($row):D$row") @{ format = '#,##0.00;-#,##0.00' }
    Style $sheet.Range("F5:F$row") @{ size = 9; italic = $true; indent = 1 }
    Page $sheet @{ margins = 1.8, 2.2, 1.8, 1.8, 0.8, 0.8; fit = 1, 1; CenterHeader = '&"Arial,Bold"&A 2026'; LeftFooter = 'Budget 2026'; RightFooter = 'Page &P of &N' }
}
$result = $row

Style $summary.Cells @{ font = 'Arial'; size = 9 }
Widths $summary A (@(24) + @(9.5) * 12 + @(11.5))
Put $summary 'A1' @(@('Budget 2026: all months'), @('Bramblewick Community Centre, amounts in EUR'))
Style $summary.Range('A1') @{ size = 18; bold = $true; color = $dark }
Style $summary.Range('A2') @{ italic = $true }
$rows = @(, (@('Actual') + ($months | ForEach-Object { $_.Substring(0, 3) }) + @('Year')))
$row = 5
for ($at = 0; $at -lt $sums.Count; $at++) {
    $name = ('Income', 'Staff', 'Building', 'Office')[$at]
    $rows += , (@($name) + ($months | ForEach-Object { "=$_!C$($sums[$at])" }) + @("=SUM(B$($row):M$row)"))
    $row++
}
$letters = 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L', 'M', 'N'
$rows += , (@('Result') + ($letters | ForEach-Object { "=$($_)5-SUM($($_)6:$($_)8)" }))
$rows += , (@('Budgeted result') + ($months | ForEach-Object { "=$_!B$result" }) + @('=SUM(B10:M10)'))
$rows += , (@('Better or worse') + ($letters | ForEach-Object { "=$($_)9-$($_)10" }))
Put $summary 'A4' $rows
Style $summary.Range('B5:N11') @{ format = '#,##0;[Red]-#,##0;"-"' }
Style $summary.Range('A4:N4') @{ bold = $true; fill = $dark; color = (Rgb 255 255 255); across = 'Center' }
Style $summary.Range('A9:N9') @{ bold = $true; fill = $pale }
Border $summary.Range('A4:N11') 'Grid' 'Thin' (Rgb 160 170 190)
Border $summary.Range('N4:N11') 'Left' 'Medium' $dark
[void] $summary.Range('B11:N11').FormatConditions.AddColorScale(3)

$chart = Chart $summary 'A13:N34' 51 $summary.Range('A4:M8') 'Income and costs by month'
$chart.HasLegend = $true
$chart.Legend.Position = -4107
$chart.Axes(2).TickLabels.NumberFormat = '#,##0'

Page $summary @{ landscape = $true; margins = 1.5, 1.9, 1.5, 1.6, 0.8, 0.7; fit = 1, 1; centered = $true; LeftFooter = 'Bramblewick Community Centre'; CenterFooter = 'Budget 2026'; RightFooter = 'Page &P of &N' }
