using System.Globalization;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner;

/// <summary>One parsed <c>oracle-runner</c> command line.</summary>
/// <param name="Verb"><see cref="Program.PlanVerb"/> or <see cref="Program.ExportVerb"/>.</param>
/// <param name="Build">The <c>&lt;build&gt;-&lt;channelCode&gt;</c> override, or null for the pin.</param>
/// <param name="CorpusOverride">The corpus root, or null for <c>paths.corpus</c>.</param>
/// <param name="RepoRootOverride">The repo root, or null to walk up for <c>rendlio.sln</c>.</param>
/// <param name="Run">
/// The FS-13 §1.8 run id <see cref="Program.BatteryExportVerb"/> exports — required there, refused
/// everywhere else.
/// </param>
/// <param name="Turn">How long <see cref="Program.ExportVerb"/> goes on taking files, or null for the whole queue.</param>
internal sealed record RunnerInvocation(
    string Verb,
    string? Build,
    string? CorpusOverride,
    string? RepoRootOverride,
    string? Run = null,
    TimeSpan? Turn = null);

/// <summary>
/// Parses <c>oracle-runner &lt;verb&gt; [options]</c>.
/// </summary>
/// <remarks>
/// Four verbs and four options, so this is written out rather than driven from a table the way
/// <c>harness</c>'s is: that parser exists because FS-13 §7 fixes twelve verbs with per-verb options
/// and the grammar had to be settled once as data. Here the grammar is a handful of lines, and a
/// table would be indirection with nothing to hold.
/// </remarks>
internal static class RunnerCommandLine
{
    /// <summary>The <c>&lt;build&gt;-&lt;channelCode&gt;</c> override — FS-13 §7's spelling.</summary>
    internal const string BuildOption = "--build";

    /// <summary>The corpus-root override.</summary>
    internal const string CorpusOption = "--corpus";

    /// <summary>The repo-root override.</summary>
    internal const string RepoRootOption = "--repo-root";

    /// <summary>The FS-13 §1.8 run id a battery export reads its ledger and its plan from.</summary>
    internal const string RunOption = "--run";

    /// <summary>
    /// How long an export goes on taking files. One Excel serves everybody on the machine, in turns
    /// of a few minutes, so a long queue is exported in several runs.
    /// </summary>
    internal const string MinutesOption = "--minutes";

    /// <summary>Parses a command line.</summary>
    /// <param name="args">The arguments, verb first.</param>
    /// <param name="invocation">The parsed command line, or null.</param>
    /// <param name="usageError">One line naming what is wrong, or null.</param>
    /// <returns><see langword="true"/> when the line parses.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    internal static bool TryParse(string[] args, out RunnerInvocation? invocation, out string? usageError)
    {
        ArgumentNullException.ThrowIfNull(args);

        invocation = null;
        usageError = null;

        if (args.Length == 0)
        {
            usageError = "usage: no verb given";
            return false;
        }

        string verb = args[0];
        if (verb != Program.PlanVerb
            && verb != Program.ExportVerb
            && verb != Program.RigStateVerb
            && verb != Program.BatteryExportVerb)
        {
            usageError = "usage: unknown verb '" + verb + "' — oracle-runner takes "
                + string.Join(
                    ", ",
                    Program.PlanVerb,
                    Program.ExportVerb,
                    Program.RigStateVerb,
                    Program.BatteryExportVerb);
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 1; index < args.Length; index++)
        {
            string option = args[index];

            // rig-state reads the machine, not the repo — it is run at commissioning before the
            // config pins anything. Accepting --build there and ignoring it would answer an operator
            // who thinks they scoped the reading, and the reading has no scope to give.
            if (string.Equals(verb, Program.RigStateVerb, StringComparison.Ordinal))
            {
                usageError = "usage: '" + Program.RigStateVerb + "' takes no option '" + option
                    + "' — it reads this machine, not a corpus";
                return false;
            }

            if (option != BuildOption && option != CorpusOption && option != RepoRootOption
                && option != RunOption && option != MinutesOption)
            {
                usageError = "usage: unknown option '" + option + "'";
                return false;
            }

            // FS-13 §1.8's population is not a corpus and its run id is not a build, so the two
            // vocabularies are kept apart here rather than ignored downstream: a line that mixed
            // them is answered as the usage error it is, instead of planning something else.
            bool battery = string.Equals(verb, Program.BatteryExportVerb, StringComparison.Ordinal);
            bool permitted = option == RepoRootOption
                || (battery
                    ? option == RunOption
                    : option == BuildOption || option == CorpusOption
                        || (option == MinutesOption
                            && string.Equals(verb, Program.ExportVerb, StringComparison.Ordinal)));

            if (!permitted)
            {
                usageError = "usage: '" + verb + "' takes no option '" + option + "' — "
                    + (battery
                        ? RunOption + " and " + RepoRootOption + " only, because FS-13 §1.8's"
                            + " population is neither a corpus nor a tier"
                        : option == MinutesOption
                            ? MinutesOption + " belongs to '" + Program.ExportVerb + "'"
                            : RunOption + " belongs to '" + Program.BatteryExportVerb + "'");
                return false;
            }

            if (values.ContainsKey(option))
            {
                usageError = "usage: " + option + " was given twice";
                return false;
            }

            if (index + 1 >= args.Length)
            {
                usageError = "usage: " + option + " requires a value";
                return false;
            }

            string value = args[++index];
            if (value.StartsWith("--", StringComparison.Ordinal))
            {
                // Catches `--build --corpus x`, which would otherwise plan against a build called
                // "--corpus" and report every file as queued.
                usageError = "usage: " + option + " requires a value, but the next argument is '"
                    + value + "'";
                return false;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                usageError = "usage: " + option + " was given an empty value";
                return false;
            }

            values[option] = value;
        }

        TimeSpan? turn = null;
        if (values.TryGetValue(MinutesOption, out string? minutes))
        {
            if (!int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out int whole)
                || whole < 1)
            {
                usageError = "usage: " + MinutesOption + " takes a whole number of minutes, not '"
                    + minutes + "'";
                return false;
            }

            turn = TimeSpan.FromMinutes(whole);
        }

        invocation = new RunnerInvocation(
            verb,
            values.GetValueOrDefault(BuildOption),
            values.GetValueOrDefault(CorpusOption),
            values.GetValueOrDefault(RepoRootOption),
            values.GetValueOrDefault(RunOption),
            turn);
        return true;
    }
}

/// <summary>
/// Everything one <c>oracle-runner</c> invocation needs, resolved from the repo before any Excel is
/// started: the §2.3 baseline, the queue, and where each export goes.
/// </summary>
/// <param name="Baseline">The build and channel these exports are attributed to.</param>
/// <param name="Tree">
/// Absolute path of the PUBLIC tier's <c>&lt;oracle&gt;/&lt;build&gt;-&lt;channelCode&gt;/</c>. A
/// store entry's own destination is <see cref="ExportItem.PdfPath"/>'s and hangs off the store
/// instead (FS-13 <c>OPEN-16</c>), so this is one of the trees a plan may write into and not
/// necessarily the only one.
/// </param>
/// <param name="BaselineDirectory">
/// Every tree the queue is written into and no other, named the way a diagnostic names them: the
/// public one, the store's, or both — whichever the queue is actually bound for. An empty queue
/// names the public tree, being the one case that places no item anywhere.
/// </param>
/// <param name="CorpusEntries">How many entries the corpus holds, so a queue of zero is legible.</param>
/// <param name="Queue">The files to export, in corpus order.</param>
/// <param name="Machine">The name the sidecars carry for the machine, or null for the computer's own.</param>
/// <remarks>
/// Built before the rig is started, and that ordering is the point: starting Excel takes seconds,
/// holds an interactive session and has to be reaped, so every reason an invocation cannot proceed —
/// no corpus, no pin, the wrong build, a confidential file in the tier — is found first and costs
/// nothing.
/// </remarks>
internal sealed record ExportPlan(
    OracleBaseline Baseline,
    string Tree,
    string BaselineDirectory,
    int CorpusEntries,
    IReadOnlyList<ExportItem> Queue,
    string? Machine = null)
{
    /// <summary>What one attempt to build a plan produced.</summary>
    /// <param name="Plan">The plan, or null.</param>
    /// <param name="Findings">Lines for stderr — HRN diagnostics, or the reason there is no plan.</param>
    /// <param name="Excluded">
    /// How many backlog entries an error-severity finding kept out of the queue: a confidential
    /// entry under HRN008 (FS-13 §1.6), or an entry with no one workbook under HRN005 (§1.2, and
    /// OPEN-9 for the mirror case). Carried separately from the queue because they are the run's
    /// verdict without being any of its work — §1.3 gives an excluded entry a failing run, and a
    /// queue is not somewhere a failure can be seen.
    /// </param>
    /// <param name="ExitCode">The code to exit with when <paramref name="Plan"/> is null.</param>
    internal sealed record Result(
        ExportPlan? Plan,
        IReadOnlyList<string> Findings,
        int Excluded,
        int ExitCode);

    /// <summary>
    /// Resolves the repo, the config, the baseline and the queue.
    /// </summary>
    /// <param name="invocation">The parsed command line.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <param name="machineName">
    /// This machine's name, for FS-13 §1.6's mode decision, or null to plan in public mode whatever
    /// machine this is — the arrangement <c>Program.Run</c>'s own parameter describes.
    /// </param>
    /// <returns>The plan, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the machine name is null.</exception>
    internal static Result Build(
        RunnerInvocation invocation,
        string currentDirectory,
        string? machineName = null)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(currentDirectory);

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
                0,
                Program.ExitInfrastructure);
        }

        // FS-13 §1.6's mode, resolved before the pin and before the corpus: which trees this run may
        // read and write is decided once, by the machine it is on, and a plan built without the
        // answer would be a plan over one tier.
        ConfidentialRunnerMode.Resolution mode = ConfidentialRunnerMode.Resolve(
            config.Config.ConfidentialRunner,
            machineName,
            "oracle-runner");
        if (mode.Policy is not { } policy)
        {
            return Failed(mode.Error!);
        }

        OracleBaseline? pinned = config.Config.Oracle.Baseline;
        if (pinned is null)
        {
            return Failed(
                "oracle-runner: " + RepoLocator.ConfigRelativePath + " pins no oracle build, so there"
                    + " is no tree to export into. FS-13 §2.1 registers the rig in"
                    + " docs/ops/oracle-rig.md and §2.3 copies its build and channel into the config.");
        }

        OracleBaseline target = pinned;
        string? unpinned = null;
        if (invocation.Build is not null)
        {
            if (!OracleBaseline.TryParse(invocation.Build, out OracleBaseline? requested))
            {
                return Failed(
                    "oracle-runner: " + RunnerCommandLine.BuildOption + " '" + invocation.Build
                        + "' is not a <build>-<channelCode> (FS-13 §2.3), e.g. 16.0.19029.20144-MEC.");
            }

            if (requested != pinned)
            {
                // §2.4 step 2: a new build's tree is made while the pin still names the old one, and
                // the pin moves after the two have been compared. So a build named on the command
                // line is exported into its own tree, and the run says that nothing is scored
                // against it yet.
                target = requested!;
                unpinned = "oracle-runner: exporting under " + target.Directory + ", which is not the"
                    + " pinned build. Scores stay with " + pinned.Directory + " until the pin moves"
                    + " (FS-13 §2.4).";
            }
        }

        var roots = TierRoots.Resolve(
            repoRoot,
            config.Config,
            invocation.CorpusOverride,
            policy);

        if (!roots.Exists)
        {
            return Failed(
                "oracle-runner: no corpus at '" + roots.CorpusName + "'"
                    + (roots.StoreCorpusName is { } store ? " and none at '" + store + "'" : string.Empty)
                    + ". The corpus is not in this repo (FS-13 §1.1); fetch it or pass "
                    + RunnerCommandLine.CorpusOption + ".");
        }

        CorpusScanner.Result scanned = roots.Scan();
        if (scanned.Entries.Count == 0)
        {
            // A run that looked at nothing must not report that nothing is outstanding: an empty
            // corpus and a fully-exported one print the same reassuring line.
            return Failed(
                "oracle-runner: '" + roots.CorpusName + "' holds no "
                    + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                    + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so no export queue"
                    + " could be built.");
        }

        string tree = Path.Combine(roots.Oracle, target.Directory);

        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(scanned.Entries, target, roots.OracleFor);

        var findings = new List<string>();
        var queue = new List<ExportItem>();
        int excluded = 0;
        int declined = 0;
        if (unpinned is not null)
        {
            findings.Add(unpinned);
        }

        // Which trees the queue below is actually bound for. Both are tracked as the queue is built
        // rather than asked of the roots afterwards, because the header they decide is a claim about
        // the items that were queued and not about the trees this run could have written into — and
        // that rule has two directions: a run whose queue is entirely the store's writes nothing
        // into `tree` either.
        bool queuedIntoStore = false;
        bool queuedIntoCheckout = false;

        if (mode.Notice is { } notice)
        {
            // First of the findings, so it is the first thing on stderr: a log has to say which world
            // a queue was built in before it lists what is in it.
            findings.Add(notice);
        }

        // The workbook file name is the entry's own: FS-13 §1.2 writes workbook.xlsx and §2.2 rule 2
        // writes workbook.xlsm, and the runner has to open the one that is there. Resolved from the
        // scan rather than assumed, so a macro-enabled entry is exported rather than reported missing.
        //
        // Indexed, not probed: OracleBacklog.Compute returns one row per scanned entry carrying that
        // entry's own RelativePath, so every backlog row has a location here. A TryGetValue with a
        // fallback would be a branch no input can reach, standing where the two states below are.
        //
        // The entry itself is indexed rather than only its workbook, because the tree an export goes
        // into is the entry's tier's — the store's for a store entry, `paths.oracle` for everything
        // else — and that is a question about the entry.
        var found = scanned.Entries.ToDictionary(
            entry => entry.RelativePath,
            StringComparer.Ordinal);

        foreach (OracleBacklogEntry entry in backlog)
        {
            CorpusEntry scannedEntry = found[entry.RelativePath];
            WorkbookLocation located = scannedEntry.LocateWorkbook();

            switch (entry.State)
            {
                case OracleState.Refused:
                    findings.Add(Hrn.ConfidentialBreach(entry.Id).Line);
                    excluded++;
                    break;

                case OracleState.Queued:
                    if (located.Path is null)
                    {
                        // Neither spelling, or both of them; §1.2 gives an entry exactly one
                        // workbook. Excluded rather than resolved to §1.2's .xlsx spelling, because
                        // in the both-present state that file EXISTS: a fallback would open it, and
                        // ExportRun would write a PDF and an OracleRecord under an id whose sidecar
                        // records one sha256 for bytes nobody chose, with nothing said. §1.2 calls
                        // that outcome by name — "a run that picked one would score a file nobody
                        // chose" — and this is the verb that has to refuse it: `oracle-export`
                        // documents that it does not validate, and docs/ops/oracle-rig.md §7 runs
                        // plan then export with no validate between them, so a refusal that waits
                        // for a different verb is not a refusal.
                        findings.Add(Hrn.Sidecar(entry.RelativePath, NoSingleWorkbook(located)).Line);
                        excluded++;
                    }
                    else
                    {
                        // The tree this entry's own tier exports into. Identical to `tree` for every
                        // public entry and for every run off the registered machine, and the store's
                        // for an entry the store holds — FS-13 OPEN-16's answer, keyed exactly like
                        // the public tree so one reader finds either.
                        string destination =
                            Path.Combine(roots.OracleFor(scannedEntry), target.Directory);

                        if (File.Exists(Path.Combine(destination, entry.Id + OracleRecord.RefusedSuffix)))
                        {
                            // Excel has answered about these bytes under this build, and the answer
                            // was no. Asking again would cost every run the same minutes for it.
                            declined++;
                            break;
                        }

                        if (ExportConditions.PrintsPrivateFolder(
                            located.Path,
                            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
                        {
                            findings.Add(
                                "oracle-runner: " + entry.Id + " prints the folder it lies in, and that is"
                                    + " inside a user's profile. Export it from a neutral folder with "
                                    + RunnerCommandLine.CorpusOption + " (FS-13 §2.2 rule 7).");
                            excluded++;
                            break;
                        }

                        queuedIntoStore |= scannedEntry.InStore;
                        queuedIntoCheckout |= !scannedEntry.InStore;

                        queue.Add(new ExportItem(
                            entry.Id,
                            entry.RelativePath,
                            located.Path,
                            Path.Combine(destination, entry.Id + OracleRecord.PdfSuffix),
                            Path.Combine(destination, entry.Id + OracleRecord.FileSuffix)));
                    }

                    break;

                case OracleState.Exported:
                default:
                    break;
            }
        }

        if (declined > 0)
        {
            findings.Add(
                "oracle-runner: " + declined.ToString(CultureInfo.InvariantCulture)
                    + " not queued: Excel declined them before, and the reason is in the "
                    + OracleRecord.RefusedSuffix + " beside the exports. Delete one to ask again.");
        }

        // Every tree the queue above goes into, and no other. `tree` is `paths.oracle`'s and is
        // resolved once for the run; a store entry's destination is the store's own oracle root
        // (FS-13 OPEN-16), so on the registered machine a header naming only the first would print a
        // checkout path above items bound for the store. Related to `harness export-benchmarks`
        // naming both run roots when it walked both, and to `Program.Tiers` naming both corpus
        // roots: a diagnostic is a claim about what was searched or written.
        //
        // Both of those precedents name the public root unconditionally, and this one does not —
        // the difference is the verb. A refusal describes what was SEARCHED, and both trees
        // genuinely were; this header describes what is to be WRITTEN, and `WritePlan` prints its
        // item lines as file names with no tree in them, so the header is the only destination claim
        // the verb makes. Naming `paths.oracle` above a queue that is entirely the store's would be
        // this item's own defect with its two halves swapped.
        //
        // `InStore` is only ever true when a store was resolved — CorpusScanner sets the flag in
        // exactly one place, under `storeCorpusRoot is not null` — so the suppression is that scan
        // invariant restated, as `TierRoots.OracleFor` restates it.
        string publicTree = RepoLocator.Display(repoRoot, tree);
        string baselineDirectory;
        if (!queuedIntoStore)
        {
            // Public mode, every run off the registered machine — and the empty queue, which is the
            // one case here that is not a destination claim at all: `nothing to export` places no
            // item anywhere, and the run is still the one attributed to <build>-<channelCode> under
            // `paths.oracle`, which is the tree an operator would look in for what is already there.
            baselineDirectory = publicTree;
        }
        else
        {
            string storeTree = roots.StoreOracleName! + "/" + target.Directory;
            baselineDirectory = queuedIntoCheckout ? publicTree + " and " + storeTree : storeTree;
        }

        return new Result(
            new ExportPlan(
                target,
                tree,
                baselineDirectory,
                backlog.Count,
                queue,
                config.Config.Oracle.Machine),
            findings,
            excluded,
            Program.ExitPass);
    }

    /// <summary>
    /// Why an entry has no one workbook to export — §1.2's two failure states told apart, so the
    /// diagnostic names the one that happened rather than the pair it belongs to.
    /// </summary>
    /// <param name="located">A location whose <see cref="WorkbookLocation.Path"/> is null.</param>
    /// <returns>The reason clause, for <see cref="Hrn.Sidecar"/>.</returns>
    private static string NoSingleWorkbook(WorkbookLocation located) =>
        located.Missing
            ? "neither " + CorpusScanner.WorkbookFileNameList
                + " is there, so there is nothing to export (FS-13 OPEN-9)"
            : "the entry holds both " + CorpusScanner.WorkbookFileNameList
                + ", so no one file is the workbook to export (FS-13 §1.2)";

    private static Result Failed(string finding) =>
        new(null, [finding], 0, Program.ExitInfrastructure);
}
