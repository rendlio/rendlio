#Requires -Version 7
<#
.SYNOPSIS
    FS-01 §2.1 oracle probe — what desktop Excel's own PDF exporter does with an SVG picture.

.DESCRIPTION
    Drives licensed desktop Excel over COM and produces the four read-out paths recorded in
    the unpublished oracle-probe record FS-01-svg-pictures:

      census   — reads a directory of .xlsx files WITHOUT opening Excel and reports how Office
                 stores an SVG picture: the `asvg:svgBlip` extension count, the SVG parts, the PNG
                 fallback blips, the element and attribute vocabulary the parts actually use, and
                 the longest `d` attribute in UTF-16 units. The last number is the one that decides
                 whether FS-12 §4's `RENDLIO_MAX_STRING_LENGTH` is reachable by a real icon. Each
                 fallback blip is also measured against its SVG's own viewBox and against the
                 rectangle the picture is anchored in, which is what FS-01 §2.1.1's fallback rule
                 costs when it fires.
      author   — inserts each of §3's SVG constructs into its own worksheet through Excel's own
                 picture pipeline (`Shapes.AddPicture` over an .svg file), so the PNG fallback in
                 the saved package is Excel's rather than ours. That IS the file shape in the wild:
                 the census half of this script measures the same pairing in Microsoft's own
                 templates.
      export   — exports the authored workbook through Excel's PDF exporter under FS-13 §2.2's
                 pinned settings. One construct per worksheet, so one construct per PAGE, which is
                 what makes the read below an attribution rather than a guess.
      read     — enumerates each page of the exported PDF through PdfPig and reports, per page,
                 how many path operations and how many image XObjects it carries, with each
                 image's pixel dimensions and a digest of its bytes. That is the whole question:
                 a page with paths is Excel keeping the SVG as vectors, a page with one image is
                 Excel falling back to a raster, and the dimensions say whether that raster is the
                 package's own PNG blip or something produced at export time.

    Output goes to `oracle-output/FS-01-svg-pictures/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the write-up; this script
    exists so its numbers can be re-derived instead of trusted.

    `author` does not read a committed fixture — it AUTHORS its input through Excel, because the
    question is what Excel's own writer emits and what its own exporter draws. `census` is the
    opposite and deliberately so: it reads files Microsoft shipped, opens no Excel, and is the only
    verb of the four that says anything about the population rather than about a constructed case.

.NOTES
    Deviates from FS-13 §2 exactly as `fs04-sparklines.ps1` does: `docs/ops/oracle-rig.md` records
    the rig as REGISTERED and NOT QUALIFIED, so this runs on the dev workstation and records the
    Excel build it saw instead of pinning a channel. The §2.2 pinned settings ARE applied, verbatim,
    below. Nothing here edits `oracle-rig.md` §1 or the `spec/harness-config.yaml` pins.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the write-up were produced
    by this script rather than by a C# port of it.

    `read` resolves PdfPig out of the NuGet global-packages folder at the version
    `Directory.Packages.props` pins. FS-12 §15.6 fences the reader to the `tests/Rendlio.Harness*`
    family's dependency graph; this script is in neither the solution nor that graph and adds no
    reference — it loads an already-restored assembly from disk, the same way a one-off measurement
    would, and nothing it touches ships.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs01-svg-pictures.ps1 -Verb census
#>
[CmdletBinding()]
param(
    [ValidateSet('census', 'author', 'export', 'read', 'all')]
    [string] $Verb = 'all',

    # The census population. Defaults to the staged Microsoft-template set the record measures;
    # RE-1156 is the row that gives that set a durable home, and until it lands this path is the
    # only thing naming it. `$env:LOCALAPPDATA\Temp` rather than `[IO.Path]::GetTempPath()`, which
    # a host that redirects `TEMP` per process answers with a directory the staging is not in.
    [string] $CorpusRoot = (Join-Path $env:LOCALAPPDATA 'Temp/rtb06real/in')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-01-svg-pictures'
$SvgDir = Join-Path $OutDir 'svg'
$Book = Join-Path $OutDir 'svg-constructs.xlsx'
$Pdf = Join-Path $OutDir 'svg-constructs.pdf'

# --- FS-13 §2.2 pinned settings, and the ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# The `asvg` extension Office writes beside the PNG fallback blip. Both spellings are constants of
# the file format, not of this measurement: the namespace is Microsoft's 2016 SVG extension and the
# GUID is the `a:ext/@uri` that carries it.
$SvgBlipNamespace = 'http://schemas.microsoft.com/office/drawing/2016/SVG/main'
$SvgBlipExtUri = '{96DAC541-7B7A-43D3-8B79-37D633B846F1}'

$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Id)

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

    # Only a process this driver started may be reaped, and only if it is still an EXCEL. Same
    # asymmetry as fs04-sparklines.ps1: leaking one hidden Excel is an annoyance, killing the
    # operator's open spreadsheet is not.
    foreach ($process in @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue)) {
        if ($script:PreexistingExcel -notcontains $process.Id) {
            try { $process | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue } catch { }
            try { $process | Stop-Process -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
}

function Get-Sha256 {
    param([byte[]] $Bytes)

    $sha = [Security.Cryptography.SHA256]::Create()
    try { ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

# FS-01 §2.1.1 grades seven constructs as a deviation from what the file says. Which of them a real
# icon actually contains is the difference between a subset that costs the population nothing and one
# that costs it a whole picture, so each is tallied per appearance with the workbooks it was seen in.
# A `pscustomobject` rather than a hashtable because `@{ Count = 0 }.Count` is the hashtable's own
# key count, not the value stored under it.
function Add-Deviation {
    param([System.Collections.Specialized.OrderedDictionary] $Tally, [string] $Row, [string] $Workbook)

    if (-not $Tally.Contains($Row)) {
        $Tally[$Row] = [pscustomobject]@{
            Hits      = 0
            Workbooks = [Collections.Generic.SortedSet[string]]::new()
        }
    }
    $Tally[$Row].Hits++
    [void]$Tally[$Row].Workbooks.Add($Workbook)
}

function Get-ZipBytes {
    param([object] $Entry)

    $stream = $Entry.Open()
    try {
        $buffer = [IO.MemoryStream]::new()
        $stream.CopyTo($buffer)
        $buffer.ToArray()
    }
    finally { $stream.Dispose() }
}

function Get-ZipText {
    param([object] $Entry)

    [Text.Encoding]::UTF8.GetString((Get-ZipBytes -Entry $Entry)).TrimStart([char]0xFEFF)
}

function Resolve-PartName {
    param([string] $Base, [string] $Target)

    # An OPC relationship target is relative to the part's own directory and routinely climbs out of
    # it (`../media/image1.png`). An absolute or external target is a different question and neither
    # appears in this population, so both are declined rather than guessed at.
    if ($Target -match '^[A-Za-z][A-Za-z0-9+.-]*:' -or $Target.StartsWith('/')) { return $null }

    $segments = [Collections.Generic.List[string]]::new()
    foreach ($segment in ($Base -split '/')) {
        if ($segment) { $segments.Add($segment) }
    }
    foreach ($segment in ($Target -split '/')) {
        if ($segment -eq '' -or $segment -eq '.') { continue }
        if ($segment -eq '..') {
            if ($segments.Count -gt 0) { $segments.RemoveAt($segments.Count - 1) }
            continue
        }
        $segments.Add($segment)
    }
    $segments -join '/'
}

function Get-PngPixelSize {
    param([byte[]] $Bytes)

    # IHDR is the first chunk of every PNG (ISO 15948 §11.2.2) and carries width and height as
    # big-endian 4-byte integers at offsets 16 and 20. Read rather than decoded: this needs the two
    # numbers, not the pixels, and no image library is in this script's reach.
    if ($Bytes.Length -lt 24) { return $null }

    [pscustomobject]@{
        Width  = ([int]$Bytes[16] -shl 24) -bor ([int]$Bytes[17] -shl 16) -bor ([int]$Bytes[18] -shl 8) -bor [int]$Bytes[19]
        Height = ([int]$Bytes[20] -shl 24) -bor ([int]$Bytes[21] -shl 16) -bor ([int]$Bytes[22] -shl 8) -bor [int]$Bytes[23]
    }
}

# What drawing the PNG fallback blip instead of the SVG costs, per picture: how many pixels Office
# rasterised per SVG user unit, and what that comes to in the rectangle the picture is anchored in.
# FS-01 §2.1.1 adopts the blip as the fallback for a construct the IR cannot carry, so the cost is
# normative text and belongs to the population rather than to the constructed cells of §4.
#
# One `<xdr:pic>` at a time, so the blip, the `svgBlip` and the extent are one picture's. Walking
# `<a:blip>` elements instead undercounts — the element's own children close with `/>`, so a
# non-greedy match for its end stops before the extension list that carries the `svgBlip`.
function Measure-FallbackBlips {
    param([object] $Zip, [string] $Workbook)

    foreach ($entry in $Zip.Entries) {
        if ($entry.FullName -notmatch '^xl/drawings/drawing\d+\.xml$') { continue }

        $rels = $Zip.GetEntry(($entry.FullName -replace '^xl/drawings/', 'xl/drawings/_rels/') + '.rels')
        if ($null -eq $rels) { continue }

        $targets = @{}
        foreach ($rel in [Regex]::Matches((Get-ZipText -Entry $rels), 'Id="([^"]+)"[^>]*Target="([^"]+)"')) {
            $targets[$rel.Groups[1].Value] = Resolve-PartName -Base 'xl/drawings' -Target $rel.Groups[2].Value
        }

        $pictures = [Regex]::Matches(
            (Get-ZipText -Entry $entry), '<xdr:pic[ >].*?</xdr:pic>',
            [Text.RegularExpressions.RegexOptions]::Singleline)

        foreach ($picture in $pictures) {
            $raster = [Regex]::Match($picture.Value, '<a:blip[^>]*?r:embed="([^"]+)"')
            $vector = [Regex]::Match($picture.Value, 'svgBlip[^>]*r:embed="([^"]+)"')
            $extent = [Regex]::Match($picture.Value, '<a:ext cx="(\d+)" cy="(\d+)"')
            if (-not ($raster.Success -and $vector.Success -and $extent.Success)) { continue }

            $rasterName = $targets[$raster.Groups[1].Value]
            $vectorName = $targets[$vector.Groups[1].Value]
            if (-not $rasterName -or -not $vectorName) { continue }

            $rasterEntry = $Zip.GetEntry($rasterName)
            $vectorEntry = $Zip.GetEntry($vectorName)
            if ($null -eq $rasterEntry -or $null -eq $vectorEntry) { continue }

            $size = $null
            if ($rasterName.ToLowerInvariant().EndsWith('.png')) {
                $size = Get-PngPixelSize -Bytes (Get-ZipBytes -Entry $rasterEntry)
            }

            $box = [Regex]::Match(
                (Get-ZipText -Entry $vectorEntry),
                'viewBox="\s*(-?[\d.]+)[ ,]+(-?[\d.]+)[ ,]+([\d.]+)[ ,]+([\d.]+)')

            # EMU per point is a constant of the format (914400 per inch, 72 points to the inch).
            $framePtW = [double]$extent.Groups[1].Value / 12700
            $framePtH = [double]$extent.Groups[2].Value / 12700

            [pscustomobject]@{
                Workbook   = $Workbook
                Raster     = $rasterName
                Vector     = $vectorName
                BlipW      = if ($size) { $size.Width } else { 0 }
                BlipH      = if ($size) { $size.Height } else { 0 }
                ViewBoxW   = if ($box.Success) { [double]$box.Groups[3].Value } else { 0 }
                ViewBoxH   = if ($box.Success) { [double]$box.Groups[4].Value } else { 0 }
                FramePtW   = [Math]::Round($framePtW, 2)
                FramePtH   = [Math]::Round($framePtH, 2)
                PxPerUnitX = if ($size -and $box.Success -and [double]$box.Groups[3].Value -gt 0) {
                    [Math]::Round($size.Width / [double]$box.Groups[3].Value, 3)
                }
                else { 0 }
                PxPerUnitY = if ($size -and $box.Success -and [double]$box.Groups[4].Value -gt 0) {
                    [Math]::Round($size.Height / [double]$box.Groups[4].Value, 3)
                }
                else { 0 }
                DpiX       = if ($size -and $framePtW -gt 0) { [Math]::Round($size.Width / ($framePtW / 72), 1) } else { 0 }
                DpiY       = if ($size -and $framePtH -gt 0) { [Math]::Round($size.Height / ($framePtH / 72), 1) } else { 0 }
            }
        }
    }
}

# ---------------------------------------------------------------------------------------------
# census
# ---------------------------------------------------------------------------------------------

function Invoke-Census {
    if (-not (Test-Path -LiteralPath $CorpusRoot)) {
        throw "Census population not found: $CorpusRoot. Pass -CorpusRoot."
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $books = @(Get-ChildItem -LiteralPath $CorpusRoot -Filter *.xls? -File | Sort-Object Name)
    if ($books.Count -eq 0) { throw "No workbooks under $CorpusRoot." }

    $mediaByExtension = [ordered]@{}
    $svgBlipReferences = 0
    $svgParts = [Collections.Generic.List[object]]::new()
    $elements = @{}
    $attributes = @{}
    $styleBlockFiles = 0
    $transformFiles = 0

    # The element and attribute tallies say WHICH constructs a translator must handle; these say
    # how much of each. A `stroke-dasharray` that is the empty string in every one of its fifty-one
    # appearances is not a dash, and a `d` that never uses an arc is a `d` with no F.6.5 in it —
    # both are the difference between a week of work and an afternoon, so both are counted.
    $interesting = @('stroke-dasharray', 'stroke-dashoffset', 'stroke-linecap', 'stroke-linejoin',
        'stroke-miterlimit', 'stroke-width', 'fill-opacity', 'opacity', 'overflow',
        'preserveAspectRatio', 'transform', 'font-family', 'font-size', 'version', 'fill', 'stroke')
    $values = @{}
    foreach ($name in $interesting) { $values[$name] = @{} }
    $commands = @{}
    $classAttributeTokens = @{}
    $styleSelectors = @{}
    $longest = @{ Length = 0; Workbook = ''; Part = ''; Element = '' }
    $perWorkbook = [Collections.Generic.List[object]]::new()
    $fallbackBlips = [Collections.Generic.List[object]]::new()
    $deviations = [ordered]@{}

    foreach ($book in $books) {
        $zip = [IO.Compression.ZipFile]::OpenRead($book.FullName)
        try {
            $bookSvgParts = 0
            $bookSvgRefs = 0
            $bookPngParts = 0

            foreach ($entry in $zip.Entries) {
                if ($entry.FullName -notlike 'xl/media/*') { continue }
                $extension = [IO.Path]::GetExtension($entry.FullName).ToLowerInvariant()
                if (-not $mediaByExtension.Contains($extension)) { $mediaByExtension[$extension] = 0 }
                $mediaByExtension[$extension]++
                if ($extension -eq '.png') { $bookPngParts++ }
                if ($extension -ne '.svg') { continue }

                $bookSvgParts++
                $stream = $entry.Open()
                try {
                    $buffer = [IO.MemoryStream]::new()
                    $stream.CopyTo($buffer)
                    $bytes = $buffer.ToArray()
                }
                finally { $stream.Dispose() }

                $text = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF)
                $svgParts.Add([pscustomobject]@{
                        Workbook = $book.Name
                        Part     = $entry.FullName
                        Bytes    = $bytes.Length
                        Sha256   = Get-Sha256 -Bytes $bytes
                    })

                # The vocabulary is counted off the markup with an XML reader rather than with a
                # regex: an attribute spelled inside a comment or a CDATA section is not an
                # attribute, and the whole point of the count is what a translator must handle.
                $settings = [Xml.XmlReaderSettings]::new()
                $settings.DtdProcessing = [Xml.DtdProcessing]::Ignore
                $settings.XmlResolver = $null
                $reader = [Xml.XmlReader]::Create([IO.StringReader]::new($text), $settings)
                try {
                    $sawStyle = $false
                    $sawTransform = $false
                    while ($reader.Read()) {
                        if ($reader.NodeType -ne [Xml.XmlNodeType]::Element) { continue }
                        $name = $reader.LocalName
                        if (-not $elements.ContainsKey($name)) { $elements[$name] = 0 }
                        $elements[$name]++
                        if ($name -eq 'style') { $sawStyle = $true }

                        # The element half of §2.1.1's deviation rows.
                        if ($name -in @('linearGradient', 'radialGradient')) {
                            Add-Deviation -Tally $deviations -Row 'gradient paint' -Workbook $book.Name
                        }
                        if ($name -in @('filter', 'mask')) {
                            Add-Deviation -Tally $deviations -Row 'filter or mask' -Workbook $book.Name
                        }
                        if ($name -eq 'clipPath') {
                            Add-Deviation -Tally $deviations -Row 'clipPath' -Workbook $book.Name
                        }
                        if ($name -eq 'pattern') {
                            Add-Deviation -Tally $deviations -Row 'pattern' -Workbook $book.Name
                        }
                        if ($name -in @('text', 'tspan', 'textPath')) {
                            Add-Deviation -Tally $deviations -Row "text ($name)" -Workbook $book.Name
                        }

                        if (-not $reader.HasAttributes) { continue }
                        while ($reader.MoveToNextAttribute()) {
                            $attribute = $reader.LocalName
                            if ($reader.NamespaceURI -eq 'http://www.w3.org/2000/xmlns/') { continue }
                            if (-not $attributes.ContainsKey($attribute)) { $attributes[$attribute] = 0 }
                            $attributes[$attribute]++
                            if ($attribute -eq 'transform') { $sawTransform = $true }

                            if ($values.ContainsKey($attribute)) {
                                # A colour is a value like any other, but 404 distinct `fill`s would
                                # drown the rows that matter, so the two paint attributes are counted
                                # by SHAPE — a hex literal, a `url(#…)` reference, a keyword — and
                                # everything else verbatim.
                                $value = $reader.Value
                                if ($attribute -in @('fill', 'stroke')) {
                                    $value = if ($value -match '^#[0-9A-Fa-f]{3}$') { '#rgb' }
                                    elseif ($value -match '^#[0-9A-Fa-f]{6}$') { '#rrggbb' }
                                    elseif ($value -match '^url\(') { 'url(...)' }
                                    elseif ($value -match '^rgb\(') { 'rgb(...)' }
                                    else { $value }
                                }
                                if (-not $values[$attribute].ContainsKey($value)) { $values[$attribute][$value] = 0 }
                                $values[$attribute][$value]++
                            }

                            # The attribute half. `stroke-miterlimit` deviates at anything other than
                            # the PDF default the emitter writes — FS-07 §4's `10 M` — and SVG's own
                            # initial value is 4, so the common case is a deviation rather than the
                            # rare one. A `stroke-dasharray` that is empty or `none` draws a solid
                            # line, so the dash-phase row cannot fire on it whatever the offset says.
                            # `opacity` is graded by what carries it: on a container it is a group
                            # composite the IR has no expression for, on a leaf it folds into rgba
                            # exactly.
                            if ($attribute -eq 'stroke-miterlimit' -and $reader.Value.Trim() -ne '10') {
                                Add-Deviation -Tally $deviations -Row 'stroke-miterlimit other than 10' -Workbook $book.Name
                            }
                            if ($attribute -eq 'stroke-dasharray' -and $reader.Value.Trim() -notin @('', 'none')) {
                                Add-Deviation -Tally $deviations -Row 'live stroke-dasharray' -Workbook $book.Name
                            }
                            if ($attribute -eq 'opacity') {
                                $carrier = if ($name -in @('g', 'svg', 'symbol', 'use', 'a')) { 'container' } else { "leaf $name" }
                                Add-Deviation -Tally $deviations -Row "opacity on a $carrier" -Workbook $book.Name
                            }
                            if ($attribute -in @('fill', 'stroke') -and $reader.Value -match '^url\(') {
                                Add-Deviation -Tally $deviations -Row 'url(#...) paint' -Workbook $book.Name
                            }

                            if ($attribute -eq 'class') {
                                foreach ($token in ($reader.Value -split '\s+' | Where-Object { $_ })) {
                                    $key = if ($token -like 'MsftOfcThm_*') { 'MsftOfcThm_*' } else { $token }
                                    if (-not $classAttributeTokens.ContainsKey($key)) { $classAttributeTokens[$key] = 0 }
                                    $classAttributeTokens[$key]++
                                }
                            }

                            # Path-data command letters, so the F.6.5 arc conversion and the
                            # quadratic-to-cubic one can be costed rather than assumed.
                            if ($attribute -eq 'd') {
                                foreach ($letter in ([Regex]::Matches($reader.Value, '[A-Za-z]'))) {
                                    $key = $letter.Value
                                    if (-not $commands.ContainsKey($key)) { $commands[$key] = 0 }
                                    $commands[$key]++
                                }
                            }

                            if ($reader.Value.Length -gt $longest.Length) {
                                $longest = @{
                                    Length   = $reader.Value.Length
                                    Workbook = $book.Name
                                    Part     = $entry.FullName
                                    Element  = "$name/@$attribute"
                                }
                            }
                        }
                        $reader.MoveToElement() | Out-Null
                    }
                    if ($sawStyle) { $styleBlockFiles++ }
                    if ($sawTransform) { $transformFiles++ }
                }
                finally { $reader.Dispose() }

                # A `class` attribute says how often a hook is REFERENCED; a selector inside a
                # <style> block says how often one is DECLARED, and they are different numbers over
                # this population (52 and 20). FS-01 §2.1.1's grammar is written from the DECLARED
                # spellings, so those are tallied by name instead of being collapsed to one shape —
                # the position of `_v2` within the name is the whole reason this tally exists.
                # Read off $text rather than off the XmlReader above: a selector is CSS inside an
                # element's text, so the reader would have to consume the element to see it, and
                # consuming it would drop <style>'s own attributes from the attribute census.
                foreach ($block in [Regex]::Matches($text, '(?s)<style\b[^>]*>(.*?)</style>')) {
                    $css = [Regex]::Replace($block.Groups[1].Value, '(?s)/\*.*?\*/', '')
                    foreach ($rule in [Regex]::Matches($css, '(?s)([^{}]+)\{[^{}]*\}')) {
                        foreach ($selector in ($rule.Groups[1].Value -split ',')) {
                            $selector = $selector.Trim()
                            if (-not $selector.StartsWith('.')) { continue }
                            $key = $selector.Substring(1)
                            if (-not $styleSelectors.ContainsKey($key)) { $styleSelectors[$key] = 0 }
                            $styleSelectors[$key]++
                        }
                    }
                }
            }

            # The svgBlip references are counted in the DRAWING parts, not in the media tree: one
            # SVG part can be referenced by many pictures, and the two numbers being different is
            # the finding this row exists to carry.
            foreach ($entry in $zip.Entries) {
                if ($entry.FullName -notlike 'xl/drawings/*.xml') { continue }
                $stream = $entry.Open()
                try {
                    $text = [IO.StreamReader]::new($stream).ReadToEnd()
                }
                finally { $stream.Dispose() }

                $matches = [Regex]::Matches($text, [Regex]::Escape($SvgBlipNamespace))
                $bookSvgRefs += $matches.Count
            }

            foreach ($blip in @(Measure-FallbackBlips -Zip $zip -Workbook $book.Name)) {
                $fallbackBlips.Add($blip)
            }

            $svgBlipReferences += $bookSvgRefs
            $perWorkbook.Add([pscustomobject]@{
                    Workbook = $book.Name
                    SvgParts = $bookSvgParts
                    SvgRefs  = $bookSvgRefs
                    PngParts = $bookPngParts
                })
        }
        finally { $zip.Dispose() }
    }

    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    Write-Host ''
    Write-Host "census: $($books.Count) workbooks under $CorpusRoot"
    Write-Host "census: svgBlip references = $svgBlipReferences; SVG parts = $($svgParts.Count)"
    Write-Host "census: media parts by extension —"
    foreach ($key in $mediaByExtension.Keys) { Write-Host "  $key $($mediaByExtension[$key])" }

    if ($svgParts.Count -gt 0) {
        $sizes = @($svgParts | ForEach-Object { $_.Bytes })
        Write-Host "census: SVG part sizes $([Linq.Enumerable]::Min([int[]]$sizes)) B .. $([Linq.Enumerable]::Max([int[]]$sizes)) B"
    }

    Write-Host 'census: SVG elements —'
    foreach ($pair in ($elements.GetEnumerator() | Sort-Object -Property Value -Descending)) {
        Write-Host "  $($pair.Key) $($pair.Value)"
    }
    Write-Host 'census: SVG attributes —'
    foreach ($pair in ($attributes.GetEnumerator() | Sort-Object -Property Value -Descending)) {
        Write-Host "  $($pair.Key) $($pair.Value)"
    }
    Write-Host "census: files carrying a <style> block = $styleBlockFiles; carrying @transform = $transformFiles"
    Write-Host 'census: path-data command letters —'
    Write-Host ('  ' + (@($commands.GetEnumerator() | Sort-Object -Property Key |
                ForEach-Object { "$($_.Key)x$($_.Value)" }) -join ' '))
    Write-Host 'census: class ATTRIBUTE tokens (how often a hook is referenced) —'
    foreach ($pair in ($classAttributeTokens.GetEnumerator() | Sort-Object -Property Value -Descending)) {
        Write-Host "  $($pair.Key) $($pair.Value)"
    }
    Write-Host 'census: class SELECTORS declared in <style> blocks (how often a hook is declared) —'
    foreach ($pair in ($styleSelectors.GetEnumerator() | Sort-Object -Property Value -Descending)) {
        Write-Host "  $($pair.Key) $($pair.Value)"
    }
    Write-Host ("  {0} occurrences over {1} distinct names" -f `
        (@($styleSelectors.Values) | Measure-Object -Sum).Sum, $styleSelectors.Count)
    Write-Host 'census: distinct values of the attributes that decide the translator size —'
    foreach ($name in $interesting) {
        if ($values[$name].Count -eq 0) { continue }
        $rendered = @($values[$name].GetEnumerator() | Sort-Object -Property Value -Descending |
                ForEach-Object { "'$($_.Key)'x$($_.Value)" }) -join ' '
        Write-Host "  $name ($($values[$name].Count) distinct) $rendered"
    }
    Write-Host ("census: longest attribute value = {0} UTF-16 units ({1} in {2}, {3})" -f `
            $longest.Length, $longest.Element, $longest.Workbook, $longest.Part)
    Write-Host "census: FS-12 §4 RENDLIO_MAX_STRING_LENGTH is 32767 — headroom $((32767 - $longest.Length)) units"

    Write-Host 'census: FS-01 §2.1.1 deviation rows with an instance in this population —'
    if ($deviations.Count -eq 0) {
        Write-Host '  none'
    }
    foreach ($pair in $deviations.GetEnumerator()) {
        Write-Host ("  {0}: {1} appearance(s) in {2} workbook(s) — {3}" -f `
                $pair.Key, $pair.Value.Hits, $pair.Value.Workbooks.Count, ($pair.Value.Workbooks -join ', '))
    }

    if ($fallbackBlips.Count -gt 0) {
        # Exactly twice the viewBox extent, and within a pixel of it. The second number is the
        # durable one: an extent with a fractional part cannot be doubled into a whole pixel, and
        # a fifth of this population's viewBoxes have one, so the rule is "2 px per user unit,
        # rounded to a pixel" rather than an equality.
        $exactlyTwo = @($fallbackBlips | Where-Object {
                $_.BlipW -eq 2 * $_.ViewBoxW -and $_.BlipH -eq 2 * $_.ViewBoxH
            })
        $withinOne = @($fallbackBlips | Where-Object {
                [Math]::Abs($_.BlipW - 2 * $_.ViewBoxW) -le 1 -and [Math]::Abs($_.BlipH - 2 * $_.ViewBoxH) -le 1
            })
        $fractional = @($fallbackBlips | Where-Object {
                $_.ViewBoxW -ne [Math]::Floor($_.ViewBoxW) -or $_.ViewBoxH -ne [Math]::Floor($_.ViewBoxH)
            })
        $dpi = @($fallbackBlips | Where-Object { $_.DpiX -gt 0 } | ForEach-Object { $_.DpiX } | Sort-Object)
        Write-Host "census: PNG fallback blips measured = $($fallbackBlips.Count) pictures"
        Write-Host ("  blip = 2 px per SVG user unit: exactly in {0}, within one pixel in {1}, of {2} ({3} viewBoxes are fractional)" -f `
                $exactlyTwo.Count, $withinOne.Count, $fallbackBlips.Count, $fractional.Count)
        if ($dpi.Count -gt 0) {
            $median = $dpi[[int][Math]::Floor($dpi.Count / 2)]
            $soft = @($dpi | Where-Object { $_ -lt 150 }).Count
            $sharp = @($dpi | Where-Object { $_ -ge 300 }).Count
            Write-Host ("  effective resolution in the anchor rectangle: {0} .. {1} dpi, median {2}" -f `
                    $dpi[0], $dpi[$dpi.Count - 1], $median)
            Write-Host "  under 150 dpi: $soft of $($dpi.Count); 300 dpi or better: $sharp of $($dpi.Count)"
        }
    }

    $report = Join-Path $OutDir 'census.json'
    [pscustomobject]@{
        corpusRoot        = $CorpusRoot
        workbooks         = $books.Count
        svgBlipReferences = $svgBlipReferences
        mediaByExtension  = $mediaByExtension
        svgParts          = $svgParts
        elements          = $elements
        attributes        = $attributes
        styleBlockFiles   = $styleBlockFiles
        transformFiles    = $transformFiles
        attributeValues   = $values
        pathCommands      = $commands
        classAttributeTokens = $classAttributeTokens
        styleSelectors    = $styleSelectors
        longestAttribute  = $longest
        perWorkbook       = $perWorkbook
        fallbackBlips     = $fallbackBlips
        deviationRows     = @($deviations.GetEnumerator() | ForEach-Object {
                [pscustomobject]@{ Row = $_.Key; Hits = $_.Value.Hits; Workbooks = @($_.Value.Workbooks) }
            })
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $report -Encoding utf8
    Write-Host "census: $report"
}

# ---------------------------------------------------------------------------------------------
# author
# ---------------------------------------------------------------------------------------------

# One entry per construct. `Frame` is the host rectangle in points; cell 12a/12b use a deliberately
# non-square frame because `preserveAspectRatio` has nothing to do in a square one.
function Get-ProbeCells {
    @(
        @{
            Id    = '01-paths-style-classes'
            Title = 'paths + <style> class selectors (the icon shape)'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <style type="text/css">
    .MsftOfcThm_Accent1_Fill { fill: #4472C4; }
    .MsftOfcThm_Text1_Stroke { stroke: #202020; stroke-width: 1.5; }
  </style>
  <path class="MsftOfcThm_Accent1_Fill" d="M4 26 L16 4 L28 26 Z" />
  <path class="MsftOfcThm_Text1_Stroke" fill="none" d="M8 22 C 12 14, 20 14, 24 22" />
  <rect x="14" y="27" width="4" height="3" fill="#ED7D31" />
</svg>
'@
        }
        @{
            Id    = '02-linear-gradient'
            Title = 'linearGradient fill'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <defs>
    <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#4472C4" />
      <stop offset="1" stop-color="#ED7D31" />
    </linearGradient>
  </defs>
  <rect x="2" y="2" width="28" height="28" fill="url(#g)" />
</svg>
'@
        }
        @{
            Id    = '03-text'
            Title = '<text> content'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <rect x="0" y="0" width="32" height="32" fill="#FFFFFF" />
  <text x="4" y="20" font-family="Arial" font-size="12" fill="#4472C4">Ab<tspan fill="#ED7D31">c</tspan></text>
</svg>
'@
        }
        @{
            Id    = '04-filter-blur'
            Title = 'filter (feGaussianBlur)'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <defs>
    <filter id="b"><feGaussianBlur stdDeviation="1.5" /></filter>
  </defs>
  <rect x="6" y="6" width="20" height="20" fill="#4472C4" filter="url(#b)" />
</svg>
'@
        }
        @{
            Id    = '05-clip-path'
            Title = 'clipPath'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <defs>
    <clipPath id="c"><circle cx="16" cy="16" r="10" /></clipPath>
  </defs>
  <rect x="0" y="0" width="32" height="32" fill="#4472C4" clip-path="url(#c)" />
</svg>
'@
        }
        @{
            Id    = '06-use-symbol'
            Title = 'use / symbol instantiation'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 32 32" width="32" height="32">
  <defs>
    <symbol id="s" viewBox="0 0 10 10"><path d="M0 0 L10 0 L5 10 Z" fill="#4472C4" /></symbol>
  </defs>
  <use xlink:href="#s" x="2" y="2" width="12" height="12" />
  <use xlink:href="#s" x="18" y="18" width="12" height="12" />
</svg>
'@
        }
        @{
            Id    = '07-dash-offset'
            Title = 'stroke-dasharray with a non-zero stroke-dashoffset'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <path d="M2 16 L30 16" fill="none" stroke="#4472C4" stroke-width="4"
        stroke-dasharray="6 3" stroke-dashoffset="2" />
  <path d="M2 26 L30 26" fill="none" stroke="#ED7D31" stroke-width="4"
        stroke-dasharray="6 3" stroke-dashoffset="6" />
</svg>
'@
        }
        @{
            Id    = '08-fill-rule-evenodd'
            Title = 'fill-rule="evenodd" over a self-overlapping path'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <path fill-rule="evenodd" fill="#4472C4"
        d="M4 4 L28 4 L28 28 L4 28 Z M10 10 L22 10 L22 22 L10 22 Z" />
</svg>
'@
        }
        @{
            Id    = '09-nested-transform-skew'
            Title = 'nested transform including skewX'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <g transform="translate(16 16) rotate(20)">
    <g transform="skewX(25) scale(0.8 1.2)">
      <rect x="-8" y="-8" width="16" height="16" fill="#4472C4" />
    </g>
  </g>
</svg>
'@
        }
        @{
            Id    = '10-group-opacity'
            Title = 'group opacity over overlapping children'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <rect x="0" y="0" width="32" height="32" fill="#FFFFFF" />
  <g opacity="0.5">
    <rect x="4" y="4" width="18" height="18" fill="#4472C4" />
    <rect x="12" y="12" width="18" height="18" fill="#ED7D31" />
  </g>
</svg>
'@
        }
        @{
            Id    = '11-overflow-visible'
            Title = 'overflow="visible" with content outside the viewBox'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32" overflow="visible">
  <rect x="8" y="8" width="16" height="16" fill="#4472C4" />
  <circle cx="34" cy="16" r="6" fill="#ED7D31" />
  <circle cx="16" cy="-4" r="6" fill="#70AD47" />
</svg>
'@
        }
        @{
            Id    = '12a-preserve-none'
            Title = 'preserveAspectRatio="none" in a non-square frame'
            Frame = @{ W = 192; H = 72 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32" preserveAspectRatio="none">
  <circle cx="16" cy="16" r="14" fill="none" stroke="#4472C4" stroke-width="3" />
  <path d="M2 16 L30 16 M16 2 L16 30" stroke="#ED7D31" stroke-width="2" />
</svg>
'@
        }
        @{
            Id    = '12b-preserve-slice'
            Title = 'preserveAspectRatio="xMidYMid slice" in a non-square frame'
            Frame = @{ W = 192; H = 72 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32" preserveAspectRatio="xMidYMid slice">
  <circle cx="16" cy="16" r="14" fill="none" stroke="#4472C4" stroke-width="3" />
  <path d="M2 16 L30 16 M16 2 L16 30" stroke="#ED7D31" stroke-width="2" />
</svg>
'@
        }
        @{
            Id    = '13-style-plain-selectors'
            Title = '<style> with plain class / element / id / comma-list selectors'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <style type="text/css">
    .plainFill { fill: #4472C4; }
    circle { fill: #ED7D31; }
    #byId { fill: #70AD47; }
    .a, .b { fill: #7030A0; }
  </style>
  <rect class="plainFill" x="1" y="1" width="13" height="13" />
  <circle cx="24" cy="8" r="6" />
  <rect id="byId" x="1" y="18" width="13" height="13" />
  <rect class="b" x="18" y="18" width="13" height="13" />
</svg>
'@
        }
        @{
            Id    = '14-msft-theme-class'
            Title = 'MsftOfcThm_* class names declaring colours the theme does not have'
            Frame = @{ W = 96; H = 96 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32" width="32" height="32">
  <style type="text/css">
    .MsftOfcThm_Accent1_Fill { fill: #FF0000; }
    .MsftOfcThm_Accent2_Fill { fill: #00FF00; }
  </style>
  <rect class="MsftOfcThm_Accent1_Fill" x="1" y="1" width="13" height="30" />
  <rect class="MsftOfcThm_Accent2_Fill" x="18" y="1" width="13" height="30" />
</svg>
'@
        }
        @{
            Id    = '15-msft-theme-grammar'
            Title = 'the rest of the MsftOfcThm_* grammar: every slot, the _v2 suffix, lumMod/lumOff, an unknown slot'
            Frame = @{ W = 96; H = 132 }
            Svg   = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 44" width="32" height="44">
  <style type="text/css">
    .MsftOfcThm_Accent3_Fill { fill: #FF0001; }
    .MsftOfcThm_Accent4_Fill { fill: #FF0002; }
    .MsftOfcThm_Accent5_Fill { fill: #FF0003; }
    .MsftOfcThm_Accent6_Fill { fill: #FF0004; }
    .MsftOfcThm_Text2_Fill { fill: #FF0005; }
    .MsftOfcThm_Background1_Fill { fill: #FF0006; }
    .MsftOfcThm_Background2_Fill { fill: #FF0007; }
    .MsftOfcThm_Accent1_Fill_v2 { fill: #FF0008; }
    .MsftOfcThm_Accent1_lumMod_60_lumOff_40_Fill { fill: #FF0009; }
    .MsftOfcThm_Accent1_lumMod_75_Fill { fill: #FF000A; }
    .MsftOfcThm_Nonesuch_Fill { fill: #FF000B; }
  </style>
  <rect class="MsftOfcThm_Accent3_Fill" x="0" y="0" width="32" height="4" />
  <rect class="MsftOfcThm_Accent4_Fill" x="0" y="4" width="32" height="4" />
  <rect class="MsftOfcThm_Accent5_Fill" x="0" y="8" width="32" height="4" />
  <rect class="MsftOfcThm_Accent6_Fill" x="0" y="12" width="32" height="4" />
  <rect class="MsftOfcThm_Text2_Fill" x="0" y="16" width="32" height="4" />
  <rect class="MsftOfcThm_Background1_Fill" x="0" y="20" width="32" height="4" />
  <rect class="MsftOfcThm_Background2_Fill" x="0" y="24" width="32" height="4" />
  <rect class="MsftOfcThm_Accent1_Fill_v2" x="0" y="28" width="32" height="4" />
  <rect class="MsftOfcThm_Accent1_lumMod_60_lumOff_40_Fill" x="0" y="32" width="32" height="4" />
  <rect class="MsftOfcThm_Accent1_lumMod_75_Fill" x="0" y="36" width="32" height="4" />
  <rect class="MsftOfcThm_Nonesuch_Fill" x="0" y="40" width="32" height="4" />
</svg>
'@
        }
    )
}

function Invoke-Author {
    New-Item -ItemType Directory -Force -Path $SvgDir | Out-Null
    foreach ($file in @($Book, $Pdf)) { if (Test-Path -LiteralPath $file) { Remove-Item -Force -LiteralPath $file } }

    $cells = Get-ProbeCells
    foreach ($cell in $cells) {
        $path = Join-Path $SvgDir "$($cell.Id).svg"
        # UTF-8 without a BOM and with `\n` endings, so the input a re-run authors is the input this
        # one did — the digests in §2 of the write-up are over these bytes.
        [IO.File]::WriteAllText($path, ($cell.Svg -replace "`r`n", "`n"), [Text.UTF8Encoding]::new($false))
        $bytes = [IO.File]::ReadAllBytes($path)
        Write-Host ("author: {0} {1} B sha256 {2}" -f $cell.Id, $bytes.Length, (Get-Sha256 -Bytes $bytes))
    }

    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()

        # One construct per worksheet, so one construct per PAGE of the export. `read` attributes
        # operators to a construct by page index and nothing else; overlapping frames on one page
        # would make that attribution a judgement call.
        while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item($workbook.Worksheets.Count).Delete() }

        for ($i = 0; $i -lt $cells.Count; $i++) {
            $cell = $cells[$i]
            if ($i -gt 0) { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) | Out-Null }
            $sheet = $workbook.Worksheets.Item($i + 1)
            $sheet.Name = $cell.Id.Substring(0, [Math]::Min(31, $cell.Id.Length))

            $svg = Join-Path $SvgDir "$($cell.Id).svg"

            # AddPicture over an .svg file is the whole premise of this verb: Excel's picture
            # pipeline produces the `asvg:svgBlip` + PNG-fallback pairing the census measures in
            # Microsoft's own templates. If this build refuses SVG here, the refusal is the finding
            # and the write-up records it — there is no second route that would still be Excel's.
            $shape = $sheet.Shapes.AddPicture($svg, $false, $true, 36, 36, $cell.Frame.W, $cell.Frame.H)
            $shape.Name = $cell.Id

            $sheet.PageSetup.PrintArea = '$A$1:$H$12'
            Write-Host ("author: {0} -> sheet '{1}' shape '{2}' {3} x {4} pt" -f `
                    $cell.Id, $sheet.Name, $shape.Name, $shape.Width, $shape.Height)
        }

        $workbook.SaveAs($Book, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    Write-Host "author: $Book ($((Get-Item -LiteralPath $Book).Length) bytes)"
    Write-PackageShape -Workbook $Book
}

# What did Excel actually store? The census asks this of Microsoft's templates; this asks it of the
# workbook we just authored, so the write-up can say the two file shapes are the same one.
function Write-PackageShape {
    param([string] $Workbook)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Workbook)
    try {
        $media = @($zip.Entries | Where-Object { $_.FullName -like 'xl/media/*' } | Sort-Object FullName)
        Write-Host "author: package carries $($media.Count) media parts —"
        foreach ($entry in $media) {
            Write-Host "  $($entry.FullName) $($entry.Length) B"
        }

        $blips = 0
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -notlike 'xl/drawings/*.xml') { continue }
            $stream = $entry.Open()
            try { $text = [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
            $blips += [Regex]::Matches($text, [Regex]::Escape($SvgBlipNamespace)).Count
            if ($text.Contains($SvgBlipExtUri)) { Write-Host "  $($entry.FullName) carries the $SvgBlipExtUri extension" }
        }
        Write-Host "author: svgBlip references in the drawing parts = $blips"
    }
    finally { $zip.Dispose() }
}

# ---------------------------------------------------------------------------------------------
# export
# ---------------------------------------------------------------------------------------------

function Invoke-Export {
    if (-not (Test-Path -LiteralPath $Book)) { throw "Run -Verb author first: $Book does not exist." }
    if (Test-Path -LiteralPath $Pdf) { Remove-Item -Force -LiteralPath $Pdf }

    $excel = $null
    try {
        $excel = New-Excel

        # FS-13 §2.2's open arguments, verbatim in their positional order — thirteen of them, the
        # same call `fs04-sparklines.ps1` makes, stopping at `AddToMru`. README §3's
        # `Type.InvokeMember` rule is about a FOURTEEN-argument call, whose fourteenth value lands
        # in `Local` while `CorruptLoad` is never reached; stopping one argument earlier passes
        # neither, so both keep the defaults §2.2 intends. Anything that needs to SET either has to
        # go through `InvokeMember`, because PowerShell's COM adapter refuses the fifteen-argument
        # form in every measured spelling.
        $workbook = $excel.Workbooks.Open($Book, 0, $true, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, $false)

        $workbook.ExportAsFixedFormat($XlTypePDF, $Pdf, $XlQualityStandard, $false, $false)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    $bytes = [IO.File]::ReadAllBytes($Pdf)
    Write-Host ("export: {0} ({1} bytes, sha256 {2})" -f $Pdf, $bytes.Length, (Get-Sha256 -Bytes $bytes))
}

# ---------------------------------------------------------------------------------------------
# read
# ---------------------------------------------------------------------------------------------

function Import-PdfPig {
    $version = $null
    foreach ($line in Get-Content -LiteralPath (Join-Path $RepoRoot 'Directory.Packages.props')) {
        if ($line -match '<PackageVersion\s+Include="PdfPig"\s+Version="(?<v>[^"]+)"') { $version = $Matches['v']; break }
    }
    if (-not $version) { throw 'Directory.Packages.props pins no PdfPig version.' }

    $packages = $env:NUGET_PACKAGES
    if (-not $packages) { $packages = Join-Path $HOME '.nuget/packages' }
    $dll = Join-Path $packages "pdfpig/$version/lib/net8.0/UglyToad.PdfPig.dll"
    if (-not (Test-Path -LiteralPath $dll)) {
        throw "PdfPig $version is not restored at $dll. Run: dotnet restore tests/Rendlio.Harness"
    }

    Add-Type -LiteralPath $dll
    Write-Host "read: PdfPig $version from $dll"
}

function Invoke-Read {
    if (-not (Test-Path -LiteralPath $Pdf)) { throw "Run -Verb export first: $Pdf does not exist." }
    Import-PdfPig

    $cells = Get-ProbeCells
    $rows = [Collections.Generic.List[object]]::new()

    $document = [UglyToad.PdfPig.PdfDocument]::Open($Pdf)
    try {
        Write-Host "read: $($document.NumberOfPages) pages, $($cells.Count) constructs"
        for ($number = 1; $number -le $document.NumberOfPages; $number++) {
            $page = $document.GetPage($number)
            $paths = @($page.Paths)
            $images = @($page.GetImages())

            # A path is Excel keeping the SVG as vectors. Subpaths are counted as well as paths,
            # because a one-path page and a forty-path page are different answers to the same
            # question and the difference is the drawing.
            $subpaths = 0
            foreach ($path in $paths) { $subpaths += @($path).Count }

            # Counts alone answer only the vector-or-raster question. Half the constructs in §3 are
            # about WHICH vectors — a fill rule, a dash phase, a clip, an aspect-ratio fit — and
            # those live in the path's own graphics state and bounding box rather than in its
            # existence, so every path is described rather than tallied.
            $pathRows = [Collections.Generic.List[object]]::new()
            foreach ($path in $paths) {
                $box = $path.GetBoundingRectangle()
                # PowerShell unwraps a `Nullable<T>` the moment it crosses out of .NET, so both
                # `LineDashPattern` and `GetBoundingRectangle()` arrive here as either the struct
                # itself or $null — never as something carrying `.HasValue`.
                $dash = $null
                if ($null -ne $path.LineDashPattern) {
                    $dash = "[$(@($path.LineDashPattern.Array) -join ' ')]+$($path.LineDashPattern.Phase)"
                }
                $boxText = '(empty)'
                if ($null -ne $box) {
                    $boxText = '{0},{1} {2}x{3}' -f [Math]::Round($box.Left, 2),
                    [Math]::Round($box.Bottom, 2), [Math]::Round($box.Width, 2),
                    [Math]::Round($box.Height, 2)
                }

                $fillRgb = ''
                if ($path.IsFilled -and $path.FillColor) { $fillRgb = (@($path.FillColor.ToRGBValues()) -join '/') }
                $strokeRgb = ''
                if ($path.IsStroked -and $path.StrokeColor) { $strokeRgb = (@($path.StrokeColor.ToRGBValues()) -join '/') }

                $pathRows.Add([pscustomobject]@{
                        Subpaths  = @($path).Count
                        Clip      = [bool] $path.IsClipping
                        Fill      = [bool] $path.IsFilled
                        Stroke    = [bool] $path.IsStroked
                        Rule      = "$($path.FillingRule)"
                        FillRgb   = $fillRgb
                        StrokeRgb = $strokeRgb
                        Width     = [Math]::Round($path.LineWidth, 3)
                        Cap       = "$($path.LineCapStyle)"
                        Join      = "$($path.LineJoinStyle)"
                        Dash      = $dash
                        Box       = $boxText
                    })
            }

            $imageRows = [Collections.Generic.List[object]]::new()
            foreach ($image in $images) {
                # `RawMemory`, not `RawBytes`: the latter is a `Span<byte>`, a ref struct PowerShell
                # cannot hold in a variable at all — the property reads back as $null and the
                # method call on it is what a naive port of this loop dies on.
                $raw = $image.RawMemory.ToArray()
                $imageRows.Add([pscustomobject]@{
                        WidthPx  = $image.WidthInSamples
                        HeightPx = $image.HeightInSamples
                        DrawnWPt = [Math]::Round($image.Bounds.Width, 2)
                        DrawnHPt = [Math]::Round($image.Bounds.Height, 2)
                        Bytes    = $raw.Length
                        Sha256   = Get-Sha256 -Bytes $raw
                        Keys     = (@($image.ImageDictionary.Data.Keys) -join ',')
                    })
            }

            # `Paths` does not descend into a Form XObject and does not see text at all, so two of
            # §3's constructs would read as "nothing drawn" from the path list alone. The operator
            # histogram off the raw content stream is the check on that: `Do` names an XObject
            # invocation, `sh` a shading, `Tj`/`TJ` real text, `gs` a graphics-state (and so a
            # constant-alpha or soft-mask) switch. Letters are counted too — a `<text>` kept as
            # text and a `<text>` converted to outlines are the same picture and different files.
            $letters = @($page.Letters).Count
            $operators = @{}
            foreach ($operation in $page.Operations) {
                $symbol = $operation.Operator
                if (-not $operators.ContainsKey($symbol)) { $operators[$symbol] = 0 }
                $operators[$symbol]++
            }

            $construct = if ($number -le $cells.Count) { $cells[$number - 1].Id } else { '(unmapped)' }
            # Clipping paths are excluded from the verdict: Excel puts the picture frame's own clip
            # on every page, so counting it as drawn geometry would make even a wholly rasterised
            # page read MIXED for a reason that has nothing to do with the SVG.
            $drawn = @($pathRows | Where-Object { -not $_.Clip }).Count + $letters
            $verdict = if ($drawn -gt 0 -and $images.Count -eq 0) { 'VECTOR' }
            elseif ($images.Count -gt 0 -and $drawn -eq 0) { 'RASTER' }
            elseif ($images.Count -gt 0 -and $drawn -gt 0) { 'MIXED' }
            else { 'EMPTY' }

            Write-Host ("read: page {0,2} {1,-28} paths={2,-4} subpaths={3,-5} images={4} letters={5,-3} -> {6}" -f `
                    $number, $construct, $paths.Count, $subpaths, $images.Count, $letters, $verdict)
            $histogram = @($operators.GetEnumerator() | Sort-Object -Property Key |
                    ForEach-Object { "$($_.Key)x$($_.Value)" }) -join ' '
            Write-Host "        ops  $histogram"
            if ($letters -gt 0) { Write-Host "        text '$($page.Text)'" }
            foreach ($row in $pathRows) {
                Write-Host ("        path sub={0} clip={1} fill={2}:{3,-11} stroke={4}:{5,-11} w={6,-5} {7}/{8} dash={9,-12} rule={10,-8} box={11}" -f `
                        $row.Subpaths, $(if ($row.Clip) { 'Y' } else { '.' }),
                    $(if ($row.Fill) { 'Y' } else { '.' }), $row.FillRgb,
                    $(if ($row.Stroke) { 'Y' } else { '.' }), $row.StrokeRgb,
                    $row.Width, $row.Cap, $row.Join,
                    $(if ($row.Dash) { $row.Dash } else { '-' }), $row.Rule, $row.Box)
            }
            foreach ($row in $imageRows) {
                Write-Host ("        image {0}x{1} px drawn {2}x{3} pt, {4} B, sha256 {5}, keys {6}" -f `
                        $row.WidthPx, $row.HeightPx, $row.DrawnWPt, $row.DrawnHPt, $row.Bytes,
                        $row.Sha256.Substring(0, 16), $row.Keys)
            }

            $rows.Add([pscustomobject]@{
                    Page      = $number
                    Construct = $construct
                    Paths     = $paths.Count
                    Subpaths  = $subpaths
                    Letters   = $letters
                    Text      = $page.Text
                    Operators = $operators
                    PathRows  = $pathRows
                    Images    = $imageRows
                    Verdict   = $verdict
                })
        }
    }
    finally { $document.Dispose() }

    # The package's own PNG fallback blips, so the raster rows above can be told apart from a
    # rasterisation produced at export time: same pixel dimensions and bytes means Excel drew the
    # blip, different means it made a new one. The pairing is read per PICTURE — `a:blip/@r:embed`
    # and the `asvg:svgBlip/@r:embed` beside it, both resolved through the drawing's own rels —
    # because the media-part census alone cannot say whether a picture HAS a fallback, and one
    # construct in this set turns out to share its neighbour's.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $blipRows = [Collections.Generic.List[object]]::new()
    $zip = [IO.Compression.ZipFile]::OpenRead($Book)
    try {
        $media = @{}
        foreach ($entry in ($zip.Entries | Where-Object { $_.FullName -like 'xl/media/*' })) {
            $stream = $entry.Open()
            try {
                $buffer = [IO.MemoryStream]::new()
                $stream.CopyTo($buffer)
                $bytes = $buffer.ToArray()
            }
            finally { $stream.Dispose() }

            $width = 0
            $height = 0
            if ($entry.FullName.EndsWith('.png')) {
                # PNG IHDR: width and height are big-endian at offsets 16 and 20.
                $width = [BitConverter]::ToUInt32(($bytes[19..16]), 0)
                $height = [BitConverter]::ToUInt32(($bytes[23..20]), 0)
            }
            $media[$entry.FullName] = [pscustomobject]@{
                Part   = $entry.FullName
                Bytes  = $bytes.Length
                Width  = $width
                Height = $height
                Sha256 = Get-Sha256 -Bytes $bytes
            }
        }

        Write-Host 'read: picture -> (PNG fallback blip, SVG blip) in the authored package —'
        foreach ($drawing in ($zip.Entries | Where-Object { $_.FullName -like 'xl/drawings/drawing*.xml' } |
                Sort-Object { [int]([Regex]::Match($_.Name, '\d+').Value) })) {

            $rels = $zip.GetEntry("xl/drawings/_rels/$($drawing.Name).rels")
            $target = @{}
            if ($rels) {
                $stream = $rels.Open()
                try { $relsXml = [xml]([IO.StreamReader]::new($stream).ReadToEnd()) } finally { $stream.Dispose() }
                foreach ($rel in $relsXml.Relationships.Relationship) {
                    $target[$rel.Id] = 'xl/' + ($rel.Target -replace '^\.\./', '')
                }
            }

            $stream = $drawing.Open()
            try { $drawingXml = [xml]([IO.StreamReader]::new($stream).ReadToEnd()) } finally { $stream.Dispose() }
            $ns = [Xml.XmlNamespaceManager]::new($drawingXml.NameTable)
            $ns.AddNamespace('a', 'http://schemas.openxmlformats.org/drawingml/2006/main')
            $ns.AddNamespace('r', 'http://schemas.openxmlformats.org/officeDocument/2006/relationships')
            $ns.AddNamespace('asvg', $SvgBlipNamespace)
            $ns.AddNamespace('xdr', 'http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing')

            foreach ($pic in $drawingXml.SelectNodes('//xdr:pic', $ns)) {
                $name = $pic.SelectSingleNode('.//xdr:cNvPr/@name', $ns).Value
                $blip = $pic.SelectSingleNode('.//a:blip', $ns)
                $raster = $target[$blip.GetAttribute('embed', $ns.LookupNamespace('r'))]
                $svgNode = $pic.SelectSingleNode('.//asvg:svgBlip', $ns)
                $vector = if ($svgNode) { $target[$svgNode.GetAttribute('embed', $ns.LookupNamespace('r'))] } else { $null }

                $blipRows.Add([pscustomobject]@{
                        Picture = $name
                        Raster  = $media[$raster]
                        Vector  = if ($vector) { $media[$vector] } else { $null }
                    })
                Write-Host ("  {0,-24} png {1} ({2}x{3} px, {4} B, sha256 {5})  svg {6}" -f `
                        $name, $raster, $media[$raster].Width, $media[$raster].Height,
                        $media[$raster].Bytes, $media[$raster].Sha256.Substring(0, 16),
                    $(if ($vector) { $vector } else { '(none)' }))
            }
        }
    }
    finally { $zip.Dispose() }

    $report = Join-Path $OutDir 'read.json'
    [pscustomobject]@{ pages = $rows; blips = $blipRows } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $report -Encoding utf8
    Write-Host "read: $report"
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -in @('census', 'all')) { Invoke-Census }
if ($Verb -in @('author', 'all')) { Invoke-Author }
if ($Verb -in @('export', 'all')) { Invoke-Export }
if ($Verb -in @('read', 'all')) { Invoke-Read }
