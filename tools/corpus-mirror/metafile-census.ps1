#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Counts the EMF / EMF+ / WMF parts in a tree of workbooks, and the record types inside them.

.DESCRIPTION
    FS-01 §2.1 classifies a metafile part from its DECLARED content type and, failing that, its
    extension, and it opens no media part. This script is the opposite of that on purpose: it is a
    research instrument, not the engine, and it does open every metafile it finds and walk its
    record stream. Nothing under `src/` calls it, no gate depends on it, and its reading is not a
    verdict about a build — it answers one question, which RE-1227 asked: **what would a
    first-party metafile translator actually have to implement, and how often would it run?**

    Two readings come out, and they are independent:

    1. POPULATION — which workbooks carry an `image/x-emf` / `image/x-wmf` part at all. A workbook
       is counted once per metafile part, and a part two drawings embed is one part, which is the
       same shape as the sentence FS-01 §2.1 emits (W4102, once per part).

    2. RECORD CENSUS — for each metafile part, a histogram of its record types, resolved to their
       specification names. This is the sizing input: the cost of a translator is the number of
       DISTINCT record types real files use, not the number of files that carry one.

    The three formats are three separate record vocabularies, and the census keeps them apart:

    | format | vocabulary                                            | record types |
    |--------|-------------------------------------------------------|--------------|
    | EMF    | [MS-EMF] §2.1.1 RecordType (`EMR_*`)                   | 119          |
    | WMF    | [MS-WMF] §2.1.1.1 RecordType (`META_*`)                | 70           |
    | EMF+   | [MS-EMFPLUS] §2.1.1.1 RecordType (`EmfPlus*`)          | 58           |

    EMF+ is not a third file extension: it rides INSIDE an EMF, in `EMR_COMMENT` records whose
    comment data opens with the `EMR_COMMENT_EMFPLUS` signature `0x2B464D45` ([MS-EMF] §2.3.3.2).
    So an `.emf` part can carry two disjoint record streams, and a census that counted only the
    outer one would report a file full of `EMR_COMMENT` and conclude the file draws nothing. Both
    streams are walked and reported separately.

    The three name tables below were SCRAPED from the three specification pages rather than typed
    out, and the scrape is reproducible — see `tools/corpus-mirror/README.md` §5. An id the table
    does not know is never silently dropped: it is reported as `EMR_0x…` / `META_0x…` /
    `EmfPlus0x…` and counted under `unknownRecordTypes`, because a census whose unknowns vanish
    cannot distinguish "this file uses nothing exotic" from "this script cannot see what it uses".

    No network, no clock, no randomness: the output of two runs over the same tree is byte-identical.

.PARAMETER Root
    The tree to walk. Every `*.xlsx` / `*.xlsm` under it is opened as a package; every bare `*.emf`
    / `*.wmf` under it is censused directly. Defaults to `corpus` beside this repository — which
    FS-13 §1.1 keeps out of git, so a checkout that has never rebuilt its mirror has nothing here
    and the script says so rather than reporting an empty population as a finding.

.PARAMETER Json
    Where to write the machine-readable census. Defaults to
    `artifacts/corpus-mirror/metafile-census.json`.

.PARAMETER MaxRecords
    Cap on records walked per stream, so a malformed length field cannot spin. Default 200000.
    A stream that hits the cap is reported `truncated`.

.EXAMPLE
    pwsh -File tools/corpus-mirror/metafile-census.ps1

.EXAMPLE
    pwsh -File tools/corpus-mirror/metafile-census.ps1 -Root spec/fixtures -Json out.json
#>
[CmdletBinding()]
param(
    [string] $Root,
    [string] $Json,
    [int] $MaxRecords = 200000
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $Root) { $Root = Join-Path $repoRoot 'corpus' }
if (-not $Json) { $Json = Join-Path $repoRoot 'artifacts/corpus-mirror/metafile-census.json' }

Add-Type -AssemblyName System.IO.Compression.FileSystem

# --- Record vocabularies -------------------------------------------------------------------------
# [MS-EMF] §2.1.1 RecordType — 119 types, values 1..122 with 69, 107 and 117 unassigned.
$EmfNames = @{
    1 = 'EMR_HEADER'; 2 = 'EMR_POLYBEZIER'; 3 = 'EMR_POLYGON'; 4 = 'EMR_POLYLINE'
    5 = 'EMR_POLYBEZIERTO'; 6 = 'EMR_POLYLINETO'; 7 = 'EMR_POLYPOLYLINE'; 8 = 'EMR_POLYPOLYGON'
    9 = 'EMR_SETWINDOWEXTEX'; 10 = 'EMR_SETWINDOWORGEX'; 11 = 'EMR_SETVIEWPORTEXTEX'
    12 = 'EMR_SETVIEWPORTORGEX'; 13 = 'EMR_SETBRUSHORGEX'; 14 = 'EMR_EOF'; 15 = 'EMR_SETPIXELV'
    16 = 'EMR_SETMAPPERFLAGS'; 17 = 'EMR_SETMAPMODE'; 18 = 'EMR_SETBKMODE'
    19 = 'EMR_SETPOLYFILLMODE'; 20 = 'EMR_SETROP2'; 21 = 'EMR_SETSTRETCHBLTMODE'
    22 = 'EMR_SETTEXTALIGN'; 23 = 'EMR_SETCOLORADJUSTMENT'; 24 = 'EMR_SETTEXTCOLOR'
    25 = 'EMR_SETBKCOLOR'; 26 = 'EMR_OFFSETCLIPRGN'; 27 = 'EMR_MOVETOEX'; 28 = 'EMR_SETMETARGN'
    29 = 'EMR_EXCLUDECLIPRECT'; 30 = 'EMR_INTERSECTCLIPRECT'; 31 = 'EMR_SCALEVIEWPORTEXTEX'
    32 = 'EMR_SCALEWINDOWEXTEX'; 33 = 'EMR_SAVEDC'; 34 = 'EMR_RESTOREDC'
    35 = 'EMR_SETWORLDTRANSFORM'; 36 = 'EMR_MODIFYWORLDTRANSFORM'; 37 = 'EMR_SELECTOBJECT'
    38 = 'EMR_CREATEPEN'; 39 = 'EMR_CREATEBRUSHINDIRECT'; 40 = 'EMR_DELETEOBJECT'
    41 = 'EMR_ANGLEARC'; 42 = 'EMR_ELLIPSE'; 43 = 'EMR_RECTANGLE'; 44 = 'EMR_ROUNDRECT'
    45 = 'EMR_ARC'; 46 = 'EMR_CHORD'; 47 = 'EMR_PIE'; 48 = 'EMR_SELECTPALETTE'
    49 = 'EMR_CREATEPALETTE'; 50 = 'EMR_SETPALETTEENTRIES'; 51 = 'EMR_RESIZEPALETTE'
    52 = 'EMR_REALIZEPALETTE'; 53 = 'EMR_EXTFLOODFILL'; 54 = 'EMR_LINETO'; 55 = 'EMR_ARCTO'
    56 = 'EMR_POLYDRAW'; 57 = 'EMR_SETARCDIRECTION'; 58 = 'EMR_SETMITERLIMIT'; 59 = 'EMR_BEGINPATH'
    60 = 'EMR_ENDPATH'; 61 = 'EMR_CLOSEFIGURE'; 62 = 'EMR_FILLPATH'; 63 = 'EMR_STROKEANDFILLPATH'
    64 = 'EMR_STROKEPATH'; 65 = 'EMR_FLATTENPATH'; 66 = 'EMR_WIDENPATH'; 67 = 'EMR_SELECTCLIPPATH'
    68 = 'EMR_ABORTPATH'; 70 = 'EMR_COMMENT'; 71 = 'EMR_FILLRGN'; 72 = 'EMR_FRAMERGN'
    73 = 'EMR_INVERTRGN'; 74 = 'EMR_PAINTRGN'; 75 = 'EMR_EXTSELECTCLIPRGN'; 76 = 'EMR_BITBLT'
    77 = 'EMR_STRETCHBLT'; 78 = 'EMR_MASKBLT'; 79 = 'EMR_PLGBLT'; 80 = 'EMR_SETDIBITSTODEVICE'
    81 = 'EMR_STRETCHDIBITS'; 82 = 'EMR_EXTCREATEFONTINDIRECTW'; 83 = 'EMR_EXTTEXTOUTA'
    84 = 'EMR_EXTTEXTOUTW'; 85 = 'EMR_POLYBEZIER16'; 86 = 'EMR_POLYGON16'; 87 = 'EMR_POLYLINE16'
    88 = 'EMR_POLYBEZIERTO16'; 89 = 'EMR_POLYLINETO16'; 90 = 'EMR_POLYPOLYLINE16'
    91 = 'EMR_POLYPOLYGON16'; 92 = 'EMR_POLYDRAW16'; 93 = 'EMR_CREATEMONOBRUSH'
    94 = 'EMR_CREATEDIBPATTERNBRUSHPT'; 95 = 'EMR_EXTCREATEPEN'; 96 = 'EMR_POLYTEXTOUTA'
    97 = 'EMR_POLYTEXTOUTW'; 98 = 'EMR_SETICMMODE'; 99 = 'EMR_CREATECOLORSPACE'
    100 = 'EMR_SETCOLORSPACE'; 101 = 'EMR_DELETECOLORSPACE'; 102 = 'EMR_GLSRECORD'
    103 = 'EMR_GLSBOUNDEDRECORD'; 104 = 'EMR_PIXELFORMAT'; 105 = 'EMR_DRAWESCAPE'
    106 = 'EMR_EXTESCAPE'; 108 = 'EMR_SMALLTEXTOUT'; 109 = 'EMR_FORCEUFIMAPPING'
    110 = 'EMR_NAMEDESCAPE'; 111 = 'EMR_COLORCORRECTPALETTE'; 112 = 'EMR_SETICMPROFILEA'
    113 = 'EMR_SETICMPROFILEW'; 114 = 'EMR_ALPHABLEND'; 115 = 'EMR_SETLAYOUT'
    116 = 'EMR_TRANSPARENTBLT'; 118 = 'EMR_GRADIENTFILL'; 119 = 'EMR_SETLINKEDUFIS'
    120 = 'EMR_SETTEXTJUSTIFICATION'; 121 = 'EMR_COLORMATCHTOTARGETW'; 122 = 'EMR_CREATECOLORSPACEW'
}

# [MS-WMF] §2.1.1.1 RecordType — 70 types. The low byte of the function code is the record's own
# id; the high nibble is its parameter-word count, which is why the values are not contiguous.
$WmfNames = @{
    0x0000 = 'META_EOF'; 0x001E = 'META_SAVEDC'; 0x0035 = 'META_REALIZEPALETTE'
    0x0037 = 'META_SETPALENTRIES'; 0x00F7 = 'META_CREATEPALETTE'; 0x0102 = 'META_SETBKMODE'
    0x0103 = 'META_SETMAPMODE'; 0x0104 = 'META_SETROP2'; 0x0105 = 'META_SETRELABS'
    0x0106 = 'META_SETPOLYFILLMODE'; 0x0107 = 'META_SETSTRETCHBLTMODE'
    0x0108 = 'META_SETTEXTCHAREXTRA'; 0x0127 = 'META_RESTOREDC'; 0x012A = 'META_INVERTREGION'
    0x012B = 'META_PAINTREGION'; 0x012C = 'META_SELECTCLIPREGION'; 0x012D = 'META_SELECTOBJECT'
    0x012E = 'META_SETTEXTALIGN'; 0x0139 = 'META_RESIZEPALETTE'
    0x0142 = 'META_DIBCREATEPATTERNBRUSH'; 0x0149 = 'META_SETLAYOUT'; 0x01F0 = 'META_DELETEOBJECT'
    0x01F9 = 'META_CREATEPATTERNBRUSH'; 0x0201 = 'META_SETBKCOLOR'; 0x0209 = 'META_SETTEXTCOLOR'
    0x020A = 'META_SETTEXTJUSTIFICATION'; 0x020B = 'META_SETWINDOWORG'; 0x020C = 'META_SETWINDOWEXT'
    0x020D = 'META_SETVIEWPORTORG'; 0x020E = 'META_SETVIEWPORTEXT'; 0x020F = 'META_OFFSETWINDOWORG'
    0x0211 = 'META_OFFSETVIEWPORTORG'; 0x0213 = 'META_LINETO'; 0x0214 = 'META_MOVETO'
    0x0220 = 'META_OFFSETCLIPRGN'; 0x0228 = 'META_FILLREGION'; 0x0231 = 'META_SETMAPPERFLAGS'
    0x0234 = 'META_SELECTPALETTE'; 0x02FA = 'META_CREATEPENINDIRECT'
    0x02FB = 'META_CREATEFONTINDIRECT'; 0x02FC = 'META_CREATEBRUSHINDIRECT'; 0x0324 = 'META_POLYGON'
    0x0325 = 'META_POLYLINE'; 0x0410 = 'META_SCALEWINDOWEXT'; 0x0412 = 'META_SCALEVIEWPORTEXT'
    0x0415 = 'META_EXCLUDECLIPRECT'; 0x0416 = 'META_INTERSECTCLIPRECT'; 0x0418 = 'META_ELLIPSE'
    0x0419 = 'META_FLOODFILL'; 0x041B = 'META_RECTANGLE'; 0x041F = 'META_SETPIXEL'
    0x0429 = 'META_FRAMEREGION'; 0x0436 = 'META_ANIMATEPALETTE'; 0x0521 = 'META_TEXTOUT'
    0x0538 = 'META_POLYPOLYGON'; 0x0548 = 'META_EXTFLOODFILL'; 0x061C = 'META_ROUNDRECT'
    0x061D = 'META_PATBLT'; 0x0626 = 'META_ESCAPE'; 0x06FF = 'META_CREATEREGION'; 0x0817 = 'META_ARC'
    0x081A = 'META_PIE'; 0x0830 = 'META_CHORD'; 0x0922 = 'META_BITBLT'; 0x0940 = 'META_DIBBITBLT'
    0x0A32 = 'META_EXTTEXTOUT'; 0x0B23 = 'META_STRETCHBLT'; 0x0B41 = 'META_DIBSTRETCHBLT'
    0x0D33 = 'META_SETDIBTODEV'; 0x0F43 = 'META_STRETCHDIB'
}

# [MS-EMFPLUS] §2.1.1.1 RecordType — 58 types, 0x4001..0x403A contiguous.
$EmfPlusNames = @{
    0x4001 = 'EmfPlusHeader'; 0x4002 = 'EmfPlusEndOfFile'; 0x4003 = 'EmfPlusComment'
    0x4004 = 'EmfPlusGetDC'; 0x4005 = 'EmfPlusMultiFormatStart'
    0x4006 = 'EmfPlusMultiFormatSection'; 0x4007 = 'EmfPlusMultiFormatEnd'; 0x4008 = 'EmfPlusObject'
    0x4009 = 'EmfPlusClear'; 0x400A = 'EmfPlusFillRects'; 0x400B = 'EmfPlusDrawRects'
    0x400C = 'EmfPlusFillPolygon'; 0x400D = 'EmfPlusDrawLines'; 0x400E = 'EmfPlusFillEllipse'
    0x400F = 'EmfPlusDrawEllipse'; 0x4010 = 'EmfPlusFillPie'; 0x4011 = 'EmfPlusDrawPie'
    0x4012 = 'EmfPlusDrawArc'; 0x4013 = 'EmfPlusFillRegion'; 0x4014 = 'EmfPlusFillPath'
    0x4015 = 'EmfPlusDrawPath'; 0x4016 = 'EmfPlusFillClosedCurve'; 0x4017 = 'EmfPlusDrawClosedCurve'
    0x4018 = 'EmfPlusDrawCurve'; 0x4019 = 'EmfPlusDrawBeziers'; 0x401A = 'EmfPlusDrawImage'
    0x401B = 'EmfPlusDrawImagePoints'; 0x401C = 'EmfPlusDrawString'
    0x401D = 'EmfPlusSetRenderingOrigin'; 0x401E = 'EmfPlusSetAntiAliasMode'
    0x401F = 'EmfPlusSetTextRenderingHint'; 0x4020 = 'EmfPlusSetTextContrast'
    0x4021 = 'EmfPlusSetInterpolationMode'; 0x4022 = 'EmfPlusSetPixelOffsetMode'
    0x4023 = 'EmfPlusSetCompositingMode'; 0x4024 = 'EmfPlusSetCompositingQuality'
    0x4025 = 'EmfPlusSave'; 0x4026 = 'EmfPlusRestore'; 0x4027 = 'EmfPlusBeginContainer'
    0x4028 = 'EmfPlusBeginContainerNoParams'; 0x4029 = 'EmfPlusEndContainer'
    0x402A = 'EmfPlusSetWorldTransform'; 0x402B = 'EmfPlusResetWorldTransform'
    0x402C = 'EmfPlusMultiplyWorldTransform'; 0x402D = 'EmfPlusTranslateWorldTransform'
    0x402E = 'EmfPlusScaleWorldTransform'; 0x402F = 'EmfPlusRotateWorldTransform'
    0x4030 = 'EmfPlusSetPageTransform'; 0x4031 = 'EmfPlusResetClip'; 0x4032 = 'EmfPlusSetClipRect'
    0x4033 = 'EmfPlusSetClipPath'; 0x4034 = 'EmfPlusSetClipRegion'; 0x4035 = 'EmfPlusOffsetClip'
    0x4036 = 'EmfPlusDrawDriverstring'; 0x4037 = 'EmfPlusStrokeFillPath'
    0x4038 = 'EmfPlusSerializableObject'; 0x4039 = 'EmfPlusSetTSGraphics'; 0x403A = 'EmfPlusSetTSClip'
}

# The content types [MS-ODRAWXML]/ECMA-376 packages declare for a metafile part. FS-01 §2.1 reads
# the declaration first and the extension only as a fallback; this census records WHICH of the two
# identified each part, because a package that declares nothing is a different finding from one
# that declares `image/x-emf`.
$MetafileContentTypes = @{
    'image/x-emf'                = 'emf'
    'image/emf'                  = 'emf'
    'image/x-wmf'                = 'wmf'
    'image/wmf'                  = 'wmf'
    'application/x-msmetafile'   = 'wmf'
    'application/emf'            = 'emf'
    'application/wmf'            = 'wmf'
}

# --- Record walkers ------------------------------------------------------------------------------

function Get-EmfRecordCensus {
    param([byte[]] $Bytes, [int] $Cap)

    $emf = [ordered]@{}
    $plus = [ordered]@{}
    $unknownEmf = [System.Collections.Generic.List[int]]::new()
    $unknownPlus = [System.Collections.Generic.List[int]]::new()
    $notes = [System.Collections.Generic.List[string]]::new()

    $len = $Bytes.Length
    $off = 0
    $walked = 0
    while ($off + 8 -le $len -and $walked -lt $Cap) {
        $type = [BitConverter]::ToUInt32($Bytes, $off)
        $size = [BitConverter]::ToUInt32($Bytes, $off + 4)
        if ($size -lt 8 -or ($size % 4) -ne 0 -or $off + $size -gt $len) {
            $notes.Add("emf: record $walked at offset $off declares nSize $size, which does not fit; stream abandoned")
            break
        }
        $name = if ($EmfNames.ContainsKey([int]$type)) { $EmfNames[[int]$type] }
                else { $unknownEmf.Add([int]$type); ('EMR_0x{0:X8}' -f $type) }
        if ($emf.Contains($name)) { $emf[$name] = $emf[$name] + 1 } else { $emf[$name] = 1 }

        # EMF+ rides inside EMR_COMMENT: [MS-EMF] §2.3.3.2's EMR_COMMENT_EMFPLUS, signature "EMF+".
        if ($type -eq 70 -and $off + 16 -le $len) {
            $dataSize = [BitConverter]::ToUInt32($Bytes, $off + 8)
            $sig = [BitConverter]::ToUInt32($Bytes, $off + 12)
            if ($sig -eq 0x2B464D45) {
                $pOff = $off + 16
                $pEnd = [Math]::Min([int]($off + 12 + $dataSize), [int]($off + $size))
                while ($pOff + 12 -le $pEnd -and $walked -lt $Cap) {
                    $pType = [BitConverter]::ToUInt16($Bytes, $pOff)
                    $pSize = [BitConverter]::ToUInt32($Bytes, $pOff + 4)
                    if ($pSize -lt 12 -or ($pSize % 4) -ne 0 -or $pOff + $pSize -gt $pEnd) {
                        $notes.Add("emfplus: record at offset $pOff declares Size $pSize, which does not fit; stream abandoned")
                        break
                    }
                    $pName = if ($EmfPlusNames.ContainsKey([int]$pType)) { $EmfPlusNames[[int]$pType] }
                             else { $unknownPlus.Add([int]$pType); ('EmfPlus0x{0:X4}' -f $pType) }
                    if ($plus.Contains($pName)) { $plus[$pName] = $plus[$pName] + 1 } else { $plus[$pName] = 1 }
                    $pOff += [int]$pSize
                    $walked++
                }
            }
        }

        $off += [int]$size
        $walked++
        if ($type -eq 14) { break }   # EMR_EOF
    }
    if ($walked -ge $Cap) { $notes.Add("emf: record cap $Cap reached; census truncated") }

    return @{
        emf                 = $emf
        emfPlus             = $plus
        unknownRecordTypes  = @($unknownEmf | Sort-Object -Unique)
        unknownPlusTypes    = @($unknownPlus | Sort-Object -Unique)
        notes               = @($notes)
    }
}

function Get-WmfRecordCensus {
    param([byte[]] $Bytes, [int] $Cap)

    $wmf = [ordered]@{}
    $unknown = [System.Collections.Generic.List[int]]::new()
    $notes = [System.Collections.Generic.List[string]]::new()

    $len = $Bytes.Length
    $off = 0
    $placeable = $false
    # 0x9AC6CDD7 written as a long: PowerShell parses a bare 0x9AC6CDD7 as a NEGATIVE Int32, and the
    # comparison against the UInt32 the reader returns is then false for every placeable WMF there is.
    if ($len -ge 22 -and [BitConverter]::ToUInt32($Bytes, 0) -eq 0x9AC6CDD7L) {
        $placeable = $true   # Aldus placeable header, [MS-WMF] §2.3.2.3
        $off = 22
    }
    if ($off + 18 -gt $len) {
        $notes.Add('wmf: no room for a METAHEADER after the placeable header')
        return @{ wmf = $wmf; placeable = $placeable; unknownRecordTypes = @(); notes = @($notes) }
    }
    $off += 18   # METAHEADER, [MS-WMF] §2.3.2.2

    $walked = 0
    while ($off + 6 -le $len -and $walked -lt $Cap) {
        $sizeWords = [BitConverter]::ToUInt32($Bytes, $off)
        $func = [BitConverter]::ToUInt16($Bytes, $off + 4)
        $sizeBytes = [long]$sizeWords * 2
        if ($sizeBytes -lt 6 -or $off + $sizeBytes -gt $len) {
            $notes.Add("wmf: record $walked at offset $off declares RecordSize $sizeWords words, which does not fit; stream abandoned")
            break
        }
        $name = if ($WmfNames.ContainsKey([int]$func)) { $WmfNames[[int]$func] }
                else { $unknown.Add([int]$func); ('META_0x{0:X4}' -f $func) }
        if ($wmf.Contains($name)) { $wmf[$name] = $wmf[$name] + 1 } else { $wmf[$name] = 1 }
        $off += [int]$sizeBytes
        $walked++
        if ($func -eq 0) { break }   # META_EOF
    }
    if ($walked -ge $Cap) { $notes.Add("wmf: record cap $Cap reached; census truncated") }

    return @{
        wmf                = $wmf
        placeable          = $placeable
        unknownRecordTypes = @($unknown | Sort-Object -Unique)
        notes              = @($notes)
    }
}

# --- Package walk --------------------------------------------------------------------------------

function Get-PackageMetafileParts {
    param([string] $Path)

    $found = [System.Collections.Generic.List[object]]::new()
    $zip = $null
    try { $zip = [System.IO.Compression.ZipFile]::OpenRead($Path) }
    catch { return @{ parts = @(); error = "not readable as a package: $($_.Exception.Message)" } }

    try {
        $defaults = @{}
        $overrides = @{}
        $ct = $zip.Entries | Where-Object { $_.FullName -eq '[Content_Types].xml' } | Select-Object -First 1
        if ($ct) {
            $reader = New-Object System.IO.StreamReader($ct.Open())
            try { $xml = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
            foreach ($n in $xml.Types.ChildNodes) {
                if ($n.LocalName -eq 'Default' -and $n.Extension) { $defaults[$n.Extension.ToLowerInvariant()] = $n.ContentType }
                elseif ($n.LocalName -eq 'Override' -and $n.PartName) { $overrides[$n.PartName.TrimStart('/')] = $n.ContentType }
            }
        }

        foreach ($e in $zip.Entries) {
            if ($e.FullName.EndsWith('/')) { continue }
            $ext = [System.IO.Path]::GetExtension($e.FullName).TrimStart('.').ToLowerInvariant()
            $declared = if ($overrides.ContainsKey($e.FullName)) { $overrides[$e.FullName] }
                        elseif ($defaults.ContainsKey($ext)) { $defaults[$ext] }
                        else { $null }

            $format = $null
            $basis = $null
            if ($declared -and $MetafileContentTypes.ContainsKey($declared.ToLowerInvariant())) {
                $format = $MetafileContentTypes[$declared.ToLowerInvariant()]
                $basis = 'declared'
            } elseif ($ext -eq 'emf' -or $ext -eq 'wmf') {
                $format = $ext
                $basis = if ($declared) { 'extension-over-unrecognised-declaration' } else { 'extension-undeclared' }
            }
            if (-not $format) { continue }

            $buf = New-Object byte[] $e.Length
            $s = $e.Open()
            try {
                $read = 0
                while ($read -lt $buf.Length) {
                    $n = $s.Read($buf, $read, $buf.Length - $read)
                    if ($n -le 0) { break }
                    $read += $n
                }
            } finally { $s.Dispose() }

            $found.Add([pscustomobject]@{
                part            = $e.FullName
                bytes           = [int]$e.Length
                declared        = $declared
                format          = $format
                identificationBasis = $basis
                payload         = $buf
            })
        }
    } finally { $zip.Dispose() }

    return @{ parts = @($found | Sort-Object part); error = $null }
}

function Get-PartCensus {
    param([pscustomobject] $Part, [int] $Cap)

    if ($Part.format -eq 'emf') {
        $c = Get-EmfRecordCensus -Bytes $Part.payload -Cap $Cap
        return [ordered]@{
            part                = $Part.part
            bytes               = $Part.bytes
            declaredContentType = $Part.declared
            format              = if (($c.emfPlus.Keys | Measure-Object).Count -gt 0) { 'emf+emfplus' } else { 'emf' }
            identificationBasis = $Part.identificationBasis
            emfRecords          = $c.emf
            emfPlusRecords      = $c.emfPlus
            unknownEmfTypes     = $c.unknownRecordTypes
            unknownEmfPlusTypes = $c.unknownPlusTypes
            notes               = $c.notes
        }
    }

    $c = Get-WmfRecordCensus -Bytes $Part.payload -Cap $Cap
    return [ordered]@{
        part                = $Part.part
        bytes               = $Part.bytes
        declaredContentType = $Part.declared
        format              = 'wmf'
        identificationBasis = $Part.identificationBasis
        placeable           = $c.placeable
        wmfRecords          = $c.wmf
        unknownWmfTypes     = $c.unknownRecordTypes
        notes               = $c.notes
    }
}

# --- Run -----------------------------------------------------------------------------------------

if (-not (Test-Path $Root)) {
    Write-Host "metafile-census: '$Root' does not exist."
    Write-Host '  FS-13 §1.1 keeps corpus/ out of git, so a checkout that has not rebuilt its mirror has'
    Write-Host '  nothing to census. tools/corpus-mirror/README.md §1 rebuilds the Apache POI half; pass'
    Write-Host '  -Root at any tree of workbooks to census that instead.'
    exit 0
}

$rootFull = (Resolve-Path $Root).Path
$workbooks = @(Get-ChildItem -Path $rootFull -Recurse -File -Include *.xlsx, *.xlsm -ErrorAction SilentlyContinue | Sort-Object FullName)
$bare = @(Get-ChildItem -Path $rootFull -Recurse -File -Include *.emf, *.wmf -ErrorAction SilentlyContinue | Sort-Object FullName)

$carriers = [System.Collections.Generic.List[object]]::new()
$unreadable = [System.Collections.Generic.List[object]]::new()

function Get-RelativeName {
    param([string] $Full, [string] $Base)
    $rel = $Full.Substring($Base.Length).TrimStart([char]'\', [char]'/')
    return ($rel -replace '\\', '/')
}

foreach ($wb in $workbooks) {
    $rel = Get-RelativeName -Full $wb.FullName -Base $rootFull
    $r = Get-PackageMetafileParts -Path $wb.FullName
    if ($r.error) {
        $unreadable.Add([ordered]@{ file = $rel; error = $r.error })
        continue
    }
    if ($r.parts.Count -eq 0) { continue }
    $carriers.Add([ordered]@{
        file  = $rel
        kind  = 'package'
        parts = @($r.parts | ForEach-Object { Get-PartCensus -Part $_ -Cap $MaxRecords })
    })
}

foreach ($f in $bare) {
    $ext = $f.Extension.TrimStart('.').ToLowerInvariant()
    $p = [pscustomobject]@{
        part = $f.Name; bytes = [int]$f.Length; declared = $null; format = $ext
        identificationBasis = 'extension-undeclared'; payload = [System.IO.File]::ReadAllBytes($f.FullName)
    }
    $carriers.Add([ordered]@{
        file  = (Get-RelativeName -Full $f.FullName -Base $rootFull)
        kind  = 'bare'
        parts = @(Get-PartCensus -Part $p -Cap $MaxRecords)
    })
}

# Roll the per-part histograms up into one vocabulary-wide reading per format.
$rollup = @{ emf = [ordered]@{}; wmf = [ordered]@{}; emfPlus = [ordered]@{} }
$partCount = 0
foreach ($c in $carriers) {
    foreach ($p in $c.parts) {
        $partCount++
        foreach ($pair in @(
                @{ src = 'emfRecords'; dst = 'emf' }
                @{ src = 'wmfRecords'; dst = 'wmf' }
                @{ src = 'emfPlusRecords'; dst = 'emfPlus' })) {
            if (-not $p.Contains($pair.src)) { continue }
            foreach ($k in $p[$pair.src].Keys) {
                $t = $rollup[$pair.dst]
                if ($t.Contains($k)) { $t[$k] = $t[$k] + $p[$pair.src][$k] } else { $t[$k] = $p[$pair.src][$k] }
            }
        }
    }
}

$vocabulary = @{ emf = $EmfNames.Count; wmf = $WmfNames.Count; emfPlus = $EmfPlusNames.Count }
$summary = [ordered]@{}
foreach ($f in @('emf', 'wmf', 'emfPlus')) {
    $summary[$f] = [ordered]@{
        distinctRecordTypesSeen = ($rollup[$f].Keys | Measure-Object).Count
        recordTypesInSpec       = $vocabulary[$f]
        totalRecords            = (($rollup[$f].Values | Measure-Object -Sum).Sum ?? 0)
        byType                  = [ordered]@{}
    }
    foreach ($k in ($rollup[$f].Keys | Sort-Object)) { $summary[$f].byType[$k] = $rollup[$f][$k] }
}

$census = [ordered]@{
    schemaVersion   = 1
    root            = $rootFull -replace '\\', '/'
    workbooksWalked = $workbooks.Count
    bareFilesWalked = $bare.Count
    carrierFiles    = $carriers.Count
    metafileParts   = $partCount
    unreadable      = @($unreadable)
    summary         = $summary
    carriers        = @($carriers)
}

$outDir = Split-Path -Parent $Json
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
$census | ConvertTo-Json -Depth 12 | Set-Content -Path $Json -Encoding utf8NoBOM

Write-Host "metafile-census over $($rootFull)"
Write-Host "  workbooks walked        : $($workbooks.Count)"
Write-Host "  bare .emf/.wmf walked   : $($bare.Count)"
Write-Host "  files carrying metafiles: $($carriers.Count)"
Write-Host "  metafile parts          : $partCount"
foreach ($f in @('emf', 'wmf', 'emfPlus')) {
    Write-Host ("  {0,-8} record types seen : {1} of {2} in the specification" -f $f, $summary[$f].distinctRecordTypesSeen, $summary[$f].recordTypesInSpec)
}
if ($partCount -gt 0) {
    Write-Host ''
    foreach ($f in @('emf', 'wmf', 'emfPlus')) {
        if ($summary[$f].distinctRecordTypesSeen -eq 0) { continue }
        Write-Host "  --- $f ---"
        foreach ($k in $summary[$f].byType.Keys) { Write-Host ("    {0,-32} {1}" -f $k, $summary[$f].byType[$k]) }
    }
}
if ($unreadable.Count -gt 0) { Write-Host "  files not readable as a package: $($unreadable.Count)" }
Write-Host "  census written to $Json"

exit 0
