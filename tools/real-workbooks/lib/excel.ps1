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
                throw new InvalidOperationException(name + ": " + exception.InnerException.Message, exception.InnerException);
            }
        }

        // What a call says when the Excel behind it has ended. The list is the one of the harness's own export
        // (tests/Rendlio.Harness.OracleRunner/RigLoss.cs): none of these is an answer about a workbook.
        private static readonly uint[] Gone =
        {
            0x800401FD, 0x80010006, 0x80010007, 0x80010012, 0x80010108, 0x80080005, 0x800706BA, 0x800706BE, 0x800706BF,
        };

        // Excel turns a call down while it is busy with itself. Whoever has no filter gets RPC_E_CALL_REJECTED for
        // it; with this one the call is made again a moment later, for a minute at most.
        [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMessageFilter
        {
            [PreserveSig] int HandleInComingCall(int type, IntPtr task, int ticks, IntPtr info);

            [PreserveSig] int RetryRejectedCall(IntPtr task, int ticks, int type);

            [PreserveSig] int MessagePending(IntPtr task, int ticks, int type);
        }

        private sealed class Patience : IMessageFilter
        {
            public int HandleInComingCall(int type, IntPtr task, int ticks, IntPtr info) => 0;

            public int RetryRejectedCall(IntPtr task, int ticks, int type) => ticks < 60000 ? 150 : -1;

            public int MessagePending(IntPtr task, int ticks, int type) => 2;
        }

        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IMessageFilter filter, out IMessageFilter before);

        public static void BePatient() => CoRegisterMessageFilter(new Patience(), out _);

        public static bool IsGone(Exception exception)
        {
            for (; exception != null; exception = exception.InnerException)
            {
                if (Array.IndexOf(Gone, unchecked((uint)exception.HResult)) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
'@
}

# Starts an Excel and a watch over it. The watch ends that one process, by its number, when a single
# workbook takes longer than it was given: a hanging Excel answers no call, so nobody else could.
function Start-Excel {
    [RealWorkbooks.Com]::BePatient()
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
    $born = (Get-Process -Id $number).StartTime
    $watch = Start-ThreadJob -ArgumentList $limit, $number, $born -ScriptBlock {
        param($limit, $number, $born)
        while (-not $limit.Stop) {
            if ([DateTime]::UtcNow -gt $limit.End) {
                $limit.Ended = $true
                $limit.End = [DateTime]::MaxValue
                Get-Process -Id $number -ErrorAction SilentlyContinue |
                    Where-Object { $_.ProcessName -eq 'EXCEL' -and $_.StartTime -eq $born } | Stop-Process -Force
            }
            Start-Sleep -Milliseconds 500
        }
    }

    return @{ App = $app; Number = $number; Born = $born; Limit = $limit; Watch = $watch }
}

# Whether this very Excel still runs; Windows gives the number of an ended process to a new one.
function Test-Excel($excel) {
    $null -ne (Get-Process -Id $excel.Number -ErrorAction SilentlyContinue |
            Where-Object { $_.ProcessName -eq 'EXCEL' -and $_.StartTime -eq $excel.Born })
}

# Lets go of an Excel that has ended by itself or was ended by the watch.
function Remove-Excel($excel) {
    $excel.Limit.Stop = $true
    $excel.Watch | Wait-Job | Remove-Job
}

# After some time in the background Excel may put a window on the screen of whoever works there. One that
# is younger than a minute never does, so nobody keeps one longer than that.
function Test-Old($excel) { ([DateTime]::Now - $excel.Born).TotalSeconds -gt 45 }

function Stop-Excel($excel) {
    $excel.Limit.End = [DateTime]::UtcNow.AddSeconds(30)
    try { $excel.App.Quit() } catch { Write-Verbose "Excel had already gone: $_" }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel.App)
    $excel.App = $null
    [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()

    # Excel leaves when the last reference to it does; what is still there after the time above is
    # ended by the watch.
    while (Test-Excel $excel) { Start-Sleep -Milliseconds 300 }
    Remove-Excel $excel
}

function Set-Limit($excel, [double] $minutes) {
    $excel.Limit.End = $minutes -gt 0 ? [DateTime]::UtcNow.AddMinutes($minutes) : [DateTime]::MaxValue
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
