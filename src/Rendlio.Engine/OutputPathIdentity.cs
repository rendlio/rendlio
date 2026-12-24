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

        PlaceReader places = new(FileSystemQuestions.Direct);
        return places.Read(first).Is(places.Read(second));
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

        PlaceReader places = new(FileSystemQuestions.Direct);
        FilePlace place = places.Read(file);
        return places.Read(destination).Is(place)
            || places.Read(destination, PartialOutputScope.PartialSuffix).Is(place);
    }
}

/// <summary>Where a path leads: a file the system can number, or a name inside a folder it can.</summary>
internal sealed class FilePlace
{
    private readonly PlaceReader? _reader;

    /// <summary>The absolute path without its prefix, links not followed, or null for one this host cannot express.</summary>
    private readonly string? _text;

    /// <summary>The file, or the nearest folder above it that exists. Null when the system does not say.</summary>
    private readonly FileKey? _anchor;

    /// <summary>What of the path does not exist yet, below <see cref="_anchor"/>. Empty for an existing file.</summary>
    private readonly string _rest;

    private string? _followed;

    /// <summary>Records what was read. <see cref="PlaceReader"/> is the one place that does.</summary>
    /// <param name="reader">Who read it, and follows its links if that is ever needed.</param>
    /// <param name="text">The absolute path without its prefix.</param>
    /// <param name="anchor">The file's key, or that of the nearest folder above it that exists.</param>
    /// <param name="rest">What of the path does not exist yet.</param>
    /// <param name="attributes">The attributes of what has this name, or null when nothing has.</param>
    internal FilePlace(PlaceReader reader, string text, FileKey? anchor, string rest, FileAttributes? attributes)
    {
        _reader = reader;
        _text = text;
        _anchor = anchor;
        _rest = rest;
        Attributes = attributes;
    }

    private FilePlace()
    {
        _rest = string.Empty;
    }

    /// <summary>The place of a path this host cannot express. Equal to nothing, itself included.</summary>
    internal static FilePlace Nowhere { get; } = new();

    /// <summary>The attributes of what had this name when it was read, a link not followed; null for nothing.</summary>
    internal FileAttributes? Attributes { get; }

    /// <summary>Whether something had this name when the place was read.</summary>
    internal bool IsThere => Attributes is not null;

    /// <summary>Whether that was a link.</summary>
    internal bool IsLink => Attributes is { } attributes && (attributes & FileAttributes.ReparsePoint) != 0;

    /// <summary>The file's own key, or null when there is no file or the system does not number it.</summary>
    internal FileKey? Key => _rest.Length == 0 ? _anchor : null;

    /// <summary>The key of the file or of the nearest folder above it that exists.</summary>
    internal FileKey? Anchor => _anchor;

    /// <summary>What of the path does not exist yet, below <see cref="Anchor"/>.</summary>
    internal string Rest => _rest;

    /// <summary>The path with its links followed. Worked out when it is first needed, which is seldom.</summary>
    private string Followed => _followed ??= _reader!.Follow(_text!, IsLink);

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

        if (_anchor is not { } one || other._anchor is not { } two)
        {
            return string.Equals(Followed, other.Followed, StringComparison.OrdinalIgnoreCase);
        }

        if (one == two && string.Equals(_rest, other._rest, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // The same once more, for a folder that has two names. Following links asks about every folder
        // of a path, and on a network folder each question is a round trip, so it is left out where it
        // cannot find anything: two paths that end in different names, and are no links themselves,
        // still end in different names when the folders are followed.
        return (IsLink
                || other.IsLink
                || Path.GetFileName(_text.AsSpan()).SequenceEqual(Path.GetFileName(other._text.AsSpan())))
            && string.Equals(Followed, other.Followed, StringComparison.Ordinal);
    }
}
