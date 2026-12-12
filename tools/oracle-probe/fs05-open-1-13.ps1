#Requires -Version 7
<#
.SYNOPSIS
    FS-05 oracle probe — Open rows 1–13 of `docs/FS/FS-05-charts.md`, and the §4/§7/§8 constants
    that section states without a measurement behind them. (The table has more rows than that and
    gains them over time; this driver answers those thirteen and is named for them.)

.DESCRIPTION
    Drives licensed desktop Excel over COM and produces the read-out paths recorded in
    the unpublished oracle-probe record FS-05-open-1-13:

      markup    — asks Excel to AUTHOR each construct through the object model, saves, and dumps the
                  ChartML its own writer produced. Open 1 (does Excel write `c:overlap`, and what),
                  Open 2 and 10 (what a marker looks like in the file), Open 3 (how a series colour
                  is written), Open 8 (`c:dateAx`), Open 9 (the `c:axId`/`c:crossAx` graph),
                  Open 12 (`a:blipFill` on a `c:dPt` and on the chart area).
      geometry  — authors calibration charts at STATED frame sizes, exports them to PDF through
                  FS-13 §2.2's pinned `ExportAsFixedFormat` settings, and measures the drawn
                  vectors. Open 1 (bar spacing with the element stripped), 2 (the drawn `auto`
                  marker), 3 (series colours 7-18 as drawn), 4 (pie radius/centre/negatives),
                  7 (legend metrics), and the constants of §4, §7 and §8.
      model     — Excel's own resolved numbers where they are exact and a drawing is not: the §5
                  axis matrix (Open 6), and chart-area/plot-area/legend rectangles in points.
      chartex   — saves a treemap and a sunburst and reads the relationship type and content type
                  the package carries for the `chartEx` part (Open 13).
      measure   — re-derives every geometry table from the primitive dumps of a previous `geometry`
                  run, with no Excel in the loop. Run this to check the record's arithmetic on any
                  box, including one with no Office.

    Output goes to `oracle-output/FS-05-charts/`, which `.gitignore` keeps out of the tree (FS-13:
    oracle output is never committed). The committed evidence is the record; this script exists so
    its numbers can be re-derived instead of trusted.

    No verb reads a committed fixture. Every input is AUTHORED by Excel, because the questions are
    what Excel's own writer emits and what its own exporter draws — a hand-authored chart part could
    only establish that Excel reads back what we wrote.

.NOTES
    Deviates from FS-13 §2 as `fs04-sparklines.ps1` does (dev workstation, build recorded rather
    than pinned) — see §1 of the record. The measured artefact is Excel's **PDF**, written by
    FS-13 §2.2's pinned `ExportAsFixedFormat` call and read back by
    `tools/oracle-probe/fs05-pdf-primitives.py` (PyMuPDF), which dumps the page's vector paths and
    text spans in points with the origin at the top-left — FS-00 §6's own frame, so nothing here
    converts units.

    `-BookExtension` exists because between 2026-11-28 08:47 and 2026-11-29 18:48 this box carried
    an AV filter that blocked every open of a file NAMED `*.xlsx` or `*.pdf` from any process but
    Excel. It is `.xlsx` again; `-BookExtension .oox` saves the same `xlOpenXMLWorkbook` packages
    under a name such a filter ignores, and is the switch to reach for if that condition returns.
    The PDFs cannot be renamed that way — `ExportAsFixedFormat` appends the format's extension —
    so a box in that state cannot run `measure` at all.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the record were produced
    by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-open-1-13.ps1 -Verb markup
#>
[CmdletBinding()]
param(
    [ValidateSet('markup', 'geometry', 'model', 'chartex', 'measure', 'all')]
    [string] $Verb = 'all',

    [string] $BookExtension = '.xlsx',

    [string] $OutputDirectory,

    [string] $Python = 'C:\Python313\python.exe',

    # chartex only: also save the probe workbook here, as the committed fixture input.
    [string] $FixturePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $RepoRoot 'oracle-output/FS-05-charts' }
$PdfReader = Join-Path $PSScriptRoot 'fs05-pdf-primitives.py'

# --- FS-13 §2.2 pinned settings, and the ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# XlChartType / XlAxisType / XlAxisGroup / XlLegendPosition / XlMarkerStyle / XlPlacement. Every one
# of these is printed beside what Excel did with it rather than trusted: a verb that sets a constant
# also dumps the markup or the resolved property it produced, so the table is evidence, not memory.
$XlColumnClustered = 51
$XlLine = 4
$XlLineMarkers = 65
$XlPie = 5
$XlXYScatterLines = 74
$XlCategory = 1
$XlValue = 2
$XlPrimary = 1
$XlSecondary = 2
$XlMarkerStyleAutomatic = -4105
$XlFreeFloating = 3

# Excel's fixed-format writer quantises every coordinate to 1/600 in — see §2 of the record. Two
# numbers this driver compares are equal when they agree to within one such step.
$Quantum = 72.0 / 600.0

$script:PreexistingExcel = @()
$script:Invariant = [Globalization.CultureInfo]::InvariantCulture

# ---------------------------------------------------------------------------------------------
# Excel lifecycle
# ---------------------------------------------------------------------------------------------

function New-Excel {
    $script:PreexistingExcel = @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Id)
    if ($script:PreexistingExcel.Count -gt 0) {
        # Parenthesised whole, and every other concatenated format string here likewise: `-f` binds
        # TIGHTER than `+`, so `('a {0} ' + 'b.' -f $x)` formats the second fragment alone, discards
        # the argument and prints `{0}` literally. Measured in a bare pwsh, three ways.
        Write-Warning (('EXCEL was already running (PIDs {0}). FS-13 §2.2 settings are pinned per ' +
                'Application instance, so a pre-existing one is a hazard to these readings.') -f ($script:PreexistingExcel -join ','))
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    Write-Host "Excel $($excel.Version) build $($excel.Build)"
    $excel
}

function Remove-Excel {
    param([object] $Excel)

    if ($null -eq $Excel) { return }
    try { $Excel.Quit() } catch { }
    try { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Excel) } catch { }
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()

    # Only a process this driver started may be reaped, and only if it is still an EXCEL: leaking a
    # hidden Excel is an annoyance, killing the operator's own open workbook is not.
    foreach ($process in @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue)) {
        if ($script:PreexistingExcel -notcontains $process.Id) {
            try { $process | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue } catch { }
            try { $process | Stop-Process -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
}

function New-Book {
    param([object] $Excel)

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) {
        $workbook.Worksheets.Item($workbook.Worksheets.Count).Delete()
    }
    $workbook
}

function Open-Book {
    <#
        FS-13 §2.2's open arguments. Positional through `Type.InvokeMember` and counted out to
        fifteen, because `Workbooks.Open` declares fifteen parameters, `CorruptLoad` is the last of
        them, and PowerShell's own COM adapter refuses the fifteen-argument call in every other
        form (tools/oracle-probe/README.md §3).

        1 Filename  2 UpdateLinks  3 ReadOnly  4 Format  5 Password  6 WriteResPassword
        7 IgnoreReadOnlyRecommended  8 Origin  9 Delimiter  10 Editable  11 Notify
        12 Converter  13 AddToMru  14 Local  15 CorruptLoad
    #>
    param([object] $Excel, [string] $Path)

    $missing = [Type]::Missing
    $arguments = @($Path, 0, $true, $missing, $missing, $missing, $true, $missing, $missing,
        $missing, $missing, $missing, $false, $missing, 0)
    [void]$Excel.Workbooks.GetType().InvokeMember('Open', 'InvokeMethod', $null, $Excel.Workbooks, $arguments)
    $Excel.Workbooks.Item($Excel.Workbooks.Count)
}

function Save-Book {
    param([object] $Workbook, [string] $Name)

    $path = Join-Path $OutDir ('{0}{1}' -f $Name, $BookExtension)
    if (Test-Path $path) { Remove-Item -Force $path }
    $Workbook.SaveAs($path, $XlOpenXMLWorkbook)
    $path
}

function Export-Book {
    <#
        FS-13 §2.2's pinned call. Last run's PDF is deleted first (tools/oracle-probe/README.md §3)
        so a stale file from a luckier run cannot be mistaken for this run's evidence, and the
        export is asserted to have produced a page rather than a file: "never report an image by
        its byte count" applies to a PDF too, so Export-Primitives below counts drawn paths.
    #>
    param([object] $Workbook, [string] $Name)

    # ExportAsFixedFormat appends the format's own extension when the path does not carry it, so
    # the PDF lands as <name>.pdf whatever it is asked for.
    $pdf = Join-Path $OutDir "$Name.pdf"
    if (Test-Path $pdf) { Remove-Item -Force $pdf }
    $Workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
    if (-not (Test-Path $pdf)) { throw "$Name : ExportAsFixedFormat wrote no PDF" }
    $pdf
}

# ---------------------------------------------------------------------------------------------
# Packages and dumps
# ---------------------------------------------------------------------------------------------

function Get-PartText {
    <# One part out of an OPC package, by exact part name. #>
    param([string] $Package, [string] $Part)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $Part }
        if ($null -eq $entry) { return $null }
        $stream = New-Object IO.StreamReader($entry.Open())
        try { $stream.ReadToEnd() } finally { $stream.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Get-PartNames {
    param([string] $Package)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try { @($zip.Entries | Select-Object -ExpandProperty FullName) } finally { $zip.Dispose() }
}

function Set-PartText {
    <# Replace one part of a package in place. Used by the strip arms. #>
    param([string] $Package, [string] $Part, [string] $Text)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::Open($Package, 'Update')
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $Part }
        if ($null -eq $entry) { throw "part not found: $Part" }
        $entry.Delete()
        $fresh = $zip.CreateEntry($Part)
        $writer = New-Object IO.StreamWriter($fresh.Open())
        try { $writer.Write($Text) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Write-Dump {
    param([string] $Name, [string] $Text)

    $path = Join-Path $OutDir $Name
    $Text | Set-Content -Path $path -Encoding utf8
    $path
}

function Export-Primitives {
    <#
        The PDF's vector paths and text spans, in points, dumped beside it as
        `<name>.primitives.json`. One page per sheet for the calibration books below: each carries
        a single chart inside a one-page print area.
    #>
    param([string] $Pdf, [string] $Name)

    $json = Join-Path $OutDir "$Name.primitives.json"
    if (Test-Path $json) { Remove-Item -Force $json }
    foreach ($stale in @(Get-ChildItem -Path $OutDir -Filter "$Name.page*.png" -ErrorAction SilentlyContinue)) {
        Remove-Item -Force $stale.FullName
    }
    & $Python $PdfReader $Pdf $json (Join-Path $OutDir $Name)
    if ($LASTEXITCODE -ne 0) { throw "$Name : fs05-pdf-primitives.py exited $LASTEXITCODE" }
    if (-not (Test-Path $json)) { throw "$Name : fs05-pdf-primitives.py wrote no JSON" }

    $dump = Get-Content -Raw -Path $json | ConvertFrom-Json
    $drawn = @($dump.pages | ForEach-Object { $_.drawings.Count })
    Write-Host ('    {0}.pdf: {1} page(s), {2} drawn path(s)' -f $Name, $dump.pageCount, ($drawn -join '+'))
    if (($drawn | Measure-Object -Sum).Sum -eq 0) { throw "$Name : the export carries no vector content at all" }
    $json
}

# ---------------------------------------------------------------------------------------------
# The PDF reader — Excel's own vectors, as primitives in points
# ---------------------------------------------------------------------------------------------

function New-Figure {
    <# One figure: its points in page coordinates, its command string, and its bounding box. #>
    param([object[]] $Points, [string] $Commands)

    [pscustomobject]@{
        Points   = $Points
        Commands = $Commands
        Left     = ($Points | Measure-Object -Property X -Minimum).Minimum
        Right    = ($Points | Measure-Object -Property X -Maximum).Maximum
        Top      = ($Points | Measure-Object -Property Y -Minimum).Minimum
        Bottom   = ($Points | Measure-Object -Property Y -Maximum).Maximum
    }
}

function New-Point {
    param($Pair)
    [pscustomobject]@{ X = [double]$Pair[0]; Y = [double]$Pair[1] }
}

function ConvertTo-Figures {
    <#
        The items of one MuPDF path, split into figures at every discontinuity. The command string
        uses MuPDF's own letters so a caller can tell a rectangle from a polyline ('MLL') or a
        4-Bezier circle ('MCCCC'); a rectangle reaches it as 'MLLLZ' whether it was drawn with the
        `re` operator or as four separate lines, so Get-Rectangles need not know which.
    #>
    param($Items)

    $figures = @()
    $points = [Collections.ArrayList]::new()
    $commands = ''
    $previous = $null

    foreach ($item in $Items) {
        $kind = [string]$item[0]
        if ($kind -eq 're' -or $kind -eq 'qu') {
            if ($points.Count -gt 0) { $figures += New-Figure -Points @($points.ToArray()) -Commands $commands }
            $corners = if ($kind -eq 're') {
                $x0 = [double]$item[1][0]; $y0 = [double]$item[1][1]
                $x1 = [double]$item[1][2]; $y1 = [double]$item[1][3]
                @(@($x0, $y0), @($x1, $y0), @($x1, $y1), @($x0, $y1))
            }
            else { @($item[1], $item[2], $item[3], $item[4]) }
            $figures += New-Figure -Points @($corners | ForEach-Object { New-Point $_ }) -Commands 'MLLLZ'
            $points = [Collections.ArrayList]::new()
            $commands = ''
            $previous = $null
            continue
        }

        $from = New-Point $item[1]
        if ($null -eq $previous -or
            [Math]::Abs($previous.X - $from.X) -gt 0.001 -or [Math]::Abs($previous.Y - $from.Y) -gt 0.001) {
            if ($points.Count -gt 0) { $figures += New-Figure -Points @($points.ToArray()) -Commands $commands }
            $points = [Collections.ArrayList]::new()
            [void]$points.Add($from)
            $commands = 'M'
        }
        switch ($kind) {
            'l' {
                [void]$points.Add((New-Point $item[2]))
                $commands += 'L'
            }
            'c' {
                foreach ($index in 2..4) { [void]$points.Add((New-Point $item[$index])) }
                $commands += 'C'
            }
            default { throw "unsupported path item '$kind'" }
        }
        $previous = $points[$points.Count - 1]
    }
    if ($points.Count -gt 0) { $figures += New-Figure -Points @($points.ToArray()) -Commands $commands }
    , @($figures)
}

function ConvertTo-Primitives {
    <#
        One page of `fs05-pdf-primitives.py`'s dump, as the shape every measurement below reads:

            Path   : Fill, Stroke (#AARRGGBB or ''), Thickness (pt), Figures[]
            Glyphs : Fill, Text, EmSize (pt), X, Y (the text origin, i.e. the left baseline)

        Nothing is scaled: MuPDF page coordinates are already points with the origin at the
        top-left, which is FS-00 §6's frame.
    #>
    param($Page)

    $result = [Collections.ArrayList]::new()

    foreach ($drawing in $Page.drawings) {
        $figures = ConvertTo-Figures -Items $drawing.items
        if ($figures.Count -eq 0) { continue }
        [void]$result.Add([pscustomobject]@{
                Kind      = 'Path'
                Fill      = [string]$drawing.fill
                Stroke    = [string]$drawing.stroke
                Thickness = [double]$drawing.width
                Closed    = [bool]$drawing.closePath
                Figures   = $figures
                Rect      = $drawing.rect
            })
    }

    foreach ($span in $Page.spans) {
        [void]$result.Add([pscustomobject]@{
                Kind   = 'Glyphs'
                Fill   = [string]$span.colour
                Text   = [string]$span.text
                EmSize = [double]$span.size
                Font   = [string]$span.font
                X      = [double]$span.originX
                Y      = [double]$span.originY
                Left   = [double]$span.left
                Top    = [double]$span.top
                Right  = [double]$span.right
                Bottom = [double]$span.bottom
            })
    }
    , @($result)
}

function Get-Rectangles {
    <#
        The axis-aligned rectangles among a page's figures, as {Left,Top,Width,Height,Fill,Stroke}.
        A bar, a legend swatch, a plot-area fill and a chart-area fill are all this shape; the
        callers below separate them by fill, size and position rather than by document order.
    #>
    param($Primitives, [string] $Fill, [double] $MinWidth = 0, [double] $MinHeight = 0)

    $rectangles = @()
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path') { continue }
        if ($Fill -and $primitive.Fill -ne $Fill) { continue }
        foreach ($figure in $primitive.Figures) {
            if ($figure.Commands -notmatch '^ML{3,4}Z?$') { continue }
            $width = $figure.Right - $figure.Left
            $height = $figure.Bottom - $figure.Top
            if ($width -lt $MinWidth -or $height -lt $MinHeight) { continue }
            # axis-aligned: every point sits on one of the two x's and one of the two y's
            $aligned = $true
            foreach ($point in $figure.Points) {
                if ([Math]::Min([Math]::Abs($point.X - $figure.Left), [Math]::Abs($point.X - $figure.Right)) -gt 0.01) { $aligned = $false }
                if ([Math]::Min([Math]::Abs($point.Y - $figure.Top), [Math]::Abs($point.Y - $figure.Bottom)) -gt 0.01) { $aligned = $false }
            }
            if (-not $aligned) { continue }
            $rectangles += [pscustomobject]@{
                Left = $figure.Left; Top = $figure.Top; Width = $width; Height = $height
                Right = $figure.Right; Bottom = $figure.Bottom
                Fill = $primitive.Fill; Stroke = $primitive.Stroke; Thickness = $primitive.Thickness
            }
        }
    }
    , @($rectangles)
}

function Get-ChartFrame {
    <#
        The chart area as drawn: the largest white-filled rectangle on the page. It is the control
        this whole verb rests on — every measurement below is quoted against it, and a page whose
        frame is not the placed ChartObject rectangle has been re-laid by the printer and its
        absolute numbers mean something else. Assert-Frame is what refuses that page.
    #>
    param($Primitives)

    $candidates = Get-Rectangles -Primitives $Primitives -Fill '#FFFFFFFF' -MinWidth 50 -MinHeight 50
    if ($candidates.Count -eq 0) { throw 'no chart-area rectangle on this page' }
    $candidates | Sort-Object { - ($_.Width * $_.Height) } | Select-Object -First 1
}

function Format-Number {
    param([double] $Value, [int] $Digits = 2)
    $Value.ToString('F' + $Digits, $script:Invariant)
}

$script:Controls = [Collections.ArrayList]::new()

function Show-Frame {
    <#
        The chart area as drawn, beside the size Excel's object model reports for the shape and
        the size this driver asked for. On this box those are three different numbers — §2 of the
        record measures it — so the frame is REPORTED here and the must-pass control moved to
        Assert-Unscaled below, which is the property the constants actually rest on.
    #>
    param($Frame, $Page, [string] $Name)

    $width = [double]$Page.ShapeWidth
    $height = [double]$Page.ShapeHeight
    Write-Host ('  {0}: frame drawn {1} x {2} pt at ({3}, {4}); shape {5} x {6}; requested {7} x {8}; drawn/shape {9} x {10}' -f
        $Name, (Format-Number $Frame.Width), (Format-Number $Frame.Height),
        (Format-Number $Frame.Left), (Format-Number $Frame.Top),
        (Format-Number $width), (Format-Number $height), $Page.Width, $Page.Height,
        (Format-Number ($Frame.Width / $width) 5), (Format-Number ($Frame.Height / $height) 5))
}

function Add-Control {
    <#
        The two numbers that say whether a page was SCALED or merely laid out at a different size:
        the pen of the chart-area border, and the smallest text size on the page. A scaled page
        carries them scaled; a re-laid one carries them identical whatever the frame measures.
    #>
    param($Primitives, $Frame, [string] $Name)

    $border = @($Primitives | Where-Object {
            $_.Kind -eq 'Path' -and $_.Stroke -and $_.Figures.Count -ge 1 -and
            [Math]::Abs($_.Figures[0].Left - $Frame.Left) -lt 1.0 -and
            [Math]::Abs($_.Figures[0].Right - $Frame.Right) -lt 1.0 -and
            [Math]::Abs($_.Figures[0].Top - $Frame.Top) -lt 1.0
        })
    $sizes = @($Primitives | Where-Object { $_.Kind -eq 'Glyphs' -and $_.Left -ge $Frame.Left - 1 -and $_.Right -le $Frame.Right + 1 } |
        ForEach-Object { [Math]::Round($_.EmSize, 2) } | Select-Object -Unique | Sort-Object)
    # Every stroke on the frame rectangle, not just the first: Excel draws two there, and picking
    # one of them by its colour would be choosing the answer before measuring it.
    $pens = @($border | ForEach-Object { '{0}@{1}' -f $_.Stroke, [Math]::Round($_.Thickness, 3) } | Sort-Object)
    [void]$script:Controls.Add([pscustomobject]@{
            Name = $Name
            FrameWidth = $Frame.Width
            FrameHeight = $Frame.Height
            Border = ($pens -join ' ')
            Sizes = ($sizes -join '/')
        })
}

function Assert-Unscaled {
    <#
        The must-pass control, and the one that entitles every absolute constant below to be read
        straight off the page. A probe table whose every row is wrong in the same direction is
        almost always the driver, so the driver throws rather than printing it.

        Charts were drawn here at frames from 202.54 to 486.00 pt wide. If the printer had scaled a
        page, that page's chart-area pen and its text would be scaled with it. Both halves are
        asserted, and they are asserted DIFFERENTLY, because only the pens are the same set on every
        page. The text sizes are not, for reasons that have nothing to do with scaling: a pie page
        here draws no chart text at all, a page whose date labels are rotated carries them as
        outlines rather than as spans, and the 11.04 pt black text most pages carry is the
        worksheet's own cells rather than the chart's -- the two date pages do not carry it. What a
        rescaled page WOULD break is the vocabulary: the same logical text would come back
        proportional to ITS frame, and so would appear at no other frame width. That is asserted per
        PAGE -- every size a page carries is carried by some page at a different frame width.
    #>
    $rows = @($script:Controls | Where-Object { $_.Border })
    if ($rows.Count -lt 2) { throw 'fewer than two pages carried a chart-area border; there is no control' }

    Write-Host ''
    Write-Host '  control — chart-area pens and text sizes, across every frame measured'
    foreach ($row in $script:Controls) {
        Write-Host ('    {0,-28} frame {1,8} x {2,-8} border {3,-32} text {4}' -f $row.Name,
            (Format-Number $row.FrameWidth), (Format-Number $row.FrameHeight), $row.Border, $row.Sizes)
    }
    $pens = @($rows | ForEach-Object { $_.Border } | Select-Object -Unique)
    if ($pens.Count -ne 1) {
        throw (("the chart-area pens are not one set across the pages measured -- {0}. A page was " +
                'rescaled; nothing measured on it is a constant.') -f ($pens -join ' | '))
    }
    # The text half, asserted rather than merely printed: §7's 9 pt is read straight off one of these
    # pages. Two weaker tests were tried and neither is this one. Set equality page to page fails on
    # pages nothing scaled (see the note above). Grouping by frame width and intersecting across the
    # groups -- which this assertion did until now -- tests the GROUPS and not the pages: the union
    # taken inside a group lets an unscaled page cover a rescaled sibling at its own width, and every
    # §12 constant is read off one page, `geom-bars`, whose width eighteen others share. Nor does
    # the obvious repair work: intersecting over the pages directly is EMPTY here, because the two
    # date pages carry no 11.04 pt and the pie pages carry nothing else. So the test is per page and
    # in the other direction -- no page may carry a size that is its own frame's alone.
    $widths = @($rows | ForEach-Object { [Math]::Round($_.FrameWidth, 0) } | Select-Object -Unique)
    if ($widths.Count -lt 2) { throw 'every page carried the same frame width; the control is vacuous' }
    $orphans = [Collections.ArrayList]::new()
    foreach ($row in $rows) {
        $width = [Math]::Round($row.FrameWidth, 0)
        $elsewhere = @($rows |
                Where-Object { [Math]::Round($_.FrameWidth, 0) -ne $width } |
                ForEach-Object { $_.Sizes -split '/' } | Where-Object { $_ } | Select-Object -Unique)
        foreach ($size in @($row.Sizes -split '/' | Where-Object { $_ })) {
            if ($elsewhere -notcontains $size) {
                [void]$orphans.Add(('{0} at {1} pt wide: {2} pt' -f $row.Name, (Format-Number $row.FrameWidth), $size))
            }
        }
    }
    if ($orphans.Count -gt 0) {
        throw (('a page carries a text size no OTHER frame width carries -- {0}. That page was ' +
                'rescaled; nothing measured on it is a constant.') -f ($orphans -join ' | '))
    }
    $vocabulary = @($rows | ForEach-Object { $_.Sizes -split '/' } | Where-Object { $_ } |
            Select-Object -Unique | Sort-Object -Property { [double]$_ })
    Write-Host ('    => pens {0} on all {1} pages, and every text size on every page ({2} pt) recurs at another of the {3} frame widths: the pages are laid out at their own size, not scaled.' -f
        $pens[0], $rows.Count, ($vocabulary -join '/'), $widths.Count)
}

# ---------------------------------------------------------------------------------------------
# Authoring helpers
# ---------------------------------------------------------------------------------------------

function Set-Sheet {
    <#
        A page whose only content is the chart, at 100% zoom. Zoom is pinned because a scaled page
        would make every measurement a function of the paper size; Assert-Frame proves it took.
    #>
    param([object] $Sheet, [string] $PrintArea = '$A$1:$J$26')

    $Sheet.PageSetup.Zoom = 100
    $Sheet.PageSetup.LeftMargin = 36
    $Sheet.PageSetup.RightMargin = 36
    $Sheet.PageSetup.TopMargin = 36
    $Sheet.PageSetup.BottomMargin = 36
    $Sheet.PageSetup.HeaderMargin = 0
    $Sheet.PageSetup.FooterMargin = 0
    $Sheet.PageSetup.CenterHeader = ''
    $Sheet.PageSetup.CenterFooter = ''
    $Sheet.PageSetup.PrintArea = $PrintArea
}

function Set-Grid {
    <#
        A rectangular block of cells, row-major. Two PowerShell/COM traps are routed around here
        rather than in the callers:

        * `$Rows` is untyped and each row is re-wrapped with @(). An `[object[][]]` parameter makes
          PowerShell convert every row to the FIRST row's element type, so a header row of strings
          rejects the data rows' numbers with `Unable to cast Int32 to String`.
        * every `Value2` assignment states its type. An element read out of a PowerShell array
          reaches the late-bound COM setter wrapped in a `PSObject` and Excel's IDispatch
          marshalling rejects the wrapper — with the same message, naming neither cell nor property.
    #>
    param([object] $Sheet, $Rows, [int] $FirstRow = 1, [int] $FirstColumn = 1)

    # A rectangular block, asserted. `@(, @('x') + @('S1','S2'))` is a FLAT three-element array,
    # not one row of three -- the unary comma binds tighter than `+` -- and a caller that writes it
    # authors a single COLUMN. Excel then builds the series from empty columns, the chart draws
    # nothing, and the export is a page of gridlines that looks like a rendering decision. Measured:
    # it cost this probe a whole geometry round. The grid is therefore checked, not trusted.
    if ($null -eq $Rows -or $Rows.Count -eq 0) { throw 'Set-Grid: no rows' }
    $widths = @()
    foreach ($row in $Rows) {
        if ($row -is [string] -or $row -isnot [Collections.IEnumerable]) {
            throw (("Set-Grid: row is a scalar ('{0}'), not a row. The caller built a flat array; " +
                    'wrap each row as `, (@(..) + @(..))`.') -f $row)
        }
        $widths += @($row).Count
    }
    if (@($widths | Select-Object -Unique).Count -ne 1) {
        throw ('Set-Grid: rows are ragged ({0}); the block would not be a rectangle.' -f (($widths | Select-Object -Unique) -join ','))
    }

    for ($r = 0; $r -lt $Rows.Count; $r++) {
        $row = @($Rows[$r])
        for ($c = 0; $c -lt $row.Count; $c++) {
            $value = $row[$c]
            if ($null -eq $value) { continue }
            $cell = $Sheet.Cells.Item($FirstRow + $r, $FirstColumn + $c)
            if ($value -is [string]) {
                if ($value -eq '') { continue }
                $cell.Value2 = [string] $value
            }
            elseif ($value -is [datetime]) {
                $cell.Value2 = [double] $value.ToOADate()
                $cell.NumberFormat = [string] 'yyyy-mm-dd'
            }
            else {
                $cell.Value2 = [double] $value
            }
        }
    }
}

function Add-Chart {
    <#
        One chart per sheet at a STATED frame rectangle, with `Placement = xlFreeFloating` so the
        shape is not re-derived from its anchor cells.

        The size is READ BACK and returned, because on this box Excel does not keep what it is
        given: a shape set to 360 x 216 pt reports 364.56 x 225.84 immediately afterwards, and it
        is the read-back number the export draws. §2 of the record measures that, and every frame
        assertion below is made against the read-back rather than against the request — a probe
        that asserted the request would fail on a box whose display scaling differs and would be
        measuring the host, not the chart.
    #>
    param([object] $Sheet, [int] $ChartType, [string] $Source, [double] $Left = 36, [double] $Top = 36,
        [double] $Width = 360, [double] $Height = 216, [switch] $PlotByColumns)

    $shape = $Sheet.Shapes.AddChart2(-1, $ChartType, $Left, $Top, $Width, $Height)
    $shape.Placement = $XlFreeFloating
    $shape.Left = $Left; $shape.Top = $Top; $shape.Width = $Width; $shape.Height = $Height
    $chart = $shape.Chart
    if ($Source) { $chart.SetSourceData($Sheet.Range($Source)) }
    # Excel picks series-in-rows for a block wider than it is tall, so a wide block of many series
    # over few points silently becomes a few series over many points. XlRowCol: xlColumns = 2.
    if ($PlotByColumns) { $chart.PlotBy = 2 }
    $script:LastShapeWidth = [double]$shape.Width
    $script:LastShapeHeight = [double]$shape.Height
    $chart
}

# ---------------------------------------------------------------------------------------------
# markup — what Excel's own writer emits
# ---------------------------------------------------------------------------------------------

function Show-Matches {
    param([string] $Xml, [string] $Pattern, [string] $Label, [int] $Limit = 24)

    $hits = @([regex]::Matches($Xml, $Pattern) | ForEach-Object { $_.Value })
    if ($hits.Count -eq 0) { Write-Host ('    {0}: (absent)' -f $Label); return }
    $shown = @($hits | Select-Object -First $Limit)
    Write-Host ('    {0}: x{1}  {2}' -f $Label, $hits.Count, ($shown -join ' '))
}

function Invoke-Markup {
    Write-Host 'markup — the ChartML Excel writes for each construct'

    $excel = $null
    try {
        $excel = New-Excel

        # --- Open 1: does Excel write c:overlap at all, and what does it write?
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'col'
        Set-Grid -Sheet $sheet -Rows @(
            @('', 'S1', 'S2', 'S3'),
            @('Alpha', 10, 20, 30),
            @('Beta', 40, 25, 15),
            @('Gamma', 30, 35, 20),
            @('Delta', 20, 10, 45))
        $chart = Add-Chart -Sheet $sheet -ChartType $XlColumnClustered -Source 'A1:D5'
        $chart.HasTitle = $true
        $chart.ChartTitle.Text = 'Title'
        $book = Save-Book -Workbook $workbook -Name 'mk-column'
        $workbook.Close($false)

        $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
        Write-Dump -Name 'mk-column.chart1.xml' -Text $xml | Out-Null
        Write-Host '  mk-column — clustered column, default style (Open 1, and the §5/§7 defaults):'
        foreach ($pair in @(
                @('<c:gapWidth[^>]*>', 'c:gapWidth'), @('<c:overlap[^>]*>', 'c:overlap'),
                @('<c:varyColors[^>]*>', 'c:varyColors'), @('<c:majorTickMark[^>]*>', 'c:majorTickMark'),
                @('<c:minorTickMark[^>]*>', 'c:minorTickMark'), @('<c:tickLblPos[^>]*>', 'c:tickLblPos'),
                @('<c:legendPos[^>]*>', 'c:legendPos'), @('<c:crossBetween[^>]*>', 'c:crossBetween'),
                @('<c:dispBlanksAs[^>]*>', 'c:dispBlanksAs'), @('<a:defRPr[^>]*sz="\d+"', 'a:defRPr sz'),
                @('<a:ln[^>]*w="\d+"', 'a:ln w'), @('<c:spPr>\s*<a:solidFill>.{0,90}', 'first c:spPr fill'))) {
            Show-Matches -Xml $xml -Pattern $pair[0] -Label $pair[1]
        }

        # --- Open 2 and 10: what a marker looks like in the file, on three authoring routes.
        #     (a) the chart type that shows markers, nothing else set;
        #     (b) every series explicitly set to xlMarkerStyleAutomatic;
        #     (c) a plain line chart, no markers at all — the negative arm.
        $routes = @(
            @{ Name = 'mk-marker-type'; Type = $XlLineMarkers; Automatic = $false }
            @{ Name = 'mk-marker-auto'; Type = $XlLineMarkers; Automatic = $true }
            @{ Name = 'mk-marker-none'; Type = $XlLine; Automatic = $false })
        foreach ($route in $routes) {
            $workbook = New-Book -Excel $excel
            $sheet = $workbook.Worksheets.Item(1)
            $sheet.Name = 'mk'
            Set-Grid -Sheet $sheet -Rows (Add-Series -Count 8 -Points 4)
            $chart = Add-Chart -Sheet $sheet -ChartType $route.Type -Source 'A1:I5' -PlotByColumns
            Assert-Chart -Chart $chart -Series 8 -Points 4 -Name $route.Name
            if ($route.Automatic) {
                foreach ($index in 1..$chart.SeriesCollection().Count) {
                    $chart.SeriesCollection($index).MarkerStyle = $XlMarkerStyleAutomatic
                }
            }
            $book = Save-Book -Workbook $workbook -Name $route.Name
            $workbook.Close($false)

            $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
            Write-Dump -Name "$($route.Name).chart1.xml" -Text $xml | Out-Null
            Write-Host ('  {0} — 8 series, Automatic={1} (Open 2, Open 10):' -f $route.Name, $route.Automatic)
            Show-Matches -Xml $xml -Pattern '<c:marker>\s*<c:symbol[^>]*>' -Label 'c:marker/c:symbol'
            Show-Matches -Xml $xml -Pattern '<c:marker val="[^"]*"/>' -Label 'c:marker flag form'
            Show-Matches -Xml $xml -Pattern '<c:size[^>]*>' -Label 'c:size'
        }

        # --- Open 3: how a series colour is written for 18 series.
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'cycle'
        Set-Grid -Sheet $sheet -Rows (Add-Series -Count 18 -Points 3)
        $chart = Add-Chart -Sheet $sheet -ChartType $XlLine -Source 'A1:S4' -PlotByColumns
        Assert-Chart -Chart $chart -Series 18 -Points 3 -Name 'mk-cycle18'
        $book = Save-Book -Workbook $workbook -Name 'mk-cycle18'
        $workbook.Close($false)

        $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
        Write-Dump -Name 'mk-cycle18.chart1.xml' -Text $xml | Out-Null
        Write-Host '  mk-cycle18 — 18-series line (Open 3, the written half):'
        Show-Matches -Xml $xml -Pattern '<a:schemeClr val="accent\d">.{0,120}?</a:schemeClr>' -Label 'series schemeClr' -Limit 18
        $styleParts = @(Get-PartNames -Package $book | Where-Object { $_ -match 'charts/(style|colors)' })
        Write-Host ('    style/colour parts in the package: {0}' -f ($styleParts -join ', '))
        foreach ($part in $styleParts) {
            Write-Dump -Name ('mk-cycle18.' + ($part -replace '.*/', '')) -Text (Get-PartText -Package $book -Part $part) | Out-Null
        }

        # --- Open 8: the date axis.
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'dates'
        $rows = @()
        $rows += , @('when', 'value')
        $start = [DateTime]::new(2024, 1, 1)
        foreach ($i in 0..29) { $rows += , @($start.AddDays($i * 3), [double](10 + ($i * 7) % 23)) }
        Set-Grid -Sheet $sheet -Rows $rows
        $chart = Add-Chart -Sheet $sheet -ChartType $XlLine -Source 'A1:B31'
        Assert-Chart -Chart $chart -Series 1 -Points 30 -Name 'mk-dateax'
        $book = Save-Book -Workbook $workbook -Name 'mk-dateax'
        $workbook.Close($false)

        $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
        Write-Dump -Name 'mk-dateax.chart1.xml' -Text $xml | Out-Null
        Write-Host '  mk-dateax — 30 dated points, 3-day spacing (Open 8):'
        Show-Matches -Xml $xml -Pattern '<c:(dateAx|catAx)>' -Label 'axis element'
        foreach ($pattern in @('<c:baseTimeUnit[^>]*>', '<c:majorTimeUnit[^>]*>', '<c:majorUnit[^>]*>',
                '<c:tickLblSkip[^>]*>', '<c:tickMarkSkip[^>]*>', '<c:auto[^>]*>', '<c:numFmt[^>]*>',
                '<c:lblOffset[^>]*>')) {
            Show-Matches -Xml $xml -Pattern $pattern -Label ($pattern -replace '[<>\[\]^*]|\\', '')
        }

        # Same data with the axis type FORCED to a time scale, because the automatic choice above
        # is itself one of the two readings Open 8 needs and it is not the one that produces a
        # `c:dateAx` to read. XlCategoryType: xlCategoryScale 2, xlTimeScale 3, xlAutomaticScale -4105.
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'dates'
        Set-Grid -Sheet $sheet -Rows $rows
        $chart = Add-Chart -Sheet $sheet -ChartType $XlLine -Source 'A1:B31'
        $chart.Axes($XlCategory).CategoryType = 3
        $book = Save-Book -Workbook $workbook -Name 'mk-dateax-forced'
        $workbook.Close($false)

        $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
        Write-Dump -Name 'mk-dateax-forced.chart1.xml' -Text $xml | Out-Null
        Write-Host '  mk-dateax-forced - CategoryType = xlTimeScale (Open 8):'
        Show-Matches -Xml $xml -Pattern '<c:(dateAx|catAx)>' -Label 'axis element'
        foreach ($pattern in @('<c:baseTimeUnit[^>]*>', '<c:majorTimeUnit[^>]*>', '<c:minorTimeUnit[^>]*>',
                '<c:majorUnit[^>]*>', '<c:tickLblSkip[^>]*>', '<c:tickMarkSkip[^>]*>',
                '<c:numFmt[^>]*>', '<c:lblOffset[^>]*>', '<c:auto[^>]*>')) {
            Show-Matches -Xml $xml -Pattern $pattern -Label ($pattern -replace '[<>\[\]^*]|\\', '')
        }

        # --- Open 9: the axId graph of a two-axis combo and of a scatter on the secondary axis.
        foreach ($shape in @('combo', 'scatter')) {
            $workbook = New-Book -Excel $excel
            $sheet = $workbook.Worksheets.Item(1)
            $sheet.Name = 'two'
            Set-Grid -Sheet $sheet -Rows @(
                @('', 'Left', 'Right'),
                @('Alpha', 10, 1000),
                @('Beta', 40, 2500),
                @('Gamma', 30, 1500),
                @('Delta', 20, 4500))
            $type = if ($shape -eq 'combo') { $XlColumnClustered } else { $XlXYScatterLines }
            $chart = Add-Chart -Sheet $sheet -ChartType $type -Source 'A1:C5'
            $series = $chart.SeriesCollection(2)
            $series.AxisGroup = $XlSecondary
            if ($shape -eq 'combo') { $series.ChartType = $XlLine }
            $book = Save-Book -Workbook $workbook -Name "mk-axid-$shape"
            $workbook.Close($false)

            $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
            Write-Dump -Name "mk-axid-$shape.chart1.xml" -Text $xml | Out-Null
            Write-Host ('  mk-axid-{0} — series 2 on the secondary axis (Open 9):' -f $shape)
            Show-Matches -Xml $xml -Pattern '<c:(bar|line|scatter|area|pie)Chart>' -Label 'plot children'
            Show-Matches -Xml $xml -Pattern '<c:(catAx|valAx|dateAx)>' -Label 'axis elements'
            Show-Matches -Xml $xml -Pattern '<c:axId val="\d+"/>' -Label 'c:axId'
            Show-Matches -Xml $xml -Pattern '<c:crossAx val="\d+"/>' -Label 'c:crossAx'
            Show-Matches -Xml $xml -Pattern '<c:delete[^>]*>' -Label 'c:delete'
        }

        # --- Open 12: a picture fill on a data point and on the chart area.
        $png = Join-Path $OutDir 'fill.png'
        [IO.File]::WriteAllBytes($png, [Convert]::FromBase64String(
                'iVBORw0KGgoAAAANSUhEUgAAAAgAAAAIBAMAAABvGyAlAAAAElBMVEX/AAAA/wAAAP//AAD//wAAAAA' +
                'AB9QzAAAAAXRSTlMAQObYZgAAABZJREFUCNdjYGBgYGRiZmFlY+fg5OIGAAYPAIF7q1oYAAAAAElFTkSuQmCC'))
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'pic'
        Set-Grid -Sheet $sheet -Rows @(@('a', 30), @('b', 20), @('c', 50))
        $chart = Add-Chart -Sheet $sheet -ChartType $XlPie -Source 'A1:B3'
        $chart.SeriesCollection(1).Points(2).Format.Fill.UserPicture($png)
        $chart.ChartArea.Format.Fill.UserPicture($png)
        $book = Save-Book -Workbook $workbook -Name 'mk-picfill'
        $workbook.Close($false)

        $xml = Get-PartText -Package $book -Part 'xl/charts/chart1.xml'
        Write-Dump -Name 'mk-picfill.chart1.xml' -Text $xml | Out-Null
        Write-Host '  mk-picfill — blipFill on a c:dPt and on the chart area (Open 12):'
        Show-Matches -Xml $xml -Pattern '<a:blipFill[^>]*>|<a:blip[^>]*>' -Label 'a:blipFill / a:blip'
        Show-Matches -Xml $xml -Pattern '<c:dPt>.{0,160}' -Label 'c:dPt'
        $media = @(Get-PartNames -Package $book | Where-Object { $_ -match '^xl/media/' })
        Write-Host ('    media parts: {0}' -f ($media -join ', '))
        $rels = Get-PartText -Package $book -Part 'xl/charts/_rels/chart1.xml.rels'
        Write-Dump -Name 'mk-picfill.chart1.xml.rels' -Text $rels | Out-Null
        Show-Matches -Xml $rels -Pattern '<Relationship[^>]*>' -Label 'chart1 rels'
    }
    finally { Remove-Excel -Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# geometry — what Excel draws
# ---------------------------------------------------------------------------------------------

function Add-Series {
    <# A header row plus $Points rows of $Count series, values distinct per series and per point. #>
    param([int] $Count, [int] $Points)

    $rows = @()
    $rows += , (@('x') + @(1..$Count | ForEach-Object { "S$_" }))
    foreach ($r in 1..$Points) {
        $rows += , (@("P$r") + @(1..$Count | ForEach-Object { [double](10 + (($r * 5 + $_ * 3) % 21)) }))
    }
    , $rows
}

function Assert-Chart {
    <#
        The authoring control: the chart Excel built has the series this probe meant it to have,
        and those series carry values. A chart whose series collection is the right SIZE and whose
        caches are empty exports as a blank plot, and a blank plot reads as a measurement.
    #>
    param([object] $Chart, [int] $Series, [int] $Points, [string] $Name)

    $actual = $Chart.SeriesCollection().Count
    if ($actual -ne $Series) { throw "$Name : Excel built $actual series, not $Series" }
    $values = @($Chart.SeriesCollection(1).Values)
    $numeric = @($values | Where-Object { $_ -is [double] -or $_ -is [int] })
    if ($numeric.Count -ne $Points) {
        throw "$Name : series 1 carries $($numeric.Count) numeric value(s), not $Points"
    }
}

function New-GeometryBooks {
    <#
        The calibration plan. Every entry is one WORKBOOK with one chart per sheet, a stated frame
        per sheet, and a scriptblock that authors it. Kept as data so `measure` can re-derive the
        same tables from the dumps without Excel.
    #>
    @(
        @{
            Name  = 'geom-bars'
            Pages = @(
                @{ Sheet = 'bars'; Width = 360; Height = 216; Note = 'clustered column, 3 series x 4 categories, default style' })
        }
        @{
            Name  = 'geom-cycle18'
            Pages = @(
                @{ Sheet = 'cycle'; Width = 460; Height = 300; Note = '18-series line chart' })
        }
        @{
            Name  = 'geom-pie'
            Pages = @(
                @{ Sheet = 'p240'; Width = 240; Height = 180; Note = 'pie, frame 240 x 180' }
                @{ Sheet = 'p360'; Width = 360; Height = 216; Note = 'pie, frame 360 x 216' }
                @{ Sheet = 'p480'; Width = 480; Height = 384; Note = 'pie, frame 480 x 384' }
                # The one frame TALLER than it is wide. Without it every pie measured has H as the
                # smaller side, and `r = k x min(W,H)` and `r = k x H` fit the same three rows.
                @{ Sheet = 'ptall'; Width = 200; Height = 320; Note = 'pie, frame 200 x 320 (W < H)' }
                @{ Sheet = 'pneg'; Width = 360; Height = 216; Note = 'pie with one negative value' }
                @{ Sheet = 'pzero'; Width = 360; Height = 216; Note = 'pie with one zero value' })
        }
        @{
            Name  = 'geom-legend'
            Pages = @(
                @{ Sheet = 'lr'; Width = 360; Height = 216; Note = 'legend right' }
                @{ Sheet = 'll'; Width = 360; Height = 216; Note = 'legend left' }
                @{ Sheet = 'lt'; Width = 360; Height = 216; Note = 'legend top' }
                @{ Sheet = 'lb'; Width = 360; Height = 216; Note = 'legend bottom' }
                @{ Sheet = 'ltr'; Width = 360; Height = 216; Note = 'legend top-right corner' }
                @{ Sheet = 'lov'; Width = 360; Height = 216; Note = 'legend right, overlay' }
                @{ Sheet = 'llong'; Width = 360; Height = 216; Note = 'legend right, very long series names' }
                # §9 gives the line/scatter families a different sample from the bar/area/pie one,
                # and every page above is a column chart. Without this one the row measures half
                # of the sentence it is quoted against.
                @{ Sheet = 'lline'; Width = 360; Height = 216; Note = 'legend right, line family with markers' })
        }
        @{
            Name  = 'geom-markers'
            Pages = @(
                @{ Sheet = 'auto8'; Width = 460; Height = 300; Note = '8-series line, every marker Automatic' })
        }
        @{
            Name  = 'geom-dateax'
            Pages = @(
                @{ Sheet = 'dauto'; Width = 360; Height = 216; Note = '30 dated categories, axis type left automatic' }
                @{ Sheet = 'dtime'; Width = 360; Height = 216; Note = 'the same data, CategoryType forced to xlTimeScale' })
        }
    )
}

function Invoke-GeometryAuthor {
    <# Authors and exports every calibration book, and writes each book's plan beside the dumps. #>
    $excel = $null
    try {
        $excel = New-Excel
        foreach ($plan in New-GeometryBooks) {
            $workbook = New-Book -Excel $excel
            $index = 0
            foreach ($page in $plan.Pages) {
                $index++
                $sheet = if ($index -eq 1) { $workbook.Worksheets.Item(1) }
                else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
                $sheet.Name = $page.Sheet
                Set-Sheet -Sheet $sheet
                Add-GeometryChart -Sheet $sheet -Book $plan.Name -Page $page
                $page.ShapeWidth = $script:LastShapeWidth
                $page.ShapeHeight = $script:LastShapeHeight
            }
            $book = Save-Book -Workbook $workbook -Name $plan.Name
            $pdf = Export-Book -Workbook $workbook -Name $plan.Name
            $workbook.Close($false)

            foreach ($part in @(Get-PartNames -Package $book | Where-Object { $_ -match '^xl/charts/chart\d+\.xml$' })) {
                Write-Dump -Name ('{0}.{1}' -f $plan.Name, ($part -replace '.*/', '')) -Text (Get-PartText -Package $book -Part $part) | Out-Null
            }
            Export-Primitives -Pdf $pdf -Name $plan.Name | Out-Null
            ($plan | ConvertTo-Json -Depth 6) | Set-Content -Path (Join-Path $OutDir "$($plan.Name).plan.json") -Encoding utf8
            Write-Host ('  authored {0}: {1} page(s)' -f $plan.Name, $plan.Pages.Count)
        }

        # The Open 1 strip arms need Excel twice: once to author, once to re-open what was stripped.
        Invoke-StripArms -Excel $excel
    }
    finally { Remove-Excel -Excel $excel }
}

function Add-GeometryChart {
    param([object] $Sheet, [string] $Book, $Page)

    switch ($Book) {
        'geom-bars' {
            Set-Grid -Sheet $Sheet -Rows @(
                @('', 'S1', 'S2', 'S3'),
                @('Alpha', 10, 20, 30),
                @('Beta', 40, 25, 15),
                @('Gamma', 30, 35, 20),
                @('Delta', 20, 10, 45))
            $chart = Add-Chart -Sheet $Sheet -ChartType $XlColumnClustered -Source 'A1:D5' -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 3 -Points 4 -Name $Book
            $chart.HasTitle = $true
            $chart.ChartTitle.Text = 'Title'
        }
        'geom-cycle18' {
            Set-Grid -Sheet $Sheet -Rows (Add-Series -Count 18 -Points 3)
            $chart = Add-Chart -Sheet $Sheet -ChartType $XlLine -Source 'A1:S4' -PlotByColumns -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 18 -Points 3 -Name $Book
            $chart.HasLegend = $false
        }
        'geom-pie' {
            $values = switch ($Page.Sheet) {
                'pneg' { @(30, -20, 50, 40) }
                'pzero' { @(30, 0, 50, 40) }
                default { @(30, 20, 50, 40) }
            }
            $rows = @()
            $labels = @('a', 'b', 'c', 'd')
            for ($i = 0; $i -lt 4; $i++) { $rows += , @($labels[$i], [double]$values[$i]) }
            Set-Grid -Sheet $Sheet -Rows $rows
            $chart = Add-Chart -Sheet $Sheet -ChartType $XlPie -Source 'A1:B4' -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 1 -Points 4 -Name $Book
            $chart.HasTitle = $false
            $chart.HasLegend = $false
        }
        'geom-legend' {
            $names = if ($Page.Sheet -eq 'llong') {
                @('Series with a very long name indeed one', 'Series with a very long name indeed two', 'Series with a very long name indeed three')
            }
            else { @('S1', 'S2', 'S3') }
            Set-Grid -Sheet $Sheet -Rows @(
                @('', $names[0], $names[1], $names[2]),
                @('Alpha', 10, 20, 30),
                @('Beta', 40, 25, 15),
                @('Gamma', 30, 35, 20))
            $type = if ($Page.Sheet -eq 'lline') { $XlLineMarkers } else { $XlColumnClustered }
            # Series from the COLUMNS, so the legend carries the header row's names. A 4x4 block
            # is plotted series-in-rows by default, which puts Alpha/Beta/Gamma in the legend and
            # leaves `llong`'s long names on the category axis, where they measure nothing.
            $chart = Add-Chart -Sheet $Sheet -ChartType $type -Source 'A1:D4' -PlotByColumns -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 3 -Points 3 -Name $Book
            $chart.HasTitle = $false
            $chart.HasLegend = $true
            # XlLegendPosition: bottom -4107, corner 2, left -4131, right -4152, top -4160.
            $position = switch ($Page.Sheet) {
                'lr' { -4152 } 'll' { -4131 } 'lt' { -4160 } 'lb' { -4107 } 'ltr' { 2 }
                default { -4152 }   # lov, llong, lline: right
            }
            $chart.Legend.Position = $position
            if ($Page.Sheet -eq 'lov') { $chart.Legend.IncludeInLayout = $false }
        }
        'geom-markers' {
            Set-Grid -Sheet $Sheet -Rows (Add-Series -Count 8 -Points 4)
            $chart = Add-Chart -Sheet $Sheet -ChartType $XlLineMarkers -Source 'A1:I5' -PlotByColumns -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 8 -Points 4 -Name $Book
            $chart.HasLegend = $false
            foreach ($index in 1..$chart.SeriesCollection().Count) {
                $chart.SeriesCollection($index).MarkerStyle = $XlMarkerStyleAutomatic
            }
        }
        'geom-dateax' {
            # Row 30 onwards: BELOW Set-Sheet's print area. Excel paints the sheet's own cells and
            # then the chart over them, and a PDF keeps both -- so a cell that the chart covers is
            # still a text span inside the frame, at the sheet's font rather than the chart's. The
            # other books read their answer off paths and are unaffected; this one counts the
            # labels in a band, and an occluded cell in that band is an extra label.
            $rows = @()
            $rows += , @('when', 'value')
            $start = [DateTime]::new(2024, 1, 1)
            foreach ($i in 0..29) { $rows += , @($start.AddDays($i * 3), [double](10 + ($i * 7) % 23)) }
            Set-Grid -Sheet $Sheet -Rows $rows -FirstRow 30
            $chart = Add-Chart -Sheet $Sheet -ChartType $XlLine -Source 'A30:B60' -Width $Page.Width -Height $Page.Height
            Assert-Chart -Chart $chart -Series 1 -Points 30 -Name $Book
            $chart.HasLegend = $false
            # XlCategoryType: xlCategoryScale 2, xlTimeScale 3, xlAutomaticScale -4105. `dauto`
            # leaves Excel's own choice alone, which is half of what Open 8 asks.
            if ($Page.Sheet -eq 'dtime') { $chart.Axes($XlCategory).CategoryType = 3 }
            Write-Host ('    {0}: CategoryType resolved to {1}; TickLabelSpacing {2}; TickMarkSpacing {3}' -f $Page.Sheet,
                $chart.Axes($XlCategory).CategoryType,
                $(try { $chart.Axes($XlCategory).TickLabelSpacing } catch { '(refused)' }),
                $(try { $chart.Axes($XlCategory).TickMarkSpacing } catch { '(refused)' }))
        }
        default { throw "no authoring rule for book $Book" }
    }
}

function Invoke-StripArms {
    <#
        Open 1's core, and the same question asked of three more elements. Excel writes
        `c:overlap`, `c:gapWidth` and `c:majorTickMark` explicitly, so what those elements' ABSENCE
        means cannot be read off an authored file at all: strip each from the saved part, hand the
        package back to Excel, and export what Excel's own reader resolved. The style parts get the
        same treatment, because FS-05 §1 ignores them and the question "what does the chart look
        like without them" is the one that bears on §7's defaults.
    #>
    param([object] $Excel)

    # Which authored book each arm edits, and what it does to the chart part. `From`/`To` is a
    # REPLACEMENT rather than a removal for the two marker arms: `auto` is a spelling no modern
    # Excel writer emits (measured — `markup` shows it writes `circle` for every series, whatever
    # the object model was told), so the only way to ask what Excel DRAWS for it is to put it in
    # the file and hand the file back.
    $arms = @(
        @{ Name = 'strip-overlap'; Source = 'geom-bars'; Drop = @('<c:overlap val="-27"/>') }
        @{ Name = 'strip-gap'; Source = 'geom-bars'; Drop = @('<c:overlap val="-27"/>', '<c:gapWidth val="219"/>') }
        @{ Name = 'strip-tick'; Source = 'geom-bars'; Drop = @('<c:majorTickMark val="none"/>') }
        @{ Name = 'strip-legendpos'; Source = 'geom-bars'; Drop = @('<c:legendPos val="b"/>') }
        @{ Name = 'strip-style'; Source = 'geom-bars'; Drop = @(); Parts = $true }
        @{ Name = 'strip-symbol-auto'; Source = 'geom-markers'; Drop = @()
            From = '<c:symbol val="circle"/>'; To = '<c:symbol val="auto"/>'
        }
        @{ Name = 'strip-symbol-absent'; Source = 'geom-markers'; Drop = @('<c:symbol val="circle"/>') }
    )

    foreach ($arm in $arms) {
        $source = Join-Path $OutDir ('{0}{1}' -f $arm.Source, $BookExtension)
        if (-not (Test-Path $source)) { throw "$($arm.Source) must be authored before the strip arms run" }
        $target = Join-Path $OutDir ('{0}{1}' -f $arm.Name, $BookExtension)
        if (Test-Path $target) { Remove-Item -Force $target }
        Copy-Item -Path $source -Destination $target

        if ($arm.Drop.Count -gt 0 -or $arm.ContainsKey('From')) {
            $xml = Get-PartText -Package $target -Part 'xl/charts/chart1.xml'
            foreach ($fragment in $arm.Drop) {
                if ($xml -notlike "*$fragment*") { throw "$($arm.Name): '$fragment' is not in the authored part" }
                $xml = $xml.Replace($fragment, '')
            }
            if ($arm.ContainsKey('From')) {
                if ($xml -notlike "*$($arm.From)*") { throw "$($arm.Name): '$($arm.From)' is not in the authored part" }
                $xml = $xml.Replace($arm.From, $arm.To)
            }
            Set-PartText -Package $target -Part 'xl/charts/chart1.xml' -Text $xml
        }
        if ($arm.ContainsKey('Parts')) {
            # The style and colour parts, with the chart's relationships to them, removed whole.
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $zip = [IO.Compression.ZipFile]::Open($target, 'Update')
            try {
                $dropped = @()
                foreach ($entry in @($zip.Entries)) {
                    if ($entry.FullName -match 'charts/(style|colors)\d*\.xml$') { $dropped += $entry.FullName; $entry.Delete() }
                }
                Write-Host ('    strip-style: removed {0}' -f ($dropped -join ', '))
            }
            finally { $zip.Dispose() }
            $rels = Get-PartText -Package $target -Part 'xl/charts/_rels/chart1.xml.rels'
            $rels = [regex]::Replace($rels, '<Relationship[^>]*Target="(style|colors)\d*\.xml"[^>]*/>', '')
            Set-PartText -Package $target -Part 'xl/charts/_rels/chart1.xml.rels' -Text $rels
            $types = Get-PartText -Package $target -Part '[Content_Types].xml'
            $types = [regex]::Replace($types, '<Override[^>]*PartName="/xl/charts/(style|colors)\d*\.xml"[^>]*/>', '')
            Set-PartText -Package $target -Part '[Content_Types].xml' -Text $types
        }

        $workbook = Open-Book -Excel $Excel -Path $target
        $object = $workbook.Worksheets.Item(1).ChartObjects(1)
        $chart = $object.Chart
        $shapeWidth = [double]$object.Width
        $shapeHeight = [double]$object.Height
        # What Excel's own READER resolved the absent (or replaced) element to, before anything is
        # drawn. Where the object model has a number for it, it is the second path on the answer.
        if ($arm.Source -eq 'geom-bars') {
            Write-Host ('  {0}: Excel resolved GapWidth={1} Overlap={2} MajorTickMark(cat)={3} LegendPos={4}' -f $arm.Name,
                $chart.ChartGroups(1).GapWidth, $chart.ChartGroups(1).Overlap,
                $chart.Axes($XlCategory).MajorTickMark, $(if ($chart.HasLegend) { $chart.Legend.Position } else { '(no legend)' }))
        }
        else {
            $styles = @(1..$chart.SeriesCollection().Count | ForEach-Object { $chart.SeriesCollection($_).MarkerStyle })
            $sizes = @(1..$chart.SeriesCollection().Count | ForEach-Object { $chart.SeriesCollection($_).MarkerSize })
            Write-Host ('  {0}: Excel resolved MarkerStyle per series = {1}; MarkerSize = {2}' -f $arm.Name,
                ($styles -join ','), (($sizes | Select-Object -Unique) -join ','))
        }
        $pdf = Export-Book -Workbook $workbook -Name $arm.Name
        $workbook.Close($false)
        Export-Primitives -Pdf $pdf -Name $arm.Name | Out-Null

        $page = if ($arm.Source -eq 'geom-bars') { @{ Sheet = 'bars'; Width = 360; Height = 216; Note = $arm.Name } }
        else { @{ Sheet = 'auto8'; Width = 460; Height = 300; Note = $arm.Name } }
        $page.ShapeWidth = $shapeWidth
        $page.ShapeHeight = $shapeHeight
        @{ Name = $arm.Name; Pages = @($page) } |
            ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $OutDir "$($arm.Name).plan.json") -Encoding utf8
    }
}

# ---------------------------------------------------------------------------------------------
# The measurements themselves — one function per Open row, over the primitives of one page
# ---------------------------------------------------------------------------------------------

function Get-PlotLines {
    <# The gridline/axis-line strokes of a page: two-point figures, with their colour and width. #>
    param($Primitives)

    $lines = @()
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path' -or -not $primitive.Stroke -or $primitive.Stroke -eq '#00000000') { continue }
        foreach ($figure in $primitive.Figures) {
            if ($figure.Commands -ne 'ML') { continue }
            $lines += [pscustomobject]@{
                X1 = $figure.Points[0].X; Y1 = $figure.Points[0].Y
                X2 = $figure.Points[1].X; Y2 = $figure.Points[1].Y
                Colour = $primitive.Stroke; Thickness = $primitive.Thickness
                Horizontal = [Math]::Abs($figure.Points[0].Y - $figure.Points[1].Y) -lt 0.05
                Vertical = [Math]::Abs($figure.Points[0].X - $figure.Points[1].X) -lt 0.05
            }
        }
    }
    , @($lines)
}

function Get-PlotRect {
    <#
        The plot rectangle, from the gridlines and the axis line: the horizontal rules span it
        exactly, so their extremes are its edges. Returned so that a measurement of the PLOT can
        exclude the legend, whose swatches are rectangles of exactly the shape a bar has.
    #>
    param($Primitives, $Frame)

    $lines = Get-PlotLines -Primitives $Primitives
    # A gridline spans the plot; a line-family LEGEND SAMPLE is a horizontal two-point stroke too,
    # and counting it stretches the plot rectangle out to the legend -- measured, it put the plot's
    # right edge exactly on the end of the legend's first sample.
    $minimum = if ($Frame) { $Frame.Width * 0.3 } else { 0.0 }
    $horizontal = @($lines | Where-Object { $_.Horizontal -and [Math]::Abs($_.X2 - $_.X1) -ge $minimum })
    if ($horizontal.Count -eq 0) { return $null }
    $left = ($horizontal | Measure-Object -Property X1 -Minimum).Minimum
    $right = ($horizontal | Measure-Object -Property X2 -Maximum).Maximum
    [pscustomobject]@{
        Left = $left
        Right = $right
        Top = ($horizontal | Measure-Object -Property Y1 -Minimum).Minimum
        Bottom = ($horizontal | Measure-Object -Property Y1 -Maximum).Maximum
        Width = $right - $left
        Rules = $horizontal.Count
    }
}

function Get-SeriesRectangles {
    <# Every filled rectangle inside the frame that is not the chart-area or plot-area fill. #>
    param($Primitives, $Frame)

    $all = Get-Rectangles -Primitives $Primitives
    , @($all | Where-Object {
            $_.Fill -and $_.Fill -ne '#FFFFFFFF' -and $_.Fill -notmatch '^#00' -and
            $_.Left -ge $Frame.Left - 0.5 -and $_.Right -le $Frame.Right + 0.5 -and
            $_.Top -ge $Frame.Top - 0.5 -and $_.Bottom -le $Frame.Bottom + 0.5
        })
}

function Measure-Constants {
    <#
        §4 step 1, §5's tick/gridline rules and §7's whole constant list, read off one ordinary
        chart: the chart-area border, the plot rectangle, gridline colour and width, axis line
        colour and width, tick marks, and every distinct text size/colour on the page.
    #>
    param($Primitives, $Frame, [string] $Label)

    Write-Host "  [$Label] §4/§7 constants as drawn"
    $border = @($Primitives | Where-Object {
            $_.Kind -eq 'Path' -and $_.Stroke -and $_.Figures.Count -ge 1 -and
            [Math]::Abs($_.Figures[0].Left - $Frame.Left) -lt 1.0 -and
            [Math]::Abs($_.Figures[0].Right - $Frame.Right) -lt 1.0 -and
            [Math]::Abs($_.Figures[0].Top - $Frame.Top) -lt 1.0
        })
    if ($border.Count -eq 0) { Write-Host '    chart border: no stroked path on the frame rectangle' }
    foreach ($stroke in $border) {
        Write-Host ('    chart border: Stroke={0} thickness={1} pt' -f $stroke.Stroke, (Format-Number $stroke.Thickness))
    }

    $lines = Get-PlotLines -Primitives $Primitives
    $horizontal = @($lines | Where-Object { $_.Horizontal })
    $vertical = @($lines | Where-Object { $_.Vertical })
    foreach ($group in ($lines | Group-Object { '{0}|{1}' -f $_.Colour, (Format-Number $_.Thickness) })) {
        Write-Host ('    lines: colour/width {0} x{1}' -f $group.Name, $group.Count)
    }
    if ($horizontal.Count -gt 0) {
        $plotLeft = ($horizontal | Measure-Object -Property X1 -Minimum).Minimum
        $plotRight = ($horizontal | Measure-Object -Property X2 -Maximum).Maximum
        $plotTop = ($horizontal | Measure-Object -Property Y1 -Minimum).Minimum
        $plotBottom = ($horizontal | Measure-Object -Property Y1 -Maximum).Maximum
        Write-Host ('    plot from horizontal rules: x {0}..{1} y {2}..{3} (w {4} h {5})' -f
            (Format-Number $plotLeft), (Format-Number $plotRight), (Format-Number $plotTop),
            (Format-Number $plotBottom), (Format-Number ($plotRight - $plotLeft)), (Format-Number ($plotBottom - $plotTop)))
        Write-Host ('    plot inset from frame: left {0} right {1} top {2} bottom {3}' -f
            (Format-Number ($plotLeft - $Frame.Left)), (Format-Number ($Frame.Right - $plotRight)),
            (Format-Number ($plotTop - $Frame.Top)), (Format-Number ($Frame.Bottom - $plotBottom)))
        $spacings = @()
        $sorted = @($horizontal | Sort-Object Y1)
        for ($i = 1; $i -lt $sorted.Count; $i++) { $spacings += [Math]::Round($sorted[$i].Y1 - $sorted[$i - 1].Y1, 2) }
        Write-Host ('    horizontal rule count {0}, spacings {1}' -f $sorted.Count, (($spacings | Select-Object -Unique) -join ', '))
    }
    if ($vertical.Count -gt 0) {
        $lengths = @($vertical | ForEach-Object { [Math]::Round([Math]::Abs($_.Y2 - $_.Y1), 2) } | Select-Object -Unique)
        Write-Host ('    vertical rules: {0}, lengths {1}' -f $vertical.Count, ($lengths -join ', '))
    }

    # Inside the frame only: the sheet's own cell text is on the same page, at the same font names,
    # and the chart's category labels repeat its strings.
    $inside = @($Primitives | Where-Object {
            $_.Kind -eq 'Glyphs' -and $_.Left -ge $Frame.Left - 1 -and $_.Right -le $Frame.Right + 1 -and
            $_.Top -ge $Frame.Top - 1 -and $_.Bottom -le $Frame.Bottom + 1
        })
    foreach ($group in ($inside | Group-Object { '{0} pt {1}' -f (Format-Number $_.EmSize), $_.Fill })) {
        $sample = @($group.Group | Select-Object -First 5 -ExpandProperty Text)
        Write-Host ('    text: {0} x{1}  e.g. {2}' -f $group.Name, $group.Count, ($sample -join ' / '))
    }
}

function Measure-Bars {
    <# Open 1: the bar grid Excel drew, and the (overlap, gapWidth) that §3.1's formulas fit it with. #>
    param($Primitives, $Frame, [string] $Label)

    # Assigned first and filtered second, never piped straight out of Get-SeriesRectangles: that
    # function returns `, @(...)` so a single-element result survives, and a pipeline reads the
    # wrapper as ONE item whose .Width is an array. Measured — it silently yields one "bar".
    $candidates = Get-SeriesRectangles -Primitives $Primitives -Frame $Frame
    $plot = Get-PlotRect -Primitives $Primitives -Frame $Frame
    if ($null -eq $plot) { Write-Host "  [$Label] no plot rectangle"; return }
    # Inside the plot only. A legend swatch is a filled rectangle of exactly a bar's shape, and
    # including one shifts the mean bar width and the series step -- measured, it turned a
    # -27% overlap into -46%.
    $bars = @($candidates | Where-Object {
            $_.Width -lt $Frame.Width / 4 -and
            $_.Left -ge $plot.Left - 0.5 -and $_.Right -le $plot.Right + 0.5 -and
            $_.Top -ge $plot.Top - 0.5 -and $_.Bottom -le $plot.Bottom + 0.5
        } | Sort-Object Left)
    if ($bars.Count -eq 0) { Write-Host "  [$Label] no bars"; return }

    $series = @($bars | Group-Object Fill | Sort-Object { ($_.Group | Measure-Object -Property Left -Minimum).Minimum })
    $m = $series.Count
    Write-Host ("  [$Label] {0} bars in {1} series" -f $bars.Count, $m)
    foreach ($group in $series) {
        $widths = @($group.Group | ForEach-Object { [Math]::Round($_.Width, 2) } | Select-Object -Unique)
        $lefts = @($group.Group | Sort-Object Left | ForEach-Object { [Math]::Round($_.Left, 2) })
        Write-Host ('    {0}: widths {1}; lefts {2}' -f $group.Name, ($widths -join '/'), ($lefts -join ' '))
    }

    $first = @($bars | Select-Object -First $m)
    $b = ($bars | Measure-Object -Property Width -Average).Average
    $step = if ($m -gt 1) { $first[1].Left - $first[0].Left } else { [double]::NaN }
    $slot = if ($bars.Count -gt $m) { $bars[$m].Left - $bars[0].Left } else { [double]::NaN }
    Write-Host ('    mean bar width b = {0} pt; series step = {1} pt; slot S = {2} pt' -f
        (Format-Number $b 3), (Format-Number $step 3), (Format-Number $slot 3))
    if ($m -gt 1 -and -not [double]::IsNaN($slot)) {
        $overlap = 1.0 - $step / $b
        $group = $slot / $b - ($m - ($m - 1) * $overlap)
        Write-Host ('    §3.1 fit: overlap o = {0} ({1}%), gapWidth g = {2} ({3}%)' -f
            (Format-Number $overlap 4), [Math]::Round($overlap * 100), (Format-Number $group 4), [Math]::Round($group * 100))
    }
}

function Measure-Cycle {
    <#
        Open 3: the colour of every series as DRAWN.

        Series order is DOCUMENT order, not a geometric sort. FS-05 §4.7 has the paint order be
        the series order, and the reader hands the paths back in the order the content stream
        painted them, so the nth polyline is the nth series. Sorting by a coordinate instead --
        which an earlier round of this driver did -- orders them by their first value and
        scrambles the cycle the row exists to read.
    #>
    param($Primitives, $Frame, [string] $Label)

    $strokes = @()
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path' -or -not $primitive.Stroke -or $primitive.Stroke -eq '#00000000') { continue }
        foreach ($figure in $primitive.Figures) {
            if ($figure.Commands -notmatch '^ML+$' -or $figure.Points.Count -lt 3) { continue }
            $strokes += [pscustomobject]@{
                Colour = $primitive.Stroke; Thickness = $primitive.Thickness
                Y = $figure.Points[0].Y; X = $figure.Points[0].X
            }
        }
    }
    Write-Host ("  [$Label] {0} polyline(s) drawn, in paint order" -f $strokes.Count)
    $index = 0
    foreach ($stroke in $strokes) {
        $index++
        $base = if ($index -gt 6) { $strokes[($index - 1) % 6].Colour } else { '(base)' }
        Write-Host ('    series {0,2}: {1}  width {2} pt   base {3}' -f $index, $stroke.Colour,
            (Format-Number $stroke.Thickness), $base)
    }
}

function Measure-Pie {
    <#
        Open 4: radius, centre and sweep of every slice, against the frame.

        A PDF has no arc operator, so there is no radius to read: a slice is a fan of cubic
        Beziers hung between two straight edges that meet at the centre. The centre is therefore
        the ONE point every slice figure shares — taken as the mean of the per-slice corner rather
        than assumed to be the plot centre — and the radius is the distance from it to each
        on-curve point of the fan. Quoting the spread of those distances is what makes the number
        a measurement of a circle rather than of one sampled point.
    #>
    param($Primitives, $Frame, [string] $Label)

    $slices = @()
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path') { continue }
        foreach ($figure in $primitive.Figures) {
            if ($figure.Commands -notmatch 'C') { continue }
            if ($figure.Right - $figure.Left -lt 14 -or $figure.Bottom - $figure.Top -lt 14) { continue }

            # The corner is the vertex the two straight edges meet at: the point of the figure
            # that is furthest from the centroid of its on-curve points is on the rim, so take
            # instead the point that appears where a 'C' run starts and ends — the first point of
            # the figure for a slice Excel opens at the centre.
            # A wedge is `M C+ L L`: it starts ON THE RIM, sweeps the arc as cubics, runs straight
            # in to the centre and straight back out to the start. So the on-curve vertices are
            # rim, rim, ..., rim, CENTRE, start-again -- and the centre is the one after the last
            # curve, not the first point of the figure. Taking Points[0] for it, which an earlier
            # round of this driver did, measures the chord from one rim point to the others and
            # the spread below is what catches it.
            if ($figure.Commands -notmatch '^MC+L{1,2}Z?$') { continue }
            $onCurve = @()
            $index = 0
            foreach ($command in $figure.Commands.ToCharArray()) {
                switch ($command) {
                    'M' { $onCurve += $figure.Points[0]; $index = 1 }
                    'C' { $onCurve += $figure.Points[$index + 2]; $index += 3 }
                    'L' { $onCurve += $figure.Points[$index]; $index += 1 }
                }
            }
            $curves = @($figure.Commands.ToCharArray() | Where-Object { $_ -eq 'C' }).Count
            if ($onCurve.Count -lt $curves + 2) { continue }
            $corner = $onCurve[$curves + 1]
            $rim = @($onCurve[0..$curves])
            $radii = @($rim | ForEach-Object {
                    [Math]::Sqrt([Math]::Pow($_.X - $corner.X, 2) + [Math]::Pow($_.Y - $corner.Y, 2))
                })
            $statistics = $radii | Measure-Object -Average -Minimum -Maximum

            # Clockwise degrees from 12 o'clock, which is how §3.3 states firstSliceAng and the
            # sweep. y runs downward, so the screen angle is atan2(dx, -dy).
            $angles = @($rim | ForEach-Object {
                    $degrees = [Math]::Atan2($_.X - $corner.X, $corner.Y - $_.Y) * 180.0 / [Math]::PI
                    if ($degrees -lt -0.0001) { $degrees + 360.0 } else { $degrees }
                })
            $slices += [pscustomobject]@{
                Fill = $primitive.Fill
                Radius = $statistics.Average
                Spread = $statistics.Maximum - $statistics.Minimum
                Corner = $corner
                Curves = $curves
                From = $angles[0]
                To = $angles[$angles.Count - 1]
                Commands = $figure.Commands
            }
        }
    }
    Write-Host ("  [$Label] {0} slice figure(s); frame {1} x {2} pt at ({3}, {4})" -f $slices.Count,
        (Format-Number $Frame.Width), (Format-Number $Frame.Height),
        (Format-Number $Frame.Left), (Format-Number $Frame.Top))
    foreach ($slice in $slices) {
        $sweep = $slice.To - $slice.From
        if ($sweep -lt 0) { $sweep += 360.0 }
        Write-Host ('    fill {0} {1} radius {2} pt (spread {3}) centre ({4}, {5}) from {6} deg to {7} deg = sweep {8} deg' -f
            $slice.Fill, $slice.Commands, (Format-Number $slice.Radius 3), (Format-Number $slice.Spread 4),
            (Format-Number $slice.Corner.X 2), (Format-Number $slice.Corner.Y 2),
            (Format-Number $slice.From 2), (Format-Number $slice.To 2), (Format-Number $sweep 2))
    }
    if ($slices.Count -gt 0) {
        $radius = ($slices | Measure-Object -Property Radius -Average).Average
        $minimum = [Math]::Min($Frame.Width, $Frame.Height)
        $centreX = ($slices | ForEach-Object { $_.Corner.X } | Measure-Object -Average).Average
        $centreY = ($slices | ForEach-Object { $_.Corner.Y } | Measure-Object -Average).Average
        Write-Host ('    mean radius {0} pt = {1} x min(frameW, frameH) = {2} x frameH' -f
            (Format-Number $radius 3), (Format-Number ($radius / $minimum) 4),
            (Format-Number ($radius / $Frame.Height) 4))
        Write-Host ('    centre ({0}, {1}) = frame + ({2}, {3}) = ({4}, {5}) of the frame' -f
            (Format-Number $centreX), (Format-Number $centreY),
            (Format-Number ($centreX - $Frame.Left)), (Format-Number ($centreY - $Frame.Top)),
            (Format-Number (($centreX - $Frame.Left) / $Frame.Width) 4),
            (Format-Number (($centreY - $Frame.Top) / $Frame.Height) 4))
    }
}

function Measure-Legend {
    <# Open 7: the swatch, the gaps, the band the legend reserves, and what long names do. #>
    param($Primitives, $Frame, [string] $Label)

    $glyphs = @($Primitives | Where-Object { $_.Kind -eq 'Glyphs' })
    $candidates = Get-SeriesRectangles -Primitives $Primitives -Frame $Frame
    $swatches = @($candidates | Where-Object { $_.Width -le 20 -and $_.Height -le 20 } | Sort-Object Top, Left)
    Write-Host ("  [$Label] {0} legend-sized swatch(es)" -f $swatches.Count)
    $entryTexts = @()
    foreach ($swatch in $swatches) {
        $right = $swatch.Right
        $text = @($glyphs | Where-Object {
                $_.Left -ge $right - 1 -and $_.Left -lt $right + 40 -and
                $_.Y -ge $swatch.Top - 3 -and $_.Y -le $swatch.Bottom + 6
            } | Sort-Object Left | Select-Object -First 1)
        $gap = if ($text.Count -gt 0) { Format-Number ($text[0].Left - $right) 2 } else { 'n/a' }
        $label = if ($text.Count -gt 0) { $text[0].Text } else { '(no text found)' }
        if ($text.Count -gt 0) { $entryTexts += $text[0] }
        Write-Host ('    swatch {0} x {1} pt at ({2}, {3}) fill {4}; text gap {5} pt; text "{6}" spans x {7}..{8}' -f
            (Format-Number $swatch.Width), (Format-Number $swatch.Height), (Format-Number $swatch.Left),
            (Format-Number $swatch.Top), $swatch.Fill, $gap, $label,
            $(if ($text.Count -gt 0) { Format-Number $text[0].Left } else { '-' }),
            $(if ($text.Count -gt 0) { Format-Number $text[0].Right } else { '-' }))
    }
    if ($swatches.Count -gt 1) {
        $rows = @($swatches | Sort-Object Top)
        $pitch = @()
        for ($i = 1; $i -lt $rows.Count; $i++) { $pitch += [Math]::Round($rows[$i].Top - $rows[$i - 1].Top, 2) }
        $columns = @($swatches | Sort-Object Left)
        $stride = @()
        for ($i = 1; $i -lt $columns.Count; $i++) { $stride += [Math]::Round($columns[$i].Left - $columns[$i - 1].Left, 2) }
        Write-Host ('    row pitch {0}; column stride {1}' -f (($pitch | Select-Object -Unique) -join ','), (($stride | Select-Object -Unique) -join ','))
        # The box from the swatches and THEIR OWN texts, not from every glyph on the page: an axis
        # label is a glyph too, and taking the page maximum reports the plot's right edge as the
        # legend's.
        $textRight = if ($entryTexts.Count -gt 0) { ($entryTexts | Measure-Object -Property Right -Maximum).Maximum }
        else { ($swatches | Measure-Object -Property Right -Maximum).Maximum }
        Write-Host ('    legend box: x {0}..{1} y {2}..{3}  (frame right edge {4})' -f
            (Format-Number ($swatches | Measure-Object -Property Left -Minimum).Minimum),
            (Format-Number $textRight),
            (Format-Number ($swatches | Measure-Object -Property Top -Minimum).Minimum),
            (Format-Number ($swatches | Measure-Object -Property Bottom -Maximum).Maximum),
            (Format-Number $Frame.Right))
    }
    # §9 gives the line/scatter families a horizontal line sample with the marker centred on it
    # instead of a filled square, so a page of that family has no swatch at all to find above.
    $plot = Get-PlotRect -Primitives $Primitives -Frame $Frame
    if ($null -ne $plot) {
        $allLines = Get-PlotLines -Primitives $Primitives
        $samples = @($allLines | Where-Object {
                $_.Horizontal -and $_.Colour -ne '#FFD9D9D9' -and
                [Math]::Abs($_.X2 - $_.X1) -lt 30 -and [Math]::Abs($_.X2 - $_.X1) -gt 1 -and
                ($_.X1 -gt $plot.Right + 0.5 -or $_.X2 -lt $plot.Left - 0.5 -or
                 $_.Y1 -gt $plot.Bottom + 0.5 -or $_.Y1 -lt $plot.Top - 0.5)
            } | Sort-Object Y1, X1)
        if ($samples.Count -gt 0) {
            Write-Host ('    {0} line sample(s) outside the plot:' -f $samples.Count)
            foreach ($sample in $samples) {
                $text = @($glyphs | Where-Object { $_.Left -ge $sample.X2 - 1 -and [Math]::Abs($_.Y - $sample.Y1) -lt 8 } |
                    Sort-Object Left | Select-Object -First 1)
                Write-Host ('      length {0} pt at ({1}, {2}) colour {3} width {4}; text gap {5} pt; text "{6}"' -f
                    (Format-Number ($sample.X2 - $sample.X1)), (Format-Number $sample.X1), (Format-Number $sample.Y1),
                    $sample.Colour, (Format-Number $sample.Thickness),
                    $(if ($text.Count -gt 0) { Format-Number ($text[0].Left - $sample.X2) } else { 'n/a' }),
                    $(if ($text.Count -gt 0) { $text[0].Text } else { '(none)' }))
            }
        }
    }

    if ($null -ne $plot) {
        Write-Host ('    plot: x {0}..{1} y {2}..{3}; frame x {4}..{5} y {6}..{7}' -f
            (Format-Number $plot.Left), (Format-Number $plot.Right),
            (Format-Number $plot.Top), (Format-Number $plot.Bottom),
            (Format-Number $Frame.Left), (Format-Number $Frame.Right),
            (Format-Number $Frame.Top), (Format-Number $Frame.Bottom))
    }
}

function Measure-Markers {
    <#
        Open 2: the shape Excel draws for each series' `auto` marker. A marker is a small closed
        figure; the command string separates a 4-Bézier circle from a 4-line square or a 3-line
        triangle, and the size is the figure's bounding box.
    #>
    param($Primitives, $Frame, [string] $Label)

    # max(w, h) rather than both: a `plus` arm and a `dash` are axis-aligned, so one of their two
    # bounding-box dimensions is ZERO and a min-size filter drops exactly the marker shapes this
    # row exists to tell apart. Measured -- it hid the plus and the dash entirely.
    $markers = @()
    $order = 0
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path') { continue }
        $order++
        foreach ($figure in $primitive.Figures) {
            $width = $figure.Right - $figure.Left
            $height = $figure.Bottom - $figure.Top
            $extent = [Math]::Max($width, $height)
            if ($extent -gt 14 -or $extent -lt 1) { continue }
            $markers += [pscustomobject]@{
                Fill = $primitive.Fill; Stroke = $primitive.Stroke; Thickness = $primitive.Thickness
                Commands = $figure.Commands; Width = $width; Height = $height
                Order = $order; X = $figure.Left; Y = $figure.Top
            }
        }
    }
    Write-Host ("  [$Label] {0} marker-sized figure(s), grouped by series colour in paint order" -f $markers.Count)

    # One group per series: the marker carries the series colour, and paint order is series order.
    $index = 0
    foreach ($group in ($markers | Group-Object Fill | Sort-Object { ($_.Group | Measure-Object -Property Order -Minimum).Minimum })) {
        $index++
        $shapes = @($group.Group | Group-Object Commands | Sort-Object Name |
            ForEach-Object { '{0}x{1}' -f $_.Count, $_.Name })
        $sizes = @($group.Group | ForEach-Object { '{0}x{1}' -f (Format-Number $_.Width), (Format-Number $_.Height) } |
            Select-Object -Unique)
        Write-Host ('    series {0,2}: fill {1} stroke {2} pen {3}  figures {4}  bbox {5}' -f $index,
            $group.Name, $group.Group[0].Stroke, (Format-Number $group.Group[0].Thickness),
            ($shapes -join ' '), ($sizes -join ' '))
    }
}

function Measure-Labels {
    <#
        Open 8: how many of n category labels Excel actually DRAWS, and which ones. The band below
        the plot is where §5 puts them; every span there is reported in x order, so the skip is
        read off the sequence rather than inferred from a count.
    #>
    param($Primitives, $Frame, [string] $Label)

    $plot = Get-PlotRect -Primitives $Primitives -Frame $Frame
    if ($null -eq $plot) { Write-Host "  [$Label] no plot rectangle"; return }
    $band = @($Primitives | Where-Object {
            $_.Kind -eq 'Glyphs' -and $_.Top -ge $plot.Bottom - 1 -and $_.Bottom -le $Frame.Bottom + 1
        } | Sort-Object Left)

    # Outlines, not text, when the labels are angled: Excel's fixed-format writer converts ROTATED
    # chart text to glyph paths, so an angled axis carries no spans at all. Counting the paths in
    # the band and clustering them by x is what recovers the label count; the STRINGS come off the
    # raster this run also wrote, and the record says so for that row rather than quoting a span.
    $outlines = @()
    foreach ($primitive in $Primitives) {
        if ($primitive.Kind -ne 'Path') { continue }
        foreach ($figure in $primitive.Figures) {
            if ($figure.Top -lt $plot.Bottom - 1 -or $figure.Bottom -gt $Frame.Bottom + 1) { continue }
            if ($figure.Right - $figure.Left -gt 20) { continue }
            $outlines += $figure
        }
    }
    $clusters = 0
    $previousRight = [double]::NegativeInfinity
    foreach ($figure in @($outlines | Sort-Object Left)) {
        if ($figure.Left -gt $previousRight + 3.0) { $clusters++ }
        if ($figure.Right -gt $previousRight) { $previousRight = $figure.Right }
    }
    Write-Host ("  [$Label] {0} label span(s) and {1} glyph-outline path(s) in {2} cluster(s) in the category band; plot x {3}..{4} ({5} pt wide)" -f
        $band.Count, $outlines.Count, $clusters,
        (Format-Number $plot.Left), (Format-Number $plot.Right), (Format-Number $plot.Width))
    if ($outlines.Count -gt 0 -and $band.Count -eq 0) {
        Write-Host ('    the labels are glyph OUTLINES, not text: read their strings off {0}.page*.png' -f $Label.Split('/')[0])
    }
    if ($band.Count -eq 0) { return }
    $pitch = @()
    for ($i = 1; $i -lt $band.Count; $i++) { $pitch += [Math]::Round($band[$i].Left - $band[$i - 1].Left, 2) }
    Write-Host ('    texts: {0}' -f (@($band | ForEach-Object { $_.Text }) -join ' | '))
    Write-Host ('    label pitch: {0}; widest label {1} pt at {2} pt' -f
        (($pitch | Select-Object -Unique) -join ', '),
        (Format-Number (($band | ForEach-Object { $_.Right - $_.Left } | Measure-Object -Maximum).Maximum)),
        (Format-Number $band[0].EmSize))
    $vertical = @(Get-PlotLines -Primitives $Primitives | Where-Object { $_.Vertical })
    Write-Host ('    vertical rules (ticks) below the plot: {0}' -f
        @($vertical | Where-Object { $_.Y1 -ge $plot.Bottom - 1 -or $_.Y2 -ge $plot.Bottom - 1 }).Count)
}

function Invoke-Analysis {
    <# One page of one book → the measurement its book exists for. #>
    param([string] $Book, $Page, $PageDump, [int] $Index)

    $primitives = ConvertTo-Primitives -Page $PageDump
    $frame = Get-ChartFrame -Primitives $primitives
    $label = '{0}/{1}' -f $Book, $Page.Sheet
    Show-Frame -Frame $frame -Page $Page -Name $label
    Add-Control -Primitives $primitives -Frame $frame -Name $label

    switch -Wildcard ($Book) {
        'geom-bars' { Measure-Constants -Primitives $primitives -Frame $frame -Label $label; Measure-Bars -Primitives $primitives -Frame $frame -Label $label; break }
        'strip-symbol-*' { Measure-Markers -Primitives $primitives -Frame $frame -Label $label; break }
        'strip-*' { Measure-Constants -Primitives $primitives -Frame $frame -Label $label; Measure-Bars -Primitives $primitives -Frame $frame -Label $label; break }
        'geom-cycle18' { Measure-Cycle -Primitives $primitives -Frame $frame -Label $label; break }
        'geom-pie' { Measure-Pie -Primitives $primitives -Frame $frame -Label $label; break }
        'geom-legend' { Measure-Legend -Primitives $primitives -Frame $frame -Label $label; break }
        'geom-markers' { Measure-Markers -Primitives $primitives -Frame $frame -Label $label; Measure-Cycle -Primitives $primitives -Frame $frame -Label $label; break }
        'geom-dateax' { Measure-Labels -Primitives $primitives -Frame $frame -Label $label; break }
        default { Measure-Constants -Primitives $primitives -Frame $frame -Label $label }
    }
}

function Invoke-Measure {
    <# Every plan in the output directory, re-measured from its primitive dump. No Excel. #>
    $plans = @(Get-ChildItem -Path $OutDir -Filter '*.plan.json' | Sort-Object Name)
    if ($plans.Count -eq 0) { throw "no *.plan.json in $OutDir — run -Verb geometry first" }
    foreach ($file in $plans) {
        $plan = Get-Content -Raw -Path $file.FullName | ConvertFrom-Json
        $dumpPath = Join-Path $OutDir ('{0}.primitives.json' -f $plan.Name)
        if (-not (Test-Path $dumpPath)) { Write-Warning "missing dump $dumpPath"; continue }
        $dump = Get-Content -Raw -Path $dumpPath | ConvertFrom-Json
        if ($dump.pages.Count -ne $plan.Pages.Count) {
            throw (("{0}: the export has {1} page(s) and the plan {2}. A chart spilled onto a " +
                    "second page; the print area no longer frames one chart per page.") -f $plan.Name,
                $dump.pages.Count, $plan.Pages.Count)
        }
        $index = 0
        foreach ($page in $plan.Pages) {
            Invoke-Analysis -Book $plan.Name -Page $page -PageDump $dump.pages[$index] -Index ($index + 1)
            $index++
        }
    }
    Assert-Unscaled
}

function Invoke-Geometry {
    Invoke-GeometryAuthor
    Invoke-Measure
}

# ---------------------------------------------------------------------------------------------
# model — Excel's own resolved numbers
# ---------------------------------------------------------------------------------------------

function Get-NextLadderUnit {
    <# The next {1,2,5} x 10^k unit above $Unit. #>
    param([double] $Unit)

    $k = [Math]::Floor([Math]::Round([Math]::Log10($Unit), 10))
    $lead = [Math]::Round($Unit / [Math]::Pow(10, $k), 6)
    if ($lead -le 1) { return 2 * [Math]::Pow(10, $k) }
    if ($lead -le 2) { return 5 * [Math]::Pow(10, $k) }
    return [Math]::Pow(10, $k + 1)
}

function Get-PreviousLadderUnit {
    <# The next {1,2,5} x 10^k unit below $Unit — step 7's lower clause as §5 stood. #>
    param([double] $Unit)

    $k = [Math]::Floor([Math]::Round([Math]::Log10($Unit), 10))
    $lead = [Math]::Round($Unit / [Math]::Pow(10, $k), 6)
    if ($lead -ge 5) { return 2 * [Math]::Pow(10, $k) }
    if ($lead -ge 2) { return [Math]::Pow(10, $k) }
    return 5 * [Math]::Pow(10, $k - 1)
}

function Get-SnappedRange {
    <# FS-05 §5 step 6. #>
    param([double] $Min, [double] $Max, [double] $Unit)

    $low = [Math]::Floor([Math]::Round($Min / $Unit, 9)) * $Unit
    $high = [Math]::Ceiling([Math]::Round($Max / $Unit, 9)) * $Unit
    [pscustomobject]@{
        Min = $low
        Max = $high
        Divisions = [int][Math]::Round(($high - $low) / $Unit)
    }
}

function Get-Fs05Scale {
    <#
        FS-05 §5 steps 1-7, TRANSCRIBED from the section as this run amends it. Its only purpose is
        to be compared with what Excel chose, row by row, in the table below — so the record's replay
        is a comparison between the written rule and the measurement rather than an appeal to either.
        A reader checking that claim reads this function against §5 and the printed table against
        Excel.

        The two defaults are the two edits this run makes to §5, and both are parameters so that the
        section BEFORE the edit can be replayed against the same readings rather than argued about:

          -Divisor 5        step 5 as it stood. Ten is the amendment.
          -IncludeZero:$false   step 3 withheld, which for the line and scatter families is §5 as it
                            stood ("bar/column/area only"). Passing $true for every family is the
                            amendment.
          -PadOverRawSpan   step 4's fraction taken over the span BEFORE step 3 pulled an end to
                            zero. The steps are numbered, so this is not a reading §5 offers — but
                            step 4's own worked example was written from it, and the only way to say
                            which order the rig measured is to run both.

        Step 7's lower clause is transcribed as it stood, and `Lowered` reports whether it fired:
        the section drops it on the ground that the divisor of ten makes it unreachable, and that is
        a claim this function measures rather than assumes.
    #>
    param(
        [double[]] $Values,
        [double] $Divisor = 10.0,
        [bool] $IncludeZero = $true,
        [switch] $PadOverRawSpan)

    $dataMin = ($Values | Measure-Object -Minimum).Minimum
    $dataMax = ($Values | Measure-Object -Maximum).Maximum

    # 1 — no data to span.
    if ($dataMin -eq 0 -and $dataMax -eq 0) {
        return [pscustomobject]@{ Min = 0.0; Max = 1.0; Unit = 0.1; Divisions = 10; Lowered = $false }
    }
    # 2 — a single repeated value expands to zero.
    if ($dataMin -eq $dataMax) {
        $only = $dataMin
        $dataMin = [Math]::Min(0.0, $only)
        $dataMax = [Math]::Max(0.0, $only)
    }
    $preZeroSpan = $dataMax - $dataMin
    # 3 — include zero.
    if ($IncludeZero) {
        if ($dataMin -gt 0) { $dataMin = 0.0 }
        if ($dataMax -lt 0) { $dataMax = 0.0 }
    }
    # 4 — 5% pad on whichever end is not zero.
    $pad = 0.05 * $(if ($PadOverRawSpan) { $preZeroSpan } else { $dataMax - $dataMin })
    if ($dataMin -ne 0) { $dataMin -= $pad }
    if ($dataMax -ne 0) { $dataMax += $pad }
    # 5 — the smallest ladder unit that divides the padded span into $Divisor parts or fewer.
    $rough = ($dataMax - $dataMin) / $Divisor
    $k = [Math]::Floor([Math]::Round([Math]::Log10($rough), 10))
    $lead = $rough / [Math]::Pow(10, $k)
    $step = if ($lead -le 1) { 1 } elseif ($lead -le 2) { 2 } elseif ($lead -le 5) { 5 } else { 10 }
    $unit = $step * [Math]::Pow(10, $k)
    # 6, 7 — snap, raise the unit while the snap overshoots ten divisions, then lower it while the
    # snap is under five (the clause §5 as amended drops; `Lowered` says whether it was reachable).
    $snapped = Get-SnappedRange -Min $dataMin -Max $dataMax -Unit $unit
    while ($snapped.Divisions -gt 10) {
        $unit = Get-NextLadderUnit -Unit $unit
        $snapped = Get-SnappedRange -Min $dataMin -Max $dataMax -Unit $unit
    }
    $lowered = $false
    while ($snapped.Divisions -lt 5) {
        $candidate = Get-PreviousLadderUnit -Unit $unit
        $trial = Get-SnappedRange -Min $dataMin -Max $dataMax -Unit $candidate
        if ($trial.Divisions -gt 10) { break }
        $unit = $candidate
        $snapped = $trial
        $lowered = $true
    }
    [pscustomobject]@{ Min = $snapped.Min; Max = $snapped.Max; Unit = $unit; Divisions = $snapped.Divisions; Lowered = $lowered }
}

function Test-SameNumber {
    <# Equal to nine significant figures: these are exact decimals read out of a double. #>
    param([double] $Left, [double] $Right)

    $scale = [Math]::Max(1.0, [Math]::Max([Math]::Abs($Left), [Math]::Abs($Right)))
    [Math]::Abs($Left - $Right) -le 1e-9 * $scale
}

function Test-SameScale {
    <# A predicted scale against the three numbers Excel chose. #>
    param($Predicted, [double] $Min, [double] $Max, [double] $Unit)

    (Test-SameNumber $Predicted.Min $Min) -and (Test-SameNumber $Predicted.Max $Max) -and
        (Test-SameNumber $Predicted.Unit $Unit)
}

function Format-Scale {
    param($Scale)
    '{0} .. {1} u {2} (d {3})' -f ([double]$Scale.Min).ToString('G6', $script:Invariant),
        ([double]$Scale.Max).ToString('G6', $script:Invariant),
        ([double]$Scale.Unit).ToString('G6', $script:Invariant), $Scale.Divisions
}

function Invoke-Model {
    <#
        Open 6, and the rectangles §4 reserves. The axis scale is read from the object model rather
        than from the drawing on purpose: `MinimumScale`/`MaximumScale`/`MajorUnit` ARE the numbers
        Excel chose, where a drawn label is a rendering of them. The drawn labels of `geom-bars`
        cross-check one row of it.
    #>
    $cases = @(
        @{ Name = 'positive-small'; Values = @(1, 3, 5, 4) }
        @{ Name = 'positive-0to100'; Values = @(10, 40, 30, 20) }
        @{ Name = 'positive-offset'; Values = @(1010, 1040, 1030, 1020) }
        @{ Name = 'crosses-zero'; Values = @(-30, 40, -10, 20) }
        @{ Name = 'all-negative'; Values = @(-30, -40, -10, -20) }
        @{ Name = 'single-value'; Values = @(7, 7, 7, 7) }
        @{ Name = 'single-value-zero'; Values = @(0, 0, 0, 0) }
        @{ Name = 'single-value-large'; Values = @(1500, 1500, 1500, 1500) }
        @{ Name = 'tiny'; Values = @(0.001, 0.004, 0.002, 0.003) }
        @{ Name = 'huge'; Values = @(120000, 480000, 300000, 210000) }
        @{ Name = 'one-point'; Values = @(42) }
        @{ Name = 'ladder-7'; Values = @(0, 7) }
        @{ Name = 'ladder-23'; Values = @(0, 23) }
        @{ Name = 'ladder-47'; Values = @(0, 47) }
        @{ Name = 'ladder-95'; Values = @(0, 95) }
    )
    $families = @(
        @{ Name = 'column'; Type = $XlColumnClustered }
        @{ Name = 'line'; Type = $XlLine }
        @{ Name = 'scatter'; Type = $XlXYScatterLines }
    )

    $excel = $null
    $replayed = 0
    $reproduced = 0
    $lowered = 0
    $wasDivisorFive = 0
    $wasFamilyRule = 0
    $wasRawPad = 0
    $rawPadMissed = [Collections.ArrayList]::new()
    $missed = [Collections.ArrayList]::new()
    $xRows = [Collections.ArrayList]::new()
    try {
        $excel = New-Excel
        Write-Host 'model — §5 axis auto-scale, as Excel resolved it (Open 6), beside FS-05 §5 replayed'
        Write-Host ('  {0,-20} {1,-8} {2,12} {3,12} {4,12} {5,4}  {6,-34} {7}' -f 'case', 'family', 'min', 'max', 'majorUnit', 'd', 'FS-05 §5 steps 1-7', '')
        foreach ($case in $cases) {
            $predicted = Get-Fs05Scale -Values ([double[]]$case.Values)
            if ($predicted.Lowered) { $lowered++ }
            # §5 as it stood, one edit at a time, so each of the two is answered by the data on its
            # own: the divisor at five for every family, and the include-zero withheld from the two
            # families the old step 3 excluded.
            $wasFive = Get-Fs05Scale -Values ([double[]]$case.Values) -Divisor 5.0
            $wasFamily = Get-Fs05Scale -Values ([double[]]$case.Values) -IncludeZero $false
            $rawPad = Get-Fs05Scale -Values ([double[]]$case.Values) -PadOverRawSpan
            foreach ($family in $families) {
                $workbook = New-Book -Excel $excel
                $sheet = $workbook.Worksheets.Item(1)
                $sheet.Name = 'm'
                $rows = @()
                $index = 0
                foreach ($value in $case.Values) {
                    $index++
                    $rows += , @("C$index", [double]$value)
                }
                Set-Grid -Sheet $sheet -Rows $rows
                $last = 'A1:B{0}' -f $case.Values.Count
                $chart = Add-Chart -Sheet $sheet -ChartType $family.Type -Source $last
                $axis = $chart.Axes($XlValue)
                $divisions = ($axis.MaximumScale - $axis.MinimumScale) / $axis.MajorUnit
                $agrees = Test-SameScale $predicted $axis.MinimumScale $axis.MaximumScale $axis.MajorUnit
                $replayed++
                if ($agrees) { $reproduced++ } else { [void]$missed.Add(('{0}/{1}' -f $case.Name, $family.Name)) }
                if (Test-SameScale $wasFive $axis.MinimumScale $axis.MaximumScale $axis.MajorUnit) { $wasDivisorFive++ }
                # The old step 3 read "bar/column/area only", so on this matrix it is the amended
                # rule for the column family and the withheld one for the other two.
                $old = if ($family.Name -eq 'column') { $predicted } else { $wasFamily }
                if (Test-SameScale $old $axis.MinimumScale $axis.MaximumScale $axis.MajorUnit) { $wasFamilyRule++ }
                if (Test-SameScale $rawPad $axis.MinimumScale $axis.MaximumScale $axis.MajorUnit) { $wasRawPad++ }
                elseif ($agrees) { [void]$rawPadMissed.Add(('{0}/{1}' -f $case.Name, $family.Name)) }
                Write-Host ('  {0,-20} {1,-8} {2,12} {3,12} {4,12} {5,4}  {6,-34} {7}' -f $case.Name, $family.Name,
                    $axis.MinimumScale, $axis.MaximumScale, $axis.MajorUnit, [Math]::Round($divisions, 4),
                    (Format-Scale $predicted), $(if ($agrees) { 'reproduced' } else { 'MISS' }))
                # §3.5 says a scatter's x axis is a value axis too. It is read here rather than
                # assumed to follow the y axis, because the section states a rule for BOTH of them.
                if ($family.Name -eq 'scatter') {
                    $xAxis = $chart.Axes($XlCategory)
                    $ordinals = [double[]](1..$case.Values.Count)
                    [void]$xRows.Add([pscustomobject]@{
                            Case = $case.Name
                            Points = $case.Values.Count
                            Min = $xAxis.MinimumScale
                            Max = $xAxis.MaximumScale
                            Unit = $xAxis.MajorUnit
                            With = Get-Fs05Scale -Values $ordinals
                            Without = Get-Fs05Scale -Values $ordinals -IncludeZero $false
                        })
                }
                $workbook.Close($false)
            }
        }
        # Printed, not asserted: a disagreement here is a reading about Excel, and the record's §8
        # states which rows disagree and why. Assert-Unscaled is this driver's only must-pass.
        Write-Host ('  => FS-05 §5 steps 1-7 as amended reproduce {0} of {1} readings{2}' -f $reproduced, $replayed,
            $(if ($missed.Count) { ' — missed: ' + ($missed -join ', ') } else { '' }))
        Write-Host ('  => the same with step 5 dividing the span by five, as §5 stood: {0} of {1}' -f $wasDivisorFive, $replayed)
        Write-Host ('  => the same with step 3 confined to bar/column/area, as §5 stood: {0} of {1}' -f $wasFamilyRule, $replayed)
        Write-Host ('  => the same with step 4''s pad taken over the span BEFORE step 3: {0} of {1}{2}' -f $wasRawPad, $replayed,
            $(if ($rawPadMissed.Count) { ' — loses: ' + ($rawPadMissed -join ', ') } else { '' }))
        Write-Host ('  => step 7''s lower clause (while d < 5) fired on {0} of the {1} cases under the divisor of ten' -f $lowered, $cases.Count)

        Write-Host 'model — §5 on a scatter''s X axis, which §3.5 also scales (ordinal x = 1..n)'
        Write-Host ('  {0,-20} {1,6} {2,10} {3,10} {4,10}  {5,-26} {6}' -f 'case', 'points', 'min', 'max', 'majorUnit', 'step 3 applied', 'step 3 withheld')
        foreach ($row in $xRows) {
            Write-Host ('  {0,-20} {1,6} {2,10} {3,10} {4,10}  {5,-26} {6}' -f $row.Case, $row.Points,
                $row.Min, $row.Max, $row.Unit,
                ((Format-Scale $row.With) + $(if (Test-SameScale $row.With $row.Min $row.Max $row.Unit) { ' *' } else { '' })),
                ((Format-Scale $row.Without) + $(if (Test-SameScale $row.Without $row.Min $row.Max $row.Unit) { ' *' } else { '' })))
        }
        Write-Host '    (* = reproduces what Excel chose)'

        Write-Host 'model — §4 rectangles, in points, for one ordinary chart'
        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'r'
        Set-Grid -Sheet $sheet -Rows @(
            @('', 'S1', 'S2', 'S3'),
            @('Alpha', 10, 20, 30),
            @('Beta', 40, 25, 15),
            @('Gamma', 30, 35, 20),
            @('Delta', 20, 10, 45))
        $chart = Add-Chart -Sheet $sheet -ChartType $XlColumnClustered -Source 'A1:D5'
        $chart.HasTitle = $true
        $chart.ChartTitle.Text = 'Title'
        Write-Host ('  ChartArea   {0} x {1} at ({2}, {3})' -f $chart.ChartArea.Width, $chart.ChartArea.Height, $chart.ChartArea.Left, $chart.ChartArea.Top)
        Write-Host ('  PlotArea    inside {0} x {1} at ({2}, {3}); outer {4} x {5} at ({6}, {7})' -f
            $chart.PlotArea.InsideWidth, $chart.PlotArea.InsideHeight, $chart.PlotArea.InsideLeft, $chart.PlotArea.InsideTop,
            $chart.PlotArea.Width, $chart.PlotArea.Height, $chart.PlotArea.Left, $chart.PlotArea.Top)
        Write-Host ('  Legend      {0} x {1} at ({2}, {3}); position {4}' -f $chart.Legend.Width, $chart.Legend.Height, $chart.Legend.Left, $chart.Legend.Top, $chart.Legend.Position)
        foreach ($index in 1..$chart.Legend.LegendEntries().Count) {
            $entry = $chart.Legend.LegendEntries($index)
            Write-Host ('  LegendEntry {0}: {1} x {2} at ({3}, {4}); font {5} pt' -f $index, $entry.Width, $entry.Height, $entry.Left, $entry.Top, $entry.Font.Size)
        }
        Write-Host ('  ChartTitle  font {0} pt; axis tick labels {1} pt' -f $chart.ChartTitle.Font.Size, $chart.Axes($XlValue).TickLabels.Font.Size)
        Write-Host ('  Series 1    format line weight {0} pt; marker size {1}' -f
            $chart.SeriesCollection(1).Format.Line.Weight, $chart.SeriesCollection(1).MarkerSize)
        $workbook.Close($false)

        $workbook = New-Book -Excel $excel
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'l'
        Set-Grid -Sheet $sheet -Rows (Add-Series -Count 3 -Points 4)
        $chart = Add-Chart -Sheet $sheet -ChartType $XlLineMarkers -Source 'A1:D5' -PlotByColumns
        foreach ($index in 1..3) {
            $series = $chart.SeriesCollection($index)
            Write-Host ('  line series {0}: weight {1} pt, MarkerStyle {2}, MarkerSize {3}, colour {4}' -f $index,
                $series.Format.Line.Weight, $series.MarkerStyle, $series.MarkerSize, $series.Format.Line.ForeColor.RGB)
        }
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# chartex — Open 13
# ---------------------------------------------------------------------------------------------

function Invoke-ChartEx {
    <#
        Open 13: which relationship type reaches a `chartEx` part. The XlChartType values are
        probed rather than remembered — each candidate is offered to AddChart2 and the package it
        produces is read back, so what the record states is what the writer emitted.
    #>
    $candidates = @(
        @{ Name = 'treemap'; Type = 117 }
        @{ Name = 'histogram'; Type = 118 }
        @{ Name = 'waterfall'; Type = 119 }
        @{ Name = 'sunburst'; Type = 120 }
        @{ Name = 'boxwhisker'; Type = 121 }
        @{ Name = 'funnel'; Type = 123 }
    )

    # Refused before Excel starts, not after twenty seconds of probing: Excel writes the saving
    # directory into `xl/workbook.xml` as `x15ac:absPath`, so a workbook saved into this worktree
    # carries the worktree's absolute path — branch directory and all — into a file committed under
    # `spec/`. Save somewhere neutral and copy it in; `fs03-open-1-mdw.ps1` has `-OutputDirectory`
    # for the same reason, and `LAY/mdw-probes` carries `C:\rendlio-oracle\FS-03-open-1\`.
    if ($FixturePath) {
        $resolved = [IO.Path]::GetFullPath($FixturePath)
        if ($resolved.StartsWith($RepoRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw ("-FixturePath is inside the repository ($resolved). Excel stamps the saving " +
                'directory into xl/workbook.xml; save to a neutral directory such as ' +
                'C:\rendlio-oracle\FS-05-open-13\ and copy the file into spec/fixtures/.')
        }
    }

    $excel = $null
    try {
        $excel = New-Excel
        foreach ($candidate in $candidates) {
            $workbook = New-Book -Excel $excel
            $sheet = $workbook.Worksheets.Item(1)
            $sheet.Name = 'data'
            Set-Grid -Sheet $sheet -Rows @(
                @('Region', 'Product', 'Sales'),
                @('North', 'Alpha', 120),
                @('North', 'Beta', 80),
                @('North', 'Gamma', 45),
                @('South', 'Alpha', 90),
                @('South', 'Beta', 130),
                @('South', 'Gamma', 60))
            try {
                $chart = Add-Chart -Sheet $sheet -ChartType $candidate.Type -Source 'A1:C7'
            }
            catch {
                Write-Host ('  {0} (type {1}): AddChart2 refused — {2}' -f $candidate.Name, $candidate.Type, $_.Exception.Message)
                $workbook.Close($false)
                continue
            }
            $resolved = $chart.ChartType
            $book = Save-Book -Workbook $workbook -Name ('cx-' + $candidate.Name)
            $workbook.Close($false)

            $parts = @(Get-PartNames -Package $book)
            $chartParts = @($parts | Where-Object { $_ -match '^xl/charts/' })
            Write-Host ('  {0} (asked {1}, resolved {2}): {3}' -f $candidate.Name, $candidate.Type, $resolved, ($chartParts -join ', '))

            foreach ($relsPart in @($parts | Where-Object { $_ -match '^xl/drawings/_rels/' })) {
                $rels = Get-PartText -Package $book -Part $relsPart
                foreach ($match in [regex]::Matches($rels, '<Relationship[^>]*>')) {
                    if ($match.Value -match 'chart') { Write-Host ('    {0}: {1}' -f $relsPart, $match.Value) }
                }
            }
            $types = Get-PartText -Package $book -Part '[Content_Types].xml'
            foreach ($match in [regex]::Matches($types, '<Override[^>]*/>')) {
                if ($match.Value -match 'chart') { Write-Host ('    [Content_Types]: {0}' -f $match.Value) }
            }
            if ($candidate.Name -in @('treemap', 'sunburst')) {
                foreach ($part in $chartParts) {
                    $text = Get-PartText -Package $book -Part $part
                    if ($null -ne $text) {
                        Write-Dump -Name ('cx-{0}.{1}' -f $candidate.Name, ($part -replace '.*/', '')) -Text $text | Out-Null
                        if ($part -match 'chartEx') {
                            Write-Host ('    {0} root: {1}' -f $part, ([regex]::Match($text, '<cx:chartSpace[^>]*>').Value))
                        }
                    }
                }
                foreach ($relsPart in @($parts | Where-Object { $_ -match '^xl/charts/_rels/' })) {
                    Write-Dump -Name ('cx-{0}.{1}' -f $candidate.Name, ($relsPart -replace '.*/', '')) -Text (Get-PartText -Package $book -Part $relsPart) | Out-Null
                }
                Write-Dump -Name ('cx-{0}.content-types.xml' -f $candidate.Name) -Text $types | Out-Null
            }
        }

        if ($FixturePath) {
            # The committed fixture: one workbook carrying both chartEx dialects, saved by Excel so
            # the bytes are Excel's own.
            $workbook = New-Book -Excel $excel
            $sheet = $workbook.Worksheets.Item(1)
            $sheet.Name = 'data'
            Set-Grid -Sheet $sheet -Rows @(
                @('Region', 'Product', 'Sales'),
                @('North', 'Alpha', 120),
                @('North', 'Beta', 80),
                @('North', 'Gamma', 45),
                @('South', 'Alpha', 90),
                @('South', 'Beta', 130),
                @('South', 'Gamma', 60))
            Set-Sheet -Sheet $sheet
            Add-Chart -Sheet $sheet -ChartType 117 -Source 'A1:C7' -Left 36 -Top 36 -Width 300 -Height 200 | Out-Null
            Add-Chart -Sheet $sheet -ChartType 120 -Source 'A1:C7' -Left 36 -Top 260 -Width 300 -Height 200 | Out-Null
            if (Test-Path $FixturePath) { Remove-Item -Force $FixturePath }
            $workbook.SaveAs($FixturePath, $XlOpenXMLWorkbook)
            $workbook.Close($false)
            Write-Host ("  fixture written: $FixturePath")
        }
    }
    finally { Remove-Excel -Excel $excel }
}

# ---------------------------------------------------------------------------------------------

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -in @('markup', 'all')) { Invoke-Markup }
if ($Verb -in @('geometry', 'all')) { Invoke-Geometry }
if ($Verb -in @('model', 'all')) { Invoke-Model }
if ($Verb -in @('chartex', 'all')) { Invoke-ChartEx }
if ($Verb -eq 'measure') { Invoke-Measure }
