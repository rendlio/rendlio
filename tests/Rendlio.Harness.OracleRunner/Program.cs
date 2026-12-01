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
            _ => Export(plan, planned.Excluded, rig, clock, stdout, stderr),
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
                PinnedExportSettings.Timeout);

            foreach (HarnessDiagnostic diagnostic in result.Diagnostics)
            {
                stderr.WriteLine(diagnostic.Line);
            }

            stdout.WriteLine(
                plan.BaselineDirectory + ": " + Count(result.Exported.Count) + " exported, "
                    + Count(result.Failed.Count) + " failed, on " + rig.State.MachineName + ".");

            return result.Failed.Count > 0 || excluded > 0 ? ExitGateFailure : ExitPass;
        }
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
                + RepoLocator.Marker);
        writer.WriteLine();
        writer.WriteLine("Exit codes (FS-13 §4.2): 0 pass, 1 gate failure, 2 infrastructure error.");
        writer.WriteLine("Contract: tests/Rendlio.Harness.OracleRunner/README.md.");
    }
}
