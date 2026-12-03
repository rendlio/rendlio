#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Counts, over a directory of workbooks, how many anchored pictures carry a transform or a flag
    that FS-03 §14 does not state a rule for.

.DESCRIPTION
    RE-1241's census half. The FS-03 §14 probe measures what Excel's PDF exporter does with a
    rotated, flipped, cropped, tiled, semi-transparent, recoloured, hidden or non-printing picture;
    this script measures how often a real file has one, which is what decides whether the
    implementation follow-up is filed Ready or parked.

    It reads MARKUP ONLY — every counter below is an element or attribute of `xl/drawings/*.xml`,
    read out of the package with `System.IO.Compression` and XPath. Nothing is opened in Excel,
    nothing is rendered, and no workbook is written. That matters for the claim it can support: the
    output is "how many pictures in these files state this attribute", which is a fact about the
    files. It is NOT evidence of what Excel draws — only the rig is (FS-13 §2), and
    `tools/oracle-probe/fs03-pictures.ps1` is where that half lives.

    The counters are per PICTURE (`xdr:pic`), not per file, and a picture can be in several at once
    — a rotated picture with a crop counts in both columns. `-Detail` prints one row per picture
    that carries anything, so a count in the summary can be traced to the file and the shape name
    it came from.

    A picture inside a GROUP (`xdr:grpSp`) is counted: the walk is over every `xdr:pic` in the part
    rather than over the anchors' direct children, because a group's child transform composes with
    the child's own and both reach the page. `xdr:grpSp`'s own `a:xfrm` is counted separately, in
    the `groupRot`/`groupFlip` columns, for the same reason.

.PARAMETER Path
    A directory of workbooks, or a single workbook. Defaults to `corpus` beside this repository.

.PARAMETER Report
    Where to write the machine-readable census. Defaults to
    `artifacts/corpus-mirror/picture-transform-census.json`.

.PARAMETER Detail
    Print one row per picture that carries at least one counted construct.

.EXAMPLE
    pwsh -File tools/corpus-mirror/picture-transform-census.ps1 -Path C:\templates -Detail
#>
[CmdletBinding()]
param(
    [string] $Path,
    [string] $Report,
    [switch] $Detail
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $Path) { $Path = Join-Path $repoRoot 'corpus' }
if (-not $Report) { $Report = Join-Path $repoRoot 'artifacts/corpus-mirror/picture-transform-census.json' }

Add-Type -AssemblyName System.IO.Compression.FileSystem

$Xdr = 'http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing'
$A = 'http://schemas.openxmlformats.org/drawingml/2006/main'

function Get-DrawingParts {
    <#
    .SYNOPSIS
        Every `xl/drawings/drawingN.xml` in one package, as XML documents.
    .DESCRIPTION
        By part-name prefix rather than by relationship, deliberately: this is a census and a
        drawing part nothing references is still a picture somebody authored. The probe half reads
        relationships, because there the question is what Excel PRINTS.
    #>
    param([string] $Workbook)

    $parts = @()
    $zip = $null
    try { $zip = [IO.Compression.ZipFile]::OpenRead($Workbook) }
    catch { return @{ Parts = @(); Error = $_.Exception.Message } }

    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -notlike 'xl/drawings/drawing*.xml') { continue }
            $stream = New-Object IO.StreamReader($entry.Open())
            try { $text = $stream.ReadToEnd() } finally { $stream.Dispose() }
            $doc = New-Object Xml.XmlDocument
            $doc.PreserveWhitespace = $true
            try { $doc.LoadXml($text) } catch { continue }
            $parts += , @{ Name = $entry.FullName; Doc = $doc }
        }
    }
    finally { $zip.Dispose() }

    @{ Parts = $parts; Error = $null }
}

function New-Namespaces {
    param([Xml.XmlDocument] $Doc)
    $ns = New-Object Xml.XmlNamespaceManager($Doc.NameTable)
    $ns.AddNamespace('xdr', $Xdr)
    $ns.AddNamespace('a', $A)

    # -NoEnumerate, because XmlNamespaceManager is IEnumerable and a bare `$ns` would return the
    # prefixes it holds as strings rather than the manager itself.
    Write-Output -NoEnumerate $ns
}

# One counter per construct the probe asks Excel about. The names are the MARKUP's, not a
# paraphrase, so a row here and a row in the probe record name the same thing.
$counterNames = @(
    'pictures', 'rot', 'flipH', 'flipV', 'srcRect', 'tile', 'stretchNonFull',
    'alphaModFix', 'recolour', 'duotone', 'hidden', 'noPrint', 'oneCellAnchor',
    'absoluteAnchor', 'groupedPicture', 'groupRot', 'groupFlip', 'emuNonZeroRotPct')

$totals = [ordered] @{}
foreach ($name in $counterNames) { $totals[$name] = 0 }

$files = @()
if (Test-Path -PathType Leaf $Path) { $files = @(Get-Item -LiteralPath $Path) }
elseif (Test-Path -PathType Container $Path) {
    $files = @(Get-ChildItem -LiteralPath $Path -Recurse -File |
        Where-Object { $_.Extension -in @('.xlsx', '.xlsm', '.xltx', '.xltm') })
}
else { throw "No such path: $Path" }

$perFile = @()
$details = @()
$filesWithPictures = 0
$filesWithTransform = 0
$unreadable = @()

foreach ($file in $files) {
    $read = Get-DrawingParts -Workbook $file.FullName
    if ($read.Error) { $unreadable += , @{ file = $file.Name; error = $read.Error }; continue }

    $counts = [ordered] @{}
    foreach ($name in $counterNames) { $counts[$name] = 0 }

    foreach ($part in $read.Parts) {
        $doc = $part.Doc
        $ns = New-Namespaces -Doc $doc

        foreach ($pic in $doc.SelectNodes('//xdr:pic', $ns)) {
            $counts['pictures']++

            $row = [ordered] @{
                file    = $file.Name
                part    = $part.Name
                name    = ''
                carries = @()
            }

            $cNvPr = $pic.SelectSingleNode('.//xdr:cNvPr', $ns)
            if ($cNvPr) {
                $row['name'] = $cNvPr.GetAttribute('name')
                if ($cNvPr.GetAttribute('hidden') -in @('1', 'true')) {
                    $counts['hidden']++; $row['carries'] += 'hidden'
                }
            }

            # The picture's OWN transform. `spPr/a:xfrm` is where Excel writes rotation and flips
            # for a picture; @rot is in 1/60000 of a degree.
            $xfrm = $pic.SelectSingleNode('./xdr:spPr/a:xfrm', $ns)
            if ($xfrm) {
                $rot = $xfrm.GetAttribute('rot')
                if ($rot -and $rot -ne '0') { $counts['rot']++; $row['carries'] += "rot=$rot" }
                if ($xfrm.GetAttribute('flipH') -in @('1', 'true')) { $counts['flipH']++; $row['carries'] += 'flipH' }
                if ($xfrm.GetAttribute('flipV') -in @('1', 'true')) { $counts['flipV']++; $row['carries'] += 'flipV' }
            }

            $blipFill = $pic.SelectSingleNode('./xdr:blipFill', $ns)
            if ($blipFill) {
                $srcRect = $blipFill.SelectSingleNode('./a:srcRect', $ns)
                if ($srcRect -and $srcRect.Attributes.Count -gt 0) {
                    $counts['srcRect']++
                    $sides = @()
                    foreach ($side in @('l', 't', 'r', 'b')) {
                        $v = $srcRect.GetAttribute($side)
                        if ($v) { $sides += "$side=$v" }
                    }
                    $row['carries'] += "srcRect($($sides -join ','))"
                }
                if ($blipFill.SelectSingleNode('./a:tile', $ns)) { $counts['tile']++; $row['carries'] += 'tile' }

                # `a:stretch` with a `fillRect` that is not the whole blip. An empty `fillRect`, or
                # one whose four sides are absent, IS the whole blip and is the ordinary case.
                $fillRect = $blipFill.SelectSingleNode('./a:stretch/a:fillRect', $ns)
                if ($fillRect -and $fillRect.Attributes.Count -gt 0) {
                    $counts['stretchNonFull']++; $row['carries'] += 'fillRect'
                }

                $blip = $blipFill.SelectSingleNode('./a:blip', $ns)
                if ($blip) {
                    if ($blip.SelectSingleNode('./a:alphaModFix', $ns)) {
                        $counts['alphaModFix']++
                        $amt = $blip.SelectSingleNode('./a:alphaModFix', $ns).GetAttribute('amt')
                        $row['carries'] += "alphaModFix($amt)"
                    }
                    foreach ($effect in @('grayscl', 'biLevel', 'lum', 'clrChange', 'alphaRepl')) {
                        if ($blip.SelectSingleNode("./a:$effect", $ns)) {
                            $counts['recolour']++; $row['carries'] += $effect
                        }
                    }
                    if ($blip.SelectSingleNode('./a:duotone', $ns)) {
                        $counts['duotone']++; $row['carries'] += 'duotone'
                    }
                }
            }

            $anchor = $pic.ParentNode
            while ($anchor -and $anchor.LocalName -notin @('oneCellAnchor', 'twoCellAnchor', 'absoluteAnchor', 'wsDr')) {
                if ($anchor.LocalName -eq 'grpSp') {
                    $counts['groupedPicture']++
                    $row['carries'] += 'in-group'
                    $groupXfrm = $anchor.SelectSingleNode('./xdr:grpSpPr/a:xfrm', $ns)
                    if (-not $groupXfrm) { $groupXfrm = $anchor.SelectSingleNode('./a:xfrm', $ns) }
                    if ($groupXfrm) {
                        $groupRot = $groupXfrm.GetAttribute('rot')
                        if ($groupRot -and $groupRot -ne '0') { $counts['groupRot']++; $row['carries'] += "groupRot=$groupRot" }
                        if ($groupXfrm.GetAttribute('flipH') -in @('1', 'true') -or
                            $groupXfrm.GetAttribute('flipV') -in @('1', 'true')) {
                            $counts['groupFlip']++; $row['carries'] += 'groupFlip'
                        }
                    }
                    break
                }
                $anchor = $anchor.ParentNode
            }

            $holder = $pic.ParentNode
            while ($holder -and $holder.LocalName -notin @('oneCellAnchor', 'twoCellAnchor', 'absoluteAnchor', 'wsDr')) {
                $holder = $holder.ParentNode
            }
            if ($holder) {
                if ($holder.LocalName -eq 'oneCellAnchor') { $counts['oneCellAnchor']++; $row['carries'] += 'oneCellAnchor' }
                if ($holder.LocalName -eq 'absoluteAnchor') { $counts['absoluteAnchor']++; $row['carries'] += 'absoluteAnchor' }
                $clientData = $holder.SelectSingleNode('./xdr:clientData', $ns)
                if ($clientData -and $clientData.GetAttribute('fPrintsWithSheet') -in @('0', 'false')) {
                    $counts['noPrint']++; $row['carries'] += 'fPrintsWithSheet=0'
                }
            }

            if ($row['carries'].Count -gt 0) { $details += , $row }
        }
    }

    if ($counts['pictures'] -gt 0) { $filesWithPictures++ }

    # "Carries a transform" for the summary line is the five constructs the IR cannot express or
    # the engine cannot decide today: rotation, either flip, a crop, a tile, an alpha.
    $transforms = $counts['rot'] + $counts['flipH'] + $counts['flipV'] + $counts['srcRect'] +
    $counts['tile'] + $counts['alphaModFix'] + $counts['recolour']
    if ($transforms -gt 0) { $filesWithTransform++ }

    foreach ($name in $counterNames) { $totals[$name] += $counts[$name] }
    $perFile += , [ordered] @{ file = $file.Name; counts = $counts }
}

$summary = [ordered] @{
    path               = $Path
    workbooks          = $files.Count
    unreadable         = $unreadable
    filesWithPictures  = $filesWithPictures
    filesWithTransform = $filesWithTransform
    totals             = $totals
    perFile            = $perFile
    detail             = $details
}

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Report) | Out-Null
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Report -Encoding utf8

Write-Host "census: $($files.Count) workbook(s) under $Path"
Write-Host "  files with >=1 anchored picture : $filesWithPictures"
Write-Host "  files with >=1 transform/flag   : $filesWithTransform"
foreach ($name in $counterNames) { Write-Host ("  {0,-18} {1}" -f $name, $totals[$name]) }
if ($unreadable.Count -gt 0) { Write-Host "  UNREADABLE: $($unreadable.Count)" }

if ($Detail) {
    Write-Host ''
    foreach ($row in $details) {
        Write-Host ("  {0} :: {1} :: {2}" -f $row.file, $row.name, ($row.carries -join ' '))
    }
}

Write-Host "report: $Report"
