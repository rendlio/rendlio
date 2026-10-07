using System.Text;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// Entry point for the fixture Excel-verdict ledger. Contract:
/// tools/fixture-verdicts/README.md. Ledger: spec/excel-verdicts.json. Taxonomy:
/// spec/fixtures/README.md, FS-00 §11.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // The failure messages carry em dashes and section signs; without this a Windows console
            // renders them as mojibake and the message stops matching the contract.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed for the acceptance tests, which drive the tool in-process so the
    /// assertions can see the exact stdout/stderr text the contract pins down.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where summaries go.</param>
    /// <param name="stderr">Where findings go.</param>
    /// <param name="currentDirectory">Where the repo-root walk starts.</param>
    /// <returns>The exit code.</returns>
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        try
        {
            return Dispatch(args, stdout, stderr, currentDirectory);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            stderr.WriteLine(ex.ToString());
            return ExitCode.InternalError;
        }
    }

    private static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        if (!CommandLine.TryParse(args, out CommandLine? command, out string? usageError))
        {
            stderr.WriteLine(usageError);
            return ExitCode.Usage;
        }

        if (!TryResolveRepoRoot(command.RepoRoot, currentDirectory, out string? repoRoot))
        {
            // GetFullPath rejected the value outright ('', an embedded NUL, too long). That is a
            // typo, and the exit-4 catch-all would answer it with a stack trace carrying absolute
            // paths — the one thing README §5 promises this tool's output never leaks.
            stderr.WriteLine(Message.UsageNoRepoRoot(command.RepoRoot ?? currentDirectory));
            return ExitCode.Usage;
        }

        if (repoRoot is null || !File.Exists(RepoLocator.Absolute(repoRoot, Message.LedgerRelativePath)))
        {
            stderr.WriteLine(Message.UsageNoRepoRoot(command.RepoRoot ?? currentDirectory));
            return ExitCode.Usage;
        }

        VerdictLedger.Result loaded = VerdictLedger.Load(repoRoot);
        if (loaded.Rows is null)
        {
            Report(loaded.Findings, stderr);
            stdout.WriteLine(loaded.Unreadable
                ? Message.Unreadable(loaded.Findings.Count)
                : Message.Violated(loaded.Findings.Count));
            return loaded.Unreadable ? ExitCode.Unreadable : ExitCode.Findings;
        }

        // Every finding the walk produces is an XLV001 — a file it could not read. Stop rather than
        // gate on a partial census: a row reported missing because the walk skipped its directory is
        // worse than no verdict at all. Same convention as tools/licence-gate and tools/gen-features.
        WorkbookCensus.Result census = WorkbookCensus.Walk(repoRoot);
        if (census.Findings.Count > 0)
        {
            Report(census.Findings, stderr);
            stdout.WriteLine(Message.Unreadable(census.Findings.Count));
            return ExitCode.Unreadable;
        }

        return command.Verb switch
        {
            Verb.Probe => ProbeRun.Run(
                repoRoot,
                loaded.Rows,
                census.Workbooks,
                command.IncludeUnsafe,
                command.Path,
                stdout,
                stderr),
            _ => Check(loaded.Rows, census.Workbooks, stdout, stderr),
        };
    }

    /// <summary>
    /// Resolves the repo root, absolutely, without letting a malformed <c>--repo-root</c> value
    /// escape as an exception. A null <paramref name="root"/> with a true return is "no repo root
    /// found by walking up", which the caller reports the same way.
    /// </summary>
    /// <param name="root">The <c>--repo-root</c> value, or null to walk up.</param>
    /// <param name="currentDirectory">Where the walk starts.</param>
    /// <param name="resolved">The absolute root, or null when the walk found none.</param>
    /// <returns>False when the given value is not a path at all.</returns>
    private static bool TryResolveRepoRoot(string? root, string currentDirectory, out string? resolved)
    {
        if (root is null)
        {
            resolved = RepoLocator.Locate(currentDirectory);
            return true;
        }

        try
        {
            resolved = Path.GetFullPath(root);
            return true;
        }
        catch (ArgumentException)
        {
            resolved = null;
            return false;
        }
        catch (PathTooLongException)
        {
            resolved = null;
            return false;
        }
    }

    private static int Check(
        IReadOnlyList<VerdictRow> rows,
        IReadOnlyList<CommittedWorkbook> census,
        TextWriter stdout,
        TextWriter stderr)
    {
        Gate.Result result = Gate.Check(rows, census);

        if (result.Findings.Count == 0)
        {
            stdout.WriteLine(Message.Clean(result.Workbooks, result.Opens, result.ByDesign, result.Undeclared));
            return ExitCode.Success;
        }

        Report(result.Findings, stderr);
        stdout.WriteLine(Message.Violated(result.Findings.Count));
        return ExitCode.Findings;
    }

    private static void Report(IEnumerable<string> findings, TextWriter stderr)
    {
        foreach (string finding in findings)
        {
            stderr.WriteLine(finding);
        }
    }
}

/// <summary>Tool exit codes — unrelated to the engine's FS-10 §4 exit codes.</summary>
internal static class ExitCode
{
    /// <summary>Clean.</summary>
    internal const int Success = 0;

    /// <summary>The ledger and the tree disagree, or a probe run needs a human.</summary>
    internal const int Findings = 1;

    /// <summary>An input could not be read, or Excel is not available to the probe.</summary>
    internal const int Unreadable = 2;

    /// <summary>The command line was wrong.</summary>
    internal const int Usage = 3;

    /// <summary>A bug in this tool.</summary>
    internal const int InternalError = 4;
}

/// <summary>The two verbs.</summary>
internal enum Verb
{
    /// <summary>Pure file checks over the committed tree. This is the gate CI runs.</summary>
    Check,

    /// <summary>Refresh the ledger from local desktop Excel. Windows only, never CI.</summary>
    Probe,
}

/// <summary>
/// Parsed command line:
/// <c>fixture-verdicts [check|probe] [--repo-root path] [--include-unsafe] [--path spec/…]</c>.
/// </summary>
/// <param name="Verb">Which verb was asked for.</param>
/// <param name="RepoRoot">An explicit repo root, or null to walk up from the current directory.</param>
/// <param name="IncludeUnsafe">Whether the probe may hand hazardous containers to Excel.</param>
/// <param name="Path">A single repo-relative workbook to probe, or null for all of them.</param>
internal sealed record CommandLine(Verb Verb, string? RepoRoot, bool IncludeUnsafe, string? Path)
{
    /// <summary>Parses an argument list.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="command">The parsed command line when parsing succeeded.</param>
    /// <param name="usageError">The usage error when it did not.</param>
    /// <returns>Whether parsing succeeded.</returns>
    internal static bool TryParse(string[] args, out CommandLine command, out string? usageError)
    {
        ArgumentNullException.ThrowIfNull(args);

        command = new CommandLine(Verb.Check, null, IncludeUnsafe: false, Path: null);
        usageError = null;

        Verb verb = Verb.Check;
        string? repoRoot = null;
        bool includeUnsafe = false;
        string? path = null;
        bool verbSeen = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--repo-root":
                    if (++i >= args.Length)
                    {
                        usageError = Message.UsageMissingValue("--repo-root");
                        return false;
                    }

                    repoRoot = args[i];
                    break;

                case "--include-unsafe":
                    includeUnsafe = true;
                    break;

                case "--path":
                    if (++i >= args.Length)
                    {
                        usageError = Message.UsageMissingValue("--path");
                        return false;
                    }

                    path = args[i].Replace('\\', '/');
                    break;

                default:
                    if (verbSeen || !TryParseVerb(arg, out verb))
                    {
                        usageError = Message.UsageUnknownVerb(arg);
                        return false;
                    }

                    verbSeen = true;
                    break;
            }
        }

        // Refusing these on `check` rather than ignoring them: an operator who typed
        // `check --include-unsafe` expecting Excel to be involved should be told it never is.
        if (verb == Verb.Check && includeUnsafe)
        {
            usageError = Message.UsageProbeOnlyOption("--include-unsafe");
            return false;
        }

        if (verb == Verb.Check && path is not null)
        {
            usageError = Message.UsageProbeOnlyOption("--path");
            return false;
        }

        command = new CommandLine(verb, repoRoot, includeUnsafe, path);
        return true;
    }

    private static bool TryParseVerb(string token, out Verb verb)
    {
        switch (token)
        {
            case "check":
                verb = Verb.Check;
                return true;
            case "probe":
                verb = Verb.Probe;
                return true;
            default:
                verb = Verb.Check;
                return false;
        }
    }
}
