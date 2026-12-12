#Requires -Version 7
<#
.SYNOPSIS
    FS-03 §4.2 oracle probe — what desktop Excel prints for a sheet whose print range holds cells
    but no visible row, and for a sheet that holds no cell at all.

.DESCRIPTION
    FS-03 §4.2 decides a sheet's automatic print range from five significance clauses, and not one
    of them asks whether the cell's row or column is hidden. A sheet whose only cells sit in hidden
    rows therefore yields a rectangle, and this engine paginates it to a page. Excel's own export of
    such a workbook has **no pages at all** — measured over the public corpus mirror on 2026-12-04
    (RE-1155's first score: `PUB-0076`, 15 of 350 exports page-less) — and the difference was
    published as a `C-RENDER-FAIL` naming the candidate engine, which is the opposite of what
    happened. RE-1455 is that defect; this driver is its measurement.

    The row is not inferred from the column arm even though the column arm is already measured
    (FS-03 OPEN-52, `FS-03-pictures.md` §7.2: every column hidden → `PageSetup.Pages.Count` 0, no
    page in the PDF). `CONTRIBUTING.md`'s clean-room rule forbids reading one axis off the other, and the
    two are not symmetric in the format: a hidden row is `row/@hidden`, a hidden column is a `col`
    span, and `sheetFormatPr/@zeroHeight` has no column counterpart at all.

      author     — authors one workbook per arm through Excel COM and saves each as .xlsx into
                   `oracle-output/FS-03-hidden-rows/`. Needs Excel.
      corpus     — copies the two REAL public-mirror sources into the same directory under their
                   `PUB-` ids, after checking each file's SHA-256 against the unpublished
                   corpus-intake record poi-batch-1.json. Needs `-PoiPath` and `-IntakeRecord`;
                   skips with a printed reason without either. These are the bytes RE-1155 scored, so the arm is a
                   re-take of the published reading rather than a lookalike of it.
      export     — opens each workbook under FS-13 §2.2's pinned settings, exports it to PDF, and
                   reads every sheet's `PageSetup.Pages.Count` in the same apartment call. Needs
                   Excel. An export that THROWS is recorded rather than rethrown: a rig that
                   refuses a page-less workbook is itself an answer to RE-1455's apparatus half.
      read       — re-derives the page count of each exported PDF with PdfPig, plus the two raw
                   facts the RE-1155 census used (`/Count 0`, no `/MediaBox`). Needs no Excel, so
                   the record's oracle column is checkable on any box.
      text       — every word on page 1 of each export with its position, for the two arms whose
                   answer is WHERE the ink is rather than how many pages came out. No Excel.
      candidate  — runs the built CLI over each workbook and records exit code, page count and the
                   W3xxx codes of the compat report. Needs no Excel; needs `dotnet build` first.
      all        — author, corpus, export, read, candidate, in that order.

    Record: the unpublished oracle-probe record FS-03-hidden-row-pagination.

.NOTES
    **Two arms MUST print and the driver throws when one of them does not.** A probe table whose
    every row reads "no pages" is far likelier to be a broken authoring path than an Excel that
    declines everything — a package Excel cannot parse, an export that silently wrote nothing, a
    `Value2` assignment that never landed. `plain` and `rows-one-visible` are the controls; a run
    in which either comes back at zero pages is evidence of nothing and says so.

    **The page count is read AFTER `ExportAsFixedFormat`.** FS-13 §2.2's 2026-11-27 amendment: the
    per-sheet count exists only once the workbook has been printed by the Excel that holds it.

    Deviates from FS-13 §2 in the one way every driver here does: it runs against the rig's own
    Excel without pinning a channel, and records the build it read instead. The rig is registered
    (`docs/ops/oracle-rig.md` §1) and `spec/harness-config.yaml` pins `16.0.20326.20144-CC`; a run
    whose `export` prints another build is a reading against another build and the record says so.

    Not a member of `rendlio.sln`: it is a COM driver, and the numbers in the record were produced
    by this script rather than by a C# port of it. Output lands in git-ignored `oracle-output/`.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-hidden-row-pagination.ps1 -Verb all -PoiPath C:\src\poi\test-data\spreadsheet -IntakeRecord C:\notes\poi-batch-1.json

.EXAMPLE
    pwsh -File tools/oracle-probe/fs03-hidden-row-pagination.ps1 -Verb read
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'corpus', 'export', 'read', 'text', 'candidate', 'all')]
    [string] $Verb = 'all',

    # Apache POI's `test-data/spreadsheet` directory — the source of the public mirror's first
    # batch. Only `corpus` reads it, and only to copy two files whose hashes it checks first.
    [string] $PoiPath,

    # The corpus-intake record poi-batch-1.json, which names each `PUB-` id's source file and the
    # SHA-256 it must hash to. The record is not published with this repository, so `corpus`
    # takes its path here and skips without it.
    [string] $IntakeRecord,

    # Narrows every verb to the arms whose id matches, for re-taking one row without re-running
    # the batch.
    [string] $Filter
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-03-hidden-rows'

# --- FS-13 §2.2 pinned settings. Hand-declared integers: no interop assembly means no
# --- XlFixedFormatType or MsoAutomationSecurity to name them (ADR-013).
$MsoAutomationSecurityForceDisable = 3
$XlTypePDF = 0
$XlQualityStandard = 0
$XlOpenXMLWorkbook = 51

$script:PreexistingExcel = @()

# ---------------------------------------------------------------------------------------------
# Excel lifecycle
# ---------------------------------------------------------------------------------------------

function New-Excel {
    $script:PreexistingExcel = @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Id)

    $excel = New-Object -ComObject Excel.Application
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.EnableEvents = $false
    $excel.ScreenUpdating = $false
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

    # Only a process this driver started may be reaped, and only if it is still an EXCEL. Quit()
    # leaves an orphan on this box every time; a blanket Stop-Process would take the operator's own
    # open spreadsheet with it.
    foreach ($process in @(Get-Process -Name 'EXCEL' -ErrorAction SilentlyContinue)) {
        if ($script:PreexistingExcel -notcontains $process.Id) {
            try { $process | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue } catch { }
            try { $process | Stop-Process -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
}

function New-SingleSheetWorkbook {
    <#
    .SYNOPSIS
        A workbook with exactly one worksheet, however many this Excel's SheetsInNewWorkbook says.
    .DESCRIPTION
        The application setting is PERSISTED in the operator's Excel profile, so it is read rather
        than written: extra sheets are deleted from the new book instead. DisplayAlerts is already
        false, so Delete does not prompt.
    #>
    param([object] $Excel)

    $workbook = $Excel.Workbooks.Add()
    while ($workbook.Worksheets.Count -gt 1) {
        $workbook.Worksheets.Item($workbook.Worksheets.Count).Delete()
    }
    $workbook
}

# ---------------------------------------------------------------------------------------------
# The arms
# ---------------------------------------------------------------------------------------------
#
# Every `Value2` assignment states its type. A property read off a [pscustomobject] or an array
# element reaches the late-bound COM setter wrapped in a PSObject, which Excel's IDispatch
# marshalling rejects with a message that names neither the cell nor the property.

$script:Workbooks = @(
    [pscustomobject] @{
        Id = 'plain'
        MustPrint = $true
        Question = 'Control. One cell, nothing hidden. Must print, or the batch is evidence of nothing.'
        Build = {
            param([object] $Sheet)
            $Sheet.Range('A1').Value2 = [int] 1
        }
    }
    [pscustomobject] @{
        Id = 'rows-hidden'
        MustPrint = $false
        Question = 'THE QUESTION. Four cells, every row carrying one hidden. FS-03 §4.2 trims to A1:A4 and paginates it.'
        Build = {
            param([object] $Sheet)
            for ($row = 1; $row -le 4; $row++) {
                $Sheet.Cells.Item($row, 1).Value2 = [int] $row
                $Sheet.Rows.Item($row).Hidden = $true
            }
        }
    }
    [pscustomobject] @{
        Id = 'rows-hidden-visible-empty'
        MustPrint = $false
        Question = "PUB-0076's own shape, one sheet: four hidden rows with values, then a stated VISIBLE row holding no cell. Separates 'the print range has no visible row' from 'the sheet has none'."
        Build = {
            param([object] $Sheet)
            for ($row = 1; $row -le 4; $row++) {
                $Sheet.Cells.Item($row, 1).Value2 = [int] $row
                $Sheet.Rows.Item($row).Hidden = $true
            }
            # A custom height is what makes Excel write the <row> element for a row with no cells,
            # which is how 55640.xlsx states its row 5. 12.1 pt is that file's own value.
            $Sheet.Rows.Item(5).RowHeight = [double] 12.1
        }
    }
    [pscustomobject] @{
        Id = 'rows-one-visible'
        MustPrint = $true
        Question = 'Control. The same four cells with row 3 left visible. Must print one page.'
        Build = {
            param([object] $Sheet)
            for ($row = 1; $row -le 4; $row++) {
                $Sheet.Cells.Item($row, 1).Value2 = [int] $row
            }
            foreach ($row in @(1, 2, 4)) { $Sheet.Rows.Item($row).Hidden = $true }
        }
    }
    [pscustomobject] @{
        Id = 'hidden-above-visible'
        MustPrint = $true
        Question = "Separates the two rules that fit every row above. A1 in a HIDDEN row 1, A5 in a VISIBLE row 5, rows 2-4 visible and empty. 'A cell in a hidden row is not significant' puts the range at A5:A5 and the 5 at the TOP of the body; 'the bounding box keeps it' puts the range above row 5 and the 5 three row-heights lower. Read by -Verb text against `plain`. NOTE the limit of this arm: it does NOT separate A1:A5 from A2:A5, because row 1 is hidden and so 0 pt under either, and no export observable tells them apart — which of the two FS-03 §4.2 produces is that section's own arithmetic and not a reading this rig can take."
        Build = {
            param([object] $Sheet)
            $Sheet.Range('A1').Value2 = [int] 1
            $Sheet.Range('A5').Value2 = [int] 5
            $Sheet.Rows.Item(1).Hidden = $true
        }
    }
    [pscustomobject] @{
        Id = 'cols-hidden'
        MustPrint = $false
        Question = "The transposed arm. Four cells across row 1, every column carrying one hidden. FS-03 OPEN-52 measured this axis with a picture on the sheet (FS-03-pictures.md §7.2); this is the same axis with cells alone."
        Build = {
            param([object] $Sheet)
            for ($column = 1; $column -le 4; $column++) {
                $Sheet.Cells.Item(1, $column).Value2 = [int] $column
                $Sheet.Columns.Item($column).Hidden = $true
            }
        }
    }
    [pscustomobject] @{
        Id = 'sheet-empty'
        MustPrint = $false
        Question = "The fourteen empty workbooks' shape: one sheet, no cell anywhere. This engine refuses the conversion (exit 3)."
        Build = {
            param([object] $Sheet)
            # Nothing. The arm IS the absence.
            $null = $Sheet
        }
    }
    [pscustomobject] @{
        Id = 'print-area-hidden-rows'
        MustPrint = $false
        Question = "An EXPLICIT print area over the hidden rows. FS-03 §4.1 does not trim a stated area, so if the rule lived in §4.2's trimming alone this arm would print and `rows-hidden` would not."
        Build = {
            param([object] $Sheet)
            for ($row = 1; $row -le 4; $row++) {
                $Sheet.Cells.Item($row, 1).Value2 = [int] $row
                $Sheet.Rows.Item($row).Hidden = $true
            }
            $Sheet.PageSetup.PrintArea = '$A$1:$A$4'
        }
    }
)

# The two public-mirror entries copied verbatim by `corpus`. `PUB-0076` is the id RE-1155 published
# a C-RENDER-FAIL against; `PUB-0216` is one of the fourteen that carry no cell at all.
$script:CorpusArms = @(
    [pscustomobject] @{ Id = 'PUB-0076'; Question = 'The published id: three visible sheets, four cells in hidden rows on the first, no cells on the other two.' }
    [pscustomobject] @{ Id = 'PUB-0216'; Question = 'One of the fourteen: a workbook carrying no cell at all.' }
)

function Select-Arms {
    param([object[]] $Arms)
    @($Arms | Where-Object { -not $Filter -or $_.Id -like "*$Filter*" })
}

function Get-AllArmIds {
    @(Select-Arms -Arms $script:Workbooks | ForEach-Object { $_.Id }) +
    @(Select-Arms -Arms $script:CorpusArms | ForEach-Object { $_.Id })
}

# ---------------------------------------------------------------------------------------------
# author
# ---------------------------------------------------------------------------------------------

function Invoke-Author {
    if (-not (Test-Path $OutDir)) { $null = New-Item -ItemType Directory -Path $OutDir -Force }

    foreach ($plan in (Select-Arms -Arms $script:Workbooks)) {
        $path = Join-Path $OutDir "$($plan.Id).xlsx"
        if (Test-Path $path) { Remove-Item -Force $path }

        $excel = $null
        try {
            $excel = New-Excel
            Write-Host "author: $($plan.Id)"
            $workbook = New-SingleSheetWorkbook -Excel $excel
            & $plan.Build -Sheet $workbook.Worksheets.Item(1)
            $workbook.SaveAs($path, $XlOpenXMLWorkbook)
            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }

        Write-Host "  wrote $path ($((Get-Item $path).Length) bytes)"
    }
}

# ---------------------------------------------------------------------------------------------
# corpus
# ---------------------------------------------------------------------------------------------

function Invoke-Corpus {
    $arms = Select-Arms -Arms $script:CorpusArms
    if ($arms.Count -eq 0) { return }

    if (-not $PoiPath) {
        Write-Host "corpus: skipped — pass -PoiPath <poi>\test-data\spreadsheet to take the two real-byte arms."
        return
    }
    if (-not (Test-Path $PoiPath)) { throw "No such directory: $PoiPath" }
    if (-not $IntakeRecord) {
        Write-Host "corpus: skipped — pass -IntakeRecord <poi-batch-1.json> to check the two real-byte arms' hashes."
        return
    }
    if (-not (Test-Path -LiteralPath $IntakeRecord)) { throw "No such file: $IntakeRecord" }
    if (-not (Test-Path $OutDir)) { $null = New-Item -ItemType Directory -Path $OutDir -Force }

    # The record is what says which source file an id is and what it must hash to. A file whose
    # digest does not match is not copied: the mirror's own rebuild refuses the same way, and an
    # arm taken over other bytes would not be a re-take of the published reading.
    $record = Get-Content -LiteralPath $IntakeRecord -Raw | ConvertFrom-Json
    foreach ($arm in $arms) {
        $entry = @($record.entries | Where-Object { $_.id -eq $arm.Id })
        if ($entry.Count -ne 1) { throw "poi-batch-1.json holds $($entry.Count) entries for $($arm.Id)." }
        $entry = $entry[0]

        $source = Join-Path $PoiPath $entry.sourceFile
        if (-not (Test-Path $source)) { throw "$($arm.Id): no $($entry.sourceFile) under $PoiPath." }

        $actual = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $entry.sha256) {
            throw "$($arm.Id): $($entry.sourceFile) hashes $actual, the record says $($entry.sha256)."
        }

        $target = Join-Path $OutDir "$($arm.Id)$([IO.Path]::GetExtension($entry.sourceFile))"
        Copy-Item -LiteralPath $source -Destination $target -Force
        Write-Host "corpus: $($arm.Id) <- $($entry.sourceFile) ($($entry.bytes) bytes, sha256 ok)"
    }
}

# ---------------------------------------------------------------------------------------------
# export — FS-13 §2.2's pinned settings, verbatim
# ---------------------------------------------------------------------------------------------

function Get-ArmWorkbook {
    param([string] $Id)

    $matched = @(Get-ChildItem -Path $OutDir -File -ErrorAction SilentlyContinue |
        Where-Object { $_.BaseName -eq $Id -and $_.Extension -in '.xlsx', '.xlsm' })
    if ($matched.Count -eq 0) { return $null }
    $matched[0].FullName
}

function Invoke-Export {
    foreach ($id in (Get-AllArmIds)) {
        $book = Get-ArmWorkbook -Id $id
        if (-not $book) {
            Write-Host "export: $id — no workbook (run -Verb author / -Verb corpus first). Skipped."
            continue
        }

        $pdf = Join-Path $OutDir "$id.pdf"
        if (Test-Path $pdf) { Remove-Item -Force $pdf }

        $reading = [ordered] @{ id = $id; exported = $false; error = $null; sheets = @() }
        $excel = $null
        try {
            $excel = New-Excel
            # FS-13 §2.2's Open arguments, positionally — IDispatch has no named ones (ADR-013).
            # UpdateLinks 0, ReadOnly true, IgnoreReadOnlyRecommended true, AddToMru false.
            $workbook = $excel.Workbooks.Open($book, 0, $true, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing,
                [Type]::Missing, [Type]::Missing, $false)

            try {
                $workbook.ExportAsFixedFormat($XlTypePDF, $pdf, $XlQualityStandard, $false, $false)
                $reading.exported = $true
            }
            catch {
                # An export that refuses is the apparatus half's answer, not a driver fault: the
                # runner would have taken HRN001 and written no oracle at all. Recorded and carried.
                $reading.error = $_.Exception.Message
                Write-Host "  export REFUSED: $($_.Exception.Message)"
            }

            # §2.2's 2026-11-27 amendment: the per-sheet count exists only while the workbook is
            # open in the Excel that printed it, and only after it has printed.
            for ($i = 1; $i -le $workbook.Worksheets.Count; $i++) {
                $sheet = $workbook.Worksheets.Item($i)
                $count = $sheet.PageSetup.Pages.Count
                $reading.sheets += , [ordered] @{ index = $i; name = $sheet.Name; pages = $count }
                Write-Host ("  sheet {0,-14} pages = {1}" -f $sheet.Name, $count)
            }

            $workbook.Close($false)
        }
        finally { Remove-Excel -Excel $excel }

        $bytes = if (Test-Path $pdf) { (Get-Item $pdf).Length } else { $null }
        $reading.pdfBytes = $bytes
        $reading | ConvertTo-Json -Depth 5 |
            Set-Content -LiteralPath (Join-Path $OutDir "$id.export.json") -Encoding utf8
        Write-Host "export: $id -> $(if ($bytes) { "$pdf ($bytes bytes)" } else { 'no document' })"
    }
}

# ---------------------------------------------------------------------------------------------
# read — the oracle column, re-derivable without Excel
# ---------------------------------------------------------------------------------------------

function Import-PdfPig {
    <#
    .SYNOPSIS
        Loads PdfPig out of the NuGet cache at the version this repository pins.
    .DESCRIPTION
        The version is READ from `Directory.Packages.props` rather than spelled here, so a pin bump
        moves this driver with it. Nothing is added to any project: the assembly is loaded into
        this PowerShell session and no further.
    #>
    $props = Join-Path $RepoRoot 'Directory.Packages.props'
    $text = Get-Content -LiteralPath $props -Raw
    if ($text -notmatch '<PackageVersion\s+Include="PdfPig"\s+Version="([^"]+)"') {
        throw "Directory.Packages.props states no PdfPig version."
    }
    $version = $Matches[1]

    $root = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
    $dir = Join-Path $root "pdfpig/$version/lib/net8.0"
    if (-not (Test-Path $dir)) { throw "PdfPig $version is not in the package cache at $dir." }

    foreach ($dll in (Get-ChildItem $dir -Filter *.dll)) {
        [void] [Reflection.Assembly]::LoadFrom($dll.FullName)
    }
    Write-Host "PdfPig $version from $dir"
}

function Invoke-Read {
    Import-PdfPig

    $rows = @()
    foreach ($id in (Get-AllArmIds)) {
        $pdf = Join-Path $OutDir "$id.pdf"
        if (-not (Test-Path $pdf)) {
            $rows += , [pscustomobject] @{ Id = $id; Bytes = $null; Pages = 'no document'; MediaBox = $null; SheetPages = $null }
            continue
        }

        $bytes = [IO.File]::ReadAllBytes($pdf)
        # The two raw facts RE-1155's census read off these files. Excel writes the page tree
        # uncompressed, so both are visible without a parser and corroborate PdfPig's count.
        $text = [Text.Encoding]::Latin1.GetString($bytes)
        $hasMediaBox = $text.Contains('/MediaBox')

        $pages = $null
        try {
            $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf)
            try { $pages = $document.NumberOfPages } finally { $document.Dispose() }
        }
        catch { $pages = "open failed: $($_.Exception.Message)" }

        $sheetPages = $null
        $sidecar = Join-Path $OutDir "$id.export.json"
        if (Test-Path $sidecar) {
            $reading = Get-Content -LiteralPath $sidecar -Raw | ConvertFrom-Json
            $sheetPages = ($reading.sheets | ForEach-Object { "$($_.name)=$($_.pages)" }) -join ' '
        }

        $rows += , [pscustomobject] @{
            Id = $id
            Bytes = $bytes.Length
            Pages = $pages
            MediaBox = $hasMediaBox
            SheetPages = $sheetPages
        }
    }

    $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host

    # The controls. A batch in which either of these reads zero is a broken authoring or export
    # path, and every other row of it means nothing — so it stops the run rather than being
    # transcribed into a record.
    foreach ($plan in ($script:Workbooks | Where-Object { $_.MustPrint })) {
        $row = @($rows | Where-Object { $_.Id -eq $plan.Id })
        if ($row.Count -eq 0) { continue }
        if ($row[0].Pages -isnot [int] -or $row[0].Pages -lt 1) {
            throw ("Control arm '{0}' printed {1} pages. A batch whose controls do not print is " +
                'evidence of nothing — fix the driver before reading any other row.') -f $plan.Id, $row[0].Pages
        }
    }
    Write-Host 'controls: every must-print arm printed at least one page.'
}

function Invoke-Text {
    <#
    .SYNOPSIS
        Every word on page 1 of each exported PDF, with the y of its bounding box.
    .DESCRIPTION
        Two of the questions here are answered by WHERE the ink is rather than by how many pages
        came out: whether an explicit print area over hidden rows prints their values or a blank
        page, and whether the automatic range of `hidden-above-visible` starts at the first visible
        row or at the first visible row holding a cell. `plain` is the positional reference — one
        cell, at A1, at the top of the body.
    #>
    Import-PdfPig

    foreach ($id in (Get-AllArmIds)) {
        $pdf = Join-Path $OutDir "$id.pdf"
        if (-not (Test-Path $pdf)) { continue }

        $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf)
        try {
            if ($document.NumberOfPages -lt 1) {
                Write-Host ("{0,-26} no page" -f $id)
                continue
            }
            $page = $document.GetPage(1)
            $words = @($page.GetWords() | ForEach-Object {
                    '{0}@({1:F1},{2:F1})' -f $_.Text, $_.BoundingBox.Left, $_.BoundingBox.Top
                })
            Write-Host ("{0,-26} media {1:F1}x{2:F1}  words: {3}" -f
                $id, $page.Width, $page.Height, ($(if ($words.Count) { $words -join ' ' } else { '(none)' })))
        }
        finally { $document.Dispose() }
    }
}

# ---------------------------------------------------------------------------------------------
# candidate — this engine's answer to the same workbooks
# ---------------------------------------------------------------------------------------------

function Invoke-Candidate {
    $cli = Join-Path $RepoRoot 'src/Rendlio.Cli/bin/Debug/net10.0/Rendlio.Cli.exe'
    if (-not (Test-Path $cli)) { throw "No CLI at $cli — run `dotnet build rendlio.sln` first." }

    Import-PdfPig

    $rows = @()
    foreach ($id in (Get-AllArmIds)) {
        $book = Get-ArmWorkbook -Id $id
        if (-not $book) { continue }

        $out = Join-Path $OutDir "$id.candidate.pdf"
        $report = Join-Path $OutDir "$id.candidate.report.json"
        foreach ($stale in @($out, $report)) { if (Test-Path $stale) { Remove-Item -Force $stale } }

        & $cli sheets convert $book -o $out --report $report 2>&1 | Out-Null
        $exit = $LASTEXITCODE

        $pages = $null
        if (Test-Path $out) {
            $document = [UglyToad.PdfPig.PdfDocument]::Open($out)
            try { $pages = $document.NumberOfPages } finally { $document.Dispose() }
        }

        $warnings = $null
        if (Test-Path $report) {
            $json = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
            if ($json.PSObject.Properties.Name -contains 'warnings') {
                $warnings = (@($json.warnings | ForEach-Object { $_.code }) | Sort-Object -Unique) -join ','
            }
        }

        $rows += , [pscustomobject] @{ Id = $id; Exit = $exit; Pages = $pages; Warnings = $warnings }
    }

    $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
}

# ---------------------------------------------------------------------------------------------

switch ($Verb) {
    'author' { Invoke-Author }
    'corpus' { Invoke-Corpus }
    'export' { Invoke-Export }
    'read' { Invoke-Read }
    'text' { Invoke-Text }
    'candidate' { Invoke-Candidate }
    'all' {
        Invoke-Author
        Invoke-Corpus
        Invoke-Export
        Invoke-Read
        Invoke-Text
        Invoke-Candidate
    }
}
