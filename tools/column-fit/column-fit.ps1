#Requires -Version 7
<#
.SYNOPSIS
    Does a sheet's leftmost printed column still fit the printable width, and how many pages does
    the sheet take? Both read out of what `rendlio sheets convert` already emits.

.DESCRIPTION
    FS-03 §2.1's MDW decides every column width in a sheet, and §2.1 says why that is delicate:
    hinting can move it by a pixel, and "one pixel of MDW moves every column". So the acceptance
    question for any change to §2.1's calibration table is the same two-part measurement on a real
    workbook — does the column still fit the printable width at 100 %, and does the sheet still
    paginate to the same number of pages?

    One half of it is a field of a shipped report; the other half is in no output at all.

      * **The per-sheet page count is a field.** `schemas/compat-report.v1.schema.json` gives
        `sheets[]` an optional `pages` — FS-09 §2's amendment of 2026-11-27 (RE-1145) — so ONE
        whole-workbook conversion states every sheet's own count beside the workbook total in
        `pages.count`. It is absent wherever nothing paginated: a `diagnose` run, or a sheet
        layout never considered. This script reads it there and falls back to `pages.count` from
        a `--sheets`-scoped run when it is absent.
      * **No output states a column width**, and an IR page carries `widthPt`, `heightPt` and
        `ops` with nothing saying which sheet it came from (`IrCanonicalJsonWriter.WritePage`).
        So the geometry comes from one `--sheets`-scoped conversion per sheet, off `--emit-ir`,
        and this script takes two readings from it — see below. They answer different sheets, and
        a sheet can give both.

    **Reading 1 — the ink's right edge (works on any sheet that paints text).** Every page opens
    with FS-03's body clip, whose `x + w` is the right edge of the printable area. Each `text` op
    states its `x` and its glyphs' advances, so the rightmost point any glyph reaches is a sum.
    Ink past the body edge is content the page cuts off — which is what "the column overflows the
    page" looks like from here.

    **Reading 2 — a clipped cell's box (works only where the IR carries one).** When FS-03 §8.8 /
    §8.10 clip a cell's content to the cell, the IR carries the `clipRect` they clipped with, and
    that rect lies four printer pixels, 0.48 pt, inside the cell on each side:

        columnWidthPt = clipRect.w + 2 × 0.48
        columnLeftPt  = clipRect.x − 0.48

    The rect of a text that runs on over empty neighbours spans them too: it is the width of the
    columns the text touches together. A cell whose content fits is NOT clipped and has no rect, so
    a sheet can paint a full page of text and offer no band at all. The table says `Bands 0` and
    leaves the width empty rather than pretending the column is absent.

    The script decides nothing on its own: `-LimitPt` exits 1 when a band 1 is wider than the
    limit, `-FailOnOverflow` exits 1 when any page's ink passes its body edge, and with neither it
    only reports. `-LimitPt` exits 1 in one more case, and it is judged PER SHEET: when a sheet
    states no band on any of its pages. A sheet whose cells are never clipped gives it nothing to
    compare, and a gate that reports success over an empty input set says "pass" about a
    measurement nobody took — so a whole-workbook run fails on such a sheet exactly as a run
    scoped to it does, rather than passing on some other sheet's clipped cell. Reading 1 —
    `-FailOnOverflow` — is the reading such a sheet does answer.

    `-SelfTest` is the control, and it needs no argument and no corpus: `LAY/col-width-mdw` is the
    fixture whose README works FS-03 §2.2's own example through by hand to 60.36 pt for its stated
    column. Its text is longer than the column and stops at a value in the next one, so it carries a clip.
    The run either reproduces that number or says which band disagreed.

.NOTES
    **What a "band" is.** The IR is drawing operations and carries no column indices. A band is one
    distinct left edge among a page's cell clips, numbered left to right. Band 1 is the first
    column inside the print range — column A only when the print range starts at A.

    **The rect belongs to the cell, not the column.** A merged cell spans its whole merge, and
    a text that runs over neighbours spans them. `w + 0.96` is the column's width for an unmerged
    cell whose neighbour is not empty.

    **Scale is not undone.** A sheet printed at `pageSetup/@scale` other than 100, or under
    fit-to-width, states scaled geometry, and every point below is in the printed page's units.
    Read the sheet's `pageSetup` before comparing a band with a width in character units.

    **It is not an oracle.** Excel's side of any comparison comes from Excel's own export, never
    from here. This measures Rendlio.

    `convert` exits 1 on warnings and 2 on unsupported content, and both still write an IR; only a
    run that wrote no IR at all is a failure.

    No workflow runs this script, so `PlatformSensitivityGateTests` does not parse it — the static
    half of `docs/DEVELOPMENT.md` §6 row 8 covers only the scripts a workflow hands to `pwsh`.
    Row 8's hazard is still real for anyone running this on Unix, where PowerShell glob-expands an
    unquoted wildcard in a native command's argument: every path below reaches the CLI through an
    array splat of `Resolve-Path`-ed values, and a `-Workbook` or `-OutDir` carrying a literal `*`,
    `?` or `[…]` is the one shape to avoid.

    Not a member of `rendlio.sln`, referenced from no `src/` project, and no gate depends on it.

.EXAMPLE
    pwsh -File tools/column-fit/column-fit.ps1 -SelfTest

.EXAMPLE
    pwsh -File tools/column-fit/column-fit.ps1 -Workbook 'C:\wb.xlsx' -Sheet About -UseSystemFonts -FailOnOverflow
#>
[CmdletBinding()]
param(
    [string] $Workbook,
    [string[]] $Sheet,
    [double] $LimitPt = 0,
    [switch] $FailOnOverflow,
    [switch] $UseSystemFonts,
    [string] $Cli,
    [string] $OutDir,
    [switch] $KeepArtifacts,
    [switch] $SelfTest
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path

# How far inside its cell FS-03 §8.10 cuts a text off, on each side — CellContentLayout.ClipInsetPt.
$InsetPt = 0.48

function Resolve-Cli {
    param([string] $Explicit)

    if ($Explicit) {
        if (-not (Test-Path -LiteralPath $Explicit)) { throw "No CLI at $Explicit" }
        return (Resolve-Path -LiteralPath $Explicit).Path
    }

    # Platform is pinned to AnyCPU (Directory.Build.props, FS-00 §5), so `dotnet build` writes here.
    $candidates = @(
        'src/Rendlio.Cli/bin/Debug/net10.0/Rendlio.Cli.exe',
        'src/Rendlio.Cli/bin/Debug/net10.0/Rendlio.Cli',
        'src/Rendlio.Cli/bin/Release/net10.0/Rendlio.Cli.exe',
        'src/Rendlio.Cli/bin/Release/net10.0/Rendlio.Cli')
    foreach ($c in $candidates) {
        $p = Join-Path $RepoRoot $c
        if (Test-Path -LiteralPath $p) { return (Resolve-Path -LiteralPath $p).Path }
    }

    throw "No Rendlio.Cli build found under $RepoRoot/src/Rendlio.Cli/bin. Run: dotnet build src/Rendlio.Cli"
}

function Invoke-Conversion {
    param([string] $CliPath, [string] $WorkbookPath, [string] $SheetName, [string] $Dir)

    $stem = if ($SheetName) { 'sheet-' + ($SheetName -replace '[^A-Za-z0-9_-]', '_') } else { 'workbook' }
    $ir = Join-Path $Dir "$stem.ir.json"
    $report = Join-Path $Dir "$stem.report.json"
    $pdf = Join-Path $Dir "$stem.pdf"

    $cliArgs = @('sheets', 'convert', $WorkbookPath, '-o', $pdf,
        '--report', $report, '--emit-ir', $ir, '--deterministic', '--quiet')
    if ($SheetName) { $cliArgs += @('--sheets', $SheetName) }
    if ($UseSystemFonts) { $cliArgs += '--use-system-fonts' }

    & $CliPath @cliArgs 2>&1 | Out-Null
    $exit = $LASTEXITCODE

    if (-not (Test-Path -LiteralPath $ir)) {
        throw "convert wrote no IR for '$SheetName' (exit $exit). Report: $report"
    }

    [pscustomobject]@{ Sheet = $SheetName; ExitCode = $exit; Ir = $ir; Report = $report }
}

function Read-Pages {
    param([string] $IrPath)

    $ir = Get-Content -LiteralPath $IrPath -Raw | ConvertFrom-Json
    $pageNumber = 0
    foreach ($page in $ir.pages) {
        $pageNumber++

        # Reading 1: how far right the ink reaches, against the body clip's right edge.
        $inkRight = $null
        foreach ($op in $page.ops) {
            if ($op.op -ne 'text') { continue }
            $advance = 0.0
            foreach ($glyph in $op.glyphs) { $advance += [double] $glyph.advPt }
            $right = [double] $op.xPt + $advance
            if ($null -eq $inkRight -or $right -gt $inkRight) { $inkRight = $right }
        }

        # Reading 2: the bands of the page's clipped cells. The first clip on a page is the body.
        $clips = @($page.ops | Where-Object { $_.op -eq 'clipRect' })
        $bodyRight = if ($clips.Count -gt 0) { [double] $clips[0].rect.x + [double] $clips[0].rect.w } else { $null }
        $cells = @($clips | Select-Object -Skip 1 | ForEach-Object { $_.rect })
        $bands = @($cells | Group-Object -Property { [double] $_.x } | ForEach-Object {
                $widest = ($_.Group | Measure-Object -Property w -Maximum).Maximum
                [pscustomobject]@{
                    LeftPt  = [double] $_.Group[0].x - $InsetPt
                    WidthPt = [double] $widest + (2 * $InsetPt)
                }
            } | Sort-Object LeftPt)

        [pscustomobject]@{
            Page = $pageNumber; BodyRightPt = $bodyRight; InkRightPt = $inkRight; Bands = $bands
        }
    }
}

function Measure-Workbook {
    param([string] $CliPath, [string] $WorkbookPath, [string[]] $SheetNames, [string] $Dir)

    # sheets[].pages — FS-09 §2's optional per-sheet count. The discovery conversion states it for
    # every sheet it paginated, so the page-count half of the measurement costs one conversion for
    # the whole workbook. The per-sheet conversions below are for the geometry, which no report
    # states at all.
    $pagesBySheet = @{}

    if (-not $SheetNames -or $SheetNames.Count -eq 0) {
        $whole = Invoke-Conversion -CliPath $CliPath -WorkbookPath $WorkbookPath -SheetName $null -Dir $Dir
        $report = Get-Content -LiteralPath $whole.Report -Raw | ConvertFrom-Json
        $SheetNames = @($report.sheets | Where-Object { $_.printed } | ForEach-Object { $_.name })
        foreach ($entry in $report.sheets) {
            if ($null -ne $entry.pages) { $pagesBySheet[$entry.name] = [int] $entry.pages }
        }

        $source = if ($pagesBySheet.Count -gt 0) { 'sheets[].pages' } else { 'one conversion per sheet' }
        Write-Host ("workbook: {0} page(s) over {1} printed sheet(s); per-sheet counts from {2}" -f
            $report.pages.count, $SheetNames.Count, $source)
    }

    foreach ($name in $SheetNames) {
        $run = Invoke-Conversion -CliPath $CliPath -WorkbookPath $WorkbookPath -SheetName $name -Dir $Dir
        $report = Get-Content -LiteralPath $run.Report -Raw | ConvertFrom-Json

        # What the sheet contributed to the workbook's own document is the number an Excel export is
        # compared with, so the discovery run's field wins where it exists. A scoped run's
        # `pages.count` is the fallback — for a named -Sheet, and for a report with no per-sheet
        # field — and where both exist and disagree the disagreement is printed, not resolved.
        $scopedPages = [int] $report.pages.count
        $pages = $scopedPages
        if ($pagesBySheet.ContainsKey($name)) {
            $pages = $pagesBySheet[$name]
            if ($pages -ne $scopedPages) {
                Write-Host ("{0}: the workbook run states {1} page(s) for this sheet, a run scoped to it states {2}." -f
                    $name, $pages, $scopedPages)
            }
        }

        foreach ($page in Read-Pages -IrPath $run.Ir) {
            $over = $null
            if ($null -ne $page.InkRightPt -and $null -ne $page.BodyRightPt) {
                $delta = $page.InkRightPt - $page.BodyRightPt
                if ($delta -gt 0.005) { $over = [math]::Round($delta, 4) }
            }
            $band1 = if ($page.Bands.Count -gt 0) { [math]::Round($page.Bands[0].WidthPt, 4) } else { $null }

            [pscustomobject]@{
                Sheet          = $name
                Pages          = $pages
                Page           = $page.Page
                BodyRightPt    = if ($null -ne $page.BodyRightPt) { [math]::Round($page.BodyRightPt, 4) } else { $null }
                InkRightPt     = if ($null -ne $page.InkRightPt) { [math]::Round($page.InkRightPt, 4) } else { $null }
                OverflowPt     = $over
                Bands          = $page.Bands.Count
                Band1WidthPt   = $band1
            }
        }
    }
}

# ---------------------------------------------------------------------------------------------

$cliPath = Resolve-Cli -Explicit $Cli

if ($SelfTest) {
    $fixture = Join-Path $RepoRoot 'spec/fixtures/LAY/col-width-mdw/input.xlsx'
    if (-not (Test-Path -LiteralPath $fixture)) { throw "Missing fixture: $fixture" }

    $dir = Join-Path ([System.IO.Path]::GetTempPath()) ("rendlio-column-fit-selftest-" + $PID)
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    try {
        $rows = @(Measure-Workbook -CliPath $cliPath -WorkbookPath $fixture -SheetNames @('Widths') -Dir $dir)
        $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host

        $ir = Get-Content -LiteralPath (Join-Path $dir 'sheet-Widths.ir.json') -Raw | ConvertFrom-Json
        $clips = @($ir.pages[0].ops | Where-Object { $_.op -eq 'clipRect' } | Select-Object -Skip 1)
        $widths = @($clips | ForEach-Object { [math]::Round([double] $_.rect.w + (2 * $InsetPt), 4) })

        # LAY/col-width-mdw's README: FS-03 §2.2's worked example is 60.36 pt. The second text runs on over the two
        # columns behind its own, 52.08 pt each.
        $expected = @(60.36, 156.24)
        if ($widths.Count -ne $expected.Count) {
            Write-Host "FAIL: expected $($expected.Count) clipped cells, read $($widths.Count)"
            exit 1
        }
        for ($i = 0; $i -lt $expected.Count; $i++) {
            if ([math]::Abs($widths[$i] - $expected[$i]) -gt 0.005) {
                Write-Host ("FAIL: band {0} read {1} pt, FS-03 says {2} pt" -f ($i + 1), $widths[$i], $expected[$i])
                exit 1
            }
        }
        Write-Host "PASS: LAY/col-width-mdw reads 60.36 pt, which is FS-03 §2.2."
        exit 0
    }
    finally {
        if (-not $KeepArtifacts) { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

if (-not $Workbook) { throw 'Pass -Workbook <path>, or -SelfTest.' }
if (-not (Test-Path -LiteralPath $Workbook)) { throw "No workbook at $Workbook" }
$workbookPath = (Resolve-Path -LiteralPath $Workbook).Path

$dir = if ($OutDir) { $OutDir } else {
    Join-Path ([System.IO.Path]::GetTempPath()) ("rendlio-column-fit-" + $PID)
}
New-Item -ItemType Directory -Force -Path $dir | Out-Null

try {
    $rows = @(Measure-Workbook -CliPath $cliPath -WorkbookPath $workbookPath -SheetNames $Sheet -Dir $dir)
    $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host

    $failed = $false

    $overflowing = @($rows | Where-Object { $null -ne $_.OverflowPt })
    if ($overflowing.Count -gt 0) {
        Write-Host ("{0} page(s) paint ink past the printable width, by up to {1} pt." -f
            $overflowing.Count, ($overflowing | Measure-Object -Property OverflowPt -Maximum).Maximum)
        if ($FailOnOverflow) { $failed = $true }
    }
    elseif ($FailOnOverflow) {
        Write-Host 'No page paints ink past its printable width.'
    }

    if ($LimitPt -gt 0) {
        # A page whose cells are never clipped states no column width (reading 2), so it is not a
        # page that passed — it is a page this flag did not measure. The verdict is taken per
        # SHEET, because that is the unit the question is asked in: a sheet no page of which
        # states a band was not measured at all, and a run that exits 0 while one of its sheets
        # contributed nothing would be reporting success over an empty input set for that sheet.
        # So an unmeasured sheet fails a whole-workbook run exactly as it fails a run scoped to
        # it — one clipped cell somewhere else in the workbook is not an answer about this sheet.
        $stated = @($rows | Where-Object { $null -ne $_.Band1WidthPt })
        $allSheets = @($rows | ForEach-Object { $_.Sheet } | Select-Object -Unique)
        $measuredSheets = @($stated | ForEach-Object { $_.Sheet } | Select-Object -Unique)
        $unmeasured = @($allSheets | Where-Object { $measuredSheets -notcontains $_ })
        $silentOnMeasured = @($rows | Where-Object {
                $null -eq $_.Band1WidthPt -and $measuredSheets -contains $_.Sheet }).Count

        foreach ($unmeasuredSheet in $unmeasured) {
            Write-Host ("{0}: every page reads Bands 0 — no page states a first column width, so -LimitPt {1} measured nothing on this sheet." -f
                $unmeasuredSheet, $LimitPt)
        }

        if ($unmeasured.Count -gt 0) {
            Write-Host ("{0} of {1} sheet(s) in this run state no first column width anywhere and were not measured against the limit. -FailOnOverflow is the reading a sheet whose text spills instead of being clipped does answer." -f
                $unmeasured.Count, $allSheets.Count)
            $failed = $true
        }

        if ($stated.Count -gt 0) {
            $wide = @($stated | Where-Object { $_.Band1WidthPt -gt $LimitPt })
            if ($wide.Count -gt 0) {
                Write-Host ("{0} of the {1} page(s) that state a first column state one wider than {2} pt." -f
                    $wide.Count, $stated.Count, $LimitPt)
                $failed = $true
            }
            else {
                Write-Host ("{0} of {1} page(s) state a first column, and every one is within {2} pt." -f
                    $stated.Count, $rows.Count, $LimitPt)
            }

            if ($silentOnMeasured -gt 0) {
                Write-Host ("{0} further page(s), on sheet(s) that state one elsewhere, read Bands 0 and were not measured." -f
                    $silentOnMeasured)
            }
        }
    }

    if ($failed) { exit 1 }
    exit 0
}
finally {
    if (-not $KeepArtifacts -and -not $OutDir) {
        Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
