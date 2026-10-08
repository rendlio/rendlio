using System.Text.RegularExpressions;
using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>
/// Holds the committed <c>spec/test-assemblies.json</c> against the solution it is supposed to
/// describe.
/// </summary>
/// <remarks>
/// <para>Without this the manifest is a list somebody maintained once. A test project added to
/// <c>rendlio.sln</c> without a row would never be floored, and — worse — its disappearance from a
/// later run would be exactly the silent loss the gate exists to catch, invisible because nothing
/// expected it. The set is therefore derived from the solution on every run, and any disagreement
/// in either direction reddens here.</para>
/// <para>The floors themselves are not asserted; they move with every commit that adds a test and
/// are a low-water mark, not a fact about the tree.</para>
/// </remarks>
public sealed partial class RealRepositoryTests
{
    [Fact]
    public void The_manifest_declares_exactly_the_solution_s_test_assemblies()
    {
        string[] declared = [.. Manifest().Rows.Select(row => row.Subject)];
        string[] expected = [.. SolutionTestAssemblies()];

        string[] missing = [.. expected.Except(declared, StringComparer.Ordinal)];
        string[] extra = [.. declared.Except(expected, StringComparer.Ordinal)];

        missing.ShouldBeEmpty(
            "these test assemblies are in rendlio.sln but not in " + TestAssemblyManifest.RelativePath
            + ", so nothing would notice a run that lost them. Add them with"
            + " `dotnet run --project tools/test-gate -- update` after a clean run.");
        extra.ShouldBeEmpty(
            "these rows are in " + TestAssemblyManifest.RelativePath
            + " but no longer in rendlio.sln, so every run reports them missing.");
    }

    [Fact]
    public void Every_row_floors_something()
    {
        // A zero floor is indistinguishable from no floor, and it would let an assembly report an
        // empty run and pass. Nothing in this repo has an empty test project.
        Manifest().Rows.Where(row => row.MinimumExecuted <= 0).Select(row => row.Subject).ShouldBeEmpty();
    }

    [Fact]
    public void The_committed_manifest_is_one_this_tool_accepts()
    {
        TestAssemblyManifest.Result result = TestAssemblyManifest.Load(RepoRoot);

        result.Manifest.ShouldNotBeNull(string.Join("\n", result.Findings));
    }

    [Fact]
    public void The_committed_manifest_is_byte_identical_to_what_the_tool_renders()
    {
        // The file is hand-editable, and a hand edit that reformats it would make the next
        // `update` produce a diff nobody asked for.
        string committed = File.ReadAllText(RepoLocator.Absolute(RepoRoot, TestAssemblyManifest.RelativePath))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        committed.ShouldBe(TestAssemblyManifest.Render(Manifest().Rows));
    }

    private static TestAssemblyManifest Manifest()
    {
        TestAssemblyManifest.Result result = TestAssemblyManifest.Load(RepoRoot);
        result.Manifest.ShouldNotBeNull(string.Join("\n", result.Findings));
        return result.Manifest;
    }

    /// <summary>
    /// Every <c>&lt;assembly&gt; (&lt;tfm&gt;)</c> a full solution run is expected to execute: each
    /// project in <c>rendlio.sln</c> that references the test SDK, once per target framework.
    /// </summary>
    /// <returns>The subjects, unordered.</returns>
    private static IEnumerable<string> SolutionTestAssemblies()
    {
        string solution = File.ReadAllText(Path.Combine(RepoRoot, RepoLocator.Marker));

        foreach (Match match in SolutionProject().Matches(solution))
        {
            string relative = match.Groups["path"].Value.Replace('\\', Path.DirectorySeparatorChar);
            string project = Path.Combine(RepoRoot, relative);
            if (!File.Exists(project))
            {
                continue;
            }

            string text = File.ReadAllText(project);
            if (!text.Contains("Microsoft.NET.Test.Sdk", StringComparison.Ordinal))
            {
                continue;
            }

            // The assembly name, which is what a TRX records — not the project file's name. Only
            // src/ overrides it in this repo, but a test project that did would silently drop out
            // of the comparison, so it is read rather than assumed.
            string assembly = AssemblyNameProperty().Match(text) is { Success: true } named
                ? named.Groups["name"].Value.Trim()
                : Path.GetFileNameWithoutExtension(project);

            foreach (string framework in Frameworks(text))
            {
                yield return assembly + " (" + framework + ")";
            }
        }
    }

    private static string[] Frameworks(string projectText)
    {
        Match plural = TargetFrameworksProperty().Match(projectText);
        if (plural.Success)
        {
            return plural.Groups["tfms"].Value
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        Match single = TargetFrameworkProperty().Match(projectText);
        return single.Success ? [single.Groups["tfm"].Value.Trim()] : [];
    }

    private static string RepoRoot { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, RepoLocator.Marker)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not find {RepoLocator.Marker} above '{AppContext.BaseDirectory}'.");
    }

    [GeneratedRegex("""^Project\("\{[^}]+\}"\)\s*=\s*"[^"]+",\s*"(?<path>[^"]+\.csproj)""", RegexOptions.Multiline)]
    private static partial Regex SolutionProject();

    [GeneratedRegex("<TargetFrameworks>(?<tfms>[^<]*)</TargetFrameworks>")]
    private static partial Regex TargetFrameworksProperty();

    [GeneratedRegex("<TargetFramework>(?<tfm>[^<]*)</TargetFramework>")]
    private static partial Regex TargetFrameworkProperty();

    [GeneratedRegex("<AssemblyName>(?<name>[^<]*)</AssemblyName>")]
    private static partial Regex AssemblyNameProperty();
}
