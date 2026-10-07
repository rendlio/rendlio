using System.Security.Cryptography;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>One committed workbook as the tree presents it.</summary>
/// <param name="Path">Repo-relative, forward-slashed.</param>
/// <param name="Sha256">SHA-256 of the bytes on disk, lower-case hex.</param>
internal sealed record CommittedWorkbook(string Path, string Sha256);

/// <summary>
/// Finds every workbook committed under <c>spec/</c> and hashes it.
/// </summary>
/// <remarks>
/// <para><strong>Why a filesystem walk and not <c>git ls-files</c>.</strong> Shelling out to git
/// would make the gate depend on a git binary and on the tree being a checkout rather than an
/// export, and it would put a <c>Process.Start</c> in the one verb CI runs. It is also
/// unnecessary here: no workbook under <c>spec/</c> is git-ignored — <c>.gitignore</c> says so in
/// as many words ("Authored fixtures under spec/fixtures/ ARE committed — never add a rule that
/// [excludes them]"), and the build writes to <c>bin/</c> and <c>obj/</c>, never under
/// <c>spec/</c>. So the walk and the index agree by construction, and
/// <c>RealRepositoryTests</c> pins that agreement against the real tree.</para>
/// <para>One workbook-shaped thing under <c>spec/</c> is neither committed nor ours: Office's
/// <c>~$…</c> owner file, which appears for as long as a developer has a fixture open in Excel.
/// <c>.gitignore</c> ignores it and <see cref="IsOfficeOwnerFile"/> skips it, so the walk and the
/// index still agree — see that method for why the carve-out matters.</para>
/// </remarks>
internal static class WorkbookCensus
{
    /// <summary>
    /// The extensions a workbook can arrive as. <c>.xlsb</c> is here although the tree has none
    /// today: FS-01 admits it, and a gate that silently ignored the first one committed would be
    /// worse than no gate.
    /// </summary>
    private static readonly string[] WorkbookExtensions = [".xlsx", ".xlsm", ".xlsb"];

    /// <summary>The prefix Office gives the owner file it drops beside an open workbook.</summary>
    private const string OwnerFilePrefix = "~$";

    /// <summary>Whether a path names a workbook by extension, compared case-insensitively.</summary>
    /// <param name="path">Any path or file name.</param>
    /// <returns>True when the extension is one of the workbook extensions.</returns>
    internal static bool IsWorkbookName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string extension = Path.GetExtension(path);
        return WorkbookExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a path names Office's owner file — <c>~$input.xlsx</c>, dropped beside a workbook
    /// for as long as somebody has it open. The one carve-out in the walk, and it is not cosmetic:
    /// the name carries a workbook extension, <c>Directory.EnumerateFiles</c> returns it because it
    /// is hidden rather than excluded, and it belongs to whoever currently has the file open. So a
    /// developer who does exactly what spec/fixtures/README.md tells them to — open a
    /// <c>SEC/</c> fixture in Excel and see the repair prompt for themselves — would otherwise be
    /// told by <c>XLV030</c> to commit a ledger row for a file that is not theirs and will not exist
    /// tomorrow. <c>.gitignore</c> carries the same rule, belt and braces.
    /// </summary>
    /// <param name="path">Any path or file name.</param>
    /// <returns>True when the file name starts with the owner-file prefix.</returns>
    internal static bool IsOfficeOwnerFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return Path.GetFileName(path.AsSpan()).StartsWith(OwnerFilePrefix, StringComparison.Ordinal);
    }

    /// <summary>Outcome of a walk.</summary>
    /// <param name="Workbooks">Every workbook found, in ordinal path order.</param>
    /// <param name="Findings">One line per file that could not be read.</param>
    internal sealed record Result(IReadOnlyList<CommittedWorkbook> Workbooks, IReadOnlyList<string> Findings);

    /// <summary>Walks <c>spec/</c> and hashes every workbook under it.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The census, plus any file the walk could not read.</returns>
    internal static Result Walk(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string specRoot = RepoLocator.Absolute(repoRoot, Message.SpecRoot);
        var workbooks = new List<CommittedWorkbook>();
        var findings = new List<string>();

        if (!Directory.Exists(specRoot))
        {
            return new Result(workbooks, findings);
        }

        // Enumerated then sorted rather than trusted in directory order: NTFS and ext4 hand back
        // different orders, and the census feeds a committed file.
        IEnumerable<string> candidates = Directory
            .EnumerateFiles(specRoot, "*", SearchOption.AllDirectories)
            .Where(static path => IsWorkbookName(path) && !IsOfficeOwnerFile(path));

        foreach (string absolute in candidates)
        {
            string relative = RepoLocator.Relative(repoRoot, absolute);
            try
            {
                workbooks.Add(new CommittedWorkbook(relative, HashFile(absolute)));
            }
            catch (IOException ex)
            {
                findings.Add(Message.Xlv001CannotRead(relative, ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                findings.Add(Message.Xlv001CannotRead(relative, ex.Message));
            }
        }

        workbooks.Sort(static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        findings.Sort(StringComparer.Ordinal);
        return new Result(workbooks, findings);
    }

    /// <summary>SHA-256 of a file's bytes, lower-case hex.</summary>
    /// <param name="absolutePath">Absolute path of the file.</param>
    /// <returns>64 lower-case hex digits.</returns>
    internal static string HashFile(string absolutePath)
    {
        ArgumentNullException.ThrowIfNull(absolutePath);

        using FileStream stream = File.OpenRead(absolutePath);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
