using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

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
    private IReadOnlyList<OracleSheetPages>? _lastSheetPages;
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

    /// <inheritdoc/>
    public IReadOnlyList<OracleSheetPages>? LastSheetPages => _lastSheetPages;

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
            // The same reader `oracle-runner rig-state` prints from, so §1's registration rows and
            // this sidecar's fields cannot disagree for a reason that is not a machine change —
            // which is the whole of what docs/ops/oracle-rig.md §7.2 step 4 compares.
            state = new RigState(WindowsMachineState.Read());
        }
        catch (Exception ex) when (ex is ArgumentException
            or InvalidOperationException
            or System.Security.SecurityException
            or UnauthorizedAccessException
            or IOException)
        {
            // A machine whose fonts or system colours cannot be read cannot produce a sidecar that
            // ties an export to it, and FS-13 §2.1 makes both a registration field. Refused here
            // rather than recorded as an empty hash.
            Kill(instance, graceful: true);
            failure = "oracle-runner: the rig's machine state could not be read — " + OneLine(ex.Message);
            return null;
        }

        failure = null;
        return new ExcelOracleRig(instance, state);
    }

    /// <inheritdoc/>
    public ExportAttempt Export(string workbookPath, string pdfPath, ExportConditions conditions, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(pdfPath);
        ArgumentNullException.ThrowIfNull(conditions);
        ObjectDisposedException.ThrowIf(_disposed, this);

        ExportAttempt attempt = new(ExportOutcome.NoAnswer, "the export produced no result");
        IReadOnlyList<OracleSheetPages>? sheets = null;
        object application = _application;

        // Cleared before the attempt, not after it: a failed export that left the previous
        // workbook's counts in place would put one file's sheet list into another file's sidecar.
        _lastSheetPages = null;

        if (!_apartment.TryRun(
                () => attempt = ExportCore(application, workbookPath, pdfPath, conditions, out sheets),
                timeout,
                out Exception? error))
        {
            return _apartment.IsAbandoned
                ? new ExportAttempt(ExportOutcome.TimedOut, "no result within " + Seconds(timeout))
                : Refusal(error!);
        }

        _lastSheetPages = attempt.Outcome == ExportOutcome.Exported ? sheets : null;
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

    private static ExportAttempt ExportCore(
        object application,
        string workbookPath,
        string pdfPath,
        ExportConditions conditions,
        out IReadOnlyList<OracleSheetPages>? sheets)
    {
        object? workbooks = null;
        object? workbook = null;
        object? blank = null;
        HeldCalculation? held = null;
        bool opened = false;
        string remark = string.Empty;
        sheets = null;

        try
        {
            workbooks = Get(application, "Workbooks");
            if (workbooks is null)
            {
                return new ExportAttempt(ExportOutcome.NoAnswer, "Application.Workbooks returned null");
            }

            if (conditions.StoredValues)
            {
                // The mode is the application's, it can be set only while a workbook is open, and the
                // first workbook opened decides it. So an empty one is opened first and stays open
                // until the mode is back.
                blank = Invoke(workbooks, "Add", []);
                held = new HeldCalculation(
                    property => Get(application, property),
                    (property, value) => Set(application, property, value));
                remark = held.Hold() ?? string.Empty;
            }

            workbook = Invoke(workbooks, "Open", PinnedExportSettings.OpenArguments(workbookPath));
            if (workbook is null)
            {
                return new ExportAttempt(ExportOutcome.NoAnswer, "Workbooks.Open returned no workbook");
            }

            opened = true;
            GiveLetter(workbook, conditions.LetterSheets);
            try
            {
                Invoke(workbook, "ExportAsFixedFormat", PinnedExportSettings.ExportArguments(pdfPath));
            }
            catch (Exception ex) when (IsComFailure(ex)
                && SheetPages(workbook) is { Count: > 0 } counts
                && counts.All(static sheet => sheet.Pages == 0))
            {
                // Excel says it in the language of its own window, so the page counts are asked and
                // not the message. Whether an empty workbook ends here or in a document without a
                // page is Excel's choice, and both are the same answer.
                return new ExportAttempt(ExportOutcome.Failed, OracleRecord.PrintsNothing);
            }

            // After the export and before the close, which is the only window in which the question
            // can be asked: PageSetup.Pages.Count needs the workbook open, and Excel has just
            // paginated it under the pinned settings — so this reads the pagination the PDF beside
            // it was written from rather than a second one.
            sheets = SheetPages(workbook);
            return new ExportAttempt(ExportOutcome.Exported, remark);
        }
        catch (Exception ex) when (IsComFailure(ex))
        {
            // With DisplayAlerts off, the repair prompt and the "cannot save" dialog a human would
            // see both arrive here. Both are "Excel will not produce a PDF from these bytes", which
            // is the observation HRN001 records — and an instance that has just died arrives here
            // too, which is the one case that is not that observation. Refusal() separates them.
            //
            // Once the workbook is open, a failure is about the printing and not about the workbook: a
            // full disk and a PDF somebody holds open arrive with the same HRESULT as everything else
            // Excel raises. So it is recorded, and the workbook is asked for again.
            ExportAttempt refusal = Refusal(ex);
            return opened && refusal.Outcome == ExportOutcome.Failed
                ? refusal with { Outcome = ExportOutcome.NoAnswer }
                : refusal;
        }
        finally
        {
            if (workbook is not null)
            {
                Close(workbook);
            }

            if (blank is not null)
            {
                held?.Release();
                Close(blank);
            }

            Release(blank);
            Release(workbook);
            Release(workbooks);
        }
    }

    /// <summary>
    /// FS-13 §2.2 rule 3's <c>sheetPages</c> for an open, just-exported workbook.
    /// </summary>
    /// <param name="workbook">The workbook, still open.</param>
    /// <returns>One row per worksheet in <c>Worksheets</c> order, or null when the read failed.</returns>
    /// <remarks>
    /// <para><strong><c>Worksheets</c> and not <c>Sheets</c>.</strong> <c>Sheets</c> also carries
    /// chart sheets, dialog sheets and macro sheets, which have no <c>PageSetup.Pages</c> of the
    /// shape asked for here — and FS-09's <c>sheets[]</c>, the other side of FS-13 §3 step 3's
    /// comparison, is the worksheet list. A collection whose members the comparison cannot pair is
    /// not a wider reading, it is a list with rows that can only ever be unmatched.</para>
    /// <para><strong>A failed read is null, never a short list.</strong> A sidecar recording eight
    /// of a workbook's ten sheets would be read as a workbook with eight sheets, and the two
    /// missing ones would show up as a candidate that invented sheets. The whole reading is
    /// therefore all-or-nothing, and <see cref="ExportRun"/> writes a v1 sidecar when it is
    /// nothing.</para>
    /// <para><strong><c>Item</c> is read as a property, not called as a method</strong> —
    /// <see cref="Get(object, string, object?[])"/> rather than <see cref="Invoke"/>, which is the
    /// one difference between this method answering and this method answering nothing. Measured on
    /// the registered rig on 2026-12-04 (RE-1433, the unpublished oracle-probe record FS-13-sheetpages-item-binding):
    /// <c>Worksheets.Item</c> is declared <c>propget</c> in Excel's type library, so
    /// <c>IDispatch::Invoke</c> with <c>DISPATCH_METHOD</c> alone — which is what
    /// <see cref="BindingFlags.InvokeMethod"/> maps to — returns
    /// <c>DISP_E_MEMBERNOTFOUND</c> (0x80020003) for every ordinal of every workbook, while
    /// <see cref="BindingFlags.GetProperty"/> returns the sheet. <c>Workbooks.Open</c>,
    /// <c>ExportAsFixedFormat</c> and <c>Close</c> are real methods and are unaffected, which is why
    /// the export path worked and this read did not.</para>
    /// <para><strong>The all-or-nothing null is why it went unnoticed for the life of the rig</strong>
    /// — every sidecar written before this change is a v1, on both tiers; the record's §6 carries
    /// the populations and which of them was re-measured. The degraded v1 sidecar is correct
    /// behaviour for a read that failed and says nothing about which member failed, so a universal
    /// binding fault and a workbook Excel could not paginate produce the same artefact. Anything
    /// added to the five members below is measured on the rig before it is written here, for that
    /// reason.</para>
    /// </remarks>
    private static List<OracleSheetPages>? SheetPages(object workbook)
    {
        object? worksheets = null;

        try
        {
            worksheets = Get(workbook, "Worksheets");
            if (worksheets is null)
            {
                return null;
            }

            int count = Convert.ToInt32(Get(worksheets, "Count"), CultureInfo.InvariantCulture);
            var rows = new List<OracleSheetPages>(count);

            for (int ordinal = 1; ordinal <= count; ordinal++)
            {
                object? sheet = null;
                object? pageSetup = null;
                object? pages = null;

                try
                {
                    sheet = Get(worksheets, "Item", [ordinal]);
                    if (sheet is null)
                    {
                        return null;
                    }

                    pageSetup = Get(sheet, "PageSetup");
                    pages = pageSetup is null ? null : Get(pageSetup, "Pages");
                    if (pages is null)
                    {
                        return null;
                    }

                    rows.Add(new OracleSheetPages(
                        Text(Get(sheet, "Name")),

                        // xlSheetVisible is -1; xlSheetHidden 0 and xlSheetVeryHidden 2 are both
                        // "not exported". Compared against the one value that means visible rather
                        // than against the two that do not, so a fourth state Excel might report
                        // reads as not-visible rather than as visible.
                        Convert.ToInt32(Get(sheet, "Visible"), CultureInfo.InvariantCulture) == -1,
                        Convert.ToInt32(Get(pages, "Count"), CultureInfo.InvariantCulture)));
                }
                finally
                {
                    Release(pages);
                    Release(pageSetup);
                    Release(sheet);
                }
            }

            return rows;
        }
        catch (Exception ex) when (IsComFailure(ex))
        {
            // Not a failure of the export: the PDF is written and the baseline stands. What is lost
            // is the per-sheet reading, and losing it produces a v1 sidecar, which FS-13 §3 step 3
            // handles by making no per-sheet comparison.
            return null;
        }
        finally
        {
            Release(worksheets);
        }
    }

    /// <summary>Gives the sheets that name no paper the file format's own default.</summary>
    /// <param name="workbook">The open workbook, which is never saved.</param>
    /// <param name="ordinals">The sheets, counted from 1 over every kind of sheet.</param>
    /// <remarks>
    /// A COM failure here is not caught: the attempt is refused with Excel's reason, because a page on
    /// this desk's paper is not the export that was asked for.
    /// </remarks>
    private static void GiveLetter(object workbook, IReadOnlyList<int> ordinals)
    {
        if (ordinals.Count == 0)
        {
            return;
        }

        object? sheets = Get(workbook, "Sheets");
        try
        {
            foreach (int ordinal in ordinals)
            {
                object? sheet = null;
                object? pageSetup = null;
                try
                {
                    sheet = Get(sheets!, "Item", [ordinal]);
                    pageSetup = Get(sheet!, "PageSetup");
                    if (Convert.ToInt32(Get(pageSetup!, "PaperSize"), CultureInfo.InvariantCulture)
                        != PinnedExportSettings.PaperLetter)
                    {
                        Set(pageSetup!, "PaperSize", PinnedExportSettings.PaperLetter);
                    }
                }
                finally
                {
                    Release(pageSetup);
                    Release(sheet);
                }
            }
        }
        finally
        {
            Release(sheets);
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

    /// <summary>
    /// The outcome for a call that threw: a refusal when Excel raised it, a lost rig when the HRESULT
    /// says the instance is gone, and no answer when it was not Excel that failed.
    /// </summary>
    /// <remarks>
    /// The whole of the decision is <see cref="RigLoss"/>'s table, which is why it is not written
    /// here: this class holds no policy, because nothing in it runs off the rig.
    /// </remarks>
    private static ExportAttempt Refusal(Exception ex) =>
        new(
            RigLoss.IsLoss(ex)
                ? ExportOutcome.RigLost
                : Unwrap(ex) is COMException ? ExportOutcome.Failed : ExportOutcome.NoAnswer,
            OneLine(Unwrap(ex).Message));

    private static bool IsComFailure(Exception ex) =>
        ex is COMException or TargetInvocationException or MissingMemberException or InvalidCastException;

    private static Exception Unwrap(Exception ex) =>
        ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;

    private static object? Get(object target, string property) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null);

    /// <summary>Reads a property that takes arguments — an Excel collection's <c>Item</c>.</summary>
    /// <remarks>
    /// Separate from <see cref="Invoke"/> because the distinction is not cosmetic over IDispatch: a
    /// <c>propget</c> member is unreachable with <see cref="BindingFlags.InvokeMethod"/> and a
    /// <c>func</c> member is unreachable with <see cref="BindingFlags.GetProperty"/>, and either
    /// mistake arrives as <c>DISP_E_MEMBERNOTFOUND</c> at run time on the rig rather than as a
    /// compile error anywhere. <see cref="SheetPages"/>'s remarks carry the measurement.
    /// </remarks>
    private static object? Get(object target, string property, object?[] arguments) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, arguments);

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
