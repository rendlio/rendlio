using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// FS-13 §1.8's export queue: which handles of one battery run desktop Excel is to be handed, and
/// where each export goes.
/// </summary>
/// <param name="RunId">The run id — everything of one run is keyed on it.</param>
/// <param name="RunDirectory">Absolute path of <c>&lt;store&gt;/battery/&lt;runId&gt;/</c>.</param>
/// <param name="Baseline">The §2.3 build and channel these exports are attributed to.</param>
/// <param name="Queue">The items, in handle order.</param>
/// <param name="ScreenedOut">
/// How many sampled handles the FS-12 §5 screen refused, and which therefore never reach the rig.
/// Carried so the verdict can say what it did <em>not</em> hand over: §2.1's amendment admits this
/// population to the rig only for files that parsed cleanly, so the number is a condition being met
/// rather than a statistic.
/// </param>
/// <param name="MacroExcluded">
/// How many ledger rows were withheld by the other of §2.1's two ledger-recorded conditions — a
/// class other than <c>InScope</c>, which is a macro-enabled package or something that is not a
/// spreadsheet package at all.
/// <para>Along the happy path this is always zero, because <c>harness battery --plan</c> samples
/// from the in-scope set and writes <c>InScope</c> into every row it mints. It is counted rather
/// than dropped so the printed verdict adds up: without it a four-row ledger reads as "2 to export,
/// 1 screened out" and a reader cannot tell where the fourth went. A non-zero value here means the
/// ledger disagrees with the rule that minted it — hand-edited, or written by another build.</para>
/// </param>
internal sealed record BatteryExportPlan(
    string RunId,
    string RunDirectory,
    OracleBaseline Baseline,
    IReadOnlyList<ExportItem> Queue,
    int ScreenedOut,
    int MacroExcluded)
{
    /// <summary>What one attempt to build a battery export plan produced.</summary>
    /// <param name="Plan">The plan, or null.</param>
    /// <param name="Findings">Lines for stderr — the reason there is no plan, or a mode notice.</param>
    /// <param name="ExitCode">The code to exit with when <paramref name="Plan"/> is null.</param>
    internal sealed record Result(BatteryExportPlan? Plan, IReadOnlyList<string> Findings, int ExitCode);

    /// <summary>
    /// Resolves the repo, the config, the store, the pinned baseline, the run's ledger and the queue.
    /// </summary>
    /// <param name="invocation">The parsed command line.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <param name="machineName">
    /// This machine's name, for FS-13 §1.6's mode decision, or null to resolve in public mode
    /// whatever machine this is — the arrangement <c>Program.Run</c>'s own parameter describes. A
    /// battery export has no public mode: with no store there is nothing to read and nowhere to
    /// write, which is the third refusal below.
    /// </param>
    /// <returns>The plan, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the machine name is null.</exception>
    /// <remarks>
    /// <para>Built before the rig is started, for <see cref="ExportPlan"/>'s reason: starting Excel
    /// takes seconds, holds an interactive session and has to be reaped, so every reason an
    /// invocation cannot proceed is found first and costs nothing.</para>
    /// <para><strong>Only a <c>ParseOk</c> handle is queued, and that is the rig-safety condition
    /// rather than a filter.</strong> <c>docs/ops/oracle-rig.md</c> §2 rule 10 forbids the rig to
    /// open fuzz, zoo or hostile files; FS-13 §2.1's amendment of 2026-12-02 admits exactly this
    /// population on three conditions, two of which — macro-free by container inspection, and
    /// <c>ParseOk</c> under FS-12 §5's default limits — are recorded in the ledger by
    /// <c>harness battery --plan</c>. This is where they are enforced: a handle whose ledger row says
    /// anything else is never handed to Excel, on any machine. The third condition is §2.2's pinned
    /// <c>AutomationSecurity</c>, which every export on this runner already carries.</para>
    /// <para><strong>The workbook is found through the plan's own <c>dir</c>.</strong> The ledger
    /// records a relative path and the plan records the root it is relative to, resolved once when
    /// the run was minted — so the runner reads the population from where the plan says it was,
    /// rather than from a working directory it cannot assume.</para>
    /// </remarks>
    internal static Result Build(
        RunnerInvocation invocation,
        string currentDirectory,
        string? machineName = null)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        if (invocation.Run is not { } runId)
        {
            return Failed(
                "usage: '" + Program.BatteryExportVerb + "' requires "
                    + RunnerCommandLine.RunOption + " — FS-13 §1.8 keys everything of one battery"
                    + " run on its run id.");
        }

        string? repoRoot = invocation.RepoRootOverride is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(invocation.RepoRootOverride);
        if (repoRoot is null || !Directory.Exists(repoRoot))
        {
            return Failed(
                "oracle-runner: could not locate the repo root (no " + RepoLocator.Marker + " above "
                    + (invocation.RepoRootOverride ?? currentDirectory) + ") — pass "
                    + RunnerCommandLine.RepoRootOption);
        }

        HarnessConfigReader.Result config = HarnessConfigReader.Load(repoRoot);
        if (config.Config is null)
        {
            return new Result(
                null,
                [.. config.Findings.Select(finding => "oracle-runner: " + finding)],
                Program.ExitInfrastructure);
        }

        ConfidentialRunnerMode.Resolution mode = ConfidentialRunnerMode.Resolve(
            config.Config.ConfidentialRunner,
            machineName,
            "oracle-runner");
        if (mode.Policy is not { } policy)
        {
            return Failed(mode.Error!);
        }

        if (policy.Store is not { } store)
        {
            return Failed(
                "oracle-runner " + Program.BatteryExportVerb + ": FS-13 §1.8 runs only on the"
                    + " registered confidential machine — its population has no redistribution"
                    + " licence, and every artefact of a run lives under the store. This machine is"
                    + " not it (" + ConfidentialRunnerMode.RecordPath + ").");
        }

        if (config.Config.Oracle.Baseline is not { } baseline)
        {
            return Failed(
                "oracle-runner " + Program.BatteryExportVerb + ": " + RepoLocator.ConfigRelativePath
                    + " pins no oracle build, so there is no tree to export into. FS-13 §2.1"
                    + " registers the rig in docs/ops/oracle-rig.md and §2.3 copies its build and"
                    + " channel into the config.");
        }

        string directory = BatteryRunPaths.Root(store, runId);
        string ledgerPath = Path.Combine(directory, BatteryLedger.FileName);
        string planPath = Path.Combine(directory, BatteryDocuments.PlanFileName);

        if (!File.Exists(ledgerPath) || !File.Exists(planPath))
        {
            return Failed(
                "oracle-runner " + Program.BatteryExportVerb + ": run '" + runId + "' has no "
                    + BatteryLedger.FileName + " and " + BatteryDocuments.PlanFileName
                    + " under the store. `harness battery --plan` mints the run id, the ledger and"
                    + " the plan; this verb exports what they name.");
        }

        if (!BatteryLedger.TryRead(
                File.ReadAllText(ledgerPath),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason))
        {
            return new Result(
                null,
                [Hrn.Sidecar(BatteryLedger.FileName, reason!).Line],
                Program.ExitGateFailure);
        }

        if (BatteryDocuments.ReadPlan(File.ReadAllText(planPath)) is not { } plan)
        {
            return new Result(
                null,
                [Hrn.Sidecar(BatteryDocuments.PlanFileName, "is not a plan document").Line],
                Program.ExitGateFailure);
        }

        string oracleTree = BatteryRunPaths.Oracle(directory);
        string root = plan.Dir.Replace('/', Path.DirectorySeparatorChar);

        // BOTH ledger-recorded conditions, and the class is not the redundant one it looks like.
        // `--plan` samples from the in-scope set and writes `InScope` into every row it mints, so
        // along the happy path a `ParseOk` row is already macro-free and this second clause never
        // fires. It is here because the ledger is a hand-readable TSV under the store that §1.8
        // invites an operator to read, that an operator can edit, and that an earlier or later
        // build could have written — and because `ParseOk` is exactly what a macro-enabled package
        // carries: `HostileFileScreen` reads OOXML parts, not the VBA project, so it has no opinion
        // about `xl/vbaProject.bin`. Reading the class back and not consulting it would leave
        // FS-13 §2.1's "all checked before Excel is started" true of the plan rather than of the
        // queue, which is the boundary that sentence names.
        var queue = new List<ExportItem>();
        foreach (BatteryLedgerRow row in rows!.Where(
            row => row.ParsedCleanly && row.Class == BatteryFileClass.InScope))
        {
            queue.Add(new ExportItem(
                row.Handle,

                // The handle stands where a corpus entry's `<tier>/<id>` relative path stands, and it
                // is the only thing about a battery file this runner ever prints: §1.8 gives the
                // population no ids, and the workbook's own path is an identity the ledger keeps and
                // the diagnostics do not.
                row.Handle,
                Path.Combine(root, row.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                Path.Combine(oracleTree, row.Handle + OracleRecord.PdfSuffix),
                Path.Combine(oracleTree, row.Handle + OracleRecord.FileSuffix)));
        }

        var findings = new List<string>();
        if (mode.Notice is { } notice)
        {
            findings.Add(notice);
        }

        return new Result(
            new BatteryExportPlan(
                runId,
                directory,
                baseline,
                queue,
                rows!.Count(row => !row.ParsedCleanly),
                rows!.Count(row => row.ParsedCleanly && row.Class != BatteryFileClass.InScope)),
            findings,
            Program.ExitPass);
    }

    private static Result Failed(string finding) =>
        new(null, [finding], Program.ExitInfrastructure);
}
