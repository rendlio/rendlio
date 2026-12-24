namespace Rendlio.Engine;

/// <summary>
/// Everything the FS-12 §10 protocol asks the file system about a name before it writes or renames.
/// </summary>
/// <remarks>
/// One type, so that what a run asks can be counted: on a network folder each question is at least one
/// round trip, and a set of pages asks them for every page. A test counts them, and answers for file
/// systems this repo's machines do not have.
/// </remarks>
internal class FileSystemQuestions
{
    /// <summary>The file system itself.</summary>
    internal static FileSystemQuestions Direct { get; } = new();

    /// <summary>The attributes of what has a name, a link not followed.</summary>
    /// <param name="fullPath">An absolute path.</param>
    /// <returns>The attributes, or null when nothing has the name or the system does not say.</returns>
    internal virtual FileAttributes? AttributesOf(string fullPath)
    {
        try
        {
            FileAttributes attributes = new FileInfo(fullPath).Attributes;
            return attributes == (FileAttributes)(-1) ? null : attributes;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The key of a file or directory that is there, links followed.</summary>
    /// <param name="fullPath">An absolute path that <see cref="AttributesOf"/> has just found.</param>
    /// <returns>The key, or null when the system does not say.</returns>
    internal virtual FileKey? KeyOf(string fullPath) => NativeFile.KeyOf(fullPath);

    /// <summary>What a link leads to, one step.</summary>
    /// <param name="link">An absolute path that <see cref="AttributesOf"/> has just called a link.</param>
    /// <returns>The target, or null when this account may not read the link.</returns>
    internal virtual string? TargetOf(string link)
    {
        try
        {
            FileSystemInfo entry = Directory.Exists(link) ? new DirectoryInfo(link) : new FileInfo(link);
            return entry.ResolveLinkTarget(returnFinalTarget: false)?.FullName;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether a file is there.</summary>
    /// <param name="fullPath">An absolute path.</param>
    /// <returns>Whether it is.</returns>
    internal virtual bool Exists(string fullPath) => File.Exists(fullPath);

    /// <summary>Whether a rename onto a file that is there is certain to be refused.</summary>
    /// <param name="fullPath">An absolute path.</param>
    /// <param name="attributes">What <see cref="AttributesOf"/> has just said about it.</param>
    /// <returns>What <see cref="NativeFile.RefusesReplacement"/> says.</returns>
    internal virtual bool RefusesReplacement(string fullPath, FileAttributes attributes) =>
        NativeFile.RefusesReplacement(fullPath, attributes);
}
