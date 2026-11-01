using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner;

/// <summary>One parsed <c>oracle-runner</c> command line.</summary>
/// <param name="Verb"><see cref="Program.PlanVerb"/> or <see cref="Program.ExportVerb"/>.</param>
/// <param name="Build">The <c>&lt;build&gt;-&lt;channelCode&gt;</c> override, or null for the pin.</param>
/// <param name="CorpusOverride">The corpus root, or null for <c>paths.corpus</c>.</param>
/// <param name="RepoRootOverride">The repo root, or null to walk up for <c>rendlio.sln</c>.</param>
internal sealed record RunnerInvocation(
    string Verb,
    string? Build,
    string? CorpusOverride,
    string? RepoRootOverride);

/// <summary>
/// Parses <c>oracle-runner &lt;verb&gt; [options]</c>.
/// </summary>
/// <remarks>
/// Two verbs and three options, so this is written out rather than driven from a table the way
/// <c>harness</c>'s is: that parser exists because FS-13 §7 fixes eight verbs with per-verb options
/// and the grammar had to be settled once as data. Here the grammar is four lines, and a table would
/// be indirection with nothing to hold.
/// </remarks>
internal static class RunnerCommandLine
{
    /// <summary>The <c>&lt;build&gt;-&lt;channelCode&gt;</c> override — FS-13 §7's spelling.</summary>
    internal const string BuildOption = "--build";

    /// <summary>The corpus-root override.</summary>
    internal const string CorpusOption = "--corpus";

    /// <summary>The repo-root override.</summary>
    internal const string RepoRootOption = "--repo-root";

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
        if (verb != Program.PlanVerb && verb != Program.ExportVerb && verb != Program.RigStateVerb)
        {
            usageError = "usage: unknown verb '" + verb + "' — oracle-runner takes "
                + Program.PlanVerb + ", " + Program.ExportVerb + " or " + Program.RigStateVerb;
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

            if (option != BuildOption && option != CorpusOption && option != RepoRootOption)
            {
                usageError = "usage: unknown option '" + option + "'";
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

        invocation = new RunnerInvocation(
            verb,
            values.GetValueOrDefault(BuildOption),
            values.GetValueOrDefault(CorpusOption),
            values.GetValueOrDefault(RepoRootOption));
        return true;
    }
}

/// <summary>
/// Everything one <c>oracle-runner</c> invocation needs, resolved from the repo before any Excel is
/// started: the §2.3 baseline, the queue, and where each export goes.
/// </summary>
/// <param name="Baseline">The build and channel these exports are attributed to.</param>
/// <param name="Tree">Absolute path of <c>&lt;oracle&gt;/&lt;build&gt;-&lt;channelCode&gt;/</c>.</param>
/// <param name="BaselineDirectory">The tree, named the way a diagnostic names it.</param>
/// <param name="CorpusEntries">How many entries the corpus holds, so a queue of zero is legible.</param>
/// <param name="Queue">The files to export, in corpus order.</param>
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
    IReadOnlyList<ExportItem> Queue)
{
    /// <summary>What one attempt to build a plan produced.</summary>
    /// <param name="Plan">The plan, or null.</param>
    /// <param name="Findings">Lines for stderr — HRN diagnostics, or the reason there is no plan.</param>
    /// <param name="Refused">
    /// How many entries were refused under HRN008 (FS-13 §1.6). Carried separately from the queue
    /// because they are the run's verdict without being any of its work.
    /// </param>
    /// <param name="ExitCode">The code to exit with when <paramref name="Plan"/> is null.</param>
    internal sealed record Result(
        ExportPlan? Plan,
        IReadOnlyList<string> Findings,
        int Refused,
        int ExitCode);

    /// <summary>
    /// Resolves the repo, the config, the baseline and the queue.
    /// </summary>
    /// <param name="invocation">The parsed command line.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <returns>The plan, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Build(RunnerInvocation invocation, string currentDirectory)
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

        OracleBaseline? pinned = config.Config.Oracle.Baseline;
        if (pinned is null)
        {
            return Failed(
                "oracle-runner: " + RepoLocator.ConfigRelativePath + " pins no oracle build, so there"
                    + " is no tree to export into. FS-13 §2.1 registers the rig in"
                    + " docs/ops/oracle-rig.md and §2.3 copies its build and channel into the config.");
        }

        OracleBaseline target = pinned;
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
                // §2.3: exactly one build is current. Exporting into any other tree produces
                // baselines nothing will ever be scored against.
                return new Result(
                    null,
                    [Hrn.BuildNotPinned(requested!.Directory, pinned.Directory).Line],
                    0,
                    Program.ExitGateFailure);
            }
        }

        string corpusRoot = invocation.CorpusOverride is null
            ? RepoLocator.Absolute(repoRoot, config.Config.Paths.Corpus)
            : Path.GetFullPath(invocation.CorpusOverride);

        if (!Directory.Exists(corpusRoot))
        {
            return Failed(
                "oracle-runner: no corpus at '" + RepoLocator.Display(repoRoot, corpusRoot)
                    + "'. The corpus is not in this repo (FS-13 §1.1); fetch it or pass "
                    + RunnerCommandLine.CorpusOption + ".");
        }

        CorpusScanner.Result scanned = CorpusScanner.Scan(corpusRoot);
        if (scanned.Entries.Count == 0)
        {
            // A run that looked at nothing must not report that nothing is outstanding: an empty
            // corpus and a fully-exported one print the same reassuring line.
            return Failed(
                "oracle-runner: '" + RepoLocator.Display(repoRoot, corpusRoot) + "' holds no "
                    + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                    + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so no export queue"
                    + " could be built.");
        }

        string oracleRoot = RepoLocator.Absolute(repoRoot, config.Config.Paths.Oracle);
        string tree = Path.Combine(oracleRoot, target.Directory);

        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(scanned.Entries, target, oracleRoot);

        var findings = new List<string>();
        var queue = new List<ExportItem>();

        // The workbook file name is the entry's own: FS-13 §1.2 writes workbook.xlsx and §2.2 rule 2
        // writes workbook.xlsm, and the runner has to open the one that is there. Resolved from the
        // scan rather than assumed, so a macro-enabled entry is exported rather than reported missing.
        var workbooks = scanned.Entries.ToDictionary(
            entry => entry.RelativePath,
            entry => entry.LocateWorkbook(),
            StringComparer.Ordinal);

        foreach (OracleBacklogEntry entry in backlog)
        {
            switch (entry.State)
            {
                case OracleState.Refused:
                    findings.Add(Hrn.ConfidentialBreach(entry.Id).Line);
                    break;

                case OracleState.Queued:
                    queue.Add(new ExportItem(
                        entry.Id,
                        entry.RelativePath,
                        workbooks.TryGetValue(entry.RelativePath, out WorkbookLocation? located)
                            && located.Path is not null
                                ? located.Path
                                : Path.Combine(
                                    corpusRoot,
                                    Native(entry.RelativePath),
                                    CorpusScanner.WorkbookFileName),
                        Path.Combine(tree, entry.Id + OracleRecord.PdfSuffix),
                        Path.Combine(tree, entry.Id + OracleRecord.FileSuffix)));
                    break;

                case OracleState.Exported:
                default:
                    break;
            }
        }

        return new Result(
            new ExportPlan(
                target,
                tree,
                RepoLocator.Display(repoRoot, tree),
                backlog.Count,
                queue),
            findings,
            backlog.Count(entry => entry.State == OracleState.Refused),
            Program.ExitPass);
    }

    /// <summary>
    /// The forward-slashed <c>&lt;tier&gt;/&lt;id&gt;</c> a diagnostic carries, as this platform
    /// spells a path.
    /// </summary>
    private static string Native(string relativePath) =>
        relativePath.Replace('/', Path.DirectorySeparatorChar);

    private static Result Failed(string finding) =>
        new(null, [finding], 0, Program.ExitInfrastructure);
}
