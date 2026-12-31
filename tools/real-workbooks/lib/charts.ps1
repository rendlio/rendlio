#Requires -Version 7
# What the books with many charts set their charts up with. Dot-sourced by those books, after office.ps1.

# Follows 'SeriesCollection(1).Points(3)' from an object of Excel to the one it names. Text in single quotes is
# text, everything else a number.
function At($on, [string] $path) {
    $how = [Reflection.BindingFlags]'GetProperty,InvokeMethod'
    foreach ($step in [regex]::Matches($path, "(\w+)(?:\(([^)]*)\))?")) {
        $given = @()
        if ($step.Groups[2].Success -and $step.Groups[2].Value) {
            $given = @($step.Groups[2].Value -split ',' | ForEach-Object {
                    $one = $_.Trim()
                    if ($one -match "^'(.*)'$") { $Matches[1] } else { [int] $one }
                })
        }
        $on = [System.__ComObject].InvokeMember($step.Groups[1].Value, $how, $null, $on, [object[]] $given, [cultureinfo] 'en-US')
    }
    return , $on
}

# Sets many properties, in the order they are written: Let $chart @( 'HasTitle', $true, 'ChartTitle.Text', 'Water' ).
function Let($on, [object[]] $pairs) {
    for ($at = 0; $at -lt $pairs.Count; $at += 2) {
        $path = [string] $pairs[$at]
        $cut = $path.LastIndexOf('.')
        $owner = $cut -lt 0 ? $on : (At $on $path.Substring(0, $cut))
        try { [RealWorkbooks.Com]::Set($owner, $path.Substring($cut + 1), $pairs[$at + 1]) }
        catch { throw "$path = $($pairs[$at + 1]): $($_.Exception.Message)" }
    }
}

# A chart over cells without a single series; the series come one by one.
function New-Chart($sheet, [string] $over, [int] $kind, [string] $name) {
    $place = $sheet.Range($over)
    [void] $sheet.Activate()
    [void] $sheet.Range('XFD1048576').Select()
    # A surface cannot be without series: it starts as columns and is turned when the series are there.
    $shape = $sheet.Shapes.AddChart2(-1, ($kind -in 83..86 ? 51 : $kind), $place.Left, $place.Top, $place.Width, $place.Height)
    if ($name) { $shape.Name = $name }
    $chart_ = $shape.Chart
    while ($chart_.SeriesCollection().Count -gt 0) { [void] $chart_.SeriesCollection(1).Delete() }
    return , $chart_
}

# One series: name and values are references (or a text and an array written as a formula), with $kind and $second it
# becomes another type on the other axes.
function Add-Series($chart, [string] $name, [string] $values, [string] $across, [hashtable] $with = @{}) {
    $one = At $chart 'SeriesCollection.NewSeries'
    $set = @()
    if ($with.kind) { $set += 'ChartType', $with.kind }
    if ($name) { $set += 'Name', $name }
    if ($across) { $set += 'XValues', $across }
    $set += 'Values', $values
    if ($with.size) { $set += 'BubbleSizes', $with.size }
    if ($with.second) { $set += 'AxisGroup', 2 }
    if ($with.ContainsKey('color')) { $set += 'Format.Fill.ForeColor.RGB', $with.color }
    if ($with.ContainsKey('line')) { $set += 'Format.Line.ForeColor.RGB', $with.line }
    if ($with.weight) { $set += 'Format.Line.Weight', $with.weight }
    Let $one $set
    return , $one
}

function Title($chart, [string] $text) {
    if ($text.StartsWith('=')) { Let $chart @('HasTitle', $true, 'ChartTitle.Formula', $text) }
    else { Let $chart @('HasTitle', $true, 'ChartTitle.Text', $text) }
}
