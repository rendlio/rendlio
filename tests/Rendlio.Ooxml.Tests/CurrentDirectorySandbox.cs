namespace Rendlio.Ooxml.Tests;

/// <summary>
/// An empty directory installed as the process's working directory for the duration of a
/// test, so that a relative path escaping a guard would land in it and be seen. Asserting
/// against a directory of its own is what makes "the walk writes nothing" a claim about the
/// walk rather than about whichever files happened to already exist.
/// </summary>
/// <remarks>
/// The working directory is process-global, and xUnit runs collections in parallel. Two tests
/// doing this at once would each capture the other's temp directory as the one to restore,
/// then delete it — leaving the restore to fail with an <see cref="IOException"/> on whichever
/// test lost the race. Every test that takes a sandbox therefore joins
/// <see cref="SerialWorkingDirectory"/>, which serialises them against each other.
/// </remarks>
internal sealed class CurrentDirectorySandbox : IDisposable
{
    private readonly string _previous;

    /// <summary>Creates the directory and enters it.</summary>
    /// <param name="prefix">Prefix for the temp directory name, to identify it if one ever leaks.</param>
    internal CurrentDirectorySandbox(string prefix)
    {
        // Captured before the move, and only ever the assembly's real working directory
        // because the collection guarantees no other sandbox is open.
        _previous = Directory.GetCurrentDirectory();
        FullPath = Directory.CreateTempSubdirectory(prefix).FullName;
        Directory.SetCurrentDirectory(FullPath);
    }

    /// <summary>The sandbox directory.</summary>
    internal string FullPath { get; }

    /// <summary>Asserts nothing was written anywhere beneath the sandbox.</summary>
    internal void ShouldBeEmpty() =>
        Directory.EnumerateFileSystemEntries(FullPath, "*", SearchOption.AllDirectories).ShouldBeEmpty();

    /// <summary>Leaves the sandbox and removes it.</summary>
    public void Dispose()
    {
        Directory.SetCurrentDirectory(_previous);
        Directory.Delete(FullPath, recursive: true);
    }
}

/// <summary>
/// The xUnit collection every <see cref="CurrentDirectorySandbox"/> user joins. Tests in one
/// collection never run concurrently with each other, which is the only thing that makes
/// mutating the process-wide working directory safe.
/// </summary>
/// <remarks>
/// Named without xUnit's conventional <c>Collection</c> suffix because CA1711 reserves it for
/// collection types, and this project treats warnings as errors.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialWorkingDirectory
{
    /// <summary>The collection name, as <see cref="CollectionAttribute"/> needs it.</summary>
    public const string Name = "working-directory";
}
