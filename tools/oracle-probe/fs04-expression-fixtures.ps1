#Requires -Version 7
<#
.SYNOPSIS
    Authors the two FS-04 §5.11 expression fixtures IN DESKTOP EXCEL, so their helper blocks carry
    Excel's own computed values rather than a value this repository derived.

.DESCRIPTION
    FS-04 §5.11 evaluates a CF `expression` rule through the external engine of FS-11, and the
    highlight set a rule produces is the thing a fixture has to state an expectation for. Excel's
    RENDERING of those highlights is not available in this tree — the FS-13 §2.1 rig was
    commissioned under RE-1143 and its qualification is still open (WI `49219f68…`), so no
    `Range.DisplayFormat.Interior` reading exists for either workbook and none is invented here.

    What IS available is Excel's own evaluation of the CONDITION. Each workbook therefore carries a
    HELPER BLOCK beside its data holding the same formula texts as its CF rules, entered as ordinary
    cell formulas, so the saved package carries Excel's computed TRUE/FALSE per (rule, cell) pair in
    the `<v>` of each helper cell. The expected highlight set is read off those cached values —
    Excel computed them, Rendlio only reads them (FS-11 §2.1).

    Every helper formula states `refdate` (a name fixed to `DATE(2026,9,11)`) where the CF rule
    states `today` (`TODAY()`), so the saved values are pinned to 2026-09-11 whatever date Excel
    was running on, and a run agrees with them at `--reference-date 2026-09-11`.

      author  — authors both workbooks and saves them straight into `spec/fixtures/CF/…`. Needs
                Excel. The saved bytes ARE the fixture: they are Excel's, deflate, `docProps/` and
                theme part included, and nothing in this repository re-packs them.
      read    — re-derives both READMEs' expectation tables from the COMMITTED bytes: every CF
                rule's `sqref`, `@priority` and `<formula>`, and the helper block's cached values
                as a per-cell TRUE/FALSE grid. Needs no Excel, so the tables are checkable on any
                box.
      verify  — `read` plus the cross-check that makes `author` honest: every helper formula is the
                rule formula it stands for, re-anchored by FS-04 §5.1's Δ to the cell it sits
                against.

.NOTES
    **`author` is not idempotent and is not meant to be re-run casually.** An Excel save embeds the
    build, the save timestamp and the authoring identity, so re-authoring changes the bytes and
    therefore the `spec/excel-verdicts.json` hash — which is `XLV032` until a human re-probes and
    confirms the verdict still holds. Re-author only to change what the fixture IS.

    Deviates from FS-13 §2 the same way every other driver here does: no oracle VM exists yet, so
    this runs on the dev workstation and records the Excel build instead of pinning a channel.
    Every §2.2 setting IS applied, verbatim, below.

    Not a member of `rendlio.sln`: it is a COM driver, and the bytes in the tree were produced by
    this script rather than by a C# port of it.

.EXAMPLE
    pwsh -File tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb verify
#>
[CmdletBinding()]
param(
    [ValidateSet('author', 'read', 'verify')]
    [string] $Verb = 'verify'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$GanttDir = Join-Path $RepoRoot 'spec/fixtures/CF/expression-gantt'
$NamesDir = Join-Path $RepoRoot 'spec/fixtures/CF/defined-name-today'

# --- FS-13 §2.2 pinned settings, and the SaveAs format constant.
$MsoAutomationSecurityForceDisable = 3
$XlOpenXMLWorkbook = 51

# Excel enumerations this driver states by value, because a late-bound COM call has no type library
# to name them from.
$XlCellValue = 1
$XlExpression = 2
$XlGreater = 5

# The reference date both fixtures are pinned to, and the day the Gantt's first column is.
# 2026-09-11 is a FRIDAY and lands in column N — inside the grid rather than at an edge, so the
# today line has a weekend on each side of it and the three rules genuinely overlap.
$ReferenceDate = [datetime]'2026-09-11'
$FirstDay = [datetime]'2026-09-01'
$DayCount = 20

# The Gantt's twelve tasks. Chosen so every column class the three rules can produce is populated:
# bars that start on a weekend, bars that span the today line, bars that end before it and bars
# that start after it.
$GanttTasks = @(
    [pscustomobject]@{ Task = 'Scope';      Start = '2026-09-01'; Days = 3 }
    [pscustomobject]@{ Task = 'Draft spec'; Start = '2026-09-02'; Days = 5 }
    [pscustomobject]@{ Task = 'Review';     Start = '2026-09-04'; Days = 2 }
    [pscustomobject]@{ Task = 'Fixtures';   Start = '2026-09-05'; Days = 4 }
    [pscustomobject]@{ Task = 'Parser';     Start = '2026-09-07'; Days = 6 }
    [pscustomobject]@{ Task = 'Evaluator';  Start = '2026-09-09'; Days = 5 }
    [pscustomobject]@{ Task = 'Layout';     Start = '2026-09-11'; Days = 3 }
    [pscustomobject]@{ Task = 'Emitter';    Start = '2026-09-12'; Days = 4 }
    [pscustomobject]@{ Task = 'Report';     Start = '2026-09-14'; Days = 3 }
    [pscustomobject]@{ Task = 'CLI';        Start = '2026-09-15'; Days = 5 }
    [pscustomobject]@{ Task = 'Docs';       Start = '2026-09-17'; Days = 2 }
    [pscustomobject]@{ Task = 'Release';    Start = '2026-09-19'; Days = 2 }
)

# PIDs of every EXCEL.EXE that was already running when New-Excel last ran. Anything outside this
# set is this driver's own and may be force-killed; anything inside it is the operator's and must
# not be touched.
$script:PreexistingExcel = @()

function New-Excel {
    $script:PreexistingExcel = @(
        Get-Process EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)

    if ($script:PreexistingExcel.Count -gt 0) {
        Write-Warning ("EXCEL.EXE was already running (pid $($script:PreexistingExcel -join ', ')). " +
            'Those processes will NOT be killed, but close them and re-run if the bytes matter — ' +
            'the FS-13 §2.2 settings are pinned per Application instance.')
    }

    $excel = New-Object -ComObject Excel.Application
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
    # Quit() has to go. Scoped to the processes this driver created: killing every EXCEL.EXE would
    # take the operator's unsaved workbooks with it, force-closed with no prompt and no recovery
    # dialog.
    Get-Process EXCEL -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $script:PreexistingExcel } |
        Stop-Process -Force -ErrorAction SilentlyContinue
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

# Reads a part out of a package Excel may still hold open (SaveAs keeps the lock).
function Read-Part([string] $path, [string] $part) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $buffer = New-Object IO.MemoryStream
    $stream.CopyTo($buffer); $stream.Dispose(); $buffer.Position = 0
    $zip = New-Object IO.Compression.ZipArchive($buffer, [IO.Compression.ZipArchiveMode]::Read)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq $part }
        if (-not $entry) { throw "part '$part' is not in '$path'" }
        $reader = New-Object IO.StreamReader($entry.Open())
        $text = $reader.ReadToEnd()
        $reader.Dispose()
        return $text
    }
    finally { $zip.Dispose(); $buffer.Dispose() }
}

function Get-PartNames([string] $path) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $buffer = New-Object IO.MemoryStream
    $stream.CopyTo($buffer); $stream.Dispose(); $buffer.Position = 0
    $zip = New-Object IO.Compression.ZipArchive($buffer, [IO.Compression.ZipArchiveMode]::Read)
    try { return @($zip.Entries | ForEach-Object { $_.FullName }) }
    finally { $zip.Dispose(); $buffer.Dispose() }
}

# ---------------------------------------------------------------------------------------------
# author
# ---------------------------------------------------------------------------------------------

# Adds one conditional-formatting rule, anchored at the top-left cell of $address.
#
# The anchoring is why the sheet is activated and the range SELECTED first. `FormatConditions.Add`
# reads a relative reference in its formula against the ACTIVE CELL, not against the range the
# collection hangs off, so adding a rule without selecting leaves the formula shifted by whatever
# cell happened to be current — silently, and only visible in the saved `<formula>`. `verify` reads
# every one of them back out of the committed bytes for exactly this reason.
function Add-Rule {
    param(
        [object] $Sheet,
        [string] $Address,
        [int] $Type,
        [object] $Operator,
        [string] $Formula,
        [int] $Color,
        [bool] $StopIfTrue = $false
    )

    $Sheet.Activate()
    $range = $Sheet.Range($Address)
    $range.Select() | Out-Null

    $condition = $range.FormatConditions.Add($Type, $Operator, $Formula)
    $condition.Interior.Color = $Color
    $condition.StopIfTrue = $StopIfTrue
    return $condition
}

function New-GanttWorkbook([object] $excel, [string] $path) {
    $workbook = $excel.Workbooks.Add()
    try {
        $sheet = $workbook.Worksheets.Item(1)
        $sheet.Name = 'Gantt'

        $sheet.Range('A1').Value2 = 'Task'
        $sheet.Range('B1').Value2 = 'Start'
        $sheet.Range('C1').Value2 = 'Days'

        # Every Value2 assignment below states its type. A property read off a [pscustomobject]
        # reaches the COM setter wrapped in a PSObject, and Excel's late-bound `Value2` rejects the
        # wrapper with "Unable to cast object of type 'System.Int32' to type 'System.String'" —
        # which names neither the property nor the cell, and which an explicit cast removes.

        # D1:W1 — the day serials, as VALUES. A formula here would make the header a function of
        # the run's own clock, which is the thing the helper block exists to keep out.
        for ($day = 0; $day -lt $DayCount; $day++) {
            $column = Get-ColumnName (4 + $day)
            $sheet.Range("$column`1").Value2 = [int]$FirstDay.AddDays($day).ToOADate()
        }

        for ($index = 0; $index -lt $GanttTasks.Count; $index++) {
            $row = 2 + $index
            $task = $GanttTasks[$index]
            $sheet.Range("A$row").Value2 = [string]$task.Task
            $sheet.Range("B$row").Value2 = [int]([datetime]$task.Start).ToOADate()
            $sheet.Range("C$row").Value2 = [int]$task.Days
        }

        # The two-area block of FS-04 OPEN-42, and the values that tell the row's two candidate
        # anchors apart. Row 15 alternates 1,0,1,0…; row 17 alternates 0,1,0,1… — so over the
        # SECOND area the painted set under "the first area's top-left" and the painted set under
        # "the top-left of the area the cell is in" are disjoint.
        $sheet.Range('A15').Value2 = 'Open-42 area 1'
        $sheet.Range('A17').Value2 = 'Open-42 area 2'
        for ($day = 0; $day -lt $DayCount; $day++) {
            $column = Get-ColumnName (4 + $day)
            $sheet.Range("$column`15").Value2 = [int]($(if ($day % 2 -eq 0) { 1 } else { 0 }))
            $sheet.Range("$column`17").Value2 = [int]($(if ($day % 2 -eq 0) { 0 } else { 1 }))
        }

        # The names the rules reference. Added BEFORE the rules: `FormatConditions.Add` rejects a
        # formula naming something the workbook has not defined yet.
        $workbook.Names.Add('today', '=TODAY()') | Out-Null
        $workbook.Names.Add('refdate', "=DATE($($ReferenceDate.Year),$($ReferenceDate.Month),$($ReferenceDate.Day))") | Out-Null

        # FS-04 §5.11's three rules over D2:W13, in the priority order the README states.
        # `stopIfTrue` on the today line only: it is the rule that must win the cell outright.
        Add-Rule -Sheet $sheet -Address 'D2:W13' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=D$1=today' -Color 255 -StopIfTrue $true | Out-Null
        Add-Rule -Sheet $sheet -Address 'D2:W13' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=WEEKDAY(D$1,2)>5' -Color 12632256 | Out-Null
        Add-Rule -Sheet $sheet -Address 'D2:W13' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=AND(D$1>=$B2,D$1<$B2+$C2)' -Color 16711680 | Out-Null

        # The OPEN-42 rule: ONE rule, TWO areas, a fully relative formula.
        Add-Rule -Sheet $sheet -Address 'D15:W15,D17:W17' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=D15=1' -Color 65280 | Out-Null

        # --- The helper block. Same formula texts as the rules above, `refdate` for `today`,
        # entered at the cell each rule's Δ would re-anchor to. Excel fills them by the same
        # relative-reference rule FS-04 §5.1 states, which is what makes a fill the right way to
        # write them: one formula per block, and the shift is Excel's own.
        $sheet.Range('Z1').Value2 = 'helper: today line'
        $sheet.Range('AU1').Value2 = 'helper: weekend'
        $sheet.Range('BP1').Value2 = 'helper: bar'
        $sheet.Range('Z14').Value2 = 'helper: open-42 (documented fallback)'

        $sheet.Range('Z2').Formula = '=D$1=refdate'
        $sheet.Range('Z2').AutoFill($sheet.Range('Z2:AS2'), 0) | Out-Null
        $sheet.Range('Z2:AS2').AutoFill($sheet.Range('Z2:AS13'), 0) | Out-Null

        $sheet.Range('AU2').Formula = '=WEEKDAY(D$1,2)>5'
        $sheet.Range('AU2').AutoFill($sheet.Range('AU2:BN2'), 0) | Out-Null
        $sheet.Range('AU2:BN2').AutoFill($sheet.Range('AU2:BN13'), 0) | Out-Null

        $sheet.Range('BP2').Formula = '=AND(D$1>=$B2,D$1<$B2+$C2)'
        $sheet.Range('BP2').AutoFill($sheet.Range('BP2:CI2'), 0) | Out-Null
        $sheet.Range('BP2:CI2').AutoFill($sheet.Range('BP2:CI13'), 0) | Out-Null

        # OPEN-42's helper states the DOCUMENTED FALLBACK and only that: one fill from Z15, so the
        # Δ every cell of both areas takes is measured from the FIRST area's top-left. The other
        # reading is not written down anywhere in the package — the rig export is what would settle
        # which one Excel paints.
        $sheet.Range('Z15').Formula = '=D15=1'
        $sheet.Range('Z15').AutoFill($sheet.Range('Z15:AS15'), 0) | Out-Null
        $sheet.Range('Z15:AS15').AutoFill($sheet.Range('Z15:AS17'), 0) | Out-Null

        $workbook.Application.CalculateFullRebuild()

        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        $workbook.SaveAs($path, $XlOpenXMLWorkbook)
    }
    finally {
        try { $workbook.Close($false) } catch { Write-Verbose "close: $_" }
    }
}

function New-NamesWorkbook([object] $excel, [string] $path) {
    $workbook = $excel.Workbooks.Add()
    try {
        $first = $workbook.Worksheets.Item(1)
        $first.Name = 'Sheet1'
        $second = $workbook.Worksheets.Add([Type]::Missing, $first)
        $second.Name = 'Sheet2'

        # B1 is what `limit` doubles, and A1 is what `bad`'s INDIRECT resolves to. Both are plain
        # values, so the only thing either name adds is the indirection itself.
        $first.Range('A1').Value2 = 7
        $first.Range('B1').Value2 = 50

        $reference = [int]$ReferenceDate.ToOADate()
        $values = @($reference, 120, 80, ($reference + 1), 7)
        for ($index = 0; $index -lt $values.Count; $index++) {
            $first.Range("A$(2 + $index)").Value2 = [int]$values[$index]
            $second.Range("A$(2 + $index)").Value2 = [int]$values[$index]
        }

        $workbook.Names.Add('today', '=TODAY()') | Out-Null
        $workbook.Names.Add('refdate', "=DATE($($ReferenceDate.Year),$($ReferenceDate.Month),$($ReferenceDate.Day))") | Out-Null
        $workbook.Names.Add('rate', '=0.19') | Out-Null
        $workbook.Names.Add('limit', '=Sheet1!$B$1*2') | Out-Null
        $workbook.Names.Add('bad', '=INDIRECT("A1")') | Out-Null

        # The sheet-scoped name that shadows the workbook-scoped `today` for a reference made from
        # Sheet2 (FS-11 §3.2 step 3; its unmeasured edges are that module's OPEN-5).
        $second.Names.Add('today', '=TODAY()+1') | Out-Null

        Add-Rule -Sheet $first -Address 'A2:A6' -Type $XlCellValue -Operator $XlGreater `
            -Formula '=limit' -Color 255 | Out-Null
        Add-Rule -Sheet $first -Address 'A2:A6' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=A2=today' -Color 65280 | Out-Null
        Add-Rule -Sheet $first -Address 'A2:A6' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=A2>bad' -Color 16711680 | Out-Null
        Add-Rule -Sheet $second -Address 'A2:A6' -Type $XlExpression -Operator ([Type]::Missing) `
            -Formula '=A2=today' -Color 65280 | Out-Null

        $first.Range('C1').Value2 = 'helper: cellIs > limit'
        $first.Range('D1').Value2 = 'helper: = today'
        $first.Range('E1').Value2 = 'helper: > bad (Excel only)'
        $second.Range('C1').Value2 = 'helper: = today (sheet-scoped)'

        $first.Range('C2').Formula = '=A2>limit'
        $first.Range('C2').AutoFill($first.Range('C2:C6'), 0) | Out-Null
        $first.Range('D2').Formula = '=A2=refdate'
        $first.Range('D2').AutoFill($first.Range('D2:D6'), 0) | Out-Null

        # The one helper that is NOT an expectation: `bad` is `INDIRECT("A1")`, which Excel
        # evaluates happily and FS-11's formatting profile does not admit at all. Committed so the
        # difference is visible in the bytes rather than argued about in prose.
        $first.Range('E2').Formula = '=A2>bad'
        $first.Range('E2').AutoFill($first.Range('E2:E6'), 0) | Out-Null

        # Sheet2's helper takes `refdate+1`, because the name `today` resolves on Sheet2 to the
        # sheet-scoped `TODAY()+1`.
        $second.Range('C2').Formula = '=A2=refdate+1'
        $second.Range('C2').AutoFill($second.Range('C2:C6'), 0) | Out-Null

        $workbook.Application.CalculateFullRebuild()

        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        $workbook.SaveAs($path, $XlOpenXMLWorkbook)
    }
    finally {
        try { $workbook.Close($false) } catch { Write-Verbose "close: $_" }
    }
}

function Invoke-Author {
    $excel = $null
    try {
        $excel = New-Excel
        Write-Host "Excel build: $($excel.Build) / version $($excel.Version)"

        New-GanttWorkbook $excel (Join-Path $GanttDir 'input.xlsx')
        New-NamesWorkbook $excel (Join-Path $NamesDir 'input.xlsx')
    }
    finally { Stop-Excel $excel }

    Write-Host ''
    Write-Host 'Authored. Re-probe the ledger rows before committing:'
    Write-Host '  dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/CF/expression-gantt/input.xlsx'
    Write-Host '  dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/CF/defined-name-today/input.xlsx'
}

# ---------------------------------------------------------------------------------------------
# read / verify
# ---------------------------------------------------------------------------------------------

# Every `cfRule` of one worksheet part, in document order, with the block `sqref` it sits under.
function Get-Rules([string] $path, [string] $part) {
    $xml = [xml](Read-Part $path $part)
    $rules = @()
    foreach ($block in $xml.worksheet.conditionalFormatting) {
        foreach ($rule in @($block.cfRule)) {
            $rules += [pscustomobject]@{
                Sqref    = $block.sqref
                Type     = $rule.type
                Priority = [int]$rule.priority
                Operator = $rule.operator
                Stop     = $rule.stopIfTrue -eq '1'
                Formula  = @($rule.formula) -join ' | '
            }
        }
    }
    return $rules | Sort-Object Priority
}

# Every formula cell of one worksheet part, as address → (formula, cached value).
#
# **Shared formulas are expanded here.** An AutoFill'd block is saved as ONE `<f t="shared" ref=...
# si="n">` carrying the text and a member cell per remaining address carrying `<f t="shared" si="n"/>`
# and nothing else (ECMA-376 18.3.1.40). A reader that took each cell's `<f>` text at face value
# would see one formula and 239 empty ones — so each member's text is re-derived from its group's
# master by the same Δ the fill applied, which is FS-04 §5.1's shift and `Move-Formula` below.
function Get-FormulaCells([string] $path, [string] $part) {
    $xml = [xml](Read-Part $path $part)
    $cells = [ordered]@{}
    $masters = @{}

    foreach ($row in @($xml.worksheet.sheetData.row)) {
        foreach ($cell in @($row.c)) {
            $formula = $cell.SelectSingleNode('*[local-name()="f"]')
            if ($null -eq $formula) { continue }

            $text = $formula.InnerText
            $shared = $formula.GetAttribute('si')

            if ('' -ne $shared) {
                if ('' -ne $text) { $masters[$shared] = [pscustomobject]@{ At = $cell.r; Text = $text } }
                elseif ($masters.ContainsKey($shared)) {
                    $master = $masters[$shared]
                    $from = Split-Address $master.At
                    $to = Split-Address $cell.r
                    $text = Move-Formula $master.Text ($to.Row - $from.Row) ($to.Column - $from.Column)
                }
            }

            $value = $cell.SelectSingleNode('*[local-name()="v"]')
            $cells[$cell.r] = [pscustomobject]@{
                Formula = $text
                Value   = if ($null -eq $value) { '' } else { $value.InnerText }
                Type    = $cell.GetAttribute('t')
            }
        }
    }

    return $cells
}

function Get-DefinedNames([string] $path) {
    $xml = [xml](Read-Part $path 'xl/workbook.xml')
    $names = @()
    foreach ($name in @($xml.workbook.definedNames.definedName)) {
        $names += [pscustomobject]@{
            Name       = $name.name
            LocalSheet = $name.localSheetId
            Text       = $name.InnerText
        }
    }
    return $names
}

function Write-Fixture([string] $directory, [string[]] $parts) {
    $path = Join-Path $directory 'input.xlsx'
    $relative = [IO.Path]::GetRelativePath($RepoRoot, $path).Replace('\', '/')

    Write-Host ''
    Write-Host "=== $relative" -ForegroundColor Cyan
    Write-Host "sha256 : $((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant())"
    Write-Host "bytes  : $((Get-Item -LiteralPath $path).Length)"

    $app = if ((Get-PartNames $path) -contains 'docProps/app.xml') {
        ([xml](Read-Part $path 'docProps/app.xml')).Properties.Application
    }
    else { '(none)' }
    Write-Host "author : $app"

    Write-Host ''
    Write-Host '-- defined names'
    Get-DefinedNames $path | Format-Table -AutoSize | Out-String | Write-Host

    foreach ($part in $parts) {
        Write-Host "-- rules in $part"
        Get-Rules $path $part | Format-Table -AutoSize | Out-String | Write-Host
    }

    return $path
}

# FS-04 §5.1's Δ, applied to one A1 token: the shift a relative part takes when the formula moves
# from $fromRow/$fromColumn to $toRow/$toColumn. Absolute parts (`$`) do not move.
function Move-Reference([string] $token, [int] $rowDelta, [int] $columnDelta) {
    $match = [regex]::Match($token, '^(\$?)([A-Z]{1,3})(\$?)([0-9]{1,7})$')
    if (-not $match.Success) { return $token }

    $columnAbsolute = $match.Groups[1].Value -eq '$'
    $rowAbsolute = $match.Groups[3].Value -eq '$'

    $column = 0
    foreach ($letter in $match.Groups[2].Value.ToCharArray()) { $column = $column * 26 + ([int]$letter - 64) }
    $row = [int]$match.Groups[4].Value

    if (-not $columnAbsolute) { $column += $columnDelta }
    if (-not $rowAbsolute) { $row += $rowDelta }

    return "$($match.Groups[1].Value)$(Get-ColumnName $column)$($match.Groups[3].Value)$row"
}

function Move-Formula([string] $formula, [int] $rowDelta, [int] $columnDelta) {
    return [regex]::Replace(
        $formula,
        '(\$?[A-Z]{1,3}\$?[0-9]{1,7})',
        { param($m) Move-Reference $m.Groups[1].Value $rowDelta $columnDelta })
}

function Split-Address([string] $address) {
    $match = [regex]::Match($address, '^([A-Z]{1,3})([0-9]{1,7})$')
    $column = 0
    foreach ($letter in $match.Groups[1].Value.ToCharArray()) { $column = $column * 26 + ([int]$letter - 64) }
    return [pscustomobject]@{ Column = $column; Row = [int]$match.Groups[2].Value }
}

# The cross-check `author` cannot do for itself: each helper cell holds the RULE's formula, with
# `refdate` where the rule says `today`, re-anchored by the Δ from the rule's origin to the cell
# the rule covers at that helper's position. A helper that drifted off its rule would make the
# fixture's whole expectation a statement about nothing, and it would look exactly like a fixture
# that worked.
function Test-Helpers {
    param(
        [string] $Path,
        [string] $Part,
        [string] $RuleFormula,
        [string] $Origin,
        [string] $HelperOrigin,
        [int] $Rows,
        [int] $Columns,
        [string] $Label
    )

    $cells = Get-FormulaCells $Path $Part
    $origin = Split-Address $Origin
    $helper = Split-Address $HelperOrigin
    $failures = 0

    for ($row = 0; $row -lt $Rows; $row++) {
        for ($column = 0; $column -lt $Columns; $column++) {
            $address = "$(Get-ColumnName ($helper.Column + $column))$($helper.Row + $row)"
            $expected = (Move-Formula $RuleFormula $row $column).Replace('today', 'refdate')

            if (-not $cells.Contains($address)) {
                Write-Host "  MISSING $address (expected $expected)" -ForegroundColor Red
                $failures++
                continue
            }

            $actual = '=' + $cells[$address].Formula
            if ($actual -ne $expected) {
                Write-Host "  $address : got $actual, expected $expected" -ForegroundColor Red
                $failures++
            }
        }
    }

    $verdict = if ($failures -eq 0) { 'OK' } else { "$failures MISMATCH" }
    $colour = if ($failures -eq 0) { 'Green' } else { 'Red' }
    Write-Host ("  {0,-38} {1,3} x {2,-3} cells   {3}" -f $Label, $Rows, $Columns, $verdict) -ForegroundColor $colour
    return $failures
}

# The helper block as a TRUE/FALSE grid, which is the table a README states its expectation as.
function Write-HelperGrid {
    param(
        [string] $Path,
        [string] $Part,
        [string] $HelperOrigin,
        [int] $Rows,
        [int] $Columns,
        [string[]] $ColumnLabels,
        [string[]] $RowLabels,
        [string] $Label
    )

    $cells = Get-FormulaCells $Path $Part
    $helper = Split-Address $HelperOrigin

    Write-Host ''
    Write-Host "-- $Label (cached values as Excel saved them)"
    Write-Host ('        ' + (($ColumnLabels | ForEach-Object { '{0,-4}' -f $_ }) -join ''))

    for ($row = 0; $row -lt $Rows; $row++) {
        $line = '{0,-8}' -f $RowLabels[$row]
        for ($column = 0; $column -lt $Columns; $column++) {
            $address = "$(Get-ColumnName ($helper.Column + $column))$($helper.Row + $row)"
            $value = if ($cells.Contains($address)) { $cells[$address].Value } else { '?' }
            $line += '{0,-4}' -f $(if ($value -eq '1') { 'X' } elseif ($value -eq '0') { '.' } else { $value })
        }
        Write-Host $line
    }
}

function Invoke-Read([bool] $verify) {
    $gantt = Write-Fixture $GanttDir @('xl/worksheets/sheet1.xml')

    $dayLabels = @(0..($DayCount - 1) | ForEach-Object { Get-ColumnName (4 + $_) })
    $taskLabels = @(2..13 | ForEach-Object { "r$_" })

    Write-HelperGrid -Path $gantt -Part 'xl/worksheets/sheet1.xml' -HelperOrigin 'Z2' `
        -Rows 12 -Columns $DayCount -ColumnLabels $dayLabels -RowLabels $taskLabels `
        -Label 'today line  =D$1=refdate'
    Write-HelperGrid -Path $gantt -Part 'xl/worksheets/sheet1.xml' -HelperOrigin 'AU2' `
        -Rows 12 -Columns $DayCount -ColumnLabels $dayLabels -RowLabels $taskLabels `
        -Label 'weekend     =WEEKDAY(D$1,2)>5'
    Write-HelperGrid -Path $gantt -Part 'xl/worksheets/sheet1.xml' -HelperOrigin 'BP2' `
        -Rows 12 -Columns $DayCount -ColumnLabels $dayLabels -RowLabels $taskLabels `
        -Label 'bar         =AND(D$1>=$B2,D$1<$B2+$C2)'
    Write-HelperGrid -Path $gantt -Part 'xl/worksheets/sheet1.xml' -HelperOrigin 'Z15' `
        -Rows 3 -Columns $DayCount -ColumnLabels $dayLabels -RowLabels @('r15', 'r16', 'r17') `
        -Label 'open-42     =D15=1 (documented fallback)'

    $names = Write-Fixture $NamesDir @('xl/worksheets/sheet1.xml', 'xl/worksheets/sheet2.xml')

    foreach ($block in @(
            @{ Part = 'xl/worksheets/sheet1.xml'; Origin = 'C2'; Label = 'Sheet1  =A2>limit' },
            @{ Part = 'xl/worksheets/sheet1.xml'; Origin = 'D2'; Label = 'Sheet1  =A2=refdate' },
            @{ Part = 'xl/worksheets/sheet1.xml'; Origin = 'E2'; Label = 'Sheet1  =A2>bad  (Excel only)' },
            @{ Part = 'xl/worksheets/sheet2.xml'; Origin = 'C2'; Label = 'Sheet2  =A2=refdate+1' })) {
        Write-HelperGrid -Path $names -Part $block.Part -HelperOrigin $block.Origin `
            -Rows 5 -Columns 1 -ColumnLabels @('A') -RowLabels @('r2', 'r3', 'r4', 'r5', 'r6') `
            -Label $block.Label
    }

    if (-not $verify) { return }

    Write-Host ''
    Write-Host '=== helper/rule cross-check (FS-04 §5.1 Δ over the committed bytes)' -ForegroundColor Cyan
    $failures = 0
    $failures += Test-Helpers -Path $gantt -Part 'xl/worksheets/sheet1.xml' `
        -RuleFormula '=D$1=today' -Origin 'D2' -HelperOrigin 'Z2' -Rows 12 -Columns $DayCount `
        -Label 'today line'
    $failures += Test-Helpers -Path $gantt -Part 'xl/worksheets/sheet1.xml' `
        -RuleFormula '=WEEKDAY(D$1,2)>5' -Origin 'D2' -HelperOrigin 'AU2' -Rows 12 -Columns $DayCount `
        -Label 'weekend'
    $failures += Test-Helpers -Path $gantt -Part 'xl/worksheets/sheet1.xml' `
        -RuleFormula '=AND(D$1>=$B2,D$1<$B2+$C2)' -Origin 'D2' -HelperOrigin 'BP2' -Rows 12 -Columns $DayCount `
        -Label 'bar'
    $failures += Test-Helpers -Path $gantt -Part 'xl/worksheets/sheet1.xml' `
        -RuleFormula '=D15=1' -Origin 'D15' -HelperOrigin 'Z15' -Rows 3 -Columns $DayCount `
        -Label 'open-42 (documented fallback)'
    $failures += Test-Helpers -Path $names -Part 'xl/worksheets/sheet1.xml' `
        -RuleFormula '=A2=today' -Origin 'A2' -HelperOrigin 'D2' -Rows 5 -Columns 1 `
        -Label 'Sheet1 = today'
    $failures += Test-Helpers -Path $names -Part 'xl/worksheets/sheet2.xml' `
        -RuleFormula '=A2=today+1' -Origin 'A2' -HelperOrigin 'C2' -Rows 5 -Columns 1 `
        -Label 'Sheet2 = today (sheet-scoped)'

    Write-Host ''
    if ($failures -gt 0) {
        throw "$failures helper cell(s) do not restate their rule's formula. The fixtures' expectations are not what their READMEs say."
    }
    Write-Host 'Every helper cell restates its rule, re-anchored by FS-04 §5.1 Δ.' -ForegroundColor Green
}

switch ($Verb) {
    'author' { Invoke-Author; Invoke-Read $true }
    'read' { Invoke-Read $false }
    'verify' { Invoke-Read $true }
}
