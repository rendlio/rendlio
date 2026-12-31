# A mortgage with a life cover, as an actuary hands it over: one formula per page that spills over it, functions of its
# own by name, a what-if table, a circle solved by repeating, every error there is, and names that mean another cell on every sheet.
param($book, $pictures)

$app = $book.Application
$app.Calculation = -4135        # everything at the end, once
$navy = Rgb 23 43 77; $sand = Rgb 247 241 227; $rust = Rgb 176 74 38; $line = Rgb 176 184 196; $white = Rgb 255 255 255
$dice = @{ state = 4711 }

function Head($sheet, [string] $title, [string] $below, [string] $to) {
    Put $sheet 'A1' @(@($title), @($below))
    Style $sheet.Range("A1:$($to)1") @{ size = 18; bold = $true; color = $white; fill = $navy; height = 30; down = 'Center' }
    Style $sheet.Range("A2:$($to)2") @{ italic = $true; color = $navy; fill = $sand }
}
function Columns($range) { Style $range @{ bold = $true; color = $white; fill = $rust; wrap = $true; across = 'Center'; down = 'Center' } }

# ---- Offer ----
$offer = $book.Worksheets.Item(1); $offer.Name = 'Offer'
$plan = New-Sheet $book 'Schedule'
$claims = New-Sheet $book 'Claims'
$views = New-Sheet $book 'Claims by view'
$cover = New-Sheet $book 'Life cover'
$north = New-Sheet $book 'North'; $south = New-Sheet $book 'South'; $west = New-Sheet $book 'West'
$circle = New-Sheet $book 'Circle'
$check = New-Sheet $book 'Checks'
foreach ($sheet in $book.Worksheets) { Style $sheet.Cells @{ font = 'Calibri'; size = 10 } }

Head $offer 'Offer 26-0417: home loan with life cover' 'Larkmoor Mutual, Quayside 4, Larkmoor. All amounts in crowns; valid for thirty days.' 'I'
Widths $offer A 21, 13, 12, 12, 12, 12, 12, 12, 12
Put $offer 'A4' @(
    @('Loan', 286500), @('Rate a year', 0.0415), @('Years', 25), @('Paid out on', [DateTime]::new(2026, 3, 1)), @('Age of the insured', 37), @('Fee of the bank', 0.0125))
$named = 'Loan', 'Rate', 'Years', 'Start', 'Age', 'FeeRate'
for ($at = 0; $at -lt 6; $at++) { [void] $book.Names.Add($named[$at], "=Offer!`$B`$$(4 + $at)") }
[void] $book.Names.Add('Pay', '=LAMBDA(r,n,p,IF(r=0,p/n,p*r/12/(1-(1+r/12)^-n)))')
[void] $book.Names.Add('Owed', '=LAMBDA(r,n,p,k,p*(1+r/12)^k-Pay(r,n,p)*((1+r/12)^k-1)/(r/12))')
[void] $book.Names.Add('Fact', '=LAMBDA(n,IF(n<2,1,n*Fact(n-1)))')
[void] $book.Names.Add('Claimed', '=Claims!$F:$F')
Style $offer.Range('B4:B9') @{ fill = $sand; bold = $true; across = 'Right' }
Border $offer.Range('A4:B9') 'Grid' 'Hair' $line
Style $offer.Range('B4') @{ format = '#,##0.00' }
Style $offer.Range('B5,B9') @{ format = '0.00%' }
Style $offer.Range('B7') @{ format = 'd mmm yyyy' }

$offer.Range('D4').Formula2 = '="A month: "&TEXT(Pay(Rate,Years*12,Loan),"#,##0.00")&CHAR(10)&"in all: "&TEXT(Pay(Rate,Years*12,Loan)*Years*12,"#,##0")'
Style $offer.Range('D4:F6') @{ merge = $true; wrap = $true; size = 15; bold = $true; color = $rust; across = 'Center'; down = 'Center' }
Border $offer.Range('D4:F6') @('Left', 'Top', 'Right', 'Bottom') 'Medium' $rust
$offer.Range('D7').Formula2 = '=LET(d,SEQUENCE(1,3,0,1),TEXT(EDATE(+Start,d*Years*6),"mmm yyyy"))'
$offer.Range('D8').Formula2 = '=BYCOL(SEQUENCE(1,3,0,1),LAMBDA(c,Owed(Rate,Years*12,Loan,c*Years*6)))'
Style $offer.Range('D7:F7') @{ across = 'Right'; italic = $true }
Style $offer.Range('D8:F8') @{ format = '#,##0.00;[Red]-#,##0.00;"paid off"' }
Put $offer 'G4' @(@('OFFER'), @(''), @(''), @(''), @(''), @(''))
Style $offer.Range('G4:G9') @{ merge = $true; turn = 90; bold = $true; size = 20; color = (Rgb 210 200 180); across = 'Center'; down = 'Center' }
Put $offer 'H4' @(, @("Rates may move. The figures assume that nothing is repaid early and that every month is paid on its first day."))
Style $offer.Range('H4:I9') @{ merge = $true; wrap = $true; size = 8; across = 'Justify'; down = 'Top' }

Put $offer 'A11' @(, @('What if the rate or the term were another one (a month, in crowns)'))
Style $offer.Range('A11:I11') @{ across = 'Across'; bold = $true; color = $navy }
$offer.Range('A12').Formula = '=PMT(B5/12,B6*12,-B4)'
Put $offer 'B12' @(, @(0, 0.0215, 0.0315, 0.0415, 0.0515, 0.0815, 0.1215, 1.5))
Put $offer 'A13' @(@(1), @(5), @(10), @(15), @(20), @(25), @(30), @(40))
[void] $offer.Range('A12:I20').Table($offer.Range('B5'), $offer.Range('B6'))
Style $offer.Range('A12') @{ format = ';;;"years \ rate"' }
Style $offer.Range('B12:I12') @{ format = '0.00%' }
Style $offer.Range('A13:A20') @{ format = '0" years"'; across = 'Center' }
Style $offer.Range('B13:I20') @{ format = '#,##0.00' }
Columns $offer.Range('A12:I12'); Columns $offer.Range('A13:A20')
Border $offer.Range('A12:I20') 'Grid' 'Thin' $line
Rule $offer 'B13:I20' '=AND(B$12=$B$5,$A13=$B$6)' @{ fill = (Rgb 255 217 102); bold = $true }
Rule $offer 'B13:I20' '=B13>$B$4/50' @{ color = (Rgb 192 0 0) }

Put $offer 'A22' @(, @('Year', 'Interest', 'Repaid', 'Share of the year', '', 'Interest to date', 'Rest', 'As a picture', ''))
Columns $offer.Range('A22:I22')
$offer.Range('A23').Formula2 = '=LET(t,Schedule!A6#,GROUPBY(YEAR(CHOOSECOLS(t,2)),CHOOSECOLS(t,4,5),SUM,0,1))'
$offer.Range('D23').Formula2 = '=BYROW(B23:C49,LAMBDA(r,IF(SUM(r)=0,"",REPT("|",ROUND(INDEX(r,1)/SUM(r)*50,0)))))'
$offer.Range('F23').Formula2 = '=SCAN(0,B23:B48,LAMBDA(a,b,a+b))'
$offer.Range('G23').Formula2 = '=Loan-SCAN(0,C23:C48,LAMBDA(a,b,a+b))'
Style $offer.Range('A23:A49') @{ across = 'Center' }
Style $offer.Range('B23:C49,F23:G49') @{ format = '#,##0.00;[Red]-#,##0.00;-' }
Style $offer.Range('D23:D49') @{ font = 'Arial'; size = 7; color = $rust }
Rule $offer 'A23:I49' '=$A23="Total"' @{ fill = $sand; bold = $true }
Rule $offer 'A23:I49' '=AND(ISNUMBER($A23),MOD($A23,5)=0)' @{ fill = (Rgb 238 242 248) }
Border $offer.Range('A23:I49') 'InsideH' 'Hair' $line
$bars = $offer.Range('F23:F48').FormatConditions.AddDatabar(); $bars.BarColor.Color = (Rgb 157 195 230); $bars.BarFillType = 0
$offer.Range('H23:I36').Merge(); $offer.Range('H37:I49').Merge()
$spark = $offer.Range('H23').SparklineGroups.Add(1, 'Schedule!D6:D305'); $spark.SeriesColor.Color = $rust; $spark.LineWeight = 2.25
$spark = $offer.Range('H37').SparklineGroups.Add(2, 'Offer!C23:C48'); $spark.SeriesColor.Color = $navy; $spark.Points.Highpoint.Visible = $true; $spark.Points.Highpoint.Color.Color = $rust
$box = $offer.Shapes.AddShape(5, $offer.Range('A51').Left, $offer.Range('A51').Top + 4, 330, 46)
$box.DrawingObject.Formula = '=Offer!$D$4'
$box.Fill.ForeColor.RGB = $navy; $box.Line.Visible = 0; $box.TextFrame2.TextRange.Font.Size = 12; $box.TextFrame2.VerticalAnchor = 3
$seal = $offer.Shapes.AddShape(92, $offer.Range('G51').Left, $offer.Range('A51').Top, 60, 60)
$seal.Rotation = 18; $seal.Fill.ForeColor.RGB = $rust; $seal.Line.ForeColor.RGB = $sand
Page $offer @{ margins = 1.4, 2, 1.4, 1.8, 0.8, 0.8; area = 'A1:I55'; fit = 1, 1; centered = $true
    LeftHeader = '&"Georgia,Bold Italic"&14&K172B4DLarkmoor Mutual'; RightHeader = '&8&A, sheet &P of &N'; CenterFooter = '&8Offer 26-0417 && annexes' }

# ---- Schedule: one formula, 300 rows ----
Head $plan 'Schedule of the loan' 'One formula in A6 fills this list; borders, stripes and the end line follow it by rules.' 'H'
Widths $plan A 8, 12, 15, 12, 12, 15, 15, 11
Put $plan 'A5' @(, @('Month', 'Due on', 'Owed before', 'Interest', 'Repaid', 'Owed after', 'Interest to date', 'Still open'))
Columns $plan.Range('A5:H5')
$plan.Range('A6').Formula2 = '=LET(n,Years*12,k,SEQUENCE(n),open,Owed(Rate,n,Loan,k-1),int,open*Rate/12,pay,Pay(Rate,n,Loan),HSTACK(k,EDATE(+Start,k-1),open,int,pay-int,ROUND(open-(pay-int),6),SCAN(0,int,LAMBDA(a,b,a+b)),open/Loan))'
$plan.Range('D3').Formula2 = '="From "&TEXT(MIN(CHOOSECOLS(A6#,2)),"mmmm yyyy")&" to "&TEXT(MAX(CHOOSECOLS(A6#,2)),"mmmm yyyy")&", "&ROWS(A6#)&" months, "&COUNTA(A6#)&" figures"'
Style $plan.Range('D3') @{ across = 'Right'; bold = $true }
Style $plan.Range('B6:B365') @{ format = '[$-809]dd mmm yy;@'; across = 'Center' }
Style $plan.Range('C6:G365') @{ format = '#,##0.00_);(#,##0.00);"nil"_)' }
Style $plan.Range('H6:H365') @{ format = '0.0%' }
Rule $plan 'A6:H365' '=AND($A6<>"",$A6=ROWS($A$6#))' @{ fill = (Rgb 255 217 102); bold = $true }
Rule $plan 'A6:H365' '=AND($A6<>"",MOD($A6,12)=0)' @{ fill = $sand; bold = $true }
Rule $plan 'A6:H365' '=$A6<>""' @{ left = $line }
$scale = $plan.Range('D6:D305').FormatConditions.AddColorScale(3)
$scale.ColorScaleCriteria.Item(1).FormatColor.Color = $white; $scale.ColorScaleCriteria.Item(2).FormatColor.Color = (Rgb 252 228 214); $scale.ColorScaleCriteria.Item(3).FormatColor.Color = (Rgb 244 176 132)
$bars = $plan.Range('H6:H305').FormatConditions.AddDatabar(); $bars.BarColor.Color = (Rgb 146 208 180); $bars.ShowValue = $true
$icons = $plan.Range('F6:F305').FormatConditions.AddIconSetCondition(); $icons.IconSet = $book.IconSets.Item(17); $icons.ReverseOrder = $true
[void] $plan.HPageBreaks.Add($plan.Range('A66')); [void] $plan.HPageBreaks.Add($plan.Range('A186'))
Page $plan @{ margins = 1.5, 2, 1.5, 1.8, 0.8, 0.8; rows = '$1:$5'; LeftHeader = '&A'; CenterFooter = '&P / &N' }
$plan.PageSetup.Zoom = 82; $plan.PageSetup.OddAndEvenPagesHeaderFooter = $true
$plan.PageSetup.EvenPage.RightHeader.Text = '&"Georgia,Italic"even: &A'; $plan.PageSetup.EvenPage.CenterFooter.Text = '- &P -'

# ---- Claims: one text a row, split by a formula ----
Head $claims 'Claims received in 2025' 'Column A is what the branch sends; the rest is split off it.' 'H'
Widths $claims A 40, 12, 12, 10, 12, 14, 9, 22
Put $claims 'A4' @(, @('As sent', 'Number', 'Kind', 'Branch', 'Day', 'Amount', 'Rank', 'Remark'))
Columns $claims.Range('A4:H4')
$kinds = 'Fire', 'Water', 'Storm', 'Theft', 'Glass', 'Liability'; $branches = 'North', 'South', 'West'
$sent = [Collections.Generic.List[object]]::new()
for ($at = 1; $at -le 140; $at++) {
    $day = [DateTime]::new(2025, 1, 1).AddDays((Roll $dice 0 364)).ToString('yyyy-MM-dd')
    $amount = switch ($at) { 17 { '0' } 40 { '-350.25' } 77 { '1250000' } 101 { '0.01' } default { "$(Roll $dice 60 24000).$(Roll $dice 10 99)" } }
    $sent.Add(@("LM-25-$('{0:00000}' -f ($at * 7))|$(Pick $dice $kinds)|$(Pick $dice $branches)|$day|$amount"))
}
Put $claims 'A5' $sent.ToArray()
$claims.Range('B5:B144').Formula2 = '=IFERROR(LET(p,TEXTSPLIT(A5,"|"),HSTACK(TAKE(p,,3),DATEVALUE(INDEX(p,4)),VALUE(INDEX(p,5)))),"?")'
$claims.Range('G5').Formula2 = '=MAP(F5:F144,LAMBDA(x,SUM(--(F5:F144>x))+1))'
$claims.Range('H5').Formula2 = '=MAP(F5:F144,C5:C144,LAMBDA(x,k,IFS(x<0,"paid back to us",x=0,"withdrawn",x>1000000,"to the reinsurer: "&k,x<1,"a cent",TRUE,"")))'
Style $claims.Range('E5:E144') @{ format = 'dd/mm/yyyy'; across = 'Center' }
Style $claims.Range('F5:F144') @{ format = '#,##0.00;[Red]-#,##0.00;[Blue]"none"' }
Style $claims.Range('A5:A144') @{ font = 'Courier New'; size = 7.5; color = (Rgb 110 110 110) }
Style $claims.Range('H5:H144') @{ italic = $true; size = 8 }
Border $claims.Range('A5:H144') 'InsideH' 'Hair' $line
$top = $claims.Range('F5:F144').FormatConditions.AddTop10(); $top.TopBottom = 1; $top.Rank = 5; $top.Interior.Color = (Rgb 255 199 206); $top.Font.Bold = $true
Page $claims @{ margins = 1.2, 2, 1.2, 1.5, 0.8, 0.7; rows = '$4:$4'; fit = 1, 0; CenterFooter = 'Only fire and glass are shown. Page &P' }
[void] $claims.Range('A4:H144').AutoFilter(3, '=Glass', 2, '=Fire')

# ---- Views: every spilled answer about them ----
Head $views 'The claims, asked eight times' 'Each block is one formula. Where one runs out of values it says so.' 'I'
Widths $views A 15, 13, 13, 13, 13, 14, 12, 12, 12
$blocks = @(
    @('A4', 'By kind: sum, mean, number', '=GROUPBY(Claims!C4:C144,Claims!F4:F144,HSTACK(SUM,AVERAGE,COUNT),3,1,-2)'),
    @('A15', 'Kind against branch', '=PIVOTBY(Claims!C4:C144,Claims!D4:D144,Claims!F4:F144,SUM,3,1,,1)'),
    @('F4', 'Largest eight', '=TAKE(SORTBY(CHOOSECOLS(Claims!B5:F144,1,2,5),Claims!F5:F144,-1),8)'),
    @('F15', 'Above a hundred thousand', '=FILTER(Claims!B5:D144,Claims!F5:F144>100000,"none")'),
    @('F18', 'Above ten million', '=FILTER(Claims!B5:D144,Claims!F5:F144>10000000,"not one")'),
    @('F21', 'Kinds, four a row', '=WRAPROWS(SORT(UNIQUE(Claims!C5:C144)),4)'),
    @('A26', 'Two branches, one under the other', '=LET(f,LAMBDA(b,TAKE(FILTER(Claims!B5:F144,Claims!D5:D144=b),6)),VSTACK(f("North"),EXPAND("South:",1,5,""),f("South")))'),
    @('G26', 'A triangle', '=MAKEARRAY(8,3,LAMBDA(r,c,IF(c>r,NA(),Fact(r)/Fact(c))))'),
    @('A42', 'All days of the first ten in a line', '=REDUCE("Days:",TAKE(Claims!E5:E144,10),LAMBDA(a,d,a&" "&TEXT(d,"d.m.")))'),
    @('A45', 'Months across', '=LET(m,SEQUENCE(1,8),VSTACK(TEXT(DATE(2025,m,1),"mmm"),BYCOL(m,LAMBDA(x,SUMPRODUCT((MONTH(Claims!E5:E144)=x)*Claims!F5:F144)))))'))
foreach ($block in $blocks) {
    $at = $views.Range($block[0])
    [RealWorkbooks.Com]::Set($at, 'Value2', ($block[1]))
    Style $at @{ bold = $true; color = $rust }
    $views.Cells.Item($at.Row + 1, $at.Column).Formula2 = $block[2]
}
Style $views.Range('A5:D24,H5:H13,E27:E39,A47:H47') @{ format = '#,##0.00;[Red]-#,##0.00' }
Style $views.Range('D27:D39') @{ format = 'dd/mm/yyyy' }
Style $views.Range('D6:D13') @{ format = '0" pcs"' }
Style $views.Range('G27:I34') @{ format = '#,##0' ; across = 'Right' }
Style $views.Range('A43:I43') @{ merge = $true; wrap = $true; height = 26; down = 'Top' }
Rule $views 'A5:I48' '=ISNA(A5)' @{ color = (Rgb 200 200 200) }
Rule $views 'A5:I48' '=OR($A5="Grand Total",$A5="Total",A$16="Total")' @{ bold = $true; fill = $sand }
Rule $views 'A5:I48' '=A5<>""' @{ left = $line }
$drawn = Chart $views 'A50:I68' 51 $views.Range('A17:D22') 'Kind against branch, from the spilled table'
$drawn.HasLegend = $true
Page $views @{ margins = 1.4, 1.8, 1.4, 1.6, 0.8, 0.8; fit = 1, 1; gridlines = $true; RightFooter = '&A' }

# ---- Life cover: arrays of the old kind ----
Head $cover 'Life cover: who is left, and what it costs' 'Arrays entered with Ctrl+Shift+Enter, as in the model of 2009.' 'H'
Widths $cover A 8, 13, 13, 13, 13, 14, 13, 13
Put $cover 'A4' @(, @('Age', 'Dies within the year', 'Alive', 'Deaths', 'Discount', 'Sum at risk', 'Cost', 'To date'))
Columns $cover.Range('A4:H4')
$cover.Range('A5:A60').FormulaArray = '=Age+ROW(A5:A60)-ROW(A5)'
$cover.Range('B5:B60').FormulaArray = '=0.0004+0.00003*EXP(0.094*A5:A60)'
[RealWorkbooks.Com]::Set($cover.Range('C5'), 'Value2', (100000))
$cover.Range('C6:C60').Formula = '=C5*(1-B5)'
$cover.Range('D5:D60').FormulaArray = '=C5:C60*B5:B60'
$cover.Range('E5:E60').FormulaArray = '=1/(1+Rate)^(A5:A60-Age+0.5)'
$cover.Range('F5:F60').Formula2 = '=IF(A5-Age>=Years,0,Owed(Rate,Years*12,Loan,(A5-Age)*12))'
$cover.Range('G5:G60').FormulaArray = '=D5:D60*E5:E60*F5:F60/C5'
$cover.Range('H5').Formula2 = '=SCAN(0,G5:G60,LAMBDA(a,b,a+b))'
Put $cover 'A61' @(, @('Sum', '', '', '=SUM(D5:D60)', '', '=MAX(F5:F60)', '=SUM(G5:G60)', ''))
$cover.Range('B61').FormulaArray = '=SUM((B5:B60>0.01)*(A5:A60<80)*B5:B60)'
Style $cover.Range('B5:B61') @{ format = '0.000%' }
Style $cover.Range('C5:D61') @{ format = '#,##0' }
Style $cover.Range('E5:E60') @{ format = '0.00000' }
Style $cover.Range('F5:H61') @{ format = '#,##0.00;-#,##0.00;"–"' ; across = 'Right' }
Style $cover.Range('A61:H61') @{ bold = $true; fill = $sand }
Border $cover.Range('A61:H61') 'Top' 'Medium' $navy
Border $cover.Range('A5:H60') @('InsideH', 'InsideV') 'Hair' $line
$drawn = Chart $cover 'J4:R28' 1 $cover.Range('C4:C60') 'Alive, and dying within the year'
$second = $drawn.SeriesCollection().NewSeries(); $second.Name = "='Life cover'!`$B`$4"; $second.Values = $cover.Range('B5:B60'); $second.ChartType = 4; $second.AxisGroup = 2
$drawn.SeriesCollection(1).XValues = $cover.Range('A5:A60'); $drawn.HasLegend = $true; $drawn.Legend.Position = -4107
$drawn.SeriesCollection(1).Format.Fill.ForeColor.RGB = (Rgb 157 195 230); $second.Format.Line.ForeColor.RGB = $rust
$drawn = Chart $cover 'J30:R52' 57 $cover.Range('G4:G30') 'Cost of the cover by year of the loan'
$drawn.Axes(1).ReversePlotOrder = $true; $drawn.ChartGroups(1).GapWidth = 30
Page $cover @{ margins = 1.4, 1.8, 1.4, 1.6, 0.8, 0.8; landscape = $true; fit = 2, 1; rows = '$4:$4'; RightFooter = '&P of &N' }

# ---- Three branches: the same names, another cell on each ----
foreach ($one in @($north, 0.42), @($south, 0.35), @($west, 0.23)) {
    $sheet = $one[0]
    Head $sheet "Branch $($sheet.Name)" 'Share, Cap and Lines belong to this sheet alone.' 'G'
    Widths $sheet A 16, 14, 14, 14, 14, 14, 12
    Put $sheet 'A4' @(@('Share', $one[1]), @('Cap', "=Loan*Share/10"))
    foreach ($name in @('Share', '$B$4'), @('Cap', '$B$5'), @('Lines', '$B$8:$G$19')) { [void] $sheet.Names.Add($name[0], "='$($sheet.Name)'!$($name[1])") }
    Put $sheet 'A7' @(, @('Month', 'Fire', 'Water', 'Storm', 'Theft', 'Glass', 'Liability'))
    Columns $sheet.Range('A7:G7')
    $sheet.Range('A8').Formula2 = '=TEXT(DATE(2025,SEQUENCE(12),1),"mmmm")'
    $sheet.Range('B8:G19').Formula2 = "=SUMIFS(Claims!`$F:`$F,Claims!`$C:`$C,B`$7,Claims!`$D:`$D,`"$($sheet.Name)`",Claims!`$E:`$E,`">=`"&DATE(2025,ROW()-7,1),Claims!`$E:`$E,`"<`"&DATE(2025,ROW()-6,1))"
    Put $sheet 'A20' @(@('Sum', '=SUM(B8:B19)', '=SUM(C8:C19)', '=SUM(D8:D19)', '=SUM(E8:E19)', '=SUM(F8:F19)', '=SUM(G8:G19)'), @('Above the cap', '=COUNTIF(Lines,">"&Cap)'))
    Style $sheet.Range('B4') @{ format = '0%' }; Style $sheet.Range('B5') @{ format = '#,##0.00' }
    Style $sheet.Range('B8:G20') @{ format = '#,##0.00;[Red]-#,##0.00;?' }
    Style $sheet.Range('A20:G20') @{ bold = $true; fill = $sand }; Border $sheet.Range('A20:G20') 'Top' 'Thin' $navy
    $sheet.Range('A20:G20').Borders.Item(9).LineStyle = -4119
    Border $sheet.Range('A8:G19') 'Grid' 'Hair' $line
    Rule $sheet 'B8:G19' '=B8>Cap' @{ fill = (Rgb 255 199 206); bold = $true }
    Page $sheet @{ paper = 'A4'; landscape = $true; margins = 2, 2, 2, 2, 1, 1; middle = $true; centered = $true; CenterHeader = '&"Verdana,Bold"&12&A' }
}

# ---- Circle ----
$app.Iteration = $true; $app.MaxIterations = 500; $app.MaxChange = 0.0000001
Head $circle 'The fee that is lent along' 'The fee is a share of the loan, and the loan contains the fee: solved by repeating.' 'G'
Widths $circle A 32, 16, 16, 16, 16, 16, 16
Put $circle 'A4' @(
    @('Wanted in the hand', '=Loan', '=Loan*2', '=Loan/3', 1000, 0, 0.01),
    @('Fee', '=B7*FeeRate', '=C7*FeeRate', '=D7*FeeRate', '=E7*FeeRate', '=F7*FeeRate', '=G7*FeeRate'),
    @('Stamp duty on both', '=0.002*(B7+B5)', '=0.002*(C7+C5)', '=0.002*(D7+D5)', '=0.002*(E7+E5)', '=0.002*(F7+F5)', '=0.002*(G7+G5)'),
    @('Written into the contract', '=B4+B5+B6', '=C4+C5+C6', '=D4+D5+D6', '=E4+E5+E6', '=F4+F5+F6', '=G4+G5+G6'),
    @('Without repeating', '=B4/(1-FeeRate-0.002-0.002*FeeRate)', '=C4/(1-FeeRate-0.002-0.002*FeeRate)', '=D4/(1-FeeRate-0.002-0.002*FeeRate)', '=E4/(1-FeeRate-0.002-0.002*FeeRate)', '=F4/(1-FeeRate-0.002-0.002*FeeRate)', '=G4/(1-FeeRate-0.002-0.002*FeeRate)'),
    @('Difference', '=ROUND(B7-B8,3)', '=ROUND(C7-C8,3)', '=ROUND(D7-D8,3)', '=ROUND(E7-E8,3)', '=ROUND(F7-F8,3)', '=ROUND(G7-G8,3)'))
Style $circle.Range('B4:G8') @{ format = '#,##0.0000' }
Style $circle.Range('B9:G9') @{ format = '"off by "0.000;"off by "-0.000;"the same"'; across = 'Right'; italic = $true }
Border $circle.Range('A4:G9') 'Grid' 'Thin' $line
Put $circle 'A11' @(
    @('Across three sheets', "=SUM(North:West!B20:G20)"), @('Largest line anywhere', "=MAX(North:West!B8:G19)"), @('Whole column of claims', '=SUM(Claims!F:F)'), @('The same by its name', '=SUM(Claimed)'),
    @('Rows of the sheet', '=ROWS(Claims!A:A)'), @('Columns of the sheet', '=COLUMNS(Claims!1:1)'), @('North''s cap, read from here', '=North!Cap'), @('Its share and the others''', '=North!Share+South!Share+West!Share'),
    @('Twenty and its faculty', '=Fact(20)'), @('170 and its faculty', '=Fact(170)'), @('Smallest number', '=2.2250738585072E-308'), @('A third', '=1/3'), @('A long one', 12345678901234567), @('True or not', '=B9=0'))
Style $circle.Range('B11:B14') @{ format = '#,##0.00' }; Style $circle.Range('B17') @{ format = '#,##0.00' }
Border $circle.Range('A11:B24') 'Grid' 'Hair' $line
Page $circle @{ margins = 1.5, 1.8, 1.5, 1.6, 0.8, 0.8; landscape = $true; fit = 1, 1 }

# ---- Checks: every error, twice ----
Head $check 'What the checks say when something is missing' 'Printed twice: here as shown, on the next sheet with dashes.' 'F'
Widths $check A 24, 11, 3.2, 11, 14, 11
Put $check 'A4' @(, @('Check', 'Result', '', 'In red', 'Under a rule', 'Turned'))
Columns $check.Range('A4:F4')
$wrong = @(
    @('Premium without policies', '=1/0'), @('Policy that is not there', '=VLOOKUP("LM-0",Claims!B5:C144,2,FALSE)'), @('Name nobody gave', '=Premium_2024'), @('Row that was deleted', '=SUM(#REF!)'),
    @('Text among numbers', '="ten"+1'), @('Root of a loss', '=SQRT(-4)'), @('Ranges that never meet', '=A5:A6 C5:C6'), @('List without a member', '=FILTER(A5:A9,A5:A9="x")'),
    @('No room to spill', '=SEQUENCE(1,2)'), @('Field of a plain text', '=FIELDVALUE(A5,"Price")'), @('Too large', '=10^400'), @('Caught', '=IFERROR(1/0,"none")'), @('Kind of the first', '=ERROR.TYPE(B5)'), @('Several at once', '=AGGREGATE(9,6,B5:B15)'))
$row = 5
foreach ($one in $wrong) {
    [RealWorkbooks.Com]::Set($check.Range("A$row"), 'Value2', ($one[0]))
    if ($one[1].Contains('SEQUENCE')) { [RealWorkbooks.Com]::Set($check.Range("C$row"), 'Value2', ('x')) }
    $check.Range("B$row").Formula2 = $one[1]
    if (-not $one[1].Contains('SEQUENCE')) { $check.Range("C$row").Formula2 = "=B$row" }
    $row++
}
$check.Range('D5:D18').Formula2 = '=B5'; $check.Range('E5:E18').Formula2 = '=B5'
$check.Range('F5').Formula2 = '=B5'; $check.Range('F11').Formula2 = '=B12&""'
Style $check.Range('F5:F10') @{ merge = $true; turn = 60; across = 'Center'; down = 'Center'; size = 14 }
Style $check.Range('F11:F18') @{ merge = $true; turn = -90; across = 'Center'; down = 'Center' }
Style $check.Range('D5:D18') @{ color = (Rgb 192 0 0); bold = $true; across = 'Left' }
Style $check.Range('A5:F18') @{ height = 18; down = 'Center' }
Border $check.Range('A5:F18') 'Grid' 'Thin' $line
$rule_ = [RealWorkbooks.Com]::Call($check.Range('E5:E18').FormatConditions, 'Add', 16, $null, $null); $rule_.Interior.Color = (Rgb 255 235 156); $rule_.Font.Color = (Rgb 156 87 0)
$rule_ = [RealWorkbooks.Com]::Call($check.Range('E5:E18').FormatConditions, 'Add', 17, $null, $null); $rule_.Interior.Color = (Rgb 198 239 206)
Put $check 'A20' @(, @('Text beside an error runs on until the next cell that holds something, and an error in its way stops it here:', '', '', '', '=NA()'))
[RealWorkbooks.Com]::Set($check.Range('A22'), 'Value2', ('Signed for the actuaries: E. Ravn, T. Quist'))
$check.Range('A22').Characters(1, 25).Font.Italic = $true
$check.Range('A22').Characters(27, 7).Font.Underline = -4119
$check.Range('A22').Characters(36, 8).Font.Strikethrough = $true
Page $check @{ margins = 2, 2.2, 2, 2, 1, 1; LeftHeader = '&A'; RightFooter = 'errors as shown' }
[RealWorkbooks.Com]::Call($check, 'Copy', $null, $check)
$dash = $book.Worksheets.Item($book.Worksheets.Count); $dash.Name = 'Checks, dashed'
$dash.PageSetup.PrintErrors = 2; $dash.PageSetup.RightFooter = 'errors as dashes'; $dash.PageSetup.BlackAndWhite = $true
$app.Calculation = -4105
$app.CalculateFull()
