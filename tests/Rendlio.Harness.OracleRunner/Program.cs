using System.Globalization;
using System.Text;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner;

/// <summary>Starts the Excel edge, or says why it could not be started.</summary>
/// <param name="pin">The baseline the config pins.</param>
/// <param name="failure">When null is returned: the reason, ready for stderr.</param>
/// <returns>The rig, or null.</returns>
/// <remarks>
/// A delegate rather than a direct call so the acceptance suite can drive <c>export</c> end to end
/// against a fake rig, on either operating system: everything between the queue and the sidecar is
/// ordinary code, and the only part that genuinely needs the licensed machine is what happens inside
/// <see cref="IOracleRig.Export"/>.
/// </remarks>
internal delegate IOracleRig? RigFactory(OracleBaseline pin, out string? failure);

/// <summary>
/// Entry point for <c>oracle-runner &lt;verb&gt;</c> — the FS-13 §2.2 export runner. Contract:
/// <c>tests/Rendlio.Harness.OracleRunner/README.md</c>.
/// </summary>
/// <remarks>
/// <para><strong>Two verbs with very different reach</strong>, the split
/// <c>tools/fixture-verdicts</c> established and ADR-013 requires of anything carrying the COM path:
/// <c>plan</c> is a pure function of the corpus, the config and the oracle tree and runs anywhere;
/// <c>export</c> needs Windows, a licensed Excel and an interactive desktop session (§2.1) and is
/// never a CI step.</para>
/// <para><strong>The exit ladder is the harness's</strong> (FS-13 §4.2): 0 pass, 1 gate failure, 2
/// infrastructure error — not the engine's of FS-10 §4. A missing corpus, an unloadable config and an
/// Excel that will not start are all 2: nothing was measured. An HRN001 or a confidential file in the
/// queue is a 1.</para>
/// </remarks>
internal static class Program
{
    /// <summary>FS-13 §4.2 — the run passed.</summary>
    internal const int ExitPass = 0;

    /// <summary>FS-13 §4.2 — gate failure.</summary>
    internal const int ExitGateFailure = 1;

    /// <summary>FS-13 §4.2 — infrastructure error: nothing was exported and nothing was judged.</summary>
    internal const int ExitInfrastructure = 2;

    /// <summary>Builds the queue and prints it. No Excel, any operating system.</summary>
    internal const string PlanVerb = "plan";

    /// <summary>Runs the exports. Windows, licensed Excel, operator-run.</summary>
    internal const string ExportVerb = "export";

    /// <summary>
    /// Prints the machine facts <c>docs/ops/oracle-rig.md</c> §1 registers. Windows, no Excel, and
    /// no repo — it is run at commissioning items 6 and 7, before the config pins anything.
    /// </summary>
    internal const string RigStateVerb = "rig-state";

    /// <summary>
    /// Exports one FS-13 §1.8 battery run's <c>ParseOk</c> handles. Windows, licensed Excel,
    /// operator-run, and only on the registered confidential machine.
    /// </summary>
    internal const string BatteryExportVerb = "battery-export";

    private static int Main(string[] args)
    {
        try
        {
            // Diagnostics carry section signs and em dashes; without this a Windows console
            // transliterates them and a log stops matching the text the README documents.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Redirected or closed stream. The bytes written are still UTF-8, and an escape from
            // here would leave the process with an exit code that is none of §4.2's three.
        }

        // The one machine fact this tool reads for FS-13 §1.6, and it is read here — the same
        // arrangement `harness` uses, and ConfidentialRunnerMode carries the whole argument for why
        // a machine name is a machine fact rather than a clock. `rig-state` reads the machine too,
        // but through MachineStateReader, which is a different question about a different thing.
        return Run(
            args,
            Console.Out,
            Console.Error,
            Directory.GetCurrentDirectory(),
            machineName: Environment.MachineName);
    }

    /// <summary>
    /// Runs one invocation. Exposed so the suite can drive it in-process and see the exact bytes.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where a verdict goes.</param>
    /// <param name="stderr">Where diagnostics and usage errors go.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <param name="rig">How the Excel edge is started; the real one by default.</param>
    /// <param name="clock">Where <c>exportedAtUtc</c> comes from; the system clock by default.</param>
    /// <param name="machineState">How the machine is read; the Windows reader by default.</param>
    /// <param name="machineName">
    /// This machine's name, for FS-13 §1.6's mode decision, or null to run in public mode whatever
    /// machine this is. <see cref="Main"/> passes <see cref="Environment.MachineName"/>; a suite
    /// passes the name of the mode it means to drive, so both are drivable on either operating
    /// system. Not the same thing as <paramref name="machineState"/>, which reads the rig's fonts
    /// and palette for §2.1's registration record.
    /// </param>
    /// <returns>The process exit code: 0, 1 or 2.</returns>
    /// <exception cref="ArgumentNullException">Any of the first four arguments is null.</exception>
    internal static int Run(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        RigFactory? rig = null,
        TimeProvider? clock = null,
        MachineStateReader? machineState = null,
        string? machineName = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        try
        {
            return Dispatch(
                args,
                stdout,
                stderr,
                currentDirectory,
                rig,
                clock ?? TimeProvider.System,
                machineState,
                machineName);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            stderr.WriteLine(ex.ToString());
            return ExitInfrastructure;
        }
    }

    private static int Dispatch(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        RigFactory? rig,
        TimeProvider clock,
        MachineStateReader? machineState,
        string? machineName)
    {
        if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
        {
            WriteUsage(stdout);
            return ExitPass;
        }

        if (!RunnerCommandLine.TryParse(args, out RunnerInvocation? invocation, out string? usageError))
        {
            stderr.WriteLine(usageError);
            WriteUsage(stderr);
            return ExitInfrastructure;
        }

        // Before the plan, and that ordering is the point: rig-state is run at commissioning items 6
        // and 7, which come BEFORE the config pins a build (item 4 records it, §2.3 copies it in).
        // Building a plan first would answer "pins no oracle build" to the one command whose job is
        // to produce a value that goes into that record.
        if (string.Equals(invocation!.Verb, RigStateVerb, StringComparison.Ordinal))
        {
            return WriteRigState(machineState, stdout, stderr);
        }

        // Before the corpus plan and for a reason of its own: FS-13 §1.8's population is not a
        // corpus tier, so `ExportPlan.Build` would answer "no corpus at …" to a verb that never
        // wanted one.
        if (string.Equals(invocation.Verb, BatteryExportVerb, StringComparison.Ordinal))
        {
            return RunBatteryExport(invocation, currentDirectory, rig, clock, machineName, stdout, stderr);
        }

        ExportPlan.Result planned = ExportPlan.Build(invocation, currentDirectory, machineName);
        if (planned.Plan is null)
        {
            foreach (string finding in planned.Findings)
            {
                stderr.WriteLine(finding);
            }

            return planned.ExitCode;
        }

        ExportPlan plan = planned.Plan;
        foreach (string finding in planned.Findings)
        {
            stderr.WriteLine(finding);
        }

        return invocation.Verb switch
        {
            PlanVerb => WritePlan(plan, planned.Excluded, stdout),
            _ => Export(plan, planned.Excluded, rig, clock, invocation.Turn, stdout, stderr),
        };
    }

    /// <summary>
    /// Prints the machine facts <c>docs/ops/oracle-rig.md</c> §1 registers — the producer for the
    /// registration side of the cross-check §7.2 step 4 performs.
    /// </summary>
    /// <remarks>
    /// <para><strong>Why this verb exists.</strong> Every <c>oracle.json</c> carries
    /// <c>fontListHash</c> and <c>resolvedPaletteHash</c>, and §7.2 step 4 has the operator compare
    /// them to §1's rows — telling them that a disagreement means the machine changed. Without a
    /// command that produces §1's side, the operator either hand-rolls a digest (which will disagree
    /// for a reason that is not drift, sending them hunting a machine change that never happened) or
    /// fills §1 by copying a sidecar afterwards, which makes the cross-check tautological. This is
    /// the one command that cannot disagree with the sidecar by construction: it and
    /// <see cref="ExcelOracleRig.Start"/> call the same reader.</para>
    /// <para>Key and value, one per line, tab-separated: an operator is copying four values into a
    /// markdown table, and a fixed-width layout would put spaces inside a hash a reader then has to
    /// trim back out.</para>
    /// </remarks>
    private static int WriteRigState(
        MachineStateReader? machineState,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (machineState is null && !OperatingSystem.IsWindows())
        {
            stderr.WriteLine(
                "oracle-runner " + RigStateVerb + ": the rig is a Windows machine (FS-13 §2.1); a "
                    + "font directory and a system palette are not values another OS can answer for "
                    + "it.");
            return ExitInfrastructure;
        }

        MachineStateReader reader = machineState ?? WindowsReader;

        RigMachineState state;
        try
        {
            state = reader();
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or System.Security.SecurityException)
        {
            // The same refusal ExcelOracleRig.Start makes, for the same reason: a machine whose
            // fonts or system colours cannot be read has no state to register, and a partial
            // reading recorded as though it were whole is the failure the hashes exist to catch.
            stderr.WriteLine(
                "oracle-runner " + RigStateVerb + ": the rig's machine state could not be read — "
                    + ex.Message);
            return ExitInfrastructure;
        }

        stdout.WriteLine("machine\t" + state.Machine);
        stdout.WriteLine("fontDirectory\t" + state.FontDirectory);
        stdout.WriteLine("fontListHash\t" + state.FontListHash);
        stdout.WriteLine("resolvedPaletteHash\t" + state.ResolvedPaletteHash);

        // The ten regional rows, one per line in the same TAB-separated shape and prefixed so a
        // reader copying them into docs/ops/oracle-rig.md §1 cannot confuse `regional.shortDate`
        // with a field of the machine. Printed here rather than hashed, because §1 registers the
        // VALUES: a digest would say the locale moved without saying to what, and the point of the
        // rows is that FS-02 §16.3's format ids can be read off them.
        for (int index = 0; index < OracleRegionalSettings.Fields.Length; index++)
        {
            stdout.WriteLine(
                OracleRecord.RegionalField + "." + OracleRegionalSettings.Fields[index]
                    + "\t" + state.Regional.Values[index]);
        }
        return ExitPass;
    }

    private static RigMachineState WindowsReader()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("not a Windows machine (FS-13 §2.1)");
        }

        return WindowsMachineState.Read();
    }

    private static int WritePlan(ExportPlan plan, int excluded, TextWriter stdout)
    {
        stdout.WriteLine(
            plan.BaselineDirectory + ": " + Count(plan.Queue.Count) + " to export of "
                + Count(plan.CorpusEntries) + " in the corpus.");

        foreach (ExportItem item in plan.Queue)
        {
            stdout.WriteLine("  " + item.RelativePath + " -> " + Path.GetFileName(item.PdfPath));
        }

        // An excluded entry is HRN008 or HRN005, both error-severity: `plan` reports the queue it
        // could build AND fails, rather than printing a queue that quietly left a file out.
        return excluded > 0 ? ExitGateFailure : ExitPass;
    }

    private static int Export(
        ExportPlan plan,
        int excluded,
        RigFactory? factory,
        TimeProvider clock,
        TimeSpan? turn,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (factory is null && !OperatingSystem.IsWindows())
        {
            stderr.WriteLine(
                "oracle-runner export: the rig is a Windows machine with a licensed desktop Excel "
                    + "and an interactive session (FS-13 §2.1). Use `oracle-runner " + PlanVerb
                    + "` to see the queue anywhere.");
            return ExitInfrastructure;
        }

        if (plan.Queue.Count == 0)
        {
            stdout.WriteLine(plan.BaselineDirectory + ": nothing to export.");
            return excluded > 0 ? ExitGateFailure : ExitPass;
        }

        RigFactory start = factory ?? WindowsRig;
        IOracleRig? rig = start(plan.Baseline, out string? failure);
        if (rig is null)
        {
            stderr.WriteLine(failure ?? "oracle-runner export: the rig could not be started.");

            // An HRN the rig itself raised — the build cross-check of §2.2 rule 3 — is a gate
            // failure: the machine spoke and disagreed with the pin. Anything else is a 2.
            return failure?.StartsWith("HRN", StringComparison.Ordinal) == true
                ? ExitGateFailure
                : ExitInfrastructure;
        }

        using (rig)
        {
            ExportRunResult result = ExportRun.Execute(
                plan.Queue,
                rig,
                plan.Baseline,
                clock,
                PinnedExportSettings.Timeout,
                plan.Machine,
                turn);

            foreach (HarnessDiagnostic diagnostic in result.Diagnostics)
            {
                stderr.WriteLine(diagnostic.Line);
            }

            foreach (string remark in result.Remarks)
            {
                stderr.WriteLine("oracle-runner export: " + remark);
            }

            if (result.WithoutSheetPages.Count > 0)
            {
                stderr.WriteLine(
                    "oracle-runner export: Excel gave no page count per sheet for "
                        + string.Join(", ", result.WithoutSheetPages) + ". The PDFs stand; a page count"
                        + " that differs in one sheet of these will not be named.");
            }

            int unattempted = plan.Queue.Count - result.Exported.Count - result.Failed.Count;

            stdout.WriteLine(
                plan.BaselineDirectory + ": " + Count(result.Exported.Count) + " exported, "
                    + Count(result.Failed.Count) + " failed"
                    + (unattempted == 0 ? string.Empty : ", " + Count(unattempted) + " not attempted")
                    + ", on " + (plan.Machine ?? rig.State.MachineName) + ".");

            if (result.Abandoned is { } stopped)
            {
                // Exit 2 and not 1, which is the whole point of separating them: a gate failure is
                // the corpus speaking and this is the machine. What did export stands — the PDFs
                // and sidecars are written — and the backlog will queue the rest on the next run.
                stderr.WriteLine(
                    "oracle-runner export: " + stopped + ". " + Count(unattempted)
                        + " were not attempted and nothing is recorded about them.");
                return ExitInfrastructure;
            }

            return result.Failed.Count > 0 || excluded > 0 ? ExitGateFailure : ExitPass;
        }
    }

    /// <summary>
    /// FS-13 §1.8's <c>battery-export</c>: hand every <c>ParseOk</c> handle of one run to desktop
    /// Excel, and write what happened.
    /// </summary>
    /// <remarks>
    /// <para><strong>The export loop is <see cref="ExportRun.Execute"/> unchanged.</strong> §2.2
    /// rule 1's 300 s budget, the kill-and-retry-once on a timeout, the HRN001 on a second failure
    /// and the run continuing past a bad file are all the same rules over a different queue — and
    /// they have to be, because the reason a rig session is worth protecting is the same either way.
    /// What this verb adds is the export document and the HRN021 per handle Excel declined.</para>
    /// <para><strong>A non-Windows box gets the queue and exit 2.</strong> <c>plan</c>'s dry print
    /// exists because planning is a pure function of committed inputs; exporting is not, so a run
    /// that printed the queue and exited 0 would be indistinguishable from one that exported it.
    /// Printing the queue anyway is what makes the verb readable off the rig — which is where an
    /// operator checks what a run is about to open before they walk over to the machine.</para>
    /// </remarks>
    private static int RunBatteryExport(
        RunnerInvocation invocation,
        string currentDirectory,
        RigFactory? factory,
        TimeProvider clock,
        string? machineName,
        TextWriter stdout,
        TextWriter stderr)
    {
        BatteryExportPlan.Result planned =
            BatteryExportPlan.Build(invocation, currentDirectory, machineName);

        foreach (string finding in planned.Findings)
        {
            stderr.WriteLine(finding);
        }

        if (planned.Plan is not { } plan)
        {
            return planned.ExitCode;
        }

        stdout.WriteLine(
            "battery run " + plan.RunId + ": " + Count(plan.Queue.Count) + " to export under "
                + plan.Baseline.Directory + ", "
                + Count(plan.ScreenedOut) + " screened out and never opened.");

        // Only when it happens, and it cannot happen from a ledger `--plan` wrote. A silent drop
        // would leave the line above not adding up to the ledger's length; a line printed every run
        // would be a zero nobody needs.
        if (plan.MacroExcluded > 0)
        {
            stdout.WriteLine(
                "  " + Count(plan.MacroExcluded) + " withheld as not macro-free — FS-13 §2.1 admits"
                    + " only a ledger row whose class is InScope, and this ledger was not written by"
                    + " `harness battery --plan`.");
        }

        foreach (ExportItem item in plan.Queue)
        {
            // The handle and the destination, never the workbook: FS-13 §1.8 keeps a battery file's
            // path in the ledger, and a runner log is not the ledger.
            stdout.WriteLine("  " + item.Id + " -> " + Path.GetFileName(item.PdfPath));
        }

        if (factory is null && !OperatingSystem.IsWindows())
        {
            stderr.WriteLine(
                "oracle-runner " + BatteryExportVerb + ": the rig is a Windows machine with a "
                    + "licensed desktop Excel and an interactive session (FS-13 §2.1). The queue "
                    + "above is what this run would export; nothing was exported.");
            return ExitInfrastructure;
        }

        if (plan.Queue.Count == 0)
        {
            stdout.WriteLine(plan.RunId + ": nothing to export.");
            return ExitPass;
        }

        RigFactory start = factory ?? WindowsRig;
        IOracleRig? rig = start(plan.Baseline, out string? failure);
        if (rig is null)
        {
            stderr.WriteLine(failure ?? "oracle-runner " + BatteryExportVerb + ": the rig could not be started.");
            return failure?.StartsWith("HRN", StringComparison.Ordinal) == true
                ? ExitGateFailure
                : ExitInfrastructure;
        }

        ExportRunResult result;
        using (rig)
        {
            result = ExportRun.Execute(
                plan.Queue,
                rig,
                plan.Baseline,
                clock,
                PinnedExportSettings.Timeout);
        }

        foreach (HarnessDiagnostic diagnostic in result.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        var refused = new HashSet<string>(result.Failed, StringComparer.Ordinal);
        foreach (string handle in plan.Queue.Select(item => item.Id).Where(refused.Contains))
        {
            // HRN021 beside the runner's own HRN001, and warn rather than error: §1.8's population
            // is arbitrary third-party input, so a file Excel declines is one row of the denominator
            // and not a defect in anything this repository owns. The reason is the runner's, on one
            // line, and never the workbook's path.
            stderr.WriteLine(Hrn.BatteryNotOpened(handle, Reason(result, handle)).Line);
        }

        // Exported ∪ Failed, and every other handle is one the run never reached. No HRN021 is
        // written for those and they are not in `refused`: §1.8 defines that code as Excel declining
        // a file, and a run that stopped declined nothing. Deriving the set here rather than
        // carrying it is what keeps the two lists the only record of what was attempted.
        var attempted = new HashSet<string>(result.Exported, StringComparer.Ordinal);
        attempted.UnionWith(result.Failed);

        var document = new BatteryExportDocument(
            BatteryDocuments.SchemaVersion,
            plan.RunId,
            plan.Baseline.Directory,
            result.Exported.Count,
            result.Failed.Count,
            result.Diagnostics.Count(
                diagnostic => string.Equals(
                    diagnostic.Code.Id,
                    Hrn.OracleExportFailed.Id,
                    StringComparison.Ordinal)),
            result.Abandoned,
            [
                .. plan.Queue.Select(item => new BatteryExportRow(
                    item.Id,
                    !attempted.Contains(item.Id) ? BatteryExport.NotAttempted
                        : refused.Contains(item.Id) ? BatteryExport.Refused
                        : BatteryExport.Opened,
                    refused.Contains(item.Id) ? Reason(result, item.Id) : null)),
            ]);

        HarnessReports.Write(
            IsolationPolicy.Public,
            Path.Combine(plan.RunDirectory, BatteryDocuments.ExportFileName),
            BatteryDocuments.Render(document));

        int unattempted = plan.Queue.Count - attempted.Count;

        stdout.WriteLine(
            plan.RunId + ": " + Count(document.Opened) + " exported, " + Count(document.Refused)
                + " not opened"
                + (document.Abandoned is null ? string.Empty : ", " + Count(unattempted) + " not attempted")
                + ".");

        if (document.Abandoned is { } stopped)
        {
            // Exit 2, and it is the signal this verb did not have: `refused > 0` is exit 1 on a
            // healthy run with one declined file, so a run that died had no code of its own to
            // exit with. The document says the same thing in writing, because an exit code is gone
            // the moment the shell scrolls and `--aggregate` reads the document (FS-13 §1.8).
            stderr.WriteLine(
                "oracle-runner " + BatteryExportVerb + ": " + stopped + ". " + Count(unattempted)
                    + " were not attempted and nothing is recorded about them; this run cannot be"
                    + " aggregated.");
            return ExitInfrastructure;
        }

        return document.Refused > 0 ? ExitGateFailure : ExitPass;
    }

    /// <summary>What the runner recorded about one handle it could not export.</summary>
    /// <remarks>
    /// Paired by position rather than by reading the handle out of the message.
    /// <see cref="ExportRun.Execute"/> appends to <see cref="ExportRunResult.Failed"/> and to
    /// <see cref="ExportRunResult.Diagnostics"/> together, once per item it could not export, so the
    /// two lists are parallel by construction — and a reason matched out of message text would be a
    /// second parser of a template that exists to be read by people.
    /// </remarks>
    private static string Reason(ExportRunResult result, string handle)
    {
        int index = -1;
        for (int candidate = 0; candidate < result.Failed.Count; candidate++)
        {
            if (string.Equals(result.Failed[candidate], handle, StringComparison.Ordinal))
            {
                index = candidate;
                break;
            }
        }

        return index >= 0 && index < result.Diagnostics.Count
            ? result.Diagnostics[index].Message
            : "the rig recorded no reason";
    }

    private static IOracleRig? WindowsRig(OracleBaseline pin, out string? failure)
    {
        if (!OperatingSystem.IsWindows())
        {
            failure = "oracle-runner export: not a Windows machine (FS-13 §2.1).";
            return null;
        }

        return ExcelOracleRig.Start(pin, out failure);
    }

    private static string Count(int items) =>
        items == 1 ? "1 file" : items.ToString(CultureInfo.InvariantCulture) + " files";

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: oracle-runner <verb> [options]");
        writer.WriteLine();
        writer.WriteLine("Verbs:");
        writer.WriteLine("  oracle-runner " + PlanVerb);
        writer.WriteLine(
            "      Which corpus files lack an oracle under the pinned build (FS-13 §2.2). No Excel;");
        writer.WriteLine("      runs on any operating system.");
        writer.WriteLine("  oracle-runner " + ExportVerb);
        writer.WriteLine(
            "      Export them through desktop Excel with the FS-13 §2.2 pinned settings. Windows,");
        writer.WriteLine("      a licensed Excel and an interactive session only (FS-13 §2.1).");
        writer.WriteLine("  oracle-runner " + RigStateVerb);
        writer.WriteLine(
            "      Print this machine's name, font directory and the two hashes every oracle.json");
        writer.WriteLine(
            "      carries — the values docs/ops/oracle-rig.md §1 registers. Windows, no Excel, and");
        writer.WriteLine("      no repo: it is run before the config pins a build.");
        writer.WriteLine("  oracle-runner " + BatteryExportVerb + " " + RunnerCommandLine.RunOption + " <id>");
        writer.WriteLine(
            "      Export the ParseOk handles of one FS-13 §1.8 battery run. Windows, a licensed");
        writer.WriteLine(
            "      Excel and the registered confidential machine only; prints the queue anywhere.");
        writer.WriteLine();
        writer.WriteLine("Options, " + PlanVerb + " and " + ExportVerb + " only:");
        writer.WriteLine(
            "  " + RunnerCommandLine.BuildOption + " <b>       the <build>-<channelCode> of FS-13 §2.3;"
                + " default the config pin");
        writer.WriteLine(
            "  " + RunnerCommandLine.CorpusOption + " <dir>    the corpus root; default paths.corpus from "
                + RepoLocator.ConfigRelativePath);
        writer.WriteLine(
            "  " + RunnerCommandLine.RepoRootOption + " <dir> the repo root; default the nearest ancestor with "
                + RepoLocator.Marker + " (every verb but " + RigStateVerb + ")");
        writer.WriteLine();
        writer.WriteLine("Options, " + ExportVerb + " only:");
        writer.WriteLine(
            "  " + RunnerCommandLine.MinutesOption + " <n>     take no further file after n minutes;"
                + " the next run exports the rest");
        writer.WriteLine();
        writer.WriteLine("Options, " + BatteryExportVerb + " only:");
        writer.WriteLine(
            "  " + RunnerCommandLine.RunOption + " <id>         the FS-13 §1.8 run id"
                + " `harness battery --plan` minted");
        writer.WriteLine();
        writer.WriteLine("Exit codes (FS-13 §4.2): 0 pass, 1 gate failure, 2 infrastructure error.");
        writer.WriteLine("Contract: tests/Rendlio.Harness.OracleRunner/README.md.");
    }
}
