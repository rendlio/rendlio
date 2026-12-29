# A sales report: figures with a column, a line and a pie chart, a pivot table, and 420 rows of data.
param($book, $pictures)

$dashboard = $book.Worksheets.Item(1)
$dashboard.Name = 'Report'
$data = New-Sheet $book 'Data'
$dice = @{ state = 77 }
$regions = 'North', 'South', 'East', 'West'
$goods = @(@('Desk lamp', 39.9), @('Office chair', 189), @('Standing desk', 449), @('Monitor arm', 79.5), @('Cable tray', 24.9), @('Footrest', 45))
$people = 'A. Alder', 'B. Birch', 'C. Cedar', 'D. Dogwood', 'E. Elm'

Style $data.Cells @{ font = 'Calibri'; size = 10 }
$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('Date', 'Month', 'Region', 'Product', 'Sold by', 'Pieces', 'Price', 'Revenue'))
for ($at = 0; $at -lt 420; $at++) {
    $row = $at + 2
    $product = Pick $dice (0..5)
    $rows.Add(@([DateTime]::new(2026, 1, 1).AddDays([Math]::Floor($at * 364 / 420)), "=TEXT(A$row,`"yyyy-mm`")", (Pick $dice $regions), $goods[$product][0], (Pick $dice $people), (Roll $dice 1 24), $goods[$product][1], "=F$row*G$row"))
}
Put $data 'A1' $rows.ToArray()
Widths $data A 12, 10, 10, 17, 13, 9, 10, 12
Style $data.Range('A2:A421') @{ format = 'yyyy-mm-dd'; across = 'Center' }
Style $data.Range('G2:H421') @{ format = '#,##0.00' }
[void] (Table $data 'A1:H421' 'Sales' 'TableStyleLight9')
Page $data @{ margins = 1.5, 1.9, 1.5, 1.7, 0.8, 0.8; rows = '$1:$1'; fit = 1, 0; CenterHeader = 'Sales 2026: all entries'; CenterFooter = 'Page &P of &N' }

$pivotSheet = New-Sheet $book 'Pivot'
Style $pivotSheet.Cells @{ font = 'Calibri'; size = 11 }
Put $pivotSheet 'A1' @(, @('Revenue by product and region'))
Style $pivotSheet.Range('A1') @{ size = 16; bold = $true }
$cache = $book.PivotCaches().Create(1, 'Sales')
$pivot = $cache.CreatePivotTable($pivotSheet.Range('A3'), 'RevenueByProduct')
$pivot.PivotFields('Product').Orientation = 1
$pivot.PivotFields('Region').Orientation = 2
$field = $pivot.AddDataField($pivot.PivotFields('Revenue'), 'Revenue in EUR', -4157)
$field.NumberFormat = '#,##0'
$pivot.TableStyle2 = 'PivotStyleMedium9'
$pieces = $cache.CreatePivotTable($pivotSheet.Range('A14'), 'PiecesByPerson')
$pieces.PivotFields('Sold by').Orientation = 1
$pieces.PivotFields('Product').Orientation = 1
$field = $pieces.AddDataField($pieces.PivotFields('Pieces'), 'Pieces sold', -4157)
$field.NumberFormat = '#,##0'
$pieces.TableStyle2 = 'PivotStyleLight16'
Page $pivotSheet @{ margins = 1.8, 1.9, 1.8, 1.9, 0.8, 0.8; LeftHeader = '&A'; RightHeader = '&D'; CenterFooter = 'Page &P of &N' }

Style $dashboard.Cells @{ font = 'Segoe UI'; size = 10 }
[void] $dashboard.Activate()
$book.Application.ActiveWindow.DisplayGridlines = $false
Widths $dashboard A (@(2) + @(12.5) * 7)
$ink = Rgb 38 50 56
Put $dashboard 'B2' @(@('Sales report 2026'), @('Harebell Office Furniture, all regions, amounts in EUR'))
Style $dashboard.Range('B2') @{ size = 22; bold = $true; color = $ink }
Style $dashboard.Range('B3') @{ color = (Rgb 96 125 139) }

Put $dashboard 'B5' @(
    @('Revenue', '', 'Pieces', '', 'Orders', '', 'Average'),
    @('=SUM(Sales[Revenue])', '', '=SUM(Sales[Pieces])', '', '=ROWS(Sales[Date])', '', '=B6/F6'))
foreach ($at in 'B', 'D', 'F') {
    $to = [char] ([int] [char] $at + 1)
    foreach ($row in 5, 6) { Style $dashboard.Range("$at$($row):$to$row") @{ merge = $true; across = 'Center'; fill = (Rgb 236 239 241) } }
}
Style $dashboard.Range('H5:H6') @{ across = 'Center'; fill = (Rgb 236 239 241) }
Style $dashboard.Range('B5:H5') @{ size = 9; color = (Rgb 96 125 139) }
Style $dashboard.Range('B6:H6') @{ size = 16; bold = $true; color = (Rgb 0 121 107); format = '#,##0'; height = 28 }

$rows = @(, @('Month', 'North', 'South', 'East', 'West', 'Total', 'Growth'))
for ($month = 1; $month -le 12; $month++) {
    $row = 8 + $month
    $rows += , (@([DateTime]::new(2026, $month, 1)) + ('C', 'D', 'E', 'F' | ForEach-Object { "=SUMIFS(Sales[Revenue],Sales[Month],TEXT(`$B$row,`"yyyy-mm`"),Sales[Region],$($_)`$8)" }) + @("=SUM(C$($row):F$row)", ($month -eq 1 ? '' : "=G$row/G$($row - 1)-1")))
}
$rows += , @('Year', '=SUM(C9:C20)', '=SUM(D9:D20)', '=SUM(E9:E20)', '=SUM(F9:F20)', '=SUM(G9:G20)', '')
Put $dashboard 'B8' $rows
Style $dashboard.Range('B9:B20') @{ format = 'mmm yyyy'; across = 'Left' }
Style $dashboard.Range('C9:G21') @{ format = '#,##0' }
Style $dashboard.Range('H9:H20') @{ format = '+0.0%;[Red]-0.0%' }
Style $dashboard.Range('B8:H8') @{ bold = $true; color = (Rgb 255 255 255); fill = (Rgb 0 121 107) }
Style $dashboard.Range('C8:H8') @{ across = 'Right' }
Style $dashboard.Range('B21:H21') @{ bold = $true }
Border $dashboard.Range('B21:H21') 'Top' 'Thin' (Rgb 0 121 107)
Border $dashboard.Range('B9:H20') 'InsideH' 'Hair' (Rgb 176 190 197)

$columns = Chart $dashboard 'B23:H37' 51 $dashboard.Range('B8:F20') 'Revenue by region'
$columns.HasLegend = $true
$columns.Legend.Position = -4107
$lines = Chart $dashboard 'B39:E53' 65 $dashboard.Range('B8:B20,G8:G20') 'Total by month'
$lines.HasLegend = $false
$pie = Chart $dashboard 'F39:H53' 5 $dashboard.Range('C8:F8,C21:F21') 'Share of the regions'
$pie.SeriesCollection(1).HasDataLabels = $true
$pie.SeriesCollection(1).DataLabels().ShowPercentage = $true
$pie.SeriesCollection(1).DataLabels().ShowValue = $false
$pie.HasLegend = $true
$pie.Legend.Position = -4107

Page $dashboard @{ margins = 1.4, 1.4, 1.4, 1.6, 0.7, 0.7; area = 'A1:H54'; fit = 1, 1; CenterFooter = 'Harebell Office Furniture'; RightFooter = '&P/&N' }
