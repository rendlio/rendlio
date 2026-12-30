#Requires -Version 7
<#
.SYNOPSIS
    FS-03 §14.1's crop arm — authors `spec/fixtures/IMG/picture-crop` IN DESKTOP EXCEL, and measures
    what Excel's PDF exporter draws for the crops the fixture cannot carry.

.DESCRIPTION
    RE-1298. FS-03 §14.1 states `a:srcRect`'s inverse and the one layout it was measured on: an inset
    on all four sides, pixel-aligned. Layer 7 draws every crop by that inverse, so it also needs to
    know what Excel does where the inverse runs out — a crop leaving no window, a window under one
    source pixel, an outset — and whether the window Excel draws is the exact one. This driver
    produces that reading, in four verbs:

      author  — drives Excel to author the fixture workbook, saves it into `-StagingDir` and copies
                it to `spec/fixtures/IMG/picture-crop/input.xlsx`. Every construct is applied through
                the OBJECT MODEL (`PictureFormat.Crop*`, `Flip`, `Rows.PageBreak`), so the markup is
                Excel's own writer's. The save is the fixture, theme part and all; only the names
                and the folder Excel stamps into it are taken out (`Clear-Identity`).
      probe   — authors the probe workbooks into the output directory. Where the object model will
                not write a crop — a window that sums to nothing, a window narrower than a pixel —
                the saved drawing part's `a:srcRect` is rewritten, since what is asked is what
                Excel's exporter makes of markup another producer could write.
      export  — exports the committed fixture and every probe workbook to PDF under FS-13 §2.2's
                pinned settings.
      read    — walks each PDF's content stream with PdfPig, keeping the CTM and the clip, and
                prints every image draw with the XObject behind it: its pixel size, its quadrant
                samples, and for the ramp raster the red value of every column it kept, which names
                the source columns Excel cropped to.
      census  — reads every workbook under `-CorpusPath` (markup only, no Excel) and prints, for
                each top-level picture with a non-zero `a:srcRect`, how far the window Excel's export
                would snap to sits from the exact one — in source pixels, and in points of the frame
                it is stretched over. Aggregates only: no file name is printed, so the verb is safe
                to run over a confidential population.

    Output other than the fixture goes to `-OutDir` (default `oracle-output/FS-03-picture-crop/`,
    which `.gitignore` keeps out of the tree). The committed evidence is the write-up at
    the unpublished oracle-probe record FS-03-picture-crop; this script exists so its numbers can be
    re-derived instead of trusted.

    The two source rasters are `fs03-pictures.ps1`'s, byte for byte — `quad.png` and `ramp.png` —
    and are built by that driver's own functions, read out of it here rather than restated, so the
    two records' hashes cannot drift apart.

.NOTES
    **`author` is not idempotent and is not meant to be re-run casually.** An Excel save embeds the
    build and the save timestamp, so re-authoring changes the bytes and
    therefore the `spec/excel-verdicts.json` hash, the golden's `sourceSha256` and every census that
    counts desktop-Excel saves. Re-author only to change what the fixture IS.

    **Saved somewhere neutral, then copied in.** Excel stamps the saving directory into
    `xl/workbook.xml` as `x15ac:absPath`, so a workbook saved into a worktree would carry the branch
    directory into a file committed under `spec/` — `fs05-open-1-13.ps1` and `fs03-open-1-mdw.ps1`
    save outside the repository for the same reason. `RemovePersonalInformation` is NOT the way
    out: it drops that wrapper as well, and FS-13 OPEN-26's census holds every desktop save in the
    tree to carrying it.

    Deviates from FS-13 §2 exactly as `fs03-pictures.ps1` does: no oracle VM exists, so this runs
    on the registered-but-not-qualified rig of `docs/ops/oracle-rig.md` and records the Excel build
    instead of pinning a channel. The §2.2 pinned settings ARE applied, verbatim.

    Not a member of `rendlio.sln`: it is a COM driver plus a PdfPig reader.

.PARAMETER Verb
    Which stage to run. `all` runs probe → export → read; `author` is never part of `all`.

.PARAMETER OutDir
    Where the probe workbooks, the exported PDFs and the markup dumps go.

.PARAMETER StagingDir
    Where `author` has Excel save the fixture before it is copied into the tree. Must be outside the
    repository.

.PARAMETER CorpusPath
    The directory `census` reads workbooks from, recursively.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-picture-crop.ps1 -Verb all

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-picture-crop.ps1 -Verb census -CorpusPath C:\rendlio-store\corpus\confidential
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'probe', 'export', 'read', 'census', 'all')]
    [string] $Verb = 'all',
    [string] $OutDir = '',
    [string] $StagingDir = 'C:\rendlio-oracle\FS-03-picture-crop',
    [string] $CorpusPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot 'oracle-output/FS-03-picture-crop' }
$SrcDir = Join-Path $OutDir 'src'
$FixtureDir = Join-Path $RepoRoot 'spec/fixtures/IMG/picture-crop'
$FixturePath = Join-Path $FixtureDir 'input.xlsx'

# --- FS-13 §2.2 pinned settings, and the SaveAs / ExportAsFixedFormat constants.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51
$XlPageBreakManual = -4135
$MsoFlipHorizontal = 0
$MsoFalse = 0
$MsoTrue = -1

$script:OwnExcel = 0

# The raster builders, the Excel lifecycle and the PdfPig reader are fs03-pictures.ps1's own. Its
# function definitions are read off its syntax tree and defined here; nothing else in it runs.
$picturesDriver = Join-Path $PSScriptRoot 'fs03-pictures.ps1'
$syntax = [System.Management.Automation.Language.Parser]::ParseFile($picturesDriver, [ref] $null, [ref] $null)
$borrowed = @(
    'New-Excel', 'Remove-Excel', 'Clear-Identity', 'Get-Crc32', 'New-PngChunk', 'Get-ZlibBytes', 'Write-Png',
    'New-QuadScanlines', 'New-ChannelRampScanlines', 'Add-ProbePicture', 'Export-Markup',
    'Import-PdfPig', 'Get-OperationValue', 'Get-ImageDraws', 'Format-Matrix', 'Get-MatrixReading',
    'Get-DictionarySummary', 'Get-QuadrantSamples')
foreach ($definition in $syntax.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ($borrowed -contains $definition.Name) { . ([scriptblock]::Create($definition.Extent.Text)) }
}
foreach ($name in $borrowed) {
    if (-not (Get-Command -Name $name -CommandType Function -ErrorAction SilentlyContinue)) {
        throw "fs03-pictures.ps1 no longer defines $name, which this driver borrows."
    }
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# ---------------------------------------------------------------------------------------------
# The probe matrix — one entry per question, each answered by one picture
# ---------------------------------------------------------------------------------------------

# `crops.xlsx`: the orientation raster under the four crops the record reads. `inset` is RE-1241's
# own crop (12/3/24/9 pt against the 48 x 24 pt original), re-taken on this build; `outset` grows
# the frame past the raster; the last two are written by hand because the object model clamps a
# crop before it can leave nothing (measured: CropRight 30 beside CropLeft 30 reads back 14.4).
$CropProbes = [ordered] @{
    'control'        = @{ Ui = $null; Markup = $null }
    'inset'          = @{ Ui = @(12, 3, 24, 9); Markup = $null }
    'outset'         = @{ Ui = @(-12, -6, 0, 0); Markup = $null }
    'all-negative'   = @{ Ui = @(1, 0, 0, 0); Markup = 'l="-50000" t="-50000" r="-50000" b="-50000"' }
    'no-window-x100' = @{ Ui = @(1, 0, 0, 0); Markup = 'l="62500" r="37500"' }
    'no-window-x120' = @{ Ui = @(1, 0, 0, 0); Markup = 'l="62500" r="57500"' }
    'no-window-y100' = @{ Ui = @(0, 1, 0, 0); Markup = 't="62500" b="37500"' }
    'window-y0.16px' = @{ Ui = @(0, 1, 0, 0); Markup = 't="62500" b="37000"' }
}

# `columns.xlsx`: the 256-column ramp, whose row 0 is red = x, cropped horizontally to windows whose
# edges fall between pixels. The kept columns' red values ARE the source columns Excel kept.
# Name: the window [l x 256, (1 - r) x 256) in source pixels.
$ColumnProbes = [ordered] @{
    '40.00-44.80' = 'l="15625" r="82500"'
    '40.30-44.70' = 'l="15742" r="82539"'
    '40.60-44.40' = 'l="15859" r="82656"'
    '40.00-40.48' = 'l="15625" r="84188"'
    '40.00-40.52' = 'l="15625" r="84172"'
    '40.30-40.70' = 'l="15742" r="84102"'
    '40.45-40.55' = 'l="15801" r="84160"'
    '40.00-40.60' = 'l="15625" r="84141"'
    '40.00-40.75' = 'l="15625" r="84082"'
    '40.00-40.90' = 'l="15625" r="84023"'
    '40.00-40.99' = 'l="15625" r="83988"'
    '40.00-41.00' = 'l="15625" r="83984"'
    '40.00-41.01' = 'l="15625" r="83980"'
    '40.00-41.10' = 'l="15625" r="83945"'
    '40.00-41.45' = 'l="15625" r="83809"'
    '40.00-41.50' = 'l="15625" r="83789"'
    '40.00-41.55' = 'l="15625" r="83770"'
    '40.00-42.50' = 'l="15625" r="83398"'
}

function Invoke-Images {
    New-Item -ItemType Directory -Force -Path $SrcDir | Out-Null
    Write-Png -Path (Join-Path $SrcDir 'quad.png') -Width 64 -Height 32 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-QuadScanlines -Width 64 -Height 32)
    Write-Png -Path (Join-Path $SrcDir 'ramp.png') -Width 256 -Height 3 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-ChannelRampScanlines)
    foreach ($file in (Get-ChildItem $SrcDir -File | Sort-Object Name)) {
        $sha = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host ("  {0,-10} {1,5} bytes  {2}" -f $file.Name, $file.Length, $sha)
    }
}

function Set-Crop {
    param([object] $Shape, [double[]] $Points)

    $Shape.PictureFormat.CropLeft = $Points[0]
    $Shape.PictureFormat.CropTop = $Points[1]
    $Shape.PictureFormat.CropRight = $Points[2]
    $Shape.PictureFormat.CropBottom = $Points[3]
}

function Write-Shape {
    param([object] $Shape)

    Write-Host ("  {0,-16} crop L/T/R/B {1} {2} {3} {4}; frame {5} x {6} at ({7}, {8}); rotation {9}; flipH {10}" -f `
            $Shape.Name, $Shape.PictureFormat.CropLeft, $Shape.PictureFormat.CropTop,
        $Shape.PictureFormat.CropRight, $Shape.PictureFormat.CropBottom,
        $Shape.Width, $Shape.Height, $Shape.Left, $Shape.Top, $Shape.Rotation, $Shape.HorizontalFlip)
}

function Set-SourceRectangles {
    <#
    .SYNOPSIS
        Rewrites named pictures' `a:srcRect` in a saved package's first drawing part.
    .DESCRIPTION
        Each picture was given a token crop through the object model first, so Excel wrote an
        `a:srcRect` element for the rewrite to replace — the rest of the markup stays Excel's.
    #>
    param([string] $Package, [System.Collections.IDictionary] $Rewrites)

    $zip = [IO.Compression.ZipFile]::Open($Package, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry('xl/drawings/drawing1.xml')
        $reader = New-Object IO.StreamReader($entry.Open())
        try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }

        foreach ($name in $Rewrites.Keys) {
            $pattern = '(name="' + [regex]::Escape($name) + '".*?)<a:srcRect[^/]*/>'
            $next = [regex]::Replace($xml, $pattern,
                { param($m) $m.Groups[1].Value + '<a:srcRect ' + $Rewrites[$name] + '/>' }, 'Singleline')
            if ($next -eq $xml) { throw "No a:srcRect was rewritten for '$name'." }
            $xml = $next
        }

        $entry.Delete()
        $writer = New-Object IO.StreamWriter(
            $zip.CreateEntry('xl/drawings/drawing1.xml').Open(), (New-Object Text.UTF8Encoding($false)))
        try { $writer.Write($xml) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

# ---------------------------------------------------------------------------------------------
# The fixture
# ---------------------------------------------------------------------------------------------

function Invoke-Author {
    <#
    .SYNOPSIS
        The fixture: one sheet, five pictures of `quad.png`, a manual row break.
    .DESCRIPTION
        | name              | asked of the object model                                  |
        |-------------------|------------------------------------------------------------|
        | `Control`         | nothing                                                    |
        | `Inset crop`      | `Crop*` = 12/3/24/9 pt — RE-1241's own crop                |
        | `Outset crop`     | `CropLeft` = -12, `CropTop` = -6 — the frame grows          |
        | `Flipped crop`    | the inset crop, then `Flip(msoFlipHorizontal)`             |
        | `Straddling crop` | `CropLeft` = 12, `CropTop` = `CropBottom` = 3, over a break |

        Every crop is pixel-aligned on the 64 x 32 source — 12 pt of a 48 pt original is 16 pixels —
        so the window Excel's exporter re-encodes and the window §14.1's inverse recovers are the
        same pixels, and the fixture is evidence for the inverse rather than for the snapping the
        probe verbs measure separately.
    #>
    Invoke-Images
    # The checkout's root is the engine folder's parent: a staging directory beside `rendlio/` would
    # stamp the checkout's path just as surely as one inside it.
    $staging = [IO.Path]::GetFullPath($StagingDir)
    $checkout = Split-Path -Parent $RepoRoot
    if ($staging.StartsWith($checkout, [StringComparison]::OrdinalIgnoreCase)) {
        throw ("-StagingDir is inside the checkout ($staging). Excel stamps the saving directory " +
            'into xl/workbook.xml; save to a neutral directory and let this verb copy the file in.')
    }
    New-Item -ItemType Directory -Force -Path $staging, $FixtureDir | Out-Null
    $saved = Join-Path $staging 'input.xlsx'
    if (Test-Path $saved) { Remove-Item -Force $saved }

    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'Crop'
        $sheet.Range('A1').Value2 = 'Cropped pictures'

        $control = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'Control' -Left 30 -Top 40 -Width 120 -Height 60

        $inset = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'Inset crop' -Left 220 -Top 40 -Width 120 -Height 60
        Set-Crop -Shape $inset -Points @(12, 3, 24, 9)

        $outset = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'Outset crop' -Left 30 -Top 160 -Width 120 -Height 60
        Set-Crop -Shape $outset -Points @(-12, -6, 0, 0)

        $flipped = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'Flipped crop' -Left 220 -Top 160 -Width 120 -Height 60
        Set-Crop -Shape $flipped -Points @(12, 3, 24, 9)
        $flipped.Flip($MsoFlipHorizontal)

        # A manual break above row 20, and a crop whose frame starts 17.5 pt above it and ends
        # 27.5 pt below: the frame is cut unevenly, so a clip that split it in half is wrong.
        $sheet.Rows.Item(20).PageBreak = $XlPageBreakManual
        $breakTop = [double] $sheet.Rows.Item(20).Top
        $straddling = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'Straddling crop' `
            -Left 120 -Top ($breakTop - 25) -Width 120 -Height 60
        Set-Crop -Shape $straddling -Points @(12, 3, 0, 3)

        Write-Host "  row 20 top: $breakTop pt"
        foreach ($shape in @($control, $inset, $outset, $flipped, $straddling)) { Write-Shape -Shape $shape }

        $workbook.SaveAs($saved, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    Clear-Identity -Package $saved
    Copy-Item -LiteralPath $saved -Destination $FixturePath -Force
    $sha = (Get-FileHash -LiteralPath $FixturePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "author: $FixturePath ($((Get-Item $FixturePath).Length) bytes, sha256 $sha)"
    Export-Markup -Package $FixturePath -Id 'fixture'
}

# ---------------------------------------------------------------------------------------------
# The probes
# ---------------------------------------------------------------------------------------------

function Invoke-Probe {
    Invoke-Images

    # --- crops.xlsx: the orientation raster.
    $book = Join-Path $OutDir 'crops.xlsx'
    if (Test-Path $book) { Remove-Item -Force $book }
    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Range('A1').Value2 = 'FS-03 probe: crops'
        $top = 40
        foreach ($name in $CropProbes.Keys) {
            $shape = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name $name -Left 60 -Top $top -Width 120 -Height 60
            if ($null -ne $CropProbes[$name].Ui) { Set-Crop -Shape $shape -Points $CropProbes[$name].Ui }
            Write-Shape -Shape $shape
            $top += 90
        }
        $workbook.RemovePersonalInformation = $true
        $workbook.SaveAs($book, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    $rewrites = [ordered] @{}
    foreach ($name in $CropProbes.Keys) {
        if ($CropProbes[$name].Markup) { $rewrites[$name] = $CropProbes[$name].Markup }
    }
    Set-SourceRectangles -Package $book -Rewrites $rewrites
    Export-Markup -Package $book -Id 'crops'

    # --- columns.xlsx: the ramp.
    $book = Join-Path $OutDir 'columns.xlsx'
    if (Test-Path $book) { Remove-Item -Force $book }
    $excel = $null
    try {
        $excel = New-Excel
        $workbook = $excel.Workbooks.Add()
        while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Range('A1').Value2 = 'FS-03 probe: crop windows between pixels'
        $top = 30
        foreach ($name in $ColumnProbes.Keys) {
            $shape = Add-ProbePicture -Sheet $sheet -Image 'ramp.png' -Name $name -Left 30 -Top $top -Width 200 -Height 20
            $shape.PictureFormat.CropLeft = 1
            $top += 40
        }
        $workbook.RemovePersonalInformation = $true
        $workbook.SaveAs($book, $XlOpenXMLWorkbook)
        $workbook.Close($false)
    }
    finally { Remove-Excel -Excel $excel }

    Set-SourceRectangles -Package $book -Rewrites $ColumnProbes
    Export-Markup -Package $book -Id 'columns'
}

# ---------------------------------------------------------------------------------------------
# Export and read
# ---------------------------------------------------------------------------------------------

function Get-Targets {
    $targets = [ordered] @{ 'fixture' = $FixturePath }
    foreach ($id in @('crops', 'columns')) { $targets[$id] = Join-Path $OutDir "$id.xlsx" }
    $targets
}

function Invoke-Export {
    $targets = Get-Targets
    foreach ($id in $targets.Keys) {
        $book = $targets[$id]
        if (-not (Test-Path $book)) { throw "No workbook at $book (run -Verb probe, or author the fixture)." }
        $pdf = Join-Path $OutDir "$id.pdf"
        if (Test-Path $pdf) { Remove-Item -Force $pdf }

        $excel = $null
        try {
            $excel = New-Excel
            # FS-13 §2.2's Open arguments, positionally — IDispatch has no named ones (ADR-013).
            $workbook = $excel.Workbooks.Open($book, 0, $true, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, [Type]::Missing, $false)
            foreach ($shape in $workbook.Worksheets.Item(1).Shapes) { Write-Shape -Shape $shape }
            $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
            Write-Host ("  {0}: {1} page(s)" -f $id, $workbook.Worksheets.Item(1).PageSetup.Pages.Count)
            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }
        Write-Host "export: $pdf"
    }
}

function Get-RowZeroReds {
    <#
    .SYNOPSIS
        The red component of every column of row 0 of a decoded image — for the ramp, the source
        column each kept column came from.
    #>
    param([object] $Image)

    $memory = [Memory[byte]]::Empty
    if (-not $Image.TryGetBytesAsMemory([ref] $memory)) { return '(undecodable)' }
    $bytes = $memory.ToArray()
    $width = $Image.WidthInSamples
    $components = [int] ($bytes.Length / ($width * $Image.HeightInSamples))
    (@(for ($x = 0; $x -lt $width; $x++) { $bytes[$x * $components] }) -join ' ')
}

function Invoke-Read {
    Import-PdfPig
    $targets = Get-Targets
    foreach ($id in $targets.Keys) {
        $pdf = Join-Path $OutDir "$id.pdf"
        if (-not (Test-Path $pdf)) { throw "No exported PDF at $pdf (run -Verb export first)." }
        Write-Host ''
        Write-Host "=== $id.pdf ==="
        $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf)
        try {
            for ($number = 1; $number -le $document.NumberOfPages; $number++) {
                $page = $document.GetPage($number)
                Write-Host ("-- page {0}  {1:N1} x {2:N1} pt  images={3}" -f $number, $page.Width, $page.Height, $page.NumberOfImages)
                foreach ($draw in (Get-ImageDraws -Page $page)) {
                    $reading = Get-MatrixReading -M $draw.ctm
                    $clipText = if ($null -eq $draw.clip) { 'none' }
                    else { '[{0:N2} {1:N2} {2:N2} {3:N2}]' -f $draw.clip[0], $draw.clip[1], $draw.clip[2], $draw.clip[3] }
                    Write-Host ("   Do {0,-8} cm {1}" -f $draw.name, (Format-Matrix -M $draw.ctm))
                    Write-Host ("      placed {0} x {1} pt at ({2}, {3}); mirrored {4}; clip {5}" -f `
                            $reading.placedWidthPt, $reading.placedHeightPt, $reading.originX, $reading.originY,
                        $reading.mirrored, $clipText)
                }
                foreach ($image in $page.GetImages()) {
                    Write-Host ("   XObject {0} x {1} px  {2}" -f $image.WidthInSamples, $image.HeightInSamples,
                        (Get-DictionarySummary -Dictionary $image.ImageDictionary))
                    if ($image.WidthInSamples -ge 2 -and $image.HeightInSamples -ge 2) {
                        Write-Host ("      quadrants {0}" -f (Get-QuadrantSamples -Image $image))
                    }
                    if ($image.HeightInSamples -eq 3) {
                        Write-Host ("      row 0 red {0}" -f (Get-RowZeroReds -Image $image))
                    }
                }
            }
        }
        finally { $document.Dispose() }
    }
}

# ---------------------------------------------------------------------------------------------
# Census — how far the snapped window sits from the exact one, on real files
# ---------------------------------------------------------------------------------------------

function Get-PixelBounds {
    <#
    .SYNOPSIS
        A PNG's or a baseline/progressive JPEG's pixel width and height from its header, or $null.
    #>
    param([byte[]] $Bytes)

    if ($Bytes.Length -ge 24 -and $Bytes[0] -eq 0x89 -and $Bytes[1] -eq 0x50) {
        $width = ([int] $Bytes[16] -shl 24) -bor ([int] $Bytes[17] -shl 16) -bor ([int] $Bytes[18] -shl 8) -bor $Bytes[19]
        $height = ([int] $Bytes[20] -shl 24) -bor ([int] $Bytes[21] -shl 16) -bor ([int] $Bytes[22] -shl 8) -bor $Bytes[23]
        return , @($width, $height)
    }

    if ($Bytes.Length -ge 4 -and $Bytes[0] -eq 0xFF -and $Bytes[1] -eq 0xD8) {
        $at = 2
        while ($at + 9 -lt $Bytes.Length) {
            if ($Bytes[$at] -ne 0xFF) { $at++; continue }
            $marker = $Bytes[$at + 1]
            if ($marker -in 0xC0, 0xC1, 0xC2) {
                $height = ([int] $Bytes[$at + 5] -shl 8) -bor $Bytes[$at + 6]
                $width = ([int] $Bytes[$at + 7] -shl 8) -bor $Bytes[$at + 8]
                return , @($width, $height)
            }
            if ($marker -eq 0xD8 -or $marker -eq 0x01 -or ($marker -ge 0xD0 -and $marker -le 0xD7)) { $at += 2; continue }
            $at += 2 + (([int] $Bytes[$at + 2] -shl 8) -bor $Bytes[$at + 3])
        }
    }

    $null
}

function Read-ZipEntry {
    param([object] $Zip, [string] $Name)

    $entry = $Zip.GetEntry($Name)
    if ($null -eq $entry) { return $null }
    $stream = $entry.Open()
    try {
        $memory = New-Object IO.MemoryStream
        $stream.CopyTo($memory)
        , $memory.ToArray()
    }
    finally { $stream.Dispose() }
}

function Invoke-Census {
    if (-not $CorpusPath -or -not (Test-Path $CorpusPath)) { throw 'census needs -CorpusPath, an existing directory of workbooks.' }

    $a = 'http://schemas.openxmlformats.org/drawingml/2006/main'
    $xdr = 'http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing'
    $r = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'

    $books = @(Get-ChildItem -Recurse -File -Path $CorpusPath -Include *.xlsx, *.xlsm)
    $withCrop = 0
    $rows = New-Object 'System.Collections.Generic.List[object]'
    foreach ($book in $books) {
        $zip = [IO.Compression.ZipFile]::OpenRead($book.FullName)
        try {
            $before = $rows.Count
            foreach ($part in @($zip.Entries | Where-Object { $_.FullName -match '^xl/drawings/drawing\d+\.xml$' })) {
                $rels = @{}
                $relsName = 'xl/drawings/_rels/' + [IO.Path]::GetFileName($part.FullName) + '.rels'
                $relsBytes = Read-ZipEntry -Zip $zip -Name $relsName
                if ($null -ne $relsBytes) {
                    $relsXml = [xml] [Text.Encoding]::UTF8.GetString($relsBytes)
                    foreach ($rel in $relsXml.Relationships.Relationship) {
                        $rels[$rel.Id] = ('xl/drawings/' + $rel.Target) -replace '^xl/drawings/\.\./', 'xl/'
                    }
                }

                $doc = [xml] [Text.Encoding]::UTF8.GetString((Read-ZipEntry -Zip $zip -Name $part.FullName))
                $ns = New-Object Xml.XmlNamespaceManager($doc.NameTable)
                $ns.AddNamespace('a', $a); $ns.AddNamespace('xdr', $xdr); $ns.AddNamespace('r', $r)

                # Top-level pictures only: a grouped one is not drawn by layer 7 at all.
                foreach ($pic in @($doc.SelectNodes('/xdr:wsDr/*/xdr:pic', $ns))) {
                    $src = $pic.SelectSingleNode('xdr:blipFill/a:srcRect', $ns)
                    if ($null -eq $src) { continue }
                    $sides = @(foreach ($side in 'l', 't', 'r', 'b') { if ($src.HasAttribute($side)) { [long] $src.GetAttribute($side) } else { 0L } })
                    if (@($sides | Where-Object { $_ -ne 0 }).Count -eq 0) { continue }

                    $blip = $pic.SelectSingleNode('xdr:blipFill/a:blip', $ns)
                    if ($null -eq $blip) { continue }
                    $embed = $blip.GetAttribute('embed', $r)
                    $bounds = $null
                    if ($rels.ContainsKey($embed)) {
                        $payload = Read-ZipEntry -Zip $zip -Name $rels[$embed]
                        if ($null -ne $payload) { $bounds = Get-PixelBounds -Bytes $payload }
                    }
                    $ext = $pic.SelectSingleNode('xdr:spPr/a:xfrm/a:ext', $ns)
                    if ($null -eq $bounds -or $null -eq $ext) { continue }

                    $rows.Add([pscustomobject] @{
                            Sides = $sides
                            Width = $bounds[0]; Height = $bounds[1]
                            FrameW = [long] $ext.GetAttribute('cx') / 12700.0
                            FrameH = [long] $ext.GetAttribute('cy') / 12700.0
                        })
                }
            }
            if ($rows.Count -gt $before) { $withCrop++ }
        }
        finally { $zip.Dispose() }
    }

    Write-Host ("{0} workbooks; {1} top-level pictures with a non-zero a:srcRect, in {2} of them" -f $books.Count, $rows.Count, $withCrop)
    $worst = 0.0
    $all = New-Object 'System.Collections.Generic.List[double]'
    foreach ($row in $rows) {
        $axes = @(
            @{ Low = $row.Sides[0]; High = $row.Sides[2]; Pixels = $row.Width; Frame = $row.FrameW; Name = 'x' },
            @{ Low = $row.Sides[1]; High = $row.Sides[3]; Pixels = $row.Height; Frame = $row.FrameH; Name = 'y' })
        $line = @()
        foreach ($axis in $axes) {
            $first = $axis.Low / 100000.0 * $axis.Pixels
            $width = (100000.0 - $axis.Low - $axis.High) / 100000.0 * $axis.Pixels
            $kind = if ($axis.Low -ge 0 -and $axis.High -ge 0) { 'inset' } elseif ($axis.Low -le 0 -and $axis.High -le 0) { 'outset' } else { 'mixed' }
            if ($kind -ne 'inset' -or $width -le 0) { $line += ('{0}: {1}' -f $axis.Name, $kind); continue }
            $snapFirst = [Math]::Floor($first + 0.5)
            $snapCount = [Math]::Floor($width + 0.5)
            $errPixels = [Math]::Max([Math]::Abs($snapFirst - $first), [Math]::Abs(($snapFirst + $snapCount) - ($first + $width)))
            $errPoints = $errPixels * $axis.Frame / $width
            $all.Add($errPoints)
            $worst = [Math]::Max($worst, $errPoints)
            $line += ('{0}: inset, window {1:0.###} px of {2}, snapped edge moves {3:0.###} px = {4:0.###} pt' -f $axis.Name, $width, $axis.Pixels, $errPixels, $errPoints)
        }
        Write-Host ('  ' + ($line -join '; '))
    }
    Write-Host ("worst inset edge movement at its frame's scale: {0:0.###} pt over {1} inset axes" -f $worst, $all.Count)
}

if ($Verb -eq 'census') { Invoke-Census; return }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -eq 'author') { Invoke-Author }
if ($Verb -in @('probe', 'all')) { Invoke-Probe }
if ($Verb -in @('export', 'all')) { Invoke-Export }
if ($Verb -in @('read', 'all')) { Invoke-Read }
