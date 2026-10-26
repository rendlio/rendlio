using System.Globalization;
using System.Text;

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

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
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
    /// <returns>The process exit code: 0, 1 or 2.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(currentDirectory);

        try
        {
            return Dispatch(args, stdout, stderr, currentDirectory);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Infrastructure, not a gate failure: an exception means the corpus was never judged.
            stderr.WriteLine(ex.ToString());
            return ExitInfrastructure;
        }
    }

    private static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        // Anywhere on the line, not only as the whole of it. `harness validate --help` is the first
        // thing typed after one of the seven routing verbs exits 2 pointing at the grammar, and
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

        return Validate(invocation, repoRoot, config.Config, stdout, stderr);
    }

    private static int Validate(
        Invocation invocation,
        string repoRoot,
        HarnessConfig config,
        TextWriter stdout,
        TextWriter stderr)
    {
        string corpusRoot = invocation.CorpusOverride is null
            ? RepoLocator.Absolute(repoRoot, config.Paths.Corpus)
            : Path.GetFullPath(invocation.CorpusOverride);
        string corpusName = RepoLocator.Display(repoRoot, corpusRoot);

        if (!Directory.Exists(corpusRoot))
        {
            stderr.WriteLine(
                "harness validate: no corpus at '" + corpusName + "'. The corpus is not in this repo"
                    + " (FS-13 §1.1); fetch it or pass " + Verbs.CorpusOption + ".");
            return ExitInfrastructure;
        }

        FeatureRegistry.Result registry = FeatureRegistry.Load(repoRoot);
        if (registry.Ids is null)
        {
            stderr.WriteLine(
                "harness validate: " + RepoLocator.RegistryRelativePath + " does not read, so rule 3"
                    + " cannot be applied. Run gen-features validate.");
            foreach (string finding in registry.Findings)
            {
                stderr.WriteLine(finding);
            }

            return ExitInfrastructure;
        }

        CorpusValidator.Result result = CorpusValidator.Validate(corpusRoot, repoRoot, registry.Ids);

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

        stdout.WriteLine(
            corpusName + ": " + Count(result.Accepted) + " validated against FS-13 §1.3 rules 1-5.");
        return ExitPass;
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
