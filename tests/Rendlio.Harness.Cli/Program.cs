using System.Globalization;
using System.Text;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// Entry point for <c>harness &lt;verb&gt;</c>. Contract: <c>tests/Rendlio.Harness.Cli/README.md</c>.
/// </summary>
/// <remarks>
/// <para><strong>Three exit codes, and they are not the engine's.</strong> FS-13 §4.2 fixes them:
/// <c>0</c> pass, <c>1</c> gate failure, <c>2</c> infrastructure error. The engine's ladder (FS-10
/// §4: 0 clean, 1 rendered-with-warnings, 2 unsupported content, 3 invalid input, 4 resource limit,
/// 5 internal error) is a different ladder about a different question, and the collision on
/// <c>1</c> and <c>2</c> is why this distinction is worth stating twice: a nightly workflow reading
/// a harness <c>2</c> as "unsupported content present" would treat a missing corpus as a fidelity
/// result.</para>
/// <para><strong>Which failures are which.</strong> A corpus that fails its own rules is a gate
/// failure — that is the harness working. Everything upstream of the corpus having spoken is
/// infrastructure: a command line that does not parse, a configuration that will not load, a
/// registry that will not read, a corpus root that is not there, a verb this build cannot carry out,
/// and any unforeseen exception. A run that judged nothing must never exit 0.</para>
/// <para><strong>No clock, no network, no randomness, no Process.Start.</strong> Not under
/// <c>src/</c>, so RENDLIO001-005 do not see this project; it behaves as if they did. Two runs over
/// one corpus produce identical bytes, which is what makes a CI log diffable and a diagnostic
/// reproducible on a developer's box.</para>
/// </remarks>
internal static class Program
{
    /// <summary>FS-13 §4.2 — the run passed.</summary>
    internal const int ExitPass = 0;

    /// <summary>FS-13 §4.2 — gate failure: the corpus, or a gate over it, said no.</summary>
    internal const int ExitGateFailure = 1;

    /// <summary>FS-13 §4.2 — infrastructure error: nothing was judged.</summary>
    internal const int ExitInfrastructure = 2;

    private static int Main(string[] args)
    {
        try
        {
            // Diagnostics carry section signs and em dashes. Without this a Windows console
            // transliterates them and a log stops matching the text the README documents.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Redirected or closed stream (IOException, the documented one) — the bytes we write are
            // still UTF-8. Caught wide rather than narrow because this is the one statement outside
            // Run's catch-all: an escape from here leaves the process with an exit code that is
            // none of FS-13 §4.2's three, from a console setting that changed no verdict.
        }

        // THE TWO MACHINE FACTS THIS TOOL READS, and they are read here rather than anywhere a
        // verdict is computed. FS-13 §1.6 turns on which machine a run is on (ConfidentialRunnerMode
        // says why a name is a machine fact and not a clock), and §1.8's leak guard refuses an
        // aggregate that names either the machine or the account it ran under — so both values enter
        // at the process entry point and are passed down from there. A suite that names neither gets
        // a public run on every box, which is what keeps the public-mode assertions the same
        // assertions on the registered workstation and on Linux CI.
        return Run(
            args,
            Console.Out,
            Console.Error,
            Directory.GetCurrentDirectory(),
            Environment.MachineName,
            Environment.UserName);
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive it in-process and see the exact bytes —
    /// the arrangement <c>tools/test-gate</c>, <c>tools/sec-status</c> and <c>tools/gen-features</c>
    /// use.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where a verdict goes.</param>
    /// <param name="stderr">Where diagnostics and usage errors go.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <param name="machineName">
    /// This machine's name, for FS-13 §1.6's mode decision, or null to run in public mode whatever
    /// machine this is. <see cref="Main"/> passes <see cref="Environment.MachineName"/>; a suite
    /// passes the name of the mode it means to drive, so both modes are drivable on either
    /// operating system.
    /// </param>
    /// <param name="userName">
    /// This account's name, or null when the caller names none. Read for one reason only: FS-13
    /// §1.8's leak guard refuses a battery aggregate that carries it, and an aggregate is a
    /// committed artefact over a third-party population. Nothing else in this tool looks at it, and
    /// no verdict turns on it.
    /// </param>
    /// <returns>The process exit code: 0, 1 or 2.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the two names is null.</exception>
    internal static int Run(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        string? machineName = null,
        string? userName = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        try
        {
            return Dispatch(args, stdout, stderr, currentDirectory, machineName, userName);
        }
        catch (ConfidentialIsolationException ex)
        {
            // FS-13 §1.6's abort, and the one exception that is a verdict rather than a surprise: a
            // confidential id or path was about to reach a verdict or an artefact §1.6 does not
            // admit. Exit 1, because a gate over the corpus said no — and HRN008 is error severity,
            // which is what decides it.
            stderr.WriteLine(new HarnessDiagnostic(
                Hrn.ConfidentialIsolationBreach,
                Hrn.ConfidentialIsolationBreach.Format(ex.Reference)).Line);
            stderr.WriteLine(
                "harness: the run stopped before writing " + ex.Destination + ". " + ex.Advice);
            return ExitGateFailure;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Infrastructure, not a gate failure: an exception means the corpus was never judged.
            stderr.WriteLine(ex.ToString());
            return ExitInfrastructure;
        }
    }

    private static int Dispatch(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        string? machineName,
        string? userName)
    {
        // Anywhere on the line, not only as the whole of it. `harness validate --help` is the first
        // thing typed after one of the three routing verbs exits 2 pointing at the grammar, and
        // answering it with "'validate' takes no option '--help'" sends the reader looking for a
        // typo. A usage request is answered rather than parsed, so it never reaches the verb.
        if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
        {
            WriteUsage(stdout);
            return ExitPass;
        }

        CommandLine.Result parsed = CommandLine.Parse(args);
        if (parsed.Invocation is null)
        {
            stderr.WriteLine(parsed.UsageError);
            WriteUsage(stderr);
            return ExitInfrastructure;
        }

        Invocation invocation = parsed.Invocation;

        string? repoRoot = invocation.RepoRootOverride is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(invocation.RepoRootOverride);
        if (repoRoot is null || !Directory.Exists(repoRoot))
        {
            stderr.WriteLine(
                "harness: could not locate the repo root (no " + RepoLocator.Marker + " above "
                    + (invocation.RepoRootOverride ?? currentDirectory) + ") — pass "
                    + Verbs.RepoRootOption);
            return ExitInfrastructure;
        }

        HarnessConfigReader.Result config = HarnessConfigReader.Load(repoRoot);
        if (config.Config is null)
        {
            foreach (string finding in config.Findings)
            {
                stderr.WriteLine("harness: " + finding);
            }

            return ExitInfrastructure;
        }

        if (!invocation.Verb.Implemented)
        {
            // Parsed and routed, so the grammar of FS-13 §7 is answerable today even where the work
            // behind a verb is not. Exit 2 rather than a usage error: the command was correct.
            stderr.WriteLine(
                "harness " + invocation.Verb.Name + ": not implemented in this build. "
                    + invocation.Verb.Effect);
            return ExitInfrastructure;
        }

        // FS-13 §1.6's mode, decided once and before any verb runs: which world this run is in is
        // not a per-verb question, and a verb that resolved it for itself would be a verb that could
        // resolve it differently. A config naming a machine whose store is not there is an
        // infrastructure error — never a quiet demotion to public mode.
        ConfidentialRunnerMode.Resolution mode = ConfidentialRunnerMode.Resolve(
            config.Config.ConfidentialRunner,
            machineName,
            "harness");
        if (mode.Policy is not { } policy)
        {
            stderr.WriteLine(mode.Error);
            return ExitInfrastructure;
        }

        if (mode.Notice is { } notice)
        {
            // On stderr, before the verb: a log has to say which world its verdict was produced in,
            // and stdout is the verdict.
            stderr.WriteLine(notice);
        }

        var roots = TierRoots.Resolve(
            repoRoot,
            config.Config,
            invocation.CorpusOverride,
            policy);

        // Routed by name rather than by a delegate hung off the Verb row: Verbs.All is the grammar —
        // the usage text and the tests read it as data — and giving a row an implementation would
        // make that table a compile-time dependency of everything any verb touches.
        return invocation.Verb.Name switch
        {
            Verbs.ValidateVerb => Validate(invocation, repoRoot, roots, policy, stdout, stderr),
            Verbs.IntakeVerb => Intake(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),
            Verbs.CoverageVerb => Coverage(invocation, repoRoot, roots, policy, stdout, stderr),
            Verbs.OracleExportVerb =>
                OracleExport(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),
            Verbs.RebaselineVerb => Rebaseline(invocation, repoRoot, config.Config, stdout, stderr),
            Verbs.ScoreVerb => Score(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),
            Verbs.PageCountVerb =>
                PageCount(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),
            // The mode and not the policy: this verb reads the public tier on every machine, so it
            // is told which world it is in — enough to say so — and is not handed the store it has
            // no use for.
            Verbs.RunVerb => Run(invocation, repoRoot, config.Config, policy.Mode, stdout, stderr),
            Verbs.CompetitorsVerb => Competitors(invocation, repoRoot, config.Config, stdout, stderr),
            Verbs.ExportBenchmarksVerb =>
                ExportBenchmarks(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),
            Verbs.BatteryVerb => Battery(
                invocation,
                repoRoot,
                config.Config,
                policy,
                new BatteryRun.Host(machineName, userName),
                stdout,
                stderr),
            Verbs.PdfaSampleVerb =>
                PdfaSample(invocation, repoRoot, config.Config, roots, policy, stdout, stderr),

            // Unreachable: the Implemented gate above answers every other verb of the table. Kept
            // rather than defaulted to one of the three, because a verb that quietly ran a different
            // verb's work is a worse failure than a run that says it does not know what to do.
            _ => Unroutable(invocation.Verb.Name, stderr),
        };
    }

    private static int Unroutable(string verb, TextWriter stderr)
    {
        stderr.WriteLine(
            "harness " + verb + ": FS-13 §7 declares this verb implemented, but this build has no"
                + " route for it. That is a defect in tests/Rendlio.Harness.Cli/Verbs.cs.");
        return ExitInfrastructure;
    }

    /// <summary>
    /// Resolves the corpus root a verb works over: <c>--corpus</c>, else <c>paths.corpus</c>.
    /// </summary>
    /// <returns>The absolute root and the name output uses, or null when there is no tree there.</returns>
    /// <remarks>
    /// The PUBLIC root only. <c>run</c> and <c>competitors</c> take this one because neither may
    /// read the store: a confidential file has no band baseline (FS-13 §4.2, <c>OPEN-34</c>) and a
    /// competitor benchmark is published (§6.4).
    /// </remarks>
    private static (string Root, string Name)? Corpus(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TextWriter stderr)
    {
        string root = invocation.CorpusOverride is null
            ? RepoLocator.Absolute(repoRoot, config.Paths.Corpus)
            : Path.GetFullPath(invocation.CorpusOverride);
        string name = RepoLocator.Display(repoRoot, root);

        if (Directory.Exists(root))
        {
            return (root, name);
        }

        stderr.WriteLine(
            "harness " + invocation.Verb.Name + ": no corpus at '" + name + "'. The corpus is not in"
                + " this repo (FS-13 §1.1); fetch it or pass " + Verbs.CorpusOption + ".");
        return null;
    }

    /// <summary>
    /// The tier roots a verb works over, refused when neither of them is there.
    /// </summary>
    /// <param name="verb">The verb, for the diagnostic.</param>
    /// <param name="roots">The roots this invocation resolved.</param>
    /// <param name="stderr">Where the refusal goes.</param>
    /// <returns>The roots, or null when there is no corpus to read at either.</returns>
    /// <remarks>
    /// In public mode this is the same question and the same message as
    /// <see cref="Corpus(Invocation, string, HarnessConfig, TextWriter)"/>. In confidential mode a
    /// store with entries and no checkout mirror is a legitimate run — the confidential tier does
    /// not live in a checkout — so the refusal waits until neither root holds anything.
    /// </remarks>
    private static TierRoots? Tiers(string verb, TierRoots roots, TextWriter stderr)
    {
        if (roots.Exists)
        {
            return roots;
        }

        stderr.WriteLine(
            "harness " + verb + ": no corpus at '" + roots.CorpusName + "'"
                + (roots.StoreCorpusName is { } store ? " and none at '" + store + "'" : string.Empty)
                + ". The corpus is not in this repo (FS-13 §1.1); fetch it or pass "
                + Verbs.CorpusOption + ".");
        return null;
    }

    /// <summary>Reads <c>spec/features.yaml</c>, writing the reasons it could not be read.</summary>
    /// <returns>The registry, or null when it does not read.</returns>
    private static FeatureRegistry.Result? Registry(
        Invocation invocation,
        string repoRoot,
        string consequence,
        TextWriter stderr)
    {
        FeatureRegistry.Result registry = FeatureRegistry.Load(repoRoot);
        if (registry.Ids is not null)
        {
            return registry;
        }

        stderr.WriteLine(
            "harness " + invocation.Verb.Name + ": " + RepoLocator.RegistryRelativePath + " does not"
                + " read, so " + consequence + ". Run gen-features validate.");
        foreach (string finding in registry.Findings)
        {
            stderr.WriteLine(finding);
        }

        return null;
    }

    private static int Validate(
        Invocation invocation,
        string repoRoot,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Tiers(Verbs.ValidateVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        string corpusName = roots.CorpusName;

        if (Registry(invocation, repoRoot, "rule 3 cannot be applied", stderr) is not { Ids: { } ids })
        {
            return ExitInfrastructure;
        }

        CorpusValidator.Result result =
            CorpusValidator.Validate(roots.Scan(), repoRoot, policy, ids);

        // Written before the empty-tree verdict below, not after it: a tree can hold no entry and
        // still have produced diagnostics — a file lying directly in a tier is exactly that shape —
        // and swallowing them would report "nothing was validated" without saying what was there.
        foreach (HarnessDiagnostic diagnostic in result.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        if (result.Entries == 0)
        {
            // Not "nothing was wrong": nothing was looked at. A gate that passes on an empty tree is
            // worse than no gate, because it produces a green line saying so.
            stderr.WriteLine(
                "harness validate: '" + corpusName + "' holds no " + CorpusScanner.PublicTierDirectory
                    + "/<id>/ or " + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so"
                    + " nothing was validated.");
            return ExitInfrastructure;
        }

        if (result.Diagnostics.Any(diagnostic => diagnostic.IsError))
        {
            return ExitGateFailure;
        }

        ConfidentialIsolation.WriteLines(
            policy,
            stdout,
            [corpusName + ": " + Count(result.Accepted) + " validated against FS-13 §1.3 rules 1-5."]);
        return ExitPass;
    }

    private static int Intake(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        IntakeProcedure.Result? intake;
        if (invocation.Value(Verbs.StagingOption) is { } staging)
        {
            if (invocation.CorpusOverride is not null)
            {
                // --corpus is global and --staging chooses the other input shape entirely, so a line
                // carrying both has a root that is never read. Said rather than obeyed silently: the
                // operator who passes both is the one who thinks intake screens the corpus as well.
                stderr.WriteLine(
                    "harness intake: --staging sweeps the operator's staging tree, so the "
                        + Verbs.CorpusOption + " root is not read on this run.");
            }

            intake = Sweep(invocation, repoRoot, staging, policy, stderr);
        }
        else
        {
            intake = IntakeOverCorpus(invocation, repoRoot, config, roots, policy, stderr);
        }

        if (intake is null)
        {
            return ExitInfrastructure;
        }

        foreach (HarnessDiagnostic diagnostic in intake.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        if (intake.Report.Candidates == 0)
        {
            // Not "everything passed": nothing was looked at. The same rule `validate` applies to an
            // empty tree, and for the same reason — a green line saying a corpus is clean when the
            // run never saw one is worse than no gate.
            stderr.WriteLine(
                "harness intake: '" + intake.Report.Root + "' holds no candidate, so nothing was"
                    + " screened.");
            return ExitInfrastructure;
        }

        // Written after the diagnostics and before the report, and all of it checked before any of
        // it: FS-13 §1.6's abort has to happen with nothing written rather than halfway through.
        ConfidentialIsolation.WriteLines(policy, stdout, [.. intake.Lines, Verdict(intake.Report)]);

        if (invocation.Value(Verbs.ReportOption) is { } report)
        {
            HarnessReports.Write(policy, report, HarnessReports.Render(intake.Report));
        }

        return intake.Report.Admitted == intake.Report.Candidates ? ExitPass : ExitGateFailure;
    }

    private static IntakeProcedure.Result? IntakeOverCorpus(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stderr)
    {
        if (Tiers(Verbs.IntakeVerb, roots, stderr) is null)
        {
            return null;
        }

        if (Registry(invocation, repoRoot, "step 4 cannot be run", stderr) is not { Ids: { } ids })
        {
            return null;
        }

        return IntakeProcedure.OverCorpus(roots, repoRoot, policy, ids, config.Oracle);
    }

    private static IntakeProcedure.Result? Sweep(
        Invocation invocation,
        string repoRoot,
        string staging,
        IsolationPolicy policy,
        TextWriter stderr)
    {
        string root = Path.GetFullPath(staging);
        string name = RepoLocator.Display(repoRoot, root);

        if (!Directory.Exists(root))
        {
            // The operator's tree is a local directory on one machine, so its absence is an
            // infrastructure error and never a verdict about a corpus: there was nothing to sweep.
            stderr.WriteLine(
                "harness intake: no staging tree at '" + name + "'. " + Verbs.StagingOption
                    + " names the operator's own directory of files awaiting triage.");
            return null;
        }

        StagingNotes.Result notes = StagingNotes.Load(root);
        if (notes.Notes is null)
        {
            stderr.WriteLine(
                "harness intake: '" + name + "' cannot be swept — its " + StagingNotes.FileName
                    + " is the triage, and without it no file there has an origin, an owner or a"
                    + " publishable verdict.");
            foreach (string finding in notes.Findings)
            {
                stderr.WriteLine(finding);
            }

            return null;
        }

        return IntakeProcedure.OverStaging(root, name, repoRoot, policy, notes.Notes);
    }

    /// <summary>
    /// FS-13 §7's <c>score</c>: steps 1-6 over the corpus files a run names.
    /// </summary>
    /// <remarks>
    /// <para><strong>The work is <see cref="ScoreRun"/>'s, and it is asynchronous.</strong> FS-13
    /// §3 step 1 renders each candidate by invoking the engine as a process and waiting for it, so
    /// the pipeline's entry point is a <c>Task</c>. This is the one place in the tool where that is
    /// joined: a console verb has nothing to overlap the wait with, and an <c>async Main</c> would
    /// put a <c>Task</c> on every other verb's route for the sake of one.</para>
    /// <para><strong>The rubric-signature gate is inside that call, not here</strong>, and before
    /// anything is rendered. See <see cref="ScoreRun"/>.</para>
    /// </remarks>
    private static int Score(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Tiers(Verbs.ScoreVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        // Absent rather than empty: --ids given at all means "these files", and the parser refuses
        // the option with no value, so a null here is the whole corpus and never a narrowed nothing.
        IReadOnlyList<string>? ids =
            invocation.Values.TryGetValue(Verbs.IdsOption, out IReadOnlyList<string>? named)
                ? named
                : null;

        // FS-13 §7's table marks --profile Required, so CommandLine.Parse has already refused a line
        // without it. The suppression is that grammar restated, not a hope about a caller.
        string profile = invocation.Value(Verbs.ProfileOption)!;

        // An eighth of the processors, and never more than eight: this computer is also somebody's desk.
        int jobs = Math.Clamp(Environment.ProcessorCount / 8, 1, 8);
        if (invocation.Value(Verbs.JobsOption) is { } given
            && (!int.TryParse(given, NumberStyles.None, CultureInfo.InvariantCulture, out jobs) || jobs < 1))
        {
            stderr.WriteLine(
                "usage: " + Verbs.JobsOption + " takes a whole number of files, not '" + given + "'");
            return ExitInfrastructure;
        }

        return ScoreRun
            .ExecuteAsync(
                repoRoot,
                config,
                roots,
                policy,
                new ScoreRun.Options(profile, ids)
                {
                    Jobs = jobs,
                    Table = invocation.Value(Verbs.TableOption),
                    Against = invocation.Value(Verbs.AgainstOption),
                    State = MainState.Of,
                    NoWorse = invocation.Given(Verbs.NoWorseOption),
                },
                stdout,
                stderr)
            .GetAwaiter()
            .GetResult()
            .ExitCode;
    }

    /// <summary>
    /// FS-13 §7's <c>pagecount</c>: step 1 and step 3's per-sheet half over the files a run names.
    /// </summary>
    /// <remarks>
    /// Joined for <see cref="Score"/>'s reason and by the same route — the work is
    /// <see cref="PageCountRun"/>'s, and it is asynchronous because a candidate render is a process
    /// it waits for. <c>--profile</c> is optional on this verb, so the default is applied here
    /// rather than refused by the parser: FS-13 §7's row names <c>ms-fonts</c>, which is the profile
    /// a page count is least likely to be a measurement of, since a substitution that changed a
    /// line count is exactly what the other profile would add.
    /// </remarks>
    private static int PageCount(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Tiers(Verbs.PageCountVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        IReadOnlyList<string>? ids =
            invocation.Values.TryGetValue(Verbs.IdsOption, out IReadOnlyList<string>? named)
                ? named
                : null;

        return PageCountRun
            .ExecuteAsync(
                repoRoot,
                config,
                roots,
                policy,
                new PageCountRun.Options(
                    invocation.Value(Verbs.ProfileOption) ?? DefaultPageCountProfile,
                    ids),
                stdout,
                stderr)
            .GetAwaiter()
            .GetResult()
            .ExitCode;
    }

    /// <summary>
    /// FS-13 §7's <c>battery (--plan | --score | --aggregate)</c>: §1.8's local fidelity battery.
    /// </summary>
    /// <remarks>
    /// <para>Joined for <see cref="Score"/>'s reason and by the same route — the work is
    /// <see cref="BatteryRun"/>'s, and it is asynchronous because a candidate render is a process
    /// its scoring mode waits for.</para>
    /// <para><strong>It takes no corpus root, and that is not an omission.</strong> §1.8's
    /// population is a fourth one beside §1.1's three tiers: it is never a corpus file, so
    /// <c>--corpus</c> and the tier scan have nothing to say about it. What it takes instead is
    /// <c>--dir</c>, once, at plan time — recorded in the run's own plan so that every later mode
    /// reads one location.</para>
    /// <para><strong>The mode is read here rather than decided here.</strong> The parser has already
    /// refused a line giving none of the three or more than one
    /// (<see cref="Verb.ExactlyOneOf"/>), so this is a lookup; what each mode then requires of the
    /// rest of the line is per-mode and is checked in the verb.</para>
    /// </remarks>
    private static int Battery(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        IsolationPolicy policy,
        BatteryRun.Host host,
        TextWriter stdout,
        TextWriter stderr)
    {
        BatteryMode mode = invocation.Given(Verbs.PlanOption)
            ? BatteryMode.Plan
            : invocation.Given(Verbs.ScoreOption) ? BatteryMode.Score : BatteryMode.Aggregate;

        // Parsed here rather than by the grammar table, which carries arities and not types. A
        // --sample that is not a number is a usage error and never a plan over a count somebody
        // guessed: a default would silently measure a different population from the one asked for.
        int? sample = null;
        if (invocation.Value(Verbs.SampleOption) is { } stated)
        {
            if (!int.TryParse(stated, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
            {
                stderr.WriteLine(
                    "usage: " + Verbs.SampleOption + " '" + stated + "' is not a whole number of"
                        + " files.");
                return ExitInfrastructure;
            }

            sample = parsed;
        }

        return BatteryRun
            .ExecuteAsync(
                repoRoot,
                config,
                policy,
                new BatteryRun.Options(
                    mode,
                    invocation.Value(Verbs.DirOption),
                    invocation.Value(Verbs.DatasetOption),
                    sample,
                    invocation.Value(Verbs.SeedOption),
                    invocation.Value(Verbs.RunOption),
                    invocation.Value(Verbs.ProfileOption),
                    invocation.Value(Verbs.ReportOption)),
                host,
                stdout,
                stderr)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>FS-13 §7's default for <c>pagecount --profile</c>.</summary>
    /// <remarks>
    /// A copy of the value FS-13 §7's <c>pagecount</c> row states, and
    /// <c>UsageTests.The_pagecount_default_profile_is_the_one_fs13_states</c> reads that row and
    /// compares it — the same treatment the verb table itself gets, for the same reason. Internal
    /// rather than private so that comparison is against this constant and not against a second
    /// copy of the literal.
    /// </remarks>
    internal const string DefaultPageCountProfile = "ms-fonts";

    /// <summary>FS-13 §7's default for <c>pdfa-sample --profile</c>.</summary>
    /// <remarks>
    /// <para>Held against FS-13 §7's row the same way <see cref="DefaultPageCountProfile"/> is, and
    /// it is the OTHER profile deliberately. A render still has to be given a font directory, so
    /// this verb still has to name one — but PDF/A-2b conformance is a property of how a document
    /// embeds whatever faces it used, not of which faces those were, so the choice is free in a way
    /// <c>pagecount</c>'s is not. <c>ofl-only</c> is the profile a runner can materialise from the
    /// committed lock (<c>tools/font-profiles/fetch.ps1</c>, ADR-014); <c>ms-fonts</c> holds
    /// Microsoft's faces and exists only on the licensed rig, so defaulting to it would make FS-07
    /// §7's corpus bar unreachable on every machine that is not that one.</para>
    /// <para>Not a weakening of the bar: <c>--profile ms-fonts</c> renders the same sample under the
    /// other set on a machine that has it, and the documents are validated identically. What the
    /// default decides is which machines can take the measurement at all.</para>
    /// </remarks>
    internal const string DefaultPdfaSampleProfile = "ofl-only";

    /// <summary>
    /// FS-13 §7's <c>pdfa-sample</c>: FS-07 §7's corpus half, emitted for an outside validator.
    /// </summary>
    /// <remarks>
    /// Joined for <see cref="Score"/>'s reason and by the same route — the work is
    /// <see cref="PdfaSampleRun"/>'s, and it is asynchronous because a candidate render is a process
    /// it waits for. Both options are optional and their defaults are applied here rather than
    /// refused by the parser, which is <c>pagecount</c>'s arrangement: FS-13 §7's row states both,
    /// so the grammar stays a table a reader can act on without knowing this file.
    /// </remarks>
    private static int PdfaSample(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Tiers(Verbs.PdfaSampleVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        return PdfaSampleRun
            .ExecuteAsync(
                repoRoot,
                config,
                roots,
                policy,
                new PdfaSampleRun.Options(
                    invocation.Value(Verbs.ProfileOption) ?? DefaultPdfaSampleProfile,
                    invocation.Value(Verbs.OutOption) ?? PdfaSampleRun.DefaultOutputDirectory),
                stdout,
                stderr)
            .GetAwaiter()
            .GetResult()
            .ExitCode;
    }

    /// <summary>
    /// FS-13 §7's <c>run (--nightly | --smoke)</c>: §4.2's nightly gate and §4.1 rule 2's smoke gate.
    /// </summary>
    /// <remarks>
    /// <para>Joined for <see cref="Score"/>'s reason and by the same route: the work is
    /// <see cref="NightlyRun"/>'s, it is asynchronous because a candidate render is a process a
    /// scoring leg waits for, and a console verb has nothing to overlap that wait with.</para>
    /// <para><strong>The clock is constructed here and nowhere else.</strong>
    /// <see cref="SystemRunClock"/> starts when this method is entered, which is what FS-13 §4.1's
    /// budget is measured from — the corpus scan and both scoring legs are inside it, because a
    /// smoke gate's ten minutes is wall-clock on a runner and not the sum of the parts somebody
    /// decided to count. It is the one clock in this project, and <see cref="IRunClock"/> carries
    /// the whole argument for why there is one at all.</para>
    /// </remarks>
    private static int Run(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        IsolationMode isolation,
        TextWriter stdout,
        TextWriter stderr)
    {
        var clock = new SystemRunClock();

        if (Corpus(invocation, repoRoot, config, stderr) is not { } corpus)
        {
            return ExitInfrastructure;
        }

        // The parser has already refused a line giving neither mode or both (Verb.ExactlyOneOf), so
        // this reads which of the two it is rather than deciding anything.
        RunMode mode = invocation.Given(Verbs.NightlyOption) ? RunMode.Nightly : RunMode.Smoke;

        return NightlyRun
            .ExecuteAsync(
                repoRoot,
                config,
                corpus.Root,
                corpus.Name,
                new NightlyRun.Options(mode) { State = MainState.Of },
                clock,
                stdout,
                stderr,
                isolation)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>
    /// FS-13 §7's <c>rebaseline</c>: §2.4 step 3's oracle-vs-oracle diff over two exported trees.
    /// </summary>
    /// <remarks>
    /// <para><strong>Asynchronous for one reason, and it is not step 1.</strong> The work is
    /// <see cref="RebaselineRun"/>'s and it shares the §3 pipeline's <c>Task</c>-returning entry
    /// point with <c>score</c> — which is asynchronous because step 1 waits on a process. There is no
    /// step 1 here: both sides are PDFs Excel already produced. Joined at this one point for
    /// <see cref="Score"/>'s reason.</para>
    /// <para><strong>No corpus root is read.</strong> The inputs are two <c>paths.oracle</c> trees,
    /// so <c>--corpus</c> changes nothing about this verb and a missing corpus is not its problem —
    /// FS-13 §2.4 compares baselines, not workbooks.</para>
    /// </remarks>
    private static int Rebaseline(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TextWriter stdout,
        TextWriter stderr)
    {
        // FS-13 §7's table marks both Required, so CommandLine.Parse has already refused a line
        // without them. The suppressions are that grammar restated, not a hope about a caller.
        var options = new RebaselineRun.Options(
            invocation.Value(Verbs.OldOption)!,
            invocation.Value(Verbs.NewOption)!);

        return RebaselineRun
            .ExecuteAsync(repoRoot, config, options, stdout, stderr)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>FS-13 §7's <c>harness competitors [--name &lt;n&gt;]</c> — FS-13 §6's benchmark runs.</summary>
    /// <remarks>
    /// <para>Joined here for <see cref="Score"/>'s reason, and by the same route: the work is
    /// <see cref="CompetitorRun"/>'s, it is asynchronous because a candidate render is a process
    /// this verb waits for, and a console verb has nothing to overlap that wait with.</para>
    /// <para><strong>No <c>--profile</c>.</strong> FS-13 §6 rule 5 fixes competitor runs to the
    /// <c>ms-fonts</c> profile machine configuration, and §7's row for this verb carries
    /// <c>--name</c> alone — so there is no option here to disagree with the rule.</para>
    /// <para><strong>The corpus is passed as a resolver, not as a root</strong>, so that
    /// <see cref="CompetitorRun"/> can look at the pin manifest first. Every other verb resolves the
    /// corpus before anything else because every other verb's work is over corpus files; this one's
    /// first question is whether it may run a competitor at all, and that is answered by a committed
    /// file. A corpus root is a local checkout, so on a machine without one "no corpus" would be the
    /// only thing this verb ever said — hiding the refusal that is actually the point.</para>
    /// </remarks>
    private static int Competitors(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TextWriter stdout,
        TextWriter stderr) =>
        CompetitorRun
            .ExecuteAsync(
                repoRoot,
                config,
                () => Corpus(invocation, repoRoot, config, stderr),
                new CompetitorRun.Options(invocation.Value(Verbs.NameOption)),
                stdout,
                stderr)
            .GetAwaiter()
            .GetResult();

    /// <summary>FS-13 §7's <c>harness export-benchmarks</c> — §5's scoreboard aggregation.</summary>
    /// <remarks>
    /// <para><strong>The one clock in this tool, and it is given here.</strong> FS-13 §5.1 names the
    /// aggregate by date and §5.2 gives it a <c>generatedAtUtc</c>; no input to the run carries
    /// either. Every other quantity this project produces is a pure function of committed files, and
    /// stays so — the impurity is a single argument, supplied at this composition root the way
    /// <see cref="Score"/> supplies a process through <c>ICandidateAdapter</c>, so a suite drives the
    /// whole verb on a fixed instant and two exports of one run tree differ in that field alone.</para>
    /// <para><strong>The corpus is passed as a resolver</strong>, for <see cref="Competitors"/>'
    /// reason: the rubric-signature gate is this verb's first question, and a corpus root is a local
    /// checkout, so resolving one first would answer "no corpus" on every machine that has none and
    /// hide the refusal that is the point.</para>
    /// </remarks>
    private static int ExportBenchmarks(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr) =>
        ExportBenchmarksRun.Execute(
            repoRoot,
            config,
            roots,
            policy,
            () => Tiers(invocation.Verb.Name, roots, stderr),
            TimeProvider.System,
            MainState.Of,
            stdout,
            stderr);

    private static int Coverage(
        Invocation invocation,
        string repoRoot,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        if (Tiers(Verbs.CoverageVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        if (Registry(invocation, repoRoot, "there is nothing to measure coverage against", stderr)
            is not { } registry)
        {
            return ExitInfrastructure;
        }

        ConfidentialIndex.Result index = ConfidentialIndex.Load(repoRoot);
        if (index.Entries is null)
        {
            stderr.WriteLine(
                "harness coverage: the redacted confidential index does not read, so the confidential"
                    + " tier cannot be counted and the matrix would be short by an unknown amount.");
            foreach (string finding in index.Findings)
            {
                stderr.WriteLine(finding);
            }

            return ExitInfrastructure;
        }

        CoverageMatrix.Result result =
            CoverageMatrix.Compute(roots.Scan(), roots.Store, index.Entries, registry.Milestones);

        foreach (HarnessDiagnostic diagnostic in result.Diagnostics)
        {
            stderr.WriteLine(diagnostic.Line);
        }

        if (result.Rows.Count == 0)
        {
            stderr.WriteLine(
                "harness coverage: " + RepoLocator.RegistryRelativePath + " declares no "
                    + CoverageMatrix.Milestone + " feature, so FS-13 §1.7's rule has nothing to"
                    + " measure.");
            return ExitInfrastructure;
        }

        ConfidentialIsolation.WriteLines(
            policy,
            stdout,
            [
                roots.CorpusName + ": " + Features(result.Rows.Count - result.Gaps) + " of "
                    + result.Rows.Count.ToString(CultureInfo.InvariantCulture) + " at milestone "
                    + CoverageMatrix.Milestone + " tagged in ≥ "
                    + CoverageMatrix.MinimumFiles.ToString(CultureInfo.InvariantCulture)
                    + " public-tier files, over "
                    + result.PublicFiles.ToString(CultureInfo.InvariantCulture) + " public and "
                    + result.ConfidentialFiles.ToString(CultureInfo.InvariantCulture)
                    + " confidential (FS-13 §1.7)."
                    // Beside the verdict rather than folded into it: on the registered machine the
                    // confidential count is the store's own files, and the redacted index is what
                    // every other machine sees in their place. The two disagreeing is a fact about
                    // the corpus that a single number would hide.
                    + (policy.IsConfidential
                        ? " Redacted index: "
                            + result.IndexedFiles.ToString(CultureInfo.InvariantCulture)
                            + (result.IndexedFiles == 1 ? " row." : " rows.")
                        : string.Empty),
            ]);

        if (invocation.Value(Verbs.ReportOption) is { } report)
        {
            HarnessReports.Write(policy, report, HarnessReports.Render(Report(result)));
        }

        // Exit 1 on any gap, and on a corpus that could not be counted. FS-13 §4.2 names coverage as
        // a gate failure in so many words; HRN007's warn severity is about the diagnostic, not about
        // the verdict — §1.7 has the check blocking every milestone gate review until it is clean.
        return result.Gaps == 0
            && result.Countable
            && !result.Diagnostics.Any(diagnostic => diagnostic.IsError)
                ? ExitPass
                : ExitGateFailure;
    }

    private static CoverageReport Report(CoverageMatrix.Result result) =>
        new(
            HarnessReports.SchemaVersion,
            CoverageMatrix.Milestone,
            CoverageMatrix.MinimumFiles,
            result.Rows.Count,
            result.Rows.Count - result.Gaps,
            result.Gaps,
            result.PublicFiles,
            result.ConfidentialFiles,
            [.. result.Rows.Select(row => new CoverageReportRow(
                row.FeatureId, row.PublicFiles, row.ConfidentialFiles, row.Satisfied))],
            result.UnknownTags);

    private static string Verdict(IntakeReport report) =>
        report.Root + ": " + IntakeProcedure.Candidates(report.Candidates) + " screened against FS-13"
            + " §1.5 — " + report.Admitted.ToString(CultureInfo.InvariantCulture) + " admitted, "
            + report.Refused.ToString(CultureInfo.InvariantCulture) + " refused, "
            + report.Rejected.ToString(CultureInfo.InvariantCulture) + " rejected; "
            + report.OracleQueue.Count.ToString(CultureInfo.InvariantCulture) + " queued for oracle"
            + " export.";

    private static string Features(int count) =>
        count == 1 ? "1 feature" : count.ToString(CultureInfo.InvariantCulture) + " features";

    /// <summary>
    /// FS-13 §7's <c>oracle-export</c>: which corpus files lack an oracle under the pinned build.
    /// </summary>
    /// <remarks>
    /// <para><strong>It builds the queue; it does not start Excel.</strong> §7's cell reads "drive
    /// the rig runner", and this project cannot: the rig is a licensed Windows machine with an
    /// interactive desktop session (§2.1), and this assembly is held to no <c>Process.Start</c> and
    /// no clock so that two runs over one corpus write identical bytes. What it does is the half that
    /// is a pure function of the corpus and the pin — the queue, HRN002 per file, HRN003 when the
    /// build asked for is not the pinned one — and it names the invocation that does the rest. The
    /// deviation is stated rather than papered over: FS-13 §7 carries it, and so does this project's
    /// README under "harness oracle-export".</para>
    /// <para><strong>It does not validate.</strong> A sidecar's rules are <c>harness validate</c>'s,
    /// and running them here would give one corpus problem two codes. The id comes from the entry
    /// directory, which §1.1 makes authoritative.</para>
    /// </remarks>
    private static int OracleExport(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout,
        TextWriter stderr)
    {
        OracleBaseline? pinned = config.Oracle.Baseline;
        string? requested = invocation.Value(Verbs.BuildOption);
        OracleBaseline? target;

        if (requested is not null)
        {
            if (!OracleBaseline.TryParse(requested, out target))
            {
                stderr.WriteLine(
                    "harness oracle-export: " + Verbs.BuildOption + " '" + requested + "' is not a"
                        + " <build>-<channelCode> (FS-13 §2.3), e.g. 16.0.19029.20144-MEC.");
                return ExitInfrastructure;
            }
        }
        else
        {
            target = pinned;
        }

        if (pinned is null)
        {
            // Not HRN003: that code's template names the baseline the run does not match, and there
            // is none. An unregistered rig is a configuration state, and everything upstream of the
            // corpus having spoken is an infrastructure error (§4.2).
            stderr.WriteLine(
                "harness oracle-export: " + RepoLocator.ConfigRelativePath + " pins no oracle build,"
                    + " so there is no tree to export into. FS-13 §2.1 registers the rig in"
                    + " docs/ops/oracle-rig.md and §2.3 copies its build and channel into the config.");
            return ExitInfrastructure;
        }

        if (target != pinned)
        {
            // §2.3: the config pins exactly one current build, and any other is HRN003. Reported for
            // the export queue as well as for scoring — exporting into an unpinned tree produces
            // baselines nothing will ever be measured against.
            stderr.WriteLine(Hrn.BuildNotPinned(target!.Directory, pinned.Directory).Line);
            return ExitGateFailure;
        }

        if (Tiers(Verbs.OracleExportVerb, roots, stderr) is null)
        {
            return ExitInfrastructure;
        }

        CorpusScanner.Result scanned = roots.Scan();
        if (scanned.Entries.Count == 0)
        {
            // Same rule as validate: a run that looked at nothing must not report that nothing is
            // outstanding. An empty queue and an empty corpus print the same reassuring line.
            stderr.WriteLine(
                "harness oracle-export: '" + roots.CorpusName + "' holds no "
                    + CorpusScanner.PublicTierDirectory + "/<id>/ or "
                    + CorpusScanner.ConfidentialTierDirectory + "/<id>/ entry, so no export queue"
                    + " could be built.");
            return ExitInfrastructure;
        }

        IReadOnlyList<OracleBacklogEntry> backlog =
            OracleBacklog.Compute(scanned.Entries, target!, roots.OracleFor);

        foreach (OracleBacklogEntry entry in backlog)
        {
            switch (entry.State)
            {
                case OracleState.Queued:
                    stderr.WriteLine(Hrn.BaselineMissing(entry.Id, target.Directory).Line);
                    break;

                case OracleState.Refused:
                    stderr.WriteLine(Hrn.ConfidentialBreach(entry.Id).Line);
                    break;

                case OracleState.Exported:
                default:
                    break;
            }
        }

        return WriteQueue(backlog, target, repoRoot, roots, policy, stdout);
    }

    private static int WriteQueue(
        IReadOnlyList<OracleBacklogEntry> backlog,
        OracleBaseline target,
        string repoRoot,
        TierRoots roots,
        IsolationPolicy policy,
        TextWriter stdout)
    {
        OracleBacklogEntry[] queued = [.. backlog.Where(entry => entry.State == OracleState.Queued)];
        int refused = backlog.Count(entry => entry.State == OracleState.Refused);

        var lines = new List<string>
        {
            RepoLocator.Display(repoRoot, Path.Combine(roots.Oracle, target.Directory)) + ": "
                + queued.Length.ToString(CultureInfo.InvariantCulture) + " of "
                + Count(backlog.Count) + (backlog.Count == 1 ? " has" : " have")
                + " no oracle under " + target.Directory + ".",
        };

        // The second tree, named where there is one: a queue spanning both roots would otherwise
        // print destinations under a header that names only one of them.
        if (roots.Store is { } store)
        {
            lines.Add(
                "Confidential tree: '"
                    + Path.Combine(store.Oracle, target.Directory).Replace('\\', '/') + "'.");
        }

        foreach (OracleBacklogEntry entry in queued)
        {
            lines.Add("  " + entry.RelativePath + " — " + entry.Reason);
        }

        // Named, not launched. The runner is a separate binary because it is the only part of FS-13
        // §2 that needs Windows, a licensed Excel and an interactive session (§2.1).
        lines.Add(
            queued.Length == 0
                ? "Nothing to export. This verb computes the queue; the export itself is"
                    + " `oracle-runner export` on the rig (FS-13 §2.1)."
                : "Export them with `oracle-runner export " + Verbs.BuildOption + " "
                    + target.Directory + "` on the rig (FS-13 §2.1). This verb computes the queue and"
                    + " never starts Excel.");

        // Through the guard, not straight to the writer. In public mode no confidential entry can
        // reach this list — one is Refused rather than Queued, so the arm is unreachable — and that
        // is exactly why the check belongs here: the queue is a verdict, and whether a verdict may
        // name a store entry is §1.6's decision rather than an argument about reachability that a
        // later change could quietly falsify.
        ConfidentialIsolation.WriteLines(policy, stdout, lines);

        return refused > 0 ? ExitGateFailure : ExitPass;
    }

    private static string Count(int entries) =>
        entries == 1
            ? "1 corpus entry"
            : entries.ToString(CultureInfo.InvariantCulture) + " corpus entries";

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: harness <verb> [options]");
        writer.WriteLine();
        writer.WriteLine("Verbs (FS-13 §7):");
        foreach (Verb verb in Verbs.All)
        {
            writer.WriteLine("  " + verb.Usage);
            writer.WriteLine("      " + verb.Effect + (verb.Implemented ? string.Empty : " NOT IMPLEMENTED."));
        }

        writer.WriteLine();
        writer.WriteLine("Global options, every verb:");
        writer.WriteLine(
            "  " + Verbs.CorpusOption + " <dir>     the corpus root; default paths.corpus from "
                + RepoLocator.ConfigRelativePath);
        writer.WriteLine(
            "  " + Verbs.RepoRootOption + " <dir>  the repo root; default the nearest ancestor with "
                + RepoLocator.Marker);
        writer.WriteLine();
        writer.WriteLine("Exit codes (FS-13 §4.2): 0 pass, 1 gate failure, 2 infrastructure error.");
        writer.WriteLine("Contract: tests/Rendlio.Harness.Cli/README.md.");
    }
}
