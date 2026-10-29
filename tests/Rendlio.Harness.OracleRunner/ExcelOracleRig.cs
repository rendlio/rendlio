using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// The Excel edge of FS-13 §2.2: a local desktop Excel driven over late-bound COM, applying the
/// pinned settings verbatim and exporting one workbook at a time to PDF.
/// </summary>
/// <remarks>
/// <para><strong>Late binding, no interop assembly (ADR-013).</strong> Excel is reached through
/// IDispatch with <see cref="Type.InvokeMember(string, BindingFlags, Binder, object, object[])"/>, so
/// this project needs no <c>Microsoft.Office.Interop.Excel</c> reference —
/// <c>spec/dependency-policy.json</c> bans the pattern outright — and the assembly builds and its
/// <c>plan</c> verb runs on a machine that has never had Office installed. The cost ADR-013 records
/// is real and is why <see cref="PinnedExportSettings"/> exists: there are no named arguments, so
/// every call below is positional and a miscounted slot would be a silent wrong argument rather than
/// a red build.</para>
/// <para><strong>This class is the only untestable code in the project, deliberately.</strong> CI
/// cannot run it and neither can a development worktree; the rig is a licensed Windows machine with
/// an interactive desktop session (§2.1). So it holds no policy: the retry rule, the sidecar, the
/// §2.3 destination and the build cross-check are all on the other side of <see cref="IOracleRig"/>
/// and are exercised by tests against a fake. What is left here is binding and clean-up. Its one
/// procedure is <c>docs/ops/oracle-rig.md</c> §7, the commissioning smoke.</para>
/// <para><strong>Every COM call runs on one STA apartment</strong> — <see cref="ComApartment"/>,
/// whose remarks record why — and the timeout is that apartment's bounded wait rather than a
/// cancellation token, because a hung COM call does not observe cancellation. That is what makes
/// FS-13 §2.2 rule 1's 300 s budget enforceable at all.</para>
/// <para><strong>A hung Excel is killed, never asked.</strong> <see cref="Restart"/> goes straight to
/// the process: the instance it is replacing is by definition one that did not answer, and
/// <c>Application.Quit</c> is another COM call into the same stuck server. Only
/// <see cref="Dispose"/> — the ordinary end of a run — quits gracefully first, and even that is on a
/// budget.</para>
/// <para><strong>Why it can be trusted to clean up.</strong> The three conditions
/// <c>tools/fixture-verdicts</c> established: the session asks Excel which process it is
/// (<c>Application.Hwnd</c> is the automation instance's own top-level window, which exists with
/// <c>Visible = false</c>), that PID must not have been running before this session created it, and
/// at the kill site the process must still call itself <c>EXCEL</c> — Windows may reissue a PID the
/// moment <c>Quit()</c> succeeds. An Excel that will not say which process it is is left alone:
/// leaking one hidden Excel is an annoyance, killing somebody's open spreadsheet is not.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class ExcelOracleRig : IOracleRig
{
    /// <summary>How long a quitting Excel is given before it is killed.</summary>
    private static readonly TimeSpan QuitGrace = TimeSpan.FromSeconds(15);

    /// <summary>How long the create-and-configure sequence is given.</summary>
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(120);

    private readonly RigState _state;
    private ComApartment _apartment;
    private object _application;
    private int? _reapablePid;
    private bool _disposed;

    private ExcelOracleRig(Instance instance, RigState state)
    {
        _apartment = instance.Apartment;
        _application = instance.Application;
        _reapablePid = instance.ReapablePid;
        _state = state;
    }

    /// <inheritdoc/>
    public RigState State => _state;

    /// <summary>
    /// Starts Excel, applies FS-13 §2.2's pinned settings, and reads the machine facts every sidecar
    /// this run will carry.
    /// </summary>
    /// <param name="pin">The baseline the config pins; the build is cross-checked against it.</param>
    /// <param name="failure">When null is returned: the reason, ready for stderr.</param>
    /// <returns>The rig, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pin"/> is null.</exception>
    internal static ExcelOracleRig? Start(OracleBaseline pin, out string? failure)
    {
        ArgumentNullException.ThrowIfNull(pin);

        Instance? instance = Create(out failure);
        if (instance is null)
        {
            return null;
        }

        string version = string.Empty;
        string applicationBuild = string.Empty;

        if (!instance.Apartment.TryRun(
                () =>
                {
                    version = Text(Get(instance.Application, "Version"));
                    applicationBuild = Text(Get(instance.Application, "Build"));
                },
                StartGrace,
                out Exception? error))
        {
            Kill(instance, graceful: false);
            failure = "oracle-runner: Excel would not report its build"
                + (error is null ? " within " + Seconds(StartGrace) : " — " + OneLine(Unwrap(error).Message));
            return null;
        }

        var identity = new ExcelBuildIdentity(
            version,
            applicationBuild,
            ClickToRun("ProductReleaseIds"),
            ClickToRun("VersionToReport"));

        if (!identity.TryResolve(out string? build, out string? disagreement))
        {
            Kill(instance, graceful: true);
            failure = "oracle-runner: " + disagreement;
            return null;
        }

        if (!string.Equals(build, pin.Build, StringComparison.Ordinal))
        {
            // §2.3: exactly one build is current, and any other is HRN003 — for the runner as much
            // as for the scorer, because an export under an unpinned build produces baselines
            // nothing will ever be scored against.
            Kill(instance, graceful: true);
            failure = Hrn.BuildNotPinned(build!, pin.Build).Line;
            return null;
        }

        RigState state;
        try
        {
            state = new RigState(
                build!,
                Environment.MachineName,
                OracleHashes.FontList(InstalledFontFamilies()),
                OracleHashes.ResolvedPalette(ResolvedPalette()));
        }
        catch (Exception ex) when (ex is ArgumentException
            or InvalidOperationException
            or System.Security.SecurityException
            or UnauthorizedAccessException
            or IOException)
        {
            // A machine whose fonts or system colours cannot be read cannot produce a sidecar that
            // ties an export to it, and FS-13 §2.1 makes both a registration field. Refused here
            // rather than recorded as an empty hash — see OracleHashes.
            Kill(instance, graceful: true);
            failure = "oracle-runner: the rig's machine state could not be read — " + OneLine(ex.Message);
            return null;
        }

        failure = null;
        return new ExcelOracleRig(instance, state);
    }

    /// <inheritdoc/>
    public ExportAttempt Export(string workbookPath, string pdfPath, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(pdfPath);
        ObjectDisposedException.ThrowIf(_disposed, this);

        ExportAttempt attempt = new(ExportOutcome.Failed, "the export produced no result");
        object application = _application;

        if (!_apartment.TryRun(
                () => attempt = ExportCore(application, workbookPath, pdfPath),
                timeout,
                out Exception? error))
        {
            return _apartment.IsAbandoned
                ? new ExportAttempt(ExportOutcome.TimedOut, "no result within " + Seconds(timeout))
                : new ExportAttempt(ExportOutcome.Failed, OneLine(Unwrap(error!).Message));
        }

        return attempt;
    }

    /// <inheritdoc/>
    public string? Restart()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Straight to the process. The instance being replaced is one that did not answer, so
        // Application.Quit would be another call into the same stuck server — and killing it is
        // also what releases the apartment thread blocked inside it.
        Kill(new Instance(_apartment, _application, _reapablePid), graceful: false);

        Instance? replacement = Create(out string? failure);
        if (replacement is null)
        {
            // The dead instance is left in place deliberately: every later call fails fast against
            // an abandoned apartment and says so, rather than dereferencing null further down.
            return failure;
        }

        _apartment = replacement.Apartment;
        _application = replacement.Application;
        _reapablePid = replacement.ReapablePid;
        return null;
    }

    /// <summary>Quits Excel, then reaps the process this rig started — and only that one.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Kill(new Instance(_apartment, _application, _reapablePid), graceful: true);
    }

    private static ExportAttempt ExportCore(object application, string workbookPath, string pdfPath)
    {
        object? workbooks = null;
        object? workbook = null;

        try
        {
            workbooks = Get(application, "Workbooks");
            if (workbooks is null)
            {
                return new ExportAttempt(ExportOutcome.Failed, "Application.Workbooks returned null");
            }

            workbook = Invoke(workbooks, "Open", PinnedExportSettings.OpenArguments(workbookPath));
            if (workbook is null)
            {
                return new ExportAttempt(ExportOutcome.Failed, "Workbooks.Open returned no workbook");
            }

            Invoke(workbook, "ExportAsFixedFormat", PinnedExportSettings.ExportArguments(pdfPath));
            return ExportAttempt.Exported;
        }
        catch (Exception ex) when (IsComFailure(ex))
        {
            // With DisplayAlerts off, the repair prompt and the "cannot save" dialog a human would
            // see both arrive here. Both are "Excel will not produce a PDF from these bytes", which
            // is the observation HRN001 records.
            return new ExportAttempt(ExportOutcome.Failed, OneLine(Unwrap(ex).Message));
        }
        finally
        {
            if (workbook is not null)
            {
                Close(workbook);
            }

            Release(workbook);
            Release(workbooks);
        }
    }

    private static void Close(object workbook)
    {
        try
        {
            Invoke(workbook, "Close", [false]);
        }
        catch (Exception ex) when (IsComFailure(ex))
        {
            // A stubborn Close costs nothing: the quit and the PID reap both run regardless, and a
            // failure here must not mask the export's own verdict.
        }
    }

    /// <summary>One Excel instance and the apartment that owns it.</summary>
    private sealed record Instance(ComApartment Apartment, object Application, int? ReapablePid);

    private static Instance? Create(out string? failure)
    {
        HashSet<int> before = RunningExcelPids();
        var apartment = new ComApartment();

        object? application = null;
        string? started = null;

        if (!apartment.TryRun(
                () => application = CreateOnApartment(out started),
                StartGrace,
                out Exception? error))
        {
            apartment.Dispose();
            failure = "oracle-runner: Excel did not start within " + Seconds(StartGrace)
                + (error is null ? "." : " — " + OneLine(Unwrap(error).Message));
            return null;
        }

        if (application is null)
        {
            apartment.Dispose();
            failure = started ?? "oracle-runner: the Excel COM server returned no object.";
            return null;
        }

        // Asked before anything is opened, so every exit path knows which process to reap. Both
        // conditions have to hold: Excel said it is this process, and this process was not already
        // running — so attaching to a developer's own Excel reaps nothing.
        int? reapable = null;
        int? owned = null;
        apartment.TryRun(() => owned = OwnProcessId(application), QuitGrace, out _);
        if (owned is int pid && !before.Contains(pid))
        {
            reapable = pid;
        }

        var instance = new Instance(apartment, application, reapable);

        if (!apartment.TryRun(
                () =>
                {
                    // FS-13 §2.2, in the pinned order. AutomationSecurity is first and that is a
                    // requirement: it must be in force before any file is named, or a macro-bearing
                    // workbook could be opened under the default policy.
                    foreach ((string property, object value) in PinnedExportSettings.ApplicationProperties)
                    {
                        Set(application, property, value);
                    }
                },
                StartGrace,
                out Exception? settings))
        {
            Kill(instance, graceful: settings is not null);
            failure = "oracle-runner: Excel would not accept the FS-13 §2.2 pinned settings"
                + (settings is null
                    ? " within " + Seconds(StartGrace) + "."
                    : " — " + OneLine(Unwrap(settings).Message));
            return null;
        }

        failure = null;
        return instance;
    }

    private static object? CreateOnApartment(out string? failure)
    {
        var type = Type.GetTypeFromProgID("Excel.Application");
        if (type is null)
        {
            failure = "oracle-runner: the Excel.Application ProgID is not registered. FS-13 §2.1's "
                + "rig is a Windows machine with a licensed desktop Excel; `oracle-runner plan` "
                + "needs neither.";
            return null;
        }

        try
        {
            failure = null;
            return Activator.CreateInstance(type);
        }
        catch (Exception ex) when (ex is COMException or MissingMethodException or TargetInvocationException)
        {
            failure = "oracle-runner: Excel would not start — " + OneLine(Unwrap(ex).Message);
            return null;
        }
    }

    /// <summary>
    /// Ends one instance: optionally a graceful <c>Application.Quit</c> on a budget, then the PID
    /// reap, then the apartment.
    /// </summary>
    /// <param name="instance">The instance to end.</param>
    /// <param name="graceful">
    /// <see langword="false"/> for an instance that stopped answering. Asking a hung Excel to quit is
    /// another call into the same stuck server, and the kill below is what actually releases the
    /// apartment thread blocked inside it.
    /// </param>
    private static void Kill(Instance instance, bool graceful)
    {
        if (graceful && !instance.Apartment.IsAbandoned)
        {
            instance.Apartment.TryRun(
                () =>
                {
                    try
                    {
                        Invoke(instance.Application, "Quit", []);
                    }
                    catch (Exception ex) when (IsComFailure(ex))
                    {
                    }

                    Release(instance.Application);
                },
                QuitGrace,
                out _);
        }

        instance.Apartment.Dispose();

        if (instance.ReapablePid is int pid)
        {
            Reap(pid, graceful);
        }
    }

    /// <summary>
    /// The installed font families, for FS-13 §2.5's font-list hash. Read from the per-machine and
    /// per-user font registries rather than from a graphics stack, so the reading needs no
    /// desktop-drawing dependency and covers a font installed for the run profile alone.
    /// </summary>
    private static List<string> InstalledFontFamilies()
    {
        var families = new List<string>();

        foreach ((RegistryKey root, string path) in new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"),
        })
        {
            using RegistryKey? key = root.OpenSubKey(path);
            if (key is null)
            {
                continue;
            }

            families.AddRange(key.GetValueNames());
        }

        return families;
    }

    /// <summary>
    /// The live system colours behind FS-01 §6.7.2's 14 pinned <c>a:sysClr</c> constants, for the
    /// resolved-palette hash FS-13 §2.1 asks each sidecar to carry.
    /// </summary>
    /// <remarks>
    /// <c>HKCU\Control Panel\Colors</c> holds them as <c>"R G B"</c> decimal triples, which is the
    /// same store the classic <c>GetSysColor</c> surface is backed by and needs no desktop
    /// dependency. The mapping from FS-01's `a:sysClr` names to the entry names is stated here rather
    /// than derived: the two vocabularies are different (`btnFace` is `ButtonFace`, `3dDkShadow` is
    /// `ButtonDkShadow`), and guessing at a mapping is exactly what would make a theme drift
    /// invisible.
    /// </remarks>
    private static Dictionary<string, string> ResolvedPalette()
    {
        (string SysClr, string Entry)[] mapping =
        [
            ("3dDkShadow", "ButtonDkShadow"),
            ("appWorkspace", "AppWorkspace"),
            ("btnFace", "ButtonFace"),
            ("btnShadow", "ButtonShadow"),
            ("captionText", "TitleText"),
            ("grayText", "GrayText"),
            ("highlight", "Hilight"),
            ("hotLight", "HotTrackingColor"),
            ("infoBk", "InfoWindow"),
            ("infoText", "InfoText"),
            ("menuHighlight", "MenuHilight"),
            ("menuText", "MenuText"),
            ("window", "Window"),
            ("windowText", "WindowText"),
        ];

        using RegistryKey? colors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors");
        var palette = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach ((string sysClr, string entry) in mapping)
        {
            string? triple = colors?.GetValue(entry) as string;
            palette[sysClr] = Rgb(triple)
                ?? throw new InvalidOperationException(
                    $"HKCU\\Control Panel\\Colors carries no readable '{entry}', so the resolved "
                        + $"palette has no value for FS-01 §6.7.2's '{sysClr}'. A partial reading "
                        + "would hash as a different machine (FS-13 §2.1).");
        }

        return palette;
    }

    /// <summary>Turns a <c>"R G B"</c> decimal triple into <c>RRGGBB</c>, or null when it is not one.</summary>
    private static string? Rgb(string? triple)
    {
        if (triple is null)
        {
            return null;
        }

        string[] channels = triple.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (channels.Length != 3)
        {
            return null;
        }

        char[] hex = new char[6];
        for (int index = 0; index < 3; index++)
        {
            if (!byte.TryParse(channels[index], NumberStyles.None, CultureInfo.InvariantCulture, out byte value))
            {
                return null;
            }

            value.TryFormat(hex.AsSpan(index * 2, 2), out _, "X2", CultureInfo.InvariantCulture);
        }

        return new string(hex);
    }

    private static string? ClickToRun(string value)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(ExcelBuildIdentity.ConfigurationKey);
        return key?.GetValue(value) as string;
    }

    /// <summary>
    /// The PID of the Excel this rig drives, or null when Excel would not say — in which case
    /// nothing is reaped. A process this code cannot PROVE is its own must not be killed.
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
            return null;
        }
    }

    /// <summary>
    /// Maps a window handle to its owning process — how this rig identifies its own
    /// <c>EXCEL.EXE</c> instead of guessing from a snapshot diff. <c>DllImport</c> rather than the
    /// <c>LibraryImport</c> generator, whose stub needs <c>AllowUnsafeBlocks</c>;
    /// <c>SearchPath.System32</c> pins a Windows API to Windows.
    /// </summary>
    /// <param name="hWnd">The window handle.</param>
    /// <param name="processId">The owning process id.</param>
    /// <returns>The owning thread id, or 0 when the handle is not a window.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    private static void Reap(int pid, bool graceful)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            // Already gone — the quit did its job, which is the normal path.
            return;
        }

        using (process)
        {
            try
            {
                if (graceful && process.WaitForExit(QuitGrace))
                {
                    return;
                }

                // Between Quit() succeeding and GetProcessById running, Windows is free to hand this
                // PID to something else. The window is microseconds and the consequence is
                // asymmetric, so the name is checked at the kill site.
                if (!string.Equals(process.ProcessName, "EXCEL", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                process.Kill(entireProcessTree: true);
                process.WaitForExit(QuitGrace);
            }
            catch (InvalidOperationException)
            {
            }
            catch (SystemException)
            {
                // Win32Exception (access denied) and NotSupportedException (remote process). Neither
                // is worth failing a run over.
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

    private static bool IsComFailure(Exception ex) =>
        ex is COMException or TargetInvocationException or MissingMemberException or InvalidCastException;

    private static Exception Unwrap(Exception ex) =>
        ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;

    private static object? Get(object target, string property) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null);

    private static void Set(object target, string property, object value) =>
        target.GetType().InvokeMember(property, BindingFlags.SetProperty, null, target, [value]);

    private static object? Invoke(object target, string method, object?[] arguments) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, arguments);

    private static void Release(object? comObject)
    {
        try
        {
            if (comObject is not null && Marshal.IsComObject(comObject))
            {
                Marshal.ReleaseComObject(comObject);
            }
        }
        catch (ArgumentException)
        {
        }
    }

    private static string Text(object? value) =>
        Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Seconds(TimeSpan budget) =>
        budget.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";

    private static string OneLine(string text) =>
        string.Join(
            ' ',
            text.Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
