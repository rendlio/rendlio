using System.Collections.Concurrent;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Where a SEC fixture's <c>input.xlsx</c> is. A committed fixture has one in the tree. A
/// generated fixture (FS-12 §Fixtures) carries <c>README.md</c> + <c>gen.json</c> there instead
/// and its input is produced the first time a test asks for it — which is the whole point of the
/// kind: the decompression bombs are megabytes of deflate that no clone should have to carry.
/// </summary>
internal static class HostileInputs
{
    private static readonly ConcurrentDictionary<string, Lazy<string>> Produced = new(StringComparer.Ordinal);

    /// <summary>Absolute path of the fixture's input, producing it first if it is generated.</summary>
    /// <param name="fixture">One of the <c>SEC/*</c> constants on <see cref="HostileFileFactory"/>.</param>
    /// <returns>The path to walk.</returns>
    internal static string Locate(string fixture) =>
        Path.Combine(InputDirectory(fixture), HostileFileFactory.InputFileName);

    /// <summary>
    /// The directory the fixture's input sits in: its fixture directory when committed, the
    /// directory it was produced into when generated.
    /// </summary>
    /// <param name="fixture">One of the <c>SEC/*</c> constants on <see cref="HostileFileFactory"/>.</param>
    /// <returns>The directory path.</returns>
    internal static string InputDirectory(string fixture) =>
        HostileFileFactory.GeneratedFixtures.Contains(fixture, StringComparer.Ordinal)
            ? Produced.GetOrAdd(fixture, static key => new Lazy<string>(() => Produce(key))).Value
            : RepoPaths.Fixture(fixture);

    private static string Produce(string fixture)
    {
        // Under the test output directory: git-ignored, per-configuration and per-target-framework
        // (so this project's net8.0 and net10.0 legs cannot race each other over one file), and
        // removed by `dotnet clean` like any other build output. Never under spec/fixtures/ —
        // a generated input appearing there is exactly what REG004's fixture kinds rule out,
        // and SecFixtureTests asserts the fixture tree keeps only README.md + gen.json.
        //
        // Lazy per fixture, so the four abort-contract theories share one file rather than
        // rewriting it underneath each other. GetOrAdd may build two Lazy instances under
        // contention but only the winner's Value is ever asked for, so the bytes are written once.
        string directory = Path.Combine(
            AppContext.BaseDirectory,
            "generated-fixtures",
            fixture.Replace('/', Path.DirectorySeparatorChar));

        HostileFileFactory.Write(directory, fixture);
        return directory;
    }
}
