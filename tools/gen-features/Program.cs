using System.Text;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// Entry point for the feature-registry generator and validator.
/// Contract: docs/FEATURE-REGISTRY-TOOLING.md (normative) + tools/gen-features/README.md.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // The failure messages contain em dashes; without this a Windows console
            // renders them as mojibake and the message stops matching the spec.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed for the acceptance tests, which drive the tool
    /// in-process so the assertions can see the exact stdout/stderr bytes.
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
        if (repoRoot is null || !File.Exists(Path.Combine(repoRoot, "spec", "features.yaml")))
        {
            stderr.WriteLine(Message.UsageNoRepoRoot(command.RepoRoot ?? currentDirectory));
            return ExitCode.Usage;
        }

        RegistryLoader.Result loaded = RegistryLoader.Load(repoRoot);
        if (loaded.Registry is null)
        {
            Report(loaded.Findings, stderr);
            return loaded.Unreadable ? ExitCode.Unreadable : ExitCode.Findings;
        }

        Registry registry = loaded.Registry;
        string generatedPath = RepoLocator.Absolute(repoRoot, Message.GeneratedFileRelativePath);
        string content = FeaturesFileGenerator.Render(registry);
        int ids = registry.GeneratedEntries.Count;

        switch (command.Verb)
        {
            case Verb.Generate:
                stdout.WriteLine(FeaturesFileGenerator.WriteIfChanged(generatedPath, content)
                    ? Message.Wrote(ids)
                    : Message.UpToDate(ids));
                return ExitCode.Success;

            case Verb.Check:
                if (!File.Exists(generatedPath))
                {
                    stderr.WriteLine(Message.Gen101());
                    return ExitCode.Findings;
                }

                if (!FeaturesFileGenerator.IsFresh(generatedPath, content))
                {
                    stderr.WriteLine(Message.Gen100());
                    return ExitCode.Findings;
                }

                stdout.WriteLine(Message.Fresh(ids));
                return ExitCode.Success;

            case Verb.Validate:
                return Validate(command, repoRoot, registry, ids, stdout, stderr);

            default:
                stderr.WriteLine(Message.UsageUnknownVerb(command.Verb.ToString()));
                return ExitCode.Usage;
        }
    }

    private static int Validate(
        CommandLine command,
        string repoRoot,
        Registry registry,
        int ids,
        TextWriter stdout,
        TextWriter stderr)
    {
        string? gate = command.Gate;
        if (gate is null)
        {
            string gateFile = RepoLocator.Absolute(repoRoot, Gate.GateFileRelativePath);
            if (!File.Exists(gateFile))
            {
                stderr.WriteLine(Message.UsageNoGate());
                return ExitCode.Usage;
            }

            gate = File.ReadAllText(gateFile).Trim();
            if (!Gate.IsValid(gate))
            {
                stderr.WriteLine(Message.UsageBadGate());
                return ExitCode.Usage;
            }
        }

        var validator = new RegistryValidator(repoRoot, registry, gate);
        IReadOnlyList<Finding> findings = validator.Validate();
        if (findings.Count == 0)
        {
            stdout.WriteLine(Message.Valid(ids, validator.FixtureDirectoryCount, gate));
            return ExitCode.Success;
        }

        Report(findings, stderr);
        stdout.WriteLine(Message.Invalid(findings.Count));
        return ExitCode.Findings;
    }

    private static void Report(IReadOnlyList<Finding> findings, TextWriter stderr)
    {
        foreach (Finding finding in findings.Order(FindingComparer.Instance))
        {
            stderr.WriteLine(finding.Text);
        }
    }
}

/// <summary>Tool exit codes (§6.7) — unrelated to the engine's FS-10 §4 exit codes.</summary>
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
    Generate,
    Check,
    Validate,
}

/// <summary>Parsed command line: `gen-features [verb] [--repo-root path] [--gate token]`.</summary>
internal sealed record CommandLine(Verb Verb, string? RepoRoot, string? Gate)
{
    internal static bool TryParse(
        string[] args,
        out CommandLine command,
        out string? usageError)
    {
        command = new CommandLine(Verb.Generate, null, null);
        usageError = null;

        Verb verb = Verb.Generate;
        string? repoRoot = null;
        string? gate = null;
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

                case "--gate":
                    if (++i >= args.Length || !GenFeatures.Gate.IsValid(args[i]))
                    {
                        usageError = Message.UsageBadGate();
                        return false;
                    }

                    gate = args[i];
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

        command = new CommandLine(verb, repoRoot, gate);
        return true;
    }

    private static bool TryParseVerb(string token, out Verb verb)
    {
        switch (token)
        {
            case "generate":
                verb = Verb.Generate;
                return true;
            case "check":
                verb = Verb.Check;
                return true;
            case "validate":
                verb = Verb.Validate;
                return true;
            default:
                verb = Verb.Generate;
                return false;
        }
    }
}
