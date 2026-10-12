using System.Globalization;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// A private directory for one row's outputs, deleted when the row finishes.
/// </summary>
/// <remarks>
/// Per row, not per suite: assertion 4 ("on exit 3/4/5 the document output path does not exist")
/// is only meaningful if nothing else could have written that path, and the rows run in parallel
/// across xUnit collections.
/// </remarks>
internal sealed class ScratchDirectory : IDisposable
{
    private ScratchDirectory(string path)
    {
        Path = path;
    }

    /// <summary>The directory's absolute path.</summary>
    internal string Path { get; }

    /// <summary>Creates a scratch directory named after the row that owns it.</summary>
    /// <param name="row">The CONFORMANCE.md §2 row id, e.g. <c>T1</c>.</param>
    /// <returns>The directory, to be disposed by the caller.</returns>
    internal static ScratchDirectory ForRow(string row)
    {
        // The process id keeps two concurrent `dotnet test` runs on one machine apart without a
        // clock or a random source; the row id keeps concurrent rows in one run apart.
        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "rendlio-cli-conformance",
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Environment.ProcessId}-{row}"));

        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
        return new ScratchDirectory(path);
    }

    /// <summary>A path inside the scratch directory. The file itself is not created.</summary>
    /// <param name="name">A file or directory name.</param>
    /// <returns>The absolute path.</returns>
    internal string File(string name) => System.IO.Path.Combine(Path, name);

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
            // same row deletes it in ForRow above.
        }
    }
}
