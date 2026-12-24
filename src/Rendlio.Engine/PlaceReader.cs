namespace Rendlio.Engine;

/// <summary>
/// Reads where paths lead (<see cref="FilePlace"/>), and asks about each folder once.
/// </summary>
/// <param name="ask">Who answers.</param>
/// <remarks>
/// <para>
/// On a network folder every question is a round trip. A set of three hundred files lies in one folder,
/// so the folder is remembered, and what a set costs grows with its files and not with the depth of the
/// folder (FS-12 §10, "Is it the same file?").
/// </para>
/// <para>
/// <b>A name that exists is asked about every time.</b> Only what is above a name that does not exist
/// is remembered, and there nothing can be lost. <see cref="Forget"/> starts again.
/// </para>
/// </remarks>
internal sealed class PlaceReader(FileSystemQuestions ask)
{
    /// <summary>More links than any platform this repo gates on follows before it gives up.</summary>
    private const int MaxLinks = 64;

    private readonly Dictionary<string, FilePlace> _folders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _followed = new(StringComparer.Ordinal);

    /// <summary>Forgets the folders, so that the next reading asks about them again.</summary>
    internal void Forget()
    {
        _folders.Clear();
        _followed.Clear();
    }

    /// <summary>Reads where a path leads, now.</summary>
    /// <param name="path">A path as the user typed it.</param>
    /// <param name="suffix">Added to the absolute path, as FS-12 §10.1 adds the temp suffix.</param>
    /// <returns>The place. Equal to nothing when this host cannot express the path.</returns>
    internal FilePlace Read(string path, string suffix = "")
    {
        try
        {
            if (path.Length > 0)
            {
                return Locate(
                    Path.TrimEndingDirectorySeparator(WithoutStream(Path.GetFullPath(path) + suffix)),
                    MaxLinks);
            }
        }
        catch (Exception failure)
            when (failure is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            // Not a path here, so not the path of any file either.
        }

        return FilePlace.Nowhere;
    }

    /// <summary>A path as text with its links followed.</summary>
    /// <param name="path">An absolute path without a prefix.</param>
    /// <param name="isLink">Whether its last name is a link, which <see cref="Read"/> has seen.</param>
    /// <returns>The text. A link that cannot be read stays as written.</returns>
    internal string Follow(string path, bool isLink) =>
        isLink || Path.GetDirectoryName(path) is not { Length: > 0 } parent
            ? Follow(path, MaxLinks)
            : Path.Combine(FollowFolder(parent, MaxLinks), Path.GetFileName(path));

    private FilePlace Locate(string full, int linksLeft)
    {
        string text = WithoutPrefix(full);
        if (ask.AttributesOf(full) is { } attributes)
        {
            if (ask.KeyOf(full) is { } key)
            {
                return new FilePlace(this, text, key, string.Empty, attributes);
            }

            // A link whose target does not exist yet leads to that target.
            if (IsLink(attributes) && linksLeft > 0 && ask.TargetOf(full) is { } target)
            {
                FilePlace behind = Locate(target, linksLeft - 1);
                return new FilePlace(this, text, behind.Anchor, behind.Rest, attributes);
            }

            // There, and the system does not number it.
            return new FilePlace(this, text, null, string.Empty, attributes);
        }

        if (Path.GetDirectoryName(full) is not { Length: > 0 } parent)
        {
            return new FilePlace(this, text, null, string.Empty, null);
        }

        if (!_folders.TryGetValue(parent, out FilePlace? folder))
        {
            folder = Locate(parent, linksLeft);
            _folders[parent] = folder;
        }

        return new FilePlace(this, text, folder.Anchor, Path.Combine(folder.Rest, Path.GetFileName(full)), null);
    }

    private string Follow(string path, int linksLeft)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(path);
        if (Path.GetDirectoryName(trimmed) is not { Length: > 0 } parent)
        {
            return trimmed;
        }

        string here = Path.Combine(FollowFolder(parent, linksLeft), Path.GetFileName(trimmed));
        return linksLeft > 0
            && ask.AttributesOf(here) is { } attributes
            && IsLink(attributes)
            && ask.TargetOf(here) is { } target
                ? Follow(target, linksLeft - 1)
                : here;
    }

    private string FollowFolder(string folder, int linksLeft)
    {
        if (!_followed.TryGetValue(folder, out string? followed))
        {
            followed = Follow(folder, linksLeft);
            _followed[folder] = followed;
        }

        return followed;
    }

    private static bool IsLink(FileAttributes attributes) => (attributes & FileAttributes.ReparsePoint) != 0;

    /// <summary>
    /// The file a named NTFS stream belongs to: <c>book.xlsx:notes</c> is written into
    /// <c>book.xlsx</c>.
    /// </summary>
    private static string WithoutStream(string full)
    {
        if (!OperatingSystem.IsWindows())
        {
            return full;
        }

        int name = full.LastIndexOf('\\') + 1;
        int stream = full.IndexOf(':', name);
        return name > 0 && stream > name ? full[..stream] : full;
    }

    /// <summary><c>\\?\F:\book.xlsx</c> as <c>F:\book.xlsx</c>, and a share in the same way.</summary>
    private static string WithoutPrefix(string full)
    {
        if (!OperatingSystem.IsWindows() || full.Length < 6)
        {
            return full;
        }

        if (full[..4] is not (@"\\?\" or @"\\.\" or @"\??\"))
        {
            return full;
        }

        return full[5] == ':' ? full[4..]
            : full.AsSpan(4).StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + full[8..]
            : full;
    }
}
