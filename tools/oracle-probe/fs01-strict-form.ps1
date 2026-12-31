#Requires -Version 7
<#
.SYNOPSIS
    FS-01 §2.3 and §4.4: one workbook as Excel saves it in both forms of the format, with its own page.

.DESCRIPTION
    Makes the workbook of `spec/fixtures/PARSE/strict-form` in desktop Excel, saves it as "Strict Open XML
    Spreadsheet" (`input.xlsx`) and as "Excel Workbook" (`common.xlsx`), and exports the page of the strict one
    (`excel.pdf`). It holds what Excel writes in another way there: dates, a time alone and a duration as text,
    the sides of a border by the names `start` and `end` (in a cell and in a conditional format), shares of a
    colour with a percent sign, a chart by the strict name of its namespace, a note, the picture of a header and
    a check box.

    The author's name, the folder and the two dates are taken out of both files (`lib/traces.ps1`) before Excel
    opens the strict one again for its page, so the page is the one of the file that is committed.

    Needs a licensed desktop Excel and closes only the Excel it has started.

.EXAMPLE
    pwsh tools/oracle-probe/fs01-strict-form.ps1 -To spec/fixtures/PARSE/strict-form
#>
param([Parameter(Mandatory)] [string] $To)
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot '..' 'real-workbooks' 'lib'
. (Join-Path $lib 'excel.ps1')
. (Join-Path $lib 'office.ps1')
. (Join-Path $lib 'pictures.ps1')
. (Join-Path $lib 'traces.ps1')

$To = (New-Item -ItemType Directory -Force $To).FullName
$scratch = (New-Item -ItemType Directory -Force (Join-Path ([IO.Path]::GetTempPath()) "strict-form-$PID")).FullName
New-Drawing (Join-Path $scratch 'mark.png') 60 20 {
    param($g)
    $g.Clear((Get-Color '#1F6E5A'))
    $g.FillRectangle([Drawing.SolidBrush]::new((Get-Color '#F2B632')), 40, 0, 20, 20)
}

$excel = Start-Excel
try {
    Set-Limit $excel 4
    $book = $excel.App.Workbooks.Add(-4167)
    $sheet = $book.Worksheets.Item(1)
    $sheet.Name = 'Strict'
    Widths $sheet 'A' 26, 22, 8, 8, 9

    $sheet.Range('A1').Value2 = 'What the strict form writes in its own way'
    $sheet.Range('A1').Font.Bold = $true

    # The value, the format, what it is.
    $rows = @(
        , ('A date', 46387, 'd mmm yyyy')
        , ('A date and a time', 46387.75, 'd mmm yyyy h:mm')
        , ('A time with parts of a second', 46082.25352141, 'd mmm yyyy h:mm:ss.000')
        , ('A time alone', 0.34375, 'h:mm')
        , ('Hours past a day', 1.260416666666667, '[h]:mm')
        , ('Nought as a date', 0, 'dddd, d mmm yyyy')
        , ('The fifth day', 5, 'd mmm yyyy')
        , ('The sixtieth day', 60, 'd mmm yyyy')
        , ('The day after it', 61, 'd mmm yyyy')
        , ('A day below nought', -1, 'd mmm yyyy')
    )
    for ($at = 0; $at -lt $rows.Count; $at++) {
        [RealWorkbooks.Com]::Set($sheet.Range("A$($at + 3)"), 'Value2', $rows[$at][0])
        $cell = $sheet.Range("B$($at + 3)")
        $cell.NumberFormat = $rows[$at][2]
        [RealWorkbooks.Com]::Set($cell, 'Value2', $rows[$at][1])
    }
    $sheet.Range('B3:B12').HorizontalAlignment = -4152
    $sheet.Range('A14').Value2 = 'A thick side and a thin one'
    Border $sheet.Range('B14') 'Left' 'Thick' (Rgb 192 0 0)
    Border $sheet.Range('B14') 'Right' 'Thin' (Rgb 0 80 160)
    $sheet.Range('A16').Value2 = 'A side from a rule'
    $sheet.Range('B16').Value2 = 1
    $rule = [RealWorkbooks.Com]::Call($sheet.Range('B16').FormatConditions, 'Add', 1, 5, '=0')
    $side = $rule.Borders.Item(1)
    $side.LineStyle = 1
    $side.Color = (Rgb 0 128 0)

    # An accent of the theme, 60 % lighter: a:lumMod and a:lumOff. The 2 stands above the line: @baseline.
    $place = $sheet.Range('D3:E7')
    $shape = $sheet.Shapes.AddShape(1, $place.Left, $place.Top, $place.Width, $place.Height)
    $shape.Name = 'Plot'
    $shape.Fill.ForeColor.ObjectThemeColor = 5
    $shape.Fill.ForeColor.Brightness = 0.6
    $shape.Line.ForeColor.ObjectThemeColor = 5
    $text = $shape.TextFrame2.TextRange
    $text.Text = '240 m2'
    $text.Font.Size = 14
    $text.Font.Fill.ForeColor.RGB = 0
    $text.Characters(6, 1).Font.Superscript = -1

    $box = $sheet.Range('D9:E9')
    $check = [RealWorkbooks.Com]::Call($sheet.Shapes, 'AddFormControl', 1, $box.Left, $box.Top, $box.Width, $box.Height)
    $check.Name = 'Asked'
    $check.OLEFormat.Object.Caption = 'Asked for'

    $sheet.Range('A18').Resize(1, 4).Value2 = [object[]] ('', 'North', 'South', 'West')
    $sheet.Range('A19').Resize(1, 4).Value2 = [object[]] ('Boxes', 12, 7, 9)
    $chart = Chart $sheet 'A21:E34' 51 $sheet.Range('A18:D19') 'Boxes'
    $chart.ChartGroups(1).GapWidth = 60
    $series = $chart.SeriesCollection(1)
    $series.Format.Fill.ForeColor.ObjectThemeColor = 6
    $series.Format.Fill.ForeColor.Brightness = -0.25

    [void] $sheet.Range('A3').AddComment('Seen on the screen alone.')

    Page $sheet @{ margins = 1.8, 2.4, 1.8, 1.9, 0.8, 0.8; CenterFooter = 'Page &P of &N' }
    [RealWorkbooks.Com]::Set($sheet.PageSetup.LeftHeaderPicture, 'Filename', (Join-Path $scratch 'mark.png'))
    [RealWorkbooks.Com]::Set($sheet.PageSetup, 'LeftHeader', '&G')

    [void] $sheet.Range('A1').Select()
    [void] [RealWorkbooks.Com]::Call($book, 'SaveAs', (Join-Path $scratch 'strict.xlsx'), 61)
    [void] [RealWorkbooks.Com]::Call($book, 'SaveAs', (Join-Path $scratch 'common.xlsx'), 51)
    $book.Close($false)
    Remove-Traces (Join-Path $scratch 'strict.xlsx') (Join-Path $To 'input.xlsx')
    Remove-Traces (Join-Path $scratch 'common.xlsx') (Join-Path $To 'common.xlsx')

    # Opened from a folder that says nothing about the computer, as excel-pdf.ps1 does.
    $copy = Join-Path $scratch 'input.xlsx'
    Copy-Item -LiteralPath (Join-Path $To 'input.xlsx') -Destination $copy
    $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', $copy, 0, $true)
    [void] [RealWorkbooks.Com]::Call($book, 'ExportAsFixedFormat', 0, (Join-Path $To 'excel.pdf'), 0, $true, $false)
    foreach ($row in 3..12) { '{0} | {1}' -f $book.Worksheets.Item(1).Range("A$row").Text, $book.Worksheets.Item(1).Range("B$row").Text }
    $excel.App.Version + '.' + $excel.App.Build
    $book.Close($false)
}
finally {
    $book = $sheet = $cell = $place = $shape = $text = $box = $check = $chart = $series = $rule = $side = $null
    Stop-Excel $excel
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
