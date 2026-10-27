using System.Text;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Entry point for <c>font-profiles &lt;verb&gt;</c>. Contract: <c>README.md</c>.
/// </summary>
/// <remarks>
/// <para><strong>Two exit codes, and the second is FS-13 §4.2's.</strong> <c>0</c> the profile is
/// what its lock says it is; <c>2</c> infrastructure error — the lock will not read, a locked file
/// is missing, a byte changed, the profile is unregistered, the command line does not parse. There
/// is deliberately no <c>1</c>: a gate failure is a statement about the corpus, and nothing here
/// has looked at a workbook. A run whose profile did not verify has measured nothing, so it must
/// never be reported as a fidelity result.</para>
/// <para><strong>No network, no clock, no randomness, no Process.Start.</strong> Not under
/// <c>src/</c>, so RENDLIO001-005 do not see this project; it behaves as if they did. Fetching the
/// <c>ofl-only</c> bytes is <c>fetch.ps1</c>'s job precisely so that the verifier can never repair
/// what it is checking.</para>
/// </remarks>
internal static class Program
{
    /// <summary>The profile is the one that was locked.</summary>
    internal const int ExitOk = 0;

    /// <summary>FS-13 §4.2 — infrastructure error: nothing may be scored under this profile.</summary>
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
            // Redirected or closed stream. The bytes written are still UTF-8, and a console
            // setting changed no verdict — so this may not become an exit code of its own.
        }

        return Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive it in-process and see the exact bytes —
    /// the arrangement <c>tools/test-gate</c>, <c>tools/licence-gate</c> and the harness CLI use.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where a verdict goes.</param>
    /// <param name="stderr">Where findings and usage errors go.</param>
    /// <param name="currentDirectory">Starting point for the repo-root walk.</param>
    /// <returns>0 or 2.</returns>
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
            stderr.WriteLine(ex.ToString());
            return ExitInfrastructure;
        }
    }

    private static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr, string currentDirectory)
    {
        if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
        {
            WriteUsage(stdout);
            return ExitOk;
        }

        CommandLine.Result parsed = CommandLine.Parse(args);
        if (parsed.Invocation is null)
        {
            stderr.WriteLine(parsed.UsageError);
            WriteUsage(stderr);
            return ExitInfrastructure;
        }

        Invocation invocation = parsed.Invocation;
        if (invocation.Profile is not null && !FontProfile.IsKnown(invocation.Profile))
        {
            stderr.WriteLine(Message.Fnt008UnknownProfile(invocation.Profile));
            return ExitInfrastructure;
        }

        string? repoRoot = invocation.RepoRootOverride is null
            ? RepoLocator.Locate(currentDirectory)
            : Path.GetFullPath(invocation.RepoRootOverride);
        if (repoRoot is null || !Directory.Exists(repoRoot))
        {
            stderr.WriteLine(
                Message.Tool + ": could not locate the repo root (no " + RepoLocator.Marker + " above "
                    + (invocation.RepoRootOverride ?? currentDirectory) + ") — pass --repo-root");
            return ExitInfrastructure;
        }

        return invocation.Verb switch
        {
            CommandLine.VerifyVerb => Verify(invocation, repoRoot, stdout, stderr),
            CommandLine.RecordVerb => Record(invocation, repoRoot, stdout, stderr),
            CommandLine.BindVerb => Bind(invocation, repoRoot, stdout, stderr),
            _ => HashList(invocation, repoRoot, stdout, stderr),
        };
    }

    private static int Verify(Invocation invocation, string repoRoot, TextWriter stdout, TextWriter stderr)
    {
        string profile = invocation.Profile!;
        if (!TryLoad(repoRoot, profile, stderr, out FontLock? fontLock))
        {
            return ExitInfrastructure;
        }

        string directory = ProfileDirectory(invocation, repoRoot, profile);
        string name = RepoLocator.Display(repoRoot, directory);

        // An unregistered profile is refused before the directory is looked at: it has no rows, so
        // an empty directory would otherwise "verify" against it and a run would proceed with no
        // font at all.
        IReadOnlyList<Finding> lockFindings = FontLockVerifier.VerifyLock(fontLock);
        if (lockFindings.Any(finding => finding.Code is "FNT003"))
        {
            Report(lockFindings, stderr);
            return ExitInfrastructure;
        }

        // The two committed records held against each other, before any directory is looked at. A
        // lock and a fetch manifest that describe different file sets is a defect in the repository
        // rather than in the materialisation, and it survives re-fetching — so it is reported first
        // and on its own, rather than as whatever FNT004s it happens to produce downstream.
        if (!TryVerifySources(repoRoot, profile, fontLock, stderr))
        {
            return ExitInfrastructure;
        }

        if (!Directory.Exists(directory))
        {
            stderr.WriteLine(Message.Fnt001NoDirectory(profile, name));
            return ExitInfrastructure;
        }

        FontLockVerifier.Result result =
            FontLockVerifier.Verify(fontLock, FontDirectory.List(directory), name);
        if (!result.Ok)
        {
            Report(result.Findings, stderr);
            return ExitInfrastructure;
        }

        stdout.WriteLine(
            profile + ": " + FontDirectory.Count(result.Verified, "font") + " verified against "
                + FontProfile.LockPath(profile) + " in " + name + "; fontListHash "
                + FontListHash.OfLock(fontLock));
        return ExitOk;
    }

    private static int Record(Invocation invocation, string repoRoot, TextWriter stdout, TextWriter stderr)
    {
        string profile = invocation.Profile!;
        if (!TryLoad(repoRoot, profile, stderr, out FontLock? existing))
        {
            return ExitInfrastructure;
        }

        FontLockRecorder.Result recorded = FontLockRecorder.Record(
            profile,
            existing.RequiredFamilies,
            [.. invocation.Sources.Select(Path.GetFullPath)]);

        foreach (string unreadable in recorded.Unreadable)
        {
            stderr.WriteLine(Message.Tool + ": skipped " + unreadable);
        }

        if (recorded.Missing.Count > 0)
        {
            // Refused, not warned. A lock recorded on a machine that was missing half of §2.5's
            // stock set is a profile that will substitute for those families in every score, and
            // the substitution would be read as an engine result rather than as a rig that was
            // never commissioned properly.
            foreach (string family in recorded.Missing)
            {
                stderr.WriteLine(Message.Fnt007MissingFamily(profile, family, FontProfile.LockPath(profile)));
            }

            return ExitInfrastructure;
        }

        string path = RepoLocator.Absolute(repoRoot, FontProfile.LockPath(profile));
        try
        {
            FontLockWriter.Write(path, recorded.Lock);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(Message.Fnt001CannotWrite(FontProfile.LockPath(profile), ex.Message));
            return ExitInfrastructure;
        }

        stdout.WriteLine(
            FontProfile.LockPath(profile) + ": recorded "
                + FontDirectory.Count(recorded.Lock.Fonts.Count, "font") + " covering "
                + string.Join(", ", recorded.Lock.ProvidedFamilies) + "; fontListHash "
                + FontListHash.OfLock(recorded.Lock));
        return ExitOk;
    }

    private static int Bind(Invocation invocation, string repoRoot, TextWriter stdout, TextWriter stderr)
    {
        string profile = invocation.Profile!;
        if (!TryLoad(repoRoot, profile, stderr, out FontLock? fontLock))
        {
            return ExitInfrastructure;
        }

        string directory = ProfileDirectory(invocation, repoRoot, profile);
        ProfileBinder.Result result = ProfileBinder.Bind(
            fontLock,
            [.. invocation.Sources.Select(Path.GetFullPath)],
            directory,
            RepoLocator.Display(repoRoot, directory));
        if (!result.Ok)
        {
            Report(result.Findings, stderr);
            return ExitInfrastructure;
        }

        stdout.WriteLine(
            profile + ": " + FontDirectory.Count(result.Copied, "font") + " materialised into "
                + RepoLocator.Display(repoRoot, directory));
        return ExitOk;
    }

    private static int HashList(Invocation invocation, string repoRoot, TextWriter stdout, TextWriter stderr)
    {
        if (invocation.Profile is { } profile)
        {
            if (!TryLoad(repoRoot, profile, stderr, out FontLock? fontLock))
            {
                return ExitInfrastructure;
            }

            stdout.WriteLine(FontListHash.OfLock(fontLock));
            return ExitOk;
        }

        string directory = Path.GetFullPath(invocation.Directory!);
        if (!Directory.Exists(directory))
        {
            stderr.WriteLine(Message.Fnt001CannotRead(
                RepoLocator.Display(repoRoot, directory),
                "no such directory"));
            return ExitInfrastructure;
        }

        stdout.WriteLine(FontListHash.OfDirectory(FontDirectory.List(directory)));
        return ExitOk;
    }

    /// <summary>
    /// Cross-checks a profile's fetch manifest against its lock, where it has one. Absence is the
    /// <c>ms-fonts</c> arrangement — the rig's own installs come from nowhere — and not drift.
    /// </summary>
    private static bool TryVerifySources(string repoRoot, string profile, FontLock fontLock, TextWriter stderr)
    {
        if (!File.Exists(RepoLocator.Absolute(repoRoot, FontProfile.SourcesPath(profile))))
        {
            return true;
        }

        SourcesLockReader.Result sources = SourcesLockReader.Load(repoRoot, profile);
        IReadOnlyList<Finding> findings = sources.Sources is null
            ? sources.Findings
            : FontLockVerifier.VerifySources(fontLock, sources.Sources);
        if (findings.Count == 0)
        {
            return true;
        }

        Report(findings, stderr);
        return false;
    }

    private static bool TryLoad(string repoRoot, string profile, TextWriter stderr, out FontLock fontLock)
    {
        FontLockReader.Result result = FontLockReader.Load(repoRoot, profile);
        if (result.Lock is null)
        {
            Report(result.Findings, stderr);
            fontLock = null!;
            return false;
        }

        fontLock = result.Lock;
        return true;
    }

    private static string ProfileDirectory(Invocation invocation, string repoRoot, string profile) =>
        invocation.Directory is null
            ? RepoLocator.Absolute(repoRoot, FontProfile.DefaultRoot + "/" + profile)
            : Path.GetFullPath(invocation.Directory);

    private static void Report(IReadOnlyList<Finding> findings, TextWriter stderr)
    {
        foreach (Finding finding in findings
            .OrderBy(static finding => finding.Code, StringComparer.Ordinal)
            .ThenBy(static finding => finding.Text, StringComparer.Ordinal))
        {
            stderr.WriteLine(finding.Text);
        }
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: font-profiles <verb> [options]");
        writer.WriteLine();
        writer.WriteLine("Verbs:");
        writer.WriteLine("  verify --profile <p> [--dir <d>]");
        writer.WriteLine("      Every locked file is present and hash-matches (FS-13 §2.5).");
        writer.WriteLine("  record --profile <p> --from <dir> [--from <dir> ...]");
        writer.WriteLine("      Write the profile's fonts.lock.json from this machine's installs.");
        writer.WriteLine("  bind --profile <p> --from <dir> [--from <dir> ...] [--dir <d>]");
        writer.WriteLine("      Resolve the locked files locally and materialise the profile directory.");
        writer.WriteLine("  hash-list (--profile <p> | --dir <d>)");
        writer.WriteLine("      Print the FS-13 §2.5 font-list hash (oracle.json fontListHash).");
        writer.WriteLine();
        writer.WriteLine("Options:");
        writer.WriteLine("  --profile <p>    " + string.Join(" | ", FontProfile.All));
        writer.WriteLine("  --dir <d>        the profile directory; default " + FontProfile.DefaultRoot + "/<profile>");
        writer.WriteLine("  --from <dir>     a directory to resolve or record font files from, repeatable");
        writer.WriteLine("  --repo-root <d>  the repo root; default the nearest ancestor with " + RepoLocator.Marker);
        writer.WriteLine();
        writer.WriteLine("Exit codes: 0 verified, 2 infrastructure error (FS-13 §4.2). There is no 1:");
        writer.WriteLine("nothing here has looked at a workbook, so nothing here can be a gate failure.");
        writer.WriteLine("Contract: tools/font-profiles/README.md.");
    }
}
