namespace Rendlio.Engine;

/// <summary>
/// Whether two paths a run was given name one file (FS-10 §2, "A run never writes over its input").
/// </summary>
/// <remarks>
/// <para>
/// The operating system is asked which file each path leads to (<see cref="NativeFile"/>), so
/// it does not matter how either path is written. A name that does not exist yet is compared as its
/// nearest existing folder, by the same question, and the rest of the name.
/// </para>
/// <para>
/// <b>Upper and lower case.</b> Where one of the two exists, the file system has answered already: a
/// <c>book.xlsx</c> that is not there beside a <c>Book.xlsx</c> that is, is another file. Between two
/// names that do not exist yet nobody can be asked, and they are the same whatever their case, which
/// is FS-12 §10's rule for output paths: refusing one costs a second command, and the other choice
/// costs a document on a volume that folds case.
/// </para>
/// <para>
/// <b>A second hard link to the input is the input.</b> Nothing would be lost through one, because an
/// output is renamed into place and the workbook keeps its other name. It is refused all the same: it
/// is the same file, the system says so in the same words as for every other spelling, and telling the
/// two apart would mean trusting names again. The user who meant it deletes the link first.
/// </para>
/// <para>
/// Where the system does not say which file a path leads to, the text is compared: made absolute, the
/// <c>\\?\</c> kind of prefix taken off, links followed, and case ignored.
/// </para>
/// </remarks>
public static class OutputPathIdentity
{
    /// <summary>Whether two paths lead to the same place.</summary>
    /// <param name="first">A path as the user typed it. It need not exist.</param>
    /// <param name="second">The other path.</param>
    /// <returns>Whether writing one of them would write the other.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool Same(string first, string second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return FilePlace.Of(first).Is(FilePlace.Of(second));
    }

    /// <summary>
    /// Whether producing <paramref name="destination"/> would touch <paramref name="file"/>: either
    /// as the final name, or as the FS-12 §10.1 temp name a run deletes before it starts.
    /// </summary>
    /// <param name="destination">The path an output is written to.</param>
    /// <param name="file">The file that must survive.</param>
    /// <returns>Whether the output would replace or delete the file.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool WouldReplace(string destination, string file)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(file);

        var place = FilePlace.Of(file);
        return FilePlace.Of(destination).Is(place)
            || FilePlace.Of(destination, PartialOutputScope.PartialSuffix).Is(place);
    }
}

/// <summary>Where a path leads: a file the system can number, or a name inside a folder it can.</summary>
internal sealed class FilePlace
{
    /// <summary>More links than any platform this repo gates on follows before it gives up.</summary>
    private const int MaxLinks = 64;

    /// <summary>The path as text with its links followed, or null for one this host cannot express.</summary>
    private readonly string? _text;

    /// <summary>The file, or the nearest folder above it that exists. Null when the system does not say.</summary>
    private readonly FileKey? _anchor;

    /// <summary>What of the path does not exist yet, below <see cref="_anchor"/>. Empty for an existing file.</summary>
    private readonly string _rest;

    private FilePlace(string? text, FileKey? anchor, string rest)
    {
        _text = text;
        _anchor = anchor;
        _rest = rest;
    }

    /// <summary>Reads where a path leads, now.</summary>
    /// <param name="path">A path as the user typed it.</param>
    /// <param name="suffix">Added to the absolute path, as FS-12 §10.1 adds the temp suffix.</param>
    /// <returns>The place. Equal to nothing when this host cannot express the path.</returns>
    internal static FilePlace Of(string path, string suffix = "")
    {
        try
        {
            if (path.Length > 0)
            {
                string full = Path.TrimEndingDirectorySeparator(WithoutStream(Path.GetFullPath(path) + suffix));
                (FileKey? anchor, string rest) = Locate(full);
                return new FilePlace(Follow(WithoutPrefix(full), MaxLinks), anchor, rest);
            }
        }
        catch (Exception failure)
            when (failure is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            // Not a path here, so not the path of any file either.
        }

        return new FilePlace(null, null, string.Empty);
    }

    /// <summary>Whether two places are one.</summary>
    /// <param name="other">The other place.</param>
    /// <returns>Whether writing one would write the other.</returns>
    internal bool Is(FilePlace other)
    {
        if (_text is null || other._text is null)
        {
            return false;
        }

        // The same text is the same file whatever the numbers say: a share may number a file anew
        // each time it is asked, and a file may have been replaced between the two readings.
        if (string.Equals(_text, other._text, StringComparison.Ordinal))
        {
            return true;
        }

        return _anchor is { } one && other._anchor is { } two
            ? one == two && string.Equals(_rest, other._rest, StringComparison.OrdinalIgnoreCase)
            : string.Equals(_text, other._text, StringComparison.OrdinalIgnoreCase);
    }

    private static (FileKey? Anchor, string Below) Locate(string full)
    {
        string here = full;
        string rest = string.Empty;
        int linksLeft = MaxLinks;

        while (true)
        {
            if (NativeFile.KeyOf(here) is { } key)
            {
                return (key, rest);
            }

            // A link whose target does not exist yet leads to that target.
            if (linksLeft > 0 && LinkTarget(here) is { } target)
            {
                here = target;
                linksLeft--;
                continue;
            }

            if (Path.Exists(here) || Path.GetDirectoryName(here) is not { Length: > 0 } parent)
            {
                // There, and the system does not number it; or nothing left above it to ask about.
                return (null, string.Empty);
            }

            rest = Path.Combine(Path.GetFileName(here), rest);
            here = parent;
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
