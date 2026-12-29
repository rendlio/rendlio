#Requires -Version 7
<#
.SYNOPSIS
    One sitting with Excel over the whole list of number formats (FS-02).

.DESCRIPTION
    Which codes does Excel load, and what does it print for each of them. The list is
    fs02_number_formats.py's; this script only opens its workbooks and writes down Range.Text.

        python -I tools/oracle-probe/fs02_number_formats.py write C:\probe\nf
        pwsh -File tools/oracle-probe/fs02-number-formats.ps1 -Verb load -Dir C:\probe\nf
        python -I tools/oracle-probe/fs02_number_formats.py chunks C:\probe\nf
        pwsh -File tools/oracle-probe/fs02-number-formats.ps1 -Verb read -Dir C:\probe\nf
        python -I tools/oracle-probe/fs02_number_formats.py store C:\probe\nf

    The machine must stand at its en-US regional settings: the built-in dates and the two system
    formats print the machine's own patterns. Both verbs take up where the last run stopped, and stop
    by themselves after -Minutes; run them again until they say "left: 0". It uses an instance of its
    own, invisible, and ends that one only.

.PARAMETER Verb
    load   opens each one-code workbook under <Dir>\load and writes down whether Excel takes it
    read   reads column A of each workbook under <Dir>\read, as it is displayed
    print  the same workbooks as PDF, to see that the page says what the cell says
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('load', 'read', 'print')][string] $Verb,
    [Parameter(Mandatory)][string] $Dir,
    [string] $Filter = '*.xlsx',
    [double] $Minutes = 12
)
$ErrorActionPreference = 'Stop'
$end = (Get-Date).AddMinutes($Minutes)
$folder = Join-Path (Resolve-Path -LiteralPath $Dir) ($Verb -eq 'load' ? 'load' : 'read')
$answer = @{ load = '.load'; read = '.read.json'; print = '.pdf' }[$Verb]

Add-Type -Namespace Probe -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
'@
$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Probe.Window]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
try {
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    $excel.AutomationSecurity = 3      # msoAutomationSecurityForceDisable
    $excel.AskToUpdateLinks = $false
    $excel.ScreenUpdating = $false
    $excel.EnableEvents = $false
    $books = $excel.Workbooks
    "Excel $((Get-Item (Join-Path $excel.Path 'EXCEL.EXE')).VersionInfo.ProductVersion), process $own"

    $left = 0
    foreach ($file in Get-ChildItem -LiteralPath $folder -Filter $Filter | Sort-Object Name) {
        $target = Join-Path $file.DirectoryName ($file.BaseName + $answer)
        if (Test-Path -LiteralPath $target) { continue }
        if ((Get-Date) -gt $end) { $left++; continue }
        try {
            # All fifteen arguments, so that xlNormalLoad reaches CorruptLoad: a file Excel would offer
            # to repair is refused instead.
            $missing = [Type]::Missing
            $book = $books.GetType().InvokeMember('Open', [Reflection.BindingFlags]::InvokeMethod, $null, $books,
                @($file.FullName, 0, $true, $missing, $missing, $missing, $true, $missing, $missing, $missing, $false,
                    $missing, $false, $missing, 0))
        }
        catch {
            if ($Verb -ne 'load') { throw "Excel refuses $($file.Name)" }
            [IO.File]::WriteAllText($target, 'refused')
            continue
        }

        switch ($Verb) {
            'load' { [IO.File]::WriteAllText($target, 'loads') }
            'print' { $book.ExportAsFixedFormat(0, $target) }
            'read' {
                $sheet = $book.Worksheets.Item(1)
                $texts = [Collections.Generic.List[string]]::new()
                for ($row = 1; $row -le $sheet.UsedRange.Rows.Count; $row++) {
                    $texts.Add([string]$sheet.Cells.Item($row, 1).Text)
                }

                [IO.File]::WriteAllText($target, (ConvertTo-Json -InputObject $texts -Compress))
            }
        }

        $book.Close($false)
    }

    "left: $left"
}
finally {
    try { $excel.Quit() } catch { Write-Verbose "quit: $_" }
    $sheet = $null; $book = $null; $books = $null; $excel = $null
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Start-Sleep -Milliseconds 500
    Stop-Process -Id $own -Force -ErrorAction SilentlyContinue
}
