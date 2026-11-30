using System.Text;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Entry point for the dependency licence-policy gate.
/// Contract: tools/licence-gate/README.md. Policy: spec/dependency-policy.json (FS-00 §5,
/// FS-12 §15.6).
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // The failure messages contain em dashes and section signs; without this a Windows
            // console renders them as mojibake and the message stops matching the contract.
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
    /// the assertions can see the exact stdout/stderr text the contract pins down.
    /// </summary>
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
        if (repoRoot is null || !File.Exists(RepoLocator.Absolute(repoRoot, Message.PolicyRelativePath)))
        {
            stderr.WriteLine(Message.UsageNoRepoRoot(command.RepoRoot ?? currentDirectory));
            return ExitCode.Usage;
        }

        PolicyLoader.Result loaded = PolicyLoader.Load(repoRoot);
        if (loaded.Policy is null)
        {
            Report(loaded.Findings, stderr);
            stdout.WriteLine(loaded.Unreadable
                ? Message.Unreadable(loaded.Findings.Count)
                : Message.Violated(loaded.Findings.Count));
            return loaded.Unreadable ? ExitCode.Unreadable : ExitCode.Findings;
        }

        // The vendored non-NuGet components (docs/DEVELOPMENT.md §5). Scanned for both verbs
        // that evaluate, and for sbom-merge, which describes exactly what was scanned.
        VendoredAssetScanner.Result assets = VendoredAssetScanner.Scan(repoRoot, loaded.Policy);
        if (assets.Unreadable)
        {
            Report(assets.Findings, stderr);
            stdout.WriteLine(Message.Unreadable(assets.Findings.Count));
            return ExitCode.Unreadable;
        }

        // The native crate trees (FS-11 §5, FS-12 §15.1). Scanned beside the vendored components
        // and for the same reasons: both verbs evaluate them, and sbom-merge writes them.
        NativeComponentScanner.Result native = NativeComponentScanner.Scan(repoRoot, loaded.Policy);
        if (native.Unreadable)
        {
            Report(native.Findings, stderr);
            stdout.WriteLine(Message.Unreadable(native.Findings.Count));
            return ExitCode.Unreadable;
        }

        // sbom-merge reads the policy and the files it names, and nothing else. It is not routed
        // through the lock-file walk below: a malformed packages.lock.json has no bearing on
        // whether ten vendored files can be described, and making the SBOM step depend on it would
        // give the artifact a second way to go missing.
        if (command.Verb == Verb.SbomMerge)
        {
            return MergeSbom(command, repoRoot, loaded.Policy, assets.Inventory, native.Inventory, stdout, stderr);
        }

        // Every finding RepoScanner produces is a DEP001 — an input it could not read. Stop here
        // rather than evaluating a partial graph: a verdict computed from lock files the gate only
        // half-read is worse than no verdict, and BOTH verbs would otherwise report clean off it.
        // Same convention as tools/gen-features (GEN001-GEN003 -> exit 2).
        RepoScanner.Result scanned = RepoScanner.Scan(repoRoot);
        if (scanned.Unreadable || scanned.Findings.Count > 0)
        {
            Report(scanned.Findings, stderr);
            stdout.WriteLine(Message.Unreadable(scanned.Findings.Count));
            return ExitCode.Unreadable;
        }

        return command.Verb switch
        {
            Verb.SelfTest => RunSelfTest(
                loaded.Policy,
                scanned.Graph,
                assets.Inventory,
                native.Inventory,
                stdout,
                stderr),
            _ => Check(command, loaded.Policy, scanned, assets.Inventory, native.Inventory, stdout, stderr),
        };
    }

    private static int Check(
        CommandLine command,
        DependencyPolicy policy,
        RepoScanner.Result scanned,
        VendoredInventory vendored,
        NativeInventory native,
        TextWriter stdout,
        TextWriter stderr)
    {
        IReadOnlyList<PackageUse> distinct = PolicyEvaluator.DistinctPackages(scanned.Graph);
        Dictionary<string, NuspecLicence> observed = command.NoNuspecCheck
            ? new Dictionary<string, NuspecLicence>(StringComparer.Ordinal)
            : NuspecLicenceReader.Read(NuspecLicenceReader.PackagesRoot(), distinct);

        IReadOnlyList<Finding> findings = PolicyEvaluator.Evaluate(
            policy,
            scanned.Graph,
            observed,
            command.RequireNuspec,
            vendored,
            native);

        if (findings.Count == 0)
        {
            stdout.WriteLine(Message.Clean(
                distinct.Count,
                PolicyEvaluator.ProjectCount(scanned.Graph),
                observed.Count,
                policy.VendoredAssets.Sum(static asset => asset.Paths.Count),
                policy.NativeComponents.Sum(static component => component.Crates.Count)));
            return ExitCode.Success;
        }

        Report(findings, stderr);
        stdout.WriteLine(Message.Violated(findings.Count));
        return ExitCode.Findings;
    }

    private static int MergeSbom(
        CommandLine command,
        string repoRoot,
        DependencyPolicy policy,
        VendoredInventory vendored,
        NativeInventory native,
        TextWriter stdout,
        TextWriter stderr)
    {
        // Relative to the REPO ROOT, not to the current directory. CI runs from the root so the two
        // agree there, and resolving it the same way every other path in this tool is resolved is
        // what lets the messages quote the argument as given instead of an absolute path that would
        // put a machine and user name in a CI log.
        string display = command.Sbom!.Replace('\\', '/');
        SbomMerge.Result merged = SbomMerge.Merge(
            policy,
            vendored,
            native,
            Path.IsPathRooted(command.Sbom)
                ? Path.GetFullPath(command.Sbom)
                : RepoLocator.Absolute(repoRoot, display),
            display);

        if (merged.Findings.Count == 0)
        {
            stdout.WriteLine(Message.SbomMerged(
                policy.VendoredAssets.Count,
                merged.Components,
                merged.NativeComponents,
                merged.Crates,
                display));
            return ExitCode.Success;
        }

        Report(merged.Findings, stderr);
        stdout.WriteLine(merged.Unreadable
            ? Message.Unreadable(merged.Findings.Count)
            : Message.Violated(merged.Findings.Count));
        return merged.Unreadable ? ExitCode.Unreadable : ExitCode.Findings;
    }

    private static int RunSelfTest(
        DependencyPolicy policy,
        DependencyGraph graph,
        VendoredInventory vendored,
        NativeInventory native,
        TextWriter stdout,
        TextWriter stderr) =>
        SelfTest.Run(policy, graph, vendored, native, stdout, stderr) == 0
            ? ExitCode.Success
            : ExitCode.Findings;

    private static void Report(IEnumerable<Finding> findings, TextWriter stderr)
    {
        foreach (Finding finding in findings.Order(FindingComparer.Instance))
        {
            stderr.WriteLine(finding.Text);
        }
    }
}

/// <summary>Tool exit codes — unrelated to the engine's FS-10 §4 exit codes.</summary>
internal static class ExitCode
{
    internal const int Success = 0;
    internal const int Findings = 1;
    internal const int Unreadable = 2;
    internal const int Usage = 3;
    internal const int InternalError = 4;
}

internal enum Verb
{
    Check,
    SelfTest,
    SbomMerge,
}

/// <summary>
/// Parsed command line:
/// <c>licence-gate [check|self-test] [--repo-root path] [--require-nuspec] [--no-nuspec-check]</c>
/// or <c>licence-gate sbom-merge --sbom path [--repo-root path]</c>.
/// </summary>
internal sealed record CommandLine(
    Verb Verb,
    string? RepoRoot,
    bool RequireNuspec,
    bool NoNuspecCheck,
    string? Sbom)
{
    internal static bool TryParse(string[] args, out CommandLine command, out string? usageError)
    {
        command = new CommandLine(Verb.Check, null, RequireNuspec: false, NoNuspecCheck: false, Sbom: null);
        usageError = null;

        Verb verb = Verb.Check;
        string? repoRoot = null;
        string? sbom = null;
        bool requireNuspec = false;
        bool noNuspecCheck = false;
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

                case "--sbom":
                    if (++i >= args.Length)
                    {
                        usageError = Message.UsageMissingValue("--sbom");
                        return false;
                    }

                    sbom = args[i];
                    break;

                case "--require-nuspec":
                    requireNuspec = true;
                    break;

                case "--no-nuspec-check":
                    noNuspecCheck = true;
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

        if (requireNuspec && noNuspecCheck)
        {
            usageError = Message.UsageNuspecFlagsConflict();
            return false;
        }

        // A merge with no target would have nothing to write to, and a --sbom passed to `check`
        // reads as "this run also produced the artifact" when it did not.
        if (verb == Verb.SbomMerge && sbom is null)
        {
            usageError = Message.UsageSbomRequired();
            return false;
        }

        if (verb != Verb.SbomMerge && sbom is not null)
        {
            usageError = Message.UsageSbomUnexpected(VerbToken(verb));
            return false;
        }

        command = new CommandLine(verb, repoRoot, requireNuspec, noNuspecCheck, sbom);
        return true;
    }

    private static string VerbToken(Verb verb) => verb switch
    {
        Verb.SelfTest => "self-test",
        Verb.SbomMerge => "sbom-merge",
        _ => "check",
    };

    private static bool TryParseVerb(string token, out Verb verb)
    {
        switch (token)
        {
            case "check":
                verb = Verb.Check;
                return true;
            case "self-test":
                verb = Verb.SelfTest;
                return true;
            case "sbom-merge":
                verb = Verb.SbomMerge;
                return true;
            default:
                verb = Verb.Check;
                return false;
        }
    }
}
