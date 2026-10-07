using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>What desktop Excel did with one workbook.</summary>
/// <param name="Opened">Whether <c>Workbooks.Open</c> returned a workbook.</param>
/// <param name="Detail">
/// When it did not: the COM failure on one line. This is the alerts-off surface of the "We found a
/// problem with some content in …" repair prompt a human sees in the UI.
/// </param>
internal sealed record OpenOutcome(bool Opened, string Detail);

/// <summary>
/// A local desktop-Excel instance, driven over COM with the FS-13 §2.2 pinned settings, used to
/// observe whether a committed workbook loads.
/// </summary>
/// <remarks>
/// <para><strong>Late binding, not an interop assembly.</strong> Excel is reached through IDispatch
/// with <see cref="Type.InvokeMember(string, BindingFlags, Binder, object, object[])"/>, so this
/// project needs no <c>Microsoft.Office.Interop.Excel</c> reference and adds nothing to the
/// dependency graph <c>tools/licence-gate</c> polices. It also means the tool compiles and its
/// <c>check</c> verb runs on a machine that has never had Office installed.</para>
/// <para><strong>Why it can be trusted to clean up.</strong> The session asks Excel which process
/// it is: <c>Application.Hwnd</c> is the automation instance's own top-level window, and
/// <c>GetWindowThreadProcessId</c> maps that to exactly one PID. That PID — and no other — is what
/// gets reaped. A "which <c>EXCEL.EXE</c> processes are new?" snapshot diff would answer a
/// different question, because an Excel the developer opens DURING the run is also new, and a run
/// over the whole tree is a long window in which to open a spreadsheet. The PIDs running before the
/// instance was created are still snapshotted, and kept as a second condition: a PID is reaped only
/// if it is both ours and one this run brought into being. A third condition is checked at the kill
/// site itself — that the process still calls itself <c>EXCEL</c> — because a PID identifies a
/// process only for as long as that process lives, and Windows may reissue it the moment
/// <c>Quit()</c> succeeds. If Excel will not say which process it is, nothing is reaped at all —
/// leaking one hidden Excel is an annoyance, killing somebody's open spreadsheet is not.</para>
/// <para><strong>No clock, no randomness.</strong> The one wall-clock read is the bounded wait for
/// a quitting process to exit, which affects nothing this tool writes.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class ExcelSession : IDisposable
{
    /// <summary><c>msoAutomationSecurityForceDisable</c> — macros never run (FS-13 §2.2).</summary>
    private const int AutomationSecurityForceDisable = 3;

    /// <summary><c>xlNormalLoad</c> — no repair pass, no "safe load" salvage attempt.</summary>
    private const int CorruptLoadNormal = 0;

    /// <summary>How long a quitting Excel is given before it is killed.</summary>
    private static readonly TimeSpan QuitGrace = TimeSpan.FromSeconds(15);

    private readonly object _application;
    private readonly int? _reapablePid;
    private bool _disposed;

    private ExcelSession(object application, int? reapablePid, string build)
    {
        _application = application;
        _reapablePid = reapablePid;
        Build = build;
    }

    /// <summary>
    /// <c>Application.Version</c> and <c>Application.Build</c> joined, e.g. <c>16.0.20326</c>. This
    /// is what a probed row records, because FS-13 §2.3 makes the workbook bytes plus the recorded
    /// build the pair that identifies how an observation was produced.
    /// </summary>
    internal string Build { get; }

    /// <summary>
    /// Starts Excel and applies the FS-13 §2.2 pinned settings.
    /// </summary>
    /// <param name="failure">When null is returned: the reason, ready for stderr.</param>
    /// <returns>The session, or null when Excel could not be started.</returns>
    internal static ExcelSession? Start(out string? failure)
    {
        HashSet<int> before = RunningExcelPids();

        var type = Type.GetTypeFromProgID("Excel.Application");
        if (type is null)
        {
            failure = Message.Xlv041NoExcel("the Excel.Application ProgID is not registered");
            return null;
        }

        object? application;
        try
        {
            application = Activator.CreateInstance(type);
        }
        catch (COMException ex)
        {
            failure = Message.Xlv041NoExcel(OneLine(ex.Message));
            return null;
        }
        catch (MissingMethodException ex)
        {
            failure = Message.Xlv041NoExcel(OneLine(ex.Message));
            return null;
        }

        if (application is null)
        {
            failure = Message.Xlv041NoExcel("the COM server returned no object");
            return null;
        }

        // Asked before anything is opened, so every exit path below knows which process to reap.
        // Both conditions have to hold: it is the process this session drives (Excel said so), and
        // it was not already running (so an attach to the developer's own Excel reaps nothing).
        int? reapable = OwnProcessId(application) is int pid && !before.Contains(pid) ? pid : null;

        try
        {
            // FS-13 §2.2, verbatim. AutomationSecurity first: it must be in force before any file
            // is named, or a macro-bearing workbook could be opened under the default policy.
            Set(application, "AutomationSecurity", AutomationSecurityForceDisable);
            Set(application, "DisplayAlerts", false);
            Set(application, "AskToUpdateLinks", false);
            Set(application, "Visible", false);
            Set(application, "EnableEvents", false);
            Set(application, "ScreenUpdating", false);

            string version = Convert.ToString(Get(application, "Version"), CultureInfo.InvariantCulture) ?? "";
            string build = Convert.ToString(Get(application, "Build"), CultureInfo.InvariantCulture) ?? "";
            failure = null;
            return new ExcelSession(application, reapable, $"{version}.{build}");
        }
        catch (TargetInvocationException ex)
        {
            Abandon(application, reapable);
            failure = Message.Xlv041NoExcel(OneLine((ex.InnerException ?? ex).Message));
            return null;
        }
        catch (COMException ex)
        {
            Abandon(application, reapable);
            failure = Message.Xlv041NoExcel(OneLine(ex.Message));
            return null;
        }
    }

    /// <summary>
    /// Opens one workbook with the FS-13 §2.2 argument list and closes it again without saving.
    /// </summary>
    /// <param name="absolutePath">Absolute path of the workbook.</param>
    /// <returns>Whether Excel loaded it, and the failure text when it did not.</returns>
    internal OpenOutcome Open(string absolutePath)
    {
        ArgumentNullException.ThrowIfNull(absolutePath);
        ObjectDisposedException.ThrowIf(_disposed, this);

        object workbooks = Get(_application, "Workbooks")
            ?? throw new InvalidOperationException("Application.Workbooks returned null.");

        object? workbook;
        try
        {
            // Positional, because IDispatch late binding has no named arguments. The order is
            // Workbooks.Open's: Filename, UpdateLinks, ReadOnly, Format, Password, WriteResPassword,
            // IgnoreReadOnlyRecommended, Origin, Delimiter, Editable, Notify, Converter, AddToMru,
            // Local, CorruptLoad.
            workbook = Invoke(
                workbooks,
                "Open",
                absolutePath,
                0,
                true,
                Type.Missing,
                Type.Missing,
                Type.Missing,
                true,
                Type.Missing,
                Type.Missing,
                Type.Missing,
                false,
                Type.Missing,
                false,
                Type.Missing,
                CorruptLoadNormal);
        }
        catch (TargetInvocationException ex)
        {
            // This is the observation, not an error in the tool: with DisplayAlerts off, the repair
            // prompt a human sees becomes a failed Open. Both are "Excel will not load these bytes".
            return new OpenOutcome(Opened: false, OneLine((ex.InnerException ?? ex).Message));
        }
        catch (COMException ex)
        {
            return new OpenOutcome(Opened: false, OneLine(ex.Message));
        }
        finally
        {
            Release(workbooks);
        }

        if (workbook is null)
        {
            return new OpenOutcome(Opened: false, "Workbooks.Open returned no workbook");
        }

        try
        {
            Invoke(workbook, "Close", false);
        }
        catch (TargetInvocationException)
        {
            // The file is already open and that is the whole reading; a stubborn Close costs
            // nothing, because Quit and the PID reap both run regardless.
        }
        catch (COMException)
        {
        }
        finally
        {
            Release(workbook);
        }

        return new OpenOutcome(Opened: true, "");
    }

    /// <summary>Quits Excel, then reaps the process this session started — and only that one.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Abandon(_application, _reapablePid);
    }

    private static void Abandon(object application, int? reapablePid)
    {
        try
        {
            Invoke(application, "Quit");
        }
        catch (TargetInvocationException)
        {
        }
        catch (COMException)
        {
        }

        Release(application);

        if (reapablePid is int pid)
        {
            Reap(pid);
        }
    }

    /// <summary>
    /// The PID of the Excel this session drives, or null when Excel would not say.
    /// <c>Application.Hwnd</c> is the instance's own top-level window — it exists even with
    /// <c>Visible = false</c>, which is why <see cref="Process.MainWindowHandle"/> (visible windows
    /// only) cannot answer this. Null means nothing is reaped: a process this tool cannot PROVE is
    /// its own must not be killed.
    /// </summary>
    private static int? OwnProcessId(object application)
    {
        try
        {
            object? hwnd = Get(application, "Hwnd");
            if (hwnd is null)
            {
                return null;
            }

            nint handle = (nint)Convert.ToInt64(hwnd, CultureInfo.InvariantCulture);
            if (handle == 0 || GetWindowThreadProcessId(handle, out uint pid) == 0 || pid == 0)
            {
                return null;
            }

            return (int)pid;
        }
        catch (Exception ex) when (ex is TargetInvocationException
            or COMException
            or MissingMemberException
            or InvalidCastException
            or FormatException
            or OverflowException)
        {
            // An Excel that will not name its own window is not a reason to fail a probe run; it is
            // a reason to leave the process alone.
            return null;
        }
    }

    /// <summary>
    /// Maps a window handle to the process that owns it — how this session identifies its own
    /// <c>EXCEL.EXE</c> instead of guessing from a snapshot diff. <c>DllImport</c> rather than the
    /// <c>LibraryImport</c> source generator: the generated marshalling stub requires
    /// <c>AllowUnsafeBlocks</c>, and one blittable signature is not worth turning that on for a
    /// tools project. <c>SearchPath.System32</c> pins the resolution of a Windows API to Windows.
    /// </summary>
    /// <param name="hWnd">The window handle.</param>
    /// <param name="processId">The owning process id.</param>
    /// <returns>The owning thread id, or 0 when the handle is not a window.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    private static void Reap(int pid)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            // Already gone — Quit did its job, which is the normal path.
            return;
        }

        using (process)
        {
            try
            {
                if (process.WaitForExit(QuitGrace))
                {
                    return;
                }

                // Third condition, and the reason it is worth a line: between Quit() succeeding and
                // GetProcessById running, Windows is free to hand this PID to something else, and
                // Kill(entireProcessTree: true) would then take an unrelated tree down with it. The
                // window is microseconds and the normal path is the ArgumentException above, but the
                // consequence is asymmetric — leaking one hidden Excel is an annoyance, killing a
                // stranger's process tree is not. Name-checking costs nothing here.
                if (!string.Equals(process.ProcessName, "EXCEL", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Quit did not take. An Excel left holding a file handle blocks the next run and,
                // in a linked worktree, blocks the worktree being removed at all.
                process.Kill(entireProcessTree: true);
                process.WaitForExit(QuitGrace);
            }
            catch (InvalidOperationException)
            {
            }
            catch (SystemException)
            {
                // Win32Exception (access denied) and NotSupportedException (remote process) both
                // land here. Neither is worth failing a probe run over.
            }
        }
    }

    private static HashSet<int> RunningExcelPids()
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName("EXCEL");
        }
        catch (SystemException)
        {
            return [];
        }

        try
        {
            return [.. processes.Select(static process => process.Id)];
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static object? Get(object target, string property) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null);

    private static void Set(object target, string property, object value) =>
        target.GetType().InvokeMember(property, BindingFlags.SetProperty, null, target, [value]);

    private static object? Invoke(object target, string method, params object?[] arguments) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, arguments);

    private static void Release(object comObject)
    {
        try
        {
            if (Marshal.IsComObject(comObject))
            {
                Marshal.ReleaseComObject(comObject);
            }
        }
        catch (ArgumentException)
        {
        }
    }

    private static string OneLine(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
