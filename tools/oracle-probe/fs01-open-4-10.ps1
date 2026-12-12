#Requires -Version 7
<#
.SYNOPSIS
    FS-01 OPEN-4 and OPEN-10 oracle probe — what desktop Excel resolves the built-in `numFmtId`
    space to, and what it prints for negative serials under both date systems.

.DESCRIPTION
    Two open decisions, one driver, because they share an input tier: both are answered by opening
    a COMMITTED fixture in licensed Excel and reading what it displays.

      builtins — FS-01 OPEN-4, the id half. Opens `spec/fixtures/NUM/builtins/input.xlsx`, binds
                 every cell to the `numFmtId` its own `styles.xml` gives it, and reads back
                 `Range.NumberFormat`, `Range.NumberFormatLocal` and `Range.Text` per cell, then
                 prints to PDF and extracts the printed strings with PdfPig. Read twice — once at
                 the widths the file defines and once after `AutoFit` — because a narrow column
                 hash-fills, and a `#####` reading would confound OPEN-4 with FS-02 §17.

      resave   — FS-01 OPEN-4, the literal-pin half. P-1's second pass: re-saves the same workbook
                 through Excel and diffs the emitted `styles.xml` against the committed one. The
                 question is whether Excel MATERIALISES an explicit `numFmt` element for the
                 reserved and locale-specific ids on save, which would pin their codes literally
                 rather than by inference from a rendered string. P-1's design says in terms that
                 if it does not, "that absence is itself the finding to record".

      codes    — FS-01 OPEN-4, the reverse direction. Sets `Range.NumberFormat` to each code FS-02
                 §16 pins, saves, and reads back which `numFmtId` Excel chose for it. This is the
                 id <-> code binding as Excel's own XML WRITER performs it, which is what a
                 workbook Rendlio must read was produced by. It is also the only path that can say
                 anything about ids Excel never writes.

      regional — FS-01 OPEN-4, the causal half. The `builtins` and `codes` verbs together show
                 that this box resolves ids 14-16, 20-22, 37-40 and 47 to codes FS-02 §16 does not
                 pin, but a disagreement is not yet a locale rule. This verb varies the ONE lever
                 -- `HKCU\Control Panel\International` short date and short time -- across three
                 passes (as configured, under distinctive probe values, restored) and reports which
                 ids followed it. The originals are captured and written out before anything is
                 changed, restored in a `finally`, verified by read-back, AND re-verified by the
                 third pass having to reproduce the first.

      serials  — FS-01 OPEN-10. Opens `spec/fixtures/NUM/date1904/input.xlsx` (the repo's only
                 `workbookPr/@date1904="1"` fixture) for the four cells it commits, then authors
                 P-2's fuller value x format grid in a 1904 workbook and a 1900 one so the
                 asymmetry is observed rather than assumed.

    Record: the unpublished oracle-probe record FS-01-open-4-10.

.NOTES
    **This is a dev-workstation reading, not a rig baseline, and the record says so in its §1.**
    When it was taken, `docs/ops/oracle-rig.md` read "Status: not commissioned" — §1 blank,
    `spec/harness-config.yaml` pinning `oracle.build: null` — so FS-13 §2.3's build pin did not
    exist to run against, and every reading here is stated against the build it was taken at, the
    way the FS-01, FS-04 and FS-06 probes before it were. The rig was commissioned on 2026-11-27
    (RE-1143) and pins `16.0.20326.20144-CC` (re-baselined 2026-12-03, RE-1341), which is NOT the
    build below: re-running this script
    on the registered rig re-takes the record rather than confirming it. Every FS-13 §2.2 setting
    IS applied, verbatim, below.

    **ja-JP is not installed on this box** (`UISnapshotLanguages = de-de;en-us;ro-ro`), so the
    three-locale overlay P-1 designs cannot be completed here. What this driver measures is the
    en-US column; the record's §8 says which questions that leaves open and the FS rows name the
    OPEN row carrying them.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the record were produced
    by this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs01-open-4-10.ps1 -Verb builtins
#>
[CmdletBinding()]
param(
    [ValidateSet('builtins', 'resave', 'codes', 'regional', 'serials', 'all')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$BuiltinsFixture = Join-Path $RepoRoot 'spec/fixtures/NUM/builtins/input.xlsx'
$Date1904Fixture = Join-Path $RepoRoot 'spec/fixtures/NUM/date1904/input.xlsx'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-01-open-4-10'

# --- FS-13 §2.2 pinned settings, and the SaveAs format constant.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched.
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

function Open-Probe([object] $excel, [string] $path) {
    # UpdateLinks 0, ReadOnly, IgnoreReadOnlyRecommended, CorruptLoad xlNormalLoad — FS-13 §2.2.
    return $excel.Workbooks.Open(
        $path, 0, $true,
        [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
        [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
        [Type]::Missing, [Type]::Missing, $XlNormalLoad)
}

function Stop-Excel([object] $excel) {
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    # A leaked EXCEL.EXE holds a handle on the worktree and blocks the next run there, so a survivor of
    # Quit() has to go. Scoped to the processes this driver created: killing every EXCEL.EXE would
    # take the operator's unsaved workbooks with it, force-closed with no prompt and no recovery
    # dialog — and re-running this probe is invited by the record's §9.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

# Reads one part out of a package Excel may still hold open (SaveAs keeps the lock).
function Read-Part([string] $path, [string] $part) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Read)
        try {
            $entry = $zip.GetEntry($part)
            if (-not $entry) { return $null }
            $reader = New-Object IO.StreamReader($entry.Open())
            try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
}

# The cell -> numFmtId binding, taken from the workbook's OWN bytes rather than from a README.
# `sheet1.xml` gives each cell its `@s` (a cellXfs index) and `styles.xml` gives each cellXfs entry
# its `@numFmtId`; the composition is what the file actually says, which is the only thing a
# reading may be attributed to.
function Get-CellNumFmtIds([string] $path) {
    $styles = [xml] (Read-Part $path 'xl/styles.xml')
    $sheet = [xml] (Read-Part $path 'xl/worksheets/sheet1.xml')

    $ns = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
    $cellXfs = @($styles.styleSheet.cellXfs.xf | ForEach-Object { [int] $_.numFmtId })

    # Declared overrides — §16's closing sentence. An id here is NOT resolved from the built-in
    # table, and a probe that failed to say so would report a custom code as a built-in reading.
    $declared = @{}
    if ($styles.styleSheet.numFmts) {
        foreach ($n in @($styles.styleSheet.numFmts.numFmt)) {
            $declared[[int] $n.numFmtId] = [string] $n.formatCode
        }
    }

    $map = [ordered] @{}
    foreach ($row in @($sheet.worksheet.sheetData.row)) {
        foreach ($c in @($row.c)) {
            $s = if ($c.s) { [int] $c.s } else { 0 }
            $map[[string] $c.r] = [pscustomobject] @{
                Cell      = [string] $c.r
                StyleIdx  = $s
                NumFmtId  = $cellXfs[$s]
                Declared  = $declared.ContainsKey($cellXfs[$s])
                DeclCode  = if ($declared.ContainsKey($cellXfs[$s])) { $declared[$cellXfs[$s]] } else { $null }
            }
        }
    }
    return $map
}

# --- PdfPig, loaded out of the NuGet cache at the version Directory.Packages.props pins.
# The harness references it for exactly this job (FS-00: PdfPig is harness-only), and this driver
# reads the package's own net8.0 assets rather than a build output so it runs before anything is
# built.
function Import-PdfPig {
    if ('UglyToad.PdfPig.PdfDocument' -as [type]) { return }
    $pins = Join-Path $RepoRoot 'Directory.Packages.props'
    $version = ([xml] (Get-Content -LiteralPath $pins -Raw)).
        SelectNodes('//PackageVersion') |
        Where-Object { $_.Include -eq 'PdfPig' } |
        ForEach-Object { $_.Version }
    if (-not $version) { throw 'Directory.Packages.props pins no PdfPig version.' }

    $lib = Join-Path $env:USERPROFILE ".nuget/packages/pdfpig/$version/lib/net8.0"
    if (-not (Test-Path $lib)) {
        throw "PdfPig $version is not in the NuGet cache at $lib — run `dotnet restore` first."
    }
    foreach ($dll in Get-ChildItem $lib -Filter '*.dll') {
        Add-Type -LiteralPath $dll.FullName -ErrorAction SilentlyContinue
    }
}

# Every printed line of a PDF, in reading order, with the y it was printed at. Excel prints this
# fixture as a single column, so a line IS a cell — but the binding is stated by POSITION here and
# reconciled against Range.Text by the caller, never assumed.
function Get-PdfLines([string] $pdf) {
    Import-PdfPig
    $doc = [UglyToad.PdfPig.PdfDocument]::Open($pdf)
    try {
        $lines = [Collections.Generic.List[object]]::new()
        foreach ($page in $doc.GetPages()) {
            $byLine = @{}
            foreach ($letter in $page.Letters) {
                # Round the baseline: a line's letters share a baseline to within rounding, and
                # rounding to 1 dp keeps two adjacent rows apart at every width Excel prints here.
                $key = [Math]::Round($letter.StartBaseLine.Y, 1)
                if (-not $byLine.ContainsKey($key)) { $byLine[$key] = [Collections.Generic.List[object]]::new() }
                $byLine[$key].Add($letter)
            }
            foreach ($key in ($byLine.Keys | Sort-Object -Descending)) {
                $text = -join (@($byLine[$key] | Sort-Object { $_.StartBaseLine.X }) | ForEach-Object { $_.Value })
                $lines.Add([pscustomobject] @{
                        Page = $page.Number
                        Y    = $key
                        Text = $text
                    })
            }
        }
        return $lines
    } finally { $doc.Dispose() }
}

function Write-Header([string] $title) {
    ''
    '=' * 100
    $title
    '=' * 100
}

function Show-Input([string] $path) {
    "input : $($path.Substring($RepoRoot.Length + 1) -replace '\\', '/')"
    "sha256: " + (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# ---------------------------------------------------------------------------------------------
# builtins — P-1a/P-1b
# ---------------------------------------------------------------------------------------------
function Invoke-Builtins {
    Write-Header 'FS-01 OPEN-4 (a) — the built-in id sweep, read back from Excel'
    Show-Input $BuiltinsFixture

    $binding = Get-CellNumFmtIds $BuiltinsFixture
    "cells : $($binding.Count) bound to a numFmtId by the workbook's own styles.xml"

    $excel = $null
    try {
        $excel = New-Excel
        "excel : build $($excel.Build), version $($excel.Version), UI LCID $($excel.LanguageSettings.LanguageID(2))"
        "intl  : decimal '$($excel.International(3))' thousands '$($excel.International(4))' " +
        "date-sep '$($excel.International(17))' currency '$($excel.International(5))'"

        $workbook = Open-Probe $excel $BuiltinsFixture
        $sheet = $workbook.Worksheets.Item(1)

        # Pass 1 — the widths the committed file defines.
        $asIs = @{}
        foreach ($cell in $binding.Keys) { $asIs[$cell] = [string] $sheet.Range($cell).Text }
        $pdfAsIs = Join-Path $OutDir 'builtins-aswritten.pdf'
        $workbook.ExportAsFixedFormat($XlTypePDF, $pdfAsIs, $XlQualityStandard, $false, $false,
            [Type]::Missing, [Type]::Missing, $false)

        # Pass 2 — widened, so a narrow column cannot answer for the format. The workbook is open
        # ReadOnly, so this changes nothing on disk.
        $sheet.Columns.AutoFit() | Out-Null
        $sheet.Columns.ColumnWidth = 40

        $rows = foreach ($cell in $binding.Keys) {
            $b = $binding[$cell]
            $range = $sheet.Range($cell)
            [pscustomobject] @{
                Cell        = $cell
                Id          = $b.NumFmtId
                Declared    = $b.Declared
                NumberFormat = [string] $range.NumberFormat
                LocalFormat = [string] $range.NumberFormatLocal
                TextAsIs    = $asIs[$cell]
                TextWide    = [string] $range.Text
                Value       = [string] $range.Value2
            }
        }

        $pdfWide = Join-Path $OutDir 'builtins-widened.pdf'
        $workbook.ExportAsFixedFormat($XlTypePDF, $pdfWide, $XlQualityStandard, $false, $false,
            [Type]::Missing, [Type]::Missing, $false)

        $rows | Sort-Object { [int] ($_.Cell -replace '\D', '') } |
            Format-Table Cell, Id, Declared, NumberFormat, LocalFormat, TextAsIs, TextWide, Value -AutoSize |
            Out-String -Width 300

        Write-Header 'FS-01 OPEN-4 (a) — the same reading off the PRINTED page (PdfPig)'
        'Rendlio matches the Excel print, not its object model, so this is the authoritative column;'
        'the record reconciles it against Range.Text and says where the two differ.'
        ''
        foreach ($pdf in @($pdfAsIs, $pdfWide)) {
            "--- $(Split-Path $pdf -Leaf) ($((Get-Item $pdf).Length) bytes)"
            $i = 0
            foreach ($line in Get-PdfLines $pdf) {
                $i++
                '{0,4}  p{1}  y={2,8}  {3}' -f $i, $line.Page, $line.Y, $line.Text
            }
        }

        $workbook.Close($false)
    } finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# resave — P-1c
# ---------------------------------------------------------------------------------------------
function Invoke-Resave {
    Write-Header 'FS-01 OPEN-4 (b) — does Excel materialise an explicit numFmt for these ids on save?'
    Show-Input $BuiltinsFixture

    $saved = Join-Path $OutDir 'builtins-resaved.xlsx'
    if (Test-Path $saved) { Remove-Item $saved -Force }

    $excel = $null
    try {
        $excel = New-Excel
        "excel : build $($excel.Build)"
        # Not ReadOnly here: the measurement IS what Excel's writer emits.
        $workbook = $excel.Workbooks.Open($BuiltinsFixture, 0, $false,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, [Type]::Missing,
            [Type]::Missing, [Type]::Missing, $XlNormalLoad)
        $workbook.SaveAs($saved, $XlOpenXMLWorkbook)
        $workbook.Close($false)

        $before = [xml] (Read-Part $BuiltinsFixture 'xl/styles.xml')
        $after = [xml] (Read-Part $saved 'xl/styles.xml')

        function Show-NumFmts([string] $label, [xml] $doc) {
            $fmts = @()
            if ($doc.styleSheet.numFmts) { $fmts = @($doc.styleSheet.numFmts.numFmt) }
            "$label — numFmts count: $($fmts.Count)"
            foreach ($f in $fmts) { '    id {0,4}  {1}' -f $f.numFmtId, $f.formatCode }
            $xfs = @($doc.styleSheet.cellXfs.xf)
            "$label — cellXfs count: $($xfs.Count); numFmtIds used: " +
            (($xfs | ForEach-Object { [int] $_.numFmtId } | Sort-Object -Unique) -join ', ')
        }

        Show-NumFmts 'committed' $before
        ''
        Show-NumFmts 'Excel re-save' $after

        $beforeIds = @($before.styleSheet.cellXfs.xf | ForEach-Object { [int] $_.numFmtId } | Sort-Object -Unique)
        $afterIds = @($after.styleSheet.cellXfs.xf | ForEach-Object { [int] $_.numFmtId } | Sort-Object -Unique)
        ''
        'ids Excel DROPPED on save : ' + ((@($beforeIds | Where-Object { $_ -notin $afterIds })) -join ', ')
        'ids Excel ADDED on save   : ' + ((@($afterIds | Where-Object { $_ -notin $beforeIds })) -join ', ')

        # The dropped ids did not vanish — every cell still has a style, so each one was RENUMBERED
        # onto some other id. That per-cell before/after is the literal pin: it is Excel stating,
        # in its own file format, which built-in id it considers a reserved id equivalent to.
        Write-Header 'FS-01 OPEN-4 (b2) — what each id BECAME, per cell'
        $beforeMap = Get-CellNumFmtIds $BuiltinsFixture
        $afterMap = Get-CellNumFmtIds $saved
        $moved = foreach ($cell in $beforeMap.Keys) {
            $a = $afterMap[$cell]
            [pscustomobject] @{
                Cell      = $cell
                Before    = $beforeMap[$cell].NumFmtId
                After     = if ($a) { $a.NumFmtId } else { '(cell gone)' }
                AfterCode = if ($a -and $a.Declared) { $a.DeclCode } else { '(implicit)' }
            }
        }
        $renumbered = @($moved | Where-Object { $_.Before -ne $_.After })
        "cells whose numFmtId Excel REWROTE: $($renumbered.Count) of $($moved.Count)"
        $renumbered | Format-Table -AutoSize | Out-String -Width 220
    } finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# regional — is the built-in id -> code resolution a function of the machine's regional settings?
# ---------------------------------------------------------------------------------------------

# Every id FS-01 OPEN-4 names -- 5-8, 14-22, 37-44 -- plus 45-47, which the `codes` verb showed
# disagreeing with FS-02 §16 and which OPEN-4 does NOT name, so the sweep can say whether that
# disagreement is regional or fixed. Ids that AGREE with §16 are in the list too: a lever that moved
# every id would be moving something other than the thing being tested, and only ids that stay put
# can show that.
$RegionalWatchIds = @(5, 6, 7, 8, 14, 15, 16, 17, 18, 19, 20, 21, 22, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47)

# HKCU values the probe varies, and the distinctive value each is set to. Distinctive on purpose:
# a pattern that could be a default cannot tell "Excel followed the setting" from "Excel ignored it
# and the default happens to match".
$RegionalProbeValues = [ordered] @{
    sShortDate  = 'yyyy.MM.dd'
    sShortTime  = 'h.mm tt'
    sTimeFormat = 'h.mm.ss tt'
    sCurrency   = 'ZZZ'
}

# Reads the effective code for every watched id by opening the COMMITTED builtins fixture, which
# already carries one cellXfs entry per id. Same input as the `builtins` verb, so the two passes
# differ only in the machine state between them.
function Read-WatchedCodes {
    $excel = $null
    try {
        $excel = New-Excel
        $workbook = Open-Probe $excel $BuiltinsFixture
        $sheet = $workbook.Worksheets.Item(1)
        $binding = Get-CellNumFmtIds $BuiltinsFixture

        # A PLAIN hashtable, not [ordered]: an OrderedDictionary with integer keys indexes by
        # POSITION, so `$seen[14]` would ask for the fifteenth entry and throw 'index out of range'
        # on a dictionary holding three. `fs06-open-2.ps1` carries the same warning over its own
        # size table; this is that trap in its other form.
        $seen = @{}
        foreach ($cell in $binding.Keys) {
            $id = $binding[$cell].NumFmtId
            if ($binding[$cell].Declared) { continue }
            if ($id -in $RegionalWatchIds -and -not $seen.ContainsKey($id)) {
                $seen[$id] = [string] $sheet.Range($cell).NumberFormat
            }
        }
        $workbook.Close($false)
        return @{ Codes = $seen; Build = [string] $excel.Build }
    } finally { Stop-Excel $excel }
}

function Set-RegionalValues([hashtable] $values) {
    foreach ($name in $values.Keys) {
        Set-ItemProperty -Path 'HKCU:\Control Panel\International' -Name $name -Value $values[$name]
    }
    # Excel reads these at process start, but the broadcast is sent anyway so a failure to observe
    # a change cannot be blamed on a stale settings cache rather than on Excel.
    if (-not ('Fs01Open4Bcast' -as [type])) {
        Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Fs01Open4Bcast {
  [DllImport("user32.dll", CharSet = CharSet.Auto)]
  static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string lParam,
      uint flags, uint timeout, out UIntPtr result);
  public static void Broadcast() {
    UIntPtr r;
    SendMessageTimeout((IntPtr)0xffff, 0x001A, UIntPtr.Zero, "intl", 0x0002, 3000, out r);
  }
}
'@
    }
    [Fs01Open4Bcast]::Broadcast()
}

function Invoke-Regional {
    Write-Header 'FS-01 OPEN-4 (d) — is the id -> code resolution driven by the regional settings?'
    'THIS VERB TEMPORARILY CHANGES HKCU\Control Panel\International AND PUTS IT BACK.'
    'The original values are printed below and written to the output directory before anything is'
    'changed, so an interrupted run can still be undone by hand. Restoration is verified by'
    'read-back and by a third reading that must reproduce the first.'
    ''

    $key = 'HKCU:\Control Panel\International'
    $original = @{}
    foreach ($name in $RegionalProbeValues.Keys) {
        $original[$name] = [string] (Get-ItemProperty -Path $key -Name $name).$name
    }
    $restoreFile = Join-Path $OutDir 'regional-restore.json'
    $original | ConvertTo-Json | Set-Content -LiteralPath $restoreFile -Encoding utf8
    "original HKCU values (also written to $(Split-Path $restoreFile -Leaf)):"
    foreach ($name in $original.Keys) { '    {0,-12} = {1}' -f $name, $original[$name] }
    ''

    $before = $null; $during = $null; $after = $null
    try {
        $before = Read-WatchedCodes
        "pass 1 — as configured (build $($before.Build))"

        Set-RegionalValues $RegionalProbeValues
        'changed to:'
        foreach ($name in $RegionalProbeValues.Keys) { '    {0,-12} = {1}' -f $name, $RegionalProbeValues[$name] }
        $during = Read-WatchedCodes
        "pass 2 — under the probe values (build $($during.Build))"
    } finally {
        Set-RegionalValues $original
        $readBack = @{}
        foreach ($name in $original.Keys) {
            $readBack[$name] = [string] (Get-ItemProperty -Path $key -Name $name).$name
        }
        $bad = @($original.Keys | Where-Object { $readBack[$_] -ne $original[$_] })
        if ($bad.Count -gt 0) {
            Write-Error ("RESTORE FAILED for: $($bad -join ', '). Put them back by hand from " +
                "$restoreFile before trusting anything else on this box.")
        }
        else { 'restored, and read back equal to the originals.' }
    }

    $after = Read-WatchedCodes
    "pass 3 — after restore (build $($after.Build))"
    ''

    $rows = foreach ($id in $RegionalWatchIds) {
        [pscustomobject] @{
            Id       = $id
            Fs02_16  = ($Section16Codes | Where-Object { $_.Id -eq $id } | ForEach-Object { $_.Code })
            Pass1    = $before.Codes[$id]
            Pass2    = $during.Codes[$id]
            Pass3    = $after.Codes[$id]
            Moved    = $before.Codes[$id] -ne $during.Codes[$id]
            Restored = $before.Codes[$id] -eq $after.Codes[$id]
        }
    }
    $rows | Format-Table -AutoSize | Out-String -Width 260

    'ids the regional settings MOVED   : ' + ((@($rows | Where-Object { $_.Moved }) | ForEach-Object { $_.Id }) -join ', ')
    'ids they did NOT move             : ' + ((@($rows | Where-Object { -not $_.Moved }) | ForEach-Object { $_.Id }) -join ', ')
    $notRestored = @($rows | Where-Object { -not $_.Restored })
    if ($notRestored.Count -gt 0) {
        Write-Error ('These ids did NOT read back the same after restore: ' +
            (($notRestored | ForEach-Object { $_.Id }) -join ', ') +
            ' — the third pass is the guard against reporting a reading taken in a state that was ' +
            'never put back, so treat the whole run as discarded.')
    }
    else { 'every watched id reproduced its pass-1 code in pass 3.' }
}

# ---------------------------------------------------------------------------------------------
# codes — P-1d, the id <-> code binding as Excel's own writer performs it
# ---------------------------------------------------------------------------------------------

# FS-02 §16's 32 pinned rows, verbatim, plus the two fallback codes the reserved blocks take. The
# probe writes each of these through Excel and reads back the id Excel filed it under; a code §16
# pins to an id Excel files elsewhere is a finding about §16.
$Section16Codes = @(
    [pscustomobject]@{ Id = 0; Code = 'General' }
    [pscustomobject]@{ Id = 1; Code = '0' }
    [pscustomobject]@{ Id = 2; Code = '0.00' }
    [pscustomobject]@{ Id = 3; Code = '#,##0' }
    [pscustomobject]@{ Id = 4; Code = '#,##0.00' }
    [pscustomobject]@{ Id = 5; Code = '$#,##0_);($#,##0)' }
    [pscustomobject]@{ Id = 6; Code = '$#,##0_);[Red]($#,##0)' }
    [pscustomobject]@{ Id = 7; Code = '$#,##0.00_);($#,##0.00)' }
    [pscustomobject]@{ Id = 8; Code = '$#,##0.00_);[Red]($#,##0.00)' }
    [pscustomobject]@{ Id = 9; Code = '0%' }
    [pscustomobject]@{ Id = 10; Code = '0.00%' }
    [pscustomobject]@{ Id = 11; Code = '0.00E+00' }
    [pscustomobject]@{ Id = 12; Code = '# ?/?' }
    [pscustomobject]@{ Id = 13; Code = '# ??/??' }
    [pscustomobject]@{ Id = 14; Code = 'm/d/yyyy' }
    [pscustomobject]@{ Id = 15; Code = 'd-mmm-yy' }
    [pscustomobject]@{ Id = 16; Code = 'd-mmm' }
    [pscustomobject]@{ Id = 17; Code = 'mmm-yy' }
    [pscustomobject]@{ Id = 18; Code = 'h:mm AM/PM' }
    [pscustomobject]@{ Id = 19; Code = 'h:mm:ss AM/PM' }
    [pscustomobject]@{ Id = 20; Code = 'h:mm' }
    [pscustomobject]@{ Id = 21; Code = 'h:mm:ss' }
    [pscustomobject]@{ Id = 22; Code = 'm/d/yy h:mm' }
    [pscustomobject]@{ Id = 37; Code = '#,##0 ;(#,##0)' }
    [pscustomobject]@{ Id = 38; Code = '#,##0 ;[Red](#,##0)' }
    [pscustomobject]@{ Id = 39; Code = '#,##0.00;(#,##0.00)' }
    [pscustomobject]@{ Id = 40; Code = '#,##0.00;[Red](#,##0.00)' }
    [pscustomobject]@{ Id = 45; Code = 'mm:ss' }
    [pscustomobject]@{ Id = 46; Code = '[h]:mm:ss' }
    [pscustomobject]@{ Id = 47; Code = 'mmss.0' }
    [pscustomobject]@{ Id = 48; Code = '##0.0E+0' }
    [pscustomobject]@{ Id = 49; Code = '@' }
)

function Invoke-Codes {
    Write-Header 'FS-01 OPEN-4 (c) — which numFmtId does Excel FILE each §16 code under?'
    'Written through the Excel XML writer and read back out of styles.xml. An id >= 164 means'
    'Excel treated the code as CUSTOM — i.e. it is not the built-in code for that id on this locale.'

    $saved = Join-Path $OutDir 'codes-roundtrip.xlsx'
    if (Test-Path $saved) { Remove-Item $saved -Force }

    $excel = $null
    try {
        $excel = New-Excel
        "excel : build $($excel.Build)"
        $workbook = $excel.Workbooks.Add()
        $sheet = $workbook.Worksheets.Item(1)

        $row = 0
        foreach ($entry in $Section16Codes) {
            $row++
            $cell = $sheet.Cells.Item($row, 1)
            $cell.Value2 = 1234.5
            $cell.NumberFormat = $entry.Code
        }
        $workbook.SaveAs($saved, $XlOpenXMLWorkbook)
        $workbook.Close($false)

        $binding = Get-CellNumFmtIds $saved
        $rows = for ($i = 0; $i -lt $Section16Codes.Count; $i++) {
            $entry = $Section16Codes[$i]
            $cell = "A$($i + 1)"
            $b = $binding[$cell]
            [pscustomobject] @{
                Fs02Id     = $entry.Id
                Code       = $entry.Code
                ExcelId    = if ($b) { $b.NumFmtId } else { '(cell absent)' }
                ExcelCode  = if ($b -and $b.Declared) { $b.DeclCode } else { '(implicit)' }
                Agrees     = if ($b) { $b.NumFmtId -eq $entry.Id } else { $false }
            }
        }
        $rows | Format-Table -AutoSize | Out-String -Width 300

        'DISAGREEMENTS (a §16 code Excel did not file under the §16 id for it):'
        $bad = @($rows | Where-Object { -not $_.Agrees })
        if ($bad.Count -eq 0) { '    none — all 32 round-trip to their §16 id.' }
        else { $bad | Format-Table -AutoSize | Out-String -Width 300 }
    } finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------
# serials — P-2
# ---------------------------------------------------------------------------------------------
$P2Values = @(-0.5, -1.0, -1.5, -2.25, -0.0000001, 0.0, -36.0)
$P2Formats = @('[h]:mm', '[h]:mm:ss', '[mm]:ss', 'mm:ss', 'm/d/yyyy', 'd-mmm-yy', 'General')

function Invoke-Serials {
    Write-Header 'FS-01 OPEN-10 (a) — the committed 1904 fixture, read back from Excel'
    Show-Input $Date1904Fixture

    $binding = Get-CellNumFmtIds $Date1904Fixture
    $excel = $null
    try {
        $excel = New-Excel
        "excel : build $($excel.Build)"
        $workbook = Open-Probe $excel $Date1904Fixture
        $sheet = $workbook.Worksheets.Item(1)
        "date1904 as Excel read it: $($workbook.Date1904)"
        $sheet.Columns.ColumnWidth = 40

        $rows = foreach ($cell in $binding.Keys) {
            $range = $sheet.Range($cell)
            [pscustomobject] @{
                Cell         = $cell
                NumFmtId     = $binding[$cell].NumFmtId
                NumberFormat = [string] $range.NumberFormat
                Value        = [string] $range.Value2
                Text         = [string] $range.Text
            }
        }
        $rows | Format-Table -AutoSize | Out-String -Width 300

        $pdf = Join-Path $OutDir 'date1904-committed.pdf'
        $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false,
            [Type]::Missing, [Type]::Missing, $false)
        "--- printed page ($((Get-Item $pdf).Length) bytes)"
        foreach ($line in Get-PdfLines $pdf) { '    y={0,8}  {1}' -f $line.Y, $line.Text }
        $workbook.Close($false)

        # --- P-2's fuller grid, authored here because no committed fixture carries it.
        foreach ($is1904 in @($true, $false)) {
            $label = if ($is1904) { '1904' } else { '1900' }
            Write-Header "FS-01 OPEN-10 (b) — authored grid, $label date system"

            $grid = $excel.Workbooks.Add()
            $grid.Date1904 = $is1904
            $gs = $grid.Worksheets.Item(1)

            # Header row names the format; column A names the value.
            for ($c = 0; $c -lt $P2Formats.Count; $c++) {
                $gs.Cells.Item(1, $c + 2).Value2 = $P2Formats[$c]
            }
            # `[double]` on every value, and it is load-bearing rather than tidy. Measured on
            # PowerShell 7 against Excel 16.0.20326: `$range.Value2 = -0.5` sets the cell, but
            # `$range.Value2 = $P2Values[$r]` throws "Unable to cast object of type 'System.Double'
            # to type 'System.String'" — the COM property binder converts an element read out of an
            # `object[]` to a string, which is a no-op for the header row above (those elements ARE
            # strings, which is why that loop needs no cast) and a hard failure for a number. The
            # cast is what makes the element's type visible to the binder.
            for ($r = 0; $r -lt $P2Values.Count; $r++) {
                $gs.Cells.Item($r + 2, 1).Value2 = [double] $P2Values[$r]
                for ($c = 0; $c -lt $P2Formats.Count; $c++) {
                    $cell = $gs.Cells.Item($r + 2, $c + 2)
                    $cell.Value2 = [double] $P2Values[$r]
                    $cell.NumberFormat = $P2Formats[$c]
                }
            }
            $gs.Columns.ColumnWidth = 22

            "date1904 as Excel read it: $($grid.Date1904)"
            $out = foreach ($r in 0..($P2Values.Count - 1)) {
                $o = [ordered] @{ Value = $P2Values[$r] }
                for ($c = 0; $c -lt $P2Formats.Count; $c++) {
                    $o[$P2Formats[$c]] = [string] $gs.Cells.Item($r + 2, $c + 2).Text
                }
                [pscustomobject] $o
            }
            $out | Format-Table -AutoSize | Out-String -Width 300

            $gridPdf = Join-Path $OutDir "date-grid-$label.pdf"
            $grid.ExportAsFixedFormat($XlTypePDF, $gridPdf, $XlQualityStandard, $false, $false,
                [Type]::Missing, [Type]::Missing, $false)
            "--- printed page ($((Get-Item $gridPdf).Length) bytes)"
            foreach ($line in Get-PdfLines $gridPdf) { '    y={0,8}  {1}' -f $line.Y, $line.Text }

            $gridXlsx = Join-Path $OutDir "date-grid-$label.xlsx"
            if (Test-Path $gridXlsx) { Remove-Item $gridXlsx -Force }
            $grid.SaveAs($gridXlsx, $XlOpenXMLWorkbook)
            $grid.Close($false)
        }
    } finally { Stop-Excel $excel }
}

# ---------------------------------------------------------------------------------------------

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

"repo  : $RepoRoot"
"out   : $($OutDir.Substring($RepoRoot.Length + 1) -replace '\\', '/')  (git-ignored)"
"host  : $env:COMPUTERNAME"
"when  : $((Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')) (host clock — this is a"
"        probe driver, not engine code; RENDLIO001/002 govern src/, not tools/)"

switch ($Verb) {
    'builtins' { Invoke-Builtins }
    'resave' { Invoke-Resave }
    'codes' { Invoke-Codes }
    'regional' { Invoke-Regional }
    'serials' { Invoke-Serials }
    'all' { Invoke-Builtins; Invoke-Resave; Invoke-Codes; Invoke-Regional; Invoke-Serials }
}
