using System.Text;

namespace Rendlio.Tools.TestGate;

/// <summary>
/// Entry point for the test-run gate. Contract: <c>tools/test-gate/README.md</c>.
/// </summary>
/// <remarks>
/// <para><strong>Why this exists.</strong> `dotnet test rendlio.sln` cannot be read off its own
/// summary. When a test host crashes mid-run, the affected project still prints
/// <c>Passed!  - Failed: 0, Passed: N, Skipped: 0</c> for the batches that had already reported,
/// and the abort line lands dozens of lines away in a twenty-four-assembly log. Measured, not
/// inferred: the README records the probe. Every other assembly prints <c>Passed!</c> too, so a run
/// that lost hundreds of tests reads as green to anything that greps the summary lines. This tool
/// reads the TRX set instead, where the same crash is a plain
/// <c>ResultSummary/@outcome="Failed"</c> under clean counters, and cross-checks the assemblies
/// that reported against the committed manifest, where one that reported nothing is simply
/// absent.</para>
/// <para><strong>It does not run the tests.</strong> No <c>Process.Start</c>, no network, no clock,
/// no randomness — the discipline <c>src/Rendlio.*</c> is held to by RENDLIO001/002 and the other
/// tools keep voluntarily. It reads what a run left behind, which is what lets the same verdict be
/// re-derived from an archived results directory and lets the suite drive it in-process.</para>
/// <para><strong>One input is not the run: free space</strong> (<see cref="FreeSpace"/>, TRN012).
/// It is named rather than smuggled in, it is injectable so the suite stays a property of its own
/// fixtures, and it is one-directional — it can only add a finding, never remove one, and no floor
/// is ever recorded on its say-so. <c>--min-free-mb 0</c> is how a reader of an archive says the
/// box under it is not the box that took the run.</para>
/// </remarks>
internal static class Program
{
    /// <summary>The run covered the suite.</summary>
    internal const int ExitSuccess = 0;

    /// <summary>The run did not — see stderr.</summary>
    internal const int ExitFindings = 1;

    /// <summary>The manifest or a results file could not be read at all.</summary>
    internal const int ExitUnreadable = 2;

    /// <summary>The command line is wrong.</summary>
    internal const int ExitUsage = 3;

    /// <summary>Anything unforeseen; the stack trace goes to stderr.</summary>
    internal const int ExitInternalError = 4;

    /// <summary>Where CI and the documented local invocation put the results.</summary>
    internal const string DefaultResultsDirectory = "artifacts/test-results";

    private static int Main(string[] args)
    {
        try
        {
            // Findings carry em dashes; without this a Windows console transliterates them and the
            // log stops matching the text the README documents.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive it in-process and see the exact bytes,
    /// the same arrangement <c>tools/sec-status</c> and <c>tools/gen-features</c> use.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where the verdict goes.</param>
    /// <param name="stderr">Where findings and usage errors go.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <param name="available">
    /// Bytes available on the volume holding a path, or null when it cannot be read. The one seam
    /// for the one input that is not a property of the run being read; defaults to the real volume.
    /// </param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static int Run(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        Func<string, long?>? available = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        try
        {
            return Dispatch(args, stdout, stderr, currentDirectory, available ?? FreeSpace.OnVolumeHolding);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            stderr.WriteLine(ex.ToString());
            return ExitInternalError;
        }
    }

    /// <summary>One parsed command line.</summary>
    /// <param name="Command">The verb.</param>
    /// <param name="Results">The <c>--results</c> value, or null for the default.</param>
    /// <param name="RepoRoot">The <c>--repo-root</c> value, or null to walk for it.</param>
    /// <param name="FloorMebibytes">The <c>--min-free-mb</c> value, or the default floor.</param>
    private sealed record Options(string Command, string? Results, string? RepoRoot, long FloorMebibytes);

    private static int Dispatch(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string currentDirectory,
        Func<string, long?> available)
    {
        if (args is [] or ["--help" or "-h"])
        {
            WriteUsage(args is [] ? stderr : stdout);
            return args is [] ? ExitUsage : ExitSuccess;
        }

        if (!TryParse(args, out Options? options, out string? usageError))
        {
            stderr.WriteLine(usageError);
            WriteUsage(stderr);
            return ExitUsage;
        }

        string? repoRoot = options!.RepoRoot is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(options.RepoRoot);
        if (repoRoot is null || !Directory.Exists(repoRoot))
        {
            stderr.WriteLine(
                "usage: could not locate repo root (no " + RepoLocator.Marker + " above "
                    + (options.RepoRoot ?? currentDirectory) + ") — pass --repo-root");
            return ExitUsage;
        }

        string resultsDirectory = Path.GetFullPath(
            options.Results is null ? RepoLocator.Absolute(repoRoot, DefaultResultsDirectory) : options.Results);
        string display = RepoLocator.Display(repoRoot, resultsDirectory);

        // The precondition, before anything is read or written. A full volume explains every code
        // below it, so it is met first — the same reason an abort is reported before the short
        // count it causes. The volume is read once and both sentences below are about that one
        // reading: free space moves between two consecutive probes, and the one tool here whose
        // whole product is not printing untrue sentences must not report a number it never checked.
        long? freeMebibytes = FreeSpace.Mebibytes(resultsDirectory, available);
        string? outOfSpace = FreeSpace.Finding(display, freeMebibytes, options.FloorMebibytes);

        if (options.Command is "space")
        {
            if (outOfSpace is not null)
            {
                stderr.WriteLine(outOfSpace);
                return ExitFindings;
            }

            stdout.WriteLine(Message.SpaceVerdict(display, freeMebibytes, options.FloorMebibytes));
            return ExitSuccess;
        }

        if (outOfSpace is not null)
        {
            stderr.WriteLine(outOfSpace);

            // `update` stops here rather than carrying on the way `check` does. Its last act is to
            // truncate and rewrite the committed manifest, and a write that fails after the
            // truncation leaves no floors at all — the one irreversible thing this tool can do to
            // the tree, and the one a full volume is most likely to cause.
            if (options.Command is "update")
            {
                stderr.WriteLine("update: refusing to record floors from a volume that cannot hold them.");
                return ExitFindings;
            }
        }

        (IReadOnlyList<TrxReport> reports, IReadOnlyList<string> unreadable) = ReadAll(repoRoot, resultsDirectory);
        if (unreadable.Count > 0)
        {
            foreach (string finding in unreadable)
            {
                stderr.WriteLine(finding);
            }

            return ExitUnreadable;
        }

        if (reports.Count == 0)
        {
            // Not "nothing was wrong": nothing was looked at. A gate that passes on an empty
            // directory is worse than no gate, because it produces a green line saying so.
            stderr.WriteLine(Message.NoResults(RepoLocator.Display(repoRoot, resultsDirectory)));
            return ExitFindings;
        }

        return options.Command is "update"
            ? Update(repoRoot, reports, stdout, stderr)
            : CheckCommand(repoRoot, reports, outOfSpace is not null, stdout, stderr);
    }

    private static int CheckCommand(
        string repoRoot,
        IReadOnlyList<TrxReport> reports,
        bool outOfSpace,
        TextWriter stdout,
        TextWriter stderr)
    {
        TestAssemblyManifest.Result manifest = TestAssemblyManifest.Load(repoRoot);
        if (manifest.Manifest is null)
        {
            foreach (string finding in manifest.Findings)
            {
                stderr.WriteLine(finding);
            }

            return manifest.Unreadable ? ExitUnreadable : ExitFindings;
        }

        Gate.Result verdict = Gate.Check(manifest.Manifest, reports);
        if (verdict.Findings.Count > 0)
        {
            foreach (string finding in verdict.Findings)
            {
                stderr.WriteLine(finding);
            }

            return ExitFindings;
        }

        // TRN012 is already on stderr. The green line is the one thing that must not follow it:
        // the gate step's guard greps a log that merges both streams, and so does a reader.
        if (outOfSpace)
        {
            return ExitFindings;
        }

        stdout.WriteLine(Message.Verdict(verdict.Assemblies, verdict.Executed));
        return ExitSuccess;
    }

    private static int Update(
        string repoRoot,
        IReadOnlyList<TrxReport> reports,
        TextWriter stdout,
        TextWriter stderr)
    {
        // A floor recorded from a run that lost assemblies would bless the loss forever, which is
        // the one way this tool could make things worse than no tool. So `update` refuses anything
        // it would not itself pass — bar the manifest disagreements it exists to fix.
        //
        // `Unusable` rather than a filter of its own: this list and the row-builder's used to be two
        // filters that had to agree, and did not. A report the builder dropped but this list did not
        // block was recorded as nothing at all, so a directory of them wrote an empty manifest over
        // the committed one and exited 0. Derive now returns both halves, so there is nothing left
        // to keep in sync.
        Gate.Derivation derivation = Gate.Derive(reports);
        string[] blocking =
        [
            .. reports.Where(report => report.AbortedWithCleanCounters)
                .Select(report => Message.DidNotComplete(report.Subject, report.Outcome, report.Executed)),
            .. derivation.Unusable.Select(Message.NamesNoRow),
            .. reports.Where(report => report.Failed > 0)
                .Select(report => Message.Failures(report.Subject, report.Failed)),
        ];

        if (blocking.Length > 0)
        {
            foreach (string finding in blocking)
            {
                stderr.WriteLine(finding);
            }

            stderr.WriteLine("update: refusing to record floors from a run that did not come back clean.");
            return ExitFindings;
        }

        IReadOnlyList<TestAssemblyRow> rows = derivation.Rows;
        string path = RepoLocator.Absolute(repoRoot, TestAssemblyManifest.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(TestAssemblyManifest.Render(rows)));

        stdout.WriteLine(
            TestAssemblyManifest.RelativePath + ": " + rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " assemblies recorded.");
        return ExitSuccess;
    }

    /// <summary>Reads every <c>.trx</c> under a directory, in file-name order.</summary>
    /// <param name="repoRoot">Absolute repo root, for naming files in findings.</param>
    /// <param name="resultsDirectory">The directory to search, recursively.</param>
    /// <returns>The reports, and the findings for files that would not read.</returns>
    private static (IReadOnlyList<TrxReport> Reports, IReadOnlyList<string> Unreadable) ReadAll(
        string repoRoot,
        string resultsDirectory)
    {
        if (!Directory.Exists(resultsDirectory))
        {
            return ([], []);
        }

        var reports = new List<TrxReport>();
        var unreadable = new List<string>();

        // Ordinal, so two hosts reading the same directory produce findings in the same order.
        foreach (string file in Directory
            .EnumerateFiles(resultsDirectory, "*.trx", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal))
        {
            TrxReader.Result result = TrxReader.Read(file, RepoLocator.Display(repoRoot, file));
            if (result.Report is null)
            {
                unreadable.Add(result.Error!);
            }
            else
            {
                reports.Add(result.Report);
            }
        }

        return (reports, unreadable);
    }

    private static bool TryParse(string[] args, out Options? options, out string? usageError)
    {
        options = null;
        usageError = null;

        string command = args[0];
        string? results = null;
        string? repoRoot = null;
        long floor = FreeSpace.DefaultFloorMebibytes;

        if (command is not ("check" or "update" or "space"))
        {
            usageError = "usage: unknown command '" + command + "'";
            return false;
        }

        for (int index = 1; index < args.Length; index++)
        {
            string option = args[index];
            if (option is not ("--results" or "--repo-root" or "--min-free-mb"))
            {
                usageError = "usage: unknown option '" + option + "'";
                return false;
            }

            if (index + 1 >= args.Length)
            {
                usageError = "usage: " + option + " requires a value";
                return false;
            }

            string value = args[++index];
            if (string.IsNullOrWhiteSpace(value))
            {
                // A usage error, not an internal one: an empty value would otherwise reach
                // Path.GetFullPath and come back as a stack trace under exit 4, which in CI reads
                // as "the tool broke" rather than "the invocation is wrong".
                usageError = "usage: " + option + " was given an empty value";
                return false;
            }

            switch (option)
            {
                case "--results":
                    results = value;
                    break;

                case "--repo-root":
                    repoRoot = value;
                    break;

                case "--min-free-mb":
                    // NumberStyles.None, so a sign, a separator or surrounding space is a usage
                    // error rather than a floor nobody meant. Invariant for the same reason every
                    // count in a finding is: the verdict may not move with the machine's culture.
                    if (!long.TryParse(
                        value,
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out floor))
                    {
                        usageError = "usage: --min-free-mb wants a whole number of mebibytes, not '"
                            + value + "'";
                        return false;
                    }

                    break;

                default:
                    // Unreachable: the guard above admits exactly the three options named here.
                    // Named rather than left as the fall-through, because otherwise this switch and
                    // that guard are two lists that must agree — a fourth option added to one and
                    // not the other would be parsed as a mebibyte floor and refused under a name
                    // the caller never typed. A broken tool says so; it does not misread an option.
                    throw new InvalidOperationException(
                        "option '" + option + "' is accepted but not parsed");
            }
        }

        options = new Options(command, results, repoRoot, floor);
        return true;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine(
            "usage: test-gate <check|update|space> [--results <dir>] [--repo-root <dir>]"
                + " [--min-free-mb <n>]");
        writer.WriteLine();
        writer.WriteLine("check   Fails when a run aborted, when an assembly " + TestAssemblyManifest.RelativePath);
        writer.WriteLine("        declares produced no results, or when one executed fewer tests than recorded.");
        writer.WriteLine("update  Rewrites the manifest from a run that came back clean.");
        writer.WriteLine("space   The free-space precondition alone, for before a run (TRN012).");
        writer.WriteLine();
        writer.WriteLine("--results defaults to " + DefaultResultsDirectory + " under the repo root.");
        writer.WriteLine(
            "--min-free-mb defaults to "
                + FreeSpace.DefaultFloorMebibytes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "; 0 switches the precondition off.");
        writer.WriteLine("Contract: tools/test-gate/README.md.");
    }
}
