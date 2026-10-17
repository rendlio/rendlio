namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The only part of the gate that touches the filesystem: finds every
/// <c>packages.lock.json</c> in the repo plus <c>Directory.Packages.props</c>, and turns them
/// into a <see cref="DependencyGraph"/>. Kept separate from <see cref="PolicyEvaluator"/> so the
/// evaluation is pure and the self-test can exercise it directly.
/// </summary>
internal static class RepoScanner
{
    private const string LockFileName = "packages.lock.json";

    /// <summary>
    /// Directories that hold no tracked input — build output and VCS metadata. Shared with
    /// <see cref="VendoredAssetScanner"/> so the two walks cannot come to disagree about what is
    /// part of the repo.
    /// </summary>
    internal static readonly string[] SkippedDirectories =
        ["bin", "obj", ".git", ".vs", "artifacts", "node_modules"];

    /// <summary>What one scan produced.</summary>
    /// <param name="Graph">Resolved packages plus pins.</param>
    /// <param name="Findings">DEP001 findings for anything unreadable.</param>
    /// <param name="Unreadable">True when the scan found nothing usable (exit 2).</param>
    internal sealed record Result(DependencyGraph Graph, IReadOnlyList<Finding> Findings, bool Unreadable);

    /// <summary>Scans <paramref name="repoRoot"/>.</summary>
    internal static Result Scan(string repoRoot)
    {
        var findings = new List<Finding>();
        var uses = new List<PackageUse>();
        IReadOnlyList<string> lockFiles = FindLockFiles(repoRoot);

        foreach (string lockFile in lockFiles)
        {
            string absolute = RepoLocator.Absolute(repoRoot, lockFile);
            int slash = lockFile.LastIndexOf('/');
            string projectDirectory = slash < 0 ? "." : lockFile[..slash];
            try
            {
                uses.AddRange(LockFileReader.Read(
                    File.ReadAllText(absolute),
                    projectDirectory,
                    lockFile,
                    findings));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                findings.Add(Finding.At(lockFile, Message.Dep001CannotRead(lockFile, ex.Message)));
            }
        }

        if (lockFiles.Count == 0)
        {
            findings.Add(Finding.At(Message.PinsRelativePath, Message.Dep001NoLockFiles()));
            return new Result(DependencyGraph.Empty, findings, Unreadable: true);
        }

        IReadOnlyList<PinnedPackage> pins = PinReader.Load(repoRoot, findings);
        return new Result(new DependencyGraph(uses, pins), findings, Unreadable: false);
    }

    /// <summary>
    /// Every tracked lock file, as repo-relative forward-slashed paths in ordinal order. The walk
    /// is explicit rather than <c>SearchOption.AllDirectories</c> so build output can be skipped
    /// and the order is stable on every OS.
    /// </summary>
    internal static IReadOnlyList<string> FindLockFiles(string repoRoot)
    {
        var found = new List<string>();
        Walk(repoRoot, repoRoot, found);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static void Walk(string repoRoot, string directory, List<string> found)
    {
        string candidate = Path.Combine(directory, LockFileName);
        if (File.Exists(candidate))
        {
            found.Add(RepoLocator.Relative(repoRoot, candidate));
        }

        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (!SkippedDirectories.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                Walk(repoRoot, child, found);
            }
        }
    }
}
