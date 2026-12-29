#Requires -Version 7
# What the scripts under books/ write a workbook with. Everything goes through Excel's own object model.

# xlContinuous and the rest, by the names people know them by.
$LineOf = @{ Thin = 2; Medium = -4138; Thick = 4; Hair = 1 }
$AlignOf = @{ Left = -4131; Center = -4108; Right = -4152; Top = -4160; Bottom = -4107; Across = 7; Justify = -4130; Fill = 5 }
$EdgeOf = @{ Left = 7; Top = 8; Bottom = 9; Right = 10; InsideV = 11; InsideH = 12 }

function Rgb([int] $red, [int] $green, [int] $blue) { $red + (256 * $green) + (65536 * $blue) }

# Numbers that look random and are the same on every run and every computer: $dice = @{ state = 7 }.
function Roll([hashtable] $dice, [int] $from, [int] $to) {
    $dice.state = ([long] $dice.state * 1103515245 + 12345) % 2147483648
    $from + [int] [Math]::Floor($dice.state / 2147483648.0 * ($to - $from + 1))
}

function Pick([hashtable] $dice, [object[]] $from) { $from[(Roll $dice 0 ($from.Count - 1))] }

# Writes rows of values and formulas with one call. A date goes in as Excel's own number.
function Put($sheet, [string] $at, [object[]] $rows) {
    $columns = ($rows | ForEach-Object { @($_).Count } | Measure-Object -Maximum).Maximum
    $cells = [object[,]]::new($rows.Count, $columns)
    for ($row = 0; $row -lt $rows.Count; $row++) {
        $values = @($rows[$row])
        for ($column = 0; $column -lt $values.Count; $column++) {
            $value = $values[$column]
            $cells[$row, $column] = $value -is [DateTime] ? $value.ToOADate() : $value
        }
    }
    $sheet.Range($at).Resize($rows.Count, $columns).Formula = $cells
}

function Style($range, [hashtable] $with) {
    foreach ($key in $with.Keys) {
        $value = $with[$key]
        switch ($key) {
            'font' { [RealWorkbooks.Com]::Set($range.Font, 'Name', $value) }
            'size' { [RealWorkbooks.Com]::Set($range.Font, 'Size', $value) }
            'bold' { [RealWorkbooks.Com]::Set($range.Font, 'Bold', $value) }
            'italic' { [RealWorkbooks.Com]::Set($range.Font, 'Italic', $value) }
            'underline' { [RealWorkbooks.Com]::Set($range.Font, 'Underline', $value) }
            'color' { [RealWorkbooks.Com]::Set($range.Font, 'Color', $value) }
            'fill' { [RealWorkbooks.Com]::Set($range.Interior, 'Color', $value) }
            'format' { [RealWorkbooks.Com]::Set($range, 'NumberFormat', $value) }
            'across' { [RealWorkbooks.Com]::Set($range, 'HorizontalAlignment', $AlignOf[$value]) }
            'down' { [RealWorkbooks.Com]::Set($range, 'VerticalAlignment', $AlignOf[$value]) }
            'wrap' { [RealWorkbooks.Com]::Set($range, 'WrapText', $value) }
            'turn' { [RealWorkbooks.Com]::Set($range, 'Orientation', $value) }
            'indent' { [RealWorkbooks.Com]::Set($range, 'IndentLevel', $value) }
            'height' { [RealWorkbooks.Com]::Set($range, 'RowHeight', $value) }
            'width' { [RealWorkbooks.Com]::Set($range, 'ColumnWidth', $value) }
            'merge' { if ($value) { [void] $range.Merge() } }
            default { throw "Style knows no '$key'." }
        }
    }
}

# One edge, some edges, or 'Grid' for all six.
function Border($range, [string[]] $edges, [string] $weight = 'Thin', [int] $color = 0) {
    foreach ($edge in ($edges -contains 'Grid' ? $EdgeOf.Keys : $edges)) {
        if (($edge -eq 'InsideV' -and $range.Columns.Count -eq 1) -or ($edge -eq 'InsideH' -and $range.Rows.Count -eq 1)) {
            continue
        }
        $line_ = $range.Borders.Item($EdgeOf[$edge])
        $line_.LineStyle = 1
        $line_.Weight = $LineOf[$weight]
        $line_.Color = $color
    }
}

function Widths($sheet, [string] $from, [double[]] $widths) {
    $first = $sheet.Range("${from}1").Column
    for ($at = 0; $at -lt $widths.Count; $at++) { $sheet.Columns.Item($first + $at).ColumnWidth = $widths[$at] }
}

# Print settings, sent in one go: Excel asks the printer about every single one of them otherwise.
function Page($sheet, [hashtable] $with) {
    $set = [ordered]@{
        PaperSize   = @{ A3 = 8; A4 = 9; Letter = 1 }[($with.paper ?? 'A4')]
        Orientation = $with.landscape ? 2 : 1
    }
    if ($with.margins) {
        $sides = 'LeftMargin', 'TopMargin', 'RightMargin', 'BottomMargin', 'HeaderMargin', 'FooterMargin'
        for ($at = 0; $at -lt $with.margins.Count; $at++) { $set[$sides[$at]] = $with.margins[$at] * 72 / 2.54 }
    }
    foreach ($part in 'LeftHeader', 'CenterHeader', 'RightHeader', 'LeftFooter', 'CenterFooter', 'RightFooter') {
        if ($with.ContainsKey($part)) { $set[$part] = $with[$part] }
    }
    if ($with.area) { $set.PrintArea = $with.area }
    if ($with.rows) { $set.PrintTitleRows = $with.rows }
    if ($with.columns) { $set.PrintTitleColumns = $with.columns }
    if ($with.centered) { $set.CenterHorizontally = $true }
    if ($with.middle) { $set.CenterVertically = $true }
    if ($with.gridlines) { $set.PrintGridlines = $true }
    if ($with.fit) {
        $set.Zoom = $false
        $set.FitToPagesWide = $with.fit[0]
        $set.FitToPagesTall = $with.fit[1] -eq 0 ? $false : $with.fit[1]
    }

    $app = $sheet.Application
    $app.PrintCommunication = $false
    foreach ($name in $set.Keys) { [RealWorkbooks.Com]::Set($sheet.PageSetup, $name, $set[$name]) }
    $app.PrintCommunication = $true
}

# A rule's formula is read from the active cell, so that has to be the first cell of the range.
function Rule($sheet, [string] $range, [string] $formula, [hashtable] $with) {
    [void] $sheet.Activate()
    [void] $sheet.Range($range).Cells.Item(1, 1).Select()
    $rule_ = [RealWorkbooks.Com]::Call($sheet.Range($range).FormatConditions, 'Add', 2, $null, $formula)
    if ($with.ContainsKey('fill')) { $rule_.Interior.Color = $with.fill }
    if ($with.ContainsKey('color')) { $rule_.Font.Color = $with.color }
    if ($with.ContainsKey('bold')) { $rule_.Font.Bold = $with.bold }
    if ($with.ContainsKey('left')) {
        $edge_ = $rule_.Borders.Item(1)
        $edge_.LineStyle = 1
        $edge_.Color = $with.left
    }
    $rule_.StopIfTrue = [bool] $with.stop
}

function New-Sheet($book, [string] $name) {
    $last = $book.Worksheets.Item($book.Worksheets.Count)
    $sheet = [RealWorkbooks.Com]::Call($book.Worksheets, 'Add', $null, $last)
    $sheet.Name = $name
    return , $sheet
}

function Table($sheet, [string] $range, [string] $name, [string] $style) {
    $table_ = [RealWorkbooks.Com]::Call($sheet.ListObjects, 'Add', 1, $sheet.Range($range), $null, 1)
    $table_.Name = $name
    $table_.TableStyle = $style
    return , $table_
}

# A chart over a range, placed over cells. Kinds are XlChartType.
function Chart($sheet, [string] $over, [int] $kind, $source, [string] $title) {
    $place = $sheet.Range($over)
    $shape = $sheet.Shapes.AddChart2(-1, $kind, $place.Left, $place.Top, $place.Width, $place.Height)
    $chart_ = $shape.Chart
    [void] $chart_.SetSourceData($source)
    if ($title) { $chart_.HasTitle = $true; $chart_.ChartTitle.Text = $title }
    return , $chart_
}

function Picture($sheet, [string] $file, [string] $at, [double] $width, [double] $height) {
    $place = $sheet.Range($at)
    [void] $sheet.Shapes.AddPicture($file, 0, -1, $place.Left + 2, $place.Top + 2, $width, $height)
}
