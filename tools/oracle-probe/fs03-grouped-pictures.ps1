#Requires -Version 7
<#
.SYNOPSIS
    FS-03 §14.1's open rows about pictures: authors `spec/fixtures/IMG/grouped-pictures` IN DESKTOP
    EXCEL, and measures what Excel's PDF exporter draws for pictures inside groups, for turned and
    mirrored pictures, for crops that fall between source pixels, and for a:lum.

.DESCRIPTION
    RE-1857. Verbs:

      author  — Excel authors the fixture workbook through its object model into `-StagingDir`, and
                it is copied to `spec/fixtures/IMG/grouped-pictures/input.xlsx`. The save is the
                fixture; only the names and the folder Excel stamps into it are taken out.
      probe   — Excel authors the probe workbooks into the output directory; where the object model
                will not write an attribute, the saved drawing part is rewritten.
      export  — the fixture and every probe workbook to PDF under FS-13 §2.2's pinned settings.
      read    — every image draw of each PDF with its matrix, its clip and the samples behind it.

    Output other than the fixture goes to `-OutDir` (default `oracle-output/FS-03-grouped-pictures/`,
    git-ignored). The rasters, the Excel lifecycle and the PdfPig reader are `fs03-pictures.ps1`'s
    own functions, read out of it here. Its New-Excel starts an instance of its own and Remove-Excel
    ends that process alone, by its number.

    `author` changes the committed bytes, and with them the `spec/excel-verdicts.json` hash, the
    golden and the census of desktop-Excel saves. Run it only to change what the fixture IS.

    One Excel serves every driver on a machine: take a turn before `author`, `probe` or `export`.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb probe
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'probe', 'export', 'read')]
    [string] $Verb = 'read',
    [string] $OutDir = '',
    [string] $StagingDir = 'C:\rendlio-oracle\FS-03-grouped-pictures',
    [string] $Only = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot 'oracle-output/FS-03-grouped-pictures' }
$SrcDir = Join-Path $OutDir 'src'
$FixturePath = Join-Path $RepoRoot 'spec/fixtures/IMG/grouped-pictures/input.xlsx'

$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51
$XlPageBreakManual = -4135
$MsoFlipHorizontal = 0
$MsoFlipVertical = 1
$MsoShapeRectangle = 1
$MsoFalse = 0
$MsoTrue = -1

$script:OwnExcel = 0

$syntax = [System.Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'fs03-pictures.ps1'), [ref] $null, [ref] $null)
$borrowed = @(
    'New-Excel', 'Remove-Excel', 'Clear-Identity', 'Get-Crc32', 'New-PngChunk', 'Get-ZlibBytes', 'Write-Png',
    'New-QuadScanlines', 'New-ChannelRampScanlines', 'Add-ProbePicture', 'Export-Markup',
    'Import-PdfPig', 'Get-OperationValue', 'Get-ImageDraws', 'Format-Matrix', 'Get-MatrixReading',
    'Get-DictionarySummary', 'Get-QuadrantSamples')
foreach ($definition in $syntax.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ($borrowed -contains $definition.Name) { . ([scriptblock]::Create($definition.Extent.Text)) }
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Invoke-Images {
    New-Item -ItemType Directory -Force -Path $SrcDir | Out-Null
    Write-Png -Path (Join-Path $SrcDir 'quad.png') -Width 64 -Height 32 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-QuadScanlines -Width 64 -Height 32)
    Write-Png -Path (Join-Path $SrcDir 'ramp.png') -Width 256 -Height 3 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-ChannelRampScanlines)
    $ties = New-Object byte[] (3 * (1 + (200 * 3)))
    for ($x = 0; $x -lt 200; $x++) { foreach ($row in 0..2) { $ties[($row * 601) + 1 + ($x * 3) + $row] = $x } }
    Write-Png -Path (Join-Path $SrcDir 'ramp200.png') -Width 200 -Height 3 -BitDepth 8 -ColourType 2 -Scanlines $ties
    # Two flat paths, our own: a green field whose left third is magenta, so a crop, a mirror and the
    # vector/raster question can all be read off the page.
    Set-Content -LiteralPath (Join-Path $SrcDir 'mark.svg') -NoNewline -Encoding utf8NoBOM -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="96" height="48" viewBox="0 0 96 48">' +
        '<path d="M0 0H96V48H0Z" fill="#1EA01E"/><path d="M0 0H32V48H0Z" fill="#C81EC8"/></svg>')
    # The same with no viewBox, and with one that holds a viewport of its own whose fit and overflow
    # Excel may or may not honour: a square viewBox in a 2 : 1 viewport, and a path that leaves it.
    Set-Content -LiteralPath (Join-Path $SrcDir 'bare.svg') -NoNewline -Encoding utf8NoBOM -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="96" height="48">' +
        '<path d="M0 0H96V48H0Z" fill="#1EA01E"/><path d="M0 0H32V48H0Z" fill="#C81EC8"/></svg>')
    Set-Content -LiteralPath (Join-Path $SrcDir 'nested.svg') -NoNewline -Encoding utf8NoBOM -Value (
        '<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96" viewBox="0 0 96 96">' +
        '<path d="M0 0H96V96H0Z" fill="#1EA01E"/>' +
        '<svg x="8" y="8" width="80" height="24" viewBox="0 0 10 10"><path d="M0 0H10V10H0Z" fill="#C81EC8"/></svg>' +
        '<svg x="8" y="40" width="80" height="24" viewBox="0 0 10 10" preserveAspectRatio="none"><path d="M0 0H10V10H0Z" fill="#DC1E1E"/></svg>' +
        '<svg x="8" y="72" width="20" height="16" viewBox="0 0 10 8" overflow="visible"><path d="M0 0H20V8H0Z" fill="#1E3CDC"/></svg></svg>')
}

function Add-Box {
    param([object] $Sheet, [string] $Name, [double] $Left, [double] $Top, [double] $Width, [double] $Height)

    $shape = $Sheet.Shapes.AddShape($MsoShapeRectangle, $Left, $Top, $Width, $Height)
    $shape.Name = $Name
    $shape.Fill.ForeColor.RGB = 0x808080
    $shape.Line.Visible = $MsoFalse
    $shape
}

function Join-Shapes {
    <# .SYNOPSIS Groups shapes by name and names the group. #>
    param([object] $Sheet, [string[]] $Members, [string] $Name)

    $group = $Sheet.Shapes.Range([object[]] $Members).Group()
    $group.Name = $Name
    $group
}

function New-Pair {
    <#
    .SYNOPSIS
        A 120 x 60 pt picture and a 20 x 60 pt grey box 10 pt to its right, grouped: a 150 x 60 pt
        group whose box says which way the group itself was turned.
    #>
    param([object] $Sheet, [string] $Name, [double] $Left, [double] $Top, [string] $Image = 'quad.png', [scriptblock] $Member = $null)

    $picture = Add-ProbePicture -Sheet $Sheet -Image $Image -Name "$Name picture" -Left $Left -Top $Top -Width 120 -Height 60
    if ($null -ne $Member) { & $Member $picture }
    $box = Add-Box -Sheet $Sheet -Name "$Name box" -Left ($Left + 130) -Top $Top -Width 20 -Height 60
    Join-Shapes -Sheet $Sheet -Members @($picture.Name, $box.Name) -Name $Name
}

function Set-Crop {
    param([object] $Shape, [double[]] $Points)

    $Shape.PictureFormat.CropLeft = $Points[0]
    $Shape.PictureFormat.CropTop = $Points[1]
    $Shape.PictureFormat.CropRight = $Points[2]
    $Shape.PictureFormat.CropBottom = $Points[3]
}

function Write-Placement {
    param([object] $Shape)

    Write-Host ("  {0,-28} {1:N2} x {2:N2} at ({3:N2}, {4:N2}) rot {5} flipH {6} flipV {7}" -f $Shape.Name,
        $Shape.Width, $Shape.Height, $Shape.Left, $Shape.Top, $Shape.Rotation, $Shape.HorizontalFlip, $Shape.VerticalFlip)
}

# ---------------------------------------------------------------------------------------------
# The fixture: one sheet, one page, eight groups and one break
# ---------------------------------------------------------------------------------------------

function Build-Fixture {
    param([object] $Workbook)

    $sheet = $Workbook.Worksheets.Item(1)
    $sheet.Name = 'Groups'

    # Stretched unevenly: ext differs from chExt on one axis only.
    $plain = New-Pair -Sheet $sheet -Name 'Stretched' -Left 20 -Top 20
    $plain.LockAspectRatio = $MsoFalse
    $plain.Width = 225

    $half = New-Pair -Sheet $sheet -Name 'Upside down' -Left 280 -Top 20
    $half.Rotation = 180

    $mirrored = New-Pair -Sheet $sheet -Name 'Mirrored' -Left 20 -Top 110
    $mirrored.Flip($MsoFlipHorizontal)

    $quarter = New-Pair -Sheet $sheet -Name 'Quarter turn' -Left 250 -Top 150
    $quarter.Rotation = 90

    $cropped = New-Pair -Sheet $sheet -Name 'Cropped member' -Left 20 -Top 200 -Member {
        param($p) Set-Crop -Shape $p -Points @(12, 3, 24, 9) }
    $null = $cropped

    # A group in a group; the inner one mirrored top to bottom.
    $inner = New-Pair -Sheet $sheet -Name 'Inner' -Left 20 -Top 290
    $inner.Flip($MsoFlipVertical)
    $edge = Add-Box -Sheet $sheet -Name 'Outer box' -Left 180 -Top 290 -Width 20 -Height 60
    $null = Join-Shapes -Sheet $sheet -Members @($inner.Name, $edge.Name) -Name 'Nested'

    $vector = New-Pair -Sheet $sheet -Name 'Vector' -Left 250 -Top 290 -Image 'mark.svg'
    $null = $vector

    # No right angle: layer 7 has no operator for it.
    $tilted = New-Pair -Sheet $sheet -Name 'Tilted' -Left 40 -Top 400
    $tilted.Rotation = 30

    # A hidden member, and a group cut by a page break.
    $hidden = New-Pair -Sheet $sheet -Name 'Half hidden' -Left 250 -Top 400
    $hidden.GroupItems.Item(1).Visible = $MsoFalse
    $sheet.Rows.Item(40).PageBreak = $XlPageBreakManual
    $breakTop = [double] $sheet.Rows.Item(40).Top
    $null = New-Pair -Sheet $sheet -Name 'Across the break' -Left 60 -Top ($breakTop - 25)

    foreach ($shape in $sheet.Shapes) { Write-Placement -Shape $shape }
}

# ---------------------------------------------------------------------------------------------
# The probes
# ---------------------------------------------------------------------------------------------

# One sheet per composition, each beside an untouched control: what the group states, then what the
# member states. FS-03 OPEN-55.
$Compositions = [ordered] @{
    'plain'          = @{ Group = @{}; Member = @{} }
    'g90'            = @{ Group = @{ Rotation = 90 }; Member = @{} }
    'g270'           = @{ Group = @{ Rotation = 270 }; Member = @{} }
    'gH'             = @{ Group = @{ FlipH = $true }; Member = @{} }
    'gV'             = @{ Group = @{ FlipV = $true }; Member = @{} }
    'm90'            = @{ Group = @{}; Member = @{ Rotation = 90 } }
    'mH'             = @{ Group = @{}; Member = @{ FlipH = $true } }
    'm90-stretch'    = @{ Group = @{ Stretch = 1.5 }; Member = @{ Rotation = 90 } }
    'gH-m90'         = @{ Group = @{ FlipH = $true }; Member = @{ Rotation = 90 } }
    'g90-mH'         = @{ Group = @{ Rotation = 90 }; Member = @{ FlipH = $true } }
    'g90-m90'        = @{ Group = @{ Rotation = 90 }; Member = @{ Rotation = 90 } }
    'gH90-mV'        = @{ Group = @{ FlipH = $true; Rotation = 90 }; Member = @{ FlipV = $true } }
    'g30'            = @{ Group = @{ Rotation = 30 }; Member = @{} }
    'm30-stretch'    = @{ Group = @{ Stretch = 1.5 }; Member = @{ Rotation = 30 } }
    'm60-stretch'    = @{ Group = @{ Stretch = 1.5 }; Member = @{ Rotation = 60 } }
    'm45-stretch'    = @{ Group = @{ Stretch = 1.5 }; Member = @{ Rotation = 45 } }
    'm135-stretch'   = @{ Group = @{ Stretch = 1.5 }; Member = @{ Rotation = 135 } }
}

# The same turns on a picture of its own, anchored by two cells: where the anchor stands.
$Turns = [ordered] @{
    'a90'   = @{ Rotation = 90 }
    'a270'  = @{ Rotation = 270 }
    'a180'  = @{ Rotation = 180 }
    'aH'    = @{ FlipH = $true }
    'aV'    = @{ FlipV = $true }
    'aH90'  = @{ FlipH = $true; Rotation = 90 }
    'aV90'  = @{ FlipV = $true; Rotation = 90 }
    'a30'   = @{ Rotation = 30 }
    'a45'   = @{ Rotation = 45 }
    'a60'   = @{ Rotation = 60 }
    'a120'  = @{ Rotation = 120 }
    'a135'  = @{ Rotation = 135 }
    'a225'  = @{ Rotation = 225 }
    'a300'  = @{ Rotation = 300 }
}

# Turned pictures whose anchor another producer would write as xdr:oneCellAnchor: the start cell and
# the unturned extent.
$OneCell = [ordered] @{
    'one 0'   = @{}
    'one 90'  = @{ Rotation = 90 }
    'one 30'  = @{ Rotation = 30 }
    'one 60'  = @{ Rotation = 60 }
    'one 270' = @{ Rotation = 270 }
}

# Exact half pixels, over a 200-column ramp: 0.25 % is half a column.
$Ties = [ordered] @{
    '40.5-44.5'   = 'l="20250" r="77750"'
    '41.5-45.5'   = 'l="20750" r="77250"'
    '40.0-44.5'   = 'l="20000" r="77750"'
    '40.0-43.5'   = 'l="20000" r="78250"'
    '40.5-45.0'   = 'l="20250" r="77500"'
    '40.0-41.0'   = 'l="20000" r="79500"'
}

$Alphas = [ordered] @{ 'a25' = 'amt="25000"'; 'a50' = 'amt="50000"'; 'a75' = 'amt="75000"'; 'a33' = 'amt="33000"' }

# FS-03 OPEN-60: windows over the 256-column ramp whose edges or widths are exact halves, which mix an
# inset with an outset, and which are exactly one pixel wide.
$Windows = [ordered] @{
    'left 40.5, width 4'      = 'l="15820" r="82618"'
    '40.5-44.5'               = 'l="15820" r="82617"'
    '40.0-44.5'               = 'l="15625" r="82617"'
    '41.5-45.5'               = 'l="16211" r="82227"'
    '41.0-44.5'               = 'l="16016" r="82617"'
    '40.0-41.0'               = 'l="15625" r="83984"'
    'inset 40, outset 25 %'   = 'l="15625" r="-25000"'
    'inset 40.3, outset 25 %' = 'l="15742" r="-25000"'
    'inset 40.6, outset 25 %' = 'l="15859" r="-25000"'
    'outset 25 %, inset 40.4' = 'l="-25000" r="15781"'
}

# FS-03 OPEN-54: a:lum over the ramp, one attribute at a time and then the two together.
$Lums = [ordered] @{
    'b0 c-70'   = 'contrast="-70000"'
    'b0 c-30'   = 'contrast="-30000"'
    'b0 c30'    = 'contrast="30000"'
    'b0 c60'    = 'contrast="60000"'
    'b25 c0'    = 'bright="25000"'
    'b50 c0'    = 'bright="50000"'
    'b-25 c0'   = 'bright="-25000"'
    'b-50 c0'   = 'bright="-50000"'
    'b50 c-70'  = 'bright="50000" contrast="-70000"'
    'b25 c40'   = 'bright="25000" contrast="40000"'
    'b-40 c-20' = 'bright="-40000" contrast="-20000"'
}

# FS-03 §14.1: blip effects beside each other, in both orders where the order could be read, and the two
# that no route of the object model writes. The whole list of effects replaces the a:lum of the save.
$Dim = '<a:lum bright="20000" contrast="-40000"/>'
$Steep = '<a:lum bright="10000" contrast="50000"/>'
$Grey = '<a:grayscl/>'
$Half = '<a:biLevel thresh="50000"/>'
$Low = '<a:biLevel thresh="20000"/>'
$Key = '<a:clrChange><a:clrFrom><a:srgbClr val="640000"/></a:clrFrom><a:clrTo><a:srgbClr val="640000"><a:alpha val="0"/></a:srgbClr></a:clrTo></a:clrChange>'
$KeyDim = '<a:clrChange><a:clrFrom><a:srgbClr val="8A4D4D"/></a:clrFrom><a:clrTo><a:srgbClr val="8A4D4D"><a:alpha val="0"/></a:srgbClr></a:clrTo></a:clrChange>'
$Swap = '<a:clrChange><a:clrFrom><a:srgbClr val="640000"/></a:clrFrom><a:clrTo><a:srgbClr val="0000FF"/></a:clrTo></a:clrChange>'
$Chains = [ordered] @{
    'lum, grey'          = $Dim + $Grey
    'grey, lum'          = $Grey + $Dim
    'lum, two'           = $Steep + $Low
    'two, lum'           = $Low + $Dim
    'lum, grey, two'     = $Steep + $Grey + $Low
    'two, grey, lum'     = $Low + $Grey + $Dim
    'key'                = $Key
    'key, lum'           = $Key + $Dim
    'lum, key'           = $Dim + $Key
    'lum, key of result' = $Dim + $KeyDim
    'swap'               = $Swap
    'swap, grey'         = $Swap + $Grey
    'key, alpha'         = $Key + '<a:alphaModFix amt="50000"/>'
    'alpha, lum'         = '<a:alphaModFix amt="50000"/>' + $Dim
    'alpha replaced'     = '<a:alphaRepl a="50000"/>'
    'duotone'            = '<a:duotone><a:srgbClr val="203040"/><a:srgbClr val="F0E0A0"/></a:duotone>'
    'duotone, lum'       = '<a:duotone><a:srgbClr val="203040"/><a:srgbClr val="F0E0A0"/></a:duotone>' + $Dim
}

# FS-03 OPEN-56: a stated fill rectangle, and tiles away from the identity.
$Fills = [ordered] @{
    'inset'       = '<a:stretch><a:fillRect l="10000" t="20000" r="30000" b="40000"/></a:stretch>'
    'outset'      = '<a:stretch><a:fillRect l="-10000" t="-20000" r="20000" b="0"/></a:stretch>'
    'tile'        = '<a:tile tx="0" ty="0" sx="100000" sy="100000" flip="none" algn="tl"/>'
    'tile half'   = '<a:tile tx="0" ty="0" sx="50000" sy="50000" flip="none" algn="tl"/>'
    'tile centre' = '<a:tile tx="0" ty="0" sx="50000" sy="50000" flip="none" algn="ctr"/>'
    'tile offset' = '<a:tile tx="127000" ty="63500" sx="50000" sy="50000" flip="none" algn="tl"/>'
    'tile flipped' = '<a:tile tx="0" ty="0" sx="50000" sy="50000" flip="xy" algn="tl"/>'
}

# FS-03 §14.1: an xdr:style on a picture, one non-zero reference at a time.
$Reference = { param($l, $f, $e) '<xdr:style><a:lnRef idx="{0}"><a:schemeClr val="accent2"/></a:lnRef><a:fillRef idx="{1}"><a:schemeClr val="accent6"/></a:fillRef><a:effectRef idx="{2}"><a:schemeClr val="accent1"/></a:effectRef><a:fontRef idx="minor"/></xdr:style>' -f $l, $f, $e }
$Styles = [ordered] @{
    'style 000' = & $Reference 0 0 0
    'style 300' = & $Reference 3 0 0
    'style 010' = & $Reference 0 1 0
    'style 003' = & $Reference 0 0 3
}

function Set-Placement {
    param([object] $Shape, [System.Collections.IDictionary] $Placement)

    if ($Placement.Contains('Stretch')) {
        $Shape.LockAspectRatio = $MsoFalse
        $Shape.Width = $Shape.Width * $Placement['Stretch']
    }
    if ($Placement.Contains('FlipH')) { $Shape.Flip($MsoFlipHorizontal) }
    if ($Placement.Contains('FlipV')) { $Shape.Flip($MsoFlipVertical) }
    if ($Placement.Contains('Rotation')) { $Shape.Rotation = $Placement['Rotation'] }
}

function New-Sheet {
    param([object] $Workbook, [string] $Name)

    $last = $Workbook.Worksheets.Item($Workbook.Worksheets.Count)
    $sheet = if ($last.Name -like 'Sheet*') { $last } else { $Workbook.Worksheets.Add([Type]::Missing, $last) }
    $sheet.Name = $Name
    $null = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'control' -Left 30 -Top 40 -Width 120 -Height 60
    $sheet
}

function Build-Compositions {
    param([object] $Workbook)

    foreach ($id in $Compositions.Keys) {
        $sheet = New-Sheet -Workbook $Workbook -Name $id
        $case = $Compositions[$id]
        $group = New-Pair -Sheet $sheet -Name 'subject' -Left 200 -Top 200 -Member {
            param($p) Set-Placement -Shape $p -Placement $case.Member }
        Set-Placement -Shape $group -Placement $case.Group
        Write-Host "sheet $id"
        Write-Placement -Shape $group
        foreach ($member in $group.GroupItems) { Write-Placement -Shape $member }
    }
}

function Build-Turns {
    param([object] $Workbook)

    foreach ($id in $Turns.Keys) {
        $sheet = New-Sheet -Workbook $Workbook -Name $id
        $shape = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'subject' -Left 200 -Top 200 -Width 120 -Height 60
        Set-Placement -Shape $shape -Placement $Turns[$id]
        Write-Host "sheet $id"
        Write-Placement -Shape $shape
        Write-Host ("    from {0} to {1}" -f $shape.TopLeftCell.Address(), $shape.BottomRightCell.Address())
    }
}

function Build-Vectors {
    <# .SYNOPSIS A cropped, a mirrored and a turned SVG picture: are they paths or a raster in the PDF? #>
    param([object] $Workbook)

    $images = [ordered] @{ 'svg-plain' = 'mark.svg'; 'svg-crop' = 'mark.svg'; 'svg-flip' = 'mark.svg'; 'svg-90' = 'mark.svg'
        'svg-stretch' = 'mark.svg'; 'svg-bare' = 'bare.svg'; 'svg-nested' = 'nested.svg' }
    foreach ($id in $images.Keys) {
        $sheet = New-Sheet -Workbook $Workbook -Name $id
        $height = if ($id -in 'svg-stretch', 'svg-bare', 'svg-nested') { 120 } else { 60 }
        $shape = Add-ProbePicture -Sheet $sheet -Image $images[$id] -Name 'subject' -Left 200 -Top 200 -Width 120 -Height $height
        switch ($id) {
            'svg-crop' { $shape.PictureFormat.CropLeft = 18 }
            'svg-flip' { $shape.Flip($MsoFlipHorizontal) }
            'svg-90' { $shape.Rotation = 90 }
        }
        Write-Host "sheet $id"
        Write-Placement -Shape $shape
    }
}

function Build-Shapes {
    <#
    .SYNOPSIS
        Is the rule for turned pictures the rule for every frame? Grey boxes, turned on their own, as a
        member of a stretched group, and as a turned group inside a stretched one.
    #>
    param([object] $Workbook)

    foreach ($id in @('s90', 's60', 's30', 's90-stretch', 's60-stretch', 'n90-stretch', 'n60-stretch')) {
        $sheet = New-Sheet -Workbook $Workbook -Name $id
        $turn = [int] ($id -replace '\D', '')
        $box = Add-Box -Sheet $sheet -Name 'subject box' -Left 200 -Top 200 -Width 120 -Height 60
        $box.Fill.ForeColor.RGB = 0x3C1EDC
        if ($id -like 's*') { $box.Rotation = $turn }
        if ($id -like '*-stretch') {
            $inner = $box
            if ($id -like 'n*') {
                $mate = Add-Box -Sheet $sheet -Name 'mate' -Left 330 -Top 200 -Width 20 -Height 60
                $inner = Join-Shapes -Sheet $sheet -Members @($box.Name, $mate.Name) -Name 'inner'
                $inner.Rotation = $turn
            }
            $edge = Add-Box -Sheet $sheet -Name 'edge' -Left 400 -Top 200 -Width 20 -Height 60
            $group = Join-Shapes -Sheet $sheet -Members @($inner.Name, $edge.Name) -Name 'outer'
            Set-Placement -Shape $group -Placement @{ Stretch = 1.5 }
        }
        Write-Host "sheet $id"
        foreach ($shape in $sheet.Shapes) { Write-Placement -Shape $shape }
    }
}

function Build-Styled {
    <# .SYNOPSIS Pictures given an xdr:style by hand: does the export paint its line, fill or effect? #>
    param([object] $Workbook)

    $sheet = $Workbook.Worksheets.Item(1)
    $top = 40
    foreach ($name in $Styles.Keys) {
        $null = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name $name -Left 60 -Top $top -Width 120 -Height 60
        $top += 100
    }
}

function Add-Styles {
    param([string] $Package)

    $zip = [IO.Compression.ZipFile]::Open($Package, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry('xl/drawings/drawing1.xml')
        $reader = New-Object IO.StreamReader($entry.Open())
        try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        foreach ($name in $Styles.Keys) {
            $at = $xml.IndexOf('</xdr:pic>', $xml.IndexOf('name="' + $name + '"'))
            $xml = $xml.Insert($at, $Styles[$name])
        }
        $entry.Delete()
        $writer = New-Object IO.StreamWriter(
            $zip.CreateEntry('xl/drawings/drawing1.xml').Open(), (New-Object Text.UTF8Encoding($false)))
        try { $writer.Write($xml) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Build-Ramps {
    param([object] $Workbook, [System.Collections.IDictionary] $Cases, [scriptblock] $Token, [string] $Image = 'ramp.png')

    $sheet = $Workbook.Worksheets.Item(1)
    $top = 20
    foreach ($name in $Cases.Keys) {
        $shape = Add-ProbePicture -Sheet $sheet -Image $Image -Name $name -Left 30 -Top $top -Width 256 -Height 20
        & $Token $shape
        $top += 40
    }
}

function Build-Fills {
    param([object] $Workbook)

    $sheet = $Workbook.Worksheets.Item(1)
    $top = 20
    foreach ($name in $Fills.Keys) {
        $null = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name $name -Left 60 -Top $top -Width 200 -Height 60
        $top += 90
    }
}

function Build-OneCell {
    param([object] $Workbook)

    $sheet = $Workbook.Worksheets.Item(1)
    $top = 40
    foreach ($name in $OneCell.Keys) {
        $shape = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name $name -Left 200 -Top $top -Width 120 -Height 60
        Set-Placement -Shape $shape -Placement $OneCell[$name]
        $top += 150
    }
}

function Convert-Anchors {
    <# .SYNOPSIS Rewrites every two-cell anchor of a saved package as a one-cell anchor. #>
    param([string] $Package)

    $zip = [IO.Compression.ZipFile]::Open($Package, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry('xl/drawings/drawing1.xml')
        $reader = New-Object IO.StreamReader($entry.Open())
        try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $xml = [regex]::Replace($xml, '<xdr:twoCellAnchor[^>]*>', '<xdr:oneCellAnchor>')
        $xml = $xml.Replace('</xdr:twoCellAnchor>', '</xdr:oneCellAnchor>')
        $xml = [regex]::Replace($xml, '<xdr:to>.*?</xdr:to>', '<xdr:ext cx="1524000" cy="762000"/>', 'Singleline')
        $entry.Delete()
        $writer = New-Object IO.StreamWriter(
            $zip.CreateEntry('xl/drawings/drawing1.xml').Open(), (New-Object Text.UTF8Encoding($false)))
        try { $writer.Write($xml) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Edit-Drawing {
    <# .SYNOPSIS Rewrites one element of named pictures in a saved package's first drawing part. #>
    param([string] $Package, [System.Collections.IDictionary] $Rewrites, [string] $Element, [string] $As = $Element, [switch] $Whole)

    $zip = [IO.Compression.ZipFile]::Open($Package, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry('xl/drawings/drawing1.xml')
        $reader = New-Object IO.StreamReader($entry.Open())
        try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        foreach ($name in $Rewrites.Keys) {
            $body = if ($Element -eq 'a:stretch') { '<a:stretch>.*?</a:stretch>' } else { '<' + $Element + '[^/]*/>' }
            $pattern = '(name="' + [regex]::Escape($name) + '".*?)' + $body
            $text = if ($Whole) { $Rewrites[$name] } else { '<' + $As + ' ' + $Rewrites[$name] + '/>' }
            $next = ([regex] $pattern).Replace($xml, [System.Text.RegularExpressions.MatchEvaluator] {
                    param($m) $m.Groups[1].Value + $text }, 1)
            if ($next -eq $xml) { Write-Warning "No $Element was rewritten for '$name'." }
            $xml = $next
        }
        $entry.Delete()
        $writer = New-Object IO.StreamWriter(
            $zip.CreateEntry('xl/drawings/drawing1.xml').Open(), (New-Object Text.UTF8Encoding($false)))
        try { $writer.Write($xml) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Save-Workbook {
    param([string] $Path, [scriptblock] $Build, [switch] $KeepIdentity)

    if (Test-Path $Path) { Remove-Item -Force $Path }
    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }
        & $Build $workbook
        $workbook.Worksheets.Item(1).Activate()
        if (-not $KeepIdentity) { $workbook.RemovePersonalInformation = $true }
        $workbook.SaveAs($Path, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }
}

$Probes = [ordered] @{
    'compositions' = { param($w) Build-Compositions -Workbook $w }
    'turns'        = { param($w) Build-Turns -Workbook $w }
    'vectors'      = { param($w) Build-Vectors -Workbook $w }
    'windows'      = { param($w) Build-Ramps -Workbook $w -Cases $Windows -Token { param($s) $s.PictureFormat.CropLeft = 1 } }
    'lum'          = { param($w) Build-Ramps -Workbook $w -Cases $Lums -Token { param($s) $s.PictureFormat.Brightness = 0.6 } }
    'shapes'       = { param($w) Build-Shapes -Workbook $w }
    'styled'       = { param($w) Build-Styled -Workbook $w }
    'onecell'      = { param($w) Build-OneCell -Workbook $w }
    'ties'         = { param($w) Build-Ramps -Workbook $w -Cases $Ties -Image 'ramp200.png' -Token { param($s) $s.PictureFormat.CropLeft = 1 } }
    'alpha'        = { param($w) Build-Ramps -Workbook $w -Cases $Alphas -Token { param($s) $s.PictureFormat.Brightness = 0.6 } }
    'chains'       = { param($w) Build-Ramps -Workbook $w -Cases $Chains -Token { param($s) $s.PictureFormat.Brightness = 0.6 } }
    'fills'        = { param($w) Build-Fills -Workbook $w }
}

function Get-Selected { @($Probes.Keys | Where-Object { -not $Only -or $_ -like "*$Only*" }) }

switch ($Verb) {
    'author' {
        Invoke-Images
        # Saved somewhere neutral, and cleaned of the names Excel stamps into it, before it is
        # copied into the tree.
        $staging = [IO.Path]::GetFullPath($StagingDir)
        if ($staging.StartsWith((Split-Path -Parent $RepoRoot), [StringComparison]::OrdinalIgnoreCase)) {
            throw "-StagingDir is inside the checkout ($staging)."
        }
        New-Item -ItemType Directory -Force -Path $staging, (Split-Path -Parent $FixturePath) | Out-Null
        $saved = Join-Path $staging 'input.xlsx'
        Save-Workbook -Path $saved -KeepIdentity -Build { param($w) Build-Fixture -Workbook $w }
        Clear-Identity -Package $saved
        Copy-Item -LiteralPath $saved -Destination $FixturePath -Force
        Write-Host ("author: {0} bytes, sha256 {1}" -f (Get-Item $FixturePath).Length,
            (Get-FileHash -LiteralPath $FixturePath -Algorithm SHA256).Hash.ToLowerInvariant())
        Export-Markup -Package $FixturePath -Id 'fixture'
    }
    'probe' {
        Invoke-Images
        foreach ($id in (Get-Selected)) {
            Write-Host "probe: $id"
            $book = Join-Path $OutDir "$id.xlsx"
            Save-Workbook -Path $book -Build $Probes[$id]
            if ($id -eq 'windows') { Edit-Drawing -Package $book -Rewrites $Windows -Element 'a:srcRect' }
            if ($id -eq 'lum') { Edit-Drawing -Package $book -Rewrites $Lums -Element 'a:lum' }
            if ($id -eq 'ties') { Edit-Drawing -Package $book -Rewrites $Ties -Element 'a:srcRect' }
            if ($id -eq 'styled') { Add-Styles -Package $book }
            if ($id -eq 'onecell') { Convert-Anchors -Package $book }
            if ($id -eq 'chains') { Edit-Drawing -Package $book -Rewrites $Chains -Element 'a:lum' -Whole }
            if ($id -eq 'fills') { Edit-Drawing -Package $book -Rewrites $Fills -Element 'a:stretch' -Whole }
            if ($id -eq 'alpha') { Edit-Drawing -Package $book -Rewrites $Alphas -Element 'a:lum' -As 'a:alphaModFix' }
            Export-Markup -Package $book -Id $id
        }
    }
    'export' {
        $targets = [ordered] @{}
        if (-not $Only -or 'fixture' -like "*$Only*") { $targets['fixture'] = $FixturePath }
        foreach ($id in (Get-Selected)) { $targets[$id] = Join-Path $OutDir "$id.xlsx" }
        foreach ($id in $targets.Keys) {
            if (-not (Test-Path $targets[$id])) { Write-Warning "No workbook for $id"; continue }
            $pdf = Join-Path $OutDir "$id.pdf"
            if (Test-Path $pdf) { Remove-Item -Force $pdf }
            $excel = $null
            try {
                $excel = New-Excel
                $workbook = $excel.Workbooks.Open($targets[$id], 0, $true, [Type]::Missing, [Type]::Missing,
                    [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
                    [Type]::Missing, [Type]::Missing, $false)
                $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
                $workbook.Close($false)
            }
            finally { Remove-Excel -Excel $excel }
            Write-Host "export: $pdf"
        }
    }
    'read' {
        Import-PdfPig
        foreach ($pdf in (Get-ChildItem $OutDir -Filter '*.pdf' | Where-Object { -not $Only -or $_.BaseName -like "*$Only*" })) {
            Write-Host "=== $($pdf.Name) ==="
            $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf.FullName)
            try {
                for ($number = 1; $number -le $document.NumberOfPages; $number++) {
                    $page = $document.GetPage($number)
                    Write-Host "-- page $number"
                    foreach ($draw in (Get-ImageDraws -Page $page)) {
                        $clip = if ($null -eq $draw.clip) { 'none' }
                        else { '[{0:N2} {1:N2} {2:N2} {3:N2}]' -f $draw.clip[0], $draw.clip[1], $draw.clip[2], $draw.clip[3] }
                        Write-Host ("   {0,-8} cm {1} clip {2}" -f $draw.name, (Format-Matrix -M $draw.ctm), $clip)
                    }
                    foreach ($image in $page.GetImages()) {
                        Write-Host ("   XObject {0} x {1} px {2}" -f $image.WidthInSamples, $image.HeightInSamples,
                            (Get-DictionarySummary -Dictionary $image.ImageDictionary))
                    }
                }
            }
            finally { $document.Dispose() }
        }
    }
}
