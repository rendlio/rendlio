using System.Globalization;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// A private directory for one row's output, deleted when the row finishes.
/// </summary>
/// <remarks>
/// Per row rather than per suite. The rows here compare whole trees, so "the second run wrote the
/// same bytes" is only meaningful if nothing else could have written into either of them — and
/// xUnit runs the classes in parallel. The process id keeps two concurrent <c>dotnet test</c> runs
/// on one machine apart without a clock or a random source; the purpose keeps concurrent rows in
/// one run apart.
/// </remarks>
internal sealed class ScratchDirectory : IDisposable
{
    private ScratchDirectory(string path)
    {
        Path = path;
    }

    /// <summary>The directory's absolute path. It exists.</summary>
    internal string Path { get; }

    /// <summary>Creates a scratch directory named after the row that owns it.</summary>
    /// <param name="purpose">A short name for the row, e.g. <c>determinism</c>.</param>
    /// <returns>The directory, to be disposed by the caller.</returns>
    internal static ScratchDirectory For(string purpose)
    {
        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "rendlio-playground-samples",
            string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{purpose}"));

        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
        return new ScratchDirectory(path);
    }

    /// <summary>A path inside the scratch directory. Nothing is created.</summary>
    /// <param name="name">A file or directory name.</param>
    /// <returns>The absolute path.</returns>
    internal string Child(string name) => System.IO.Path.Combine(Path, name);

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a green row over; the next run of the
            // same row deletes it in For above.
        }
    }
}
