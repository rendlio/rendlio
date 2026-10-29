using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// A throwaway directory for a test that needs real files on disk.
/// </summary>
/// <remarks>
/// The name carries a GUID because <c>/tmp</c> is shared: several runs and several test hosts run
/// this repo's suites at once, and a predictable path is a path another process truncates halfway
/// through an assertion. The same reasoning <see cref="TestCorpus"/> records for its corpus root.
/// </remarks>
internal sealed class TempDirectory : IDisposable
{
    internal TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "rht-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path);
    }

    /// <summary>The directory, which exists until this is disposed.</summary>
    internal string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leaked handle on a temp tree is not worth failing a suite over; the OS reclaims it.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
