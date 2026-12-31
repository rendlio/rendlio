#Requires -Version 7
<#
.SYNOPSIS
    Which Excel is a driver's own, and how it is ended. Every driver here dot-sources it.
.DESCRIPTION
    A driver may end one process: the one behind the window of its own Application object, by its number.

    Until 2026-12-31 the drivers wrote down which Excels ran before they began and ended every other one afterwards.
    Whoever works on this computer may open a workbook while a driver runs, and another driver may be at work beside
    it: neither stood in that list, and both were ended, with whatever was not saved.
.EXAMPLE
    . (Join-Path $PSScriptRoot 'own-excel.ps1')
    $excel = New-Object -ComObject Excel.Application
    Set-OwnExcel $excel
    try { } finally { $excel.Quit(); Stop-OwnExcel }
#>

$script:OwnExcels = [System.Collections.Generic.List[object]]::new()

function Set-OwnExcel {
    <#
    .SYNOPSIS
        Remembers the process behind this Application: its number, and when it began, because Windows gives numbers out again.
    #>
    param([Parameter(Mandatory)] [object] $Excel)

    if (-not ('OracleProbe.OwnExcelWindow' -as [type])) {
        Add-Type -Namespace OracleProbe -Name OwnExcelWindow -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
    }

    [uint32] $number = 0
    [void] [OracleProbe.OwnExcelWindow]::GetWindowThreadProcessId([IntPtr] $Excel.Hwnd, [ref] $number)
    $process = Get-Process -Id $number -ErrorAction Stop
    $script:OwnExcels.Add([pscustomobject]@{ Number = [int] $number; Began = $process.StartTime })
}

function Stop-OwnExcel {
    <#
    .SYNOPSIS
        Ends what is left of this driver's own Excel after Quit(), and waits until it is gone. No other process is looked at.
    .PARAMETER Patience
        How many milliseconds it has to go by itself first.
    #>
    param([int] $Patience = 0)

    foreach ($own in $script:OwnExcels) {
        $process = Get-Process -Id $own.Number -ErrorAction SilentlyContinue
        if ($null -eq $process -or $process.ProcessName -ne 'EXCEL' -or $process.StartTime -ne $own.Began) { continue }
        try {
            if (-not $process.WaitForExit($Patience)) {
                $process | Stop-Process -Force -ErrorAction SilentlyContinue
                [void] $process.WaitForExit(15000)
            }
        }
        catch { Write-Verbose "own Excel $($own.Number): $_" }
    }
    $script:OwnExcels.Clear()
}
