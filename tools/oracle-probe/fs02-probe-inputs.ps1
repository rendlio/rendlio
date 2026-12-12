#Requires -Version 7
<#
.SYNOPSIS
    FS-02 open decisions 1, 2, 3, 5, 6, 8 and 9 — the seven probe-tier inputs under
    `corpus/probe/FS-02/`: regenerate them, and ask desktop Excel whether it loads them.

.DESCRIPTION
    The seven workbooks are written by `tests/Rendlio.Harness/NumFixtures.ProbeInputs.cs` into the
    git-ignored probe tier (FS-13 §1.2), so nothing under `corpus/` is committed and the durable
    evidence is three things: the generator, the SHA-256 of what it writes, and the load verdict
    desktop Excel gave those bytes — the unpublished oracle-probe record FS-02-num-fixture-load §13.
    `NumProbeInputTests` holds the generator to the recorded hashes; this script is what produced
    the verdicts beside them, so the next contributor can re-derive the table instead of trusting it.

      write  — regenerates the seven inputs through the test project's opt-in switch
               (RENDLIO_WRITE_PROBE_INPUTS=1), the same shape as NumFixtureRegeneration's. Last
               run's inputs are deleted first, so a directory the generator no longer owns cannot be
               probed as though it did.
      open   — opens each input in its OWN fresh Excel instance under the FS-13 §2.2 pinned
               settings and prints one table row per input: path, SHA-256, verdict. A refusal can
               leave an automation instance unable to open the next file — the load record's §1 and
               §9.3 measured exactly that — so no instance is shared between two inputs.
      all    — write, then open.
      bisect — only `text-sections`, the one input Excel refuses: twenty one-cell workbooks, one
               format code each, a fresh instance apiece, which is what attributes that refusal to
               a shape rather than to the file — the load record's §13.1. The first nine are read
               out of the input's own bytes (code, value kind and value, in row order), so the
               table cannot drift from the workbook it bisects; the other eleven are controls that
               vary one thing each. Not part of `all`: it is twenty Excel starts and it is only
               owed again when the input's cells or the loader change.

    It settles NOTHING about what Excel prints. "Excel loads these bytes" is a file-level fact the
    ledger needs and is not an answer to any of the seven open decisions, all of which stay queued
    to the FS-13 §2 rig (the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9). The one
    input of the eight that is also a gating assertion, OPEN-7's `spec/fixtures/NUM/ampm-case/`,
    is a committed fixture and is probed by `tools/fixture-verdicts` like every other one.

    Output goes to `oracle-output/FS-02-probe-inputs/`, which `.gitignore` keeps out of the tree
    (FS-13: oracle output is never committed). The committed evidence is the record plus the
    generator.

.NOTES
    Deviates from FS-13 §2 the same way every driver here does: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build it observed, claiming nothing about
    any other. Every §2.2 setting IS applied, verbatim, below.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs02-probe-inputs.ps1 -Verb all

.EXAMPLE
    pwsh -File tools/oracle-probe/fs02-probe-inputs.ps1 -Verb bisect
#>
[CmdletBinding()]
param(
    [ValidateSet('write', 'open', 'all', 'bisect')]
    [string] $Verb = 'all'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$ProbeRoot = Join-Path $RepoRoot 'corpus/probe/FS-02'
$OutDir = Join-Path $RepoRoot 'oracle-output/FS-02-probe-inputs'
$TestProject = Join-Path $RepoRoot 'tests/Rendlio.NumberFormats.Tests'
$WriterTest = 'FullyQualifiedName~NumProbeInputTests.Writes_the_probe_inputs_only_when_asked'

# --- FS-13 §2.2 pinned settings, and Workbooks.Open's argument positions.
$MsoAutomationSecurityForceDisable = 3
$XlNormalLoad = 0

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched. Same rule as fs04-open-1-8.ps1, and for the same reason: this script is meant to
# be re-run, and a blanket sweep force-closes somebody's unsaved workbook with no recovery dialog.
$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the verdicts matter — ' +
            'the FS-13 §2.2 settings are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false
    return $excel
}

# Workbooks.Open through Type.InvokeMember with all FIFTEEN arguments — Filename, UpdateLinks,
# ReadOnly, Format, Password, WriteResPassword, IgnoreReadOnlyRecommended, Origin, Delimiter,
# Editable, Notify, Converter, AddToMru, Local, CorruptLoad — so `xlNormalLoad` lands in
# CorruptLoad and not in Local. PowerShell's own COM adapter refuses the fifteen-argument call in
# every form (tools/oracle-probe/README.md §3), which is why this is not `$excel.Workbooks.Open(…)`.
function Open-Probe([object] $excel, [string] $path) {
    $books = $excel.Workbooks
    return $books.GetType().InvokeMember(
        'Open', [System.Reflection.BindingFlags]::InvokeMethod, $null, $books,
        @($path, 0, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $true,
            [Type]::Missing, [Type]::Missing, [Type]::Missing, $false,
            [Type]::Missing, $false, [Type]::Missing, $XlNormalLoad))
}

function Stop-Excel([object] $workbook, [object] $excel) {
    if ($workbook) { try { $workbook.Close($false) } catch { Write-Verbose "close: $_" } }
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    $ours = @(Get-Process EXCEL -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $script:PreexistingExcel })
    $ours | Stop-Process -Force -ErrorAction SilentlyContinue

    # WAIT for them rather than trusting the kill: `open` starts one instance per input, back to
    # back, and a dying instance the next New-Excel snapshots as PRE-EXISTING is un-killable for
    # the rest of the run — the one leak this driver must not have, because a surviving EXCEL.EXE
    # holds a handle on the worktree.
    foreach ($process in $ours) {
        try { $process.WaitForExit(15000) | Out-Null } catch { Write-Verbose "wait: $_" }
    }
}

# The four-part file version of the EXCEL.EXE this instance runs from — the build the record
# states, and the only thing it claims about Excel. `Application.Build` is the third part alone.
function Get-ExcelBuild([object] $excel) {
    $path = $excel.Path
    foreach ($name in @('EXCEL.EXE', 'excel.exe')) {
        $exe = Join-Path $path $name
        if (Test-Path $exe) { return (Get-Item $exe).VersionInfo.ProductVersion }
    }

    return "$($excel.Version).$($excel.Build)"
}

function Invoke-Write {
    if (Test-Path -LiteralPath $ProbeRoot) { Remove-Item -LiteralPath $ProbeRoot -Recurse -Force }

    $env:RENDLIO_WRITE_PROBE_INPUTS = '1'
    try {
        & dotnet test $TestProject --filter $WriterTest -nologo -v q
        if ($LASTEXITCODE -ne 0) { throw "dotnet test exited $LASTEXITCODE; the probe-tier inputs were not written." }
    }
    finally {
        Remove-Item Env:RENDLIO_WRITE_PROBE_INPUTS -ErrorAction SilentlyContinue
    }

    $written = @(Get-ChildItem -LiteralPath $ProbeRoot -Filter input.xlsx -Recurse)
    ''
    "=== wrote $($written.Count) probe-tier input(s) under corpus/probe/FS-02/ ==="
    foreach ($file in $written) {
        "  " + [IO.Path]::GetRelativePath($RepoRoot, $file.FullName).Replace('\', '/')
    }
}

function Invoke-Open {
    if (-not (Test-Path -LiteralPath $ProbeRoot)) {
        throw "No probe-tier inputs under $ProbeRoot. Run -Verb write first."
    }

    $inputs = @(Get-ChildItem -LiteralPath $ProbeRoot -Directory | Sort-Object Name |
            ForEach-Object { Join-Path $_.FullName 'input.xlsx' } | Where-Object { Test-Path -LiteralPath $_ })
    if ($inputs.Count -eq 0) { throw "No input.xlsx under $ProbeRoot. Run -Verb write first." }

    # Delete last run's artefacts before writing this run's, so a stale table from a luckier run
    # cannot be mistaken for current evidence.
    New-Item -ItemType Directory -Force $OutDir | Out-Null
    $report = Join-Path $OutDir 'verdicts.md'
    if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report -Force }

    $build = $null
    $rows = @('| input | sha256 | verdict |', '|---|---|---|')
    ''
    '=== Excel load verdicts, one fresh instance per input ==='
    foreach ($path in $inputs) {
        $relative = [IO.Path]::GetRelativePath($RepoRoot, $path).Replace('\', '/')
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $excel = $null
        $workbook = $null
        $detail = ''
        try {
            $excel = New-Excel
            if (-not $build) { $build = Get-ExcelBuild $excel }
            try {
                $workbook = Open-Probe $excel $path
                $verdict = 'opens'
            }
            catch {
                # The observation, not an error in the driver: with DisplayAlerts off, the repair
                # prompt a human sees is a failed Open, and the two are the same reading.
                $verdict = 'refuses'
                $detail = '  (' + ($_.Exception.Message -replace '\s+', ' ') + ')'
            }
        }
        finally { Stop-Excel $workbook $excel }

        $rows += "| ``$relative`` | ``$hash`` | **$verdict** |"
        "{0,-46} {1,-8} {2}{3}" -f $relative, $verdict, $hash, $detail
    }

    ''
    "Excel build (EXCEL.EXE file version): $build"
    ''
    $rows
    $rows | Set-Content -LiteralPath $report -Encoding utf8
    "written to $([IO.Path]::GetRelativePath($RepoRoot, $report).Replace('\', '/'))"
}

# --- The §13.1 bisection of the one input Excel refuses.

$BisectDir = Join-Path $OutDir 'bisect'
$TextSectionsInput = Join-Path $ProbeRoot 'text-sections/input.xlsx'
$Main = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
$Rel = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'

# The eleven controls, each varying ONE thing against the nine cells read out of the input: the
# number of text sections, the position of the text section, and — for the two cells the input
# carries on a number — the value kind. `0.00` re-takes §3's ordinary control, so a refusal that
# was really the package shape would show up as a red control rather than as a shape.
$BisectControls = @(
    @{ Code = '@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '"one:"@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '0;@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '0;0;@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '0;0;0;@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '@;0'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '0;@;0'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '@;@'; Kind = 'text'; Value = 'abc'; Note = '(control)' }
    @{ Code = '0;0;@;@'; Kind = 'text'; Value = 'abc'; Note = '(control, the kind varied)' }
    @{ Code = '[<0]0;@;@'; Kind = 'text'; Value = 'abc'; Note = '(control, the kind varied)' }
    @{ Code = '0.00'; Kind = 'number'; Value = '5'; Note = "(§3's control, re-taken)" }
)

function Get-ZipText([object] $zip, [string] $name) {
    $entry = $zip.GetEntry($name)
    if (-not $entry) { throw "$name is not in $TextSectionsInput." }

    $stream = $entry.Open()
    try {
        $reader = [IO.StreamReader]::new($stream)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $stream.Dispose() }
}

# The input's own cells — code, value kind, value — in row order, joined through cellXfs the way a
# reader does. Read rather than transcribed on purpose: §13.1's first block IS this list, and
# `NumProbeInputTests` holds the record's table to the generator that writes these bytes, so a
# transcription here would be a third copy for the other two to disagree with.
function Get-ProbeCells([string] $path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        $styles = [xml] (Get-ZipText $zip 'xl/styles.xml')
        $sheet = [xml] (Get-ZipText $zip 'xl/worksheets/sheet1.xml')
    }
    finally { $zip.Dispose() }

    $codes = @{}
    foreach ($format in @($styles.styleSheet.numFmts.numFmt)) {
        $codes[$format.GetAttribute('numFmtId')] = $format.GetAttribute('formatCode')
    }

    $xfs = @($styles.styleSheet.cellXfs.xf)
    $cells = @()
    foreach ($row in @($sheet.worksheet.sheetData.row)) {
        foreach ($cell in @($row.c)) {
            $type = $cell.GetAttribute('t')
            $kind = switch ($type) {
                '' { 'number' }
                'inlineStr' { 'text' }
                default { throw "Cell $($cell.GetAttribute('r')) is a '$type' cell; the bisection writes text and number cells only." }
            }

            $cells += @{
                Code = $codes[$xfs[[int] $cell.GetAttribute('s')].GetAttribute('numFmtId')]
                Kind = $kind
                Value = $cell.InnerText
                Note = ''
            }
        }
    }

    return $cells
}

# §2's shared-entry package shape with ONE numFmt, ONE cellXfs entry and ONE cell: a refusal then
# names one code, which is the whole mechanism of the bisection. No column width and no second
# font — the codes here are about sections, not geometry.
function New-OneCellBook([string] $path, [string] $code, [string] $kind, [string] $value) {
    $escape = {
        param([string] $text)
        $text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;').Replace('"', '&quot;')
    }

    $body = if ($kind -eq 'text') { '<c r="A1" s="0" t="inlineStr"><is><t>' + (& $escape $value) + '</t></is></c>' }
    else { '<c r="A1" s="0"><v>' + $value + '</v></c>' }

    # Every part is a local FIRST, and the array below only names them. A concatenation written
    # inline as an element of a multi-line @(…) literal does not concatenate — PowerShell splits
    # `'a' + $x + 'b'` into three elements there and takes the `+` as unary, so `$part[1]` is the
    # first fragment alone. Round 2 of this section was measured on packages truncated at
    # `xmlns="`, every variant refused including `0.00`, and the controls are what caught it.
    $contentTypes = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>'
    $packageRels = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="' + $Rel + '/officeDocument" Target="xl/workbook.xml"/></Relationships>'
    $workbook = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="' + $Main + '" xmlns:r="' + $Rel + '"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>'
    $workbookRels = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="' + $Rel + '/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="' + $Rel + '/styles" Target="styles.xml"/></Relationships>'
    $styles = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="' + $Main + '"><numFmts count="1"><numFmt numFmtId="164" formatCode="' + (& $escape $code) + '"/></numFmts><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles><dxfs count="0"/></styleSheet>'
    $sheet = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="' + $Main + '"><sheetData><row r="1">' + $body + '</row></sheetData></worksheet>'

    $parts = @(
        @('[Content_Types].xml', $contentTypes),
        @('_rels/.rels', $packageRels),
        @('xl/workbook.xml', $workbook),
        @('xl/_rels/workbook.xml.rels', $workbookRels),
        @('xl/styles.xml', $styles),
        @('xl/worksheets/sheet1.xml', $sheet)
    )

    # Read back before the file is offered to Excel: a part that did not survive assembly is a
    # refusal this driver caused, and it would be indistinguishable from Excel's own in the table.
    foreach ($part in $parts) {
        if (-not $part[1].EndsWith('>')) { throw "The $($part[0]) part was truncated at assembly: $($part[1])" }
    }

    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    $zip = [IO.Compression.ZipFile]::Open($path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($part in $parts) {
            $stream = $zip.CreateEntry($part[0]).Open()
            try {
                $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
                try { $writer.Write($part[1]) } finally { $writer.Dispose() }
            }
            finally { $stream.Dispose() }
        }
    }
    finally { $zip.Dispose() }
}

function Invoke-Bisect {
    if (-not (Test-Path -LiteralPath $TextSectionsInput)) {
        throw "No $TextSectionsInput. Run -Verb write first."
    }

    $variants = @(Get-ProbeCells $TextSectionsInput) + $BisectControls

    New-Item -ItemType Directory -Force $BisectDir | Out-Null
    Get-ChildItem -LiteralPath $BisectDir -Filter *.xlsx | Remove-Item -Force
    $report = Join-Path $OutDir 'bisect.md'
    if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report -Force }

    $rowFormat = '| `{0}`{1} | {2} `{3}` | {4} |'
    $rows = @('| format code | cell | Excel |', '|---|---|---|')
    $opened = @{}
    $build = $null
    $index = 0
    ''
    '=== text-sections, bisected: one code per workbook, one fresh instance each ==='
    foreach ($variant in $variants) {
        $index++
        $path = Join-Path $BisectDir ('{0:d2}.xlsx' -f $index)
        New-OneCellBook $path $variant.Code $variant.Kind $variant.Value

        $excel = $null
        $workbook = $null
        $detail = ''
        try {
            $excel = New-Excel
            if (-not $build) { $build = Get-ExcelBuild $excel }
            try {
                $workbook = Open-Probe $excel $path
                $verdict = 'opens'
            }
            catch {
                $verdict = 'refuses'
                $detail = '  (' + ($_.Exception.Message -replace '\s+', ' ') + ')'
            }
        }
        finally { Stop-Excel $workbook $excel }

        $note = if ($variant.Note) { ' ' + $variant.Note } else { '' }
        $rows += $rowFormat -f $variant.Code, $note, $variant.Kind, $variant.Value,
            $(if ($verdict -eq 'refuses') { '**refuses**' } else { 'opens' })
        $opened[$variant.Code] = ($opened[$variant.Code] -or $verdict -eq 'opens')
        "{0,-24} {1,-8} {2,-6} {3,-30} {4}" -f $variant.Code, $variant.Kind, $variant.Value, $variant.Note, ($verdict + $detail)
    }

    # The bisection is only evidence about codes if the codes are the only thing that varied, and
    # these three say so: `0.00` is an ordinary numeric format, `@` is a bare text section and
    # `0;0;0;@` is the deepest single-text-section code here. If any of them refuses, what refused
    # is the package this driver assembled or the install it was offered to — the whole table then
    # says nothing about sections and must not be transcribed into the record.
    foreach ($control in @('0.00', '@', '0;0;0;@')) {
        if (-not $opened[$control]) {
            throw ("The control '$control' refused. Every row above is then a fact about this " +
                'driver or this Excel and not about the codes — do not record it.')
        }
    }

    ''
    "Excel build (EXCEL.EXE file version): $build"
    ''
    $rows
    $rows | Set-Content -LiteralPath $report -Encoding utf8
    "written to $([IO.Path]::GetRelativePath($RepoRoot, $report).Replace('\', '/'))"
}

switch ($Verb) {
    'write' { Invoke-Write }
    'open' { Invoke-Open }
    'all' { Invoke-Write; Invoke-Open }
    'bisect' { Invoke-Bisect }
}
