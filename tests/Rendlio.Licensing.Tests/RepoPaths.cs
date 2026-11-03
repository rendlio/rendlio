namespace Rendlio.Licensing.Tests;

/// <summary>
/// Where this suite finds the repository it is testing, and the fixture directories inside it.
/// </summary>
/// <remarks>
/// The root is located by walking up from the test assembly to <c>rendlio.sln</c>, not taken from a
/// compile-time source path: CI builds with deterministic source paths, which erases those. Same
/// approach as <c>Rendlio.Ir.Tests</c> and <c>Rendlio.Cli.Tests</c>; the two FS-15 document
/// contracts next door go through this one rather than keeping their own copies.
/// </remarks>
internal static class RepoPaths
{
    /// <summary>The absolute repository root.</summary>
    internal static string Root { get; } = Locate();

    /// <summary>The absolute path of <c>spec/fixtures/&lt;AREA&gt;/&lt;name&gt;/</c>.</summary>
    /// <param name="fixture">The fixture id, forward-slashed — <c>LIC/valid-professional</c>.</param>
    /// <returns>The directory path.</returns>
    internal static string Fixture(string fixture) =>
        Path.Combine(Root, "spec", "fixtures", fixture.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The absolute path of a LIC vector's licence text — the file that fills the input slot for
    /// the fixture kind FS-15 §15 introduces (docs/FEATURE-REGISTRY-TOOLING.md §6.5).
    /// </summary>
    /// <param name="fixture">The fixture id, forward-slashed.</param>
    /// <returns>The file path.</returns>
    internal static string LicenceInput(string fixture) => Path.Combine(Fixture(fixture), "input.license");

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
