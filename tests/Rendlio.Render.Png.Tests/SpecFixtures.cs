using Rendlio.Ir;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Locates <c>spec/fixtures/</c> and reads the emitter fixture this front owns.
/// </summary>
/// <remarks>
/// <c>PNG/dpi-scaling</c> is FS-07's worked emitter fixture: a hand-authored <c>DocumentIr</c> in
/// the canonical form of FS-08 §6, with no workbook, because §10 rasterises from a display list and
/// never from a workbook or from the PDF (<c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5). The input
/// side of it is pinned by <c>tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs</c>, which is all
/// that could be checked before this project held code; the pixel-dimension and refusal assertions
/// of FS-07 §Fixtures are here.
/// </remarks>
internal static class SpecFixtures
{
    /// <summary>The fixture directory, under <c>spec/fixtures/</c>.</summary>
    internal const string DpiScaling = "PNG/dpi-scaling";

    private static readonly string RepositoryRoot = LocateRepositoryRoot();

    private static readonly string FixturesRoot = Path.Combine(RepositoryRoot, "spec", "fixtures");

    /// <summary>Reads a fixture file exactly as committed.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadAllBytes(string relativePath) =>
        File.ReadAllBytes(Path.Combine(FixturesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Resolves a path relative to the repository root.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string RepositoryPath(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a repository file as text.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The file text.</returns>
    internal static string ReadRepositoryText(string relativePath) =>
        File.ReadAllText(RepositoryPath(relativePath));

    /// <summary>The <c>PNG/dpi-scaling</c> input, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr DpiScalingInput() =>
        IrJson.ReadUtf8(ReadAllBytes(DpiScaling + "/input.ir.json"));

    private static string LocateRepositoryRoot()
    {
        // The repository root is the directory holding spec/features.yaml — the same recogniser
        // tools/gen-features, tests/Rendlio.Ir.Tests/Goldens.cs and the PDF front's own SpecFixtures
        // use, so a moved test binary or a different output tree finds the same root or none at all.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "spec", "features.yaml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not locate the repository root: no spec/features.yaml above "
            + AppContext.BaseDirectory + ".");
    }
}
