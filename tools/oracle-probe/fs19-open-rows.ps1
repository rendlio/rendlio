#Requires -Version 7
<#
.SYNOPSIS
    FS-19 open decisions — what desktop Excel writes, and what it prints, for the drawing-shape
    questions FS-19's Open-decisions table holds provisional.

.DESCRIPTION
    Drives licensed desktop Excel over COM and produces the three read-out paths recorded in
    the unpublished oracle-probe record FS-19-open-rows:

      author  — re-derives every probe input under the git-ignored `corpus/probe/FS-19/`. Two
                authoring routes, and which one a probe takes is decided by its question:

                  com     — Excel's own writer produces the markup, and that markup IS the reading.
                            The default `a:ln`, the default run `@sz`, the default `a:bodyPr`
                            insets: an attribute Excel omits is an attribute at its default, so a
                            hand-authored input could only confirm we read back what we wrote.
                  authored — the markup states the value and the question is what Excel PRINTS for
                            it. Excel makes the base package (theme, styles, rels, content types —
                            its own, so nothing here is a hand-written package Excel might repair)
                            and this driver replaces `xl/drawings/drawing1.xml` with markup written
                            in `CT_Shape` / `CT_ShapeProperties` / `CT_TextBody` schema order, the
                            rule `tests/Rendlio.Layout.Tests/ShapeFixtures.cs` states and RE-717
                            measured the cost of breaking.

      export  — opens each input under FS-13 §2.2's pinned settings, verbatim, and exports a PDF to
                `oracle-output/FS-19-open-rows/`, which `.gitignore` keeps out of the tree (FS-13:
                oracle output is never committed).

      read    — tokenises the PDF content streams and reports every stroked path, filled path,
                placed image and text run in points with the CTM applied, y running downward from
                the page top (FS-00 §6). The line widths, dash arrays, arrowhead extents, fill
                colours and text baselines in the record's §3 are this verb's output.

    The committed evidence is the record plus this driver; the inputs and the exports are both
    git-ignored, which is why `author` is idempotent and re-derives rather than reads.

.NOTES
    Deviates from FS-13 §2 as every driver in this directory does, and by one more on the day it
    was run: this machine's Excel was **16.0.20326.20144** against the `16.0.20326.20132-CC` then
    pinned in `spec/harness-config.yaml`, so FS-13 §2.3's build cross-check was HRN003 and every
    reading in the record is a dev-workstation observation at a build that was not the pinned one.
    The pin moved onto `16.0.20326.20144-CC` later the same day under FS-13 §2.4 (RE-1341,
    `docs/ops/rebaseline-log.md` `RB-0002`). That closes the build deviation and no other: this is
    still a PowerShell driver rather than the §2.2 runner, it writes no `<id>.oracle.json` sidecar
    and takes no `excel-oracle-rig` lock, so what it produces is an observation and never a rig
    baseline. `-Verb export` prints the two build readings (file metadata and `Application.Build`)
    and the pin it reads live out of `spec/harness-config.yaml` before it exports anything; the
    record's §1 carries all three.

    Do NOT move the pin from this box AGAIN without FS-13 §2.4's five steps and an entry of its
    own. Step 5 is the whole of what makes a published score attributable to a build, and `RB-0002`
    is what that looks like done properly — including saying, in terms, which of the five steps had
    nothing to do.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the record were produced
    by this script rather than by a C# port of it.

    **`-Verb author` used to leave four tests red; RE-1377 fixed it, and nothing here needs deleting
    before a verdict.** Writing the inputs creates `corpus/`, which is git-ignored and normally
    absent, and four tests across `Rendlio.Harness.OracleRunner.Tests` and
    `Rendlio.Harness.Cli.Tests` asserted the message a repo with *no* `corpus` directory produces
    ("no corpus at") while reading this checkout's own root for it — a tree state nothing
    guarantees, since the rig fetches a corpus and the drivers here that write at that tier — this
    one and `fs02-probe-inputs.ps1` — leave one behind. Each of the four now runs over a copy of the
    committed configuration rooted where there is no corpus, so it reads the same message and the
    probe tier no longer decides it. Measured 2026-12-03 both ways. `fs02-probe-inputs.ps1` is
    equally free of the workaround.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs19-open-rows.ps1 -Verb all
.EXAMPLE
    pwsh -File tools/oracle-probe/fs19-open-rows.ps1 -Verb read -Probe dash-presets
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'export', 'read', 'summary', 'all')]
    [string] $Verb = 'all',

    [string] $Probe = '*',

    # Dumps every vertex of every painted path instead of its point count. OPEN-2's composition
    # order and OPEN-11's arrowhead extents are properties of the OUTLINE, which a bounding box
    # cannot report: a rightArrow's box is the same whichever way its head points.
    [switch] $ShowPoints
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$InDir = Join-Path $RepoRoot 'corpus/probe/FS-19'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-19-open-rows'

# --- FS-13 §2.2 pinned settings, and the Workbooks.Open / ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

$Emu = 914400.0                 # EMU per inch
$EmuPerPoint = 12700.0          # EMU per point (FS-00 §6)

$XdrNs = 'http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing'
$ANs = 'http://schemas.openxmlformats.org/drawingml/2006/main'

function Get-PinnedBuild {
    <#
    .SYNOPSIS
        spec/harness-config.yaml's oracle.build / oracle.channel, read live.
    .DESCRIPTION
        The banner -Verb export prints has to be a reading of the repository rather than a constant
        typed into this file, and the reason is this driver's own history: it shipped printing
        "spec/harness-config.yaml pins 16.0.20326.20132-CC" and that sentence was false about the
        file next to it within a day, when RE-1341 re-baselined the rig onto 16.0.20326.20144-CC
        (FS-13 §2.4, rebaseline-log RB-0002). An operator reading a stale banner is told the export
        they are about to take is HRN003 when it is not, or the reverse. Nothing here compares
        anything — the comparison FS-13 §2.3 requires is Rendlio.Harness.OracleRunner's and this
        driver is not it — so an unreadable config prints as an unreadable config and does not stop
        an export that was never gated on it.
    #>
    $path = Join-Path $RepoRoot 'spec/harness-config.yaml'
    if (-not (Test-Path -LiteralPath $path)) { return '<no spec/harness-config.yaml>' }

    $yaml = Get-Content -LiteralPath $path -Raw
    $build = [regex]::Match($yaml, '(?m)^\s*build:\s*([\d.]+)')
    if (-not $build.Success) { return '<spec/harness-config.yaml states no oracle.build>' }

    $channel = [regex]::Match($yaml, '(?m)^\s*channel:\s*([A-Za-z]+)')
    if ($channel.Success) { "$($build.Groups[1].Value)-$($channel.Groups[1].Value)" }
    else { $build.Groups[1].Value }
}

# ------------------------------------------------------------------------------------------------
# Excel lifecycle. Same asymmetry as fs04-open-1-8.ps1: only a process this driver started may be
# reaped, because a blanket sweep force-closes the operator's own unsaved workbook.
# ------------------------------------------------------------------------------------------------

$script:PreexistingExcel = @()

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

function Stop-Excel([object] $workbook, [object] $excel) {
    if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

# FS-13 §2.2 pins four settings on Workbooks.Open and this driver makes exactly those four. Invoked
# through Type.InvokeMember because CorruptLoad is the fifteenth positional parameter and
# PowerShell's COM adapter refuses a fifteen-argument call in every form measured (RE-620, and the
# comment fs04-open-1-8.ps1 carries over the same helper).
function Open-Pinned([object] $excel, [string] $path) {
    $books = $excel.Workbooks
    return $books.GetType().InvokeMember(
        'Open', [System.Reflection.BindingFlags]::InvokeMethod, $null, $books,
        @($path, 0, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $XlNormalLoad))
}

# The four-part build string the record states. `Application.Build` gives only the third part, and
# FS-13 §2.4's re-baseline is against a full build, so both readings are taken and both are printed.
function Get-ExcelBuild([object] $excel) {
    $fromMetadata = '(unknown)'
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $excel.Path $name
        if (Test-Path $exe) { $fromMetadata = (Get-Item $exe).VersionInfo.ProductVersion; break }
    }

    return [pscustomobject]@{
        FileMetadata    = $fromMetadata
        ApplicationBuild = "$($excel.Version).$($excel.Build)"
    }
}

# ------------------------------------------------------------------------------------------------
# The drawing-part writer.
#
# Schema order is enforced here and nowhere else, exactly as `ShapeFixtures.cs` enforces it for the
# committed LAY fixtures: desktop Excel checks CT_Shape's, CT_ShapeProperties' and CT_TextBody's
# element sequences and REPAIRS a package that breaks them, taking the probe's subject with it
# (RE-717). A repaired package still opens and still exports, so a run that got the order wrong
# would produce numbers rather than an error — which is why the order lives in one emitter and the
# probe declarations below carry none of it.
# ------------------------------------------------------------------------------------------------

function Format-Xfrm([hashtable] $shape) {
    $attrs = ''
    if ($shape.ContainsKey('Rot')) { $attrs += " rot=`"$($shape.Rot)`"" }
    if ($shape.ContainsKey('FlipH') -and $shape.FlipH) { $attrs += ' flipH="1"' }
    if ($shape.ContainsKey('FlipV') -and $shape.FlipV) { $attrs += ' flipV="1"' }
    return "<a:xfrm$attrs><a:off x=`"$($shape.X)`" y=`"$($shape.Y)`"/>" +
    "<a:ext cx=`"$($shape.Cx)`" cy=`"$($shape.Cy)`"/></a:xfrm>"
}

function Format-Fragment([hashtable] $shape, [string] $key) {
    if (-not $shape.ContainsKey($key)) { return '' }
    return $shape[$key]
}

# One <xdr:sp>, <xdr:cxnSp> or <xdr:grpSp>. `Kind` decides which; everything else is the same three
# questions — where it sits, what it is made of, and what it says.
function Format-Shape([hashtable] $shape, [ref] $nextId) {
    $id = $nextId.Value
    $nextId.Value = $id + 1
    $name = if ($shape.ContainsKey('Name')) { $shape.Name } else { "Shape $id" }
    $kind = if ($shape.ContainsKey('Kind')) { $shape.Kind } else { 'sp' }

    switch ($kind) {
        'cxnSp' {
            $body = "<xdr:cxnSp macro=`"`"><xdr:nvCxnSpPr>" +
            "<xdr:cNvPr id=`"$id`" name=`"$name`"/><xdr:cNvCxnSpPr/></xdr:nvCxnSpPr>" +
            '<xdr:spPr>' + (Format-Xfrm $shape) +
            "<a:prstGeom prst=`"$($shape.Prst)`"><a:avLst/></a:prstGeom>" +
            (Format-Fragment $shape 'Fill') + (Format-Fragment $shape 'Ln') +
            '</xdr:spPr>' + (Format-Fragment $shape 'Style') + '</xdr:cxnSp>'
            return $body
        }
        'grpSp' {
            $xfrm = "<a:xfrm><a:off x=`"$($shape.X)`" y=`"$($shape.Y)`"/>" +
            "<a:ext cx=`"$($shape.Cx)`" cy=`"$($shape.Cy)`"/>" +
            "<a:chOff x=`"$($shape.ChX)`" y=`"$($shape.ChY)`"/>" +
            "<a:chExt cx=`"$($shape.ChCx)`" cy=`"$($shape.ChCy)`"/></a:xfrm>"
            $children = ''
            foreach ($child in $shape.Children) { $children += (Format-Shape $child $nextId) }
            return "<xdr:grpSp><xdr:nvGrpSpPr>" +
            "<xdr:cNvPr id=`"$id`" name=`"$name`"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>" +
            "<xdr:grpSpPr>$xfrm" + (Format-Fragment $shape 'Fill') + '</xdr:grpSpPr>' +
            $children + '</xdr:grpSp>'
        }
        default {
            return "<xdr:sp macro=`"`" textlink=`"`"><xdr:nvSpPr>" +
            "<xdr:cNvPr id=`"$id`" name=`"$name`"/><xdr:cNvSpPr/></xdr:nvSpPr>" +
            '<xdr:spPr>' + (Format-Xfrm $shape) +
            "<a:prstGeom prst=`"$($shape.Prst)`"><a:avLst/></a:prstGeom>" +
            (Format-Fragment $shape 'Fill') + (Format-Fragment $shape 'Ln') +
            '</xdr:spPr>' + (Format-Fragment $shape 'Style') + (Format-Fragment $shape 'TxBody') +
            '</xdr:sp>'
        }
    }
}

# An anchor around one shape. `absolute` states the position in EMU from the sheet origin and is
# what every probe uses whose subject is NOT the anchor; `twoCell` states it in cells, and exists
# for OPEN-1, whose whole question is which of the two places a frame when they disagree.
function Format-Anchor([hashtable] $shape, [ref] $nextId) {
    $inner = Format-Shape $shape $nextId

    if ($shape.ContainsKey('Anchor') -and $shape.Anchor -eq 'twoCell') {
        return '<xdr:twoCellAnchor>' +
        "<xdr:from><xdr:col>$($shape.FromCol)</xdr:col><xdr:colOff>$($shape.FromColOff)</xdr:colOff>" +
        "<xdr:row>$($shape.FromRow)</xdr:row><xdr:rowOff>$($shape.FromRowOff)</xdr:rowOff></xdr:from>" +
        "<xdr:to><xdr:col>$($shape.ToCol)</xdr:col><xdr:colOff>$($shape.ToColOff)</xdr:colOff>" +
        "<xdr:row>$($shape.ToRow)</xdr:row><xdr:rowOff>$($shape.ToRowOff)</xdr:rowOff></xdr:to>" +
        $inner + '<xdr:clientData/></xdr:twoCellAnchor>'
    }

    return "<xdr:absoluteAnchor><xdr:pos x=`"$($shape.X)`" y=`"$($shape.Y)`"/>" +
    "<xdr:ext cx=`"$($shape.Cx)`" cy=`"$($shape.Cy)`"/>" +
    $inner + '<xdr:clientData/></xdr:absoluteAnchor>'
}

function Format-Drawing([object[]] $shapes) {
    $nextId = 2
    $reference = [ref] $nextId
    $parts = foreach ($shape in $shapes) { Format-Anchor $shape $reference }
    return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
    "<xdr:wsDr xmlns:xdr=`"$XdrNs`" xmlns:a=`"$ANs`">" + ($parts -join '') + '</xdr:wsDr>'
}

# Replaces one part of an existing package in place. Two probes need this for a reason other than
# authoring: OPEN-16's question is precisely what Excel does with an `a:ext` that was edited
# OUTSIDE Excel, which no route through the object model can pose.
function Set-PackagePart([string] $package, [string] $part, [string] $content) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::Open($package, 'Update')
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $part }
        if (-not $entry) { throw "Package $package holds no part $part." }
        $entry.Delete()
        $fresh = $zip.CreateEntry($part)
        $writer = New-Object IO.StreamWriter($fresh.Open(), (New-Object Text.UTF8Encoding($false)))
        try { $writer.Write($content) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Get-PackagePart([string] $package, [string] $part) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $part }
        if (-not $entry) { return $null }
        $reader = New-Object IO.StreamReader($entry.Open())
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }
}

# ------------------------------------------------------------------------------------------------
# Units and markup fragments the probe declarations are written in.
# ------------------------------------------------------------------------------------------------

function In([double] $inches) { return [int][Math]::Round($inches * $Emu) }
function Pt([double] $points) { return [int][Math]::Round($points * $EmuPerPoint) }

function SolidFill([string] $rgb) { return "<a:solidFill><a:srgbClr val=`"$rgb`"/></a:solidFill>" }
function NoFill { return '<a:noFill/>' }

# `a:ln` with the pieces a probe states and nothing it does not. An absent `@w` and an absent
# `a:ln` are two DIFFERENT questions (OPEN-12), so this helper never supplies a width nobody asked
# for: passing $null for Width omits the attribute.
function Ln {
    param([object] $Width = $null, [string] $Rgb = 'FF0000', [string] $Dash = $null,
        [string] $HeadEnd = $null, [string] $TailEnd = $null, [switch] $NoFill)

    $attrs = if ($null -ne $Width) { " w=`"$Width`"" } else { '' }
    $body = if ($NoFill) { '<a:noFill/>' } else { SolidFill $Rgb }
    if ($Dash) { $body += "<a:prstDash val=`"$Dash`"/>" }
    if ($HeadEnd) { $body += $HeadEnd }
    if ($TailEnd) { $body += $TailEnd }
    return "<a:ln$attrs>$body</a:ln>"
}

function LineEnd([string] $element, [string] $type, [string] $width, [string] $length) {
    return "<a:$element type=`"$type`" w=`"$width`" len=`"$length`"/>"
}

# `xdr:style`. The four references are mandatory and in this order (CT_ShapeStyle), so a probe that
# wants to vary only `lnRef/@idx` still states the other three.
function Style([int] $lnIdx, [int] $fillIdx, [int] $effectIdx, [string] $fontRef) {
    $font = if ($fontRef) { $fontRef } else { '<a:schemeClr val="lt1"/>' }
    return "<xdr:style><a:lnRef idx=`"$lnIdx`"><a:schemeClr val=`"accent1`"/></a:lnRef>" +
    "<a:fillRef idx=`"$fillIdx`"><a:schemeClr val=`"accent1`"/></a:fillRef>" +
    "<a:effectRef idx=`"$effectIdx`"><a:schemeClr val=`"accent1`"/></a:effectRef>" +
    "<a:fontRef idx=`"minor`">$font</a:fontRef></xdr:style>"
}

# A text body. Every piece is optional, because which piece is ABSENT is the subject of OPEN-13,
# OPEN-14 and the inset confirmation — a helper that defaulted them would answer its own question.
function TxBody {
    param([string] $Text, [object] $Sz = $null, [string] $RunFill = $null,
        [string] $BodyPr = '<a:bodyPr/>', [string] $ParaPr = '')

    $rpr = '<a:rPr lang="en-US"'
    if ($null -ne $Sz) { $rpr += " sz=`"$Sz`"" }
    if ($RunFill) { $rpr += "><a:solidFill><a:srgbClr val=`"$RunFill`"/></a:solidFill></a:rPr>" }
    else { $rpr += '/>' }

    $escaped = [Security.SecurityElement]::Escape($Text)
    return "<xdr:txBody>$BodyPr<a:lstStyle/><a:p>$ParaPr<a:r>$rpr<a:t>$escaped</a:t></a:r></a:p></xdr:txBody>"
}

# --- the value spaces the probes sweep, each in its schema's own order ---------------------------

# ST_PresetLineDashVal, all eleven (FS-19 OPEN-10 names the same count).
$DashPresets = @(
    'solid', 'dot', 'dash', 'lgDash', 'dashDot', 'lgDashDot', 'lgDashDotDot',
    'sysDash', 'sysDot', 'sysDashDot', 'sysDashDotDot')

# ST_LineEndType, all six. `none` is swept with the rest rather than assumed: a type that draws
# nothing is a reading, and it is the control every other row's extent is measured against.
$LineEndTypes = @('none', 'triangle', 'stealth', 'diamond', 'oval', 'arrow')
$LineEndSizes = @('sm', 'med', 'lg')

# ST_PresetPatternVal, all fifty-four, in the schema's own order.
$PatternPresets = @(
    'pct5', 'pct10', 'pct20', 'pct25', 'pct30', 'pct40', 'pct50', 'pct60', 'pct70', 'pct75',
    'pct80', 'pct90', 'horz', 'vert', 'ltHorz', 'ltVert', 'dkHorz', 'dkVert', 'narHorz', 'narVert',
    'dashHorz', 'dashVert', 'cross', 'dnDiag', 'upDiag', 'ltDnDiag', 'ltUpDiag', 'dkDnDiag',
    'dkUpDiag', 'wdDnDiag', 'wdUpDiag', 'dashDnDiag', 'dashUpDiag', 'diagCross', 'smCheck',
    'lgCheck', 'smGrid', 'lgGrid', 'dotGrid', 'smConfetti', 'lgConfetti', 'horzBrick', 'diagBrick',
    'solidDmnd', 'openDmnd', 'dotDmnd', 'plaid', 'sphere', 'weave', 'divot', 'shingle', 'wave',
    'trellis', 'zigZag')

# The presets whose `presetShapeDefinitions` path fills OPEN-5 asks the factor of. `bevel` is the
# one that reaches all four modes in a single shape, which is why it leads; the rest are here so a
# mode that turns out to be shape-dependent shows up as a disagreement rather than as one number.
$ShadedPresets = @('bevel', 'cube', 'can', 'foldedCorner', 'verticalScroll', 'horizontalScroll')

$Wrap = 'The quick brown fox jumps over the lazy dog and keeps running past it.'

# ------------------------------------------------------------------------------------------------
# The probes. One entry per question or family, in FS-19 Open-row order.
#
# `Route` is `com` when Excel's own writer is the reading and `authored` when the markup states the
# value and the question is what Excel prints for it. `Setup` runs against the base worksheet over
# COM before the drawing is written, and is where a page-setup question (OPEN-17, 18, 19, 20) puts
# its subject. `Shapes` is a scriptblock rather than a list because one probe needs a geometry
# Excel only reports after the sheet exists — the column width OPEN-1's disagreement is stated in.
# ------------------------------------------------------------------------------------------------

# OPEN-11's cross-product at one stroke width: six types by three `@w` by three `@len`, laid out
# three to a row so the whole sweep prints on one page and the reader never has to join pages.
function New-LineEndSweep([int] $strokeWidth) {
    $out = @()
    $i = 0
    foreach ($type in $LineEndTypes) {
        foreach ($w in $LineEndSizes) {
            foreach ($len in $LineEndSizes) {
                $col = $i % 3
                $row = [Math]::Floor($i / 3)
                $out += @{
                    Kind = 'cxnSp'; Prst = 'line'
                    Name = "$type-w$w-len$len"
                    X = (In (0.25 + 2.3 * $col)); Y = (In (0.3 + 0.48 * $row))
                    Cx = (In 1.5); Cy = 0
                    Ln = (Ln -Width $strokeWidth -Rgb 'FF0000' `
                            -TailEnd (LineEnd 'tailEnd' $type $w $len))
                }
                $i++
            }
        }
    }
    return $out
}

function Get-Probes {
    @(
        @{
            Name = 'com-defaults'
            Rows = 'OPEN-12, OPEN-14, section 7.1 insets'
            Route = 'com'
            Question = 'What does Excel WRITE by default for a shape, a text box and a connector?'
        }

        @{
            Name = 'line-defaults'
            Rows = 'OPEN-9, OPEN-12'
            Route = 'authored'
            Question = 'a:ln absent with no lnRef; lnRef idx=0; a:ln with no @w.'
            Shapes = {
                $out = @()
                $y = 0.3
                $cases = @(
                    @{ N = 'no-style-no-ln'; St = $null; L = $null }
                    @{ N = 'lnref-0'; St = (Style 0 1 0); L = $null }
                    @{ N = 'lnref-1'; St = (Style 1 1 0); L = $null }
                    @{ N = 'lnref-2'; St = (Style 2 1 0); L = $null }
                    @{ N = 'lnref-3'; St = (Style 3 1 0); L = $null }
                    @{ N = 'ln-no-width'; St = $null; L = (Ln -Rgb 'FF0000') }
                    @{ N = 'ln-empty'; St = $null; L = '<a:ln/>' }
                    @{ N = 'ln-no-width-styled'; St = (Style 2 1 0); L = (Ln -Rgb 'FF0000') }
                    @{ N = 'ln-w-9525'; St = $null; L = (Ln -Width 9525 -Rgb 'FF0000') }
                    @{ N = 'ln-w-12700'; St = $null; L = (Ln -Width 12700 -Rgb 'FF0000') }
                    @{ N = 'ln-nofill'; St = $null; L = (Ln -Width 38100 -NoFill) }
                )
                foreach ($case in $cases) {
                    $shape = @{
                        Name = $case.N; Prst = 'rect'
                        X = (In 0.4); Y = (In $y); Cx = (In 2.0); Cy = (In 0.4)
                        Fill = (SolidFill 'C0C0C0')
                    }
                    if ($case.L) { $shape.Ln = $case.L }
                    if ($case.St) { $shape.Style = $case.St }
                    $out += $shape
                    $y += 0.75
                }
                $out
            }
        }

        @{
            Name = 'dash-presets'
            Rows = 'OPEN-10'
            Route = 'authored'
            Question = 'The dash array of each of the eleven ST_PresetLineDashVal, at three widths.'
            Shapes = {
                $out = @()
                $widths = @(12700, 38100, 76200)
                for ($c = 0; $c -lt $widths.Count; $c++) {
                    for ($r = 0; $r -lt $DashPresets.Count; $r++) {
                        $out += @{
                            Kind = 'cxnSp'; Prst = 'line'
                            Name = "$($DashPresets[$r])-$($widths[$c])"
                            X = (In (0.3 + 2.4 * $c)); Y = (In (0.35 + 0.78 * $r))
                            Cx = (In 2.0); Cy = 0
                            Ln = (Ln -Width $widths[$c] -Rgb 'FF0000' -Dash $DashPresets[$r])
                        }
                    }
                }
                $out
            }
        }

        @{
            Name = 'line-ends-1pt'
            Rows = 'OPEN-11'
            Route = 'authored'
            Question = 'ST_LineEndType by @w by @len at a 1 pt stroke.'
            Shapes = { New-LineEndSweep 12700 }
        }

        @{
            Name = 'line-ends-3pt'
            Rows = 'OPEN-11'
            Route = 'authored'
            Question = 'The same cross-product at a 3 pt stroke — the width-proportionality arm.'
            Shapes = { New-LineEndSweep 38100 }
        }

        # Two widths fit two DIFFERENT models and the record must not pick one by taste. The 1 pt
        # and 3 pt sweeps above give head sizes {4,6,10} and {6,9,15}, which `k x max(w, 2 pt)` and
        # `k x (1.5 + w/2)` both reproduce exactly for k = {2,3,5}. They disagree at 6 pt
        # ({12,18,30} against {9,13.5,22.5}) and at half a point ({4,6,10} against {3.5,5.25,8.75}),
        # so these two sweeps are the discriminator rather than more of the same.
        @{
            Name = 'line-ends-6pt'
            Rows = 'OPEN-11'
            Route = 'authored'
            Question = 'The cross-product at a 6 pt stroke — the upper discriminator.'
            Shapes = { New-LineEndSweep 76200 }
        }

        @{
            Name = 'line-ends-half-pt'
            Rows = 'OPEN-11'
            Route = 'authored'
            Question = 'The cross-product at a 0.5 pt stroke — the lower discriminator.'
            Shapes = { New-LineEndSweep 6350 }
        }

        @{
            Name = 'patterns'
            Rows = 'OPEN-8'
            Route = 'authored'
            Question = 'The foreground coverage of every ST_PresetPatternVal.'
            Shapes = {
                $out = @()
                for ($i = 0; $i -lt $PatternPresets.Count; $i++) {
                    $col = $i % 6
                    $row = [Math]::Floor($i / 6)
                    $out += @{
                        Name = $PatternPresets[$i]; Prst = 'rect'
                        X = (In (0.25 + 1.1 * $col)); Y = (In (0.3 + 0.95 * $row))
                        Cx = (In 0.6); Cy = (In 0.6)
                        Fill = ("<a:pattFill prst=`"$($PatternPresets[$i])`">" +
                            '<a:fgClr><a:srgbClr val="000000"/></a:fgClr>' +
                            '<a:bgClr><a:srgbClr val="FFFFFF"/></a:bgClr></a:pattFill>')
                        Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                }
                # Two controls whose coverage is known before the run: solid black is 1.0 and solid
                # white is 0.0, so a decoder that reports anything else for them is reporting its
                # own arithmetic rather than Excel's tile.
                $out += @{
                    Name = 'control-black'; Prst = 'rect'
                    X = (In 0.25); Y = (In 9.1); Cx = (In 0.6); Cy = (In 0.6)
                    Fill = (SolidFill '000000'); Ln = '<a:ln><a:noFill/></a:ln>'
                }
                $out += @{
                    Name = 'control-white'; Prst = 'rect'
                    X = (In 1.35); Y = (In 9.1); Cx = (In 0.6); Cy = (In 0.6)
                    Fill = (SolidFill 'FFFFFF'); Ln = '<a:ln><a:noFill/></a:ln>'
                }
                $out
            }
        }

        @{
            Name = 'lighten-darken'
            Rows = 'OPEN-5'
            Route = 'authored'
            Question = 'The factor a path fill of lighten/lightenLess/darken/darkenLess applies.'
            Shapes = {
                $out = @()
                $bases = @('808080', 'FF0000')
                for ($b = 0; $b -lt $bases.Count; $b++) {
                    for ($i = 0; $i -lt $ShadedPresets.Count; $i++) {
                        $col = $i % 3
                        $row = [Math]::Floor($i / 3) + 3 * $b
                        $out += @{
                            Name = "$($ShadedPresets[$i])-$($bases[$b])"; Prst = $ShadedPresets[$i]
                            X = (In (0.3 + 2.3 * $col)); Y = (In (0.3 + 1.5 * $row))
                            Cx = (In 1.4); Cy = (In 1.1)
                            Fill = (SolidFill $bases[$b])
                            Ln = '<a:ln><a:noFill/></a:ln>'
                        }
                    }
                    # The unshaded control: the same fill through a preset with one path, so the
                    # base colour Excel resolves is read rather than assumed to be the stated one.
                    $out += @{
                        Name = "rect-$($bases[$b])"; Prst = 'rect'
                        X = (In 0.3); Y = (In (0.3 + 1.5 * (2 + 3 * $b)))
                        Cx = (In 1.4); Cy = (In 0.5)
                        Fill = (SolidFill $bases[$b]); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                }
                $out
            }
        }

        # Two base colours fit two factors and the record must not pick one by taste. `bevel` on
        # `808080` and `FF0000` gives fills that `lumMod 80000` reproduces to within 1/255 and
        # `lumMod 80392` reproduces exactly, and a residual that small is exactly what a base with
        # more structure can settle. These six bases also separate "the modulation is on HSL
        # luminance" from "it is per channel", which no grey and no primary can: a saturated
        # non-primary moves differently under the two.
        @{
            Name = 'lighten-darken-bases'
            Rows = 'OPEN-5'
            Route = 'authored'
            Question = 'The same four modes over six bases — the factor, and whether it is HSL or per channel.'
            Shapes = {
                $bases = @('808080', 'FF0000', '3366CC', '404040', 'C0C0C0', '19B36E')
                $out = @()
                for ($i = 0; $i -lt $bases.Count; $i++) {
                    $col = $i % 3
                    $row = [Math]::Floor($i / 3)
                    $out += @{
                        Name = "bevel-$($bases[$i])"; Prst = 'bevel'
                        X = (In (0.3 + 2.3 * $col)); Y = (In (0.3 + 2.0 * $row))
                        Cx = (In 1.6); Cy = (In 1.6)
                        Fill = (SolidFill $bases[$i]); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                }
                # Each base again through a one-path preset, so the base Excel resolved is read on
                # the same page rather than assumed to be the stated one.
                for ($i = 0; $i -lt $bases.Count; $i++) {
                    $out += @{
                        Name = "control-$($bases[$i])"; Prst = 'rect'
                        X = (In (0.3 + 1.1 * $i)); Y = (In 4.6); Cx = (In 1.0); Cy = (In 0.5)
                        Fill = (SolidFill $bases[$i]); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                }
                $out
            }
        }

        @{
            Name = 'text-defaults'
            Rows = 'OPEN-13, OPEN-14, section 7.1 insets'
            Route = 'authored'
            Question = 'A run with no solidFill and a frame with no fontRef; a run with no @sz; the inset defaults.'
            Shapes = {
                $dark = SolidFill '000080'
                $bodyTop = '<a:bodyPr wrap="none" anchor="t"/>'
                $out = @()
                $y = 0.3
                $cases = @(
                    @{ N = 'no-style-no-runfill'; St = $null; Sz = $null; RunFill = $null; Body = $bodyTop }
                    @{ N = 'fontref-lt1'; St = (Style 2 1 0 '<a:schemeClr val="lt1"/>'); Sz = 1800; RunFill = $null; Body = $bodyTop }
                    @{ N = 'fontref-dk1'; St = (Style 2 1 0 '<a:schemeClr val="dk1"/>'); Sz = 1800; RunFill = $null; Body = $bodyTop }
                    @{ N = 'fontref-accent2'; St = (Style 2 1 0 '<a:schemeClr val="accent2"/>'); Sz = 1800; RunFill = $null; Body = $bodyTop }
                    @{ N = 'fontref-srgb-00ff00'; St = (Style 2 1 0 '<a:srgbClr val="00FF00"/>'); Sz = 1800; RunFill = $null; Body = $bodyTop }
                    @{ N = 'run-fill-red-control'; St = $null; Sz = 1800; RunFill = 'FF0000'; Body = $bodyTop }
                    @{ N = 'sz-1800-control'; St = $null; Sz = 1800; RunFill = 'FF0000'; Body = $bodyTop }
                    @{ N = 'sz-1100-control'; St = $null; Sz = 1100; RunFill = 'FF0000'; Body = $bodyTop }
                    @{ N = 'insets-absent'; St = $null; Sz = 1800; RunFill = 'FF0000'; Body = $null }
                    @{ N = 'insets-zero'; St = $null; Sz = 1800; RunFill = 'FF0000'; Body = '<a:bodyPr lIns="0" tIns="0" rIns="0" bIns="0" wrap="none" anchor="t"/>' }
                    @{ N = 'insets-stated-default'; St = $null; Sz = 1800; RunFill = 'FF0000'; Body = '<a:bodyPr lIns="91440" tIns="45720" rIns="91440" bIns="45720" wrap="none" anchor="t"/>' }
                )
                foreach ($case in $cases) {
                    $body = if ($null -eq $case.Body) { '' } else { $case.Body }
                    $txBody = if ($null -eq $case.Body) {
                        # No `a:bodyPr` AT ALL: CT_TextBody makes it mandatory, so the absent case
                        # is the empty element, which is what a file that states no inset carries.
                        TxBody -Text 'Hxg' -Sz $case.Sz -RunFill $case.RunFill -BodyPr '<a:bodyPr/>'
                    }
                    else {
                        TxBody -Text 'Hxg' -Sz $case.Sz -RunFill $case.RunFill -BodyPr $body
                    }
                    $shape = @{
                        Name = $case.N; Prst = 'rect'
                        X = (In 0.4); Y = (In $y); Cx = (In 2.6); Cy = (In 0.7)
                        Fill = $dark
                        Ln = '<a:ln><a:noFill/></a:ln>'
                        TxBody = $txBody
                    }
                    if ($case.St) { $shape.Style = $case.St }
                    $out += $shape
                    $y += 0.82
                }
                $out
            }
        }

        @{
            Name = 'text-defaults-normal14'
            Rows = 'OPEN-14'
            Route = 'authored'
            Question = 'Is the resolved default @sz a constant, or the workbook Normal font size?'
            Setup = {
                param($ws)
                # The one variable that separates the two readings. `text-defaults` runs on a
                # workbook whose Normal font is Calibri 11, and 1100 is both "Excel's constant" and
                # "the Normal size" there — a coincidence that would have been written up as a
                # constant. Here the Normal font is 14 pt and nothing else changes.
                $ws.Parent.Styles.Item('Normal').Font.Size = 14
            }
            Shapes = {
                $out = @()
                $y = 0.3
                $cases = @(
                    @{ N = 'no-sz'; Sz = $null }
                    @{ N = 'sz-1100-control'; Sz = 1100 }
                    @{ N = 'sz-1400-control'; Sz = 1400 }
                )
                foreach ($case in $cases) {
                    $out += @{
                        Name = $case.N; Prst = 'rect'
                        X = (In 0.4); Y = (In $y); Cx = (In 2.6); Cy = (In 0.7)
                        Fill = (SolidFill '000080'); Ln = '<a:ln><a:noFill/></a:ln>'
                        TxBody = (TxBody -Text 'Hxg' -Sz $case.Sz -RunFill 'FF0000' `
                                -BodyPr '<a:bodyPr wrap="none" anchor="t"/>')
                    }
                    $y += 0.9
                }
                $out
            }
        }

        @{
            Name = 'line-spacing'
            Rows = 'OPEN-15'
            Route = 'authored'
            Question = 'a:lnSpc/a:spcPct multiplies the shaped line height or the paragraph largest run.'
            Shapes = {
                $body = '<a:bodyPr wrap="square" anchor="t"/>'
                $small = '<a:rPr lang="en-US" sz="900"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:rPr>'
                $large = '<a:rPr lang="en-US" sz="2400"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:rPr>'
                $mk = {
                    param([string] $name, [string] $lnSpc, [string] $runs, [double] $y)
                    $para = "<a:p><a:pPr>$lnSpc</a:pPr>$runs</a:p>"
                    @{
                        Name = $name; Prst = 'rect'
                        X = (In 0.4); Y = (In $y); Cx = (In 3.0); Cy = (In 1.5)
                        Fill = '<a:noFill/>'; Ln = '<a:ln w="3175"><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill></a:ln>'
                        TxBody = "<xdr:txBody>$body<a:lstStyle/>$para</xdr:txBody>"
                    }
                }
                $nineOnly = "<a:r>$small<a:t>$Wrap</a:t></a:r>"
                $bigOnly = "<a:r>$large<a:t>$Wrap</a:t></a:r>"
                $mixed = "<a:r>$small<a:t>$Wrap</a:t></a:r><a:r>$large<a:t>BIG</a:t></a:r><a:r>$small<a:t> $Wrap</a:t></a:r>"
                @(
                    (& $mk 'pct100-9pt' '<a:lnSpc><a:spcPct val="100000"/></a:lnSpc>' $nineOnly 0.3)
                    (& $mk 'pct150-9pt' '<a:lnSpc><a:spcPct val="150000"/></a:lnSpc>' $nineOnly 1.9)
                    (& $mk 'pct100-24pt' '<a:lnSpc><a:spcPct val="100000"/></a:lnSpc>' $bigOnly 3.5)
                    (& $mk 'pct150-24pt' '<a:lnSpc><a:spcPct val="150000"/></a:lnSpc>' $bigOnly 5.1)
                    (& $mk 'pct150-mixed' '<a:lnSpc><a:spcPct val="150000"/></a:lnSpc>' $mixed 6.7)
                    (& $mk 'pts1800-9pt' '<a:lnSpc><a:spcPts val="1800"/></a:lnSpc>' $nineOnly 8.3)
                )
            }
        }

        @{
            Name = 'flip-rot'
            Rows = 'OPEN-2, OPEN-3'
            Route = 'authored'
            Question = 'flip then rotate, or rotate then flip; and whether a flipped shape mirrors its text.'
            Shapes = {
                $fill = SolidFill 'FF0000'
                $text = TxBody -Text 'Fq' -Sz 1400 -RunFill 'FFFFFF' -BodyPr '<a:bodyPr wrap="none" anchor="ctr"/>'
                $cases = @(
                    @{ N = 'plain'; Rot = $null; H = $false; V = $false; T = $false }
                    @{ N = 'rot90'; Rot = 5400000; H = $false; V = $false; T = $false }
                    @{ N = 'rot45'; Rot = 2700000; H = $false; V = $false; T = $false }
                    @{ N = 'fliph'; Rot = $null; H = $true; V = $false; T = $false }
                    @{ N = 'flipv'; Rot = $null; H = $false; V = $true; T = $false }
                    @{ N = 'fliph-rot90'; Rot = 5400000; H = $true; V = $false; T = $false }
                    @{ N = 'flipv-rot90'; Rot = 5400000; H = $false; V = $true; T = $false }
                    @{ N = 'fliph-rot45'; Rot = 2700000; H = $true; V = $false; T = $false }
                    @{ N = 'plain-text'; Rot = $null; H = $false; V = $false; T = $true }
                    @{ N = 'fliph-text'; Rot = $null; H = $true; V = $false; T = $true }
                    @{ N = 'flipv-text'; Rot = $null; H = $false; V = $true; T = $true }
                    @{ N = 'fliph-rot90-text'; Rot = 5400000; H = $true; V = $false; T = $true }
                )
                $out = @()
                for ($i = 0; $i -lt $cases.Count; $i++) {
                    $case = $cases[$i]
                    $col = $i % 3
                    $row = [Math]::Floor($i / 3)
                    $shape = @{
                        Name = $case.N; Prst = 'rightArrow'
                        X = (In (0.4 + 2.3 * $col)); Y = (In (0.4 + 2.2 * $row))
                        Cx = (In 1.6); Cy = (In 0.7)
                        Fill = $fill; Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    if ($null -ne $case.Rot) { $shape.Rot = $case.Rot }
                    if ($case.H) { $shape.FlipH = $true }
                    if ($case.V) { $shape.FlipV = $true }
                    if ($case.T) { $shape.TxBody = $text }
                    $out += $shape
                }
                $out
            }
        }

        @{
            Name = 'xfrm-vs-anchor'
            Rows = 'OPEN-1'
            Route = 'authored'
            Setup = {
                param($ws)
                # A stated grid, so the disagreement below is three columns wide by arithmetic and
                # not by a font measurement. Read back in points and printed by `author`.
                $ws.Columns.ColumnWidth = 8.43
                $ws.Rows.RowHeight = 20.0
            }
            Shapes = {
                param($ctx)
                $colEmu = [int] $ctx.ColumnWidthEmu
                $rowEmu = [int] $ctx.RowHeightEmu
                @(
                    # Control: anchor and xfrm name the same rectangle.
                    @{
                        Name = 'agree'; Prst = 'rect'; Anchor = 'twoCell'
                        FromCol = 0; FromColOff = 0; FromRow = 1; FromRowOff = 0
                        ToCol = 2; ToColOff = 0; ToRow = 3; ToRowOff = 0
                        X = 0; Y = $rowEmu; Cx = (2 * $colEmu); Cy = (2 * $rowEmu)
                        Fill = (SolidFill '0000FF'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # The question: the same anchor, an xfrm three columns right and three rows down.
                    @{
                        Name = 'disagree'; Prst = 'rect'; Anchor = 'twoCell'
                        FromCol = 0; FromColOff = 0; FromRow = 6; FromRowOff = 0
                        ToCol = 2; ToColOff = 0; ToRow = 8; ToRowOff = 0
                        X = (3 * $colEmu); Y = (9 * $rowEmu); Cx = (2 * $colEmu); Cy = (2 * $rowEmu)
                        Fill = (SolidFill 'FF0000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # The size half of the same question, isolated: same origin, different extent.
                    @{
                        Name = 'disagree-size'; Prst = 'rect'; Anchor = 'twoCell'
                        FromCol = 0; FromColOff = 0; FromRow = 12; FromRowOff = 0
                        ToCol = 2; ToColOff = 0; ToRow = 14; ToRowOff = 0
                        X = 0; Y = (12 * $rowEmu); Cx = (4 * $colEmu); Cy = (4 * $rowEmu)
                        Fill = (SolidFill '008000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                )
            }
        }

        @{
            Name = 'group-scale'
            Rows = 'OPEN-4, OPEN-20'
            Route = 'authored'
            Question = 'Does a group scaling scale its members line widths, or only their geometry?'
            Shapes = {
                $child = {
                    param([int] $x, [int] $y, [int] $cx, [int] $cy, [string] $name)
                    @{
                        Name = $name; Prst = 'rect'
                        X = $x; Y = $y; Cx = $cx; Cy = $cy
                        Fill = '<a:noFill/>'
                        Ln = (Ln -Width 38100 -Rgb 'FF0000')
                    }
                }
                @(
                    # 1x: ext equals chExt, so the child's stroke is the unscaled reading.
                    @{
                        Kind = 'grpSp'; Name = 'group-1x'
                        X = (In 0.4); Y = (In 0.4); Cx = (In 2.0); Cy = (In 1.0)
                        ChX = 0; ChY = 0; ChCx = (In 2.0); ChCy = (In 1.0)
                        Children = @((& $child 0 0 (In 2.0) (In 1.0) 'child-1x'))
                    }
                    # 2x.
                    @{
                        Kind = 'grpSp'; Name = 'group-2x'
                        X = (In 0.4); Y = (In 1.8); Cx = (In 4.0); Cy = (In 2.0)
                        ChX = 0; ChY = 0; ChCx = (In 2.0); ChCy = (In 1.0)
                        Children = @((& $child 0 0 (In 2.0) (In 1.0) 'child-2x'))
                    }
                    # 0.5x.
                    @{
                        Kind = 'grpSp'; Name = 'group-half'
                        X = (In 0.4); Y = (In 4.2); Cx = (In 1.0); Cy = (In 0.5)
                        ChX = 0; ChY = 0; ChCx = (In 2.0); ChCy = (In 1.0)
                        Children = @((& $child 0 0 (In 2.0) (In 1.0) 'child-half'))
                    }
                    # Ungrouped control at the same stated width.
                    @{
                        Name = 'ungrouped'; Prst = 'rect'
                        X = (In 0.4); Y = (In 5.2); Cx = (In 2.0); Cy = (In 1.0)
                        Fill = '<a:noFill/>'; Ln = (Ln -Width 38100 -Rgb '0000FF')
                    }
                    # A non-uniform group: 2x across and 1x down, which separates "scaled by the
                    # geometric mean" from "not scaled at all" — two readings one uniform group
                    # cannot tell apart.
                    @{
                        Kind = 'grpSp'; Name = 'group-2x-1y'
                        X = (In 0.4); Y = (In 6.6); Cx = (In 4.0); Cy = (In 1.0)
                        ChX = 0; ChY = 0; ChCx = (In 2.0); ChCy = (In 1.0)
                        Children = @((& $child 0 0 (In 2.0) (In 1.0) 'child-2x-1y'))
                    }
                )
            }
        }

        @{
            Name = 'page-scale-100'
            Rows = 'OPEN-20'
            Route = 'authored'
            Question = 'Does the line width scale with the sheet page-scale factor? The 100 % arm.'
            Setup = { param($ws) $ws.PageSetup.Zoom = $false; $ws.PageSetup.FitToPagesWide = $false; $ws.PageSetup.Zoom = 100 }
            Shapes = { New-PageScaleShapes }
        }

        @{
            Name = 'page-scale-50'
            Rows = 'OPEN-20'
            Route = 'authored'
            Question = 'The same shapes at pageSetup/@scale = 50.'
            Setup = { param($ws) $ws.PageSetup.Zoom = $false; $ws.PageSetup.FitToPagesWide = $false; $ws.PageSetup.Zoom = 50 }
            Shapes = { New-PageScaleShapes }
        }

        @{
            Name = 'title-band'
            Rows = 'OPEN-17'
            Route = 'authored'
            Question = 'A frame whose rectangle overlaps a repeated title band — drawn once, or on every page?'
            Setup = {
                param($ws)
                # Three title rows and enough body to force a second page. The band's own cells are
                # filled so the repeat is visible in the export as text, independently of the frame.
                for ($r = 1; $r -le 3; $r++) { $ws.Cells.Item($r, 1).Value2 = "TITLE ROW $r" }
                for ($r = 4; $r -le 200; $r++) { $ws.Cells.Item($r, 1).Value2 = "body $r" }
                $ws.Rows.RowHeight = 20.0
                $ws.PageSetup.PrintTitleRows = '$1:$3'
            }
            Shapes = {
                @(
                    # Across the band: rows 1-6 at a 20 pt row height is 0 to 120 pt from the top.
                    @{
                        Name = 'across-the-band'; Prst = 'rect'
                        X = (In 1.5); Y = 0; Cx = (In 2.0); Cy = (Pt 120)
                        Fill = (SolidFill 'FF0000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Inside the band only.
                    @{
                        Name = 'inside-the-band'; Prst = 'rect'
                        X = (In 4.0); Y = (Pt 5); Cx = (In 1.5); Cy = (Pt 50)
                        Fill = (SolidFill '0000FF'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Well below it, on page 1 only — the control that says the export paginated.
                    @{
                        Name = 'body-only'; Prst = 'rect'
                        X = (In 1.5); Y = (Pt 300); Cx = (In 2.0); Cy = (Pt 40)
                        Fill = (SolidFill '008000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                )
            }
        }

        @{
            Name = 'print-area'
            Rows = 'OPEN-18'
            Route = 'authored'
            Question = 'A frame hanging past an explicit Print_Area — drawn, clipped, or dropped?'
            Setup = {
                param($ws)
                $ws.Columns.ColumnWidth = 8.43
                $ws.Rows.RowHeight = 20.0
                for ($r = 1; $r -le 20; $r++) {
                    for ($c = 1; $c -le 4; $c++) { $ws.Cells.Item($r, $c).Value2 = "r$r c$c" }
                }
                $ws.PageSetup.PrintArea = '$A$1:$D$20'
            }
            Shapes = {
                param($ctx)
                $colEmu = [int] $ctx.ColumnWidthEmu
                $rowEmu = [int] $ctx.RowHeightEmu
                @(
                    # Straddles the right edge of the print area: starts in column C, ends past H.
                    @{
                        Name = 'past-right-edge'; Prst = 'rect'
                        X = (2 * $colEmu); Y = (2 * $rowEmu); Cx = (6 * $colEmu); Cy = (3 * $rowEmu)
                        Fill = (SolidFill 'FF0000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Straddles the bottom edge: starts at row 18, ends past row 26.
                    @{
                        Name = 'past-bottom-edge'; Prst = 'rect'
                        X = 0; Y = (17 * $rowEmu); Cx = (2 * $colEmu); Cy = (9 * $rowEmu)
                        Fill = (SolidFill '0000FF'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Wholly outside, to the right.
                    @{
                        Name = 'wholly-outside'; Prst = 'rect'
                        X = (5 * $colEmu); Y = (8 * $rowEmu); Cx = (2 * $colEmu); Cy = (2 * $rowEmu)
                        Fill = (SolidFill '008000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Wholly inside — the control that says the export drew shapes at all.
                    @{
                        Name = 'wholly-inside'; Prst = 'rect'
                        X = 0; Y = 0; Cx = (2 * $colEmu); Cy = $rowEmu
                        Fill = (SolidFill 'FF00FF'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                )
            }
        }

        @{
            Name = 'page-edge'
            Rows = 'OPEN-19'
            Route = 'authored'
            Question = 'The page-edge clip — the content block, or the body rect?'
            Setup = {
                param($ws)
                $ws.Columns.ColumnWidth = 8.43
                $ws.Rows.RowHeight = 20.0
                # Twenty columns of content, which at this width paginates across, and forty rows,
                # which does not. So the only break the export has is the vertical one this probe
                # is about.
                for ($r = 1; $r -le 40; $r++) {
                    for ($c = 1; $c -le 20; $c++) { $ws.Cells.Item($r, $c).Value2 = "r$r c$c" }
                }
            }
            Shapes = {
                param($ctx)
                $colEmu = [int] $ctx.ColumnWidthEmu
                $rowEmu = [int] $ctx.RowHeightEmu
                @(
                    # Spans columns F to L, which at this width crosses the first vertical break.
                    @{
                        Name = 'across-the-break'; Prst = 'rect'
                        X = (5 * $colEmu); Y = (2 * $rowEmu); Cx = (7 * $colEmu); Cy = (3 * $rowEmu)
                        Fill = (SolidFill 'FF0000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    # Wholly on page 1, and wholly on page 2 — the two controls.
                    @{
                        Name = 'page-1-only'; Prst = 'rect'
                        X = 0; Y = (7 * $rowEmu); Cx = (2 * $colEmu); Cy = (2 * $rowEmu)
                        Fill = (SolidFill '0000FF'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                    @{
                        Name = 'page-2-only'; Prst = 'rect'
                        X = (14 * $colEmu); Y = (12 * $rowEmu); Cx = (2 * $colEmu); Cy = (2 * $rowEmu)
                        Fill = (SolidFill '008000'); Ln = '<a:ln><a:noFill/></a:ln>'
                    }
                )
            }
        }

        @{
            Name = 'autofit'
            Rows = 'OPEN-16'
            Route = 'com'
            Question = 'a:spAutoFit — honour the saved geometry, or re-grow the frame to the text?'
        }
    )
}

# OPEN-20's two arms share their shapes exactly, so a difference between the two exports is the
# page scale and nothing else.
function New-PageScaleShapes {
    @(
        @{
            Name = 'rect-3pt'; Prst = 'rect'
            X = (In 0.4); Y = (In 0.4); Cx = (In 2.0); Cy = (In 1.0)
            Fill = '<a:noFill/>'; Ln = (Ln -Width 38100 -Rgb 'FF0000')
        }
        @{
            Kind = 'cxnSp'; Prst = 'line'; Name = 'line-1pt'
            X = (In 0.4); Y = (In 2.0); Cx = (In 2.0); Cy = 0
            Ln = (Ln -Width 12700 -Rgb '0000FF')
        }
        @{
            Kind = 'cxnSp'; Prst = 'line'; Name = 'line-dashed-3pt'
            X = (In 0.4); Y = (In 2.6); Cx = (In 2.0); Cy = 0
            Ln = (Ln -Width 38100 -Rgb '008000' -Dash 'dash')
        }
    )
}

# ------------------------------------------------------------------------------------------------
# The PDF reader.
#
# Deliberately NOT a regex over `re` or over `w`. A number in a content stream means nothing until
# the graphics state that used it is known: an unpainted rectangle is a clipping path and Excel
# emits one around every cell, a `w` outside any painting operator sets a width nothing strokes,
# and a `cm` two operators earlier changes what all of them mean. So the stream is tokenised and
# interpreted, and what this verb prints is painted ink.
# ------------------------------------------------------------------------------------------------

function Get-PdfTokens([string] $text) {
    $tokens = [Collections.Generic.List[object]]::new()
    $i = 0
    $n = $text.Length

    while ($i -lt $n) {
        $ch = $text[$i]

        if ($ch -eq ' ' -or $ch -eq "`t" -or $ch -eq "`r" -or $ch -eq "`n" -or $ch -eq "`f" -or $ch -eq "`0") {
            $i++
            continue
        }

        if ($ch -eq '%') {
            while ($i -lt $n -and $text[$i] -ne "`n" -and $text[$i] -ne "`r") { $i++ }
            continue
        }

        if ($ch -eq '(') {
            # A literal string, with the nesting and the backslash escapes the format allows. The
            # depth counter is what keeps an unescaped '(' inside a string from ending it early.
            $i++
            $depth = 1
            $builder = [Text.StringBuilder]::new()
            while ($i -lt $n -and $depth -gt 0) {
                $c = $text[$i]
                if ($c -eq '\') {
                    if ($i + 1 -lt $n) { [void] $builder.Append($text[$i + 1]); $i += 2 } else { $i++ }
                    continue
                }
                if ($c -eq '(') { $depth++ }
                elseif ($c -eq ')') { $depth--; if ($depth -eq 0) { $i++; break } }
                [void] $builder.Append($c)
                $i++
            }
            $tokens.Add(@{ K = 'str'; V = $builder.ToString() })
            continue
        }

        if ($ch -eq '<') {
            if ($i + 1 -lt $n -and $text[$i + 1] -eq '<') {
                $tokens.Add(@{ K = 'op'; V = '<<' }); $i += 2; continue
            }
            $close = $text.IndexOf('>', $i)
            if ($close -lt 0) { break }
            $tokens.Add(@{ K = 'str'; V = $text.Substring($i + 1, $close - $i - 1) })
            $i = $close + 1
            continue
        }

        if ($ch -eq '>') {
            if ($i + 1 -lt $n -and $text[$i + 1] -eq '>') { $tokens.Add(@{ K = 'op'; V = '>>' }); $i += 2 }
            else { $i++ }
            continue
        }

        if ($ch -eq '[' -or $ch -eq ']' -or $ch -eq '{' -or $ch -eq '}') {
            $tokens.Add(@{ K = 'op'; V = [string] $ch }); $i++; continue
        }

        if ($ch -eq '/') {
            $start = ++$i
            while ($i -lt $n -and $text[$i] -notmatch '[\s\(\)<>\[\]\{\}/%]') { $i++ }
            $tokens.Add(@{ K = 'name'; V = $text.Substring($start, $i - $start) })
            continue
        }

        if ($ch -match '[\d\+\-\.]') {
            $start = $i
            while ($i -lt $n -and $text[$i] -match '[\d\+\-\.eE]') { $i++ }
            $raw = $text.Substring($start, $i - $start)
            $value = 0.0
            if ([double]::TryParse($raw, [Globalization.NumberStyles]::Float,
                    [Globalization.CultureInfo]::InvariantCulture, [ref] $value)) {
                $tokens.Add(@{ K = 'num'; V = $value })
            }
            continue
        }

        $start = $i
        while ($i -lt $n -and $text[$i] -notmatch '[\s\(\)<>\[\]\{\}/%]') { $i++ }
        if ($i -eq $start) { $i++; continue }
        $tokens.Add(@{ K = 'op'; V = $text.Substring($start, $i - $start) })
    }

    return $tokens
}

function Join-Matrix([double[]] $m, [double[]] $current) {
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
    return @((($m[0] * $x) + ($m[2] * $y) + $m[4]), (($m[1] * $x) + ($m[3] * $y) + $m[5]))
}

# The factor a CTM applies to a line width. PDF states `w` in user space, so a scaled CTM scales the
# stroke — which is exactly OPEN-4's and OPEN-20's question and the reason this is computed rather
# than assumed to be 1.
function Get-CtmScale([double[]] $m) {
    return [Math]::Sqrt([Math]::Abs(($m[0] * $m[3]) - ($m[1] * $m[2])))
}

function Format-Colour([string] $space, [object[]] $values) {
    switch ($space) {
        'rgb' { return ('#{0:X2}{1:X2}{2:X2}' -f [int][Math]::Round(255 * $values[0]),
                [int][Math]::Round(255 * $values[1]), [int][Math]::Round(255 * $values[2])) }
        'gray' {
            $g = [int][Math]::Round(255 * $values[0])
            return ('#{0:X2}{0:X2}{0:X2}' -f $g)
        }
        'cmyk' { return ('cmyk({0:0.###},{1:0.###},{2:0.###},{3:0.###})' -f $values[0], $values[1], $values[2], $values[3]) }
        default { return "$space(" + (($values | ForEach-Object { '{0:0.###}' -f $_ }) -join ',') + ')' }
    }
}

# Every painted path, placed image and shown text on one page, in points, y downward from the page
# top (FS-00 section 6).
function Read-Page([string] $stream, [double] $pageHeight) {
    $tokens = Get-PdfTokens $stream
    $ink = [Collections.Generic.List[object]]::new()

    # `Clip` is load-bearing and was added after a first reading of this driver's own output got
    # OPEN-18 backwards. Excel emits `<rect> re W* n` before every frame it paints, and the
    # rectangle the `re` builds is the frame's FULL box whether or not the clip cuts it — so a
    # reader that watches only painted paths reports a frame as "drawn unclipped past the print
    # area" when the ink stops at the content block's edge. What is painted is the intersection.
    $state = @{
        Ctm = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
        LineWidth = 1.0
        Dash = '(solid)'
        Stroke = '(default)'
        Fill = '(default)'
        ExtGState = ''
        Clip = $null
    }
    $pendingClip = $false
    $stack = [Collections.Generic.Stack[object]]::new()
    $operands = [Collections.Generic.List[object]]::new()
    $arrays = [Collections.Generic.Stack[object]]::new()
    $path = [Collections.Generic.List[object]]::new()
    $current = @(0.0, 0.0)
    $start = @(0.0, 0.0)
    $textMatrix = $null
    $lineMatrix = $null
    $font = ''
    $fontSize = 0.0
    $leading = 0.0
    $pendingText = ''

    function Copy-State($s) {
        return @{
            Ctm = @($s.Ctm); LineWidth = $s.LineWidth; Dash = $s.Dash
            Stroke = $s.Stroke; Fill = $s.Fill; ExtGState = $s.ExtGState; Clip = $s.Clip
        }
    }

    # The intersection of the running clip with one more rectangle, both in page points.
    function Join-Clip($clip, $box) {
        if ($null -eq $box) { return $clip }
        if ($null -eq $clip) { return $box }
        $x = [Math]::Max($clip.X, $box.X)
        $y = [Math]::Max($clip.Y, $box.Y)
        $right = [Math]::Min($clip.X + $clip.W, $box.X + $box.W)
        $bottom = [Math]::Min($clip.Y + $clip.H, $box.Y + $box.H)
        return @{ X = $x; Y = $y; W = [Math]::Max(0.0, $right - $x); H = [Math]::Max(0.0, $bottom - $y) }
    }

    function Format-Clip($clip, $box) {
        if ($null -eq $clip) { return '(none)' }
        $cut = ''
        if ($null -ne $box) {
            $tolerance = 0.01
            if ($box.X -lt $clip.X - $tolerance -or $box.Y -lt $clip.Y - $tolerance -or
                ($box.X + $box.W) -gt ($clip.X + $clip.W + $tolerance) -or
                ($box.Y + $box.H) -gt ($clip.Y + $clip.H + $tolerance)) { $cut = ' CUT' }
        }
        return ('{0:0.##} {1:0.##} {2:0.##} {3:0.##}{4}' -f $clip.X, $clip.Y, $clip.W, $clip.H, $cut)
    }

    # The y flip is parenthesised, and that is not style. PowerShell binds `,` TIGHTER than `-`, so
    # `@($a, $b - $c)` parses as `@(($a, $b) - $c)` — a two-element array minus a scalar, which dies
    # with "[System.Object[]] does not contain a method named 'op_Subtraction'" one frame away from
    # the cause. Same trap `fs04-open-1-8.ps1`'s Join-Matrix carries the same warning for.
    function Add-Segment([double] $x, [double] $y) {
        $mapped = Convert-Point $state.Ctm $x $y
        $path.Add(@($mapped[0], ($pageHeight - $mapped[1])))
    }

    function Get-Box($points) {
        if ($points.Count -eq 0) { return $null }
        $xs = $points | ForEach-Object { $_[0] }
        $ys = $points | ForEach-Object { $_[1] }
        $minX = ($xs | Measure-Object -Minimum).Minimum
        $maxX = ($xs | Measure-Object -Maximum).Maximum
        $minY = ($ys | Measure-Object -Minimum).Minimum
        $maxY = ($ys | Measure-Object -Maximum).Maximum
        return @{ X = $minX; Y = $minY; W = $maxX - $minX; H = $maxY - $minY }
    }

    function Num([int] $fromEnd) {
        $index = $operands.Count - $fromEnd
        if ($index -lt 0) { return 0.0 }
        $token = $operands[$index]
        if ($token -is [hashtable] -and $token.K -eq 'num') { return [double] $token.V }
        return 0.0
    }

    foreach ($token in $tokens) {
        if ($token.K -ne 'op') { $operands.Add($token); continue }

        $op = [string] $token.V

        if ($op -eq '[') { $arrays.Push($operands.Count); $operands.Add($token); continue }
        if ($op -eq ']') {
            if ($arrays.Count -gt 0) {
                $at = $arrays.Pop()
                $items = @()
                for ($k = $at + 1; $k -lt $operands.Count; $k++) { $items += $operands[$k] }
                while ($operands.Count -gt $at) { $operands.RemoveAt($operands.Count - 1) }
                $operands.Add(@{ K = 'arr'; V = $items })
            }
            continue
        }
        if ($arrays.Count -gt 0) { $operands.Add($token); continue }

        # `-CaseSensitive` on the switch, and `-cin` inside every script-block clause. PDF operators
        # come in pairs distinguished ONLY by case, and BOTH halves of that have to be case-aware:
        # the switch keeps `rg` from being matched by `RG`, and `-cin` keeps the line-width operator
        # `w` out of the clipping clause `{ $_ -in @('W', 'W*') }`. PowerShell's `-in` is
        # case-INsensitive, so with `-in` there every stroke width in the file armed a clip, and the
        # next painted path's own box then became a clip nothing in the stream had set — measured on
        # this driver's own `line-defaults` output, whose content stream carries no `W` at all and
        # was nonetheless reported as clipped.
        switch -CaseSensitive ($op) {
            'q' { $stack.Push((Copy-State $state)) }
            'Q' {
                if ($stack.Count -gt 0) {
                    $saved = $stack.Pop()
                    foreach ($key in @($saved.Keys)) { $state[$key] = $saved[$key] }
                }
            }
            'cm' {
                $m = @((Num 6), (Num 5), (Num 4), (Num 3), (Num 2), (Num 1))
                $state.Ctm = Join-Matrix $m $state.Ctm
            }
            'w' { $state.LineWidth = Num 1 }
            'gs' { if ($operands.Count -gt 0) { $state.ExtGState = [string] $operands[$operands.Count - 1].V } }
            'd' {
                $phase = Num 1
                $array = $null
                if ($operands.Count -ge 2) { $array = $operands[$operands.Count - 2] }
                if ($array -is [hashtable] -and $array.K -eq 'arr') {
                    $items = @($array.V | ForEach-Object { '{0:0.####}' -f [double] $_.V })
                    $state.Dash = if ($items.Count -eq 0) { '(solid)' }
                    else { '[' + ($items -join ' ') + "] $('{0:0.####}' -f $phase)" }
                }
            }
            'rg' { $state.Fill = Format-Colour 'rgb' @((Num 3), (Num 2), (Num 1)) }
            'RG' { $state.Stroke = Format-Colour 'rgb' @((Num 3), (Num 2), (Num 1)) }
            'g' { $state.Fill = Format-Colour 'gray' @((Num 1)) }
            'G' { $state.Stroke = Format-Colour 'gray' @((Num 1)) }
            'k' { $state.Fill = Format-Colour 'cmyk' @((Num 4), (Num 3), (Num 2), (Num 1)) }
            'K' { $state.Stroke = Format-Colour 'cmyk' @((Num 4), (Num 3), (Num 2), (Num 1)) }
            'sc' { $state.Fill = Format-Colour 'sc' @((Num 3), (Num 2), (Num 1)) }
            'SC' { $state.Stroke = Format-Colour 'sc' @((Num 3), (Num 2), (Num 1)) }
            'scn' {
                $last = if ($operands.Count -gt 0) { $operands[$operands.Count - 1] } else { $null }
                if ($last -and $last.K -eq 'name') { $state.Fill = "pattern(/$($last.V))" }
                else { $state.Fill = Format-Colour 'scn' @((Num 3), (Num 2), (Num 1)) }
            }
            'SCN' {
                $last = if ($operands.Count -gt 0) { $operands[$operands.Count - 1] } else { $null }
                if ($last -and $last.K -eq 'name') { $state.Stroke = "pattern(/$($last.V))" }
                else { $state.Stroke = Format-Colour 'scn' @((Num 3), (Num 2), (Num 1)) }
            }
            'm' { $current = @((Num 2), (Num 1)); $start = $current; Add-Segment $current[0] $current[1] }
            'l' { $current = @((Num 2), (Num 1)); Add-Segment $current[0] $current[1] }
            'c' {
                Add-Segment (Num 6) (Num 5); Add-Segment (Num 4) (Num 3)
                $current = @((Num 2), (Num 1)); Add-Segment $current[0] $current[1]
            }
            'v' { Add-Segment (Num 4) (Num 3); $current = @((Num 2), (Num 1)); Add-Segment $current[0] $current[1] }
            'y' { Add-Segment (Num 4) (Num 3); $current = @((Num 2), (Num 1)); Add-Segment $current[0] $current[1] }
            'h' { Add-Segment $start[0] $start[1] }
            're' {
                $x = Num 4; $y = Num 3; $w = Num 2; $h = Num 1
                Add-Segment $x $y; Add-Segment ($x + $w) $y
                Add-Segment ($x + $w) ($y + $h); Add-Segment $x ($y + $h)
                $start = @($x, $y); $current = $start
            }
            'BT' { $textMatrix = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0); $lineMatrix = @($textMatrix) }
            'ET' { $textMatrix = $null; $lineMatrix = $null }
            'Tf' {
                $fontSize = Num 1
                if ($operands.Count -ge 2 -and $operands[$operands.Count - 2].K -eq 'name') {
                    $font = [string] $operands[$operands.Count - 2].V
                }
            }
            'TL' { $leading = Num 1 }
            'Tm' {
                $textMatrix = @((Num 6), (Num 5), (Num 4), (Num 3), (Num 2), (Num 1))
                $lineMatrix = @($textMatrix)
            }
            'Td' {
                if ($lineMatrix) {
                    $lineMatrix = Join-Matrix @(1.0, 0.0, 0.0, 1.0, (Num 2), (Num 1)) $lineMatrix
                    $textMatrix = @($lineMatrix)
                }
            }
            'TD' {
                $leading = -(Num 1)
                if ($lineMatrix) {
                    $lineMatrix = Join-Matrix @(1.0, 0.0, 0.0, 1.0, (Num 2), (Num 1)) $lineMatrix
                    $textMatrix = @($lineMatrix)
                }
            }
            'T*' {
                if ($lineMatrix) {
                    $lineMatrix = Join-Matrix @(1.0, 0.0, 0.0, 1.0, 0.0, -$leading) $lineMatrix
                    $textMatrix = @($lineMatrix)
                }
            }
            { $_ -cin @('Tj', 'TJ', "'", '"') } {
                $shown = ''
                foreach ($operand in $operands) {
                    if ($operand.K -eq 'str') { $shown += $operand.V }
                    elseif ($operand.K -eq 'arr') {
                        foreach ($item in $operand.V) { if ($item.K -eq 'str') { $shown += $item.V } }
                    }
                }
                if ($textMatrix) {
                    $full = Join-Matrix $textMatrix $state.Ctm
                    $origin = Convert-Point $full 0 0
                    $ink.Add([pscustomobject] @{
                            Kind = 'text'; Colour = $state.Fill; Font = $font
                            Size = $fontSize * (Get-CtmScale $full)
                            X = $origin[0]; Y = $pageHeight - $origin[1]
                            Matrix = ('{0:0.###} {1:0.###} {2:0.###} {3:0.###}' -f $full[0], $full[1], $full[2], $full[3])
                            W = 0.0; H = 0.0; Width = 0.0; Dash = ''
                            Clip = (Format-Clip $state.Clip $null); Text = $shown
                        })
                }
            }
            'Do' {
                $a = Convert-Point $state.Ctm 0 0
                $b = Convert-Point $state.Ctm 1 1
                $name = if ($operands.Count -gt 0) { [string] $operands[$operands.Count - 1].V } else { '?' }
                $ink.Add([pscustomobject] @{
                        Kind = 'xobject'; Colour = $state.Fill; Font = ''; Size = 0.0
                        X = [Math]::Min($a[0], $b[0]); Y = $pageHeight - [Math]::Max($a[1], $b[1])
                        W = [Math]::Abs($b[0] - $a[0]); H = [Math]::Abs($b[1] - $a[1])
                        Width = 0.0; Dash = ''; Matrix = ''
                        Clip = (Format-Clip $state.Clip $null); Text = "/$name"
                    })
            }
            { $_ -cin @('S', 's', 'f', 'F', 'f*', 'B', 'B*', 'b', 'b*', 'n') } {
                $box = Get-Box $path
                if ($box -and $op -ne 'n') {
                    $strokes = $op -cin @('S', 's', 'B', 'B*', 'b', 'b*')
                    $fills = $op -cin @('f', 'F', 'f*', 'B', 'B*', 'b', 'b*')
                    $scale = Get-CtmScale $state.Ctm
                    $vertices = ($path | ForEach-Object { '({0:0.##},{1:0.##})' -f $_[0], $_[1] }) -join ' '
                    $note = if ($ShowPoints) { $vertices } else { "$($path.Count) pts" }
                    if ($fills) {
                        $ink.Add([pscustomobject] @{
                                Kind = "fill($op)"; Colour = $state.Fill; Font = ''; Size = 0.0
                                X = $box.X; Y = $box.Y; W = $box.W; H = $box.H
                                Width = 0.0; Dash = ''; Matrix = ''
                                Clip = (Format-Clip $state.Clip $box); Text = $note
                            })
                    }
                    if ($strokes) {
                        $ink.Add([pscustomobject] @{
                                Kind = "stroke($op)"; Colour = $state.Stroke; Font = ''; Size = 0.0
                                X = $box.X; Y = $box.Y; W = $box.W; H = $box.H
                                Width = $state.LineWidth * $scale; Dash = $state.Dash; Matrix = ''
                                Clip = (Format-Clip $state.Clip $box); Text = $note
                            })
                    }
                }

                # PDF applies a pending `W` at the END of the path-painting operation, never before
                # it, so the clip is joined here rather than where `W` was seen.
                if ($pendingClip) { $state.Clip = Join-Clip $state.Clip $box; $pendingClip = $false }
                $path.Clear()
            }
            { $_ -cin @('W', 'W*') } { $pendingClip = $true }
            default { }
        }

        $operands.Clear()
    }

    return $ink
}

# Inflates every FlateDecode stream that looks like a page content stream, in file order.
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

        # A page content stream both builds a path and paints it. Excel writes CRLF inside its
        # streams, so a painting operator's line end needs the CR allowed for.
        if ($text -match '(?m)(^|\s)(re|m)(\s|$)' -and $text -match '(?m)(^|\s)(f\*?|S)\s*$') {
            $streams.Add($text)
        }
    }

    return $streams
}

function Get-PageHeight([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $box = [regex]::Match($latin, '/MediaBox\s*\[\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s*\]')
    if (-not $box.Success) { return 792.0 }
    return [double] $box.Groups[4].Value - [double] $box.Groups[2].Value
}

# Every ExtGState the file defines, with the members that can carry a width or a dash. Printed
# because an `/GSn gs` in a content stream can set either, and a reader that only watched `w` and
# `d` would report a default it never saw set.
function Get-ExtGStates([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $found = [Collections.Generic.List[string]]::new()
    foreach ($match in [regex]::Matches($latin, '(?s)(\d+) 0 obj\s*<<(.{0,600}?)>>\s*endobj')) {
        $body = $match.Groups[2].Value
        # `/Type/ExtGState`, not `/ExtGState`: the latter also matches a page's own Resources entry,
        # and a non-greedy body that contains `stream` has run past its object's end into the next
        # one's dictionary — the same over-run `fs04-open-1-8.ps1` guards its image scan against.
        if ($body -notmatch '/Type\s*/ExtGState') { continue }
        if ($body -match 'stream') { continue }
        $found.Add(('obj {0}  {1}' -f $match.Groups[1].Value, ($body -replace '\s+', ' ').Trim()))
    }
    return $found
}

# Every image XObject's pixel dimensions and colour space. An Excel pattern fill or a rasterised
# effect reaches the page as one of these, so its DRAWN box comes from the CTM and its own sample
# grid comes from here.
function Get-ImageObjects([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $found = [Collections.Generic.List[string]]::new()
    foreach ($match in [regex]::Matches($latin, '(?s)(\d+) 0 obj(.{0,600}?)stream')) {
        $body = $match.Groups[2].Value
        if ($body -notmatch '/Subtype\s*/Image') { continue }
        if ($body -match 'endobj') { continue }
        $found.Add(('obj {0}  {1}' -f $match.Groups[1].Value, ($body -replace '\s+', ' ').Trim()))
    }
    return $found
}


# ------------------------------------------------------------------------------------------------
# The pattern-tile decoder — OPEN-8's read-out.
#
# Excel does not flatten an `a:pattFill` to a colour and does not rasterise the SHAPE: it emits one
# PDF tiling pattern per preset whose cell paints a 16x16 DeviceRGB image, and the shape's fill is
# `/Pn scn`. So the coverage is not estimated off a raster of the page at some dpi — the tile Excel
# itself generated is in the file, at its own resolution, and this function counts it.
#
# Coverage is defined as the mean foreground fraction over the tile: for a black-on-white tile,
# `mean((255 - grey) / 255)` per sample. On a hard-edged tile that is exactly the black-pixel
# fraction, and `patterns`' two controls (solid black, solid white) are what say so — they must come
# out 1.0 and 0.0 or the decoder is reporting its own arithmetic.
# ------------------------------------------------------------------------------------------------

# Every object in the file as (number, dictionary-text, raw stream bytes or $null).
function Get-PdfObjects([string] $pdf) {
    $bytes = [IO.File]::ReadAllBytes($pdf)
    $latin = [Text.Encoding]::Latin1.GetString($bytes)
    $objects = @{}

    foreach ($match in [regex]::Matches($latin, '(?s)(\d+)\s+0\s+obj\b')) {
        $number = [int] $match.Groups[1].Value
        $from = $match.Index + $match.Length
        $endObj = $latin.IndexOf('endobj', $from)
        if ($endObj -lt 0) { continue }

        $streamAt = $latin.IndexOf('stream', $from)
        $dictionaryEnd = if ($streamAt -ge 0 -and $streamAt -lt $endObj) { $streamAt } else { $endObj }
        $dictionary = $latin.Substring($from, $dictionaryEnd - $from)

        $data = $null
        if ($streamAt -ge 0 -and $streamAt -lt $endObj) {
            $lead = [regex]::Match($latin.Substring($streamAt), '^stream\r?\n')
            if ($lead.Success) {
                $start = $streamAt + $lead.Length
                $end = $latin.IndexOf('endstream', $start)
                if ($end -gt $start) {
                    $data = New-Object byte[] ($end - $start)
                    [Array]::Copy($bytes, $start, $data, 0, $data.Length)
                }
            }
        }

        $objects[$number] = @{ Number = $number; Dictionary = $dictionary; Data = $data }
    }

    return $objects
}

function Expand-Flate([byte[]] $data) {
    if ($null -eq $data -or $data.Length -lt 3) { return $null }
    try {
        $source = New-Object IO.MemoryStream(, $data)
        $source.Position = 2                     # skip the 2-byte zlib header
        $inflate = New-Object IO.Compression.DeflateStream($source, [IO.Compression.CompressionMode]::Decompress)
        $sink = New-Object IO.MemoryStream
        $inflate.CopyTo($sink); $inflate.Dispose()
        return $sink.ToArray()
    }
    catch { return $null }
}

# One tiling pattern's tile, decoded. Returns $null for a pattern whose cell is not a single image,
# which is a reading in itself and is reported rather than skipped.
function Read-PatternTile($objects, [int] $number) {
    $pattern = $objects[$number]
    if ($null -eq $pattern) { return $null }
    if ($pattern.Dictionary -notmatch '/PatternType\s*1') { return $null }

    $xstep = [regex]::Match($pattern.Dictionary, '/XStep\s+(-?[\d.]+)')
    $ystep = [regex]::Match($pattern.Dictionary, '/YStep\s+(-?[\d.]+)')

    # The cell's own content stream names the image; the pattern's Resources say which object it is.
    $cell = Expand-Flate $pattern.Data
    $cellText = if ($cell) { [Text.Encoding]::Latin1.GetString($cell) } else { '' }
    $xobjectName = [regex]::Match($cellText, '/([A-Za-z0-9]+)\s+Do')
    if (-not $xobjectName.Success) { return @{ Kind = 'no image in cell'; Cell = $cellText.Trim() } }

    $reference = [regex]::Match(
        $pattern.Dictionary, "/XObject\s*<<[^>]*?/$($xobjectName.Groups[1].Value)\s+(\d+)\s+0\s+R")
    if (-not $reference.Success) { return @{ Kind = 'image not resolvable'; Cell = $cellText.Trim() } }

    $image = $objects[[int] $reference.Groups[1].Value]
    if ($null -eq $image) { return @{ Kind = 'image object missing'; Cell = $cellText.Trim() } }

    $width = [int] [regex]::Match($image.Dictionary, '/Width\s+(\d+)').Groups[1].Value
    $imageHeight = [int] [regex]::Match($image.Dictionary, '/Height\s+(\d+)').Groups[1].Value
    $bits = [int] [regex]::Match($image.Dictionary, '/BitsPerComponent\s+(\d+)').Groups[1].Value
    $space = [regex]::Match($image.Dictionary, '/ColorSpace\s*/(\w+)').Groups[1].Value

    $samples = Expand-Flate $image.Data
    if ($null -eq $samples) { return @{ Kind = 'image not FlateDecode'; Width = $width; Height = $imageHeight } }

    $components = switch ($space) { 'DeviceRGB' { 3 } 'DeviceGray' { 1 } 'DeviceCMYK' { 4 } default { 0 } }
    if ($components -eq 0 -or $bits -ne 8) {
        return @{ Kind = "unhandled $space/$bits"; Width = $width; Height = $imageHeight }
    }

    $expected = $width * $imageHeight * $components
    if ($samples.Length -lt $expected) {
        return @{ Kind = "short by $($expected - $samples.Length) bytes"; Width = $width; Height = $imageHeight }
    }

    $total = 0.0
    $black = 0
    $white = 0
    $other = 0
    for ($i = 0; $i -lt $width * $imageHeight; $i++) {
        $at = $i * $components
        $grey = switch ($components) {
            1 { [double] $samples[$at] }
            3 { (0.2126 * $samples[$at]) + (0.7152 * $samples[$at + 1]) + (0.0722 * $samples[$at + 2]) }
            4 { 255.0 * (1.0 - [Math]::Min(1.0, ($samples[$at + 3] / 255.0))) }
        }
        $total += (255.0 - $grey) / 255.0
        if ($grey -le 8) { $black++ } elseif ($grey -ge 247) { $white++ } else { $other++ }
    }

    # The tile as art, one row per line. This is not decoration: the join from a `/Pn` to the
    # `ST_PresetPatternVal` that produced it is the order the shapes were authored in, and an
    # ordering claim is exactly the kind a coverage number cannot check. `horz` has to come out as
    # horizontal lines and `vert` as vertical ones, or the whole table is off by something.
    $art = [Collections.Generic.List[string]]::new()
    for ($row = 0; $row -lt $imageHeight; $row++) {
        $line = [Text.StringBuilder]::new()
        for ($column = 0; $column -lt $width; $column++) {
            $at = (($row * $width) + $column) * $components
            $grey = switch ($components) {
                1 { [double] $samples[$at] }
                3 { (0.2126 * $samples[$at]) + (0.7152 * $samples[$at + 1]) + (0.0722 * $samples[$at + 2]) }
                4 { 255.0 * (1.0 - [Math]::Min(1.0, ($samples[$at + 3] / 255.0))) }
            }
            [void] $line.Append($(if ($grey -le 8) { '#' } elseif ($grey -ge 247) { '.' } else { '+' }))
        }
        $art.Add($line.ToString())
    }

    return @{
        Kind = 'tile'
        Width = $width; Height = $imageHeight; Space = $space; Bits = $bits
        XStep = $(if ($xstep.Success) { [double] $xstep.Groups[1].Value } else { 0.0 })
        YStep = $(if ($ystep.Success) { [double] $ystep.Groups[1].Value } else { 0.0 })
        Coverage = $total / ($width * $imageHeight)
        Black = $black; White = $white; Other = $other; Art = $art
    }
}

# Every `/Pn` the page's Resources name, with the tile behind it, in the order the content stream
# first uses them — which is the order the shapes were authored in.
function Show-PatternTiles([string] $pdf, [string[]] $useOrder) {
    $objects = Get-PdfObjects $pdf
    $names = @{}
    foreach ($entry in $objects.Values) {
        if ($entry.Dictionary -notmatch '/Pattern\s*<<') { continue }
        foreach ($pair in [regex]::Matches($entry.Dictionary, '/(P\d+)\s+(\d+)\s+0\s+R')) {
            $names[$pair.Groups[1].Value] = [int] $pair.Groups[2].Value
        }
    }
    if ($names.Count -eq 0) { return }

    ''
    '  pattern tiles (Excel own, decoded from the file)'
    '    name    tile     step        coverage   black  white  other'
    foreach ($name in $useOrder) {
        if (-not $names.ContainsKey($name)) { "    {0,-6}  (no /Pattern resource)" -f $name; continue }
        $tile = Read-PatternTile $objects $names[$name]
        if ($null -eq $tile) { "    {0,-6}  (not a tiling pattern)" -f $name; continue }
        if ($tile.Kind -ne 'tile') { "    {0,-6}  {1}" -f $name, $tile.Kind; continue }
        '    {0,-6}  {1,2}x{2,-2}  {3,5:0.##}x{4,-5:0.##}  {5,8:0.0000}  {6,5}  {7,5}  {8,5}' -f `
            $name, $tile.Width, $tile.Height, $tile.XStep, $tile.YStep,
        $tile.Coverage, $tile.Black, $tile.White, $tile.Other
        if ($ShowPoints) { foreach ($line in $tile.Art) { "              $line" } }
    }
}
# ------------------------------------------------------------------------------------------------
# author
# ------------------------------------------------------------------------------------------------

$MsoShapeRectangle = 1
$MsoTextOrientationHorizontal = 1
$MsoAutoSizeShapeToFitText = 1
$MsoTrue = -1

# The `com` route for `com-defaults`: five frames Excel's own writer produces, one per family whose
# DEFAULT this probe is about. Nothing here states a width, a size or an inset — an attribute Excel
# omits is the reading.
function New-ComDefaults([object] $sheet) {
    $rect = $sheet.Shapes.AddShape($MsoShapeRectangle, 20, 20, 120, 60)
    $rect.Name = 'com-rect'
    $rect.TextFrame2.TextRange.Text = 'Hxg'

    $box = $sheet.Shapes.AddTextbox($MsoTextOrientationHorizontal, 20, 100, 160, 50)
    $box.Name = 'com-textbox'
    $box.TextFrame2.TextRange.Text = 'Hxg'

    $line = $sheet.Shapes.AddLine(20, 180, 200, 180)
    $line.Name = 'com-line'

    $arrow = $sheet.Shapes.AddLine(20, 220, 200, 220)
    $arrow.Name = 'com-arrow'
    $arrow.Line.EndArrowheadStyle = 2        # msoArrowheadTriangle
    $arrow.Line.EndArrowheadLength = 2       # msoArrowheadLengthMedium
    $arrow.Line.EndArrowheadWidth = 2        # msoArrowheadWidthMedium

    $dashed = $sheet.Shapes.AddLine(20, 260, 200, 260)
    $dashed.Name = 'com-dashed'
    $dashed.Line.DashStyle = 4               # msoLineDash
}

# The `com` route for `autofit`: Excel sizes the frame to the text, and this driver then makes the
# frame smaller in the package. OPEN-16's question cannot be posed through the object model — a
# `spAutoFit` box Excel itself sized is by construction the size Excel wants.
function New-AutofitInput([object] $sheet) {
    $box = $sheet.Shapes.AddTextbox($MsoTextOrientationHorizontal, 30, 30, 200, 40)
    $box.Name = 'autofit-box'
    $box.TextFrame2.TextRange.Text = ("Line one of the autofit probe`r" * 5).TrimEnd("`r")
    $box.TextFrame2.WordWrap = $MsoTrue
    $box.TextFrame2.AutoSize = $MsoAutoSizeShapeToFitText

    $control = $sheet.Shapes.AddTextbox($MsoTextOrientationHorizontal, 260, 30, 200, 40)
    $control.Name = 'noautofit-box'
    $control.TextFrame2.TextRange.Text = ("Line one of the autofit probe`r" * 5).TrimEnd("`r")
    $control.TextFrame2.WordWrap = $MsoTrue
    $control.TextFrame2.AutoSize = 0         # msoAutoSizeNone
}

# Two digests per input, and the second is the one that means anything across runs.
#
# **A probe input authored through Excel is NOT byte-reproducible**, measured on this run: the same
# `author` twice over gave `dash-presets.xlsx` two different SHA-256s with an identical drawing
# part, because `docProps/core.xml` carries `dcterms:created`/`dcterms:modified` and Excel stamps a
# fresh `a16:creationId` GUID into every frame it writes itself. So the PACKAGE digest identifies
# the bytes one run measured and nothing more, while `xl/drawings/drawing1.xml`'s digest is the
# subject of every reading here and IS stable for the authored route — it is written by
# `Format-Drawing` from a declaration with no clock and no GUID in it.
function Show-InputDigests([string] $path) {
    $package = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $drawing = Get-PackagePart $path 'xl/drawings/drawing1.xml'
    $drawingDigest = if ($null -eq $drawing) { '(no drawing part)' }
    else {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($drawing)
        $sha = [Security.Cryptography.SHA256]::Create()
        try { [Convert]::ToHexString($sha.ComputeHash($bytes)).ToLowerInvariant() } finally { $sha.Dispose() }
    }

    "    package  $package"
    "    drawing  $drawingDigest"
}

function Invoke-Author {
    New-Item -ItemType Directory -Force -Path $InDir | Out-Null

    $excel = $null
    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        ''
        "=== author (Excel file metadata $($build.FileMetadata); Application.Build $($build.ApplicationBuild)) ==="
        "inputs -> $InDir"

        foreach ($probe in (Get-Probes | Where-Object { $_.Name -like $Probe })) {
            $path = Join-Path $InDir "$($probe.Name).xlsx"
            if (Test-Path $path) { Remove-Item -Force $path }

            $workbook = $excel.Workbooks.Add()
            try {
                $sheet = $workbook.Worksheets.Item(1)
                $sheet.Name = 'S'

                if ($probe.ContainsKey('Setup')) { & $probe.Setup $sheet }

                switch ($probe.Route) {
                    'com' {
                        if ($probe.Name -eq 'com-defaults') { New-ComDefaults $sheet }
                        elseif ($probe.Name -eq 'autofit') { New-AutofitInput $sheet }
                        else { throw "No com authoring for $($probe.Name)." }
                    }
                    default {
                        # A placeholder so the package acquires a drawing part, its relationship and
                        # its content-type override from Excel's own writer. Its markup is then
                        # replaced wholesale, so nothing about the placeholder survives.
                        $sheet.Shapes.AddShape($MsoShapeRectangle, 10, 10, 40, 20) | Out-Null
                    }
                }

                $context = @{
                    ColumnWidthEmu = [int][Math]::Round($sheet.Columns.Item(1).Width * $EmuPerPoint)
                    RowHeightEmu = [int][Math]::Round($sheet.Rows.Item(1).RowHeight * $EmuPerPoint)
                }

                $workbook.SaveAs($path, $XlOpenXMLWorkbook)
            }
            finally { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }

            if ($probe.Route -eq 'authored') {
                $shapes = @(& $probe.Shapes $context)
                Set-PackagePart $path 'xl/drawings/drawing1.xml' (Format-Drawing $shapes)
                "{0,-22} {1,3} frames  col {2:0.##} pt  row {3:0.##} pt" -f `
                    $probe.Name, $shapes.Count,
                ($context.ColumnWidthEmu / $EmuPerPoint), ($context.RowHeightEmu / $EmuPerPoint)
            }
            else {
                "{0,-22} {1,3} frames  (Excel's own markup)" -f $probe.Name, '-'
            }

            Show-InputDigests $path

            # OPEN-16's second input: the same package with each frame's stated height halved,
            # which is the edit "OUTSIDE Excel" the row's discovery task names.
            #
            # Halving `a:ext/@cy` alone does NOT pose the question, and this driver's first run
            # proved it: Excel writes a `twoCellAnchor`, and OPEN-1's own answer — measured by the
            # `xfrm-vs-anchor` probe on this same run — is that the ANCHOR places the frame in both
            # origin and extent. The shrunk package exported byte-identically to the unshrunk one.
            # So the anchor is what has to shrink: each `twoCellAnchor` becomes a `oneCellAnchor`
            # whose `xdr:ext` is half as tall, which is the one anchor kind that states a size and
            # nothing else.
            if ($probe.Name -eq 'autofit') {
                $shrunk = Join-Path $InDir 'autofit-shrunk.xlsx'
                if (Test-Path $shrunk) { Remove-Item -Force $shrunk }
                Copy-Item -Path $path -Destination $shrunk -Force
                $drawing = Get-PackagePart $shrunk 'xl/drawings/drawing1.xml'
                $rewritten = [regex]::Replace($drawing,
                    '(?s)<xdr:twoCellAnchor[^>]*>(?<from><xdr:from>.*?</xdr:from>)<xdr:to>.*?</xdr:to>(?<body>.*?)<xdr:clientData/></xdr:twoCellAnchor>',
                    {
                        param($match)
                        $body = $match.Groups['body'].Value
                        $ext = [regex]::Match($body, '<a:ext cx="(\d+)" cy="(\d+)"/>')
                        if (-not $ext.Success) { return $match.Value }
                        $cx = [int] $ext.Groups[1].Value
                        $cy = [int]([int] $ext.Groups[2].Value / 2)
                        $body = $body -replace '<a:ext cx="\d+" cy="\d+"/>', "<a:ext cx=`"$cx`" cy=`"$cy`"/>"
                        '<xdr:oneCellAnchor>{0}<xdr:ext cx="{1}" cy="{2}"/>{3}<xdr:clientData/></xdr:oneCellAnchor>' -f `
                            $match.Groups['from'].Value, $cx, $cy, $body
                    })
                if ($rewritten -eq $drawing) { throw 'autofit: no twoCellAnchor to shrink.' }
                if ($rewritten -match 'twoCellAnchor') { throw 'autofit: a twoCellAnchor survived the rewrite.' }
                Set-PackagePart $shrunk 'xl/drawings/drawing1.xml' $rewritten
                "{0,-22} {1,3} frames  (frame height halved outside Excel)" -f 'autofit-shrunk', '-'
                Show-InputDigests $shrunk
            }
        }
    }
    finally { Stop-Excel $null $excel }
}

# ------------------------------------------------------------------------------------------------
# export
# ------------------------------------------------------------------------------------------------

function Invoke-Export {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    # Last run's artefacts go before this run's are written, so a stale file cannot be mistaken for
    # current evidence — the trap the FS-04 OPEN-9 record's section 3.5 fell into.
    Get-ChildItem $OutDir -File -ErrorAction SilentlyContinue | Remove-Item -Force

    $inputs = @(Get-ChildItem $InDir -Filter '*.xlsx' -File -ErrorAction SilentlyContinue |
            Where-Object { $_.BaseName -like $Probe } | Sort-Object Name)
    if ($inputs.Count -eq 0) { throw "No probe inputs under $InDir. Run -Verb author first." }

    $excel = $null
    try {
        $excel = New-Excel
        $build = Get-ExcelBuild $excel
        ''
        '=== export (FS-13 section 2.2 pinned settings) ==='
        "Excel file metadata : $($build.FileMetadata)"
        "Application.Build   : $($build.ApplicationBuild)"
        "Pinned (live read)  : $(Get-PinnedBuild)"
        'The pin is read out of spec/harness-config.yaml on every run rather than printed from a'
        'constant, because it moves: it was 16.0.20326.20132-CC when this record was taken and'
        'moved to 16.0.20326.20144-CC the same day (RE-1341, rebaseline-log RB-0002).'
        'A reading taken at any build but the pinned one is HRN003 under FS-13 section 2.3. A'
        'reading taken AT the pinned one is still not a rig baseline: this driver is not the'
        'section 2.2 runner, writes no provenance sidecar and takes no rig lock.'
        ''

        foreach ($package in $inputs) {
            $pdf = Join-Path $OutDir "$($package.BaseName).pdf"
            $workbook = $null
            try {
                $workbook = Open-Pinned $excel $package.FullName
                $sheet = $workbook.Worksheets.Item(1)
                $pages = $sheet.PageSetup.Pages.Count
                $workbook.ExportAsFixedFormat(
                    $XlTypePDF, $pdf, $XlQualityStandard, $false, $false,
                    [Type]::Missing, [Type]::Missing, $false)
                "{0,-22} {1,2} shapes  {2} sheet-pages  -> {3} bytes" -f `
                    $package.BaseName, $sheet.Shapes.Count, $pages, (Get-Item $pdf).Length
            }
            catch {
                "{0,-22} EXPORT FAILED: {1}" -f $package.BaseName, ($_.Exception.Message -replace '\s+', ' ')
            }
            finally {
                if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
            }
        }
    }
    finally { Stop-Excel $null $excel }
}

# ------------------------------------------------------------------------------------------------
# read
# ------------------------------------------------------------------------------------------------

function Invoke-Read {
    $pdfs = @(Get-ChildItem $OutDir -Filter '*.pdf' -File -ErrorAction SilentlyContinue |
            Where-Object { $_.BaseName -like $Probe } | Sort-Object Name)
    if ($pdfs.Count -eq 0) { throw "No exports under $OutDir. Run -Verb export first." }

    foreach ($pdf in $pdfs) {
        ''
        "=== $($pdf.BaseName) ==="

        # For a `com`-route probe the markup Excel's own writer produced IS the reading — the
        # default `a:ln`, the default run `@sz`, the `a:bodyPr` it writes without insets — so the
        # drawing part is printed beside the ink rather than left for a reader to unzip.
        $package = Join-Path $InDir "$($pdf.BaseName).xlsx"
        $comRoute = @(Get-Probes | Where-Object { $_.Route -eq 'com' } | ForEach-Object { $_.Name })
        if ((Test-Path $package) -and ($pdf.BaseName -in $comRoute -or $pdf.BaseName -like 'autofit*')) {
            $drawing = Get-PackagePart $package 'xl/drawings/drawing1.xml'
            if ($drawing) {
                ''
                "--- xl/drawings/drawing1.xml as Excel wrote it ($($drawing.Length) chars)"
                ($drawing -replace '><', ">`n<") -split "`n" | ForEach-Object { "    $_" }
            }
        }

        $height = Get-PageHeight $pdf.FullName
        "page height $height pt"

        $page = 0
        $patternOrder = [Collections.Generic.List[string]]::new()
        foreach ($stream in (Get-ContentStreams $pdf.FullName)) {
            $page++
            $dump = Join-Path $OutDir "$($pdf.BaseName)-page$page.txt"
            [IO.File]::WriteAllText($dump, $stream)
            ''
            "--- page $page  ($dump)"
            '  kind           colour      width   dash                         x        y        w        h  clip (x y w h)            text'
            foreach ($item in (Read-Page $stream $height)) {
                $note = if ($item.Kind -eq 'text') {
                    '{0:0.##} pt /{1} [{2}] {3}' -f $item.Size, $item.Font, $item.Matrix, $item.Text
                }
                else { $item.Text }

                '  {0,-13}  {1,-10}  {2,5:0.###}  {3,-24}  {4,7:0.##} {5,7:0.##} {6,7:0.##} {7,7:0.##}  {8,-24}  {9}' -f `
                    $item.Kind, $item.Colour, $item.Width, $item.Dash,
                $item.X, $item.Y, $item.W, $item.H, $item.Clip, $note

                # The order a pattern is FIRST used in is the order the shapes were authored in,
                # which is what joins a `/Pn` to the `ST_PresetPatternVal` this run swept.
                $pattern = [regex]::Match([string] $item.Colour, '^pattern\(/(P\d+)\)$')
                if ($pattern.Success -and -not $patternOrder.Contains($pattern.Groups[1].Value)) {
                    $patternOrder.Add($pattern.Groups[1].Value)
                }
            }
        }

        if ($patternOrder.Count -gt 0) { Show-PatternTiles $pdf.FullName $patternOrder }

        $states = @(Get-ExtGStates $pdf.FullName)
        if ($states.Count -gt 0) {
            ''
            '  ExtGState objects'
            foreach ($state in $states) { "    $state" }
        }

        $images = @(Get-ImageObjects $pdf.FullName)
        if ($images.Count -gt 0) {
            ''
            '  image XObjects'
            foreach ($image in $images) { "    $image" }
        }
    }
}

# ------------------------------------------------------------------------------------------------


# ------------------------------------------------------------------------------------------------
# summary
#
# The three sweeps whose tables are too large to transcribe by hand — OPEN-10's eleven dashes at
# three widths, OPEN-11's six line ends across `@w` x `@len` at two widths, and OPEN-8's fifty-four
# pattern coverages. `read` prints the evidence; this verb joins each reading to the value that
# produced it and emits the table the record carries, so no cell of it is typed twice.
#
# The join is positional — the Nth painted frame is the Nth declared shape — and that is a claim,
# not a convenience. It is checked rather than assumed: every sweep below asserts its own count
# before it prints a row, and `patterns`' art (`-ShowPoints`) is what says `horz` came out
# horizontal.
# ------------------------------------------------------------------------------------------------

function Get-Ink([string] $name) {
    $pdf = Join-Path $OutDir "$name.pdf"
    if (-not (Test-Path $pdf)) { throw "No export for $name. Run -Verb export first." }
    $height = Get-PageHeight $pdf
    $ink = [Collections.Generic.List[object]]::new()
    $page = 0
    foreach ($stream in (Get-ContentStreams $pdf)) {
        $page++
        # Page 1 only. A frame that straddles a page break is painted again on the next page
        # (measured by the `page-edge` probe), and a sweep that counted both would report every
        # straddling row twice.
        if ($page -gt 1) { break }
        foreach ($item in (Read-Page $stream $height)) { $ink.Add($item) }
    }
    return $ink
}

function Show-DashSummary {
    $ink = @(Get-Ink 'dash-presets' | Where-Object { $_.Kind -like 'stroke*' })
    $widths = @(12700, 38100, 76200)
    $expected = $widths.Count * $DashPresets.Count
    if ($ink.Count -ne $expected) { throw "dash-presets: $($ink.Count) strokes on page 1, expected $expected." }

    ''
    '### OPEN-10 — prstDash, measured'
    ''
    '| preset | 1 pt (w=12700) | 3 pt (w=38100) | 6 pt (w=76200) | in multiples of w |'
    '|---|---|---|---|---|'
    for ($r = 0; $r -lt $DashPresets.Count; $r++) {
        $cells = @()
        $ratios = @()
        for ($c = 0; $c -lt $widths.Count; $c++) {
            $item = $ink[($c * $DashPresets.Count) + $r]
            $cells += '`' + $item.Dash + '`'
            $numbers = [regex]::Matches([string] $item.Dash, '[\d.]+')
            if ($numbers.Count -gt 1) {
                $ratios += , @($numbers | Select-Object -SkipLast 1 |
                        ForEach-Object { [double] $_.Value / $item.Width })
            }
        }

        $model = '—'
        if ($ratios.Count -eq $widths.Count) {
            $first = $ratios[0]
            $agree = $true
            foreach ($other in $ratios) {
                if ($other.Count -ne $first.Count) { $agree = $false; break }
                for ($k = 0; $k -lt $first.Count; $k++) {
                    if ([Math]::Abs($other[$k] - $first[$k]) -gt 0.001) { $agree = $false }
                }
            }
            $model = if ($agree) { '`[' + (($first | ForEach-Object { '{0:0.###}w' -f $_ }) -join ' ') + ']`' }
            else { '**width-dependent**' }
        }

        '| `{0}` | {1} | {2} | {3} | {4} |' -f $DashPresets[$r], $cells[0], $cells[1], $cells[2], $model
    }
}

function Show-LineEndSummary {
    ''
    '### OPEN-11 — ST_LineEndType extents, measured'
    ''
    'Head length is the x-extent of the head sub-path, head width its y-extent, and overhang the'
    'distance the head reaches past the shaft rectangle Excel shortened the line to. Every value is'
    'in points; the shaft is the first five vertices of the painted polygon and the head the rest.'
    ''
    '| type | @w | @len | 0.5 pt | 1 pt | 3 pt | 6 pt |'
    '|---|---|---|---|---|---|---|'

    $sweeps = @{}
    $arms = @('line-ends-half-pt', 'line-ends-1pt', 'line-ends-3pt', 'line-ends-6pt')
    foreach ($name in $arms) {
        $sweeps[$name] = @(Get-Ink $name | Where-Object { $_.Kind -like 'fill*' -or $_.Kind -like 'stroke*' })
        $expected = $LineEndTypes.Count * $LineEndSizes.Count * $LineEndSizes.Count
        if ($sweeps[$name].Count -ne $expected) {
            throw "$name`: $($sweeps[$name].Count) painted frames on page 1, expected $expected."
        }
    }

    $index = 0
    foreach ($type in $LineEndTypes) {
        foreach ($w in $LineEndSizes) {
            foreach ($len in $LineEndSizes) {
                $cells = @()
                foreach ($name in $arms) { $cells += Measure-LineEnd $sweeps[$name][$index] }
                '| `{0}` | `{1}` | `{2}` | {3} | {4} | {5} | {6} |' -f `
                    $type, $w, $len, $cells[0], $cells[1], $cells[2], $cells[3]
                $index++
            }
        }
    }
}

# One swept frame's head extents, read off the vertices the painted polygon carries.
function Measure-LineEnd([object] $item) {
    if ($item.Kind -like 'stroke*') { return 'no head (stroked line)' }

    # A vertex is an object with two named members rather than a two-element array, and that is not
    # taste: `@(… | ForEach-Object { @($x, $y) })` FLATTENS the pairs into one list of doubles, and
    # the indexing two lines down then dies with "Unable to index into an object of type
    # System.Double" — the same array-flattening trap the CTM stack in Read-Page is parenthesised
    # against.
    $points = @([regex]::Matches([string] $item.Text, '\(([-\d.]+),([-\d.]+)\)') |
            ForEach-Object {
                [pscustomobject] @{ X = [double] $_.Groups[1].Value; Y = [double] $_.Groups[2].Value }
            })
    if ($points.Count -le 5) { return "degenerate ($($points.Count) pts)" }

    $shaft = $points[0..4]
    $head = $points[5..($points.Count - 1)]
    $headX = @($head | ForEach-Object { $_.X })
    $headY = @($head | ForEach-Object { $_.Y })
    $shaftRight = ($shaft | ForEach-Object { $_.X } | Measure-Object -Maximum).Maximum

    $length = ($headX | Measure-Object -Maximum).Maximum - ($headX | Measure-Object -Minimum).Minimum
    $width = ($headY | Measure-Object -Maximum).Maximum - ($headY | Measure-Object -Minimum).Minimum
    $over = ($headX | Measure-Object -Maximum).Maximum - $shaftRight

    return '{0:0.##} x {1:0.##} ({2:0.##})' -f $length, $width, $over
}

function Show-PatternSummary {
    $ink = @(Get-Ink 'patterns' | Where-Object { $_.Kind -like 'fill*' })
    # Fifty-four presets plus the two controls, which are solid fills rather than patterns.
    $patterned = @($ink | Where-Object { [string] $_.Colour -like 'pattern(/*' })
    if ($patterned.Count -ne $PatternPresets.Count) {
        throw "patterns: $($patterned.Count) pattern fills on page 1, expected $($PatternPresets.Count)."
    }

    $objects = Get-PdfObjects (Join-Path $OutDir 'patterns.pdf')
    $names = @{}
    foreach ($entry in $objects.Values) {
        if ($entry.Dictionary -notmatch '/Pattern\s*<<') { continue }
        foreach ($pair in [regex]::Matches($entry.Dictionary, '/(P\d+)\s+(\d+)\s+0\s+R')) {
            $names[$pair.Groups[1].Value] = [int] $pair.Groups[2].Value
        }
    }

    ''
    '### OPEN-8 — ST_PresetPatternVal coverage, measured'
    ''
    'Coverage is the mean foreground fraction of the 16x16 tile Excel itself emitted, black on'
    'white. `/64` restates it over the 8x8 logical cell the tile is a 2x doubling of.'
    ''
    '| preset | coverage | /64 | black | white | soft |'
    '|---|---|---|---|---|---|'
    for ($i = 0; $i -lt $PatternPresets.Count; $i++) {
        $name = [regex]::Match([string] $patterned[$i].Colour, 'pattern\(/(P\d+)\)').Groups[1].Value
        $tile = Read-PatternTile $objects $names[$name]
        if ($null -eq $tile -or $tile.Kind -ne 'tile') {
            '| `{0}` | (not decodable) | | | | |' -f $PatternPresets[$i]
            continue
        }
        '| `{0}` | {1:0.0000} | {2:0.##}/64 | {3} | {4} | {5} |' -f `
            $PatternPresets[$i], $tile.Coverage, (64 * $tile.Coverage),
        $tile.Black, $tile.White, $tile.Other
    }

    $controls = @($ink | Where-Object { [string] $_.Colour -in @('#000000', '#FFFFFF') })
    ''
    "Controls on the same sheet: $($controls.Count) solid fills, " +
    (($controls | ForEach-Object { $_.Colour }) -join ' and ') +
    ' — coverage 1.0 and 0.0 by construction, and neither reaches the decoder above, which is why' +
    ' the decoder is checked by the tile art rather than by them alone.'
}

function Invoke-Summary {
    # The vertex dump is what Measure-LineEnd reads, so the summary turns it on for itself rather
    # than asking the caller to remember a switch only one verb needs.
    $script:ShowPoints = $true

    Show-DashSummary
    Show-LineEndSummary
    Show-PatternSummary
}

# ------------------------------------------------------------------------------------------------

switch ($Verb) {
    'author' { Invoke-Author }
    'export' { Invoke-Export }
    'read' { Invoke-Read }
    'summary' { Invoke-Summary }
    'all' { Invoke-Author; Invoke-Export; Invoke-Read; Invoke-Summary }
}
