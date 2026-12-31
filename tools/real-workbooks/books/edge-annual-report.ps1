# The yearly report of an invented maker of instruments, twenty sheets and a hidden one, as its finance department hands it over:
# statements with notes, segments with charts, pivot tables over a ledger, spilled lists, a sheet that is only a chart, signatures.
param($book, $pictures)

$app = $book.Application
$dice = @{ state = 1887 }
$ink = Rgb 32 42 68; $brass = Rgb 184 134 46; $mist = Rgb 238 240 245; $line = Rgb 176 180 192; $white = Rgb 255 255 255; $red = Rgb 176 32 48
$firm = 'Tarnwick Instruments plc'
$footer = '&"Georgia,Italic"&8Tarnwick Instruments plc, annual report 2025'
$money = '#,##0_);[Red](#,##0);"–"_)'

$sheets = @{}
$all = 'Cover', 'Contents', 'Key figures', 'Income', 'Balance', 'Cash flow', 'Equity', 'Segments', 'Regions', 'Months', 'Budget', 'People', 'Assets', 'Leases', 'Tax', 'Notes', 'Risks', 'Five years', 'Ledger', 'Signatures'
foreach ($name in $all) {
    $one = $name -eq 'Cover' ? $book.Worksheets.Item(1) : (New-Sheet $book $name)
    $one.Name = $name; $sheets[$name] = $one
    Style $one.Cells @{ font = 'Georgia'; size = 9 }
}
function Title($sheet, [string] $title, [string] $below, [string] $to) {
    Put $sheet 'A1' @(@($title), @($below))
    Style $sheet.Range('A1') @{ size = 17; bold = $true; color = $ink; height = 27 }
    Style $sheet.Range('A2') @{ italic = $true; color = $brass }
    Border $sheet.Range("A2:$($to)2") 'Bottom' 'Medium' $brass
}
function Heads($range) { Style $range @{ bold = $true; fill = $ink; color = $white; wrap = $true; across = 'Center'; down = 'Center' } }
function Sheet-Page($sheet, [hashtable] $more) {
    $with = @{ margins = 1.8, 2, 1.8, 1.8, 0.9, 0.8; LeftHeader = '&8&A'; CenterFooter = $footer; RightFooter = '&8&P' }
    foreach ($name in $more.Keys) { $with[$name] = $more[$name] }
    Page $sheet $with
}

# ---- Ledger: what everything else is added up from ----
$s = $sheets['Ledger']
$groups = 'Balances', 'Barometers', 'Compasses', 'Service'; $regions = 'North', 'Continent', 'Overseas'; $makers = 'Direct', 'Dealers', 'Web'
$rows = [Collections.Generic.List[object]]::new(); $rows.Add(@('Entry', 'Day', 'Segment', 'Region', 'Way', 'Pieces', 'Price', 'Discount', 'Sales', 'Cost'))
for ($at = 1; $at -le 360; $at++) {
    $r = $at + 3; $g = Roll $dice 0 3
    $rows.Add(@("E-$('{0:0000}' -f $at)", [DateTime]::new(2025, 1, 1).AddDays([Math]::Floor(($at - 1) * 365 / 360)), $groups[$g], (Pick $dice $regions), (Pick $dice $makers), ($at % 71 -eq 0 ? -3 : (Roll $dice 1 60)), (@(1240, 385.5, 219.9, 96)[$g]), ((Roll $dice 0 4) * 0.05), "=F$r*G$r*(1-H$r)", "=ROUND(I$r*$(0.41 + $g * 0.06),2)"))
}
Put $s 'A3' $rows.ToArray()
Title $s 'Ledger of sales' 'Every entry of the year; the filter of the auditors is still on.' 'J'
$table = Table $s 'A3:J363' 'Ledger' 'TableStyleMedium15'
$table.ShowTotals = $true; $table.ListColumns.Item('Sales').TotalsCalculation = 1; $table.ListColumns.Item('Cost').TotalsCalculation = 1; $table.ListColumns.Item('Pieces').TotalsCalculation = 1
Style $s.Range('B4:B363') @{ format = 'dd mmm'; across = 'Center' }; Style $s.Range('G4:G364,I4:J364') @{ format = '#,##0.00' }; Style $s.Range('H4:H363') @{ format = '0%;;' }
Widths $s A 9, 9, 12, 12, 10, 9, 11, 10, 13, 13
[void] $table.Range.AutoFilter(3, 'Compasses')
Sheet-Page $s @{ rows = '$3:$3'; fit = 1, 0 }

# ---- Income: grouped lines, notes as small figures, negative in brackets ----
$s = $sheets['Income']
Title $s 'Income statement' 'for the year that ended on 31 December, in thousands' 'G'
$lines = @(
    @('Sales', '2', '=SUM(D7:D10)', 41210, 1), @('Balances', '', '=ROUND(SUMIFS(Ledger[Sales],Ledger[Segment],TRIM(A7))/100,0)', 19850, 2), @('Barometers', '', '=ROUND(SUMIFS(Ledger[Sales],Ledger[Segment],TRIM(A8))/100,0)', 9120, 2), @('Compasses', '', '=ROUND(SUMIFS(Ledger[Sales],Ledger[Segment],TRIM(A9))/100,0)', 7340, 2), @('Service', '', '=ROUND(SUMIFS(Ledger[Sales],Ledger[Segment],TRIM(A10))/100,0)', 4900, 2),
    @('Cost of what was sold', '3', '=-ROUND(SUM(Ledger[Cost])/100,0)', -21780, 0), @('Gross profit', '', '=D6+D11', '=E6+E11', 1),
    @('Research', '4', -4210, -3985, 0), @('Sales and transport', '', -5122.4, -4890, 0), @('Offices', '5', -3011, -3340, 0), @('Of this: moving house', '', -12, -410, 2), @('Other income', '', 218, 0, 0),
    @('Operating profit', '', '=SUM(D12:D15)+D17', '=SUM(E12:E15)+E17', 1), @('Interest received', '', 44, 61, 0), @('Interest paid', '13', -612, -705, 0), @('Before tax', '', '=SUM(D18:D20)', '=SUM(E18:E20)', 1), @('Tax', '14', '=-ROUND(D21*0.236,0)', '=-ROUND(E21*0.241,0)', 0), @('Profit of the year', '', '=D21+D22', '=E21+E22', 3))
$rows = @(, @('', 'Note', '', '2025', '2024', 'Change', 'of sales')); $r = 6
foreach ($one in $lines) { $rows += , @($one[0], $one[1], '', $one[2], $one[3], "=IF(E$r=0,`"new`",D$r/E$r-1)", "=D$r/D`$6"); $r++ }
$rows[0][3] = "'2025"; $rows[0][4] = "'2024"
Put $s 'A5' $rows
Heads $s.Range('A5:G5')
for ($r = 6; $r -le 23; $r++) {
    $kind = $lines[$r - 6][4]
    if ($kind -eq 1 -or $kind -eq 3) { Style $s.Range("A$($r):G$r") @{ bold = $true; fill = $mist }; Border $s.Range("D$($r):E$r") 'Top' 'Thin' $ink }
    if ($kind -eq 2) { Style $s.Range("A$($r):G$r") @{ italic = $true; size = 8 }; $s.Range("A$r").IndentLevel = 2 }
    if ($kind -eq 3) { $s.Range("D$($r):E$r").Borders.Item(9).LineStyle = -4119; $s.Range("D$($r):E$r").Font.Underline = 5 }
}
Style $s.Range('D6:E23') @{ format = $money }; Style $s.Range('F6:F23') @{ format = '+0.0%;[Red]-0.0%;0.0%'; across = 'Right' }; Style $s.Range('G6:G23') @{ format = '0.0%_);(0.0%)' }
Style $s.Range('B6:B23') @{ across = 'Center'; color = $brass }
[void] $s.Range('7:10').Rows.Group(); [void] $s.Range('16:16').Rows.Group()
Put $s 'A25' @(, @('Earnings a share1, in pence: 38.2 (31.9). CO2 for each thousand of sales: 41 kg.'))
$s.Range('A25').Characters(17, 1).Font.Superscript = $true; $s.Range('A25').Characters(50, 1).Font.Subscript = $true; $s.Range('A25').Characters(31, 4).Font.Bold = $true
Put $s 'A26' @(, @('1 After the split of the shares; see note 9.')); Style $s.Range('A26') @{ size = 7 }
Widths $s A 30, 6, 2, 13, 13, 11, 10
$drawn = Chart $s 'A28:G46' 57 $s.Range('A13:A15,D13:D15') 'Where the money went, 2025 and 2024'
$extra = $drawn.SeriesCollection().NewSeries(); $extra.Values = $s.Range('E13:E15'); $extra.Name = "='Income'!`$E`$5"; $drawn.SeriesCollection(1).Name = "='Income'!`$D`$5"
$drawn.HasLegend = $true; $drawn.Axes(1).TickLabelPosition = 4; $drawn.SeriesCollection(1).InvertIfNegative = $false; $extra.InvertIfNegative = $false; $drawn.SeriesCollection(1).HasDataLabels = $true
Sheet-Page $s @{ fit = 1, 1; centered = $true }

# ---- Balance: two halves side by side, that have to meet ----
$s = $sheets['Balance']
Title $s 'Balance sheet' 'on 31 December, in thousands' 'I'
$left = @(@('What the company has', '', ''), @('Land and houses', 18400, 18920), @('Machines', 9312, 8740), @('Patents', 1205, 1410), @('Goodwill', 0, 2100), @('Shares in others', 640, 640), @('Stock', 8230, 7911), @('Owed by customers', 6120, 6655), @('Cash', '=D22-SUM(B7:B13)', '=I22-SUM(C7:C13)'))
$owed = @(@('Where it came from', '', ''), @('Share capital', 5000, 5000), @('Reserves', 17800, 16300), @('Profit of the year', '=Income!D23', '=Income!E23'), @('Long loans', 9800, 11200), @('Leases', '=ROUND(SUM(Leases!E5#)/1000,0)', 2310), @('Pensions', 3120, 2990), @('Owed to suppliers', 4015, 4377), @('Tax', '=-Income!D22', '=-Income!E22'))
$rows = for ($at = 0; $at -lt 9; $at++) { , @($left[$at][0], $left[$at][1], $left[$at][2], '', '', '', $owed[$at][0], $owed[$at][1], $owed[$at][2]) }
Put $s 'A6' $rows
Put $s 'A5' @(, @('', "'2025", "'2024", '', '', '', '', "'2025", "'2024"))
Put $s 'A22' @(, @('Together', '=SUM(B7:B14)', '=SUM(C7:C14)', '=SUM(H7:H14)', '', '', 'Together', '=SUM(H7:H14)', '=SUM(I7:I14)'))
Heads $s.Range('A5:C5,G5:I5'); Style $s.Range('A6:C6,G6:I6') @{ bold = $true; color = $brass; size = 11 }
Style $s.Range('A22:C22,G22:I22') @{ bold = $true; fill = $mist }; Style $s.Range('B7:D22,H7:I22') @{ format = $money }; $s.Range('D22').NumberFormat = ';;;'
Border $s.Range('B22:C22') 'Top' 'Thin'; Border $s.Range('H22:I22') 'Top' 'Thin'; $s.Range('B22:C22').Borders.Item(9).LineStyle = -4119; $s.Range('H22:I22').Borders.Item(9).LineStyle = -4119
$cross = $s.Range('A15:C21'); [void] $cross.Merge(); $cross.Borders.Item(6).LineStyle = 1; $cross.Borders.Item(6).Color = $line
$cross = $s.Range('G15:I21'); [void] $cross.Merge(); $cross.Borders.Item(5).LineStyle = 1; $cross.Borders.Item(6).LineStyle = 1; $cross.Borders.Item(5).Weight = -4138
Style $s.Range('D5:F21') @{ merge = $true; turn = -4166; across = 'Center'; down = 'Center'; bold = $true; color = $white; fill = $brass; size = 10 }; [RealWorkbooks.Com]::Set($s.Range('D5'), 'Value2', ('BOTH SIDES MEET'))
Widths $s A 21, 11, 11, 2, 2, 2, 21, 11, 11
Put $s 'A24' @(, @('=IF(ROUND(B22-H22,0)=0,"The two sides meet at "&TEXT(B22,"#,##0")&" thousand.","The two sides are apart.")'))
Style $s.Range('A24:I24') @{ across = 'Across'; italic = $true }
$drawn = Chart $s 'A26:I46' 53 $s.Range('A7:C14') 'What the company has, in shares of the whole'
$drawn.PlotBy = 1; $drawn.HasLegend = $true; $drawn.Legend.Position = -4152; $drawn.ChartGroups(1).GapWidth = 45
Sheet-Page $s @{ fit = 1, 1 }

# ---- Cash flow: a bridge ----
$s = $sheets['Cash flow']
Title $s 'Cash flow' 'from the first of January to the last of December, in thousands' 'D'
Put $s 'A4' @(@('Step', '2025', 'To date', 'As a bar'), @('Cash on 1 January', 1873, '=B5', ''), @('Profit of the year', '=Income!D23', '=C5+B6', ''), @('Written down', 3480, '=C6+B7', ''), @('Stock and customers', -216, '=C7+B8', ''), @('Machines bought', -4105, '=C8+B9', ''), @('Patents bought', -90.5, '=C9+B10', ''), @('Loans paid back', -1400, '=C10+B11', ''), @('Dividend', -1250, '=C11+B12', ''), @('Cash on 31 December', '=C12', '', ''))
Heads $s.Range('A4:D4'); Style $s.Range('B5:C13') @{ format = '#,##0.0_);[Red](#,##0.0);"–"_)' }; Style $s.Range('A13:D13') @{ bold = $true; fill = $mist }
$s.Range('D5:D13').Formula = '=B5'
$bars = $s.Range('D5:D13').FormatConditions.AddDatabar(); $bars.ShowValue = $false; $bars.BarFillType = 0; $bars.BarColor.Color = (Rgb 96 140 120); $bars.NegativeBarFormat.ColorType = 0; $bars.NegativeBarFormat.Color.Color = $red; $bars.AxisPosition = 0
Widths $s A 26, 13, 13, 26
$place = $s.Range('A15:D34'); $shape = $s.Shapes.AddChart2(-1, 119, $place.Left, $place.Top, $place.Width, $place.Height); $shape.Chart.SetSourceData($s.Range('A5:B13')); $shape.Chart.ChartTitle.Text = 'From one January to the next'
$drawn = Chart $s 'A36:D52' 65 $s.Range('A5:A12,C5:C12') 'Cash after every step'
$drawn.HasLegend = $false; $trend = $drawn.SeriesCollection(1).Trendlines().Add(3, 2); $trend.Format.Line.ForeColor.RGB = $brass; $drawn.SeriesCollection(1).MarkerStyle = 2; $drawn.SeriesCollection(1).MarkerSize = 9; $drawn.Axes(2).HasTitle = $true; $drawn.Axes(2).AxisTitle.Text = 'thousands'
Sheet-Page $s @{}

# ---- Equity: turned heads over a wide table ----
$s = $sheets['Equity']
Title $s 'Changes in equity' 'three years, in thousands' 'I'
Put $s 'A4' @(, @('', 'Share capital', 'Paid above par', 'Reserve for houses', 'Reserve for currencies', 'Own shares held', 'Kept profits', 'Belonging to others', 'Together'))
$rows = @(); $r = 5
foreach ($year in 2023, 2024, 2025) {
    foreach ($what in "On 1 January $year", 'Profit', 'Houses valued anew', 'Currencies', 'Dividend', 'Own shares') {
        $first = $what.StartsWith('On 1'); $before = $r - 6
        $values = if ($first -and $year -eq 2023) { 5000, 2200, 3100, -240, -75, 9480, 310 } elseif ($first) { 'B', 'C', 'D', 'E', 'F', 'G', 'H' | ForEach-Object { "=SUM($_$($before):$_$($r - 1))" } }
        else { switch ($what) { 'Profit' { '', '', '', '', '', (Roll $dice 2000 5000), (Roll $dice 10 60) } 'Houses valued anew' { '', '', (Roll $dice -300 300), '', '', '', '' } 'Currencies' { '', '', '', (Roll $dice -90 90), '', '', -4 } 'Dividend' { '', '', '', '', '', -1250, -12 } default { '', 15, '', '', (Roll $dice -40 40), '', '' } } }
        $rows += , (@($what) + $values + @("=SUM(B$($r):H$r)")); $r++
    }
}
$rows += , (@('On 31 December 2025') + ('B', 'C', 'D', 'E', 'F', 'G', 'H', 'I' | ForEach-Object { "=SUM($($_)17:$_$($r - 1))" }))
Put $s 'A5' $rows
$s.Rows.Item(4).RowHeight = 96; Style $s.Range('B4:I4') @{ turn = 60; bold = $true; down = 'Bottom'; across = 'Center'; fill = $mist }; Border $s.Range('B4:I4') @('Left', 'Right', 'InsideV', 'Top', 'Bottom') 'Thin' $ink
Style $s.Range('B5:I23') @{ format = $money }
foreach ($r in 5, 11, 17, 23) { Style $s.Range("A$($r):I$r") @{ bold = $true; fill = $ink; color = $white } ; $s.Range("B$($r):I$r").NumberFormat = '#,##0_);(#,##0);"–"_)' }
Border $s.Range('A5:I23') 'InsideH' 'Hair' $line
Widths $s A 26, 11, 11, 11, 11, 11, 11, 11, 13
Sheet-Page $s @{ landscape = $true; centered = $true; middle = $true }

# ---- Segments ----
$s = $sheets['Segments']
Title $s 'Segments' 'sales by segment and quarter, and what is left of them' 'H'
$rows = @(, @('Segment', 'Q1', 'Q2', 'Q3', 'Q4', 'Year', 'Margin', 'Course')); $r = 5
foreach ($g in $groups) { $rows += , (@($g) + (1..4 | ForEach-Object { "=SUMIFS(Ledger[Sales],Ledger[Segment],`$A$r,Ledger[Day],`">=`"&DATE(2025,$($_ * 3 - 2),1),Ledger[Day],`"<`"&DATE(2025,$($_ * 3 + 1),1))" }) + @("=SUM(B$($r):E$r)", "=1-SUMIFS(Ledger[Cost],Ledger[Segment],`$A$r)/F$r", '')); $r++ }
$rows += , (@('All') + ('B', 'C', 'D', 'E', 'F' | ForEach-Object { "=SUM($($_)5:$($_)8)" }) + @('=1-SUM(Ledger[Cost])/F9', ''))
Put $s 'A4' $rows; $s.Range('A5:H9').RowHeight = 21; Style $s.Range('A5:H9') @{ down = 'Center' }
Heads $s.Range('A4:H4'); Style $s.Range('B5:F9') @{ format = '#,##0' }; Style $s.Range('G5:G9') @{ format = '0.0%' }; Style $s.Range('A9:H9') @{ bold = $true; fill = $mist }; Border $s.Range('A9:H9') 'Top' 'Medium' $ink
$spark = $s.Range('H5:H9').SparklineGroups.Add(2, 'B5:E9'); $spark.SeriesColor.Color = $brass
Widths $s A 14, 11, 11, 11, 11, 13, 9, 18
$drawn = Chart $s 'A11:D29' 52 $s.Range('A4:E8') 'Quarter by quarter'; $drawn.HasLegend = $true; $drawn.PlotBy = 1; $drawn.Legend.Position = -4107; $drawn.SeriesCollection(1).HasDataLabels = $true; $drawn.SeriesCollection(1).DataLabels().NumberFormat = '#,##0,"k"'; $drawn.SeriesCollection(4).Format.Fill.TwoColorGradient(1, 1)
$drawn = Chart $s 'E11:H29' -4120 $s.Range('A5:A8,F5:F8') 'The year'; $drawn.HasLegend = $true; $drawn.ChartGroups(1).DoughnutHoleSize = 55; $drawn.SeriesCollection(1).HasDataLabels = $true; $drawn.SeriesCollection(1).DataLabels().ShowPercentage = $true; $drawn.SeriesCollection(1).DataLabels().ShowValue = $false
$drawn = Chart $s 'A31:H47' 51 $s.Range('A4:A8,F4:F8') 'Sales, and the margin on the right'
$second = $drawn.SeriesCollection().NewSeries(); $second.Name = '=Segments!$G$4'; $second.Values = $s.Range('G5:G8'); $second.ChartType = 65; $second.AxisGroup = 2; $drawn.Axes(2, 2).TickLabels.NumberFormat = '0%'; $drawn.Axes(2, 2).MinimumScale = 0; $drawn.HasLegend = $true; $drawn.HasDataTable = $true
Sheet-Page $s @{ fit = 1, 1 }

# ---- Regions and Months: pivot tables over the ledger ----
$s = $sheets['Regions']
Title $s 'Regions and ways' 'two tables over the ledger' 'F'
$cache = $book.PivotCaches().Create(1, 'Ledger')
$pivot = $cache.CreatePivotTable($s.Range('A4'), 'ByRegion')
foreach ($name in 'Region', 'Segment') { $pivot.PivotFields($name).Orientation = 1 }; $pivot.PivotFields('Way').Orientation = 2
$field = $pivot.AddDataField($pivot.PivotFields('Sales'), 'Sales in all', -4157); $field.NumberFormat = '#,##0'
$pivot.TableStyle2 = 'PivotStyleMedium11'; $pivot.PivotFields('Region').PivotItems('Overseas').ShowDetail = $false
$pivot = $cache.CreatePivotTable($s.Range('A24'), 'ByWay')
$pivot.PivotFields('Way').Orientation = 1; $pivot.PivotFields('Segment').Orientation = 1; $pivot.RowAxisLayout(1)
$field = $pivot.AddDataField($pivot.PivotFields('Pieces'), 'Pieces ', -4157); $field = $pivot.AddDataField($pivot.PivotFields('Sales'), 'Of all', -4157); $field.Calculation = 8; $field.NumberFormat = '0.0%'
$field = $pivot.AddDataField($pivot.PivotFields('Discount'), 'Mean discount', -4106); $field.NumberFormat = '0.0%'
$pivot.TableStyle2 = 'PivotStyleLight18'; $pivot.ShowTableStyleRowStripes = $true
Sheet-Page $s @{ centered = $true }
$s = $sheets['Months']
Title $s 'Month by month' 'one table, one region chosen' 'F'
$pivot = $cache.CreatePivotTable($s.Range('A6'), 'ByMonth')
$pivot.PivotFields('Day').Orientation = 1
[void] $pivot.PivotFields('Day').DataRange.Cells.Item(1, 1).Group($true, $true, 1, [bool[]] @($false, $false, $false, $false, $true, $true, $false))
$pivot.PivotFields('Way').Orientation = 3; $pivot.PivotFields('Way').CurrentPage = 'Dealers'
$field = $pivot.AddDataField($pivot.PivotFields('Sales'), 'Sales ', -4157); $field.NumberFormat = '#,##0.00'; $field = $pivot.AddDataField($pivot.PivotFields('Pieces'), 'Largest entry', -4136)
$pivot.TableStyle2 = 'PivotStyleDark3'
$place = $s.Range('A28:F46'); $shape = $s.Shapes.AddChart2(-1, 4, $place.Left, $place.Top, $place.Width, $place.Height); $shape.Chart.SetSourceData($pivot.TableRange1); $shape.Chart.HasTitle = $true; $shape.Chart.ChartTitle.Text = 'The dealers, month by month'
Sheet-Page $s @{}

# ---- Budget: a what-if table and rules ----
$s = $sheets['Budget']
Title $s 'Budget for 2026' 'what is planned, and what it would be if' 'I'
Put $s 'A4' @(@('Growth of sales', 0.04), @('Growth of costs', 0.03), @('Sales 2025', '=Income!D6'), @('Costs 2025', '=-SUM(Income!D11,Income!D13:D15)'), @('Profit 2026', '=B6*(1+B4)-B7*(1+B5)'))
Style $s.Range('B4:B5') @{ format = '0.0%'; fill = (Rgb 255 249 219) }; Style $s.Range('B6:B8') @{ format = $money }; $s.Range('A8:B8').Font.Bold = $true
Put $s 'A10' @(, @('=B8', -0.1, -0.05, 0, 0.04, 0.08, 0.12, 0.2)); Put $s 'A11' @(@(-0.05), @(0), @(0.03), @(0.06), @(0.1), @(0.25))
[void] $s.Range('A10:H16').Table($s.Range('B4'), $s.Range('B5'))
$s.Range('A10').NumberFormat = '"costs \ sales";"costs \ sales"'; Style $s.Range('B10:H10,A11:A16') @{ format = '+0%;-0%;0%' }; Heads $s.Range('A10:H10'); Heads $s.Range('A11:A16'); Style $s.Range('B11:H16') @{ format = $money }
$scale = $s.Range('B11:H16').FormatConditions.AddColorScale(3); $scale.ColorScaleCriteria.Item(2).Type = 0; $scale.ColorScaleCriteria.Item(2).Value = 0; $scale.ColorScaleCriteria.Item(1).FormatColor.Color = (Rgb 240 160 150); $scale.ColorScaleCriteria.Item(2).FormatColor.Color = $white; $scale.ColorScaleCriteria.Item(3).FormatColor.Color = (Rgb 150 200 170)
Put $s 'A18' @(, @('Post', 'Plan', 'Done', 'Open', 'Done, in %', 'Light', 'Remark', ''))
$rows = @(); $r = 19
foreach ($post in 'New lathe', 'Paint shop', 'Roof of hall 2', 'Fair in May', 'Software', 'Training', 'Solar panels', 'Nothing planned') { $rows += , @($post, ($post.StartsWith('Nothing') ? 0 : (Roll $dice 20 900)), ($post.StartsWith('Nothing') ? 0 : (Roll $dice 0 900)), "=B$r-C$r", "=C$r/B$r", "=E$r", "=IF(ISERROR(E$r),`"no plan, no share`",IF(D$r<0,`"over by `"&TEXT(-D$r,`"#,##0`")&`" thousand`",`"`"))", ''); $r++ }
Put $s 'A19' $rows; Heads $s.Range('A18:H18'); Style $s.Range('B19:D26') @{ format = $money }; Style $s.Range('E19:E26') @{ format = '0%' }; Style $s.Range('F19:F26') @{ across = 'Center' }
$icons = $s.Range('F19:F26').FormatConditions.AddIconSetCondition(); $icons.IconSet = $book.IconSets.Item(4); $icons.ShowIconOnly = $true; $icons.IconCriteria.Item(2).Type = 0; $icons.IconCriteria.Item(2).Value = 0.5; $icons.IconCriteria.Item(3).Type = 0; $icons.IconCriteria.Item(3).Value = 1
Rule $s 'A19:H26' '=$D19<0' @{ color = $red; bold = $true }
Rule $s 'A19:H26' '=ISERROR($E19)' @{ fill = (Rgb 225 225 225) }
Border $s.Range('A18:H26') 'Grid' 'Hair' $line
Widths $s A 17, 11, 11, 11, 11, 11, 11, 11, 3
Sheet-Page $s @{ landscape = $true }

# ---- People: bars to both sides ----
$s = $sheets['People']
Title $s 'People' 'by age, women to the left and men to the right' 'G'
$rows = @(, @('Age', 'Women', 'Men', 'Together', 'Joined', 'Left', '')); $r = 5
for ($age = 16; $age -lt 66; $age += 5) { $rows += , @("$age to $($age + 4)", -(Roll $dice 3 48), (Roll $dice 3 52), "=C$r-B$r", (Roll $dice 0 9), -(Roll $dice 0 9), ''); $r++ }
$rows += , @('All', '=SUM(B5:B14)', '=SUM(C5:C14)', '=SUM(D5:D14)', '=SUM(E5:E14)', '=SUM(F5:F14)', '')
Put $s 'A4' $rows; Heads $s.Range('A4:F4'); Style $s.Range('B5:F15') @{ format = '0;0;"none"' }; Style $s.Range('A15:F15') @{ bold = $true; fill = $mist }
Widths $s A 14, 12, 12, 12, 12, 12, 12
$drawn = Chart $s 'A17:G38' 58 $s.Range('A4:C14') 'Who works here'; $drawn.ChartGroups(1).GapWidth = 12; $drawn.ChartGroups(1).Overlap = 100; $drawn.Axes(1).TickLabelPosition = -4134; $drawn.Axes(2).TickLabels.NumberFormat = '0;0'; $drawn.HasLegend = $true; $drawn.Legend.Position = -4160
$drawn = Chart $s 'A40:G52' -4151 $s.Range('A4:A14,E4:F14') 'Joined and left, as a net'; $drawn.HasLegend = $true
[void] $s.Range('B5').AddComment("The two apprentices under seventeen`nare counted here."); [void] $s.Range('D15').AddComment('Without the board.')
Sheet-Page $s @{ fit = 1, 1 }
$s.PageSetup.PrintComments = 1

# ---- Assets: wider than the paper, heads repeated on both sides ----
$s = $sheets['Assets']
Title $s 'What the company owns, and how it changed' 'in thousands; the table runs on over the sheets to the right' 'P'
$kinds = 'Land', 'Houses, offices', 'Houses, workshops', 'Lathes and mills', 'Test benches', 'Tools under a thousand each, written down at once', 'Vans', 'Computers', 'Patents', 'Licences', 'Goodwill', 'Under construction'
Put $s 'A4' @(@('Kind', 'What it cost', '', '', '', '', '', 'Written down', '', '', '', '', '', 'Left', '', ''), @('', '1 January', 'Bought', 'Sold', 'Moved', 'Currency', '31 December', '1 January', 'This year', 'Sold', 'Moved', 'Currency', '31 December', "'2025", "'2024", 'Life in years'))
$rows = @(); $r = 6
foreach ($kind in $kinds) { $cost = Roll $dice 200 24000; $rows += , @($kind, $cost, (Roll $dice 0 900), -(Roll $dice 0 300), ($kind -eq 'Under construction' ? -120 : ($kind -eq 'Test benches' ? 120 : 0)), (Roll $dice -20 20), "=SUM(B$($r):F$r)", -[Math]::Floor($cost * (Roll $dice 5 70) / 100), -[Math]::Floor($cost / 20), (Roll $dice 0 200), 0, (Roll $dice -9 9), "=SUM(H$($r):L$r)", "=G$r+M$r", "=B$r+H$r", ($kind -eq 'Land' ? '∞' : (Roll $dice 3 40))); $r++ }
$rows += , (@('All') + ('B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L', 'M', 'N', 'O' | ForEach-Object { "=SUM($($_)6:$($_)17)" }) + @(''))
Put $s 'A6' $rows
foreach ($at in 'A4:A5', 'B4:G4', 'H4:M4', 'N4:P4') { [void] $s.Range($at).Merge() }
Heads $s.Range('A4:P5'); Style $s.Range('B6:O18') @{ format = $money }; Style $s.Range('A6:A17') @{ wrap = $true }; Style $s.Range('P6:P17') @{ across = 'Right' }; Style $s.Range('A18:P18') @{ bold = $true; fill = $mist }
Border $s.Range('A4:P18') 'Grid' 'Thin' $line; Border $s.Range('G5:G18') 'Right' 'Medium' $ink; Border $s.Range('M5:M18') 'Right' 'Medium' $ink; Border $s.Range('A18:P18') 'Top' 'Medium' $ink
Widths $s A (@(24) + @(12.5) * 15); [void] $s.Rows.Item('6:17').AutoFit()
Sheet-Page $s @{ columns = '$A:$A'; gridlines = $false; middle = $true }

# ---- Leases: spilled from a few numbers ----
$s = $sheets['Leases']
Title $s 'Leases' 'each list is one formula' 'H'
Put $s 'A4' @(, @('Number', 'What', 'Until', 'A year', 'Worth today', 'Rank', 'Due in', ''))
$s.Range('A5').Formula2 = '=SEQUENCE(14,1,101)'
$s.Range('B5').Formula2 = '=INDEX({"Hall 3","Van","Forklift","Copier","Shop in the old town","Server room","Coffee machine"},MOD(A5#-101,7)+1)&IF(A5#>107,", second","")'
$s.Range('C5').Formula2 = '=EDATE(DATE(2026,1,31),(A5#-100)*5)'
$s.Range('D5').Formula2 = '=ROUND(180000/(A5#-99)^1.4,-2)'
$s.Range('E5').Formula2 = '=MAP(C5#,D5#,LAMBDA(u,a,LET(n,(u-DATE(2025,12,31))/365.25,a*(1-1.045^-n)/0.045)))'
$s.Range('F5').Formula2 = '=MATCH(E5#,SORT(E5#,,-1),0)'
$s.Range('G5').Formula2 = '=LET(m,DATEDIF(DATE(2025,12,31),C5#+1,"m"),INT(m/12)&" y "&MOD(m,12)&" m")'
$s.Range('A21').Formula2 = '=VSTACK({"Until","Leases","A year"},GROUPBY(YEAR(C5#),HSTACK(D5#^0,D5#),SUM,0,1))'
$s.Range('E21').Formula2 = '=TAKE(SORTBY(HSTACK(B5#,E5#),E5#,-1),5)'
Heads $s.Range('A4:G4'); Style $s.Range('C5:C18') @{ format = 'mmm yyyy' }; Style $s.Range('D5:E18,C22:C32,F21:F25') @{ format = '#,##0' }
Rule $s 'A5:G18' '=MOD(ROW(),2)=0' @{ fill = $mist }; Rule $s 'A21:C33' '=$A21="Total"' @{ bold = $true; fill = $mist }
$drawn = Chart $s 'A34:G50' -4169 $s.Range('C5:C18,E5:E18') 'Worth today by the end of the lease'; $drawn.HasLegend = $false; $drawn.Axes(1).TickLabels.NumberFormat = 'yyyy'; $drawn.SeriesCollection(1).MarkerSize = 8; [void] $drawn.SeriesCollection(1).ErrorBar(1, 1, 2, 12)
Widths $s A 11, 25, 12, 12, 21, 10, 13, 4
Sheet-Page $s @{ fit = 1, 1 }

# ---- Tax: errors that stay ----
$s = $sheets['Tax']
Title $s 'Why the tax is what it is' 'in thousands, and in shares of the profit' 'E'
Put $s 'A4' @(@('Step', 'Amount', 'Share', 'Before', 'Remark'), @('Profit before tax', '=Income!D21', '=B5/B$5', '=Income!E21', ''), @('At a quarter', '=-B5/4', '=B6/B$5', '=-D5/4', ''), @('Research counts more', 310, '=B7/B$5', 295, ''), @('Fines and dinners', -41, '=B8/B$5', -38, 'not taken off'), @('From other years', '=B10-SUM(B6:B8)', '=B9/B$5', '=D10-SUM(D6:D8)', ''), @('Tax', '=Income!D22', '=B10/B$5', '=Income!E22', ''),
    @('Losses still to use', 0, '=B11/B11', '#N/A', 'nothing left'), @('Rate of the island', '=VLOOKUP("Island",A5:B10,2,0)', '=B12', '=D12+1', 'no longer there'), @('Date of the ruling', -1, '=SQRT(B13)', 45000, 'before time began'))
$s.Range('D11').Formula = '=NA()'; $s.Range('D12').Formula = '=Island_rate'; $s.Range('B13').NumberFormat = 'd mmm yyyy'; $s.Range('D13').NumberFormat = '[$-809]d mmmm yyyy'
Heads $s.Range('A4:E4'); Style $s.Range('B5:B12,D5:D11') @{ format = $money }; Style $s.Range('C5:C13') @{ format = '0.0%_);[Red](0.0%)' }; Style $s.Range('A10:E10') @{ bold = $true; fill = $mist }
$s.Range('A5:E13').Borders.Item(12).LineStyle = -4118
Widths $s A 26, 14, 11, 15, 22
$ends = $s.Range('A16:E16'); [void] $ends.Merge(); [RealWorkbooks.Com]::Set($s.Range('A16'), 'Value2', ('The board has read this sheet and has nothing to add to it.')); $ends.HorizontalAlignment = -4117; $ends.Borders.Item(8).LineStyle = -4119
Sheet-Page $s @{ centered = $true }
$s.PageSetup.PrintErrors = 3

# ---- Notes: text ----
$s = $sheets['Notes']
Title $s 'Notes' 'They belong to the statements before.' 'C'
$subjects = 'How the accounts are made', 'Sales', 'Cost of what was sold', 'Research', 'Offices', 'Land and houses', 'Goodwill', 'Stock', 'Shares', 'Currencies', 'Pensions', 'Leases', 'Loans', 'Tax', 'After the end of the year'
$words = 'The amounts are rounded to thousands, so that sums may be out by one.', 'Sales count when the instrument has left the house and the customer has it in hand.', 'What was bought in another currency is counted at the rate of the day.', 'The board looked at this item in November and again in February.', 'Nothing was changed against the year before.', 'A tenth of it falls due within twelve months.', 'An outside expert valued it, and the auditors asked him how.', 'Should prices fall by five per cent, the profit would be lower by about 90 thousand.'
$rows = @(); foreach ($subject in $subjects) { $rows += , @(($rows.Count + 1), $subject, ((1..(Roll $dice 2 9) | ForEach-Object { Pick $dice $words }) -join ' ')) }
Put $s 'A4' $rows
[RealWorkbooks.Com]::Set($s.Range('C4'), 'Value2', ("$($rows[0][2])`n`nIn other tongues: Jahresabschluss · États financiers · Годовой отчёт · Ετήσια έκθεση · دەفتەر"))
Style $s.Range('A4:C18') @{ down = 'Top'; wrap = $true }; Style $s.Range('A4:B18') @{ bold = $true; color = $ink }; Style $s.Range('C4:C18') @{ across = 'Justify' }; Style $s.Range('A4:A18') @{ across = 'Center' }
Widths $s A 5, 20, 62; [void] $s.Rows.Item('4:18').AutoFit(); Border $s.Range('A4:C18') 'InsideH' 'Hair' $brass
$run = $s.Range('C4').Characters(1, 26); $run.Font.Color = $red; $run.Font.Size = 12; $run.Font.Name = 'Verdana'
Put $s 'A21' @(@('', 'Maturity of the loans', ''), @('', 'within a year', 1400), @('', 'one to five years', 5600), @('', 'later', 2800), @('', 'in all', '=SUM(C22:C24)'))
Style $s.Range('C22:C25') @{ format = '* #,##0" thousand"'; across = 'Right' }; Style $s.Range('B21,B25:C25') @{ bold = $true }; Border $s.Range('B25:C25') 'Top' 'Thin'
Sheet-Page $s @{ fit = 1, 0; rows = '$1:$2' }

# ---- Risks: a map of shapes ----
$s = $sheets['Risks']
Title $s 'Risks' 'how likely, and how bad' 'G'
$shades = (Rgb 198 224 190), (Rgb 240 232 170), (Rgb 246 200 150), (Rgb 236 150 140)
for ($r = 0; $r -lt 5; $r++) { for ($c = 0; $c -lt 5; $c++) { $s.Cells.Item(4 + $r, 2 + $c).Interior.Color = $shades[[Math]::Min(3, [Math]::Floor(((4 - $r) + $c) / 2))] } }
Border $s.Range('B4:F8') 'Grid' 'Medium' $white; $s.Range('4:8').RowHeight = 58; Widths $s A 9, 15, 15, 15, 15, 15, 5
Put $s 'A4' @(, @('How likely')); Style $s.Range('A4:A8') @{ merge = $true; turn = 90; across = 'Center'; down = 'Center'; bold = $true }
Put $s 'B9' @(, @('small', 'felt', 'painful', 'grave', 'the end')); Style $s.Range('B9:F9') @{ across = 'Center'; italic = $true }
$risks = @('Fire', 5, 4), @('Price of brass', 3, 1), @('A copy from abroad', 4, 2), @('Flood', 4, 4), @('Key people leave', 2, 1), @('Server down', 2, 2); $made = @()
for ($at = 0; $at -lt 6; $at++) {
    $cell = $s.Cells.Item(4 + $risks[$at][2], 1 + $risks[$at][1])
    $shape = $s.Shapes.AddShape((9, 5, 10, 21, 13, 92)[$at], $cell.Left + 8 + $at * 2, $cell.Top + 8, 62, 40); $shape.Name = "Risk $at"
    $shape.Fill.ForeColor.RGB = $ink; $shape.Fill.Transparency = 0.1 * $at; $shape.Line.ForeColor.RGB = $brass; $shape.Line.Weight = 1.5; $text = $shape.TextFrame2; $text.TextRange.Text = $risks[$at][0]; $text.TextRange.Font.Size = 7; $text.MarginLeft = 1; $text.MarginRight = 1; $text.VerticalAnchor = 3; $text.TextRange.ParagraphFormat.Alignment = 2
    if ($at % 2) { $shape.Rotation = -8 * $at }
    $made += $shape
}
$wire = $s.Shapes.AddConnector(3, 0, 0, 10, 10); $wire.ConnectorFormat.BeginConnect($made[1], 1); $wire.ConnectorFormat.EndConnect($made[2], 1); $wire.Line.EndArrowheadStyle = 2; $wire.Line.ForeColor.RGB = $red; $wire.Line.Weight = 2; $wire.Line.DashStyle = 4
[void] $s.Shapes.Range([string[]] @('Risk 0', 'Risk 3')).Group()
Put $s 'A11' @(@('Risk', 'What we do', '', '', '', 'Points'), @('Fire', 'Sprinklers in both halls; the drawings lie in a second house', '', '', '', '=5*4'), @('Flood', 'Nothing on the floor of hall 2 from November to March', '', '', '', '=4*3'), @('Price of brass', 'Bought ahead for nine months', '', '', '', '=3*5'))
$s.Range('B12:E14').WrapText = $true; [void] $s.Range('B11:E14').Merge($true); Heads $s.Range('A11:F11'); Border $s.Range('A11:F14') 'Grid' 'Thin' $line
[void] $s.Range('F12:F14').FormatConditions.AddIconSetCondition()
Sheet-Page $s @{ landscape = $true; fit = 1, 1 }

# ---- Key figures ----
$s = $sheets['Key figures']
Title $s 'Key figures' 'the year on one page' 'H'
Widths $s A 11, 11, 11, 11, 11, 11, 11, 11
$cards = @('A4', 'Sales', '=Income!D6', '#,##0,"m"'), @('C4', 'Operating profit', '=Income!D18', '#,##0'), @('E4', 'of sales', '=Income!D18/Income!D6', '0.0%'), @('G4', 'People', '=People!D15', '0')
foreach ($card in $cards) {
    $at = $s.Range($card[0]); $wide = $at.Resize(1, 2); $value = $at.Offset(1, 0).Resize(2, 2); [RealWorkbooks.Com]::Set($at, 'Value2', ($card[1])); $at.Offset(1, 0).Formula = $card[2]
    [void] $wide.Merge(); [void] $value.Merge(); Style $wide @{ across = 'Center'; size = 8; color = $brass; fill = $mist }; Style $value @{ across = 'Center'; down = 'Center'; size = 22; bold = $true; color = $ink; fill = $mist; format = $card[3] }
    [void] $at.Resize(3, 2).BorderAround(1, 2, 0, $brass)
}
Put $s 'A8' @(, @('Best days of the year')); $s.Range('A8').Font.Bold = $true
$s.Range('A9').Formula2 = '=LET(t,TAKE(SORTBY(HSTACK(Ledger[Day],Ledger[Segment],Ledger[Sales]),Ledger[Sales],-1),6),HSTACK(SEQUENCE(6),t))'
Style $s.Range('B9:B14') @{ format = 'd mmm' ; across = 'Center' }; Style $s.Range('D9:D14') @{ format = '#,##0' }; $s.Range('A9:A14').NumberFormat = '0"."'
$bars = $s.Range('D9:D14').FormatConditions.AddDatabar(); $bars.BarColor.Color = (Rgb 214 190 140)
$drawn = Chart $s 'E8:H22' 5 $sheets['Segments'].Range('A5:A8,F5:F8') 'Segments'; $drawn.SeriesCollection(1).Explosion = 6; $drawn.SeriesCollection(1).HasDataLabels = $true; $drawn.SeriesCollection(1).DataLabels().ShowCategoryName = $true; $drawn.SeriesCollection(1).DataLabels().ShowValue = $false; $drawn.SeriesCollection(1).DataLabels().Position = 2; $drawn.HasLegend = $false
$drawn = Chart $s 'A24:H42' 76 $sheets['Segments'].Range('A4:E8') 'Quarter upon quarter'; $drawn.PlotBy = 1; $drawn.HasLegend = $true; $drawn.ChartArea.Format.Fill.ForeColor.RGB = $mist
Sheet-Page $s @{ fit = 1, 1 }

# ---- Five years: a radar and a wide row of small numbers that has to shrink ----
$s = $sheets['Five years']
Title $s 'Five years' 'as first published' 'H'
Put $s 'A4' @(@('', 2021, 2022, 2023, 2024, 2025, 'Mean', 'Course'), @('Sales', 35110, 37420, 39900, '=Income!E6', '=Income!D6', '=AVERAGE(B5:F5)', ''), @('Profit', 1210, -385, 2204, '=Income!E23', '=Income!D23', '=AVERAGE(B6:F6)', ''), @('People', 402, 415, 421, 438, '=People!D15', '=AVERAGE(B7:F7)', ''), @('Dividend a share, in pence', 6, 0, 7.5, 8, 8.25, '=AVERAGE(B8:F8)', ''), @('Share of women', 0.31, 0.33, 0.36, 0.41, '=-People!B15/People!D15', '=AVERAGE(B9:F9)', ''))
Heads $s.Range('A4:H4'); Style $s.Range('B5:G7') @{ format = $money }; Style $s.Range('B8:G8') @{ format = '0.00;;"none"' }; Style $s.Range('B9:G9') @{ format = '0%' }; $s.Range('5:9').RowHeight = 24; Border $s.Range('A5:H9') 'InsideH' 'Thin' $line
$spark = $s.Range('H5:H9').SparklineGroups.Add(1, 'B5:F9'); $spark.Points.Markers.Visible = $true; $spark.Axes.Horizontal.Axis.Visible = $true; $spark = $s.Range('H6').SparklineGroups.Add(3, 'B6:F6'); $spark.Points.Negative.Visible = $true; $spark.Points.Negative.Color.Color = $red
$s.Range('A5:A9').ShrinkToFit = $true; Widths $s A 15, 10, 10, 10, 10, 10, 10, 22
$drawn = Chart $s 'A11:H30' 65 $s.Range('A4:F5') 'Sales and profit'; $second = $drawn.SeriesCollection().NewSeries(); $second.Name = "='Five years'!`$A`$6"; $second.Values = $s.Range('B6:F6'); $second.XValues = $s.Range('B4:F4'); $second.ChartType = 51; $second.AxisGroup = 2; $drawn.HasLegend = $true
[RealWorkbooks.Com]::Set($s.Range('A32'), 'Value2', ('Printed in black on white, as the register asks for it.'))
Sheet-Page $s @{ paper = 'Letter'; fit = 1, 1 }
$s.PageSetup.BlackAndWhite = $true

# ---- Contents: dots up to the page ----
$s = $sheets['Contents']
Title $s 'Contents' 'the sheets of this report' 'C'
$rows = @(); foreach ($name in $all[2..19]) { $rows += , @("$($rows.Count + 1)", $name, "=IFERROR(MATCH(B$($rows.Count + 4),B`$4:B`$21,0)+2,`"?`")") }
Put $s 'A4' $rows
$at = 4; foreach ($name in $all[2..19]) { [void] $s.Hyperlinks.Add($s.Range("B$at"), '', "'$name'!A1", "Go to $name", $name); $at++ }
Style $s.Range('A4:C21') @{ font = 'Georgia'; size = 11; height = 21 }; $s.Range('B4:B21').NumberFormat = '@*.'; Style $s.Range('A4:A21') @{ across = 'Right'; format = '@" · "' }; Style $s.Range('C4:C21') @{ across = 'Right' }
Widths $s A 6, 60, 8
Sheet-Page $s @{ centered = $true }

# ---- Signatures ----
$s = $sheets['Signatures']
Title $s 'Signed' 'for the board, and by those who looked at it' 'G'
Put $s 'A5' @(, @('The accounts on the sheets before were approved on 3 March 2026.')); Style $s.Range('A5:G8') @{ merge = $true; wrap = $true; across = 'Center'; size = 12 }; $s.Range('A5').VerticalAlignment = -4117
foreach ($one in @('A14:C14', 'I. Thorne, chair'), @('E14:G14', 'M. Okonjo-Reid, finance'), @('A22:C22', 'P. Vance, secretary'), @('E22:G22', 'Hartley & Moss, auditors')) { $r = $s.Range($one[0]); [void] $r.Merge(); [RealWorkbooks.Com]::Set($r.Cells.Item(1, 1), 'Value2', ($one[1])); Border $r 'Top' 'Thin' $ink; Style $r @{ across = 'Center'; size = 8; italic = $true } }
$curve = $s.Shapes.BuildFreeform(0, 60, ($s.Range('A14').Top - 14)); foreach ($n in 1..24) { $curve.AddNodes(0, 0, 60 + 5 * $n, $s.Range('A14').Top - 14 - 14 * [Math]::Sin($n * 1.1) * (1 - $n / 30)) }; $pen = $curve.ConvertToShape(); $pen.Fill.Visible = 0; $pen.Line.ForeColor.RGB = (Rgb 30 60 150); $pen.Line.Weight = 1.75
$stamp = $s.Shapes.AddShape(9, 330, ($s.Range('A22').Top - 60), 96, 96); $stamp.Fill.Visible = 0; $stamp.Line.ForeColor.RGB = $red; $stamp.Line.Weight = 3; $stamp.Line.Style = 3; $stamp.Rotation = -14; $stamp.TextFrame2.TextRange.Text = "EXAMINED`n3 MAR 2026"; $stamp.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = $red; $stamp.TextFrame2.TextRange.Font.Size = 9; $stamp.TextFrame2.VerticalAnchor = 3; $stamp.TextFrame2.TextRange.ParagraphFormat.Alignment = 2
[void] $s.Range('E22').AddComment('One copy stays with the auditors.')
Sheet-Page $s @{}
$s.PageSetup.PrintComments = 16; $s.PageSetup.OddAndEvenPagesHeaderFooter = $true; $s.PageSetup.EvenPage.CenterFooter.Text = '&8even page &P'

# ---- Cover ----
$s = $sheets['Cover']
Style $s.Range('A1:H52') @{ fill = $ink }; Widths $s A (@(11) * 8)
$g = $s.Range('A30:H36').Interior; $g.Pattern = 4000; $g.Gradient.Degree = 90; $g.Gradient.ColorStops.Clear(); $g.Gradient.ColorStops.Add(0).Color = $ink; $g.Gradient.ColorStops.Add(1).Color = $brass
Style $s.Range('A37:H52') @{ fill = $brass }
Put $s 'A6' @(, @($firm)); Style $s.Range('A6:H8') @{ merge = $true; wrap = $true; across = 'Center'; down = 'Center'; size = 30; bold = $true; color = $white }
$s.Range('A10').Formula = '="Annual report "&YEAR(MAX(Ledger[Day]))'; Style $s.Range('A10:H10') @{ across = 'Across'; size = 18; italic = $true; color = (Rgb 230 205 150) }
$top = $s.Range('A14').Top - 220
$dial = $s.Shapes.AddShape(9, 160, (220 + $top), 180, 180); $dial.Fill.ForeColor.RGB = $white; $dial.Line.ForeColor.RGB = $brass; $dial.Line.Weight = 6; $dial.Shadow.Visible = -1
foreach ($n in 0..11) { $a = $n * [Math]::PI / 6; $tick = $s.Shapes.AddLine(250 + 74 * [Math]::Cos($a), $top + 310 + 74 * [Math]::Sin($a), 250 + 84 * [Math]::Cos($a), $top + 310 + 84 * [Math]::Sin($a)); $tick.Line.Weight = 2; $tick.Line.ForeColor.RGB = $ink }
$needle = $s.Shapes.AddShape(4, 242, (240 + $top), 16, 140); $needle.Fill.ForeColor.RGB = $red; $needle.Line.Visible = 0; $needle.Rotation = 37
$label = $s.Shapes.AddTextbox(1, 60, $s.Range('A40').Top, 380, 60); $label.TextFrame2.TextRange.Text = "Weighing, pointing, telling the weather`nsince eighteen eighty-seven"; $label.TextFrame2.TextRange.Font.Size = 13; $label.TextFrame2.TextRange.Font.Name = 'Georgia'; $label.TextFrame2.TextRange.Characters(41, 27).Font.Italic = -1; $label.Fill.Visible = 0; $label.Line.Visible = 0; $label.TextFrame2.TextRange.ParagraphFormat.Alignment = 2
Page $s @{ margins = 0, 0, 0, 0, 0, 0; area = 'A1:H52'; fit = 1, 1; centered = $true; middle = $true }

# ---- a sheet that is only a chart, and one that nobody sees ----
$page = [RealWorkbooks.Com]::Call($book.Charts, 'Add', $null, $sheets['Key figures']); $page.Name = 'Curve'; $page.ChartType = 65; $page.SetSourceData($sheets['Segments'].Range('A4:E8'), 1)
$page.HasTitle = $true; $page.ChartTitle.Text = 'Four segments over four quarters'; $page.HasLegend = $true; $page.PageSetup.CenterFooter = $footer; $page.PageSetup.Orientation = 2
$hidden = New-Sheet $book 'Rates'; Put $hidden 'A1' @(@('Island', 0.1), @('Nobody should see this on paper', 1)); $hidden.Visible = 2
