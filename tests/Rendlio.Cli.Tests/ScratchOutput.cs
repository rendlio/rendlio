namespace Rendlio.Cli.Tests;

/// <summary>
/// An output destination for a run that must not write one, in a directory of its own.
/// </summary>
/// <remarks>
/// <para>
/// A directory rather than a path, so "no document" is a statement about an empty directory rather
/// than about the one or two names somebody remembered to check. FS-12 §10 deletes partial output
/// on a failure and names it <c>.rendlio-partial</c>; an assertion that only looked for
/// <c>out.pdf</c> would pass with the partial still sitting beside it.
/// </para>
/// <para>
/// In a file of its own, like <see cref="CliRun"/>, <c>CliBinary</c> and <c>CliTestPaths</c>,
/// because more than one suite needs it. The because-message is a constructor argument rather than
/// a constant: the FS clause a given suite is holding is the useful half of a failure here, and
/// "the directory was not empty" on its own tells a reader nothing about which rule was broken.
/// </para>
/// </remarks>
/// <param name="prefix">
/// A temp-directory name prefix identifying the suite, so a leaked directory can be traced back.
/// </param>
/// <param name="because">Why this run must write nothing, in the FS's own terms.</param>
internal sealed class ScratchOutput(string prefix, string because) : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory(prefix).FullName;

    /// <summary>Where the run is told to write.</summary>
    internal string Path => System.IO.Path.Combine(_directory, "out.pdf");

    /// <summary>Asserts the run wrote no document and left no partial file.</summary>
    internal void ShouldBeEmpty() =>
        Directory.EnumerateFileSystemEntries(_directory)
            .Select(System.IO.Path.GetFileName)
            .ShouldBeEmpty(because);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
