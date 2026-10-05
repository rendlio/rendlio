namespace Rendlio.Harness;

/// <summary>
/// Guards where the hand-rolled clock and its self-tests live, because twice now a correct
/// <see cref="ITimer.Change"/> was one merge order away from being lost. The reschedule fix was
/// written against a copy of <c>FakeTimeProvider</c> that lived at the bottom of a consumer's
/// test file; a concurrent branch moved the class to <c>tests/Rendlio.Harness</c> carrying the
/// pre-fix body, so whichever landed second would have reverted the other. Nothing in the suite
/// would have said so: the self-tests are the only caller of <see cref="ITimer.Change"/> in the
/// tree, so the consumers that drive this clock pass either way.
/// <para>
/// The two properties that keep that from recurring are structural, so they are asserted
/// structurally — the same way <c>Rendlio.Cli.Tests</c> pins the build-platform tree and
/// <c>Rendlio.Engine.Tests</c> pins the determinism rules its analyzers cannot see.
/// </para>
/// </summary>
public sealed class FakeTimeProviderSitingTests
{
    private const string Clock = "FakeTimeProvider.cs";
    private const string SelfTests = "FakeTimeProviderTests.cs";

    [Fact]
    public void The_clock_has_exactly_one_copy_in_the_tree()
    {
        string[] copies = SourceCopies(Clock);

        // Rendlio.Ooxml.Tests and Rendlio.Engine.Tests reach this clock with a Compile Include
        // rather than a ProjectReference, which they have to: this harness is net10.0-only and
        // Rendlio.Ooxml.Tests multi-targets net8.0. Sharing the source is what makes the eight
        // self-tests cover all three compilations. A second copy — a fork rather than an include,
        // which is how the reschedule fix nearly died — would be outside their reach entirely.
        copies.ShouldBe(
            ["tests/Rendlio.Harness/FakeTimeProvider.cs"],
            $"Expected exactly one {Clock} in the tree. Found: {string.Join(", ", copies)}. Every "
                + "project that needs this clock must compile the single copy in, because the "
                + "self-tests beside it are the only thing asserting its arithmetic — a forked "
                + "copy is unguarded from the moment it is created.");
    }

    [Fact]
    public void The_self_tests_sit_beside_the_clock_and_no_project_compiles_them_in()
    {
        SourceCopies(SelfTests).ShouldBe(
            ["tests/Rendlio.Harness/FakeTimeProviderTests.cs"],
            $"{SelfTests} must sit in the same directory as {Clock}. Parked inside a consumer, it "
                + "is dropped along with that project's Compile Include the day the project stops "
                + "needing the clock — leaving the clock live in the others with nothing asserting "
                + "it.");

        string[] compilingProjects =
        [
            .. ProjectFiles()
                .Where(project => File.ReadAllText(project).Contains(SelfTests, StringComparison.Ordinal))
                .Select(Relative)
        ];

        // The clock's source is deliberately compiled into three projects; its self-tests must not
        // be. Included elsewhere they would run once per project per target framework, and the
        // extra copies would report the same eight verdicts about the same one file.
        compilingProjects.ShouldBeEmpty(
            $"No project may Compile Include {SelfTests}; it belongs to the project that owns the "
                + $"clock. Found it referenced by: {string.Join(", ", compilingProjects)}.");
    }

    /// <summary>Repo-relative paths, ordinal-sorted, of every committed copy of a source file.</summary>
    /// <param name="fileName">The exact file name to look for.</param>
    /// <returns>Forward-slashed paths relative to the repo root; build output is excluded.</returns>
    private static string[] SourceCopies(string fileName) =>
    [
        .. Directory
            .EnumerateFiles(Root(), fileName, Recursive)
            .Select(Relative)
            .Where(IsCommitted)
            .Order(StringComparer.Ordinal)
    ];

    private static string[] ProjectFiles() =>
    [
        .. Directory
            .EnumerateFiles(Root(), "*.csproj", Recursive)
            .Where(project => IsCommitted(Relative(project)))
            .Order(StringComparer.Ordinal)
    ];

    private static EnumerationOptions Recursive => new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
    };

    private static string Relative(string path) =>
        Path.GetRelativePath(Root(), path).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Whether a repo-relative path is source rather than build output or VCS metadata.</summary>
    /// <param name="relative">A forward-slashed repo-relative path.</param>
    /// <returns><see langword="true"/> when no path segment is <c>bin</c>, <c>obj</c> or <c>.git</c>.</returns>
    private static bool IsCommitted(string relative) =>
        !relative.Split('/').Any(segment =>
            segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || segment.Equals(".git", StringComparison.Ordinal));

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walked up from the test assembly rather
    /// than taken from a compile-time source path, which CI's deterministic-path rewriting erases
    /// — the same approach <c>Rendlio.Analyzers.Tests</c> and <c>Rendlio.Fuzz.Tests</c> use.
    /// </summary>
    /// <returns>The absolute repo root.</returns>
    /// <exception cref="InvalidOperationException">No <c>rendlio.sln</c> above the test assembly.</exception>
    private static string Root()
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
