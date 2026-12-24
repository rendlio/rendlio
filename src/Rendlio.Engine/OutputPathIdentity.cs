namespace Rendlio.Engine;

/// <summary>
/// Whether two paths a run was given name one file (FS-10 §2, "A run never writes over its input").
/// </summary>
/// <remarks>
/// <para>
/// Paths are compared as places and not as text: made absolute, with every symbolic link and
/// junction on the way followed. They are compared case-insensitively on every platform, which is
/// FS-12 §10's rule for output paths and its reason: case folding is a property of the volume. The
/// cost is a refusal of <c>Book.xlsx</c> to <c>book.xlsx</c> on a volume that tells them apart; the
/// other choice costs a workbook on a volume that does not.
/// </para>
/// <para>
/// A second hard link to the input is not looked for, because nothing is lost through one: the
/// output is written beside its final name and renamed over it (FS-12 §10), so the name is replaced
/// and the workbook stays under its other name.
/// </para>
/// </remarks>
public static class OutputPathIdentity
{
    /// <summary>More links than any platform this repo gates on follows before it gives up.</summary>
    private const int MaxLinks = 64;

    /// <summary>Whether two paths lead to the same place.</summary>
    /// <param name="first">A path as the user typed it. It need not exist.</param>
    /// <param name="second">The other path.</param>
    /// <returns>Whether writing one of them would write the other.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool Same(string first, string second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return RealPath(first) is { } one
            && RealPath(second) is { } other
            && string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether producing <paramref name="destination"/> would touch <paramref name="file"/>: either
    /// as the final name, or as the FS-12 §10.1 temp name a run deletes before it starts.
    /// </summary>
    /// <param name="destination">The path an output is written to.</param>
    /// <param name="file">The file that must survive.</param>
    /// <returns>Whether the output would replace or delete the file.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool WouldReplace(string destination, string file) =>
        Same(destination, file) || Same(destination + PartialOutputScope.PartialSuffix, file);

    /// <summary>The absolute path with its links followed, or null for one this host cannot express.</summary>
    private static string? RealPath(string path)
    {
        try
        {
            return path.Length == 0 ? null : Follow(Path.GetFullPath(path), MaxLinks);
        }
        catch (Exception failure)
            when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string Follow(string fullPath, int linksLeft)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(fullPath);
        if (Path.GetDirectoryName(trimmed) is not { Length: > 0 } parent)
        {
            return trimmed;
        }

        string here = Path.Combine(Follow(parent, linksLeft), Path.GetFileName(trimmed));
        return linksLeft > 0 && LinkTarget(here) is { } target
            ? Follow(target, linksLeft - 1)
            : here;
    }

    private static string? LinkTarget(string path)
    {
        try
        {
            FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return entry.ResolveLinkTarget(returnFinalTarget: false)?.FullName;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // A name that does not exist yet, or a link this account may not read, stays as written.
            return null;
        }
    }
}
