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
/// <para><strong>Why it can be trusted to clean up.</strong> The PIDs of every running
/// <c>EXCEL.EXE</c> are snapshotted BEFORE the instance is created, and only a PID absent from that
/// snapshot is ever killed. So if COM attaches to an Excel the developer already had open — with
/// their unsaved work in it — this class quits its automation session and kills nothing. That
/// asymmetry is deliberate: leaking one hidden Excel is an annoyance, killing somebody's open
/// spreadsheet is not.</para>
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
    private readonly HashSet<int> _preExistingPids;
    private bool _disposed;

    private ExcelSession(object application, HashSet<int> preExistingPids, string build)
    {
        _application = application;
        _preExistingPids = preExistingPids;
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
            return new ExcelSession(application, before, $"{version}.{build}");
        }
        catch (TargetInvocationException ex)
        {
            Abandon(application, before);
            failure = Message.Xlv041NoExcel(OneLine((ex.InnerException ?? ex).Message));
            return null;
        }
        catch (COMException ex)
        {
            Abandon(application, before);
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
        Abandon(_application, _preExistingPids);
    }

    private static void Abandon(object application, HashSet<int> preExistingPids)
    {
        // Which PIDs are ours has to be decided while Excel is still alive, or the diff is empty.
        int[] ours = [.. RunningExcelPids().Where(pid => !preExistingPids.Contains(pid))];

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

        foreach (int pid in ours)
        {
            Reap(pid);
        }
    }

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
