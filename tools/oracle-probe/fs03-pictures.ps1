#Requires -Version 7
<#
.SYNOPSIS
    FS-03 §14 / FS-01 §2.1 / FS-07 §6 oracle probe — what desktop Excel's PDF exporter does with a
    transformed, flagged or awkwardly-placed picture, and with the raster formats behind one.

.DESCRIPTION
    RE-1241. FS-03 §14 states the anchor → rectangle maths and nothing else about a picture, so the
    layout front reads `a:xfrm/@rot`, `@flipH/@flipV`, `a:srcRect`, `a:alphaModFix`, the recolour
    effects, `clientData/@fPrintsWithSheet` and `cNvPr/@hidden` and has no rule to apply to any of
    them. This driver produces the reading those rules are written from, in four verbs:

      images  — writes the source rasters into `src/`, byte by byte, from this file. No encoder
                runs for the PNGs and the GIF: a picture produced by a library moves when the
                library moves, and the record's hashes have to be reproducible. The two JPEGs are
                the exception and say so at their builders.
      author  — drives Excel over COM to place those rasters and apply each construct through the
                OBJECT MODEL (`.Rotation`, `.Flip`, `.PictureFormat.*`, `.Visible`, `.PrintObject`),
                so the markup under test is Excel's own writer's rather than ours. Saves each
                workbook and dumps the drawing part it wrote.
      export  — exports each workbook to PDF under FS-13 §2.2's pinned settings, and reads
                `PageSetup.Pages.Count` per worksheet in the same apartment call (§2.2's 2026-11-27
                amendment), because that per-sheet number exists only while the workbook is open.
      read    — walks each PDF's content stream with PdfPig, maintaining the CTM stack, and prints
                the full matrix every image XObject is drawn under together with that XObject's
                dictionary and its decoded samples. The matrix is the whole question for rotation
                and flip: a bounding box cannot tell a rotated raster from a pre-rotated one.

    Output goes to `oracle-output/FS-03-pictures/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the write-up at
    the unpublished oracle-probe record FS-03-pictures; this script exists so its numbers can be
    re-derived instead of trusted.

    No verb reads a committed fixture, and none writes one. Every workbook is AUTHORED by Excel,
    because the question is what Excel's own writer emits and its own exporter draws — an in-tree
    workbook is not Excel evidence whatever it contains.

.NOTES
    Deviates from FS-13 §2 exactly as `fs04-sparklines.ps1` does: no oracle VM exists, so this runs
    on the registered-but-not-qualified rig of `docs/ops/oracle-rig.md` and records the Excel build
    instead of pinning a channel. The §2.2 pinned settings ARE applied, verbatim.

    Not a member of `rendlio.sln`: it is a COM driver plus a PdfPig reader, and the numbers in the
    write-up were produced by this script rather than by a C# port of it.

.PARAMETER Verb
    Which stage to run. `all` runs images → author → export → read in order.

.PARAMETER Filter
    Restrict `author`/`export`/`read` to workbooks whose id contains this substring.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-pictures.ps1 -Verb all
#>
[CmdletBinding()]
param(
    [ValidateSet('images', 'author', 'export', 'read', 'all')]
    [string] $Verb = 'all',
    [string] $Filter = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-03-pictures'
$SrcDir = Join-Path $OutDir 'src'

# --- FS-13 §2.2 pinned settings, and the ExportAsFixedFormat / Workbooks.Open argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# MsoPictureColorType / MsoFlipCmd. Printed back out of the markup by `author`, so the mapping in
# the record is measured rather than remembered.
$MsoPictureAutomatic = 1
$MsoPictureGrayscale = 2
$MsoPictureBlackAndWhite = 3
$MsoPictureWatermark = 4
$MsoFlipHorizontal = 0
$MsoFlipVertical = 1

$script:OwnExcel = 0

# ---------------------------------------------------------------------------------------------
# Excel lifecycle
# ---------------------------------------------------------------------------------------------

function New-Excel {
    if (-not ('OracleProbe.Window' -as [type])) {
        Add-Type -Namespace OracleProbe -Name Window -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable

    # The number of the process behind THIS instance, read off its own window: the one process
    # Remove-Excel may end. A list of the Excels that ran before is not enough, because the operator
    # may open one while this driver runs.
    [uint32] $process = 0
    [void] [OracleProbe.Window]::GetWindowThreadProcessId([IntPtr] $excel.Hwnd, [ref] $process)
    $script:OwnExcel = [int] $process
    Write-Host "Excel $($excel.Version) build $($excel.Build), process $process"
    $excel
}

function Remove-Excel {
    param([object] $Excel)

    if ($null -eq $Excel) { return }
    try { $Excel.Quit() } catch { }
    try { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Excel) } catch { }
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()

    # Only the process New-Excel started may be ended, by its number, and only while it is still an
    # EXCEL. Leaking one hidden Excel is an annoyance; ending the operator's open spreadsheet is not.
    if ($script:OwnExcel -le 0) { return }
    $own = Get-Process -Id $script:OwnExcel -ErrorAction SilentlyContinue
    if ($null -ne $own -and $own.ProcessName -eq 'EXCEL') {
        try { $own | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue } catch { }
        try { if (-not $own.HasExited) { $own | Stop-Process -Force -ErrorAction SilentlyContinue } } catch { }
    }
    $script:OwnExcel = 0
}

function Clear-Identity {
    <#
    .SYNOPSIS
        Takes the names Excel stamps into a saved workbook out of it, before it is copied anywhere.
    .DESCRIPTION
        Excel writes the machine's user name into `docProps/core.xml` as creator and last editor, a
        company and a manager into `docProps/app.xml` where the account has them, and the folder of the
        save into `xl/workbook.xml` (`x15ac:absPath`). A committed workbook is public, so the two names
        become `Rendlio`, the company and the manager are emptied, and so is the folder. The
        `mc:AlternateContent` around the folder stays: it is what a desktop save looks like, and the
        fixture census reads it. Every other part is copied as Excel wrote it.
    #>
    param([string] $Package)

    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $rules = @{
        'docProps/core.xml' = @(
            , @('(<dc:creator>)[^<]*(</dc:creator>)', '${1}Rendlio${2}')
            , @('(<cp:lastModifiedBy>)[^<]*(</cp:lastModifiedBy>)', '${1}Rendlio${2}'))
        'docProps/app.xml'  = @(
            , @('(<Company>)[^<]*(</Company>)', '${1}${2}')
            , @('(<Manager>)[^<]*(</Manager>)', '${1}${2}'))
        'xl/workbook.xml'   = @(, @('(<x15ac:absPath url=")[^"]*(")', '${1}${2}'))
    }

    $clean = "$Package.clean"
    $source = [IO.Compression.ZipFile]::OpenRead($Package)
    $target = [IO.Compression.ZipFile]::Open($clean, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $source.Entries) {
            $memory = New-Object IO.MemoryStream
            $stream = $entry.Open()
            try { $stream.CopyTo($memory) } finally { $stream.Dispose() }
            $bytes = $memory.ToArray()
            if ($rules.ContainsKey($entry.FullName)) {
                $text = [Text.Encoding]::UTF8.GetString($bytes)
                foreach ($rule in $rules[$entry.FullName]) { $text = [regex]::Replace($text, $rule[0], $rule[1]) }
                $bytes = [Text.Encoding]::UTF8.GetBytes($text)
            }
            $written = $target.CreateEntry($entry.FullName, [IO.Compression.CompressionLevel]::Optimal)
            $written.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $stream = $written.Open()
            try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
        }
    }
    finally {
        $target.Dispose()
        $source.Dispose()
    }
    Move-Item -LiteralPath $clean -Destination $Package -Force
}

# ---------------------------------------------------------------------------------------------
# Raster builders — hand-written bytes, no encoder
# ---------------------------------------------------------------------------------------------

function Get-Crc32 {
    <#
    .SYNOPSIS
        PNG's CRC-32 (ISO 3309 / ITU-T V.42), reflected, polynomial 0xEDB88320.
    #>
    param([byte[]] $Bytes)

    if (-not (Test-Path 'variable:script:CrcTable')) {
        $script:CrcTable = New-Object 'uint32[]' 256
        for ($n = 0; $n -lt 256; $n++) {
            [uint32] $c = $n
            for ($k = 0; $k -lt 8; $k++) {
                if ($c -band 1) { $c = 0xEDB88320u -bxor ($c -shr 1) } else { $c = $c -shr 1 }
            }
            $script:CrcTable[$n] = $c
        }
    }

    [uint32] $crc = 0xFFFFFFFFu
    foreach ($b in $Bytes) {
        $crc = $script:CrcTable[(($crc -bxor $b) -band 0xFF)] -bxor ($crc -shr 8)
    }
    $crc -bxor 0xFFFFFFFFu
}

function New-PngChunk {
    param([string] $Type, [byte[]] $Data)

    $typeBytes = [Text.Encoding]::ASCII.GetBytes($Type)
    $body = $typeBytes + $Data
    $lengthBytes = [BitConverter]::GetBytes([uint32] $Data.Length)
    [Array]::Reverse($lengthBytes)
    $crcBytes = [BitConverter]::GetBytes([uint32] (Get-Crc32 -Bytes $body))
    [Array]::Reverse($crcBytes)
    $lengthBytes + $body + $crcBytes
}

function Get-ZlibBytes {
    <#
    .SYNOPSIS
        zlib-wrapped DEFLATE of the raw scanlines, at the framework's default level.
    .DESCRIPTION
        The compressed bytes are not a constant of the format, so they ARE a constant of the
        framework — which is why the record hashes the file rather than describing it, and why the
        hash-pinning contract test names the .NET version it was taken under.
    #>
    param([byte[]] $Bytes)

    $memory = New-Object IO.MemoryStream
    $deflate = New-Object IO.Compression.ZLibStream($memory, [IO.Compression.CompressionLevel]::Optimal, $true)
    try { $deflate.Write($Bytes, 0, $Bytes.Length) } finally { $deflate.Dispose() }
    $memory.ToArray()
}

function Write-Png {
    <#
    .SYNOPSIS
        A PNG from raw scanlines, with whatever ancillary chunks the caller asks for.
    .PARAMETER Scanlines
        Already filtered: each row must begin with its filter-type byte. Every caller here uses 0.
    .PARAMETER Ancillary
        Ordered pairs of chunk type and payload, written between IHDR and IDAT.
    #>
    param(
        [string] $Path,
        [int] $Width,
        [int] $Height,
        [byte] $BitDepth,
        [byte] $ColourType,
        [byte[]] $Scanlines,
        [object[]] $Ancillary = @()
    )

    $ihdr = New-Object 'byte[]' 13
    $w = [BitConverter]::GetBytes([uint32] $Width); [Array]::Reverse($w); [Array]::Copy($w, 0, $ihdr, 0, 4)
    $h = [BitConverter]::GetBytes([uint32] $Height); [Array]::Reverse($h); [Array]::Copy($h, 0, $ihdr, 4, 4)
    $ihdr[8] = $BitDepth
    $ihdr[9] = $ColourType
    $ihdr[10] = 0  # compression: deflate
    $ihdr[11] = 0  # filter method 0
    $ihdr[12] = 0  # no interlace

    $bytes = [byte[]] @(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    $bytes += New-PngChunk -Type 'IHDR' -Data $ihdr
    foreach ($chunk in $Ancillary) {
        $bytes += New-PngChunk -Type $chunk.Type -Data $chunk.Data
    }
    $bytes += New-PngChunk -Type 'IDAT' -Data (Get-ZlibBytes -Bytes $Scanlines)
    $bytes += New-PngChunk -Type 'IEND' -Data ([byte[]] @())

    [IO.File]::WriteAllBytes($Path, $bytes)
}

function New-QuadScanlines {
    <#
    .SYNOPSIS
        The orientation raster: four differently-coloured quadrants plus a one-pixel notch, on a
        NON-SQUARE canvas.
    .DESCRIPTION
        Every transform construct is placed with this image, and it is built to make the answer
        legible three ways at once. The quadrant colours say which way up a raster is; the notch in
        the top-left quadrant breaks the 180° symmetry the four quadrants alone would keep; and
        width ≠ height makes a 90° rotation visible in the XObject's own pixel dimensions if Excel
        re-encodes rather than in the matrix alone.
    #>
    param([int] $Width, [int] $Height)

    $rows = New-Object 'System.Collections.Generic.List[byte]'
    for ($y = 0; $y -lt $Height; $y++) {
        $rows.Add(0) | Out-Null   # filter type 0
        for ($x = 0; $x -lt $Width; $x++) {
            $left = $x -lt ($Width / 2)
            $top = $y -lt ($Height / 2)
            if ($top -and $left) { $rgb = @(220, 30, 30) }        # TL red
            elseif ($top) { $rgb = @(30, 160, 30) }               # TR green
            elseif ($left) { $rgb = @(30, 60, 220) }              # BL blue
            else { $rgb = @(240, 220, 20) }                       # BR yellow

            # The notch: a black square in the TL quadrant's own top-left corner.
            if ($x -lt ([int] ($Width / 8)) -and $y -lt ([int] ($Height / 8))) { $rgb = @(0, 0, 0) }

            foreach ($component in $rgb) { $rows.Add([byte] $component) | Out-Null }
        }
    }
    , $rows.ToArray()
}

function New-ChannelRampScanlines {
    <#
    .SYNOPSIS
        A 256 x 3 raster: row 0 is pure red 0..255, row 1 pure green, row 2 pure blue.
    .DESCRIPTION
        This is the instrument that turns a recolour effect from four colour pairs into a RULE.
        A grayscale conversion of pure (i, 0, 0) is `coefficientR * i` and nothing else, so the
        slope of row 0 IS the red coefficient, read off 256 points rather than inferred from a
        quadrant. The same scan under `a:biLevel` shows where the threshold falls and under
        `a:lum` gives the whole transfer function including where it clamps.
    #>
    $rows = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($channel in @(0, 1, 2)) {
        $rows.Add(0) | Out-Null
        for ($i = 0; $i -lt 256; $i++) {
            for ($c = 0; $c -lt 3; $c++) { $rows.Add([byte] $(if ($c -eq $channel) { $i } else { 0 })) | Out-Null }
        }
    }
    , $rows.ToArray()
}

function New-Ramp16Scanlines {
    <#
    .SYNOPSIS
        Eight 16-bit grey samples chosen to separate truncation from rounding.
    .DESCRIPTION
        Reducing v16 to eight bits is `v16 >> 8` under truncation and `round(v16 / 257)` under
        rounding, and the two differ exactly when `(v16 & 0xFF) - (v16 >> 8) >= 129`. Three of the
        eight samples satisfy that and five do not, so a reading that agrees with one rule on all
        eight is a rule and not a coincidence.

        | sample | truncated | rounded |
        |--------|-----------|---------|
        | 0x0000 |      0x00 |    0x00 |
        | 0x00FF |      0x00 |    0x01 |  <- discriminates
        | 0x0100 |      0x01 |    0x01 |
        | 0x01FF |      0x01 |    0x02 |  <- discriminates
        | 0x02FF |      0x02 |    0x03 |  <- discriminates
        | 0x7FFF |      0x7F |    0x7F |
        | 0x8000 |      0x80 |    0x80 |
        | 0xFFFF |      0xFF |    0xFF |
    #>
    $samples = @(0x0000, 0x00FF, 0x0100, 0x01FF, 0x02FF, 0x7FFF, 0x8000, 0xFFFF)

    $rows = New-Object 'System.Collections.Generic.List[byte]'
    # Four identical rows: one scanline is legal and a single-row image is one Excel may scale into
    # nothing. The samples are the axis; the row count is not.
    for ($y = 0; $y -lt 4; $y++) {
        $rows.Add(0) | Out-Null
        foreach ($sample in $samples) {
            $hi = [byte] (($sample -shr 8) -band 0xFF)
            $lo = [byte] ($sample -band 0xFF)
            # Grey written as RGB, so the file needs no palette and no tRNS to be read back.
            for ($channel = 0; $channel -lt 3; $channel++) { $rows.Add($hi) | Out-Null; $rows.Add($lo) | Out-Null }
        }
    }
    , $rows.ToArray()
}

function New-FlatScanlines {
    param([int] $Width, [int] $Height, [int[]] $Rgb, [int[]] $Alpha = @())

    $rows = New-Object 'System.Collections.Generic.List[byte]'
    for ($y = 0; $y -lt $Height; $y++) {
        $rows.Add(0) | Out-Null
        for ($x = 0; $x -lt $Width; $x++) {
            foreach ($component in $Rgb) { $rows.Add([byte] $component) | Out-Null }
            if ($Alpha.Count -gt 0) {
                # Left half opaque, right half at the stated alpha, so one image carries the
                # control and the construct.
                $a = if ($x -lt ($Width / 2)) { 255 } else { $Alpha[0] }
                $rows.Add([byte] $a) | Out-Null
            }
        }
    }
    , $rows.ToArray()
}

function Get-GamaChunk {
    param([int] $Gamma)   # gamma * 100000, PNG's own encoding

    $data = [BitConverter]::GetBytes([uint32] $Gamma)
    [Array]::Reverse($data)
    @{ Type = 'gAMA'; Data = $data }
}

function Get-IccpChunk {
    <#
    .SYNOPSIS
        An `iCCP` chunk carrying a real ICC v2 RGB matrix-shaper profile with a LINEAR tone curve.
    .DESCRIPTION
        Linear rather than sRGB-like on purpose: a profile that says what the default already says
        cannot distinguish "honoured" from "ignored". Under this profile the stored sample 128 is
        50 % of the display's light, which a colour-managed pipeline renders far brighter than the
        sRGB reading of the same byte — a difference no rounding can hide.

        The profile is assembled here rather than read off the machine, because a driver that
        depends on `C:\Windows\System32\spool\drivers\color` produces a different file on a
        different rig and the record's hash would be a fact about the box.
    #>
    param([string] $ProfileName = 'Rendlio linear RGB')

    function Get-Be32 { param([uint32] $Value) $b = [BitConverter]::GetBytes($Value); [Array]::Reverse($b); $b }
    function Get-XyzType {
        param([double] $X, [double] $Y, [double] $Z)
        $bytes = [Text.Encoding]::ASCII.GetBytes('XYZ ') + (Get-Be32 0)
        foreach ($v in @($X, $Y, $Z)) {
            $s15f16 = [int] [Math]::Round($v * 65536.0)
            $raw = [BitConverter]::GetBytes([uint32] $s15f16); [Array]::Reverse($raw)
            $bytes += $raw
        }
        , $bytes
    }
    function Get-CurveType {
        # A `curv` with count 0 is the identity — the linear transfer this profile exists to state.
        , ([Text.Encoding]::ASCII.GetBytes('curv') + (Get-Be32 0) + (Get-Be32 0))
    }
    function Get-TextType {
        param([string] $Text)
        , ([Text.Encoding]::ASCII.GetBytes('text') + (Get-Be32 0) +
            [Text.Encoding]::ASCII.GetBytes($Text) + [byte[]] @(0))
    }
    function Get-DescType {
        param([string] $Text)
        $ascii = [Text.Encoding]::ASCII.GetBytes($Text) + [byte[]] @(0)
        $bytes = [Text.Encoding]::ASCII.GetBytes('desc') + (Get-Be32 0) + (Get-Be32 ([uint32] $ascii.Length)) + $ascii
        $bytes += (Get-Be32 0)                       # Unicode language code
        $bytes += (Get-Be32 0)                       # Unicode count
        $bytes += [byte[]] @(0, 0)                   # ScriptCode code
        $bytes += [byte[]] @(0)                      # ScriptCode count
        $bytes += New-Object 'byte[]' 67             # ScriptCode description
        , $bytes
    }

    # sRGB's primaries and D50 white, so only the TONE CURVE differs from the ordinary profile.
    $tags = [ordered] @{
        'desc' = Get-DescType -Text $ProfileName
        'wtpt' = Get-XyzType -X 0.96420 -Y 1.00000 -Z 0.82491
        'rXYZ' = Get-XyzType -X 0.43607 -Y 0.22249 -Z 0.01392
        'gXYZ' = Get-XyzType -X 0.38515 -Y 0.71687 -Z 0.09708
        'bXYZ' = Get-XyzType -X 0.14307 -Y 0.06061 -Z 0.71410
        'rTRC' = Get-CurveType
        'gTRC' = Get-CurveType
        'bTRC' = Get-CurveType
        'cprt' = Get-TextType -Text 'Public domain.'
    }

    $tagCount = $tags.Count
    $tableSize = 4 + ($tagCount * 12)
    $offset = 128 + $tableSize
    $table = (Get-Be32 ([uint32] $tagCount))
    $body = [byte[]] @()
    foreach ($signature in $tags.Keys) {
        $data = $tags[$signature]
        $padded = $data.Length
        while (($padded % 4) -ne 0) { $padded++ }
        $table += [Text.Encoding]::ASCII.GetBytes($signature)
        $table += (Get-Be32 ([uint32] $offset))
        $table += (Get-Be32 ([uint32] $data.Length))
        $body += $data
        if ($padded -gt $data.Length) { $body += New-Object 'byte[]' ($padded - $data.Length) }
        $offset += $padded
    }

    $header = New-Object 'byte[]' 128
    $size = 128 + $table.Length + $body.Length
    [Array]::Copy((Get-Be32 ([uint32] $size)), 0, $header, 0, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('none'), 0, $header, 4, 4)     # preferred CMM
    [Array]::Copy((Get-Be32 0x02100000), 0, $header, 8, 4)                       # version 2.1.0
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('mntr'), 0, $header, 12, 4)    # device class
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('RGB '), 0, $header, 16, 4)    # data colour space
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('XYZ '), 0, $header, 20, 4)    # PCS
    # Creation date left at zero: a clock in a probe input is a hash that moves (FS-00 §3 R4).
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('acsp'), 0, $header, 36, 4)    # file signature
    [Array]::Copy((Get-Be32 0x0000F6D6), 0, $header, 68, 4)                      # illuminant X
    [Array]::Copy((Get-Be32 0x00010000), 0, $header, 72, 4)                      # illuminant Y
    [Array]::Copy((Get-Be32 0x0000D32D), 0, $header, 76, 4)                      # illuminant Z

    $profile = $header + $table + $body

    $name = [Text.Encoding]::ASCII.GetBytes('RendlioLinear')
    $data = $name + [byte[]] @(0, 0) + (Get-ZlibBytes -Bytes $profile)   # null, compression 0, zlib
    @{ Type = 'iCCP'; Data = $data }
}

function Write-AnimatedGif {
    <#
    .SYNOPSIS
        A two-frame GIF89a, frame 1 solid red and frame 2 solid blue.
    .DESCRIPTION
        Hand-written, including the LZW: for a 2-colour image the clear-code trick makes the
        compressed stream a literal one — emit CLEAR, then one code per pixel, then END — which
        needs no dictionary and is exactly reproducible. Written at a minimum code size of 2 so the
        codes are 3 bits and pack by hand without a bit-writer library.

        Frames are solid and far apart in colour on purpose: WHICH frame the exporter printed is
        the question, and a red page and a blue page cannot be confused.
    #>
    param([string] $Path, [int] $Width = 8, [int] $Height = 8)

    function Get-Le16 { param([int] $Value) , [byte[]] @([byte] ($Value -band 0xFF), [byte] (($Value -shr 8) -band 0xFF)) }

    function Get-LiteralLzw {
        param([int] $ColourIndex, [int] $PixelCount)

        # minimum code size 2 -> clear = 4, end = 5, initial code width 3 bits.
        $codeSize = 3
        $bits = New-Object 'System.Collections.Generic.List[int]'
        $emit = {
            param($code)
            for ($i = 0; $i -lt $codeSize; $i++) { $bits.Add(($code -shr $i) -band 1) | Out-Null }
        }
        & $emit 4                                            # CLEAR
        for ($p = 0; $p -lt $PixelCount; $p++) {
            & $emit $ColourIndex
            # The dictionary grows by one per literal after the FIRST one following a clear, so
            # three literals would add entries 6 and 7 and leave the next index at 8 -- at which
            # point the spec requires the NEXT code, including the clear itself, to be four bits
            # wide. Clearing every second pixel keeps the next index at 7 and the width at three
            # for every code this writer emits, which is what makes the hand-packing correct.
            if ((($p + 1) % 2) -eq 0) { & $emit 4 }
        }
        & $emit 5                                            # END

        $bytes = New-Object 'System.Collections.Generic.List[byte]'
        for ($i = 0; $i -lt $bits.Count; $i += 8) {
            [int] $b = 0
            for ($j = 0; $j -lt 8 -and ($i + $j) -lt $bits.Count; $j++) { $b = $b -bor ($bits[$i + $j] -shl $j) }
            $bytes.Add([byte] $b) | Out-Null
        }
        , $bytes.ToArray()
    }

    $out = New-Object 'System.Collections.Generic.List[byte]'
    $out.AddRange([Text.Encoding]::ASCII.GetBytes('GIF89a'))
    $out.AddRange((Get-Le16 $Width))
    $out.AddRange((Get-Le16 $Height))
    $out.Add(0xF1) | Out-Null           # global colour table, 4 entries, 8-bit colour resolution
    $out.Add(0) | Out-Null              # background colour index
    $out.Add(0) | Out-Null              # pixel aspect ratio
    $out.AddRange([byte[]] @(220, 30, 30))    # 0 red
    $out.AddRange([byte[]] @(30, 60, 220))    # 1 blue
    $out.AddRange([byte[]] @(255, 255, 255))  # 2 white
    $out.AddRange([byte[]] @(0, 0, 0))        # 3 black

    # NETSCAPE2.0 looping extension, so the file is an animation rather than two stills.
    $out.AddRange([byte[]] @(0x21, 0xFF, 0x0B))
    $out.AddRange([Text.Encoding]::ASCII.GetBytes('NETSCAPE2.0'))
    $out.AddRange([byte[]] @(0x03, 0x01, 0x00, 0x00, 0x00))

    foreach ($index in @(0, 1)) {
        $out.AddRange([byte[]] @(0x21, 0xF9, 0x04, 0x04))   # GCE, disposal 1
        $out.AddRange((Get-Le16 50))                        # 0.5 s delay
        $out.AddRange([byte[]] @(0x00, 0x00))               # no transparent index, terminator

        $out.Add(0x2C) | Out-Null                           # image descriptor
        $out.AddRange((Get-Le16 0)); $out.AddRange((Get-Le16 0))
        $out.AddRange((Get-Le16 $Width)); $out.AddRange((Get-Le16 $Height))
        $out.Add(0) | Out-Null                              # no local colour table

        $out.Add(2) | Out-Null                              # LZW minimum code size
        $lzw = Get-LiteralLzw -ColourIndex $index -PixelCount ($Width * $Height)
        for ($at = 0; $at -lt $lzw.Length; $at += 255) {
            $take = [Math]::Min(255, $lzw.Length - $at)
            $out.Add([byte] $take) | Out-Null
            $out.AddRange([byte[]] $lzw[$at..($at + $take - 1)])
        }
        $out.Add(0) | Out-Null                              # block terminator
    }

    $out.Add(0x3B) | Out-Null                               # trailer
    [IO.File]::WriteAllBytes($Path, $out.ToArray())
}

function Write-ExifJpeg {
    <#
    .SYNOPSIS
        A baseline JPEG carrying EXIF `Orientation = 6` (rotate 90° clockwise for display).
    .DESCRIPTION
        The pixels come from GDI+ — the one place an encoder runs in this file, because writing a
        conforming baseline JPEG by hand is a Huffman exercise that says nothing about the
        question. What IS hand-written is the APP1 segment, spliced in after SOI, because that is
        the construct under test and no .NET encoder writes an orientation tag.

        The raster is deliberately NON-SQUARE and asymmetric, so "was it drawn rotated?" is a
        question the placed rectangle and the XObject's own dimensions can both answer.
    #>
    param([string] $Path, [int] $Width = 64, [int] $Height = 32)

    Add-Type -AssemblyName System.Drawing
    $bitmap = New-Object Drawing.Bitmap($Width, $Height)
    try {
        for ($y = 0; $y -lt $Height; $y++) {
            for ($x = 0; $x -lt $Width; $x++) {
                $left = $x -lt ($Width / 2)
                $top = $y -lt ($Height / 2)
                if ($top -and $left) { $c = [Drawing.Color]::FromArgb(220, 30, 30) }
                elseif ($top) { $c = [Drawing.Color]::FromArgb(30, 160, 30) }
                elseif ($left) { $c = [Drawing.Color]::FromArgb(30, 60, 220) }
                else { $c = [Drawing.Color]::FromArgb(240, 220, 20) }
                $bitmap.SetPixel($x, $y, $c)
            }
        }
        $memory = New-Object IO.MemoryStream
        $bitmap.Save($memory, [Drawing.Imaging.ImageFormat]::Jpeg)
        $jpeg = $memory.ToArray()
        $memory.Dispose()
    }
    finally { $bitmap.Dispose() }

    # TIFF header (little-endian) with one IFD entry: 0x0112 Orientation, SHORT, count 1, value 6.
    $tiff = [byte[]] @(0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00)   # "II", 42, IFD at 8
    $tiff += [byte[]] @(0x01, 0x00)                                       # one entry
    $tiff += [byte[]] @(0x12, 0x01)                                       # tag 0x0112
    $tiff += [byte[]] @(0x03, 0x00)                                       # type SHORT
    $tiff += [byte[]] @(0x01, 0x00, 0x00, 0x00)                           # count 1
    $tiff += [byte[]] @(0x06, 0x00, 0x00, 0x00)                           # value 6
    $tiff += [byte[]] @(0x00, 0x00, 0x00, 0x00)                           # next IFD: none

    $payload = [Text.Encoding]::ASCII.GetBytes('Exif') + [byte[]] @(0, 0) + $tiff
    $length = $payload.Length + 2
    $app1 = [byte[]] @(0xFF, 0xE1, [byte] (($length -shr 8) -band 0xFF), [byte] ($length -band 0xFF)) + $payload

    # GDI+ writes SOI then JFIF APP0; EXIF goes immediately after SOI, before APP0, which is the
    # order every reader that honours both expects.
    $bytes = $jpeg[0..1] + $app1 + $jpeg[2..($jpeg.Length - 1)]
    [IO.File]::WriteAllBytes($Path, $bytes)
}

function Write-CmykJpeg {
    <#
    .SYNOPSIS
        A four-component Adobe CMYK JPEG, one MCU, DC-only.
    .DESCRIPTION
        Hand-written end to end, because no encoder on this box writes CMYK. The image is 8 × 8 and
        every block is flat, so each component's entropy data is one DC code and an EOB and the
        Huffman tables can be the smallest legal pair. The APP14 `Adobe` marker carries
        `transform = 0`, which is what makes the four components CMYK rather than YCCK — and
        FS-07 §6's OPEN-3 is about exactly that marker, so it has to be present and stated.

        Adobe's own writers store CMYK JPEG samples INVERTED. This file does not invert: the four
        components are written as plain CMYK, and what the exporter makes of them is the reading.
    #>
    param([string] $Path, [int[]] $Cmyk = @(0, 255, 255, 0))

    function Get-DcOnlyBits {
        <#
            One 8 x 8 block per component, DC only. The DC Huffman table below gives category `c`
            the code `c` in (c+2) bits for c in 0..1 and we only ever emit categories 0..8, so the
            table is spelled out as a canonical one and the encoder walks it.
        #>
        param([int] $Difference, [System.Collections.Generic.List[int]] $Bits,
            [hashtable] $DcCodes, [hashtable] $AcCodes)

        $magnitude = [Math]::Abs($Difference)
        $category = 0
        while ($magnitude -ge (1 -shl $category)) { $category++ }

        # MSB first: JPEG's entropy stream packs a Huffman code left to right, which is the
        # opposite of the GIF LZW above and the one place the two writers must not be copied.
        $code = $DcCodes[$category]
        for ($i = 0; $i -lt $code.Length; $i++) { $Bits.Add([int] $code[$i].ToString()) | Out-Null }

        if ($category -gt 0) {
            $value = if ($Difference -ge 0) { $Difference } else { $Difference + (1 -shl $category) - 1 }
            for ($i = $category - 1; $i -ge 0; $i--) { $Bits.Add(($value -shr $i) -band 1) | Out-Null }
        }

        $eob = $AcCodes[0]
        for ($i = 0; $i -lt $eob.Length; $i++) { $Bits.Add([int] $eob[$i].ToString()) | Out-Null }
    }

    # Canonical Huffman tables. DC: one code per category 0..8, lengths 2,3,3,3,3,3,4,5,6 — the
    # standard luminance DC table's shape, spelled as codes so the writer and the DHT segment
    # cannot disagree. AC: a single symbol, EOB (0x00), at length 2.
    $dcLengths = @(2, 3, 3, 3, 3, 3, 4, 5, 6)
    $dcCodes = @{}
    $next = 0; $length = $dcLengths[0]
    for ($category = 0; $category -lt $dcLengths.Count; $category++) {
        while ($length -lt $dcLengths[$category]) { $next = $next -shl 1; $length++ }
        $dcCodes[$category] = [Convert]::ToString($next, 2).PadLeft($length, '0')
        $next++
    }
    $acCodes = @{ 0 = '00' }

    $bits = New-Object 'System.Collections.Generic.List[int]'
    foreach ($component in $Cmyk) {
        # Level-shifted flat block: DC coefficient = (sample - 128) * 8 / quantiser, quantiser 8.
        $dc = [int] [Math]::Round((($component - 128) * 8) / 8.0)
        Get-DcOnlyBits -Difference $dc -Bits $bits -DcCodes $dcCodes -AcCodes $acCodes
    }
    while (($bits.Count % 8) -ne 0) { $bits.Add(1) | Out-Null }    # pad with 1s, per the spec

    $scan = New-Object 'System.Collections.Generic.List[byte]'
    for ($i = 0; $i -lt $bits.Count; $i += 8) {
        [int] $b = 0
        for ($j = 0; $j -lt 8; $j++) { $b = ($b -shl 1) -bor $bits[$i + $j] }
        $scan.Add([byte] $b) | Out-Null
        if ($b -eq 0xFF) { $scan.Add(0) | Out-Null }               # byte stuffing
    }

    $out = New-Object 'System.Collections.Generic.List[byte]'
    $marker = { param($a, $b) $out.Add([byte] $a) | Out-Null; $out.Add([byte] $b) | Out-Null }
    $be16 = { param($v) $out.Add([byte] (($v -shr 8) -band 0xFF)) | Out-Null; $out.Add([byte] ($v -band 0xFF)) | Out-Null }

    & $marker 0xFF 0xD8                                            # SOI

    & $marker 0xFF 0xEE                                            # APP14
    & $be16 14
    $out.AddRange([Text.Encoding]::ASCII.GetBytes('Adobe'))
    $out.AddRange([byte[]] @(0x00, 0x64, 0x00, 0x00, 0x00, 0x00, 0x00))   # version 100, flags 0, transform 0

    & $marker 0xFF 0xDB                                            # DQT — flat, all 8
    & $be16 (2 + 65)
    $out.Add(0) | Out-Null
    for ($i = 0; $i -lt 64; $i++) { $out.Add(8) | Out-Null }

    & $marker 0xFF 0xC0                                            # SOF0, 4 components, no subsampling
    & $be16 (8 + 3 * 4)
    $out.Add(8) | Out-Null
    & $be16 8
    & $be16 8
    $out.Add(4) | Out-Null
    foreach ($id in @(1, 2, 3, 4)) { $out.AddRange([byte[]] @([byte] $id, 0x11, 0x00)) }

    & $marker 0xFF 0xC4                                            # DHT, DC table 0
    & $be16 (2 + 17 + $dcLengths.Count)
    $out.Add(0x00) | Out-Null
    $countsByLength = New-Object 'int[]' 17
    foreach ($len in $dcLengths) { $countsByLength[$len]++ }
    for ($len = 1; $len -le 16; $len++) { $out.Add([byte] $countsByLength[$len]) | Out-Null }
    for ($category = 0; $category -lt $dcLengths.Count; $category++) { $out.Add([byte] $category) | Out-Null }

    & $marker 0xFF 0xC4                                            # DHT, AC table 0 — EOB only
    & $be16 (2 + 17 + 1)
    $out.Add(0x10) | Out-Null
    for ($len = 1; $len -le 16; $len++) { $out.Add([byte] $(if ($len -eq 2) { 1 } else { 0 })) | Out-Null }
    $out.Add(0x00) | Out-Null

    & $marker 0xFF 0xDA                                            # SOS
    & $be16 (6 + 2 * 4)
    $out.Add(4) | Out-Null
    foreach ($id in @(1, 2, 3, 4)) { $out.AddRange([byte[]] @([byte] $id, 0x00)) }
    $out.AddRange([byte[]] @(0x00, 0x3F, 0x00))
    $out.AddRange($scan)

    & $marker 0xFF 0xD9                                            # EOI
    [IO.File]::WriteAllBytes($Path, $out.ToArray())
}

function Invoke-Images {
    New-Item -ItemType Directory -Force -Path $SrcDir | Out-Null

    Write-Png -Path (Join-Path $SrcDir 'quad.png') -Width 64 -Height 32 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-QuadScanlines -Width 64 -Height 32)

    Write-Png -Path (Join-Path $SrcDir 'ramp16.png') -Width 8 -Height 4 -BitDepth 16 -ColourType 2 `
        -Scanlines (New-Ramp16Scanlines)

    # Mid-grey, so the gamma the file declares is the only thing that can move the exported sample.
    Write-Png -Path (Join-Path $SrcDir 'gama-srgb.png') -Width 16 -Height 16 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-FlatScanlines -Width 16 -Height 16 -Rgb @(128, 128, 128)) `
        -Ancillary @((Get-GamaChunk -Gamma 45455))

    Write-Png -Path (Join-Path $SrcDir 'gama-linear.png') -Width 16 -Height 16 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-FlatScanlines -Width 16 -Height 16 -Rgb @(128, 128, 128)) `
        -Ancillary @((Get-GamaChunk -Gamma 100000))

    Write-Png -Path (Join-Path $SrcDir 'iccp-linear.png') -Width 16 -Height 16 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-FlatScanlines -Width 16 -Height 16 -Rgb @(128, 128, 128)) `
        -Ancillary @((Get-IccpChunk))

    Write-Png -Path (Join-Path $SrcDir 'alpha.png') -Width 32 -Height 16 -BitDepth 8 -ColourType 6 `
        -Scanlines (New-FlatScanlines -Width 32 -Height 16 -Rgb @(220, 30, 30) -Alpha @(128))

    Write-Png -Path (Join-Path $SrcDir 'ramp.png') -Width 256 -Height 3 -BitDepth 8 -ColourType 2 `
        -Scanlines (New-ChannelRampScanlines)

    Write-AnimatedGif -Path (Join-Path $SrcDir 'anim.gif')
    Write-ExifJpeg -Path (Join-Path $SrcDir 'exif6.jpg')
    Write-CmykJpeg -Path (Join-Path $SrcDir 'cmyk.jpg')

    Write-Host 'images:'
    foreach ($file in (Get-ChildItem $SrcDir -File | Sort-Object Name)) {
        $sha = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host ("  {0,-18} {1,7} bytes  {2}" -f $file.Name, $file.Length, $sha)
    }
}


# ---------------------------------------------------------------------------------------------
# Authoring — every construct applied through Excel's own object model
# ---------------------------------------------------------------------------------------------

$MsoFalse = 0
$MsoTrue = -1

function Add-ProbePicture {
    <#
    .SYNOPSIS
        One picture at a stated rectangle, from one of the `src/` rasters.
    .PARAMETER Native
        Place at the raster's own pixel size (one point per pixel, which is what Excel does with
        `Width = -1`), rather than at a stated one. The codec sheets use it so a re-encode is
        visible as a change of DIMENSIONS and not only of samples.
    #>
    param(
        [object] $Sheet, [string] $Image, [string] $Name,
        [double] $Left, [double] $Top, [double] $Width = 120, [double] $Height = 60,
        [switch] $Native)

    $path = Join-Path $SrcDir $Image
    if (-not (Test-Path $path)) { throw "No such probe raster: $path (run -Verb images first)" }

    $shape = if ($Native) {
        $Sheet.Shapes.AddPicture($path, $MsoFalse, $MsoTrue, $Left, $Top, -1, -1)
    }
    else {
        $Sheet.Shapes.AddPicture($path, $MsoFalse, $MsoTrue, $Left, $Top, $Width, $Height)
    }
    $shape.Name = $Name
    $shape
}

function Set-PrintObject {
    <#
    .SYNOPSIS
        Turns a shape's "Print object" property off — the flag that writes
        `xdr:clientData/@fPrintsWithSheet="0"`.
    .DESCRIPTION
        `Shape` has no `PrintObject`; the property lives on the legacy drawing object behind it,
        and which route reaches it is a fact about this Excel rather than something to assume. The
        three routes are tried in order and the one that took is PRINTED, so the record can say how
        the construct was authored instead of implying there is only one way.
    #>
    param([object] $Sheet, [object] $Shape)

    foreach ($route in @('DrawingObject', 'DrawingObjects', 'Pictures')) {
        try {
            switch ($route) {
                'DrawingObject' { $Shape.DrawingObject.PrintObject = $false }
                'DrawingObjects' { $Sheet.DrawingObjects($Shape.Name).PrintObject = $false }
                'Pictures' { $Sheet.Pictures($Shape.Name).PrintObject = $false }
            }
            Write-Host "    PrintObject=false via .$route"
            return $route
        }
        catch { continue }
    }
    throw 'No COM route reached PrintObject on this Excel.'
}

function Export-Markup {
    <#
    .SYNOPSIS
        Dumps every drawing part of a saved workbook, and lists its media parts with their hashes.
    .DESCRIPTION
        The media listing is half the answer to "did Excel re-encode the file I gave it?", and it
        is a question that has to be asked before the PDF is read: a sample that moved between
        `src/` and `xl/media/` moved in the WRITER, and blaming the exporter for it would be wrong.
    #>
    param([string] $Package, [string] $Id)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $dump = Join-Path $OutDir "$Id.drawings.xml"
    $text = New-Object Text.StringBuilder

    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try {
        foreach ($entry in ($zip.Entries | Sort-Object FullName)) {
            if ($entry.FullName -like 'xl/drawings/drawing*.xml') {
                $reader = New-Object IO.StreamReader($entry.Open())
                try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
                [void] $text.AppendLine("<!-- $($entry.FullName) -->")
                [void] $text.AppendLine($xml)
            }
        }

        Write-Host "  media in $Id.xlsx:"
        foreach ($entry in ($zip.Entries | Where-Object { $_.FullName -like 'xl/media/*' } | Sort-Object FullName)) {
            $stream = $entry.Open()
            try {
                $memory = New-Object IO.MemoryStream
                $stream.CopyTo($memory)
                $bytes = $memory.ToArray()
                $sha = [BitConverter]::ToString(
                    [Security.Cryptography.SHA256]::HashData($bytes)).Replace('-', '').ToLowerInvariant()
                Write-Host ("    {0,-24} {1,7} bytes  {2}" -f $entry.FullName, $bytes.Length, $sha)
            }
            finally { $stream.Dispose() }
        }
    }
    finally { $zip.Dispose() }

    $text.ToString() | Set-Content -LiteralPath $dump -Encoding utf8
    Write-Host "  markup: $dump"
}

function New-TransformsWorkbook {
    <#
    .SYNOPSIS
        One sheet per construct, each carrying an untouched CONTROL picture and the construct's.
    .DESCRIPTION
        One sheet per construct rather than one sheet of bands, so every construct is its own PDF
        page and the reading needs no geometric attribution: page N is construct N, and the two
        image draws on it are the control and the construct in placement order. The control is on
        every page because the exporter's treatment of an ordinary picture is not a constant to be
        established once — a page that re-encoded both tells a different story from one that
        re-encoded the construct alone.
    #>
    param([object] $Excel, [string] $Path)

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }

    # id, label, and the action applied to the CONSTRUCT shape. `Rotation` is degrees clockwise in
    # Excel's own units; every other member is named as the object model names it.
    $constructs = @(
        @{ Id = 'control'; Label = 'no construct: both pictures untouched' }
        @{ Id = 'rot30'; Label = 'Shape.Rotation = 30' }
        @{ Id = 'rot90'; Label = 'Shape.Rotation = 90' }
        @{ Id = 'rot180'; Label = 'Shape.Rotation = 180' }
        @{ Id = 'flipH'; Label = 'Shape.Flip msoFlipHorizontal' }
        @{ Id = 'flipV'; Label = 'Shape.Flip msoFlipVertical' }
        @{ Id = 'crop'; Label = 'PictureFormat.Crop L/T/R/B' }
        @{ Id = 'transp'; Label = 'PictureFormat.TransparencyColor + .TransparentBackground' }
        @{ Id = 'alphamod'; Label = 'Fill.UserPicture + Fill.Transparency = 0.5 on an autoshape' }
        @{ Id = 'picalpha'; Label = 'Fill.Transparency = 0.5 on the picture shape itself' }
        @{ Id = 'gray'; Label = 'PictureFormat.ColorType = msoPictureGrayscale' }
        @{ Id = 'bw'; Label = 'PictureFormat.ColorType = msoPictureBlackAndWhite' }
        @{ Id = 'washout'; Label = 'PictureFormat.ColorType = msoPictureWatermark' }
        @{ Id = 'tile'; Label = 'Fill.UserTextured on an autoshape' }
        @{ Id = 'stretch'; Label = 'Fill.UserPicture on an autoshape' }
        @{ Id = 'hidden'; Label = 'Shape.Visible = msoFalse' }
        @{ Id = 'noprint'; Label = 'PrintObject = False' }
    )

    $first = $true
    foreach ($construct in $constructs) {
        $sheet = if ($first) { $workbook.Worksheets.Item(1) }
        else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
        $first = $false
        $sheet.Name = $construct.Id
        $sheet.Range('A1').Value2 = "FS-03 probe: $($construct.Id) - $($construct.Label)"
        Write-Host "  sheet $($construct.Id)"

        $control = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'control' `
            -Left 30 -Top 40 -Width 120 -Height 60
        $subject = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'subject' `
            -Left 220 -Top 40 -Width 120 -Height 60

        switch ($construct.Id) {
            'control' { }
            'rot30' { $subject.Rotation = 30 }
            'rot90' { $subject.Rotation = 90 }
            'rot180' { $subject.Rotation = 180 }
            'flipH' { $subject.Flip($MsoFlipHorizontal) }
            'flipV' { $subject.Flip($MsoFlipVertical) }
            'crop' {
                # Asymmetric on all four sides, in points against a 120 x 60 frame, so no two
                # `a:srcRect` percentages come out equal and a transposed pair cannot hide.
                $subject.PictureFormat.CropLeft = 12
                $subject.PictureFormat.CropTop = 3
                $subject.PictureFormat.CropRight = 24
                $subject.PictureFormat.CropBottom = 9
            }
            'transp' {
                # Colour-keyed transparency: the red quadrant's own colour, which Excel writes as
                # `a:clrChange`. Separate from `alphamod` below because the two are different
                # constructs in the markup and a construct per sheet is what makes each readable.
                $subject.PictureFormat.TransparencyColor = 220 + (30 * 256) + (30 * 65536)
                $subject.PictureFormat.TransparentBackground = $MsoTrue
            }
            'alphamod' {
                # `a:alphaModFix` is reached only through an AUTOSHAPE's picture fill on this
                # Excel. `PictureFormat.Transparency` does not exist (measured), and the picture
                # shape's own `Fill.Transparency` writes something else entirely — which is the
                # `picalpha` sheet below, kept because the negative is worth a page of its own.
                $subject.Delete()
                $shape = $sheet.Shapes.AddShape(1, 220, 40, 120, 60)
                $shape.Name = 'subject'
                $shape.Fill.UserPicture((Join-Path $SrcDir 'quad.png'))
                $shape.Fill.Transparency = 0.5
            }
            'picalpha' {
                $subject.Fill.Transparency = 0.5
                Write-Host "    Fill.Transparency = $($subject.Fill.Transparency)"
            }
            'gray' { $subject.PictureFormat.ColorType = $MsoPictureGrayscale }
            'bw' { $subject.PictureFormat.ColorType = $MsoPictureBlackAndWhite }
            'washout' { $subject.PictureFormat.ColorType = $MsoPictureWatermark }
            'tile' {
                $subject.Delete()
                $shape = $sheet.Shapes.AddShape(1, 220, 40, 120, 60)   # msoShapeRectangle
                $shape.Name = 'subject'
                $shape.Fill.UserTextured((Join-Path $SrcDir 'quad.png'))
            }
            'stretch' {
                $subject.Delete()
                $shape = $sheet.Shapes.AddShape(1, 220, 40, 120, 60)
                $shape.Name = 'subject'
                $shape.Fill.UserPicture((Join-Path $SrcDir 'quad.png'))
            }
            'hidden' { $subject.Visible = $MsoFalse }
            'noprint' { [void] (Set-PrintObject -Sheet $sheet -Shape $subject) }
        }

        [void] $control
    }

    $workbook.Worksheets.Item(1).Activate()
    $workbook.SaveAs($Path, $XlOpenXMLWorkbook)
    $workbook
}

function New-CodecsWorkbook {
    <#
    .SYNOPSIS
        One sheet per source raster, each picture at its native size and otherwise untouched.
    .DESCRIPTION
        Native size and no construct, because the axis here is the FORMAT: what reaches
        `xl/media/*` and what the exporter makes of it. A stated size would put a resample between
        the file and the reading and there would be no way to tell a codec's answer from a
        scaler's.
    #>
    param([object] $Excel, [string] $Path)

    $rasters = @('ramp16.png', 'gama-srgb.png', 'gama-linear.png', 'iccp-linear.png',
        'alpha.png', 'exif6.jpg', 'anim.gif', 'cmyk.jpg')

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }

    $first = $true
    foreach ($raster in $rasters) {
        $id = [IO.Path]::GetFileNameWithoutExtension($raster)
        $sheet = if ($first) { $workbook.Worksheets.Item(1) }
        else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
        $first = $false
        $sheet.Name = $id
        $sheet.Range('A1').Value2 = "FS-03 probe codec: $raster"
        Write-Host "  sheet $id ($raster)"
        try {
            [void] (Add-ProbePicture -Sheet $sheet -Image $raster -Name 'subject' -Left 30 -Top 40 -Native)
        }
        catch {
            # A raster Excel will not place is itself a reading, and a loud one. Record it and keep
            # the sheet, so the page count and the record agree about what was attempted.
            Write-Host "    REFUSED by Excel: $($_.Exception.Message)"
            $sheet.Range('A3').Value2 = "Excel refused this raster: $($_.Exception.Message)"
        }
    }

    $workbook.Worksheets.Item(1).Activate()
    $workbook.SaveAs($Path, $XlOpenXMLWorkbook)
    $workbook
}

function New-PaginationWorkbook {
    <#
    .SYNOPSIS
        The placement constructs: a page break, the used range's far edge, a print area, a hidden
        frame, a grid with no extent, and a grown row.
    .DESCRIPTION
        Six of these sheets exist to answer an OPEN row of FS-03 rather than to describe a picture:
        `hid-visible`/`hid-hidden` are OPEN-50's two workbooks as two sheets (page counts are read
        per sheet, so one package suffices), `no-columns` and `zero-height` are OPEN-52's (i) and
        (ii), and `grown-row` is the `oneCellAnchor` over a row 3.2 grows that OPEN-51 names as the
        only anchor kind its reading can move.
    #>
    param([object] $Excel, [string] $Path)

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }

    $names = @('break', 'past-used', 'outside-area', 'hid-visible', 'hid-hidden',
        'no-columns', 'zero-height', 'grown-row')
    $first = $true
    $sheets = @{}
    foreach ($name in $names) {
        $sheet = if ($first) { $workbook.Worksheets.Item(1) }
        else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
        $first = $false
        $sheet.Name = $name
        $sheets[$name] = $sheet
    }

    # --- break: a manual horizontal break with a picture straddling it.
    $sheet = $sheets['break']
    $sheet.Range('A1').Value2 = 'FS-03 probe: picture straddling a manual row break'
    for ($row = 1; $row -le 40; $row++) { $sheet.Cells.Item($row, 1).Value2 = "row $row" }
    $sheet.Rows.Item(20).PageBreak = 1        # xlPageBreakManual
    $breakTop = $sheet.Rows.Item(20).Top
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'straddle' `
            -Left 100 -Top ($breakTop - 40) -Width 160 -Height 80)

    # --- past-used: the picture is the far edge of the printed extent (4.2(e)).
    $sheet = $sheets['past-used']
    $sheet.Range('A1').Value2 = 'FS-03 probe: picture hanging past the last cell'
    $sheet.Range('A2').Value2 = 'last cell is A2'
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'past' `
            -Left 400 -Top 400 -Width 120 -Height 60)

    # --- outside-area: an explicit print area that excludes the picture entirely.
    $sheet = $sheets['outside-area']
    $sheet.Range('A1').Value2 = 'FS-03 probe: picture outside an explicit Print_Area'
    $sheet.Range('A2').Value2 = 'print area is A1:B3'
    $sheet.PageSetup.PrintArea = '$A$1:$B$3'
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'outside' `
            -Left 400 -Top 300 -Width 120 -Height 60)

    # --- hid-visible / hid-hidden: OPEN-50's pair. Identical but for `@hidden`.
    foreach ($pair in @(@{ Name = 'hid-visible'; Hide = $false }, @{ Name = 'hid-hidden'; Hide = $true })) {
        $sheet = $sheets[$pair.Name]
        $sheet.Range('A1').Value2 = "FS-03 probe OPEN-50: $($pair.Name)"
        # Top = 900 pt puts the frame past the first page's body height on Letter with default
        # margins, so a VISIBLE picture here forces a second page and a hidden one that extends
        # nothing does not. A frame that fits on page one would give both arms one page and the
        # comparison would decide nothing, which is the trap this geometry exists to avoid.
        $shape = Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'below-last-cell' `
            -Left 100 -Top 900 -Width 120 -Height 60
        if ($pair.Hide) { $shape.Visible = $MsoFalse }
    }

    # --- no-columns: OPEN-52 (i). Every column hidden, one picture at the origin.
    $sheet = $sheets['no-columns']
    $sheet.Range('A1').Value2 = 'FS-03 probe OPEN-52 (i)'
    $sheet.Range('B2').Value2 = 'block'
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'corner' `
            -Left 0 -Top 0 -Width 100 -Height 100)
    $sheet.Columns.Hidden = $true

    # --- zero-height: OPEN-52 (ii). Two stated rows and a picture taller than both.
    $sheet = $sheets['zero-height']
    $sheet.Range('A1').Value2 = 'FS-03 probe OPEN-52 (ii) row 1'
    $sheet.Range('A2').Value2 = 'row 2'
    $sheet.Rows.Hidden = $true
    $sheet.Rows.Item(1).Hidden = $false
    $sheet.Rows.Item(2).Hidden = $false
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'taller' `
            -Left 0 -Top 0 -Width 100 -Height 200)

    # --- grown-row: OPEN-51. A wrapped cell Excel auto-grows, with a picture over it.
    $sheet = $sheets['grown-row']
    $sheet.Range('A1').Value2 = 'FS-03 probe OPEN-51: the row below auto-grows'
    $sheet.Range('A3').Value2 = ('wrapped text ' * 20)
    $sheet.Range('A3').WrapText = $true
    $sheet.Columns.Item('A').ColumnWidth = 12
    [void] $sheet.Rows.Item(3).AutoFit()   # returns a Boolean, which would join the return value
    [void] (Add-ProbePicture -Sheet $sheet -Image 'quad.png' -Name 'over-grown' `
            -Left 10 -Top ($sheet.Rows.Item(3).Top + 5) -Width 120 -Height 60)

    $workbook.Worksheets.Item(1).Activate()
    $workbook.SaveAs($Path, $XlOpenXMLWorkbook)
    $workbook
}

function New-RecolourWorkbook {
    <#
    .SYNOPSIS
        The three recolour effects over the channel ramp, one sheet each.
    .DESCRIPTION
        Separate from `transforms`, which asks WHICH element Excel writes and whether the raster is
        re-encoded. This one asks what the numbers become, and it needs a different subject: the
        orientation raster carries four colours, and four points do not separate one rounding rule
        from another -- as the first run of this probe found, where Rec. 709 luma fitted three of
        the four quadrants and disagreed by one level on the fourth.
    #>
    param([object] $Excel, [string] $Path)

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) { $workbook.Worksheets.Item(1).Delete() }

    $effects = @(
        @{ Id = 'ramp-control'; ColorType = $MsoPictureAutomatic }
        @{ Id = 'ramp-gray'; ColorType = $MsoPictureGrayscale }
        @{ Id = 'ramp-bw'; ColorType = $MsoPictureBlackAndWhite }
        @{ Id = 'ramp-washout'; ColorType = $MsoPictureWatermark }
    )

    $first = $true
    foreach ($effect in $effects) {
        $sheet = if ($first) { $workbook.Worksheets.Item(1) }
        else { $workbook.Worksheets.Add([Type]::Missing, $workbook.Worksheets.Item($workbook.Worksheets.Count)) }
        $first = $false
        $sheet.Name = $effect.Id
        $sheet.Range('A1').Value2 = "FS-03 probe recolour: $($effect.Id)"
        Write-Host "  sheet $($effect.Id)"

        $shape = Add-ProbePicture -Sheet $sheet -Image 'ramp.png' -Name 'subject' -Left 30 -Top 40 -Native
        if ($effect.ColorType -ne $MsoPictureAutomatic) { $shape.PictureFormat.ColorType = $effect.ColorType }
    }

    $workbook.Worksheets.Item(1).Activate()
    $workbook.SaveAs($Path, $XlOpenXMLWorkbook)
    $workbook
}

$script:Workbooks = @(
    @{ Id = 'transforms'; Build = 'New-TransformsWorkbook' }
    @{ Id = 'recolour'; Build = 'New-RecolourWorkbook' }
    @{ Id = 'codecs'; Build = 'New-CodecsWorkbook' }
    @{ Id = 'pagination'; Build = 'New-PaginationWorkbook' }
)

function Select-Workbooks {
    @($script:Workbooks | Where-Object { -not $Filter -or $_.Id -like "*$Filter*" })
}

function Invoke-Author {
    foreach ($plan in (Select-Workbooks)) {
        $path = Join-Path $OutDir "$($plan.Id).xlsx"
        if (Test-Path $path) { Remove-Item -Force $path }

        $excel = $null
        try {
            $excel = New-Excel
            Write-Host "author: $($plan.Id)"
            $workbook = & $plan.Build -Excel $excel -Path $path
            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }

        Export-Markup -Package $path -Id $plan.Id
    }
}

# ---------------------------------------------------------------------------------------------
# Export — FS-13 2.2's pinned settings, verbatim
# ---------------------------------------------------------------------------------------------

function Invoke-Export {
    foreach ($plan in (Select-Workbooks)) {
        $book = Join-Path $OutDir "$($plan.Id).xlsx"
        $pdf = Join-Path $OutDir "$($plan.Id).pdf"
        if (-not (Test-Path $book)) { throw "No authored workbook at $book (run -Verb author first)." }
        if (Test-Path $pdf) { Remove-Item -Force $pdf }

        $excel = $null
        try {
            $excel = New-Excel
            # FS-13 2.2's Open arguments, positionally - IDispatch has no named ones (ADR-013).
            $workbook = $excel.Workbooks.Open($book, 0, $true, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, [Type]::Missing, $false)

            $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)

            # 2.2's 2026-11-27 amendment: the per-sheet page count exists only while the workbook
            # is open in the Excel that printed it, so it is read in the same apartment call.
            $pages = @()
            for ($i = 1; $i -le $workbook.Worksheets.Count; $i++) {
                $sheet = $workbook.Worksheets.Item($i)
                $count = $sheet.PageSetup.Pages.Count
                $pages += , [ordered] @{ index = $i; name = $sheet.Name; visible = $sheet.Visible; pages = $count }
                Write-Host ("  sheet {0,-14} pages = {1}" -f $sheet.Name, $count)
            }
            $sidecar = Join-Path $OutDir "$($plan.Id).sheetpages.json"
            $pages | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $sidecar -Encoding utf8

            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }

        Write-Host "export: $pdf ($((Get-Item $pdf).Length) bytes)"
    }
}

# ---------------------------------------------------------------------------------------------
# Reading — PdfPig over the content stream, with the CTM stack maintained by hand
# ---------------------------------------------------------------------------------------------

function Import-PdfPig {
    <#
    .SYNOPSIS
        Loads PdfPig out of the NuGet cache at the version this repository pins.
    .DESCRIPTION
        The version is READ from `Directory.Packages.props` rather than spelled here, so a pin bump
        moves this driver with it and a record produced under one version cannot be quietly
        re-derived under another. `tests/Rendlio.Harness*` is the family that owns the PdfPig
        reference (`spec/dependency-policy.json`), and nothing here adds a dependency to any
        project — the assembly is loaded into this PowerShell session and no further.
    #>
    $props = Join-Path $RepoRoot 'Directory.Packages.props'
    $text = Get-Content -LiteralPath $props -Raw
    if ($text -notmatch '<PackageVersion\s+Include="PdfPig"\s+Version="([^"]+)"') {
        throw "Directory.Packages.props states no PdfPig version."
    }
    $version = $Matches[1]

    $root = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES }
    else { Join-Path $HOME '.nuget/packages' }
    $dir = Join-Path $root "pdfpig/$version/lib/net8.0"
    if (-not (Test-Path $dir)) { throw "PdfPig $version is not in the package cache at $dir." }

    foreach ($dll in (Get-ChildItem $dir -Filter *.dll)) {
        [void] [Reflection.Assembly]::LoadFrom($dll.FullName)
    }
    Write-Host "PdfPig $version from $dir"
}

function Get-OperationValue {
    <#
    .SYNOPSIS
        One property off a PdfPig graphics operation, or $null if it does not have it.
    .DESCRIPTION
        Reflection rather than casts: the operation types are a closed set in PdfPig but naming
        them here would tie this driver to one library layout for no gain, and a property that
        stops existing should read as "absent" in the dump rather than crash a probe run.
    #>
    param([object] $Operation, [string] $Name)

    $property = $Operation.GetType().GetProperty($Name)
    if (-not $property) { return $null }
    $property.GetValue($Operation)
}

function Get-ImageDraws {
    <#
    .SYNOPSIS
        Every `Do` on one page, with the full CTM it is drawn under and the clip in force.
    .DESCRIPTION
        The MATRIX is the whole question for rotation and flip. PdfPig's own `page.GetImages()`
        returns an axis-aligned bounding box, which is the same rectangle for a 30-degree rotated
        raster and for a pre-rotated one re-encoded to fit — so the bounding box cannot answer the
        question this probe was dispatched for, and the content stream can. `cm` composes into the
        CTM, `q`/`Q` push and pop it, and each `Do` is recorded against the CTM in force.

        The CTM here is the sequence of `cm` operators only. Excel writes no page-level `Matrix`
        and the probe pages are unrotated, so composing the two would add a term that is the
        identity on every page read; `/Rotate` and the MediaBox origin are printed beside the
        matrices instead, so a page where that stops being true is visible rather than silently
        folded in.
    #>
    param([object] $Page)

    $identity = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $ctm = $identity
    $stack = New-Object 'System.Collections.Generic.Stack[object]'
    $clips = New-Object 'System.Collections.Generic.Stack[object]'
    $clip = $null
    $pendingRect = $null
    $draws = @()

    function Join-Matrix {
        # result = M applied first, then N. EVERY element is parenthesised because PowerShell's
        # comma binds TIGHTER than its `+`: without the brackets `a * b + c * d, e * f + ...`
        # parses as `a * b + (c * d, e * f) + ...` and each element silently becomes an array.
        param([double[]] $M, [double[]] $N)
        , @(
            (($M[0] * $N[0]) + ($M[1] * $N[2])),
            (($M[0] * $N[1]) + ($M[1] * $N[3])),
            (($M[2] * $N[0]) + ($M[3] * $N[2])),
            (($M[2] * $N[1]) + ($M[3] * $N[3])),
            (($M[4] * $N[0]) + ($M[5] * $N[2]) + $N[4]),
            (($M[4] * $N[1]) + ($M[5] * $N[3]) + $N[5])
        )
    }

    $extGState = $null
    foreach ($operation in $Page.Operations) {
        $type = $operation.GetType().Name
        switch ($type) {
            'Push' { $stack.Push($ctm); $clips.Push($clip) }
            'Pop' {
                if ($stack.Count -gt 0) { $ctm = $stack.Pop() }
                if ($clips.Count -gt 0) { $clip = $clips.Pop() }
            }
            'ModifyCurrentTransformationMatrix' {
                $value = Get-OperationValue -Operation $operation -Name 'Value'
                $m = @([double] $value[0], [double] $value[1], [double] $value[2],
                    [double] $value[3], [double] $value[4], [double] $value[5])
                $ctm = Join-Matrix -M $m -N $ctm
            }
            'AppendRectangle' {
                # `re` is x y w h, and PdfPig names those four LowerLeftX / LowerLeftY / Width /
                # Height (measured against the operation's own members) rather than X / Y.
                $x = Get-OperationValue -Operation $operation -Name 'LowerLeftX'
                $y = Get-OperationValue -Operation $operation -Name 'LowerLeftY'
                $w = Get-OperationValue -Operation $operation -Name 'Width'
                $h = Get-OperationValue -Operation $operation -Name 'Height'
                if ($null -ne $x -and $null -ne $w) {
                    $pendingRect = @([double] $x, [double] $y, ([double] $x + [double] $w), ([double] $y + [double] $h))
                }
            }
            'ModifyClippingByNonZeroWindingIntersect' { if ($pendingRect) { $clip = $pendingRect } }
            'ModifyClippingByEvenOddIntersect' { if ($pendingRect) { $clip = $pendingRect } }
            'SetGraphicsStateParametersFromDictionary' {
                $extGState = (Get-OperationValue -Operation $operation -Name 'Name')
                if ($null -ne $extGState) { $extGState = $extGState.ToString() }
            }
            'InvokeNamedXObject' {
                $name = Get-OperationValue -Operation $operation -Name 'Name'
                $draws += , [ordered] @{
                    name       = if ($null -eq $name) { '(unnamed)' } else { $name.ToString() }
                    ctm        = $ctm
                    clip       = $clip
                    extGState  = $extGState
                    order      = $draws.Count
                }
            }
            default { }
        }
    }

    , $draws
}

function Format-Matrix {
    param([double[]] $M)

    # a b c d e f, at three decimals: Excel's own numbers carry two or three, and rounding further
    # would hide the 1e-15 residue a 30-degree rotation leaves in what should be a zero.
    '[{0} {1} {2} {3} {4} {5}]' -f
    ($M | ForEach-Object { [Math]::Round($_, 3).ToString([Globalization.CultureInfo]::InvariantCulture) })
}

function Get-MatrixReading {
    <#
    .SYNOPSIS
        The rotation, the mirror and the placed size a 2 x 3 matrix states.
    .DESCRIPTION
        An image XObject is drawn over the UNIT SQUARE, so `a b c d` alone carries the whole
        placement: the column lengths are the placed width and height in points, the determinant's
        sign is the mirror, and atan2(b, a) is the rotation. Reported rather than asserted -- the
        record's job is to state what came out.
    #>
    param([double[]] $M)

    $width = [Math]::Sqrt(($M[0] * $M[0]) + ($M[1] * $M[1]))
    $height = [Math]::Sqrt(($M[2] * $M[2]) + ($M[3] * $M[3]))
    $determinant = ($M[0] * $M[3]) - ($M[1] * $M[2])
    $mirrored = ($determinant -lt 0)

    # A mirrored matrix is un-mirrored on the X column BEFORE the angle is read. Without that step
    # a horizontal flip reads as a 180-degree rotation, because atan2(0, -w) is 180 either way, and
    # the record would then say "rotated" about a picture Excel mirrored.
    $a = if ($mirrored) { - $M[0] } else { $M[0] }
    $b = if ($mirrored) { - $M[1] } else { $M[1] }
    $degrees = [Math]::Atan2($b, $a) * 180.0 / [Math]::PI

    [ordered] @{
        placedWidthPt  = [Math]::Round($width, 3)
        placedHeightPt = [Math]::Round($height, 3)
        rotationDeg    = [Math]::Round($degrees, 3)
        mirrored       = $mirrored
        originX        = [Math]::Round($M[4], 3)
        originY        = [Math]::Round($M[5], 3)
    }
}

function Get-DictionarySummary {
    param([object] $Dictionary)

    if ($null -eq $Dictionary) { return '(none)' }
    $parts = @()
    foreach ($key in @('Width', 'Height', 'BitsPerComponent', 'ColorSpace', 'Filter', 'DecodeParms',
            'SMask', 'Mask', 'Decode', 'Interpolate', 'Intent')) {
        $token = $null
        if ($Dictionary.TryGet([UglyToad.PdfPig.Tokens.NameToken]::Create($key), [ref] $token)) {
            $text = $token.ToString()
            if ($text.Length -gt 120) { $text = $text.Substring(0, 117) + '...' }
            $parts += "$key=$text"
        }
    }
    if ($parts.Count -eq 0) { return '(no recognised keys)' }
    $parts -join ' '
}

function Get-SampleRun {
    <#
    .SYNOPSIS
        The first N decoded component values of an image, as two-digit hex.
    .DESCRIPTION
        Decoded, not raw: `RawBytes` is what the stream holds and a FlateDecode stream's first
        bytes are a zlib header. A DCTDecode image cannot be decoded to samples by PdfPig, which is
        itself the reading for a JPEG passthrough, and this returns the marker segment names in
        that case so the record can say what the payload IS.
    #>
    param([object] $Image, [int] $Count = 24)

    $memory = [Memory[byte]]::Empty
    if ($Image.TryGetBytesAsMemory([ref] $memory)) {
        $bytes = $memory.ToArray()
        $take = [Math]::Min($Count, $bytes.Length)
        return @{
            kind  = 'decoded'
            total = $bytes.Length
            head  = (($bytes[0..($take - 1)] | ForEach-Object { $_.ToString('x2') }) -join ' ')
        }
    }

    # RawMemory, not RawBytes: the latter is a `Span<byte>`, which PowerShell cannot hold in a
    # variable at all, and the failure reads as a null reference rather than as the ref-struct it is.
    $raw = $Image.RawMemory.ToArray()
    $markers = @()
    for ($i = 0; $i -lt [Math]::Min($raw.Length - 1, 4096); $i++) {
        if ($raw[$i] -ne 0xFF) { continue }
        $next = $raw[$i + 1]
        if ($next -in @(0xD8, 0xC0, 0xC1, 0xC2, 0xC4, 0xDA, 0xDB, 0xEE, 0xE0, 0xE1, 0xE2)) {
            $markers += ('FF{0:X2}' -f $next)
        }
        if ($next -eq 0xDA) { break }
    }
    @{
        kind    = 'undecodable'
        total   = $raw.Length
        head    = (($raw[0..([Math]::Min(23, $raw.Length - 1))] | ForEach-Object { $_.ToString('x2') }) -join ' ')
        markers = ($markers -join ' ')
    }
}

function Get-EncodedQuadrants {
    <#
    .SYNOPSIS
        The four quadrant colours of an image payload PdfPig cannot decode, via a second decoder.
    .DESCRIPTION
        A DCTDecode payload is the one case where the PDF holds an ENCODED image and the samples
        are the question -- "did the exporter pass my JPEG through, and what is in it now?" PdfPig
        does not decode JPEG, so the payload is handed to GDI+, which does. The payload is also
        written out beside the PDF so the reading can be checked with anything else.
    #>
    param([object] $Image, [string] $Path)

    Add-Type -AssemblyName System.Drawing
    $raw = $Image.RawMemory.ToArray()
    [IO.File]::WriteAllBytes($Path, $raw)

    try {
        $stream = New-Object IO.MemoryStream(, $raw)
        $decoded = [Drawing.Image]::FromStream($stream)
        try {
            $bitmap = New-Object Drawing.Bitmap($decoded)
            try {
                $readings = @("{0}x{1} {2}" -f $decoded.Width, $decoded.Height, $decoded.PixelFormat)
                foreach ($point in @(@(0.25, 0.25), @(0.75, 0.25), @(0.25, 0.75), @(0.75, 0.75))) {
                    $x = [int] ($bitmap.Width * $point[0])
                    $y = [int] ($bitmap.Height * $point[1])
                    $c = $bitmap.GetPixel($x, $y)
                    $readings += ('({0},{1})={2:x2}{3:x2}{4:x2}' -f $x, $y, $c.R, $c.G, $c.B)
                }

                # A 256-wide payload is the channel ramp, and a per-row least-squares slope through
                # the origin is the only way to read a coefficient off a LOSSY payload: one sample
                # carries the encoder's error and 256 of them average it away. `sum(x*y)/sum(x*x)`,
                # with the residual printed beside it so the record can say how well the line fits
                # rather than only what it is.
                if ($bitmap.Width -eq 256) {
                    for ($y = 0; $y -lt $bitmap.Height; $y++) {
                        [double] $sumXY = 0; [double] $sumXX = 0
                        for ($x = 0; $x -lt 256; $x++) {
                            $value = $bitmap.GetPixel($x, $y).R
                            $sumXY += ($x * $value); $sumXX += ($x * $x)
                        }
                        $slope = $sumXY / $sumXX
                        [double] $worst = 0
                        for ($x = 0; $x -lt 256; $x++) {
                            $delta = [Math]::Abs($bitmap.GetPixel($x, $y).R - ($slope * $x))
                            if ($delta -gt $worst) { $worst = $delta }
                        }
                        $readings += ('rowSlope[{0}]={1} maxResidual={2}' -f `
                                $y, [Math]::Round($slope, 5), [Math]::Round($worst, 2))
                    }
                }

                return ($readings -join '  ')
            }
            finally { $bitmap.Dispose() }
        }
        finally { $decoded.Dispose(); $stream.Dispose() }
    }
    catch { return "GDI+ refused the payload: $($_.Exception.Message)" }
}

function Get-RampSamples {
    <#
    .SYNOPSIS
        A 256-wide ramp's decoded samples at eighteen stated columns, one line per row.
    .DESCRIPTION
        Eighteen columns rather than all 256: enough to fit a line and to catch a clamp, few enough
        that the record can hold the table verbatim. They cluster at 0, at the midpoint, at 255 --
        where a threshold and a clamp live -- and at 176..180, which is where `a:biLevel`'s 50 %
        threshold crosses the green channel if the luma coefficients are Rec. 709's. Bracketing a
        predicted crossing is how a coefficient is read off a two-valued output.
    #>
    param([object] $Image)

    if ($Image.WidthInSamples -ne 256) { return $null }
    $memory = [Memory[byte]]::Empty
    if (-not $Image.TryGetBytesAsMemory([ref] $memory)) { return $null }
    $bytes = $memory.ToArray()

    $width = $Image.WidthInSamples
    $height = $Image.HeightInSamples
    $components = [int] ($bytes.Length / ($width * $height))
    if ($components -lt 1 -or $components -gt 4) { return $null }

    $columns = @(0, 1, 2, 4, 8, 16, 32, 64, 100, 127, 128, 160, 176, 178, 179, 180, 200, 255)
    $lines = @()
    for ($y = 0; $y -lt $height; $y++) {
        $cells = @()
        foreach ($x in $columns) {
            $at = (($y * $width) + $x) * $components
            $values = @()
            for ($c = 0; $c -lt $components; $c++) { $values += $bytes[$at + $c].ToString('x2') }
            $cells += ('{0}:{1}' -f $x, ($values -join ''))
        }
        $lines += ("row $y  " + ($cells -join ' '))
    }
    $lines
}

function Get-QuadrantSamples {
    <#
    .SYNOPSIS
        The decoded component values at the four quadrant centres of an image.
    .DESCRIPTION
        The head of a decoded stream is one corner and says nothing about what a recolour did to
        the other three. The orientation raster has a different colour in each quadrant, so four
        readings at (25 %, 25 %), (75 %, 25 %), (25 %, 75 %) and (75 %, 75 %) state the whole
        answer: which colour each quadrant became, and whether the raster was turned.
    #>
    param([object] $Image)

    $memory = [Memory[byte]]::Empty
    if (-not $Image.TryGetBytesAsMemory([ref] $memory)) { return $null }
    $bytes = $memory.ToArray()

    $width = $Image.WidthInSamples
    $height = $Image.HeightInSamples
    $components = if ($height -gt 0 -and $width -gt 0) { [int] ($bytes.Length / ($width * $height)) } else { 0 }
    if ($components -lt 1 -or $components -gt 4) { return $null }

    $readings = @()
    foreach ($point in @(@(0.25, 0.25), @(0.75, 0.25), @(0.25, 0.75), @(0.75, 0.75))) {
        $x = [int] ($width * $point[0])
        $y = [int] ($height * $point[1])
        $at = (($y * $width) + $x) * $components
        if (($at + $components) -gt $bytes.Length) { continue }
        $values = @()
        for ($c = 0; $c -lt $components; $c++) { $values += $bytes[$at + $c].ToString('x2') }
        $readings += ('({0},{1})={2}' -f $x, $y, ($values -join ''))
    }
    $readings -join '  '
}

function Invoke-Read {
    Import-PdfPig

    foreach ($plan in (Select-Workbooks)) {
        $pdf = Join-Path $OutDir "$($plan.Id).pdf"
        if (-not (Test-Path $pdf)) { throw "No exported PDF at $pdf (run -Verb export first)." }

        $sidecar = Join-Path $OutDir "$($plan.Id).sheetpages.json"
        $sheetPages = if (Test-Path $sidecar) { Get-Content -LiteralPath $sidecar -Raw | ConvertFrom-Json } else { @() }

        Write-Host ''
        Write-Host "=== $($plan.Id).pdf ==="

        # Sheet -> page attribution, from the per-sheet counts read at export time. A sheet that
        # printed no page contributes none, so the walk consumes counts in worksheet order and the
        # mapping is exact rather than assumed to be one page per sheet.
        $pageOwner = @{}
        $atPage = 1
        foreach ($row in $sheetPages) {
            for ($i = 0; $i -lt $row.pages; $i++) { $pageOwner[$atPage] = $row.name; $atPage++ }
        }

        $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf)
        try {
            Write-Host "pages: $($document.NumberOfPages)   producer: $($document.Information.Producer)"
            for ($number = 1; $number -le $document.NumberOfPages; $number++) {
                $page = $document.GetPage($number)
                $owner = if ($pageOwner.ContainsKey($number)) { $pageOwner[$number] } else { '(unattributed)' }
                Write-Host ("-- page {0}  sheet '{1}'  {2:N1} x {3:N1} pt  rotate={4}  images={5}" -f `
                        $number, $owner, $page.Width, $page.Height, $page.Rotation.Value, $page.NumberOfImages)

                $draws = Get-ImageDraws -Page $page
                foreach ($draw in $draws) {
                    $reading = Get-MatrixReading -M $draw.ctm
                    $clipText = if ($null -eq $draw.clip) { 'none' }
                    else {
                        '[{0:N1} {1:N1} {2:N1} {3:N1}]' -f $draw.clip[0], $draw.clip[1], $draw.clip[2], $draw.clip[3]
                    }
                    Write-Host ("   Do {0,-8} cm {1}" -f $draw.name, (Format-Matrix -M $draw.ctm))
                    Write-Host ("      placed {0} x {1} pt at ({2}, {3}); rotation {4} deg; mirrored {5}; gs {6}; clip {7}" -f `
                            $reading.placedWidthPt, $reading.placedHeightPt, $reading.originX, $reading.originY,
                        $reading.rotationDeg, $reading.mirrored,
                        $(if ($draw.extGState) { $draw.extGState } else { 'none' }), $clipText)
                }

                foreach ($image in $page.GetImages()) {
                    $samples = Get-SampleRun -Image $image
                    $colourSpace = if ($null -eq $image.ColorSpaceDetails) { '(none - encoded payload)' }
                    else { $image.ColorSpaceDetails.Type }
                    Write-Host ("   XObject {0} x {1} px, {2} bpc, mask={3}, cs={4}" -f `
                            $image.WidthInSamples, $image.HeightInSamples, $image.BitsPerComponent,
                        $image.IsImageMask, $colourSpace)
                    Write-Host ("      dict  {0}" -f (Get-DictionarySummary -Dictionary $image.ImageDictionary))
                    Write-Host ("      bytes {0} ({1}) head {2}" -f $samples.total, $samples.kind, $samples.head)
                    if ($samples.ContainsKey('markers')) { Write-Host ("      jpeg markers {0}" -f $samples.markers) }
                    $quadrants = Get-QuadrantSamples -Image $image
                    if ($quadrants) { Write-Host ("      quadrants {0}" -f $quadrants) }
                    foreach ($line in @(Get-RampSamples -Image $image)) {
                        if ($line) { Write-Host ("      {0}" -f $line) }
                    }
                    if ($samples.kind -eq 'undecodable') {
                        $payload = Join-Path $OutDir ("{0}-p{1}-{2}.payload" -f $plan.Id, $number, $image.WidthInSamples)
                        Write-Host ("      payload  {0}" -f (Get-EncodedQuadrants -Image $image -Path $payload))
                        Write-Host ("      written  {0}" -f $payload)
                    }

                    $smask = $null
                    if ($image.ImageDictionary.TryGet([UglyToad.PdfPig.Tokens.NameToken]::Create('SMask'), [ref] $smask)) {
                        Write-Host ("      SMask present: {0}" -f $smask.ToString())
                    }
                }
            }
        }
        finally { $document.Dispose() }
    }
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ($Verb -in @('images', 'all')) { Invoke-Images }
if ($Verb -in @('author', 'all')) { Invoke-Author }
if ($Verb -in @('export', 'all')) { Invoke-Export }
if ($Verb -in @('read', 'all')) { Invoke-Read }
