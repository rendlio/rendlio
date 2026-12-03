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

    COLLISION — read before resolving a merge at this path. RE-1240 carries a SECOND, independently
    written `fs05-charts.ps1` here, with verbs `markup`, `geometry`, `model`, `chartex` and its own
    `measure`. The two scripts share a path and a name and almost no content, so a rebase that
    brings them together is an add/add over some three thousand lines with no common ancestor and
    nothing to resolve mechanically: the two verb sets are to be UNIONED, not chosen between, and a
    verb dropped in the merge leaves a committed record with no way to re-derive it. This driver's
    read-out verb is named `measure-m4` for exactly that reason — RE-1240's `measure` means
    something else (it re-derives geometry tables from primitive dumps; this one walks a PDF
    content stream), and the two records' re-derivation instructions have to stay distinguishable
    whichever side of the merge survives.

    Verbs:

      m4         — authors six probe workbooks through Excel's own object model, one chart per
                   WORKSHEET so that one PDF page is one chart, exports each workbook under the
                   FS-13 §2.2 pinned settings, dumps every `xl/charts/chartN.xml` part Excel wrote,
                   and prints the object model's read-back beside it. Needs Excel.
      measure-m4 — walks the exported PDFs' content streams and prints paths, text origins and
                   placed forms in POINTS with y running downward from the page top (FS-00 §6's
                   origin). Needs no Excel: run it on any box against an `m4` run's output. The
                   name carries the `m4` suffix deliberately — see the collision note below.
      selftest   — runs the content-stream instrument over hand-written streams whose answers are
                   known by construction, and fails loudly on a mismatch. Needs neither Excel nor a
                   PDF, so the half of this driver that is arithmetic can be gated on any box —
                   including one where `m4` cannot run at all.

    The inputs are AUTHORED, never read from `spec/`. The question every cell here asks is what
    Excel's own writer emits and what its own exporter draws; a hand-authored `c:dLbls` could only
    establish that Excel reads back what we wrote. That is the same reasoning `fs04-sparklines.ps1`
    records, and it is why `README.md` §3's "read the committed fixture bytes" rule does not bind
    here — there are no committed bytes to read until an `m4` run has produced them.

    Output goes to `oracle-output/FS-05-m4-features/` (or -OutputDirectory), which `.gitignore`
    keeps out of the tree: oracle output is never committed (FS-13; URS SEC-07). The committed
    evidence is `docs/internal/oracle-probes/FS-05-m4-features.md` plus this script.

.NOTES
    Deviates from FS-13 §2 exactly as `fs04-sparklines.ps1` and `fs04-open-1-8.ps1` do: the rig is
    the registered workstation (FS-13 §2.1 as amended 2026-11-27), and this is a PowerShell driver
    applying §2.2's pinned settings verbatim rather than `Rendlio.Harness.OracleRunner`. Every
    reading is stated as observed-at-build, never as pinned.

    FS-13 §2.1 requires that everything driving Excel on the rig holds the exclusive
    `excel-oracle-rig` lock for the duration. This script cannot take that lock — it is a scheduling
    property of the work, not of the process — so the caller owns it. Do not run `m4` while anything
    else is driving Excel on this machine.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the write-up are produced
    by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb selftest

.EXAMPLE
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb m4
    pwsh -File tools/oracle-probe/fs05-charts.ps1 -Verb measure-m4
#>
[CmdletBinding()]
param(
    [ValidateSet('m4', 'measure-m4', 'selftest', 'all')]
    [string] $Verb = 'all',

    # Excel writes the SAVING directory into `xl/workbook.xml`, so a workbook destined for
    # `spec/fixtures/` is authored somewhere neutral and staged from there — the reason
    # `fs03-open-1-mdw.ps1` grew the same parameter.
    [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $RepoRoot 'oracle-output/FS-05-m4-features' }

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
        $entries = $zip.Entries |
            Where-Object { $_.FullName -match '^xl/charts/chart\d+\.xml$' } |
            Sort-Object { [int]([regex]::Match($_.FullName, '(\d+)').Groups[1].Value) }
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
    'ser|order|tx|gapWidth|overlap|barDir|grouping|plotArea|chartSpace|roundedCorners|autoTitleDeleted'
    $pattern = "<c:($of)(\s[^>]*?)?/?>"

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
        default { throw "unknown data set '$data'" }
    }
}

function Add-PlanChart([object] $sheet, [object] $plan, [object] $spec, [string] $source) {
    $frame = if ($spec.ContainsKey('Frame')) { $spec.Frame } else { @($FrameWidth, $FrameHeight) }
    $report = [Collections.Generic.List[string]]::new()

    $object = $sheet.ChartObjects().Add($FrameLeft, $FrameTop, $frame[0], $frame[1])
    $chart = $object.Chart
    $chart.ChartType = $spec.Type
    $chart.SetSourceData($sheet.Range($source), $XlColumns)

    $report.Add("    frame  left=$FrameLeft top=$FrameTop width=$($frame[0]) height=$($frame[1]) (pt)")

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

    # The resolved rectangles, in points, AFTER everything above. The chart area is the denominator
    # a manual-layout fraction is read against and the frame every label offset is measured in.
    foreach ($name in @('Left', 'Top', 'Width', 'Height')) {
        $report.Add((Get-Member2 $chart.ChartArea $name 'chartArea'))
    }
    foreach ($name in @('Left', 'Top', 'Width', 'Height', 'InsideLeft', 'InsideTop', 'InsideWidth', 'InsideHeight')) {
        $report.Add((Get-Member2 $chart.PlotArea $name 'plotArea'))
    }

    return $report
}

function Invoke-M4 {
    $excel = $null
    $log = [Collections.Generic.List[string]]::new()

    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        $log.Add("Excel build $build")
        Write-Host "Excel build $build"

        foreach ($plan in Get-Plans) {
            $book = Join-Path $OutDir "$($plan.Name).xlsx"
            $pdf = Join-Path $OutDir "$($plan.Name).pdf"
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
                    foreach ($line in (Add-PlanChart -sheet $sheet -plan $plan -spec $spec -source $source)) {
                        $log.Add($line)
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
                $dump = Join-Path $OutDir "$($plan.Name)-chart$index.xml"
                [IO.File]::WriteAllText($dump, $parts[$name])
                $log.Add("  -- $name -> $(Split-Path -Leaf $dump)")
                foreach ($element in (Select-ChartMarkup $parts[$name])) { $log.Add("     $element") }
            }
        }
    }
    finally { Stop-Excel -excel $excel }

    $transcript = Join-Path $OutDir 'm4-authoring.txt'
    [IO.File]::WriteAllLines($transcript, $log)
    Write-Host "m4: $transcript"
    Write-Host 'm4: now run -Verb measure-m4, then fill the observed tables in'
    Write-Host '    docs/internal/oracle-probes/FS-05-m4-features.md.'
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

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -eq 'selftest') { Invoke-Selftest; return }
if ($Verb -in @('m4', 'all')) { Invoke-Selftest; Invoke-M4 }
if ($Verb -in @('measure-m4', 'all')) { Invoke-Measure }
