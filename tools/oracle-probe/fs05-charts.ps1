#Requires -Version 7
<#
.SYNOPSIS
    FS-05 chart oracle probe — what desktop Excel writes, and what it draws, for the chart
    constructs FS-05 states in one clause and leaves to the FS-13 rig.

.DESCRIPTION
    An FS-05 chart driver. Verbs are added to a driver rather than to a new script, so the six M4
    features share one Excel apartment, one set of pinned settings and one content-stream
    instrument. (`README.md` §1 quotes the operator's ruling on question `3365ebdd`; that ruling
    is about committing keep-worthy tooling in the turn it is built, not about how many drivers a
    module may have. §3 is "Rules a driver here must follow" and says nothing on the subject.)

    TWO DRIVERS, TWO PATHS. RE-1240's FS-05 driver — verbs `markup`, `geometry`, `model`,
    `chartex` and its own `measure` — was written independently of this one and landed beside it
    as `fs05-open-1-13.ps1`, named for the Open rows it settles as this directory names its
    drivers. The two share almost no content and neither subsumes the other, so neither verb set
    was chosen over the other and no verb was dropped: a verb lost here would leave a committed
    record with no way to re-derive it. This driver's read-out verb is named `measure-m4` for that
    same reason — RE-1240's `measure` means something else (it re-derives geometry tables from
    primitive dumps; this one walks a PDF content stream), and the two records' re-derivation
    instructions have to stay distinguishable.

    Verbs:

      m4         — authors six probe workbooks through Excel's own object model, one chart per
                   WORKSHEET so that one PDF page is one chart, exports each workbook under the
                   FS-13 §2.2 pinned settings, dumps every `xl/charts/chartN.xml` part Excel wrote,
                   and prints the object model's read-back beside it. Needs Excel.
      measure-m4 — walks the exported PDFs' content streams and prints paths, text origins and
                   placed forms in POINTS with y running downward from the page top (FS-00 §6's
                   origin). Needs no Excel: run it on any box against an `m4` run's output. The
                   name carries the `m4` suffix deliberately — see the collision note below.
      m6         — the same shape for FS-05's M6 families: eight probe workbooks covering the
                   stacked/percentStacked groupings, doughnut and ofPie, radar, bubble, stock,
                   surface, the 3-D views, and the six chartEx kinds. Seven of the eight are
                   committed as `spec/fixtures/CHT/*`; the chartEx one is a read-out only, because
                   `CHT/chartex` is already in the tree and this run cites it rather than
                   re-authoring it. Needs Excel.
      measure-m6 — reads an `m6` run's PDFs through `fs05-pdf-primitives.py` (PyMuPDF) and prints a
                   per-page census — filled and stroked paths, text spans, and **placed images**.
                   The image column is the reason this verb is not `measure-m4`: FS-05's purpose
                   line says "no raster", and whether Excel's own exporter draws a surface chart as
                   vector bands or as a bitmap is a question only an image census answers. Needs no
                   Excel; needs `C:\Python313\python.exe` with PyMuPDF.
      selftest   — runs the content-stream instrument over hand-written streams whose answers are
                   known by construction, and fails loudly on a mismatch. Needs neither Excel nor a
                   PDF, so the half of this driver that is arithmetic can be gated on any box —
                   including one where `m4` cannot run at all.

    The inputs are AUTHORED, never read from `spec/`. The question every cell here asks is what
    Excel's own writer emits and what its own exporter draws; a hand-authored `c:dLbls` could only
    establish that Excel reads back what we wrote. That is the same reasoning `fs04-sparklines.ps1`
    records, and it is why `README.md` §3's "read the committed fixture bytes" rule does not bind
    here — there are no committed bytes to read until an `m4` run has produced them.

    Output goes to `oracle-output/FS-05-m4-features/` for the `m4` pair and to
    `oracle-output/FS-05-m6-families/` for the `m6` pair — `-OutputDirectory` overrides whichever
    one the verb selects — and `.gitignore` keeps both out of the tree: oracle output is never
    committed (FS-13; URS SEC-07). The committed evidence is
    the unpublished oracle-probe records FS-05-m4-features and FS-05-m6-families, plus this script.

.NOTES
    Deviates from FS-13 §2 exactly as `fs04-sparklines.ps1` and `fs04-open-1-8.ps1` do: the rig is
    the registered workstation (FS-13 §2.1 as amended 2026-11-27), and this is a PowerShell driver
    applying §2.2's pinned settings verbatim rather than `Rendlio.Harness.OracleRunner`. Every
    reading is stated as observed-at-build, never as pinned.

    FS-13 §2.1 requires that everything driving Excel on the rig holds the exclusive
    `excel-oracle-rig` lock for the duration. This script cannot take that lock — it is a scheduling
    property of the work, not of the process — so the caller owns it. Do not run `m4` or `m6` while
    anything else is driving Excel on this machine.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the write-up are produced
    by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb selftest

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb m4
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb measure-m4

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb m6
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb measure-m6
#>
[CmdletBinding()]
param(
    [ValidateSet('m4', 'measure-m4', 'm6', 'measure-m6', 'selftest', 'all')]
    [string] $Verb = 'all',

    # Excel writes the SAVING directory into `xl/workbook.xml`, so a workbook destined for
    # `spec/fixtures/` is authored somewhere neutral and staged from there — the reason
    # `fs03-open-1-mdw.ps1` grew the same parameter.
    [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path

# Two verb families, two output directories, so an `m6` run can never be measured against an `m4`
# run's leftovers — `measure-m4` and `measure-m6` both glob `*.pdf` out of a directory and neither
# can tell whose PDF it found. `-OutputDirectory` overrides whichever one the verb selects.
$M4DefaultOutDir = Join-Path $RepoRoot 'oracle-output/FS-05-m4-features'
$M6DefaultOutDir = Join-Path $RepoRoot 'oracle-output/FS-05-m6-families'
$OutDir = if ($OutputDirectory) { $OutputDirectory } else { $M4DefaultOutDir }
$M6OutDir = if ($OutputDirectory) { $OutputDirectory } else { $M6DefaultOutDir }

# The PyMuPDF read-out beside this driver. Stated as a path rather than found on PATH: this box has
# several Pythons and only one of them has PyMuPDF (an unpublished oracle-probe record notes the same
# for `fs05-open-1-13.ps1`).
$PythonExe = 'C:\Python313\python.exe'
$PdfPrimitives = Join-Path $PSScriptRoot 'fs05-pdf-primitives.py'

# --- FS-13 §2.2 pinned settings, and the ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# XlChartType / XlRowCol / XlAxisType / XlAxisGroup / XlCategoryType / XlDataLabelPosition.
# These are the constants the object model documents; NONE of them is trusted as the answer to
# anything. Every one that has a markup spelling is round-tripped through Excel's own writer by the
# calibration below, so what the record states is the `c:` token Excel wrote, not the enum we set.
$XlColumnClustered = 51
$XlBarClustered = 57
$XlLineMarkers = 65
$XlPie = 5
$XlArea = 1
$XlXYScatterLines = 74
$XlXYScatterSmooth = 72
$XlColumns = 2
$XlCategory = 1
$XlValue = 2
$XlPrimary = 1
$XlSecondary = 2
$XlTimeScale = 3

# --- M6 families. Same discipline: the enum is the REQUEST, the `c:` element Excel writes is the
# answer, and every one of these is round-tripped through `Select-ChartMarkup` below.
$XlColumnStacked = 52
$XlColumnStacked100 = 53
$XlBarStacked = 58
$XlBarStacked100 = 59
$XlLineMarkersStacked = 66
$XlLineMarkersStacked100 = 67
$XlAreaStacked = 76
$XlAreaStacked100 = 77
$XlDoughnut = -4120
$XlPieOfPie = 68
$XlBarOfPie = 71
$XlRadar = -4151
$XlRadarMarkers = 81
$XlRadarFilled = 82
$XlBubble = 15
$XlStockHLC = 88
$XlStockOHLC = 89
$XlStockVHLC = 90
$XlStockVOHLC = 91
$XlSurface = 83
$XlSurfaceWireframe = 84
$XlSurfaceTopView = 85
$Xl3DColumnClustered = 54
$Xl3DLine = -4101
$Xl3DPie = -4102
$Xl3DArea = -4098

# chartEx kinds. Not reachable through `Chart.ChartType` at all — they are `Shapes.AddChart2` types,
# which is how `fs05-open-1-13.ps1`'s `chartex` verb reached the treemap and the sunburst it
# committed as `CHT/chartex`. The other four are added here so the record can say, per family,
# whether the FILE states the layout or Excel computes it.
$XlTreemap = 117
$XlHistogram = 118
$XlWaterfall = 119
$XlSunburst = 120
$XlBoxwhisker = 121
$XlPareto = 122
$XlFunnel = 123

# XlSizeRepresents / XlChartSplitType.
$XlSizeIsArea = 1
$XlSizeIsWidth = 2
$XlSplitByPercentValue = 3
$XlSplitByPosition = 1

$LabelPositions = [ordered]@{
    Center     = -4108
    Above      = 0
    Below      = 1
    Left       = -4131
    Right      = -4152
    OutsideEnd = 2
    InsideEnd  = 3
    InsideBase = 4
    BestFit    = 5
}

# The chart frame every plan places its chart at, in POINTS. Stated rather than defaulted, because
# a `c:manualLayout` fraction is a fraction OF something and the denominator has to be known before
# the fraction can be read; and because a label offset in points is only a number if the frame it
# sits in is one. Column A is widened to hold the frame with room to spare.
$FrameLeft = 36.0
$FrameTop = 36.0
$FrameWidth = 360.0
$FrameHeight = 240.0

$script:PreexistingExcel = @()

# --- Excel apartment -----------------------------------------------------------------------------

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the numbers matter — ' +
            'the FS-13 §2.2 settings are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false
    return $excel
}

# The four-part build string the probe records state. `Application.Build` gives only the third part
# and FS-13 §2.4's re-baseline is against a full build, so the record must carry one.
function Get-ExcelBuild([object] $excel) {
    $path = $excel.Path
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $path $name
        if (Test-Path $exe) { return (Get-Item $exe).VersionInfo.ProductVersion }
    }

    return "$($excel.Version).$($excel.Build)"
}

# Only a process this driver started may be reaped, and only if it is still an EXCEL. A blanket
# `Get-Process EXCEL | Stop-Process -Force` force-closes the operator's own unsaved workbooks with
# no prompt and no recovery dialog, and this script exists to be re-run.
function Stop-Excel([object] $excel) {
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    try { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel) } catch { }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue

    # WAIT for them rather than trusting the kill: a killed process lingers for a moment, and a
    # later phase's New-Excel would snapshot a dying instance as PRE-EXISTING, which makes it
    # un-killable for the rest of the run. A surviving EXCEL.EXE holds a handle on the worktree.
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

# Value2 rejects a PSObject-wrapped value with a cast error that names neither the cell nor the
# property, so every assignment states its type. Measured; not defensive tidiness.
function Set-Cell([object] $sheet, [int] $row, [int] $column, [object] $value) {
    if ($value -is [string]) { $sheet.Cells.Item($row, $column).Value2 = [string]$value }
    else { $sheet.Cells.Item($row, $column).Value2 = [double]$value }
}

# A property this driver is not certain Excel exposes is SET through here, so an absent member is a
# recorded reading rather than a dead run. "Excel has no such member" is itself an answer the record
# can carry; a terminating error two plans from the end is not.
function Set-Member([object] $target, [string] $name, [object] $value, [string] $label) {
    try {
        $target.$name = $value
        "    set  $label.$name = $value"
    }
    catch {
        "    SET FAILED  $label.$name = $value  --  $($_.Exception.Message)"
    }
}

function Get-Member2([object] $target, [string] $name, [string] $label) {
    try { "    read $label.$name = $($target.$name)" }
    catch { "    READ FAILED  $label.$name  --  $($_.Exception.Message)" }
}

# --- OOXML read-back -----------------------------------------------------------------------------

# Every `xl/charts/chartN.xml` part Excel wrote, in part-name order, as text.
function Get-ChartParts([string] $workbook) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $parts = [ordered]@{}
    $zip = [IO.Compression.ZipFile]::OpenRead($workbook)
    try {
        # `chartEx\d+` as well as `chart\d+`: a chartEx part sits in the same directory under a
        # different stem, and a filter that missed it would report "no chart part" for a treemap.
        #
        # Sorted by (stem, NUMBER) and never by name. A plain name sort puts `chart10.xml` second,
        # which silently slides every dump index one sheet off its chart — the dump `…-chart2.xml`
        # would hold sheet 10's markup, and a record keyed on the dump index would attribute every
        # reading to the wrong page. Measured on this driver's first M6 run; the parenthesised cast
        # matters too, since PowerShell sorts `'10'` before `'2'` as strings.
        $entries = $zip.Entries |
            Where-Object { $_.FullName -match '^xl/charts/chart(Ex)?(\d+)\.xml$' } |
            Sort-Object `
            @{ Expression = { if ($_.FullName -match 'chartEx') { 1 } else { 0 } } },
            @{ Expression = { [int]([regex]::Match($_.FullName, '(\d+)\.xml$').Groups[1].Value) } }
        foreach ($entry in $entries) {
            $stream = New-Object IO.StreamReader($entry.Open())
            try { $parts[$entry.FullName] = $stream.ReadToEnd() } finally { $stream.Dispose() }
        }
    }
    finally { $zip.Dispose() }

    return $parts
}

# The `c:` elements and attributes a reader of the record needs, pulled out of a chart part in
# document order. Deliberately a filter and not a summary: what the record quotes is Excel's own
# markup, and a paraphrase here would be the inference the clean-room rule forbids.
function Select-ChartMarkup([string] $xml) {
    $of = 'dLbls|dLblPos|numFmt|showVal|showCatName|showSerName|showPercent|showBubbleSize|' +
    'showLegendKey|showLeaderLines|leaderLines|separator|dLbl|idx|delete|' +
    'axId|crossAx|crosses|crossesAt|axPos|tickLblPos|majorGridlines|minorGridlines|scaling|' +
    'orientation|min|max|majorUnit|minorUnit|dateAx|catAx|valAx|baseTimeUnit|majorTimeUnit|' +
    'minorTimeUnit|auto|lblOffset|lblAlgn|noMultiLvlLbl|' +
    'smooth|scatterStyle|marker|symbol|size|' +
    'layout|manualLayout|layoutTarget|xMode|yMode|wMode|hMode|x|y|w|h|' +
    'explosion|firstSliceAng|varyColors|holeSize|' +
    'ser|order|tx|gapWidth|overlap|barDir|grouping|plotArea|chartSpace|roundedCorners|autoTitleDeleted|' +
    # --- M6. The chart-type elements first, so a part's family is readable off the top of the dump,
    # then the per-family knobs the FS has to state a default for.
    'barChart|lineChart|pieChart|areaChart|scatterChart|' +
    'doughnutChart|radarChart|bubbleChart|stockChart|surfaceChart|surface3DChart|ofPieChart|' +
    'bar3DChart|line3DChart|pie3DChart|area3DChart|' +
    'ofPieType|splitType|splitPos|secondPieSize|custSplit|serLines|' +
    'radarStyle|bubbleScale|sizeRepresents|showNegBubbles|bubble3D|bubbleSize|' +
    'upDownBars|upBars|downBars|hiLowLines|dropLines|' +
    'wireframe|bandFmts|bandFmt|' +
    'view3D|rotX|rotY|perspective|rAngAx|depthPercent|hPercent|floor|sideWall|backWall|thickness|shape'
    $pattern = "<c:($of)(\s[^>]*?)?/?>"

    return [regex]::Matches($xml, $pattern) | ForEach-Object { $_.Value }
}

# A chartEx part is a different vocabulary in a different namespace, so it gets its own filter
# rather than a widened one. What the record needs from it is whether the FILE states the layout —
# bins, sort order, colours, geometry — or whether Excel computed it and wrote only the data.
function Select-ChartExMarkup([string] $xml) {
    $of = 'chartSpace|chartData|data|numDim|strDim|lvl|plotArea|plotAreaRegion|series|dataId|' +
    'layoutId|layoutPr|aggregation|binning|binSize|binCount|intervalClosed|underflow|overflow|' +
    'statistics|quartileMethod|subtotals|visibility|parentLabelLayout|regionLabelLayout|' +
    'valueColors|valueColorPositions|geography|axis|catScaling|valScaling|gapWidth|majorGridlines|' +
    'tickLabels|dataLabel|dataLabels|title|legend|autoTitleDeleted|clrMapOvr'
    $pattern = "<cx:($of)(\s[^>]*?)?/?>"

    return [regex]::Matches($xml, $pattern) | ForEach-Object { $_.Value }
}

# --- PDF content-stream instrument ----------------------------------------------------------------
#
# Extends `fs04-open-1-8.ps1`'s rectangle walk in the two directions a chart needs and a data bar
# does not: general PATH construction (`m l c v y h`), because a smoothed line reaches the page as
# cubic Béziers and a pie slice as an arc built from them, and TEXT, because a data label IS its
# position. Deliberately not a regex over `c`: a curve's numbers mean nothing until the graphics
# state that painted them is known, and an unpainted subpath is a clipping path — Excel emits one
# around every cell and around the plot area.

function Join-Matrix([double[]] $m, [double[]] $current) {
    # Every element is parenthesised, and that is not style: PowerShell binds `,` TIGHTER than `+`,
    # so an unparenthesised row folds the six elements into one concatenation and the first
    # arithmetic on the result dies several operators away from the cause.
    return @(
        (($m[0] * $current[0]) + ($m[1] * $current[2])),
        (($m[0] * $current[1]) + ($m[1] * $current[3])),
        (($m[2] * $current[0]) + ($m[3] * $current[2])),
        (($m[2] * $current[1]) + ($m[3] * $current[3])),
        (($m[4] * $current[0]) + ($m[5] * $current[2]) + $current[4]),
        (($m[4] * $current[1]) + ($m[5] * $current[3]) + $current[5])
    )
}

function Convert-Point([double[]] $m, [double] $x, [double] $y) {
    return @(
        (($m[0] * $x) + ($m[2] * $y) + $m[4]),
        (($m[1] * $x) + ($m[3] * $y) + $m[5])
    )
}

# A content stream tokeniser that knows PDF's four composite token kinds. `[regex]::Split` on
# whitespace is enough for rectangles and wrong for text: `(1,234 units) Tj` splits into four
# tokens, two of which look like operands and one like an operator.
function Get-PdfTokens([string] $text) {
    $tokens = [Collections.Generic.List[object]]::new()
    $index = 0
    $length = $text.Length

    while ($index -lt $length) {
        $char = $text[$index]

        if ([char]::IsWhiteSpace($char) -or $char -eq "`0") { $index++; continue }

        if ($char -eq '%') {
            while ($index -lt $length -and $text[$index] -ne "`n") { $index++ }
            continue
        }

        if ($char -eq '(') {
            $depth = 1
            $index++
            $builder = [Text.StringBuilder]::new()
            while ($index -lt $length -and $depth -gt 0) {
                $inner = $text[$index]
                if ($inner -eq '\') {
                    $index++
                    if ($index -ge $length) { break }
                    $escaped = $text[$index]
                    switch -CaseSensitive ($escaped) {
                        'n' { [void]$builder.Append("`n"); $index++ }
                        'r' { [void]$builder.Append("`r"); $index++ }
                        't' { [void]$builder.Append("`t"); $index++ }
                        'b' { [void]$builder.Append([char]8); $index++ }
                        'f' { [void]$builder.Append([char]12); $index++ }
                        default {
                            if ($escaped -ge '0' -and $escaped -le '7') {
                                $octal = ''
                                while ($index -lt $length -and $octal.Length -lt 3 -and
                                    $text[$index] -ge '0' -and $text[$index] -le '7') {
                                    $octal += $text[$index]; $index++
                                }
                                [void]$builder.Append([char][Convert]::ToInt32($octal, 8))
                            }
                            else { [void]$builder.Append($escaped); $index++ }
                        }
                    }
                    continue
                }
                if ($inner -eq '(') { $depth++ }
                elseif ($inner -eq ')') {
                    $depth--
                    if ($depth -eq 0) { $index++; break }
                }
                [void]$builder.Append($inner)
                $index++
            }
            $tokens.Add(@{ Kind = 'string'; Text = $builder.ToString() })
            continue
        }

        if ($char -eq '<' -and ($index + 1) -lt $length -and $text[$index + 1] -ne '<') {
            $close = $text.IndexOf('>', $index)
            if ($close -lt 0) { break }
            $hex = ($text.Substring($index + 1, $close - $index - 1) -replace '\s', '')
            if ($hex.Length % 2 -eq 1) { $hex += '0' }
            $builder = [Text.StringBuilder]::new()
            for ($at = 0; $at -lt $hex.Length; $at += 2) {
                [void]$builder.Append([char][Convert]::ToInt32($hex.Substring($at, 2), 16))
            }
            $tokens.Add(@{ Kind = 'string'; Text = $builder.ToString() })
            $index = $close + 1
            continue
        }

        # `<<` and `>>` are dictionary delimiters, and an inline image's dictionary is the only
        # place one appears in a content stream. Emitted as operators so the `BI…ID…EI` skip below
        # can see them rather than swallowing their contents as operands.
        if ($char -eq '<' -or $char -eq '>') {
            $tokens.Add(@{ Kind = 'op'; Text = $text.Substring($index, 2) })
            $index += 2
            continue
        }

        if ($char -eq '[' -or $char -eq ']' -or $char -eq '{' -or $char -eq '}') {
            $tokens.Add(@{ Kind = 'delim'; Text = [string]$char })
            $index++
            continue
        }

        $start = $index
        while ($index -lt $length -and -not [char]::IsWhiteSpace($text[$index]) -and
            $text[$index] -notin @('(', ')', '<', '>', '[', ']', '{', '}', '/', '%')) { $index++ }
        if ($char -eq '/') {
            $index = $start + 1
            while ($index -lt $length -and -not [char]::IsWhiteSpace($text[$index]) -and
                $text[$index] -notin @('(', ')', '<', '>', '[', ']', '{', '}', '/', '%')) { $index++ }
            $tokens.Add(@{ Kind = 'name'; Text = $text.Substring($start, $index - $start) })
            continue
        }
        if ($index -eq $start) { $index++; continue }

        $word = $text.Substring($start, $index - $start)
        if ($word -match '^[-+]?(\d+\.?\d*|\.\d+)$') { $tokens.Add(@{ Kind = 'number'; Text = $word }) }
        else { $tokens.Add(@{ Kind = 'op'; Text = $word }) }
    }

    return $tokens
}

function Format-Point([double[]] $point) { '{0:0.###},{1:0.###}' -f $point[0], $point[1] }

# Every painted path, every show-text origin and every placed form in one content stream, in points,
# with the CTM applied and y flipped to run downward from the page top.
#
# Returns the lines rather than writing them, so `selftest` can assert them.
function Get-StreamGeometry([string] $text, [double] $pageHeight, [switch] $IncludeClips) {
    $tokens = Get-PdfTokens $text
    $ctm = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $stack = [Collections.Generic.Stack[object]]::new()
    $fill = 'default'
    $stroke = 'default'
    $width = 1.0
    $font = '?'
    $fontSize = 0.0
    $textMatrix = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $lineMatrix = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $leading = 0.0
    $segments = [Collections.Generic.List[string]]::new()
    $points = [Collections.Generic.List[double[]]]::new()
    $current = @(0.0, 0.0)
    $operands = [Collections.Generic.List[object]]::new()
    $lines = [Collections.Generic.List[string]]::new()

    function Local-Number([object] $token) { return [double]$token.Text }

    $flushPath = {
        param([string] $op)

        if ($segments.Count -eq 0) { return }
        if (-not $IncludeClips -and $op -eq 'n') {
            $segments.Clear(); $points.Clear(); return
        }

        $xs = @($points | ForEach-Object { $_[0] })
        $ys = @($points | ForEach-Object { $_[1] })
        $paint = if ($op -in @('S', 's')) { "stroke $stroke w=$('{0:0.###}' -f $width)" }
        elseif ($op -eq 'n') { 'clip' }
        else { "fill $fill" }

        $lines.Add(('  path {0,-3} {1,-26} n={2,-3} bbox=({3:0.###},{4:0.###})-({5:0.###},{6:0.###})  {7}' -f
                $op, $paint, $segments.Count,
            ($xs | Measure-Object -Minimum).Minimum, ($ys | Measure-Object -Minimum).Minimum,
            ($xs | Measure-Object -Maximum).Maximum, ($ys | Measure-Object -Maximum).Maximum,
            ($segments -join ' ')))

        $segments.Clear()
        $points.Clear()
    }

    $device = {
        param([double] $x, [double] $y)

        $mapped = Convert-Point $ctm $x $y
        $flipped = @($mapped[0], ($pageHeight - $mapped[1]))
        $points.Add($flipped)
        return $flipped
    }

    $index = 0
    while ($index -lt $tokens.Count) {
        $token = $tokens[$index]
        $index++

        if ($token.Kind -in @('number', 'name', 'string', 'delim')) { $operands.Add($token); continue }

        $count = $operands.Count
        $op = $token.Text

        # `BI … ID <binary> EI` is an inline image; its binary payload is not tokenisable and would
        # otherwise be read as thousands of operators. Skip to `EI`.
        if ($op -eq 'BI') {
            while ($index -lt $tokens.Count -and $tokens[$index].Text -ne 'EI') { $index++ }
            $operands.Clear()
            continue
        }

        switch -CaseSensitive ($op) {
            'q' { $stack.Push(@{ Ctm = $ctm; Fill = $fill; Stroke = $stroke; Width = $width }) }
            'Q' {
                if ($stack.Count -gt 0) {
                    $saved = $stack.Pop()
                    $ctm = $saved.Ctm; $fill = $saved.Fill; $stroke = $saved.Stroke; $width = $saved.Width
                }
            }
            'cm' {
                if ($count -ge 6) {
                    $m = @()
                    foreach ($offset in 6..1) { $m += (Local-Number $operands[$count - $offset]) }
                    $ctm = Join-Matrix $m $ctm
                }
            }
            'w' { if ($count -ge 1) { $width = Local-Number $operands[$count - 1] } }
            'rg' { if ($count -ge 3) { $fill = 'rgb {0:0.###} {1:0.###} {2:0.###}' -f (Local-Number $operands[$count - 3]), (Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]) } }
            'RG' { if ($count -ge 3) { $stroke = 'rgb {0:0.###} {1:0.###} {2:0.###}' -f (Local-Number $operands[$count - 3]), (Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]) } }
            'g' { if ($count -ge 1) { $fill = 'gray {0:0.###}' -f (Local-Number $operands[$count - 1]) } }
            'G' { if ($count -ge 1) { $stroke = 'gray {0:0.###}' -f (Local-Number $operands[$count - 1]) } }
            'k' { if ($count -ge 4) { $fill = 'cmyk {0} {1} {2} {3}' -f $operands[$count - 4].Text, $operands[$count - 3].Text, $operands[$count - 2].Text, $operands[$count - 1].Text } }
            'K' { if ($count -ge 4) { $stroke = 'cmyk {0} {1} {2} {3}' -f $operands[$count - 4].Text, $operands[$count - 3].Text, $operands[$count - 2].Text, $operands[$count - 1].Text } }
            'scn' { if ($count -ge 1) { $fill = "scn $($operands[$count - 1].Text)" } }
            'SCN' { if ($count -ge 1) { $stroke = "scn $($operands[$count - 1].Text)" } }

            'm' {
                if ($count -ge 2) {
                    $current = @((Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $segments.Add('m(' + (Format-Point (& $device $current[0] $current[1])) + ')')
                }
            }
            'l' {
                if ($count -ge 2) {
                    $current = @((Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $segments.Add('l(' + (Format-Point (& $device $current[0] $current[1])) + ')')
                }
            }
            'c' {
                if ($count -ge 6) {
                    $c1 = & $device (Local-Number $operands[$count - 6]) (Local-Number $operands[$count - 5])
                    $c2 = & $device (Local-Number $operands[$count - 4]) (Local-Number $operands[$count - 3])
                    $current = @((Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $end = & $device $current[0] $current[1]
                    $segments.Add('c(' + (Format-Point $c1) + ' ' + (Format-Point $c2) + ' ' + (Format-Point $end) + ')')
                }
            }
            'v' {
                # First control point is the current point — the shorthand a spline writer uses when
                # the incoming tangent is already where the pen is, and one of the two forms Excel's
                # smoothed line can arrive in.
                if ($count -ge 4) {
                    $c1 = & $device $current[0] $current[1]
                    $c2 = & $device (Local-Number $operands[$count - 4]) (Local-Number $operands[$count - 3])
                    $current = @((Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $end = & $device $current[0] $current[1]
                    $segments.Add('v(' + (Format-Point $c1) + ' ' + (Format-Point $c2) + ' ' + (Format-Point $end) + ')')
                }
            }
            'y' {
                if ($count -ge 4) {
                    $c1 = & $device (Local-Number $operands[$count - 4]) (Local-Number $operands[$count - 3])
                    $current = @((Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $end = & $device $current[0] $current[1]
                    $segments.Add('y(' + (Format-Point $c1) + ' ' + (Format-Point $end) + ')')
                }
            }
            'h' { $segments.Add('h') }
            're' {
                if ($count -ge 4) {
                    $x = Local-Number $operands[$count - 4]
                    $y = Local-Number $operands[$count - 3]
                    $rectWidth = Local-Number $operands[$count - 2]
                    $rectHeight = Local-Number $operands[$count - 1]
                    $a = & $device $x $y
                    $b = & $device ($x + $rectWidth) ($y + $rectHeight)
                    $segments.Add('re(' + (Format-Point $a) + ' ' + (Format-Point $b) + ')')
                    $current = @($x, $y)
                }
            }

            'BT' {
                $textMatrix = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
                $lineMatrix = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
            }
            'Tf' {
                if ($count -ge 2) {
                    $font = $operands[$count - 2].Text
                    $fontSize = Local-Number $operands[$count - 1]
                }
            }
            'TL' { if ($count -ge 1) { $leading = Local-Number $operands[$count - 1] } }
            'Tm' {
                if ($count -ge 6) {
                    $m = @()
                    foreach ($offset in 6..1) { $m += (Local-Number $operands[$count - $offset]) }
                    $textMatrix = $m
                    $lineMatrix = $m
                }
            }
            'Td' {
                if ($count -ge 2) {
                    $shift = @(1.0, 0.0, 0.0, 1.0, (Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $lineMatrix = Join-Matrix $shift $lineMatrix
                    $textMatrix = $lineMatrix
                }
            }
            'TD' {
                if ($count -ge 2) {
                    $leading = -1.0 * (Local-Number $operands[$count - 1])
                    $shift = @(1.0, 0.0, 0.0, 1.0, (Local-Number $operands[$count - 2]), (Local-Number $operands[$count - 1]))
                    $lineMatrix = Join-Matrix $shift $lineMatrix
                    $textMatrix = $lineMatrix
                }
            }
            'T*' {
                $shift = @(1.0, 0.0, 0.0, 1.0, 0.0, (-1.0 * $leading))
                $lineMatrix = Join-Matrix $shift $lineMatrix
                $textMatrix = $lineMatrix
            }
            { $_ -in @('Tj', 'TJ', "'", '"') } {
                # The ORIGIN of the show-text operator, which is what a label-position measurement
                # wants. The advance is deliberately not tracked: it needs the font's glyph widths,
                # and this instrument does not read font programs.
                #
                # The decoded string is only readable when the font's encoding is a byte encoding.
                # Where Excel subsets to a CID font the bytes ARE glyph ids and the text column is
                # noise — the hex is printed beside it so the record can say which case it saw, and
                # the POSITION is the measurement either way.
                $full = Join-Matrix $textMatrix $ctm
                $origin = Convert-Point $full 0 0
                $shown = ''
                foreach ($operand in $operands) {
                    if ($operand.Kind -eq 'string') { $shown += $operand.Text }
                }
                $bytes = [Text.Encoding]::Latin1.GetBytes($shown)
                $hex = ($bytes | ForEach-Object { '{0:x2}' -f $_ }) -join ''
                $printable = ($shown -replace '[^\x20-\x7e]', '.')
                $lines.Add(('  text {0,-3} {1} {2:0.###}pt at ({3:0.###},{4:0.###})  "{5}"  <{6}>' -f
                        $op, $font, $fontSize, $origin[0], ($pageHeight - $origin[1]), $printable, $hex))
            }

            'Do' {
                # A placed image or form: its unit square maps through the CTM, so the CTM alone
                # gives the placed box.
                $a = Convert-Point $ctm 0 0
                $b = Convert-Point $ctm 1 1
                $x = [Math]::Min($a[0], $b[0])
                $top = $pageHeight - [Math]::Max($a[1], $b[1])
                $lines.Add(('  form {0,-24} at ({1:0.###},{2:0.###}) {3:0.###} x {4:0.###}' -f
                    ($operands | Where-Object { $_.Kind -eq 'name' } | Select-Object -Last 1).Text,
                        $x, $top, [Math]::Abs($b[0] - $a[0]), [Math]::Abs($b[1] - $a[1])))
            }

            { $_ -in @('S', 's', 'f', 'F', 'f*', 'B', 'B*', 'b', 'b*', 'n') } { & $flushPath $op }
            default { }
        }

        $operands.Clear()
    }

    return $lines
}

# Inflates every FlateDecode stream and returns the ones that look like page content. A chart page
# both constructs a path and paints it, and Excel writes CRLF inside its streams.
function Get-ContentStreams([string] $pdf) {
    $bytes = [IO.File]::ReadAllBytes($pdf)
    $latin = [Text.Encoding]::Latin1.GetString($bytes)
    $streams = [Collections.Generic.List[string]]::new()

    foreach ($match in [regex]::Matches($latin, 'stream\r?\n')) {
        $start = $match.Index + $match.Length
        $end = $latin.IndexOf('endstream', $start)
        if ($end -lt 0) { continue }
        $raw = New-Object byte[] ($end - $start)
        [Array]::Copy($bytes, $start, $raw, 0, $raw.Length)
        try {
            $source = New-Object IO.MemoryStream(, $raw)
            $source.Position = 2      # skip the 2-byte zlib header
            $inflate = New-Object IO.Compression.DeflateStream($source, [IO.Compression.CompressionMode]::Decompress)
            $sink = New-Object IO.MemoryStream
            $inflate.CopyTo($sink); $inflate.Dispose()
            $text = [Text.Encoding]::Latin1.GetString($sink.ToArray())
        }
        catch { continue }

        if ($text -match '(?m)^(BT|q)\s*$' -or $text -match '\bre\b') { $streams.Add($text) }
    }

    return $streams
}

function Get-PageHeight([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $box = [regex]::Match($latin, '/MediaBox\s*\[\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s*\]')
    if (-not $box.Success) { return 792.0 }
    return [double]$box.Groups[4].Value - [double]$box.Groups[2].Value
}

# --- the six M4 probe plans ------------------------------------------------------------------------
#
# One workbook per FS-05 M4 feature, one chart per WORKSHEET so that one exported page is one chart
# and no reading has to be attributed by guesswork. Each `Charts` row states the question it exists
# to answer; the record's observed tables are keyed on `Sheet`.

function Get-Plans {
    return @(
        @{
            Name = 'data-labels-defaults'
            Fixture = 'CHT/data-labels-defaults'
            Question = 'FS-05 §4.8 — the position token Excel writes per family, what each label shows, ' +
            'the number-format source, and where the label lands relative to the bar/point/slice.'
            Charts = @(
                # The six defaults. `ApplyDataLabels()` with no argument is the whole point: what
                # Excel chooses when nothing is asked for is exactly what §4.8's defaults sentence
                # has to state, and it cannot be read off a chart whose position we set.
                @{ Sheet = 'col-default'; Type = $XlColumnClustered; Data = 'bars'; Labels = $true }
                @{ Sheet = 'bar-default'; Type = $XlBarClustered; Data = 'bars'; Labels = $true }
                @{ Sheet = 'line-default'; Type = $XlLineMarkers; Data = 'bars'; Labels = $true }
                @{ Sheet = 'scatter-default'; Type = $XlXYScatterLines; Data = 'xy'; Labels = $true }
                @{ Sheet = 'pie-default'; Type = $XlPie; Data = 'pie'; Labels = $true }
                @{ Sheet = 'area-default'; Type = $XlArea; Data = 'bars'; Labels = $true }

                # The position calibration. One chart per enum value, so the `c:dLblPos` SPELLING is
                # mapped to the enum by Excel's own writer rather than from a remembered table, and
                # the offset in points is read off the same page. A value the family refuses is a
                # reading too — Set-Member records the refusal instead of ending the run.
                @{ Sheet = 'col-outEnd'; Type = $XlColumnClustered; Data = 'bars'; Labels = $true; Position = 'OutsideEnd' }
                @{ Sheet = 'col-inEnd'; Type = $XlColumnClustered; Data = 'bars'; Labels = $true; Position = 'InsideEnd' }
                @{ Sheet = 'col-ctr'; Type = $XlColumnClustered; Data = 'bars'; Labels = $true; Position = 'Center' }
                @{ Sheet = 'col-inBase'; Type = $XlColumnClustered; Data = 'bars'; Labels = $true; Position = 'InsideBase' }
                @{ Sheet = 'line-above'; Type = $XlLineMarkers; Data = 'bars'; Labels = $true; Position = 'Above' }
                @{ Sheet = 'line-below'; Type = $XlLineMarkers; Data = 'bars'; Labels = $true; Position = 'Below' }
                @{ Sheet = 'line-left'; Type = $XlLineMarkers; Data = 'bars'; Labels = $true; Position = 'Left' }
                @{ Sheet = 'line-right'; Type = $XlLineMarkers; Data = 'bars'; Labels = $true; Position = 'Right' }
                @{ Sheet = 'pie-bestFit'; Type = $XlPie; Data = 'pie'; Labels = $true; Position = 'BestFit' }

                # Leader lines and bestFit under pressure: long category names on a small pie is the
                # arm where Excel moves a label out of its slice, and `c:showLeaderLines` only means
                # something when a leader line is actually drawn.
                @{ Sheet = 'pie-leaders'; Type = $XlPie; Data = 'pie-long'; Labels = $true; Position = 'BestFit' }

                # Overlap. Twelve near-equal columns at the default 10 pt is the smallest chart where
                # default labels must collide. Whether Excel moves, drops or overlaps them is a rule
                # to state or an Open row — never an inference.
                @{ Sheet = 'col-crowded'; Type = $XlColumnClustered; Data = 'crowded'; Labels = $true }

                # The number-format source: a series whose cached values carry a format code, so
                # `c:numFmt @sourceLinked` can be read against what the label actually printed.
                @{ Sheet = 'col-numfmt'; Type = $XlColumnClustered; Data = 'money'; Labels = $true }
            )
        }
        @{
            Name = 'secondary-axis'
            Fixture = 'CHT/secondary-axis'
            Question = 'FS-05 §1 and §5 — how a series binds to a second value axis, that axis''s own ' +
            'auto-scale, its side, its gridlines, and the shape of the category axis paired with it.'
            Charts = @(
                # Two series a decade apart: if the secondary axis scaled with the primary the two
                # would be indistinguishable, so the ranges are chosen to make independence visible.
                @{ Sheet = 'two-axes'; Type = $XlColumnClustered; Data = 'decades'; Secondary = 2 }
                @{ Sheet = 'two-axes-line'; Type = $XlLineMarkers; Data = 'decades'; Secondary = 2 }
                # Every series on the secondary pair — the arm where the primary axis has no data of
                # its own, which is what settles whether its scale is computed or defaulted.
                @{ Sheet = 'all-secondary'; Type = $XlColumnClustered; Data = 'decades'; Secondary = 'all' }
            )
        }
        @{
            Name = 'date-axis'
            Fixture = 'CHT/date-axis'
            Question = 'FS-05 §5 — c:dateAx base unit, label density and lblOffset, and whether a gap in ' +
            'the dates is drawn as a positional scale or as one slot per point.'
            Charts = @(
                # The gap IS the measurement: 1, 2, 3, 10, 11, 12 January. One slot per point puts
                # the fourth point at 3/5 of the width; a positional time scale puts it at 9/11.
                @{ Sheet = 'gap-days'; Type = $XlLineMarkers; Data = 'dates-gap'; TimeScale = $true }
                @{ Sheet = 'gap-days-auto'; Type = $XlLineMarkers; Data = 'dates-gap' }
                # A year of month-ends, where the base unit Excel picks for itself is the reading.
                @{ Sheet = 'months'; Type = $XlLineMarkers; Data = 'dates-months'; TimeScale = $true }
            )
        }
        @{
            Name = 'smooth-curves'
            Fixture = 'CHT/smooth-curves'
            Question = 'FS-05 §3.2 and §3.5 — the curve Excel draws through a stated set of points, its ' +
            'endpoint condition, and whether markers sit on it.'
            Charts = @(
                # A stated, deliberately asymmetric set of points. A symmetric one cannot separate a
                # Catmull-Rom tangent from a mirrored one, and the endpoint condition is only visible
                # where the first two points differ from the last two.
                @{ Sheet = 'line-smooth'; Type = $XlLineMarkers; Data = 'curve'; Smooth = $true }
                @{ Sheet = 'line-straight'; Type = $XlLineMarkers; Data = 'curve'; Smooth = $false }
                @{ Sheet = 'scatter-smooth'; Type = $XlXYScatterSmooth; Data = 'xy-curve' }
                # Unevenly spaced x on a scatter: a chord-length-parameterised spline and a uniform
                # one agree on equal spacing and nowhere else.
                @{ Sheet = 'scatter-uneven'; Type = $XlXYScatterSmooth; Data = 'xy-uneven' }
            )
        }
        @{
            Name = 'manual-layout'
            Fixture = 'CHT/manual-layout'
            Question = 'FS-05 §4.5 — which rectangle a c:manualLayout fraction is a fraction OF, what ' +
            'layoutTarget inner changes, and where the axis labels go around it.'
            Charts = @(
                # Setting PlotArea.Left/Top/Width/Height and PlotArea.Inside* are two different
                # requests; Excel writes `c:layoutTarget` for one of them. Which is the reading.
                @{ Sheet = 'outer'; Type = $XlColumnClustered; Data = 'bars'; Layout = 'outer' }
                @{ Sheet = 'inner'; Type = $XlColumnClustered; Data = 'bars'; Layout = 'inner' }
                # A second frame SIZE with the same requested rectangle. If the written fractions are
                # identical across the two, the denominator is the chart area; if they differ, it is
                # not — and one chart cannot tell those apart.
                @{ Sheet = 'inner-wide'; Type = $XlColumnClustered; Data = 'bars'; Layout = 'inner'; Frame = @(540.0, 240.0) }
            )
        }
        @{
            Name = 'pie-explosion'
            Fixture = 'CHT/pie-explosion'
            Question = 'FS-05 §3.3 — what c:explosion val=N moves a slice by, whether it is per slice or ' +
            'per chart, and how the automatic radius shrinks to fit.'
            Charts = @(
                # The whole series at three magnitudes, so the offset is read as a FUNCTION of N
                # rather than at one point, and the radius shrink is visible against `none`.
                @{ Sheet = 'none'; Type = $XlPie; Data = 'pie' }
                @{ Sheet = 'all-10'; Type = $XlPie; Data = 'pie'; Explosion = @{ All = 10 } }
                @{ Sheet = 'all-25'; Type = $XlPie; Data = 'pie'; Explosion = @{ All = 25 } }
                @{ Sheet = 'all-50'; Type = $XlPie; Data = 'pie'; Explosion = @{ All = 50 } }
                # One slice only: the arm that separates "the chart's radius shrank" from "this slice
                # moved", which the whole-series charts above cannot.
                @{ Sheet = 'one-25'; Type = $XlPie; Data = 'pie'; Explosion = @{ Point = 2; Value = 25 } }
            )
        }
    )
}

# --- the eight M6 probe plans ---------------------------------------------------------------------
#
# FS-05's M6 column is two rows and two registry ids over twelve constructs, and each gets one
# sentence: "series not rendered, W4003" and "W4002, F-CHT-other". These plans measure what Excel
# writes and what it draws for each, so the FS text the M6 implementation children read is backed by
# a row in the record rather than by a recollection.
#
# Seven of the eight are committed as `spec/fixtures/CHT/*`; `chartex-families` is a READ-OUT only —
# `CHT/chartex` is already in the tree (RE-1240 authored it for Open 13) and this run cites that
# fixture rather than authoring a second workbook over the same question.

function Get-M6Plans {
    return @(
        @{
            Name = 'stacked-groupings'
            Fixture = 'CHT/stacked-groupings'
            Question = 'FS-05 §3.1/§3.2/§3.4 — the cumulative rule per category (which direction a ' +
            'negative stacks, and in what order), the overlap Excel writes for a stacked bar, the ' +
            'value-axis scale over the stacked totals, percentStacked''s axis and label format, a ' +
            'blank inside a stack, and legend order.'
            Charts = @(
                # The three families, each in both groupings. One workbook rather than three,
                # because the cumulative rule is the SAME question on all of them and a difference
                # between families is only visible when they are read off one run.
                @{ Sheet = 'col-stacked'; Type = $XlColumnStacked; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'col-stacked100'; Type = $XlColumnStacked100; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'bar-stacked'; Type = $XlBarStacked; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'bar-stacked100'; Type = $XlBarStacked100; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'line-stacked'; Type = $XlLineMarkersStacked; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'line-stacked100'; Type = $XlLineMarkersStacked100; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'area-stacked'; Type = $XlAreaStacked; Data = 'stack'; Group = $true; Axes = $true }
                @{ Sheet = 'area-stacked100'; Type = $XlAreaStacked100; Data = 'stack'; Group = $true; Axes = $true }

                # Mixed signs, with the negative in a DIFFERENT position in each category — last,
                # first, middle, then two of them. A single sign pattern cannot separate "stack in
                # series order within each sign" from "stack the positives then the negatives".
                @{ Sheet = 'col-stacked-neg'; Type = $XlColumnStacked; Data = 'stack-neg'; Group = $true; Axes = $true }
                @{ Sheet = 'area-stacked-neg'; Type = $XlAreaStacked; Data = 'stack-neg'; Group = $true; Axes = $true }

                # A blank in the MIDDLE series of the second category: whether the stack above it
                # closes up onto the series below or floats at the height the blank would have left.
                @{ Sheet = 'col-stacked-gap'; Type = $XlColumnStacked; Data = 'stack-gap'; Group = $true; Axes = $true }
                @{ Sheet = 'line-stacked-gap'; Type = $XlLineMarkersStacked; Data = 'stack-gap'; Group = $true; Axes = $true }

                # Legend at `r` — a single column, so top-to-bottom order is readable — and its
                # CONTROL beside it, the same data and the same legend on a CLUSTERED chart. One of
                # the two on its own cannot say whether an order this section has to state belongs
                # to the stacking or to every vertical legend in FS-05 §9.
                @{ Sheet = 'col-stacked-legend'; Type = $XlColumnStacked; Data = 'stack'; Legend = 'r'; Group = $true }
                @{ Sheet = 'col-clustered-legend'; Type = $XlColumnClustered; Data = 'stack'; Legend = 'r'; Group = $true }
            )
        }
        @{
            Name = 'doughnut-ofpie'
            Fixture = 'CHT/doughnut-ofpie'
            Question = 'FS-05 §3.3''s neighbours — c:holeSize''s default and geometry, multiple series ' +
            'as rings and their order, firstSliceAng on a ring chart; and ofPie''s c:ofPieType, ' +
            'c:splitType, c:secondPieSize, c:gapWidth, its two-plot layout and its connector lines.'
            Charts = @(
                @{ Sheet = 'doughnut'; Type = $XlDoughnut; Data = 'pie'; Group = $true }
                # Two series: the ring ORDER (inner→outer vs outer→inner) is the reading, and it
                # needs two rings of different values to be visible at all.
                @{ Sheet = 'doughnut-rings'; Type = $XlDoughnut; Data = 'rings'; Group = $true }
                @{ Sheet = 'doughnut-angle'; Type = $XlDoughnut; Data = 'pie'; FirstSliceAngle = 90; Group = $true }
                # An EXPLICIT hole size, so the default read off `doughnut` above is separable from
                # the geometry the number produces.
                @{ Sheet = 'doughnut-hole25'; Type = $XlDoughnut; Data = 'pie'; HoleSize = 25; Group = $true }
                @{ Sheet = 'pieofpie'; Type = $XlPieOfPie; Data = 'ofpie'; Group = $true }
                @{ Sheet = 'barofpie'; Type = $XlBarOfPie; Data = 'ofpie'; Group = $true }
                @{ Sheet = 'pieofpie-split'; Type = $XlPieOfPie; Data = 'ofpie'; Group = $true
                    OfPie = @{ SplitType = $XlSplitByPercentValue; SplitValue = 10.0; SecondPlotSize = 60.0; GapWidth = 150 } }
            )
        }
        @{
            Name = 'radar'
            Fixture = 'CHT/radar'
            Question = 'FS-05 — c:radarStyle standard/marker/filled, the polar axes, where the ' +
            'category labels sit around the plot, and what a radial gridline is.'
            Charts = @(
                # Six categories: 60° apart, so a spoke angle is unambiguous and the first one's
                # direction (12 o''clock vs 3 o''clock) is readable from one point.
                @{ Sheet = 'radar'; Type = $XlRadar; Data = 'radar'; Group = $true; Axes = $true }
                @{ Sheet = 'radar-markers'; Type = $XlRadarMarkers; Data = 'radar'; Group = $true; Axes = $true }
                @{ Sheet = 'radar-filled'; Type = $XlRadarFilled; Data = 'radar'; Group = $true; Axes = $true }
                # Two series, so overpaint order and the shared radial scale are both visible.
                @{ Sheet = 'radar-two'; Type = $XlRadarMarkers; Data = 'radar2'; Group = $true; Axes = $true }
            )
        }
        @{
            Name = 'bubble'
            Fixture = 'CHT/bubble'
            Question = 'FS-05 — c:bubbleScale, c:sizeRepresents area vs width, c:showNegBubbles, and ' +
            'the size→radius law.'
            Charts = @(
                # Sizes 4, 16, 36, 64 — perfect squares BY CONSTRUCTION. Under `area` the radii go
                # 2, 4, 6, 8 (∝√size); under `width` they go 4, 16, 36, 64 (∝size). No other data
                # set separates the two laws from four points.
                @{ Sheet = 'bubble'; Type = $XlBubble; Data = 'bubble'; Group = $true; Axes = $true }
                @{ Sheet = 'bubble-scale50'; Type = $XlBubble; Data = 'bubble'; Group = $true; Axes = $true; Bubble = @{ Scale = 50 } }
                @{ Sheet = 'bubble-scale200'; Type = $XlBubble; Data = 'bubble'; Group = $true; Axes = $true; Bubble = @{ Scale = 200 } }
                @{ Sheet = 'bubble-width'; Type = $XlBubble; Data = 'bubble'; Group = $true; Axes = $true; Bubble = @{ SizeRepresents = $XlSizeIsWidth } }
                @{ Sheet = 'bubble-neg'; Type = $XlBubble; Data = 'bubble-neg'; Group = $true; Axes = $true; Bubble = @{ ShowNegative = $true } }
            )
        }
        @{
            Name = 'stock'
            Fixture = 'CHT/stock'
            Order = 'data-first'
            Question = 'FS-05 — which series role each c:idx carries in the four stock layouts, what ' +
            'c:upDownBars and c:hiLowLines are drawn as, and the tick widths.'
            Charts = @(
                # The four layouts Excel offers, in the column order each one REQUIRES. The role of
                # a series is positional in a stock chart and that is exactly the fact to record.
                @{ Sheet = 'hlc'; Type = $XlStockHLC; Data = 'stock-hlc'; Group = $true; Axes = $true }
                @{ Sheet = 'ohlc'; Type = $XlStockOHLC; Data = 'stock-ohlc'; Group = $true; Axes = $true }
                @{ Sheet = 'vhlc'; Type = $XlStockVHLC; Data = 'stock-vhlc'; Group = $true; Axes = $true }
                @{ Sheet = 'vohlc'; Type = $XlStockVOHLC; Data = 'stock-vohlc'; Group = $true; Axes = $true }
            )
        }
        @{
            Name = 'surface'
            Fixture = 'CHT/surface'
            Order = 'data-first'
            Question = 'FS-05''s purpose line says "no raster". Whether Excel''s own PDF export draws a ' +
            'surface chart as vector bands or as a placed bitmap decides whether the family can be ' +
            'stated at all — and it is read from the export''s image census, not from taste.'
            Charts = @(
                @{ Sheet = 'surface'; Type = $XlSurface; Data = 'surface'; Group = $true; Axes = $true }
                @{ Sheet = 'wireframe'; Type = $XlSurfaceWireframe; Data = 'surface'; Group = $true; Axes = $true }
                @{ Sheet = 'topview'; Type = $XlSurfaceTopView; Data = 'surface'; Group = $true; Axes = $true }
            )
        }
        @{
            Name = 'view3d'
            Fixture = 'CHT/view3d'
            Order = 'data-first'
            Question = 'FS-05 — c:view3D rotX/rotY/perspective/rAngAx and the c:floor/c:sideWall/' +
            'c:backWall Excel writes, read off the export for a KNOWN box so the projection is a ' +
            'measurement rather than a description.'
            Charts = @(
                # The known box FIRST: one series, one category, so the only closed figures on the
                # page are the plot cube's three faces and the one column standing in it. Every
                # later sheet's projection is read against this one.
                @{ Sheet = 'cube'; Type = $Xl3DColumnClustered; Data = 'cube'; Group = $true; View3D = @{} }
                @{ Sheet = 'bar3d'; Type = $Xl3DColumnClustered; Data = 'bars3d'; Group = $true; View3D = @{} }
                # An explicitly stated view, so the written rotX/rotY/perspective are separable from
                # the defaults the sheets above record.
                @{ Sheet = 'bar3d-view'; Type = $Xl3DColumnClustered; Data = 'bars3d'; Group = $true
                    View3D = @{ Elevation = 30; Rotation = 40; Perspective = 30; RightAngleAxes = $false } }
                # Right-angle axes ON at zero rotation: the degenerate case, where the projection
                # collapses onto the 2-D counterpart and the depth axis is the only difference.
                @{ Sheet = 'bar3d-flat'; Type = $Xl3DColumnClustered; Data = 'bars3d'; Group = $true
                    View3D = @{ Elevation = 0; Rotation = 0; RightAngleAxes = $true } }
                @{ Sheet = 'line3d'; Type = $Xl3DLine; Data = 'bars3d'; Group = $true; View3D = @{} }
                @{ Sheet = 'pie3d'; Type = $Xl3DPie; Data = 'pie'; Group = $true; View3D = @{} }
                @{ Sheet = 'area3d'; Type = $Xl3DArea; Data = 'bars3d'; Group = $true; View3D = @{} }
            )
        }
        @{
            # READ-OUT ONLY — not staged into spec/fixtures. `CHT/chartex` already carries a treemap
            # and a sunburst Excel saved, and this plan exists to reach the OTHER four kinds and to
            # answer one question per family: does the FILE state the layout, or does Excel compute
            # it? A second committed chartEx workbook would restate what the sibling already pinned.
            Name = 'chartex-families'
            Fixture = '(read-out only — cites CHT/chartex)'
            Question = 'FS-05 §1/§12 — per chartEx family, whether a deterministic layout is stated ' +
            'by the file (bins, sort order, colours) or computed by Excel''s own algorithms.'
            Method = 'AddChart2'
            Charts = @(
                @{ Sheet = 'treemap'; Type = $XlTreemap; Data = 'chartex-hier' }
                @{ Sheet = 'sunburst'; Type = $XlSunburst; Data = 'chartex-hier' }
                @{ Sheet = 'histogram'; Type = $XlHistogram; Data = 'chartex-num' }
                @{ Sheet = 'pareto'; Type = $XlPareto; Data = 'chartex-num' }
                @{ Sheet = 'boxwhisker'; Type = $XlBoxwhisker; Data = 'chartex-num' }
                @{ Sheet = 'waterfall'; Type = $XlWaterfall; Data = 'chartex-flow' }
                @{ Sheet = 'funnel'; Type = $XlFunnel; Data = 'chartex-funnel' }
            )
        }
    )
}

# The data sets, by name. Values are stated here rather than generated: every number a record quotes
# has to be re-derivable from this file alone.
function Set-PlanData([object] $sheet, [string] $data) {
    switch ($data) {
        'bars' {
            $categories = @('Alpha', 'Beta', 'Gamma', 'Delta')
            $values = @(42.0, 17.5, 63.0, 28.25)
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'Value'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B5'
        }
        'money' {
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'Value'
            $values = @(1234.5, 987.25, 2500.0, 410.75)
            for ($row = 0; $row -lt $values.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 "Item $($row + 1)"
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            $sheet.Range('B2:B5').NumberFormat = '$#,##0.00'
            return 'A1:B5'
        }
        'crowded' {
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'Value'
            for ($row = 1; $row -le 12; $row++) {
                Set-Cell $sheet ($row + 1) 1 "C$row"
                Set-Cell $sheet ($row + 1) 2 (100.0 + $row)
            }
            return 'A1:B13'
        }
        'pie' {
            $categories = @('North', 'South', 'East', 'West')
            $values = @(35.0, 25.0, 22.0, 18.0)
            Set-Cell $sheet 1 1 'Region'; Set-Cell $sheet 1 2 'Share'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B5'
        }
        'pie-long' {
            $categories = @(
                'Northern regional division',
                'Southern regional division',
                'Eastern regional division',
                'Western regional division',
                'Central regional division')
            $values = @(30.0, 26.0, 20.0, 16.0, 8.0)
            Set-Cell $sheet 1 1 'Region'; Set-Cell $sheet 1 2 'Share'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B6'
        }
        'decades' {
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'Units'; Set-Cell $sheet 1 3 'Revenue'
            $units = @(12.0, 19.0, 7.0, 15.0)
            $revenue = @(1400.0, 2100.0, 800.0, 1750.0)
            for ($row = 0; $row -lt $units.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 "Q$($row + 1)"
                Set-Cell $sheet ($row + 2) 2 $units[$row]
                Set-Cell $sheet ($row + 2) 3 $revenue[$row]
            }
            return 'A1:C5'
        }
        'dates-gap' {
            # 1, 2, 3, 10, 11, 12 January 2024 — serials 45292…45303, written as serials so no
            # locale-dependent date parsing sits between the plan and the cell.
            $serials = @(45292.0, 45293.0, 45294.0, 45301.0, 45302.0, 45303.0)
            $values = @(10.0, 14.0, 11.0, 26.0, 24.0, 29.0)
            Set-Cell $sheet 1 1 'Date'; Set-Cell $sheet 1 2 'Value'
            for ($row = 0; $row -lt $serials.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $serials[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            $sheet.Range('A2:A7').NumberFormat = 'yyyy-mm-dd'
            return 'A1:B7'
        }
        'dates-months' {
            # Month ends across 2024: the calendar step is deliberately unequal in days (31, 29, 31…)
            # so an equal-days scale and an equal-months one place the points differently.
            $serials = @(45322.0, 45351.0, 45382.0, 45412.0, 45443.0, 45473.0)
            $values = @(5.0, 9.0, 4.0, 12.0, 8.0, 15.0)
            Set-Cell $sheet 1 1 'Month'; Set-Cell $sheet 1 2 'Value'
            for ($row = 0; $row -lt $serials.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $serials[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            $sheet.Range('A2:A7').NumberFormat = 'yyyy-mm-dd'
            return 'A1:B7'
        }
        'curve' {
            # Asymmetric by construction, with one interior reversal: a symmetric set cannot
            # distinguish a Catmull-Rom tangent from its mirror, and a monotone one hides the
            # overshoot a tension parameter controls.
            $values = @(10.0, 40.0, 25.0, 70.0, 55.0, 90.0)
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'
            for ($row = 0; $row -lt $values.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 "P$($row + 1)"
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B7'
        }
        'xy' {
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'
            $xs = @(1.0, 2.0, 3.0, 4.0, 5.0)
            $ys = @(12.0, 30.0, 21.0, 45.0, 38.0)
            for ($row = 0; $row -lt $xs.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $xs[$row]
                Set-Cell $sheet ($row + 2) 2 $ys[$row]
            }
            return 'A1:B6'
        }
        'xy-curve' {
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'
            $xs = @(1.0, 2.0, 3.0, 4.0, 5.0, 6.0)
            $ys = @(10.0, 40.0, 25.0, 70.0, 55.0, 90.0)
            for ($row = 0; $row -lt $xs.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $xs[$row]
                Set-Cell $sheet ($row + 2) 2 $ys[$row]
            }
            return 'A1:B7'
        }
        'xy-uneven' {
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'
            $xs = @(1.0, 1.5, 4.0, 4.4, 9.0, 12.0)
            $ys = @(10.0, 40.0, 25.0, 70.0, 55.0, 90.0)
            for ($row = 0; $row -lt $xs.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $xs[$row]
                Set-Cell $sheet ($row + 2) 2 $ys[$row]
            }
            return 'A1:B7'
        }
        # --- M6 data sets ---------------------------------------------------------------------

        'stack' {
            # Three series over four categories, with four DISTINCT totals (45, 47, 80, 42) none of
            # which equals any single point. That is what separates "the value axis is scaled over
            # the stacked totals" from "over the individual values": the first gives an axis whose
            # maximum clears 80, the second one that clears 40.
            $categories = @('Q1', 'Q2', 'Q3', 'Q4')
            $a = @(10.0, 20.0, 15.0, 25.0)
            $b = @(30.0, 12.0, 25.0, 5.0)
            $c = @(5.0, 15.0, 40.0, 12.0)
            Set-Cell $sheet 1 1 'Quarter'; Set-Cell $sheet 1 2 'Alpha'; Set-Cell $sheet 1 3 'Beta'; Set-Cell $sheet 1 4 'Gamma'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $a[$row]
                Set-Cell $sheet ($row + 2) 3 $b[$row]
                Set-Cell $sheet ($row + 2) 4 $c[$row]
            }
            return 'A1:D5'
        }
        'stack-neg' {
            # Mixed signs, and the negative sits in a DIFFERENT series in each category — Gamma,
            # Alpha, Beta, then two at once. One sign pattern cannot separate "each sign stacks in
            # series order" from "the positives stack, then the negatives"; four different ones can.
            $categories = @('Q1', 'Q2', 'Q3', 'Q4')
            $a = @(10.0, -10.0, 20.0, -5.0)
            $b = @(20.0, 15.0, -15.0, -20.0)
            $c = @(-5.0, 25.0, 10.0, 12.0)
            Set-Cell $sheet 1 1 'Quarter'; Set-Cell $sheet 1 2 'Alpha'; Set-Cell $sheet 1 3 'Beta'; Set-Cell $sheet 1 4 'Gamma'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $a[$row]
                Set-Cell $sheet ($row + 2) 3 $b[$row]
                Set-Cell $sheet ($row + 2) 4 $c[$row]
            }
            return 'A1:D5'
        }
        'stack-gap' {
            # `stack` with Beta's Q2 cell left EMPTY — the middle series of the middle stack. The
            # reading is whether Gamma closes up onto Alpha or floats at Alpha+Beta's height.
            $categories = @('Q1', 'Q2', 'Q3', 'Q4')
            $a = @(10.0, 20.0, 15.0, 25.0)
            $b = @(30.0, $null, 25.0, 5.0)
            $c = @(5.0, 15.0, 40.0, 12.0)
            Set-Cell $sheet 1 1 'Quarter'; Set-Cell $sheet 1 2 'Alpha'; Set-Cell $sheet 1 3 'Beta'; Set-Cell $sheet 1 4 'Gamma'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $a[$row]
                if ($null -ne $b[$row]) { Set-Cell $sheet ($row + 2) 3 $b[$row] }
                Set-Cell $sheet ($row + 2) 4 $c[$row]
            }
            return 'A1:D5'
        }
        'rings' {
            # Two series over four categories: a doughnut draws one RING per series and the order
            # they are drawn in (inner→outer or the reverse) is the question. The two series are
            # given different totals so a ring can be identified by its slice angles alone.
            $categories = @('North', 'South', 'East', 'West')
            $inner = @(35.0, 25.0, 22.0, 18.0)
            $outer = @(10.0, 40.0, 30.0, 20.0)
            Set-Cell $sheet 1 1 'Region'; Set-Cell $sheet 1 2 'First'; Set-Cell $sheet 1 3 'Second'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $inner[$row]
                Set-Cell $sheet ($row + 2) 3 $outer[$row]
            }
            return 'A1:C5'
        }
        'ofpie' {
            # Six points with a long tail: an ofPie chart only has a second plot when some points
            # are small enough to be split out, and the default split is by position (the last N).
            $categories = @('Alpha', 'Beta', 'Gamma', 'Delta', 'Epsilon', 'Zeta')
            $values = @(40.0, 30.0, 15.0, 8.0, 5.0, 2.0)
            Set-Cell $sheet 1 1 'Item'; Set-Cell $sheet 1 2 'Share'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B7'
        }
        'radar' {
            # Six categories = 60° apart, so a spoke's angle is unambiguous and the direction the
            # first category points in is readable from one vertex.
            $categories = @('A', 'B', 'C', 'D', 'E', 'F')
            $values = @(30.0, 45.0, 20.0, 50.0, 35.0, 25.0)
            Set-Cell $sheet 1 1 'Axis'; Set-Cell $sheet 1 2 'Score'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B7'
        }
        'radar2' {
            $categories = @('A', 'B', 'C', 'D', 'E', 'F')
            $first = @(30.0, 45.0, 20.0, 50.0, 35.0, 25.0)
            $second = @(20.0, 25.0, 40.0, 15.0, 45.0, 30.0)
            Set-Cell $sheet 1 1 'Axis'; Set-Cell $sheet 1 2 'First'; Set-Cell $sheet 1 3 'Second'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $first[$row]
                Set-Cell $sheet ($row + 2) 3 $second[$row]
            }
            return 'A1:C7'
        }
        'bubble' {
            # Sizes 4, 16, 36, 64 are perfect squares BY CONSTRUCTION, and that is the whole point:
            # under `sizeRepresents area` the radii are proportional to 2, 4, 6, 8, under `width` to
            # 4, 16, 36, 64. Four points settle the law; a smooth ramp would not.
            $xs = @(1.0, 2.0, 3.0, 4.0)
            $ys = @(20.0, 35.0, 25.0, 45.0)
            $sizes = @(4.0, 16.0, 36.0, 64.0)
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'; Set-Cell $sheet 1 3 'Size'
            for ($row = 0; $row -lt $xs.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $xs[$row]
                Set-Cell $sheet ($row + 2) 2 $ys[$row]
                Set-Cell $sheet ($row + 2) 3 $sizes[$row]
            }
            return 'A1:C5'
        }
        'bubble-neg' {
            $xs = @(1.0, 2.0, 3.0, 4.0)
            $ys = @(20.0, 35.0, 25.0, 45.0)
            $sizes = @(16.0, -16.0, 36.0, -36.0)
            Set-Cell $sheet 1 1 'X'; Set-Cell $sheet 1 2 'Y'; Set-Cell $sheet 1 3 'Size'
            for ($row = 0; $row -lt $xs.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $xs[$row]
                Set-Cell $sheet ($row + 2) 2 $ys[$row]
                Set-Cell $sheet ($row + 2) 3 $sizes[$row]
            }
            return 'A1:C5'
        }
        'stock-hlc' {
            # A stock chart's series roles are POSITIONAL — the column order is the layout — so each
            # of the four sets below states the columns the family requires and nothing else.
            # Closes cross their opens in both directions (up, down, up, down, up) so up/down bars
            # have both states to draw.
            $days = @('D1', 'D2', 'D3', 'D4', 'D5')
            $high = @(30.0, 34.0, 31.0, 36.0, 33.0)
            $low = @(22.0, 25.0, 24.0, 28.0, 26.0)
            $close = @(27.0, 26.0, 30.0, 29.0, 32.0)
            Set-Cell $sheet 1 1 'Day'; Set-Cell $sheet 1 2 'High'; Set-Cell $sheet 1 3 'Low'; Set-Cell $sheet 1 4 'Close'
            for ($row = 0; $row -lt $days.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $days[$row]
                Set-Cell $sheet ($row + 2) 2 $high[$row]
                Set-Cell $sheet ($row + 2) 3 $low[$row]
                Set-Cell $sheet ($row + 2) 4 $close[$row]
            }
            return 'A1:D6'
        }
        'stock-ohlc' {
            $days = @('D1', 'D2', 'D3', 'D4', 'D5')
            $open = @(24.0, 31.0, 25.0, 34.0, 27.0)
            $high = @(30.0, 34.0, 31.0, 36.0, 33.0)
            $low = @(22.0, 25.0, 24.0, 28.0, 26.0)
            $close = @(27.0, 26.0, 30.0, 29.0, 32.0)
            Set-Cell $sheet 1 1 'Day'; Set-Cell $sheet 1 2 'Open'; Set-Cell $sheet 1 3 'High'
            Set-Cell $sheet 1 4 'Low'; Set-Cell $sheet 1 5 'Close'
            for ($row = 0; $row -lt $days.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $days[$row]
                Set-Cell $sheet ($row + 2) 2 $open[$row]
                Set-Cell $sheet ($row + 2) 3 $high[$row]
                Set-Cell $sheet ($row + 2) 4 $low[$row]
                Set-Cell $sheet ($row + 2) 5 $close[$row]
            }
            return 'A1:E6'
        }
        'stock-vhlc' {
            $days = @('D1', 'D2', 'D3', 'D4', 'D5')
            $volume = @(1000.0, 1500.0, 1200.0, 1800.0, 1400.0)
            $high = @(30.0, 34.0, 31.0, 36.0, 33.0)
            $low = @(22.0, 25.0, 24.0, 28.0, 26.0)
            $close = @(27.0, 26.0, 30.0, 29.0, 32.0)
            Set-Cell $sheet 1 1 'Day'; Set-Cell $sheet 1 2 'Volume'; Set-Cell $sheet 1 3 'High'
            Set-Cell $sheet 1 4 'Low'; Set-Cell $sheet 1 5 'Close'
            for ($row = 0; $row -lt $days.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $days[$row]
                Set-Cell $sheet ($row + 2) 2 $volume[$row]
                Set-Cell $sheet ($row + 2) 3 $high[$row]
                Set-Cell $sheet ($row + 2) 4 $low[$row]
                Set-Cell $sheet ($row + 2) 5 $close[$row]
            }
            return 'A1:E6'
        }
        'stock-vohlc' {
            $days = @('D1', 'D2', 'D3', 'D4', 'D5')
            $volume = @(1000.0, 1500.0, 1200.0, 1800.0, 1400.0)
            $open = @(24.0, 31.0, 25.0, 34.0, 27.0)
            $high = @(30.0, 34.0, 31.0, 36.0, 33.0)
            $low = @(22.0, 25.0, 24.0, 28.0, 26.0)
            $close = @(27.0, 26.0, 30.0, 29.0, 32.0)
            Set-Cell $sheet 1 1 'Day'; Set-Cell $sheet 1 2 'Volume'; Set-Cell $sheet 1 3 'Open'
            Set-Cell $sheet 1 4 'High'; Set-Cell $sheet 1 5 'Low'; Set-Cell $sheet 1 6 'Close'
            for ($row = 0; $row -lt $days.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $days[$row]
                Set-Cell $sheet ($row + 2) 2 $volume[$row]
                Set-Cell $sheet ($row + 2) 3 $open[$row]
                Set-Cell $sheet ($row + 2) 4 $high[$row]
                Set-Cell $sheet ($row + 2) 5 $low[$row]
                Set-Cell $sheet ($row + 2) 6 $close[$row]
            }
            return 'A1:F6'
        }
        'surface' {
            # A 5 × 5 grid with a saddle in it, so the bands the value axis cuts the surface into
            # are distinct and a band boundary is a readable contour rather than a straight line.
            $grid = @(
                @(10.0, 18.0, 26.0, 18.0, 10.0),
                @(18.0, 30.0, 42.0, 30.0, 18.0),
                @(26.0, 42.0, 14.0, 42.0, 26.0),
                @(18.0, 30.0, 42.0, 30.0, 18.0),
                @(10.0, 18.0, 26.0, 18.0, 10.0))
            Set-Cell $sheet 1 1 'Row'
            for ($column = 0; $column -lt 5; $column++) { Set-Cell $sheet 1 ($column + 2) "S$($column + 1)" }
            for ($row = 0; $row -lt 5; $row++) {
                Set-Cell $sheet ($row + 2) 1 "R$($row + 1)"
                for ($column = 0; $column -lt 5; $column++) {
                    Set-Cell $sheet ($row + 2) ($column + 2) $grid[$row][$column]
                }
            }
            return 'A1:F6'
        }
        'cube' {
            # ONE series, ONE category. The only closed figures the page then carries are the plot
            # cube's faces and the single column standing in it, so the projection can be read off
            # named corners instead of guessed from a thicket of overlapping boxes.
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'Value'
            Set-Cell $sheet 2 1 'Only'; Set-Cell $sheet 2 2 100.0
            return 'A1:B2'
        }
        'bars3d' {
            # Two series over three categories: enough for a depth axis to exist (a 3-D chart with
            # one series has none to read) and few enough that every box stays separable.
            $categories = @('Alpha', 'Beta', 'Gamma')
            $first = @(40.0, 25.0, 55.0)
            $second = @(20.0, 45.0, 30.0)
            Set-Cell $sheet 1 1 'Category'; Set-Cell $sheet 1 2 'First'; Set-Cell $sheet 1 3 'Second'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $first[$row]
                Set-Cell $sheet ($row + 2) 3 $second[$row]
            }
            return 'A1:C4'
        }
        'chartex-hier' {
            # A two-level hierarchy — the shape a treemap and a sunburst need, and the same one
            # `CHT/chartex` carries, so the two runs' markup is comparable.
            $rows = @(
                @('North', 'Alpha', 120.0), @('North', 'Beta', 80.0),
                @('South', 'Alpha', 60.0), @('South', 'Beta', 140.0),
                @('East', 'Alpha', 95.0), @('East', 'Beta', 45.0))
            Set-Cell $sheet 1 1 'Region'; Set-Cell $sheet 1 2 'Product'; Set-Cell $sheet 1 3 'Sales'
            for ($row = 0; $row -lt $rows.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 ([string]$rows[$row][0])
                Set-Cell $sheet ($row + 2) 2 ([string]$rows[$row][1])
                Set-Cell $sheet ($row + 2) 3 ([double]$rows[$row][2])
            }
            return 'A1:C7'
        }
        'chartex-num' {
            # A single numeric column: what a histogram, a Pareto and a box-and-whisker bin or
            # summarise. Twenty values with a deliberate spread, so a bin count Excel chooses for
            # itself is a reading rather than a coincidence of three points.
            $values = @(
                4.0, 7.0, 7.0, 12.0, 13.0, 15.0, 15.0, 16.0, 18.0, 19.0,
                21.0, 22.0, 24.0, 27.0, 29.0, 31.0, 36.0, 44.0, 52.0, 68.0)
            Set-Cell $sheet 1 1 'Measure'
            for ($row = 0; $row -lt $values.Count; $row++) { Set-Cell $sheet ($row + 2) 1 $values[$row] }
            return "A1:A$($values.Count + 1)"
        }
        'chartex-flow' {
            # Signed deltas around a base — the shape a waterfall is for, with one explicit total.
            $categories = @('Start', 'Sales', 'Returns', 'Costs', 'Other', 'End')
            $values = @(100.0, 45.0, -18.0, -30.0, 12.0, 109.0)
            Set-Cell $sheet 1 1 'Step'; Set-Cell $sheet 1 2 'Delta'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B7'
        }
        'chartex-funnel' {
            $categories = @('Visits', 'Signups', 'Trials', 'Quotes', 'Orders')
            $values = @(1000.0, 620.0, 310.0, 140.0, 55.0)
            Set-Cell $sheet 1 1 'Stage'; Set-Cell $sheet 1 2 'Count'
            for ($row = 0; $row -lt $categories.Count; $row++) {
                Set-Cell $sheet ($row + 2) 1 $categories[$row]
                Set-Cell $sheet ($row + 2) 2 $values[$row]
            }
            return 'A1:B6'
        }
        default { throw "unknown data set '$data'" }
    }
}

function Add-PlanChart([object] $sheet, [object] $plan, [object] $spec, [string] $source) {
    $frame = if ($spec.ContainsKey('Frame')) { $spec.Frame } else { @($FrameWidth, $FrameHeight) }
    $report = [Collections.Generic.List[string]]::new()

    # A chartEx family is not reachable through `ChartType` at all — `Shapes.AddChart2` is the only
    # door, and it takes the type up front. The plan says which door, and a refusal is RECORDED
    # rather than fatal: "Excel would not build this one" is an answer the record can carry.
    $useAddChart2 = $plan.ContainsKey('Method') -and $plan.Method -eq 'AddChart2'
    if ($useAddChart2) {
        try {
            $shape = $sheet.Shapes.AddChart2(-1, $spec.Type, $FrameLeft, $FrameTop, $frame[0], $frame[1])
            $chart = $shape.Chart
            $chart.SetSourceData($sheet.Range($source))
        }
        catch {
            $report.Add("    ADDCHART2 REFUSED  type=$($spec.Type)  --  $($_.Exception.Message)")
            return $report
        }
    }
    else {
        $object = $sheet.ChartObjects().Add($FrameLeft, $FrameTop, $frame[0], $frame[1])
        $chart = $object.Chart
        # ORDER MATTERS, and it is measured rather than stylistic: a stock chart REFUSES
        # `ChartType = xlStockHLC` on an empty chart object (`0xB0D7018E`, the whole of Excel's
        # message) because the family is only legal against a source range of the right shape. Bind
        # the data first and the same assignment is accepted. Every other family here takes either
        # order, so the m4 plans keep the one they were authored under.
        if ($plan.ContainsKey('Order') -and $plan.Order -eq 'data-first') {
            $chart.SetSourceData($sheet.Range($source), $XlColumns)
            $chart.ChartType = $spec.Type
        }
        else {
            $chart.ChartType = $spec.Type
            $chart.SetSourceData($sheet.Range($source), $XlColumns)
        }
    }

    $report.Add("    frame  left=$FrameLeft top=$FrameTop width=$($frame[0]) height=$($frame[1]) (pt)")
    $report.Add((Get-Member2 $chart 'ChartType' 'chart'))

    if ($spec.ContainsKey('Secondary')) {
        if ($spec.Secondary -eq 'all') {
            foreach ($index in 1..$chart.SeriesCollection().Count) {
                $report.Add((Set-Member $chart.SeriesCollection($index) 'AxisGroup' $XlSecondary "series$index"))
            }
        }
        else {
            $report.Add((Set-Member $chart.SeriesCollection([int]$spec.Secondary) 'AxisGroup' $XlSecondary "series$($spec.Secondary)"))
        }
    }

    if ($spec.ContainsKey('TimeScale') -and $spec.TimeScale) {
        $report.Add((Set-Member $chart.Axes($XlCategory, $XlPrimary) 'CategoryType' $XlTimeScale 'catAx'))
    }

    if ($spec.ContainsKey('Smooth')) {
        $report.Add((Set-Member $chart.SeriesCollection(1) 'Smooth' ([bool]$spec.Smooth) 'series1'))
    }

    if ($spec.ContainsKey('Explosion')) {
        if ($spec.Explosion.ContainsKey('All')) {
            $report.Add((Set-Member $chart.SeriesCollection(1) 'Explosion' ([int]$spec.Explosion.All) 'series1'))
        }
        else {
            $point = $chart.SeriesCollection(1).Points([int]$spec.Explosion.Point)
            $report.Add((Set-Member $point 'Explosion' ([int]$spec.Explosion.Value) "point$($spec.Explosion.Point)"))
        }
    }

    if ($spec.ContainsKey('Layout')) {
        # A quarter-inset rectangle, requested in POINTS against a frame whose points are known, so
        # the fractions Excel writes have a stated numerator as well as a stated denominator.
        $area = $chart.PlotArea
        $requested = @(
            (0.20 * $frame[0]), (0.15 * $frame[1]),
            (0.60 * $frame[0]), (0.60 * $frame[1]))
        $report.Add("    requested plot rect (pt) = $($requested -join ', ')")
        if ($spec.Layout -eq 'inner') {
            $report.Add((Set-Member $area 'InsideLeft' $requested[0] 'plotArea'))
            $report.Add((Set-Member $area 'InsideTop' $requested[1] 'plotArea'))
            $report.Add((Set-Member $area 'InsideWidth' $requested[2] 'plotArea'))
            $report.Add((Set-Member $area 'InsideHeight' $requested[3] 'plotArea'))
        }
        else {
            $report.Add((Set-Member $area 'Left' $requested[0] 'plotArea'))
            $report.Add((Set-Member $area 'Top' $requested[1] 'plotArea'))
            $report.Add((Set-Member $area 'Width' $requested[2] 'plotArea'))
            $report.Add((Set-Member $area 'Height' $requested[3] 'plotArea'))
        }
    }

    if ($spec.ContainsKey('Labels') -and $spec.Labels) {
        # No argument. What Excel chooses when nothing is asked for IS §4.8's defaults sentence.
        $report.Add((Set-Member $chart.SeriesCollection(1) 'HasDataLabels' $true 'series1'))
        if ($spec.ContainsKey('Position')) {
            $report.Add((Set-Member $chart.SeriesCollection(1).DataLabels() 'Position' `
                        $LabelPositions[$spec.Position] "dataLabels($($spec.Position))"))
        }
        foreach ($name in @('Position', 'ShowValue', 'ShowCategoryName', 'ShowSeriesName',
                'ShowPercentage', 'ShowLegendKey', 'NumberFormat', 'NumberFormatLinked', 'Separator')) {
            $report.Add((Get-Member2 $chart.SeriesCollection(1).DataLabels() $name 'dataLabels'))
        }
        $report.Add((Get-Member2 $chart.SeriesCollection(1).DataLabels().Font 'Size' 'dataLabels.Font'))
        $report.Add((Get-Member2 $chart.SeriesCollection(1).DataLabels().Font 'Name' 'dataLabels.Font'))
    }

    # --- M6 knobs. Every one is SET through Set-Member and READ back through the group/axis blocks
    # below, so what the record states is Excel's own resolved value and not the request.

    if ($spec.ContainsKey('Legend')) {
        # -4152 = xlLegendPositionRight. A single column, so legend ORDER is top-to-bottom and
        # readable; the default `b` runs left→right, where document order and stack order coincide.
        $report.Add((Set-Member $chart 'HasLegend' $true 'chart'))
        $report.Add((Set-Member $chart.Legend 'Position' (-4152) 'legend'))
    }

    if ($spec.ContainsKey('HoleSize')) {
        $report.Add((Set-Member $chart.ChartGroups(1) 'DoughnutHoleSize' ([int]$spec.HoleSize) 'chartGroup1'))
    }

    if ($spec.ContainsKey('FirstSliceAngle')) {
        $report.Add((Set-Member $chart.ChartGroups(1) 'FirstSliceAngle' ([int]$spec.FirstSliceAngle) 'chartGroup1'))
    }

    if ($spec.ContainsKey('OfPie')) {
        foreach ($key in @('SplitType', 'SplitValue', 'SecondPlotSize', 'GapWidth')) {
            if ($spec.OfPie.ContainsKey($key)) {
                $report.Add((Set-Member $chart.ChartGroups(1) $key $spec.OfPie[$key] 'chartGroup1'))
            }
        }
    }

    if ($spec.ContainsKey('Bubble')) {
        if ($spec.Bubble.ContainsKey('Scale')) {
            $report.Add((Set-Member $chart.ChartGroups(1) 'BubbleScale' ([int]$spec.Bubble.Scale) 'chartGroup1'))
        }
        if ($spec.Bubble.ContainsKey('SizeRepresents')) {
            $report.Add((Set-Member $chart.ChartGroups(1) 'SizeRepresents' ([int]$spec.Bubble.SizeRepresents) 'chartGroup1'))
        }
        if ($spec.Bubble.ContainsKey('ShowNegative')) {
            $report.Add((Set-Member $chart.ChartGroups(1) 'ShowNegativeBubbles' ([bool]$spec.Bubble.ShowNegative) 'chartGroup1'))
        }
    }

    if ($spec.ContainsKey('View3D')) {
        foreach ($key in @('Elevation', 'Rotation', 'Perspective', 'RightAngleAxes', 'HeightPercent', 'DepthPercent')) {
            if ($spec.View3D.ContainsKey($key)) {
                $report.Add((Set-Member $chart $key $spec.View3D[$key] 'chart'))
            }
        }
        # Read them ALL back, set or not: the unset sheets are where the DEFAULTS come from, and a
        # default is what FS-05 has to state when `c:view3D` is absent from a file.
        foreach ($key in @('Elevation', 'Rotation', 'Perspective', 'RightAngleAxes', 'HeightPercent',
                'DepthPercent', 'AutoScaling', 'GapDepth')) {
            $report.Add((Get-Member2 $chart $key 'chart'))
        }
        foreach ($wall in @('Floor', 'Walls')) {
            $report.Add((Get-Member2 $chart $wall 'chart'))
        }
    }

    if ($spec.ContainsKey('Group') -and $spec.Group) {
        # One read-out list for every family. A property this group does not have comes back as a
        # recorded refusal, which is itself the answer to "does this family carry that knob".
        foreach ($name in @('Overlap', 'GapWidth', 'DoughnutHoleSize', 'FirstSliceAngle', 'VaryByCategories',
                'SplitType', 'SplitValue', 'SecondPlotSize', 'BubbleScale', 'SizeRepresents',
                'ShowNegativeBubbles', 'HasUpDownBars', 'HasHiLoLines', 'HasDropLines', 'HasSeriesLines',
                'RadarAxisLabels', 'Has3DShading', 'SubType')) {
            $report.Add((Get-Member2 $chart.ChartGroups(1) $name 'chartGroup1'))
        }
        $report.Add((Get-Member2 $chart.ChartGroups() 'Count' 'chartGroups'))
        $report.Add((Get-Member2 $chart.SeriesCollection() 'Count' 'seriesCollection'))
    }

    if ($spec.ContainsKey('Axes') -and $spec.Axes) {
        # The value axis is where the stacked question lands: an axis scaled over the stacked TOTALS
        # and one scaled over the individual points differ by a factor, and percentStacked's axis is
        # a third thing again — 0…1 with a percentage format, or 0…100 with a plain one.
        foreach ($pair in @(@($XlValue, 'valueAxis'), @($XlCategory, 'categoryAxis'))) {
            try {
                $axis = $chart.Axes($pair[0], $XlPrimary)
                foreach ($name in @('MinimumScale', 'MaximumScale', 'MajorUnit', 'MinorUnit', 'CrossesAt', 'ReversePlotOrder')) {
                    $report.Add((Get-Member2 $axis $name $pair[1]))
                }
                $report.Add((Get-Member2 $axis.TickLabels 'NumberFormat' "$($pair[1]).tickLabels"))
                $report.Add((Get-Member2 $axis.TickLabels 'NumberFormatLinked' "$($pair[1]).tickLabels"))
            }
            catch {
                $report.Add("    AXIS ABSENT  $($pair[1])  --  $($_.Exception.Message)")
            }
        }
    }

    # The resolved rectangles, in points, AFTER everything above. The chart area is the denominator
    # a manual-layout fraction is read against and the frame every label offset is measured in.
    try {
        $chartArea = $chart.ChartArea
        foreach ($name in @('Left', 'Top', 'Width', 'Height')) {
            $report.Add((Get-Member2 $chartArea $name 'chartArea'))
        }
    }
    catch {
        $report.Add("    CHARTAREA ABSENT  --  $($_.Exception.Message)")
    }
    # `$chart.PlotArea` is not universal — a chartEx chart has no such member, and the throw comes
    # from the property access rather than from inside Get-Member2. Recorded, not fatal.
    try {
        $plotArea = $chart.PlotArea
        foreach ($name in @('Left', 'Top', 'Width', 'Height', 'InsideLeft', 'InsideTop', 'InsideWidth', 'InsideHeight')) {
            $report.Add((Get-Member2 $plotArea $name 'plotArea'))
        }
    }
    catch {
        $report.Add("    PLOTAREA ABSENT  --  $($_.Exception.Message)")
    }

    return $report
}

# One authoring loop for both verb families. `m4` and `m6` differ in their plan list and their
# output directory and in nothing else, so the loop is parameterised rather than copied — a second
# copy would be a second place for the FS-13 §2.2 export call to drift.
function Invoke-Authoring([object[]] $Plans, [string] $Directory, [string] $Label, [string] $Record) {
    $excel = $null
    $log = [Collections.Generic.List[string]]::new()

    if (-not (Test-Path $Directory)) { New-Item -ItemType Directory -Path $Directory | Out-Null }

    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        $log.Add("Excel build $build")
        Write-Host "Excel build $build"

        foreach ($plan in $Plans) {
            $book = Join-Path $Directory "$($plan.Name).xlsx"
            $pdf = Join-Path $Directory "$($plan.Name).pdf"
            # Delete last run's artefacts before writing this run's, so a stale file from a luckier
            # run cannot be mistaken for current evidence.
            foreach ($file in @($book, $pdf)) { if (Test-Path $file) { Remove-Item -Force $file } }

            $log.Add('')
            $log.Add("=== $($plan.Name) — fixture $($plan.Fixture)")
            $log.Add("    $($plan.Question)")

            $workbook = $excel.Workbooks.Add()
            try {
                $ordinal = 0
                foreach ($spec in $plan.Charts) {
                    $ordinal++
                    $sheet = if ($ordinal -le $workbook.Worksheets.Count) {
                        $workbook.Worksheets.Item($ordinal)
                    }
                    else {
                        $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count))
                    }
                    $sheet.Name = $spec.Sheet

                    # One chart per sheet, and the sheet prints at 100% with the chart inside the
                    # print area — so a point in the PDF is a point on the chart and no scale factor
                    # sits between the export and the reading.
                    $source = Set-PlanData -sheet $sheet -data $spec.Data
                    $log.Add('')
                    $log.Add("  -- page $ordinal / sheet $($spec.Sheet) (source $source, type $($spec.Type))")
                    # Excel's COM errors name neither the chart nor the property — `0xB0D7018E` is
                    # the whole of one — so the sheet is put in front of it here. A run that dies at
                    # sheet 9 of 13 otherwise says only that something in the plan failed.
                    try {
                        foreach ($line in (Add-PlanChart -sheet $sheet -plan $plan -spec $spec -source $source)) {
                            $log.Add($line)
                        }
                    }
                    catch {
                        $log.Add("     CHART FAILED  $($plan.Name)/$($spec.Sheet)  --  $($_.Exception.Message)")
                        [IO.File]::WriteAllLines((Join-Path $Directory "$Label-authoring.txt"), $log)
                        throw "chart '$($plan.Name)/$($spec.Sheet)' (type $($spec.Type)) failed: $($_.Exception.Message)"
                    }

                    $sheet.PageSetup.Zoom = 100
                    $sheet.PageSetup.PrintArea = ''
                }

                while ($workbook.Worksheets.Count -gt $plan.Charts.Count) {
                    $workbook.Worksheets.Item($workbook.Worksheets.Count).Delete()
                }

                $workbook.SaveAs($book, $XlOpenXMLWorkbook)
                $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
            }
            finally { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }

            $log.Add('')
            $log.Add("  saved  $book")
            $log.Add("  export $pdf ($((Get-Item $pdf).Length) bytes)")

            $parts = Get-ChartParts $book
            $log.Add("  chart parts: $($parts.Count)")
            $index = 0
            foreach ($name in $parts.Keys) {
                $index++
                $dump = Join-Path $Directory "$($plan.Name)-chart$index.xml"
                [IO.File]::WriteAllText($dump, $parts[$name])
                $log.Add("  -- $name -> $(Split-Path -Leaf $dump)")
                # A chartEx part is a different vocabulary; filtering it with the ChartML list would
                # print nothing and read as "Excel wrote an empty part".
                $elements = if ($name -match 'chartEx') { Select-ChartExMarkup $parts[$name] }
                else { Select-ChartMarkup $parts[$name] }
                foreach ($element in $elements) { $log.Add("     $element") }
            }
        }
    }
    finally { Stop-Excel -excel $excel }

    $transcript = Join-Path $Directory "$Label-authoring.txt"
    [IO.File]::WriteAllLines($transcript, $log)
    Write-Host "${Label}: $transcript"
    Write-Host "${Label}: now run -Verb measure-$Label, then fill the observed tables in"
    Write-Host "    $Record."
}

function Invoke-M4 {
    Invoke-Authoring -Plans (Get-Plans) -Directory $OutDir -Label 'm4' `
        -Record 'the unpublished oracle-probe record FS-05-m4-features'
}

function Invoke-M6 {
    Invoke-Authoring -Plans (Get-M6Plans) -Directory $M6OutDir -Label 'm6' `
        -Record 'the unpublished oracle-probe record FS-05-m6-families'
}

function Invoke-Measure {
    $pdfs = @(Get-ChildItem -Path $OutDir -Filter '*.pdf' -File -ErrorAction SilentlyContinue | Sort-Object Name)
    if ($pdfs.Count -eq 0) { throw "no PDF in $OutDir — run -Verb m4 first" }

    $log = [Collections.Generic.List[string]]::new()
    foreach ($pdf in $pdfs) {
        $height = Get-PageHeight $pdf.FullName
        $streams = Get-ContentStreams $pdf.FullName
        $log.Add('')
        $log.Add("=== $($pdf.Name) — $($streams.Count) content stream(s), page height $height pt")

        $page = 0
        foreach ($stream in $streams) {
            $page++
            $log.Add('')
            $log.Add("--- page $page")
            foreach ($line in (Get-StreamGeometry -text $stream -pageHeight $height)) { $log.Add($line) }
        }
    }

    $transcript = Join-Path $OutDir 'measure-geometry.txt'
    [IO.File]::WriteAllLines($transcript, $log)
    Write-Host "measure: $transcript ($($log.Count) lines)"
}

# The M6 read-out. A different instrument from `measure-m4`'s on purpose: what this run has to
# settle first is whether Excel's own exporter draws a family as VECTOR content at all, and a
# content-stream walk that only prints the paths it found cannot distinguish "no paths, one bitmap"
# from "no paths at all". `fs05-pdf-primitives.py` counts placed images per page, so the census
# below answers the surface question directly — and the per-page JSON it writes beside the census
# is what the record's geometry tables are then read out of.
function Invoke-MeasureM6 {
    $pdfs = @(Get-ChildItem -Path $M6OutDir -Filter '*.pdf' -File -ErrorAction SilentlyContinue | Sort-Object Name)
    if ($pdfs.Count -eq 0) { throw "no PDF in $M6OutDir — run -Verb m6 first" }
    if (-not (Test-Path $PythonExe)) { throw "PyMuPDF host not found at $PythonExe" }
    if (-not (Test-Path $PdfPrimitives)) { throw "read-out script not found at $PdfPrimitives" }

    $log = [Collections.Generic.List[string]]::new()
    foreach ($pdf in $pdfs) {
        $json = Join-Path $M6OutDir ($pdf.BaseName + '.primitives.json')
        & $PythonExe $PdfPrimitives $pdf.FullName $json
        if ($LASTEXITCODE -ne 0) { throw "read-out failed for $($pdf.Name) (exit $LASTEXITCODE)" }

        $payload = Get-Content -Raw -Path $json | ConvertFrom-Json
        $log.Add('')
        $log.Add("=== $($pdf.Name) — $($payload.pageCount) page(s) -> $(Split-Path -Leaf $json)")
        $log.Add('  page  size (pt)        fills  strokes  images  spans  first spans')

        foreach ($page in $payload.pages) {
            $fills = @($page.drawings | Where-Object { $_.type -eq 'f' -or $_.type -eq 'fs' }).Count
            $strokes = @($page.drawings | Where-Object { $_.type -eq 's' -or $_.type -eq 'fs' }).Count
            $images = @($page.images).Count
            $spans = @($page.spans).Count
            $sample = (@($page.spans | Select-Object -First 6 | ForEach-Object { $_.text }) -join ' | ')
            $log.Add(('  {0,4}  {1,7:0.#} x {2,-7:0.#} {3,5}  {4,7}  {5,6}  {6,5}  {7}' -f
                    $page.number, $page.width, $page.height, $fills, $strokes, $images, $spans, $sample))
        }
    }

    $transcript = Join-Path $M6OutDir 'measure-census.txt'
    [IO.File]::WriteAllLines($transcript, $log)
    Write-Host "measure-m6: $transcript ($($log.Count) lines)"
    Write-Host "measure-m6: per-page primitives in $M6OutDir/*.primitives.json"
}

# --- selftest --------------------------------------------------------------------------------------
#
# The instrument above is the only thing in this driver that turns bytes into numbers, and it is the
# one part that can be wrong QUIETLY: a mis-multiplied CTM does not throw, it moves every reading by
# the same amount and the fit still looks plausible. So it is asserted against streams whose answers
# are known by construction — and it needs neither Excel nor a PDF, which means this half of the
# driver is gateable on a box where `m4` cannot run at all.

function Assert-Contains([string[]] $lines, [string] $expected, [string] $what) {
    foreach ($line in $lines) { if ($line -like "*$expected*") { return } }
    throw "selftest: $what — expected a line containing '$expected'; got:`n  $($lines -join "`n  ")"
}

function Invoke-Selftest {
    $failures = 0
    $checks = 0

    function Local-Check([string] $name, [scriptblock] $body) {
        $script:selftestName = $name
        try { & $body; Write-Host "  ok   $name" }
        catch { Write-Host "  FAIL $name`n       $($_.Exception.Message)"; $script:selftestFailed++ }
        $script:selftestRan++
    }

    $script:selftestRan = 0
    $script:selftestFailed = 0

    # 1. A filled rectangle at a known place. Page is 200 pt tall, so a rect whose PDF-space bottom
    #    is y=50 with height 30 has its TOP edge at 200 - 80 = 120 pt from the page top.
    Local-Check 'rectangle, y flipped from the page top' {
        $lines = Get-StreamGeometry -text '1 0 0 rg 10 50 40 30 re f' -pageHeight 200
        Assert-Contains $lines 're(10,150 50,120)' 'rect corners'
        Assert-Contains $lines 'fill rgb 1 0 0' 'fill colour'
    }

    # 2. A CTM must apply, and `Q` must restore it. The translate moves the same rect right by 100
    #    and up by 20 (so 20 pt CLOSER to the page top); after Q the second rect is untranslated.
    Local-Check 'cm applies and Q restores' {
        $lines = Get-StreamGeometry -text 'q 1 0 0 1 100 20 cm 10 50 40 30 re f Q 10 50 40 30 re f' -pageHeight 200
        Assert-Contains $lines 're(110,130 150,100)' 'translated rect'
        Assert-Contains $lines 're(10,150 50,120)' 'restored rect'
    }

    # 3. A scaling CTM, because a chart's content is placed through one and a transposed matrix
    #    multiplication survives every translate-only test.
    Local-Check 'cm scales as well as translates' {
        $lines = Get-StreamGeometry -text 'q 2 0 0 3 5 7 cm 10 10 10 10 re f Q' -pageHeight 200
        Assert-Contains $lines 're(25,163 45,133)' 'scaled rect'
    }

    # 4. Stroke and fill colours are different graphics-state entries, and PDF distinguishes their
    #    operators ONLY by case. A case-insensitive switch reports a stroked path under the fill's
    #    colour and nothing ever complains.
    Local-Check 'RG and rg are not the same operator' {
        $lines = Get-StreamGeometry -text '0 0 1 rg 1 0 0 RG 2 w 10 10 m 20 20 l S' -pageHeight 200
        Assert-Contains $lines 'stroke rgb 1 0 0 w=2' 'stroke colour and width'
    }

    # 5. A cubic Bézier keeps both control points, in order. This is the reading the smooth-curve
    #    fit is made of, so a dropped or reordered control point would silently change the answer.
    Local-Check 'cubic Bezier keeps both control points in order' {
        $lines = Get-StreamGeometry -text '10 10 m 20 40 30 40 40 10 c S' -pageHeight 100
        Assert-Contains $lines 'c(20,60 30,60 40,90)' 'curve control points'
    }

    # 6. `v` takes its first control point from the CURRENT point, `y` its second from the endpoint.
    Local-Check 'v and y shorthand expand against the right point' {
        $lines = Get-StreamGeometry -text '10 10 m 30 40 40 10 v 60 80 70 10 y S' -pageHeight 100
        Assert-Contains $lines 'v(10,90 30,60 40,90)' 'v shorthand'
        Assert-Contains $lines 'y(60,20 70,90)' 'y shorthand'
    }

    # 7. Text. `Tm` sets the text matrix; the reported origin is that matrix applied to (0,0),
    #    flipped. A `Td` after it translates in TEXT space, not device space.
    Local-Check 'text origin from Tm, then Td' {
        $lines = Get-StreamGeometry -text 'BT /F1 10 Tf 1 0 0 1 72 700 Tm (42) Tj 0 -12 Td (17) Tj ET' -pageHeight 792
        Assert-Contains $lines '/F1 10pt at (72,92)' 'first label origin'
        Assert-Contains $lines '/F1 10pt at (72,104)' 'second label origin'
        Assert-Contains $lines '"42"' 'first label text'
    }

    # 8. A string operand may contain whitespace, parentheses and an escaped delimiter — the whole
    #    reason this driver tokenises instead of splitting on whitespace. `1 234` would otherwise
    #    arrive as two numeric operands and `Tj` would report an origin with no text at all.
    Local-Check 'string operands are not split on whitespace' {
        $lines = Get-StreamGeometry -text 'BT /F2 8 Tf 1 0 0 1 10 10 Tm (1 234 \(net\)) Tj ET' -pageHeight 100
        Assert-Contains $lines '"1 234 (net)"' 'escaped delimiters inside a string'
    }

    # 9. A hex string is the CID-subset case, and it must not be dropped: the position is the
    #    measurement even where the bytes are glyph ids rather than characters.
    Local-Check 'hex string operands are read' {
        $lines = Get-StreamGeometry -text 'BT /F3 9 Tf 1 0 0 1 20 30 Tm <00410042> Tj ET' -pageHeight 100
        Assert-Contains $lines '<00410042>' 'hex bytes preserved'
    }

    # 10. An unpainted subpath is a clipping path. Excel emits one around every cell and around the
    #     plot area, so reporting them by default would bury every real reading.
    Local-Check 'clip paths are dropped unless asked for' {
        $lines = Get-StreamGeometry -text '0 0 100 100 re n 10 10 20 20 re f' -pageHeight 100
        if (@($lines | Where-Object { $_ -like '*clip*' }).Count -ne 0) { throw 'a clip path was reported' }
        # `10 10 20 20 re` is x 10..30, y 10..30 in PDF space; flipped against a 100 pt page that is
        # y 70..90 from the top, reported bottom-corner first as checks 1-3 pin the convention.
        Assert-Contains $lines 're(10,90 30,70)' 'the painted rect survives'
        $withClips = Get-StreamGeometry -text '0 0 100 100 re n' -pageHeight 100 -IncludeClips
        Assert-Contains $withClips 'clip' 'IncludeClips reports it'
    }

    # 11. A placed form's box comes from the CTM alone.
    Local-Check 'placed form box from the CTM' {
        $lines = Get-StreamGeometry -text 'q 120 0 0 60 40 700 cm /Fm0 Do Q' -pageHeight 792
        Assert-Contains $lines 'form /Fm0' 'form name'
        Assert-Contains $lines 'at (40,32) 120 x 60' 'form box'
    }

    Write-Host ''
    Write-Host "selftest: $($script:selftestRan) checks, $($script:selftestFailed) failed"
    $checks = $script:selftestRan
    $failures = $script:selftestFailed
    if ($failures -gt 0) { throw "selftest: $failures of $checks checks failed" }
}

# --- dispatch ----------------------------------------------------------------------------------------

# Only the directory the verb is about. `all` is the m4 pair and stays that way: an `m6` run drives
# Excel for several minutes and is not something a bare `-Verb all` should start by surprise.
if ($Verb -in @('m4', 'measure-m4', 'all')) { New-Item -ItemType Directory -Force -Path $OutDir | Out-Null }
if ($Verb -in @('m6', 'measure-m6')) { New-Item -ItemType Directory -Force -Path $M6OutDir | Out-Null }

if ($Verb -eq 'selftest') { Invoke-Selftest; return }
if ($Verb -in @('m4', 'all')) { Invoke-Selftest; Invoke-M4 }
if ($Verb -in @('measure-m4', 'all')) { Invoke-Measure }
if ($Verb -eq 'm6') { Invoke-Selftest; Invoke-M6 }
if ($Verb -eq 'measure-m6') { Invoke-MeasureM6 }
