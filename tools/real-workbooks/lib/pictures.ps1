#Requires -Version 7
# The pictures in our own workbooks, drawn here so that they are ours: a logo and three technical drawings.

Add-Type -AssemblyName System.Drawing.Common

function New-Drawing([string] $file, [int] $width, [int] $height, [scriptblock] $draw, [string] $kind = 'Png') {
    $bitmap = [Drawing.Bitmap]::new($width, $height)
    $on = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $on.SmoothingMode = 'AntiAlias'
        $on.TextRenderingHint = 'AntiAlias'
        & $draw $on
        $bitmap.Save($file, [Drawing.Imaging.ImageFormat]::$kind)
    }
    finally { $on.Dispose(); $bitmap.Dispose() }
}

function Get-Color([string] $html, [int] $alpha = 255) {
    [Drawing.Color]::FromArgb($alpha, [Drawing.ColorTranslator]::FromHtml($html))
}

function New-Pictures([string] $folder) {
    New-Drawing (Join-Path $folder 'logo.png') 720 240 {
        param($on)
        $on.Clear([Drawing.Color]::Transparent)
        $teal = [Drawing.SolidBrush]::new((Get-Color '#0F6E78'))
        $amber = [Drawing.SolidBrush]::new((Get-Color '#E39A2D'))
        $on.FillEllipse($teal, 10, 20, 200, 200)
        $on.FillPolygon($amber, [Drawing.PointF[]] @([Drawing.PointF]::new(60, 160), [Drawing.PointF]::new(110, 55), [Drawing.PointF]::new(160, 160)))
        $on.FillRectangle([Drawing.Brushes]::White, 98, 118, 24, 42)
        $on.DrawString('Lindenhof', [Drawing.Font]::new('Georgia', 62, 'Bold', 'Pixel'), $teal, 235, 50)
        $on.DrawString('Garden Supply', [Drawing.Font]::new('Georgia', 40, 'Regular', 'Pixel'), $amber, 240, 125)
    }

    New-Drawing (Join-Path $folder 'pump.jpg') 1200 800 {
        param($on)
        $sky = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0, 0), [Drawing.Point]::new(0, 800), (Get-Color '#DCE6EE'), (Get-Color '#8FA3B3'))
        $on.FillRectangle($sky, 0, 0, 1200, 800)
        $on.FillEllipse([Drawing.SolidBrush]::new((Get-Color '#40505E' 120)), 180, 640, 860, 90)
        $body = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0, 250), [Drawing.Point]::new(0, 640), (Get-Color '#4C86B8'), (Get-Color '#163B5C'))
        $on.FillRectangle($body, 480, 270, 480, 340)
        $on.FillEllipse($body, 230, 220, 430, 430)
        $on.FillEllipse([Drawing.SolidBrush]::new((Get-Color '#C9D4DC')), 330, 320, 230, 230)
        $on.FillEllipse([Drawing.SolidBrush]::new((Get-Color '#2A3B49')), 395, 385, 100, 100)
        $steel = [Drawing.SolidBrush]::new((Get-Color '#B7BEC4'))
        $on.FillRectangle($steel, 400, 110, 100, 130)
        $on.FillRectangle($steel, 370, 95, 160, 34)
        $on.FillRectangle($steel, 420, 610, 560, 40)
        foreach ($x in 540..900 | Where-Object { $_ % 45 -eq 0 }) { $on.FillRectangle([Drawing.SolidBrush]::new((Get-Color '#0E2A42')), $x, 300, 12, 280) }
        $on.FillEllipse([Drawing.SolidBrush]::new((Get-Color '#D9572B')), 880, 300, 46, 46)
    } 'Jpeg'

    New-Drawing (Join-Path $folder 'outline.png') 900 620 {
        param($on)
        $on.Clear([Drawing.Color]::White)
        $ink = [Drawing.Pen]::new([Drawing.Color]::Black, 4)
        $thin = [Drawing.Pen]::new((Get-Color '#B02020'), 2)
        $letters = [Drawing.Font]::new('Arial', 26, 'Regular', 'Pixel')
        $on.DrawRectangle($ink, 330, 190, 380, 250)
        $on.DrawEllipse($ink, 130, 150, 330, 330)
        $on.DrawEllipse($ink, 215, 235, 160, 160)
        $on.DrawRectangle($ink, 255, 70, 80, 82)
        $on.DrawRectangle($ink, 290, 480, 440, 30)
        $on.DrawLine($thin, 130, 560, 730, 560)
        $on.DrawLine($thin, 130, 545, 130, 575)
        $on.DrawLine($thin, 730, 545, 730, 575)
        $on.DrawString('412', $letters, [Drawing.Brushes]::Black, 405, 570)
        $on.DrawLine($thin, 790, 70, 790, 510)
        $on.DrawLine($thin, 775, 70, 805, 70)
        $on.DrawLine($thin, 775, 510, 805, 510)
        $on.DrawString('305', $letters, [Drawing.Brushes]::Black, 800, 275)
    }

    New-Drawing (Join-Path $folder 'curve.png') 900 620 {
        param($on)
        $on.Clear([Drawing.Color]::White)
        $grid = [Drawing.Pen]::new((Get-Color '#D5DADF'), 2)
        foreach ($x in 0..8) { $on.DrawLine($grid, 90 + 90 * $x, 40, 90 + 90 * $x, 540) }
        foreach ($y in 0..5) { $on.DrawLine($grid, 90, 40 + 100 * $y, 810, 40 + 100 * $y) }
        $on.DrawRectangle([Drawing.Pen]::new([Drawing.Color]::Black, 3), 90, 40, 720, 500)
        $head = [Drawing.PointF[]] (0..24 | ForEach-Object { [Drawing.PointF]::new(90 + 30 * $_, 90 + 0.72 * $_ * $_) })
        $on.DrawLines([Drawing.Pen]::new((Get-Color '#163B5C'), 7), $head)
        $power = [Drawing.PointF[]] (0..24 | ForEach-Object { [Drawing.PointF]::new(90 + 30 * $_, 470 - 9.5 * $_) })
        $on.DrawLines([Drawing.Pen]::new((Get-Color '#D9572B'), 5), $power)
        $letters = [Drawing.Font]::new('Arial', 24, 'Regular', 'Pixel')
        $on.DrawString('Q in l/min', $letters, [Drawing.Brushes]::Black, 690, 560)
        $on.DrawString('H in m', $letters, [Drawing.Brushes]::Black, 60, 5)
    }
}
