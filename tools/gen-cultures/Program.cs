using System.Text;

namespace Rendlio.Tools.GenCultures;

/// <summary>
/// Entry point for FS-02 §1's culture-data snapshotter. Contract: tools/gen-cultures/README.md.
/// </summary>
/// <remarks>
/// There is exactly one verb, and no <c>check</c>. That is deliberate: a freshness gate would
/// have to re-read the build machine's ICU database, which varies by OS and ICU version, so it
/// would fail on unrelated OS updates and would quietly make the engine's rendered output a
/// function of whoever ran the build. The committed file is the source of truth; regeneration is
/// a manual maintenance step (the unpublished culture-snapshot note).
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // The messages carry em dashes; without this a Windows console renders them as
            // mojibake and the wording stops matching the contract.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed for the acceptance tests, which drive the tool in-process so
    /// the assertions can see the exact stdout/stderr text.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where the summary goes.</param>
    /// <param name="stderr">Where usage errors and stack traces go.</param>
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

        string? repoRoot = command.RepoRoot is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(command.RepoRoot);
        if (repoRoot is null || !File.Exists(Path.Combine(repoRoot, RepoLocator.MarkerFileName)))
        {
            stderr.WriteLine(Message.UsageNoRepoRoot(command.RepoRoot ?? currentDirectory));
            return ExitCode.Usage;
        }

        IReadOnlyList<CultureRow> rows = CultureSnapshotReader.ReadAll();
        var provenance = Provenance.Capture();
        string content = CultureDataFileGenerator.Render(rows, provenance);
        string target = RepoLocator.Absolute(repoRoot, CultureDataFileGenerator.RelativePath);

        stdout.WriteLine(CultureDataFileGenerator.WriteIfChanged(target, content)
            ? Message.Wrote(rows.Count, provenance.Icu)
            : Message.UpToDate(rows.Count, provenance.Icu));
        return ExitCode.Success;
    }
}

/// <summary>Tool exit codes — unrelated to the engine's FS-10 §4 exit codes.</summary>
internal static class ExitCode
{
    internal const int Success = 0;
    internal const int Usage = 3;
    internal const int InternalError = 4;
}

/// <summary>Parsed command line: <c>gen-cultures [generate] [--repo-root path]</c>.</summary>
/// <param name="RepoRoot">The repo root, or null to walk up from the current directory.</param>
internal sealed record CommandLine(string? RepoRoot)
{
    /// <summary>Parses the command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="command">The parsed command.</param>
    /// <param name="usageError">The usage line to print when parsing failed.</param>
    /// <returns>Whether the command line parsed.</returns>
    internal static bool TryParse(string[] args, out CommandLine command, out string? usageError)
    {
        command = new CommandLine(RepoRoot: null);
        usageError = null;

        string? repoRoot = null;
        bool verbSeen = false;

        for (int index = 0; index < args.Length; index++)
        {
            string arg = args[index];
            if (string.Equals(arg, "--repo-root", StringComparison.Ordinal))
            {
                if (++index >= args.Length)
                {
                    usageError = Message.UsageMissingValue("--repo-root");
                    return false;
                }

                repoRoot = args[index];
                continue;
            }

            if (verbSeen || !string.Equals(arg, "generate", StringComparison.Ordinal))
            {
                usageError = Message.UsageUnknownVerb(arg);
                return false;
            }

            verbSeen = true;
        }

        command = new CommandLine(repoRoot);
        return true;
    }
}
