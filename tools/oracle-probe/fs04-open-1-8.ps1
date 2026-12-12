#Requires -Version 7
<#
.SYNOPSIS
    FS-04 open decisions 1-8, 11 and 13 — what desktop Excel does with the ten probe workbooks
    under `spec/fixtures/CF/open-*/`.

.DESCRIPTION
    Drives licensed desktop Excel over COM against the committed probe inputs and produces the
    read-out paths recorded in the unpublished oracle-probe record FS-04-open-<n>:

      verdicts — opens every one of the ten under the FS-13 §2.2 pinned settings and reports the
                 verdict. This is the row `spec/excel-verdicts.json` carries, and it is the only
                 verb that touches the three workbooks queued to the FS-13 rig: a file-level "Excel
                 loads these bytes" is not an answer to their open decision.
      display  — Range.DisplayFormat.Interior for every cell of the matching-semantics probes
                 (Open 1, 2, 4, 5, 8). DisplayFormat is Excel's own resolved formatting WITH
                 conditional formatting applied, so it reports which rule matched which cell
                 without a human reading a screenshot.
      export   — ExportAsFixedFormat for the two geometry probes (Open 6, 7), then inflates the
                 page content streams and prints every painted rectangle and placed image in
                 points, CTM applied. This is the authoritative path: Rendlio matches Excel's
                 print, not its UI.
      all      — the three in that order.

    Output goes to `oracle-output/FS-04-open-1-8/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the records plus the
    fixture bytes; this script exists so the numbers can be re-derived instead of trusted.

.NOTES
    Deviates from FS-13 §2 the same way `fs04-open-9.ps1` does: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build instead of pinning a channel. Every
    §2.2 setting IS applied, verbatim, below.

    `display` and `export` deliberately cover only the SEVEN dev-box-eligible probes. The other
    three — Open 3 (a text rule over a numeric cell), Open 11 (a negative bar's border) and
    Open 13 (a twinned bar's zero anchor) — are queued to the FS-13 oracle rig: Open 3 because
    both candidate serializations carry locale-dependent separators, Open 11 because its own FS
    row names the rig for the export, Open 13 because its answer is read off an exported PDF,
    which FS-13 §2.2 makes a rig reading. Settling any of the three on one dev box is the thing
    the RE-34 precedent forbids. Opens 3 and 11 were dispatched together with Open 17 and refused
    (the unpublished oracle-probe record FS-04-open-3-11-17); Open 13's input was authored later
    (RE-1179) and no run has ever been dispatched for it, so it is in no refusal record.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs04-open-1-8.ps1 -Verb verdicts
#>
[CmdletBinding()]
param(
    [ValidateSet('verdicts', 'display', 'export', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-04-open-1-8'

# --- FS-13 §2.2 pinned settings, and the Workbooks.Open / ExportAsFixedFormat argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0
$XlTypePDF = 0
$XlQualityStandard = 0
$XlNone = -4142

# Every cell of a rectangular block, column-major — which is the order a per-rule reading is read
# in, because one column IS one rule in every display probe here.
function Block([string] $columns, [int] $first, [int] $last) {
    $cells = @()
    foreach ($column in $columns.ToCharArray()) {
        foreach ($row in $first..$last) { $cells += "$column$row" }
    }

    return $cells
}

# Every probe input, in open-decision order. `Cells` is the read-out set for `display`; an empty
# one means the fixture is not a display probe.
$Probes = @(
    @{ Open = '1'; Fixture = 'CF/open-1-mixed-type-ordering'; Kind = 'display'; Cells = (Block 'ABCDEFG' 2 6) }
    @{ Open = '2'; Fixture = 'CF/open-2-reversed-between'; Kind = 'display'; Cells = (Block 'ABCD' 2 8) }
    @{ Open = '3'; Fixture = 'CF/open-3-text-rule-numeric-serialization'; Kind = 'queued'; Cells = @() }
    @{ Open = '4'; Fixture = 'CF/open-4-duplicate-keying'; Kind = 'display'; Cells = (Block 'ABCDEFGHI' 2 4) }
    # Two blocks, and the second one is not more of the same: A-I ask the rounding question at
    # n = 7, J-M ask what `@rank="0"` means at n = 20, which is the smallest scope where the two
    # candidate models predict different counts on both branches.
    @{ Open = '5'; Fixture = 'CF/open-5-top10-percent-rounding'; Kind = 'display'; Cells = (Block 'ABCDEFGHI' 2 8) + (Block 'JKLM' 2 21) }
    @{ Open = '6'; Fixture = 'CF/open-6-data-bar-automatic-axis'; Kind = 'export'; Cells = @() }
    @{ Open = '7'; Fixture = 'CF/open-7-icon-glyph-metrics'; Kind = 'export'; Cells = @() }
    @{ Open = '8'; Fixture = 'CF/open-8-color-scale-degenerate'; Kind = 'display'; Cells = (Block 'ABCD' 2 6) }
    @{ Open = '11'; Fixture = 'CF/open-11-negative-border-color-absent'; Kind = 'queued'; Cells = @() }

    # Queued like 3 and 11, and for the row's own reason rather than for theirs: Open 13's answer
    # is a bar's zero anchor read off an exported PDF, which is a rig reading under FS-13 §2.2 and
    # not something a dev box may settle. Its `verdicts` verb still opens it, which is how the
    # ledger row and the README's "opens" were observed.
    @{ Open = '13'; Fixture = 'CF/open-13-x14-cfvo-twin'; Kind = 'queued'; Cells = @() }
)

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched. Same rule as fs04-open-9.ps1, and for the same reason: this script is meant to
# be re-run, and a blanket sweep force-closes somebody's unsaved workbook with no recovery dialog.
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

# FS-13 §2.2 pins four settings on this call and the driver makes exactly those four; every other
# parameter is `[Type]::Missing`, so the object model's own default stands wherever §2.2 pins
# nothing. The ordinals matter more than they look, because CorruptLoad is the LAST of fifteen:
#
#   1 Filename          6 WriteResPassword           11 Notify
#   2 UpdateLinks       7 IgnoreReadOnlyRecommended   12 Converter
#   3 ReadOnly          8 Origin                      13 AddToMru
#   4 Format            9 Delimiter                   14 Local
#   5 Password         10 Editable                    15 CorruptLoad
#
# Invoked through `Type.InvokeMember` rather than `$excel.Workbooks.Open(...)`. That is ADR-013's
# shape — "passed by ordinal with `Type.Missing` in the gaps", the way `ExcelProbe.cs` under
# `tools/fixture-verdicts` does it — and here it is the only route to parameter 15: PowerShell's COM
# adapter refuses the fifteen-argument call in EVERY form measured, with `Missing parameter does not
# have a default value` for `[Type]::Missing` or `$false` in Local, and `Unable to get the Open
# property of the Workbooks class` with every slot filled. A fourteen-argument call is accepted,
# and silently puts CorruptLoad's value in Local. Measured, with RE-620's test results; the reading
# that the value does land in CorruptLoad is the same call with `xlExtractData` (2), which opens the
# workbook with its conditional formatting stripped where `xlNormalLoad` keeps all seven rules.
function Open-Probe([object] $excel, [string] $path) {
    $books = $excel.Workbooks
    return $books.GetType().InvokeMember(
        'Open', [System.Reflection.BindingFlags]::InvokeMethod, $null, $books,
        @($path, 0, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $XlNormalLoad))
}

function Stop-Excel([object] $workbook, [object] $excel) {
    if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue

    # WAIT for them, and do it here rather than trusting the kill. A killed process lingers for a
    # moment, and `-Verb all` runs three phases back to back: without this the next phase's
    # New-Excel snapshots a dying instance as PRE-EXISTING, which makes it un-killable for the
    # rest of the run — the one leak this driver must not have, because a surviving EXCEL.EXE
    # holds a handle on the worktree.
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

# The four-part build string the probe records state. `Application.Build` gives only the third
# part, and FS-13 §2.4's re-baseline is against a full build, so the record must carry one.
function Get-ExcelBuild([object] $excel) {
    $path = $excel.Path
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $path $name
        if (Test-Path $exe) { return (Get-Item $exe).VersionInfo.ProductVersion }
    }

    return "$($excel.Version).$($excel.Build)"
}

function Fixture([string] $id) { Join-Path $RepoRoot "spec/fixtures/$id/input.xlsx" }

# --- verdicts -----------------------------------------------------------------------------------

function Invoke-Verdicts {
    $excel = $null
    try {
        $excel = New-Excel
        ''
        "=== Excel verdicts (build $(Get-ExcelBuild $excel)) ==="
        foreach ($probe in $Probes) {
            $path = Fixture $probe.Fixture
            $hash = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
            $workbook = $null
            try {
                $workbook = Open-Probe $excel $path
                "{0,-42} opens    {1}" -f $probe.Fixture, $hash
            }
            catch {
                "{0,-42} REFUSES  {1}  ({2})" -f $probe.Fixture, $hash, ($_.Exception.Message -replace '\s+', ' ')
            }
            finally {
                if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
            }
        }
    }
    finally { Stop-Excel $null $excel }
}

# --- display ------------------------------------------------------------------------------------

# Excel's resolved interior for one cell, conditional formatting applied. Pattern is reported
# beside Colour because they answer different questions: xlNone means the cell has no fill at all,
# and a cell with no fill still reports Colour 16777215 — which is also the code for a white one.
function Read-DisplayFill([object] $sheet, [string] $cell) {
    $interior = $sheet.Range($cell).DisplayFormat.Interior
    $pattern = $interior.Pattern
    if ($pattern -eq $XlNone) { return 'none' }

    $bgr = [int] $interior.Color
    $r = $bgr -band 0xFF
    $g = ($bgr -shr 8) -band 0xFF
    $b = ($bgr -shr 16) -band 0xFF
    return ('#{0:X2}{1:X2}{2:X2}' -f $r, $g, $b)
}

function Invoke-Display {
    $excel = $null
    try {
        $excel = New-Excel
        ''
        "=== resolved DisplayFormat.Interior (build $(Get-ExcelBuild $excel)) ==="
        foreach ($probe in ($Probes | Where-Object { $_.Kind -eq 'display' })) {
            $workbook = $null
            try {
                $workbook = Open-Probe $excel (Fixture $probe.Fixture)
                $sheet = $workbook.Worksheets.Item(1)
                ''
                "--- Open $($probe.Open): $($probe.Fixture)"
                foreach ($cell in $probe.Cells) {
                    $range = $sheet.Range($cell)
                    "{0,-4} value={1,-22} text={2,-14} fill={3}" -f `
                        $cell,
                    (($null -eq $range.Value2) ? '(blank)' : $range.Value2),
                    $range.Text,
                    (Read-DisplayFill $sheet $cell)
                }
            }
            finally {
                if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
            }
        }
    }
    finally { Stop-Excel $null $excel }
}

# --- export -------------------------------------------------------------------------------------

# Multiplies two PDF matrices, [a b c d e f] each, in the order a content stream's `cm` concatenates
# them: the new matrix premultiplies the current one.
#
# Every element is parenthesised, and that is not style. PowerShell binds `,` TIGHTER than `+`, so
# `$a * $b + $c, $d * $e` parses as `$a * $b + ($c, $d) * $e` — the six elements become one
# concatenation and the first arithmetic on the result dies with "does not contain a method named
# 'op_Addition'", several operators away from the cause.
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
    return @(
        (($m[0] * $x) + ($m[2] * $y) + $m[4]),
        (($m[1] * $x) + ($m[3] * $y) + $m[5])
    )
}

# Every painted rectangle and every placed image in a page content stream, in points, with the CTM
# applied and y flipped to run downward from the page top — which is the origin FS-00 §6 states and
# so the frame every FS-04 §5.9/§5.10 constant is written in.
#
# Deliberately NOT a regex over `re`: a rectangle's numbers mean nothing until the graphics state
# that painted them is known. An unpainted `re` is a clipping path, and Excel emits those around
# every cell.
function Show-Geometry([string] $text, [double] $pageHeight, [string] $label) {
    $tokens = [regex]::Split($text.Trim(), '\s+')
    $ctm = @(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    $stack = [Collections.Generic.Stack[object]]::new()
    $fill = 'default'
    $operands = [Collections.Generic.List[string]]::new()
    $pending = $null

    ''
    "--- $label"
    '  op    fill        x        y    width   height'

    foreach ($token in $tokens) {
        if ($token -match '^-?\d*\.?\d+$') { $operands.Add($token); continue }
        if ($token.StartsWith('/')) { $operands.Add($token); continue }

        $n = $operands.Count

        # -CaseSensitive is load-bearing, not tidiness. PDF operators come in fill/stroke pairs
        # distinguished ONLY by case — `rg`/`RG`, `g`/`G`, `f`/`F` — and PowerShell's switch is
        # case-INsensitive by default, so without this a stroke colour silently overwrites the
        # fill colour every rectangle is then reported under.
        switch -CaseSensitive ($token) {
            # A hashtable, not `@($ctm, $fill)`: PowerShell's array literal FLATTENS a nested
            # array, so that expression pushes seven scalars and the pop then assigns a double
            # where the CTM belongs.
            'q' { $stack.Push(@{ Ctm = $ctm; Fill = $fill }) }
            'Q' { if ($stack.Count -gt 0) { $saved = $stack.Pop(); $ctm = $saved.Ctm; $fill = $saved.Fill } }
            'cm' {
                if ($n -ge 6) {
                    $m = @([double]$operands[$n - 6], [double]$operands[$n - 5], [double]$operands[$n - 4],
                        [double]$operands[$n - 3], [double]$operands[$n - 2], [double]$operands[$n - 1])
                    $ctm = Join-Matrix $m $ctm
                }
            }
            'rg' { if ($n -ge 3) { $fill = '{0:0.###} {1:0.###} {2:0.###}' -f [double]$operands[$n - 3], [double]$operands[$n - 2], [double]$operands[$n - 1] } }
            'g' { if ($n -ge 1) { $fill = 'gray {0:0.###}' -f [double]$operands[$n - 1] } }
            'k' { if ($n -ge 4) { $fill = 'cmyk {0} {1} {2} {3}' -f $operands[$n - 4], $operands[$n - 3], $operands[$n - 2], $operands[$n - 1] } }
            'sc' { if ($n -ge 3) { $fill = 'sc {0} {1} {2}' -f $operands[$n - 3], $operands[$n - 2], $operands[$n - 1] } }
            'scn' { if ($n -ge 1) { $fill = "scn $($operands[$n - 1])" } }
            're' {
                if ($n -ge 4) {
                    $pending = @([double]$operands[$n - 4], [double]$operands[$n - 3],
                        [double]$operands[$n - 2], [double]$operands[$n - 1])
                }
            }
            { $_ -in @('f', 'f*', 'F', 'b', 'b*', 'B', 'B*') } {
                if ($pending) {
                    $a = Convert-Point $ctm $pending[0] $pending[1]
                    $b = Convert-Point $ctm ($pending[0] + $pending[2]) ($pending[1] + $pending[3])
                    $x = [Math]::Min($a[0], $b[0]); $w = [Math]::Abs($b[0] - $a[0])
                    $top = $pageHeight - [Math]::Max($a[1], $b[1]); $h = [Math]::Abs($b[1] - $a[1])
                    '  {0,-5} {1,-10} {2,8:0.###} {3,8:0.###} {4,8:0.###} {5,8:0.###}' -f $token, $fill, $x, $top, $w, $h
                    $pending = $null
                }
            }
            'Do' {
                # A placed image or form. Its unit square maps through the CTM, so the CTM alone
                # gives the placed box — which for an icon-set glyph IS the glyph's extent.
                $a = Convert-Point $ctm 0 0
                $b = Convert-Point $ctm 1 1
                $x = [Math]::Min($a[0], $b[0]); $w = [Math]::Abs($b[0] - $a[0])
                $top = $pageHeight - [Math]::Max($a[1], $b[1]); $h = [Math]::Abs($b[1] - $a[1])
                '  {0,-5} {1,-10} {2,8:0.###} {3,8:0.###} {4,8:0.###} {5,8:0.###}  {6}' -f `
                    'Do', $fill, $x, $top, $w, $h, ($operands | Select-Object -Last 1)
            }
            default { }
        }

        $operands.Clear()
    }
}

# Inflates every FlateDecode stream and returns the ones that look like page content.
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

        # A page content stream both builds rectangles and paints them. Excel writes CRLF in its
        # streams, so the fill operator's line end needs the CR allowed for.
        if ($text -match '\bre\b' -and $text -match '(?m)^f\*?\s*$') { $streams.Add($text) }
    }

    return $streams
}

# The pixel dimensions of every image XObject in the file. An icon-set glyph reaches the page as a
# placed image, so its DRAWN box comes from the CTM (Show-Geometry) and its own aspect ratio comes
# from here. The two together are what separate "Excel drew a shorter glyph" from "Excel squashed a
# square one" — a distinction the placed box alone cannot make.
function Show-Images([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    ''
    '  image objects (pixels)'
    foreach ($match in [regex]::Matches($latin, '(?s)(\d+) 0 obj(.{0,400}?)stream')) {
        $body = $match.Groups[2].Value
        if ($body -notmatch '/Subtype\s*/Image') { continue }

        # The match is non-greedy, so an object with no stream lets the scan run on into the NEXT
        # object's dictionary and report its size under the wrong number. An `endobj` inside the
        # body is exactly that case.
        if ($body -match 'endobj') { continue }
        $width = [regex]::Match($body, '/Width\s+(\d+)')
        $height = [regex]::Match($body, '/Height\s+(\d+)')
        if (-not ($width.Success -and $height.Success)) { continue }
        '    obj {0,-5} {1} x {2}' -f $match.Groups[1].Value, $width.Groups[1].Value, $height.Groups[1].Value
    }
}

function Get-PageHeight([string] $pdf) {
    $latin = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($pdf))
    $box = [regex]::Match($latin, '/MediaBox\s*\[\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s*\]')
    if (-not $box.Success) { return 792.0 }
    return [double]$box.Groups[4].Value - [double]$box.Groups[2].Value
}

function Invoke-Export {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    # Delete last run's artefacts before writing this run's, so a stale file from an earlier run
    # cannot be mistaken for current evidence. This is the trap the OPEN-9 record's §3.5 fell into.
    Get-ChildItem $OutDir -Filter '*.pdf' -File -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-ChildItem $OutDir -Filter '*.txt' -File -ErrorAction SilentlyContinue | Remove-Item -Force

    $excel = $null
    try {
        $excel = New-Excel
        ''
        "=== exported geometry (build $(Get-ExcelBuild $excel)) ==="
        foreach ($probe in ($Probes | Where-Object { $_.Kind -eq 'export' })) {
            $name = ($probe.Fixture -replace '.*/', '')
            $pdf = Join-Path $OutDir "$name.pdf"
            $workbook = $null
            try {
                $workbook = Open-Probe $excel (Fixture $probe.Fixture)
                $workbook.ExportAsFixedFormat(
                    $XlTypePDF, $pdf, $XlQualityStandard, $false, $false,
                    [Type]::Missing, [Type]::Missing, $false)
            }
            finally {
                if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
            }

            ''
            "=== Open $($probe.Open): $($probe.Fixture)"
            "pdf   : $((Get-Item $pdf).Length) bytes"
            $height = Get-PageHeight $pdf
            "page  : height $height pt"

            $index = 0
            foreach ($stream in (Get-ContentStreams $pdf)) {
                $index++
                $dump = Join-Path $OutDir "$name-content-$index.txt"
                [IO.File]::WriteAllText($dump, $stream)
                Show-Geometry $stream $height "content stream $index -> $dump"
            }

            Show-Images $pdf
        }
    }
    finally { Stop-Excel $null $excel }
}

# The queued probes, said out loud. `display` and `export` filter them out by `Kind`, and an
# omission is not a statement: a reader of a `-Verb all` transcript would see seven inputs measured
# out of ten and have nothing telling them the other three were skipped on purpose. Printed rather
# than merely commented because the transcript is what gets pasted into a record.
function Show-Queued {
    $queued = @($Probes | Where-Object { $_.Kind -eq 'queued' })
    if ($queued.Count -eq 0) { return }

    ''
    "=== NOT MEASURED: $($queued.Count) input(s) queued to the FS-13 oracle rig ==="
    'These are skipped by design, not by accident. FS-04 Opens 3 and 11 are locale- or'
    'export-dependent and their rows name the rig; settling either on a dev box is what the RE-34'
    'precedent forbids. FS-04 Open 17 is queued with them and has no input authored yet.'
    'Refusal and blocker: the unpublished oracle-probe record FS-04-open-3-11-17'
    ''
    'FS-04 Open 13 is queued for its own reason and is NOT in that refusal: its answer is a bar''s'
    'zero anchor read off an exported PDF, which FS-13 §2.2 makes a rig reading, and no run was ever'
    'dispatched for it. Its question and read-out: spec/fixtures/CF/open-13-x14-cfvo-twin/README.md'
    foreach ($probe in $queued) {
        "  Open $($probe.Open): $($probe.Fixture) -- see its README, 'How ground truth will be obtained'"
    }
}

foreach ($probe in $Probes) {
    $path = Fixture $probe.Fixture
    if (-not (Test-Path $path)) {
        throw "Probe input missing: $path. Rebuild it with " +
        "RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration"
    }
}

switch ($Verb) {
    'verdicts' { Invoke-Verdicts }
    'display' { Invoke-Display; Show-Queued }
    'export' { Invoke-Export; Show-Queued }
    'all' { Invoke-Verdicts; Invoke-Display; Invoke-Export; Show-Queued }
}
