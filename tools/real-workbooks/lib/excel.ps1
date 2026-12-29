#Requires -Version 7
# One Excel of our own: unseen, silent, macros off, links left alone. Dot-sourced by the scripts beside it.

# PowerShell remembers how it called a COM member last time and gets it wrong when the next value has
# another type or an argument is left out. Whatever takes either goes through here, by name and position; an
# argument that is $null is left out.
if (-not ('RealWorkbooks.Com' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace RealWorkbooks
{
    public static class Com
    {
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        public static object Call(object on, string name, params object[] arguments) =>
            Invoke(on, name, BindingFlags.InvokeMethod, Array.ConvertAll(arguments, one => one ?? Type.Missing));

        public static void Set(object on, string name, object value) =>
            Invoke(on, name, BindingFlags.SetProperty, new[] { value });

        private static object Invoke(object on, string name, BindingFlags how, object[] arguments)
        {
            try
            {
                return on.GetType().InvokeMember(name, how, null, on, arguments, CultureInfo.GetCultureInfo("en-US"));
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw new InvalidOperationException(name + ": " + exception.InnerException.Message);
            }
        }
    }
}
'@
}

# Starts an Excel and a watch over it. The watch ends that one process, by its number, when a single
# workbook takes longer than it was given: a hanging Excel answers no call, so nobody else could.
function Start-Excel {
    $app = New-Object -ComObject Excel.Application
    $app.AutomationSecurity = 3
    $app.DisplayAlerts = $false
    $app.AskToUpdateLinks = $false
    $app.Visible = $false
    $app.EnableEvents = $false
    $app.ScreenUpdating = $false

    [uint32] $number = 0
    [void][RealWorkbooks.Com]::GetWindowThreadProcessId([IntPtr] $app.Hwnd, [ref] $number)
    $limit = [hashtable]::Synchronized(@{ End = [DateTime]::MaxValue; Ended = $false; Stop = $false })
    $watch = Start-ThreadJob -ArgumentList $limit, $number -ScriptBlock {
        param($limit, $number)
        while (-not $limit.Stop) {
            if ([DateTime]::UtcNow -gt $limit.End) {
                $limit.Ended = $true
                $limit.End = [DateTime]::MaxValue
                Get-Process -Id $number -ErrorAction SilentlyContinue |
                    Where-Object ProcessName -EQ 'EXCEL' | Stop-Process -Force
            }
            Start-Sleep -Milliseconds 500
        }
    }

    return @{ App = $app; Number = $number; Limit = $limit; Watch = $watch }
}

function Stop-Excel($excel) {
    $excel.Limit.End = [DateTime]::UtcNow.AddSeconds(30)
    try { $excel.App.Quit() } catch { Write-Verbose "Excel had already gone: $_" }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel.App)
    $excel.App = $null
    [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()

    # Excel leaves when the last reference to it does; what is still there after the time above is
    # ended by the watch.
    while (Get-Process -Id $excel.Number -ErrorAction SilentlyContinue | Where-Object ProcessName -EQ 'EXCEL') {
        Start-Sleep -Milliseconds 300
    }
    $excel.Limit.Stop = $true
    $excel.Watch | Wait-Job | Remove-Job
}

function Set-Limit($excel, [double] $minutes) {
    $excel.Limit.End = $minutes -gt 0 ? [DateTime]::UtcNow.AddMinutes($minutes) : [DateTime]::MaxValue
}

function Get-Sha256([string] $path) {
    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# The shipped regional profile that says what this Windows says, by its name; dates and currencies in
# Excel's PDF follow it, so our side has to be asked for the same.
function Get-Region {
    $here = Get-ItemProperty 'HKCU:\Control Panel\International'
    $folder = Join-Path $PSScriptRoot '..' '..' '..' 'spec' 'regional-profiles'
    foreach ($file in Get-ChildItem $folder -Filter *.json | Sort-Object Name) {
        $profile_ = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        if ($profile_.culture -eq $here.LocaleName -and $profile_.shortDate -eq $here.sShortDate -and
            $profile_.decimalSeparator -eq $here.sDecimal -and $profile_.groupSeparator -eq $here.sThousand) {
            return $profile_.name
        }
    }
    throw "No profile in spec/regional-profiles says what this Windows says ($($here.LocaleName), $($here.sShortDate))."
}
