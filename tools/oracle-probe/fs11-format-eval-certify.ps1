#Requires -Version 7
<#
.SYNOPSIS
    Authors the six FS-11 §6 certification fixtures IN DESKTOP EXCEL, so every row's expected value
    is the one Excel itself computed and saved.

.DESCRIPTION
    FS-11 §6 rule 1 gives the `formatting` scope of `spec/recalc-profile-v1.yaml` an oracle of its
    own: Excel-SAVED CACHED VALUES. A function enters that scope only when a
    `REC/format-eval-certify-*` fixture carries an expression the engine reproduces the saved value
    of. This driver writes those fixtures.

    One workbook per family, one sheet, one certification row per line:

      A..D  the row's inputs, literal — or, where the row needs an error in its input, a CELL
            FORMULA whose cached value Excel saved
      E     the expression, entered as an ordinary CELL FORMULA, so the saved package carries
            Excel's computed result in its `<v>`. THIS IS THE ORACLE.
      F     `formulaText` — the same expression as a STRING, without the leading `=`, which is how
            ECMA-376 spells a `cfRule/formula` and therefore how the engine is handed one
      G     `functions` — the functions this row certifies, comma-separated; EMPTY for a row that
            certifies an operator rather than a function
      H     `verdict` — `certified` or `not-certified`, the MEASURED state of this row
      I     `note` — what the row is for

    F is repeated rather than re-derived from E's `f` element on purpose. FS-11 §2.4 tokenises
    formula text for DETECTION only; reading `f` to REPLAY it through the engine would be
    evaluation-by-Rendlio if engine code did it. Here the certification TEST does it, out of a
    column the fixture states, and engine code never reads a fixture at all.

    H is not the fixture marking its own homework. It is a two-sided pin: the certification suite
    asserts the MEASURED agreement equals this column, so a `certified` row that regresses is red
    AND a `not-certified` row the engine learns to answer is red until it is promoted. It is
    written from a measurement — `-Verb author` twice, with the verdict table in
    `fs11-format-eval-certify-rows.ps1` edited in between — and never from a guess.

    Verbs:
      author  — authors all seven workbooks straight into `spec/fixtures/REC/…`. Needs Excel. The
                saved bytes ARE the fixture, less who saved them and in which folder:
                `Clear-Identity` takes both out before the file is anybody's to commit.
      read    — re-derives each family's row table from the COMMITTED bytes, as markdown. Needs no
                Excel, so the READMEs are checkable on any box.
      verify  — `read` plus the cross-check that makes `author` honest: E's formula is F's text
                with a leading `=`, for every row but the clock rows, where E states
                `DATE(2026,9,11)` exactly where F states `TODAY()` or `NOW()`.

.NOTES
    **`author` is not idempotent.** An Excel save embeds the build and the save timestamp, so
    re-authoring changes the bytes and therefore the `spec/excel-verdicts.json` hash — `XLV032`
    until it is probed again. Re-author only to change what the fixture IS.

    Deviates from FS-13 §2 the way every other driver here does: no oracle VM exists yet, so this
    runs on the dev workstation and records the Excel build instead of pinning a channel. Every
    §2.2 setting IS applied, verbatim, below.

    Not a member of `rendlio.sln`: it is a COM driver, and the bytes in the tree were produced by
    this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb verify
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'read', 'verify')]
    [string] $Verb = 'verify',

    [string[]] $Family
)

$ErrorActionPreference = 'Stop'

# The `read` verb's tables are pasted into six fixture READMEs, and every note in them carries an
# em dash. Without this line the host encodes them in the console's code page and the README ends
# up with a different character from the one the workbook holds — which would make the README a
# near-copy of the fixture rather than a transcription of it.
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

. (Join-Path $PSScriptRoot 'fs11-format-eval-certify-rows.ps1')

# --- FS-13 §2.2 pinned settings, and the SaveAs format constant.
$MsoAutomationSecurityForceDisable = 3
$XlOpenXMLWorkbook = 51

# FS-04 §5.7's R for this lane, and the date the clock rows' helpers state literally. The same date
# `spec/fixtures/CF/expression-gantt` is pinned to, so one reference date serves the whole native
# lane.
$ReferenceDate = [datetime]'2026-09-11'
$ReferenceLiteral = '=DATE(2026,9,11)'

# FS-01 §4.4's two epochs are a fixed 1,462 days apart for any date after 1904-01-01.
$Epoch1904Offset = 1462

# The header, and the columns it names. Read by the certification suite as well as by a human.
$Header = @('in1', 'in2', 'in3', 'in4', 'excel', 'formulaText', 'functions', 'verdict', 'note')

$script:Use1904 = $false
$script:OwnExcel = [uint32]0

Add-Type -Namespace Win32 -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);
'@

function New-Excel {
    $excel = New-Object -ComObject Excel.Application
    [void][Win32.Window]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$script:OwnExcel)
    $excel.AutomationSecurity = $MsoAutomationSecurityForceDisable
    $excel.DisplayAlerts = $false
    $excel.AskToUpdateLinks = $false
    $excel.Visible = $false
    $excel.ScreenUpdating = $false
    $excel.SheetsInNewWorkbook = 1
    return $excel
}

function Stop-Excel([object] $excel) {
    if ($excel) { try { $excel.Quit() } catch { Write-Verbose "quit: $_" } }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 400

    # A leaked EXCEL.EXE holds a handle on the worktree and blocks the next run there, so a survivor of
    # Quit() has to go. By its own number only: any other EXCEL.EXE is somebody's open workbook, one
    # that was started after this driver included.
    if ($script:OwnExcel -ne 0) {
        Get-Process -Id $script:OwnExcel -ErrorAction SilentlyContinue |
            Where-Object ProcessName -eq 'EXCEL' |
            Stop-Process -Force -ErrorAction SilentlyContinue
        $script:OwnExcel = [uint32]0
    }
}

<#
.SYNOPSIS
    Takes out of a saved workbook who saved it and in which folder.

.DESCRIPTION
    Every Excel save writes the user's name twice into `docProps/core.xml`, may write a company and a
    manager into `docProps/app.xml`, and writes the folder into `xl/workbook.xml` (`x15ac:absPath`).
    These workbooks are published. Nothing else in the package is touched.
#>
function Clear-Identity([string] $path) {
    $archive = [System.IO.Compression.ZipFile]::Open($path, 'Update')
    try {
        $edits = @{
            'docProps/core.xml' = {
                param($xml)
                $xml -replace '(<(dc:creator|cp:lastModifiedBy)>)[^<]*(</)', '${1}Rendlio${3}'
            }
            'docProps/app.xml' = {
                param($xml)
                $xml -replace '(<(Company|Manager)>)[^<]*(</)', '${1}${3}'
            }
            'xl/workbook.xml' = {
                param($xml)
                $xml -replace '<mc:AlternateContent\b(?:(?!</mc:AlternateContent>).)*<x15ac:absPath\b.*?</mc:AlternateContent>', ''
            }
        }
        foreach ($part in $edits.Keys) {
            $entry = $archive.GetEntry($part)
            if (-not $entry) { continue }
            $reader = [System.IO.StreamReader]::new($entry.Open())
            $xml = $reader.ReadToEnd(); $reader.Dispose()
            $clean = & $edits[$part] $xml
            if ($clean -match 'absPath') { throw "$path still names the folder it was saved in" }
            $entry.Delete()
            $writer = [System.IO.StreamWriter]::new(
                $archive.CreateEntry($part).Open(), [System.Text.UTF8Encoding]::new($false))
            $writer.Write($clean); $writer.Dispose()
        }
    }
    finally { $archive.Dispose() }
}

# A1 column letters for a 1-based column index.
function Get-ColumnName([int] $index) {
    $name = ''
    while ($index -gt 0) {
        $remainder = ($index - 1) % 26
        $name = [char](65 + $remainder) + $name
        $index = [int](($index - 1 - $remainder) / 26)
    }
    return $name
}

# The workbook serial of a date under the workbook's own date system (FS-01 §4.4).
function Get-Serial([datetime] $date) {
    $serial = [double]$date.ToOADate()
    if ($script:Use1904) { $serial -= $Epoch1904Offset }
    return $serial
}

<#
.SYNOPSIS
    Writes one input cell, with its type stated.

.DESCRIPTION
    Every assignment casts explicitly. A value read out of a hashtable reaches the late-bound COM
    setter wrapped in a PSObject, and Excel's `Value2` rejects the wrapper with "Unable to cast
    object of type 'System.Int32' to type 'System.String'" — a message that names neither the cell
    nor the property.

    A string that begins with `=` is written as a FORMULA rather than as text: that is how the rows
    whose input is a cached ERROR get one, since a cell cannot hold `#DIV/0!` as a literal.
#>
function Write-Input([object] $sheet, [string] $address, [object] $value) {
    if ($null -eq $value) { return }

    $range = $sheet.Range($address)
    switch ($value) {
        { $_ -is [bool] } { $range.Value2 = [bool]$_; break }
        { $_ -is [datetime] } { $range.Value2 = [double](Get-Serial ([datetime]$_)); break }
        { $_ -is [string] -and $_.StartsWith('=') } { $range.Formula = [string]$_; break }
        { $_ -is [string] } { $range.Value2 = [string]$_; break }
        default { $range.Value2 = [double]$_ }
    }
}

<#
.SYNOPSIS
    One family's sheet, rows and blocks, saved as a package.
#>
function New-FamilyWorkbook {
    param(
        [object] $excel,
        [hashtable] $family,
        [string] $path,
        [bool] $use1904,
        [object[]] $rows)

    $script:Use1904 = $use1904

    $workbook = $excel.Workbooks.Add()
    try {
        if ($use1904) { $workbook.Date1904 = $true }

        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = $family.Sheet

        # F..I hold text that Excel would otherwise read as something else: `formulaText` begins
        # with `-` or `(` on some rows, and a leading `-` or `+` starts a formula. The Text format
        # is what keeps the column a column of strings.
        $sheet.Range('F:I').NumberFormat = '@'

        for ($column = 0; $column -lt $Header.Count; $column++) {
            $sheet.Range((Get-ColumnName ($column + 1)) + '1').Value2 = [string]$Header[$column]
        }

        foreach ($block in $family.Block) {
            $start = $sheet.Range([string]$block.At)
            $across = $block.ContainsKey('Across') -and $block.Across
            for ($at = 0; $at -lt $block.Values.Count; $at++) {
                $cell = if ($across) { $start.Offset(0, $at) } else { $start.Offset($at, 0) }
                Write-Input -sheet $sheet -address $cell.Address($false, $false) -value $block.Values[$at]
            }
        }

        for ($at = 0; $at -lt $rows.Count; $at++) {
            $number = $at + 2
            $row = $rows[$at]

            for ($input = 0; $input -lt $row.In.Count; $input++) {
                Write-Input -sheet $sheet `
                    -address ((Get-ColumnName ($input + 1)) + $number) `
                    -value $row.In[$input]
            }

            $formula = [string]$row.Formula -replace '\{r\}', $number
            $text = if ($row.ContainsKey('Text') -and $row.Text) {
                [string]$row.Text -replace '\{r\}', $number
            }
            else {
                $formula.Substring(1)
            }

            $sheet.Range("E$number").Formula = [string]$formula
            $sheet.Range("F$number").Value2 = [string]$text
            $sheet.Range("G$number").Value2 = [string]$row.Functions
            $sheet.Range("H$number").Value2 = [string]$(
                if ($row.ContainsKey('Verdict') -and $row.Verdict) { $row.Verdict } else { 'certified' })
            $sheet.Range("I$number").Value2 = [string]$row.Note
        }

        $workbook.Application.CalculateFullRebuild()

        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        $workbook.SaveAs($path, $XlOpenXMLWorkbook)
    }
    finally {
        try { $workbook.Close($false) } catch { Write-Verbose "close: $_" }
        $script:Use1904 = $false
    }

    Clear-Identity $path
}

function Get-Selected {
    if (-not $Family) { return $Families }
    return @($Families | Where-Object { $_.Name -in $Family })
}

function Get-FixtureDirectory([string] $name) {
    return Join-Path $RepoRoot ('spec/fixtures/REC/format-eval-certify-' + $name)
}

function Invoke-Author {
    $excel = $null
    try {
        $excel = New-Excel
        foreach ($family in Get-Selected) {
            $directory = Get-FixtureDirectory $family.Name
            if (-not (Test-Path -LiteralPath $directory)) {
                New-Item -ItemType Directory -Path $directory | Out-Null
            }

            $path = Join-Path $directory 'input.xlsx'
            New-FamilyWorkbook -excel $excel -family $family -path $path -use1904 $false -rows $family.Rows
            Write-Host "authored $path ($($family.Rows.Count) rows)"

            if ($family.Name -ne 'date') { continue }

            # The second, small date workbook: FS-01 §4.4's other epoch, over the subset of rows
            # whose answer moves with it. Every serial-valued row is in it, and so are the rows
            # that read a component BACK out of a serial, because that is the half of the epoch a
            # component function sees.
            $rows1904 = @($family.Rows | Where-Object { $_.ContainsKey('In1904') -and $_.In1904 })
            $path1904 = Join-Path $directory 'input-1904.xlsx'
            New-FamilyWorkbook -excel $excel -family $family -path $path1904 -use1904 $true -rows $rows1904
            Write-Host "authored $path1904 ($($rows1904.Count) rows, 1904 date system)"
        }
    }
    finally {
        Stop-Excel $excel
    }
}

# --- the `read` half: no Excel, just the committed bytes ------------------------------------------

$SpreadsheetMl = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'

function Read-Part([string] $path, [string] $part) {
    $stream = [System.IO.File]::Open($path, 'Open', 'Read', 'ReadWrite')
    try {
        $archive = [System.IO.Compression.ZipArchive]::new($stream, 'Read')
        try {
            $entry = $archive.GetEntry($part)
            if (-not $entry) { return $null }
            $reader = [System.IO.StreamReader]::new($entry.Open())
            try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Get-SharedStrings([string] $path) {
    $xml = Read-Part $path 'xl/sharedStrings.xml'
    if (-not $xml) { return @() }

    $document = [xml]$xml
    $manager = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $manager.AddNamespace('x', $SpreadsheetMl)
    return @($document.SelectNodes('/x:sst/x:si', $manager) | ForEach-Object {
            ($_.SelectNodes('.//x:t', $manager) | ForEach-Object { $_.InnerText }) -join ''
        })
}

<#
.SYNOPSIS
    Every cell of the first worksheet, by address, as `{ Value, Formula, Kind }`.
#>
function Get-Cells([string] $path) {
    $strings = Get-SharedStrings $path
    $document = [xml](Read-Part $path 'xl/worksheets/sheet1.xml')
    $manager = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $manager.AddNamespace('x', $SpreadsheetMl)

    $cells = @{}
    foreach ($cell in $document.SelectNodes('//x:sheetData/x:row/x:c', $manager)) {
        $type = $cell.GetAttribute('t')
        $value = $cell.SelectSingleNode('x:v', $manager)
        $inline = $cell.SelectSingleNode('x:is', $manager)
        $formula = $cell.SelectSingleNode('x:f', $manager)

        $text = switch ($type) {
            's' { if ($value) { $strings[[int]$value.InnerText] } else { '' } }
            'inlineStr' { if ($inline) { ($inline.SelectNodes('.//x:t', $manager) | ForEach-Object { $_.InnerText }) -join '' } else { '' } }
            default { if ($value) { $value.InnerText } else { '' } }
        }

        $cells[$cell.GetAttribute('r')] = @{
            Kind    = if ($type) { $type } else { 'n' }
            Value   = $text
            Formula = if ($formula) { $formula.InnerText } else { $null }
        }
    }

    return $cells
}

function Format-Cell([hashtable] $cell) {
    if (-not $cell) { return '' }
    switch ($cell.Kind) {
        'b' { return $(if ($cell.Value -eq '1') { 'TRUE' } else { 'FALSE' }) }
        'e' { return $cell.Value }
        default { return $cell.Value }
    }
}

<#
.SYNOPSIS
    One workbook's rows, as the markdown table its README carries — and, under `-verify`, the
    cross-check that E's formula is F's text.
#>
function Invoke-Read([string] $path, [bool] $verify) {
    $cells = Get-Cells $path
    $problems = @()

    Write-Host ''
    Write-Host "### $path"
    Write-Host ''
    Write-Host '| row | inputs | `formulaText` | Excel saved | functions | verdict | note |'
    Write-Host '|---|---|---|---|---|---|---|'

    $number = 2
    while ($cells.ContainsKey("F$number")) {
        $inputs = @()
        foreach ($column in @('A', 'B', 'C', 'D')) {
            $cell = $cells["$column$number"]
            if (-not $cell) { continue }
            $shown = Format-Cell $cell
            if ($cell.Formula) { $shown = '=' + $cell.Formula + ' -> ' + $shown }
            $inputs += "$column=$shown"
        }

        $excel = $cells["E$number"]
        $text = $cells["F$number"].Value
        $functions = Format-Cell $cells["G$number"]
        $verdict = Format-Cell $cells["H$number"]
        $note = Format-Cell $cells["I$number"]

        $shownExcel = Format-Cell $excel
        if ($excel.Kind -eq 'str') { $shownExcel = '"' + $shownExcel + '"' }

        Write-Host ("| $number | " + (($inputs -join ', ') -replace '\|', '\|') + " | ``$text`` | " +
            "``$shownExcel`` | $functions | $verdict | $note |")

        if ($verify) {
            $expected = '=' + $text
            $actual = '=' + $excel.Formula

            # The clock rows are the ONE place E and F are meant to differ, and they differ in one
            # stated way: the helper states the reference date literally where the expression states
            # TODAY() or NOW(). Substituting it back has to reproduce E exactly, so a clock row is
            # checked rather than exempted.
            $substituted = $expected -replace 'TODAY\(\)', $ReferenceLiteral.Substring(1)
            $substituted = $substituted -replace 'NOW\(\)', $ReferenceLiteral.Substring(1)

            if ($actual -ne $expected -and $actual -ne $substituted) {
                $problems += "row $number`: E holds '$actual' where F states '$text'"
            }

            if ($verdict -notin @('certified', 'not-certified')) {
                $problems += "row $number`: verdict '$verdict' is neither certified nor not-certified"
            }
        }

        $number++
    }

    Write-Host ''
    Write-Host "$($number - 2) rows."

    return $problems
}

switch ($Verb) {
    'author' { Invoke-Author }
    default {
        $verify = $Verb -eq 'verify'
        $problems = @()
        # NOT `$family`: PowerShell variable names are case-insensitive, so a script-scope
        # `foreach ($family in ...)` would assign the hashtable to the `[string[]] $Family`
        # PARAMETER — which coerces it to a one-element string array, silently, and `.Name` then
        # reads empty. `Invoke-Author`'s identical loop is safe only because a function body is its
        # own scope. Measured; the symptom was six fixtures "not found" with no error.
        foreach ($selected in Get-Selected) {
            $directory = Get-FixtureDirectory $selected.Name
            foreach ($file in @('input.xlsx', 'input-1904.xlsx')) {
                $path = Join-Path $directory $file
                if (-not (Test-Path -LiteralPath $path)) { continue }
                $problems += Invoke-Read -path $path -verify $verify
            }
        }

        if ($problems.Count -gt 0) {
            Write-Host ''
            Write-Host 'PROBLEMS:'
            $problems | ForEach-Object { Write-Host "  $_" }
            exit 1
        }

        if ($verify) {
            Write-Host ''
            Write-Host 'verify: every row states its expression twice and the two agree.'
        }
    }
}
